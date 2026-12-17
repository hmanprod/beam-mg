using System;
using BeamMG.Simulation;
using BeamMG.Simulation.SoftBody;
using BeamMG.Simulation.Vehicle;
using NUnit.Framework;

namespace BeamMG.Tests.Vehicle
{
    /// <summary>
    /// Validation chiffrée P2 (blueprint Skidpad) : skidpad ISO 4138 (rayon
    /// vs vitesse, gradient de sous-virage), step steer ISO 7401 (temps de
    /// réponse, dépassement) et double changement de voie inspiré ISO 3888-1
    /// (couloir, retour de cap, stabilité). Les chiffres sont journalisés.
    /// </summary>
    public sealed class DrivingStandardsTests
    {
        private const float Dt = 1f / 60f;

        private static SoftBodyVehicle CreateSettled()
        {
            SoftBodyVehicle vehicle = SoftBodyVehicle.CreatePrototype(new Float3(0f, 2f, 0f));
            for (int i = 0; i < 150; i++)
                vehicle.Step(Dt);
            return vehicle;
        }

        private static void SetSpeed(SoftBodyVehicle vehicle, float speed)
        {
            Float3 forward = vehicle.Forward;
            for (int n = 0; n < vehicle.World.NodeCount; n++)
            {
                ref SoftBodyNode node = ref vehicle.World.NodeAt(n);
                node.Velocity = new Float3(forward.X * speed, node.Velocity.Y, forward.Z * speed);
            }
            for (int w = 0; w < vehicle.Wheels.Length; w++)
            {
                Wheel wheel = vehicle.Wheels[w];
                float radius = wheel.Radius > 0f ? wheel.Radius : vehicle.WheelRadius;
                wheel.AngularVelocity = speed / radius;
            }
        }

        private static void MaintainSpeed(SoftBodyVehicle vehicle, float targetSpeed)
        {
            float speed = vehicle.Speed;
            float error = targetSpeed - speed;
            vehicle.Throttle = Math.Clamp(0.35f + error * 0.5f, 0f, 1f);
            vehicle.Brake = speed > targetSpeed + 0.3f
                ? Math.Clamp((speed - targetSpeed) * 0.5f, 0f, 1f)
                : 0f;
        }

        private static float Heading(SoftBodyVehicle vehicle) =>
            MathF.Atan2(vehicle.Forward.X, vehicle.Forward.Z);

        private static float WrapAngle(float angle)
        {
            while (angle > MathF.PI)
                angle -= 2f * MathF.PI;
            while (angle < -MathF.PI)
                angle += 2f * MathF.PI;
            return angle;
        }

