using System;
using System.Collections.Generic;
using BeamMG.Simulation;
using BeamMG.Simulation.SoftBody;
using BeamMG.Simulation.Vehicle;
using UnityEngine;
using UnityEngine.Rendering;

namespace BeamMG.Runtime.Vehicle
{
    /// <summary>
    /// Skinne le mesh de caisse sur les nodes soft-body.
    /// Les 45 sous-objets du modèle importé sont fusionnés en un seul mesh
    /// (submeshes par matériau) : une seule mise à jour de vertices par frame
    /// au lieu de 45, et un seul recalcul de normales périodique.
    /// </summary>
    public sealed class VehicleMeshSkinner : MonoBehaviour
    {
        [NonSerialized] public SoftBodyWorld World;
        [NonSerialized] public SoftBodyVehicle Vehicle;
        public int MaxInfluences = 4;
        public int NormalUpdateEvery = 15;
        public bool IsInitialized { get; private set; }

        /// <summary>Nombre de composantes détachées du châssis principal.</summary>
        public int DetachedPieceCount { get; private set; }
        /// <summary>Nombre de vertices appartenant à des pièces détachées.</summary>
        public int DetachedVertexCount { get; private set; }

        [SerializeField] private int _vertexCount;

        private Vector3[] _nodeRest;
        private Vector3[] _nodeBodyRest;
        private Vector3[] _nodeDisplacements;
        private Vector3 _restCenter;
        private Quaternion _restRotation = Quaternion.identity;
        private readonly List<MeshBinding> _bindings = new List<MeshBinding>();
        private readonly BeamPartition _partition = new BeamPartition();
        private int _processedBrokenBeams = -1;
        private int _frame;

        public void Initialize(SoftBodyWorld world, SoftBodyVehicle vehicle = null)
        {
            World = world;
            Vehicle = vehicle;
            _bindings.Clear();
            _vertexCount = 0;
            IsInitialized = false;

            if (world == null || world.NodeCount == 0)
                return;

            try
            {
                InitializeInternal(world);
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"VehicleMeshSkinner : initialisation impossible ({exception.Message}). " +
                                 "Le mesh reste rigide ; activer Read/Write sur le modèle.");
                _bindings.Clear();
            }

            IsInitialized = _bindings.Count > 0;
        }

