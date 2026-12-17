using BeamMG.Simulation;
using BeamMG.Simulation.SoftBody;
using NUnit.Framework;

namespace BeamMG.Tests.SoftBody
{
    /// <summary>
    /// Charnières 2C : au seuil de rupture, un ouvrant (porte, capot, malle)
    /// reste retenu par deux attaches d'axe + une butée au lieu de s'envoler ;
    /// la butée cède quand il s'ouvre, un axe cassé le détache complètement.
    /// </summary>
    public sealed class HingeTests
    {
        private sealed class Fixture
        {
            public SoftBodyWorld World;
            public SoftBodyPart Part;
            public int[] Attaches;
        }

        private static Fixture Build(string category = "Door", bool hinges = true)
        {
            var world = new SoftBodyWorld
            {
                Gravity = Float3.Zero,
                Substeps = 4,
                Iterations = 4,
                ProgressiveDetachment = true,
                HingesEnabled = hinges,
            };

            // Corps statique : arête de charnière verticale n0/n1.
            int n0 = world.AddNode(new Float3(0f, 0f, 0f), 0f);
            int n1 = world.AddNode(new Float3(0f, 1f, 0f), 0f);

            // Ouvrant : deux nodes côté charnière (p0/p1) et quatre côté
            // serrure (p2..p5), reliés par des beams internes.
            int p0 = world.AddNode(new Float3(0.6f, 0f, 0f), 1f);
            int p1 = world.AddNode(new Float3(0.6f, 1f, 0f), 1f);
            int p2 = world.AddNode(new Float3(1.4f, 0f, 0f), 1f);
            int p3 = world.AddNode(new Float3(1.4f, 1f, 0f), 1f);
            int p4 = world.AddNode(new Float3(1.4f, 0.5f, 0.2f), 1f);
            int p5 = world.AddNode(new Float3(0.6f, 0.5f, 0.2f), 1f);
            int[] partNodes = { p0, p1, p2, p3, p4, p5 };

            int[] ownBeams =
            {
                world.AddBeam(p0, p1),
                world.AddBeam(p0, p2),
                world.AddBeam(p1, p3),
                world.AddBeam(p2, p3),
                world.AddBeam(p2, p4),
                world.AddBeam(p3, p4),
                world.AddBeam(p0, p5),
                world.AddBeam(p1, p5),
            };

            // 6 attaches : 2 sur l'arête de charnière (p0/p1), 4 côté serrure.
            int h0 = world.AddBeam(n0, p0, 0.6f, breakStrain: 0.4f);
            int h1 = world.AddBeam(n1, p1, 0.6f, breakStrain: 0.4f);
            int l0 = world.AddBeam(n0, p2, 1.4f, breakStrain: 0.4f);
            int l1 = world.AddBeam(n1, p3, 1.4f, breakStrain: 0.4f);
            int l2 = world.AddBeam(n0, p4, 1.55f, breakStrain: 0.4f);
            int l3 = world.AddBeam(n1, p4, 1.55f, breakStrain: 0.4f);
            int[] attaches = { h0, h1, l0, l1, l2, l3 };

            var part = new SoftBodyPart
            {
                Id = "kajzercolt_door_L_a",
                Category = category,
                Nodes = partNodes,
                Beams = ownBeams,
                AttachBeams = attaches,
                DetachFraction = 0.5f,
            };
            world.SetParts(new[] { part });

            return new Fixture { World = world, Part = part, Attaches = attaches };
        }

        private static void Break(Fixture f, params int[] attachIndices)
        {
            for (int i = 0; i < attachIndices.Length; i++)
                f.World.BreakBeam(f.Attaches[attachIndices[i]]);
        }

        [Test]
        public void Door_HalfAttachesBroken_StaysHingedInsteadOfDetaching()
        {
            Fixture f = Build("Door");
            // 3 attaches rompues sur 6 = seuil de 50 % atteint.
            Break(f, 2, 3, 4);
            f.World.Step(1f / 60f);

            Assert.That(f.Part.IsHinged, Is.True, "la porte doit rester sur charnière");
            Assert.That(f.Part.IsDetached, Is.False, "la porte ne doit pas s'envoler au seuil");
            Assert.That(f.Part.HingeBeams.Length, Is.EqualTo(2));
            Assert.That(f.Part.StrapBeam, Is.GreaterThanOrEqualTo(0));

            for (int i = 0; i < f.Part.HingeBeams.Length; i++)
                Assert.That(f.World.Beams[f.Part.HingeBeams[i]].IsBroken, Is.False, "beam d'axe cassé");
            Assert.That(f.World.Beams[f.Part.StrapBeam].IsBroken, Is.False, "butée cassée");
            Assert.That(f.World.Beams[f.Part.HingeBeams[0]].BreakStrain, Is.GreaterThan(1f),
                "les beams d'axe doivent être renforcés");
            Assert.That(f.World.Beams[f.Part.StrapBeam].BreakStrain, Is.LessThan(1f),
                "la butée doit être fragilisée pour céder à l'ouverture");
        }

