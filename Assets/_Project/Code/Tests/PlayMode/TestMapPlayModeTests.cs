using System;
using System.Collections;
using System.IO;
using BeamMG.Runtime.Testing;
using BeamMG.Runtime.Vehicle;
using BeamMG.Simulation.SoftBody;
using BeamMG.Simulation.Vehicle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BeamMG.Tests.PlayMode
{
    public sealed class TestMapPlayModeTests
    {
        [UnityTest]
        public IEnumerator TestMap_LoadsAndVehicleRuns()
        {
            SceneManager.LoadScene("TestMap");
            yield return null;
            yield return null;

            VehicleController controller = GameObject.Find("Vehicle").GetComponent<VehicleController>();
            Assert.That(controller, Is.Not.Null, "VehicleController absent de la scène");
            Assert.That(controller.Vehicle, Is.Not.Null, "véhicule non initialisé");
            Assert.That(controller.ChassisVisual, Is.Not.Null, "visuel du châssis absent");
            Assert.That(controller.WheelVisuals.Length, Is.EqualTo(4));

            VehicleController parked = GameObject.Find("ParkedVehicle")?.GetComponent<VehicleController>();
            Assert.That(parked, Is.Not.Null, "second véhicule absent");
            Assert.That(parked.Vehicle, Is.Not.Null, "second véhicule non initialisé");
            Assert.That(controller.GetComponent<VehicleCollisionManager>(), Is.Not.Null,
                "gestionnaire de collisions véhicule-véhicule absent");

            Transform model = controller.transform.Find("MistralModelRoot/MistralModel");
            Debug.Log(model != null
                ? "Modèle Mistral local chargé"
                : "Visuel prototype (aucun asset local Mistral)");

            // 2A : skinning par pièce (portes, capot, pare-chocs...) quand le
            // modèle local est présent.
            if (model != null)
            {
                VehicleMeshSkinner skinner =
                    controller.GetComponentInChildren<VehicleMeshSkinner>(true);
                Assert.That(skinner, Is.Not.Null, "skinner par pièce absent");
                Assert.That(skinner.IsInitialized, Is.True);
                Assert.That(skinner.PartCount, Is.GreaterThan(10),
                    "le skinner doit exposer les pièces comme bindings séparés");
                Assert.That(skinner.HasPart("kajzercolt_door_L"), Is.True, "porte gauche absente");
                Assert.That(skinner.HasPart("kajzercolt_hood"), Is.True, "capot absent");
                Assert.That(skinner.HasPart("kajzercolt_bumper_F_a"), Is.True, "pare-chocs avant absent");
                Assert.That(skinner.HasPart("kajzercolt_exhaust"), Is.True, "échappement absent");

                // 2B : pièces physiques fusionnées dans le solveur.
                Assert.That(controller.Vehicle.HasSemanticParts, Is.True,
                    "la Mistral doit exposer ses pièces sémantiques");
                Assert.That(controller.Vehicle.PartStates.Length, Is.EqualTo(21));
                Assert.That(controller.Vehicle.GetDetachedPartNames(), Is.Empty);
                Assert.That(controller.Vehicle.GetShatteredPartNames(), Is.Empty);
                SoftBodyPart hood = null;
                for (int i = 0; i < controller.Vehicle.PartStates.Length; i++)
                {
                    if (controller.Vehicle.PartStates[i].Id == "kajzercolt_hood")
                        hood = controller.Vehicle.PartStates[i];
                }
                Assert.That(hood, Is.Not.Null, "capot absent des pièces physiques");
                Assert.That(hood.Nodes.Length, Is.EqualTo(24));
                Assert.That(hood.AttachBeams.Length, Is.GreaterThan(20));
                Assert.That(controller.Vehicle.World.NodeCount, Is.GreaterThan(300),
                    "les nodes des pièces doivent être fusionnés dans le monde");
            }

            float startY = controller.Vehicle.Center.Y;
            yield return new WaitForSeconds(1.0f);

            Assert.That(controller.Vehicle.Center.IsFinite, Is.True);
            Assert.That(controller.Vehicle.Center.Y, Is.GreaterThan(0.2f),
                "le véhicule est trop bas / passé sous le sol");
            Assert.That(controller.Vehicle.Center.Y, Is.LessThan(startY + 1f));
            Assert.That(Mathf.Abs(controller.Vehicle.Forward.X), Is.LessThan(0.15f),
                "le véhicule part en crabe au spawn");

            controller.InputEnabled = false;
            controller.AutoSimulate = false;
            controller.Vehicle.Throttle = 1f;
            for (int i = 0; i < 120; i++)
                controller.Vehicle.Step(1f / 60f);

            Debug.Log($"Vehicle test: speed={controller.Vehicle.Speed:0.00} m/s, " +
                      $"center={controller.Vehicle.Center}, nodes={controller.Vehicle.World.NodeCount}");

            Assert.That(controller.Vehicle.Center.IsFinite, Is.True);
            Assert.That(Mathf.Abs(controller.Vehicle.Speed), Is.GreaterThan(2f),
                "le véhicule n'avance pas");
        }

        [UnityTest]
        public IEnumerator ToggleMute_CutsAndRestoresMasterVolume()
        {
            SceneManager.LoadScene("TestMap");
            yield return null;
            yield return null;

            VehicleController controller = GameObject.Find("Vehicle").GetComponent<VehicleController>();
            Assert.That(controller, Is.Not.Null);
            try
            {
                GameAudio.Reset();
                Assert.That(controller.AudioMuted, Is.False);
                AssertMasterGain(1f);

                controller.ToggleMute();
                Assert.That(controller.AudioMuted, Is.True);
                AssertMasterGain(0f);

                // Le mute masque le volume maître sans l'écraser : un volume
                // réglé à 0,6 doit être restauré à 0,6 au démutage.
                GameAudio.SetMuted(false);
                GameAudio.SetMasterVolume(0.6f);
                GameAudio.SetMuted(true);
                AssertMasterGain(0f);
                GameAudio.SetMuted(false);
                AssertMasterGain(0.6f);
            }
            finally
            {
                GameAudio.Reset();
            }
        }

        private static void AssertMasterGain(float expected)
        {
            Assert.That(GameAudio.AppliedVolume, Is.EqualTo(expected).Within(0.01f));
            if (GameAudio.HasMixer)
            {
                Assert.That(GameAudio.TryGetMixerVolume("MasterVolume", out float linear), Is.True,
                    "paramètre MasterVolume absent du mixer");
                Assert.That(linear, Is.EqualTo(expected).Within(0.01f),
                    "le volume maître du mixer ne correspond pas");
                Assert.That(AudioListener.volume, Is.EqualTo(1f).Within(0.01f),
                    "avec AudioMixer, l'AudioListener reste à 1 (pas de double atténuation)");
            }
            else
            {
                Assert.That(AudioListener.volume, Is.EqualTo(expected).Within(0.01f),
                    "le mute doit couper le volume global");
            }
        }

        [UnityTest]
        public IEnumerator ScenarioRunner_AcceleratesAndCaptures()
        {
            SceneManager.LoadScene("TestMap");
            yield return null;
            yield return null;

            VehicleController controller = GameObject.Find("Vehicle").GetComponent<VehicleController>();
            Assert.That(controller, Is.Not.Null);

            var runner = controller.gameObject.AddComponent<VehicleScenarioRunner>();
            var capture = controller.gameObject.AddComponent<VehicleCaptureService>();

            string output = Path.Combine(
                Application.persistentDataPath,
                "beam-mg-tests",
                "playmode-accel");
            if (Directory.Exists(output))
                Directory.Delete(output, true);

            runner.Controller = controller;
            runner.Capture = capture;
            runner.Scenario = new VehicleScenario
            {
                Name = "playmode-accel",
                SettleSeconds = 0.6f,
                DurationSeconds = 1.8f,
                Throttle = 1f,
                CaptureAtSeconds = 1f,
                OutputFolder = output,
                StepsPerFrame = 4,
            };

            yield return runner.RunScenario();

            Assert.That(runner.LastReport, Is.Not.Null);
            Assert.That(runner.LastReport.Success, Is.True);
            Assert.That(runner.LastReport.Final.SpeedKmh, Is.GreaterThan(10f));
            Assert.That(runner.LastReport.Screenshots.Length, Is.GreaterThan(0));

            for (int i = 0; i < runner.LastReport.Screenshots.Length; i++)
                Assert.That(File.Exists(runner.LastReport.Screenshots[i]), Is.True);

            Assert.That(File.Exists(Path.Combine(output, "report.json")), Is.True);
        }

        [UnityTest]
        public IEnumerator Mistral_AtRest_StaysStill_NoJitter()
        {
            SceneManager.LoadScene("TestMap");
            yield return null;
            yield return null;
            yield return new WaitForSeconds(0.2f);

            VehicleController controller =
                GameObject.Find("Vehicle").GetComponent<VehicleController>();
            if (!controller.Vehicle.HasSemanticParts)
                Assert.Ignore("lab BeamNG local absent : Mistral non chargée");

            controller.InputEnabled = false;
            controller.AutoSimulate = false;
            SoftBodyVehicle vehicle = controller.Vehicle;
            vehicle.Throttle = 0f;
            vehicle.Brake = 1f;

            // Laisse le châssis se poser, frein serré (pas de creeping BVA).
            for (int i = 0; i < 150; i++)
                vehicle.Step(1f / 60f);

            BeamMG.Simulation.Float3 start = vehicle.Center;
            float maxVertical = 0f;
            float maxHorizontal = 0f;
            for (int i = 0; i < 180; i++)
            {
                vehicle.Step(1f / 60f);
                BeamMG.Simulation.Float3 c = vehicle.Center;
                maxVertical = Mathf.Max(maxVertical, Mathf.Abs(c.Y - start.Y));
                float dx = c.X - start.X;
                float dz = c.Z - start.Z;
                maxHorizontal = Mathf.Max(maxHorizontal, Mathf.Sqrt(dx * dx + dz * dz));
            }

            try
            {
                Assert.That(vehicle.Center.IsFinite, Is.True);
                Assert.That(maxVertical, Is.LessThan(0.01f),
                    $"oscillation verticale au repos : {maxVertical * 1000f:0.0} mm");
                Assert.That(maxHorizontal, Is.LessThan(0.05f),
                    $"dérive horizontale au repos : {maxHorizontal * 1000f:0.0} mm");
            }
            finally
            {
                vehicle.Brake = 0f;
                controller.InputEnabled = true;
                controller.AutoSimulate = true;
            }
        }

        [UnityTest]
        public IEnumerator Mistral_ModerateCrash_ProducesVisibleStructuralDeformation()
        {
            SceneManager.LoadScene("TestMap");
            yield return null;
            yield return null;
            yield return new WaitForSeconds(0.2f);

            VehicleController controller =
                GameObject.Find("Vehicle").GetComponent<VehicleController>();
            if (!controller.Vehicle.HasSemanticParts)
                Assert.Ignore("lab BeamNG local absent : Mistral non chargée");

            controller.InputEnabled = false;
            controller.AutoSimulate = false;
            SoftBodyVehicle vehicle = controller.Vehicle;
            try
            {
                for (int i = 0; i < 120; i++)
                    vehicle.Step(1f / 60f);
                BeamMG.Simulation.Float3 forward = vehicle.Forward;
                BeamMG.Simulation.Float3 center = vehicle.Center;
                // Mur à ~6 m, impact à 8,5 m/s (~30 km/h).
                vehicle.World.AddStaticBox(
                    center + forward * 6f,
                    new BeamMG.Simulation.Float3(6f, 1.2f, 0.3f),
                    new BeamMG.Simulation.Float3(1f, 0f, 0f),
                    new BeamMG.Simulation.Float3(0f, 1f, 0f),
                    forward,
                    friction: 0.6f,
                    restitution: 0f);
                for (int n = 0; n < vehicle.World.NodeCount; n++)
                {
                    var node = vehicle.World.NodeAt(n);
                    node.Velocity = new BeamMG.Simulation.Float3(
                        forward.X * 8.5f, node.Velocity.Y, forward.Z * 8.5f);
                    vehicle.World.NodeAt(n).Velocity = node.Velocity;
                }
                for (int i = 0; i < 35; i++)
                    vehicle.Step(1f / 60f);

                int deformed = 0;
                float maxRelative = 0f;
                for (int i = 0; i < vehicle.World.BeamCount; i++)
                {
                    SoftBodyBeam beam = vehicle.World.Beams[i];
                    if (beam.InitialRestLength <= 1e-4f)
                        continue;
                    float relative = Mathf.Abs(beam.RestLength - beam.InitialRestLength) /
                                     beam.InitialRestLength;
                    if (relative > 0.005f)
                        deformed++;
                    if (relative > maxRelative)
                        maxRelative = relative;
                }
                TestContext.WriteLine(
                    $"choc 30 km/h : {vehicle.World.BrokenBeamCount} cassés, {deformed} déformés, " +
                    $"déformation max {maxRelative * 100f:0.0}%");
                Assert.That(vehicle.Center.IsFinite, Is.True);
                Assert.That(deformed, Is.GreaterThan(20),
                    "un choc à 30 km/h doit déformer plastiquement la structure");
                Assert.That(deformed, Is.GreaterThan(vehicle.World.BrokenBeamCount),
                    "la carrosserie doit se déformer avant de ne casser que des beams");
                Assert.That(maxRelative, Is.GreaterThan(0.10f),
                    "déformation plastique trop faible pour être visible");
            }
            finally
            {
                controller.InputEnabled = true;
                controller.AutoSimulate = true;
            }
        }

        [UnityTest]
        public IEnumerator Mistral_AtRest_NoCreepWithoutBrake_AutoHoldReleasesOnThrottle()
        {
            SceneManager.LoadScene("TestMap");
            yield return null;
            yield return null;
            yield return new WaitForSeconds(0.2f);

            VehicleController controller =
                GameObject.Find("Vehicle").GetComponent<VehicleController>();
            if (!controller.Vehicle.HasSemanticParts)
                Assert.Ignore("lab BeamNG local absent : Mistral non chargée");

            controller.InputEnabled = false;
            controller.AutoSimulate = false;
            SoftBodyVehicle vehicle = controller.Vehicle;
            vehicle.Throttle = 0f;
            vehicle.Brake = 0f;
            vehicle.Handbrake = 0f;
            vehicle.Steering = 0f;
            try
            {
                // Laisse le maintien à l'arrêt immobiliser le véhicule sans frein.
                for (int i = 0; i < 180; i++)
                    vehicle.Step(1f / 60f);
                BeamMG.Simulation.Float3 start = vehicle.Center;
                float maxHorizontal = 0f;
                for (int i = 0; i < 300; i++)
                {
                    vehicle.Step(1f / 60f);
                    BeamMG.Simulation.Float3 p = vehicle.Center;
                    float dx = p.X - start.X;
                    float dz = p.Z - start.Z;
                    maxHorizontal = MathF.Max(maxHorizontal, MathF.Sqrt(dx * dx + dz * dz));
                }
                Assert.That(vehicle.Center.IsFinite, Is.True);
                Assert.That(maxHorizontal, Is.LessThan(0.08f),
                    $"la voiture ne doit pas ramper au repos sans frein : {maxHorizontal:0.000} m");

                // Le maintien doit se relâcher dès qu'on accélère.
                float startZ = vehicle.Center.Z;
                vehicle.Throttle = 1f;
                for (int i = 0; i < 120; i++)
                    vehicle.Step(1f / 60f);
                float moved = MathF.Abs(vehicle.Center.Z - startZ);
                Assert.That(moved, Is.GreaterThan(0.5f),
                    "le maintien à l'arrêt ne doit pas empêcher le démarrage");
            }
            finally
            {
                vehicle.Throttle = 0f;
                controller.InputEnabled = true;
                controller.AutoSimulate = true;
            }
        }
    }
}
