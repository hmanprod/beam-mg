using BeamMG.Simulation;
using BeamMG.Simulation.SoftBody;
using NUnit.Framework;

namespace BeamMG.Tests.SoftBody
{
    /// <summary>
    /// Ouverture interactive des ouvrants (2C) : O/ToggleOuvrants ouvre puis
    /// ferme les portes/capot/malle autour de leur axe, avec une limite
    /// d'angle, sans compter de dégât, et un axe cassé détache la pièce.
    /// </summary>
    public sealed class HingeOpeningTests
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
                GroundHeight = -100f,
                Substeps = 4,
                Iterations = 4,
                ProgressiveDetachment = true,
                HingesEnabled = hinges,
            };

            int n0 = world.AddNode(new Float3(0f, 0f, 0f), 0f);
            int n1 = world.AddNode(new Float3(0f, 1f, 0f), 0f);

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

            int h0 = world.AddBeam(n0, p0, 0.6f, breakStrain: 0.4f);
            int h1 = world.AddBeam(n1, p1, 0.6f, breakStrain: 0.4f);
            int l0 = world.AddBeam(n0, p2, 1.4f, breakStrain: 0.4f);
            int l1 = world.AddBeam(n1, p3, 1.4f, breakStrain: 0.4f);
            int l2 = world.AddBeam(n0, p4, 1.5f, breakStrain: 0.4f);
            int l3 = world.AddBeam(n1, p4, 1.5f, breakStrain: 0.4f);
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
            world.PrepareHinges();
            return new Fixture { World = world, Part = part, Attaches = attaches };
        }

        private static void Step(Fixture f, int steps)
        {
            for (int i = 0; i < steps; i++)
                f.World.Step(1f / 60f);
        }

        [Test]
        public void ToggleOuvrants_OpensToLimitAndClosesWithoutDamage()
        {
            Fixture f = Build("Door");
            Float3 startPosition = f.World.Nodes[f.Part.Nodes[2]].Position;

            Assert.That(f.World.ToggleOuvrants(), Is.True);
            Assert.That(f.Part.IsUserControlled, Is.True);
            Assert.That(f.Part.IsHinged, Is.True);
            Assert.That(f.Part.HingeTargetAngle, Is.EqualTo(f.Part.HingeMaxAngle).Within(1e-4f));
            Assert.That(f.World.BrokenBeamCount, Is.EqualTo(0), "ouvrir n'est pas un dégât");
            Assert.That(f.World.DamageEventCount, Is.EqualTo(0));

            float maxSeen = 0f;
            for (int i = 0; i < 80; i++)
            {
                f.World.Step(1f / 60f);
                Assert.That(f.Part.IsDetached, Is.False);
                Assert.That(f.World.Nodes[f.Part.Nodes[2]].Position.IsFinite, Is.True);
                if (f.Part.HingeAngle > maxSeen)
                    maxSeen = f.Part.HingeAngle;
            }

            Assert.That(f.Part.HingeAngle, Is.EqualTo(f.Part.HingeMaxAngle).Within(0.005f));
            Assert.That(maxSeen, Is.LessThanOrEqualTo(f.Part.HingeMaxAngle + 1e-4f),
                "l'angle ne doit jamais dépasser la limite");
            Assert.That((f.World.Nodes[f.Part.Nodes[2]].Position - startPosition).Magnitude,
                Is.GreaterThan(0.05f), "l'ouvrant doit avoir tourné");
            Assert.That(f.World.BrokenBeamCount, Is.EqualTo(0));
            Assert.That(f.World.DamageEventCount, Is.EqualTo(0));

            // Fermeture : retour à 0 et attaches restaurées.
            Assert.That(f.World.ToggleOuvrants(), Is.True);
            Assert.That(f.Part.HingeTargetAngle, Is.EqualTo(0f));
            Step(f, 80);

            Assert.That(f.Part.IsUserControlled, Is.False);
            Assert.That(f.Part.IsHinged, Is.False);
            Assert.That(f.Part.HingeAngle, Is.EqualTo(0f).Within(1e-4f));
            for (int i = 0; i < f.Attaches.Length; i++)
                Assert.That(f.World.Beams[f.Attaches[i]].IsBroken, Is.False, $"attache {i} non restaurée");
            Assert.That(f.World.BrokenBeamCount, Is.EqualTo(0));
        }

        [Test]
        public void Ouvrant_DifferentCategories_UseAngleLimits()
        {
            Fixture door = Build("Door");
            Fixture hood = Build("Hood");
            Fixture tailgate = Build("Tailgate");

            Assert.That(door.Part.HingeMaxAngle, Is.EqualTo(65f * (float)System.Math.PI / 180f).Within(0.001f));
            Assert.That(hood.Part.HingeMaxAngle, Is.EqualTo(50f * (float)System.Math.PI / 180f).Within(0.001f));
            Assert.That(tailgate.Part.HingeMaxAngle, Is.EqualTo(70f * (float)System.Math.PI / 180f).Within(0.001f));

            foreach (Fixture f in new[] { door, hood, tailgate })
            {
                Assert.That(f.World.ToggleOuvrants(), Is.True);
                Step(f, 120);
                Assert.That(f.Part.HingeAngle, Is.EqualTo(f.Part.HingeMaxAngle).Within(0.005f));
                Assert.That(f.Part.IsDetached, Is.False);
            }
        }

        [Test]
        public void PassiveCrashHinge_CannotBeDrivenInteractively()
        {
            Fixture f = Build("Door");
            // Seuil de crash : 3 attaches de serrure rompues.
            f.World.BreakBeam(f.Attaches[2]);
            f.World.BreakBeam(f.Attaches[3]);
            f.World.BreakBeam(f.Attaches[4]);
            f.World.Step(1f / 60f);
            Assert.That(f.Part.IsHinged, Is.True);
            Assert.That(f.Part.IsUserControlled, Is.False);

            Assert.That(f.World.ToggleOuvrants(), Is.False);
            Assert.That(f.Part.IsUserControlled, Is.False);
            Step(f, 30);
            Assert.That(f.Part.HingeAngle, Is.EqualTo(0f), "une charnière de crash reste passive");
        }

        [Test]
        public void DamagedClosedOuvrant_CannotBeOpenedInteractively()
        {
            Fixture f = Build("Door");
            f.World.BreakBeam(f.Attaches[2]);
            Assert.That(f.World.SetOuvrantOpen(f.Part, true), Is.False,
                "un ouvrant déjà endommagé ne s'ouvre pas à la main");
            Assert.That(f.Part.IsUserControlled, Is.False);
            Assert.That(f.Part.IsHinged, Is.False);
        }

        [Test]
        public void HingeBeamBrokenWhileOpen_DetachesPartAndStopsDriving()
        {
            Fixture f = Build("Door");
            Assert.That(f.World.ToggleOuvrants(), Is.True);
            Step(f, 20);
            Assert.That(f.Part.IsUserControlled, Is.True);

            f.World.BreakBeam(f.Part.HingeBeams[0]);
            int events = 0;
            f.World.PartBroken += _ => events++;
            f.World.Step(1f / 60f);

            Assert.That(f.Part.IsDetached, Is.True, "un axe cassé pendant l'ouverture détache la pièce");
            Assert.That(f.Part.IsUserControlled, Is.False);
            Assert.That(events, Is.EqualTo(1));

            float angleAfter = f.Part.HingeAngle;
            Step(f, 20);
            Assert.That(f.Part.HingeAngle, Is.EqualTo(angleAfter), "la pièce détachée ne doit plus être pilotée");
        }

        [Test]
        public void SatellitePart_FollowsOuvrantOpenAndClose()
        {
            var world = new SoftBodyWorld
            {
                Gravity = Float3.Zero,
                GroundHeight = -100f,
                Substeps = 4,
                Iterations = 4,
                ProgressiveDetachment = true,
                HingesEnabled = true,
            };
            int n0 = world.AddNode(new Float3(0f, 0f, 0f), 0f);
            int n1 = world.AddNode(new Float3(0f, 1f, 0f), 0f);
            int p0 = world.AddNode(new Float3(0.6f, 0f, 0f), 1f);
            int p1 = world.AddNode(new Float3(0.6f, 1f, 0f), 1f);
            int p2 = world.AddNode(new Float3(1.4f, 0f, 0f), 1f);
            int p3 = world.AddNode(new Float3(1.4f, 1f, 0f), 1f);
            int p4 = world.AddNode(new Float3(1.4f, 0.5f, 0.2f), 1f);
            int p5 = world.AddNode(new Float3(0.6f, 0.5f, 0.2f), 1f);
            int m0 = world.AddNode(new Float3(0.55f, 0.75f, 0.35f), 0.5f);
            int m1 = world.AddNode(new Float3(0.85f, 0.75f, 0.35f), 0.5f);

            int[] doorBeams =
            {
                world.AddBeam(p0, p1), world.AddBeam(p0, p2), world.AddBeam(p1, p3),
                world.AddBeam(p2, p3), world.AddBeam(p2, p4), world.AddBeam(p3, p4),
                world.AddBeam(p0, p5), world.AddBeam(p1, p5),
            };
            int[] doorAttaches =
            {
                world.AddBeam(n0, p0, 0.6f, breakStrain: 0.4f),
                world.AddBeam(n1, p1, 0.6f, breakStrain: 0.4f),
                world.AddBeam(n0, p2, 1.4f, breakStrain: 0.4f),
                world.AddBeam(n1, p3, 1.4f, breakStrain: 0.4f),
                world.AddBeam(n0, p4, 1.5f, breakStrain: 0.4f),
                world.AddBeam(n1, p4, 1.5f, breakStrain: 0.4f),
            };
            int mirrorInternal = world.AddBeam(m0, m1);
            int[] mirrorAttaches =
            {
                world.AddBeam(p0, m0, breakStrain: 0.4f),
                world.AddBeam(p1, m1, breakStrain: 0.4f),
            };

            var door = new SoftBodyPart
            {
                Id = "door",
                Category = "Door",
                Nodes = new[] { p0, p1, p2, p3, p4, p5 },
                Beams = doorBeams,
                AttachBeams = doorAttaches,
                DetachFraction = 0.5f,
            };
            var mirror = new SoftBodyPart
            {
                Id = "mirror",
                Category = "Mirror",
                Nodes = new[] { m0, m1 },
                Beams = new[] { mirrorInternal },
                AttachBeams = mirrorAttaches,
                DetachFraction = 0.5f,
            };
            world.SetParts(new[] { door, mirror });
            world.PrepareHinges();

            Float3 mirrorStart = world.Nodes[m0].Position;
            Assert.That(world.ToggleOuvrants(), Is.True);
            for (int i = 0; i < 80; i++)
                world.Step(1f / 60f);

            Assert.That(door.IsUserControlled, Is.True);
            Assert.That(mirror.IsDetached, Is.False, "le rétroviseur doit suivre la portière");
            Assert.That(mirror.AttachBeams[0], Is.GreaterThanOrEqualTo(0));
            Assert.That(world.Beams[mirrorAttaches[0]].IsBroken, Is.False);
            Assert.That(world.Beams[mirrorAttaches[1]].IsBroken, Is.False);
            Assert.That((world.Nodes[m0].Position - mirrorStart).Magnitude, Is.GreaterThan(0.05f),
                "le satellite doit avoir tourné avec l'ouvrant");
            Assert.That(world.BrokenBeamCount, Is.EqualTo(0));

            Assert.That(world.ToggleOuvrants(), Is.True);
            for (int i = 0; i < 80; i++)
                world.Step(1f / 60f);
            Assert.That(door.IsUserControlled, Is.False);
            Assert.That(mirror.IsDetached, Is.False);
            Assert.That(world.BrokenBeamCount, Is.EqualTo(0));
            Assert.That((world.Nodes[m0].Position - mirrorStart).Magnitude, Is.LessThan(0.03f));
        }

        [Test]
        public void RepairAndPrepare_ClosesAndReenablesOuvrant()
        {
            Fixture f = Build("Door");
            Assert.That(f.World.ToggleOuvrants(), Is.True);
            Step(f, 40);
            Assert.That(f.Part.IsUserControlled, Is.True);

            // Même séquence que SoftBodyVehicle.Reset.
            f.World.RepairAllBeams();
            f.World.PrepareHinges();

            Assert.That(f.Part.IsUserControlled, Is.False);
            Assert.That(f.Part.IsHinged, Is.False);
            Assert.That(f.Part.HingeAngle, Is.EqualTo(0f));
            Assert.That(f.Part.HingeBeams.Length, Is.EqualTo(2));
            Assert.That(f.Part.HasHingeAxis, Is.True);
            for (int i = 0; i < f.Attaches.Length; i++)
                Assert.That(f.World.Beams[f.Attaches[i]].IsBroken, Is.False);

            Assert.That(f.World.ToggleOuvrants(), Is.True, "l'ouvrant doit rester pilotable après reset");
            Step(f, 80);
            Assert.That(f.Part.HingeAngle, Is.EqualTo(f.Part.HingeMaxAngle).Within(0.005f));
        }
    }
}
