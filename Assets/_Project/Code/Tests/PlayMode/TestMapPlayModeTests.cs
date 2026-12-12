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

            float startY = controller.Vehicle.Center.Y;
            yield return new WaitForSeconds(1.0f);

            Assert.That(controller.Vehicle.Center.IsFinite, Is.True);
            Assert.That(controller.Vehicle.Center.Y, Is.GreaterThan(0.5f),
                "le véhicule est passé sous le sol");
            Assert.That(controller.Vehicle.Center.Y, Is.LessThan(startY + 1f));
        }
    }
}