        private void InitializeInternal(SoftBodyWorld world)
        {
            _nodeRest = new Vector3[world.NodeCount];
            _nodeDisplacements = new Vector3[world.NodeCount];
            for (int i = 0; i < world.NodeCount; i++)
                _nodeRest[i] = ToVector3(world.Nodes[i].Position);

            MeshFilter[] filters = GetComponentsInChildren<MeshFilter>(true);
            if (filters.Length == 0)
                return;

            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var materials = new List<Material>();
            var triangles = new List<List<int>>();

            Matrix4x4 worldToRoot = transform.worldToLocalMatrix;

            // Pose de référence (au repos) pour le skinning : les nodes et les
            // vertices sont exprimés dans le repère rigide du véhicule. Ainsi
            // une rotation/translation d'ensemble de la voiture est reproduite
            // exactement, sans déformer le mesh.
            if (Vehicle != null)
            {
                _restCenter = ToVector3(Vehicle.Center);
                Vector3 forward = ToVector3(Vehicle.Forward);
                Vector3 up = ToVector3(Vehicle.Up);
                _restRotation = forward.sqrMagnitude > 1e-6f && up.sqrMagnitude > 1e-6f
                    ? Quaternion.LookRotation(forward.normalized, up.normalized)
                    : Quaternion.identity;
            }
            else
            {
                _restCenter = Vector3.zero;
                _restRotation = Quaternion.identity;
            }

            Quaternion restInverse = Quaternion.Inverse(_restRotation);
            _nodeBodyRest = new Vector3[world.NodeCount];
            for (int i = 0; i < world.NodeCount; i++)
                _nodeBodyRest[i] = restInverse * (_nodeRest[i] - _restCenter);

            for (int f = 0; f < filters.Length; f++)
            {
                MeshFilter filter = filters[f];
                if (filter == null)
                    continue;

                Mesh source = filter.sharedMesh;
                if (source == null || source.vertexCount == 0)
                    continue;

                MeshRenderer sourceRenderer = filter.GetComponent<MeshRenderer>();
                Material[] sourceMaterials = sourceRenderer != null
                    ? sourceRenderer.sharedMaterials
                    : null;

                Matrix4x4 toRoot = worldToRoot * filter.transform.localToWorldMatrix;
                Vector3[] sourceVertices = source.vertices;
                Vector3[] sourceNormals = source.normals;
                Vector2[] sourceUvs = source.uv;
                bool hasNormals = sourceNormals.Length == sourceVertices.Length;
                bool hasUvs = sourceUvs.Length == sourceVertices.Length;

                int baseVertex = vertices.Count;

                for (int v = 0; v < sourceVertices.Length; v++)
                {
                    vertices.Add(toRoot.MultiplyPoint3x4(sourceVertices[v]));
                    normals.Add(hasNormals
                        ? toRoot.MultiplyVector(sourceNormals[v]).normalized
                        : Vector3.up);
                    uvs.Add(hasUvs ? sourceUvs[v] : Vector2.zero);
                }

                int subMeshCount = source.subMeshCount;
                for (int sub = 0; sub < subMeshCount; sub++)
                {
                    Material material = sourceMaterials != null &&
                                         sub < sourceMaterials.Length
                        ? sourceMaterials[sub]
                        : null;

                    if (material == null)
                        continue;

                    int materialIndex = FindOrAddMaterial(materials, triangles, material);
                    int[] sourceTriangles = source.GetTriangles(sub);
                    List<int> target = triangles[materialIndex];

                    for (int t = 0; t < sourceTriangles.Length; t++)
                        target.Add(baseVertex + sourceTriangles[t]);
                }
            }

            if (vertices.Count == 0 || materials.Count == 0)
                return;

            // Les nodes physiques ont été recentrés en soustrayant la moyenne
            // des nodes source (JSON). Le mesh, lui, est dans le repère source
            // (DAE/JBeam) : on applique la même translation horizontale pour
            // que les passages de roue du mesh coïncident avec les roues.
            Vector3 sourceMean = Vehicle != null
                ? ToVector3(Vehicle.NodeSourceMean)
                : Vector3.zero;
            if (Mathf.Abs(sourceMean.x) > 1e-5f || Mathf.Abs(sourceMean.z) > 1e-5f)
            {
                for (int v = 0; v < vertices.Count; v++)
                {
                    Vector3 vertex = vertices[v];
                    vertex.x -= sourceMean.x;
                    vertex.z -= sourceMean.z;
                    vertices[v] = vertex;
                }
            }

            // Aligner le mesh sur le centre vertical des nodes : la géométrie
            // physique est centrée sur le châssis, alors que l'OBJ a son origine
            // au sol. Sans ce recalage, la caisse flottait au-dessus des roues.
            float minY = float.MaxValue;
            float maxY = float.MinValue;
            for (int v = 0; v < vertices.Count; v++)
            {
                minY = Mathf.Min(minY, vertices[v].y);
                maxY = Mathf.Max(maxY, vertices[v].y);
            }

            Vector3 nodeMin = _nodeRest[0];
            Vector3 nodeMax = _nodeRest[0];
            for (int n = 1; n < _nodeRest.Length; n++)
            {
                nodeMin = Vector3.Min(nodeMin, _nodeRest[n]);
                nodeMax = Vector3.Max(nodeMax, _nodeRest[n]);
            }

            Vector3 nodeCenterLocal = worldToRoot.MultiplyPoint3x4((nodeMin + nodeMax) * 0.5f);
            float verticalOffset = nodeCenterLocal.y - (minY + maxY) * 0.5f;
            if (Mathf.Abs(verticalOffset) > 1e-4f)
            {
                for (int v = 0; v < vertices.Count; v++)
                {
                    Vector3 vertex = vertices[v];
                    vertex.y += verticalOffset;
                    vertices[v] = vertex;
                }
            }

            var mesh = new Mesh
            {
                name = "MistralSkinned",
                indexFormat = vertices.Count > 65000
                    ? IndexFormat.UInt32
                    : IndexFormat.UInt16,
            };
            mesh.MarkDynamic();
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = materials.Count;

            for (int i = 0; i < materials.Count; i++)
                mesh.SetTriangles(triangles[i], i, false);

            mesh.RecalculateBounds();

            var skinnedObject = new GameObject("SkinnedBody");
            skinnedObject.transform.SetParent(transform, false);

            var skinnedFilter = skinnedObject.AddComponent<MeshFilter>();
            skinnedFilter.sharedMesh = mesh;

            var skinnedRenderer = skinnedObject.AddComponent<MeshRenderer>();
            skinnedRenderer.sharedMaterials = materials.ToArray();

            var localVertices = vertices.ToArray();
            var restWorld = new Vector3[localVertices.Length];
            for (int v = 0; v < localVertices.Length; v++)
                restWorld[v] = transform.TransformPoint(localVertices[v]);

            int influences = Mathf.Clamp(MaxInfluences, 1, 8);
            var indices = new int[localVertices.Length][];
            var weights = new float[localVertices.Length][];

            for (int v = 0; v < localVertices.Length; v++)
                FindNearestNodes(restWorld[v], influences, out indices[v], out weights[v]);

            var subMeshTriangles = new int[materials.Count][];
            for (int i = 0; i < materials.Count; i++)
                subMeshTriangles[i] = triangles[i].ToArray();

            var restBody = new Vector3[restWorld.Length];
            for (int v = 0; v < restWorld.Length; v++)
                restBody[v] = restInverse * (restWorld[v] - _restCenter);

            var binding = new MeshBinding
            {
                Mesh = mesh,
                RestBody = restBody,
                Indices = indices,
                Weights = weights,
                Vertices = new Vector3[localVertices.Length],
                SubMeshTriangles = subMeshTriangles,
                VertexPart = new int[localVertices.Length],
            };
            _bindings.Add(binding);

            _partition.Recompute(world);
            _processedBrokenBeams = world.BrokenBeamCount;
            for (int i = 0; i < _bindings.Count; i++)
                UpdateDetachedTopology(_bindings[i], rebuildTriangles: false);

            _vertexCount = localVertices.Length;

            // Les sous-objets d'origine ne servent plus : le mesh combiné les
            // remplace. On garde le GameObject "MistralModel" parent.
            for (int f = 0; f < filters.Length; f++)
            {
                if (filters[f] != null)
                    Destroy(filters[f].gameObject);
            }
        }

