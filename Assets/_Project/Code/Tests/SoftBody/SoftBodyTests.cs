using System;
using System.Diagnostics;
using BeamMG.Simulation;
using BeamMG.Simulation.Burst;
using BeamMG.Simulation.SoftBody;
using NUnit.Framework;

namespace BeamMG.Tests.SoftBody
{
    public sealed class SoftBodyTests
    {
        private static SoftBodyWorld CreateBox(Float3 center) =>
            SoftBodyBuilder.CreateBox(
                new Float3(2f, 2f, 2f),
                5, 5, 5,
                100f,
                center,
                yieldStrain: 0.5f,
                breakStrain: 10f);

        private static bool AllNodesFinite(SoftBodyWorld world)
        {
            for (int i = 0; i < world.NodeCount; i++)
            {
                SoftBodyNode node = world.Nodes[i];
                if (!node.Position.IsFinite || !node.PreviousPosition.IsFinite || !node.Velocity.IsFinite)
                    return false;
            }

            return true;
        }

        private static void LogState(SoftBodyWorld world, int frame)
        {
            Float3 center = Float3.Zero;
            float maxSpeed = 0f;
            float minY = float.MaxValue;
            float maxY = float.MinValue;

            for (int i = 0; i < world.NodeCount; i++)
            {
                SoftBodyNode node = world.Nodes[i];
                center += node.Position;
                maxSpeed = Math.Max(maxSpeed, node.Velocity.Magnitude);
                minY = Math.Min(minY, node.Position.Y);
                maxY = Math.Max(maxY, node.Position.Y);
            }

            center /= world.NodeCount;
            TestContext.WriteLine(
                $"frame={frame} com={center} maxSpeed={maxSpeed:0.00} minY={minY:0.000} maxY={maxY:0.000}");
        }

        [Test]
        public void DistanceConstraint_ConvergesToRestLength()
        {
            var world = new SoftBodyWorld
            {
                Gravity = Float3.Zero,
                Substeps = 1,
                Iterations = 16,
            };

            int a = world.AddNode(Float3.Zero, 0f);
            int b = world.AddNode(new Float3(2f, 0f, 0f), 1f);
            world.AddBeam(a, b, 1f);

            for (int i = 0; i < 60; i++)
                world.Step(1f / 60f);

            Float3 delta = world.NodeAt(b).Position - world.NodeAt(a).Position;
            Assert.That(delta.Magnitude, Is.EqualTo(1f).Within(0.02f));
        }

        [Test]
        public void Box_FallsAndRestsOnGround()
        {
            SoftBodyWorld world = CreateBox(new Float3(0f, 5f, 0f));
            world.Substeps = 8;
            world.Iterations = 6;

            for (int i = 0; i < 240; i++)
            {
                world.Step(1f / 60f);

                if (i % 60 == 0)
                    LogState(world, i);
            }

            Assert.That(AllNodesFinite(world), Is.True, "positions non finies");

            float minY = float.MaxValue;
            float maxSpeed = 0f;
            int maxIndex = -1;
            int nearGround = 0;
            for (int i = 0; i < world.NodeCount; i++)
            {
                SoftBodyNode node = world.Nodes[i];
                minY = Math.Min(minY, node.Position.Y);
                float speed = node.Velocity.Magnitude;
                if (speed > maxSpeed)
                {
                    maxSpeed = speed;
                    maxIndex = i;
                }
                if (node.Position.Y <= node.Radius + 0.02f)
                    nearGround++;
            }

            SoftBodyNode fastest = world.Nodes[maxIndex];
            TestContext.WriteLine(
                $"minY={minY:0.000} maxSpeed={maxSpeed:0.000} node={maxIndex} " +
                $"pos={fastest.Position} vel={fastest.Velocity} nearGround={nearGround}/{world.NodeCount}");

            Assert.That(minY, Is.GreaterThan(-0.1f), "le cube est passé sous le sol");
            Assert.That(maxSpeed, Is.LessThan(5f), "le cube ne se stabilise pas");
        }

        [Test]
        public void Box_IsStableOver10000Steps()
        {
            SoftBodyWorld world = SoftBodyBuilder.CreateBox(
                new Float3(4f, 4f, 4f),
                4, 4, 4,
                200f,
                new Float3(0f, 3f, 0f),
                yieldStrain: 0.05f,
                breakStrain: 10f);

            world.Substeps = 4;
            world.Iterations = 4;

            for (int i = 0; i < 10000; i++)
                world.Step(1f / 60f);

            Assert.That(AllNodesFinite(world), Is.True, "explosion numérique");

            for (int i = 0; i < world.NodeCount; i++)
            {
                Float3 position = world.Nodes[i].Position;
                Assert.That(position.Magnitude, Is.LessThan(1000f), "node parti à l'infini");
            }
        }

