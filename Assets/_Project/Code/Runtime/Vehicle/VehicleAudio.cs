using System;
using BeamMG.Simulation.Audio;
using BeamMG.Simulation.Vehicle;
using UnityEngine;

namespace BeamMG.Runtime.Vehicle
{
    /// <summary>
    /// Audio du véhicule : moteur en synthèse temps réel (EngineSynth sur un
    /// GameObject enfant dédié) piloté par la chaîne cinématique, et
    /// grincement de pneus procédural déclenché par le slip / frein à main.
    /// Aucun asset audio externe.
    /// </summary>
    public sealed class VehicleAudio : MonoBehaviour
    {
        public SoftBodyVehicle Vehicle;
        public AudioSource ScreechSource;
        public EngineAudioOutput EngineOutput;
        public float MaxScreechVolume = 0.38f;

        private float _screechVolume;

        public void Initialize(SoftBodyVehicle vehicle)
        {
            Vehicle = vehicle;

            if (ScreechSource == null)
                ScreechSource = gameObject.AddComponent<AudioSource>();

            ScreechSource.clip = CreateScreechClip();
            ScreechSource.loop = true;
            ScreechSource.playOnAwake = false;
            ScreechSource.spatialBlend = 0f;
            ScreechSource.dopplerLevel = 0f;
            ScreechSource.volume = 0f;
            ScreechSource.pitch = 1f;

            if (EngineOutput == null)
            {
                var engineGo = new GameObject("EngineAudio");
                engineGo.transform.SetParent(transform, false);
                engineGo.AddComponent<AudioSource>();
                EngineOutput = engineGo.AddComponent<EngineAudioOutput>();
            }

            int sampleRate = AudioSettings.outputSampleRate > 0
                ? AudioSettings.outputSampleRate
                : 48000;
            EngineOutput.Initialize(
                sampleRate,
                vehicle.Powertrain.CylinderCount,
                vehicle.Powertrain.IdleRpm);

            _screechVolume = 0f;

            if (Application.isPlaying)
                ScreechSource.Play();
        }

        private void Update()
        {
            if (Vehicle == null || ScreechSource == null || EngineOutput == null)
                return;

            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            Powertrain powertrain = Vehicle.Powertrain;

            float speed = Mathf.Abs(Vehicle.Speed);
            EngineAudioParams parameters = new EngineAudioParams
            {
                Rpm = powertrain.Rpm,
                Throttle = powertrain.EffectiveThrottle,
                Load = powertrain.Load,
                ClutchSlip = powertrain.ClutchSlip,
                RevLimiter = powertrain.RevLimiterActive ? 1f : 0f,
                ShiftCut = powertrain.ShiftCut,
                GearWhineHz = powertrain.GearWhineHz,
                GearWhineAmount = 0.006f * Mathf.Clamp01(speed / 40f) *
                                  (powertrain.Gear >= 1 ? 1f : 0.5f),
            };
            EngineOutput.SetParams(in parameters);

            // --- Grincement de pneus ---
            // Ne doit se déclencher que lorsque le pneu glisse vraiment
            // (au-delà de la zone de pic), pas sur un léger angle de dérive.
            float lateralSlip = 0f;
            float longitudinalSlip = 0f;
            int grounded = 0;
            for (int i = 0; i < Vehicle.Wheels.Length; i++)
            {
                Wheel wheel = Vehicle.Wheels[i];
                if (!wheel.IsGrounded)
                    continue;

                grounded++;
                lateralSlip = Mathf.Max(lateralSlip, Mathf.Abs(wheel.SlipAngle));
                longitudinalSlip = Mathf.Max(longitudinalSlip, Mathf.Abs(wheel.SlipRatio));
            }

            float lateralExcess = Mathf.Max(0f, lateralSlip - 0.09f) / 0.25f;
            float longitudinalExcess = Mathf.Max(0f, longitudinalSlip - 0.16f) / 0.35f;
            float handbrakeSlip = Vehicle.Handbrake > 0.1f
                ? Vehicle.Handbrake * 0.35f
                : 0f;
            float intensity = Mathf.Clamp01(
                lateralExcess + longitudinalExcess * 0.8f + handbrakeSlip);
            float screechTarget = grounded > 0
                ? intensity * Mathf.Clamp01(speed / 6f)
                : 0f;

            _screechVolume = Mathf.Lerp(
                _screechVolume,
                screechTarget,
                1f - Mathf.Exp(-10f * dt));
            ScreechSource.volume = _screechVolume * MaxScreechVolume;
            ScreechSource.pitch = 0.85f + 0.4f * Mathf.Clamp01(
                lateralExcess + longitudinalExcess);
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

                double sample = 0.26 * tone1 + 0.10 * tone2 + 0.42 * filtered;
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