        private static int FindOrAddMaterial(
            List<Material> materials,
            List<List<int>> triangles,
            Material material)
        {
            for (int i = 0; i < materials.Count; i++)
            {
                if (ReferenceEquals(materials[i], material))
                    return i;
            }

            materials.Add(material);
            triangles.Add(new List<int>());
            return materials.Count - 1;
        }

        private void UpdateDetachedTopology(MeshBinding binding, bool rebuildTriangles)
        {
            int vertexCount = binding.Indices.Length;
            if (binding.VertexPart.Length != vertexCount)
                binding.VertexPart = new int[vertexCount];

            var detachedComponents = new HashSet<int>();
            int detachedVertices = 0;

            for (int v = 0; v < vertexCount; v++)
            {
                int[] indices = binding.Indices[v];
                int primary = indices.Length > 0 ? indices[0] : -1;
                int component = _partition.GetComponent(primary);
                binding.VertexPart[v] = component;

                if (component >= 0 && component != _partition.MainComponent)
                {
                    detachedComponents.Add(component);
                    detachedVertices++;
                }

                if (!rebuildTriangles || component < 0)
                    continue;

                // Les influences hors composante sont retirées : la pièce
                // détachée ne doit plus être tirée par le châssis.
                float[] weights = binding.Weights[v];
                float total = 0f;
                for (int k = 0; k < indices.Length; k++)
                {
                    if (_partition.GetComponent(indices[k]) != component)
                    {
                        weights[k] = 0f;
                    }
                    else
                    {
                        total += weights[k];
                    }
                }

                if (total > 1e-6f)
                {
                    for (int k = 0; k < weights.Length; k++)
                        weights[k] /= total;
                }
                else
                {
                    for (int k = 0; k < weights.Length; k++)
                        weights[k] = 0f;
                    if (weights.Length > 0)
                        weights[0] = 1f;
                }
            }

            DetachedPieceCount = detachedComponents.Count;
            DetachedVertexCount = detachedVertices;

            if (!rebuildTriangles)
                return;

            // Les triangles qui reliaient deux composantes sont masqués :
            // les morceaux se séparent visuellement sans élastique.
            int subMeshCount = Mathf.Min(binding.Mesh.subMeshCount, binding.SubMeshTriangles.Length);
            for (int s = 0; s < subMeshCount; s++)
            {
                int[] source = binding.SubMeshTriangles[s];
                var visible = new List<int>(source.Length);
                for (int t = 0; t + 2 < source.Length; t += 3)
                {
                    int a = source[t];
                    int b = source[t + 1];
                    int c = source[t + 2];
                    int part = binding.VertexPart[a];
                    if (part >= 0 &&
                        binding.VertexPart[b] == part &&
                        binding.VertexPart[c] == part)
                    {
                        visible.Add(a);
                        visible.Add(b);
                        visible.Add(c);
                    }
                }

                binding.Mesh.SetTriangles(visible, s, false);
            }

            binding.Mesh.RecalculateBounds();
        }

