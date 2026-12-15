using System;

namespace BeamMG.Simulation.Vehicle
{
    public enum TransmissionMode
    {
        Automatic,
        SemiAutomatic,
        Manual,
    }

    /// <summary>
    /// Chaîne cinématique : moteur thermique (courbe de couple, inertie,
    /// friction, frein moteur, limiteur), embrayage (auto ou manuel selon le
    /// mode) et boîte de vitesses. Module C# pur, sans UnityEngine.
    /// </summary>
    public sealed class Powertrain
    {
        private const float RpmToRad = MathF.PI / 30f;
        private const float RadToRpm = 30f / MathF.PI;
        private const float LockSlipOmega = 6f;
        private static readonly float[] DefaultGearRatios = { 3.416f, 1.894f, 1.28f, 0.914f, 0.757f };
        private static readonly float[] DefaultTorqueRpm = { 0f, 800f, 1500f, 2500f, 3500f, 4500f, 5500f, 6500f };
        private static readonly float[] DefaultTorqueNm = { 0f, 95f, 125f, 145f, 155f, 148f, 132f, 108f };

        // Configuration (valeurs par défaut = moteur prototype).
        public float IdleRpm = 800f;
        public float MaxRpm = 6700f;
        public float Inertia = 0.08f;
        public float FrictionTorque = 12f;
        public float EngineBrakeTorque = 33f;
        public int CylinderCount = 4;
        public float Efficiency = 0.9f;
        public float FinalDrive = 3.89f;
        public float ClutchMaxTorque = 220f;
        public float ClutchStiffness = 45f;
        public float ShiftTime = 0.2f;
        public float UpShiftRpm = 6000f;
        public float DownShiftRpm = 2300f;
        public float LaunchStartRpm = 950f;
        public float LaunchSpanRpm = 1100f;
        /// <summary>Rapport de marche arrière (magnitude, ex. 3.15 pour la Mistral).</summary>
        public float ReverseRatio = 3.15f;
        /// <summary>Vitesse angulaire roues (rad/s) max pour passer en marche arrière ou en 1re.</summary>
        public float ReverseEngageMaxOmega = 1.5f;

        /// <summary>Mode de boîte : auto, semi-auto (passages manuels, embrayage auto), manuel.</summary>
        public TransmissionMode Mode = TransmissionMode.Automatic;
        /// <summary>Pédale d'embrayage manuelle (0 = relâchée, 1 = enfoncée).</summary>
        public float ClutchPedal;

        private bool _shiftUpRequested;
        private bool _shiftDownRequested;

        private float[] _torqueRpm;
        private float[] _torqueNm;
        private float[] _gearRatios;
        private float _idleBaseThrottle;
        private float _peakTorque;

        // État interne.
        private float _clutchEngagement;
        private bool _clutchLocked;
        private float _shiftTimer;
        private bool _shiftUp;
        private bool _revCut;

        // Sorties lisibles par le véhicule, le HUD et l'audio.
        /// <summary>-1 = marche arrière, 0..GearCount-1 = rapports avant.</summary>
        public int Gear { get; private set; }
        public bool IsReverse => Gear < 0;
        public string GearName => IsReverse ? "R" : (Gear + 1).ToString();
        public int GearCount => _gearRatios != null ? _gearRatios.Length : 0;
        public float GearRatio => Gear < 0
            ? -ReverseRatio
            : (_gearRatios != null && Gear < _gearRatios.Length ? _gearRatios[Gear] : 0f);
        public float TotalRatio => GearRatio * FinalDrive;
        public float Rpm { get; private set; }
        public float EngineOmega { get; private set; }
        public float EffectiveThrottle { get; private set; }
        public float EngineTorque { get; private set; }
        public float ClutchTorque { get; private set; }
        public float Load { get; private set; }
        public float ClutchEngagement => _clutchEngagement;
        public float ClutchSlip { get; private set; }
        public float WheelTorque { get; private set; }
        public bool ClutchLocked => _clutchLocked;
        public bool IsShifting => _shiftTimer > 0f;
        public bool RevLimiterActive { get; private set; }
        public bool EngineStalled { get; private set; }
        public float ShiftCut { get; private set; }
        public float GearWhineHz { get; private set; }

