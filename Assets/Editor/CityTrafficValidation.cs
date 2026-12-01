using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class CityTrafficValidation
{
    [MenuItem("BUP/Şehir Bölümü/Otonom Trafiği Kontrol Et")]
    public static void Run()
    {
        var scene = EditorSceneManager.NewPreviewScene();
        GameObject root = new GameObject("TrafficValidation");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
        try
        {
            var driver = new GameObject("Driver");
            driver.transform.SetParent(root.transform);
            driver.transform.position = Vector3.one * 10000f;
            var model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Cars/Smart/Smart.prefab");
            var traffic = root.AddComponent<CityAmbientTraffic>();
            var route = CityDrivingRoute.Create(root.transform);
            traffic.Initialize(route, model.transform.Find("Car N170814").gameObject,
                driver.transform, new Transform[0], 8, 30f);
            var flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var cars = (IList)typeof(CityAmbientTraffic).GetField("cars", flags).GetValue(traffic);
            if (cars.Count != 8) throw new Exception("Expected eight traffic cars.");
            foreach (var car in cars)
            {
                var body = (Rigidbody)car.GetType().GetField("Body").GetValue(car);
                var box = body.GetComponent<BoxCollider>();
                if (!body.isKinematic || box.size.x < 1f || box.size.x > 3f || box.size.z < 2f || box.size.z > 6f)
                    throw new Exception("Unexpected vehicle bounds: " + box.size);
                if (Mathf.Abs(box.bounds.min.y - body.position.y) > 0.05f)
                    throw new Exception("Vehicle is not aligned with road height.");
            }
            CheckSignals(root.transform, traffic, route);
            Debug.Log("CITY_TRAFFIC_VALIDATION_PASSED: eight cars; valid vehicle dimensions; collider alignment; red/yellow stop; green release; direction filtering; crossed-line clearance.");
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    static void CheckSignals(Transform parent, CityAmbientTraffic traffic, CityDrivingRoute route)
    {
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var cache = typeof(CityAmbientTraffic).GetMethod("CacheSignals", flags);
        var distance = typeof(CityAmbientTraffic).GetMethod("SignalDistance", flags);
        Vector3 forward;
        Vector3 line = route.Sample(50f, out forward);
        var lightObject = new GameObject("TestSignal");
        lightObject.transform.SetParent(parent);
        var light = lightObject.AddComponent<CarTrafficLight>();
        light.transform.rotation = Quaternion.FromToRotation(Vector3.right, -forward);
        light.transform.position += line - light.StopLinePosition + Vector3.Cross(Vector3.up, forward) * 5f;
        cache.Invoke(traffic, new object[] { new[] { light } });
        foreach (var state in new[] { LightState.RED, LightState.RED_AND_YELLOW, LightState.YELLOW })
        {
            light.State = state;
            float gap = (float)distance.Invoke(traffic, new object[] { 30f, 2f });
            if (Mathf.Abs(gap - 18f) > 0.05f) throw new Exception("Signal stopping gap is incorrect: " + state + " / " + gap);
        }
        light.State = LightState.GREEN;
        if (!float.IsPositiveInfinity((float)distance.Invoke(traffic, new object[] { 30f, 2f })))
            throw new Exception("Green signal did not release traffic.");
        light.State = LightState.RED;
        if (!float.IsPositiveInfinity((float)distance.Invoke(traffic, new object[] { 49f, 2f })))
            throw new Exception("Car already beyond stop line must clear the junction.");
        foreach (var facing in new[] { forward, Vector3.Cross(Vector3.up, forward) })
        {
            light.transform.rotation = Quaternion.FromToRotation(Vector3.right, facing);
            cache.Invoke(traffic, new object[] { new[] { light } });
            if (!float.IsPositiveInfinity((float)distance.Invoke(traffic, new object[] { 30f, 2f })))
                throw new Exception("Opposing or cross-street signal stopped traffic.");
        }
        light.transform.rotation = Quaternion.FromToRotation(Vector3.right, -forward);
        cache.Invoke(traffic, new object[] { new[] { light } });
        light.enabled = false;
        if (!float.IsPositiveInfinity((float)distance.Invoke(traffic, new object[] { 30f, 2f })))
            throw new Exception("Disabled signal stopped traffic.");
    }
}
