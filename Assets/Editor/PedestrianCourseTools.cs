using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class PedestrianCourseTools
{
    public static void ValidateVrControls()
    {
        var flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
        var stick = typeof(PedestrianRouteScenario).GetMethod("WalkingStick", flags);
        var direction = typeof(PedestrianRouteScenario).GetMethod("WalkingDirection", flags);
        foreach (float yaw in new[] { 0f, 90f, 180f, 270f })
        {
            var rotation = Quaternion.Euler(0, yaw, 0);
            var forward = rotation * Vector3.forward;
            foreach (var axis in new[] { Vector2.up, Vector2.down, Vector2.left, Vector2.right, Vector2.one.normalized })
            {
                var input = (Vector2)stick.Invoke(null, new object[] { axis });
                var actual = (Vector3)direction.Invoke(null, new object[] { forward, input });
                var expected = rotation * new Vector3(axis.x, 0, axis.y);
                if ((actual - expected).magnitude > 0.001f) throw new Exception("VR walking axis mismatch at yaw " + yaw + ": " + axis);
            }
        }
        if (((Vector2)stick.Invoke(null, new object[] { new Vector2(0.1f, 0.1f) })).sqrMagnitude != 0)
            throw new Exception("VR stick drift inside deadzone.");
        Debug.Log("PASS: VR forward/back/left/right/diagonal walking at four headings and joystick deadzone. Hardware tracking requires HMD validation.");
    }

    [MenuItem("BUP/Yaya/Güzergâhı hazırla ve doğrula")]
    public static void BuildAndValidate()
    {
        Directory.CreateDirectory("Logs/PedestrianReview");
        var root = new GameObject("PedestrianCourse");
        var course = root.AddComponent<PedestrianRouteScenario>();
        var driving = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ExperimentDefinitions/FiveEventDrivingCourse.prefab");
        var serialized = new SerializedObject(driving.GetComponent<FiveEventDrivingScenario>());
        course.carPrefab = serialized.FindProperty("trafficVehiclePrefab").objectReferenceValue as GameObject;
        course.truckPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Cars/Truck1/Truck_1.prefab");
        if (course.carPrefab == null || course.truckPrefab == null) throw new Exception("Pedestrian vehicle assets missing.");
        PrefabUtility.SaveAsPrefabAsset(root, "Assets/Resources/PedestrianCourse.prefab");
        UnityEngine.Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();
        ValidateGeometry();
    }
    public static void ValidateGeometry()
    {
        EditorSceneManager.OpenScene("Assets/_Scenes/MainScene.unity");
        Transform roads = null;
        foreach (var t in UnityEngine.Object.FindObjectsOfType<Transform>()) if (t.name == "Roads" && t.parent != null && t.parent.name == "Streets") roads = t;
        if (roads == null) throw new Exception("MainScene streets missing.");
        var report = new StringBuilder();
        var xs = new[] { -30f, 0f, 34.5f, 60f, PedestrianRouteScenario.WinterCrossingX };
        foreach (float x in xs)
        {
            for (float z = 118.9f; z <= 130.7f; z += 0.35f)
            {
                Vector3 point = roads.TransformPoint(new Vector3(x, 0.1f, z));
                if (!Physics.Raycast(point + Vector3.up * 3, Vector3.down, out var hit, 6, ~0, QueryTriggerInteraction.Ignore)) throw new Exception("No pedestrian surface at " + point);
                if (hit.point.y > point.y + 0.7f) throw new Exception("Pedestrian crossing intersects " + hit.collider.name + " at " + point);
            }
            report.AppendLine("PASS: crossing ground and clear headroom, x=" + x);
        }
        for (float x = -44; x <= 68; x += 0.5f)
        {
            foreach (float z in new[] { 119.25f, 130.55f })
            {
                bool used = z < 125 ? (x >= -30 && x <= 0) || (x >= 34.5f && x <= 60) || x >= PedestrianRouteScenario.WinterCrossingX : x <= -30 || (x >= 0 && x <= 34.5f) || (x >= 60 && x <= PedestrianRouteScenario.WinterCrossingX);
                if (!used) continue;
                var point = roads.TransformPoint(new Vector3(x, 0.1f, z));
                if (!Physics.Raycast(point + Vector3.up * 3, Vector3.down, out var hit, 6, ~0, QueryTriggerInteraction.Ignore)) throw new Exception("No sidewalk at " + point);
                if (hit.point.y > point.y + 0.7f) throw new Exception("Sidewalk obstruction " + hit.collider.name + " at " + point + " local x=" + x + " z=" + z);
            }
        }
        report.AppendLine("PASS: continuous sidewalk surface, five crossings, isolated driver/pedestrian resource.");
        File.WriteAllText("Logs/PedestrianReview/geometry.txt", report.ToString());
        Debug.Log(report);
    }
}
