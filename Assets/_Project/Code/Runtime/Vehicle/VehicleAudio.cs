using System;
using BeamMG.Simulation.Audio;
using BeamMG.Simulation.SoftBody;
using BeamMG.Simulation.Vehicle;
using UnityEngine;
using UnityEngine.Audio;

namespace BeamMG.Runtime.Vehicle
{
    /// <summary>
    /// Audio du véhicule : moteur en synthèse temps réel (EngineSynth sur un
    /// GameObject enfant dédié), grincement de pneus, bruit de roulement par
    /// surface, vent, crash et craquement de beams. Aucun asset externe.
    /// </summary>
    public sealed class VehicleAudio : MonoBehaviour
    {
        public SoftBodyVehicle Vehicle;
        public AudioSource ScreechSource;
        public AudioSource RollingSource;
        public AudioSource WindSource;
        public AudioSource CrashSource;
        public AudioSource BeamSource;
        public EngineAudioOutput EngineOutput;
        public float MaxScreechVolume = 0.26f;
        public float MaxRollingVolume = 0.15f;
        public float MaxWindVolume = 0.10f;
        public float CrashThresholdSpeed = 2.5f;
        public int CrashCount { get; private set; }
        public int BeamBreakCount { get; private set; }

        private float _screechVolume;
        private float _rollingVolume;
        private float _windVolume;
        private float _pendingImpactSpeed;
        private int _pendingBeamBreaks;
        private float _crashCooldown;
        private float _beamCooldown;
        private SurfaceType _currentSurface = SurfaceType.Asphalt;
        private AudioClip[] _rollingClips;
        private SoftBodyWorld _subscribedWorld;

        public void Initialize(SoftBodyVehicle vehicle)
        {
            Vehicle = vehicle;

            if (ScreechSource == null)
                ScreechSource = gameObject.AddComponent<AudioSource>();
            if (RollingSource == null)
                RollingSource = gameObject.AddComponent<AudioSource>();
            if (WindSource == null)
                WindSource = gameObject.AddComponent<AudioSource>();
            if (CrashSource == null)
                CrashSource = gameObject.AddComponent<AudioSource>();
            if (BeamSource == null)
                BeamSource = gameObject.AddComponent<AudioSource>();

            AudioMixerGroup sfxGroup = GameAudio.SfxOutputGroup;
            if (sfxGroup != null)
            {
                ScreechSource.outputAudioMixerGroup = sfxGroup;
                RollingSource.outputAudioMixerGroup = sfxGroup;
                WindSource.outputAudioMixerGroup = sfxGroup;
                CrashSource.outputAudioMixerGroup = sfxGroup;
                BeamSource.outputAudioMixerGroup = sfxGroup;
            }
            ConfigureLoop(ScreechSource, CreateScreechClip());
            CrashSource.clip = CreateCrashClip();
            CrashSource.loop = false;
            CrashSource.playOnAwake = false;
            CrashSource.spatialBlend = 0f;
            CrashSource.volume = 1f;
            CrashSource.pitch = 1f;

            BeamSource.clip = CreateBeamBreakClip();
            BeamSource.loop = false;
            BeamSource.playOnAwake = false;
            BeamSource.spatialBlend = 0f;
            BeamSource.volume = 1f;
            BeamSource.pitch = 1f;

            int sampleRate = AudioSettings.outputSampleRate > 0
                ? AudioSettings.outputSampleRate
                : 48000;
            _rollingClips = new AudioClip[4];
            for (int i = 0; i < 4; i++)
                _rollingClips[i] = CreateRollingClip((SurfaceType)i, sampleRate);
            _currentSurface = SurfaceType.Asphalt;
            ConfigureLoop(RollingSource, _rollingClips[0]);
            ConfigureLoop(WindSource, CreateWindClip(sampleRate));

            if (EngineOutput == null)
            {
                var engineGo = new GameObject("EngineAudio");
                engineGo.transform.SetParent(transform, false);
                engineGo.AddComponent<AudioSource>();
                EngineOutput = engineGo.AddComponent<EngineAudioOutput>();
            }

            EngineOutput.Initialize(
                sampleRate,
                vehicle.Powertrain.CylinderCount,
                vehicle.Powertrain.IdleRpm);

            _screechVolume = 0f;
            _rollingVolume = 0f;
            _windVolume = 0f;
            _pendingImpactSpeed = 0f;
            _pendingBeamBreaks = 0;
            _crashCooldown = 0f;
            _beamCooldown = 0f;

            if (vehicle.World != null)
            {
                _subscribedWorld = vehicle.World;
                _subscribedWorld.BeamBroken += OnBeamBroken;
            }

            if (Application.isPlaying)
            {
                ScreechSource.Play();
                RollingSource.Play();
                WindSource.Play();
            }
        }

