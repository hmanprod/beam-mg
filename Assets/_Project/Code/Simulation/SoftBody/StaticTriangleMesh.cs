using System;

namespace BeamMG.Simulation.SoftBody
{
    /// <summary>
    /// Maillage statique triangulaire (décor, terrain, rampe importée).
    /// Grille uniforme XZ pour limiter les tests nœud-triangle, à la manière
    /// des collisions point/maillage de Rigs of Rods (réimplémentation C#).
    /// </summary>
    public sealed class StaticTriangleMesh
    {
        public Float3[] Vertices;
        public int[] Triangles;
        public Float3 Min;
        public Float3 Max;
        public float Friction;
        public float Restitution;

        public float CellSize;
        public Float3 GridOrigin;
        public int CellsX;
        public int CellsZ;
        public int[] CellOffsets;
        public int[] CellTriangles;

        public int TriangleCount => Triangles != null ? Triangles.Length / 3 : 0;

        public static StaticTriangleMesh Build(
            Float3[] vertices,
            int[] triangles,
            float friction,
            float restitution,
            float padding = 0.25f)
        {
            if (vertices == null || vertices.Length < 3 || triangles == null || triangles.Length < 3)
                return null;

            var valid = new System.Collections.Generic.List<int>(triangles.Length);
            for (int i = 0; i + 2 < triangles.Length; i += 3)
            {
                int a = triangles[i];
                int b = triangles[i + 1];
                int c = triangles[i + 2];
                if (a < 0 || b < 0 || c < 0 ||
                    a >= vertices.Length || b >= vertices.Length || c >= vertices.Length)
                    continue;

                valid.Add(a);
                valid.Add(b);
                valid.Add(c);
            }

            if (valid.Count < 3)
                return null;

            Float3 min = vertices[0];
            Float3 max = vertices[0];
            for (int i = 1; i < vertices.Length; i++)
            {
                Float3 v = vertices[i];
                min = new Float3(MathF.Min(min.X, v.X), MathF.Min(min.Y, v.Y), MathF.Min(min.Z, v.Z));
                max = new Float3(MathF.Max(max.X, v.X), MathF.Max(max.Y, v.Y), MathF.Max(max.Z, v.Z));
            }

            float extentX = MathF.Max(0.001f, max.X - min.X);
            float extentZ = MathF.Max(0.001f, max.Z - min.Z);
            float cellSize = MathF.Max(1f, MathF.Max(extentX, extentZ) / 256f);
            int cellsX = (int)MathF.Max(1f, MathF.Ceiling(extentX / cellSize));
            int cellsZ = (int)MathF.Max(1f, MathF.Ceiling(extentZ / cellSize));
            int cellCount = cellsX * cellsZ;
            int triangleCount = valid.Count / 3;

            var mesh = new StaticTriangleMesh
            {
                Vertices = vertices,
                Triangles = valid.ToArray(),
                Min = min,
                Max = max,
                Friction = friction,
                Restitution = restitution,
                CellSize = cellSize,
                GridOrigin = new Float3(min.X, min.Y, min.Z),
                CellsX = cellsX,
                CellsZ = cellsZ,
            };

            var counts = new int[cellCount];

            for (int t = 0; t < triangleCount; t++)
            {
                int a = mesh.Triangles[t * 3];
                int b = mesh.Triangles[t * 3 + 1];
                int c = mesh.Triangles[t * 3 + 2];
                Float3 va = vertices[a], vb = vertices[b], vc = vertices[c];
                float triMinX = MathF.Min(va.X, MathF.Min(vb.X, vc.X)) - padding;
                float triMaxX = MathF.Max(va.X, MathF.Max(vb.X, vc.X)) + padding;
                float triMinZ = MathF.Min(va.Z, MathF.Min(vb.Z, vc.Z)) - padding;
                float triMaxZ = MathF.Max(va.Z, MathF.Max(vb.Z, vc.Z)) + padding;

                mesh.GetCellRange(triMinX, triMaxX, triMinZ, triMaxZ,
                    out int x0, out int x1, out int z0, out int z1);

                for (int z = z0; z <= z1; z++)
                {
                    for (int x = x0; x <= x1; x++)
                        counts[z * cellsX + x]++;
                }
            }

            mesh.CellOffsets = new int[cellCount + 1];
            for (int i = 0; i < cellCount; i++)
                mesh.CellOffsets[i + 1] = mesh.CellOffsets[i] + counts[i];

            mesh.CellTriangles = new int[mesh.CellOffsets[cellCount]];
            var cursor = new int[cellCount];
            Array.Copy(mesh.CellOffsets, cursor, cellCount);

            for (int t = 0; t < triangleCount; t++)
            {
                int a = mesh.Triangles[t * 3];
                int b = mesh.Triangles[t * 3 + 1];
                int c = mesh.Triangles[t * 3 + 2];
                Float3 va = vertices[a], vb = vertices[b], vc = vertices[c];
                float triMinX = MathF.Min(va.X, MathF.Min(vb.X, vc.X)) - padding;
                float triMaxX = MathF.Max(va.X, MathF.Max(vb.X, vc.X)) + padding;
                float triMinZ = MathF.Min(va.Z, MathF.Min(vb.Z, vc.Z)) - padding;
                float triMaxZ = MathF.Max(va.Z, MathF.Max(vb.Z, vc.Z)) + padding;

                mesh.GetCellRange(triMinX, triMaxX, triMinZ, triMaxZ,
                    out int x0, out int x1, out int z0, out int z1);

                for (int z = z0; z <= z1; z++)
                {
                    for (int x = x0; x <= x1; x++)
                    {
                        int cell = z * cellsX + x;
                        mesh.CellTriangles[cursor[cell]++] = t;
                    }
                }
            }

            return mesh;
        }