        [Test]
        public void Yield_ExtendsRestLength()
        {
            var world = new SoftBodyWorld
            {
                Gravity = Float3.Zero,
                Substeps = 1,
                Iterations = 0,
                PlasticCreep = 0.5f,
            };

            int a = world.AddNode(Float3.Zero, 0f);
            int b = world.AddNode(new Float3(3f, 0f, 0f), 1f);
            int beam = world.AddBeam(a, b, 1f, yieldStrain: 0.1f, breakStrain: 10f);
            world.NotifyExternalImpact(5f);

            world.Step(1f / 60f);

            Assert.That(world.BeamAt(beam).RestLength, Is.GreaterThan(1.5f));
        }

        [Test]
        public void SlowLoad_DoesNotDeformOrBreakWithoutImpact()
        {
            var world = new SoftBodyWorld
            {
                Gravity = Float3.Zero,
                Substeps = 1,
                Iterations = 0,
                PlasticCreep = 0.5f,
            };

            int a = world.AddNode(Float3.Zero, 0f);
            int b = world.AddNode(new Float3(3f, 0f, 0f), 1f);
            int beam = world.AddBeam(a, b, 1f, yieldStrain: 0.1f, breakStrain: 0.5f);

            for (int i = 0; i < 30; i++)
                world.Step(1f / 60f);

            Assert.That(world.BeamAt(beam).IsBroken, Is.False,
                "une déformation élastique sans impact ne doit pas casser le beam");
            Assert.That(world.BeamAt(beam).RestLength, Is.EqualTo(1f).Within(1e-5f),
                "une déformation élastique sans impact ne doit pas fluer");
        }

        [Test]
        public void GroundContact_NeedsHighVerticalSpeedToDamage()
        {
            // Talonnage / frottement à 5 m/s : pas de dégâts (seuil sol 7 m/s).
            var soft = new SoftBodyWorld
            {
                Gravity = Float3.Zero,
                GroundHeight = 0f,
                Substeps = 1,
                Iterations = 1,
                DamagePropagationHops = 0,
            };
            int a = soft.AddNode(new Float3(0f, 0.04f, 0f), 1f, 0.05f);
            int b = soft.AddNode(new Float3(1f, 0.04f, 0f), 1f, 0.05f);
            int beam = soft.AddBeam(a, b, 1.05f, yieldStrain: 0.01f, breakStrain: 0.04f);
            soft.NodeAt(a).Velocity = new Float3(0f, -5f, 0f);
            soft.NodeAt(b).Velocity = new Float3(0f, -5f, 0f);

            soft.Step(1f / 60f);

            Assert.That(soft.BeamAt(beam).IsBroken, Is.False,
                "un frottement/talonnage à 5 m/s ne doit pas casser la caisse");
            Assert.That(soft.BeamAt(beam).RestLength, Is.EqualTo(1.05f).Within(1e-4f),
                "aucun fluage sans impact assez violent");

            // Atterrissage violent à 8 m/s : dégâts autorisés.
            var hard = new SoftBodyWorld
            {
                Gravity = Float3.Zero,
                GroundHeight = 0f,
                Substeps = 1,
                Iterations = 1,
                DamagePropagationHops = 0,
            };
            int ha = hard.AddNode(new Float3(0f, 0.04f, 0f), 1f, 0.05f);
            int hb = hard.AddNode(new Float3(1f, 0.04f, 0f), 1f, 0.05f);
            int hbeam = hard.AddBeam(ha, hb, 1.05f, yieldStrain: 0.01f, breakStrain: 0.04f);
            hard.NodeAt(ha).Velocity = new Float3(0f, -8f, 0f);
            hard.NodeAt(hb).Velocity = new Float3(0f, -8f, 0f);

            hard.Step(1f / 60f);

            Assert.That(hard.BeamAt(hbeam).IsBroken, Is.True,
                "un atterrissage à 8 m/s doit autoriser la rupture");
        }

        [Test]
        public void NotifyExternalImpact_RespecteLeSeuilDeVitesse()
        {
            var world = new SoftBodyWorld
            {
                Gravity = Float3.Zero,
                Substeps = 1,
                Iterations = 0,
            };

            int a = world.AddNode(Float3.Zero, 0f);
            int b = world.AddNode(new Float3(10f, 0f, 0f), 1f);
            int beam = world.AddBeam(a, b, 1f, yieldStrain: 0.2f, breakStrain: 0.5f);

            world.NotifyExternalImpact(1f);
            world.Step(1f / 60f);
            Assert.That(world.BeamAt(beam).IsBroken, Is.False,
                "un impact sous le seuil ne doit pas autoriser la rupture");

            world.NotifyExternalImpact(5f);
            world.Step(1f / 60f);
            Assert.That(world.BeamAt(beam).IsBroken, Is.True,
                "un impact au-dessus du seuil doit autoriser la rupture");
        }

