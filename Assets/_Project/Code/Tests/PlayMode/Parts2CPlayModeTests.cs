using System.Collections;
using BeamMG.Runtime.Vehicle;
using BeamMG.Simulation;
using BeamMG.Simulation.Vehicle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BeamMG.Tests.PlayMode
{
    /// <summary>
    /// 2C en conditions réelles sur la Mistral : un choc assez violent arrache
    /// une roue qui devient un débris visible (puis Reset la restaure), et les
    /// feux arrière émettent plus fort au freinage.
    /// </summary>
    public sealed class Parts2CPlayModeTests
    {
        [UnityTest]
        public IEnumerator Mistral_Crash_DetachesWheelWithDebris_ResetRestoresIt()
        {
            SceneManager.LoadScene("TestMap");
            yield return null;
            yield return null;
            yield return new WaitForSeconds(0.3f);

            VehicleController controller =
                GameObject.Find("Vehicle").GetComponent<VehicleController>();
            if (!controller.Vehicle.HasSemanticParts)
                Assert.Ignore("lab BeamNG local absent : Mistral non chargée");

            controller.InputEnabled = false;
            SoftBodyVehicle vehicle = controller.Vehicle;
            for (int i = 0; i < 120; i++)
                vehicle.Step(1f / 60f);

            Float3 forward = vehicle.Forward;
            Float3 center = vehicle.Center;
            vehicle.World.AddStaticBox(
                center + forward * 8f,
                new Float3(5f, 3f, 0.4f),
                new Float3(1f, 0f, 0f),
                new Float3(0f, 1f, 0f),
                forward,
                friction: 0.5f,
                restitution: 0f);

            // 94 km/h : même régime que le crash de référence 2B.
            for (int n = 0; n < vehicle.World.NodeCount; n++)
                vehicle.World.NodeAt(n).Velocity = forward * 26f;

            float elapsed = 0f;
            while (elapsed < 2f && vehicle.DetachedWheelCount == 0)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }

            int detachedWheels = vehicle.DetachedWheelCount;
            WheelDebris[] debris = Object.FindObjectsByType<WheelDebris>(FindObjectsSortMode.None);
            try
            {
                Assert.That(detachedWheels, Is.GreaterThan(0),
                    "un choc à ~94 km/h doit arracher au moins une roue de la Mistral");
                Assert.That(debris.Length, Is.GreaterThan(0),
                    "la roue arrachée doit exister comme débris visible dans la scène");

                controller.ResetToSpawn();
                yield return null;

                Assert.That(vehicle.DetachedWheelCount, Is.EqualTo(0),
                    "Reset doit restaurer toutes les roues");
                for (int i = 0; i < vehicle.Wheels.Length; i++)
                    Assert.That(vehicle.Wheels[i].IsDetached, Is.False);
                WheelDebris[] afterReset =
                    Object.FindObjectsByType<WheelDebris>(FindObjectsSortMode.None);
                Assert.That(afterReset.Length, Is.EqualTo(0),
                    "les débris de roues doivent être nettoyés au Reset");
            }
            finally
            {
                controller.InputEnabled = true;
            }
        }

        [UnityTest]
        public IEnumerator Mistral_Ouvrants_ToggleOpenCloseWithoutDamage_ResetClosesThem()
        {
            SceneManager.LoadScene("TestMap");
            yield return null;
            yield return null;
            yield return new WaitForSeconds(0.3f);

            VehicleController controller =
                GameObject.Find("Vehicle").GetComponent<VehicleController>();
            if (!controller.Vehicle.HasSemanticParts)
                Assert.Ignore("lab BeamNG local absent : Mistral non chargée");

            controller.InputEnabled = false;
            SoftBodyVehicle vehicle = controller.Vehicle;
            try
            {
                var ouvrants = new System.Collections.Generic.List<BeamMG.Simulation.SoftBody.SoftBodyPart>();
                for (int i = 0; i < vehicle.PartStates.Length; i++)
                {
                    if (vehicle.PartStates[i].CanHinge)
                        ouvrants.Add(vehicle.PartStates[i]);
                }
                Assert.That(ouvrants.Count, Is.EqualTo(4),
                    "Mistral : 2 portes + capot + malle doivent être pilotables");
                for (int i = 0; i < ouvrants.Count; i++)
                {
                    Assert.That(ouvrants[i].HasHingeAxis, Is.True);
                    Assert.That(ouvrants[i].HingeMaxAngle, Is.GreaterThan(0.5f));
                }

                controller.ToggleOuvrants();
                for (int i = 0; i < 120; i++)
                    vehicle.Step(1f / 60f);
                yield return null;

                for (int i = 0; i < ouvrants.Count; i++)
                {
                    var part = ouvrants[i];
                    Assert.That(part.IsUserControlled, Is.True, $"{part.Id} doit être ouvert");
                    Assert.That(part.IsHinged, Is.True);
                    Assert.That(part.IsDetached, Is.False);
                    Assert.That(part.HingeAngle, Is.EqualTo(part.HingeMaxAngle).Within(0.01f),
                        $"{part.Id} doit atteindre sa limite d'angle");
                    Assert.That(part.HingeAngle, Is.LessThanOrEqualTo(part.HingeMaxAngle + 1e-4f));
                }
                Assert.That(vehicle.World.BrokenBeamCount, Is.EqualTo(0),
                    "ouvrir les ouvrants ne doit casser aucun beam");
                Assert.That(vehicle.World.DamageEventCount, Is.EqualTo(0));
                WheelDebris[] noneDetached = Object.FindObjectsByType<WheelDebris>(FindObjectsSortMode.None);
                Assert.That(noneDetached.Length, Is.EqualTo(0));
                for (int i = 0; i < vehicle.PartStates.Length; i++)
                {
                    Assert.That(vehicle.PartStates[i].IsDetached, Is.False,
                        $"{vehicle.PartStates[i].Id} ne doit pas se détacher à l'ouverture");
                    Assert.That(vehicle.PartStates[i].IsShattered, Is.False);
                }

                // Fermeture : angles à 0, attaches restaurées, aucun dégât.
                controller.ToggleOuvrants();
                for (int i = 0; i < 120; i++)
                    vehicle.Step(1f / 60f);
                yield return null;

                for (int i = 0; i < ouvrants.Count; i++)
                {
                    var part = ouvrants[i];
                    Assert.That(part.IsUserControlled, Is.False, $"{part.Id} doit être refermé");
                    Assert.That(part.IsHinged, Is.False);
                    Assert.That(part.IsDetached, Is.False);
                    Assert.That(part.HingeAngle, Is.EqualTo(0f).Within(1e-4f));
                }
                Assert.That(vehicle.World.BrokenBeamCount, Is.EqualTo(0));
                Assert.That(vehicle.World.DamageEventCount, Is.EqualTo(0));

                // Réouverture puis Reset : tout se referme et redevient pilotable.
                controller.ToggleOuvrants();
                for (int i = 0; i < 45; i++)
                    vehicle.Step(1f / 60f);
                Assert.That(ouvrants[0].HingeAngle, Is.GreaterThan(0.3f));
                controller.ResetToSpawn();
                yield return null;
                for (int i = 0; i < ouvrants.Count; i++)
                {
                    Assert.That(ouvrants[i].IsUserControlled, Is.False);
                    Assert.That(ouvrants[i].IsHinged, Is.False);
                    Assert.That(ouvrants[i].HingeAngle, Is.EqualTo(0f));
                    Assert.That(ouvrants[i].HingeBeams.Length, Is.EqualTo(2));
                }
                Assert.That(vehicle.World.BrokenBeamCount, Is.EqualTo(0));
            }
            finally
            {
                controller.InputEnabled = true;
            }
        }

        [UnityTest]
        public IEnumerator Mistral_GlassShatter_SpawnsShardsAndResetRestoresIt()
        {
            SceneManager.LoadScene("TestMap");
            yield return null;
            yield return null;
            yield return new WaitForSeconds(0.3f);

            VehicleController controller =
                GameObject.Find("Vehicle").GetComponent<VehicleController>();
            if (!controller.Vehicle.HasSemanticParts)
                Assert.Ignore("lab BeamNG local absent : Mistral non chargée");

            controller.InputEnabled = false;
            SoftBodyVehicle vehicle = controller.Vehicle;
            try
            {
                BeamMG.Simulation.SoftBody.SoftBodyPart glass = null;
                for (int i = 0; i < vehicle.PartStates.Length; i++)
                {
                    var candidate = vehicle.PartStates[i];
                    if (candidate.IsGlass && candidate.Nodes.Length == 0 &&
                        candidate.AttachBeams.Length > 0)
                    {
                        glass = candidate;
                        break;
                    }
                }
                Assert.That(glass, Is.Not.Null, "aucune vitre fragile sans nodes propres");

                int shardsBefore = controller.GlassShardSpawnCount;
                vehicle.World.BreakBeam(glass.AttachBeams[0]);
                vehicle.Step(1f / 60f);
                yield return null;
                yield return null;

                Assert.That(glass.IsShattered, Is.True, "la vitre doit se briser au premier beam fragile");
                Assert.That(controller.GlassShardSpawnCount, Is.GreaterThan(shardsBefore),
                    "la casse doit créer des éclats de verre");
                WheelDebris[] debris = Object.FindObjectsByType<WheelDebris>(FindObjectsSortMode.None);
                int shardObjects = 0;
                for (int i = 0; i < debris.Length; i++)
                {
                    if (debris[i].gameObject.name.StartsWith("GlassShard_"))
                        shardObjects++;
                }
                Assert.That(shardObjects, Is.GreaterThan(0),
                    "les éclats doivent exister comme objets visibles dans la scène");

                controller.ResetToSpawn();
                yield return null;
                yield return null;

                Assert.That(glass.IsShattered, Is.False, "Reset doit restaurer la vitre");
                Assert.That(controller.GlassShardSpawnCount, Is.EqualTo(0));
                WheelDebris[] afterReset =
                    Object.FindObjectsByType<WheelDebris>(FindObjectsSortMode.None);
                int remainingShards = 0;
                for (int i = 0; i < afterReset.Length; i++)
                {
                    if (afterReset[i].gameObject.name.StartsWith("GlassShard_"))
                        remainingShards++;
                }
                Assert.That(remainingShards, Is.EqualTo(0),
                    "Reset doit nettoyer les éclats de verre");
            }
            finally
            {
                controller.InputEnabled = true;
            }
        }

        [UnityTest]
        public IEnumerator Mistral_TailgateGlass_HasVisualBindingAndShatters()
        {
            SceneManager.LoadScene("TestMap");
            yield return null;
            yield return null;
            yield return new WaitForSeconds(0.3f);

            VehicleController controller =
                GameObject.Find("Vehicle").GetComponent<VehicleController>();
            if (!controller.Vehicle.HasSemanticParts)
                Assert.Ignore("lab BeamNG local absent : Mistral non chargée");

            controller.InputEnabled = false;
            SoftBodyVehicle vehicle = controller.Vehicle;
            try
            {
                VehicleMeshSkinner skinner =
                    controller.GetComponentInChildren<VehicleMeshSkinner>();
                Assert.That(skinner, Is.Not.Null);
                Assert.That(skinner.HasPart("kajzercolt_tailgate_glass"), Is.True,
                    "la vitre de malle doit être présente dans le modèle visuel (alias tailgateglass)");
                Assert.That(skinner.PartCount, Is.GreaterThanOrEqualTo(53),
                    "le modèle doit inclure les finitions extérieures (sidetrim, badges, essuie-glace, etc.)");

                BeamMG.Simulation.SoftBody.SoftBodyPart glass = null;
                for (int i = 0; i < vehicle.PartStates.Length; i++)
                {
                    if (vehicle.PartStates[i].Id == "kajzercolt_tailgate_glass")
                        glass = vehicle.PartStates[i];
                }
                Assert.That(glass, Is.Not.Null, "pièce physique kajzercolt_tailgate_glass absente");
                Assert.That(glass.IsShattered, Is.False);

                int shardsBefore = controller.GlassShardSpawnCount;
                vehicle.World.BreakBeam(glass.AttachBeams[0]);
                vehicle.Step(1f / 60f);
                yield return null;
                yield return null;

                Assert.That(glass.IsShattered, Is.True);
                Assert.That(controller.GlassShardSpawnCount, Is.GreaterThan(shardsBefore));

                controller.ResetToSpawn();
                yield return null;
                yield return null;
                Assert.That(glass.IsShattered, Is.False);
                Assert.That(controller.GlassShardSpawnCount, Is.EqualTo(0));
            }
            finally
            {
                controller.InputEnabled = true;
            }
        }

        [UnityTest]
        public IEnumerator Mistral_BrokenLight_ExtinguishesEmission_ResetRestoresIt()
        {
            SceneManager.LoadScene("TestMap");
            yield return null;
            yield return null;
            yield return new WaitForSeconds(0.3f);

            VehicleController controller =
                GameObject.Find("Vehicle").GetComponent<VehicleController>();
            if (!controller.Vehicle.HasSemanticParts)
                Assert.Ignore("lab BeamNG local absent : Mistral non chargée");

            controller.InputEnabled = false;
            SoftBodyVehicle vehicle = controller.Vehicle;
            try
            {
                BeamMG.Simulation.SoftBody.SoftBodyPart light = null;
                for (int i = 0; i < vehicle.PartStates.Length; i++)
                {
                    var candidate = vehicle.PartStates[i];
                    if (candidate.IsLight && candidate.AttachBeams.Length > 0)
                    {
                        light = candidate;
                        break;
                    }
                }
                Assert.That(light, Is.Not.Null, "aucun optique sémantique sur la Mistral");

                MeshRenderer renderer = FindPartRenderer(controller, light.Id);
                Assert.That(renderer, Is.Not.Null, $"renderer de {light.Id} introuvable");
                Assert.That(HasActiveEmission(renderer.sharedMaterials), Is.True,
                    "l'optique doit émettre avant la casse");
                Assert.That(controller.ExtinguishedLightCount, Is.EqualTo(0));

                for (int k = 0; k < light.AttachBeams.Length; k++)
                    vehicle.World.BreakBeam(light.AttachBeams[k]);
                vehicle.Step(1f / 60f);
                yield return null;
                yield return null;

                Assert.That(light.IsDetached || light.IsShattered, Is.True);
                Assert.That(controller.ExtinguishedLightCount, Is.GreaterThan(0),
                    "un optique détaché ou brisé doit être éteint");
                Assert.That(HasActiveEmission(renderer.sharedMaterials), Is.False,
                    "l'émission de l'optique cassé doit être coupée");

                controller.ResetToSpawn();
                yield return null;
                yield return null;

                Assert.That(controller.ExtinguishedLightCount, Is.EqualTo(0));
                Assert.That(HasActiveEmission(renderer.sharedMaterials), Is.True,
                    "Reset doit rallumer l'optique");
            }
            finally
            {
                controller.InputEnabled = true;
            }
        }

        private static MeshRenderer FindPartRenderer(VehicleController controller, string partId)
        {
            Transform model = controller.transform.Find("MistralModelRoot/MistralModel");
            if (model == null)
                return null;
            MeshRenderer[] renderers = model.GetComponentsInChildren<MeshRenderer>();
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i].name == partId ||
                    renderers[i].name.StartsWith(partId, System.StringComparison.Ordinal))
                    return renderers[i];
            }
            return null;
        }

        private static bool HasActiveEmission(Material[] materials)
        {
            for (int i = 0; i < materials.Length; i++)
            {
                Material material = materials[i];
                if (material == null || !material.HasProperty("_EmissionColor"))
                    continue;
                if (material.IsKeywordEnabled("_EMISSION") &&
                    material.GetColor("_EmissionColor").maxColorComponent > 0.01f)
                    return true;
            }
            return false;
        }

        [UnityTest]
        public IEnumerator Mistral_WheelSubParts_DetachAsSeparateDebris_ResetRestoresThem()
        {
            SceneManager.LoadScene("TestMap");
            yield return null;
            yield return null;
            yield return new WaitForSeconds(0.3f);

            VehicleController controller =
                GameObject.Find("Vehicle").GetComponent<VehicleController>();
            if (!controller.Vehicle.HasSemanticParts)
                Assert.Ignore("lab BeamNG local absent : Mistral non chargée");

            controller.InputEnabled = false;
            SoftBodyVehicle vehicle = controller.Vehicle;
            try
            {
                int node = 0;
                float best = float.MaxValue;
                Float3 wheelPosition = vehicle.Wheels[0].WorldPosition;
                for (int i = 0; i < vehicle.World.NodeCount; i++)
                {
                    float distance = (vehicle.World.Nodes[i].Position - wheelPosition).SqrMagnitude;
                    if (distance < best)
                    {
                        best = distance;
                        node = i;
                    }
                }

                // 20 m/s localisé : disque (10), étrier (16) et roue (12).
                vehicle.World.NotifyNodeImpact(node, 20f, 1);
                vehicle.Step(1f / 60f);
                yield return null;
                yield return null;

                Assert.That(vehicle.Wheels[0].IsDiscDetached, Is.True);
                Assert.That(vehicle.Wheels[0].IsCaliperDetached, Is.True);
                Assert.That(vehicle.Wheels[0].IsDetached, Is.True);
                Assert.That(vehicle.DetachedDiscCount, Is.EqualTo(1));
                Assert.That(vehicle.DetachedCaliperCount, Is.EqualTo(1));

                WheelDebris[] debris = Object.FindObjectsByType<WheelDebris>(FindObjectsSortMode.None);
                bool hasWheel = false, hasDisc = false, hasCaliper = false;
                for (int i = 0; i < debris.Length; i++)
                {
                    string name = debris[i].gameObject.name;
                    if (name == "WheelDebris_0") hasWheel = true;
                    if (name == "BrakeDiscDebris_0") hasDisc = true;
                    if (name == "CaliperDebris_0") hasCaliper = true;
                }
                Assert.That(hasWheel, Is.True, "le pneu/jante doit devenir un débris WheelDebris_0");
                Assert.That(hasDisc, Is.True, "le disque doit devenir un débris séparé BrakeDiscDebris_0");
                Assert.That(hasCaliper, Is.True, "l'étrier doit devenir un débris séparé CaliperDebris_0");

                controller.ResetToSpawn();
                yield return null;
                yield return null;

                Assert.That(vehicle.DetachedDiscCount, Is.EqualTo(0));
                Assert.That(vehicle.DetachedCaliperCount, Is.EqualTo(0));
                Assert.That(vehicle.DetachedWheelCount, Is.EqualTo(0));
                for (int i = 0; i < vehicle.Wheels.Length; i++)
                {
                    Assert.That(vehicle.Wheels[i].IsDiscDetached, Is.False);
                    Assert.That(vehicle.Wheels[i].IsCaliperDetached, Is.False);
                    Assert.That(vehicle.Wheels[i].IsDetached, Is.False);
                }
                WheelDebris[] afterReset =
                    Object.FindObjectsByType<WheelDebris>(FindObjectsSortMode.None);
                Assert.That(afterReset.Length, Is.EqualTo(0),
                    "Reset doit nettoyer les débris de roue, disque et étrier");
            }
            finally
            {
                controller.InputEnabled = true;
            }
        }

        [UnityTest]
        public IEnumerator Mistral_Hood_HalfAttachesBroken_StaysHinged_ResetRestoresIt()
        {
            SceneManager.LoadScene("TestMap");
            yield return null;
            yield return null;
            yield return new WaitForSeconds(0.3f);

            VehicleController controller =
                GameObject.Find("Vehicle").GetComponent<VehicleController>();
            if (!controller.Vehicle.HasSemanticParts)
                Assert.Ignore("lab BeamNG local absent : Mistral non chargée");

            controller.InputEnabled = false;
            SoftBodyVehicle vehicle = controller.Vehicle;
            BeamMG.Simulation.SoftBody.SoftBodyPart hood = null;
            for (int i = 0; i < vehicle.PartStates.Length; i++)
            {
                if (vehicle.PartStates[i].Id == "kajzercolt_hood")
                    hood = vehicle.PartStates[i];
            }
            Assert.That(hood, Is.Not.Null, "pièce capot absente de la Mistral");
            Assert.That(hood.HingeBeams.Length, Is.EqualTo(2),
                "le capot doit avoir un axe de charnière désigné au chargement");

            try
            {
                int target = (int)System.Math.Ceiling(hood.AttachBeams.Length * 0.5f);
                int broken = 0;
                for (int k = 0; k < hood.AttachBeams.Length && broken < target; k++)
                {
                    int beamIndex = hood.AttachBeams[k];
                    if (beamIndex == hood.HingeBeams[0] || beamIndex == hood.HingeBeams[1])
                        continue;
                    if (vehicle.World.Beams[beamIndex].IsBroken)
                        continue;
                    vehicle.World.BreakBeam(beamIndex);
                    broken++;
                }
                vehicle.Step(1f / 60f);
                yield return null;

                Assert.That(hood.IsHinged, Is.True, "le capot doit rester sur charnière au seuil");
                Assert.That(hood.IsDetached, Is.False, "le capot ne doit pas s'envoler au seuil");
                for (int k = 0; k < hood.HingeBeams.Length; k++)
                    Assert.That(vehicle.World.Beams[hood.HingeBeams[k]].IsBroken, Is.False,
                        "les attaches d'axe doivent tenir");

                controller.ResetToSpawn();
                yield return null;
                Assert.That(hood.IsHinged, Is.False, "Reset doit refermer le capot");
                Assert.That(hood.IsDetached, Is.False);
                Assert.That(hood.HingeBeams.Length, Is.EqualTo(2),
                    "Reset doit redésigner l'axe de charnière");
                for (int k = 0; k < hood.AttachBeams.Length; k++)
                    Assert.That(vehicle.World.Beams[hood.AttachBeams[k]].IsBroken, Is.False,
                        "Reset doit réparer toutes les attaches du capot");
            }
            finally
            {
                controller.InputEnabled = true;
            }
        }

        [UnityTest]
        public IEnumerator Mistral_Taillights_EmissionIncreasesUnderBraking()
        {
            SceneManager.LoadScene("TestMap");
            yield return null;
            yield return null;
            yield return new WaitForSeconds(0.3f);

            VehicleController controller =
                GameObject.Find("Vehicle").GetComponent<VehicleController>();
            if (!controller.Vehicle.HasSemanticParts)
                Assert.Ignore("lab BeamNG local absent : Mistral non chargée");

            controller.InputEnabled = false;
            SoftBodyVehicle vehicle = controller.Vehicle;
            yield return null;
            yield return null;

            float idleIntensity = controller.BrakeLightIntensity;
            int taillights = controller.TaillightMaterialCount;

            // Frein maintenu : l'émission des feux arrière doit monter.
            vehicle.Brake = 1f;
            yield return null;
            yield return null;
            float brakingIntensity = controller.BrakeLightIntensity;
            vehicle.Brake = 0f;
            controller.InputEnabled = true;

            try
            {
                Assert.That(taillights, Is.GreaterThan(0),
                    "la Mistral doit exposer au moins un matériau de feu arrière");
                Assert.That(idleIntensity, Is.InRange(0.1f, 0.5f),
                    $"émission au repos inattendue : {idleIntensity:0.00}");
                Assert.That(brakingIntensity, Is.GreaterThan(idleIntensity + 1.5f),
                    $"l'émission au freinage ({brakingIntensity:0.00}) doit dépasser le repos ({idleIntensity:0.00})");
            }
            finally
            {
                vehicle.Brake = 0f;
                controller.InputEnabled = true;
            }
        }
    }
}
