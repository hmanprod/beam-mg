using System.Collections.Generic;
using System.IO;
using BeamMG.Runtime.Maps;
using BeamMG.Runtime.SurfaceCircuit;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BeamMG.Editor
{
    /// <summary>
    /// Génère la scène SurfaceCircuit : racine + SurfaceCircuitBootstrap (TextAsset
    /// palmela-derived.json assigné) et un MapHub (F1 ou portail près du départ
    /// pour revenir à TestMap). La scène TestMap n'est pas modifiée ; la nouvelle
    /// scène est AJOUTÉE aux build settings.
    /// Menu : beam-mg/Build Surface Circuit Scene.
    /// </summary>
    public static class SurfaceCircuitSceneBuilder
    {
        private const string ScenePath = "Assets/_Project/Scenes/SurfaceCircuit.unity";
        private const string DataPath = "Assets/_Project/Data/SurfaceCircuit/palmela-derived.json";

        [MenuItem("beam-mg/Build Surface Circuit Scene")]
        public static void Build()
        {
            TextAsset data = AssetDatabase.LoadAssetAtPath<TextAsset>(DataPath);
            if (data == null)
            {
                Debug.LogError(
                    $"SurfaceCircuitSceneBuilder : données introuvables ({DataPath}). " +
                    "Lancer tools/track-conversion/convert_torcs_palmela.py puis réessayer.");
                return;
            }

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var root = new GameObject("SurfaceCircuit");
            var bootstrap = root.AddComponent<SurfaceCircuitBootstrap>();
            bootstrap.TrackData = data;

            // Portail retour : à ~11 m du spawn (-178,6 ; -65,4), à droite de la
            // première droite (hors piste), visible depuis le spawn, traversé vers +X.
            var hubGo = new GameObject("MapHub");
            var hub = hubGo.AddComponent<MapHub>();
            hub.CurrentLabel = "Pamela";
            hub.OtherScene = "TestMap";
            hub.OtherLabel = "TestMap";
            hub.PortalPosition = new Vector3(-168f, 0f, -63f);
            hub.PortalYawDeg = 90f;
            hub.PortalColor = new Color(1f, 0.55f, 0.15f);

            Directory.CreateDirectory("Assets/_Project/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);

            AddSceneToBuildSettings(ScenePath);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"Scène Surface Circuit générée : {ScenePath} ({data.name})");
        }

        /// <summary>Ajoute la scène aux build settings sans écraser les scènes existantes (TestMap y reste).</summary>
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