        [Test]
        public void NodeImpact_DamageStaysLocalizedAroundImpactedNode()
        {
            var world = new SoftBodyWorld
            {
                Gravity = Float3.Zero,
                Substeps = 1,
                Iterations = 0,
                DamagePropagationHops = 1,
            };

            // Chaîne de 4 nodes statiques : n0 (impacté) - n1 - n2 - n3.
            int n0 = world.AddNode(new Float3(0f, 0f, 0f), 0f);
            int n1 = world.AddNode(new Float3(3f, 0f, 0f), 0f);
            int n2 = world.AddNode(new Float3(4f, 0f, 0f), 0f);
            int n3 = world.AddNode(new Float3(7f, 0f, 0f), 0f);
            int near = world.AddBeam(n0, n1, 1f, yieldStrain: 0.1f, breakStrain: 0.5f);
            world.AddBeam(n1, n2, 1f, yieldStrain: 0.1f, breakStrain: 0.5f);
            int far = world.AddBeam(n2, n3, 1f, yieldStrain: 0.1f, breakStrain: 0.5f);

            world.NotifyNodeImpact(n0, 5f);
            world.Step(1f / 60f);

            Assert.That(world.BeamAt(near).IsBroken, Is.True,
                "un beam proche du node impacté doit casser");
            Assert.That(world.BeamAt(far).IsBroken, Is.False,
                "un beam éloigné de l'impact ne doit pas casser");
            Assert.That(world.BeamAt(far).RestLength, Is.EqualTo(1f).Within(1e-5f),
                "aucun fluage hors de la zone d'impact");
            Assert.That(world.LastDamageSource, Is.EqualTo(1),
                "la source du dernier dégât doit être reportée pour le HUD");
            Assert.That(world.LastDamageImpactSpeed, Is.EqualTo(5f).Within(0.01f));
            Assert.That(world.DamageEventCount, Is.GreaterThan(0));
        }

        [Test]
        public void Break_MarksBeamBroken()
        {
            var world = new SoftBodyWorld
            {
                Gravity = Float3.Zero,
                Substeps = 1,
                Iterations = 0,
            };

            int a = world.AddNode(Float3.Zero, 0f);
            int b = world.AddNode(new Float3(10f, 0f, 0f), 1f);
            int beam = world.AddBeam(a, b, 1f, yieldStrain: 0.2f, breakStrain: 0.5f);
            world.NotifyExternalImpact(5f);

            world.Step(1f / 60f);

            Assert.That(world.BeamAt(beam).IsBroken, Is.True);
        }

        [Test]
        public void Impact_DeformsOrBreaksBeams()
        {
            SoftBodyWorld world = SoftBodyBuilder.CreateBox(
                new Float3(2f, 2f, 2f),
                5, 5, 5,
                100f,
                new Float3(0f, 8f, 0f),
                yieldStrain: 0.02f,
                breakStrain: 0.4f);

            world.Substeps = 8;
            world.Iterations = 6;

            for (int i = 0; i < 180; i++)
                world.Step(1f / 60f);

            int damaged = 0;
            for (int i = 0; i < world.BeamCount; i++)
            {
                SoftBodyBeam beam = world.Beams[i];
                if (beam.IsBroken || MathF.Abs(beam.RestLength - beam.InitialRestLength) > 1e-4f)
                    damaged++;
            }

            Assert.That(damaged, Is.GreaterThan(0), "aucune déformation après impact");
        }

