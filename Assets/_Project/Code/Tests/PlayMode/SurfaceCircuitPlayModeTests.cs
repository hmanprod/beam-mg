using System.Collections;
using BeamMG.Runtime.SurfaceCircuit;
using BeamMG.Runtime.Vehicle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BeamMG.Tests.PlayMode
{
    /// <summary>
    /// Vérifie la scène SurfaceCircuit (générée par le menu
    /// beam-mg/Build Surface Circuit Scene) : chargement, bootstrap, véhicule,
    /// puis résolution des sondes du JSON par les SurfaceZone réellement
    /// enregistrées dans la scène (y compris la zone hors-piste déclarée en
    /// dernier). La scène TestMap n'est pas touchée.
    /// </summary>
    public sealed class SurfaceCircuitPlayModeTests
    {
        [UnityTest]
        public IEnumerator SurfaceCircuit_ResolvesProbesAndVehicleRestsOnAsphalt()
        {
            SceneManager.LoadScene("SurfaceCircuit");
            yield return null;
            yield return null;

            SurfaceCircuitBootstrap bootstrap = Object.FindFirstObjectByType<SurfaceCircuitBootstrap>();
            Assert.That(bootstrap, Is.Not.Null, "bootstrap absent de la scène SurfaceCircuit");
            Assert.That(bootstrap.TrackData, Is.Not.Null,
                "TrackData non assigné (régénérer la scène via le menu)");

            VehicleController controller = GameObject.Find("Vehicle")?.GetComponent<VehicleController>();
            Assert.That(controller, Is.Not.Null, "VehicleController absent");
            Assert.That(controller.Vehicle, Is.Not.Null, "véhicule non initialisé");
            Assert.That(controller.ChassisVisual, Is.Not.Null, "visuel du châssis absent");
            Assert.That(controller.WheelVisuals.Length, Is.EqualTo(4));

            // Laisse le véhicule se poser sur ses suspensions au spawn.
            yield return new WaitForSeconds(0.5f);

            SurfaceCircuitData data = JsonUtility.FromJson<SurfaceCircuitData>(bootstrap.TrackData.text);
            Assert.That(data, Is.Not.Null);
            Assert.That(data.Probes.Length, Is.GreaterThanOrEqualTo(6));

            for (int i = 0; i < data.Probes.Length; i++)
            {
                SurfaceCircuitProbe probe = data.Probes[i];
                SurfaceType resolved = SurfaceZone.Resolve(new Vector3(probe.X, 0f, probe.Z));
                Assert.That((int)resolved, Is.EqualTo(probe.Surface),
                    $"sonde {probe.Label} en ({probe.X:0.0}, {probe.Z:0.0})");
            }

            // Le véhicule repose sur l'asphalte au spawn, sans partir en crabe.
            SurfaceType spawnSurface = SurfaceZone.Resolve(new Vector3(data.Spawn.X, 0f, data.Spawn.Z));
            Assert.That(spawnSurface, Is.EqualTo(SurfaceType.Asphalt), "le spawn doit être sur l'asphalte");
            Assert.That(controller.Vehicle.Center.IsFinite, Is.True);
            Assert.That(controller.Vehicle.Center.Y, Is.GreaterThan(0.2f),
                "le véhicule est trop bas / passé sous le sol");
            Assert.That(Mathf.Abs(controller.Vehicle.Forward.X), Is.LessThan(0.15f),
                "le véhicule part en crabe au spawn");
        }
    }
}
