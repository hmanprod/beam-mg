using System;

namespace BeamMG.Simulation.SoftBody
{
    /// <summary>
    /// Solveur soft-body XPBD : nodes, beams, déformation plastique, rupture et
    /// contacts avec un sol plan.
    /// Aucune dépendance à UnityEngine.
    /// </summary>
    public sealed class SoftBodyWorld
    {
        private SoftBodyNode[] _nodes = new SoftBodyNode[64];
        private SoftBodyBeam[] _beams = new SoftBodyBeam[128];
        private bool[] _grounded = new bool[64];
        private float[] _maxStrain = new float[128];
        private Float3[] _forces = new Float3[64];
        private int _nodeCount;
        private int _beamCount;

        public Float3 Gravity = new Float3(0f, -9.81f, 0f);
        public float GroundHeight;
        public float GroundFriction = 0.9f;
        public float GroundRestitution;
        public float GlobalDamping = 0.1f;
        public float PlasticCreep = 0.05f;
        public float MaxVelocity = 200f;
        public float MaxPosition = 10000f;
        public int Substeps = 12;
        public int Iterations = 8;

        public int NodeCount => _nodeCount;
        public int BeamCount => _beamCount;
        public SoftBodyNode[] Nodes => _nodes;
        public SoftBodyBeam[] Beams => _beams;
        public Float3[] Forces => _forces;

        public ref SoftBodyNode NodeAt(int index) => ref _nodes[index];
        public ref SoftBodyBeam BeamAt(int index) => ref _beams[index];

        public void AddForce(int nodeIndex, Float3 force)
        {
            if (nodeIndex < 0 || nodeIndex >= _nodeCount)
                throw new ArgumentOutOfRangeException(nameof(nodeIndex));

            _forces[nodeIndex] += force;
        }

        public void ClearForces() => Array.Clear(_forces, 0, _nodeCount);

        public void ResetVelocities()
        {
            for (int i = 0; i < _nodeCount; i++)
            {
                ref SoftBodyNode node = ref _nodes[i];
                node.Velocity = Float3.Zero;
                node.PreviousPosition = node.Position;
            }

            ClearForces();
        }

        public int AddNode(Float3 position, float mass, float radius = 0.05f, float friction = 1f)
        {
            EnsureNodeCapacity(_nodeCount + 1);

            _nodes[_nodeCount] = new SoftBodyNode
            {
                Position = position,
                PreviousPosition = position,
                Velocity = Float3.Zero,
                InverseMass = mass > 0f ? 1f / mass : 0f,
                Radius = Math.Max(0f, radius),
                Friction = Clamp01(friction),
            };
            _grounded[_nodeCount] = false;
            return _nodeCount++;
        }

        /// <param name="restLength">Longueur de repos. Valeur négative = distance actuelle.</param>
        public int AddBeam(
            int nodeA,
            int nodeB,
            float restLength = -1f,
            float compliance = 0f,
            float damping = 0f,
            float yieldStrain = 0.05f,
            float breakStrain = 10f)
        {
            if (nodeA < 0 || nodeA >= _nodeCount)
                throw new ArgumentOutOfRangeException(nameof(nodeA));
            if (nodeB < 0 || nodeB >= _nodeCount)
                throw new ArgumentOutOfRangeException(nameof(nodeB));
            if (nodeA == nodeB)
                throw new ArgumentException("Un beam ne peut pas relier un node à lui-même.");

            EnsureBeamCapacity(_beamCount + 1);

            if (restLength < 0f)
                restLength = (_nodes[nodeB].Position - _nodes[nodeA].Position).Magnitude;

            _beams[_beamCount] = new SoftBodyBeam
            {
                NodeA = nodeA,
                NodeB = nodeB,
                RestLength = Math.Max(1e-4f, restLength),
                InitialRestLength = Math.Max(1e-4f, restLength),
                Compliance = Math.Max(0f, compliance),
                Damping = Clamp01(damping),
                YieldStrain = Math.Max(0f, yieldStrain),
                BreakStrain = Math.Max(0f, breakStrain),
                IsBroken = false,
            };
            return _beamCount++;
        }