        [Test]
        [Explicit("Benchmark de performance — exécution manuelle")]
        public void Benchmark_200Nodes_1000Beams()
        {
            SoftBodyWorld world = SoftBodyBuilder.CreateBox(
                new Float3(4f, 1.5f, 2f),
                5, 5, 8,
                1200f,
                new Float3(0f, 2f, 0f));

            world.Substeps = 12;
            world.Iterations = 8;

            for (int i = 0; i < 10; i++)
                world.Step(1f / 60f);

            const int frames = 120;
            var stopwatch = Stopwatch.StartNew();
            for (int i = 0; i < frames; i++)
                world.Step(1f / 60f);
            stopwatch.Stop();

            double msPerFrame = stopwatch.Elapsed.TotalMilliseconds / frames;

            TestContext.WriteLine(
                $"SoftBody benchmark: nodes={world.NodeCount}, beams={world.BeamCount}, " +
                $"substeps={world.Substeps}, iterations={world.Iterations}, " +
                $"{msPerFrame:0.00} ms/frame (managed C#, sans Burst)");

            Assert.That(world.NodeCount, Is.EqualTo(200));
            Assert.That(world.BeamCount, Is.GreaterThan(1000));
            Assert.That(AllNodesFinite(world), Is.True);
            // Mesure indicative : le timing éditeur est trop variable pour un
            // seuil bloquant. Le budget go/no-go est évalué manuellement.
            TestContext.WriteLine($"Budget managé indicatif : {msPerFrame:0.00} ms/frame (cible Burst < 2 ms)");
        }
        [Test]
        [Explicit("Benchmark de performance — exécution manuelle")]
        public void Benchmark_Burst_200Nodes_1000Beams()
        {
            SoftBodyWorld world = SoftBodyBuilder.CreateBox(
                new Float3(4f, 1.5f, 2f),
                5, 5, 8,
                1200f,
                new Float3(0f, 2f, 0f));

            world.Substeps = 8;
            world.Iterations = 6;

            double msPerFrame = SoftBodyBurstRunner.Benchmark(world, 120, 1f / 60f);

            TestContext.WriteLine(
                $"SoftBody Burst benchmark: nodes={world.NodeCount}, beams={world.BeamCount}, " +
                $"substeps={world.Substeps}, iterations={world.Iterations}, " +
                $"{msPerFrame:0.00} ms/frame");

            Assert.That(AllNodesFinite(world), Is.True);
            // Mesure indicative, pas un seuil bloquant en éditeur.
            TestContext.WriteLine($"Budget Burst indicatif : {msPerFrame:0.00} ms/frame (cible < 2 ms)");
        }

        [Test]
        public void StaticBox_StopsFallingNode()
        {
            var world = new SoftBodyWorld
            {
                Gravity = new Float3(0f, -9.81f, 0f),
                Substeps = 4,
                Iterations = 8,
                GroundHeight = -10f,
            };

            world.AddStaticBox(
                new Float3(0f, 1f, 0f),
                new Float3(1f, 0.5f, 1f),
                new Float3(1f, 0f, 0f),
                new Float3(0f, 1f, 0f),
                new Float3(0f, 0f, 1f));

            int node = world.AddNode(new Float3(0f, 3f, 0f), 1f, 0.1f);

            for (int i = 0; i < 180; i++)
                world.Step(1f / 60f);

            SoftBodyNode result = world.Nodes[node];
            Assert.That(result.Position.IsFinite, Is.True);
            Assert.That(result.Position.Y, Is.GreaterThan(1.5f), "le node a traversé la boîte");
        }

        [Test]
        public void StaticBox_BlocksHorizontalNode()
        {
            var world = new SoftBodyWorld
            {
                Gravity = Float3.Zero,
                Substeps = 1,
                Iterations = 8,
                GroundHeight = -10f,
            };

            world.AddStaticBox(
                new Float3(0f, 0.5f, 0f),
                new Float3(0.5f, 0.5f, 2f),
                new Float3(1f, 0f, 0f),
                new Float3(0f, 1f, 0f),
                new Float3(0f, 0f, 1f));

            int node = world.AddNode(new Float3(-2f, 0.5f, 0f), 1f, 0.1f);
            world.NodeAt(node).Velocity = new Float3(5f, 0f, 0f);

            for (int i = 0; i < 60; i++)
                world.Step(1f / 60f);

            SoftBodyNode result = world.Nodes[node];
            Assert.That(result.Position.X, Is.LessThan(-0.55f), "le node a traversé le mur");
            Assert.That(MathF.Abs(result.Velocity.X), Is.LessThan(1f), "le mur ne freine pas");
        }

        [Test]
        public void Cylinder_StopsFallingNode()
        {
            var world = new SoftBodyWorld
            {
                Gravity = new Float3(0f, -9.81f, 0f),
                Substeps = 4,
                Iterations = 8,
                GroundHeight = -10f,
            };

            world.AddStaticCylinder(
                new Float3(0f, 1f, 0f),
                0.5f,
                2f,
                new Float3(0f, 1f, 0f));

            int node = world.AddNode(new Float3(0f, 3f, 0f), 1f, 0.1f);

            for (int i = 0; i < 180; i++)
                world.Step(1f / 60f);

            SoftBodyNode result = world.Nodes[node];
            Assert.That(result.Position.IsFinite, Is.True);
            Assert.That(result.Position.Y, Is.GreaterThan(1.9f),
                "le node a traversé le cylindre");
        }

