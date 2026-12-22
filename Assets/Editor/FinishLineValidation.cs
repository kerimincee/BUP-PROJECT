using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class FinishLineValidation
{
    [MenuItem("BUP/Validate/Finish line")]
    public static void Run()
    {
        var roads = new GameObject("FinishLineValidation");
        int checks = 0;
        try
        {
            foreach (float rotation in new[] { 0f, 37f, 180f })
            {
                roads.transform.SetPositionAndRotation(new Vector3(20, 0, -30), Quaternion.Euler(0, rotation, 0));
                var route = CityDrivingRoute.Create(roads.transform);
                Vector3 f = route.FinishForward, r = Vector3.Cross(Vector3.up, f), end = route.Finish;
                void Check(bool condition, string name)
                { if (!condition) throw new Exception("Finish line: " + name + " at rotation " + rotation); checks++; }
                Check(route.CrossedFinishLine(end - f * 3, end), "touching the line completes");
                Check(route.CrossedFinishLine(end - f * 20, end + f * 20), "fast swept crossing");
                Check(!route.CrossedFinishLine(end + f, end - f), "reverse crossing rejected");
                Check(!route.CrossedFinishLine(end - f * 4, end - f), "approach does not complete");
                Check(!route.CrossedFinishLine(end + f, end + f * 2), "already beyond rejected");
                Check(!route.CrossedFinishLine(end - f + r * 4, end + f + r * 4), "beside the lane rejected");
                Check(!route.CrossedFinishLine(end - f + Vector3.up * 5, end + f + Vector3.up * 5), "above gate rejected");
                Check(route.CrossedFinishLine(end - f + r * 2, end + f + r * 2), "lane edge accepted");
                Vector3 localEnd = roads.transform.InverseTransformPoint(end);
                Check(Mathf.Abs(localEnd.z - (124.97f - CityDrivingRoute.LaneOffset)) < 0.01f, "finish stays in the northern lane");
                Check(Vector3.Dot(f, roads.transform.right) > 0.99f, "finish is on the straight after the turn");
                Check(route.Events[route.Events.Count - 1].Distance < route.Length - 10, "last encounter precedes finish");
            }
            Directory.CreateDirectory("Logs/CityReview");
            File.WriteAllText("Logs/CityReview/finish_line.txt", "PASS: " + checks + " finish-line crossing and route checks.");
            Debug.Log("FINISH_LINE_VALIDATION_PASS: " + checks);
        }
        finally { UnityEngine.Object.DestroyImmediate(roads); }
    }
    public static void ValidateWinterRelease()
    {
        Run();
        EditorSceneManager.OpenScene("Assets/_Scenes/MainScene.unity");
        var roads = GameObject.Find("Streets/Roads");
        if (roads == null)
            foreach (var candidate in UnityEngine.Object.FindObjectsOfType<Transform>())
                if (candidate.name == "Roads" && candidate.parent != null && candidate.parent.name == "Streets")
                { roads = candidate.gameObject; break; }
        if (roads == null) throw new Exception("Winter route road transform missing.");
        Physics.SyncTransforms();
        var route = CityDrivingRoute.Create(roads.transform);
        var winter = route.Events[route.Events.Count - 1];
        if (route.Events.Count != 6 || winter.ScenarioId != CityDrivingRoute.WinterScenarioId)
            throw new Exception("Expected the winter stage as driving encounter six.");
        float start = route.Events[route.Events.Count - 2].Distance;
        for (float s = start; s <= route.Length + 18f; s += 1f)
        {
            Vector3 point = route.Sample(s, out Vector3 forward);
            point += forward * Mathf.Max(0f, s - route.Length);
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            foreach (float offset in new[] { -1.25f, 0f, 1.25f })
            {
                Vector3 sample = point + right * offset;
                if (!Physics.Raycast(sample + Vector3.up * 2f, Vector3.down, out var hit, 5f, ~0, QueryTriggerInteraction.Ignore) ||
                    Mathf.Abs(hit.point.y - sample.y) > 0.25f ||
                    FiveEventScenarioTools.SurfaceMaterial(hit).IndexOf("pavement", StringComparison.OrdinalIgnoreCase) >= 0)
                    throw new Exception("Winter lane or traffic exit is outside the asphalt at " + s + " m: " +
                        roads.transform.InverseTransformPoint(sample) + " lateral " + offset + " surface " +
                        (hit.collider != null ? FiveEventScenarioTools.SurfaceMaterial(hit) : "none"));
            }
        }
        foreach (string name in new[] { "WinterDepthFog", "WinterRoadSnow" })
        {
            var shader = Resources.Load<Shader>(name);
            if (shader == null || ShaderUtil.ShaderHasError(shader))
                throw new Exception("Missing or broken winter shader: " + name);
        }

        var pedestrian = new PedestrianEncounterTracker(PedestrianRouteScenario.WinterStage);
        var frame = new PedestrianEncounterTracker.Frame { time_s = 10f, delta_s = 1f, progress_m = -1f, vehicle_visible = true };
        pedestrian.Tick(frame);
        frame.time_s = 11f;
        frame.looking_at_vehicle = true;
        pedestrian.Tick(frame);
        frame.vehicle_passed = true;
        frame.progress_m = 0f;
        pedestrian.Tick(frame);
        frame.progress_m = 8.4f;
        pedestrian.Tick(frame);
        if (!pedestrian.Result().passed || !pedestrian.WaitedForVehicle || pedestrian.Measurement.first_vehicle_look_s != 1f)
            throw new Exception("Winter pedestrian wait and camera measurements did not pass.");

        var unsafeEntry = new PedestrianEncounterTracker(PedestrianRouteScenario.WinterStage);
        frame.vehicle_passed = false;
        frame.vehicle_ttc_s = 1f;
        frame.progress_m = 0f;
        unsafeEntry.Tick(frame);
        frame.progress_m = 8.4f;
        unsafeEntry.Tick(frame);
        if (!unsafeEntry.UnsafeGap || unsafeEntry.Result().passed)
            throw new Exception("Risky winter crossing was not detected.");
        Debug.Log("WINTER_STAGE_VALIDATION_PASS: six driving events, surveyed route, safe wait and camera timing, unsafe entry.");
        RemoteStationBuild.RunPedestrianRelease();
    }

    public static void ValidateAndBuild() { Run(); RemoteStationBuild.Run(); }
}
