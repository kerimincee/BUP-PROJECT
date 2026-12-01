using System;
using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>Computer-independent queue consumer. Credentials never include a service-role key.</summary>
public sealed class CloudSimulationRunner : MonoBehaviour
{
#if UNITY_EDITOR
    public static Func<string, string, string> EditorTransport;
    public static string EditorStorageRoot;
#endif
    public static string StorageRoot
    {
        get
        {
#if UNITY_EDITOR
            if (!string.IsNullOrEmpty(EditorStorageRoot)) return EditorStorageRoot;
#endif
            return Application.persistentDataPath;
        }
    }
    [Serializable] public sealed class Connection { public string supabase_url, publishable_key, workspace_key; }
    [Serializable] sealed class State
    {
        public string claim_token = Guid.NewGuid().ToString();
        public bool has_request;
        public RemoteLaunchRequest request;
    }
    [Serializable] sealed class Payload { public string id = "", claim_token = ""; public ObservationSession result;
        public string[] supported_scenarios = { "five_event_city_v1", "pedestrian_route_v1" }; }
    [Serializable] sealed class Envelope { public string p_key, p_action; public Payload p_payload; }
    [Serializable] sealed class Reply
    {
        public string id, status, participant_code, scenario_key;
        public DrivingExperimentSettings configuration;
    }
    public static string StatusMessage { get; private set; } = "Veritabanına bağlanılıyor…";
    Connection connection;
    State state;
    string statePath;
    FileStream processLock;
    bool success;
    string response;

