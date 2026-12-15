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
    }
}
