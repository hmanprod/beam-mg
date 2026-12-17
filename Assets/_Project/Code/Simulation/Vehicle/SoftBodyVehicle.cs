using System;
using BeamMG.Simulation.SoftBody;
using BeamMG.Simulation.Vehicle.Tire;

namespace BeamMG.Simulation.Vehicle
{
    /// <summary>
    /// Prototype de véhicule : châssis soft-body + 4 suspensions raycast.
    /// Les forces de suspension et de pneu sont appliquées aux nodes d'ancrage,
    /// puis le solveur soft-body propage le tout au châssis.
    /// </summary>
    public sealed class SoftBodyVehicle
    {
        public readonly SoftBodyWorld World;
        public readonly Wheel[] Wheels;
        public readonly Powertrain Powertrain;

        /// <summary>Inventaire des pièces du véhicule (métadonnées 2A ; vide pour le prototype).</summary>
        public VehiclePartDefinition[] Parts = Array.Empty<VehiclePartDefinition>();

        /// <summary>Pièces physiques suivies par le solveur (2B/2C ; vide pour le prototype).</summary>
        public SoftBodyPart[] PartStates { get; private set; } = Array.Empty<SoftBodyPart>();

        /// <summary>Déclenché quand une pièce se détache ou qu'une vitre/optique se brise.</summary>
        public event Action<SoftBodyPart> PartBroken;

        /// <summary>Vrai si au moins une pièce sémantique est suivie (sinon détachement générique).</summary>
        public bool HasSemanticParts => PartStates.Length > 0;

        public string[] GetDetachedPartNames()
        {
            var names = new System.Collections.Generic.List<string>();
            for (int i = 0; i < PartStates.Length; i++)
            {
                if (PartStates[i].IsDetached)
                    names.Add(PartStates[i].Id);
            }
            return names.ToArray();
        }

        public string[] GetShatteredPartNames()
        {
            var names = new System.Collections.Generic.List<string>();
            for (int i = 0; i < PartStates.Length; i++)
            {
                if (PartStates[i].IsShattered)
                    names.Add(PartStates[i].Id);
            }
            return names.ToArray();
        }

        public Float3 Forward = new Float3(0f, 0f, 1f);
        public Float3 Right = new Float3(1f, 0f, 0f);
        public Float3 Up = new Float3(0f, 1f, 0f);

        /// <summary>
        /// Moyenne des coordonnées nodes dans le repère source (JSON/JBeam).
        /// Les nodes sont recentrés sur le centre du véhicule en soustrayant
        /// cette moyenne ; le mesh visuel doit subir la même translation
        /// horizontale pour que passages de roue et roues coïncident.
        /// </summary>
        public Float3 NodeSourceMean;

        public float Throttle;
        public float Brake;
        public float Steering;
        public float Handbrake;

        // Suspension.
        public float RestLength = 0.45f;
        public float Travel = 0.22f;
        public float WheelRadius = 0.35f;
        public float SpringK = 30000f;
        public float DamperC = 3000f;
        public float MaxNormalForce = 60000f;
        public float AntiRollFront;
        public float AntiRollRear;

        // Direction / freins (phase 2, inspirés des principes VDrift).
        public float AckermannFactor = 0.8f;
        public float BrakeBiasFront = 0.65f;

        // Différentiel limité (phase 3, clean-room VDrift). Tout à 0 = ouvert.
        public float LsdSpeedStiffness;
        public float LsdTorqueRatio;
        public float LsdDecelFactor;
        public float LsdPreload;
        public float LsdMaxLockTorque = 600f;
        public float DifferentialLockTorque { get; private set; }

        // Pneus : modèle Pacejka (Tire/PacejkaTire.cs).
        public readonly PacejkaTire Tire = new PacejkaTire();
        /// <summary>Propriétés du sol par position (adhérence, roulement). Null = asphalte.</summary>
        public Func<Float3, SurfaceSample> SurfaceQuery;
        public float WheelInertia = 1.2f;
        public float MaxWheelAngularVelocity = 220f;

        // ABS simplifié : réduit le couple de frein quand la roue se bloque.
        public float AbsStrength = 0.85f;
        public float AbsMinimumTorque = 0.12f;

        /// <summary>
        /// Échelle globale appliquée aux déformations de rupture des beams
        /// JBeam (Strength / (Spring × L)). Calibrée sur le lab de crash pour
        /// la Mistral (mur) : ~5 beams à 30 km/h, ~9 à 50 km/h, ~22 à 70 km/h,
        /// ~31 à 85 km/h, puis ~68 et détachement du bloc avant (1 pièce,
        /// 1 276 vertices) à partir de 100 km/h. La déformation/rupture n'est
        /// autorisée que lors d'un impact (voir SoftBodyWorld.ImpactDamageMinSpeed).
        /// </summary>
        public const float BreakStrainScale = 0.2f;
        /// <summary>
        /// Échelle de rupture des beams structurels (hors attaches de pièces) :
        /// plus ductiles pour que la carrosserie se plie/plastifie visiblement
        /// avant de casser ; les attaches gardent BreakStrainScale pour les
        /// seuils de détachement des pièces.
        /// </summary>
        public const float BodyBreakStrainScale = 0.5f;

        // Contrôle de traction simplifié et plafond de vitesse de roue.
        public float TcStrength = 0.8f;
        public float TcMinimumTorque = 0.10f;
        public float MaxWheelSurfaceSpeed = 42f;

        // Groupe motopropulseur simplifié.
        public float MaxDriveForce = 7000f;
        public float MaxBrakeForce = 16000f;
        public float MaxHandbrakeForce = 24000f;
        public float MaxSteerAngle = 0.56f;

        // --- Aérodynamique (P2) : traînée et appui, appliqués aux nodes d'ancrage ---
        public float AirDensity = 1.225f;
        public float AeroDragCoefficient = 0.32f;
        public float AeroFrontalArea = 2.1f;
        public float AeroDownforceFront = 0f;
        public float AeroDownforceRear = 0f;
        /// <summary>Dernière traînée aérodynamique calculée (N), pour tests/HUD.</summary>
        public float AeroDragForce { get; private set; }
        /// <summary>Dernier appui aérodynamique total calculé (N).</summary>
        public float AeroDownforce { get; private set; }

        // --- Transitoire pneu (P2) : longueur de relaxation du glissement latéral ---
        public float TireRelaxationLength = 0.35f;

        // --- Couple de réaction moteur sur le châssis (P2) ---
        public float EngineReactionTorqueScale = 0.35f;
        public float LastEngineReactionTorque { get; private set; }

        /// <summary>
        /// Applique le couple équivalent (contact sol − ancrage) × force pneu
        /// pour que le transfert de charge (plongée/roulis) soit physique.
        /// </summary>
        public bool ContactPatchMomentEnabled = true;
        /// <summary>Échelle du couple contact/ancrage (0.5 = compromis stabilité prototype/Mistral).</summary>
        public float ContactPatchMomentScale = 1f;

        // --- Maintien automatique à l'arrêt (pas de creeping BVA) ---
        /// <summary>Immobilise le véhicule à basse vitesse quand gaz et frein sont relâchés.</summary>
        public bool AutoHoldEnabled = true;
        /// <summary>Vitesse maximale (m/s) sous laquelle le maintien s'active.</summary>
        public float AutoHoldMaxSpeed = 0.8f;
        /// <summary>Fraction de frein appliquée automatiquement pour tenir l'arrêt.</summary>
        public float AutoHoldBrakeFraction = 0.5f;
        /// <summary>Amortissement horizontal (1/s) du maintien à l'arrêt.</summary>
        public float AutoHoldDamping = 2.0f;

        // --- Roues détachables (2C) : un impact localisé à proximité d'une
        // roue (mur ≥ 10 m/s, sol ≥ 16 m/s) l'arrache du châssis ---
        public float WheelDetachImpactSpeed = 12f;
        public float WheelDetachGroundImpactSpeed = 22f;
        public float WheelDetachRadius = 0.8f;
        /// <summary>Nombre de roues arrachées (remis à zéro par Reset).</summary>
        public int DetachedWheelCount { get; private set; }
        /// <summary>Émis (index de roue) au pas exact où une roue est arrachée.</summary>
        public event Action<int> WheelDetached;

