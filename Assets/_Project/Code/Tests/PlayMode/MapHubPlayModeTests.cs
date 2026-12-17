using System.Collections;
using BeamMG.Runtime.Maps;
using BeamMG.Runtime.Vehicle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BeamMG.Tests.PlayMode
{
    /// <summary>
    /// Vérifie le hub de navigation : chaque scène de map contient un MapHub et
    /// son portail, et Travel() charge bien l'autre scène (SurfaceCircuit ⇄ TestMap).
    /// </summary>
    public sealed class MapHubPlayModeTests
    {
        [UnityTest]
        public IEnumerator TestMap_Travel_LoadsSurfaceCircuit_WithHubAndPortal()
        {
            SceneManager.LoadScene("TestMap");
            yield return null;
            yield return null;
            yield return new WaitForSeconds(0.2f);

            MapHub hub = Object.FindAnyObjectByType<MapHub>();
            Assert.That(hub, Is.Not.Null, "MapHub absent de TestMap");
            Assert.That(hub.OtherScene, Is.EqualTo("SurfaceCircuit"));
            Assert.That(hub.OtherLabel, Is.EqualTo("Pamela"));
            Assert.That(GameObject.Find("MapPortal_Pamela"), Is.Not.Null, "portail Pamela absent");
            // Portail près du spawn (0,-250), pas au bout de la map.
            Assert.That(Vector3.Distance(hub.PortalPosition, new Vector3(0f, 0f, -250f)),
                Is.LessThan(20f), "le portail TestMap doit être proche du spawn");

            hub.Travel();
            yield return null;
            yield return new WaitForSeconds(0.3f);

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("SurfaceCircuit"));
            MapHub other = Object.FindAnyObjectByType<MapHub>();
            Assert.That(other, Is.Not.Null, "MapHub absent de SurfaceCircuit");
            Assert.That(other.OtherScene, Is.EqualTo("TestMap"));
            Assert.That(GameObject.Find("MapPortal_TestMap"), Is.Not.Null, "portail retour absent");
        }

        [UnityTest]
        public IEnumerator Mute_PersistsAcrossMapTravel()
        {
            GameAudio.Reset();
            SceneManager.LoadScene("TestMap");
            yield return null;
            yield return null;
            yield return new WaitForSeconds(0.2f);

            VehicleController controller = GameObject.Find("Vehicle")?.GetComponent<VehicleController>();
            Assert.That(controller, Is.Not.Null);
            controller.ToggleMute();
            Assert.That(controller.AudioMuted, Is.True);
            AssertMutedOutput();

            MapHub hub = Object.FindAnyObjectByType<MapHub>();
            Assert.That(hub, Is.Not.Null);
            hub.Travel();
            yield return null;
            yield return new WaitForSeconds(0.3f);

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("SurfaceCircuit"));
            VehicleController next = GameObject.Find("Vehicle")?.GetComponent<VehicleController>();
            Assert.That(next, Is.Not.Null);
            Assert.That(next.AudioMuted, Is.True,
                "le HUD du nouveau contrôleur doit refléter le mute global");
            Assert.That(GameAudio.AppliedVolume, Is.EqualTo(0f).Within(0.01f),
                "le volume doit rester coupé après le changement de carte");
            if (GameAudio.HasMixer)
            {
                Assert.That(GameAudio.TryGetMixerVolume("MasterVolume", out float mutedLinear), Is.True);
                Assert.That(mutedLinear, Is.EqualTo(0f).Within(0.01f));
            }
            else
            {
                Assert.That(AudioListener.volume, Is.EqualTo(0f).Within(0.01f));
            }

            next.ToggleMute();
            Assert.That(next.AudioMuted, Is.False);
            if (GameAudio.HasMixer)
            {
                Assert.That(GameAudio.TryGetMixerVolume("MasterVolume", out float restored), Is.True);
                Assert.That(restored, Is.EqualTo(1f).Within(0.01f));
            }
            else
            {
                Assert.That(AudioListener.volume, Is.EqualTo(1f).Within(0.01f));
            }
            GameAudio.Reset();
        }

        private static void AssertMutedOutput()
        {
            Assert.That(GameAudio.AppliedVolume, Is.EqualTo(0f).Within(0.01f));
            if (GameAudio.HasMixer)
            {
                Assert.That(GameAudio.TryGetMixerVolume("MasterVolume", out float linear), Is.True);
                Assert.That(linear, Is.EqualTo(0f).Within(0.01f));
            }
            else
            {
                Assert.That(AudioListener.volume, Is.EqualTo(0f).Within(0.01f));
            }
        }

        [UnityTest]
        public IEnumerator SurfaceCircuit_Travel_LoadsTestMap_WithHubAndPortal()
        {
            SceneManager.LoadScene("SurfaceCircuit");
            yield return null;
            yield return null;
            yield return new WaitForSeconds(0.2f);

            MapHub hub = Object.FindAnyObjectByType<MapHub>();
            Assert.That(hub, Is.Not.Null, "MapHub absent de SurfaceCircuit");
            Assert.That(hub.OtherScene, Is.EqualTo("TestMap"));
            Assert.That(GameObject.Find("MapPortal_TestMap"), Is.Not.Null, "portail retour absent");
            Assert.That(Vector3.Distance(hub.PortalPosition, new Vector3(-178.557f, 0f, -65.369f)),
                Is.LessThan(20f), "le portail Pamela doit être proche du spawn");

            hub.Travel();
            yield return null;
            yield return new WaitForSeconds(0.3f);

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("TestMap"));
            MapHub other = Object.FindAnyObjectByType<MapHub>();
            Assert.That(other, Is.Not.Null, "MapHub absent de TestMap");
            Assert.That(other.OtherScene, Is.EqualTo("SurfaceCircuit"));
            Assert.That(GameObject.Find("MapPortal_Pamela"), Is.Not.Null, "portail Pamela absent");
        }
    }
}