        private void OnDestroy()
        {
            if (_subscribedWorld != null)
                _subscribedWorld.BeamBroken -= OnBeamBroken;
        }

        private static void ConfigureLoop(AudioSource source, AudioClip clip)
        {
            source.clip = clip;
            source.loop = true;
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.dopplerLevel = 0f;
            source.volume = 0f;
            source.pitch = 1f;
        }

        private void OnBeamBroken(int beamIndex)
        {
            _pendingBeamBreaks++;
        }

        /// <summary>Signalé par les collisions véhicule-véhicule ou le décor.</summary>
        public void TriggerCrash(float impactSpeed)
        {
            if (impactSpeed > _pendingImpactSpeed)
                _pendingImpactSpeed = impactSpeed;
        }

        private void Update()
        {
            if (Vehicle == null || ScreechSource == null || EngineOutput == null)
                return;

            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            Powertrain powertrain = Vehicle.Powertrain;
            float speed = Mathf.Abs(Vehicle.Speed);

            // --- Moteur temps réel ---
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

            // --- Événements d'impact (décor + véhicule-véhicule) ---
            if (Vehicle.World != null && Vehicle.World.ImpactSpeedThisStep > _pendingImpactSpeed)
                _pendingImpactSpeed = Vehicle.World.ImpactSpeedThisStep;

            _crashCooldown = Mathf.Max(0f, _crashCooldown - dt);
            if (_pendingImpactSpeed > CrashThresholdSpeed && _crashCooldown <= 0f &&
                CrashSource != null && CrashSource.clip != null)
            {
                float volume = Mathf.Lerp(0.15f, 0.85f,
                    Mathf.InverseLerp(CrashThresholdSpeed, 18f, _pendingImpactSpeed));
                CrashSource.pitch = Mathf.Lerp(1.15f, 0.85f,
                    Mathf.Clamp01(_pendingImpactSpeed / 18f));
                CrashSource.PlayOneShot(CrashSource.clip, volume);
                CrashCount++;
                _crashCooldown = 0.16f;
            }
            _pendingImpactSpeed = 0f;

            // --- Rupture de beams ---
            _beamCooldown = Mathf.Max(0f, _beamCooldown - dt);
            if (_pendingBeamBreaks > 0 && _beamCooldown <= 0f &&
                BeamSource != null && BeamSource.clip != null)
            {
                float volume = Mathf.Clamp01(0.35f + 0.12f * _pendingBeamBreaks);
                BeamSource.pitch = 1f + 0.04f * Mathf.Min(_pendingBeamBreaks, 4);
                BeamSource.PlayOneShot(BeamSource.clip, volume);
                BeamBreakCount++;
                _beamCooldown = 0.07f;
            }
            _pendingBeamBreaks = 0;

            // --- Crissement de pneus (seulement au-delà du pic d'adhérence) ---
            float lateralSlip = 0f;
            float longitudinalSlip = 0f;
            int grounded = 0;
            SurfaceType surface = SurfaceType.Asphalt;
            bool hasSurface = false;

            for (int i = 0; i < Vehicle.Wheels.Length; i++)
            {
                Wheel wheel = Vehicle.Wheels[i];
                if (!wheel.IsGrounded)
                    continue;

                grounded++;
                lateralSlip = Mathf.Max(lateralSlip, Mathf.Abs(wheel.RelaxedSlipAngle));
                longitudinalSlip = Mathf.Max(longitudinalSlip, Mathf.Abs(wheel.SlipRatio));

                if (!hasSurface)
                {
                    Vector3 wheelPosition = new Vector3(
                        wheel.WorldPosition.X,
                        wheel.WorldPosition.Y,
                        wheel.WorldPosition.Z);
                    surface = SurfaceZone.Resolve(wheelPosition);
                    hasSurface = true;
                }
            }

            float screechGrip = surface == SurfaceType.Asphalt
                ? 1f
                : surface == SurfaceType.Wet
                    ? 0.85f
                    : surface == SurfaceType.Gravel
                        ? 0.65f
                        : 0.45f;
            float screechTarget = grounded > 0
                ? TireSlipAudio.ScreechIntensity(
                    lateralSlip,
                    longitudinalSlip,
                    speed,
                    Vehicle.Handbrake,
                    screechGrip,
                    Vehicle.Tire.PeakSlipAngle)
                : 0f;

            _screechVolume = Mathf.Lerp(
                _screechVolume,
                screechTarget,
                1f - Mathf.Exp(-14f * dt));
            ScreechSource.volume = _screechVolume * MaxScreechVolume;
            float brakeIntensity = Mathf.Clamp01(Mathf.Max(Vehicle.Brake, Vehicle.Handbrake));
            ScreechSource.pitch = TireSlipAudio.ScreechPitch(speed, brakeIntensity, _screechVolume);

            // --- Roulement par surface ---
            if (hasSurface && RollingSource != null && _rollingClips != null)
            {
                if (surface != _currentSurface)
                {
                    _currentSurface = surface;
                    RollingSource.clip = _rollingClips[(int)surface];
                    if (Application.isPlaying)
                        RollingSource.Play();
                }
            }

            float speedFactor = Mathf.Clamp01(speed / 35f);
            float surfaceGain = SurfaceRollingGain(surface);
            float rollingTarget = grounded > 0
                ? speedFactor * surfaceGain
                : 0f;
            _rollingVolume = Mathf.Lerp(
                _rollingVolume,
                rollingTarget,
                1f - Mathf.Exp(-6f * dt));
            if (RollingSource != null)
            {
                RollingSource.volume = _rollingVolume * MaxRollingVolume;
                RollingSource.pitch = 0.8f + 0.5f * speedFactor;
            }

            // --- Vent ---
            float windTarget = Mathf.Clamp01(speed / 45f);
            windTarget *= windTarget;
            _windVolume = Mathf.Lerp(
                _windVolume,
                windTarget,
                1f - Mathf.Exp(-3f * dt));
            if (WindSource != null)
            {
                WindSource.volume = _windVolume * MaxWindVolume;
                WindSource.pitch = 0.9f + 0.25f * speedFactor;
            }
        }

