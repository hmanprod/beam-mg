using System;
using BeamMG.Simulation.Vehicle;
using UnityEngine;

namespace BeamMG.Runtime.Vehicle
{
    /// <summary>
    /// Audio procédural du véhicule : boucle moteur (tonalité fonction de la
    /// vitesse et du gaz) et grincement de pneus (bruit + tonalité aiguë quand
    /// une roue glisse ou que le frein à main bloque l'arrière).
    /// Aucun asset audio externe : les clips sont synthétisés au démarrage.
    /// </summary>
    public sealed class VehicleAudio : MonoBehaviour
    {
        public SoftBodyVehicle Vehicle;
        public AudioSource EngineSource;
        public AudioSource ScreechSource;
        public float MaxEngineVolume = 0.32f;
        public float MaxScreechVolume = 0.45f;

        private float _engineVolume;
        private float _screechVolume;

        public void Initialize(SoftBodyVehicle vehicle)
        {
            Vehicle = vehicle;

            if (EngineSource == null)
                EngineSource = gameObject.AddComponent<AudioSource>();
            if (ScreechSource == null)
                ScreechSource = gameObject.AddComponent<AudioSource>();

            ConfigureSource(EngineSource, CreateEngineClip());
            ConfigureSource(ScreechSource, CreateScreechClip());

            _engineVolume = 0f;
            _screechVolume = 0f;
            EngineSource.volume = 0f;
            ScreechSource.volume = 0f;

            if (Application.isPlaying)
            {
                EngineSource.Play();
                ScreechSource.Play();
            }
        }

        private static void ConfigureSource(AudioSource source, AudioClip clip)
        {
            source.clip = clip;
            source.loop = true;
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.dopplerLevel = 0f;
            source.volume = 0f;
            source.pitch = 1f;
        }

        private void Update()
        {
            if (Vehicle == null || EngineSource == null || ScreechSource == null)
                return;

            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            float speed = Mathf.Abs(Vehicle.Speed);
            float speed01 = Mathf.Clamp01(speed / 42f);
            float throttle = Mathf.Clamp01(Vehicle.Throttle);

            float engineTarget =
                Mathf.Lerp(0.35f, 1f, speed01) * (0.55f + 0.45f * throttle);
            _engineVolume = Mathf.Lerp(
                _engineVolume,
                engineTarget,
                1f - Mathf.Exp(-6f * dt));
            EngineSource.volume = _engineVolume * MaxEngineVolume;
            EngineSource.pitch = Mathf.Clamp(
                0.72f + speed01 * 1.75f + throttle * 0.08f,
                0.6f,
                2.6f);

            float slip = 0f;
            int grounded = 0;
            for (int i = 0; i < Vehicle.Wheels.Length; i++)
            {
                Wheel wheel = Vehicle.Wheels[i];
                if (!wheel.IsGrounded)
                    continue;

                grounded++;
                slip = Mathf.Max(slip, Mathf.Abs(wheel.SlipAngle));
                slip = Mathf.Max(slip, Mathf.Max(0f, Mathf.Abs(wheel.SlipRatio) - 0.13f));
            }

            float handbrakeSlip = Vehicle.Handbrake > 0.1f
                ? Vehicle.Handbrake * 0.35f
                : 0f;
            float intensity = Mathf.Clamp01(slip * 2.2f + handbrakeSlip);
            float screechTarget = grounded > 0
                ? intensity * Mathf.Clamp01(speed / 6f)
                : 0f;

            _screechVolume = Mathf.Lerp(
                _screechVolume,
                screechTarget,
                1f - Mathf.Exp(-10f * dt));
            ScreechSource.volume = _screechVolume * MaxScreechVolume;
            ScreechSource.pitch = 0.85f + 0.4f * Mathf.Clamp01(slip * 2f);
        }

        /// <summary>Boucle moteur 2 s à 55 Hz (4 cylindres au ralenti).</summary>
        public static AudioClip CreateEngineClip(int sampleRate = 44100, float seconds = 2f)
        {
            int sampleCount = Mathf.Max(1, Mathf.RoundToInt(sampleRate * seconds));
            var data = new float[sampleCount];
            var random = new System.Random(4242);
            double baseFrequency = 55.0;

            for (int i = 0; i < sampleCount; i++)
            {
                double t = i / (double)sampleRate;
                double phase = 2.0 * Math.PI * baseFrequency * t;

                double sample =
                    0.46 * Math.Sin(phase) +
                    0.24 * Math.Sin(2.0 * phase + 0.4) +
                    0.12 * Math.Sin(3.0 * phase + 1.1) +
                    0.10 * Math.Sin(0.5 * phase);

                // Légère pulsation de combustion.
                double pulse = 0.85 + 0.15 * Math.Sin(2.0 * Math.PI * 27.5 * t);
                sample *= pulse;
                sample += (random.NextDouble() * 2.0 - 1.0) * 0.035;

                data[i] = (float)(sample * 0.55);
            }

            Normalize(data, 0.85f);
            return BuildClip("EngineLoop", data, sampleRate);
        }

        /// <summary>Boucle de grincement : tonalité aiguë modulée + bruit filtré.</summary>
        public static AudioClip CreateScreechClip(int sampleRate = 44100, float seconds = 2f)
        {
            int sampleCount = Mathf.Max(1, Mathf.RoundToInt(sampleRate * seconds));
            var data = new float[sampleCount];
            var random = new System.Random(1337);
            double previousNoise = 0.0;

            for (int i = 0; i < sampleCount; i++)
            {
                double t = i / (double)sampleRate;
                double wobble =
                    0.65 * Math.Sin(2.0 * Math.PI * 6.5 * t) +
                    0.25 * Math.Sin(2.0 * Math.PI * 11.0 * t);

                double tone1 = Math.Sin(2.0 * Math.PI * 1180.0 * t + wobble * 2.0);
                double tone2 = Math.Sin(2.0 * Math.PI * 1720.0 * t + wobble * 0.7);

                double white = random.NextDouble() * 2.0 - 1.0;
                double filtered = white - 0.7 * previousNoise;
                previousNoise = white;

                double sample = 0.42 * tone1 + 0.18 * tone2 + 0.22 * filtered;
                sample *= 0.75 + 0.25 * Math.Sin(2.0 * Math.PI * 8.5 * t);

                data[i] = (float)(sample * 0.5);
            }

            Normalize(data, 0.85f);
            return BuildClip("TireScreechLoop", data, sampleRate);
        }

        private static void Normalize(float[] data, float peakTarget)
        {
            float peak = 0f;
            for (int i = 0; i < data.Length; i++)
                peak = Mathf.Max(peak, Mathf.Abs(data[i]));

            if (peak <= 1e-5f)
                return;

            float scale = peakTarget / peak;
            for (int i = 0; i < data.Length; i++)
                data[i] *= scale;
        }

        private static AudioClip BuildClip(string name, float[] data, int sampleRate)
        {
            AudioClip clip = AudioClip.Create(name, data.Length, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
