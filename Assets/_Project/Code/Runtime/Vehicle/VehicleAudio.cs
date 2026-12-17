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
        public float MaxScreechVolume = 0.38f;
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

            // --- Grincement de pneus ---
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
                lateralSlip = Mathf.Max(lateralSlip, Mathf.Abs(wheel.SlipAngle));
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

            float lateralExcess = Mathf.Max(0f, lateralSlip - 0.09f) / 0.25f;
            float longitudinalExcess = Mathf.Max(0f, longitudinalSlip - 0.16f) / 0.35f;
            float handbrakeSlip = Vehicle.Handbrake > 0.1f
                ? Vehicle.Handbrake * 0.35f
                : 0f;
            float intensity = Mathf.Clamp01(
                lateralExcess + longitudinalExcess * 0.8f + handbrakeSlip);
            // Sur gravier/terre/humide, le pneu crisse moins (bruit de
            // roulement plus présent à la place).
            float screechGrip = surface == SurfaceType.Asphalt
                ? 1f
                : surface == SurfaceType.Wet
                    ? 0.8f
                    : surface == SurfaceType.Gravel
                        ? 0.55f
                        : 0.4f;
            float screechTarget = grounded > 0
                ? intensity * Mathf.Clamp01(speed / 6f) * screechGrip
                : 0f;

            _screechVolume = Mathf.Lerp(
                _screechVolume,
                screechTarget,
                1f - Mathf.Exp(-10f * dt));
            ScreechSource.volume = _screechVolume * MaxScreechVolume;
            ScreechSource.pitch = 0.85f + 0.4f * Mathf.Clamp01(
                lateralExcess + longitudinalExcess);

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