        public void Translate(Float3 offset)
        {
            for (int i = 0; i < _nodeCount; i++)
            {
                ref SoftBodyNode node = ref _nodes[i];
                node.Position += offset;
                node.PreviousPosition += offset;
            }
        }

        public void Step(float deltaTime)
        {
            if (deltaTime <= 0f || _nodeCount == 0)
                return;

            int substeps = Math.Max(1, Substeps);
            float dt = deltaTime / substeps;

            Array.Clear(_grounded, 0, _nodeCount);

            for (int s = 0; s < substeps; s++)
            {
                Array.Clear(_maxStrain, 0, _beamCount);

                Integrate(dt);
                CaptureStrains();

                int iterations = Math.Max(0, Iterations);
                for (int it = 0; it < iterations; it++)
                {
                    SolveDistanceConstraints(dt);
                    SolveGroundContacts();
                }

                FinalizeVelocities(dt);
                ApplyBeamDamping();
                ApplyYieldAndBreak();
                Sanitize();
            }

            ApplyGroundFriction(deltaTime);
            ClearForces();
        }

        private void Integrate(float dt)
        {
            float damping = 1f / (1f + Math.Max(0f, GlobalDamping) * dt);

            for (int i = 0; i < _nodeCount; i++)
            {
                ref SoftBodyNode node = ref _nodes[i];
                if (node.IsStatic)
                    continue;

                node.Velocity += (Gravity + _forces[i] * node.InverseMass) * dt;
                node.Velocity *= damping;
                node.PreviousPosition = node.Position;
                node.Position += node.Velocity * dt;
            }
        }

        private void CaptureStrains()
        {
            for (int i = 0; i < _beamCount; i++)
            {
                ref SoftBodyBeam beam = ref _beams[i];
                if (beam.IsBroken || beam.RestLength <= 1e-5f)
                    continue;

                Float3 delta = _nodes[beam.NodeB].Position - _nodes[beam.NodeA].Position;
                float strain = MathF.Abs((delta.Magnitude - beam.RestLength) / beam.RestLength);
                if (strain > _maxStrain[i])
                    _maxStrain[i] = strain;
            }
        }

        private void SolveDistanceConstraints(float dt)
        {
            float invDt2 = 1f / (dt * dt);

            for (int i = 0; i < _beamCount; i++)
            {
                ref SoftBodyBeam beam = ref _beams[i];
                if (beam.IsBroken)
                    continue;

                ref SoftBodyNode a = ref _nodes[beam.NodeA];
                ref SoftBodyNode b = ref _nodes[beam.NodeB];

                float wA = a.InverseMass;
                float wB = b.InverseMass;
                float wSum = wA + wB;
                if (wSum <= 0f)
                    continue;

                Float3 delta = b.Position - a.Position;
                float distance = delta.Magnitude;
                if (distance < 1e-6f)
                    continue;

                Float3 direction = delta / distance;
                float constraint = distance - beam.RestLength;
                float alpha = beam.Compliance * invDt2;
                float lambda = constraint / (wSum + alpha);

                a.Position += direction * (wA * lambda);
                b.Position -= direction * (wB * lambda);
            }
        }

        private void SolveGroundContacts()
        {
            for (int i = 0; i < _nodeCount; i++)
            {
                ref SoftBodyNode node = ref _nodes[i];
                if (node.IsStatic)
                    continue;

                float minY = GroundHeight + node.Radius;
                if (node.Position.Y < minY)
                {
                    node.Position.Y = minY;
                    _grounded[i] = true;
                }
            }
        }

        private void FinalizeVelocities(float dt)
        {
            float invDt = 1f / dt;
            float maxSpeedSq = MaxVelocity * MaxVelocity;

            for (int i = 0; i < _nodeCount; i++)
            {
                ref SoftBodyNode node = ref _nodes[i];
                if (node.IsStatic)
                    continue;

                Float3 velocity = (node.Position - node.PreviousPosition) * invDt;

                if (_grounded[i])
                    velocity.Y = MathF.Abs(velocity.Y) * Clamp01(GroundRestitution);

                if (velocity.SqrMagnitude > maxSpeedSq)
                    velocity = velocity.Normalized * MaxVelocity;

                node.Velocity = velocity;
            }
        }

