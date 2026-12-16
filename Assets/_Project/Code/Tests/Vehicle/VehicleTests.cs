using System;
using System.Diagnostics;
using BeamMG.Simulation;
using BeamMG.Simulation.SoftBody;
using BeamMG.Simulation.Vehicle;
using NUnit.Framework;
using UnityEngine;

namespace BeamMG.Tests.Vehicle
{
    public sealed class VehicleTests
    {
        private static SoftBodyVehicle CreateVehicle() =>
            SoftBodyVehicle.CreatePrototype(new Float3(0f, 2f, 0f));

        private static bool AllFinite(SoftBodyVehicle vehicle)
        {
            for (int i = 0; i < vehicle.World.NodeCount; i++)
            {
                SoftBodyNode node = vehicle.World.Nodes[i];
                if (!node.Position.IsFinite || !node.Velocity.IsFinite)
                    return false;
            }

            return true;
        }

        [Test]
        public void Vehicle_SettlesOnSuspension()
        {
            SoftBodyVehicle vehicle = CreateVehicle();

            for (int i = 0; i < 180; i++)
                vehicle.Step(1f / 60f);

            Assert.That(AllFinite(vehicle), Is.True);
            Assert.That(vehicle.Center.Y, Is.InRange(0.8f, 2.2f), "hauteur de caisse incorrecte");

            for (int i = 0; i < vehicle.Wheels.Length; i++)
                Assert.That(vehicle.Wheels[i].IsGrounded, Is.True, $"roue {i} non posée");
        }

        [Test]
        public void Vehicle_SurfaceFrictionReducesBraking()
        {
            float highGrip = RemainingSpeedAfterBraking(1f);
            float lowGrip = RemainingSpeedAfterBraking(0.3f);

            Assert.That(double.IsNaN(highGrip) || double.IsNaN(lowGrip), Is.False);
            Assert.That(lowGrip, Is.GreaterThan(highGrip + 0.5f),
                "un sol à faible adhérence doit allonger le freinage");
        }

        [Test]
        public void Vehicle_BrakingDistanceOrdersBySurfaceGrip()
        {
            float asphalt = BrakingDistance(1f);
            float gravel = BrakingDistance(SurfaceFrictionGravel);
            float dirt = BrakingDistance(SurfaceFrictionDirt);
            float wet = BrakingDistance(SurfaceFrictionWet);

            // Seuil recalibré après l'ajout de la traînée aérodynamique (P2),
            // qui raccourcit davantage le freinage sur sol glissant (plus long).
            Assert.That(gravel, Is.GreaterThan(asphalt + 0.4f),
                "le gravier doit freiner plus long que l'asphalte");
            Assert.That(dirt, Is.GreaterThan(gravel),
                "la terre doit freiner plus long que le gravier");
            Assert.That(wet, Is.GreaterThan(dirt),
                "l'humide (µ le plus bas) doit freiner le plus long");
        }

        private const float SurfaceFrictionGravel = 0.72f;
        private const float SurfaceFrictionDirt = 0.62f;
        private const float SurfaceFrictionWet = 0.55f;

        private static float BrakingDistance(float surfaceFriction)
        {
            SoftBodyVehicle vehicle = CreateVehicle();
            for (int i = 0; i < 60; i++)
                vehicle.Step(1f / 60f);
            vehicle.Throttle = 1f;
            for (int i = 0; i < 180; i++)
                vehicle.Step(1f / 60f);

            vehicle.SurfaceQuery = _ => new SurfaceSample
            {
                Friction = surfaceFriction,
                RollingResistance = 1f,
            };
            vehicle.Throttle = 0f;
            vehicle.Brake = 1f;
            Float3 start = vehicle.Center;
            float distance = 0f;
            for (int i = 0; i < 600 && vehicle.Speed > 0.3f; i++)
            {
                Float3 before = vehicle.Center;
                vehicle.Step(1f / 60f);
                Float3 delta = vehicle.Center - before;
                delta.Y = 0f;
                distance += delta.Magnitude;
            }

            return distance;
        }

        [Test]
        public void Vehicle_PloughingShortensCoastDown()
        {
            float free = CoastRemainingSpeed(0f);
            float ploughed = CoastRemainingSpeed(0.9f);

            Assert.That(ploughed, Is.LessThan(free - 0.5f),
                "le labourage (terre/gravier) doit ralentir le roulage libre");
        }

