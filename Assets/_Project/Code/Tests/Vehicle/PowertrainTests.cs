using System;
using BeamMG.Simulation.Vehicle;
using NUnit.Framework;

namespace BeamMG.Tests.Vehicle
{
    public sealed class PowertrainTests
    {
        private const float Dt = 1f / 60f;
        private const float WheelRadius = 0.35f;
        private const float WheelAxleInertia = 150f;

        [Test]
        public void Powertrain_IdlesNearIdleRpm()
        {
            var powertrain = new Powertrain();
            for (int i = 0; i < 180; i++)
                powertrain.Update(Dt, 0f, 0f, 0f);

            Assert.That(powertrain.Rpm, Is.InRange(740f, 860f),
                "le ralenti ne tient pas autour de 800 tr/min");
            Assert.That(powertrain.Gear, Is.EqualTo(0));
            Assert.That(MathF.Abs(powertrain.WheelTorque), Is.LessThan(20f),
                "le moteur au ralenti ne doit pas pousser les roues");
            Assert.That(powertrain.ClutchLocked, Is.False);
        }

        [Test]
        public void Powertrain_LaunchesWithoutStalling()
        {
            var powertrain = new Powertrain();
            float wheelOmega = 0f;
            bool slipped = false;
            float minRpm = float.MaxValue;

            for (int i = 0; i < 120; i++)
            {
                powertrain.Update(Dt, 1f, 0f, wheelOmega);
                wheelOmega += powertrain.WheelTorque / WheelAxleInertia * Dt;
                slipped |= powertrain.ClutchSlip > 0.05f;
                minRpm = MathF.Min(minRpm, powertrain.Rpm);
            }

            float speed = wheelOmega * WheelRadius;
            Assert.That(speed, Is.GreaterThan(3f), "le véhicule ne s'élance pas");
            Assert.That(slipped, Is.True, "l'embrayage devrait patiner au démarrage");
            Assert.That(minRpm, Is.GreaterThan(650f), "le moteur cale au démarrage");
            Assert.That(powertrain.Gear, Is.EqualTo(0));
        }

        [Test]
        public void Powertrain_ShiftsAutomaticallyThroughGears()
        {
            var powertrain = new Powertrain();
            float wheelOmega = 0f;
            int maxGear = 0;
            float maxRpm = 0f;

            for (int i = 0; i < 600; i++)
            {
                powertrain.Update(Dt, 1f, 0f, wheelOmega);
                wheelOmega += powertrain.WheelTorque / WheelAxleInertia * Dt;
                maxGear = Math.Max(maxGear, powertrain.Gear);
                maxRpm = MathF.Max(maxRpm, powertrain.Rpm);
            }

            Assert.That(maxGear, Is.GreaterThanOrEqualTo(1), "aucun passage de rapport");
            Assert.That(maxRpm, Is.LessThan(powertrain.MaxRpm + 250f),
                "le régime dépasse largement le limiteur");
            Assert.That(wheelOmega * WheelRadius * 3.6f, Is.GreaterThan(70f),
                "la vitesse après 10 s est trop faible");
        }

        [Test]
        public void Powertrain_RevLimiterCutsFuel()
        {
            var powertrain = new Powertrain
            {
                // Embrayage maintenu ouvert et pas de passage pour faire hurler
                // le moteur au point mort jusqu'au limiteur.
                LaunchStartRpm = 100000f,
                UpShiftRpm = 9000f,
            };

            float maxRpm = 0f;
            int limiterFrames = 0;
            for (int i = 0; i < 240; i++)
            {
                powertrain.Update(Dt, 1f, 0f, 0f);
                maxRpm = MathF.Max(maxRpm, powertrain.Rpm);
                if (powertrain.RevLimiterActive)
                    limiterFrames++;
            }

            Assert.That(maxRpm, Is.LessThanOrEqualTo(powertrain.MaxRpm + 250f),
                "le limiteur ne plafonne pas le régime");
            Assert.That(limiterFrames, Is.GreaterThan(0),
                "le limiteur ne s'active jamais");
        }

        [Test]
        public void Powertrain_EngineBrakingSlowsVehicle()
        {
            var powertrain = new Powertrain();
            float wheelOmega = 0f;

            for (int i = 0; i < 120; i++)
            {
                powertrain.Update(Dt, 1f, 0f, wheelOmega);
                wheelOmega += powertrain.WheelTorque / WheelAxleInertia * Dt;
            }

            float speedBefore = wheelOmega * WheelRadius;
            float minTorque = 0f;
            int lockedFrames = 0;

            for (int i = 0; i < 60; i++)
            {
                powertrain.Update(Dt, 0f, 0f, wheelOmega);
                minTorque = MathF.Min(minTorque, powertrain.WheelTorque);
                if (powertrain.ClutchLocked)
                    lockedFrames++;
                wheelOmega += powertrain.WheelTorque / WheelAxleInertia * Dt;
            }

            float speedAfter = wheelOmega * WheelRadius;
            Assert.That(speedAfter, Is.LessThan(speedBefore * 0.95f),
                "le frein moteur ne ralentit pas le véhicule");
            Assert.That(minTorque, Is.LessThan(-100f),
                "aucun couple de frein moteur négatif aux roues");
            Assert.That(lockedFrames, Is.GreaterThan(30),
                "l'embrayage devrait rester collé en frein moteur à ce régime");
        }

