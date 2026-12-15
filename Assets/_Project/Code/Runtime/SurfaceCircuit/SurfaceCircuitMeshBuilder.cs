using UnityEngine;

namespace BeamMG.Runtime.SurfaceCircuit
{
    /// <summary>
    /// Génère un ruban de route (mesh visuel uniquement, aucun collider) à partir
    /// d'une polyligne XZ ouverte dont les points sont déjà positionnés en Y.
    /// Contrairement à RoadMeshBuilder (prévu pour les polylignes fermées de
    /// TestMap), les tangentes des extrémités sont calculées par différence
    /// avant/arrière : les bords restent alignés aux jonctions entre secteurs de
    /// surface et entre les deux demi-rubans du split-µ. Le support physique des
    /// roues vient du solveur (plan y = 0) : ce mesh est purement visuel.
    /// </summary>
    public static class SurfaceCircuitMeshBuilder
    {
        public static GameObject CreateRibbon(
            string name,
            Vector3[] points,
            float width,
            Material material,
            Transform parent = null)
        {
            if (points == null || points.Length < 2)
                return null;

            int count = points.Length;
            float halfWidth = Mathf.Max(0.01f, width) * 0.5f;
            var vertices = new Vector3[count * 2];
            var uvs = new Vector2[count * 2];
            var triangles = new int[(count - 1) * 6];
            float distance = 0f;

            for (int i = 0; i < count; i++)
            {
                // Tangente locale : points voisins dans la polyligne (bornée aux
                // extrémités) ; identique à une polyligne fermée sauf aux bouts.
                Vector3 previous = points[Mathf.Max(0, i - 1)];
                Vector3 next = points[Mathf.Min(count - 1, i + 1)];
                Vector3 tangent = next - previous;
                tangent.y = 0f;
                if (tangent.sqrMagnitude < 1e-8f)
                    tangent = Vector3.forward;
                tangent.Normalize();

                // Droite du parcours : Cross(up, avant) = (avant.z, 0, -avant.x).
                Vector3 right = Vector3.Cross(Vector3.up, tangent).normalized;

                vertices[i * 2] = points[i] - right * halfWidth;
                vertices[i * 2 + 1] = points[i] + right * halfWidth;

                if (i > 0)
                    distance += Vector3.Distance(points[i], points[i - 1]);

                uvs[i * 2] = new Vector2(0f, distance / 12f);
                uvs[i * 2 + 1] = new Vector2(1f, distance / 12f);
            }

            for (int s = 0; s < count - 1; s++)
            {
                int a = s * 2;
                int b = (s + 1) * 2;
                int t = s * 6;

                triangles[t] = a;
                triangles[t + 1] = b;
                triangles[t + 2] = a + 1;

                triangles[t + 3] = a + 1;
                triangles[t + 4] = b;
                triangles[t + 5] = b + 1;
            }

            var mesh = new Mesh { name = name + "_Mesh" };
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            var go = new GameObject(name);
            if (parent != null)
                go.transform.SetParent(parent, false);

            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }
    }
}
