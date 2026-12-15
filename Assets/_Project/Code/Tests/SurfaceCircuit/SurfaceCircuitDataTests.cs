using System.IO;
using BeamMG.Runtime.SurfaceCircuit;
using BeamMG.Runtime.Vehicle;
using NUnit.Framework;
using UnityEngine;

namespace BeamMG.Tests.SurfaceCircuit
{
    /// <summary>
    /// Vérifie les données générées du Surface Circuit (palmela-derived.json) sans
    /// charger de scène : structure, sondes résolues avec la même logique OBB que
    /// SurfaceZone (premier match, puis hors-piste Terre), rubans et split-µ.
    /// L'écriture des données est faite hors Unity par
    /// tools/track-conversion/convert_torcs_palmela.py.
    /// </summary>
    public sealed class SurfaceCircuitDataTests
    {
        private const string RelativeDataPath = "_Project/Data/SurfaceCircuit/palmela-derived.json";

        private static SurfaceCircuitData LoadData()
        {
            string path = Path.Combine(Application.dataPath, RelativeDataPath);
            Assert.That(File.Exists(path), Is.True, $"Données introuvables : {path}");
            SurfaceCircuitData data = JsonUtility.FromJson<SurfaceCircuitData>(File.ReadAllText(path));
            Assert.That(data, Is.Not.Null, "JSON illisible");
            return data;
        }

        /// <summary>Réplique de SurfaceZone.Contains en repère local (yaw).</summary>
        private static bool Contains(SurfaceCircuitZone zone, float x, float z)
        {
            float yaw = zone.YawDeg * Mathf.Deg2Rad;
            float cos = Mathf.Cos(yaw);
            float sin = Mathf.Sin(yaw);
            float dx = x - zone.CenterX;
            float dz = z - zone.CenterZ;
            float localX = dx * cos - dz * sin;
            float localZ = dx * sin + dz * cos;
            return Mathf.Abs(localX) <= Mathf.Abs(zone.Width) * 0.5f &&
                   Mathf.Abs(localZ) <= Mathf.Abs(zone.Length) * 0.5f;
        }

        /// <summary>Résolution runtime : zones dans l'ordre, puis sol hors-piste Terre.</summary>
        private static int Resolve(SurfaceCircuitData data, float x, float z)
        {
            for (int i = 0; i < data.Zones.Length; i++)
            {
                if (Contains(data.Zones[i], x, z))
                    return data.Zones[i].Surface;
            }

            float half = data.GroundSize * 0.5f;
            return Mathf.Abs(x) <= half && Mathf.Abs(z) <= half
                ? (int)SurfaceType.Dirt
                : (int)SurfaceType.Asphalt;
        }

        [Test]
        public void Data_HasFourSectorsZonesRibbonsAndProbes()
        {
            SurfaceCircuitData data = LoadData();
            Assert.That(data.Zones.Length, Is.GreaterThan(100));
            Assert.That(data.Ribbons.Length, Is.GreaterThanOrEqualTo(4));
            Assert.That(data.Sectors.Length, Is.EqualTo(4));
            Assert.That(data.Probes.Length, Is.GreaterThanOrEqualTo(6));
            // Ordre de parcours : Asphalte, Humide, Gravier, Terre (index de l'enum SurfaceType).
            int[] expectedOrder =
            {
                (int)SurfaceType.Asphalt,
                (int)SurfaceType.Wet,
                (int)SurfaceType.Gravel,
                (int)SurfaceType.Dirt,
            };
            for (int s = 0; s < data.Sectors.Length; s++)
            {
                Assert.That(data.Sectors[s].Surface, Is.EqualTo(expectedOrder[s]), "ordre des secteurs");
                Assert.That(data.Sectors[s].Length, Is.GreaterThan(data.Length * 0.15f),
                    $"secteur {s} trop petit");
            }
        }