        private static float CoastRemainingSpeed(float ploughing)
        {
            SoftBodyVehicle vehicle = CreateVehicle();

            for (int i = 0; i < 60; i++)
                vehicle.Step(1f / 60f);
            vehicle.Throttle = 1f;
            for (int i = 0; i < 270; i++)
                vehicle.Step(1f / 60f);

            // Le labourage n'est appliqué qu'en roulage libre pour isoler son
            // effet (même vitesse initiale dans les deux cas).
            vehicle.SurfaceQuery = _ => new SurfaceSample
            {
                Friction = 1f,
                RollingResistance = 1f,
                Ploughing = ploughing,
            };
            vehicle.Throttle = 0f;
            vehicle.Brake = 0f;
            for (int i = 0; i < 240; i++)
                vehicle.Step(1f / 60f);

            return vehicle.Speed;
        }

        private static float RemainingSpeedAfterBraking(float surfaceFriction)
        {
            SoftBodyVehicle vehicle = CreateVehicle();

            for (int i = 0; i < 60; i++)
                vehicle.Step(1f / 60f);
            vehicle.Throttle = 1f;
            for (int i = 0; i < 180; i++)
                vehicle.Step(1f / 60f);

            // Le sol n'est appliqué qu'au freinage : on isole ainsi l'effet de
            // l'adhérence sur la distance d'arrêt.
            vehicle.SurfaceQuery = _ => new SurfaceSample
            {
                Friction = surfaceFriction,
                RollingResistance = 1f,
            };
            vehicle.Throttle = 0f;
            vehicle.Brake = 1f;
            for (int i = 0; i < 45; i++)
                vehicle.Step(1f / 60f);

            return vehicle.Speed;
        }

        [Test]
        public void Vehicle_Accelerates()
        {
            SoftBodyVehicle vehicle = CreateVehicle();

            for (int i = 0; i < 60; i++)
                vehicle.Step(1f / 60f);

            vehicle.Throttle = 1f;
            for (int i = 0; i < 180; i++)
                vehicle.Step(1f / 60f);

            Assert.That(AllFinite(vehicle), Is.True);
            Assert.That(vehicle.Speed, Is.GreaterThan(5f), "le véhicule n'accélère pas");
        }

        [Test]
        public void Vehicle_Brakes()
        {
            SoftBodyVehicle vehicle = CreateVehicle();

            for (int i = 0; i < 60; i++)
                vehicle.Step(1f / 60f);

            vehicle.Throttle = 1f;
            for (int i = 0; i < 120; i++)
                vehicle.Step(1f / 60f);

            float speedBefore = vehicle.Speed;
            Assert.That(speedBefore, Is.GreaterThan(3f));

            vehicle.Throttle = 0f;
            vehicle.Brake = 1f;
            for (int i = 0; i < 120; i++)
                vehicle.Step(1f / 60f);

            Assert.That(AllFinite(vehicle), Is.True);
            Assert.That(vehicle.Speed, Is.LessThan(speedBefore * 0.6f), "le freinage est insuffisant");
        }

        [Test]
        public void Vehicle_WheelsFollowGroundSpeed()
        {
            SoftBodyVehicle vehicle = CreateVehicle();

            for (int i = 0; i < 60; i++)
                vehicle.Step(1f / 60f);

            vehicle.Throttle = 1f;
            for (int i = 0; i < 180; i++)
                vehicle.Step(1f / 60f);

            Assert.That(vehicle.Speed, Is.GreaterThan(5f));

            for (int i = 0; i < vehicle.Wheels.Length; i++)
            {
                Wheel wheel = vehicle.Wheels[i];
                if (!wheel.IsGrounded)
                    continue;

                Assert.That(MathF.Abs(wheel.SlipRatio), Is.LessThan(0.35f),
                    $"roue {i} : glissement longitudinal excessif ({wheel.SlipRatio:0.00})");
            }
        }