        public int CellIndexAt(Float3 position)
        {
            float fx = (position.X - GridOrigin.X) / CellSize;
            float fz = (position.Z - GridOrigin.Z) / CellSize;
            int x = Math.Clamp((int)MathF.Floor(fx), 0, CellsX - 1);
            int z = Math.Clamp((int)MathF.Floor(fz), 0, CellsZ - 1);
            return z * CellsX + x;
        }

        private void GetCellRange(
            float minX, float maxX, float minZ, float maxZ,
            out int x0, out int x1, out int z0, out int z1)
        {
            x0 = Math.Clamp((int)MathF.Floor((minX - GridOrigin.X) / CellSize), 0, CellsX - 1);
            x1 = Math.Clamp((int)MathF.Floor((maxX - GridOrigin.X) / CellSize), 0, CellsX - 1);
            z0 = Math.Clamp((int)MathF.Floor((minZ - GridOrigin.Z) / CellSize), 0, CellsZ - 1);
            z1 = Math.Clamp((int)MathF.Floor((maxZ - GridOrigin.Z) / CellSize), 0, CellsZ - 1);
        }

        /// <summary>Point du triangle le plus proche de p (algorithme des régions).</summary>
        public static Float3 ClosestPointOnTriangle(Float3 p, Float3 a, Float3 b, Float3 c)
        {
            Float3 ab = b - a;
            Float3 ac = c - a;
            Float3 ap = p - a;
            float d1 = Float3.Dot(ab, ap);
            float d2 = Float3.Dot(ac, ap);
            if (d1 <= 0f && d2 <= 0f)
                return a;

            Float3 bp = p - b;
            float d3 = Float3.Dot(ab, bp);
            float d4 = Float3.Dot(ac, bp);
            if (d3 >= 0f && d4 <= d3)
                return b;

            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0f && d1 >= 0f && d3 <= 0f)
            {
                float v = d1 / (d1 - d3);
                return a + ab * v;
            }

            Float3 cp = p - c;
            float d5 = Float3.Dot(ab, cp);
            float d6 = Float3.Dot(ac, cp);
            if (d6 >= 0f && d5 <= d6)
                return c;

            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0f && d2 >= 0f && d6 <= 0f)
            {
                float w = d2 / (d2 - d6);
                return a + ac * w;
            }

            float va = d3 * d6 - d5 * d4;
            if (va <= 0f && (d4 - d3) >= 0f && (d5 - d6) >= 0f)
            {
                float w = (d4 - d3) / ((d4 - d3) + (d5 - d6));
                return b + (c - b) * w;
            }

            float denominator = 1f / (va + vb + vc);
            float vWeight = vb * denominator;
            float wWeight = vc * denominator;
            return a + ab * vWeight + ac * wWeight;
        }
    }
}