        private static float SmoothStep(float t)
        {
            t = Math.Clamp(t, 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        private static float LaneTarget(float t)
        {
            if (t < 1f)
                return 0f;
            if (t < 3f)
                return 3.5f * SmoothStep((t - 1f) / 2f);
            if (t < 4f)
                return 3.5f;
            if (t < 6f)
                return 3.5f * (1f - SmoothStep((t - 4f) / 2f));
            return 0f;
        }

        [Test]
        public void Iso4138_Skidpad_RadiusGrowsWithSpeed_UndersteerGradient()
        {
            const float steer = 0.16f;
            float[] targets = { 10f, 14f, 18f, 22f };
            var radii = new float[targets.Length];
            for (int t = 0; t < targets.Length; t++)
            {
                SoftBodyVehicle vehicle = CreateSettled();
                SetSpeed(vehicle, targets[t]);
                vehicle.Steering = steer;
                float yawSum = 0f;
                float speedSum = 0f;
                int samples = 0;
                float minUp = 1f;
                for (int i = 0; i < 360; i++)
                {
                    MaintainSpeed(vehicle, targets[t]);
                    float h0 = Heading(vehicle);
                    vehicle.Step(Dt);
                    float yawRate = WrapAngle(Heading(vehicle) - h0) / Dt;
                    minUp = MathF.Min(minUp, vehicle.Up.Y);
                    if (i >= 240)
                    {
                        yawSum += yawRate;
                        speedSum += vehicle.Speed;
                        samples++;
                    }
                }
                float averageYaw = yawSum / samples;
                float averageSpeed = speedSum / samples;
                float radius = averageSpeed / MathF.Max(MathF.Abs(averageYaw), 1e-4f);
                float lateralAcceleration = averageSpeed * MathF.Abs(averageYaw);
                radii[t] = radius;
                TestContext.WriteLine(
                    $"ISO 4138 braquage {steer:0.00} : cible {targets[t]:0} m/s → " +
                    $"vitesse {averageSpeed:0.0} m/s, yaw {averageYaw:0.000} rad/s, " +
                    $"rayon {radius:0.0} m, accel latérale {lateralAcceleration:0.0} m/s², " +
                    $"Up.Y min {minUp:0.00}");

                Assert.That(vehicle.Center.IsFinite, Is.True);
                Assert.That(minUp, Is.GreaterThan(0.8f), "roulis excessif en skidpad");
                Assert.That(radius, Is.GreaterThan(5f));
                Assert.That(radius, Is.LessThan(120f));
                if (targets[t] >= 18f)
                {
                    Assert.That(lateralAcceleration, Is.GreaterThan(5f),
                        "accélération latérale trop faible en virage rapide");
                }
            }

            for (int t = 1; t < radii.Length; t++)
            {
                Assert.That(radii[t], Is.GreaterThanOrEqualTo(radii[t - 1] - 1f),
                    $"le rayon doit croître avec la vitesse (sous-virage) : {radii[t - 1]:0.0} → {radii[t]:0.0} m");
            }
            Assert.That(radii[radii.Length - 1], Is.GreaterThan(radii[0] + 10f),
                "gradient de sous-virage insuffisant entre 10 et 22 m/s");
        }

        [Test]
        public void Iso7401_StepSteer_RespondsQuicklyWithBoundedOvershoot()
        {
            const float targetSpeed = 16f;
            const float steer = 0.20f;
            SoftBodyVehicle vehicle = CreateSettled();
            SetSpeed(vehicle, targetSpeed);
            var yawRates = new System.Collections.Generic.List<float>();
            float maxYaw = 0f;
            float minUp = 1f;
            for (int i = 0; i < 240; i++)
            {
                MaintainSpeed(vehicle, targetSpeed);
                vehicle.Steering = i >= 30 ? steer : 0f;
                float h0 = Heading(vehicle);
                vehicle.Step(Dt);
                float yawRate = WrapAngle(Heading(vehicle) - h0) / Dt;
                minUp = MathF.Min(minUp, vehicle.Up.Y);
                if (i >= 30)
                {
                    yawRates.Add(yawRate);
                    if (yawRate > maxYaw)
                        maxYaw = yawRate;
                }
            }

            float steady = 0f;
            for (int i = yawRates.Count - 30; i < yawRates.Count; i++)
                steady += yawRates[i];
            steady /= 30f;
            float riseTime = -1f;
            for (int i = 0; i < yawRates.Count; i++)
            {
                if (yawRates[i] >= 0.9f * steady)
                {
                    riseTime = i * Dt;
                    break;
                }
            }
            float overshoot = (maxYaw / MathF.Max(steady, 1e-4f) - 1f) * 100f;
            TestContext.WriteLine(
                $"ISO 7401 step steer {steer:0.00} à {targetSpeed:0} m/s : " +
                $"yaw établi {steady:0.000} rad/s, max {maxYaw:0.000} rad/s, " +
                $"dépassement {overshoot:0.0} %, t90 {riseTime:0.00} s, Up.Y min {minUp:0.00}");

            Assert.That(vehicle.Center.IsFinite, Is.True);
            Assert.That(minUp, Is.GreaterThan(0.8f));
            Assert.That(steady, Is.GreaterThan(0.3f), "réponse en lacet trop faible");
            Assert.That(riseTime, Is.InRange(0.05f, 1.0f), "temps de réponse au braquage hors plage");
            Assert.That(overshoot, Is.LessThan(35f), "dépassement de lacet excessif");
        }

        [Test]
        public void Iso3888_DoubleLaneChange_StaysInCorridorAndReturns()
        {
            const float targetSpeed = 18f;
            SoftBodyVehicle vehicle = CreateSettled();
            SetSpeed(vehicle, targetSpeed);
            Float3 forward = vehicle.Forward;
            Float3 right = vehicle.Right;
            Float3 start = vehicle.Center;
            float previousHeading = Heading(vehicle);
            float maxLat = 0f;
            float maxHeading = 0f;
            float minUp = 1f;
            float minSpeed = float.MaxValue;
            float endLat = 0f;
            float endHeading = 0f;

            for (int i = 0; i < 480; i++)
            {
                float t = i * Dt;
                MaintainSpeed(vehicle, targetSpeed);
                float lat = Float3.Dot(vehicle.Center - start, right);
                float lookahead = 6f + MathF.Max(0f, vehicle.Speed) * 0.2f;
                float latFuture = LaneTarget(t + lookahead / MathF.Max(4f, vehicle.Speed));
                float desiredHeading = MathF.Atan2(latFuture - lat, lookahead);
                float heading = Heading(vehicle);
                float yawRate = WrapAngle(heading - previousHeading) / Dt;
                previousHeading = heading;
                vehicle.Steering = Math.Clamp(
                    (desiredHeading - heading) * 1.1f - yawRate * 0.18f,
                    -0.45f, 0.45f);
                vehicle.Step(Dt);

                float latNow = Float3.Dot(vehicle.Center - start, right);
                maxLat = MathF.Max(maxLat, MathF.Abs(latNow));
                maxHeading = MathF.Max(maxHeading, MathF.Abs(Heading(vehicle)));
                minUp = MathF.Min(minUp, vehicle.Up.Y);
                minSpeed = MathF.Min(minSpeed, vehicle.Speed);
                endLat = latNow;
                endHeading = Heading(vehicle);
            }

            TestContext.WriteLine(
                $"ISO 3888 double changement de voie à {targetSpeed:0} m/s : " +
                $"déport max {maxLat:0.00} m, final {endLat:0.00} m, " +
                $"cap max {maxHeading:0.00} rad, final {endHeading:0.000} rad, " +
                $"vitesse min {minSpeed:0.0} m/s, Up.Y min {minUp:0.00}");

            Assert.That(vehicle.Center.IsFinite, Is.True);
            Assert.That(minUp, Is.GreaterThan(0.8f), "roulis ou retournement pendant la manœuvre");
            Assert.That(minSpeed, Is.GreaterThan(14f), "la voiture ne doit pas s'arrêter dans le couloir");
            Assert.That(maxLat, Is.InRange(3.2f, 4.8f),
                "le déport doit rester dans le couloir du changement de voie");
            Assert.That(MathF.Abs(endLat), Is.LessThan(0.7f),
                "le véhicule doit revenir dans sa voie");
            Assert.That(MathF.Abs(endHeading), Is.LessThan(0.1f),
                "le cap doit être stabilisé en fin de manœuvre");
        }
    }
}
