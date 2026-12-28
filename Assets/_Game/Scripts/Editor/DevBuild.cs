using System;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace DeliveryDriver.EditorTools
{
    /// <summary>
    /// Headless Windows build for testing:
    /// Unity.exe -batchmode -quit -projectPath ... -executeMethod DeliveryDriver.EditorTools.DevBuild.BuildWindows -ddout C:\path\DeliveryDriver.exe
    /// Then run the exe with  -ddtest C:\some\folder  for the bot smoke test.
    /// </summary>
    public static class DevBuild
    {
        public static void BuildWindows()
        {
            string outPath = "Builds/Windows/DeliveryDriver.exe";
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-ddout") outPath = args[i + 1];
            bool release = Array.IndexOf(args, "-ddrelease") >= 0;   // No "Development Build" watermark.

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { "Assets/_Game/Scenes/Greybox_Runner.unity" },
                locationPathName = outPath,
                target = BuildTarget.StandaloneWindows64,
                options = release ? BuildOptions.None : BuildOptions.Development,
            });
            Debug.Log($"[DeliveryDriver] Build {report.summary.result}: {outPath}");
            if (report.summary.result != BuildResult.Succeeded) EditorApplication.Exit(1);
        }
    }
}
