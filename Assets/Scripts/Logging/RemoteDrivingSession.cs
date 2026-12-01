using System;
using System.IO;
using UnityEngine;

/// <summary>Public session context only. No Supabase credentials enter the game.</summary>
public static class RemoteDrivingSession
{
    public static RemoteLaunchRequest Request { get; private set; }
    public static string Error { get; private set; }
    public static bool Requested { get; private set; }
    public static string StationDirectory { get; private set; }
    public static bool DirectMode { get; private set; }
    public static bool Persistent => DirectMode || !string.IsNullOrEmpty(StationDirectory);
    public static void Clear() { Request = null; Error = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Initialize()
    {
        Request = null; Error = null; Requested = false; DirectMode = false;
        string[] arguments = Environment.GetCommandLineArgs();
        int station = Array.IndexOf(arguments, "--bup-station-directory");
        if (station >= 0 && station + 1 < arguments.Length)
        {
            StationDirectory = Path.GetFullPath(arguments[station + 1]);
            Requested = true;
            var bridge = new GameObject("BUP Station Bridge");
            UnityEngine.Object.DontDestroyOnLoad(bridge);
            bridge.AddComponent<RemoteStationBridge>();
            Application.runInBackground = true;
            return;
        }
        StationDirectory = null;
        int index = Array.IndexOf(arguments, "--bup-session-file");
        if (index >= 0) { Requested = true; if (index + 1 < arguments.Length) Load(arguments[index + 1]); return; }
#if UNITY_EDITOR
        // Normal Editor Play and installed games both listen automatically.
        // Automated authoring checks remain local unless explicitly testing the cloud flow.
        if (Array.IndexOf(arguments, "--bup-local") >= 0
            || (Array.IndexOf(arguments, "-executeMethod") >= 0 && Array.IndexOf(arguments, "--bup-cloud") < 0)) return;
#endif
        var connection = Resources.Load<TextAsset>("BupConnection");
        if (connection != null)
        {
            DirectMode = true; Requested = true; Application.runInBackground = true;
            var runner = new GameObject("BUP Cloud Simulation Queue");
            UnityEngine.Object.DontDestroyOnLoad(runner);
            runner.AddComponent<CloudSimulationRunner>().Configure(connection.text);
        }
    }

    public static bool Load(string path)
    {
        try
        {
                var file = new FileInfo(path);
                if (!file.Exists || file.Length > 65536) throw new InvalidDataException("Oturum dosyası geçersiz.");
                var value = JsonUtility.FromJson<RemoteLaunchRequest>(File.ReadAllText(file.FullName));
                Guid id;
                if (value == null || !Guid.TryParseExact(value.session_id, "D", out id) || value.configuration == null
                    || value.scenario_key != value.configuration.ScenarioKey || string.IsNullOrWhiteSpace(value.participant_code)
                    || value.participant_code.Length > 64) throw new InvalidDataException("Oturum içeriği geçersiz.");
                string expected = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BUP", "Station", "Outbox", id.ToString());
                if (DirectMode) expected = Path.Combine(CloudSimulationRunner.StorageRoot, "CloudOutbox", id.ToString());
                if (!SameDirectory(value.output_directory, expected))
                    throw new InvalidDataException("Oturum kayıt klasörü geçersiz.");
                value.output_directory = Path.GetFullPath(expected);
                var settings = value.configuration;
                if (settings.simulation_type != "driver" && settings.simulation_type != "pedestrian")
                    throw new InvalidDataException("Simülasyon türü desteklenmiyor.");
                if (settings.IsPedestrian && (!ValidRange(settings.pedestrian_speed_mps, 0.8f, 2.5f)
                    || !ValidRange(settings.fast_vehicle_speed_kmh, 30f, 70f) || !ValidRange(settings.pedestrian_red_seconds, 4f, 20f)))
                    throw new InvalidDataException("Yaya ayarları desteklenen aralıkta değil.");
                if (settings.same_direction_cars < 0 || settings.same_direction_cars > 20 || settings.oncoming_cars < 0 || settings.oncoming_cars > 20
                    || float.IsNaN(settings.traffic_speed_kmh) || settings.traffic_speed_kmh < 10 || settings.traffic_speed_kmh > 50
                    || float.IsNaN(settings.speed_limit_kmh) || settings.speed_limit_kmh < 10 || settings.speed_limit_kmh > 120)
                    throw new InvalidDataException("Deney ayarları desteklenen aralıkta değil.");
                Request = value; Error = null; return true;
            }
            catch (Exception exception) { Error = exception.Message; Debug.LogError("Uzak deney başlatılamadı: " + Error); }
        return false;
    }

    public static bool SameDirectory(string candidate, string expected)
    {
        if (string.IsNullOrWhiteSpace(candidate) || string.IsNullOrWhiteSpace(expected)) return false;
        string left = Path.GetFullPath(candidate).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string right = Path.GetFullPath(expected).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return string.Equals(left, right, Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }
    static bool ValidRange(float value, float min, float max) => !float.IsNaN(value) && !float.IsInfinity(value) && value >= min && value <= max;
}

public sealed class RemoteStationBridge : MonoBehaviour
{
    [Serializable] public sealed class Heartbeat
    {
        public int process_id;
        public long process_started_ticks;
        public string updated_utc, state, session_id, error;
    }
    float next;
    void Update()
    {
        if (Time.realtimeSinceStartup < next) return;
        next = Time.realtimeSinceStartup + 0.5f;
        string directory = RemoteDrivingSession.StationDirectory;
        try
        {
            Directory.CreateDirectory(directory);
            string command = Path.Combine(directory, "command.json");
            if (RemoteDrivingSession.Request == null && File.Exists(command))
            {
                var request = JsonUtility.FromJson<RemoteLaunchRequest>(File.ReadAllText(command));
                Guid id;
                if (request != null && Guid.TryParseExact(request.session_id, "D", out id))
                {
                    string accepted = Path.Combine(directory, "accepted", id.ToString());
                    if (!File.Exists(accepted))
                    {
                        // A durable receipt prevents replay after scene reload or game crash.
                        Directory.CreateDirectory(Path.GetDirectoryName(accepted));
                        File.WriteAllText(accepted, DateTime.UtcNow.ToString("O"));
                        RemoteDrivingSession.Load(command);
                    }
                }
            }
            using (var process = System.Diagnostics.Process.GetCurrentProcess())
            {
                var beat = new Heartbeat { process_id = process.Id, process_started_ticks = process.StartTime.ToUniversalTime().Ticks,
                    updated_utc = DateTime.UtcNow.ToString("O"), session_id = RemoteDrivingSession.Request != null ? RemoteDrivingSession.Request.session_id : "",
                    state = RemoteDrivingSession.Request == null ? "waiting" : "running", error = RemoteDrivingSession.Error ?? "" };
                string target = Path.Combine(directory, "game.json");
                File.WriteAllText(target + ".tmp", JsonUtility.ToJson(beat));
                if (File.Exists(target)) File.Replace(target + ".tmp", target, null); else File.Move(target + ".tmp", target);
            }
        }
        catch (Exception exception) { Debug.LogWarning("İstasyon bağlantısı: " + exception.Message); }
    }
}
