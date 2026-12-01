using System;
using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEngine;

public static class RemoteBuildCapabilities
{
    [Serializable] sealed class Capabilities
    {
        public int protocol_version = 2;
        public string build_version = Application.version;
        public string[] scenarios = { "five_event_city_v1", "pedestrian_route_v1" };
    }
    [PostProcessBuild(20)]
    public static void Write(BuildTarget target, string path)
    {
        if (target != BuildTarget.StandaloneWindows64 && target != BuildTarget.StandaloneWindows) return;
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)), "bup-capabilities.json"), JsonUtility.ToJson(new Capabilities(), true));
    }
}