        [Test]
        public void Cylinder_BlocksHorizontalNode()
        {
            var world = new SoftBodyWorld
            {
                Gravity = Float3.Zero,
                Substeps = 1,
                Iterations = 8,
                GroundHeight = -10f,
            };

            world.AddStaticCylinder(
                new Float3(0f, 0.5f, 0f),
                0.5f,
                2f,
                new Float3(0f, 1f, 0f));

            int node = world.AddNode(new Float3(-2f, 0.5f, 0f), 1f, 0.1f);
            world.NodeAt(node).Velocity = new Float3(5f, 0f, 0f);

            for (int i = 0; i < 60; i++)
                world.Step(1f / 60f);

            SoftBodyNode result = world.Nodes[node];
            Assert.That(result.Position.X, Is.LessThan(-0.55f),
                "le node a traversé le cylindre");
            Assert.That(MathF.Abs(result.Velocity.X), Is.LessThan(1f),
                "le cylindre ne freine pas");
        }

        [Test]
        public void Cylinder_LowPropSupportsWheelSample()
        {
            var world = new SoftBodyWorld { GroundHeight = -10f };

            world.AddStaticCylinder(
                new Float3(0f, 0.4f, 0f),
                0.55f,
                0.8f,
                new Float3(0f, 1f, 0f));

            world.TrySampleSupport(
                new Float3(0.2f, 1.2f, 0f),
                out Float3 supportPoint,
                out Float3 normal);

            Assert.That(supportPoint.Y, Is.EqualTo(0.8f).Within(0.01f),
                "la roue ne détecte pas le dessus du prop");
            Assert.That(normal.Y, Is.GreaterThan(0.9f));
        }

        [Test]
        public void StaticBox_RestitutionBouncesNode()
        {
            float BounceHeight(float restitution)
            {
                var world = new SoftBodyWorld
                {
                    Gravity = new Float3(0f, -9.81f, 0f),
                    Substeps = 4,
                    Iterations = 8,
                    GroundHeight = -10f,
                };

                world.AddStaticBox(
                    new Float3(0f, 0.5f, 0f),
                    new Float3(1f, 0.5f, 1f),
                    new Float3(1f, 0f, 0f),
                    new Float3(0f, 1f, 0f),
                    new Float3(0f, 0f, 1f),
                    0.6f,
                    restitution);

                int node = world.AddNode(new Float3(0f, 3f, 0f), 1f, 0.1f);
                int hitStep = -1;
                float maxAfter = 0f;

                for (int i = 0; i < 300; i++)
                {
                    world.Step(1f / 60f);
                    float y = world.Nodes[node].Position.Y;
                    if (hitStep < 0 && y < 1.12f)
                        hitStep = i;
                    if (hitStep >= 0 && i > hitStep + 2)
                        maxAfter = MathF.Max(maxAfter, y);
                }

                return maxAfter;
            }

            float softBounce = BounceHeight(0f);
            float hardBounce = BounceHeight(0.8f);

            Assert.That(softBounce, Is.LessThan(1.3f), "la boîte rebondit sans restitution");
            Assert.That(hardBounce, Is.GreaterThan(1.8f),
                "la restitution ne renvoie pas le node");
        }

        [Test]
        public void StaticBox_FrictionSlowsSlidingNode()
        {
            float SlideDistance(float friction)
            {
                var world = new SoftBodyWorld
                {
                    Gravity = new Float3(9.81f, 0f, 0f),
                    Substeps = 4,
                    Iterations = 8,
                    GroundHeight = -100f,
                };

                world.AddStaticBox(
                    new Float3(0.5f, 0f, 0f),
                    new Float3(0.5f, 5f, 5f),
                    new Float3(1f, 0f, 0f),
                    new Float3(0f, 1f, 0f),
                    new Float3(0f, 0f, 1f),
                    friction);

                int node = world.AddNode(new Float3(-0.6f, 0f, 0f), 1f, 0.1f);
                world.NodeAt(node).Velocity = new Float3(0f, 0f, 5f);

                for (int i = 0; i < 60; i++)
                    world.Step(1f / 60f);

                return world.Nodes[node].Position.Z;
            }

            float freeSlide = SlideDistance(0f);
            float grippedSlide = SlideDistance(1f);

            Assert.That(grippedSlide, Is.LessThan(freeSlide * 0.6f),
                "la friction ne ralentit pas le glissement contre le mur");
        }

        [Test]
        public void Node_WithoutCollisionFallsThroughGround()
        {
            var world = new SoftBodyWorld
            {
                Gravity = new Float3(0f, -9.81f, 0f),
                Substeps = 4,
                Iterations = 4,
                GroundHeight = 0f,
            };

            int ghost = world.AddNode(new Float3(0f, 2f, 0f), 1f, 0.1f, 1f, collision: false);
            int solid = world.AddNode(new Float3(1f, 2f, 0f), 1f, 0.1f, 1f, collision: true);

            for (int i = 0; i < 90; i++)
                world.Step(1f / 60f);

            Assert.That(world.Nodes[ghost].Position.Y, Is.LessThan(-1f),
                "un node collision=false ne devrait pas collisionner");
            Assert.That(world.Nodes[solid].Position.Y, Is.GreaterThan(0.05f),
                "un node collision=true est passé sous le sol");
        }

