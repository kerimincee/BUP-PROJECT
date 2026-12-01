using System;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class G29BindingValidation
{
    [MenuItem("BUP/Validate/G29 buttons")]
    public static void Run()
    {
        int checks = 0;
        void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
        Check(G29ButtonBindings.ButtonKey(1, 0) == KeyCode.Joystick1Button0, "First device first button");
        Check(G29ButtonBindings.ButtonKey(2, 4) == KeyCode.Joystick2Button4, "Second device isolated");
        Check(G29ButtonBindings.ButtonKey(8, 19) == KeyCode.Joystick8Button19, "Last supported device/button");
        Check(G29ButtonBindings.ButtonKey(0, 0) == KeyCode.None, "Disconnected device cannot bind global joystick");
        Check(G29ButtonBindings.ButtonKey(9, 0) == KeyCode.None, "Unsupported device rejected");
        Check(G29ButtonBindings.ButtonKey(1, -1) == KeyCode.None, "Unassigned action silent");
        Check(G29ButtonBindings.ButtonKey(1, 20) == KeyCode.None, "Unsupported button rejected");
        int[] map = { 5, 4, 16, 6, 7, 0, 1 };
        G29ButtonBindings.AssignUnique(map, 5, 5);
        Check(map[5] == 5 && map[0] == -1, "Reassignment removes conflicting action");
        Check(map[1] == 4 && map[3] == 6, "Other assignments preserved");
        G29ButtonBindings.AssignUnique(map, 5, -1);
        Check(map[5] == -1 && map[0] == -1, "Clearing does not restore stale binding");
        G29ButtonBindings.AssignUnique(map, 0, 19);
        G29ButtonBindings.AssignUnique(map, 0, 19);
        Check(map[0] == 19, "Same binding assigned twice is stable");
        bool invalid = false;
        try { G29ButtonBindings.AssignUnique(map, 0, 20); } catch (ArgumentOutOfRangeException) { invalid = true; }
        Check(invalid && map[0] == 19, "Invalid assignment cannot corrupt bindings");
        Directory.CreateDirectory("Logs/CityReview");
        File.WriteAllText("Logs/CityReview/g29_buttons.txt", "PASS: " + checks + " button-slot, conflict and clearing checks. Physical G29 capture still requires testing.");
        Debug.Log("G29_BINDING_VALIDATION_PASS: " + checks);
    }
    public static void ValidateAndBuild() { Run(); G29SteeringValidation.Run(); RemoteStationBuild.Run(); }
}