        // Sous-pièces (2C) : mêmes impacts localisés que la roue, seuils propres.
        public float WheelDiscDetachImpactSpeed = 10f;
        public float WheelDiscGroundImpactSpeed = 18f;
        public float WheelCaliperDetachImpactSpeed = 16f;
        public float WheelCaliperGroundImpactSpeed = 26f;
        public int DetachedDiscCount { get; private set; }
        public int DetachedCaliperCount { get; private set; }
        /// <summary>Émis (index de roue, sous-pièce) quand disque ou étrier est arraché.</summary>
        public event Action<int, WheelSubPart> WheelSubPartDetached;

        private float _totalMass;
        private float _activeMass;
        private float[] _coupleXs;
        private float[] _coupleZs;
        private int[] _coupleAnchors;
        private bool[] _mainComponent = System.Array.Empty<bool>();
        private int _processedBrokenBeamsForMass = -1;
        private int[] _massBfsQueue = System.Array.Empty<int>();
        private int _drivenWheelCount;
        private int _frontWheelCount;
        private int _rearWheelCount;
        private int _frontLeftIndex = -1;
        private int _frontRightIndex = -1;
        private int _rearLeftIndex = -1;
        private int _rearRightIndex = -1;
        private float _wheelbase = 2.5f;
        private float _trackFront = 1.5f;
        private float _trackRear = 1.5f;
        private float[] _sampledCompression = new float[0];

        public SoftBodyVehicle(SoftBodyWorld world, Wheel[] wheels, VehicleEngineDefinition engine = null)
        {
            World = world;
            Wheels = wheels;
            Powertrain = new Powertrain(engine);
            World.PartBroken += part => PartBroken?.Invoke(part);
            // 6 sous-pas / 4 itérations : compromis stabilité / coût mesuré
            // (le broad-phase des colliders fait déjà l'essentiel du gain).
            World.Substeps = 6;
            World.Iterations = 4;
            World.SubstepsReferenceDeltaTime = 1f / 60f;
            World.ProgressiveDetachment = true;
            // Les ouvrants s'ouvrent sur charnière avant de se détacher (2C).
            World.HingesEnabled = true;
            // Fluage plastique modéré : une collision plie sans étirer la
            // caisse de façon irréaliste.
            World.PlasticCreep = 0.18f;
            // Le damping global ne doit pas servir de frein aérodynamique :
            // à 0.1 /s il mangeait ~1.7 m/s² à 60 km/h. Les beams et la
            // suspension amortissent déjà la structure.
            World.GlobalDamping = 0.01f;
            _totalMass = 0f;
            for (int i = 0; i < World.NodeCount; i++)
            {
                if (World.Nodes[i].InverseMass > 0f)
                    _totalMass += 1f / World.Nodes[i].InverseMass;
            }

            _drivenWheelCount = 0;
            _frontWheelCount = 0;
            _rearWheelCount = 0;
            for (int i = 0; i < Wheels.Length; i++)
            {
                Wheel wheel = Wheels[i];
                if (wheel.IsDriven)
                    _drivenWheelCount++;
                if (wheel.IsFront)
                {
                    _frontWheelCount++;
                    if (wheel.IsLeft)
                        _frontLeftIndex = i;
                    else
                        _frontRightIndex = i;
                }
                else
                {
                    _rearWheelCount++;
                    if (wheel.IsLeft)
                        _rearLeftIndex = i;
                    else
                        _rearRightIndex = i;
                }
            }

            _sampledCompression = new float[Wheels.Length];

            RefreshMassDistribution();
            Tire.NominalLoad = MathF.Max(1f, _activeMass) * 9.81f / Math.Max(1, Wheels.Length);
            Tire.RefreshPeaks();

            RefreshWheelGeometry();
        }

        public void RefreshWheelGeometry()
        {
            UpdateAxes();

            Float3 center = Center;
            for (int i = 0; i < Wheels.Length; i++)
            {
                Wheel wheel = Wheels[i];
                Float3 offset = Right * wheel.Offset.X
                                + Up * wheel.Offset.Y
                                + Forward * wheel.Offset.Z;
                Float3 world = World.Nodes[wheel.Anchor].Position + offset;
                Float3 local = world - center;

                wheel.LocalRestPosition = new Float3(
                    Float3.Dot(local, Right),
                    Float3.Dot(local, Up),
                    Float3.Dot(local, Forward));
                wheel.WorldPosition = world;
                wheel.ContactNormal = Up;
                wheel.WorldForward = Forward;
            }

            if (_frontLeftIndex >= 0 && _frontRightIndex >= 0)
            {
                _trackFront = MathF.Abs(
                    Wheels[_frontLeftIndex].LocalRestPosition.X -
                    Wheels[_frontRightIndex].LocalRestPosition.X);
            }

            if (_rearLeftIndex >= 0 && _rearRightIndex >= 0)
            {
                _trackRear = MathF.Abs(
                    Wheels[_rearLeftIndex].LocalRestPosition.X -
                    Wheels[_rearRightIndex].LocalRestPosition.X);
            }

            if (_frontLeftIndex >= 0 && _frontRightIndex >= 0 &&
                _rearLeftIndex >= 0 && _rearRightIndex >= 0)
            {
                float frontZ = (Wheels[_frontLeftIndex].LocalRestPosition.Z +
                                Wheels[_frontRightIndex].LocalRestPosition.Z) * 0.5f;
                float rearZ = (Wheels[_rearLeftIndex].LocalRestPosition.Z +
                               Wheels[_rearRightIndex].LocalRestPosition.Z) * 0.5f;
                _wheelbase = MathF.Max(0.5f, frontZ - rearZ);
            }
        }

        /// <summary>
        /// Centre de masse massique des nodes du composant principal du
        /// châssis (les pièces détachées et débris sont exclus). Remplace
        /// l'ancienne moyenne géométrique pour la caméra, le reset et les repères.
        /// </summary>
        public Float3 CenterOfMass
        {
            get
            {
                EnsureMassDistribution();
                if (_mainComponent.Length != World.NodeCount)
                    return GeometricCenter();
                Float3 weighted = Float3.Zero;
                float massSum = 0f;
                for (int i = 0; i < World.NodeCount; i++)
                {
                    if (!_mainComponent[i])
                        continue;
                    float inverseMass = World.Nodes[i].InverseMass;
                    if (inverseMass <= 0f)
                        continue;
                    float mass = 1f / inverseMass;
                    weighted += World.Nodes[i].Position * mass;
                    massSum += mass;
                }
                return massSum > 1e-6f ? weighted / massSum : GeometricCenter();
            }
        }

        /// <summary>Masse (kg) du composant principal connecté au châssis.</summary>
        public float ActiveMass
        {
            get
            {
                EnsureMassDistribution();
                return _activeMass;
            }
        }

        public Float3 Center => CenterOfMass;

        private Float3 GeometricCenter()
        {
            Float3 center = Float3.Zero;
            for (int i = 0; i < World.NodeCount; i++)
                center += World.Nodes[i].Position;
            return World.NodeCount > 0 ? center / World.NodeCount : Float3.Zero;
        }

        private void EnsureMassDistribution()
        {
            if (World == null)
                return;
            if (_mainComponent.Length != World.NodeCount ||
                _processedBrokenBeamsForMass != World.BrokenBeamCount)
                RefreshMassDistribution();
        }

        public void RefreshMassDistribution()
        {
            int nodeCount = World.NodeCount;
            if (_mainComponent.Length != nodeCount)
                _mainComponent = new bool[nodeCount];
            if (_massBfsQueue.Length != nodeCount)
                _massBfsQueue = new int[nodeCount];
            for (int i = 0; i < nodeCount; i++)
                _mainComponent[i] = false;
            _processedBrokenBeamsForMass = World.BrokenBeamCount;

            // Composant principal : BFS depuis le premier node mobile (châssis)
            // en suivant les beams non cassés.
            int root = -1;
            for (int i = 0; i < nodeCount; i++)
            {
                if (World.Nodes[i].InverseMass > 0f)
                {
                    root = i;
                    break;
                }
            }
            if (root < 0)
            {
                _activeMass = 0f;
                return;
            }

            int head = 0, tail = 0;
            _massBfsQueue[tail++] = root;
            _mainComponent[root] = true;
            // Listes d'adjacence construites à la volée par balayage des beams
            // (343 nodes / 2023 beams : coût uniquement au chargement/dégât).
            while (head < tail)
            {
                int node = _massBfsQueue[head++];
                for (int b = 0; b < World.BeamCount; b++)
                {
                    ref SoftBodyBeam beam = ref World.BeamAt(b);
                    if (beam.IsBroken)
                        continue;
                    int other = -1;
                    if (beam.NodeA == node)
                        other = beam.NodeB;
                    else if (beam.NodeB == node)
                        other = beam.NodeA;
                    if (other < 0 || _mainComponent[other])
                        continue;
                    _mainComponent[other] = true;
                    _massBfsQueue[tail++] = other;
                }
            }

            float mass = 0f;
            for (int i = 0; i < nodeCount; i++)
            {
                if (!_mainComponent[i])
                    continue;
                float inverseMass = World.Nodes[i].InverseMass;
                if (inverseMass > 0f)
                    mass += 1f / inverseMass;
            }
            _activeMass = mass;
            Tire.NominalLoad = MathF.Max(1f, _activeMass) * 9.81f / Math.Max(1, Wheels.Length);
            Tire.RefreshPeaks();
        }

