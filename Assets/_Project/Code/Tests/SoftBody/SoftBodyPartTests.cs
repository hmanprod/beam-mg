using BeamMG.Simulation;
using BeamMG.Simulation.SoftBody;
using NUnit.Framework;

namespace BeamMG.Tests.SoftBody
{
    /// <summary>
    /// Pièces sémantiques 2B : propriété nodes/beams, détachement en chaîne à
    /// 50 % d'attaches rompues, vitres brisées au premier beam fragile rompu.
    /// </summary>
    public sealed class SoftBodyPartTests
    {
        [Test]
        public void Part_DetachesWhenHalfOfAttachesBreak_AndResetsOnRepair()
        {
            var world = new SoftBodyWorld { Gravity = Float3.Zero, Substeps = 1, Iterations = 0, ProgressiveDetachment = true };
            int n0 = world.AddNode(new Float3(0f, 0f, 0f), 1f);
            int n1 = world.AddNode(new Float3(1f, 0f, 0f), 1f);
            int p0 = world.AddNode(new Float3(3f, 0f, 0f), 1f);
            int p1 = world.AddNode(new Float3(4f, 0f, 0f), 1f);
            int p2 = world.AddNode(new Float3(3f, 1f, 0f), 1f);
            int p3 = world.AddNode(new Float3(4f, 1f, 0f), 1f);

            world.AddBeam(n0, n1);
            int internalBeam = world.AddBeam(p0, p1);
            world.AddBeam(p1, p2);
            world.AddBeam(p2, p3);
            int[] attaches =
            {
                world.AddBeam(n0, p0, 3f, breakStrain: 0.2f),
                world.AddBeam(n1, p1, 3f, breakStrain: 0.2f),
                world.AddBeam(n0, p2, 3f, breakStrain: 0.2f),
                world.AddBeam(n1, p3, 3f, breakStrain: 0.2f),
            };

            var part = new SoftBodyPart
            {
                Id = "kajzercolt_hood",
                Category = "Hood",
                Nodes = new[] { p0, p1, p2, p3 },
                Beams = new[] { internalBeam },
                AttachBeams = attaches,
                DetachFraction = 0.5f,
            };
            world.SetParts(new[] { part });

            int brokenEvents = 0;
            world.PartBroken += p => brokenEvents++;

            // 1/4 d'attaches rompue : la pièce tient encore.
            world.BreakBeam(attaches[0]);
            world.Step(1f / 60f);
            Assert.That(part.IsDetached, Is.False);
            Assert.That(part.BrokenAttachCount, Is.EqualTo(1));
            Assert.That(brokenEvents, Is.EqualTo(0));

            // 2/4 (50 %) : les attaches restantes cèdent en chaîne.
            world.BreakBeam(attaches[1]);
            world.Step(1f / 60f);
            Assert.That(part.IsDetached, Is.True);
            Assert.That(part.BrokenAttachCount, Is.EqualTo(4));
            Assert.That(brokenEvents, Is.EqualTo(1));
            for (int i = 0; i < attaches.Length; i++)
                Assert.That(world.Beams[attaches[i]].IsBroken, Is.True,
                    $"attache {i} non rompue");
            Assert.That(world.Beams[internalBeam].IsBroken, Is.False,
                "les beams internes de la pièce doivent rester intacts");

            // Un second pas ne redéclenche pas l'événement.
            world.Step(1f / 60f);
            Assert.That(brokenEvents, Is.EqualTo(1));

            // R répare la géométrie et l'état des pièces.
            world.RepairAllBeams();
            Assert.That(part.IsDetached, Is.False);
            Assert.That(part.BrokenAttachCount, Is.EqualTo(0));
        }

