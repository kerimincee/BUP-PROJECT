using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Actual queue/scene/controller/outbox path with mock HTTP; never creates a live participant.</summary>
public static class PedestrianQueuePlayValidation
{
    const string Key = "BUP.PedestrianQueuePlayValidation";
    [Serializable] sealed class Entry
    {
        public string id = Guid.NewGuid().ToString(), status = "bekliyor", participant_code = "LOCAL_PEDESTRIAN_TEST", scenario_key = "pedestrian_route_v1", token;
        public DrivingExperimentSettings configuration = new DrivingExperimentSettings { simulation_type = "pedestrian", same_direction_cars = 0, oncoming_cars = 0 };
        public ObservationSession result;
    }
    [Serializable] sealed class Payload { public string id, claim_token; public string[] supported_scenarios; public ObservationSession result; }
    [Serializable] sealed class Envelope { public Payload p_payload; }
    static Entry[] entries;
    static double deadline;
    static int finishCalls, previousFrame, previousStage;
    static float visibilityAt;
    static bool dropped, screenCaptured, signalCaptured;
    static readonly string Folder = "Logs/PedestrianReview";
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
        Directory.CreateDirectory(Folder);
        entries = new[] { new Entry(), new Entry() };
        entries[1].configuration.fast_vehicle_speed_kmh = 60;
        deadline = EditorApplication.timeSinceStartup + 180; previousStage = -1; previousFrame = -1;
        finishCalls = 0; visibilityAt = -1; dropped = screenCaptured = signalCaptured = false;
        CloudSimulationRunner.EditorStorageRoot = Path.GetFullPath(Path.Combine("Logs", "PedestrianCloudTest_" + Guid.NewGuid().ToString("N")));
        CloudSimulationRunner.EditorTransport = Transport;
        EditorApplication.update += Tick;
    }
    static string Transport(string action, string json)
    {
        var payload = JsonUtility.FromJson<Envelope>(json).p_payload;
        if (action == "claim")
        {
            if (payload.supported_scenarios == null || Array.IndexOf(payload.supported_scenarios, "pedestrian_route_v1") < 0) throw new Exception("Client omitted supported pedestrian scenario.");
            foreach (var entry in entries) if (entry.token == payload.claim_token) return JsonUtility.ToJson(entry);
            foreach (var entry in entries) if (entry.status == "bekliyor") { entry.token = payload.claim_token; entry.status = "oynaniyor"; return JsonUtility.ToJson(entry); }
            return "{}";
        }
        var item = Array.Find(entries, e => e.id == payload.id);
        if (item == null || item.token != payload.claim_token) throw new Exception("Wrong session claim.");
        if (action == "pulse") return "{}";
        if (action != "finish" || payload.result == null || payload.result.scenario_code != "pedestrian_route_v1" || payload.result.samples.Count == 0) throw new Exception("Missing pedestrian observations.");
        finishCalls++;
        if (item.result != null && JsonUtility.ToJson(item.result) != JsonUtility.ToJson(payload.result)) throw new Exception("Retry changed final result.");
        item.result = payload.result; item.status = payload.result.status == "completed" ? "tamamlandi" : "kesildi";
        if (!dropped) { dropped = true; throw new IOException("Lost acknowledgement after storing result."); }
        return "{}";
    }
    static void Tick()
    {
        if (!EditorApplication.isPlaying) return;
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new Exception("Pedestrian play validation timed out. " + CloudSimulationRunner.StatusMessage);
            if (entries[0].result != null && entries[1].result != null && finishCalls >= 3 && RemoteDrivingSession.Request == null)
            {
                var result = entries[0].result;
                if (result.status != "completed" || result.events.Count != PedestrianRouteScenario.CrossingCount) throw new Exception("Full pedestrian route did not finish with five encounters.");
                if (!result.events[0].passed || result.events[1].passed || !result.events[2].passed || !result.events[3].passed || !result.events[4].passed)
                    throw new Exception("Unexpected pedestrian outcomes: " + string.Join(" | ", result.events.ConvertAll(e => e.scenario_id + ": " + e.reason)));
                if (entries[1].result.status != "interrupted") throw new Exception("Interrupted pedestrian was marked completed.");
                Finish("PASS: real city scene, walking CharacterController, five sequential encounters, green wait, phone use during crossing, truck visibility stop and both camera directions, waiting for fast vehicle, separate interruption, two queue sessions, durable outbox and upload retry after lost acknowledgement. Mock HTTP only.", 0);
                return;
            }
            var request = RemoteDrivingSession.Request;
            var scenario = UnityEngine.Object.FindObjectOfType<PedestrianRouteScenario>();
            if (request == null || scenario == null || !scenario.Ready || scenario.Finished) return;
            if (UnityEngine.Object.FindObjectOfType<FiveEventDrivingScenario>() != null) throw new Exception("Driver scenario spawned in pedestrian mode.");
            if (request.session_id == entries[1].id)
            {
                scenario.TickCourse(0.1f); NetworkingManager.Instance.ReturnToMainMenu(); return;
            }
            scenario.enabled = false; // The test supplies walking and look input; all course geometry and measurements are real.
            if (Time.frameCount == previousFrame) return; previousFrame = Time.frameCount;
            Time.timeScale = 4;
            var controller = scenario.Player.GetComponent<CharacterController>();
            Transform roads = null;
            foreach (var t in UnityEngine.Object.FindObjectsOfType<Transform>()) if (t.name == "Roads" && t.parent != null && t.parent.name == "Streets") { roads = t; break; }
            Vector3 local = roads.InverseTransformPoint(scenario.Player.position);
            int stage = scenario.Stage;
            if (stage != previousStage) { previousStage = stage; visibilityAt = -1; scenario.SetPhone(stage == 1); }
            Vector3 goal = scenario.Target;
            bool hold = false;
            float[] xs = { -30, 0, 34.5f, 60, PedestrianRouteScenario.WinterCrossingX };
            if (stage < PedestrianRouteScenario.CrossingCount && scenario.Encounter != null)
            {
                var near = roads.TransformPoint(new Vector3(xs[stage], 0.12f, stage % 2 == 0 ? 130.55f : 119.25f));
                if (stage == 0 && !scenario.Green && Horizontal(near - scenario.Player.position).magnitude < 1.2f) hold = true;
                if (stage == 0 && hold && !signalCaptured)
                {
                    CaptureView(roads, new Vector3(-30, 1.75f, 130.55f), new Vector3(-32.3f, 2.2f, 118.65f), Folder + "/signal_view.png"); signalCaptured = true;
                }
                var car = GameObject.Find("PedestrianApproachingCar");
                bool passed = car != null && roads.InverseTransformPoint(car.transform.position).x > xs[stage] + 7;
                if (stage == 2 && local.z <= 125.7f && local.z >= 124.5f)
                {
                    if (visibilityAt < 0) visibilityAt = Time.time;
                    var measured = scenario.Encounter.Measurement;
                    hold = !measured.checked_left || !measured.checked_right || !measured.stopped_at_visibility_edge || !passed;
                    var camera = scenario.Player.GetComponentInChildren<Camera>();
                    camera.transform.rotation = roads.rotation * Quaternion.Euler(0, !measured.checked_left ? 270 : 90, 0);
                }
                if ((stage == 3 || stage == PedestrianRouteScenario.WinterStage) && !passed && Horizontal(near - scenario.Player.position).magnitude < 1.2f) hold = true;
                if (!screenCaptured && stage == 2 && visibilityAt > 0 && scenario.Encounter.Measurement.checked_left && scenario.Encounter.Measurement.checked_right)
                {
                    ValidateTruck(roads);
                    CaptureView(roads, new Vector3(34.5f, 1.75f, 130.55f), new Vector3(24, 1.7f, 127.5f), Folder + "/truck_view.png"); screenCaptured = true;
                }
            }
            Vector3 delta = Horizontal(goal - scenario.Player.position);
            if (!hold && delta.magnitude > 0.01f)
            {
                Vector3 motion = Vector3.ClampMagnitude(delta, request.configuration.pedestrian_speed_mps * Time.deltaTime);
                controller.Move(motion + Vector3.down * Time.deltaTime * 2);
                if (stage != 2 || visibilityAt < 0) scenario.Player.rotation = Quaternion.LookRotation(delta);
            }
            else controller.Move(Vector3.down * Time.deltaTime * 2);
            scenario.TickCourse(Time.deltaTime);
            if (scenario.Finished) { scenario.enabled = true; Time.timeScale = 1; }
        }
        catch (Exception e) { Finish("FAIL: " + e, 1); }
    }
    static Vector3 Horizontal(Vector3 value) { value.y = 0; return value; }
    static void ValidateTruck(Transform roads)
    {
        Vector3 approach = roads.TransformPoint(new Vector3(34.5f, 1.75f, 130.55f));
        Vector3 visible = roads.TransformPoint(new Vector3(34.5f, 1.75f, 125.6f));
        Vector3 target = roads.TransformPoint(new Vector3(10, 1.75f, 122.65f));
        bool blocked = false, clear = true;
        foreach (var hit in Physics.RaycastAll(approach, (target - approach).normalized, Vector3.Distance(approach, target))) if (hit.collider.name == "PedestrianParkedTruck") blocked = true;
        foreach (var hit in Physics.RaycastAll(visible, (target - visible).normalized, Vector3.Distance(visible, target))) if (hit.collider.name == "PedestrianParkedTruck") clear = false;
        if (!blocked || !clear) throw new Exception("Truck must occlude curb approach and clear the visibility edge.");
        File.WriteAllText(Folder + "/truck-visibility.txt", "PASS: truck blocks approaching pedestrian's view of the traffic lane; road becomes visible at the observation edge. Cargo body matches the occluder height.");
    }
    static void CaptureView(Transform roads, Vector3 eye, Vector3 aim, string path)
    {
        var root = new GameObject("PedestrianValidationCamera"); var camera = root.AddComponent<Camera>();
        root.transform.position = roads.TransformPoint(eye); root.transform.LookAt(roads.TransformPoint(aim));
        Capture(camera, path); UnityEngine.Object.DestroyImmediate(root);
    }
    static void Capture(Camera camera, string path)
    {
        var rt = new RenderTexture(1280, 720, 24); camera.targetTexture = rt; camera.Render();
        RenderTexture.active = rt; var texture = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        texture.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); texture.Apply(); File.WriteAllBytes(path, texture.EncodeToPNG());
        camera.targetTexture = null; RenderTexture.active = null; UnityEngine.Object.DestroyImmediate(texture); UnityEngine.Object.DestroyImmediate(rt);
    }
    static void Finish(string message, int code)
    {
        File.WriteAllText(Folder + "/play-validation.txt", message);
        Debug.Log(message); SessionState.SetBool(Key, false); EditorApplication.update -= Tick;
        CloudSimulationRunner.EditorTransport = null; Time.timeScale = 1;
        EditorApplication.Exit(code);
    }
}
