using System;
using BeamMG.Simulation;
using BeamMG.Simulation.Vehicle;
using NUnit.Framework;

namespace BeamMG.Tests.Vehicle
{
    public sealed class DifferentialTests
    {
        private static int FindDrivenLeft(SoftBodyVehicle vehicle)
        {
            for (int i = 0; i < vehicle.Wheels.Length; i++)
            {
                if (vehicle.Wheels[i].IsDriven && vehicle.Wheels[i].IsLeft)
                    return i;
            }
            return -1;
        }

        private static int FindDrivenRight(SoftBodyVehicle vehicle)
        {
            for (int i = 0; i < vehicle.Wheels.Length; i++)
            {
                if (vehicle.Wheels[i].IsDriven && !vehicle.Wheels[i].IsLeft)
                    return i;
            }
            return -1;
        }

        private static SoftBodyVehicle AcceleratingVehicle()
        {
            var vehicle = SoftBodyVehicle.CreatePrototype(new Float3(0f, 2f, 0f));
            for (int i = 0; i < 120; i++)
                vehicle.Step(1f / 60f);

            vehicle.Throttle = 1f;
            for (int i = 0; i < 90; i++)
                vehicle.Step(1f / 60f);

            return vehicle;
        }

        [Test]
        public void Differential_OpenSplitsTorqueEqually()
        {
            SoftBodyVehicle vehicle = AcceleratingVehicle();
            int left = FindDrivenLeft(vehicle);
            int right = FindDrivenRight(vehicle);

            vehicle.Wheels[left].AngularVelocity += 10f;
            vehicle.Wheels[right].AngularVelocity -= 10f;
            vehicle.Step(1f / 60f);

            Assert.That(vehicle.Powertrain.WheelTorque, Is.GreaterThan(100f));
            Assert.That(vehicle.DifferentialLockTorque, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(vehicle.Wheels[left].DriveTorque,
                Is.EqualTo(vehicle.Wheels[right].DriveTorque).Within(0.5f),
                "un différentiel ouvert doit répartir le couple également");
        }

        [Test]
        public void Differential_LsdTransfersTorqueFromFasterToSlowerWheel()
        {
            SoftBodyVehicle vehicle = AcceleratingVehicle();
            vehicle.LsdSpeedStiffness = 100f;
            vehicle.LsdMaxLockTorque = 500f;

            int left = FindDrivenLeft(vehicle);
            int right = FindDrivenRight(vehicle);
            vehicle.Wheels[left].AngularVelocity += 10f;
            vehicle.Wheels[right].AngularVelocity -= 10f;
            float totalBefore = vehicle.Powertrain.WheelTorque;

            vehicle.Step(1f / 60f);

            float leftTorque = vehicle.Wheels[left].DriveTorque;
            float rightTorque = vehicle.Wheels[right].DriveTorque;
            float totalAfter = leftTorque + rightTorque;

            Assert.That(vehicle.DifferentialLockTorque, Is.GreaterThan(100f),
                "le LSD n'applique aucun couple de blocage");
            Assert.That(leftTorque, Is.LessThan(rightTorque),
                "la roue rapide (gauche) doit recevoir moins de couple que la roue lente");
            Assert.That(totalAfter, Is.EqualTo(vehicle.Powertrain.WheelTorque).Within(1f),
                "le LSD ne doit pas changer le couple total à l'essieu");
            Assert.That(vehicle.DifferentialLockTorque, Is.LessThanOrEqualTo(vehicle.LsdMaxLockTorque + 1e-3f));
        }

        [Test]
        public void Differential_LsdTorqueSensitiveBlocage()
        {
            SoftBodyVehicle vehicle = AcceleratingVehicle();
            vehicle.LsdTorqueRatio = 0.2f;
            vehicle.LsdDecelFactor = 1f;
            vehicle.LsdMaxLockTorque = 500f;

            int left = FindDrivenLeft(vehicle);
            int right = FindDrivenRight(vehicle);
            vehicle.Wheels[left].AngularVelocity += 0.2f;
            vehicle.Wheels[right].AngularVelocity -= 0.2f;

            vehicle.Step(1f / 60f);

            Assert.That(vehicle.DifferentialLockTorque, Is.GreaterThan(10f),
                "la composante couple du LSD ne se déclenche pas");
            Assert.That(vehicle.Wheels[left].DriveTorque,
                Is.LessThan(vehicle.Wheels[right].DriveTorque));
        }

        [Test]
        public void Differential_ResetClearsTorques()
        {
            SoftBodyVehicle vehicle = AcceleratingVehicle();
            vehicle.LsdSpeedStiffness = 100f;
            int left = FindDrivenLeft(vehicle);
            int right = FindDrivenRight(vehicle);
            vehicle.Wheels[left].AngularVelocity += 10f;
            vehicle.Wheels[right].AngularVelocity -= 10f;
            vehicle.Step(1f / 60f);
            Assert.That(vehicle.DifferentialLockTorque, Is.GreaterThan(0f));

            vehicle.Reset(new Float3(0f, 2f, 0f));

            Assert.That(vehicle.DifferentialLockTorque, Is.EqualTo(0f));
            for (int i = 0; i < vehicle.Wheels.Length; i++)
                Assert.That(vehicle.Wheels[i].DriveTorque, Is.EqualTo(0f));
        }
    }
}
