using System;
using BeamMG.Simulation;
using BeamMG.Simulation.Vehicle;
using NUnit.Framework;

namespace BeamMG.Tests.Vehicle
{
    /// <summary>
    /// 2C : une roue ne s'arrache que sur un impact localisé réel (mur ou sol
    /// à haute vitesse) ; le roulage, le frein à main, le tête-à-queue et les
    /// créneaux ne détachent jamais de roue. Reset restaure les roues.
    /// </summary>
    public sealed class WheelDamageTests
    {
        private const float Dt = 1f / 60f;

        private static SoftBodyVehicle CreateSettled()
        {
            SoftBodyVehicle vehicle = SoftBodyVehicle.CreatePrototype(new Float3(0f, 2f, 0f));
            for (int i = 0; i < 150; i++)
                vehicle.Step(Dt);
            return vehicle;
        }

        private static int NearestNodeTo(SoftBodyVehicle vehicle, Float3 point)
        {
            int best = 0;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < vehicle.World.NodeCount; i++)
            {
                float distance = (vehicle.World.Nodes[i].Position - point).SqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = i;
                }
            }
            return best;
        }

        [Test]
        public void Wheel_DetachesOnLocalizedHighSpeedWallImpact()
        {
            SoftBodyVehicle vehicle = CreateSettled();
            int node = NearestNodeTo(vehicle, vehicle.Wheels[0].WorldPosition);
            vehicle.World.NotifyNodeImpact(node, 15f, 1);
            vehicle.Step(Dt);

            Assert.That(vehicle.Wheels[0].IsDetached, Is.True, "la roue proche de l'impact doit être arrachée");
            Assert.That(vehicle.DetachedWheelCount, Is.EqualTo(1));
            Assert.That(vehicle.Wheels[1].IsDetached, Is.False, "l'autre roue avant est trop loin de l'impact");
            Assert.That(vehicle.Wheels[0].IsGrounded, Is.False);
            Assert.That(vehicle.Wheels[0].NormalForce, Is.EqualTo(0f));
        }

        [Test]
        public void Wheel_DoesNotDetachBelowImpactThreshold()
        {
            SoftBodyVehicle vehicle = CreateSettled();
            int node = NearestNodeTo(vehicle, vehicle.Wheels[0].WorldPosition);
            // 6 m/s : impact réel mais modéré (25 km/h), la roue doit tenir.
            vehicle.World.NotifyNodeImpact(node, 6f, 1);
            vehicle.Step(Dt);

            Assert.That(vehicle.DetachedWheelCount, Is.EqualTo(0));
            Assert.That(vehicle.Wheels[0].IsDetached, Is.False);
        }

        [Test]
        public void Wheel_DetachedEventFiresOnceWithWheelIndex()
        {
            SoftBodyVehicle vehicle = CreateSettled();
            int firedIndex = -1;
            int count = 0;
            vehicle.WheelDetached += index =>
            {
                firedIndex = index;
                count++;
            };

            int node = NearestNodeTo(vehicle, vehicle.Wheels[2].WorldPosition);
            vehicle.World.NotifyNodeImpact(node, 14f, 1);
            vehicle.Step(Dt);
            for (int i = 0; i < 30; i++)
                vehicle.Step(Dt);

            Assert.That(count, Is.EqualTo(1), "l'événement ne doit se déclencher qu'une fois par roue");
            Assert.That(firedIndex, Is.EqualTo(2));
        }

        [Test]
        public void Wheel_DetachesOnRealHighSpeedWallCrash()
        {
            SoftBodyVehicle vehicle = CreateSettled();
            // Le prototype est une caisse-boîte à nodes espacés (le nez est à
            // ~1,4 m du centre de roue) : on élargit la zone d'attribution pour
            // que le choc au coin avant soit bien attribué à la roue.
            vehicle.WheelDetachRadius = 1.5f;
            Float3 forward = vehicle.Forward;
            Float3 center = vehicle.Center;
            // Mur perpendiculaire à 6 m devant le véhicule.
            vehicle.World.AddStaticBox(
                center + forward * 6f,
                new Float3(4f, 2.5f, 0.3f),
                new Float3(1f, 0f, 0f),
                new Float3(0f, 1f, 0f),
                forward,
                friction: 0.5f,
                restitution: 0f);

            for (int n = 0; n < vehicle.World.NodeCount; n++)
                vehicle.World.NodeAt(n).Velocity = forward * 18f;

            for (int i = 0; i < 150 && vehicle.DetachedWheelCount == 0; i++)
                vehicle.Step(Dt);

            Assert.That(vehicle.World.ImpactSpeedThisStep + 1f, Is.GreaterThan(0f));
            Assert.That(vehicle.DetachedWheelCount, Is.GreaterThan(0),
                "un choc frontal à 65 km/h doit arracher au moins une roue avant");
            Assert.That(vehicle.Center.IsFinite, Is.True);
        }

        [Test]
        public void Wheel_SpinningHandbrakeAndSlalom_NeverDetach()
        {
            SoftBodyVehicle vehicle = CreateSettled();
            vehicle.EngineReactionTorqueScale = 0.35f;

            // Départ burnout frein à main serré.
            vehicle.Throttle = 1f;
            vehicle.Handbrake = 1f;
            for (int i = 0; i < 180; i++)
                vehicle.Step(Dt);

            // Slalom à gaz : braquages alternés.
            vehicle.Handbrake = 0f;
            vehicle.Throttle = 0.8f;
            for (int i = 0; i < 360; i++)
            {
                vehicle.Steering = MathF.Sin(i * 0.05f) * 0.9f;
                if (i % 90 == 89)
                    vehicle.Handbrake = vehicle.Handbrake > 0.5f ? 0f : 1f;
                vehicle.Step(Dt);
            }

            Assert.That(vehicle.DetachedWheelCount, Is.EqualTo(0),
                "aucune roue ne doit s'arracher sans impact réel");
            Assert.That(vehicle.World.LastDamageSource, Is.EqualTo((byte)0),
                "aucun dégât ne doit être enregistré sans contact");
            Assert.That(vehicle.Center.IsFinite, Is.True);
        }

        [Test]
        public void Wheel_ResetRestoresDetachedWheels()
        {
            SoftBodyVehicle vehicle = CreateSettled();
            int node = NearestNodeTo(vehicle, vehicle.Wheels[3].WorldPosition);
            vehicle.World.NotifyNodeImpact(node, 14f, 1);
            vehicle.Step(Dt);
            Assert.That(vehicle.DetachedWheelCount, Is.EqualTo(1));

            vehicle.Reset(new Float3(0f, 2f, 0f));
            Assert.That(vehicle.DetachedWheelCount, Is.EqualTo(0));
            for (int i = 0; i < vehicle.Wheels.Length; i++)
            {
                Assert.That(vehicle.Wheels[i].IsDetached, Is.False, $"roue {i} non restaurée");
                Assert.That(vehicle.Wheels[i].DetachVelocity.SqrMagnitude, Is.EqualTo(0f));
            }

            for (int i = 0; i < 120; i++)
                vehicle.Step(Dt);
            Assert.That(vehicle.Wheels[3].IsGrounded, Is.True, "la roue restaurée doit se reposer au sol");
        }
    }
}