        public Float3 Size
        {
            get
            {
                if (World.NodeCount == 0)
                    return Float3.Zero;

                Float3 min = World.Nodes[0].Position;
                Float3 max = min;

                for (int i = 1; i < World.NodeCount; i++)
                {
                    Float3 position = World.Nodes[i].Position;
                    min = new Float3(
                        MathF.Min(min.X, position.X),
                        MathF.Min(min.Y, position.Y),
                        MathF.Min(min.Z, position.Z));
                    max = new Float3(
                        MathF.Max(max.X, position.X),
                        MathF.Max(max.Y, position.Y),
                        MathF.Max(max.Z, position.Z));
                }

                return max - min;
            }
        }

        public float Speed
        {
            get
            {
                Float3 velocity = Float3.Zero;
                for (int i = 0; i < Wheels.Length; i++)
                    velocity += World.Nodes[Wheels[i].Anchor].Velocity;
                return Float3.Dot(velocity / Wheels.Length, Forward);
            }
        }

        public void Reset(Float3 center)
        {
            World.RepairAllBeams();
            World.PrepareHinges();
            RefreshMassDistribution();
            World.ResetToRest();
            Float3 offset = center - Center;
            World.Translate(offset);
            World.ResetVelocities();

            for (int i = 0; i < Wheels.Length; i++)
            {
                Wheel wheel = Wheels[i];
                wheel.Compression = 0f;
                wheel.NormalForce = 0f;
                wheel.SlipAngle = 0f;
                wheel.SlipRatio = 0f;
                wheel.AngularVelocity = 0f;
                wheel.DriveTorque = 0f;
                wheel.IsGrounded = false;
                wheel.IsDetached = false;
                wheel.DetachVelocity = Float3.Zero;
                wheel.DetachSpin = 0f;
                wheel.IsDiscDetached = false;
                wheel.IsCaliperDetached = false;
                wheel.DiscDetachVelocity = Float3.Zero;
                wheel.CaliperDetachVelocity = Float3.Zero;
            }
            DetachedWheelCount = 0;
            DetachedDiscCount = 0;
            DetachedCaliperCount = 0;

            Throttle = 0f;
            Brake = 0f;
            Steering = 0f;
            Handbrake = 0f;
            AeroDragForce = 0f;
            AeroDownforce = 0f;
            LastEngineReactionTorque = 0f;
            for (int i = 0; i < Wheels.Length; i++)
                Wheels[i].RelaxedSlipAngle = 0f;
            Powertrain.Reset();
            DifferentialLockTorque = 0f;
            RefreshWheelGeometry();
        }

        public void Step(float deltaTime)
        {
            if (deltaTime <= 0f)
                return;

            Throttle = Clamp01(Throttle);
            Brake = Clamp01(Brake);
            Steering = Clamp(Steering, -1f, 1f);
            Handbrake = Clamp01(Handbrake);

            World.ClearForces();
            UpdateAxes();

            float drivenOmega = 0f;
            int drivenCount = 0;
            for (int i = 0; i < Wheels.Length; i++)
            {
                if (!Wheels[i].IsDriven)
                    continue;

                drivenOmega += Wheels[i].AngularVelocity;
                drivenCount++;
            }

            if (drivenCount > 0)
                drivenOmega /= drivenCount;

            Powertrain.Update(deltaTime, Throttle, Brake, drivenOmega);
            ComputeDifferentialTorques();
            ApplyAero();
            ApplyEngineReaction();

            UpdateSteeringAngles();
            SampleCompressions();
            ApplyAntiRollBars();

            for (int i = 0; i < Wheels.Length; i++)
                ApplyWheel(Wheels[i], deltaTime);

            World.Step(deltaTime);
            UpdateWheelDamage();
            if (_processedBrokenBeamsForMass != World.BrokenBeamCount)
                RefreshMassDistribution();

            for (int i = 0; i < Wheels.Length; i++)
            {
                Wheel wheel = Wheels[i];
                if (wheel.IsDetached)
                    continue;
                wheel.SpinAngle += wheel.AngularVelocity * deltaTime;

                // Recentrer la roue sur son node d'ancrage APRÈS le pas du
                // solveur : ApplyWheel a calculé le centre avant World.Step,
                // donc sans ce rafraîchissement le visuel de la roue accuse
                // un retard d'un pas (vitesse × dt, soit 0,53 m à 115 km/h),
                // ce qui la désaligne du passage de roue et de l'amortisseur
                // en roulant (invisible à l'arrêt).
                wheel.WorldPosition = ComputeWheelCenter(wheel, wheel.Compression);
            }
        }

        /// <summary>
        /// Traînée (0,5·ρ·Cd·S·v²) et appui aérodynamique (0,5·ρ·S·v²·(Clz_av +
        /// Clz_ar)) répartis sur les nodes d'ancrage des roues. L'air est
        /// supposé immobile.
        /// </summary>
        private void ApplyAero()
        {
            AeroDragForce = 0f;
            AeroDownforce = 0f;
            if (Wheels.Length == 0)
                return;

            Float3 velocity = Float3.Zero;
            for (int i = 0; i < Wheels.Length; i++)
                velocity += World.Nodes[Wheels[i].Anchor].Velocity;
            velocity = velocity / Wheels.Length;

            float speed = velocity.Magnitude;
            if (speed < 0.01f)
                return;

            float q = 0.5f * AirDensity * speed * speed;
            if (AeroDragCoefficient > 0f && AeroFrontalArea > 0f)
            {
                AeroDragForce = q * AeroDragCoefficient * AeroFrontalArea;
                Float3 drag = velocity * (-AeroDragForce / speed);
                Float3 perWheel = drag / Wheels.Length;
                for (int i = 0; i < Wheels.Length; i++)
                    World.AddForce(Wheels[i].Anchor, perWheel);
            }

            float liftCoefficient = AeroDownforceFront + AeroDownforceRear;
            if (liftCoefficient > 0f && AeroFrontalArea > 0f)
            {
                AeroDownforce = q * AeroFrontalArea * liftCoefficient;
                float frontShare = AeroDownforceFront / liftCoefficient;
                for (int i = 0; i < Wheels.Length; i++)
                {
                    Wheel wheel = Wheels[i];
                    int axleCount = wheel.IsFront ? _frontWheelCount : _rearWheelCount;
                    if (axleCount <= 0)
                        continue;
                    float share = wheel.IsFront ? frontShare : 1f - frontShare;
                    World.AddForce(wheel.Anchor, -Up * (AeroDownforce * share / axleCount));
                }
            }
        }

        /// <summary>
        /// Couple de réaction du groupe motopropulseur : les roues motrices
        /// poussent la caisse vers l'avant, le châssis tangue donc en sens
        /// inverse (nez haut à l'accélération, plongée au frein moteur).
        /// Appliqué comme un couple de forces verticales aux essieux.
        /// </summary>
        private void ApplyEngineReaction()
        {
            LastEngineReactionTorque = 0f;
            if (Wheels.Length < 4 || EngineReactionTorqueScale <= 0f)
                return;

            float axleTorque = Powertrain.WheelTorque;
            if (MathF.Abs(axleTorque) < 1f)
                return;

            float reaction = axleTorque * EngineReactionTorqueScale;
            LastEngineReactionTorque = reaction;
            float forcePerWheel = reaction / MathF.Max(0.5f, _wheelbase) * 0.5f;
            for (int i = 0; i < Wheels.Length; i++)
            {
                Wheel wheel = Wheels[i];
                World.AddForce(wheel.Anchor, Up * (wheel.IsFront ? forcePerWheel : -forcePerWheel));
            }
        }