        [Test]
        public void Powertrain_DefaultModeIsAutomaticAndCycles()
        {
            var powertrain = new Powertrain();
            Assert.That(powertrain.Mode, Is.EqualTo(TransmissionMode.Automatic));

            powertrain.CycleMode();
            Assert.That(powertrain.Mode, Is.EqualTo(TransmissionMode.SemiAutomatic));
            powertrain.CycleMode();
            Assert.That(powertrain.Mode, Is.EqualTo(TransmissionMode.Manual));
            powertrain.CycleMode();
            Assert.That(powertrain.Mode, Is.EqualTo(TransmissionMode.Automatic));
        }

        [Test]
        public void Powertrain_SemiAutomaticShiftsOnlyOnRequest()
        {
            var powertrain = new Powertrain();
            powertrain.SetMode(TransmissionMode.SemiAutomatic);
            float wheelOmega = 0f;

            for (int i = 0; i < 120; i++)
            {
                powertrain.Update(Dt, 1f, 0f, wheelOmega);
                wheelOmega += powertrain.WheelTorque / WheelAxleInertia * Dt;
            }

            Assert.That(powertrain.Gear, Is.EqualTo(0),
                "la boîte semi-auto ne doit pas passer seule à bas régime");

            powertrain.RequestUpshift();
            powertrain.Update(Dt, 1f, 0f, wheelOmega);
            Assert.That(powertrain.Gear, Is.EqualTo(1),
                "le passage demandé n'est pas appliqué");
        }

        [Test]
        public void Powertrain_ManualShiftRequiresClutch()
        {
            var powertrain = new Powertrain();
            powertrain.SetMode(TransmissionMode.Manual);
            float wheelOmega = 0f;

            for (int i = 0; i < 60; i++)
            {
                powertrain.Update(Dt, 0f, 0f, wheelOmega);
            }

            powertrain.RequestUpshift();
            powertrain.Update(Dt, 0f, 0f, wheelOmega);
            Assert.That(powertrain.Gear, Is.EqualTo(0),
                "une boîte manuelle doit refuser le passage sans débrayer");

            powertrain.ClutchPedal = 1f;
            powertrain.Update(Dt, 0f, 0f, wheelOmega);
            powertrain.RequestUpshift();
            powertrain.Update(Dt, 0f, 0f, wheelOmega);
            Assert.That(powertrain.Gear, Is.EqualTo(1),
                "le passage manuel avec embrayage enfoncé n'est pas appliqué");
        }

        [Test]
        public void Powertrain_ManualClutchPedalControlsEngagement()
        {
            var powertrain = new Powertrain();
            powertrain.SetMode(TransmissionMode.Manual);
            powertrain.ClutchPedal = 1f;
            float wheelOmega = 0f;

            for (int i = 0; i < 60; i++)
                powertrain.Update(Dt, 0f, 0f, wheelOmega);

            Assert.That(powertrain.ClutchEngagement, Is.LessThan(0.1f),
                "l'embrayage devrait être débrayé pédale enfoncée");

            powertrain.ClutchPedal = 0f;
            for (int i = 0; i < 90; i++)
                powertrain.Update(Dt, 0f, 0f, wheelOmega);

            Assert.That(powertrain.ClutchEngagement, Is.GreaterThan(0.9f),
                "l'embrayage devrait se refermer pédale relâchée");
        }

        [Test]
        public void Powertrain_ManualClutchEngagedAtIdleDoesNotCreep()
        {
            var powertrain = new Powertrain();
            powertrain.SetMode(TransmissionMode.Manual);
            powertrain.Reset();

            float wheelOmega = 0f;
            for (int i = 0; i < 120; i++)
                powertrain.Update(Dt, 0f, 0f, wheelOmega);

            Assert.That(powertrain.EngineStalled, Is.True,
                "le moteur devrait caler embrayage collé au ralenti sans gaz");
            Assert.That(MathF.Abs(powertrain.WheelTorque), Is.LessThan(1f),
                "un moteur calé ne doit pas pousser la voiture");
            Assert.That(powertrain.Rpm, Is.EqualTo(0f));
        }

        [Test]
        public void Powertrain_ManualStalledEngineRestartsWithClutchAndThrottle()
        {
            var powertrain = new Powertrain();
            powertrain.SetMode(TransmissionMode.Manual);
            powertrain.Reset();

            for (int i = 0; i < 120; i++)
                powertrain.Update(Dt, 0f, 0f, 0f);
            Assert.That(powertrain.EngineStalled, Is.True);

            powertrain.ClutchPedal = 1f;
            powertrain.Update(Dt, 1f, 0f, 0f);

            Assert.That(powertrain.EngineStalled, Is.False);
            Assert.That(powertrain.Rpm, Is.GreaterThan(100f));
        }

