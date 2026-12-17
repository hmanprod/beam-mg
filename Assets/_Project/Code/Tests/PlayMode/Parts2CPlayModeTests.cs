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
