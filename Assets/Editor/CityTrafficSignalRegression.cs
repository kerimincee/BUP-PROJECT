using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Batch regression using the real light prefabs and MainScene road transform.</summary>
public static class CityTrafficSignalRegression
{
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

    public static void Run()
    {
        Require(Application.isBatchMode, "Run this regression in a separate batch Unity project.");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        bool simulation = Physics.autoSimulation;
        try
        {
            string path = File.Exists("Fixtures/MainScene.txt") ? "Fixtures/MainScene.txt" : "Assets/_Scenes/MainScene.unity";
            string yaml = File.ReadAllText(path);
            var roads = RecreateTransform(yaml, 2093979796L);
            var route = CityDrivingRoute.Create(roads);
            var set = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ExperimentDefinitions/LightSets/LightSet.prefab"));
            // FiveEventDrivingCourse's root translation, also applied to its nested LightSet.
            string course = File.ReadAllText(File.Exists("Fixtures/Course.txt") ? "Fixtures/Course.txt" : "Assets/ExperimentDefinitions/FiveEventDrivingCourse.prefab");
            set.transform.position = ReadVector(TransformBlock(course, 7609667120526454229L), "m_LocalPosition");
            var lights = set.GetComponentsInChildren<CarTrafficLight>();
            Require(lights.Length >= 20, "Real light set was not loaded.");
            foreach (var light in lights) light.State = LightState.GREEN;

            // The southbound approach at the actual east/centre intersection must be
            // controlled by the +Z-facing lamp (local +X after the section's rotation).
            Vector3 junction = roads.TransformPoint(new Vector3(120.1f, 0f, 0.1f));
            CarTrafficLight selected = null;
            float best = float.MaxValue;
            foreach (var light in lights)
            {
                if (Vector3.Dot(light.ApproachDirection, roads.forward) < 0.99f) continue;
                float separation = Vector3.Distance(light.transform.position, junction);
                if (separation < best) { best = separation; selected = light; }
            }
            Require(selected != null && best < 15f, "East intersection approach light is missing.");
            float lateral;
            float stop = route.Project(selected.StopLinePosition, 0f, route.Length, out lateral);
            Require(lateral < 12f, "Actual stop line does not map to the driving route.");
            var host = new GameObject("RegressionTraffic");
            var driver = new GameObject("Driver");
            driver.transform.position = Vector3.one * 10000f;
            var model = GameObject.CreatePrimitive(PrimitiveType.Cube);
            model.transform.localScale = new Vector3(1.8f, 1.4f, 3.5f);
            model.transform.position = Vector3.one * 20000f;
            model.SetActive(false);
            var traffic = host.AddComponent<CityAmbientTraffic>();
            traffic.Initialize(route, model, driver.transform, new Transform[0], 1, 30f);
            var cache = typeof(CityAmbientTraffic).GetMethod("CacheSignals", Private);
            cache.Invoke(traffic, new object[] { lights });
            var cars = (IList)typeof(CityAmbientTraffic).GetField("cars", Private).GetValue(traffic);
            object car = cars[0];
            Type carType = car.GetType();
            var distanceField = carType.GetField("Distance");
            var body = (Rigidbody)carType.GetField("Body").GetValue(car);
            var halfSize = (Vector3)carType.GetField("HalfSize").GetValue(car);
            var signalDistance = typeof(CityAmbientTraffic).GetMethod("SignalDistance", Private);
            var tick = typeof(CityAmbientTraffic).GetMethod("FixedUpdate", Private);
            Physics.autoSimulation = false;
            foreach (var state in new[] { LightState.RED, LightState.YELLOW, LightState.RED_AND_YELLOW })
            {
                selected.State = state;
                distanceField.SetValue(car, stop - 30f - halfSize.z);
                carType.GetField("Speed").SetValue(car, 30f / 3.6f);
                Vector3 forward;
                body.position = route.Sample((float)distanceField.GetValue(car), out forward);
                body.rotation = Quaternion.LookRotation(forward);
                body.gameObject.SetActive(true);
                Physics.SyncTransforms();
                float sensed = (float)signalDistance.Invoke(traffic, new object[] { stop - 30f - halfSize.z, halfSize.z });
                Require(Mathf.Abs(sensed - 30f) < 0.05f, "Wrong signal detected at actual intersection: " + state + " / " + sensed);
                for (int i = 0; i < 1200; i++)
                {
                    tick.Invoke(traffic, null);
                    Physics.Simulate(Time.fixedDeltaTime);
                    Require((float)distanceField.GetValue(car) + halfSize.z <= stop + 0.01f, "Car crossed a " + state + " light.");
                }
                float remaining = stop - (float)distanceField.GetValue(car) - halfSize.z;
                Require(remaining >= 0f && remaining < 1.05f, "Car did not stop at the actual stop line: " + remaining);
                Require((float)carType.GetField("Speed").GetValue(car) < 0.01f, "Stopped car retained speed.");
                selected.State = LightState.GREEN;
                for (int i = 0; i < 250; i++) { tick.Invoke(traffic, null); Physics.Simulate(Time.fixedDeltaTime); }
                Require((float)distanceField.GetValue(car) > stop, "Car did not resume on green.");
                Debug.Log("PASS actual east intersection: " + state + " stops; green releases.");
            }
            // All perpendicular approaches red must not block this green southbound lane.
            foreach (var light in lights)
                light.State = Mathf.Abs(Vector3.Dot(light.ApproachDirection, selected.ApproachDirection)) < 0.1f ? LightState.RED : LightState.GREEN;
            float crossGap = (float)signalDistance.Invoke(traffic, new object[] { stop - 10f - halfSize.z, halfSize.z });
            // The route turns later; a red on that future street is valid, but this
            // intersection's perpendicular red must not appear at the 10 m stop plane.
            Require(crossGap > 30f, "Cross-street red stopped the green lane: " + crossGap);
            CheckOncoming(roads, route, junction, lights, model, driver.transform);
            CheckFinishExit(route, model, driver.transform);
            var courseAsset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ExperimentDefinitions/FiveEventDrivingCourse.prefab");
            if (courseAsset != null)
            {
                var chapter = UnityEngine.Object.Instantiate(courseAsset);
                var chapterLights = chapter.transform.Find("LightSet");
                var opening = chapterLights.Find("ExampleStreetLightCrossSection (9)");
                Require(opening != null, "Opening signal fixture is missing.");
                typeof(FiveEventDrivingScenario).GetMethod("Awake", Private)
                    .Invoke(chapter.GetComponent<FiveEventDrivingScenario>(), null);
                Require(!opening.gameObject.activeInHierarchy, "Opening signal group is still active.");
                foreach (Transform group in chapterLights)
                    if (group != opening) Require(group.gameObject.activeSelf, "Another signal group was disabled.");
                UnityEngine.Object.DestroyImmediate(chapter);
                Debug.Log("PASS opening straight: only the redundant signal group is disabled.");
            }
            Debug.Log("CITY_TRAFFIC_REAL_SIGNAL_REGRESSION_PASSED");
        }
        finally
        {
            Physics.autoSimulation = simulation;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }
    }

