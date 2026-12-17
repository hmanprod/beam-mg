using System.Collections.Generic;
using BeamMG.Simulation;
using BeamMG.Simulation.Vehicle;
using NUnit.Framework;

namespace BeamMG.Tests.Vehicle
{
    /// <summary>
    /// 2C : disque et étrier sont des sous-pièces distinctes de la roue, avec
    /// leurs propres seuils sur les mêmes impacts localisés (disque avant la
    /// roue, étrier après), événements dédiés et restauration au Reset.
    /// </summary>
    public sealed class WheelSubPartTests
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

        private static void ImpactWheel(SoftBodyVehicle vehicle, int wheelIndex, float speed, byte source)
        {
            int node = NearestNodeTo(vehicle, vehicle.Wheels[wheelIndex].WorldPosition);
            vehicle.World.NotifyNodeImpact(node, speed, source);
            vehicle.Step(Dt);
        }

        /// <summary>Laisse expirer la mémoire d'impact (0,12 s) entre deux chocs.</summary>
        private static void LetImpactMemoryExpire(SoftBodyVehicle vehicle)
        {
            for (int i = 0; i < 15; i++)
                vehicle.Step(Dt);
        }

        [Test]
        public void Disc_DetachesOnModerateWallImpact_WheelAndCaliperStay()
        {
            SoftBodyVehicle vehicle = CreateSettled();
            var events = new List<(int wheel, WheelSubPart part)>();
            vehicle.WheelSubPartDetached += (w, p) => events.Add((w, p));

            // 11 m/s : au-dessus du seuil disque (10), sous celui de la roue (12).
            ImpactWheel(vehicle, 0, 11f, 1);

            Wheel wheel = vehicle.Wheels[0];
            Assert.That(wheel.IsDiscDetached, Is.True);
            Assert.That(wheel.IsCaliperDetached, Is.False);
            Assert.That(wheel.IsDetached, Is.False, "la roue doit tenir à 11 m/s");
            Assert.That(vehicle.DetachedDiscCount, Is.EqualTo(1));
            Assert.That(vehicle.DetachedCaliperCount, Is.EqualTo(0));
            Assert.That(vehicle.DetachedWheelCount, Is.EqualTo(0));
            Assert.That(events, Is.EqualTo(new[] { (0, WheelSubPart.Disc) }));
            Assert.That(vehicle.Wheels[1].IsDiscDetached, Is.False, "seule la roue proche est touchée");
        }

        [Test]
        public void Caliper_DetachesAfterWheel_OnSeparateStrongerLocalizedImpact()
        {
            SoftBodyVehicle vehicle = CreateSettled();
            var events = new List<(int wheel, WheelSubPart part)>();
            vehicle.WheelSubPartDetached += (w, p) => events.Add((w, p));

            // 13 m/s : disque + roue partent, étrier (seuil 16) reste.
            ImpactWheel(vehicle, 2, 13f, 1);
            Wheel wheel = vehicle.Wheels[2];
            Assert.That(wheel.IsDiscDetached, Is.True);
            Assert.That(wheel.IsDetached, Is.True);
            Assert.That(wheel.IsCaliperDetached, Is.False);
            Assert.That(vehicle.DetachedCaliperCount, Is.EqualTo(0));

            // Choc ultérieur plus fort au même endroit : l'étrier restant cède.
            LetImpactMemoryExpire(vehicle);
            ImpactWheel(vehicle, 2, 17f, 1);
            Assert.That(wheel.IsCaliperDetached, Is.True);
            Assert.That(vehicle.DetachedCaliperCount, Is.EqualTo(1));
            Assert.That(events, Is.EqualTo(new[]
            {
                (2, WheelSubPart.Disc),
                (2, WheelSubPart.Caliper),
            }));

            // Les événements restent uniques par sous-pièce.
            LetImpactMemoryExpire(vehicle);
            ImpactWheel(vehicle, 2, 35f, 1);
            Assert.That(events.Count, Is.EqualTo(2));
            Assert.That(vehicle.DetachedWheelCount, Is.EqualTo(1));
        }

