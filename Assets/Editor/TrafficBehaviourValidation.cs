using System;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class TrafficBehaviourValidation
{
    [MenuItem("BUP/Validate/Traffic behaviour")]
    public static void Run()
    {
        int checks = 0;
        void Check(bool value, string name) { if (!value) throw new Exception(name); checks++; }
        var driver = new TrafficSignalBehaviour(1.1f, 0.4f, true);
        Check(!driver.Tick(1, false, true, true, false, 0), "No horn on red");
        Check(!driver.Tick(1, true, true, true, false, 1), "No instant horn");
        Check(driver.HoldForReaction, "Natural launch delay");
        Check(!driver.Tick(1, true, true, true, false, 1.2f), "Before horn delay");
        Check(driver.Tick(1, true, true, true, false, 1.5f), "Early green horn behind car");
        Check(!driver.Tick(1, true, true, true, false, 1.8f), "Only once per green");
        driver.Tick(1, true, true, true, false, 2.2f);
        Check(!driver.HoldForReaction, "Launch delay ends");
        Check(!driver.Tick(1, false, true, true, false, 3), "Red rearms silently");
        driver.Tick(1, true, true, true, false, 4);
        Check(driver.Tick(1, true, true, true, false, 4.5f), "Next cycle may honk");
        driver.Reset();
        Check(!driver.Tick(1, true, true, true, false, 5), "No horn without earlier wait");
        driver.Tick(1, false, true, true, false, 6);
        driver.Tick(1, true, true, true, false, 7);
        Check(!driver.Tick(1, true, true, true, true, 7.5f), "Yielding to pedestrian stays silent");
        Check(!driver.Tick(1, true, true, false, false, 8), "No horn without vehicle ahead");
        Check(!driver.Tick(1, true, false, true, false, 8.2f), "Moving driver stays silent");
        Check(!driver.Tick(1, true, true, true, false, 8.5f), "Does not honk after moving");
        var calm = new TrafficSignalBehaviour(0.8f, 0.4f, false);
        calm.Tick(1, false, true, true, false, 0); calm.Tick(1, true, true, true, false, 1);
        Check(!calm.Tick(1, true, true, true, false, 1.5f), "Calm driver stays silent");
        driver.Reset(); driver.Tick(1, false, true, true, false, 0); driver.Tick(1, true, true, true, false, 1);
        Check(!driver.Tick(2, true, true, true, false, 1.5f), "Different light cannot trigger");
        driver.Reset(); driver.Tick(1, false, true, true, false, 0); driver.Tick(1, true, true, true, false, 1);
        Check(!driver.Tick(1, true, true, true, false, 5), "Long queue does not honk repeatedly");
        Directory.CreateDirectory("Logs/CityReview");
        File.WriteAllText("Logs/CityReview/traffic_behaviour.txt", "PASS: " + checks + " traffic reaction/horn checks.");
        Debug.Log("TRAFFIC_BEHAVIOUR_VALIDATION_PASS: " + checks);
    }
    public static void ValidateAndBuild()
    {
        Run();
        CityTrafficValidation.Run();
        CityTrafficSignalRegression.Run();
        RemoteStationBuild.Run();
    }
}