        [Test]
        public void Vehicle_BrakesWithoutLockingWheels()
        {
            SoftBodyVehicle vehicle = CreateVehicle();

            for (int i = 0; i < 60; i++)
                vehicle.Step(1f / 60f);

            vehicle.Throttle = 1f;
            for (int i = 0; i < 120; i++)
                vehicle.Step(1f / 60f);

            float speedBefore = vehicle.Speed;
            vehicle.Throttle = 0f;
            vehicle.Brake = 1f;

            // 0,33 s de freinage : l'ABS doit garder les roues dans la zone
            // de glissement, pas les bloquer.
            for (int i = 0; i < 20; i++)
                vehicle.Step(1f / 60f);

            Assert.That(vehicle.Speed, Is.LessThan(speedBefore * 0.9f),
                "le freinage ne ralentit pas le véhicule");
            Assert.That(MathF.Abs(vehicle.Forward.X), Is.LessThan(0.2f),
                "le véhicule part en tête-à-queue au freinage");

            for (int i = 0; i < vehicle.Wheels.Length; i++)
            {
                Wheel wheel = vehicle.Wheels[i];
                if (!wheel.IsGrounded)
                    continue;

                Assert.That(MathF.Abs(wheel.SlipRatio), Is.LessThan(0.9f),
                    $"roue {i} bloquée malgré l'ABS ({wheel.SlipRatio:0.00})");
            }
        }

        [Test]
        public void Vehicle_HandbrakeSlowsAndLocksRearWheels()
        {
            SoftBodyVehicle vehicle = CreateVehicle();

            for (int i = 0; i < 60; i++)
                vehicle.Step(1f / 60f);

            vehicle.Throttle = 1f;
            for (int i = 0; i < 180; i++)
                vehicle.Step(1f / 60f);

            float speedBefore = vehicle.Speed;
            Assert.That(speedBefore, Is.GreaterThan(5f));

            vehicle.Throttle = 0f;
            vehicle.Brake = 0f;
            vehicle.Handbrake = 1f;

            for (int i = 0; i < 45; i++)
                vehicle.Step(1f / 60f);

            Assert.That(AllFinite(vehicle), Is.True);
            Assert.That(vehicle.Speed, Is.LessThan(speedBefore * 0.9f),
                "le frein à main ne ralentit pas le véhicule");

            int slidingRear = 0;
            for (int i = 0; i < vehicle.Wheels.Length; i++)
            {
                Wheel wheel = vehicle.Wheels[i];
                if (!wheel.IsFront && wheel.IsGrounded &&
                    MathF.Abs(wheel.SlipRatio) > 0.25f)
                    slidingRear++;
            }

            Assert.That(slidingRear, Is.GreaterThanOrEqualTo(1),
                "les roues arrière ne se bloquent pas au frein à main");
        }

        [Test]
        public void Vehicle_HandbrakeResetsWithVehicle()
        {
            SoftBodyVehicle vehicle = CreateVehicle();
            vehicle.Handbrake = 1f;
            vehicle.Reset(new Float3(0f, 2f, 0f));
            Assert.That(vehicle.Handbrake, Is.EqualTo(0f));
        }

        [Test]
        public void Vehicle_Steers()
        {
            SoftBodyVehicle vehicle = CreateVehicle();

            for (int i = 0; i < 60; i++)
                vehicle.Step(1f / 60f);

            vehicle.Throttle = 0.4f;
            vehicle.Steering = 1f;
            for (int i = 0; i < 120; i++)
                vehicle.Step(1f / 60f);

            Assert.That(AllFinite(vehicle), Is.True);
            Assert.That(MathF.Abs(vehicle.Forward.X), Is.GreaterThan(0.05f),
                "le véhicule ne tourne pas");
        }

        [Test]
        public void Vehicle_IsStableWhileDriving()
        {
            SoftBodyVehicle vehicle = CreateVehicle();

            for (int i = 0; i < 600; i++)
            {
                vehicle.Throttle = 0.5f;
                vehicle.Steering = MathF.Sin(i * 0.02f);
                vehicle.Step(1f / 60f);
            }

            Assert.That(AllFinite(vehicle), Is.True);
            Assert.That(vehicle.Center.Magnitude, Is.LessThan(1000f));
        }

        [Test]
        public void Vehicle_ResetRestoresSpawn()
        {
            SoftBodyVehicle vehicle = CreateVehicle();

            for (int i = 0; i < 60; i++)
                vehicle.Step(1f / 60f);

            vehicle.Throttle = 1f;
            for (int i = 0; i < 60; i++)
                vehicle.Step(1f / 60f);

            vehicle.Reset(new Float3(0f, 2f, 0f));

            Assert.That(vehicle.Center.X, Is.EqualTo(0f).Within(0.1f));
            Assert.That(vehicle.Center.Y, Is.EqualTo(2f).Within(0.1f));
            Assert.That(vehicle.Center.Z, Is.EqualTo(0f).Within(0.1f));
            Assert.That(Mathf.Abs(vehicle.Speed), Is.LessThan(0.1f));
        }

