using System;
using BeamMG.Simulation.Vehicle.Tire;
using NUnit.Framework;

namespace BeamMG.Tests.Vehicle
{
    public sealed class TireTests
    {
        private const float NominalLoad = 3500f;

        [Test]
        public void Pacejka_PureSlipCurvesPeakAndFallOff()
        {
            var tire = new PacejkaTire();

            Assert.That(tire.PeakSlipRatio, Is.InRange(0.08f, 0.18f));
            Assert.That(tire.PeakSlipAngle, Is.InRange(0.08f, 0.18f));

            float peakFx = tire.LongitudinalForce(tire.PeakSlipRatio, NominalLoad);
            float slidingFx = tire.LongitudinalForce(0.6f, NominalLoad);
            Assert.That(peakFx, Is.GreaterThan(0f));
            Assert.That(slidingFx, Is.LessThan(peakFx),
                "la force longitudinale ne retombe pas après le pic");

            float peakFy = tire.LateralForce(tire.PeakSlipAngle, NominalLoad);
            float slidingFy = tire.LateralForce(0.7f, NominalLoad);
            Assert.That(peakFy, Is.GreaterThan(0f));
            Assert.That(slidingFy, Is.LessThan(peakFy),
                "la force latérale ne retombe pas après le pic");
        }

        [Test]
        public void Pacejka_ForceSignsFollowSlip()
        {
            var tire = new PacejkaTire();

            Assert.That(tire.LongitudinalForce(0.1f, NominalLoad), Is.GreaterThan(0f));
            Assert.That(tire.LongitudinalForce(-0.1f, NominalLoad), Is.LessThan(0f));
            Assert.That(tire.LongitudinalForce(-0.1f, NominalLoad),
                Is.EqualTo(-tire.LongitudinalForce(0.1f, NominalLoad)).Within(0.01f));

            Assert.That(tire.LateralForce(0.1f, NominalLoad), Is.GreaterThan(0f));
            Assert.That(tire.LateralForce(-0.1f, NominalLoad), Is.LessThan(0f));
        }

        [Test]
        public void Pacejka_LoadSensitivityReducesPeakCoefficient()
        {
            var tire = new PacejkaTire();

            float nominal = tire.PeakForce(NominalLoad) / NominalLoad;
            float heavy = tire.PeakForce(NominalLoad * 2f) / (NominalLoad * 2f);

            Assert.That(heavy, Is.LessThan(nominal),
                "le coefficient de friction ne baisse pas avec la charge");
        }

        [Test]
        public void Pacejka_SurfaceFrictionScalesForces()
        {
            var tire = new PacejkaTire();

            float full = tire.PeakForce(NominalLoad, 1f);
            float wet = tire.PeakForce(NominalLoad, 0.5f);

            Assert.That(wet, Is.EqualTo(full * 0.5f).Within(1f));
        }

        [Test]
        public void Pacejka_CombinedSlipStaysWithinFrictionCircle()
        {
            var tire = new PacejkaTire();

            TireForces forces = tire.Evaluate(
                NominalLoad,
                tire.PeakSlipRatio,
                tire.PeakSlipAngle);

            float magnitude = MathF.Sqrt(
                forces.Longitudinal * forces.Longitudinal +
                forces.Lateral * forces.Lateral);

            Assert.That(magnitude, Is.LessThanOrEqualTo(forces.FrictionLimit + 1f),
                "la force combinée dépasse le cercle de friction");
            Assert.That(forces.Longitudinal,
                Is.LessThan(tire.LongitudinalForce(tire.PeakSlipRatio, NominalLoad) - 1f),
                "le glissement latéral ne réduit pas la force longitudinale");
            Assert.That(forces.Lateral,
                Is.LessThan(tire.LateralForce(tire.PeakSlipAngle, NominalLoad) - 1f),
                "le patinage ne réduit pas la force latérale");
        }

        [Test]
        public void Pacejka_CamberProducesThrust()
        {
            var tire = new PacejkaTire();

            TireForces neutral = tire.Evaluate(NominalLoad, 0f, 0f, 0f);
            TireForces cambered = tire.Evaluate(NominalLoad, 0f, 0f, 0.05f);

            Assert.That(neutral.Lateral, Is.EqualTo(0f).Within(0.01f));
            Assert.That(cambered.Lateral, Is.Not.EqualTo(0f));
        }

        [Test]
        public void Pacejka_RollingResistanceGrowsWithSpeed()
        {
            var tire = new PacejkaTire();

            float stopped = tire.RollingResistanceCoefficient(0f);
            float fast = tire.RollingResistanceCoefficient(35f);

            Assert.That(stopped, Is.EqualTo(tire.RollingResistance).Within(1e-6f));
            Assert.That(fast, Is.GreaterThan(stopped));
        }
    }
}
