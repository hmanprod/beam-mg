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
    }
}