        private void UpdateAxes()
        {
            if (Wheels.Length < 4)
                return;

            Float3 front = (World.Nodes[Wheels[0].Anchor].Position +
                            World.Nodes[Wheels[1].Anchor].Position) * 0.5f;
            Float3 rear = (World.Nodes[Wheels[2].Anchor].Position +
                           World.Nodes[Wheels[3].Anchor].Position) * 0.5f;
            Float3 left = (World.Nodes[Wheels[0].Anchor].Position +
                           World.Nodes[Wheels[2].Anchor].Position) * 0.5f;
            Float3 right = (World.Nodes[Wheels[1].Anchor].Position +
                            World.Nodes[Wheels[3].Anchor].Position) * 0.5f;

            Float3 forward = front - rear;
            Float3 lateral = right - left;

            if (forward.SqrMagnitude > 1e-6f)
                Forward = forward.Normalized;

            if (lateral.SqrMagnitude > 1e-6f)
            {
                Up = Float3.Cross(Forward, lateral).Normalized;
                Right = Float3.Cross(Up, Forward).Normalized;
            }
            else
            {
                Right = Float3.Cross(Float3.Up, Forward).Normalized;
                Up = Float3.Cross(Forward, Right).Normalized;
            }
        }

        private Float3 ComputeWheelCenter(Wheel wheel, float compression)
        {
            // La roue suit son node d'ancrage (et non le centre moyen de la
            // caisse) : si la carrosserie se déforme ou qu'une aile est
            // enfoncée, la roue reste solidaire de son passage de roue.
            Float3 anchorPosition = World.Nodes[wheel.Anchor].Position;
            Float3 offset = wheel.Offset;
            return anchorPosition
                   + Right * offset.X
                   + Up * (offset.Y + compression)
                   + Forward * offset.Z;
        }

        private void ComputeDifferentialTorques()
        {
            float totalTorque = Powertrain.WheelTorque;
            int drivenCount = 0;
            int first = -1;
            int second = -1;

            for (int i = 0; i < Wheels.Length; i++)
            {
                Wheels[i].DriveTorque = 0f;
                if (!Wheels[i].IsDriven)
                    continue;

                if (drivenCount == 0)
                    first = i;
                else if (drivenCount == 1)
                    second = i;
                drivenCount++;
            }

            DifferentialLockTorque = 0f;

            if (drivenCount == 0)
                return;

            if (drivenCount == 1)
            {
                Wheels[first].DriveTorque = totalTorque;
                return;
            }

            if (drivenCount != 2)
            {
                float share = totalTorque / drivenCount;
                for (int i = 0; i < Wheels.Length; i++)
                {
                    if (Wheels[i].IsDriven)
                        Wheels[i].DriveTorque = share;
                }
                return;
            }

            // Différentiel ouvert : couple égal aux deux roues. Le LSD ajoute un
            // couple de blocage (précharge + vitesse + couple moteur) qui
            // transfère du couple de la roue rapide vers la roue lente.
            float baseTorque = totalTorque * 0.5f;
            float speedDifference = Wheels[first].AngularVelocity -
                                    Wheels[second].AngularVelocity;
            float absDifference = MathF.Abs(speedDifference);
            float engagement = Clamp01(absDifference / 0.25f);

            float torqueSensitive = LsdTorqueRatio * MathF.Abs(totalTorque);
            if (totalTorque < 0f)
                torqueSensitive *= Clamp(LsdDecelFactor, 0f, 1f);

            float lockTorque = engagement * (
                LsdPreload +
                LsdSpeedStiffness * absDifference +
                torqueSensitive);
            lockTorque = Clamp(lockTorque, 0f, MathF.Max(0f, LsdMaxLockTorque));

            float transfer = absDifference > 1e-4f
                ? MathF.Sign(speedDifference) * lockTorque
                : 0f;

            Wheels[first].DriveTorque = baseTorque - transfer;
            Wheels[second].DriveTorque = baseTorque + transfer;
            DifferentialLockTorque = MathF.Abs(transfer);
        }

        private void UpdateSteeringAngles()
        {
            float maxAngle = Steering * MaxSteerAngle;
            float ackermann = Clamp(AckermannFactor, 0f, 1f);
            float k = ackermann * 0.5f * MathF.Max(0.5f, _trackFront) /
                      MathF.Max(0.5f, _wheelbase);
            bool hasSteer = MathF.Abs(maxAngle) > 1e-4f;
            float cotBase = hasSteer
                ? 1f / MathF.Tan(MathF.Min(MathF.PI * 0.5f - 0.02f, MathF.Abs(maxAngle)))
                : 0f;

            for (int i = 0; i < Wheels.Length; i++)
            {
                Wheel wheel = Wheels[i];
                float steer = 0f;

                if (wheel.IsFront && hasSteer)
                {
                    // Braquage positif = à droite : la roue droite est
                    // l'intérieure, la gauche l'extérieure (et inversement).
                    bool inner = maxAngle > 0f ? !wheel.IsLeft : wheel.IsLeft;
                    float cot = inner ? cotBase - k : cotBase + k;
                    cot = MathF.Max(0.05f, cot);
                    steer = MathF.Sign(maxAngle) * MathF.Atan(1f / cot);
                }

                // Toe positif = pincement vers le centre du véhicule.
                float toeAngle = wheel.IsLeft ? wheel.Toe : -wheel.Toe;
                wheel.SteerAngle = steer + toeAngle;
            }
        }

        private void SampleCompressions()
        {
            for (int i = 0; i < Wheels.Length; i++)
            {
                Wheel wheel = Wheels[i];
                float radius = wheel.Radius > 0f ? wheel.Radius : WheelRadius;
                Float3 wheelCenter = ComputeWheelCenter(wheel, 0f);
                World.TrySampleSupport(wheelCenter, out Float3 supportPoint, out _);
                float penetration = (supportPoint.Y + radius) - wheelCenter.Y;
                _sampledCompression[i] = penetration > 0f
                    ? Math.Min(penetration, Travel)
                    : 0f;
            }
        }

        private void ApplyAntiRollBars()
        {
            ApplyAntiRollAxle(_frontLeftIndex, _frontRightIndex, AntiRollFront);
            ApplyAntiRollAxle(_rearLeftIndex, _rearRightIndex, AntiRollRear);
        }

        private void ApplyAntiRollAxle(int leftIndex, int rightIndex, float stiffness)
        {
            if (stiffness <= 0f || leftIndex < 0 || rightIndex < 0)
                return;

            float difference = _sampledCompression[leftIndex] -
                               _sampledCompression[rightIndex];
            float force = stiffness * difference;
            World.AddForce(Wheels[leftIndex].Anchor, Up * force);
            World.AddForce(Wheels[rightIndex].Anchor, Up * -force);
        }