        [Test]
        public void Powertrain_AutomaticSelectsReverseAtStandstillAndDrivesBackward()
        {
            var powertrain = new Powertrain();
            float wheelOmega = 0f;
            for (int i = 0; i < 30; i++)
                powertrain.Update(Dt, 0f, 0f, wheelOmega);

            powertrain.RequestDownshift();
            powertrain.Update(Dt, 0f, 0f, wheelOmega);

            Assert.That(powertrain.Gear, Is.EqualTo(-1));
            Assert.That(powertrain.IsReverse, Is.True);
            Assert.That(powertrain.GearName, Is.EqualTo("R"));
            Assert.That(powertrain.GearRatio, Is.LessThan(0f));
            Assert.That(powertrain.IsShifting, Is.True);

            for (int i = 0; i < 24; i++)
                powertrain.Update(Dt, 1f, 0f, wheelOmega);
            for (int i = 0; i < 120; i++)
            {
                powertrain.Update(Dt, 1f, 0f, wheelOmega);
                wheelOmega += powertrain.WheelTorque / WheelAxleInertia * Dt;
            }

            Assert.That(wheelOmega, Is.LessThan(-1f), "la voiture ne recule pas");
            Assert.That(powertrain.Gear, Is.EqualTo(-1));
            Assert.That(powertrain.Rpm, Is.GreaterThan(powertrain.IdleRpm * 0.8f));

            // Retour en 1re une fois arrêté.
            wheelOmega = 0f;
            powertrain.Update(Dt, 0f, 0f, wheelOmega);
            powertrain.RequestUpshift();
            powertrain.Update(Dt, 0f, 0f, wheelOmega);
            Assert.That(powertrain.Gear, Is.EqualTo(0));
            Assert.That(powertrain.IsReverse, Is.False);
        }

        [Test]
        public void Powertrain_AutomaticIgnoresReverseRequestWhileMoving()
        {
            var powertrain = new Powertrain();
            float wheelOmega = 0f;
            for (int i = 0; i < 90; i++)
            {
                powertrain.Update(Dt, 1f, 0f, wheelOmega);
                wheelOmega += powertrain.WheelTorque / WheelAxleInertia * Dt;
            }

            powertrain.RequestDownshift();
            powertrain.Update(Dt, 1f, 0f, wheelOmega);

            Assert.That(powertrain.IsReverse, Is.False,
                "la marche arrière ne doit pas s'enclencher en roulant");
        }

        [Test]
        public void Powertrain_ManualReverseRequiresClutchAndDrivesBackward()
        {
            var powertrain = new Powertrain();
            powertrain.SetMode(TransmissionMode.Manual);
            powertrain.Reset();
            float wheelOmega = 0f;

            for (int i = 0; i < 120; i++)
                powertrain.Update(Dt, 0f, 0f, wheelOmega);
            Assert.That(powertrain.EngineStalled, Is.True);

            powertrain.RequestDownshift();
            powertrain.Update(Dt, 0f, 0f, wheelOmega);
            Assert.That(powertrain.Gear, Is.EqualTo(0),
                "sans embrayage, la marche arrière doit être refusée");

            powertrain.ClutchPedal = 1f;
            powertrain.Update(Dt, 0f, 0f, wheelOmega);
            powertrain.RequestDownshift();
            powertrain.Update(Dt, 0f, 0f, wheelOmega);
            Assert.That(powertrain.Gear, Is.EqualTo(-1));

            // Redémarrage embrayage + gaz, puis relâcher l'embrayage.
            powertrain.Update(Dt, 1f, 0f, wheelOmega);
            Assert.That(powertrain.EngineStalled, Is.False);
            for (int i = 0; i < 20; i++)
            {
                powertrain.Update(Dt, 1f, 0f, wheelOmega);
                wheelOmega += powertrain.WheelTorque / WheelAxleInertia * Dt;
            }

            powertrain.ClutchPedal = 0f;
            for (int i = 0; i < 90; i++)
            {
                powertrain.Update(Dt, 1f, 0f, wheelOmega);
                wheelOmega += powertrain.WheelTorque / WheelAxleInertia * Dt;
            }

            Assert.That(wheelOmega, Is.LessThan(-1f), "la marche arrière manuelle ne recule pas");
            Assert.That(powertrain.IsReverse, Is.True);
            Assert.That(powertrain.EngineStalled, Is.False);
        }

        [Test]
        public void Powertrain_ResetRestoresIdleAndFirstGear()
        {
            var powertrain = new Powertrain();
            float wheelOmega = 0f;
            for (int i = 0; i < 360; i++)
            {
                powertrain.Update(Dt, 1f, 0f, wheelOmega);
                wheelOmega += powertrain.WheelTorque / WheelAxleInertia * Dt;
            }

            powertrain.Reset();

            Assert.That(powertrain.Gear, Is.EqualTo(0));
            Assert.That(powertrain.Rpm, Is.EqualTo(powertrain.IdleRpm).Within(1f));
            Assert.That(powertrain.WheelTorque, Is.EqualTo(0f));
            Assert.That(powertrain.IsShifting, Is.False);
            Assert.That(powertrain.ClutchLocked, Is.False);
        }
    }
}