        [Test]
        public void GlassPart_WithoutOwnNodes_ShattersOnFirstBrokenFragileBeam()
        {
            var world = new SoftBodyWorld { Gravity = Float3.Zero, Substeps = 1, Iterations = 0 };
            int a = world.AddNode(new Float3(0f, 1f, 0f), 1f);
            int b = world.AddNode(new Float3(1f, 1f, 0f), 1f);
            int c = world.AddNode(new Float3(0f, 0f, 0f), 1f);
            int fragile0 = world.AddBeam(a, b, breakStrain: 0.05f);
            int fragile1 = world.AddBeam(b, c, breakStrain: 0.05f);

            var glass = new SoftBodyPart
            {
                Id = "kajzercolt_doorglass_L",
                Category = "Glass",
                AttachBeams = new[] { fragile0, fragile1 },
            };
            world.SetParts(new[] { glass });

            int brokenEvents = 0;
            world.PartBroken += p => brokenEvents++;

            world.Step(1f / 60f);
            Assert.That(glass.IsShattered, Is.False);

            world.BreakBeam(fragile0);
            world.Step(1f / 60f);
            Assert.That(glass.IsShattered, Is.True);
            Assert.That(glass.IsDetached, Is.False, "une vitre se brise, elle ne se détache pas");
            Assert.That(brokenEvents, Is.EqualTo(1));
        }

        [Test]
        public void LightPart_WithoutOwnNodes_ShattersOnFirstBrokenBeam()
        {
            var world = new SoftBodyWorld { Gravity = Float3.Zero, Substeps = 1, Iterations = 0 };
            int a = world.AddNode(new Float3(0f, 0f, 0f), 1f);
            int b = world.AddNode(new Float3(0f, 0f, 1f), 1f);
            int beam = world.AddBeam(a, b, breakStrain: 0.05f);

            var light = new SoftBodyPart
            {
                Id = "kajzercolt_headlight_L",
                Category = "Light",
                AttachBeams = new[] { beam },
            };
            world.SetParts(new[] { light });

            world.BreakBeam(beam);
            world.Step(1f / 60f);
            Assert.That(light.IsShattered, Is.True);
        }

        [Test]
        public void Part_WithSingleOwnNode_StillDetachesOnHalfAttaches()
        {
            // La pare-brise JBeam ne déclare qu'un node propre : ce n'est pas
            // une pièce sans nodes, elle doit se détacher (pas se briser).
            var world = new SoftBodyWorld { Gravity = Float3.Zero, Substeps = 1, Iterations = 0 };
            int n0 = world.AddNode(new Float3(0f, 0f, 0f), 1f);
            int n1 = world.AddNode(new Float3(1f, 0f, 0f), 1f);
            int n2 = world.AddNode(new Float3(0.5f, 0f, 1f), 1f);
            int p = world.AddNode(new Float3(0.5f, 1f, 0f), 1f);
            int[] attaches =
            {
                world.AddBeam(n0, p, 1.2f, breakStrain: 0.2f),
                world.AddBeam(n1, p, 1.2f, breakStrain: 0.2f),
                world.AddBeam(n2, p, 1.2f, breakStrain: 0.2f),
            };

            var windshield = new SoftBodyPart
            {
                Id = "kajzercolt_windshield",
                Category = "Glass",
                Nodes = new[] { p },
                AttachBeams = attaches,
            };
            world.SetParts(new[] { windshield });

            world.BreakBeam(attaches[0]);
            world.Step(1f / 60f);
            Assert.That(windshield.BrokenAttachCount, Is.EqualTo(1));
            Assert.That(windshield.IsBroken, Is.False, "1/3 attaches : encore tenue");

            world.BreakBeam(attaches[1]);
            world.Step(1f / 60f);
            Assert.That(windshield.IsDetached, Is.True, "2/3 attaches : la pièce se détache");
            Assert.That(windshield.IsShattered, Is.False, "un node propre = détachement, pas vitre brisée");
        }

        [Test]
        public void SetParts_RepairsAreIgnoredWhenWorldHasNoParts()
        {
            var world = new SoftBodyWorld { Gravity = Float3.Zero, Substeps = 1, Iterations = 0 };
            world.SetParts(null);
            Assert.That(world.PartCount, Is.EqualTo(0));
            Assert.That(world.GetPart(0), Is.Null);
        }
    }
}