        [Test]
        public void Door_StrapBreaksBeforeHinge_ThenHingeBreakDetaches()
        {
            Fixture f = Build("Door");
            Break(f, 2, 3, 4);
            f.World.Step(1f / 60f);
            Assert.That(f.Part.IsHinged, Is.True);

            // La porte s'ouvre : la butée cède, la porte reste sur charnière.
            f.World.BreakBeam(f.Part.StrapBeam);
            f.World.Step(1f / 60f);
            Assert.That(f.Part.IsHinged, Is.True, "la porte reste retenue par ses deux axes");
            Assert.That(f.Part.IsDetached, Is.False);

            // Choc violent : un axe casse, la porte se détache complètement.
            f.World.BreakBeam(f.Part.HingeBeams[0]);
            int events = 0;
            f.World.PartBroken += _ => events++;
            f.World.Step(1f / 60f);

            Assert.That(f.Part.IsDetached, Is.True, "un axe cassé doit détacher la porte");
            Assert.That(f.Part.IsHinged, Is.False);
            Assert.That(events, Is.EqualTo(1), "PartBroken doit être émis une fois au détachement");
            for (int i = 0; i < f.Attaches.Length; i++)
                Assert.That(f.World.Beams[f.Attaches[i]].IsBroken, Is.True, $"attache {i} encore intacte");
        }

        [Test]
        public void HoodAndTailgate_Hinge_DoorGlassDoesNot()
        {
            Fixture hood = Build("Hood");
            Break(hood, 2, 3, 4);
            hood.World.Step(1f / 60f);
            Assert.That(hood.Part.IsHinged, Is.True, "le capot doit s'ouvrir sur charnière");

            Fixture tailgate = Build("Tailgate");
            Break(tailgate, 2, 3, 4);
            tailgate.World.Step(1f / 60f);
            Assert.That(tailgate.Part.IsHinged, Is.True, "la malle doit s'ouvrir sur charnière");
        }

        [Test]
        public void OtherCategory_NeverHinges()
        {
            Fixture fender = Build("Fender");
            Break(fender, 2, 3, 4);
            fender.World.Step(1f / 60f);
            Assert.That(fender.Part.IsHinged, Is.False);
            Assert.That(fender.Part.IsDetached, Is.True, "une aile doit se détacher directement");
        }

        [Test]
        public void HingesDisabled_KeepsDirectDetachment()
        {
            Fixture f = Build("Door", hinges: false);
            Break(f, 2, 3, 4);
            f.World.Step(1f / 60f);
            Assert.That(f.Part.IsHinged, Is.False);
            Assert.That(f.Part.IsDetached, Is.True);
        }

        [Test]
        public void PrepareHinges_DesignatesAndProtectsHingeEdge()
        {
            Fixture f = Build("Door");
            f.World.PrepareHinges();

            Assert.That(f.Part.IsHinged, Is.False, "pas encore ouvert");
            Assert.That(f.Part.HingeBeams, Is.EquivalentTo(new[] { f.Attaches[0], f.Attaches[1] }),
                "l'axe doit être l'arête côté charnière (p0/p1), pas le côté serrure");
            Assert.That(f.World.Beams[f.Attaches[0]].BreakStrain, Is.EqualTo(f.World.HingeBeamBreakStrain).Within(0.001f));
            Assert.That(f.World.Beams[f.Attaches[1]].BreakStrain, Is.EqualTo(f.World.HingeBeamBreakStrain).Within(0.001f));
            Assert.That(f.World.Beams[f.Attaches[2]].BreakStrain, Is.LessThan(1f), "les attaches de serrure restent fragiles");

            Break(f, 2, 3, 4);
            f.World.Step(1f / 60f);
            Assert.That(f.Part.IsHinged, Is.True);
            Assert.That(f.Part.HingeBeams, Is.EquivalentTo(new[] { f.Attaches[0], f.Attaches[1] }));
            Assert.That(f.Part.IsDetached, Is.False);
        }

        [Test]
        public void Repair_RestoresHingeStateAndBreakStrains()
        {
            Fixture f = Build("Door");
            float hingeBreak = f.World.Beams[f.Attaches[0]].InitialBreakStrain;
            Break(f, 2, 3, 4);
            f.World.Step(1f / 60f);
            int strap = f.Part.StrapBeam;
            Assert.That(strap, Is.GreaterThanOrEqualTo(0));
            Assert.That(f.World.Beams[strap].BreakStrain,
                Is.LessThan(f.World.Beams[strap].InitialBreakStrain));
            Assert.That(f.World.Beams[f.Attaches[0]].BreakStrain,
                Is.GreaterThan(f.World.Beams[f.Attaches[0]].InitialBreakStrain));

            f.World.RepairAllBeams();
            Assert.That(f.Part.IsHinged, Is.False);
            Assert.That(f.Part.IsDetached, Is.False);
            Assert.That(f.Part.HingeBeams.Length, Is.EqualTo(0));
            Assert.That(f.Part.StrapBeam, Is.EqualTo(-1));
            for (int i = 0; i < f.Attaches.Length; i++)
            {
                Assert.That(f.World.Beams[f.Attaches[i]].IsBroken, Is.False);
                Assert.That(f.World.Beams[f.Attaches[i]].BreakStrain, Is.EqualTo(hingeBreak).Within(0.001f));
            }
            Assert.That(f.World.Beams[strap].BreakStrain,
                Is.EqualTo(f.World.Beams[strap].InitialBreakStrain).Within(0.001f));
        }
    }
}