    static void CheckFinishExit(CityDrivingRoute route, GameObject model, Transform driver)
    {
        var root = new GameObject("FinishExitRegression");
        var traffic = root.AddComponent<CityAmbientTraffic>();
        traffic.Initialize(route, model, driver, new Transform[0], 1, 30f);
        var type = typeof(CityAmbientTraffic);
        type.GetMethod("CacheSignals", Private).Invoke(traffic, new object[] { Array.Empty<CarTrafficLight>() });
        type.GetField("nextSignalRefresh", Private).SetValue(traffic, float.MaxValue);
        var cars = (IList)type.GetField("cars", Private).GetValue(traffic);
        var car = cars[0];
        var distance = car.GetType().GetField("Distance");
        var body = (Rigidbody)car.GetType().GetField("Body").GetValue(car);
        var halfLength = ((Vector3)car.GetType().GetField("HalfSize").GetValue(car)).z;
        distance.SetValue(car, route.Length - 8f);
        type.GetMethod("Place", Private).Invoke(traffic, new[] { car });
        body.gameObject.SetActive(true);

        var obstruction = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obstruction.transform.position = route.Finish + route.FinishForward * 12f + Vector3.up;
        Physics.SyncTransforms();
        var tick = type.GetMethod("FixedUpdate", Private);
        float furthest = 0f;
        for (int i = 0; i < 1200 && body.gameObject.activeSelf; i++)
        {
            tick.Invoke(traffic, null);
            Physics.Simulate(Time.fixedDeltaTime);
            furthest = Mathf.Max(furthest, (float)distance.GetValue(car));
        }
        Require(furthest - halfLength > route.Length, "Ambient vehicle did not clear the finish.");
        Require(!body.gameObject.activeSelf, "Obstructed ambient vehicle stayed at the finish exit.");
        Debug.Log("PASS finish exit: ambient vehicle cleared the line and recycled beyond it despite an obstruction.");
    }