        [Test]
        public void Vehicle_AxesAreRightHanded()
        {
            SoftBodyVehicle vehicle = CreateVehicle();

            Assert.That(vehicle.Forward.Z, Is.GreaterThan(0.9f), "forward incorrect");
            Assert.That(vehicle.Right.X, Is.GreaterThan(0.9f), "right incorrect");
            Assert.That(vehicle.Up.Y, Is.GreaterThan(0.9f), "up incorrect");
        }

        [Test]
        public void Vehicle_WheelsSampleStaticBoxSupport()
        {
            SoftBodyVehicle vehicle = CreateVehicle();

            vehicle.World.AddStaticBox(
                new Float3(0f, 0.5f, 0f),
                new Float3(4f, 0.5f, 4f),
                new Float3(1f, 0f, 0f),
                new Float3(0f, 1f, 0f),
                new Float3(0f, 0f, 1f));

            for (int i = 0; i < 180; i++)
                vehicle.Step(1f / 60f);

            Assert.That(AllFinite(vehicle), Is.True);

            for (int i = 0; i < vehicle.Wheels.Length; i++)
            {
                Wheel wheel = vehicle.Wheels[i];
                Assert.That(wheel.IsGrounded, Is.True, $"roue {i} non posée sur la boîte");
                Assert.That(wheel.WorldPosition.Y, Is.GreaterThan(0.6f),
                    $"roue {i} reste au niveau du sol");
            }

            Assert.That(vehicle.Center.Y, Is.GreaterThan(0.8f));
        }

        [Test]
        public void Vehicle_WheelsSampleStaticCylinderSupport()
        {
            SoftBodyVehicle vehicle = CreateVehicle();

            vehicle.World.AddStaticCylinder(
                new Float3(0f, 0.5f, 0f),
                4f,
                1f,
                new Float3(0f, 1f, 0f));

            for (int i = 0; i < 180; i++)
                vehicle.Step(1f / 60f);

            Assert.That(AllFinite(vehicle), Is.True);

            for (int i = 0; i < vehicle.Wheels.Length; i++)
            {
                Wheel wheel = vehicle.Wheels[i];
                Assert.That(wheel.IsGrounded, Is.True,
                    $"roue {i} non posée sur le cylindre");
                Assert.That(wheel.WorldPosition.Y, Is.GreaterThan(0.6f),
                    $"roue {i} reste au niveau du sol");
            }

            Assert.That(vehicle.Center.Y, Is.GreaterThan(0.8f));
        }

        [Test]
        public void Vehicle_IsBlockedByCylinder()
        {
            SoftBodyVehicle vehicle = CreateVehicle();

            vehicle.World.AddStaticCylinder(
                new Float3(0f, 1.5f, 6f),
                0.6f,
                3f,
                new Float3(0f, 1f, 0f));

            for (int i = 0; i < 60; i++)
                vehicle.Step(1f / 60f);

            vehicle.Throttle = 0.8f;
            for (int i = 0; i < 240; i++)
                vehicle.Step(1f / 60f);

            Assert.That(AllFinite(vehicle), Is.True);
            Assert.That(vehicle.Center.Z, Is.LessThan(6f),
                "le véhicule a traversé le poteau");
        }

        [Test]
        [Explicit("Benchmark de performance — exécution manuelle")]
        public void Benchmark_Vehicle_Managed()
        {
            SoftBodyVehicle vehicle = CreateVehicle();

            for (int i = 0; i < 30; i++)
                vehicle.Step(1f / 60f);

            vehicle.Throttle = 0.5f;

            const int frames = 120;
            var stopwatch = Stopwatch.StartNew();
            for (int i = 0; i < frames; i++)
                vehicle.Step(1f / 60f);
            stopwatch.Stop();

            double msPerFrame = stopwatch.Elapsed.TotalMilliseconds / frames;

            TestContext.WriteLine(
                $"Vehicle benchmark: nodes={vehicle.World.NodeCount}, beams={vehicle.World.BeamCount}, " +
                $"{msPerFrame:0.00} ms/frame (managed)");

            Assert.That(AllFinite(vehicle), Is.True);
            // Mesure indicative, pas un seuil bloquant en éditeur.
            TestContext.WriteLine($"Budget véhicule indicatif : {msPerFrame:0.00} ms/frame");
        }
    }
}
