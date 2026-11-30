#if UNITY_EDITOR
using System.IO;
using NeonVoid.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using static NeonVoid.EditorTools.NeonVoidSceneWiring;

namespace NeonVoid.EditorTools
{
    /// <summary>
    /// The title scene: 메인 화면 → 게임 시작 → 세이브 파일 선택 → 루프 씬.
    /// Also puts it first in the build list, ahead of the loop scene, so a player build opens on it.
    /// </summary>
    public static class NeonVoidTitleSceneBuilder
    {
        private const string StylePath = "Assets/_NeonVoid/Runtime/UI/TitleScreen.uss";
        private const string PanelPath = "Assets/_NeonVoid/UI/NeonVoidPanelSettings.asset";

        [MenuItem("Tools/Neon Void/Generate Title Scene")]
        public static void CreateScene()
        {
            Directory.CreateDirectory("Assets/_NeonVoid/Scenes");

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Loaded AFTER NewScene: opening a scene unloads assets nothing in it refers to, and a
            // reference taken before would serialize as null (it did, the first time).
            var panel = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelPath);
            var style = AssetDatabase.LoadAssetAtPath<StyleSheet>(StylePath);
            if (panel == null || style == null)
                throw new IOException($"Title assets missing: {PanelPath} or {StylePath}.");

            var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.015f, 0.02f, 0.045f);
            camera.orthographic = true;
            cameraObject.AddComponent<AudioListener>();

            var host = new GameObject("Title");
            host.SetActive(false);
            UIDocument document = host.AddComponent<UIDocument>();
            document.panelSettings = panel;
            TitleScreenController title = host.AddComponent<TitleScreenController>();
            AssignSerialized(title, "styleSheet", style);
            AssignSerializedBool(title, "writeToRealSaveDirectory", false);
            host.AddComponent<NeonCursor>();
            host.SetActive(true);

            if (!EditorSceneManager.SaveScene(scene, TitleScenes.TitlePath))
                throw new IOException("Title scene could not be saved.");

            EnsureBuildOrder();
            AssetDatabase.SaveAssets();
            Debug.Log("Neon Void title scene generated: " + TitleScenes.TitlePath);
        }

        /// <summary>Title first, loop second. Other scenes already listed are kept after them.</summary>
        public static void EnsureBuildOrder()
        {
            var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene>
            {
                new EditorBuildSettingsScene(TitleScenes.TitlePath, true),
                new EditorBuildSettingsScene(TitleScenes.LoopPath, true),
            };
            foreach (EditorBuildSettingsScene existing in EditorBuildSettings.scenes)
                if (existing.path != TitleScenes.TitlePath && existing.path != TitleScenes.LoopPath)
                    scenes.Add(existing);
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
#endif