    static void CheckOncoming(Transform roads, CityDrivingRoute outbound, Vector3 junction,
        CarTrafficLight[] lights, GameObject model, Transform driver)
    {
        var route = CityDrivingRoute.CreateOncoming(roads);
        for (float s = 0f; s <= route.Length; s += 1f)
        {
            Vector3 forward, opposite;
            Vector3 point = route.Sample(s, out forward);
            float lateral;
            float projected = outbound.Project(point, 0f, outbound.Length, out lateral);
            outbound.Sample(projected, out opposite);
            Require(lateral > 4.3f && lateral < 4.7f, "Oncoming lane separation is wrong at " + s + "m: " + lateral);
            Require(Vector3.Dot(forward, opposite) < -0.9f, "Oncoming route faces the wrong way at " + s);
        }
        foreach (var light in lights) light.State = LightState.GREEN;
        CarTrafficLight selected = null;
        float best = float.MaxValue;
        foreach (var light in lights)
        {
            if (Vector3.Dot(light.ApproachDirection, -roads.forward) < 0.99f) continue;
            float separation = Vector3.Distance(light.transform.position, junction);
            if (separation < best) { best = separation; selected = light; }
        }
        Require(selected != null && best < 15f, "Northbound approach light is missing.");
        var root = new GameObject("OncomingRegression");
        var traffic = root.AddComponent<CityAmbientTraffic>();
        traffic.Initialize(route, model, driver, new Transform[0], 1, 30f);
        typeof(CityAmbientTraffic).GetMethod("CacheSignals", Private).Invoke(traffic, new object[] { lights });
        var cars = (IList)typeof(CityAmbientTraffic).GetField("cars", Private).GetValue(traffic);
        object car = cars[0];
        var distance = car.GetType().GetField("Distance");
        var speed = car.GetType().GetField("Speed");
        var body = (Rigidbody)car.GetType().GetField("Body").GetValue(car);
        float halfLength = ((Vector3)car.GetType().GetField("HalfSize").GetValue(car)).z;
        float ignored;
        float stop = route.Project(selected.StopLinePosition, 0f, route.Length, out ignored);
        distance.SetValue(car, stop - halfLength - 30f);
        speed.SetValue(car, 30f / 3.6f);
        typeof(CityAmbientTraffic).GetMethod("Place", Private).Invoke(traffic, new[] { car });
        body.gameObject.SetActive(true);
        selected.State = LightState.RED;
        Physics.SyncTransforms();
        var tick = typeof(CityAmbientTraffic).GetMethod("FixedUpdate", Private);
        for (int i = 0; i < 1200; i++)
        {
            tick.Invoke(traffic, null);
            Physics.Simulate(Time.fixedDeltaTime);
            Require((float)distance.GetValue(car) + halfLength <= stop + 0.01f, "Oncoming car crossed red.");
        }
        float remaining = stop - (float)distance.GetValue(car) - halfLength;
        Require(remaining >= 0f && remaining < 1.05f, "Oncoming car did not reach its stop line: " + remaining);
        selected.State = LightState.GREEN;
        for (int i = 0; i < 250; i++) { tick.Invoke(traffic, null); Physics.Simulate(Time.fixedDeltaTime); }
        Require((float)distance.GetValue(car) > stop, "Oncoming car did not resume on green.");
        root.SetActive(false);
        // Validate the configured density after movement tests so these actors cannot block them.
        int total = 0;
        foreach (int count in new[] { 12, 8 })
        {
            var densityRoot = new GameObject("DensityRegression_" + count);
            var density = densityRoot.AddComponent<CityAmbientTraffic>();
            density.Initialize(count == 12 ? outbound : route, model, driver, new Transform[0], count, 30f);
            total += ((IList)typeof(CityAmbientTraffic).GetField("cars", Private).GetValue(density)).Count;
        }
        Require(total == 20, "Expected 12 same-direction plus 8 oncoming cars, got " + total);
        Debug.Log("PASS bidirectional traffic: 4.5m lane separation sampled every metre; oncoming red stop/green release; 12+8 cars.");
    }

    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    static string TransformBlock(string yaml, long id)
    {
        var match = Regex.Match(yaml, @"(?ms)^--- !u!4 &" + id + @"\r?\n(.*?)(?=^---|\z)");
        Require(match.Success, "Missing fixture transform: " + id);
        return match.Groups[1].Value;
    }
    static Vector3 ReadVector(string block, string field)
    {
        var match = Regex.Match(block, field + @": \{x: ([^,]+), y: ([^,]+), z: ([^}]+)\}");
        return new Vector3(Number(match.Groups[1].Value), Number(match.Groups[2].Value), Number(match.Groups[3].Value));
    }
    static float Number(string text) => float.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
    static Transform RecreateTransform(string yaml, long id)
    {
        string block = TransformBlock(yaml, id);
        var result = new GameObject("SceneTransform_" + id).transform;
        long parent = long.Parse(Regex.Match(block, @"m_Father: \{fileID: (\d+)\}").Groups[1].Value);
        if (parent != 0) result.SetParent(RecreateTransform(yaml, parent), false);
        result.localPosition = ReadVector(block, "m_LocalPosition");
        result.localScale = ReadVector(block, "m_LocalScale");
        var rotation = Regex.Match(block, @"m_LocalRotation: \{x: ([^,]+), y: ([^,]+), z: ([^,]+), w: ([^}]+)\}");
        result.localRotation = new Quaternion(Number(rotation.Groups[1].Value), Number(rotation.Groups[2].Value), Number(rotation.Groups[3].Value), Number(rotation.Groups[4].Value));
        return result;
    }
}
