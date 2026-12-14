using System;

namespace BeamMG.Simulation.Audio
{
    /// <summary>Paramètres audio publiés par la chaîne cinématique vers la synthèse.</summary>
    public struct EngineAudioParams
    {
        public float Rpm;
        public float Throttle;
        public float Load;
        public float ClutchSlip;
        public float RevLimiter;
        public float ShiftCut;
        public float GearWhineHz;
        public float GearWhineAmount;
    }

    /// <summary>
    /// Synthèse procédurale temps réel d'un moteur thermique.
    /// Cœur C# pur (aucun appel UnityEngine) : peut tourner sur le thread audio
    /// via OnAudioFilterRead et être testé en EditMode.
    /// Le timbre est construit sur la fréquence de tir (RPM/60 * cylindres/2)
    /// avec des harmoniques d'ordre moteur, du bruit filtré et des événements
    /// (limiteur, coupure de passage).
    /// </summary>
    public sealed class EngineSynth
    {
        private const float TwoPi = MathF.PI * 2f;

        // Ordres par rapport au régime moteur (1 = un tour de vilebrequin).
        // Pour un 4 cylindres 4 temps, l'ordre 2 est la fréquence de tir.
        private static readonly float[] Orders =
        {
            0.5f, 1f, 1.5f, 2f, 2.5f, 3f, 4f, 5f, 6f, 8f,
        };

        private static readonly float[] BaseAmps =
        {
            0.07f, 0.20f, 0.05f, 0.42f, 0.04f, 0.16f, 0.20f, 0.06f, 0.10f, 0.04f,
        };

        public int SampleRate { get; }
        public int CylinderCount { get; }
        public float IdleRpm { get; set; }

        public float Rpm { get; private set; }
        public float FiringFrequency { get; private set; }

        private double _crankPhase;
        private float _time;
        private float _lpNoise;
        private float _whinePhase;
        private float _limiterPhase;
        private float _rpmFiltered;
        private float _loadFiltered;
        private float _throttleFiltered;
        private float _cutFiltered;
        private float _limiterFiltered;
        private float _clutchFiltered;
        private uint _rngState = 0x9E3779B9u;

        public EngineSynth(int sampleRate, int cylinderCount = 4, float idleRpm = 800f)
        {
            SampleRate = sampleRate > 0 ? sampleRate : 48000;
            CylinderCount = cylinderCount > 0 ? cylinderCount : 4;
            IdleRpm = idleRpm > 0f ? idleRpm : 800f;
            Reset(IdleRpm);
        }

        public void Reset(float rpm)
        {
            Rpm = MathF.Max(0f, rpm);
            _rpmFiltered = Rpm;
            _loadFiltered = 0f;
            _throttleFiltered = 0f;
            _cutFiltered = 0f;
            _limiterFiltered = 0f;
            _clutchFiltered = 0f;
            _crankPhase = 0.0;
            _time = 0f;
            _lpNoise = 0f;
            _whinePhase = 0f;
            _limiterPhase = 0f;
            _rngState = 0x9E3779B9u;
        }