        /// <summary>
        /// Arrache une roue lorsqu'un node proche de son centre vient de subir
        /// un impact assez violent (mur ≥ WheelDetachImpactSpeed, sol ≥
        /// WheelDetachGroundImpactSpeed). Un simple roulage, un tête-à-queue ou
        /// un frein à main ne déclenchent jamais rien : seul un impact réel
        /// mémorisé par le solveur compte.
        /// </summary>
        private void UpdateWheelDamage()
        {
            if (WheelDetachRadius <= 0f)
                return;

            float region2 = WheelDetachRadius * WheelDetachRadius;
            for (int w = 0; w < Wheels.Length; w++)
            {
                Wheel wheel = Wheels[w];
                Float3 center = ComputeWheelCenter(wheel, 0f);
                float wallImpact = 0f;
                float groundImpact = 0f;
                for (int i = 0; i < World.NodeCount; i++)
                {
                    float impact = World.NodeImpactSpeed(i);
                    if (impact <= 0f)
                        continue;
                    Float3 delta = World.Nodes[i].Position - center;
                    if (delta.SqrMagnitude > region2)
                        continue;
                    if (World.NodeImpactSource(i) == 2)
                    {
                        if (impact > groundImpact)
                            groundImpact = impact;
                    }
                    else if (impact > wallImpact)
                    {
                        wallImpact = impact;
                    }
                }

                if (wallImpact <= 0f && groundImpact <= 0f)
                    continue;

                bool discHit = !wheel.IsDiscDetached &&
                    ((WheelDiscDetachImpactSpeed > 0f && wallImpact >= WheelDiscDetachImpactSpeed) ||
                     (WheelDiscGroundImpactSpeed > 0f && groundImpact >= WheelDiscGroundImpactSpeed));
                if (discHit)
                {
                    wheel.IsDiscDetached = true;
                    wheel.DiscDetachVelocity = World.Nodes[wheel.Anchor].Velocity;
                    DetachedDiscCount++;
                    WheelSubPartDetached?.Invoke(w, WheelSubPart.Disc);
                }

                bool caliperHit = !wheel.IsCaliperDetached &&
                    ((WheelCaliperDetachImpactSpeed > 0f && wallImpact >= WheelCaliperDetachImpactSpeed) ||
                     (WheelCaliperGroundImpactSpeed > 0f && groundImpact >= WheelCaliperGroundImpactSpeed));
                if (caliperHit)
                {
                    wheel.IsCaliperDetached = true;
                    wheel.CaliperDetachVelocity = World.Nodes[wheel.Anchor].Velocity;
                    DetachedCaliperCount++;
                    WheelSubPartDetached?.Invoke(w, WheelSubPart.Caliper);
                }

                if (wheel.IsDetached || WheelDetachImpactSpeed <= 0f)
                    continue;

                bool wheelHit =
                    (WheelDetachImpactSpeed > 0f && wallImpact >= WheelDetachImpactSpeed) ||
                    (WheelDetachGroundImpactSpeed > 0f && groundImpact >= WheelDetachGroundImpactSpeed);
                if (!wheelHit)
                    continue;

                wheel.IsDetached = true;
                wheel.DetachVelocity = World.Nodes[wheel.Anchor].Velocity;
                wheel.DetachSpin = wheel.AngularVelocity;
                wheel.IsGrounded = false;
                wheel.NormalForce = 0f;
                wheel.Compression = 0f;
                DetachedWheelCount++;
                WheelDetached?.Invoke(w);
            }
        }

