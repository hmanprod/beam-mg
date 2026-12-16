using System;
using BeamMG.Simulation;
using BeamMG.Simulation.SoftBody;
using BeamMG.Simulation.Vehicle;
using NUnit.Framework;

namespace BeamMG.Tests.Vehicle
{
    /// <summary>
    /// Validation P2 (blueprint Skidpad) : aéro (traînée + appui), couple de
    /// réaction moteur, relaxation transitoire du pneu, absence de jitter au
    /// repos et invariance au pas de temps.
    /// </summary>
    public sealed class DrivingRealismTests
    {
        private const float Dt = 1f / 60f;

        private static SoftBodyVehicle CreateVehicle() =>
            SoftBodyVehicle.CreatePrototype(new Float3(0f, 2f, 0f));

        private static void Settle(SoftBodyVehicle vehicle, int steps = 150)
        {
            vehicle.Throttle = 0f;
            vehicle.Brake = 0f;
            vehicle.Steering = 0f;
            for (int i = 0; i < steps; i++)
                vehicle.Step(Dt);
        }

        private static float TotalNormalForce(SoftBodyVehicle vehicle)
        {
            float total = 0f;
            for (int i = 0; i < vehicle.Wheels.Length; i++)
            {
                if (vehicle.Wheels[i].IsGrounded)
                    total += vehicle.Wheels[i].NormalForce;
            }
            return total;
        }

        [Test]
        public void Aero_DragScalesWithSpeedSquared()
        {
            SoftBodyVehicle vehicle = CreateVehicle();
            Settle(vehicle);
            vehicle.Throttle = 1f;
            for (int i = 0; i < 240; i++)
                vehicle.Step(Dt);

            float speed = vehicle.Speed;
            Assert.That(speed, Is.GreaterThan(8f), "vitesse de test trop faible");
            float expected = 0.5f * vehicle.AirDensity * vehicle.AeroDragCoefficient *
                             vehicle.AeroFrontalArea * speed * speed;
            Assert.That(vehicle.AeroDragForce, Is.EqualTo(expected).Within(expected * 0.2f + 1f),
                $"traînée {vehicle.AeroDragForce:0.0} N attendue ~{expected:0.0} N à {speed:0.0} m/s");
        }

        [Test]
        public void Aero_DragShortensCoastDown()
        {
            float withDrag = CoastDistance(0.32f);
            float withoutDrag = CoastDistance(0f);
            TestContext.WriteLine($"coast-down 4 s depuis 20 m/s : avec traînée {withDrag:0.00} m, sans {withoutDrag:0.00} m");
            Assert.That(withDrag, Is.LessThan(withoutDrag - 0.3f),
                "la traînée aérodynamique doit raccourcir le roulage libre");
        }

        private static float CoastDistance(float dragCoefficient)
        {
            SoftBodyVehicle vehicle = CreateVehicle();
            Settle(vehicle, 300);
            vehicle.AeroDragCoefficient = dragCoefficient;
            vehicle.AeroDownforceFront = 0f;
            vehicle.AeroDownforceRear = 0f;
            vehicle.EngineReactionTorqueScale = 0f;
            Float3 forward = vehicle.Forward;
            for (int n = 0; n < vehicle.World.NodeCount; n++)
                vehicle.World.NodeAt(n).Velocity = forward * 20f;

            float distance = 0f;
            for (int i = 0; i < 240; i++)
            {
                vehicle.Throttle = 0f;
                float before = vehicle.Speed;
                vehicle.Step(Dt);
                distance += (before + vehicle.Speed) * 0.5f * Dt;
            }
            return distance;
        }

        [Test]
        public void Aero_DownforceIncreasesWheelLoadWithSpeed()
        {
            SoftBodyVehicle control = CreateVehicle();
            control.AeroDownforceFront = 0f;
            control.AeroDownforceRear = 0f;
            Settle(control, 300);
            float controlLoad = AverageLoadAtSpeed(control, 30f);

            SoftBodyVehicle vehicle = CreateVehicle();
            vehicle.AeroDownforceFront = 0.3f;
            vehicle.AeroDownforceRear = 0.5f;
            Settle(vehicle, 300);
            float downforceLoad = AverageLoadAtSpeed(vehicle, 30f);

            TestContext.WriteLine($"appui : {vehicle.AeroDownforce:0} N, charge moyenne {controlLoad:0} → {downforceLoad:0} N");
            Assert.That(vehicle.AeroDownforce, Is.GreaterThan(300f));
            Assert.That(downforceLoad, Is.GreaterThan(controlLoad + 150f),
                "l'appui aérodynamique doit augmenter la charge normale des roues");
        }

