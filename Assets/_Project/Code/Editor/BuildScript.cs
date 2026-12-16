using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace BeamMG.Editor
{
    /// <summary>
    /// Builds en ligne de commande / menu : produit un player autonome à partir
    /// des scènes déclarées dans EditorBuildSettings (TestMap, SurfaceCircuit).
    /// Utilisable par la CI :
    ///   unity build --target StandaloneOSX --execute-method BeamMG.Editor.BuildScript.BuildStandalone
    /// ou directement :
    ///   Unity -batchmode -quit -projectPath . -executeMethod BeamMG.Editor.BuildScript.BuildStandalone -buildOutput Builds/macOS/beam-mg.app
    /// </summary>
    public static class BuildScript
    {
        private const string DefaultMacOutput = "Builds/macOS/beam-mg.app";
        private const string DefaultWindowsOutput = "Builds/Windows/beam-mg.exe";

        [MenuItem("beam-mg/Build/macOS")]
        public static void BuildMac()
        {
            Build(BuildTarget.StandaloneOSX, DefaultMacOutput);
        }

        [MenuItem("beam-mg/Build/Windows")]
        public static void BuildWindows()
        {
            Build(BuildTarget.StandaloneWindows64, DefaultWindowsOutput);
        }

        /// <summary>Point d'entrée CLI générique : cible lue dans -buildTarget ou l'OS courant.</summary>
        public static void BuildStandalone()
        {
            string targetName = GetArgument("-buildTarget");
            BuildTarget target = BuildTarget.StandaloneOSX;
            if (!string.IsNullOrEmpty(targetName) &&
                Enum.TryParse(targetName, true, out BuildTarget parsed))
                target = parsed;

            string output = GetArgument("-buildOutput");
            if (string.IsNullOrEmpty(output))
                output = target == BuildTarget.StandaloneWindows64
                    ? DefaultWindowsOutput
                    : DefaultMacOutput;

            Build(target, output);
        }

        public static void Build(BuildTarget target, string outputPath)
        {
            string[] scenes = EnabledScenes();
            if (scenes.Length == 0)
                throw new InvalidOperationException(
                    "Aucune scène active dans EditorBuildSettings.");

            string directory = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = outputPath,
                target = target,
                options = BuildOptions.None,
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;
            Debug.Log(
                $"Build {target} : {summary.result} — {summary.totalSize / (1024 * 1024)} Mo, " +
                $"{summary.totalErrors} erreur(s), {summary.totalTime.TotalSeconds:0.0} s → {outputPath}");

            if (summary.result != BuildResult.Succeeded)
            {
                if (Application.isBatchMode)
                    EditorApplication.Exit(1);
                throw new InvalidOperationException($"Build échoué : {summary.result}");
            }
        }

        private static string[] EnabledScenes()
        {
            var scenes = new System.Collections.Generic.List<string>();
            EditorBuildSettingsScene[] configured = EditorBuildSettings.scenes;
            for (int i = 0; i < configured.Length; i++)
            {
                if (configured[i].enabled && !string.IsNullOrEmpty(configured[i].path))
                    scenes.Add(configured[i].path);
            }
            return scenes.ToArray();
        }

        private static string GetArgument(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            }
            return null;
        }
    }
}
