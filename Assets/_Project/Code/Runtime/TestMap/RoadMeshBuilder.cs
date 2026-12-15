using UnityEngine;

namespace BeamMG.Runtime.TestMap
{
    /// <summary>Génère un ruban de route à partir d'une polyligne.</summary>
    public static class RoadMeshBuilder
    {
        public static GameObject CreateRoad(
            string name,
            Vector3[] points,
            float width,
            Material material,
            bool closed,
            Transform parent = null)
        {
            var go = new GameObject(name);
            if (parent != null)
                go.transform.SetParent(parent, false);

            int count = points.Length;
            int segments = closed ? count : count - 1;

            var vertices = new Vector3[count * 2];
            var uvs = new Vector2[count * 2];
            var triangles = new int[segments * 6];

            float distance = 0f;

            for (int i = 0; i < count; i++)
            {
                // Polyligne fermée : voisins avec rebouclage. Polyligne ouverte :
                // voisins bornés aux extrémités (sans rebouclage, une droite à
                // 2 points aurait une tangente nulle et donc une largeur nulle).
                Vector3 previous = closed ? points[(i - 1 + count) % count] : points[Mathf.Max(0, i - 1)];
                Vector3 next = closed ? points[(i + 1) % count] : points[Mathf.Min(count - 1, i + 1)];

                Vector3 tangent = next - previous;
                tangent.y = 0f;
                if (tangent.sqrMagnitude < 1e-8f)
                    tangent = Vector3.forward;
                tangent.Normalize();

                Vector3 right = Vector3.Cross(Vector3.up, tangent).normalized;

                vertices[i * 2] = points[i] - right * (width * 0.5f);
                vertices[i * 2 + 1] = points[i] + right * (width * 0.5f);

                if (i > 0)
                    distance += Vector3.Distance(points[i], points[i - 1]);

                uvs[i * 2] = new Vector2(0f, distance / 12f);
                uvs[i * 2 + 1] = new Vector2(1f, distance / 12f);
            }

            for (int s = 0; s < segments; s++)
            {
                int a = s * 2;
                int b = ((s + 1) % count) * 2;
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

            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;

            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;

            return go;
        }
    }
}
