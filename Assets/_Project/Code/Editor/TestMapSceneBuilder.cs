using System.Collections.Generic;
using System.IO;
using BeamMG.Runtime.Maps;
using BeamMG.Runtime.TestMap;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BeamMG.Editor
{
    /// <summary>
    /// Génère la scène TestMap avec le bootstrap du terrain d'essai et un MapHub
    /// (F1 ou portail près du yard pour passer sur le Surface Circuit « Pamela »).
    /// La scène est ajoutée aux build settings sans écraser les autres scènes.
    /// </summary>
    public static class TestMapSceneBuilder
    {
        private const string ScenePath = "Assets/_Project/Scenes/TestMap.unity";

        [MenuItem("beam-mg/Build Test Map Scene")]
        public static void Build()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var root = new GameObject("TestMap");
            root.AddComponent<TestMapBootstrap>();

            // Portail Pamela : à ~16 m du spawn (0, -250), à droite de la
            // ligne droite et hors trajectoire : visible dès le départ, traversé
            // vers +X en tournant à droite (déclenchement x 7,5..12,5, z -242..-234).
            var hubGo = new GameObject("MapHub");
            var hub = hubGo.AddComponent<MapHub>();
            hub.CurrentLabel = "TestMap";
            hub.OtherScene = "SurfaceCircuit";
            hub.OtherLabel = "Pamela";
            hub.PortalPosition = new Vector3(10f, 0f, -238f);
            hub.PortalYawDeg = 90f;
            hub.PortalColor = new Color(0.2f, 0.8f, 1f);

            Directory.CreateDirectory("Assets/_Project/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);

            AddSceneToBuildSettings(ScenePath);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"Scène de test générée : {ScenePath}");
        }

        /// <summary>Ajoute la scène aux build settings sans écraser les scènes existantes.</summary>
        private static void AddSceneToBuildSettings(string scenePath)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            for (int i = 0; i < scenes.Count; i++)
            {
                if (scenes[i].path == scenePath)
                    return;
            }

            scenes.Add(new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