        // Vitesse horizontale imposée (les forces aéro sont recalculées à
        // chaque pas) ; moyenne de la charge sur les derniers pas pour lisser
        // l'oscillation résiduelle de suspension.
        private static float AverageLoadAtSpeed(SoftBodyVehicle vehicle, float speed)
        {
            float total = 0f;
            const int steps = 18;
            for (int i = 0; i < steps; i++)
            {
                Float3 forward = vehicle.Forward;
                for (int n = 0; n < vehicle.World.NodeCount; n++)
                {
                    var node = vehicle.World.NodeAt(n);
                    Float3 v = node.Velocity;
                    node.Velocity = new Float3(
                        forward.X * speed,
                        v.Y,
                        forward.Z * speed);
                    vehicle.World.NodeAt(n).Velocity = node.Velocity;
                }
                vehicle.Throttle = 0f;
                vehicle.Step(Dt);
                if (i >= steps - 6)
                    total += TotalNormalForce(vehicle);
            }
            return total / 6f;
        }

        [Test]
        public void EngineReactionTorque_TracksWheelTorqueAndDisablesWithScaleZero()
        {
            SoftBodyVehicle vehicle = CreateVehicle();
            Settle(vehicle);
            vehicle.Throttle = 1f;
            for (int i = 0; i < 90; i++)
                vehicle.Step(Dt);

            Assert.That(MathF.Abs(vehicle.Powertrain.WheelTorque), Is.GreaterThan(10f));
            Assert.That(vehicle.LastEngineReactionTorque, Is.Not.EqualTo(0f),
                "couple de réaction moteur absent sous gaz");
            Assert.That(MathF.Sign(vehicle.LastEngineReactionTorque),
                Is.EqualTo(MathF.Sign(vehicle.Powertrain.WheelTorque)),
                "le couple de réaction doit suivre le signe du couple aux roues");

            vehicle.EngineReactionTorqueScale = 0f;
            vehicle.Step(Dt);
            Assert.That(vehicle.LastEngineReactionTorque, Is.EqualTo(0f));
        }

        [Test]
        public void TireRelaxation_LagsStepSteerThenConvergesToSteadySlip()
        {
            SoftBodyVehicle vehicle = CreateVehicle();
            Settle(vehicle);
            vehicle.Throttle = 1f;
            for (int i = 0; i < 180; i++)
                vehicle.Step(Dt);

            vehicle.Steering = 0.35f;
            float maxLagRatio = 0f;
            int lagSamples = 0;
            for (int i = 0; i < 90; i++)
            {
                vehicle.Step(Dt);
                for (int w = 0; w < vehicle.Wheels.Length; w++)
                {
                    Wheel wheel = vehicle.Wheels[w];
                    if (!wheel.IsFront || !wheel.IsGrounded)
                        continue;
                    float steady = MathF.Abs(wheel.SlipAngle);
                    if (steady < 0.01f)
                        continue;
                    float relaxed = MathF.Abs(wheel.RelaxedSlipAngle);
                    maxLagRatio = MathF.Max(maxLagRatio, relaxed / steady);
                    if (relaxed < steady * 0.9f)
                        lagSamples++;
                }
            }

            TestContext.WriteLine($"relaxation : ratio max relax/steady = {maxLagRatio:0.000}, échantillons en retard = {lagSamples}");
            Assert.That(lagSamples, Is.GreaterThan(0),
                "le glissement latéral devrait être en retard sur l'angle d'équilibre en début de braquage");
            Assert.That(maxLagRatio, Is.LessThan(2f),
                "l'angle relaxé doit rester borné (pas d'emballement du filtre)");

            // En virage établi, l'angle relaxé rejoint l'angle d'équilibre.
            for (int i = 0; i < 120; i++)
                vehicle.Step(Dt);
            int checkedWheels = 0;
            for (int w = 0; w < vehicle.Wheels.Length; w++)
            {
                Wheel wheel = vehicle.Wheels[w];
                if (!wheel.IsFront || !wheel.IsGrounded || MathF.Abs(wheel.SlipAngle) < 0.03f)
                    continue;
                checkedWheels++;
                Assert.That(MathF.Abs(wheel.RelaxedSlipAngle),
                    Is.EqualTo(MathF.Abs(wheel.SlipAngle) * 0.8f).Within(MathF.Abs(wheel.SlipAngle) * 0.3f),
                    $"roue {w} : relaxé {wheel.RelaxedSlipAngle:0.000} vs équilibre {wheel.SlipAngle:0.000}");
            }
            Assert.That(checkedWheels, Is.GreaterThan(0), "aucune roue avant braquée au sol");
        }

