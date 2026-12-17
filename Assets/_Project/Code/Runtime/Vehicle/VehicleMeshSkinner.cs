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
    /// Skinne le mesh de caisse sur les nodes soft-body, pièce par pièce :
    /// chaque sous-objet du modèle importé (porte, capot, pare-chocs,
    /// vitres, optiques, échappement...) devient un binding skinné sur ses
    /// nodes les plus proches, dans le repère rigide de la caisse. Les
    /// détachements sont calculés par pièce (composantes du graphe de beams),
    /// les triangles inter-composantes sont masqués pièce par pièce.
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

            // Premier passage : positions au repos de chaque pièce dans l'espace
            // racine, et bornes Y globales pour le recalage vertical commun.
            var partVertices = new List<Vector3[]>();
            var partFilters = new List<MeshFilter>();
            float minY = float.MaxValue;
            float maxY = float.MinValue;
            int totalVertices = 0;

            for (int f = 0; f < filters.Length; f++)
            {
                MeshFilter filter = filters[f];
                if (filter == null || filter.sharedMesh == null ||
                    filter.sharedMesh.vertexCount == 0)
                    continue;

                Matrix4x4 toRoot = worldToRoot * filter.transform.localToWorldMatrix;
                Vector3[] sourceVertices = filter.sharedMesh.vertices;
                var local = new Vector3[sourceVertices.Length];
                for (int v = 0; v < sourceVertices.Length; v++)
                {
                    local[v] = toRoot.MultiplyPoint3x4(sourceVertices[v]);
                    if (local[v].y < minY) minY = local[v].y;
                    if (local[v].y > maxY) maxY = local[v].y;
                }

                partVertices.Add(local);
                partFilters.Add(filter);
                totalVertices += local.Length;
            }

            if (partFilters.Count == 0)
                return;

            // Les nodes physiques ont été recentrés en soustrayant la moyenne
            // des nodes source (JSON). Le mesh, lui, est dans le repère source
            // (DAE/JBeam) : on applique la même translation horizontale pour
            // que les passages de roue du mesh coïncident avec les roues.
            Vector3 sourceMean = Vehicle != null
                ? ToVector3(Vehicle.NodeSourceMean)
                : Vector3.zero;

            // Aligner le mesh sur le centre vertical des nodes : la géométrie
            // physique est centrée sur le châssis, alors que l'OBJ a son origine
            // au sol. Sans ce recalage, la caisse flottait au-dessus des roues.
            Vector3 nodeMin = _nodeRest[0];
            Vector3 nodeMax = _nodeRest[0];
            for (int n = 1; n < _nodeRest.Length; n++)
            {
                nodeMin = Vector3.Min(nodeMin, _nodeRest[n]);
                nodeMax = Vector3.Max(nodeMax, _nodeRest[n]);
            }

            Vector3 nodeCenterLocal = worldToRoot.MultiplyPoint3x4((nodeMin + nodeMax) * 0.5f);
            float verticalOffset = nodeCenterLocal.y - (minY + maxY) * 0.5f;

            int influences = Mathf.Clamp(MaxInfluences, 1, 8);

            for (int p = 0; p < partFilters.Count; p++)
            {
                MeshFilter filter = partFilters[p];
                Mesh source = filter.sharedMesh;
                Vector3[] localVertices = partVertices[p];

                for (int v = 0; v < localVertices.Length; v++)
                {
                    localVertices[v].x -= sourceMean.x;
                    localVertices[v].z -= sourceMean.z;
                    localVertices[v].y += verticalOffset;
                }

                var mesh = new Mesh
                {
                    name = filter.gameObject.name,
                    indexFormat = localVertices.Length > 65000
                        ? IndexFormat.UInt32
                        : IndexFormat.UInt16,
                };
                mesh.MarkDynamic();
                mesh.SetVertices(localVertices);
                if (source.normals != null && source.normals.Length == localVertices.Length)
                    mesh.SetNormals(source.normals);
                if (source.uv != null && source.uv.Length == localVertices.Length)
                    mesh.SetUVs(0, source.uv);
                mesh.subMeshCount = source.subMeshCount;

                var subMeshTriangles = new int[source.subMeshCount][];
                for (int sub = 0; sub < source.subMeshCount; sub++)
                {
                    subMeshTriangles[sub] = source.GetTriangles(sub);
                    mesh.SetTriangles(subMeshTriangles[sub], sub, false);
                }

                mesh.RecalculateBounds();

                // On garde le GameObject et ses matériaux d'origine : seul le
                // mesh partagé est remplacé par sa copie skinnable.
                filter.sharedMesh = mesh;

                var restWorld = new Vector3[localVertices.Length];
                for (int v = 0; v < localVertices.Length; v++)
                    restWorld[v] = transform.TransformPoint(localVertices[v]);

                var indices = new int[localVertices.Length][];
                var weights = new float[localVertices.Length][];
                for (int v = 0; v < localVertices.Length; v++)
                    FindNearestNodes(restWorld[v], influences, out indices[v], out weights[v]);

                var restBody = new Vector3[restWorld.Length];
                for (int v = 0; v < restWorld.Length; v++)
                    restBody[v] = restInverse * (restWorld[v] - _restCenter);

                string partName = filter.gameObject.name;
                _bindings.Add(new MeshBinding
                {
                    Mesh = mesh,
                    Renderer = filter.GetComponent<Renderer>(),
                    PartName = partName,
                    Category = VehiclePartCatalog.CategoryFor(partName),
                    RestBody = restBody,
                    Indices = indices,
                    Weights = weights,
                    Vertices = new Vector3[localVertices.Length],
                    SubMeshTriangles = subMeshTriangles,
                    VertexPart = new int[localVertices.Length],
                });
            }

            _partition.Recompute(world);
            _processedBrokenBeams = world.BrokenBeamCount;
            for (int i = 0; i < _bindings.Count; i++)
                UpdateDetachedTopology(_bindings[i], rebuildTriangles: false);
            RefreshDetachedTotals();
            RefreshPartVisibility();

            _vertexCount = totalVertices;
        }

        /// <summary>Nombre de pièces skinnées (une par sous-objet du modèle).</summary>
        public int PartCount => _bindings.Count;

        /// <summary>Noms des pièces skinnées (noms des sous-objets du modèle).</summary>
        public string[] GetPartNames()
        {
            var names = new string[_bindings.Count];
            for (int i = 0; i < _bindings.Count; i++)
                names[i] = _bindings[i].PartName;
            return names;
        }

        /// <summary>Renderer skinné d'une pièce (par nom de sous-objet).</summary>
        public bool TryGetPartRenderer(string partName, out Renderer renderer)
        {
            for (int i = 0; i < _bindings.Count; i++)
            {
                if (string.Equals(_bindings[i].PartName, partName, StringComparison.OrdinalIgnoreCase))
                {
                    renderer = _bindings[i].Renderer;
                    return renderer != null;
                }
            }
            renderer = null;
            return false;
        }

        /// <summary>Boîte englobante monde actuelle d'une pièce skinnée (éclats de verre).</summary>
        public bool TryGetPartWorldBounds(string partName, out Bounds worldBounds)
        {
            worldBounds = default;
            for (int i = 0; i < _bindings.Count; i++)
            {
                MeshBinding binding = _bindings[i];
                if (!string.Equals(binding.PartName, partName, StringComparison.OrdinalIgnoreCase) ||
                    binding.Mesh == null || binding.Renderer == null)
                    continue;
                Bounds local = binding.Mesh.bounds;
                Matrix4x4 matrix = binding.Renderer.transform.localToWorldMatrix;
                Vector3 min = Vector3.positiveInfinity;
                Vector3 max = Vector3.negativeInfinity;
                for (int c = 0; c < 8; c++)
                {
                    Vector3 corner = local.center + new Vector3(
                        (c & 1) == 0 ? -local.extents.x : local.extents.x,
                        (c & 2) == 0 ? -local.extents.y : local.extents.y,
                        (c & 4) == 0 ? -local.extents.z : local.extents.z);
                    Vector3 world = matrix.MultiplyPoint3x4(corner);
                    min = Vector3.Min(min, world);
                    max = Vector3.Max(max, world);
                }
                worldBounds = new Bounds((min + max) * 0.5f, max - min);
                return true;
            }
            return false;
        }

        /// <summary>Catégorie d'une pièce par son nom (Door, Hood, Bumper, ...).</summary>
        public bool HasPart(string partName)
        {
            for (int i = 0; i < _bindings.Count; i++)
            {
                if (string.Equals(_bindings[i].PartName, partName, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        /// <summary>Noms des pièces actuellement détachées du châssis principal.</summary>
        public string[] GetDetachedPartNames()
        {
            var names = new List<string>();
            for (int i = 0; i < _bindings.Count; i++)
            {
                if (_bindings[i].DetachedVertexCount > 0)
                    names.Add(_bindings[i].PartName);
            }
            return names.ToArray();
        }

        /// <summary>
        /// Masque les sous-objets dont la pièce sémantique est brisée (vitres,
        /// optiques sans nodes propres). Les pièces détachées restent visibles :
        /// elles suivent leurs propres nodes et tombent avec le débris.
        /// </summary>
        private void RefreshPartVisibility()
        {
            if (World == null || World.PartCount == 0)
                return;

            for (int b = 0; b < _bindings.Count; b++)
            {
                MeshBinding binding = _bindings[b];
                if (binding.Renderer == null)
                    continue;

                bool broken = false;
                for (int p = 0; p < World.PartCount; p++)
                {
                    SoftBodyPart part = World.GetPart(p);
                    if (part != null && part.IsShattered &&
                        string.Equals(part.Id, binding.PartName, StringComparison.OrdinalIgnoreCase))
                    {
                        broken = true;
                        break;
                    }
                }

                binding.Renderer.enabled = !broken;
            }
        }

        private void RefreshDetachedTotals()
        {
            var components = new HashSet<int>();
            int vertices = 0;
            for (int i = 0; i < _bindings.Count; i++)
            {
                MeshBinding binding = _bindings[i];
                vertices += binding.DetachedVertexCount;
                if (binding.DetachedComponents != null)
                {
                    foreach (int component in binding.DetachedComponents)
                        components.Add(component);
                }
            }

            DetachedPieceCount = components.Count;
            DetachedVertexCount = vertices;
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

            binding.DetachedComponents = detachedComponents;
            binding.DetachedVertexCount = detachedVertices;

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
                RefreshDetachedTotals();
                RefreshPartVisibility();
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
            public Renderer Renderer;
            public string PartName;
            public string Category;
            public HashSet<int> DetachedComponents;
            public int DetachedVertexCount;
            public Vector3[] RestBody;
            public int[][] Indices;
            public float[][] Weights;
            public Vector3[] Vertices;
            public int[][] SubMeshTriangles;
            public int[] VertexPart;
        }
    }
}