        public Powertrain(VehicleEngineDefinition engine = null)
        {
            IdleRpm = 800f;
            MaxRpm = 6700f;
            Inertia = 0.08f;
            FrictionTorque = 12f;
            EngineBrakeTorque = 33f;
            CylinderCount = 4;
            Efficiency = 0.9f;
            FinalDrive = 3.89f;
            ClutchMaxTorque = 220f;
            ClutchStiffness = 45f;
            ShiftTime = 0.2f;
            UpShiftRpm = 6000f;
            DownShiftRpm = 2300f;
            LaunchStartRpm = 950f;
            LaunchSpanRpm = 1100f;
            ReverseRatio = 3.15f;
            _gearRatios = (float[])DefaultGearRatios.Clone();
            _torqueRpm = (float[])DefaultTorqueRpm.Clone();
            _torqueNm = (float[])DefaultTorqueNm.Clone();

            if (engine != null)
            {
                if (engine.IdleRpm > 100f) IdleRpm = engine.IdleRpm;
                if (engine.MaxRpm > IdleRpm + 500f) MaxRpm = engine.MaxRpm;

                if (engine.TorqueRpm != null && engine.TorqueNm != null &&
                    engine.TorqueRpm.Length >= 2 &&
                    engine.TorqueRpm.Length == engine.TorqueNm.Length)
                {
                    _torqueRpm = (float[])engine.TorqueRpm.Clone();
                    _torqueNm = (float[])engine.TorqueNm.Clone();
                }

                if (engine.Inertia > 0f) Inertia = engine.Inertia;
                if (engine.FrictionTorque > 0f) FrictionTorque = engine.FrictionTorque;
                if (engine.EngineBrakeTorque > 0f) EngineBrakeTorque = engine.EngineBrakeTorque;
                if (engine.CylinderCount > 0) CylinderCount = engine.CylinderCount;
                if (engine.Efficiency > 0f) Efficiency = engine.Efficiency;
                if (engine.FinalDrive > 0f) FinalDrive = engine.FinalDrive;
                if (engine.ClutchMaxTorque > 0f) ClutchMaxTorque = engine.ClutchMaxTorque;
                if (engine.ShiftTime > 0f) ShiftTime = engine.ShiftTime;
                if (engine.UpShiftRpm > 0f) UpShiftRpm = engine.UpShiftRpm;
                if (engine.DownShiftRpm > 0f) DownShiftRpm = engine.DownShiftRpm;
                if (engine.ReverseRatio > 0f) ReverseRatio = MathF.Abs(engine.ReverseRatio);

                if (engine.GearRatios != null && engine.GearRatios.Length >= 2)
                {
                    _gearRatios = (float[])engine.GearRatios.Clone();
                }
            }

            Inertia = MathF.Max(0.02f, Inertia);
            Efficiency = Clamp01(Efficiency);
            _peakTorque = 1f;
            for (int i = 0; i < _torqueNm.Length; i++)
                _peakTorque = MathF.Max(_peakTorque, _torqueNm[i]);

            float idleTorque = TorqueAt(IdleRpm);
            float idleBrake = EngineBrakeTorque * Clamp01(IdleRpm / 2500f);
            _idleBaseThrottle = Clamp01(
                (FrictionTorque + idleBrake) / MathF.Max(1f, idleTorque + idleBrake));

            Reset();
        }

        public void Reset()
        {
            Gear = 0;
            EngineOmega = IdleRpm * RpmToRad;
            Rpm = IdleRpm;
            EffectiveThrottle = 0f;
            EngineTorque = 0f;
            ClutchTorque = 0f;
            Load = 0f;
            ClutchSlip = 0f;
            WheelTorque = 0f;
            GearWhineHz = 0f;
            ShiftCut = 0f;
            RevLimiterActive = false;
            _clutchEngagement = 0f;
            _clutchLocked = false;
            _shiftTimer = 0f;
            _shiftUp = false;
            _revCut = false;
            EngineStalled = false;
        }

