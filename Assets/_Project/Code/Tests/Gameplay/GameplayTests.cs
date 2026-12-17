using System.IO;
using BeamMG.Gameplay;
using BeamMG.Runtime.Vehicle;
using NUnit.Framework;
using UnityEngine;

namespace BeamMG.Tests.Gameplay
{
    /// <summary>
    /// Couche produit P3 : persistance des réglages JSON et machine à états des
    /// défis (0–100 chronométré, freinage 100–0), testées sans scène.
    /// </summary>
    public sealed class GameplayTests
    {
        private string _path;

        [SetUp]
        public void SetUp()
        {
            _path = Path.Combine(Path.GetTempPath(), $"beam-mg-settings-{System.Guid.NewGuid():N}.json");
        }

        [TearDown]
        public void TearDown()
        {
            if (File.Exists(_path))
                File.Delete(_path);
            GameAudio.Reset();
            GameSettings.Reset();
        }

        [Test]
        public void Settings_SaveThenLoad_RoundTripsValuesAndAppliesAudio()
        {
            GameSettings.Reset();
            GameSettings.Data.MasterVolume = 0.42f;
            GameSettings.Data.EngineVolume = 0.73f;
            GameSettings.Data.SfxVolume = 0.28f;
            GameSettings.Data.Muted = true;
            GameSettings.Data.BestZeroToHundred = 6.25f;
            GameSettings.Data.BestBrakingDistance = 41.5f;
            Assert.That(GameSettings.Save(_path), Is.True);
            Assert.That(File.Exists(_path), Is.True);

            GameSettings.Reset();
            Assert.That(GameSettings.Data.MasterVolume, Is.EqualTo(1f));
            Assert.That(GameAudio.Muted, Is.False);

            GameSettings.Load(_path);
            Assert.That(GameSettings.Data.MasterVolume, Is.EqualTo(0.42f).Within(0.001f));
            Assert.That(GameSettings.Data.EngineVolume, Is.EqualTo(0.73f).Within(0.001f));
            Assert.That(GameSettings.Data.SfxVolume, Is.EqualTo(0.28f).Within(0.001f));
            Assert.That(GameSettings.Data.Muted, Is.True);
            Assert.That(GameSettings.Data.BestZeroToHundred, Is.EqualTo(6.25f).Within(0.001f));
            Assert.That(GameSettings.Data.BestBrakingDistance, Is.EqualTo(41.5f).Within(0.001f));
            Assert.That(GameAudio.MasterVolume, Is.EqualTo(0.42f).Within(0.001f));
            Assert.That(GameAudio.EngineVolume, Is.EqualTo(0.73f).Within(0.001f));
            Assert.That(GameAudio.SfxVolume, Is.EqualTo(0.28f).Within(0.001f));
            Assert.That(GameAudio.Muted, Is.True, "le mute sauvegardé doit être réappliqué");
            Assert.That(GameAudio.AppliedVolume, Is.EqualTo(0f).Within(0.01f));
            // En EditMode le mixer n'a pas de thread audio pour répercuter
            // SetFloat immédiatement : la vérification des paramètres mixer
            // est faite en PlayMode (AudioMixerPlayModeTests).
            if (Application.isPlaying && GameAudio.HasMixer)
            {
                Assert.That(GameAudio.TryGetMixerVolume("MasterVolume", out float masterLinear), Is.True);
                Assert.That(masterLinear, Is.EqualTo(0f).Within(0.01f));
                Assert.That(GameAudio.TryGetMixerVolume("EngineVolume", out float engineLinear), Is.True);
                Assert.That(engineLinear, Is.EqualTo(0.73f).Within(0.01f));
                Assert.That(GameAudio.TryGetMixerVolume("SFXVolume", out float sfxLinear), Is.True);
                Assert.That(sfxLinear, Is.EqualTo(0.28f).Within(0.01f));
            }
            else if (!GameAudio.HasMixer)
            {
                Assert.That(AudioListener.volume, Is.EqualTo(0f).Within(0.01f));
            }
        }

        [Test]
        public void Settings_LoadMissingOrCorruptFile_FallsBackToDefaults()
        {
            GameSettings.Load(Path.Combine(Path.GetTempPath(), "beam-mg-absent-" + System.Guid.NewGuid().ToString("N") + ".json"));
            Assert.That(GameSettings.Data.MasterVolume, Is.EqualTo(1f));
            Assert.That(GameSettings.Data.Muted, Is.False);

            File.WriteAllText(_path, "{ ceci n'est pas du json");
            GameSettings.Load(_path);
            Assert.That(GameSettings.Data.MasterVolume, Is.EqualTo(1f),
                "un fichier corrompu doit retomber sur les valeurs par défaut");
            Assert.That(GameAudio.Muted, Is.False);
        }