        private void ApplyWheel(Wheel wheel, float deltaTime)
        {
            if (wheel.IsDetached)
            {
                wheel.IsGrounded = false;
                wheel.Compression = 0f;
                wheel.NormalForce = 0f;
                wheel.SlipAngle = 0f;
                wheel.RelaxedSlipAngle = 0f;
                wheel.SlipRatio = 0f;
                wheel.ContactNormal = Up;
                wheel.WorldForward = RotateAroundAxis(Forward, Up, wheel.SteerAngle);
                return;
            }

            SoftBodyNode anchor = World.Nodes[wheel.Anchor];

            float radius = wheel.Radius > 0f ? wheel.Radius : WheelRadius;
            float springK = wheel.SpringK > 0f ? wheel.SpringK : SpringK;
            float damperC = wheel.DamperC > 0f ? wheel.DamperC : DamperC;
            float driveTorque = wheel.IsDriven ? wheel.DriveTorque : 0f;

            float brakeBias = Clamp(BrakeBiasFront, 0f, 1f);
            float brakeShare = wheel.IsFront
                ? brakeBias / Math.Max(1, _frontWheelCount)
                : (1f - brakeBias) / Math.Max(1, _rearWheelCount);
            float brakeTorque = Brake * MaxBrakeForce * radius * brakeShare;
            bool isRear = !wheel.IsFront;
            float handbrakeTorque = isRear
                ? Handbrake * MaxHandbrakeForce * radius / Math.Max(1, _rearWheelCount)
                : 0f;
            bool freeRolling = MathF.Abs(driveTorque) < 0.05f &&
                               MathF.Abs(brakeTorque) < 0.05f &&
                               MathF.Abs(handbrakeTorque) < 0.05f;
            Float3 wheelCenter = ComputeWheelCenter(wheel, 0f);
            World.TrySampleSupport(wheelCenter, out Float3 supportPoint, out Float3 normal);

            float penetration = (supportPoint.Y + radius) - wheelCenter.Y;

            if (penetration <= 0f)
            {
                float freeTorque = driveTorque
                                   - SmoothBrakeTorque(brakeTorque, wheel.AngularVelocity)
                                   - SmoothBrakeTorque(handbrakeTorque, wheel.AngularVelocity);

                wheel.AngularVelocity += freeTorque / WheelInertia * deltaTime;
                wheel.AngularVelocity = Clamp(
                    wheel.AngularVelocity,
                    -MaxWheelAngularVelocity,
                    MaxWheelAngularVelocity);

                wheel.IsGrounded = false;
                wheel.Compression = 0f;
                wheel.NormalForce = 0f;
                wheel.SlipAngle = 0f;
                wheel.RelaxedSlipAngle = 0f;
                wheel.SlipRatio = 0f;
                wheel.WorldPosition = wheelCenter;
                wheel.ContactNormal = Up;
                wheel.WorldForward = RotateAroundAxis(Forward, Up, wheel.SteerAngle);
                return;
            }

            float compression = Math.Min(penetration, Travel);
            wheelCenter = ComputeWheelCenter(wheel, compression);
            wheel.WorldPosition = wheelCenter;
            wheel.ContactNormal = normal;

            // Sol sous la roue : adhérence, résistance au roulement et
            // traînée de labourage (gravier/terre).
            float surfaceFriction = 1f;
            float surfaceRolling = 1f;
            float surfacePloughing = 0f;
            if (SurfaceQuery != null)
            {
                SurfaceSample sample = SurfaceQuery(wheelCenter);
                surfaceFriction = Clamp(sample.Friction, 0.05f, 1.5f);
                surfaceRolling = MathF.Max(0.1f, sample.RollingResistance);
                surfacePloughing = MathF.Max(0f, sample.Ploughing);
            }

            float bounceDamping = wheel.BounceDamping > 0f ? wheel.BounceDamping : damperC;
            float reboundDamping = wheel.ReboundDamping > 0f
                ? wheel.ReboundDamping
                : bounceDamping;
            // Vitesse verticale réelle du node d'ancrage (le long de la normale
            // du sol), et non selon l'axe Up de la caisse : sinon un véhicule
            // légèrement piqué/lancé à vitesse élevée projette sa vitesse
            // horizontale sur Up et l'amortisseur croit à une compression,
            // ce qui soulève la voiture et la fait rebondir à haute vitesse.
            float anchorVerticalSpeed = Float3.Dot(anchor.Velocity, normal);
            float damping = anchorVerticalSpeed < 0f ? bounceDamping : reboundDamping;
            float normalForce = springK * compression - damping * anchorVerticalSpeed;
            normalForce = Clamp(normalForce, 0f, MaxNormalForce);

            wheel.IsGrounded = true;
            wheel.Compression = compression;
            wheel.NormalForce = normalForce;

            World.AddForce(wheel.Anchor, normal * normalForce);

            // Labourage : traînée quadratique opposée au déplacement au sol
            // (la roue pousse le gravier/la terre devant elle). Nulle sur
            // asphalte, elle raccourcit nettement le roulage libre sur loose.
            if (surfacePloughing > 0f)
            {
                Float3 groundVelocity = anchor.Velocity -
                                        normal * Float3.Dot(anchor.Velocity, normal);
                float groundSpeed = groundVelocity.Magnitude;
                if (groundSpeed > 0.01f)
                {
                    Float3 ploughForce = groundVelocity.Normalized *
                                          (-surfacePloughing * groundSpeed * groundSpeed);
                    World.AddForce(wheel.Anchor, ploughForce);
                }
            }

            Float3 wheelForward = RotateAroundAxis(Forward, normal, wheel.SteerAngle);

            wheelForward = wheelForward - normal * Float3.Dot(wheelForward, normal);
            if (wheelForward.SqrMagnitude < 1e-6f)
                wheelForward = Forward;
            else
                wheelForward = wheelForward.Normalized;

            Float3 wheelRight = Float3.Cross(normal, wheelForward).Normalized;
            wheel.WorldForward = wheelForward;

            Float3 velocity = anchor.Velocity;
            float longitudinalSpeed = Float3.Dot(velocity, wheelForward);
            float lateralSpeed = Float3.Dot(velocity, wheelRight);
            float slipAngle = MathF.Atan2(lateralSpeed, MathF.Abs(longitudinalSpeed) + 1f);

            // Maintien à l'arrêt : sans gaz ni frein, la boîte auto ne doit pas
            // faire ramper la voiture (ni la laisser dériver sur son élan résiduel).
            bool autoHold = AutoHoldEnabled &&
                            Throttle <= 0.01f && Brake <= 0.01f && Handbrake <= 0.01f &&
                            MathF.Abs(Powertrain.WheelTorque) < 0.2f &&
                            MathF.Abs(longitudinalSpeed) < AutoHoldMaxSpeed;
            if (autoHold)
            {
                freeRolling = false;
                brakeTorque = MathF.Max(
                    brakeTorque,
                    MaxBrakeForce * radius * Clamp01(AutoHoldBrakeFraction));
                Float3 groundVelocity = anchor.Velocity - normal * Float3.Dot(anchor.Velocity, normal);
                if (groundVelocity.SqrMagnitude > 1e-8f)
                {
                    World.AddForce(
                        wheel.Anchor,
                        groundVelocity * (-normalForce * MathF.Max(0f, AutoHoldDamping)));
                }
            }

            // Roue libre (ni moteur, ni frein) : elle suit exactement la route.
            // Sans ça, son inertie semi-implicite la faisait traîner et créait
            // une force de résistance parasite au démarrage.
            if (freeRolling)
                wheel.AngularVelocity = longitudinalSpeed / radius;

            float wheelSurfaceSpeed = wheel.AngularVelocity * radius;
            // Relaxation transitoire du pneu : l'angle de dérive filtré
            // rejoint l'angle d'équilibre avec une constante de temps
            // L / |v| (longueur de relaxation). À vitesse nulle le filtre se
            // bloque sur la valeur précédente, sans effet (pas de force latérale).
            float relaxLength = MathF.Max(0.02f, TireRelaxationLength);
            float relaxRate = MathF.Abs(longitudinalSpeed) / relaxLength;
            float relaxBlend = 1f - MathF.Exp(-relaxRate * deltaTime);
            float slipAngleForTire;
            if (relaxRate > 8f && relaxLength > 0.05f)
            {
                wheel.RelaxedSlipAngle += (slipAngle - wheel.RelaxedSlipAngle) * relaxBlend;
                slipAngleForTire = wheel.RelaxedSlipAngle;
            }
            else
            {
                // Sous ~1,5 m/s la constante de temps L/v dépasse la période
                // des oscillations de caisse : le filtre pomperait de l'énergie
                // (tremblement au repos). On repasse à l'angle d'équilibre.
                wheel.RelaxedSlipAngle = slipAngle;
                slipAngleForTire = slipAngle;
            }

            float slipRatio = (wheelSurfaceSpeed - longitudinalSpeed)
                              / Math.Max(1.5f, MathF.Abs(longitudinalSpeed));
            slipRatio = Clamp(slipRatio, -2f, 2f);

            // Contrôle de traction : limite le couple moteur quand la roue
            // motrice patine au-delà du pic d'adhérence.
            if (wheel.IsDriven && Throttle > 0.01f && slipRatio > Tire.PeakSlipRatio)
            {
                float span = MathF.Max(0.05f, Tire.PeakSlipRatio * 1.8f);
                float scale = 1f - TcStrength *
                    ((slipRatio - Tire.PeakSlipRatio) / span);
                driveTorque *= Clamp(scale, TcMinimumTorque, 1f);
            }

            // Forces du pneu (Pacejka : glissement pur + combiné + charge).
            TireForces tireForces = Tire.Evaluate(
                normalForce,
                slipRatio,
                slipAngleForTire,
                wheel.Camber,
                surfaceFriction);
            float longitudinalForce = tireForces.Longitudinal;
            float lateralForce = -tireForces.Lateral;

            float rollingResistance = Tire.RollingResistanceCoefficient(
                MathF.Abs(longitudinalSpeed)) * surfaceRolling;

            if (freeRolling && MathF.Abs(longitudinalSpeed) > 0.02f)
            {
                // Résistance au roulement appliquée à la caisse (la roue libre
                // est asservie à la vitesse du sol, son couple seul ne freine rien).
                longitudinalForce -= MathF.Sign(longitudinalSpeed) *
                                     rollingResistance * normalForce;
            }

            // Frein à main : l'arrière bloqué perd une partie de son adhérence
            // latérale, ce qui permet de faire pivoter la voiture.
            if (isRear && Handbrake > 0.01f)
                lateralForce *= 1f - 0.65f * Handbrake;

            // À très basse vitesse (arrêt, parking), l'angle de dérive
            // atan2(vLat, |vLong| + 1) reste sensible aux vitesses latérales
            // résiduelles et créerait un tremblement au repos : la force
            // latérale s'éteint progressivement sous 0,8 m/s.
            float horizontalSpeed = MathF.Sqrt(
                longitudinalSpeed * longitudinalSpeed + lateralSpeed * lateralSpeed);
            float lowSpeedGrip = Clamp(horizontalSpeed / 0.8f, 0f, 1f);
            lateralForce *= lowSpeedGrip;

            float absScale = ComputeAbsScale(slipRatio);
            float appliedBrakeTorque =
                SmoothBrakeTorque(brakeTorque, wheel.AngularVelocity) * absScale;
            float appliedHandbrakeTorque =
                SmoothBrakeTorque(handbrakeTorque, wheel.AngularVelocity);
            float rollingTorque = rollingResistance * normalForce * radius
                                  * SmoothBrakeTorque(1f, wheel.AngularVelocity);
            float netTorque = driveTorque
                              - appliedBrakeTorque
                              - appliedHandbrakeTorque
                              - longitudinalForce * radius
                              - rollingTorque;

            // Intégration semi-implicite : la raideur du pneu vue par la roue
            // est très grande devant 1/dt. Sans ce terme, une roue libre
            // oscille au lieu de suivre la route.
            float peakFriction = Tire.PeakForce(normalForce, surfaceFriction);
            float tireRotationalStiffness = peakFriction * radius * radius /
                (MathF.Max(1.5f, MathF.Abs(longitudinalSpeed)) *
                 MathF.Max(0.02f, Tire.PeakSlipRatio));
            float effectiveInertia = WheelInertia +
                                     deltaTime * tireRotationalStiffness;

            wheel.AngularVelocity += netTorque / effectiveInertia * deltaTime;
            wheel.AngularVelocity = Clamp(
                wheel.AngularVelocity,
                -MaxWheelAngularVelocity,
                MaxWheelAngularVelocity);

            if ((Brake > 0.01f || (isRear && Handbrake > 0.01f)) &&
                MathF.Abs(wheel.AngularVelocity) < 0.5f &&
                MathF.Abs(longitudinalSpeed) < 0.5f)
            {
                wheel.AngularVelocity = 0f;
            }

            wheel.SlipAngle = slipAngle;
            wheel.SlipRatio = slipRatio;

            Float3 tireForce = wheelForward * longitudinalForce + wheelRight * lateralForce;
            World.AddForce(wheel.Anchor, tireForce);

            // La force pneu s'exerce au contact sol, sous le centre de gravité :
            // on applique la force au node d'ancrage + le couple équivalent
            // (contact − ancrage) × F pour obtenir le vrai transfert de charge
            // (plongée au freinage, roulis extérieur en virage).
            if (ContactPatchMomentEnabled && tireForce.SqrMagnitude > 1e-6f && normalForce > 0f)
            {
                Float3 contactPoint = wheelCenter - normal * radius;
                Float3 arm = contactPoint - World.Nodes[wheel.Anchor].Position;
                ApplyChassisCouple(
                    Float3.Cross(arm, tireForce) * MathF.Max(0f, ContactPatchMomentScale));
            }
        }

