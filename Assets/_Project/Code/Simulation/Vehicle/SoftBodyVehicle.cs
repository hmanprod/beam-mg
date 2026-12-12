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

        public Float3 Forward = new Float3(0f, 0f, 1f);
        public Float3 Right = new Float3(1f, 0f, 0f);
        public Float3 Up = new Float3(0f, 1f, 0f);

        public float Throttle;
        public float Brake;
        public float Steering;

        // Suspension.
        public float RestLength = 0.45f;
        public float Travel = 0.22f;
        public float WheelRadius = 0.35f;
        public float SpringK = 30000f;
        public float DamperC = 3000f;
        public float MaxNormalForce = 60000f;

        // Pneus.
        public float TireFriction = 1.0f;
        public float CorneringStiffness = 8f;
        public float RollingResistance = 0.015f;

        // Groupe motopropulseur simplifié.
        public float MaxDriveForce = 7000f;
        public float MaxBrakeForce = 16000f;
        public float MaxSteerAngle = 0.5f;

        public SoftBodyVehicle(SoftBodyWorld world, Wheel[] wheels)
        {
            World = world;
            Wheels = wheels;
            World.Substeps = 8;
            World.Iterations = 6;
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
            RefreshWheelGeometry();
        }

        public void Step(float deltaTime)
        {
            if (deltaTime <= 0f)
                return;

            Throttle = Clamp01(Throttle);
            Brake = Clamp01(Brake);
            Steering = Clamp(Steering, -1f, 1f);

            World.ClearForces();
            UpdateAxes();

            for (int i = 0; i < Wheels.Length; i++)
                ApplyWheel(Wheels[i]);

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

        private void ApplyWheel(Wheel wheel)
        {
            SoftBodyNode anchor = World.Nodes[wheel.Anchor];

            float radius = wheel.Radius > 0f ? wheel.Radius : WheelRadius;
            float springK = wheel.SpringK > 0f ? wheel.SpringK : SpringK;
            float damperC = wheel.DamperC > 0f ? wheel.DamperC : DamperC;

            Float3 wheelCenter = ComputeWheelCenter(wheel, 0f);
            World.TrySampleSupport(wheelCenter, out Float3 supportPoint, out Float3 normal);

            float penetration = (supportPoint.Y + radius) - wheelCenter.Y;

            if (penetration <= 0f)
            {
                wheel.IsGrounded = false;
                wheel.Compression = 0f;
                wheel.NormalForce = 0f;
                wheel.SlipAngle = 0f;
                wheel.SlipRatio = 0f;
                wheel.AngularVelocity *= 0.99f;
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

            float maxFriction = TireFriction * normalForce;
            float lateralForce = -CorneringStiffness * slipAngle * normalForce;
            lateralForce = Clamp(lateralForce, -maxFriction, maxFriction);

            float driveForce = wheel.IsDriven
                ? Throttle * MaxDriveForce * 0.5f * SpeedFalloff(longitudinalSpeed)
                : 0f;
            float brakeForce = Brake * MaxBrakeForce * 0.25f;
            float rollingForce = RollingResistance * normalForce * MathF.Sign(longitudinalSpeed);

            float longitudinalForce = driveForce
                                      - brakeForce * MathF.Sign(longitudinalSpeed)
                                      - rollingForce;
            longitudinalForce = Clamp(longitudinalForce, -maxFriction, maxFriction);

            wheel.SlipAngle = slipAngle;
            wheel.SlipRatio = longitudinalSpeed / 20f;
            wheel.AngularVelocity = longitudinalSpeed / radius;

            World.AddForce(
                wheel.Anchor,
                wheelForward * longitudinalForce + wheelRight * lateralForce);
        }

        private static float SpeedFalloff(float speed) =>
            MathF.Max(0.15f, 1f - MathF.Abs(speed) / 55f);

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

            for (int i = 0; i < definition.Nodes.Length; i++)
            {
                VehicleNodeDefinition node = definition.Nodes[i];
                world.AddNode(
                    center + new Float3(node.X, node.Y, node.Z),
                    node.Mass,
                    node.Radius > 0f ? node.Radius : 0.05f);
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
            world.GlobalDamping = 0.1f;
            world.Substeps = 8;
            world.Iterations = 6;

            return new SoftBodyVehicle(world, wheels);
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
