using System.Collections;
using BeamMG.Runtime.Vehicle;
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

            VehicleController controller = Object.FindFirstObjectByType<VehicleController>();
            Assert.That(controller, Is.Not.Null, "VehicleController absent de la scène");
            Assert.That(controller.Vehicle, Is.Not.Null, "véhicule non initialisé");
            Assert.That(controller.ChassisVisual, Is.Not.Null, "visuel du châssis absent");
            Assert.That(controller.WheelVisuals.Length, Is.EqualTo(4));

            Transform model = controller.transform.Find("MistralModel");
            Debug.Log(model != null
                ? "Modèle Mistral local chargé"
                : "Visuel prototype (aucun asset local Mistral)");

            float startY = controller.Vehicle.Center.Y;
            yield return new WaitForSeconds(1.0f);

            Assert.That(controller.Vehicle.Center.IsFinite, Is.True);
            Assert.That(controller.Vehicle.Center.Y, Is.GreaterThan(0.2f),
                "le véhicule est trop bas / passé sous le sol");
            Assert.That(controller.Vehicle.Center.Y, Is.LessThan(startY + 1f));

            controller.InputEnabled = false;
            controller.Vehicle.Throttle = 1f;
            yield return new WaitForSeconds(2.0f);

            Debug.Log($"Vehicle test: speed={controller.Vehicle.Speed:0.00} m/s, " +
                      $"center={controller.Vehicle.Center}, nodes={controller.Vehicle.World.NodeCount}");

            Assert.That(controller.Vehicle.Center.IsFinite, Is.True);
            Assert.That(Mathf.Abs(controller.Vehicle.Speed), Is.GreaterThan(2f),
                "le véhicule n'avance pas");
        }
    }
}