        private void ApplyChassisCouple(Float3 worldTorque)
        {
            // Couple pur par forces verticales sur les ancrages des roues
            // encore attachées : somme des forces nulle, moments tangage/roulis.
            int count = 0;
            float[] xs = _coupleXs;
            float[] zs = _coupleZs;
            int[] anchors = _coupleAnchors;
            if (xs == null || xs.Length != Wheels.Length)
            {
                xs = new float[Wheels.Length];
                zs = new float[Wheels.Length];
                anchors = new int[Wheels.Length];
                _coupleXs = xs;
                _coupleZs = zs;
                _coupleAnchors = anchors;
            }
            Float3 com = CenterOfMass;
            float meanX = 0f, meanZ = 0f;
            for (int i = 0; i < Wheels.Length; i++)
            {
                Wheel wheel = Wheels[i];
                if (wheel.IsDetached)
                    continue;
                int anchor = wheel.Anchor;
                if (anchor < 0 || anchor >= World.NodeCount)
                    continue;
                Float3 relative = World.Nodes[anchor].Position - com;
                float x = Float3.Dot(relative, Right);
                float z = Float3.Dot(relative, Forward);
                xs[count] = x;
                zs[count] = z;
                anchors[count] = anchor;
                meanX += x;
                meanZ += z;
                count++;
            }
            if (count < 2)
                return;
            meanX /= count;
            meanZ /= count;
            float denomRoll = 0f, denomPitch = 0f;
            for (int i = 0; i < count; i++)
            {
                float dx = xs[i] - meanX;
                float dz = zs[i] - meanZ;
                denomRoll += dx * dx;
                denomPitch += dz * dz;
            }
            float rollTorque = Float3.Dot(worldTorque, Forward);
            float pitchTorque = Float3.Dot(worldTorque, Right);
            float kRoll = denomRoll > 1e-4f ? rollTorque / denomRoll : 0f;
            float kPitch = denomPitch > 1e-4f ? -pitchTorque / denomPitch : 0f;
            if (MathF.Abs(kRoll) < 1e-5f && MathF.Abs(kPitch) < 1e-5f)
                return;
            for (int i = 0; i < count; i++)
            {
                float fy = kRoll * (xs[i] - meanX) + kPitch * (zs[i] - meanZ);
                World.AddForce(anchors[i], Up * fy);
            }
        }

        private float ComputeAbsScale(float slipRatio)
        {
            if (Brake <= 0.01f)
                return 1f;

            float excess = MathF.Abs(slipRatio) - Tire.PeakSlipRatio;
            if (excess <= 0f)
                return 1f;

            float span = MathF.Max(0.05f, Tire.PeakSlipRatio * 1.8f);
            return Clamp(
                1f - AbsStrength * (excess / span),
                AbsMinimumTorque,
                1f);
        }

        /// <summary>
        /// Couple de frein progressif : proportionnel à la vitesse angulaire
        /// autour de zéro, donc il ne peut pas inverser le sens de la roue.
        /// </summary>
        private static float SmoothBrakeTorque(float torque, float angularVelocity)
        {
            float magnitude = MathF.Abs(angularVelocity);
            if (magnitude < 1e-4f)
                return 0f;

            return torque * (angularVelocity / (magnitude + 2f));
        }

        private static Float3 RotateAroundAxis(Float3 direction, Float3 axis, float angle)
        {
            if (axis.SqrMagnitude < 1e-8f)
                return direction;

            Float3 unitAxis = axis.Normalized;
            float cos = MathF.Cos(angle);
            float sin = MathF.Sin(angle);

            return (direction * cos
                    + Float3.Cross(unitAxis, direction) * sin
                    + unitAxis * (Float3.Dot(unitAxis, direction) * (1f - cos))).Normalized;
        }

        private static int FindClosestNode(SoftBodyWorld world, Float3 target)
        {
            int best = 0;
            float bestDistance = float.MaxValue;

            for (int i = 0; i < world.NodeCount; i++)
            {
                float distance = (world.Nodes[i].Position - target).SqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = i;
                }
            }

            return best;
        }

        public static SoftBodyVehicle CreateFromDefinition(VehicleDefinition definition, Float3 center)
        {
            if (definition?.Nodes == null || definition.Nodes.Length == 0)
                throw new ArgumentException("Définition sans nodes.", nameof(definition));

            var world = new SoftBodyWorld();

            // Les anciennes définitions n'avaient ni Collision ni Friction :
            // JsonUtility les laisse alors à false/0 pour tous les nodes.
            bool legacyCollisionDefaults = true;
            for (int i = 0; i < definition.Nodes.Length; i++)
            {
                if (definition.Nodes[i].Collision || definition.Nodes[i].Friction != 0f)
                {
                    legacyCollisionDefaults = false;
                    break;
                }
            }

            float meanX = 0f, meanY = 0f, meanZ = 0f;
            for (int i = 0; i < definition.Nodes.Length; i++)
            {
                meanX += definition.Nodes[i].X;
                meanY += definition.Nodes[i].Y;
                meanZ += definition.Nodes[i].Z;
            }

            float inverseCount = 1f / definition.Nodes.Length;
            meanX *= inverseCount;
            meanY *= inverseCount;
            meanZ *= inverseCount;

            for (int i = 0; i < definition.Nodes.Length; i++)
            {
                VehicleNodeDefinition node = definition.Nodes[i];
                float friction = legacyCollisionDefaults || node.Friction <= 0f
                    ? 1f
                    : node.Friction;
                bool collision = legacyCollisionDefaults || node.Collision;
                // Centrer la géométrie sur le centre du châssis : sans ça, le
                // spawn à 0.75 m faisait tomber la Mistral de ~0,75 m de trop
                // et le choc au sol la faisait dériver.
                world.AddNode(
                    center + new Float3(node.X - meanX, node.Y - meanY, node.Z - meanZ),
                    node.Mass,
                    node.Radius > 0f ? node.Radius : 0.05f,
                    friction,
                    collision);
            }

            int[] beamToWorld = definition.Beams != null
                ? new int[definition.Beams.Length]
                : Array.Empty<int>();
            for (int i = 0; i < beamToWorld.Length; i++)
                beamToWorld[i] = -1;

            System.Collections.Generic.HashSet<int> attachBeamIndices = null;
            if (definition.Parts != null)
            {
                attachBeamIndices = new System.Collections.Generic.HashSet<int>();
                for (int p = 0; p < definition.Parts.Length; p++)
                {
                    int[] attach = definition.Parts[p]?.AttachBeams;
                    if (attach == null)
                        continue;
                    for (int k = 0; k < attach.Length; k++)
                        attachBeamIndices.Add(attach[k]);
                }
            }

            if (definition.Beams != null)
            {
                for (int i = 0; i < definition.Beams.Length; i++)
                {
                    VehicleBeamDefinition beam = definition.Beams[i];
                    if (beam.A < 0 || beam.A >= world.NodeCount ||
                        beam.B < 0 || beam.B >= world.NodeCount ||
                        beam.A == beam.B)
                        continue;

                    Float3 a = world.Nodes[beam.A].Position;
                    Float3 b = world.Nodes[beam.B].Position;
                    float restLength = (b - a).Magnitude;
                    if (restLength < 1e-4f)
                        continue;

                    // JBeam : Strength ~ force de rupture, Spring ~ raideur.
                    // On convertit en déformation de rupture approchée
                    // Strength / (Spring * longueur), puis on applique
                    // l'échelle globale BreakStrainScale ; les beams à 1e12
                    // sont considérés comme incassables.
                    float breakStrain = 10f;
                    if (beam.Strength > 0f && beam.Strength < 1e11f)
                    {
                        float rawBreak = beam.Spring > 0f
                            ? Clamp(beam.Strength / (beam.Spring * restLength), 0.02f, 2f)
                            : 0.6f;
                        bool isAttach = attachBeamIndices != null && attachBeamIndices.Contains(i);
                        float scale = isAttach ? BreakStrainScale : BodyBreakStrainScale;
                        breakStrain = MathF.Max(0.003f, rawBreak * scale);
                    }

                    bool attachBeam = attachBeamIndices != null && attachBeamIndices.Contains(i);
                    float yieldStrain = attachBeam
                        ? MathF.Min(0.1f, breakStrain * 0.6f)
                        : MathF.Min(0.025f, breakStrain * 0.4f);

                    beamToWorld[i] = world.BeamCount;
                    world.AddBeam(
                        beam.A,
                        beam.B,
                        restLength,
                        compliance: 0f,
                        damping: 0.05f,
                        yieldStrain: yieldStrain,
                        breakStrain: breakStrain);
                }
            }

            if (world.BeamCount == 0)
                throw new ArgumentException("Définition sans beams valides.", nameof(definition));

            int wheelCount = definition.Wheels?.Length ?? 0;
            var wheels = new Wheel[wheelCount];

            for (int i = 0; i < wheelCount; i++)
            {
                VehicleWheelDefinition definitionWheel = definition.Wheels[i];
                if (definitionWheel.Anchor < 0 || definitionWheel.Anchor >= world.NodeCount)
                    throw new ArgumentException($"Ancrage de roue {i} invalide.", nameof(definition));

                float restLength = definitionWheel.RestLength > 0f
                    ? definitionWheel.RestLength
                    : 0.45f;
                Float3 offset = new Float3(
                    definitionWheel.OffsetX,
                    definitionWheel.OffsetY,
                    definitionWheel.OffsetZ);

                if (offset.SqrMagnitude < 1e-8f)
                    offset = new Float3(0f, -restLength, 0f);

                const float degToRad = MathF.PI / 180f;
                float camber = definitionWheel.CamberDeg * degToRad;
                // Convention standard : carrossage négatif = haut penché vers
                // le centre. Wheel.Camber positif = haut penché vers +Right.
                float camberRight = definitionWheel.IsLeft ? -camber : camber;

                wheels[i] = new Wheel(
                    definitionWheel.Anchor,
                    definitionWheel.IsFront,
                    definitionWheel.IsLeft,
                    definitionWheel.IsDriven)
                {
                    RestLength = restLength,
                    SpringK = definitionWheel.Spring,
                    DamperC = definitionWheel.Damp,
                    BounceDamping = definitionWheel.Bounce,
                    ReboundDamping = definitionWheel.Rebound,
                    Radius = definitionWheel.Radius,
                    Camber = camberRight,
                    Toe = definitionWheel.ToeDeg * degToRad,
                    Offset = offset,
                };
            }

            world.GroundHeight = 0f;
            world.Substeps = 8;
            world.Iterations = 6;

            var vehicle = new SoftBodyVehicle(world, wheels, definition.Engine);
            vehicle.ContactPatchMomentScale =
                definition.ContactPatchMomentScale > 0f ? definition.ContactPatchMomentScale : 1f;
            vehicle.NodeSourceMean = new Float3(meanX, meanY, meanZ);
            if (definition.AntiRollFront > 0f)
                vehicle.AntiRollFront = definition.AntiRollFront;
            if (definition.AntiRollRear > 0f)
                vehicle.AntiRollRear = definition.AntiRollRear;
            if (definition.BrakeBiasFront > 0f && definition.BrakeBiasFront < 1f)
                vehicle.BrakeBiasFront = definition.BrakeBiasFront;
            if (definition.AckermannFactor > 0f)
                vehicle.AckermannFactor = definition.AckermannFactor;
            if (definition.DragCoefficient > 0f)
                vehicle.AeroDragCoefficient = definition.DragCoefficient;
            if (definition.FrontalArea > 0f)
                vehicle.AeroFrontalArea = definition.FrontalArea;
            if (definition.DownforceFront > 0f)
                vehicle.AeroDownforceFront = definition.DownforceFront;
            if (definition.DownforceRear > 0f)
                vehicle.AeroDownforceRear = definition.DownforceRear;

            vehicle.LsdSpeedStiffness = MathF.Max(0f, definition.DifferentialAntiSlip);
            vehicle.LsdTorqueRatio = Clamp(definition.DifferentialAntiSlipTorque, 0f, 1f);
            vehicle.LsdDecelFactor = Clamp(definition.DifferentialDecelFactor, 0f, 1f);
            vehicle.LsdPreload = MathF.Max(0f, definition.DifferentialPreload);
            if (definition.DifferentialMaxLockTorque > 0f)
                vehicle.LsdMaxLockTorque = definition.DifferentialMaxLockTorque;

            vehicle.Powertrain.SetMode(definition.TransmissionMode);
            if (definition.Parts != null && definition.Parts.Length > 0)
                vehicle.Parts = definition.Parts;
            vehicle.BuildPartStates(definition, beamToWorld);

            return vehicle;
        }

