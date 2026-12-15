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
        private StaticBox[] _staticBoxes = new StaticBox[16];
        private int _staticBoxCount;
        private StaticCylinder[] _staticCylinders = new StaticCylinder[16];
        private int _staticCylinderCount;
        private bool[] _activeBoxes = new bool[16];
        private bool[] _activeCylinders = new bool[16];
        private readonly System.Collections.Generic.List<StaticTriangleMesh> _staticMeshes =
            new System.Collections.Generic.List<StaticTriangleMesh>();
        private Float3 _nodeBoundsMin;
        private Float3 _nodeBoundsMax;
        private float _activeMaxNodeRadius;
        private bool[] _wallContact = new bool[64];
        private Float3[] _wallNormal = new Float3[64];
        private float[] _wallFriction = new float[64];
        private float[] _wallRestitution = new float[64];
        private float[] _wallPenetration = new float[64];
        private Float3[] _preSolveVelocity = new Float3[64];
        private Float3[] _restPositions = new Float3[64];
        private int _nodeCount;
        private int _beamCount;

        // Détachement progressif : composantes du sous-graphe de beams
        // structuraux (incassables ou très résistants) reliées au châssis
        // principal par des beams « attaches » cassables.
        private int[] _structuralPart = Array.Empty<int>();
        private int[] _partNodeCount = Array.Empty<int>();
        private int[] _bridgeOffset = Array.Empty<int>();
        private int[] _bridgeBeams = Array.Empty<int>();
        private int _detachPartCount;
        private int _detachBeamCount = -1;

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

        /// <summary>
        /// Vitesse d'impact minimale (m/s) pour qu'un contact (mur, sol,
        /// véhicule) autorise la déformation permanente et la rupture des
        /// beams. En dessous, les efforts des pneus, du frein à main ou des
        /// virages restent purement élastiques : pas de voiture « en papier ».
        /// </summary>
        public float ImpactDamageMinSpeed = 4.5f;
        /// <summary>Durée (s) pendant laquelle un impact détecté autorise encore le fluage/rupture.</summary>
        public float ImpactMemorySeconds = 0.25f;
        private float _impactMemoryTimer;

        /// <summary>
        /// Rupture en chaîne : quand au moins cette fraction des attaches
        /// cassables d'une pièce est rompue, les attaches restantes cèdent et
        /// la pièce se détache.
        /// </summary>
        public bool ProgressiveDetachment = true;
        public float DetachBridgeFraction = 0.5f;

        public int NodeCount => _nodeCount;
        public int BeamCount => _beamCount;
        public int StaticMeshCount => _staticMeshes.Count;
        public SoftBodyNode[] Nodes => _nodes;
        public SoftBodyBeam[] Beams => _beams;
        public Float3[] Forces => _forces;

        /// <summary>Nombre de beams cassés pendant le dernier Step.</summary>
        public int BrokenBeamsThisStep { get; private set; }
        /// <summary>Nombre total de beams cassés depuis la création du monde.</summary>
        public int BrokenBeamCount { get; private set; }
        public int LastBrokenBeamIndex { get; private set; } = -1;
        /// <summary>Vitesse d'impact maximale contre le décor pendant le dernier Step (m/s).</summary>
        public float ImpactSpeedThisStep { get; private set; }
        /// <summary>Plus grande déformation de beam mesurée pendant le dernier Step.</summary>
        public float MaxStrainThisStep { get; private set; }
        /// <summary>Déclenché avec l'index du beam qui vient de casser.</summary>
        public event Action<int> BeamBroken;

        public ref SoftBodyNode NodeAt(int index) => ref _nodes[index];
        public ref SoftBodyBeam BeamAt(int index) => ref _beams[index];

        public void AddForce(int nodeIndex, Float3 force)
        {
            if (nodeIndex < 0 || nodeIndex >= _nodeCount)
                throw new ArgumentOutOfRangeException(nameof(nodeIndex));

            _forces[nodeIndex] += force;
        }

        public void ClearForces() => Array.Clear(_forces, 0, _nodeCount);

        /// <summary>
        /// Signale un impact externe (collision véhicule-véhicule résolue hors
        /// du Step) pour autoriser la déformation/rupture des beams.
        /// </summary>
        public void NotifyExternalImpact(float speed)
        {
            if (speed >= ImpactDamageMinSpeed)
                _impactMemoryTimer = MathF.Max(_impactMemoryTimer, ImpactMemorySeconds);
        }

        /// <summary>Casse un beam immédiatement (dégâts scriptés, tests, événements).</summary>
        public bool BreakBeam(int index)
        {
            if (index < 0 || index >= _beamCount)
                return false;

            ref SoftBodyBeam beam = ref _beams[index];
            if (beam.IsBroken)
                return false;

            beam.IsBroken = true;
            BrokenBeamsThisStep++;
            BrokenBeamCount++;
            LastBrokenBeamIndex = index;
            BeamBroken?.Invoke(index);
            return true;
        }

        /// <summary>
        /// Répare tous les beams (longueur au repos, dégâts et compteurs
        /// remis à zéro). Utilisé par le reset du véhicule.
        /// </summary>
        public void RepairAllBeams()
        {
            for (int i = 0; i < _beamCount; i++)
            {
                ref SoftBodyBeam beam = ref _beams[i];
                beam.IsBroken = false;
                beam.RestLength = beam.InitialRestLength;
                _maxStrain[i] = 0f;
            }

            BrokenBeamCount = 0;
            BrokenBeamsThisStep = 0;
            LastBrokenBeamIndex = -1;
        }

        public int AddStaticBox(
            Float3 center,
            Float3 halfExtents,
            Float3 axisX,
            Float3 axisY,
            Float3 axisZ,
            float friction = 0.6f,
            float restitution = 0f)
        {
            EnsureStaticBoxCapacity(_staticBoxCount + 1);

            _staticBoxes[_staticBoxCount] = new StaticBox
            {
                Center = center,
                HalfExtents = new Float3(
                    MathF.Abs(halfExtents.X),
                    MathF.Abs(halfExtents.Y),
                    MathF.Abs(halfExtents.Z)),
                AxisX = axisX.SqrMagnitude > 1e-8f ? axisX.Normalized : new Float3(1f, 0f, 0f),
                AxisY = axisY.SqrMagnitude > 1e-8f ? axisY.Normalized : new Float3(0f, 1f, 0f),
                AxisZ = axisZ.SqrMagnitude > 1e-8f ? axisZ.Normalized : new Float3(0f, 0f, 1f),
                Friction = Clamp01(friction),
                Restitution = Clamp01(restitution),
            };

            return _staticBoxCount++;
        }

        public int AddStaticCylinder(
            Float3 center,
            float radius,
            float height,
            Float3 axis,
            float friction = 0.6f,
            float restitution = 0f)
        {
            EnsureStaticCylinderCapacity(_staticCylinderCount + 1);

            Float3 unitAxis = axis.SqrMagnitude > 1e-8f
                ? axis.Normalized
                : new Float3(0f, 1f, 0f);
            Float3 helper = MathF.Abs(Float3.Dot(unitAxis, Float3.Up)) > 0.9f
                ? new Float3(1f, 0f, 0f)
                : Float3.Up;
            Float3 axisX = Float3.Cross(helper, unitAxis).Normalized;
            Float3 axisZ = Float3.Cross(unitAxis, axisX).Normalized;

            _staticCylinders[_staticCylinderCount] = new StaticCylinder
            {
                Center = center,
                Axis = unitAxis,
                AxisX = axisX,
                AxisZ = axisZ,
                Radius = MathF.Max(0f, radius),
                HalfHeight = MathF.Max(0f, height) * 0.5f,
                Friction = Clamp01(friction),
                Restitution = Clamp01(restitution),
            };

            return _staticCylinderCount++;
        }

        /// <summary>
        /// Enregistre un maillage statique triangulaire (sommets et indices en
        /// coordonnées monde). Retourne son index, ou -1 si invalide.
        /// </summary>
        public int AddStaticTriangleMesh(
            Float3[] vertices,
            int[] triangles,
            float friction = 0.6f,
            float restitution = 0f)
        {
            StaticTriangleMesh mesh = StaticTriangleMesh.Build(
                vertices,
                triangles,
                Clamp01(friction),
                Clamp01(restitution));
            if (mesh == null)
                return -1;

            _staticMeshes.Add(mesh);
            return _staticMeshes.Count - 1;
        }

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

        /// <summary>
        /// Cherche la surface de support la plus haute sous une position (sol + boîtes).
        /// Utilisé par les roues raycast pour grimper les rampes.
        /// </summary>
        public bool TrySampleSupport(Float3 position, out Float3 supportPoint, out Float3 normal)
        {
            supportPoint = new Float3(position.X, GroundHeight, position.Z);
            normal = new Float3(0f, 1f, 0f);

            for (int i = 0; i < _staticBoxCount; i++)
            {
                ref StaticBox box = ref _staticBoxes[i];

                Float3 local = position - box.Center;
                float lx = Float3.Dot(local, box.AxisX);
                float lz = Float3.Dot(local, box.AxisZ);

                if (MathF.Abs(lx) > box.HalfExtents.X || MathF.Abs(lz) > box.HalfExtents.Z)
                    continue;

                Float3 top = box.Center
                             + box.AxisX * lx
                             + box.AxisY * box.HalfExtents.Y
                             + box.AxisZ * lz;

                // Ignore les faces trop hautes (murs) : une roue ne doit pas
                // grimper instantanément sur le sommet d'un mur.
                if (top.Y <= position.Y + 0.4f && top.Y > supportPoint.Y + 1e-4f)
                {
                    supportPoint = top;
                    normal = box.AxisY;
                }
            }

            for (int i = 0; i < _staticCylinderCount; i++)
            {
                ref StaticCylinder cylinder = ref _staticCylinders[i];

                // Seuls les cylindres verticaux servent de surface de roulement
                // (cônes, piles de pneus). Les poteaux restent des obstacles.
                if (MathF.Abs(cylinder.Axis.Y) < 0.9f)
                    continue;

                Float3 delta = position - cylinder.Center;
                float dx = delta.X;
                float dz = delta.Z;
                if (dx * dx + dz * dz > cylinder.Radius * cylinder.Radius)
                    continue;

                float topY = cylinder.Center.Y +
                             cylinder.HalfHeight * MathF.Sign(cylinder.Axis.Y);
                if (topY <= position.Y + 0.4f && topY > supportPoint.Y + 1e-4f)
                {
                    supportPoint = new Float3(position.X, topY, position.Z);
                    normal = new Float3(0f, 1f, 0f);
                }
            }

            for (int m = 0; m < _staticMeshes.Count; m++)
            {
                StaticTriangleMesh mesh = _staticMeshes[m];
                int cell = mesh.CellIndexAt(position);
                int start = mesh.CellOffsets[cell];
                int end = mesh.CellOffsets[cell + 1];

                for (int k = start; k < end; k++)
                {
                    int t = mesh.CellTriangles[k] * 3;
                    Float3 a = mesh.Vertices[mesh.Triangles[t]];
                    Float3 b = mesh.Vertices[mesh.Triangles[t + 1]];
                    Float3 c = mesh.Vertices[mesh.Triangles[t + 2]];

                    float x1 = b.X - a.X, z1 = b.Z - a.Z;
                    float x2 = c.X - a.X, z2 = c.Z - a.Z;
                    float det = x1 * z2 - x2 * z1;
                    if (MathF.Abs(det) < 1e-7f)
                        continue;

                    float px = position.X - a.X;
                    float pz = position.Z - a.Z;
                    float u = (px * z2 - x2 * pz) / det;
                    float v = (x1 * pz - px * z1) / det;
                    if (u < -1e-4f || v < -1e-4f || u + v > 1.0001f)
                        continue;

                    float y = a.Y + u * (b.Y - a.Y) + v * (c.Y - a.Y);
                    if (y > position.Y + 0.4f || y <= supportPoint.Y + 1e-4f)
                        continue;

                    Float3 triNormal = Float3.Cross(b - a, c - a);
                    if (triNormal.SqrMagnitude < 1e-10f)
                        continue;
                    triNormal = triNormal.Normalized;
                    if (triNormal.Y < 0f)
                        triNormal = triNormal * -1f;

                    supportPoint = new Float3(position.X, y, position.Z);
                    normal = triNormal;
                }
            }

            return true;
        }

        public int AddNode(
            Float3 position,
            float mass,
            float radius = 0.05f,
            float friction = 1f,
            bool collision = true)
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
                Collision = collision,
            };
            _grounded[_nodeCount] = false;
            _restPositions[_nodeCount] = position;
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
                _restPositions[i] += offset;
            }
        }

        /// <summary>
        /// Remet les nodes dans leur géométrie d'origine (positions au repos,
        /// vitesses nulles). Utilisé par le reset/réparation du véhicule.
        /// </summary>
        public void ResetToRest()
        {
            for (int i = 0; i < _nodeCount; i++)
            {
                ref SoftBodyNode node = ref _nodes[i];
                node.Position = _restPositions[i];
                node.PreviousPosition = _restPositions[i];
                node.Velocity = Float3.Zero;
            }

            ClearForces();
            ImpactSpeedThisStep = 0f;
            _impactMemoryTimer = 0f;
        }

        public void Step(float deltaTime)
        {
            if (deltaTime <= 0f || _nodeCount == 0)
                return;

            int substeps = Math.Max(1, Substeps);
            float dt = deltaTime / substeps;

            Array.Clear(_grounded, 0, _nodeCount);
            UpdateStaticContactCulling();
            _impactMemoryTimer = MathF.Max(0f, _impactMemoryTimer - deltaTime);
            BrokenBeamsThisStep = 0;
            ImpactSpeedThisStep = 0f;
            MaxStrainThisStep = 0f;

            for (int s = 0; s < substeps; s++)
            {
                Array.Clear(_maxStrain, 0, _beamCount);
                Array.Clear(_wallContact, 0, _nodeCount);
                Array.Clear(_wallPenetration, 0, _nodeCount);

                Integrate(dt);
                CaptureStrains();

                int iterations = Math.Max(0, Iterations);
                for (int it = 0; it < iterations; it++)
                {
                    SolveDistanceConstraints(dt);
                    SolveGroundContacts();
                    SolveStaticBoxes();
                    SolveStaticCylinders();
                    SolveStaticTriangleMeshes();
                }

                FinalizeVelocities(dt);
                ApplyBeamDamping();
                ApplyYieldAndBreak();
                Sanitize();
            }

            ApplyGroundFriction(deltaTime);
            ClearForces();

            if (ImpactSpeedThisStep >= ImpactDamageMinSpeed)
                _impactMemoryTimer = ImpactMemorySeconds;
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
                _preSolveVelocity[i] = node.Velocity;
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
                if (node.IsStatic || !node.Collision)
                    continue;

                float minY = GroundHeight + node.Radius;
                if (node.Position.Y < minY)
                {
                    node.Position.Y = minY;
                    _grounded[i] = true;
                }
            }
        }

        private void UpdateStaticContactCulling()
        {
            if (_nodeCount == 0)
            {
                Array.Clear(_activeBoxes, 0, _staticBoxCount);
                Array.Clear(_activeCylinders, 0, _staticCylinderCount);
                return;
            }

            _nodeBoundsMin = _nodes[0].Position;
            _nodeBoundsMax = _nodes[0].Position;
            float maxNodeRadius = _nodes[0].Radius;

            for (int i = 1; i < _nodeCount; i++)
            {
                Float3 position = _nodes[i].Position;
                _nodeBoundsMin = new Float3(
                    MathF.Min(_nodeBoundsMin.X, position.X),
                    MathF.Min(_nodeBoundsMin.Y, position.Y),
                    MathF.Min(_nodeBoundsMin.Z, position.Z));
                _nodeBoundsMax = new Float3(
                    MathF.Max(_nodeBoundsMax.X, position.X),
                    MathF.Max(_nodeBoundsMax.Y, position.Y),
                    MathF.Max(_nodeBoundsMax.Z, position.Z));
                maxNodeRadius = MathF.Max(maxNodeRadius, _nodes[i].Radius);
            }

            _activeMaxNodeRadius = maxNodeRadius;

            for (int i = 0; i < _staticBoxCount; i++)
            {
                ref StaticBox box = ref _staticBoxes[i];
                float radius = box.HalfExtents.Magnitude + maxNodeRadius;
                _activeBoxes[i] = OverlapsBounds(
                    box.Center,
                    radius,
                    _nodeBoundsMin,
                    _nodeBoundsMax);
            }

            for (int i = 0; i < _staticCylinderCount; i++)
            {
                ref StaticCylinder cylinder = ref _staticCylinders[i];
                float radius = MathF.Sqrt(
                    cylinder.Radius * cylinder.Radius +
                    cylinder.HalfHeight * cylinder.HalfHeight) + maxNodeRadius;
                _activeCylinders[i] = OverlapsBounds(
                    cylinder.Center,
                    radius,
                    _nodeBoundsMin,
                    _nodeBoundsMax);
            }
        }

        private static bool OverlapsBounds(
            Float3 center,
            float radius,
            Float3 boundsMin,
            Float3 boundsMax)
        {
            float dx = MathF.Max(
                0f,
                MathF.Max(boundsMin.X - center.X, center.X - boundsMax.X));
            float dy = MathF.Max(
                0f,
                MathF.Max(boundsMin.Y - center.Y, center.Y - boundsMax.Y));
            float dz = MathF.Max(
                0f,
                MathF.Max(boundsMin.Z - center.Z, center.Z - boundsMax.Z));

            return dx * dx + dy * dy + dz * dz <= radius * radius;
        }

        private void SolveStaticBoxes()
        {
            if (_staticBoxCount == 0)
                return;

            for (int i = 0; i < _nodeCount; i++)
            {
                ref SoftBodyNode node = ref _nodes[i];
                if (node.IsStatic || !node.Collision)
                    continue;

                float radius = node.Radius;

                for (int b = 0; b < _staticBoxCount; b++)
                {
                    if (!_activeBoxes[b])
                        continue;

                    ref StaticBox box = ref _staticBoxes[b];

                    Float3 offset = node.Position - box.Center;
                    float lx = Float3.Dot(offset, box.AxisX);
                    float ly = Float3.Dot(offset, box.AxisY);
                    float lz = Float3.Dot(offset, box.AxisZ);

                    float cx = ClampValue(lx, -box.HalfExtents.X, box.HalfExtents.X);
                    float cy = ClampValue(ly, -box.HalfExtents.Y, box.HalfExtents.Y);
                    float cz = ClampValue(lz, -box.HalfExtents.Z, box.HalfExtents.Z);

                    Float3 closest = box.Center
                        + box.AxisX * cx
                        + box.AxisY * cy
                        + box.AxisZ * cz;

                    Float3 delta = node.Position - closest;
                    float distanceSq = delta.SqrMagnitude;
                    if (distanceSq > radius * radius)
                        continue;

                    Float3 normal;
                    float penetration;

                    if (distanceSq > 1e-8f)
                    {
                        float distance = MathF.Sqrt(distanceSq);
                        normal = delta / distance;
                        penetration = radius - distance;
                    }
                    else
                    {
                        // Node inside the box: push through the nearest face.
                        float dx = box.HalfExtents.X - MathF.Abs(lx);
                        float dy = box.HalfExtents.Y - MathF.Abs(ly);
                        float dz = box.HalfExtents.Z - MathF.Abs(lz);

                        if (dx <= dy && dx <= dz)
                        {
                            normal = box.AxisX * (lx >= 0f ? 1f : -1f);
                            penetration = dx + radius;
                        }
                        else if (dy <= dz)
                        {
                            normal = box.AxisY * (ly >= 0f ? 1f : -1f);
                            penetration = dy + radius;
                        }
                        else
                        {
                            normal = box.AxisZ * (lz >= 0f ? 1f : -1f);
                            penetration = dz + radius;
                        }
                    }

                    node.Position += normal * penetration;
                    _wallContact[i] = true;
                    _wallNormal[i] = normal;
                    _wallFriction[i] = box.Friction;
                    _wallRestitution[i] = box.Restitution;
                    _wallPenetration[i] = MathF.Max(_wallPenetration[i], penetration);
                }
            }
        }

        private void SolveStaticCylinders()
        {
            if (_staticCylinderCount == 0)
                return;

            for (int i = 0; i < _nodeCount; i++)
            {
                ref SoftBodyNode node = ref _nodes[i];
                if (node.IsStatic || !node.Collision)
                    continue;

                float nodeRadius = node.Radius;

                for (int c = 0; c < _staticCylinderCount; c++)
                {
                    if (!_activeCylinders[c])
                        continue;

                    ref StaticCylinder cylinder = ref _staticCylinders[c];

                    Float3 offset = node.Position - cylinder.Center;
                    float axial = Float3.Dot(offset, cylinder.Axis);
                    Float3 radial = offset - cylinder.Axis * axial;
                    float radialLength = radial.Magnitude;

                    Float3 radialDirection;
                    if (radialLength > 1e-6f)
                        radialDirection = radial / radialLength;
                    else
                        radialDirection = cylinder.AxisX;

                    Float3 normal;
                    float penetration;

                    bool inside = radialLength <= cylinder.Radius &&
                                  MathF.Abs(axial) <= cylinder.HalfHeight;

                    if (inside)
                    {
                        // Node dans le cylindre : sortir par la face la plus proche.
                        float radialPenetration = cylinder.Radius - radialLength;
                        float axialPenetration =
                            cylinder.HalfHeight - MathF.Abs(axial);

                        if (radialPenetration <= axialPenetration)
                        {
                            normal = radialDirection;
                            penetration = radialPenetration + nodeRadius;
                        }
                        else
                        {
                            normal = cylinder.Axis * (axial >= 0f ? 1f : -1f);
                            penetration = axialPenetration + nodeRadius;
                        }
                    }
                    else
                    {
                        float clampedAxial = ClampValue(
                            axial,
                            -cylinder.HalfHeight,
                            cylinder.HalfHeight);
                        float clampedRadial = MathF.Min(
                            radialLength,
                            cylinder.Radius);

                        Float3 closest = cylinder.Center
                            + cylinder.Axis * clampedAxial
                            + radialDirection * clampedRadial;

                        Float3 delta = node.Position - closest;
                        float distanceSq = delta.SqrMagnitude;
                        if (distanceSq > nodeRadius * nodeRadius)
                            continue;

                        if (distanceSq > 1e-8f)
                        {
                            float distance = MathF.Sqrt(distanceSq);
                            normal = delta / distance;
                            penetration = nodeRadius - distance;
                        }
                        else
                        {
                            normal = radialDirection;
                            penetration = nodeRadius;
                        }
                    }

                    node.Position += normal * penetration;
                    _wallContact[i] = true;
                    _wallNormal[i] = normal;
                    _wallFriction[i] = cylinder.Friction;
                    _wallRestitution[i] = cylinder.Restitution;
                    _wallPenetration[i] = MathF.Max(_wallPenetration[i], penetration);
                }
            }
        }

        private void SolveStaticTriangleMeshes()
        {
            if (_staticMeshes.Count == 0)
                return;

            float maxRadius = _activeMaxNodeRadius;

            for (int m = 0; m < _staticMeshes.Count; m++)
            {
                StaticTriangleMesh mesh = _staticMeshes[m];
                // Marge de cellule : le maillage doit être actif avant que le
                // node n'entre dans son rayon, sinon un pas rapide peut le
                // traverser avant l'activation.
                float margin = maxRadius + mesh.CellSize;

                // Broad-phase AABB globale.
                if (_nodeBoundsMax.X + margin < mesh.Min.X ||
                    _nodeBoundsMin.X - margin > mesh.Max.X ||
                    _nodeBoundsMax.Y + margin < mesh.Min.Y ||
                    _nodeBoundsMin.Y - margin > mesh.Max.Y ||
                    _nodeBoundsMax.Z + margin < mesh.Min.Z ||
                    _nodeBoundsMin.Z - margin > mesh.Max.Z)
                    continue;

                for (int i = 0; i < _nodeCount; i++)
                {
                    ref SoftBodyNode node = ref _nodes[i];
                    if (node.IsStatic || !node.Collision)
                        continue;

                    float radius = node.Radius;
                    int cell = mesh.CellIndexAt(node.Position);
                    int start = mesh.CellOffsets[cell];
                    int end = mesh.CellOffsets[cell + 1];

                    for (int k = start; k < end; k++)
                    {
                        int t = mesh.CellTriangles[k] * 3;
                        Float3 a = mesh.Vertices[mesh.Triangles[t]];
                        Float3 b = mesh.Vertices[mesh.Triangles[t + 1]];
                        Float3 c = mesh.Vertices[mesh.Triangles[t + 2]];

                        Float3 closest = StaticTriangleMesh.ClosestPointOnTriangle(
                            node.Position, a, b, c);
                        Float3 delta = node.Position - closest;
                        float distanceSq = delta.SqrMagnitude;
                        if (distanceSq > radius * radius)
                            continue;

                        Float3 normal;
                        float penetration;

                        if (distanceSq > 1e-8f)
                        {
                            float distance = MathF.Sqrt(distanceSq);
                            normal = delta / distance;
                            penetration = radius - distance;
                        }
                        else
                        {
                            Float3 faceNormal = Float3.Cross(b - a, c - a);
                            if (faceNormal.SqrMagnitude < 1e-10f)
                                continue;

                            faceNormal = faceNormal.Normalized;
                            if (Float3.Dot(node.Position - a, faceNormal) < 0f)
                                faceNormal = faceNormal * -1f;
                            normal = faceNormal;
                            penetration = radius;
                        }

                        node.Position += normal * penetration;
                        _wallContact[i] = true;
                        _wallNormal[i] = normal;
                        _wallFriction[i] = mesh.Friction;
                        _wallRestitution[i] = mesh.Restitution;
                        _wallPenetration[i] = MathF.Max(_wallPenetration[i], penetration);
                    }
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
                {
                    velocity.Y = MathF.Abs(velocity.Y) * Clamp01(GroundRestitution);
                    float groundImpact = -_preSolveVelocity[i].Y;
                    if (groundImpact > ImpactSpeedThisStep)
                        ImpactSpeedThisStep = groundImpact;
                }

                if (_wallContact[i])
                {
                    Float3 normal = _wallNormal[i];
                    float preNormal = Float3.Dot(_preSolveVelocity[i], normal);
                    float postNormal = Float3.Dot(velocity, normal);
                    float normalBudget = 0f;

                    if (preNormal < 0f)
                    {
                        float wallImpact = -preNormal;
                        if (wallImpact > ImpactSpeedThisStep)
                            ImpactSpeedThisStep = wallImpact;

                        // Rebond sur la vitesse normale d'avant résolution
                        // (la projection de position, elle, annule la vitesse).
                        float restitution = Clamp01(_wallRestitution[i]);
                        float bounce = MathF.Abs(preNormal) > 0.5f
                            ? restitution
                            : 0f;
                        velocity -= normal * postNormal;
                        velocity += normal * (-preNormal * bounce);
                        normalBudget = MathF.Max(
                            MathF.Abs(preNormal),
                            _wallPenetration[i] / MathF.Max(dt, 1e-5f));
                    }
                    else if (postNormal < 0f)
                    {
                        velocity -= normal * postNormal;
                        normalBudget = MathF.Abs(postNormal) +
                                       _wallPenetration[i] / MathF.Max(dt, 1e-5f);
                    }

                    // Friction de Coulomb simplifiée : l'impulsion tangentielle
                    // est plafonnée à mu * impulsion normale.
                    if (normalBudget > 0f)
                    {
                        Float3 normalVelocity = normal * Float3.Dot(velocity, normal);
                        Float3 tangent = velocity - normalVelocity;
                        float tangentSpeed = tangent.Magnitude;
                        if (tangentSpeed > 1e-5f)
                        {
                            float friction = Clamp01(_wallFriction[i]);
                            float maxDelta = friction * normalBudget;
                            float scale = MathF.Max(0f, 1f - maxDelta / tangentSpeed);
                            velocity = normalVelocity + tangent * scale;
                        }
                    }

                    velocity *= 0.995f;
                }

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

        private const float StructuralBreakStrain = 5f;

        private static bool IsStructuralBeam(in SoftBodyBeam beam) =>
            beam.BreakStrain <= 0f || beam.BreakStrain > StructuralBreakStrain;

        private void ApplyYieldAndBreak()
        {
            float creep = Clamp01(PlasticCreep);

            // Seul un impact (contact brutal contre le décor, le sol ou un
            // autre véhicule) autorise le fluage plastique et la rupture. Un
            // frein à main à haute vitesse ou un virage appuie fort sur les
            // pneus mais ne déforme pas le châssis.
            bool impactActive = _impactMemoryTimer > 0f ||
                                ImpactSpeedThisStep >= ImpactDamageMinSpeed;

            for (int i = 0; i < _beamCount; i++)
            {
                ref SoftBodyBeam beam = ref _beams[i];
                float maxStrain = _maxStrain[i];
                if (maxStrain > MaxStrainThisStep)
                    MaxStrainThisStep = maxStrain;

                if (!impactActive || beam.IsBroken || beam.RestLength <= 1e-5f)
                    continue;

                if (beam.BreakStrain > 0f && maxStrain >= beam.BreakStrain)
                {
                    BreakBeam(i);
                    continue;
                }

                if (maxStrain <= beam.YieldStrain)
                    continue;

                Float3 delta = _nodes[beam.NodeB].Position - _nodes[beam.NodeA].Position;
                beam.RestLength += (delta.Magnitude - beam.RestLength) * creep;
                beam.RestLength = Math.Max(1e-4f, beam.RestLength);
            }

            if (ProgressiveDetachment)
                TryDetachParts();
        }

        /// <summary>
        /// Reconstruit les composantes « pièces » (sous-graphe des beams
        /// structuraux) et leurs attaches cassables vers le châssis principal.
        /// </summary>
        private void EnsureDetachGroups()
        {
            _detachBeamCount = _beamCount;
            int n = _nodeCount;
            if (n == 0)
            {
                _detachPartCount = 0;
                _structuralPart = Array.Empty<int>();
                _partNodeCount = Array.Empty<int>();
                _bridgeOffset = Array.Empty<int>();
                _bridgeBeams = Array.Empty<int>();
                return;
            }

            var parent = new int[n];
            var size = new int[n];
            for (int i = 0; i < n; i++)
            {
                parent[i] = i;
                size[i] = 1;
            }

            for (int b = 0; b < _beamCount; b++)
            {
                ref SoftBodyBeam beam = ref _beams[b];
                if (!IsStructuralBeam(beam))
                    continue;
                UnionNodes(parent, size, beam.NodeA, beam.NodeB);
            }

            int mainRoot = 0;
            int mainSize = -1;
            for (int i = 0; i < n; i++)
            {
                int root = FindNode(parent, i);
                if (size[root] > mainSize)
                {
                    mainSize = size[root];
                    mainRoot = root;
                }
            }

            var rootPart = new int[n];
            for (int i = 0; i < n; i++)
                rootPart[i] = -1;

            rootPart[mainRoot] = 0;
            int partCount = 1;
            _structuralPart = new int[n];
            for (int i = 0; i < n; i++)
            {
                int root = FindNode(parent, i);
                if (rootPart[root] < 0)
                    rootPart[root] = partCount++;
                _structuralPart[i] = rootPart[root];
            }

            _partNodeCount = new int[partCount];
            for (int i = 0; i < n; i++)
                _partNodeCount[_structuralPart[i]]++;

            // Attaches : beams cassables dont les deux extrémités sont dans
            // deux pièces différentes.
            var counts = new int[partCount];
            for (int b = 0; b < _beamCount; b++)
            {
                ref SoftBodyBeam beam = ref _beams[b];
                if (IsStructuralBeam(beam))
                    continue;

                int pa = _structuralPart[beam.NodeA];
                int pb = _structuralPart[beam.NodeB];
                if (pa == pb)
                    continue;
                if (pa != 0) counts[pa]++;
                if (pb != 0) counts[pb]++;
            }

            _bridgeOffset = new int[partCount + 1];
            for (int p = 1; p < partCount; p++)
                _bridgeOffset[p + 1] = _bridgeOffset[p] + counts[p];

            _bridgeBeams = new int[_bridgeOffset[partCount]];
            var cursor = new int[partCount];
            for (int p = 0; p < partCount; p++)
                cursor[p] = _bridgeOffset[p];

            for (int b = 0; b < _beamCount; b++)
            {
                ref SoftBodyBeam beam = ref _beams[b];
                if (IsStructuralBeam(beam))
                    continue;

                int pa = _structuralPart[beam.NodeA];
                int pb = _structuralPart[beam.NodeB];
                if (pa == pb)
                    continue;
                if (pa != 0) _bridgeBeams[cursor[pa]++] = b;
                if (pb != 0) _bridgeBeams[cursor[pb]++] = b;
            }

            _detachPartCount = partCount;
        }

        private void TryDetachParts()
        {
            if (_detachBeamCount != _beamCount)
                EnsureDetachGroups();
            if (_detachPartCount <= 1)
                return;

            float fraction = ClampValue(DetachBridgeFraction, 0.01f, 1f);
            for (int p = 1; p < _detachPartCount; p++)
            {
                // Les pièces minuscules (un seul node) restent gérées par la
                // rupture normale de leurs beams.
                if (_partNodeCount[p] < 3)
                    continue;

                int start = _bridgeOffset[p];
                int end = _bridgeOffset[p + 1];
                int total = end - start;
                if (total <= 1)
                    continue;

                int broken = 0;
                for (int k = start; k < end; k++)
                {
                    if (_beams[_bridgeBeams[k]].IsBroken)
                        broken++;
                }

                if (broken == 0 || broken >= total)
                    continue;
                if (broken < total * fraction)
                    continue;

                // Rupture en chaîne : les attaches restantes cèdent.
                for (int k = start; k < end; k++)
                {
                    int beamIndex = _bridgeBeams[k];
                    if (!_beams[beamIndex].IsBroken)
                        BreakBeam(beamIndex);
                }
            }
        }

        private static int FindNode(int[] parent, int x)
        {
            int root = x;
            while (parent[root] != root)
                root = parent[root];

            while (parent[x] != x)
            {
                int next = parent[x];
                parent[x] = root;
                x = next;
            }

            return root;
        }

        private static void UnionNodes(int[] parent, int[] size, int a, int b)
        {
            int ra = FindNode(parent, a);
            int rb = FindNode(parent, b);
            if (ra == rb)
                return;

            if (size[ra] < size[rb])
            {
                int swap = ra;
                ra = rb;
                rb = swap;
            }

            parent[rb] = ra;
            size[ra] += size[rb];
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
            Array.Resize(ref _wallContact, size);
            Array.Resize(ref _wallNormal, size);
            Array.Resize(ref _wallFriction, size);
            Array.Resize(ref _wallRestitution, size);
            Array.Resize(ref _wallPenetration, size);
            Array.Resize(ref _preSolveVelocity, size);
            Array.Resize(ref _restPositions, size);
        }

        private void EnsureBeamCapacity(int required)
        {
            if (required <= _beams.Length)
                return;

            int size = Math.Max(required, _beams.Length * 2);
            Array.Resize(ref _beams, size);
            Array.Resize(ref _maxStrain, size);
        }

        private void EnsureStaticBoxCapacity(int required)
        {
            if (required <= _staticBoxes.Length)
                return;

            int size = Math.Max(required, _staticBoxes.Length * 2);
            Array.Resize(ref _staticBoxes, size);
            Array.Resize(ref _activeBoxes, size);
        }

        private void EnsureStaticCylinderCapacity(int required)
        {
            if (required <= _staticCylinders.Length)
                return;

            int size = Math.Max(required, _staticCylinders.Length * 2);
            Array.Resize(ref _staticCylinders, size);
            Array.Resize(ref _activeCylinders, size);
        }

        private static float ClampValue(float value, float min, float max) =>
            value < min ? min : (value > max ? max : value);

        private static float Clamp01(float value) =>
            value < 0f ? 0f : (value > 1f ? 1f : value);
    }
}
