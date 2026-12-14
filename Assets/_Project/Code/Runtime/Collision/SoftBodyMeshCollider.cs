using BeamMG.Simulation;
using BeamMG.Simulation.SoftBody;
using UnityEngine;

namespace BeamMG.Runtime.Collision
{
    /// <summary>
    /// Enregistre un MeshFilter comme maillage de collision triangulaire
    /// statique dans le monde soft-body (décor, rampe, terrain importé).
    /// </summary>
    public sealed class SoftBodyMeshCollider : MonoBehaviour
    {
        public MeshFilter Filter;
        public float Friction = 0.6f;
        public float Restitution;

        public void Register(SoftBodyWorld world)
        {
            MeshFilter source = Filter != null ? Filter : GetComponent<MeshFilter>();
            if (source == null || source.sharedMesh == null)
                return;

            Mesh mesh = source.sharedMesh;
            Vector3[] localVertices = mesh.vertices;
            int[] triangles = mesh.triangles;
            if (localVertices.Length < 3 || triangles.Length < 3)
                return;

            Matrix4x4 localToWorld = source.transform.localToWorldMatrix;
            var vertices = new Float3[localVertices.Length];
            for (int i = 0; i < localVertices.Length; i++)
            {
                Vector3 worldVertex = localToWorld.MultiplyPoint3x4(localVertices[i]);
                vertices[i] = new Float3(worldVertex.x, worldVertex.y, worldVertex.z);
            }

            world.AddStaticTriangleMesh(vertices, triangles, Friction, Restitution);
        }
    }
}
