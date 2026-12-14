using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using BeamMG.Runtime.Input;
using BeamMG.Runtime.Vehicle;
using UnityEngine;

namespace BeamMG.Runtime.Testing
{
    /// <summary>
    /// Exécute un scénario de conduite à pas fixe, collecte la télémétrie et
    /// capture des images. Utilisable par un test, un agent ou un outil MCP.
    /// </summary>
    public sealed class VehicleScenarioRunner : MonoBehaviour
    {
        public VehicleController Controller;
        public VehicleCaptureService Capture;
        public VehicleScenario Scenario = new VehicleScenario();
        public VehicleScenarioReport LastReport;

        public IEnumerator RunScenario()
        {
            if (Controller == null || Controller.Vehicle == null)
            {
                LastReport = new VehicleScenarioReport
                {
                    Scenario = Scenario != null ? Scenario.Name : "none",
                    Success = false,
                    Notes = "VehicleController ou véhicule absent.",
                };
                yield break;
            }

            VehicleScenario scenario = Scenario ?? new VehicleScenario();
            float dt = 1f / 60f;

            Controller.AutoSimulate = false;
            Controller.InputEnabled = false;
            var input = new ManualInputSource();
            Controller.InputSource = input;
            Controller.ResetToSpawn();

            string directory = string.IsNullOrEmpty(scenario.OutputFolder)
                ? Path.Combine(
                    Application.persistentDataPath,
                    "beam-mg-tests",
                    $"{scenario.Name}_{DateTime.Now:yyyyMMdd_HHmmss}")
                : scenario.OutputFolder;
            Directory.CreateDirectory(directory);

            if (Capture != null)
            {
                Capture.Width = scenario.CaptureWidth;
                Capture.Height = scenario.CaptureHeight;
            }

            var samples = new List<VehicleTelemetry>();
            var screenshots = new List<string>();
            int totalSteps = Mathf.CeilToInt(
                (scenario.SettleSeconds + scenario.DurationSeconds) / dt);
            float captureTime = scenario.SettleSeconds + scenario.CaptureAtSeconds;
            bool captured = false;
            int yieldEvery = Mathf.Max(1, scenario.StepsPerFrame);

            for (int i = 0; i < totalSteps; i++)
            {
                float time = (i + 1) * dt;

                if (time < scenario.SettleSeconds)
                    input.Set(0f, 0f, 0f);
                else
                    input.Set(
                        scenario.Throttle,
                        scenario.Steering,
                        scenario.Brake,
                        scenario.Handbrake);

                Controller.SimulateStep(dt);

                if (i % 6 == 0 || i == totalSteps - 1)
                    samples.Add(VehicleTelemetry.From(Controller.Vehicle, time));

                if (!captured && time >= captureTime && Capture != null)
                {
                    Vector3 center = ToVector3(Controller.Vehicle.Center);
                    string side = Capture.Capture(
                        Path.Combine(directory, "side.png"),
                        center,
                        new Vector3(4.5f, 1.3f, 0.6f));
                    string rear = Capture.Capture(
                        Path.Combine(directory, "rear.png"),
                        center,
                        new Vector3(0f, 2.2f, -6f));

                    if (!string.IsNullOrEmpty(side))
                        screenshots.Add(side);
                    if (!string.IsNullOrEmpty(rear))
                        screenshots.Add(rear);

                    captured = true;
                }

                if (i % yieldEvery == 0)
                    yield return null;
            }

            VehicleTelemetry final = VehicleTelemetry.From(
                Controller.Vehicle,
                scenario.SettleSeconds + scenario.DurationSeconds);

            LastReport = new VehicleScenarioReport
            {
                Scenario = scenario.Name,
                StartedAt = DateTime.UtcNow.ToString("o"),
                DurationSeconds = scenario.SettleSeconds + scenario.DurationSeconds,
                Final = final,
                Samples = samples.ToArray(),
                Screenshots = screenshots.ToArray(),
                Success = final.Finite,
                Notes = $"steps={totalSteps}, grounded={final.WheelsGrounded}/{Controller.Vehicle.Wheels.Length}",
            };

            File.WriteAllText(
                Path.Combine(directory, "report.json"),
                JsonUtility.ToJson(LastReport, true));

            Controller.InputSource = null;
        }

        private static Vector3 ToVector3(BeamMG.Simulation.Float3 value) =>
            new Vector3(value.X, value.Y, value.Z);
    }
}
