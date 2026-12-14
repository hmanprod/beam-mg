using System;

namespace BeamMG.Runtime.Testing
{
    [Serializable]
    public sealed class VehicleScenario
    {
        public string Name = "acceleration";
        public float SettleSeconds = 0.8f;
        public float DurationSeconds = 2f;
        public float Throttle = 1f;
        public float Steering;
        public float Brake;
        public float Handbrake;
        public float CaptureAtSeconds = 1f;
        public int CaptureWidth = 1280;
        public int CaptureHeight = 720;
        public int StepsPerFrame = 1;
        public string OutputFolder;
    }

    [Serializable]
    public sealed class VehicleScenarioReport
    {
        public string Scenario;
        public string StartedAt;
        public float DurationSeconds;
        public VehicleTelemetry Final;
        public VehicleTelemetry[] Samples;
        public string[] Screenshots;
        public bool Success;
        public string Notes;
    }
}