        [Test]
        public void TriangleMesh_StopsFallingNode()
        {
            var world = new SoftBodyWorld
            {
                Gravity = new Float3(0f, -9.81f, 0f),
                Substeps = 4,
                Iterations = 8,
                GroundHeight = -10f,
            };

            var vertices = new[]
            {
                new Float3(-2f, 1f, -2f),
                new Float3(2f, 1f, -2f),
                new Float3(2f, 1f, 2f),
                new Float3(-2f, 1f, 2f),
            };
            var triangles = new[] { 0, 2, 1, 0, 3, 2 };
            Assert.That(world.AddStaticTriangleMesh(vertices, triangles), Is.GreaterThanOrEqualTo(0));

            int node = world.AddNode(new Float3(0f, 3f, 0f), 1f, 0.1f);
            for (int i = 0; i < 180; i++)
                world.Step(1f / 60f);

            SoftBodyNode result = world.Nodes[node];
            Assert.That(result.Position.IsFinite, Is.True);
            Assert.That(result.Position.Y, Is.GreaterThan(1.0f),
                "le node a traversé le maillage triangulaire");
        }

        [Test]
        public void TriangleMesh_BlocksHorizontalNode()
        {
            var world = new SoftBodyWorld
            {
                Gravity = Float3.Zero,
                Substeps = 1,
                Iterations = 8,
                GroundHeight = -10f,
            };

            var vertices = new[]
            {
                new Float3(0f, 0f, -2f),
                new Float3(0f, 0f, 2f),
                new Float3(0f, 4f, 2f),
                new Float3(0f, 4f, -2f),
            };
            var triangles = new[] { 0, 1, 2, 0, 2, 3 };
            Assert.That(world.AddStaticTriangleMesh(vertices, triangles), Is.GreaterThanOrEqualTo(0));

            int node = world.AddNode(new Float3(-2f, 1f, 0f), 1f, 0.1f);
            world.NodeAt(node).Velocity = new Float3(5f, 0f, 0f);

            for (int i = 0; i < 60; i++)
                world.Step(1f / 60f);

            SoftBodyNode result = world.Nodes[node];
            Assert.That(result.Position.X, Is.LessThan(-0.05f),
                "le node a traversé le mur triangulaire");
        }

        [Test]
        public void TriangleMesh_SupportsWheelSample()
        {
            var world = new SoftBodyWorld { GroundHeight = -10f };
            var vertices = new[]
            {
                new Float3(-2f, 0.75f, -2f),
                new Float3(2f, 0.75f, -2f),
                new Float3(2f, 0.75f, 2f),
                new Float3(-2f, 0.75f, 2f),
            };
            var triangles = new[] { 0, 2, 1, 0, 3, 2 };
            world.AddStaticTriangleMesh(vertices, triangles);

            world.TrySampleSupport(new Float3(0.4f, 1.2f, -0.3f), out Float3 support, out Float3 normal);

            Assert.That(support.Y, Is.EqualTo(0.75f).Within(0.01f),
                "la roue ne détecte pas le maillage triangulaire");
            Assert.That(normal.Y, Is.GreaterThan(0.9f));
        }

        [Test]
        public void BeamBroken_EventAndCountersFire()
        {
            var world = new SoftBodyWorld
            {
                Gravity = Float3.Zero,
                Substeps = 1,
                Iterations = 0,
            };

            int a = world.AddNode(Float3.Zero, 0f);
            int b = world.AddNode(new Float3(10f, 0f, 0f), 1f);
            int beam = world.AddBeam(a, b, 1f, yieldStrain: 0.2f, breakStrain: 0.5f);
            world.NotifyExternalImpact(5f);

            int firedBeam = -1;
            int firedCount = 0;
            world.BeamBroken += index =>
            {
                firedBeam = index;
                firedCount++;
            };

            world.Step(1f / 60f);

            Assert.That(world.BeamAt(beam).IsBroken, Is.True);
            Assert.That(firedCount, Is.EqualTo(1));
            Assert.That(firedBeam, Is.EqualTo(beam));
            Assert.That(world.BrokenBeamsThisStep, Is.EqualTo(1));
            Assert.That(world.BrokenBeamCount, Is.EqualTo(1));
            Assert.That(world.LastBrokenBeamIndex, Is.EqualTo(beam));

            world.Step(1f / 60f);
            Assert.That(world.BrokenBeamsThisStep, Is.EqualTo(0));
            Assert.That(world.BrokenBeamCount, Is.EqualTo(1));
            Assert.That(firedCount, Is.EqualTo(1));
        }