        public void SetMode(TransmissionMode mode)
        {
            if (Mode == mode)
                return;

            Mode = mode;
            if (Gear < 0)
                Gear = 0;
            _clutchLocked = false;
            _clutchEngagement = 0f;
            _shiftTimer = 0f;
            _shiftUpRequested = false;
            _shiftDownRequested = false;
            EngineStalled = false;
            EngineOmega = IdleRpm * RpmToRad;
            Rpm = IdleRpm;
        }

        public void CycleMode()
        {
            SetMode((TransmissionMode)(((int)Mode + 1) % 3));
        }

        public void RequestUpshift()
        {
            _shiftUpRequested = true;
        }

        public void RequestDownshift()
        {
            _shiftDownRequested = true;
        }

        /// <param name="drivenWheelOmega">Vitesse angulaire moyenne des roues motrices (rad/s).</param>
        public void Update(float dt, float throttle, float brake, float drivenWheelOmega)
        {
            if (dt <= 0f)
                return;

            throttle = Clamp01(throttle);
            brake = Clamp01(brake);

            if (EngineStalled)
            {
                // Redémarrage simple : débrayer + gaz.
                if (throttle > 0.1f && ClutchPedal > 0.5f)
                {
                    EngineStalled = false;
                    EngineOmega = IdleRpm * RpmToRad * 0.8f;
                    _clutchLocked = false;
                }
                else
                {
                    // Moteur calé : on peut tout de même passer un rapport
                    // en débrayant (par exemple pour repartir en première).
                    if (ClutchPedal > 0.5f)
                    {
                        int change = ConsumeShiftRequest();
                        int newGear = Gear + change;
                        if (change != 0 && newGear >= -1 && newGear < _gearRatios.Length)
                            Gear = newGear;
                    }
                    else
                    {
                        _shiftUpRequested = false;
                        _shiftDownRequested = false;
                    }

                    EngineOmega = 0f;
                    Rpm = 0f;
                    EngineTorque = 0f;
                    ClutchTorque = 0f;
                    WheelTorque = 0f;
                    EffectiveThrottle = 0f;
                    Load = 0f;
                    ClutchSlip = 0f;
                    RevLimiterActive = false;
                    ShiftCut = 0f;
                    _clutchEngagement = Clamp01(1f - ClutchPedal);
                    return;
                }
            }

            // 1. Temporisation de passage et décision de rapport.
            if (_shiftTimer > 0f)
            {
                _shiftTimer -= dt;
                if (_shiftTimer <= 0f)
                    _shiftTimer = 0f;
            }

            if (_shiftTimer <= 0f)
            {
                int change = 0;
                if (Mode == TransmissionMode.Automatic)
                {
                    bool nearStop = MathF.Abs(drivenWheelOmega) < ReverseEngageMaxOmega;
                    if (Gear == 0 && _shiftDownRequested && nearStop)
                    {
                        // 1re -> marche arrière (voiture arrêtée).
                        change = -1;
                    }
                    else if (Gear < 0)
                    {
                        // Marche arrière -> 1re (voiture arrêtée).
                        if (_shiftUpRequested && nearStop)
                            change = 1;
                    }
                    else
                    {
                        change = ChooseShift(Rpm, throttle, brake);
                        if (Gear == 0 && change < 0)
                            change = 0;
                    }
                    _shiftUpRequested = false;
                    _shiftDownRequested = false;
                }
                else if (Mode == TransmissionMode.SemiAutomatic)
                {
                    change = ConsumeShiftRequest();
                    if (change == 0)
                        change = ChooseProtectionShift();
                }
                else
                {
                    // Boîte manuelle : il faut débrayer pour passer.
                    if (ClutchPedal > 0.5f)
                    {
                        change = ConsumeShiftRequest();
                    }
                    else
                    {
                        _shiftUpRequested = false;
                        _shiftDownRequested = false;
                    }
                }

                if (change != 0)
                {
                    int newGear = Gear + change;
                    if (newGear >= -1 && newGear < _gearRatios.Length)
                    {
                        Gear = newGear;
                        _shiftTimer = MathF.Max(0.05f, ShiftTime);
                        _shiftUp = change > 0;
                        _clutchLocked = false;
                        _clutchEngagement = MathF.Min(_clutchEngagement, 0.2f);
                    }
                }
            }
            else
            {
                _shiftUpRequested = false;
                _shiftDownRequested = false;
            }

            bool shifting = _shiftTimer > 0f;

            // 2. Vitesse d'entrée de boîte vue depuis les roues motrices.
            // En marche arrière la roue tourne à l'envers (omega < 0) et le
            // rapport négatif redonne une vitesse d'entrée de boîte positive.
            float wheelOmega = drivenWheelOmega;
            float totalRatio = TotalRatio;
            float omegaInput = wheelOmega * totalRatio;
            float inputRpm = omegaInput * RadToRpm;

            if (shifting)
            {
                _clutchLocked = false;
            }
            else if (_clutchLocked && inputRpm < IdleRpm * 0.95f)
            {
                // L'auto-embrayage débraye avant que le moteur ne cale.
                _clutchLocked = false;
            }
            else if (Mode == TransmissionMode.Manual && ClutchPedal > 0.2f)
            {
                _clutchLocked = false;
            }

            // Verrouillage de l'embrayage dès que le glissement devient faible.
            // À bas régime, il faut du gaz : sinon le ralenti ferait ramper la
            // voiture (l'auto-embrayage reste ouvert au point mort).
            bool wantsDrive = throttle > 0.02f || inputRpm > IdleRpm * 2f;
            if (!_clutchLocked && !shifting && wantsDrive &&
                _clutchEngagement >= 0.97f &&
                inputRpm > IdleRpm * 1.15f &&
                MathF.Abs(EngineOmega - omegaInput) < LockSlipOmega)
            {
                _clutchLocked = true;
            }

            if (_clutchLocked)
            {
                UpdateLocked(shifting, throttle, omegaInput, totalRatio, wheelOmega);
                return;
            }

            UpdateSlipping(dt, shifting, throttle, omegaInput, inputRpm, totalRatio, wheelOmega);
        }

