using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VehicleBehaviour;

/// <summary>Play Mode smoke test using the real car/avatar and scenario. The test moves the car along the authored route;
/// it checks encounter lifecycle and scoring, not wheel/steering physics.</summary>
public static class CityChapterPlayValidation
{
    const string SessionKey = "BUP.CityChapter.PlayValidation";
    static bool spawned, screenshotRequested, winterScreenshot;
    static float driveDistance, previousTime = -1f;
    static FiveEventDrivingScenario scenario;
    static WheelVehicle car;
    static Rigidbody body;
    static string mode;
    static float deadline;
    static readonly BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;

    public static void RunSafe() { Begin("safe"); }
    public static void RunDistracted() { Begin("distracted"); }
    public static void RunEarlyYield() { Begin("early_yield"); }
    static void Begin(string selectedMode)
    {
        Directory.CreateDirectory("Logs/CityReview");
        EditorSceneManager.OpenScene("Assets/_Scenes/StartScene.unity");
        var manager = UnityEngine.Object.FindObjectOfType<NetworkingManager>();
        manager.RunTrialSequenceAutomatically = false;
        manager.hideGui = true;
        var city = EditorSceneManager.OpenScene("Assets/_Scenes/MainScene.unity", OpenSceneMode.Additive);
        SceneManager.SetActiveScene(city);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ExperimentDefinitions/FiveEventDrivingCourse.prefab");
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        foreach (var ai in instance.GetComponentsInChildren<AIPedestrian>(true)) ai.enabled = false;
        foreach (var tracker in instance.GetComponentsInChildren<UnityStandardAssets.Utility.WaypointProgressTracker>(true)) tracker.enabled = false;
        SessionState.SetString(SessionKey, selectedMode);
        SessionState.SetFloat(SessionKey + ".deadline", (float)EditorApplication.timeSinceStartup + 150f);
        EditorApplication.isPlaying = true;
    }
    [InitializeOnLoadMethod]
    static void ResumeAfterReload()
    {
        mode = SessionState.GetString(SessionKey, "");
        if (mode.Length == 0) return;
        deadline = SessionState.GetFloat(SessionKey + ".deadline", 0f);
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
    }
    static object Read(string name) { return typeof(FiveEventDrivingScenario).GetField(name, Flags).GetValue(scenario); }
    static void Tick()
    {
        if (!EditorApplication.isPlaying) return;
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new Exception("Play Mode chapter test timed out.");
            if (scenario == null) scenario = UnityEngine.Object.FindObjectOfType<FiveEventDrivingScenario>();
            var manager = NetworkingManager.Instance;
            if (scenario == null || manager == null || manager.PlayerSystem == null) return;
            if (!spawned)
            {
                var experiment = scenario.GetComponent<ExperimentDefinition>();
                var role = experiment.Roles[0];
                manager.PlayerSystem.PlayerInputMode = PlayerSystem.InputMode.Flat;
                manager.PlayerSystem.SpawnLocalPlayer(role.SpawnPoint, 0, role);
                car = manager.PlayerSystem.LocalPlayer.GetComponentInChildren<WheelVehicle>();
                car.IsPlayer = false;
                car.enabled = false;
                body = car.GetComponent<Rigidbody>();
                body.useGravity = false;
                body.detectCollisions = false;
                foreach (var wheel in car.GetComponentsInChildren<WheelCollider>()) wheel.enabled = false;
                Time.timeScale = 6f;
                spawned = true;
                return;
            }
            if (scenario.Layout == null || !(bool)Read("ready")) return;
            if ((bool)Read("finished"))
            {
                string failure = (string)Read("failure");
                if (failure.Length > 0) throw new Exception("Chapter aborted: " + failure);
                var results = (IList)Read("results");
                if (results.Count != 6) throw new Exception("Expected six completed encounters, got " + results.Count);
                if (mode == "safe" && !winterScreenshot)
                    throw new Exception("Winter cockpit camera could not render the depth fog.");
                int passes = 0;
                foreach (var result in results)
                    if ((bool)result.GetType().GetField("passed").GetValue(result)) passes++;
                if (passes != (mode == "distracted" ? 5 : 6)) throw new Exception("Unexpected score: " + passes + "/6, mode=" + mode);
                string output = "PASS: " + mode + " Play Mode drive; 6 ordered events; " + passes + "/6 passed; finish-line crossing completes chapter.\nCSV: " + Read("filePath");
                File.WriteAllText("Logs/CityReview/play_" + mode + ".txt", output);
                Debug.Log("CITY_CHAPTER_PLAY_PASSED " + output);
                Finish(0);
                return;
            }
            int stage = (int)Read("stage");
            float delta = previousTime < 0f ? 0f : Mathf.Min(0.5f, Time.time - previousTime);
            previousTime = Time.time;
            float speed = 20f / 3.6f;
            if (stage < scenario.Layout.Events.Count)
            {
                var item = scenario.Layout.Events[stage];
                if (mode == "distracted" && item.ScenarioId == 5 && (bool)Read("notified"))
                    typeof(FiveEventDrivingScenario).GetField("phoneOpened", Flags).SetValue(scenario, true);
                float yieldDistance = mode == "early_yield" && item.ScenarioId != CityDrivingRoute.WinterScenarioId ? 38f : 18f;
                if (stage > 0 && item.Distance - driveDistance < yieldDistance)
                {
                    Vector3 actor = scenario.PedestrianActors[stage].position;
                    float side = Vector3.Dot(actor - item.Center, item.Right);
                    if (side > 0f && ((bool)Read("released") || mode == "early_yield")) speed = 0f;
                    else if (mode == "early_yield" && item.ScenarioId != CityDrivingRoute.WinterScenarioId && (bool)Read("released")) speed = 40f / 3.6f;
                }
                if (!winterScreenshot && mode == "safe" && item.ScenarioId == CityDrivingRoute.WinterScenarioId &&
                    item.Distance - driveDistance < 19f)
                {
                    var fog = UnityEngine.Object.FindObjectOfType<WinterCameraFog>();
                    if (fog != null)
                    {
                        CaptureWinterView(fog.GetComponent<Camera>());
                        winterScreenshot = true;
                    }
                }
                if (!screenshotRequested && stage == 1 && (bool)Read("released"))
                {
                    ScreenCapture.CaptureScreenshot("Logs/CityReview/play_hud.png");
                    screenshotRequested = true;
                }
            }
            driveDistance = Mathf.Min(scenario.Layout.Length, driveDistance + speed * delta);
            // Keep moving through the finish; stopping/parking is not required.
            Vector3 forward;
            Vector3 position = scenario.Layout.Sample(driveDistance, out forward);
            body.position = position + Vector3.up * 0.23f;
            body.rotation = Quaternion.LookRotation(forward);
            body.velocity = forward * speed;
            car.breaking = speed < 0.01f ? 1f : 0f;
            // Reaching the final point cannot finish an encounter sequence early.
            if (stage < scenario.Layout.Events.Count && (string)Read("status") == "GÖREV TAMAMLANDI") throw new Exception("Premature completion.");
        }
        catch (Exception exception)
        {
            File.WriteAllText("Logs/CityReview/play_" + mode + "_failure.txt", exception.ToString());
            Debug.LogException(exception);
            Finish(1);
        }
    }
    static void CaptureWinterView(Camera camera)
    {
        if ((camera.depthTextureMode & DepthTextureMode.Depth) == 0)
            throw new Exception("The winter cockpit camera has no depth buffer.");
        var previousTarget = camera.targetTexture;
        var previousActive = RenderTexture.active;
        var target = RenderTexture.GetTemporary(960, 540, 24);
        var image = new Texture2D(960, 540, TextureFormat.RGB24, false);
        try
        {
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, 960, 540), 0, 0);
            image.Apply();
            File.WriteAllBytes("Logs/CityReview/winter_cockpit.png", image.EncodeToPNG());
        }
        finally
        {
            camera.targetTexture = previousTarget;
            RenderTexture.active = previousActive;
            RenderTexture.ReleaseTemporary(target);
            UnityEngine.Object.Destroy(image);
        }
    }

    static void Finish(int code)
    {
        string stale = "Logs/CityReview/play_" + mode + (code == 0 ? "_failure.txt" : ".txt");
        if (File.Exists(stale)) File.Delete(stale);
        SessionState.EraseString(SessionKey);
        EditorApplication.update -= Tick;
        Time.timeScale = 1f;
        EditorApplication.Exit(code);
    }
}