        [Test]
        public void WallImpactSpeedIsReported()
        {
            var world = new SoftBodyWorld
            {
                Gravity = Float3.Zero,
                Substeps = 1,
                Iterations = 4,
                GroundHeight = -100f,
            };

            world.AddStaticBox(
                new Float3(0.5f, 0f, 0f),
                new Float3(0.5f, 5f, 5f),
                new Float3(1f, 0f, 0f),
                new Float3(0f, 1f, 0f),
                new Float3(0f, 0f, 1f));

            int node = world.AddNode(new Float3(-0.15f, 0f, 0f), 1f, 0.1f);
            world.NodeAt(node).Velocity = new Float3(5f, 0f, 0f);

            world.Step(1f / 60f);
            Assert.That(world.ImpactSpeedThisStep, Is.GreaterThan(4f),
                "la vitesse d'impact contre le mur n'est pas reportée");

            world.Step(1f / 60f);
            Assert.That(world.ImpactSpeedThisStep, Is.LessThan(0.5f),
                "la vitesse d'impact doit être réinitialisée à chaque pas");
        }

        [Test]
        public void RepairAllBeams_RestoresBrokenBeamsAndRestLength()
        {
            var world = new SoftBodyWorld { Gravity = Float3.Zero };
            int a = world.AddNode(new Float3(0f, 0f, 0f), 1f, 0.1f);
            int b = world.AddNode(new Float3(1f, 0f, 0f), 1f, 0.1f);
            int beam = world.AddBeam(a, b, 1f, yieldStrain: 0.1f, breakStrain: 0.5f);
            world.BreakBeam(beam);
            world.Beams[beam].RestLength = 1.5f;

            world.RepairAllBeams();

            Assert.That(world.Beams[beam].IsBroken, Is.False);
            Assert.That(world.Beams[beam].RestLength, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(world.BrokenBeamCount, Is.EqualTo(0));
            Assert.That(world.BrokenBeamsThisStep, Is.EqualTo(0));
        }

        [Test]
        public void ResetToRest_RestoresOriginalGeometry()
        {
            var world = new SoftBodyWorld { Gravity = Float3.Zero };
            int a = world.AddNode(new Float3(0f, 1f, 0f), 1f, 0.1f);
            int b = world.AddNode(new Float3(1f, 1f, 0f), 1f, 0.1f);
            world.NodeAt(a).Position = new Float3(0.4f, 0.7f, 0.2f);
            world.NodeAt(a).Velocity = new Float3(3f, 0f, 0f);

            world.ResetToRest();

            Assert.That(world.NodeAt(a).Position.X, Is.EqualTo(0f).Within(1e-5f));
            Assert.That(world.NodeAt(a).Position.Y, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(world.NodeAt(a).Velocity.SqrMagnitude, Is.EqualTo(0f).Within(1e-8f));

            world.Translate(new Float3(10f, 0f, -5f));
            world.ResetToRest();
            Assert.That(world.NodeAt(b).Position.X, Is.EqualTo(11f).Within(1e-5f));
            Assert.That(world.NodeAt(b).Position.Z, Is.EqualTo(-5f).Within(1e-5f));
        }

        [Test]
        public void BreakBeam_MarksBrokenAndFiresEventOnce()
        {
            var world = new SoftBodyWorld { Gravity = Float3.Zero, Substeps = 1, Iterations = 0 };
            int a = world.AddNode(Float3.Zero, 0f);
            int b = world.AddNode(new Float3(1f, 0f, 0f), 1f);
            int beam = world.AddBeam(a, b, 1f, yieldStrain: 0.5f, breakStrain: 10f);

            int fired = 0;
            world.BeamBroken += _ => fired++;

            Assert.That(world.BreakBeam(beam), Is.True);
            Assert.That(world.BreakBeam(beam), Is.False);
            Assert.That(world.BeamAt(beam).IsBroken, Is.True);
            Assert.That(fired, Is.EqualTo(1));
            Assert.That(world.BrokenBeamCount, Is.EqualTo(1));
            Assert.That(world.LastBrokenBeamIndex, Is.EqualTo(beam));
        }

        [Test]
        public void ProgressiveDetachment_BreaksRemainingBridgesAtHalf()
        {
            var world = new SoftBodyWorld { Gravity = Float3.Zero, Substeps = 1, Iterations = 0 };
            int n0 = world.AddNode(new Float3(0f, 0f, 0f), 1f);
            int n1 = world.AddNode(new Float3(1f, 0f, 0f), 1f);
            int n2 = world.AddNode(new Float3(0f, 1f, 0f), 1f);
            int p0 = world.AddNode(new Float3(3f, 0f, 0f), 1f);
            int p1 = world.AddNode(new Float3(4f, 0f, 0f), 1f);
            int p2 = world.AddNode(new Float3(3f, 1f, 0f), 1f);

            // Châssis principal et pièce : beams structurels.
            world.AddBeam(n0, n1);
            world.AddBeam(n1, n2);
            world.AddBeam(p0, p1);
            world.AddBeam(p1, p2);

            // 4 attaches cassables entre les deux.
            int[] bridges =
            {
                world.AddBeam(n0, p0, 3f, yieldStrain: 10f, breakStrain: 0.2f),
                world.AddBeam(n1, p1, 3f, yieldStrain: 10f, breakStrain: 0.2f),
                world.AddBeam(n0, p2, 3f, yieldStrain: 10f, breakStrain: 0.2f),
                world.AddBeam(n1, p0, 3f, yieldStrain: 10f, breakStrain: 0.2f),
            };

            var partition = new BeamPartition();

            // Une seule attache cassée (25 %) : la pièce reste tenue.
            world.BreakBeam(bridges[0]);
            world.Step(1f / 60f);
            Assert.That(world.Beams[bridges[1]].IsBroken, Is.False,
                "sous 50 % d'attaches rompues, la pièce doit rester attachée");
            partition.Recompute(world);
            Assert.That(partition.ComponentCount, Is.EqualTo(1));

            // Deux attaches sur quatre (50 %) : les restantes cèdent.
            world.BreakBeam(bridges[1]);
            world.Step(1f / 60f);
            Assert.That(world.Beams[bridges[2]].IsBroken, Is.True);
            Assert.That(world.Beams[bridges[3]].IsBroken, Is.True);

            partition.Recompute(world);
            Assert.That(partition.ComponentCount, Is.EqualTo(2));
            Assert.That(partition.IsMain(p0), Is.False, "la pièce doit être détachée");
            Assert.That(partition.GetComponentSize(partition.GetComponent(p0)), Is.EqualTo(3));
        }

        [Test]
        public void BeamPartition_SplitsWhenBeamBreaks()
        {
            var world = new SoftBodyWorld { Gravity = Float3.Zero, Substeps = 1, Iterations = 0 };
            int n0 = world.AddNode(new Float3(0f, 0f, 0f), 1f);
            int n1 = world.AddNode(new Float3(1f, 0f, 0f), 1f);
            int n2 = world.AddNode(new Float3(2f, 0f, 0f), 1f);
            int n3 = world.AddNode(new Float3(3f, 0f, 0f), 1f);
            world.AddBeam(n0, n1);
            int middle = world.AddBeam(n1, n2);
            world.AddBeam(n2, n3);

            var partition = new BeamPartition();
            partition.Recompute(world);
            Assert.That(partition.ComponentCount, Is.EqualTo(1));
            Assert.That(partition.IsMain(n3), Is.True);

            world.BeamAt(middle).IsBroken = true;
            partition.Recompute(world);

            Assert.That(partition.ComponentCount, Is.EqualTo(2),
                "la rupture d'un beam doit créer deux composantes");
            Assert.That(partition.IsMain(n0), Is.True);
            Assert.That(partition.IsMain(n1), Is.True);
            Assert.That(partition.IsMain(n2), Is.False);
            Assert.That(partition.IsMain(n3), Is.False);
            Assert.That(partition.GetComponent(n2), Is.EqualTo(partition.GetComponent(n3)));
            Assert.That(partition.GetComponentSize(partition.GetComponent(n2)), Is.EqualTo(2));
        }

        [Test]
        public void BeamPartition_LargestComponentIsMain()
        {
            var world = new SoftBodyWorld { Gravity = Float3.Zero, Substeps = 1, Iterations = 0 };
            int center = world.AddNode(new Float3(0f, 0f, 0f), 1f);
            int a = world.AddNode(new Float3(1f, 0f, 0f), 1f);
            int b = world.AddNode(new Float3(0f, 1f, 0f), 1f);
            int detachable = world.AddNode(new Float3(0f, -1f, 0f), 1f);
            int tail = world.AddNode(new Float3(0f, -2f, 0f), 1f);
            world.AddBeam(center, a);
            world.AddBeam(center, b);
            int link = world.AddBeam(center, detachable);
            world.AddBeam(detachable, tail);

            world.BeamAt(link).IsBroken = true;
            var partition = new BeamPartition();
            partition.Recompute(world);

            Assert.That(partition.ComponentCount, Is.EqualTo(2));
            Assert.That(partition.IsMain(center), Is.True);
            Assert.That(partition.IsMain(a), Is.True);
            Assert.That(partition.IsMain(b), Is.True);
            Assert.That(partition.IsMain(detachable), Is.False);
            Assert.That(partition.IsMain(tail), Is.False);
            Assert.That(partition.GetComponentSize(partition.MainComponent), Is.EqualTo(3));
        }
    }
}
