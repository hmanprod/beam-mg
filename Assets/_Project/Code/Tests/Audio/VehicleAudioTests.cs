using BeamMG.Runtime.Vehicle;
using NUnit.Framework;
using UnityEngine;

namespace BeamMG.Tests.Audio
{
    public sealed class VehicleAudioTests
    {
        [Test]
        public void EngineClip_IsFiniteAndAudible()
        {
            AudioClip clip = VehicleAudio.CreateEngineClip(44100, 0.25f);
            Assert.That(clip, Is.Not.Null);
            Assert.That(clip.channels, Is.EqualTo(1));
            Assert.That(clip.frequency, Is.EqualTo(44100));
            AssertSamplesValid(clip, "moteur");
        }

        [Test]
        public void ScreechClip_IsFiniteAndAudible()
        {
            AudioClip clip = VehicleAudio.CreateScreechClip(44100, 0.25f);
            Assert.That(clip, Is.Not.Null);
            Assert.That(clip.channels, Is.EqualTo(1));
            Assert.That(clip.frequency, Is.EqualTo(44100));
            AssertSamplesValid(clip, "grincement");
        }

        private static void AssertSamplesValid(AudioClip clip, string label)
        {
            var data = new float[clip.samples];
            Assert.That(clip.GetData(data, 0), Is.True);
            Assert.That(data.Length, Is.GreaterThan(1000));

            float peak = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                Assert.That(float.IsNaN(data[i]) || float.IsInfinity(data[i]), Is.False,
                    $"{label} : échantillon non fini à {i}");
                peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            }

            Assert.That(peak, Is.GreaterThan(0.1f),
                $"{label} : clip silencieux");
        }
    }
}
