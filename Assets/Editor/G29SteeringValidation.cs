using System;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class G29SteeringValidation
{
    [MenuItem("BUP/Validate/G29 steering")]
    public static void Run()
    {
        int checks = 0;
        void Near(float actual, float expected, string name)
        { if (Mathf.Abs(actual - expected) > 0.0001f) throw new Exception(name + ": " + actual); checks++; }
        Near(G29SteeringProfile.Map(0, 0.02f, 1, false), 0, "Neutral");
        Near(G29SteeringProfile.Map(0.015f, 0.02f, 1, false), 0, "Centre noise suppressed");
        Near(G29SteeringProfile.Map(-0.015f, 0.02f, 1, false), 0, "Negative centre noise suppressed");
        Near(G29SteeringProfile.Map(0.03f, 0.02f, 1, false), 0.01f / 0.98f, "Small turn is not lost in old 19 percent deadzone");
        Near(G29SteeringProfile.Map(0.51f, 0.02f, 1, false), 0.5f, "Linear middle");
        Near(G29SteeringProfile.Map(-0.51f, 0.02f, 1, false), -0.5f, "Symmetric left");
        Near(G29SteeringProfile.Map(1, 0.02f, 1, false), 1, "Full right available");
        Near(G29SteeringProfile.Map(-1, 0.02f, 1, false), -1, "Full left available");
        Near(G29SteeringProfile.Map(0.51f, 0.02f, 0.6f, false), 0.3f, "Reduced sensitivity");
        Near(G29SteeringProfile.Map(1, 0.02f, 1.4f, false), 1, "Gain cannot exceed steering lock");
        Near(G29SteeringProfile.Map(0.51f, 0.02f, 1, true), -0.5f, "Inverted device");
        Near(G29SteeringProfile.Map(float.NaN, 0.02f, 1, false), 0, "Invalid input fails neutral");
        string manager = File.ReadAllText("ProjectSettings/InputManager.asset").Replace("\r\n", "\n");
        for (int i = 1; i <= 8; i++)
        {
            if (!manager.Contains("m_Name: BupG29Steering" + i + "\n")) throw new Exception("Missing raw joystick axis " + i);
            checks++;
        }
        Directory.CreateDirectory("Logs/CityReview");
        File.WriteAllText("Logs/CityReview/g29_steering.txt", "PASS: " + checks + " steering mapping and joystick-axis checks. Physical G29 test still required.");
        Debug.Log("G29_STEERING_VALIDATION_PASS: " + checks);
    }
    public static void ValidateAndBuild() { Run(); RemoteStationBuild.Run(); }
}