        private static float SurfaceRollingGain(SurfaceType surface)
        {
            switch (surface)
            {
                case SurfaceType.Gravel: return 1f;
                case SurfaceType.Dirt: return 0.75f;
                case SurfaceType.Wet: return 0.85f;
                default: return 0.5f;
            }
        }

        /// <summary>
        /// Boucle de crissement de pneu : bruit large excité dans trois
        /// résonances (600–1600 Hz) avec flutter irrégulier et souffle de
        /// gomme, boucle fondue sans clic. Plus proche d'un pneu qui glisse
        /// que d'un buzzer tonal.
        /// </summary>
        public static AudioClip CreateScreechClip(int sampleRate = 44100, float seconds = 3f)
        {
            int totalSamples = Mathf.Max(1, Mathf.RoundToInt(sampleRate * seconds));
            int fade = Mathf.Min(totalSamples / 4, Mathf.Max(64, Mathf.RoundToInt(sampleRate * 0.08f)));
            int rawCount = totalSamples + fade;
            var raw = new double[rawCount];
            var random = new System.Random(2027);
            double[] x1 = new double[3];
            double[] x2 = new double[3];
            double[] y1 = new double[3];
            double[] y2 = new double[3];
            double[] b0 = new double[3];
            double[] b2 = new double[3];
            double[] a1 = new double[3];
            double[] a2 = new double[3];
            double[] centerFreq = { 640.0, 1040.0, 1620.0 };
            double[] q = { 6.5, 9.0, 11.0 };

            void UpdateCoefficients(int k, double frequency)
            {
                double w0 = 2.0 * Math.PI * frequency / sampleRate;
                double alpha = Math.Sin(w0) / (2.0 * q[k]);
                double a0 = 1.0 + alpha;
                b0[k] = alpha / a0;
                b2[k] = -alpha / a0;
                a1[k] = -2.0 * Math.Cos(w0) / a0;
                a2[k] = (1.0 - alpha) / a0;
            }

            for (int k = 0; k < 3; k++)
                UpdateCoefficients(k, centerFreq[k]);

            double low = 0.0;
            for (int i = 0; i < rawCount; i++)
            {
                double t = i / (double)sampleRate;
                if ((i & 63) == 0)
                {
                    double wobble = 0.05 * Math.Sin(2.0 * Math.PI * 1.7 * t) +
                                    0.025 * Math.Sin(2.0 * Math.PI * 3.1 * t);
                    UpdateCoefficients(0, centerFreq[0] * (1.0 + wobble));
                    UpdateCoefficients(1, centerFreq[1] * (1.0 - wobble * 0.7));
                    UpdateCoefficients(2, centerFreq[2] * (1.0 + wobble * 0.5));
                }

                double white = random.NextDouble() * 2.0 - 1.0;
                low += (white - low) * 0.10;
                double drive = white * 0.7 + low * 0.3;
                double bands = 0.0;
                for (int k = 0; k < 3; k++)
                {
                    double y = b0[k] * drive + b2[k] * x2[k] -
                               a1[k] * y1[k] - a2[k] * y2[k];
                    x2[k] = x1[k];
                    x1[k] = drive;
                    y2[k] = y1[k];
                    y1[k] = y;
                    bands += y * (k == 0 ? 1.0 : (k == 1 ? 0.65 : 0.35));
                }

                double high = white - low;
                double chirp = 0.5 + 0.5 * Math.Sin(
                    2.0 * Math.PI * (2.3 * t + 0.08 * Math.Sin(2.0 * Math.PI * 0.7 * t)));
                double flutter = 0.72 + 0.18 * Math.Sin(2.0 * Math.PI * 7.0 * t) +
                                 0.10 * Math.Sin(2.0 * Math.PI * 11.3 * t);
                double envelope = 0.65 + 0.35 * Math.Sin(
                    2.0 * Math.PI * 1.1 * t + 0.4 * Math.Sin(2.0 * Math.PI * 0.4 * t));
                raw[i] = (bands * 2.2 + high * 0.10 * chirp) * flutter * envelope;
            }

            var data = new float[totalSamples];
            for (int i = 0; i < totalSamples; i++)
            {
                double value = raw[i];
                if (i < fade)
                {
                    double w = i / (double)fade;
                    value = raw[i] * w + raw[totalSamples + i] * (1.0 - w);
                }
                data[i] = (float)(value * 0.4);
            }

            Normalize(data, 0.8f);
            return BuildClip("TireScreechLoop", data, sampleRate);
        }