        private void UpdateLocked(
            bool shifting,
            float throttle,
            float omegaInput,
            float totalRatio,
            float wheelOmega)
        {
            EngineOmega = omegaInput;
            Rpm = EngineOmega * RadToRpm;
            UpdateLimiter(Rpm);
            float effective = EffectiveThrottleFor(Rpm, throttle, shifting, Rpm);
            float torque = ComputeEngineTorque(Rpm, effective, _revCut);
            EngineTorque = torque;
            ClutchTorque = torque;
            EffectiveThrottle = effective;
            _clutchEngagement = 1f;
            ClutchSlip = 0f;
            RevLimiterActive = _revCut;
            ShiftCut = 0f;
            WheelTorque = torque * Efficiency * totalRatio;
            Load = Clamp01(
                MathF.Max(0f, torque) / _peakTorque * 0.8f + effective * 0.2f);
            UpdateGearWhine(wheelOmega, totalRatio);
        }

        private void UpdateSlipping(
            float dt,
            bool shifting,
            float throttle,
            float omegaInput,
            float inputRpm,
            float totalRatio,
            float wheelOmega)
        {
            float rpmNow = EngineOmega * RadToRpm;
            float idleOmega = IdleRpm * RpmToRad;

            if (shifting)
            {
                // Synchronisation de régime pendant le passage : l'embrayage
                // est ouvert, le régime rejoint celui du rapport cible.
                _clutchEngagement = MoveTowards(_clutchEngagement, 0f, dt * 10f);
                UpdateLimiter(rpmNow);
                float shiftEffective = EffectiveThrottleFor(rpmNow, throttle, true, inputRpm);
                EngineTorque = ComputeEngineTorque(rpmNow, shiftEffective, _shiftUp);
                float targetOmega = MathF.Max(omegaInput, idleOmega);
                EngineOmega = MoveTowards(
                    EngineOmega,
                    targetOmega,
                    dt * 14000f * RpmToRad);
                Rpm = EngineOmega * RadToRpm;
                EffectiveThrottle = shiftEffective;
                ClutchTorque = 0f;
                ClutchSlip = 0f;
                RevLimiterActive = _revCut;
                ShiftCut = _shiftUp ? 1f : 0.25f;
                WheelTorque = 0f;
                Load = _shiftUp ? 0.05f : Clamp01(shiftEffective);
                UpdateGearWhine(wheelOmega, totalRatio);
                return;
            }

            float targetEngagement;
            float rate;

            if (Mode == TransmissionMode.Manual)
            {
                // Pédale manuelle : 0 = embrayage collé, 1 = débrayé.
                targetEngagement = Clamp01(1f - ClutchPedal);
                rate = 12f;
            }
            else
            {
                targetEngagement = Clamp01((rpmNow - LaunchStartRpm) / LaunchSpanRpm);
                rate = 2.8f;

                if (inputRpm > IdleRpm * 1.25f &&
                    (throttle > 0.02f || inputRpm > IdleRpm * 2f))
                {
                    // Véhicule déjà en mouvement (fin de passage, roulage) :
                    // l'embrayage recolle vite.
                    targetEngagement = 1f;
                    rate = 14f;
                }
            }

            _clutchEngagement = MoveTowards(_clutchEngagement, targetEngagement, dt * rate);

            UpdateLimiter(rpmNow);
            float effective = EffectiveThrottleFor(rpmNow, throttle, shifting, inputRpm);
            bool fuelCut = _revCut || (shifting && _shiftUp);
            float engineTorque = ComputeEngineTorque(rpmNow, effective, fuelCut);

            // Couplage embrayage semi-implicite pour rester stable avec une
            // faible inertie moteur (0.08 kg·m²) à 60 Hz.
            float stiffness = ClutchStiffness * _clutchEngagement;
            float capacity = ClutchMaxTorque * _clutchEngagement;
            float newOmega = (EngineOmega + dt / Inertia * (engineTorque + stiffness * omegaInput)) /
                             (1f + dt / Inertia * stiffness);
            float slipOmega = newOmega - omegaInput;
            float clutchTorque = stiffness * slipOmega;

            if (MathF.Abs(clutchTorque) > capacity)
            {
                clutchTorque = MathF.Sign(clutchTorque) * capacity;
                newOmega = EngineOmega + dt / Inertia * (engineTorque - clutchTorque);
            }

            if (Mode == TransmissionMode.Manual &&
                ClutchPedal < 0.5f &&
                throttle < 0.05f &&
                newOmega < IdleRpm * 0.55f * RpmToRad)
            {
                EngineStalled = true;
                EngineOmega = 0f;
                Rpm = 0f;
                EngineTorque = 0f;
                ClutchTorque = 0f;
                WheelTorque = 0f;
                EffectiveThrottle = 0f;
                Load = 0f;
                ClutchSlip = 0f;
                RevLimiterActive = false;
                ShiftCut = 0f;
                _clutchLocked = false;
                return;
            }

            newOmega = MathF.Max(newOmega, idleOmega * 0.35f);

            EngineOmega = newOmega;
            Rpm = EngineOmega * RadToRpm;
            EngineTorque = engineTorque;
            ClutchTorque = clutchTorque;
            EffectiveThrottle = effective;
            ClutchSlip = Clamp01(MathF.Abs(EngineOmega - omegaInput) * RadToRpm / 2500f);
            RevLimiterActive = _revCut;
            ShiftCut = shifting ? (_shiftUp ? 1f : 0.25f) : 0f;
            WheelTorque = clutchTorque * Efficiency * totalRatio;
            Load = Clamp01(
                MathF.Max(0f, engineTorque) / _peakTorque * 0.8f + effective * 0.2f);
            UpdateGearWhine(wheelOmega, totalRatio);
        }

