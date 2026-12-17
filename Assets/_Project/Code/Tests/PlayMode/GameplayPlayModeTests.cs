using System.Collections;
using BeamMG.Gameplay;
using BeamMG.Runtime.Maps;
using BeamMG.Runtime.Vehicle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BeamMG.Tests.PlayMode
{
    /// <summary>
    /// P3 en conditions réelles : le GameDirector est créé automatiquement,
    /// la pause fige la simulation (timeScale 0) et la reprise la relance,
    /// les réglages sont sauvegardés dans persistentDataPath.
    /// </summary>
    public sealed class GameplayPlayModeTests
    {
        [UnityTest]
        public IEnumerator GameDirector_BootstrapsAndPausesSimulation()
        {
            SceneManager.LoadScene("TestMap");
            yield return null;
            yield return null;
            yield return new WaitForSeconds(0.3f);

            GameDirector director = Object.FindAnyObjectByType<GameDirector>();
            Assert.That(director, Is.Not.Null, "GameDirector absent (bootstrap RuntimeInitializeOnLoad)");
            Assert.That(Time.timeScale, Is.EqualTo(1f).Within(0.001f));

            VehicleController controller = GameObject.Find("Vehicle")?.GetComponent<VehicleController>();
            Assert.That(controller, Is.Not.Null);
            controller.InputEnabled = false;
            controller.AutoSimulate = true;

            yield return new WaitForSeconds(0.2f);
            BeamMG.Simulation.Float3 before = controller.Vehicle.Center;

            director.SetPaused(true);
            Assert.That(Time.timeScale, Is.EqualTo(0f));
            Assert.That(director.IsPaused, Is.True);

            yield return new WaitForSecondsRealtime(0.35f);

            BeamMG.Simulation.Float3 during = controller.Vehicle.Center;
            Assert.That((during - before).Magnitude, Is.LessThan(0.002f),
                "la simulation doit être figée pendant la pause");

            director.SetPaused(false);
            Assert.That(Time.timeScale, Is.EqualTo(1f).Within(0.001f));
            Assert.That(director.IsPaused, Is.False);

            yield return new WaitForSeconds(0.2f);
            BeamMG.Simulation.Float3 after = controller.Vehicle.Center;
            Assert.That((after - during).Magnitude, Is.GreaterThan(0.0005f),
                "la simulation doit repartir après la reprise");
            controller.InputEnabled = true;
        }

        [UnityTest]
        public IEnumerator GameDirector_SettingsPersistOnDisk()
        {
            SceneManager.LoadScene("TestMap");
            yield return null;
            yield return new WaitForSeconds(0.2f);

            GameDirector director = Object.FindAnyObjectByType<GameDirector>();
            Assert.That(director, Is.Not.Null);

            float previousVolume = GameSettings.Data.MasterVolume;
            try
            {
                GameSettings.Data.MasterVolume = 0.33f;
                director.SaveSettings();
                Assert.That(System.IO.File.Exists(GameSettings.DefaultPath), Is.True,
                    "settings.json doit être écrit dans persistentDataPath");

                GameSettings.Data.MasterVolume = 1f;
                GameSettings.Load();
                Assert.That(GameSettings.Data.MasterVolume, Is.EqualTo(0.33f).Within(0.001f),
                    "les réglages sauvegardés doivent être relus");
            }
            finally
            {
                GameSettings.Data.MasterVolume = previousVolume;
                GameSettings.ApplyAudio();
                director.SaveSettings();
            }
        }

        [UnityTest]
        public IEnumerator MapHub_Travel_ShowsAsyncLoadingThenLoadsScene()
        {
            SceneManager.LoadScene("TestMap");
            yield return null;
            yield return null;
            yield return new WaitForSeconds(0.2f);

            MapHub hub = Object.FindAnyObjectByType<MapHub>();
            Assert.That(hub, Is.Not.Null);
            hub.Travel();
            Assert.That(hub.IsTravelling, Is.True, "le chargement asynchrone doit être engagé");

            yield return null;
            yield return new WaitForSeconds(0.4f);

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("SurfaceCircuit"));
            MapHub next = Object.FindAnyObjectByType<MapHub>();
            Assert.That(next, Is.Not.Null);
            Assert.That(next.IsTravelling, Is.False);
        }
    }
}
