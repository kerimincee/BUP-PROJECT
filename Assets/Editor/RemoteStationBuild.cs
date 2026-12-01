using System;
using UnityEditor;
using UnityEditor.Build.Reporting;

public static class RemoteStationBuild
{
    [MenuItem("BUP/Build/Windows bekleyen simülasyon")]
    public static void Run() { Build("Builds/Simulator/Bup.Simulator.exe"); }

    [MenuItem("BUP/Build/Windows sürücü ve yaya paketi")]
    public static void RunPedestrianRelease() { PedestrianCourseTools.BuildAndValidate(); Build("Builds/Simulator-Pedestrian/Bup.Simulator.exe"); }

    static void Build(string location)
    {
        if (!System.IO.File.Exists("Assets/Resources/PedestrianCourse.prefab")) throw new Exception("Önce BUP → Yaya → Güzergâhı hazırla ve doğrula çalıştırılmalıdır.");
        if (!System.IO.File.Exists("Assets/Resources/BupConnection.json")) throw new Exception("Oyun veritabanı bağlantı dosyası bulunamadı.");
        var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { "Assets/_Scenes/StartScene.unity", "Assets/_Scenes/MainScene.unity" },
            locationPathName = location,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        });
        if (result.summary.result != BuildResult.Succeeded) throw new Exception("Simülasyon build'i başarısız: " + result.summary.result);
    }
}