        /// <summary>Remplit le buffer (mono dupliqué sur tous les canaux).</summary>
        public void Render(float[] data, int channels, in EngineAudioParams p)
        {
            if (data == null || channels <= 0)
                return;

            int frames = data.Length / channels;
            float invSampleRate = 1f / SampleRate;
            float smooth = 1f - MathF.Exp(-invSampleRate * 50f);

            float targetRpm = MathF.Max(0f, p.Rpm);
            float targetLoad = Clamp01(p.Load);
            float targetThrottle = Clamp01(p.Throttle);
            float targetCut = Clamp01(p.ShiftCut);
            float targetLimiter = Clamp01(p.RevLimiter);
            float targetClutch = Clamp01(p.ClutchSlip);

            for (int frame = 0; frame < frames; frame++)
            {
                _rpmFiltered += (targetRpm - _rpmFiltered) * smooth;
                _loadFiltered += (targetLoad - _loadFiltered) * smooth;
                _throttleFiltered += (targetThrottle - _throttleFiltered) * smooth;
                _cutFiltered += (targetCut - _cutFiltered) * smooth;
                _limiterFiltered += (targetLimiter - _limiterFiltered) * smooth;
                _clutchFiltered += (targetClutch - _clutchFiltered) * smooth;

                float rpm = MathF.Max(0f, _rpmFiltered);
                float crankHz = rpm / 60f;
                float firingHz = crankHz * CylinderCount * 0.5f;
                Rpm = rpm;
                FiringFrequency = firingHz;

                // Phase de vilebrequin, bouclée sur 2 tours (période des ordres 0.5).
                _crankPhase += TwoPi * crankHz * invSampleRate;
                if (_crankPhase >= TwoPi * 2f)
                    _crankPhase -= TwoPi * 2f;

                _time += invSampleRate;

                // --- Banc d'harmoniques d'ordre moteur ---
                float idleLope = Clamp01(1f - rpm / 1800f);
                float bright = 0.35f + 0.65f * _loadFiltered;
                float harmonics = 0f;
                for (int k = 0; k < Orders.Length; k++)
                {
                    float order = Orders[k];
                    float amp = BaseAmps[k];

                    if (order >= 3f)
                        amp *= 0.45f + 0.95f * bright * (0.6f + 0.4f * Clamp01(rpm / 5000f));
                    if (order <= 1f)
                        amp *= 1f + 0.35f * idleLope;

                    harmonics += amp * MathF.Sin(order * (float)_crankPhase + k * 0.7f);
                }

                harmonics *= 0.9f + 0.1f * MathF.Sin(0.5f * (float)_crankPhase);

                // --- Bruit filtré (échappement / admission) ---
                uint rng = _rngState;
                rng ^= rng << 13;
                rng ^= rng >> 17;
                rng ^= rng << 5;
                _rngState = rng;
                float white = (rng & 0xFFFFFFu) / 8388607.5f - 1f;

                _lpNoise += (white - _lpNoise) * 0.08f;
                float highNoise = white - _lpNoise;

                float noiseAmp = 0.025f + 0.075f * _loadFiltered + 0.06f * _throttleFiltered;
                float noise = _lpNoise * noiseAmp +
                              highNoise * noiseAmp * 0.30f * _throttleFiltered;

                // --- Gain global : charge, coupure de passage, limiteur ---
                float amplitude = 0.28f + 0.72f * _loadFiltered;
                float cutGain = 1f - 0.85f * _cutFiltered;
                float limiterGain = 1f;

                if (_limiterFiltered > 0.01f)
                {
                    _limiterPhase += 11f * invSampleRate;
                    if (_limiterPhase >= 1f)
                        _limiterPhase -= 1f;

                    float wave = 0.5f + 0.5f * MathF.Sin(_limiterPhase * TwoPi);
                    float smoothWave = wave * wave * (3f - 2f * wave);
                    limiterGain = 1f - _limiterFiltered * (1f - (0.25f + 0.75f * smoothWave));
                }

                float sample = (harmonics * 0.42f + noise) * amplitude * cutGain * limiterGain;

                // Léger souffle d'embrayage qui patine.
                sample += highNoise * 0.035f * _clutchFiltered * _throttleFiltered;

                // --- Sifflement de boîte ---
                if (p.GearWhineAmount > 0.0001f && p.GearWhineHz > 20f)
                {
                    _whinePhase += TwoPi * p.GearWhineHz * invSampleRate;
                    if (_whinePhase >= TwoPi)
                        _whinePhase -= TwoPi;
                    sample += MathF.Sin(_whinePhase) * p.GearWhineAmount;
                }

                // Écrêtage doux pour rester sous 1.0.
                sample = sample / (1f + MathF.Abs(sample));
                sample *= 0.9f;

                int baseIndex = frame * channels;
                for (int c = 0; c < channels; c++)
                    data[baseIndex + c] = sample;
            }
        }

        private static float Clamp01(float value) => value < 0f ? 0f : (value > 1f ? 1f : value);
    }
}