        [Test]
        public void Probes_ResolveToExpectedSurface()
        {
            SurfaceCircuitData data = LoadData();
            for (int i = 0; i < data.Probes.Length; i++)
            {
                SurfaceCircuitProbe probe = data.Probes[i];
                Assert.That(Resolve(data, probe.X, probe.Z), Is.EqualTo(probe.Surface),
                    $"sonde {probe.Label} en ({probe.X:0.0}, {probe.Z:0.0})");
            }
        }

        [Test]
        public void SplitMu_HasTwoHalfZonesAndTwoHalfRibbons()
        {
            SurfaceCircuitData data = LoadData();
            Assert.That(data.SplitMu.Enabled, Is.True);
            Assert.That(data.SplitMu.Length, Is.GreaterThan(60f));

            int halfZones = 0;
            for (int i = 0; i < data.Zones.Length; i++)
            {
                SurfaceCircuitZone zone = data.Zones[i];
                if (Mathf.Abs(zone.Length - data.SplitMu.Length) < 0.01f &&
                    Mathf.Abs(zone.Width - data.SplitMu.HalfWidth) < 0.01f)
                    halfZones++;
            }

            int halfRibbons = 0;
            for (int i = 0; i < data.Ribbons.Length; i++)
            {
                if (Mathf.Abs(data.Ribbons[i].Width - data.SplitMu.HalfWidth) < 0.01f)
                    halfRibbons++;
            }

            Assert.That(halfZones, Is.EqualTo(2), "deux demi-zones (gauche/droite) attendues");
            Assert.That(halfRibbons, Is.EqualTo(2), "deux demi-rubans visuels attendus");
            Assert.That(data.SplitMu.SurfaceLeft, Is.EqualTo((int)SurfaceType.Asphalt));
            Assert.That(data.SplitMu.SurfaceRight, Is.EqualTo((int)SurfaceType.Dirt));
        }

        [Test]
        public void Ribbons_CoverTheLapAndStartAtStartLine()
        {
            SurfaceCircuitData data = LoadData();
            SurfaceCircuitRibbon first = data.Ribbons[0];
            Assert.That(first.Points.Length, Is.GreaterThanOrEqualTo(2));
            Assert.That(first.Points[0].X, Is.EqualTo(data.StartLine.X).Within(0.002f));
            Assert.That(first.Points[0].Z, Is.EqualTo(data.StartLine.Z).Within(0.002f));

            float total = 0f;
            for (int r = 0; r < data.Ribbons.Length; r++)
            {
                SurfaceCircuitRibbon ribbon = data.Ribbons[r];
                Assert.That(ribbon.Points.Length, Is.GreaterThanOrEqualTo(2), $"ruban {r} vide");
                Assert.That(ribbon.Width, Is.GreaterThan(0f), $"ruban {r} sans largeur");
                for (int p = 1; p < ribbon.Points.Length; p++)
                {
                    float dx = ribbon.Points[p].X - ribbon.Points[p - 1].X;
                    float dz = ribbon.Points[p].Z - ribbon.Points[p - 1].Z;
                    total += Mathf.Sqrt(dx * dx + dz * dz);
                }
            }

            // Les rubans couvrent le tour ; le split-µ est compté deux fois (deux
            // demi-rubans de même longueur) : total attendu = tour + longueur split.
            float expected = data.Length + (data.SplitMu.Enabled ? data.SplitMu.Length : 0f);
            Assert.That(total, Is.EqualTo(expected).Within(expected * 0.02f));
        }

        [Test]
        public void Spawn_IsFifteenMetersAfterStartLine_HeadingNorth()
        {
            SurfaceCircuitData data = LoadData();
            Assert.That(data.Spawn.Z - data.StartLine.Z, Is.EqualTo(15f).Within(0.1f));
            Assert.That(data.Spawn.X, Is.EqualTo(data.StartLine.X).Within(0.1f));
            Assert.That(Mathf.Abs(data.Spawn.YawDeg), Is.LessThan(0.5f), "spawn cap +Z attendu");
            Assert.That(Mathf.Abs(data.StartLine.YawDeg), Is.LessThan(0.5f), "ligne de départ cap +Z attendue");
        }
    }
}
