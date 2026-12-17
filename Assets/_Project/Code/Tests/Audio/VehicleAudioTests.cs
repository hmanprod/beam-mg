using System;
using BeamMG.Runtime.Vehicle;
using BeamMG.Simulation.Audio;
using NUnit.Framework;
using UnityEngine;

namespace BeamMG.Tests.Audio
{
    public sealed class VehicleAudioTests
    {
        private const int SampleRate = 44100;

        [Test]
        public void EngineSynth_RendersFiniteBoundedSignal()
        {
            var synth = new EngineSynth(SampleRate, 4, 800f);
            float[] buffer = RenderMono(synth, 0.5f, new EngineAudioParams
            {
                Rpm = 3000f,
                Throttle = 1f,
                Load = 1f,
            });

            float peak = 0f;
            for (int i = 0; i < buffer.Length; i++)
            {
                Assert.That(float.IsNaN(buffer[i]) || float.IsInfinity(buffer[i]), Is.False,
                    $"échantillon non fini à {i}");
                peak = Math.Max(peak, Math.Abs(buffer[i]));
            }

            Assert.That(peak, Is.GreaterThan(0.05f), "signal moteur silencieux");
            Assert.That(peak, Is.LessThan(0.95f), "signal moteur saturé");
        }

        [Test]
        public void EngineSynth_FiringFrequencyFollowsRpm()
        {
            float[] rpms = { 1500f, 3000f, 5000f };
            for (int r = 0; r < rpms.Length; r++)
            {
                float rpm = rpms[r];
                float firing = rpm / 30f; // 4 cylindres 4 temps : 2 tirs par tour
                var synth = new EngineSynth(SampleRate, 4, 800f);
                float[] buffer = RenderMono(synth, 0.5f, new EngineAudioParams
                {
                    Rpm = rpm,
                    Throttle = 1f,
                    Load = 1f,
                });

                float atFiring = Goertzel(buffer, SampleRate, firing);
                float offFiring = Goertzel(buffer, SampleRate, firing * 1.37f);
                float atHalf = Goertzel(buffer, SampleRate, firing * 0.5f);

                Assert.That(atFiring, Is.GreaterThan(offFiring * 3f),
                    $"rpm={rpm} : la fréquence de tir {firing:0} Hz ne domine pas le bruit hors harmonique");
                Assert.That(atFiring, Is.GreaterThan(atHalf * 1.05f),
                    $"rpm={rpm} : l'ordre de tir devrait dominer l'ordre 1");
                Assert.That(synth.FiringFrequency, Is.EqualTo(firing).Within(firing * 0.05f + 0.5f));
            }
        }

        [Test]
        public void EngineSynth_LoadIncreasesLoudness()
        {
            var quietSynth = new EngineSynth(SampleRate, 4, 800f);
            float[] quiet = RenderMono(quietSynth, 0.3f, new EngineAudioParams
            {
                Rpm = 2500f,
                Throttle = 0.15f,
                Load = 0.15f,
            });

            var loudSynth = new EngineSynth(SampleRate, 4, 800f);
            float[] loud = RenderMono(loudSynth, 0.3f, new EngineAudioParams
            {
                Rpm = 2500f,
                Throttle = 1f,
                Load = 1f,
            });

            Assert.That(Rms(loud), Is.GreaterThan(Rms(quiet) * 1.4f),
                "la charge n'augmente pas le volume moteur");
        }

        [Test]
        public void EngineSynth_ShiftCutMutesOutput()
        {
            var normalSynth = new EngineSynth(SampleRate, 4, 800f);
            float[] normal = RenderMono(normalSynth, 0.3f, new EngineAudioParams
            {
                Rpm = 4000f,
                Throttle = 1f,
                Load = 0.8f,
                ShiftCut = 0f,
            });

            var cutSynth = new EngineSynth(SampleRate, 4, 800f);
            float[] cut = RenderMono(cutSynth, 0.3f, new EngineAudioParams
            {
                Rpm = 4000f,
                Throttle = 0f,
                Load = 0.1f,
                ShiftCut = 1f,
            });

            Assert.That(Rms(cut), Is.LessThan(Rms(normal) * 0.5f),
                "la coupure de passage ne réduit pas le son");
        }

        [Test]
        public void EngineSynth_IsContinuousAcrossBuffers()
        {
            var synth = new EngineSynth(SampleRate, 4, 800f);
            var parameters = new EngineAudioParams
            {
                Rpm = 3200f,
                Throttle = 0.8f,
                Load = 0.8f,
            };

            var first = new float[512];
            var second = new float[512];
            synth.Render(first, 1, in parameters);
            synth.Render(second, 1, in parameters);

            float jump = Math.Abs(second[0] - first[first.Length - 1]);
            Assert.That(jump, Is.LessThan(0.25f),
                "discontinuité audible entre deux blocs audio");
        }

