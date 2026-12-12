using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Nachtwache.EditorTools
{
    /// <summary>
    /// Builds the Windows 64-bit player into Builds/Windows/Nachtwache.exe.
    /// Menu: Nachtwache → Windows-Build erstellen; batch: -executeMethod Nachtwache.EditorTools.BuildWindows.Run
    /// </summary>
    public static class BuildWindows
    {
        public const string OutputDir = "Builds/Windows";

        [MenuItem("Nachtwache/Windows-Build erstellen")]
        public static void Menu() => Build();

        public static void Run()
        {
            bool ok = Build();
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        private static bool Build()
        {
            NachtwacheProjectSetup.Run(); // makes sure the scene exists and is in the build list
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0)
            {
                Debug.LogError("[Nachtwache] Keine Szene in den Build-Einstellungen.");
                return false;
            }

            if (Directory.Exists(OutputDir)) Directory.Delete(OutputDir, true);
            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = Path.Combine(OutputDir, "Nachtwache.exe"),
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None,
            };
            var report = BuildPipeline.BuildPlayer(options);
            var s = report.summary;
            Debug.Log($"[Nachtwache] Build {s.result}: {s.totalErrors} Fehler, {s.totalWarnings} Warnungen, " +
                      $"{s.totalSize / (1024 * 1024)} MB, {s.totalTime.TotalSeconds:0} s → {s.outputPath}");
            return s.result == BuildResult.Succeeded;
        }
    }
}