        [Test]
        public void HighImpact_DetachesDiscCaliperAndWheel_EventsInOrder()
        {
            SoftBodyVehicle vehicle = CreateSettled();
            var events = new List<(int wheel, WheelSubPart part)>();
            vehicle.WheelSubPartDetached += (w, p) => events.Add((w, p));
            int wheelEvents = 0;
            vehicle.WheelDetached += _ => wheelEvents++;

            ImpactWheel(vehicle, 1, 20f, 1);

            Assert.That(vehicle.DetachedDiscCount, Is.EqualTo(1));
            Assert.That(vehicle.DetachedCaliperCount, Is.EqualTo(1));
            Assert.That(vehicle.DetachedWheelCount, Is.EqualTo(1));
            Assert.That(wheelEvents, Is.EqualTo(1));
            Assert.That(events, Is.EqualTo(new[]
            {
                (1, WheelSubPart.Disc),
                (1, WheelSubPart.Caliper),
            }));
            Assert.That(vehicle.Wheels[1].DiscDetachVelocity.IsFinite, Is.True);
            Assert.That(vehicle.Wheels[1].CaliperDetachVelocity.IsFinite, Is.True);
        }

        [Test]
        public void GroundImpact_Thresholds_AreDistinctPerSubPart()
        {
            SoftBodyVehicle vehicle = CreateSettled();

            // Sol à 20 m/s : disque (18) cède, roue (22) et étrier (26) tiennent.
            ImpactWheel(vehicle, 3, 20f, 2);
            Wheel wheel = vehicle.Wheels[3];
            Assert.That(wheel.IsDiscDetached, Is.True);
            Assert.That(wheel.IsCaliperDetached, Is.False);
            Assert.That(wheel.IsDetached, Is.False);

            // Sol à 23 m/s : la roue part aussi, l'étrier tient encore.
            LetImpactMemoryExpire(vehicle);
            ImpactWheel(vehicle, 3, 23f, 2);
            Assert.That(wheel.IsDetached, Is.True);
            Assert.That(wheel.IsCaliperDetached, Is.False);

            // Sol à 27 m/s : l'étrier cède à son tour.
            LetImpactMemoryExpire(vehicle);
            ImpactWheel(vehicle, 3, 27f, 2);
            Assert.That(wheel.IsCaliperDetached, Is.True);
            Assert.That(vehicle.DetachedCaliperCount, Is.EqualTo(1));
        }

        [Test]
        public void Reset_RestoresDiscCaliperAndWheel()
        {
            SoftBodyVehicle vehicle = CreateSettled();
            ImpactWheel(vehicle, 0, 20f, 1);
            Assert.That(vehicle.DetachedDiscCount, Is.EqualTo(1));
            Assert.That(vehicle.DetachedCaliperCount, Is.EqualTo(1));
            Assert.That(vehicle.DetachedWheelCount, Is.EqualTo(1));

            vehicle.Reset(new Float3(0f, 2f, 0f));
            Assert.That(vehicle.DetachedDiscCount, Is.EqualTo(0));
            Assert.That(vehicle.DetachedCaliperCount, Is.EqualTo(0));
            Assert.That(vehicle.DetachedWheelCount, Is.EqualTo(0));
            for (int i = 0; i < vehicle.Wheels.Length; i++)
            {
                Wheel wheel = vehicle.Wheels[i];
                Assert.That(wheel.IsDiscDetached, Is.False, $"disque {i} non restauré");
                Assert.That(wheel.IsCaliperDetached, Is.False, $"étrier {i} non restauré");
                Assert.That(wheel.DiscDetachVelocity.SqrMagnitude, Is.EqualTo(0f));
                Assert.That(wheel.CaliperDetachVelocity.SqrMagnitude, Is.EqualTo(0f));
            }
            for (int i = 0; i < 120; i++)
                vehicle.Step(Dt);
            Assert.That(vehicle.Wheels[0].IsGrounded, Is.True);
        }

        [Test]
        public void NormalDriving_NeverDetachesSubParts()
        {
            SoftBodyVehicle vehicle = CreateSettled();
            vehicle.Throttle = 1f;
            vehicle.Handbrake = 1f;
            for (int i = 0; i < 120; i++)
                vehicle.Step(Dt);
            vehicle.Handbrake = 0f;
            vehicle.Throttle = 0.8f;
            for (int i = 0; i < 300; i++)
            {
                vehicle.Steering = (float)System.Math.Sin(i * 0.05f) * 0.9f;
                vehicle.Step(Dt);
            }

            Assert.That(vehicle.DetachedDiscCount, Is.EqualTo(0));
            Assert.That(vehicle.DetachedCaliperCount, Is.EqualTo(0));
            for (int i = 0; i < vehicle.Wheels.Length; i++)
            {
                Assert.That(vehicle.Wheels[i].IsDiscDetached, Is.False);
                Assert.That(vehicle.Wheels[i].IsCaliperDetached, Is.False);
            }
        }
    }
}
