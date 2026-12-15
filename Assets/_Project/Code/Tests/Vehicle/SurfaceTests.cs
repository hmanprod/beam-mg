using BeamMG.Runtime.Vehicle;
using BeamMG.Simulation.Vehicle;
using NUnit.Framework;
using UnityEngine;

namespace BeamMG.Tests.Vehicle
{
    public sealed class SurfaceTests
    {
        [Test]
        public void SurfaceFriction_OrdersSurfacesByGrip()
        {
            Assert.That(SurfaceZone.FrictionFor(SurfaceType.Asphalt), Is.EqualTo(1f));
            Assert.That(SurfaceZone.FrictionFor(SurfaceType.Gravel),
                Is.LessThan(SurfaceZone.FrictionFor(SurfaceType.Asphalt)));
            Assert.That(SurfaceZone.FrictionFor(SurfaceType.Wet),
                Is.LessThan(SurfaceZone.FrictionFor(SurfaceType.Gravel)));
            Assert.That(SurfaceZone.FrictionFor(SurfaceType.Dirt), Is.GreaterThan(0.3f));
            Assert.That(SurfaceZone.RollingResistanceFor(SurfaceType.Gravel),
                Is.GreaterThan(SurfaceZone.RollingResistanceFor(SurfaceType.Asphalt)));
        }

        [Test]
        public void SurfaceZone_ResolvesSampleByPosition()
        {
            var go = new GameObject("TestGravelZone");
            var zone = go.AddComponent<SurfaceZone>();
            zone.Surface = SurfaceType.Gravel;
            zone.Size = new Vector3(10f, 1f, 10f);
            go.transform.position = new Vector3(50f, 0f, 50f);
            // En EditMode, les callbacks OnEnable ne sont pas appelés
            // automatiquement : on enregistre la zone explicitement.
            zone.Register();

            try
            {
                SurfaceSample inside = SurfaceZone.Sample(new Vector3(52f, 0f, 48f));
                Assert.That(inside.Friction,
                    Is.EqualTo(SurfaceZone.FrictionFor(SurfaceType.Gravel)));
                Assert.That(inside.RollingResistance,
                    Is.EqualTo(SurfaceZone.RollingResistanceFor(SurfaceType.Gravel)));

                SurfaceSample outside = SurfaceZone.Sample(new Vector3(-300f, 0f, -300f));
                Assert.That(inside.Ploughing,
                    Is.EqualTo(SurfaceZone.PloughingFor(SurfaceType.Gravel)));
                Assert.That(SurfaceZone.PloughingFor(SurfaceType.Asphalt), Is.EqualTo(0f));
                Assert.That(SurfaceZone.PloughingFor(SurfaceType.Dirt),
                    Is.GreaterThan(SurfaceZone.PloughingFor(SurfaceType.Gravel)));
                Assert.That(outside.Friction, Is.EqualTo(1f));
                Assert.That(SurfaceZone.Resolve(new Vector3(-300f, 0f, -300f)),
                    Is.EqualTo(SurfaceType.Asphalt));
            }
            finally
            {
                zone.Unregister();
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void SurfaceZone_ResolvesRotatedZoneInLocalFrame()
        {
            var go = new GameObject("TestRotatedWetZone");
            var zone = go.AddComponent<SurfaceZone>();
            zone.Surface = SurfaceType.Wet;
            // 10 m de large (axe X local) × 40 m de long (axe Z local).
            zone.Size = new Vector3(10f, 1f, 40f);
            go.transform.position = new Vector3(100f, 0f, 0f);
            // Rotation 90° : l'axe long de la zone suit +X monde.
            go.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            zone.Register();

            try
            {
                // Dans la zone : le long du ruban tourné (+X / -X) et de travers.
                Assert.That(SurfaceZone.Resolve(new Vector3(115f, 0f, 4f)),
                    Is.EqualTo(SurfaceType.Wet));
                Assert.That(SurfaceZone.Resolve(new Vector3(85f, 0f, 4f)),
                    Is.EqualTo(SurfaceType.Wet));
                // L'ancien test AABB (non tourné) aurait répondu Wet ici
                // (|dx| = 3 <= 5, |dz| = 10 <= 20) ; en repère local le point
                // est hors de la zone tournée.
                Assert.That(SurfaceZone.Resolve(new Vector3(103f, 0f, 10f)),
                    Is.EqualTo(SurfaceType.Asphalt));
                // Au-delà de l'extrémité du ruban tourné (|dx| = 25 > 5).
                Assert.That(SurfaceZone.Resolve(new Vector3(125f, 0f, 2f)),
                    Is.EqualTo(SurfaceType.Asphalt));
            }
            finally
            {
                zone.Unregister();
                Object.DestroyImmediate(go);
            }
        }
    }
}
