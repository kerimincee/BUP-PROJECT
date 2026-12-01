using System;
using System.IO;
using UnityEditor;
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
                Check(Mathf.Abs(localEnd.x - (-120.17f + CityDrivingRoute.LaneOffset)) < 0.01f, "finish stays in lane");
                Check(route.Events[route.Events.Count - 1].Distance < route.Length - 10, "last encounter precedes finish");
            }
            Directory.CreateDirectory("Logs/CityReview");
            File.WriteAllText("Logs/CityReview/finish_line.txt", "PASS: " + checks + " finish-line crossing and route checks.");
            Debug.Log("FINISH_LINE_VALIDATION_PASS: " + checks);
        }
        finally { UnityEngine.Object.DestroyImmediate(roads); }
    }
    public static void ValidateAndBuild() { Run(); RemoteStationBuild.Run(); }
}
