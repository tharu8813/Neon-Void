#if UNITY_EDITOR
using System;
using System.IO;
using NeonVoid.Progression.Save;
using NeonVoid.Core;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonVoid.EditorTools
{
    /// <summary>Internal Windows QA player. Run only in the disposable project exported by the Python driver.</summary>
    public static class WindowsQaBuild
    {
        private const string ScenePath = "Assets/_NeonVoid/Scenes/Prototype_Loop.unity";
        private const string Company = "NeonVoidQA";
        private const string Product = "NeonVoid-QA";

        [Serializable]
        private sealed class Evidence
        {
            public string result, unityVersion, version, head, scene, target, company, product;
            public bool sandboxOnly;
            public int errors, warnings;
        }

        public static void Build()
        {
            string output = Environment.GetEnvironmentVariable("NV_QA_EXE");
            string evidence = Environment.GetEnvironmentVariable("NV_QA_REPORT");
            string version = Environment.GetEnvironmentVariable("NV_QA_VERSION");
            string head = Environment.GetEnvironmentVariable("NV_QA_HEAD");
            string staging = Environment.GetEnvironmentVariable("NV_QA_PROJECT");
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            if (!Application.isBatchMode || string.IsNullOrWhiteSpace(staging) ||
                !string.Equals(project, Path.GetFullPath(staging), StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(Path.Combine(project, ".neonvoid-qa-stage")) ||
                string.IsNullOrWhiteSpace(output) || string.IsNullOrWhiteSpace(evidence) ||
                string.IsNullOrWhiteSpace(version) || string.IsNullOrWhiteSpace(head))
                throw new BuildFailedException("Use tools/ci/build_windows_qa.py on a disposable checkout.");

            var target = BuildTarget.StandaloneWindows64;
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, target) ||
                EditorUserBuildSettings.activeBuildTarget != target)
                throw new BuildFailedException("Windows x64 build support and -buildTarget Win64 are required.");

            NeonVoidRenderPipelineBootstrap.Setup();
            if (GraphicsSettings.defaultRenderPipeline == null)
                throw new BuildFailedException("URP not configured.");
            NeonVoidTitleSceneBuilder.CreateScene();
            NeonVoidLoopSceneBuilder.CreateSceneForAutomation();
            var scene = EditorSceneManager.GetActiveScene();
            if (!scene.IsValid() || scene.path != ScenePath)
                throw new BuildFailedException("The generated loop scene is not active.");

            var saves = UnityEngine.Object.FindObjectsByType<VaccineSaveDirector>(FindObjectsSortMode.None);
            if (saves.Length != 1)
                throw new BuildFailedException("Expected one save director.");
            var serialized = new SerializedObject(saves[0]);
            var real = serialized.FindProperty("writeToRealSaveDirectory");
            var sandbox = serialized.FindProperty("useSandboxSaveWhenRealWritesAreOff");
            if (real == null || sandbox == null)
                throw new BuildFailedException("QA save policy fields are missing.");
            real.boolValue = false;
            sandbox.boolValue = true;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            var monitor = new GameObject("QA Performance Capture").AddComponent<QaPerformanceCapture>();
            monitor.Configure(head);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new BuildFailedException("Could not save QA scene.");

            // QA has a separate Unity persistentDataPath. No release identity or migration is chosen.
            PlayerSettings.companyName = Company;
            PlayerSettings.productName = Product;
            PlayerSettings.bundleVersion = version;
            AssetDatabase.SaveAssets();

            var options = new BuildPlayerOptions
            {
                // The title opens the build and hands a chosen slot to the loop scene.
                scenes = new[] { NeonVoid.UI.TitleScenes.TitlePath, ScenePath },
                target = target,
                locationPathName = output,
                options = BuildOptions.StrictMode
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            var summary = report.summary;
            var record = new Evidence
            {
                result = summary.result.ToString(), unityVersion = Application.unityVersion,
                version = version, head = head, scene = ScenePath, target = target.ToString(),
                company = Company, product = Product, sandboxOnly = true,
                errors = summary.totalErrors, warnings = summary.totalWarnings
            };
            File.WriteAllText(evidence, JsonUtility.ToJson(record, true));
            if (summary.result != BuildResult.Succeeded || summary.totalErrors != 0)
                throw new BuildFailedException("Windows QA player build failed: " + summary.result);
        }
    }
}
#endif
