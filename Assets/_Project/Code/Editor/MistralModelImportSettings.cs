#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

namespace BeamMG.Editor
{
    /// <summary>
    /// Active Read/Write sur les OBJ Mistral locaux (gitignorés) pour permettre
    /// au skinner de modifier les vertices. No-op si les fichiers sont absents.
    /// </summary>
    public static class MistralModelImportSettings
    {
        private static readonly string[] Paths =
        {
            "Assets/Resources/BeamNG/Mistral/kajzercolt_base.obj",
            "Assets/Resources/BeamNG/Mistral/kajzercolt.obj",
        };

        [InitializeOnLoadMethod]
        private static void ConfigureOnLoad()
        {
            Configure();
        }

        [MenuItem("beam-mg/Fix Mistral Model Import")]
        public static void Configure()
        {
            foreach (string path in Paths)
            {
                try
                {
                    if (!(AssetImporter.GetAtPath(path) is ModelImporter importer))
                        continue;

                    if (importer.isReadable)
                        continue;

                    importer.isReadable = true;
                    importer.SaveAndReimport();
                    Debug.Log($"Mistral : Read/Write activé pour {path}");
                }
                catch (Exception exception)
                {
                    Debug.LogWarning($"Mistral : impossible de configurer {path} : {exception.Message}");
                }
            }
        }
    }
}
#endif
