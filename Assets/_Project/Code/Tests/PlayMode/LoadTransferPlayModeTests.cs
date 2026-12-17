using System;
using System.Collections;
using BeamMG.Runtime.Vehicle;
using BeamMG.Simulation;
using BeamMG.Simulation.SoftBody;
using BeamMG.Simulation.Vehicle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BeamMG.Tests.PlayMode
{
    /// <summary>
    /// P2/P3 — centre de masse massique et transferts de charge sur la Mistral :
    /// freinage (charge vers l'avant), virage (charge vers l'extérieur),
    /// exclusion des pièces détachées du CoM et de la masse active.
    /// </summary>
    public sealed class LoadTransferPlayModeTests
    {
        private static void SetSpeed(SoftBodyVehicle vehicle, float speed)
        {
            Float3 forward = vehicle.Forward;
            for (int n = 0; n < vehicle.World.NodeCount; n++)
            {
                var node = vehicle.World.NodeAt(n);
                node.Velocity = new Float3(forward.X * speed, node.Velocity.Y, forward.Z * speed);
                vehicle.World.NodeAt(n).Velocity = node.Velocity;
            }
            for (int w = 0; w < vehicle.Wheels.Length; w++)
            {
                Wheel wheel = vehicle.Wheels[w];
                float radius = wheel.Radius > 0f ? wheel.Radius : vehicle.WheelRadius;
                wheel.AngularVelocity = speed / radius;
            }
        }

        private static float AxleLoad(SoftBodyVehicle vehicle, bool front)
        {
            float sum = 0f;
            for (int i = 0; i < vehicle.Wheels.Length; i++)
            {
                Wheel wheel = vehicle.Wheels[i];
                if (wheel.IsGrounded && wheel.IsFront == front)
                    sum += wheel.NormalForce;
            }
            return sum;
        }

        private static float SideLoad(SoftBodyVehicle vehicle, bool left)
        {
            float sum = 0f;
            for (int i = 0; i < vehicle.Wheels.Length; i++)
            {
                Wheel wheel = vehicle.Wheels[i];
                if (wheel.IsGrounded && wheel.IsLeft == left)
                    sum += wheel.NormalForce;
            }
            return sum;
        }

        [UnityTest]
        public IEnumerator Mistral_LoadTransfer_CoGAndDetachedPartMass()
        {
            SceneManager.LoadScene("TestMap");
            yield return null;
            yield return null;
            yield return new WaitForSeconds(0.2f);

            VehicleController controller =
                GameObject.Find("Vehicle").GetComponent<VehicleController>();
            if (!controller.Vehicle.HasSemanticParts)
                Assert.Ignore("lab BeamNG local absent : Mistral non chargée");

            controller.InputEnabled = false;
            controller.AutoSimulate = false;
            SoftBodyVehicle vehicle = controller.Vehicle;
            try
            {
                for (int i = 0; i < 180; i++)
                    vehicle.Step(1f / 60f);

                float staticFront = AxleLoad(vehicle, true);
                float staticRear = AxleLoad(vehicle, false);
                float staticMass = vehicle.ActiveMass;
                Float3 com = vehicle.CenterOfMass;
                Assert.That(com.IsFinite, Is.True);
                Assert.That(staticMass, Is.InRange(900f, 1050f),
                    $"masse active Mistral inattendue : {staticMass:0} kg");
                Assert.That(vehicle.ContactPatchMomentScale, Is.GreaterThan(0.5f),
                    "la Mistral doit utiliser le transfert de charge physique");

                // --- Freinage : la charge passe à l'avant ---
                SetSpeed(vehicle, 16f);
                float brakingFront = 0f;
                float brakingRear = 0f;
                int brakingSamples = 0;
                for (int i = 0; i < 30; i++)
                {
                    vehicle.Throttle = 0f;
                    vehicle.Brake = 1f;
                    vehicle.Step(1f / 60f);
                    if (i >= 12)
                    {
                        brakingFront += AxleLoad(vehicle, true);
                        brakingRear += AxleLoad(vehicle, false);
                        brakingSamples++;
                    }
                }
                brakingFront /= brakingSamples;
                brakingRear /= brakingSamples;
                TestContext.WriteLine(
                    $"freinage : avant {staticFront:0} → {brakingFront:0} N, " +
                    $"arrière {staticRear:0} → {brakingRear:0} N");
                Assert.That(brakingFront, Is.GreaterThan(staticFront * 1.1f),
                    "le freinage doit transférer la charge vers l'avant");
                Assert.That(brakingRear, Is.LessThan(staticRear * 0.85f),
                    "l'essieu arrière doit se délester au freinage");

                // --- Virage : la charge passe à l'extérieur ---
                controller.ResetToSpawn();
                for (int i = 0; i < 150; i++)
                    vehicle.Step(1f / 60f);
                SetSpeed(vehicle, 15f);
                float outer = 0f;
                float inner = 0f;
                int cornerSamples = 0;
                float minUp = 1f;
                for (int i = 0; i < 150; i++)
                {
                    float speed = vehicle.Speed;
                    float error = 15f - speed;
                    vehicle.Throttle = Mathf.Clamp(0.35f + error * 0.5f, 0f, 1f);
                    vehicle.Brake = speed > 15.3f
                        ? Mathf.Clamp((speed - 15f) * 0.5f, 0f, 1f)
                        : 0f;
                    vehicle.Steering = 0.20f; // droite : extérieur = gauche
                    vehicle.Step(1f / 60f);
                    minUp = Mathf.Min(minUp, vehicle.Up.Y);
                    if (i >= 100)
                    {
                        outer += SideLoad(vehicle, true);
                        inner += SideLoad(vehicle, false);
                        cornerSamples++;
                    }
                }
                outer /= cornerSamples;
                inner /= cornerSamples;
                TestContext.WriteLine(
                    $"virage droite : extérieur gauche {outer:0} N, intérieur droit {inner:0} N, " +
                    $"Up.Y min {minUp:0.000}");
                Assert.That(minUp, Is.GreaterThan(0.8f), "roulis excessif / tonneau");
                Assert.That(outer, Is.GreaterThan(inner + 800f),
                    "le virage doit transférer la charge vers les roues extérieures");

                // --- Pièce détachée : exclue du CoM et de la masse active ---
                controller.ResetToSpawn();
                for (int i = 0; i < 120; i++)
                    vehicle.Step(1f / 60f);
                float massBefore = vehicle.ActiveMass;
                SoftBodyPart bumper = null;
                for (int i = 0; i < vehicle.PartStates.Length; i++)
                {
                    if (vehicle.PartStates[i].Id == "kajzercolt_bumper_F_a")
                        bumper = vehicle.PartStates[i];
                }
                Assert.That(bumper, Is.Not.Null);
                for (int k = 0; k < bumper.AttachBeams.Length; k++)
                    vehicle.World.BreakBeam(bumper.AttachBeams[k]);
                for (int i = 0; i < 4; i++)
                    vehicle.Step(1f / 60f);
                Assert.That(bumper.IsDetached, Is.True);
                float massAfter = vehicle.ActiveMass;
                Assert.That(massAfter, Is.LessThan(massBefore - 0.5f),
                    $"le pare-chocs détaché doit sortir de la masse active ({massBefore:0.0} → {massAfter:0.0} kg)");
                Assert.That(vehicle.CenterOfMass.IsFinite, Is.True);

                controller.ResetToSpawn();
                yield return null;
                Assert.That(vehicle.ActiveMass, Is.EqualTo(massBefore).Within(1f),
                    "Reset doit restaurer la masse active");
            }
            finally
            {
                vehicle.Brake = 0f;
                vehicle.Throttle = 0f;
                vehicle.Steering = 0f;
                controller.InputEnabled = true;
                controller.AutoSimulate = true;
            }
        }
    }
}
