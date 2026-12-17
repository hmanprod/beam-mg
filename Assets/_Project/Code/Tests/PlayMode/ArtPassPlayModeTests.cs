using System.Collections;
using BeamMG.Runtime.Vehicle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BeamMG.Tests.PlayMode
{
    /// <summary>
    /// Passe art 2C : les sous-parties de roue utilisent les OBJ et textures
    /// PBR originales (UV + albédo/normal/masque) et le modèle Mistral reçoit
    /// des UV générées à la volée pour appliquer ces mêmes textures.
    /// </summary>
    public sealed class ArtPassPlayModeTests
    {
        [UnityTest]
        public IEnumerator WheelParts_HaveUvsAndOriginalTextures()
        {
            SceneManager.LoadScene("TestMap");
            yield return null;
            yield return null;
            yield return new WaitForSeconds(0.2f);

            VehicleController controller =
                GameObject.Find("Vehicle").GetComponent<VehicleController>();
            Assert.That(controller.WheelVisuals.Length, Is.GreaterThan(0));
            Transform wheel = controller.WheelVisuals[0];
            Assert.That(wheel, Is.Not.Null);

            string[] names = { "Tire", "Rim", "BrakeDisc", "CaliperMesh" };
            string[] found = new string[names.Length];
            MeshFilter[] filters = wheel.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
                CheckPart(filters[i], names, found);

            // L'étrier est un transform séparé (hors racine de roue).
            for (int i = 0; i < controller.transform.childCount; i++)
            {
                Transform child = controller.transform.GetChild(i);
                if (child.name == "Caliper_0")
                {
                    MeshFilter[] caliperFilters = child.GetComponentsInChildren<MeshFilter>(true);
                    for (int c = 0; c < caliperFilters.Length; c++)
                        CheckPart(caliperFilters[c], names, found);
                }
            }

            for (int i = 0; i < names.Length; i++)
                Assert.That(found[i], Is.EqualTo("ok"), $"sous-partie {names[i]} : {found[i]}");
        }

        private static void CheckPart(MeshFilter filter, string[] names, string[] found)
        {
            int index = System.Array.IndexOf(names, filter.name);
            if (index < 0)
                return;
            Mesh mesh = filter.sharedMesh;
            if (mesh == null)
            {
                found[index] = "mesh absente";
                return;
            }
            if (mesh.uv == null || mesh.uv.Length != mesh.vertexCount || mesh.vertexCount == 0)
            {
                found[index] = "UV manquantes";
                return;
            }
            MeshRenderer renderer = filter.GetComponent<MeshRenderer>();
            if (renderer == null || renderer.sharedMaterial == null ||
                renderer.sharedMaterial.mainTexture == null)
            {
                found[index] = "texture albedo absente";
                return;
            }
            found[index] = "ok";
        }

        [UnityTest]
        public IEnumerator Mistral_Materials_AreSharedAcrossRenderers()
        {
            SceneManager.LoadScene("TestMap");
            yield return null;
            yield return null;
            yield return new WaitForSeconds(0.2f);

            VehicleController controller =
                GameObject.Find("Vehicle").GetComponent<VehicleController>();
            if (!controller.Vehicle.HasSemanticParts)
                Assert.Ignore("lab BeamNG local absent : Mistral non chargée");

            Transform model = controller.transform.Find("MistralModelRoot/MistralModel");
            Assert.That(model, Is.Not.Null);
            MeshRenderer[] renderers = model.GetComponentsInChildren<MeshRenderer>();
            int slots = 0;
            var unique = new System.Collections.Generic.HashSet<Material>();
            for (int i = 0; i < renderers.Length; i++)
            {
                Material[] materials = renderers[i].sharedMaterials;
                for (int m = 0; m < materials.Length; m++)
                {
                    if (materials[m] == null)
                        continue;
                    slots++;
                    unique.Add(materials[m]);
                }
            }
            TestContext.WriteLine($"matériaux Mistral : {unique.Count} uniques pour {slots} slots " +
                                  $"(ConvertedMaterialCount={controller.ConvertedMaterialCount})");
            Assert.That(unique.Count, Is.LessThan(slots),
                "les sous-objets doivent partager leurs matériaux URP");
            Assert.That(unique.Count, Is.LessThanOrEqualTo(25),
                "trop de matériaux URP uniques (cache par matériau source attendu)");
            Assert.That(controller.ConvertedMaterialCount, Is.EqualTo(unique.Count),
                "le compteur doit refléter les matériaux réellement uniques");
        }

        [UnityTest]
        public IEnumerator Mistral_Renderers_ReceiveUvsAndTextures()
        {
            SceneManager.LoadScene("TestMap");
            yield return null;
            yield return null;
            yield return new WaitForSeconds(0.2f);

            VehicleController controller =
                GameObject.Find("Vehicle").GetComponent<VehicleController>();
            if (!controller.Vehicle.HasSemanticParts)
                Assert.Ignore("lab BeamNG local absent : Mistral non chargée");

            Transform model = controller.transform.Find("MistralModelRoot/MistralModel");
            Assert.That(model, Is.Not.Null, "modèle Mistral introuvable");

            MeshRenderer[] renderers = model.GetComponentsInChildren<MeshRenderer>();
            Assert.That(renderers.Length, Is.GreaterThan(0));
            int textured = 0;
            for (int i = 0; i < renderers.Length; i++)
            {
                MeshFilter filter = renderers[i].GetComponent<MeshFilter>();
                Mesh mesh = filter != null ? filter.sharedMesh : null;
                if (mesh == null)
                    continue;
                Assert.That(mesh.uv != null && mesh.uv.Length == mesh.vertexCount, Is.True,
                    $"UV absentes sur {renderers[i].name}");
                Material[] materials = renderers[i].sharedMaterials;
                for (int m = 0; m < materials.Length; m++)
                {
                    if (materials[m] != null && materials[m].mainTexture != null)
                        textured++;
                }
            }
            Assert.That(textured, Is.GreaterThan(0),
                "au moins une famille de matériaux Mistral doit porter une texture originale");
        }
    }
}