    public void Configure(string json)
    {
        try
        {
            connection = JsonUtility.FromJson<Connection>(json);
            Uri uri;
            if (connection == null || !Uri.TryCreate(connection.supabase_url, UriKind.Absolute, out uri) || uri.Scheme != "https"
                || uri.UserInfo.Length > 0 || !connection.publishable_key.StartsWith("sb_publishable_") || connection.workspace_key.Length < 32)
                throw new InvalidDataException("Oyun bağlantı ayarları geçersiz.");
            string directory = Path.Combine(StorageRoot, "CloudSync"); Directory.CreateDirectory(directory);
            processLock = new FileStream(Path.Combine(directory, "game.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            statePath = Path.Combine(directory, "state.json");
            state = RestoreState(File.Exists(statePath) ? File.ReadAllText(statePath) : JsonUtility.ToJson(new State()));
            SaveState();
            // A previous process may have closed between claim, scene load and final upload.
            if (state.has_request) RecoverInterrupted();
            StartCoroutine(Listen());
        }
        catch (Exception exception) { StatusMessage = "Kuyruk başlatılamadı: " + exception.Message; Debug.LogError(StatusMessage); }
    }
    IEnumerator Listen()
    {
        while (true)
        {
            if (!state.has_request && RemoteDrivingSession.Request == null)
            {
                StatusMessage = "Simülasyonun başlatılması bekleniyor…";
                yield return Call("claim", new Payload { claim_token = state.claim_token });
                if (success)
                {
                    try
                    {
                        var job = JsonUtility.FromJson<Reply>(response);
                        if (job != null && !string.IsNullOrEmpty(job.id))
                        {
                            if (job.status == "oynaniyor") Accept(job);
                            else { state = new State(); SaveState(); }
                        }
                    }
                    catch (Exception exception) { StatusMessage = "Başlatma kaydı korunuyor: " + exception.Message; }
                }
            }
            else if (state.has_request)
            {
                var document = ReadFinal();
                if (document != null)
                {
                    StatusMessage = "Sürüş bitti. Sonuçlar veritabanına gönderiliyor…";
                    yield return Call("finish", new Payload { id = state.request.session_id, claim_token = state.claim_token, result = document });
                    if (success)
                    {
                        try { state = new State(); SaveState(); StatusMessage = "Veriler kaydedildi. Yeni simülasyon bekleniyor…"; }
                        catch (Exception exception) { StatusMessage = "Gönderim onayı yerelde saklanamadı: " + exception.Message; }
                    }
                }
                else
                {
                    yield return Call("pulse", new Payload { id = state.request.session_id, claim_token = state.claim_token });
                }
            }
            yield return new WaitForSecondsRealtime(3f);
        }
    }
    void Accept(Reply job)
    {
        Guid id;
        if (!Guid.TryParseExact(job.id, "D", out id) || job.configuration == null || job.scenario_key != job.configuration.ScenarioKey)
            throw new InvalidDataException("Desteklenmeyen simülasyon kaydı.");
        var request = new RemoteLaunchRequest { session_id = job.id, participant_code = job.participant_code,
            scenario_key = job.scenario_key, configuration = job.configuration,
            output_directory = Path.GetFullPath(Path.Combine(StorageRoot, "CloudOutbox", id.ToString())) };
        state.request = request;
        state.has_request = true;
        SaveState(); // Persist before any scene can start; recovery never repeats a drive.
        Directory.CreateDirectory(request.output_directory);
        string path = Path.Combine(request.output_directory, "launch.json"); AtomicWrite(path, JsonUtility.ToJson(request));
        if (!RemoteDrivingSession.Load(path)) RecoverInterrupted();
        else StatusMessage = "Simülasyon hazırlanıyor…";
    }
    ObservationSession ReadFinal()
    {
        try
        {
            string path = Path.Combine(state.request.output_directory, state.request.session_id + ".ready.json");
            if (!File.Exists(path)) return null;
            var document = JsonUtility.FromJson<ObservationSession>(File.ReadAllText(path));
            if (document == null || document.session_id != state.request.session_id || document.status == "in_progress")
                throw new InvalidDataException("Sonuç dosyası oturumla uyuşmuyor.");
            return document;
        }
        catch (Exception exception) { StatusMessage = "Yerel kayıt korunuyor: " + exception.Message; return null; }
    }
    void RecoverInterrupted()
    {
        var request = state.request;
        Directory.CreateDirectory(request.output_directory);
        string ready = Path.Combine(request.output_directory, request.session_id + ".ready.json");
        if (File.Exists(ready)) return;
        string partial = Path.Combine(request.output_directory, request.session_id + ".partial.json");
        var document = File.Exists(partial) ? JsonUtility.FromJson<ObservationSession>(File.ReadAllText(partial)) : new ObservationSession
        {
            session_id = request.session_id, participant_code = request.participant_code, started_utc = DateTime.UtcNow.ToString("O"),
            speed_limit_kmh = request.configuration.speed_limit_kmh, scenario_code = request.scenario_key
        };
        if (document == null || document.session_id != request.session_id) throw new InvalidDataException("Yerel kayıt uyuşmuyor.");
        document.status = "interrupted"; document.ended_utc = DateTime.UtcNow.ToString("O");
        document.end_reason = "Oyun kapanmış veya başlatma tamamlanamamış. Son yerel kontrol noktası korundu.";
        AtomicWrite(ready, JsonUtility.ToJson(document));
    }
    IEnumerator Call(string action, Payload payload)
    {
        success = false; response = null;
        string json = JsonUtility.ToJson(new Envelope { p_key = connection.workspace_key, p_action = action, p_payload = payload });
#if UNITY_EDITOR
        if (EditorTransport != null)
        {
            try { response = EditorTransport(action, json); success = true; }
            catch (Exception) { StatusMessage = "Test bağlantısı yeniden denenecek."; }
            yield break;
        }
#endif
        using (var request = new UnityWebRequest(connection.supabase_url.TrimEnd('/') + "/rest/v1/rpc/bup_queue", "POST"))
        {
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json)); request.downloadHandler = new DownloadHandlerBuffer();
            request.timeout = 20; request.SetRequestHeader("Content-Type", "application/json"); request.SetRequestHeader("apikey", connection.publishable_key);
            yield return request.SendWebRequest();
            success = request.result == UnityWebRequest.Result.Success;
            if (success) response = request.downloadHandler.text;
            else StatusMessage = request.responseCode == 404 ? "Simülasyon kuyruğu veritabanında henüz etkinleştirilmedi." : "Veritabanı bağlantısı bekleniyor. Yerel kayıtlar korunuyor; yeniden denenecek.";
        }
    }
    void SaveState() { AtomicWrite(statePath, JsonUtility.ToJson(state)); }
    static State RestoreState(string json)
    {
        var value = JsonUtility.FromJson<State>(json);
        Guid token, session;
        if (value == null || !Guid.TryParseExact(value.claim_token, "D", out token)) throw new InvalidDataException("Yerel kuyruk günlüğü okunamadı; dosyalar korunuyor.");
        // JsonUtility materializes null custom-class fields as empty objects on reload.
        bool validRequest = value.request != null && Guid.TryParseExact(value.request.session_id, "D", out session);
        if (value.has_request && !validRequest) throw new InvalidDataException("Yerel oturum kimliği geçersiz; dosyalar korunuyor.");
        value.has_request = validRequest; // Also migrates genuine old requests.
        if (!validRequest) value.request = null;
        return value;
    }
    static void AtomicWrite(string path, string text)
    {
        File.WriteAllText(path + ".tmp", text, new UTF8Encoding(false));
        if (File.Exists(path)) File.Replace(path + ".tmp", path, null); else File.Move(path + ".tmp", path);
    }
    void OnDestroy() { if (processLock != null) processLock.Dispose(); }
}
