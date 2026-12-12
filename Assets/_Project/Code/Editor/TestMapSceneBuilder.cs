using System.IO;
using BeamMG.Runtime.TestMap;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BeamMG.Editor
{
    /// <summary>Génère la scène TestMap avec le bootstrap du terrain d'essai.</summary>
    public static class TestMapSceneBuilder
    {
        private const string ScenePath = "Assets/_Project/Scenes/TestMap.unity";

        [MenuItem("beam-mg/Build Test Map Scene")]
        public static void Build()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var root = new GameObject("TestMap");
            root.AddComponent<TestMapBootstrap>();

            Directory.CreateDirectory("Assets/_Project/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(ScenePath, true),
            };

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"Scène de test générée : {ScenePath}");
        }
    }
}
