using BeamMG.Simulation;
using BeamMG.Simulation.SoftBody;
using NUnit.Framework;

namespace BeamMG.Tests.Vehicle
{
    public sealed class VehicleCollisionTests
    {
        [Test]
        public void NodeCollision_SeparatesAndBounces()
        {
            var a = new SoftBodyWorld { Gravity = Float3.Zero, GroundHeight = -10f };
            var b = new SoftBodyWorld { Gravity = Float3.Zero, GroundHeight = -10f };
            int nodeA = a.AddNode(new Float3(0f, 0f, 0f), 1f, 0.5f);
            int nodeB = b.AddNode(new Float3(0.6f, 0f, 0f), 1f, 0.5f);
            a.NodeAt(nodeA).Velocity = new Float3(1f, 0f, 0f);
            b.NodeAt(nodeB).Velocity = new Float3(-1f, 0f, 0f);

            int contacts = SoftBodyWorldCollision.Resolve(a, b, 0.1f, 0.35f);

            Assert.That(contacts, Is.EqualTo(1));
            float distance = (b.Nodes[nodeB].Position - a.Nodes[nodeA].Position).Magnitude;
            Assert.That(distance, Is.GreaterThanOrEqualTo(0.99f),
                "les nodes ne sont pas séparés");
            Assert.That(b.Nodes[nodeB].Velocity.X - a.Nodes[nodeA].Velocity.X,
                Is.GreaterThan(0f),
                "les nodes ne se repoussent pas");
        }

        [Test]
        public void NodeCollision_FarApartDoesNothing()
        {
            var a = new SoftBodyWorld { Gravity = Float3.Zero, GroundHeight = -10f };
            var b = new SoftBodyWorld { Gravity = Float3.Zero, GroundHeight = -10f };
            int nodeA = a.AddNode(new Float3(0f, 0f, 0f), 1f, 0.5f);
            int nodeB = b.AddNode(new Float3(10f, 0f, 0f), 1f, 0.5f);

            int contacts = SoftBodyWorldCollision.Resolve(a, b);

            Assert.That(contacts, Is.EqualTo(0));
            Assert.That(a.Nodes[nodeA].Position.X, Is.EqualTo(0f));
            Assert.That(b.Nodes[nodeB].Position.X, Is.EqualTo(10f));
        }

        [Test]
        public void NodeCollision_ReportsImpactSpeed()
        {
            var a = new SoftBodyWorld { Gravity = Float3.Zero, GroundHeight = -10f };
            var b = new SoftBodyWorld { Gravity = Float3.Zero, GroundHeight = -10f };
            int nodeA = a.AddNode(new Float3(0f, 0f, 0f), 1f, 0.5f);
            int nodeB = b.AddNode(new Float3(0.6f, 0f, 0f), 1f, 0.5f);
            a.NodeAt(nodeA).Velocity = new Float3(1f, 0f, 0f);
            b.NodeAt(nodeB).Velocity = new Float3(-1f, 0f, 0f);

            int contacts = SoftBodyWorldCollision.Resolve(
                a, b, 0.1f, 0.35f, out float impactSpeed);

            Assert.That(contacts, Is.EqualTo(1));
            Assert.That(impactSpeed, Is.EqualTo(2f).Within(0.1f),
                "la vitesse d'impact relative n'est pas reportée");
        }

        [Test]
        public void NodeCollision_RespectsStaticNodes()
        {
            var a = new SoftBodyWorld { Gravity = Float3.Zero, GroundHeight = -10f };
            var b = new SoftBodyWorld { Gravity = Float3.Zero, GroundHeight = -10f };
            int staticNode = a.AddNode(new Float3(0f, 0f, 0f), 0f, 0.5f);
            int dynamicNode = b.AddNode(new Float3(0.2f, 0f, 0f), 1f, 0.5f);

            int contacts = SoftBodyWorldCollision.Resolve(a, b);

            Assert.That(contacts, Is.EqualTo(0));
            Assert.That(a.Nodes[staticNode].Position.X, Is.EqualTo(0f));
            Assert.That(b.Nodes[dynamicNode].Position.X, Is.EqualTo(0.2f));
        }

