using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Real Unity scenes and recorder; in-memory HTTP substitute, never a live DB mutation.</summary>
public static class CloudQueuePlayValidation
{
    const string Key = "BUP.CloudQueuePlayValidation";
    [Serializable] sealed class Entry
    {
        public string id = Guid.NewGuid().ToString(), status = "bekliyor", participant_code = "LOCAL_CLOUD_TEST", scenario_key = "five_event_city_v1", token;
        public DrivingExperimentSettings configuration = new DrivingExperimentSettings();
        public ObservationSession result;
    }
    [Serializable] sealed class Payload { public string id, claim_token; public ObservationSession result; }
    [Serializable] sealed class Envelope { public Payload p_payload; }
    static Entry[] entries;
    static HashSet<string> ended;
    static double deadline;
    static int finishCalls;
    static bool dropped;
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
        entries = new[] { new Entry(), new Entry() };
        entries[0].configuration = new DrivingExperimentSettings { same_direction_cars = 1, oncoming_cars = 2, traffic_speed_kmh = 22, speed_limit_kmh = 43 };
        entries[1].configuration = new DrivingExperimentSettings { same_direction_cars = 2, oncoming_cars = 3, traffic_speed_kmh = 25, speed_limit_kmh = 47 };
        ended = new HashSet<string>(); deadline = EditorApplication.timeSinceStartup + 180;
        CloudSimulationRunner.EditorStorageRoot = Path.GetFullPath(Path.Combine("Logs", "CloudGameTest_" + Guid.NewGuid().ToString("N")));
        CloudSimulationRunner.EditorTransport = Transport;
        EditorApplication.update += Tick;
    }
    static string Transport(string action, string json)
    {
        var payload = JsonUtility.FromJson<Envelope>(json).p_payload;
        if (action == "claim")
        {
            foreach (var item in entries) if (item.token == payload.claim_token) return JsonUtility.ToJson(item);
            foreach (var item in entries) if (item.status == "bekliyor") { item.token = payload.claim_token; item.status = "oynaniyor"; return JsonUtility.ToJson(item); }
            return "{}";
        }
        var entry = Array.Find(entries, x => x.id == payload.id);
        if (entry == null || entry.token != payload.claim_token) throw new Exception("Wrong claim token.");
        if (action == "pulse") return JsonUtility.ToJson(entry);
        if (action != "finish" || payload.result == null || payload.result.session_id != entry.id || payload.result.samples.Count == 0) throw new Exception("Missing final telemetry.");
        finishCalls++;
        if (entry.result != null && JsonUtility.ToJson(entry.result) != JsonUtility.ToJson(payload.result)) throw new Exception("Retry changed result.");
        entry.result = payload.result; entry.status = entry.result.status == "completed" ? "tamamlandi" : "kesildi";
        if (!dropped) { dropped = true; throw new IOException("Lost acknowledgement after commit."); }
        return JsonUtility.ToJson(entry);
    }
    static void Tick()
    {
        if (!EditorApplication.isPlaying) return;
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new Exception("Cloud queue play test timed out: " + CloudSimulationRunner.StatusMessage);
            if (entries[0].result != null && entries[1].result != null && finishCalls >= 3 && RemoteDrivingSession.Request == null)
            { Finish("PASS: real Unity queue consumer, two different configurations, separate scene/driver/telemetry sessions, automatic completion + interruption return, result upload retry after lost acknowledgement, one result per job. Mock HTTP only; live database unchanged.", 0); return; }
            var request = RemoteDrivingSession.Request;
            if (request == null || ended.Contains(request.session_id) || NetworkingManager.Instance == null) return;
            string path = Path.Combine(request.output_directory, request.session_id + ".partial.json");
            if (!File.Exists(path)) return;
            var document = JsonUtility.FromJson<ObservationSession>(File.ReadAllText(path));
            if (document.samples.Count == 0) return;
            var expected = Array.Find(entries, x => x.id == request.session_id);
            if (document.speed_limit_kmh != expected.configuration.speed_limit_kmh) throw new Exception("Wrong speed limit.");
            var scenario = UnityEngine.Object.FindObjectOfType<FiveEventDrivingScenario>();
            var flags = BindingFlags.NonPublic | BindingFlags.Instance;
            if ((int)typeof(FiveEventDrivingScenario).GetField("trafficVehicleCount", flags).GetValue(scenario) != expected.configuration.same_direction_cars
                || (int)typeof(FiveEventDrivingScenario).GetField("oncomingVehicleCount", flags).GetValue(scenario) != expected.configuration.oncoming_cars
                || (float)typeof(FiveEventDrivingScenario).GetField("trafficSpeedKmh", flags).GetValue(scenario) != expected.configuration.traffic_speed_kmh)
                throw new Exception("Wrong traffic settings.");
            ended.Add(request.session_id);
            if (expected == entries[0]) typeof(FiveEventDrivingScenario).GetMethod("Complete", flags).Invoke(scenario, null);
            else NetworkingManager.Instance.ReturnToMainMenu();
        }
        catch (Exception exception) { Finish("FAIL: " + exception, 1); }
    }
    static void Finish(string message, int code)
    {
        File.WriteAllText("Logs/cloud-queue-play-test.txt", message);
        SessionState.SetBool(Key, false); EditorApplication.update -= Tick; EditorApplication.Exit(code);
    }
}
