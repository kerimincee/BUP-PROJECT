using System;
using System.IO;
using System.Reflection;
using UnityEngine;

public static class QueuePathValidation
{
    public static void Run()
    {
        string root = Path.Combine(Path.GetTempPath(), "BUP-Path-Test", Guid.NewGuid().ToString());
        string expected = Path.Combine(root, "CloudOutbox", Guid.NewGuid().ToString());
        Require(RemoteDrivingSession.SameDirectory(expected, expected.Replace('\\', '/')), "Unity forward-slash root rejected");
        Require(RemoteDrivingSession.SameDirectory(expected + Path.DirectorySeparatorChar, expected), "Trailing slash rejected");
        Require(!RemoteDrivingSession.SameDirectory(expected + "-other", expected), "Other session directory accepted");
        Require(!RemoteDrivingSession.SameDirectory(root, expected), "Parent output directory accepted");
        if (Path.DirectorySeparatorChar == '\\') Require(RemoteDrivingSession.SameDirectory(expected.ToUpperInvariant(), expected), "Windows case comparison rejected");
        string token = Guid.NewGuid().ToString();
        var restore = typeof(CloudSimulationRunner).GetMethod("RestoreState", BindingFlags.NonPublic | BindingFlags.Static);
        object empty = restore.Invoke(null, new object[] { "{\"claim_token\":\"" + token + "\",\"request\":{\"session_id\":\"\",\"output_directory\":\"\"}}" });
        Require(!(bool)empty.GetType().GetField("has_request").GetValue(empty) && empty.GetType().GetField("request").GetValue(empty) == null, "Empty legacy request treated as interrupted session");
        for (int i = 0; i < 3; i++)
        {
            empty = restore.Invoke(null, new object[] { JsonUtility.ToJson(empty) });
            Require(!(bool)empty.GetType().GetField("has_request").GetValue(empty) && empty.GetType().GetField("request").GetValue(empty) == null, "Idle state cannot survive repeated JSON round-trip");
        }
        object active = restore.Invoke(null, new object[] { "{\"claim_token\":\"" + token + "\",\"request\":{\"session_id\":\"" + Guid.NewGuid() + "\"}}" });
        Require((bool)active.GetType().GetField("has_request").GetValue(active), "Real legacy session lost during migration");
        bool rejected = false;
        try { restore.Invoke(null, new object[] { "{\"claim_token\":\"" + token + "\",\"has_request\":true,\"request\":{}}" }); } catch (TargetInvocationException) { rejected = true; }
        Require(rejected, "Corrupt active request accepted");
        File.WriteAllText("queue-path-test.txt", "PASS: Unity/Windows path separators, trailing separator, case handling, other-directory rejection, empty legacy idle state, three JsonUtility reloads, real legacy request migration, invalid active request rejection.");
        Debug.Log("BUP QUEUE PATH AND RESTART TESTS PASSED");
    }
    static void Require(bool value, string message) { if (!value) throw new Exception(message); }
}