        [Test]
        public void TireSlipAudio_IgnoresNormalCornering_TriggersOnRealSliding()
        {
            const float peak = 0.118f;
            // Virage normal : dérive 0,10 rad à 15 m/s -> aucun crissement.
            Assert.That(TireSlipAudio.ScreechIntensity(0.10f, 0.1f, 15f, 0f, 1f, peak),
                Is.EqualTo(0f), "un virage normal ne doit pas crisser");
            // Début de glissement : dérive 0,20 rad -> léger crissement.
            float light = TireSlipAudio.ScreechIntensity(0.20f, 0.1f, 15f, 0f, 1f, peak);
            // Grosse glisse : dérive 0,45 rad -> crissement fort.
            float heavy = TireSlipAudio.ScreechIntensity(0.45f, 0.1f, 15f, 0f, 1f, peak);
            Assert.That(light, Is.GreaterThan(0f).And.LessThan(heavy));
            Assert.That(heavy, Is.GreaterThan(0.6f));
            // À l'arrêt / parking, pas de crissement.
            Assert.That(TireSlipAudio.ScreechIntensity(0.45f, 0.5f, 0.5f, 1f, 1f, peak),
                Is.EqualTo(0f));
            // Burnout / blocage longitudinal.
            Assert.That(TireSlipAudio.ScreechIntensity(0.05f, 0.9f, 12f, 0f, 1f, peak),
                Is.GreaterThan(0.4f));
            // Surface meuble : atténué.
            float asphalt = TireSlipAudio.ScreechIntensity(0.45f, 0.1f, 15f, 0f, 1f, peak);
            float dirt = TireSlipAudio.ScreechIntensity(0.45f, 0.1f, 15f, 0f, 0.45f, peak);
            Assert.That(dirt, Is.LessThan(asphalt));
        }

        [Test]
        public void TireSlipAudio_ScreechPitch_RisesWithSpeedAndBraking()
        {
            float low = TireSlipAudio.ScreechPitch(5f, 1f, 0.8f);
            float fast = TireSlipAudio.ScreechPitch(30f, 1f, 0.8f);
            float fastCoast = TireSlipAudio.ScreechPitch(30f, 0f, 0.8f);
            Assert.That(fast, Is.GreaterThan(low + 0.05f),
                "le crissement freiné doit être plus aigu à haute vitesse");
            Assert.That(fast, Is.GreaterThan(fastCoast),
                "freiner à haute vitesse doit élever légèrement la hauteur");
            Assert.That(fast, Is.LessThan(1.35f), "pitch trop extrême");
        }

        [Test]
        public void ScreechClip_IsFiniteAndAudible()
        {
            AudioClip clip = VehicleAudio.CreateScreechClip(44100, 0.25f);
            Assert.That(clip, Is.Not.Null);
            Assert.That(clip.channels, Is.EqualTo(1));
            Assert.That(clip.frequency, Is.EqualTo(44100));

            var data = new float[clip.samples];
            Assert.That(clip.GetData(data, 0), Is.True);
            Assert.That(data.Length, Is.GreaterThan(1000));

            float peak = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                Assert.That(float.IsNaN(data[i]) || float.IsInfinity(data[i]), Is.False,
                    $"grincement : échantillon non fini à {i}");
                peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            }

            Assert.That(peak, Is.GreaterThan(0.1f), "grincement silencieux");
        }

        [Test]
        public void EventClips_AreFiniteAndAudible()
        {
            AssertClipValid(VehicleAudio.CreateCrashClip(44100, 0.25f), "crash");
            AssertClipValid(VehicleAudio.CreateBeamBreakClip(44100, 0.2f), "craquement beam");
            AssertClipValid(VehicleAudio.CreateWindClip(44100, 0.25f), "vent");
        }

        [Test]
        public void RollingClips_AreFiniteAndAudibleForEachSurface()
        {
            SurfaceType[] surfaces =
            {
                SurfaceType.Asphalt,
                SurfaceType.Gravel,
                SurfaceType.Dirt,
                SurfaceType.Wet,
            };

            for (int i = 0; i < surfaces.Length; i++)
                AssertClipValid(VehicleAudio.CreateRollingClip(surfaces[i], 44100, 0.25f), "roulement " + surfaces[i]);
        }

        private static void AssertClipValid(AudioClip clip, string label)
        {
            Assert.That(clip, Is.Not.Null, label);
            var data = new float[clip.samples];
            Assert.That(clip.GetData(data, 0), Is.True);
            float peak = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                Assert.That(float.IsNaN(data[i]) || float.IsInfinity(data[i]), Is.False,
                    $"{label} : échantillon non fini à {i}");
                peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            }
            Assert.That(peak, Is.GreaterThan(0.05f), $"{label} : clip silencieux");
            Assert.That(peak, Is.LessThan(1.0f), $"{label} : clip saturé");
        }

        private static float[] RenderMono(
            EngineSynth synth,
            float seconds,
            EngineAudioParams parameters)
        {
            int frames = Mathf.RoundToInt(SampleRate * seconds);
            var data = new float[frames];
            synth.Render(data, 1, in parameters);
            return data;
        }

        private static float Rms(float[] data)
        {
            double sum = 0.0;
            for (int i = 0; i < data.Length; i++)
                sum += data[i] * data[i];
            return (float)Math.Sqrt(sum / Math.Max(1, data.Length));
        }

        private static float Goertzel(float[] data, int sampleRate, float frequency)
        {
            double omega = 2.0 * Math.PI * frequency / sampleRate;
            double coeff = 2.0 * Math.Cos(omega);
            double s0 = 0.0, s1 = 0.0, s2 = 0.0;

            for (int i = 0; i < data.Length; i++)
            {
                s0 = data[i] + coeff * s1 - s2;
                s2 = s1;
                s1 = s0;
            }

            double power = s1 * s1 + s2 * s2 - coeff * s1 * s2;
            return (float)(Math.Sqrt(Math.Max(0.0, power)) / Math.Max(1, data.Length));
        }
    }
}
