#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace BeamMG.Editor
{
    /// <summary>
    /// Réglages d'import des textures PBR originales (passe art 2C) :
    /// les cartes *_normal passent en NormalMap, les *_mask restent en données
    /// linéaires (sRGB désactivé), wrap Repeat pour le tuilage.
    /// </summary>
    public sealed class ArtTextureImportSettings : AssetPostprocessor
    {
        private const string TextureFolder = "Assets/_Project/Resources/BeamMG/Textures/";
        private const string WheelMeshFolder = "Assets/_Project/Resources/BeamMG/Wheel/";

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(TextureFolder))
                return;
            ApplySettings((TextureImporter)assetImporter, assetPath);
        }

        private void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(WheelMeshFolder))
                return;
            ModelImporter importer = (ModelImporter)assetImporter;
            importer.isReadable = true;
        }

        [InitializeOnLoadMethod]
        private static void ConfigureExisting()
        {
            ConfigureExistingWheelModels();
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { TextureFolder.TrimEnd('/') });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (!(AssetImporter.GetAtPath(path) is TextureImporter importer))
                    continue;
                if (ApplySettings(importer, path))
                    importer.SaveAndReimport();
            }
        }

        private static void ConfigureExistingWheelModels()
        {
            string[] guids = AssetDatabase.FindAssets("t:Model", new[] { WheelMeshFolder.TrimEnd('/') });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (!(AssetImporter.GetAtPath(path) is ModelImporter importer))
                    continue;
                if (importer.isReadable)
                    continue;
                importer.isReadable = true;
                importer.SaveAndReimport();
            }
        }

        private static bool ApplySettings(TextureImporter importer, string path)
        {
            bool normalMap = path.EndsWith("_normal.png", System.StringComparison.OrdinalIgnoreCase);
            bool mask = path.EndsWith("_mask.png", System.StringComparison.OrdinalIgnoreCase);
            bool changed = false;

            TextureImporterType desiredType = normalMap
                ? TextureImporterType.NormalMap
                : TextureImporterType.Default;
            if (importer.textureType != desiredType)
            {
                importer.textureType = desiredType;
                changed = true;
            }
            if (mask && importer.sRGBTexture)
            {
                importer.sRGBTexture = false;
                changed = true;
            }
            if (importer.wrapMode != TextureWrapMode.Repeat)
            {
                importer.wrapMode = TextureWrapMode.Repeat;
                changed = true;
            }
            if (!importer.mipmapEnabled)
            {
                importer.mipmapEnabled = true;
                changed = true;
            }
            return changed;
        }
    }
}
#endif
