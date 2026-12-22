using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Reproducible placement checks and camera previews; never saves or edits MainScene.</summary>
public static class FiveEventScenarioTools
{
    const string PrefabPath = "Assets/ExperimentDefinitions/FiveEventDrivingCourse.prefab";
    static readonly string Folder = "Logs/CityReview";

    public static void InspectCity() { ReviewChapter(); }

    [MenuItem("BUP/Şehir Bölümü/Yerleşimi Önizle ve Kontrol Et")]
    public static void ReviewInteractive()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("Önizleme için önce Play Mode'u durdurun."); return; }
        if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) ReviewChapter();
    }

    public static void ReviewChapter()
    {
        EditorSceneManager.OpenScene("Assets/_Scenes/MainScene.unity");
        Directory.CreateDirectory(Folder);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        var scenario = instance.GetComponent<FiveEventDrivingScenario>();
        if (!scenario.PrepareCityWorld()) throw new Exception("City chapter could not initialize.");
        var route = scenario.Layout;
        var report = new StringBuilder();
        report.AppendLine("Route length: " + route.Length.ToString("F1") + " m");
        var actors = scenario.PedestrianActors;
        Vector3 startDirection;
        var startPoint = route.Sample(0f, out startDirection);
        Render(startPoint + Vector3.up * 1.6f, Quaternion.LookRotation(startDirection), 0f, 1280, 720, "chapter_start.png");
        float previous = 0f;
        foreach (var item in route.Events)
        {
            float minimumGap = item.ScenarioId == CityDrivingRoute.WinterScenarioId ? 40f : 90f;
            if (item.Distance < previous + (previous > 0f ? minimumGap : 0f)) throw new Exception("Events are too close: " + item.Title);
            previous = item.Distance;
            report.AppendLine(item.Title + " @ " + item.Distance.ToString("F1") + " m | " + item.Center.ToString("F2"));
        }
        float worstDrift = 0f;
        for (float s = 0f; s <= route.Length; s += 2f)
        {
            Vector3 direction;
            Vector3 point = route.Sample(s, out direction);
            float lateral;
            float projected = route.Project(point, Mathf.Max(0f, s - 15f), Mathf.Min(route.Length, s + 45f), out lateral);
            if (Mathf.Abs(projected - s) > 0.1f || lateral > 0.1f) throw new Exception("Route projection skips a segment at " + s);
            RaycastHit hit;
            if (!Physics.Raycast(point + Vector3.up * 2f, Vector3.down, out hit, 4f, ~0, QueryTriggerInteraction.Ignore))
                throw new Exception("No ground under route at " + s);
            if (hit.point.y > point.y + 0.7f) throw new Exception("Route intersects a building or vehicle at " + s + " / " + hit.collider.name);
            string surface = SurfaceMaterial(hit);
            if (surface.ToLowerInvariant().Contains("pavement"))
                throw new Exception("Route enters pavement at " + s + "m / " + point + " / " + surface);
            foreach (var obstacle in Physics.OverlapBox(point + Vector3.up, new Vector3(1.1f, 0.75f, 2.1f),
                Quaternion.LookRotation(direction), ~0, QueryTriggerInteraction.Ignore))
                if (obstacle.bounds.max.y > point.y + 0.8f && obstacle.name.StartsWith("CityEncounter_ParkedTruck"))
                    throw new Exception("Parked vehicle obstructs the driving corridor at " + s + "m: " + obstacle.name);
            worstDrift = Mathf.Max(worstDrift, Mathf.Abs(hit.point.y - point.y));
        }
        report.AppendLine("PASS: ordered events with appropriate spacing; continuous route projection; road under every 2m sample; clear 2.2m-wide driving corridor.");
        report.AppendLine("Maximum route/ground height difference: " + worstDrift.ToString("F2") + "m");
        Physics.SyncTransforms();
        for (int i = 0; i < route.Events.Count; i++)
        {
            var item = route.Events[i];
            Vector3 start = actors[i].position;
            Vector3 end = item.Center - item.Right * CityDrivingRoute.SidewalkOffset;
            foreach (var hit in Physics.RaycastAll(start + Vector3.up, (end - start).normalized, Vector3.Distance(start, end), ~0, QueryTriggerInteraction.Ignore))
                if (hit.collider.name.StartsWith("CityEncounter_ParkedTruck")) throw new Exception("Pedestrian walks through truck: " + item.Title);
            if (item.Occluded)
            {
                Vector3 eye = item.Center - item.Forward * 28f + item.Right * CityDrivingRoute.LaneOffset + Vector3.up * 1.5f;
                Vector3 aim = start + Vector3.up * (item.Child ? 0.85f : 1.35f);
                bool hidden = false;
                foreach (var hit in Physics.RaycastAll(eye, (aim - eye).normalized, Vector3.Distance(eye, aim), ~0, QueryTriggerInteraction.Ignore))
                    if (hit.collider.name.StartsWith("CityEncounter_ParkedTruck")) hidden = true;
                if (!hidden) throw new Exception("Truck does not hide the pedestrian: " + item.Title);
                report.AppendLine("PASS: truck occludes " + item.Title + "; pedestrian path clears truck colliders.");
            }
            Vector3 cameraPosition = item.Center - item.Forward * 28f + item.Right * CityDrivingRoute.LaneOffset + Vector3.up * 1.6f;
            Render(cameraPosition, Quaternion.LookRotation(item.Forward), 0f, 1280, 720, "event_" + (i + 1) + "_approach.png");
            Vector3 original = actors[i].position;
            actors[i].position = item.Center + item.Right * 2.25f;
            Render(item.Center - item.Forward * 15f + item.Right * 2.25f + Vector3.up * 1.6f,
                Quaternion.LookRotation(item.Forward), 0f, 1280, 720, "event_" + (i + 1) + "_hazard.png");
            actors[i].position = original;
        }
        var overlay = new GameObject("ReviewOverlay");
        Vector3 finishForward;
        Vector3 finishApproach = route.Sample(route.Length - 16f, out finishForward);
        Render(finishApproach + Vector3.up * 1.6f, Quaternion.LookRotation(finishForward), 0f, 1280, 720, "arrival_bay.png");
        var line = overlay.AddComponent<LineRenderer>();
        line.sharedMaterial = new Material(Shader.Find("Sprites/Default"));
        line.startColor = line.endColor = Color.cyan;
        line.widthMultiplier = 0.7f;
        line.positionCount = route.Points.Count;
        for (int i = 0; i < route.Points.Count; i++) line.SetPosition(i, route.Points[i] + Vector3.up * 0.5f);
        for (int i = 0; i < route.Events.Count; i++)
        {
            var label = new GameObject("EventLabel_" + i);
            label.transform.SetParent(overlay.transform);
            label.transform.position = route.Events[i].Center + Vector3.up * 5f;
            label.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            var text = label.AddComponent<TextMesh>();
            text.text = (i + 1).ToString(); text.fontSize = 80; text.characterSize = 0.3f; text.anchor = TextAnchor.MiddleCenter; text.color = Color.yellow;
        }
        Vector3 center = (route.Points[0] + route.Points[route.Points.Count - 1]) * 0.5f;
        Transform roads = null;
        foreach (var t in UnityEngine.Object.FindObjectsOfType<Transform>()) if (t.name == "Roads" && t.parent != null && t.parent.name == "Streets") roads = t;
        center = roads.TransformPoint(new Vector3(0f, 300f, 12f));
        Render(center, Quaternion.Euler(90f, 0f, 0f), 148f, 1600, 1800, "chapter_route.png");
        File.WriteAllText(Folder + "/validation.txt", report.ToString());
        Debug.Log("CITY_CHAPTER_REVIEW_PASSED\n" + report);
    }
    internal static string SurfaceMaterial(RaycastHit hit)
    {
        var collider = hit.collider as MeshCollider;
        var renderer = hit.collider.GetComponent<Renderer>();
        if (collider == null || renderer == null || hit.triangleIndex < 0) return hit.collider.name;
        var mesh = collider.sharedMesh;
        int triangle = hit.triangleIndex;
        for (int s = 0; s < mesh.subMeshCount && s < renderer.sharedMaterials.Length; s++)
        {
            int count = (int)mesh.GetIndexCount(s) / 3;
            if (triangle < count) return renderer.sharedMaterials[s].name;
            triangle -= count;
        }
        return hit.collider.name;
    }
    static void Render(Vector3 position, Quaternion rotation, float orthographicSize, int width, int height, string name)
    {
        var root = new GameObject("ReviewCamera");
        var camera = root.AddComponent<Camera>();
        root.transform.SetPositionAndRotation(position, rotation);
        camera.fieldOfView = 65f; camera.nearClipPlane = 0.1f; camera.farClipPlane = 700f;
        camera.orthographic = orthographicSize > 0f; camera.orthographicSize = Mathf.Max(1f, orthographicSize);
        var target = new RenderTexture(width, height, 24);
        camera.targetTexture = target; camera.Render(); RenderTexture.active = target;
        var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
        texture.ReadPixels(new Rect(0, 0, width, height), 0, 0); texture.Apply();
        File.WriteAllBytes(Folder + "/" + name, texture.EncodeToPNG());
        RenderTexture.active = null; camera.targetTexture = null;
        UnityEngine.Object.DestroyImmediate(texture); UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(root);
    }
}
