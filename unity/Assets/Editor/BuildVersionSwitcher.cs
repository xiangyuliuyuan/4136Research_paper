using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// One-click build: Demo version / experiment collection version, automatically sets the package name + scene list + builds.
/// The two packages use different package names, so both can be installed on the PICO headset at the same time without overwriting each other.
///
/// Menu:
///   Tools/PDEyeTracking/Build Demo Version
///   Tools/PDEyeTracking/Build Experiment Collection Version
///
/// Note: each menu click first sets the correct package name, so you never change it manually and there is no risk of "forgetting to switch the package name back".
/// </summary>
public static class BuildVersionSwitcher
{
    // Package name: the experiment version is the official package name; the demo version appends a .demo suffix so both can coexist
    private const string ExperimentPackage = "com.unity.vrtemplate";
    private const string DemoPackage = "com.unity.vrtemplate.demo";

    private const string ApkDir = "D:/postgraduate/3D/secondstage/APK";

    // Experiment version scenes (used for the official test flow)
    private static readonly string[] ExperimentScenes =
    {
        "Assets/Scenes/CalibrationAndStartScene.unity",
        "Assets/Scenes/scene1.unity",
        "Assets/Scenes/scene3.unity",
        "Assets/Scenes/New_Scene4.unity",
        "Assets/Scenes/New_DepthTrackingScene.unity",
    };

    // Demo version scenes (entry replaced with Demo_StartScene, depth tracking replaced with Demo_DepthTrackingScene)
    private static readonly string[] DemoScenes =
    {
        "Assets/Scenes/Demo_StartScene.unity",
        "Assets/Scenes/scene1.unity",
        "Assets/Scenes/scene3.unity",
        "Assets/Scenes/New_Scene4.unity",
        "Assets/Scenes/Demo_DepthTrackingScene.unity",
    };

    [MenuItem("Tools/PDEyeTracking/打包 Demo 版本")]
    public static void BuildDemo() => Build(DemoPackage, "PDEyeTracking_Demo", DemoScenes);

    [MenuItem("Tools/PDEyeTracking/打包 实验收集版本")]
    public static void BuildExperiment() => Build(ExperimentPackage, "PDEyeTracking", ExperimentScenes);

    private static void Build(string packageName, string productName, string[] scenes)
    {
        // 1. Ensure we are on the Android platform
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
        {
            Debug.Log("[Build] 切换到 Android 平台...");
            if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
            {
                Debug.LogError("[Build] 切换 Android 平台失败，请先手动 File→Build Settings 切到 Android。");
                return;
            }
        }

        // 2. Set package name + product name (key: overwritten to the correct value every time, avoiding forgotten changes)
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, packageName);
        PlayerSettings.productName = productName;
        Debug.Log($"[Build] 包名={packageName}，产品名={productName}");

        // 3. Set the Build Settings scene list
        var buildScenes = new EditorBuildSettingsScene[scenes.Length];
        for (int i = 0; i < scenes.Length; i++)
            buildScenes[i] = new EditorBuildSettingsScene(scenes[i], true);
        EditorBuildSettings.scenes = buildScenes;
        Debug.Log($"[Build] 场景列表（index 0 = {Path.GetFileName(scenes[0])}）：");
        foreach (var s in scenes)
            Debug.Log("    " + s);

        // 4. Build
        Directory.CreateDirectory(ApkDir);
        string apk = Path.Combine(ApkDir, productName + ".apk");

        var options = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = apk,
            target = BuildTarget.Android,
            options = BuildOptions.None,
        };
        Debug.Log($"[Build] 开始打包 -> {apk}");
        BuildReport report = BuildPipeline.BuildPlayer(options);

        if (report.summary.result == BuildResult.Succeeded)
            Debug.Log($"[Build] ✅ 打包成功: {apk}");
        else
            Debug.LogError($"[Build] ❌ 打包失败: {report.summary.result}，错误数={report.summary.totalErrors}");
    }
}