        /// <summary>Impact de collision : thump grave + bruit filtré + transitoire métallique.</summary>
        public static AudioClip CreateCrashClip(int sampleRate = 44100, float seconds = 0.5f)
        {
            int sampleCount = Mathf.Max(1, Mathf.RoundToInt(sampleRate * seconds));
            var data = new float[sampleCount];
            var random = new System.Random(2024);
            double lowNoise = 0.0;

            for (int i = 0; i < sampleCount; i++)
            {
                double t = i / (double)sampleRate;
                double envLow = Math.Exp(-t * 16.0);
                double envMetal = Math.Exp(-t * 55.0);

                double frequency = 72.0 - 28.0 * Math.Min(t, 0.2) * 5.0;
                double thump = Math.Sin(2.0 * Math.PI * frequency * t) * envLow;

                double white = random.NextDouble() * 2.0 - 1.0;
                lowNoise += (white - lowNoise) * 0.12;
                double rumble = lowNoise * envLow * 1.6;
                double transient = white * envMetal * 0.55;

                data[i] = (float)(thump * 0.55 + rumble * 0.5 + transient * 0.5);
            }

            Normalize(data, 0.9f);
            return BuildClip("CrashImpact", data, sampleRate);
        }

        /// <summary>Craquement sec de beam (métal + bruit haute fréquence).</summary>
        public static AudioClip CreateBeamBreakClip(int sampleRate = 44100, float seconds = 0.3f)
        {
            int sampleCount = Mathf.Max(1, Mathf.RoundToInt(sampleRate * seconds));
            var data = new float[sampleCount];
            var random = new System.Random(3141);
            double previousWhite = 0.0;

            for (int i = 0; i < sampleCount; i++)
            {
                double t = i / (double)sampleRate;
                double white = random.NextDouble() * 2.0 - 1.0;
                double high = white - previousWhite;
                previousWhite = white;

                double ping = Math.Sin(2.0 * Math.PI * (860.0 + 180.0 * Math.Exp(-t * 20.0)) * t);
                double sample = high * Math.Exp(-t * 38.0) * 0.7 +
                                ping * Math.Exp(-t * 22.0) * 0.35;
                data[i] = (float)sample;
            }

            Normalize(data, 0.85f);
            return BuildClip("BeamCrack", data, sampleRate);
        }