        private float EffectiveThrottleFor(float rpm, float throttle, bool shifting, float inputRpm)
        {
            if (shifting)
            {
                if (_shiftUp)
                    return 0f;

                float blip = Clamp01((inputRpm - rpm) / 600f) * MathF.Max(0.5f, throttle);
                return MathF.Max(throttle, blip);
            }

            float window = Clamp01((IdleRpm + 250f - rpm) / 250f);
            float idleThrottle = window * _idleBaseThrottle +
                                 MathF.Max(0f, (IdleRpm - rpm) / MathF.Max(1f, IdleRpm)) * 0.35f;

            // Boîte manuelle : embrayage collé à basse vitesse sans gaz ->
            // le moteur ne maintient pas le ralenti, il freine la voiture
            // (comportement proche d'un calage, sans état de calage dédié).
            if (Mode == TransmissionMode.Manual &&
                ClutchPedal < 0.5f &&
                inputRpm < IdleRpm * 1.2f)
            {
                idleThrottle = 0f;
            }

            return MathF.Max(throttle, Clamp01(idleThrottle));
        }

        private float ComputeEngineTorque(float rpm, float effectiveThrottle, bool fuelCut)
        {
            if (fuelCut)
                return -(FrictionTorque + EngineBrakeTorque * 0.5f);

            float torque = effectiveThrottle * TorqueAt(rpm);
            float pumping = (1f - effectiveThrottle) * EngineBrakeTorque * Clamp01(rpm / 2500f);
            return torque - FrictionTorque - pumping;
        }