        private void ApplyGroundFriction(float deltaTime)
        {
            float friction = Clamp01(GroundFriction) * Math.Min(1f, deltaTime * 8f);

            for (int i = 0; i < _nodeCount; i++)
            {
                ref SoftBodyNode node = ref _nodes[i];
                if (!_grounded[i] || node.IsStatic)
                    continue;

                float localFriction = Clamp01(friction * node.Friction);
                node.Velocity.X *= 1f - localFriction;
                node.Velocity.Z *= 1f - localFriction;
            }
        }

        private void ApplyBeamDamping()
        {
            for (int i = 0; i < _beamCount; i++)
            {
                ref SoftBodyBeam beam = ref _beams[i];
                if (beam.IsBroken || beam.Damping <= 0f)
                    continue;

                ref SoftBodyNode a = ref _nodes[beam.NodeA];
                ref SoftBodyNode b = ref _nodes[beam.NodeB];

                float wSum = a.InverseMass + b.InverseMass;
                if (wSum <= 0f)
                    continue;

                Float3 delta = b.Position - a.Position;
                float distance = delta.Magnitude;
                if (distance < 1e-6f)
                    continue;

                Float3 direction = delta / distance;
                float relativeSpeed = Float3.Dot(b.Velocity - a.Velocity, direction);
                float impulse = -relativeSpeed * beam.Damping;

                a.Velocity -= direction * (impulse * a.InverseMass / wSum);
                b.Velocity += direction * (impulse * b.InverseMass / wSum);
            }
        }

        private void ApplyYieldAndBreak()
        {
            float creep = Clamp01(PlasticCreep);

            for (int i = 0; i < _beamCount; i++)
            {
                ref SoftBodyBeam beam = ref _beams[i];
                if (beam.IsBroken || beam.RestLength <= 1e-5f)
                    continue;

                float maxStrain = _maxStrain[i];

                if (beam.BreakStrain > 0f && maxStrain >= beam.BreakStrain)
                {
                    beam.IsBroken = true;
                    continue;
                }

                if (maxStrain <= beam.YieldStrain)
                    continue;

                Float3 delta = _nodes[beam.NodeB].Position - _nodes[beam.NodeA].Position;
                beam.RestLength += (delta.Magnitude - beam.RestLength) * creep;
                beam.RestLength = Math.Max(1e-4f, beam.RestLength);
            }
        }

        private void Sanitize()
        {
            float maxPositionSq = MaxPosition * MaxPosition;

            for (int i = 0; i < _nodeCount; i++)
            {
                ref SoftBodyNode node = ref _nodes[i];
                if (node.IsStatic)
                    continue;

                if (!node.Position.IsFinite)
                {
                    node.Position = node.PreviousPosition.IsFinite ? node.PreviousPosition : Float3.Zero;
                    node.Velocity = Float3.Zero;
                    node.PreviousPosition = node.Position;
                    continue;
                }

                if (node.Position.SqrMagnitude > maxPositionSq)
                {
                    node.Position = node.Position.Normalized * MaxPosition;
                    node.Velocity = Float3.Zero;
                    node.PreviousPosition = node.Position;
                }
            }

            for (int i = 0; i < _beamCount; i++)
            {
                ref SoftBodyBeam beam = ref _beams[i];
                if (!float.IsFinite(beam.RestLength) || beam.RestLength < 1e-4f)
                    beam.RestLength = beam.InitialRestLength;
            }
        }

        private void EnsureNodeCapacity(int required)
        {
            if (required <= _nodes.Length)
                return;

            int size = Math.Max(required, _nodes.Length * 2);
            Array.Resize(ref _nodes, size);
            Array.Resize(ref _grounded, size);
            Array.Resize(ref _forces, size);
        }

        private void EnsureBeamCapacity(int required)
        {
            if (required <= _beams.Length)
                return;

            int size = Math.Max(required, _beams.Length * 2);
            Array.Resize(ref _beams, size);
            Array.Resize(ref _maxStrain, size);
        }

        private static float Clamp01(float value) =>
            value < 0f ? 0f : (value > 1f ? 1f : value);
    }
}