        /// <summary>Boucle de bruit de roulement adaptée à la surface.</summary>
        public static AudioClip CreateRollingClip(
            SurfaceType surface,
            int sampleRate = 44100,
            float seconds = 1f)
        {
            int sampleCount = Mathf.Max(1, Mathf.RoundToInt(sampleRate * seconds));
            var data = new float[sampleCount];
            var random = new System.Random(900 + (int)surface * 131);
            double low = 0.0;
            double slow = 0.0;

            for (int i = 0; i < sampleCount; i++)
            {
                double t = i / (double)sampleRate;
                double white = random.NextDouble() * 2.0 - 1.0;
                double sample;

                switch (surface)
                {
                    case SurfaceType.Gravel:
                    {
                        double grain = random.NextDouble() < 0.35 ? white : white * 0.25;
                        low += (grain - low) * 0.35;
                        sample = (grain - low) * 0.8 + low * 0.4;
                        break;
                    }
                    case SurfaceType.Dirt:
                    {
                        low += (white - low) * 0.05;
                        sample = low * 1.8;
                        break;
                    }
                    case SurfaceType.Wet:
                    {
                        double hiss = white - low;
                        low += (white - low) * 0.15;
                        double swell = 0.75 + 0.25 * Math.Sin(2.0 * Math.PI * 3.0 * t);
                        sample = (hiss * 0.55 + low * 0.35) * swell;
                        break;
                    }
                    default: // Asphalt : souffle doux
                    {
                        low += (white - low) * 0.12;
                        sample = low * 0.9 + (white - low) * 0.18;
                        break;
                    }
                }

                data[i] = (float)(sample * 0.4);
            }

            Normalize(data, 0.75f);
            return BuildClip("Rolling_" + surface, data, sampleRate);
        }

        /// <summary>Boucle de vent (bruit filtré lentement modulé).</summary>
        public static AudioClip CreateWindClip(int sampleRate = 44100, float seconds = 2f)
        {
            int sampleCount = Mathf.Max(1, Mathf.RoundToInt(sampleRate * seconds));
            var data = new float[sampleCount];
            var random = new System.Random(555);
            double low = 0.0;
            double slow = 0.0;

            for (int i = 0; i < sampleCount; i++)
            {
                double t = i / (double)sampleRate;
                double white = random.NextDouble() * 2.0 - 1.0;
                low += (white - low) * 0.035;
                slow += (low - slow) * 0.02;
                double swell = 0.8 + 0.2 * Math.Sin(2.0 * Math.PI * 0.5 * t);
                data[i] = (float)((low - slow) * 2.5 * swell);
            }

            Normalize(data, 0.75f);
            return BuildClip("WindLoop", data, sampleRate);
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
