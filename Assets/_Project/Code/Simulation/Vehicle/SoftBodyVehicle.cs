using System;
using BeamMG.Simulation.SoftBody;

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

        public Float3 Forward = new Float3(0f, 0f, 1f);
        public Float3 Right = new Float3(1f, 0f, 0f);
        public Float3 Up = new Float3(0f, 1f, 0f);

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

        // Pneus.
        public float TireFriction = 1.0f;
        public float LoadSensitivity = 0.15f;
        public float RollingResistance = 0.015f;
        public float WheelInertia = 1.2f;
        public float MaxWheelAngularVelocity = 220f;

        // Courbe de glissement : montée jusqu'au pic, puis chute vers la
        // friction de glissement.
        public float PeakSlipRatio = 0.12f;
        public float SlidingSlipRatio = 0.45f;
        public float SlidingFrictionRatio = 0.75f;
        public float PeakSlipAngle = 0.10f;
        public float SlidingSlipAngle = 0.35f;

        // ABS simplifié : réduit le couple de frein quand la roue se bloque.
        public float AbsStrength = 0.85f;
        public float AbsMinimumTorque = 0.12f;

        // Contrôle de traction simplifié et plafond de vitesse de roue.
        public float TcStrength = 0.8f;
        public float TcMinimumTorque = 0.10f;
        public float MaxWheelSurfaceSpeed = 42f;

        // Groupe motopropulseur simplifié.
        public float MaxDriveForce = 7000f;
        public float MaxBrakeForce = 16000f;
        public float MaxHandbrakeForce = 24000f;
        public float MaxSteerAngle = 0.5f;

        private float _totalMass;
        private int _drivenWheelCount;

        public SoftBodyVehicle(SoftBodyWorld world, Wheel[] wheels, VehicleEngineDefinition engine = null)
        {
            World = world;
            Wheels = wheels;
            Powertrain = new Powertrain(engine);
            // 6 sous-pas / 4 itérations : compromis stabilité / coût mesuré
            // (le broad-phase des colliders fait déjà l'essentiel du gain).
            World.Substeps = 6;
            World.Iterations = 4;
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
            for (int i = 0; i < Wheels.Length; i++)
            {
                if (Wheels[i].IsDriven)
                    _drivenWheelCount++;
            }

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
        }

        public Float3 Center
        {
            get
            {
                Float3 center = Float3.Zero;
                for (int i = 0; i < World.NodeCount; i++)
                    center += World.Nodes[i].Position;
                return center / World.NodeCount;
            }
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
                wheel.IsGrounded = false;
            }

            Throttle = 0f;
            Brake = 0f;
            Steering = 0f;
            Handbrake = 0f;
            Powertrain.Reset();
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

            for (int i = 0; i < Wheels.Length; i++)
                ApplyWheel(Wheels[i], deltaTime);

            World.Step(deltaTime);

            for (int i = 0; i < Wheels.Length; i++)
            {
                Wheel wheel = Wheels[i];
                wheel.SpinAngle += wheel.AngularVelocity * deltaTime;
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
            Float3 local = wheel.LocalRestPosition;
            return Center
                   + Right * local.X
                   + Up * (local.Y + compression)
                   + Forward * local.Z;
        }

        private void ApplyWheel(Wheel wheel, float deltaTime)
        {
            SoftBodyNode anchor = World.Nodes[wheel.Anchor];

            float radius = wheel.Radius > 0f ? wheel.Radius : WheelRadius;
            float springK = wheel.SpringK > 0f ? wheel.SpringK : SpringK;
            float damperC = wheel.DamperC > 0f ? wheel.DamperC : DamperC;
            float driveTorque = wheel.IsDriven
                ? Powertrain.WheelTorque / Math.Max(1, _drivenWheelCount)
                : 0f;

            float brakeTorque = Brake * MaxBrakeForce * radius / Math.Max(1, Wheels.Length);
            bool isRear = !wheel.IsFront;
            float handbrakeTorque = isRear
                ? Handbrake * MaxHandbrakeForce * radius / 2f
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
                wheel.SlipRatio = 0f;
                wheel.WorldPosition = wheelCenter;
                wheel.ContactNormal = Up;
                wheel.WorldForward = wheel.IsFront
                    ? RotateAroundAxis(Forward, Up, Steering * MaxSteerAngle)
                    : Forward;
                return;
            }

            float compression = Math.Min(penetration, Travel);
            wheelCenter = ComputeWheelCenter(wheel, compression);
            wheel.WorldPosition = wheelCenter;
            wheel.ContactNormal = normal;

            float normalForce = springK * compression - damperC * Float3.Dot(anchor.Velocity, Up);
            normalForce = Clamp(normalForce, 0f, MaxNormalForce);

            wheel.IsGrounded = true;
            wheel.Compression = compression;
            wheel.NormalForce = normalForce;

            World.AddForce(wheel.Anchor, normal * normalForce);

            Float3 wheelForward = wheel.IsFront
                ? RotateAroundAxis(Forward, normal, Steering * MaxSteerAngle)
                : Forward;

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

            // Roue libre (ni moteur, ni frein) : elle suit exactement la route.
            // Sans ça, son inertie semi-implicite la faisait traîner et créait
            // une force de résistance parasite au démarrage.
            if (freeRolling)
                wheel.AngularVelocity = longitudinalSpeed / radius;

            float staticLoad = _totalMass * 9.81f / Math.Max(1, Wheels.Length);
            float loadRatio = normalForce / Math.Max(1f, staticLoad);
            float friction = TireFriction * Clamp(
                1f - LoadSensitivity * (loadRatio - 1f),
                0.5f,
                1.2f);
            float maxFriction = friction * normalForce;

            float wheelSurfaceSpeed = wheel.AngularVelocity * radius;
            float slipRatio = (wheelSurfaceSpeed - longitudinalSpeed)
                              / Math.Max(1.5f, MathF.Abs(longitudinalSpeed));
            slipRatio = Clamp(slipRatio, -2f, 2f);

            // Contrôle de traction : limite le couple moteur quand la roue
            // motrice patine au-delà du pic d'adhérence.
            if (wheel.IsDriven && Throttle > 0.01f && slipRatio > PeakSlipRatio)
            {
                float span = MathF.Max(0.05f, SlidingSlipRatio - PeakSlipRatio);
                float scale = 1f - TcStrength *
                    ((slipRatio - PeakSlipRatio) / span);
                driveTorque *= Clamp(scale, TcMinimumTorque, 1f);
            }

            // Force longitudinale : courbe pic/glissement (pas un simple clamp
            // linéaire) pour que la roue bloquée perde de l'adhérence au lieu
            // d'osciller entre freinage et accélération.
            float longitudinalForce = SlipForce(slipRatio, maxFriction);
            if (freeRolling && MathF.Abs(longitudinalSpeed) > 0.02f)
            {
                // Résistance au roulement appliquée à la caisse (la roue libre
                // est asservie à la vitesse du sol, son couple seul ne freine rien).
                longitudinalForce -= MathF.Sign(longitudinalSpeed) *
                                     RollingResistance * normalForce;
            }

            float lateralForce = -SlipForce(
                slipAngle,
                maxFriction,
                PeakSlipAngle,
                SlidingSlipAngle);

            // Frein à main : l'arrière bloqué perd une partie de son adhérence
            // latérale, ce qui permet de faire pivoter la voiture.
            if (isRear && Handbrake > 0.01f)
                lateralForce *= 1f - 0.65f * Handbrake;

            // Ellipse de friction : la force combinée ne dépasse pas maxFriction.
            float forceMagnitude = MathF.Sqrt(
                longitudinalForce * longitudinalForce +
                lateralForce * lateralForce);

            if (forceMagnitude > maxFriction && forceMagnitude > 1e-6f)
            {
                float scale = maxFriction / forceMagnitude;
                longitudinalForce *= scale;
                lateralForce *= scale;
            }

            float absScale = ComputeAbsScale(slipRatio);
            float appliedBrakeTorque =
                SmoothBrakeTorque(brakeTorque, wheel.AngularVelocity) * absScale;
            float appliedHandbrakeTorque =
                SmoothBrakeTorque(handbrakeTorque, wheel.AngularVelocity);
            float rollingTorque = RollingResistance * normalForce * radius
                                  * SmoothBrakeTorque(1f, wheel.AngularVelocity);
            float netTorque = driveTorque
                              - appliedBrakeTorque
                              - appliedHandbrakeTorque
                              - longitudinalForce * radius
                              - rollingTorque;

            // Intégration semi-implicite : la raideur du pneu vue par la roue
            // est très grande devant 1/dt. Sans ce terme, une roue libre
            // oscille au lieu de suivre la route.
            float tireRotationalStiffness = maxFriction * radius * radius /
                (MathF.Max(1.5f, MathF.Abs(longitudinalSpeed)) *
                 MathF.Max(0.02f, PeakSlipRatio));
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

            World.AddForce(
                wheel.Anchor,
                wheelForward * longitudinalForce + wheelRight * lateralForce);
        }

        private float SlipForce(float slip, float maxFriction) =>
            SlipForce(slip, maxFriction, PeakSlipRatio, SlidingSlipRatio);

        private float SlipForce(
            float slip,
            float maxFriction,
            float peakSlip,
            float slidingSlip)
        {
            float magnitude = MathF.Abs(slip);
            if (magnitude < 1e-6f)
                return 0f;

            float normalized;
            if (magnitude <= peakSlip)
            {
                normalized = peakSlip > 1e-6f ? magnitude / peakSlip : 1f;
            }
            else
            {
                float span = MathF.Max(1e-4f, slidingSlip - peakSlip);
                float falloff = Clamp01((magnitude - peakSlip) / span);
                normalized = 1f - (1f - SlidingFrictionRatio) * falloff;
            }

            return MathF.Sign(slip) * normalized * maxFriction;
        }

        private float ComputeAbsScale(float slipRatio)
        {
            if (Brake <= 0.01f)
                return 1f;

            float excess = MathF.Abs(slipRatio) - PeakSlipRatio;
            if (excess <= 0f)
                return 1f;

            float span = MathF.Max(0.05f, SlidingSlipRatio - PeakSlipRatio);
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

                    world.AddBeam(
                        beam.A,
                        beam.B,
                        restLength,
                        compliance: 0f,
                        damping: 0.05f,
                        yieldStrain: 0.1f,
                        breakStrain: 10f);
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

                wheels[i] = new Wheel(
                    definitionWheel.Anchor,
                    definitionWheel.IsFront,
                    definitionWheel.IsLeft,
                    definitionWheel.IsDriven)
                {
                    RestLength = restLength,
                    SpringK = definitionWheel.Spring,
                    DamperC = definitionWheel.Damp,
                    Radius = definitionWheel.Radius,
                    Offset = offset,
                };
            }

            world.GroundHeight = 0f;
            world.Substeps = 8;
            world.Iterations = 6;

            return new SoftBodyVehicle(world, wheels, definition.Engine);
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
