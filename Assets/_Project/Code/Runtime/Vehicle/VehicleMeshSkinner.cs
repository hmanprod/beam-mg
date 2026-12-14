using System;
using System.Collections.Generic;
using BeamMG.Simulation;
using BeamMG.Simulation.SoftBody;
using UnityEngine;

namespace BeamMG.Runtime.Vehicle
{
    /// <summary>
    /// Skinne le mesh de caisse sur les nodes soft-body.
    /// Chaque vertex est lié aux N nodes les plus proches à l'initialisation ;
    /// à chaque frame, on applique le déplacement pondéré des nodes.
    /// </summary>
    public sealed class VehicleMeshSkinner : MonoBehaviour
    {
        [System.NonSerialized] public SoftBodyWorld World;
        public int MaxInfluences = 4;
        public int NormalUpdateEvery = 8;
        public bool IsInitialized { get; private set; }

        [SerializeField] private int _vertexCount;

        private Vector3[] _nodeRest;
        private readonly List<MeshBinding> _bindings = new List<MeshBinding>();
        private int _frame;

        public void Initialize(SoftBodyWorld world)
        {
            World = world;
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
                IsInitialized = false;
            }
        }

        private void InitializeInternal(SoftBodyWorld world)
        {
            _nodeRest = new Vector3[world.NodeCount];
            for (int i = 0; i < world.NodeCount; i++)
                _nodeRest[i] = ToVector3(world.Nodes[i].Position);

            int influences = Mathf.Clamp(MaxInfluences, 1, 8);
            MeshFilter[] filters = GetComponentsInChildren<MeshFilter>(true);

            for (int f = 0; f < filters.Length; f++)
            {
                MeshFilter filter = filters[f];
                Mesh source = filter.sharedMesh;
                if (source == null || source.vertexCount == 0)
                    continue;

                Mesh mesh = Instantiate(source);
                mesh.name = source.name + "_skinned";
                mesh.MarkDynamic();
                filter.sharedMesh = mesh;

                Vector3[] local = source.vertices;
                var restWorld = new Vector3[local.Length];
                Matrix4x4 localToWorld = filter.transform.localToWorldMatrix;

                for (int v = 0; v < local.Length; v++)
                    restWorld[v] = localToWorld.MultiplyPoint3x4(local[v]);

                var indices = new int[local.Length][];
                var weights = new float[local.Length][];

                for (int v = 0; v < local.Length; v++)
                {
                    FindNearestNodes(restWorld[v], influences, out indices[v], out weights[v]);
                }

                _bindings.Add(new MeshBinding
                {
                    Mesh = mesh,
                    WorldToLocal = filter.transform.worldToLocalMatrix,
                    RestWorld = restWorld,
                    Indices = indices,
                    Weights = weights,
                    Vertices = new Vector3[local.Length],
                });

                _vertexCount += local.Length;
            }

            IsInitialized = _bindings.Count > 0;
        }

        public void Apply()
        {
            if (!IsInitialized || World == null)
                return;

            for (int b = 0; b < _bindings.Count; b++)
            {
                MeshBinding binding = _bindings[b];

                for (int v = 0; v < binding.RestWorld.Length; v++)
                {
                    Vector3 displacement = Vector3.zero;
                    int[] indices = binding.Indices[v];
                    float[] weights = binding.Weights[v];

                    for (int k = 0; k < indices.Length; k++)
                    {
                        int node = indices[k];
                        Vector3 nodeDisplacement =
                            ToVector3(World.Nodes[node].Position) - _nodeRest[node];
                        displacement += nodeDisplacement * weights[k];
                    }

                    Vector3 world = binding.RestWorld[v] + displacement;
                    binding.Vertices[v] = binding.WorldToLocal.MultiplyPoint3x4(world);
                }

                binding.Mesh.vertices = binding.Vertices;
                binding.Mesh.RecalculateBounds();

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
            public Matrix4x4 WorldToLocal;
            public Vector3[] RestWorld;
            public int[][] Indices;
            public float[][] Weights;
            public Vector3[] Vertices;
        }
    }
}
