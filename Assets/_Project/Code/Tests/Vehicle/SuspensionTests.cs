using System;
using BeamMG.Simulation;
using BeamMG.Simulation.Vehicle;
using NUnit.Framework;

namespace BeamMG.Tests.Vehicle
{
    public sealed class SuspensionTests
    {
        private static SoftBodyVehicle CreateVehicle()
        {
            var vehicle = SoftBodyVehicle.CreatePrototype(new Float3(0f, 2f, 0f));
            for (int i = 0; i < 120; i++)
                vehicle.Step(1f / 60f);
            return vehicle;
        }

        private static int FindWheel(SoftBodyVehicle vehicle, bool front, bool left)
        {
            for (int i = 0; i < vehicle.Wheels.Length; i++)
            {
                Wheel wheel = vehicle.Wheels[i];
                if (wheel.IsFront == front && wheel.IsLeft == left)
                    return i;
            }
            return -1;
        }

        [Test]
        public void Steering_AckermannTurnsInnerWheelMore()
        {
            SoftBodyVehicle vehicle = CreateVehicle();
            int frontLeft = FindWheel(vehicle, true, true);
            int frontRight = FindWheel(vehicle, true, false);
            int rearLeft = FindWheel(vehicle, false, true);

            vehicle.Steering = 1f;
            vehicle.Step(1f / 60f);

            float rightAngle = vehicle.Wheels[frontRight].SteerAngle;
            float leftAngle = vehicle.Wheels[frontLeft].SteerAngle;
            Assert.That(rightAngle, Is.GreaterThan(leftAngle),
                "en virage à droite, la roue avant droite (intérieure) doit braquer plus");
            Assert.That(leftAngle, Is.GreaterThan(0f));
            Assert.That(MathF.Abs(vehicle.Wheels[rearLeft].SteerAngle), Is.LessThan(1e-4f),
                "les roues arrière ne doivent pas braquer");

            vehicle.Steering = -1f;
            vehicle.Step(1f / 60f);

            Assert.That(vehicle.Wheels[frontLeft].SteerAngle,
                Is.LessThan(vehicle.Wheels[frontRight].SteerAngle),
                "en virage à gauche, la roue avant gauche (intérieure) doit braquer plus");
            Assert.That(vehicle.Wheels[frontLeft].SteerAngle, Is.LessThan(0f));
        }

        [Test]
        public void Steering_ToeInPointsFrontWheelsTowardCenter()
        {
            SoftBodyVehicle vehicle = SoftBodyVehicle.CreatePrototype(new Float3(0f, 2f, 0f));
            int frontLeft = FindWheel(vehicle, true, true);
            int frontRight = FindWheel(vehicle, true, false);
            for (int i = 0; i < vehicle.Wheels.Length; i++)
                vehicle.Wheels[i].Toe = 0.03f;

            for (int i = 0; i < 90; i++)
                vehicle.Step(1f / 60f);

            // Roue gauche pincée vers la droite (X > 0), roue droite vers la gauche (X < 0).
            Assert.That(vehicle.Wheels[frontLeft].WorldForward.X, Is.GreaterThan(0.01f),
                "la roue avant gauche ne pince pas vers le centre");
            Assert.That(vehicle.Wheels[frontRight].WorldForward.X, Is.LessThan(-0.01f),
                "la roue avant droite ne pince pas vers le centre");
        }

        [Test]
        public void Suspension_AntiRollReducesCompressionDifference()
        {
            float MaxFrontDifference(float antiRoll)
            {
                var vehicle = SoftBodyVehicle.CreatePrototype(new Float3(0f, 2f, 0f));
                vehicle.AntiRollFront = antiRoll;
                vehicle.AntiRollRear = antiRoll * 0.7f;

                for (int i = 0; i < 90; i++)
                    vehicle.Step(1f / 60f);

                int frontLeft = FindWheel(vehicle, true, true);
                int frontRight = FindWheel(vehicle, true, false);

                vehicle.Throttle = 0.5f;
                vehicle.Steering = 0.8f;
                float maxDifference = 0f;
                for (int i = 0; i < 180; i++)
                {
                    vehicle.Step(1f / 60f);
                    float difference = MathF.Abs(
                        vehicle.Wheels[frontLeft].Compression -
                        vehicle.Wheels[frontRight].Compression);
                    maxDifference = MathF.Max(maxDifference, difference);
                }

                return maxDifference;
            }

            float withoutBar = MaxFrontDifference(0f);
            float withBar = MaxFrontDifference(60000f);

            Assert.That(withoutBar, Is.GreaterThan(0.005f),
                "le scénario de virage ne produit pas de roulis mesurable");
            Assert.That(withBar, Is.LessThan(withoutBar * 0.7f),
                "la barre anti-roulis ne réduit pas le roulis");
        }

        [Test]
        public void Braking_BiasDistributesBrakingBetweenAxles()
        {
            float FrontSlip(float bias, bool measureFront)
            {
                var vehicle = SoftBodyVehicle.CreatePrototype(new Float3(0f, 2f, 0f));
                for (int i = 0; i < 60; i++)
                    vehicle.Step(1f / 60f);

                vehicle.Throttle = 1f;
                for (int i = 0; i < 120; i++)
                    vehicle.Step(1f / 60f);

                vehicle.Throttle = 0f;
                vehicle.Brake = 1f;
                vehicle.BrakeBiasFront = bias;
                for (int i = 0; i < 10; i++)
                    vehicle.Step(1f / 60f);

                float maxSlip = 0f;
                for (int i = 0; i < vehicle.Wheels.Length; i++)
                {
                    Wheel wheel = vehicle.Wheels[i];
                    if (wheel.IsFront == measureFront)
                        maxSlip = MathF.Max(maxSlip, MathF.Abs(wheel.SlipRatio));
                }

                return maxSlip;
            }

            float frontWithRearBias = FrontSlip(0f, true);
            float rearWithRearBias = FrontSlip(0f, false);
            float frontWithFrontBias = FrontSlip(1f, true);
            float rearWithFrontBias = FrontSlip(1f, false);

            Assert.That(frontWithRearBias, Is.LessThan(0.05f),
                "avec un biais 100 % arrière, les roues avant ne devraient pas freiner");
            Assert.That(rearWithRearBias, Is.GreaterThan(0.1f),
                "avec un biais 100 % arrière, les roues arrière devraient glisser au freinage");
            Assert.That(frontWithFrontBias, Is.GreaterThan(0.1f),
                "avec un biais 100 % avant, les roues avant devraient glisser au freinage");
            Assert.That(rearWithFrontBias, Is.LessThan(0.15f),
                "avec un biais 100 % avant, les roues arrière ne devraient presque pas freiner");
        }
    }
}