        /// <summary>
        /// Convertit l'inventaire de pièces (2B) en pièces physiques suivies par
        /// le solveur : indices de beams remappés vers le monde (les beams
        /// invalides ignorés à la construction ne décalent pas les attaches).
        /// </summary>
        private void BuildPartStates(VehicleDefinition definition, int[] beamToWorld)
        {
            if (definition?.Parts == null || definition.Parts.Length == 0)
                return;

            var states = new System.Collections.Generic.List<SoftBodyPart>();
            for (int i = 0; i < definition.Parts.Length; i++)
            {
                VehiclePartDefinition def = definition.Parts[i];
                if (def == null || !def.Merged)
                    continue;

                int[] attach = MapBeamIndices(def.AttachBeams, beamToWorld);
                int[] ownBeams = MapBeamIndices(def.Beams, beamToWorld);
                int[] nodes = MapNodeIndices(def.Nodes, World.NodeCount);
                if (attach.Length == 0 && nodes.Length == 0 && ownBeams.Length == 0)
                    continue;

                var state = new SoftBodyPart
                {
                    Id = def.Id,
                    Category = def.Category,
                    Nodes = nodes,
                    Beams = ownBeams,
                    AttachBeams = attach,
                    DetachFraction = 0.5f,
                };
                states.Add(state);
            }

            PartStates = states.ToArray();
            if (PartStates.Length > 0)
            {
                World.SetParts(PartStates);
                World.PrepareHinges();
            }
        }

        private static int[] MapBeamIndices(int[] source, int[] beamToWorld)
        {
            if (source == null || source.Length == 0 || beamToWorld == null)
                return Array.Empty<int>();

            var mapped = new System.Collections.Generic.List<int>(source.Length);
            for (int i = 0; i < source.Length; i++)
            {
                int index = source[i];
                if (index < 0 || index >= beamToWorld.Length)
                    continue;
                int worldIndex = beamToWorld[index];
                if (worldIndex < 0 || mapped.Contains(worldIndex))
                    continue;
                mapped.Add(worldIndex);
            }
            return mapped.ToArray();
        }

        private static int[] MapNodeIndices(int[] source, int nodeCount)
        {
            if (source == null || source.Length == 0)
                return Array.Empty<int>();
            var mapped = new System.Collections.Generic.List<int>(source.Length);
            for (int i = 0; i < source.Length; i++)
            {
                int index = source[i];
                if (index < 0 || index >= nodeCount || mapped.Contains(index))
                    continue;
                mapped.Add(index);
            }
            return mapped.ToArray();
        }

        public static SoftBodyVehicle CreatePrototype(Float3 center)
        {
            SoftBodyWorld world = SoftBodyBuilder.CreateBox(
                new Float3(1.8f, 1.2f, 4.2f),
                5, 3, 5,
                1200f,
                center,
                yieldStrain: 0.1f,
                breakStrain: 10f,
                nodeRadius: 0.05f,
                beamDamping: 0.05f);

            world.GroundHeight = 0f;

            int frontLeft = FindClosestNode(world, center + new Float3(-0.9f, -0.6f, 1.05f));
            int frontRight = FindClosestNode(world, center + new Float3(0.9f, -0.6f, 1.05f));
            int rearLeft = FindClosestNode(world, center + new Float3(-0.9f, -0.6f, -1.05f));
            int rearRight = FindClosestNode(world, center + new Float3(0.9f, -0.6f, -1.05f));

            var wheels = new[]
            {
                new Wheel(frontLeft, true, true, false),
                new Wheel(frontRight, true, false, false),
                new Wheel(rearLeft, false, true, true),
                new Wheel(rearRight, false, false, true),
            };

            var vehicle = new SoftBodyVehicle(world, wheels);
            // Le prototype caisse-boîte reste la mule des tests ISO historiques :
            // on garde son braquage et son transfert de charge d'origine.
            vehicle.MaxSteerAngle = 0.5f;
            vehicle.ContactPatchMomentScale = 0f;

            for (int i = 0; i < wheels.Length; i++)
            {
                wheels[i].RestLength = vehicle.RestLength;
                wheels[i].SpringK = vehicle.SpringK;
                wheels[i].DamperC = vehicle.DamperC;
                wheels[i].Radius = vehicle.WheelRadius;
                wheels[i].Offset = new Float3(0f, -vehicle.RestLength, 0f);
            }

            vehicle.RefreshWheelGeometry();
            return vehicle;
        }

        private static float Clamp01(float value) => Clamp(value, 0f, 1f);

        private static float Clamp(float value, float min, float max) =>
            value < min ? min : (value > max ? max : value);
    }
}
