using System;

namespace BeamMG.Simulation.SoftBody
{
    /// <summary>Construction de structures de test (cube, grille).</summary>
    public static class SoftBodyBuilder
    {
        /// <summary>
        /// Cube/grille de nodes reliés par des beams structuraux, des diagonales
        /// de faces et des diagonales de volume.
        /// </summary>
        public static SoftBodyWorld CreateBox(
            Float3 size,
            int nx,
            int ny,
            int nz,
            float totalMass,
            Float3 center = default,
            float yieldStrain = 0.05f,
            float breakStrain = 10f,
            float nodeRadius = 0.05f,
            float beamDamping = 0.05f)
        {
            nx = Math.Max(2, nx);
            ny = Math.Max(2, ny);
            nz = Math.Max(2, nz);

            int nodeCount = nx * ny * nz;
            float nodeMass = totalMass > 0f ? totalMass / nodeCount : 0f;

            var world = new SoftBodyWorld();
            var indices = new int[nx, ny, nz];

            for (int i = 0; i < nx; i++)
            {
                float tx = i / (float)(nx - 1);
                for (int j = 0; j < ny; j++)
                {
                    float ty = j / (float)(ny - 1);
                    for (int k = 0; k < nz; k++)
                    {
                        float tz = k / (float)(nz - 1);
                        Float3 position = center + new Float3(
                            (tx - 0.5f) * size.X,
                            (ty - 0.5f) * size.Y,
                            (tz - 0.5f) * size.Z);

                        indices[i, j, k] = world.AddNode(position, nodeMass, nodeRadius);
                    }
                }
            }

            void Connect(int i0, int j0, int k0, int i1, int j1, int k1)
            {
                if (i1 < 0 || i1 >= nx || j1 < 0 || j1 >= ny || k1 < 0 || k1 >= nz)
                    return;

                world.AddBeam(
                    indices[i0, j0, k0],
                    indices[i1, j1, k1],
                    -1f,
                    0f,
                    beamDamping,
                    yieldStrain,
                    breakStrain);
            }

            for (int i = 0; i < nx - 1; i++)
            {
                for (int j = 0; j < ny - 1; j++)
                {
                    for (int k = 0; k < nz - 1; k++)
                    {
                        // Arêtes.
                        Connect(i, j, k, i + 1, j, k);
                        Connect(i, j, k, i, j + 1, k);
                        Connect(i, j, k, i, j, k + 1);

                        // Diagonales de faces.
                        Connect(i, j, k, i + 1, j + 1, k);
                        Connect(i, j, k, i + 1, j - 1, k);
                        Connect(i, j, k, i + 1, j, k + 1);
                        Connect(i, j, k, i + 1, j, k - 1);
                        Connect(i, j, k, i, j + 1, k + 1);
                        Connect(i, j, k, i, j + 1, k - 1);

                        // Diagonales de volume.
                        Connect(i, j, k, i + 1, j + 1, k + 1);
                        Connect(i, j, k, i + 1, j + 1, k - 1);
                        Connect(i, j, k, i + 1, j - 1, k + 1);
                        Connect(i, j, k, i + 1, j - 1, k - 1);
                    }
                }
            }

            return world;
        }
    }
}