        private void UpdateLimiter(float rpm)
        {
            if (rpm >= MaxRpm)
                _revCut = true;
            else if (rpm < MaxRpm - 200f)
                _revCut = false;
        }

        private void UpdateGearWhine(float wheelOmega, float totalRatio)
        {
            float gearboxHz = wheelOmega * totalRatio / (2f * MathF.PI);
            GearWhineHz = MathF.Min(4000f, gearboxHz * 14f);
        }

        private int ConsumeShiftRequest()
        {
            int change = 0;
            if (_shiftUpRequested)
                change = 1;
            else if (_shiftDownRequested)
                change = -1;

            _shiftUpRequested = false;
            _shiftDownRequested = false;
            return change;
        }

        private int ChooseProtectionShift()
        {
            if (Gear < 0)
                return 0;

            if (Gear < _gearRatios.Length - 1 && Rpm > MaxRpm - 200f)
                return 1;

            if (Gear > 0 && Rpm < IdleRpm * 1.1f)
                return -1;

            return 0;
        }

        private int ChooseShift(float rpm, float throttle, float brake)
        {
            if (Gear < 0 || _gearRatios.Length < 2)
                return 0;

            float upThreshold = Lerp(2800f, UpShiftRpm, throttle);
            if (Gear < _gearRatios.Length - 1 && rpm > upThreshold)
                return 1;

            if (Gear > 0)
            {
                float downThreshold = Lerp(1200f, DownShiftRpm, throttle) + brake * 300f;
                bool kickdown = throttle > 0.85f && rpm < 3200f;
                if (rpm < downThreshold || kickdown)
                {
                    float rpmAfter = rpm * _gearRatios[Gear - 1] / _gearRatios[Gear];
                    if (rpmAfter < UpShiftRpm * 0.85f)
                        return -1;
                }
            }

            return 0;
        }

        private float TorqueAt(float rpm)
        {
            if (_torqueRpm.Length == 0)
                return 0f;
            if (rpm <= _torqueRpm[0])
                return _torqueNm[0];

            for (int i = 1; i < _torqueRpm.Length; i++)
            {
                if (rpm <= _torqueRpm[i])
                {
                    float span = _torqueRpm[i] - _torqueRpm[i - 1];
                    float t = span > 1e-4f ? (rpm - _torqueRpm[i - 1]) / span : 0f;
                    return _torqueNm[i - 1] + (_torqueNm[i] - _torqueNm[i - 1]) * Clamp01(t);
                }
            }

            return _torqueNm[_torqueNm.Length - 1];
        }

        private static float MoveTowards(float current, float target, float maxDelta) =>
            MathF.Abs(target - current) <= maxDelta
                ? target
                : current + MathF.Sign(target - current) * maxDelta;

        private static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        private static float Clamp01(float value) => value < 0f ? 0f : (value > 1f ? 1f : value);
    }
}
