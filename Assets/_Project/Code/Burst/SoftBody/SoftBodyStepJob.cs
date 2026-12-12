using BeamMG.Simulation;
using BeamMG.Simulation.SoftBody;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace BeamMG.Simulation.Burst
{
    /// <summary>
    /// Version Burst du pas de simulation soft-body, pour mesurer le budget réel.
    /// Miroir de SoftBodyWorld.Step (mêmes paramètres, mêmes règles).
    /// </summary>
    [BurstCompile]
    public struct SoftBodyStepJob : IJob
    {
        public NativeArray<SoftBodyNode> Nodes;
        public NativeArray<SoftBodyBeam> Beams;
        public NativeArray<byte> Grounded;
        public NativeArray<float> MaxStrain;

        public Float3 Gravity;
        public float GroundHeight;
        public float GroundFriction;
        public float GroundRestitution;
        public float GlobalDamping;
        public float PlasticCreep;
        public float MaxVelocity;
        public float MaxPosition;
        public int Substeps;
        public int Iterations;
        public int Frames;
        public float DeltaTime;

        public void Execute()
        {
            int nodeCount = Nodes.Length;
            int beamCount = Beams.Length;
            int substeps = math.max(1, Substeps);
            float dt = DeltaTime / substeps;

            for (int frame = 0; frame < Frames; frame++)
            {
                for (int i = 0; i < nodeCount; i++)
                    Grounded[i] = 0;

                for (int s = 0; s < substeps; s++)
                {
                    for (int i = 0; i < beamCount; i++)
                        MaxStrain[i] = 0f;

                    Integrate(nodeCount, dt);
                    CaptureStrains(beamCount);

                    for (int it = 0; it < Iterations; it++)
                    {
                        SolveDistanceConstraints(beamCount, dt);
                        SolveGroundContacts(nodeCount);
                    }

                    FinalizeVelocities(nodeCount, dt);
                    ApplyBeamDamping(beamCount);
                    ApplyYieldAndBreak(beamCount);
                    Sanitize(nodeCount, beamCount);
                }

                ApplyGroundFriction(nodeCount, DeltaTime);
            }
        }

        private void Integrate(int nodeCount, float dt)
        {
            float damping = 1f / (1f + math.max(0f, GlobalDamping) * dt);

            for (int i = 0; i < nodeCount; i++)
            {
                SoftBodyNode node = Nodes[i];
                if (node.InverseMass <= 0f)
                    continue;

                node.Velocity += Gravity * dt;
                node.Velocity *= damping;
                node.PreviousPosition = node.Position;
                node.Position += node.Velocity * dt;
                Nodes[i] = node;
            }
        }

        private void CaptureStrains(int beamCount)
        {
            for (int i = 0; i < beamCount; i++)
            {
                SoftBodyBeam beam = Beams[i];
                if (beam.IsBroken || beam.RestLength <= 1e-5f)
                    continue;

                Float3 delta = Nodes[beam.NodeB].Position - Nodes[beam.NodeA].Position;
                float strain = math.abs((Length(delta) - beam.RestLength) / beam.RestLength);
                if (strain > MaxStrain[i])
                    MaxStrain[i] = strain;
            }
        }

        private void SolveDistanceConstraints(int beamCount, float dt)
        {
            float invDt2 = 1f / (dt * dt);

            for (int i = 0; i < beamCount; i++)
            {
                SoftBodyBeam beam = Beams[i];
                if (beam.IsBroken)
                    continue;

                SoftBodyNode a = Nodes[beam.NodeA];
                SoftBodyNode b = Nodes[beam.NodeB];

                float wA = a.InverseMass;
                float wB = b.InverseMass;
                float wSum = wA + wB;
                if (wSum <= 0f)
                    continue;

                Float3 delta = b.Position - a.Position;
                float distance = Length(delta);
                if (distance < 1e-6f)
                    continue;

                Float3 direction = delta / distance;
                float constraint = distance - beam.RestLength;
                float alpha = beam.Compliance * invDt2;
                float lambda = constraint / (wSum + alpha);

                a.Position += direction * (wA * lambda);
                b.Position -= direction * (wB * lambda);
                Nodes[beam.NodeA] = a;
                Nodes[beam.NodeB] = b;
            }
        }

        private void SolveGroundContacts(int nodeCount)
        {
            for (int i = 0; i < nodeCount; i++)
            {
                SoftBodyNode node = Nodes[i];
                if (node.InverseMass <= 0f)
                    continue;

                float minY = GroundHeight + node.Radius;
                if (node.Position.Y < minY)
                {
                    node.Position.Y = minY;
                    Nodes[i] = node;
                    Grounded[i] = 1;
                }
            }
        }

        private void FinalizeVelocities(int nodeCount, float dt)
        {
            float invDt = 1f / dt;
            float maxSpeedSq = MaxVelocity * MaxVelocity;

            for (int i = 0; i < nodeCount; i++)
            {
                SoftBodyNode node = Nodes[i];
                if (node.InverseMass <= 0f)
                    continue;

                Float3 velocity = (node.Position - node.PreviousPosition) * invDt;

                if (Grounded[i] != 0)
                    velocity.Y = math.abs(velocity.Y) * Clamp01(GroundRestitution);

                if (SqrLength(velocity) > maxSpeedSq)
                    velocity = Normalize(velocity) * MaxVelocity;

                node.Velocity = velocity;
                Nodes[i] = node;
            }
        }

        private void ApplyGroundFriction(int nodeCount, float deltaTime)
        {
            float friction = Clamp01(GroundFriction) * math.min(1f, deltaTime * 8f);

            for (int i = 0; i < nodeCount; i++)
            {
                SoftBodyNode node = Nodes[i];
                if (Grounded[i] == 0 || node.InverseMass <= 0f)
                    continue;

                float localFriction = Clamp01(friction * node.Friction);
                node.Velocity.X *= 1f - localFriction;
                node.Velocity.Z *= 1f - localFriction;
                Nodes[i] = node;
            }
        }

        private void ApplyBeamDamping(int beamCount)
        {
            for (int i = 0; i < beamCount; i++)
            {
                SoftBodyBeam beam = Beams[i];
                if (beam.IsBroken || beam.Damping <= 0f)
                    continue;

                SoftBodyNode a = Nodes[beam.NodeA];
                SoftBodyNode b = Nodes[beam.NodeB];

                float wSum = a.InverseMass + b.InverseMass;
                if (wSum <= 0f)
                    continue;

                Float3 delta = b.Position - a.Position;
                float distance = Length(delta);
                if (distance < 1e-6f)
                    continue;

                Float3 direction = delta / distance;
                float relativeSpeed = Float3.Dot(b.Velocity - a.Velocity, direction);
                float impulse = -relativeSpeed * beam.Damping;

                a.Velocity -= direction * (impulse * a.InverseMass / wSum);
                b.Velocity += direction * (impulse * b.InverseMass / wSum);
                Nodes[beam.NodeA] = a;
                Nodes[beam.NodeB] = b;
            }
        }

        private void ApplyYieldAndBreak(int beamCount)
        {
            float creep = Clamp01(PlasticCreep);

            for (int i = 0; i < beamCount; i++)
            {
                SoftBodyBeam beam = Beams[i];
                if (beam.IsBroken || beam.RestLength <= 1e-5f)
                    continue;

                float maxStrain = MaxStrain[i];

                if (beam.BreakStrain > 0f && maxStrain >= beam.BreakStrain)
                {
                    beam.IsBroken = true;
                    Beams[i] = beam;
                    continue;
                }

                if (maxStrain <= beam.YieldStrain)
                    continue;

                Float3 delta = Nodes[beam.NodeB].Position - Nodes[beam.NodeA].Position;
                beam.RestLength += (Length(delta) - beam.RestLength) * creep;
                beam.RestLength = math.max(1e-4f, beam.RestLength);
                Beams[i] = beam;
            }
        }

        private void Sanitize(int nodeCount, int beamCount)
        {
            float maxPositionSq = MaxPosition * MaxPosition;

            for (int i = 0; i < nodeCount; i++)
            {
                SoftBodyNode node = Nodes[i];
                if (node.InverseMass <= 0f)
                    continue;

                if (!IsFinite(node.Position))
                {
                    node.Position = IsFinite(node.PreviousPosition) ? node.PreviousPosition : Float3.Zero;
                    node.Velocity = Float3.Zero;
                    node.PreviousPosition = node.Position;
                    Nodes[i] = node;
                    continue;
                }

                if (SqrLength(node.Position) > maxPositionSq)
                {
                    node.Position = Normalize(node.Position) * MaxPosition;
                    node.Velocity = Float3.Zero;
                    node.PreviousPosition = node.Position;
                    Nodes[i] = node;
                }
            }

            for (int i = 0; i < beamCount; i++)
            {
                SoftBodyBeam beam = Beams[i];
                if (!math.isfinite(beam.RestLength) || beam.RestLength < 1e-4f)
                {
                    beam.RestLength = beam.InitialRestLength;
                    Beams[i] = beam;
                }
            }
        }

        private static float Length(Float3 value) =>
            math.sqrt(value.X * value.X + value.Y * value.Y + value.Z * value.Z);

        private static float SqrLength(Float3 value) =>
            value.X * value.X + value.Y * value.Y + value.Z * value.Z;

        private static Float3 Normalize(Float3 value)
        {
            float length = Length(value);
            return length > 1e-8f ? value / length : Float3.Zero;
        }

        private static bool IsFinite(Float3 value) =>
            math.isfinite(value.X) && math.isfinite(value.Y) && math.isfinite(value.Z);

        private static float Clamp01(float value) =>
            value < 0f ? 0f : (value > 1f ? 1f : value);
    }
}