        [Test]
        public void Settings_RecordsOnlyImprove()
        {
            GameSettings.Reset();
            Assert.That(GameSettings.RecordZeroToHundred(7f), Is.True);
            Assert.That(GameSettings.RecordZeroToHundred(8f), Is.False);
            Assert.That(GameSettings.Data.BestZeroToHundred, Is.EqualTo(7f).Within(0.001f));
            Assert.That(GameSettings.RecordZeroToHundred(6.4f), Is.True);
            Assert.That(GameSettings.Data.BestZeroToHundred, Is.EqualTo(6.4f).Within(0.001f));

            Assert.That(GameSettings.RecordBrakingDistance(45f), Is.True);
            Assert.That(GameSettings.RecordBrakingDistance(50f), Is.False);
            Assert.That(GameSettings.RecordBrakingDistance(0f), Is.False);
            Assert.That(GameSettings.Data.BestBrakingDistance, Is.EqualTo(45f).Within(0.001f));
        }

        [Test]
        public void Challenge_ZeroToHundred_MeasuresFromLaunchTo100()
        {
            var tracker = new DrivingChallengeTracker();
            tracker.SetScenario(GameScenario.ZeroToHundred, best: 7.5f);

            // Départ arrêté, gaz : le chrono démarre au premier mouvement.
            Assert.That(tracker.Update(1f / 60f, 0f, 1f, 0f), Is.False);
            Assert.That(tracker.IsRunning, Is.False);
            Assert.That(tracker.Update(1f / 60f, 1f, 1f, 0f), Is.False);
            Assert.That(tracker.IsRunning, Is.True);

            bool completed = false;
            float speed = 1f;
            for (int i = 0; i < 600 && !completed; i++)
            {
                speed = Mathf.Min(100f, speed + 1.5f);
                completed = tracker.Update(1f / 60f, speed, 1f, 0f);
            }

            Assert.That(completed, Is.True, "le 0–100 doit se terminer en atteignant 100 km/h");
            Assert.That(tracker.HasResult, Is.True);
            Assert.That(tracker.CurrentResult, Is.GreaterThan(0f));
            Assert.That(tracker.CurrentResult, Is.LessThan(60f));
            Assert.That(tracker.Info, Does.Contain("record 7.50"));
        }

        [Test]
        public void Challenge_ZeroToHundred_CancelsWhenStoppedBefore100()
        {
            var tracker = new DrivingChallengeTracker();
            tracker.SetScenario(GameScenario.ZeroToHundred);
            tracker.Update(1f / 60f, 5f, 1f, 0f);
            Assert.That(tracker.IsRunning, Is.True);

            tracker.Update(1f / 60f, 0.1f, 0f, 1f);
            Assert.That(tracker.IsRunning, Is.False);
            Assert.That(tracker.HasResult, Is.False);
            Assert.That(tracker.Info, Does.Contain("annulé"));
        }

        [Test]
        public void Challenge_Braking100_MeasuresDistanceFromBrakeAtSpeed()
        {
            var tracker = new DrivingChallengeTracker();
            tracker.SetScenario(GameScenario.Braking100, best: 38f);

            // Armé seulement au-dessus de 99 km/h, puis freinage.
            tracker.Update(1f / 60f, 60f, 1f, 0f);
            Assert.That(tracker.IsRunning, Is.False);
            tracker.Update(1f / 60f, 100f, 1f, 0f);
            Assert.That(tracker.IsRunning, Is.False, "il faut freiner pour lancer la mesure");
            tracker.Update(1f / 60f, 100f, 0f, 1f);
            Assert.That(tracker.IsRunning, Is.True);

            bool completed = false;
            float speed = 100f;
            for (int i = 0; i < 900 && !completed; i++)
            {
                speed = Mathf.Max(0f, speed - 2f);
                completed = tracker.Update(1f / 60f, speed, 0f, 1f);
            }

            Assert.That(completed, Is.True, "le freinage doit se terminer à l'arrêt");
            Assert.That(tracker.CurrentResult, Is.GreaterThan(5f));
            Assert.That(tracker.CurrentResult, Is.LessThan(120f));
            Assert.That(tracker.Info, Does.Contain("record 38.0"));
        }

        [Test]
        public void Challenge_ResetRun_KeepsScenarioAndBest()
        {
            var tracker = new DrivingChallengeTracker();
            tracker.SetScenario(GameScenario.ZeroToHundred, best: 6f);
            tracker.Update(1f / 60f, 2f, 1f, 0f);
            Assert.That(tracker.IsRunning, Is.True);

            tracker.ResetRun();
            Assert.That(tracker.Scenario, Is.EqualTo(GameScenario.ZeroToHundred));
            Assert.That(tracker.Best, Is.EqualTo(6f).Within(0.001f));
            Assert.That(tracker.IsRunning, Is.False);
            Assert.That(tracker.HasResult, Is.False);
            Assert.That(tracker.CurrentResult, Is.EqualTo(0f));
        }

        [Test]
        public void Challenge_FreeRoam_NeverStartsMeasurement()
        {
            var tracker = new DrivingChallengeTracker();
            tracker.SetScenario(GameScenario.FreeRoam);
            for (int i = 0; i < 60; i++)
                Assert.That(tracker.Update(1f / 60f, 120f, 1f, 0f), Is.False);
            Assert.That(tracker.IsRunning, Is.False);
            Assert.That(tracker.HasResult, Is.False);
        }
    }
}