        public void Apply()
        {
            if (!IsInitialized || World == null)
                return;

            Vector3 center = _restCenter;
            Quaternion rotation = _restRotation;
            if (Vehicle != null)
            {
                center = ToVector3(Vehicle.Center);
                Vector3 forward = ToVector3(Vehicle.Forward);
                Vector3 up = ToVector3(Vehicle.Up);
                if (forward.sqrMagnitude > 1e-6f && up.sqrMagnitude > 1e-6f)
                    rotation = Quaternion.LookRotation(forward.normalized, up.normalized);
            }

            ApplyInternal(null, center, rotation);
        }

        /// <summary>Applique le skinning avec des positions de nodes et une pose interpolées (rendu fluide).</summary>
        public void ApplyInterpolated(Vector3[] nodePositions, Vector3 center, Quaternion rotation)
        {
            if (!IsInitialized || World == null)
                return;
            ApplyInternal(nodePositions, center, rotation);
        }

        private void ApplyInternal(Vector3[] nodePositions, Vector3 center, Quaternion rotation)
        {
            if (World.BrokenBeamCount != _processedBrokenBeams)
            {
                _processedBrokenBeams = World.BrokenBeamCount;
                _partition.Recompute(World);
                for (int b = 0; b < _bindings.Count; b++)
                    UpdateDetachedTopology(_bindings[b], rebuildTriangles: true);
            }

            Quaternion inverseRotation = Quaternion.Inverse(rotation);

            // Déplacements des nodes dans le repère de la caisse : nuls pour
            // un mouvement rigide, uniquement la déformation soft-body reste.
            for (int n = 0; n < _nodeRest.Length; n++)
            {
                Vector3 nodeWorld = nodePositions != null && n < nodePositions.Length
                    ? nodePositions[n]
                    : ToVector3(World.Nodes[n].Position);
                Vector3 bodyPosition = inverseRotation * (nodeWorld - center);
                _nodeDisplacements[n] = bodyPosition - _nodeBodyRest[n];
            }

            Vector3 meshOrigin = transform.position;

            for (int b = 0; b < _bindings.Count; b++)
            {
                MeshBinding binding = _bindings[b];

                Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);

                for (int v = 0; v < binding.RestBody.Length; v++)
                {
                    Vector3 displacement = Vector3.zero;
                    int[] indices = binding.Indices[v];
                    float[] weights = binding.Weights[v];

                    for (int k = 0; k < indices.Length; k++)
                        displacement += _nodeDisplacements[indices[k]] * weights[k];

                    Vector3 body = binding.RestBody[v] + displacement;
                    Vector3 world = center + rotation * body;
                    Vector3 local = world - meshOrigin;
                    binding.Vertices[v] = local;

                    min = Vector3.Min(min, local);
                    max = Vector3.Max(max, local);
                }

                binding.Mesh.SetVertices(binding.Vertices);

                Vector3 size = max - min;
                binding.Mesh.bounds = new Bounds(
                    (min + max) * 0.5f,
                    new Vector3(
                        Mathf.Max(0.1f, size.x),
                        Mathf.Max(0.1f, size.y),
                        Mathf.Max(0.1f, size.z)));

                if (_frame % Mathf.Max(1, NormalUpdateEvery) == 0)
                    binding.Mesh.RecalculateNormals();
            }

            _frame++;
        }

        private void FindNearestNodes(
            Vector3 position,
            int count,
            out int[] indices,
            out float[] weights)
        {
            indices = new int[count];
            weights = new float[count];
            var distances = new float[count];

            for (int i = 0; i < count; i++)
            {
                indices[i] = -1;
                distances[i] = float.MaxValue;
            }

            for (int n = 0; n < _nodeRest.Length; n++)
            {
                float distance = (position - _nodeRest[n]).sqrMagnitude;

                if (distance >= distances[count - 1])
                    continue;

                int slot = count - 1;
                while (slot > 0 && distance < distances[slot - 1])
                {
                    distances[slot] = distances[slot - 1];
                    indices[slot] = indices[slot - 1];
                    slot--;
                }

                distances[slot] = distance;
                indices[slot] = n;
            }

            float total = 0f;
            for (int i = 0; i < count; i++)
            {
                if (indices[i] < 0)
                {
                    weights[i] = 0f;
                    continue;
                }

                float weight = 1f / (Mathf.Sqrt(distances[i]) + 0.05f);
                weights[i] = weight;
                total += weight;
            }

            if (total > 1e-6f)
            {
                for (int i = 0; i < count; i++)
                    weights[i] /= total;
            }
        }

        private static Vector3 ToVector3(Float3 value) =>
            new Vector3(value.X, value.Y, value.Z);

        private sealed class MeshBinding
        {
            public Mesh Mesh;
            public Vector3[] RestBody;
            public int[][] Indices;
            public float[][] Weights;
            public Vector3[] Vertices;
            public int[][] SubMeshTriangles;
            public int[] VertexPart;
        }
    }
}
