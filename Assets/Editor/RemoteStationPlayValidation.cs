using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Real host/scene/recorder smoke test, without cloud writes or synthetic driving.</summary>
public static class RemoteStationPlayValidation
{
    const string Key = "BUP.RemoteStationValidation";
    static string session, output;
    static int round;
    static bool stopping;
    static double deadline;

    public static void Run()
    {
        SessionState.SetBool(Key, true);
        EditorSceneManager.OpenScene("Assets/_Scenes/StartScene.unity");
        EditorApplication.isPlaying = true;
    }

    [InitializeOnLoadMethod]
    static void Resume()
    {
        if (!SessionState.GetBool(Key, false)) return;
        deadline = EditorApplication.timeSinceStartup + 180;
        EditorApplication.update += Tick;
    }

    static void Tick()
    {
        if (!EditorApplication.isPlaying) return;
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new Exception("Remote station play validation timed out.");
            if (!RemoteDrivingSession.Persistent || (!stopping && NetworkingManager.Instance == null)) return;
            if (session == null)
            {
                if (RemoteDrivingSession.Request != null) return;
                session = Guid.NewGuid().ToString();
                output = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BUP", "Station", "Outbox", session);
                var request = new RemoteLaunchRequest { session_id = session, participant_code = "LOCAL_SMOKE_ONLY",
                    output_directory = output, configuration = new DrivingExperimentSettings { same_direction_cars = round + 1, oncoming_cars = round + 2, traffic_speed_kmh = 20 + round, speed_limit_kmh = 40 + round } };
                Directory.CreateDirectory(RemoteDrivingSession.StationDirectory);
                string target = Path.Combine(RemoteDrivingSession.StationDirectory, "command.json");
                File.WriteAllText(target + ".tmp", JsonUtility.ToJson(request));
                if (File.Exists(target)) File.Replace(target + ".tmp", target, null); else File.Move(target + ".tmp", target);
            }
            string partial = Path.Combine(output, session + ".partial.json");
            if (!stopping && File.Exists(partial))
            {
                var data = JsonUtility.FromJson<ObservationSession>(File.ReadAllText(partial));
                if (data.samples.Count == 0) return;
                if (Math.Abs(data.speed_limit_kmh - (40 + round)) > 0.1f) throw new Exception("Speed setting not applied.");
                var scenario = UnityEngine.Object.FindObjectOfType<FiveEventDrivingScenario>();
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                if ((int)typeof(FiveEventDrivingScenario).GetField("trafficVehicleCount", flags).GetValue(scenario) != round + 1
                    || (int)typeof(FiveEventDrivingScenario).GetField("oncomingVehicleCount", flags).GetValue(scenario) != round + 2)
                    throw new Exception("Traffic counts not applied.");
                stopping = true;
                // Exercise automatic completion return, then manual interruption return.
                if (round == 0) typeof(FiveEventDrivingScenario).GetMethod("Complete", flags).Invoke(scenario, null);
                else NetworkingManager.Instance.ReturnToMainMenu();
            }
            if (stopping && RemoteDrivingSession.Request == null)
            {
                string ready = Path.Combine(output, session + ".ready.json");
                if (!File.Exists(ready)) return;
                var data = JsonUtility.FromJson<ObservationSession>(File.ReadAllText(ready));
                if (data.status != (round == 0 ? "completed" : "interrupted") || data.session_id != session) throw new Exception("Session not finalized.");
                round++; session = null; stopping = false;
                if (round == 2) Finish("PASS: two actual Unity host/scene/driver sessions, independent ids, applied speed/traffic settings, sampled telemetry, invoked completion and manual interruption finalized, return to waiting room. Driving/scoring not tested.", 0);
            }
        }
        catch (Exception exception) { Finish("FAIL: " + exception, 1); }
    }

    static void Finish(string message, int exit)
    {
        Directory.CreateDirectory("Logs"); File.WriteAllText("Logs/remote-station-play-test.txt", message);
        SessionState.SetBool(Key, false); EditorApplication.update -= Tick;
        EditorApplication.Exit(exit);
    }
}
