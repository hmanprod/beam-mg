using System.Collections;
using BeamMG.Runtime.Vehicle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BeamMG.Tests.PlayMode
{
    /// <summary>
    /// AudioMixer P3 : les sources du véhicule sont routées vers les groupes
    /// Engine et SFX de BeamMGAudioMixer, et les volumes maître/moteur/effets
    /// passent par les paramètres exposés du mixer (mute compris).
    /// </summary>
    public sealed class AudioMixerPlayModeTests
    {
        [UnityTest]
        public IEnumerator AudioMixer_RoutesSourcesAndControlsMasterEngineSfx()
        {
            GameAudio.Reset();
            yield return null;
            Assert.That(GameAudio.HasMixer, Is.True,
                "BeamMGAudioMixer doit être chargé depuis Resources/BeamMG/Audio");

            SceneManager.LoadScene("TestMap");
            yield return null;
            yield return null;
            yield return new WaitForSeconds(0.2f);

            VehicleController controller =
                GameObject.Find("Vehicle").GetComponent<VehicleController>();
            Assert.That(controller, Is.Not.Null);
            VehicleAudio audio = controller.GetComponent<VehicleAudio>();
            Assert.That(audio, Is.Not.Null, "VehicleAudio absent du véhicule");
            Assert.That(audio.EngineOutput, Is.Not.Null, "EngineAudioOutput absent");
            AudioSource engineSource = audio.EngineOutput.GetComponent<AudioSource>();
            Assert.That(engineSource, Is.Not.Null);
            Assert.That(engineSource.outputAudioMixerGroup, Is.Not.Null);
            Assert.That(engineSource.outputAudioMixerGroup.name, Is.EqualTo("Engine"));

            AudioSource[] sfxSources =
            {
                audio.ScreechSource, audio.RollingSource, audio.WindSource,
                audio.CrashSource, audio.BeamSource,
            };
            for (int i = 0; i < sfxSources.Length; i++)
            {
                Assert.That(sfxSources[i], Is.Not.Null);
                Assert.That(sfxSources[i].outputAudioMixerGroup, Is.Not.Null,
                    $"source SFX {i} sans groupe mixer");
                Assert.That(sfxSources[i].outputAudioMixerGroup.name, Is.EqualTo("SFX"));
            }

            try
            {
                GameAudio.SetMasterVolume(0.8f);
                GameAudio.SetEngineVolume(0.5f);
                GameAudio.SetSfxVolume(0.25f);
                Assert.That(AudioListener.volume, Is.EqualTo(1f).Within(0.01f),
                    "le mixer gère l'atténuation, pas AudioListener");
                AssertMixer("MasterVolume", 0.8f);
                AssertMixer("EngineVolume", 0.5f);
                AssertMixer("SFXVolume", 0.25f);

                // Le mute coupe le maître sans écraser les volumes par canal.
                GameAudio.SetMuted(true);
                AssertMixer("MasterVolume", 0f);
                AssertMixer("EngineVolume", 0.5f);
                AssertMixer("SFXVolume", 0.25f);
                Assert.That(GameAudio.AppliedVolume, Is.EqualTo(0f));
                GameAudio.SetMuted(false);
                AssertMixer("MasterVolume", 0.8f);

                GameSettings_ApplyAudio_RoutesChannels();
            }
            finally
            {
                GameAudio.Reset();
            }

            AssertMixer("MasterVolume", 1f);
            AssertMixer("EngineVolume", 1f);
            AssertMixer("SFXVolume", 1f);
        }

        private static void GameSettings_ApplyAudio_RoutesChannels()
        {
            BeamMG.Gameplay.GameSettings.Data.MasterVolume = 0.9f;
            BeamMG.Gameplay.GameSettings.Data.EngineVolume = 0.4f;
            BeamMG.Gameplay.GameSettings.Data.SfxVolume = 0.3f;
            BeamMG.Gameplay.GameSettings.ApplyAudio();
            AssertMixer("MasterVolume", 0.9f);
            AssertMixer("EngineVolume", 0.4f);
            AssertMixer("SFXVolume", 0.3f);
        }

        private static void AssertMixer(string parameter, float expected)
        {
            Assert.That(GameAudio.TryGetMixerVolume(parameter, out float linear), Is.True,
                $"paramètre mixer {parameter} introuvable");
            Assert.That(linear, Is.EqualTo(expected).Within(0.02f),
                $"paramètre {parameter} : {linear:0.000} au lieu de {expected:0.000}");
        }
    }
}