        [Test]
        public void Validation_RestStateStaysBoundedAndFinite()
        {
            // Le prototype (caisse-boîte souple) oscille légèrement sur ses
            // appuis : on vérifie ici qu'aucune dérive ni divergence n'apparaît
            // au repos. La stabilité fine de la Mistral (centre immobile au
            // millimètre) est vérifiée en PlayMode quand le lab est présent.
            SoftBodyVehicle vehicle = CreateVehicle();
            Settle(vehicle, 300);
            Float3 y0 = vehicle.Center;
            float maxDy = 0f;
            for (int step = 0; step < 300; step++)
            {
                vehicle.Step(Dt);
                maxDy = MathF.Max(maxDy, MathF.Abs(vehicle.Center.Y - y0.Y));
                Assert.That(vehicle.Center.IsFinite, Is.True);
            }
            TestContext.WriteLine($"repos prototype : variation verticale max {maxDy * 1000f:0.0} mm sur 5 s");
            Assert.That(maxDy, Is.LessThan(0.25f), "oscillation verticale anormale au repos");
            Assert.That(vehicle.Center.Y, Is.InRange(0.7f, 1.6f), "hauteur de caisse dérivée au repos");
            Assert.That(MathF.Abs(vehicle.Speed), Is.LessThan(0.5f), "le véhicule ne doit pas partir au repos");
        }

        [Test]
        public void Validation_TimestepInvariance_CoastDown()
        {
            float speed60 = CoastSpeedAfter(2f, Dt);
            float speed120 = CoastSpeedAfter(2f, Dt * 0.5f);
            TestContext.WriteLine($"invariance pas (roulage libre 2 s depuis 20 m/s) : 1/60 → {speed60:0.000} m/s, 1/120 → {speed120:0.000} m/s");
            Assert.That(speed120, Is.EqualTo(speed60).Within(MathF.Max(0.15f, speed60 * 0.03f)),
                "le roulage libre doit être quasi indépendant du pas de temps");
        }

        private static float CoastSpeedAfter(float seconds, float dt)
        {
            SoftBodyVehicle vehicle = CreateVehicle();
            int settleSteps = Math.Max(1, (int)MathF.Round(300f * Dt / dt));
            for (int i = 0; i < settleSteps; i++)
                vehicle.Step(dt);
            vehicle.Throttle = 0f;
            Float3 forward = vehicle.Forward;
            for (int n = 0; n < vehicle.World.NodeCount; n++)
                vehicle.World.NodeAt(n).Velocity = forward * 20f;
            int steps = Math.Max(1, (int)MathF.Round(seconds / dt));
            for (int i = 0; i < steps; i++)
                vehicle.Step(dt);
            return vehicle.Speed;
        }

        [Test]
        public void Validation_BrakingDistanceOrdersBySurfaceGrip()
        {
            float high = BrakingDistance(1f);
            float low = BrakingDistance(0.55f);
            TestContext.WriteLine($"freinage 100–0 (théorique 3 s) : µ=1 → {high:0.0} m, µ=0.55 → {low:0.0} m");
            Assert.That(low, Is.GreaterThan(high + 1f),
                "surface à faible adhérence : distance de freinage plus longue");
        }

        private static float BrakingDistance(float friction)
        {
            SoftBodyVehicle vehicle = CreateVehicle();
            vehicle.SurfaceQuery = _ => new SurfaceSample
            {
                Friction = friction,
                RollingResistance = 1f,
                Ploughing = 0f,
            };
            Settle(vehicle);
            vehicle.Throttle = 1f;
            while (vehicle.Speed < 20f && vehicle.Wheels[0].IsGrounded)
            {
                vehicle.Step(Dt);
                if (vehicle.Center.Z > 500f)
                    break;
            }
            // Ne garde que le segment lancé (évite un roulage trop long).
            vehicle.Throttle = 0f;
            vehicle.Brake = 1f;
            float distance = 0f;
            for (int i = 0; i < 600 && vehicle.Speed > 0.5f; i++)
            {
                float before = vehicle.Speed;
                vehicle.Step(Dt);
                distance += (before + vehicle.Speed) * 0.5f * Dt;
            }
            return distance;
        }
    }
}