        [Test]
        public void VehicleContact_DentsAndBreaksWeakBeamsOncePerSession()
        {
            var a = new SoftBodyWorld { Gravity = Float3.Zero, GroundHeight = -10f };
            var b = new SoftBodyWorld { Gravity = Float3.Zero, GroundHeight = -10f };
            int a0 = a.AddNode(new Float3(0f, 0f, 0f), 1f, 0.5f);
            int a1 = a.AddNode(new Float3(1f, 0f, 0f), 1f, 0.5f);
            int a2 = a.AddNode(new Float3(2f, 0f, 0f), 1f, 0.5f);
            int a3 = a.AddNode(new Float3(3f, 0f, 0f), 1f, 0.5f);
            int beam0 = a.AddBeam(a0, a1, 1f, yieldStrain: 0.1f, breakStrain: 0.5f);
            int beam1 = a.AddBeam(a1, a2, 1f, yieldStrain: 0.1f, breakStrain: 0.5f);
            a.AddBeam(a2, a3, 1f, yieldStrain: 0.1f, breakStrain: 0.5f);
            int b0 = b.AddNode(new Float3(0.05f, 0f, 0f), 1f, 0.5f);

            for (int i = 0; i < a.NodeCount; i++)
                a.NodeAt(i).Velocity = new Float3(6.5f, 0f, 0f);

            SoftBodyWorldCollision.Resolve(a, b, 0.1f, 0.35f, out float impactSpeed);

            Assert.That(impactSpeed, Is.GreaterThan(5.5f));
            Assert.That(a.BrokenBeamCount, Is.EqualTo(1),
                "un contact à 6,5 m/s doit casser le beam le plus faible de la zone");
            Assert.That(a.BeamAt(beam0).IsBroken || a.BeamAt(beam1).IsBroken, Is.True);
            int survivor = a.BeamAt(beam0).IsBroken ? beam1 : beam0;
            Assert.That(a.BeamAt(survivor).RestLength, Is.LessThan(0.995f),
                "les beams proches du contact doivent être écrasés (dent)");

            // Même contact prolongé à la frame suivante : pas de nouveaux dégâts.
            a.NodeAt(a0).Position = new Float3(0f, 0f, 0f);
            a.NodeAt(a1).Position = new Float3(1f, 0f, 0f);
            a.NodeAt(a2).Position = new Float3(2f, 0f, 0f);
            a.NodeAt(a3).Position = new Float3(3f, 0f, 0f);
            b.NodeAt(b0).Position = new Float3(0.05f, 0f, 0f);
            float restBefore = a.BeamAt(survivor).RestLength;

            SoftBodyWorldCollision.Resolve(a, b, 0.1f, 0.35f);

            Assert.That(a.BrokenBeamCount, Is.EqualTo(1),
                "un contact prolongé ne doit pas casser de nouveaux beams");
            Assert.That(a.BeamAt(survivor).RestLength, Is.EqualTo(restBefore).Within(1e-6f));
        }

        [Test]
        public void VehicleContact_BelowMinSpeedDoesNotDamage()
        {
            var a = new SoftBodyWorld { Gravity = Float3.Zero, GroundHeight = -10f };
            var b = new SoftBodyWorld { Gravity = Float3.Zero, GroundHeight = -10f };
            int a0 = a.AddNode(new Float3(0f, 0f, 0f), 1f, 0.5f);
            int a1 = a.AddNode(new Float3(1f, 0f, 0f), 1f, 0.5f);
            int beam = a.AddBeam(a0, a1, 1f, yieldStrain: 0.1f, breakStrain: 0.5f);
            int b0 = b.AddNode(new Float3(0.05f, 0f, 0f), 1f, 0.5f);

            for (int i = 0; i < a.NodeCount; i++)
                a.NodeAt(i).Velocity = new Float3(1f, 0f, 0f);

            SoftBodyWorldCollision.Resolve(a, b, 0.1f, 0.35f);

            Assert.That(a.BrokenBeamCount, Is.EqualTo(0));
            Assert.That(a.BeamAt(beam).RestLength, Is.EqualTo(1f).Within(1e-5f),
                "un contact lent ne doit pas déformer la caisse");
        }
    }
}
