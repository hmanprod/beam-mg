using System;
using BeamMG.Simulation;
using BeamMG.Simulation.Vehicle;

namespace BeamMG.Runtime.Testing
{
    [Serializable]
    public sealed class VehicleTelemetry
    {
        public float Time;
        public float SpeedKmh;
        public float X;
        public float Y;
        public float Z;
        public float ForwardX;
        public float ForwardY;
        public float ForwardZ;
        public float UpX;
        public float UpY;
        public float UpZ;
        public int WheelsGrounded;
        public float[] WheelCompression;
        public bool Finite;
        public int Gear;
        public float Rpm;
        public float ClutchEngagement;
        public float ClutchSlip;
        public float EngineLoad;
        public bool RevLimiter;

        public static VehicleTelemetry From(SoftBodyVehicle vehicle, float time)
        {
            Float3 center = vehicle.Center;
            Float3 forward = vehicle.Forward;
            Float3 up = vehicle.Up;

            int grounded = 0;
            float[] compression = new float[vehicle.Wheels.Length];
            bool finite = center.IsFinite && forward.IsFinite && up.IsFinite;

            for (int i = 0; i < vehicle.Wheels.Length; i++)
            {
                Wheel wheel = vehicle.Wheels[i];
                compression[i] = wheel.Compression;
                if (wheel.IsGrounded)
                    grounded++;
                if (!wheel.WorldPosition.IsFinite)
                    finite = false;
            }

            return new VehicleTelemetry
            {
                Time = time,
                SpeedKmh = MathF.Abs(vehicle.Speed) * 3.6f,
                X = center.X,
                Y = center.Y,
                Z = center.Z,
                ForwardX = forward.X,
                ForwardY = forward.Y,
                ForwardZ = forward.Z,
                UpX = up.X,
                UpY = up.Y,
                UpZ = up.Z,
                WheelsGrounded = grounded,
                WheelCompression = compression,
                Finite = finite,
                Gear = vehicle.Powertrain != null
                    ? (vehicle.Powertrain.IsReverse ? 0 : vehicle.Powertrain.Gear + 1)
                    : 0,
                Rpm = vehicle.Powertrain != null ? vehicle.Powertrain.Rpm : 0f,
                ClutchEngagement = vehicle.Powertrain != null ? vehicle.Powertrain.ClutchEngagement : 0f,
                ClutchSlip = vehicle.Powertrain != null ? vehicle.Powertrain.ClutchSlip : 0f,
                EngineLoad = vehicle.Powertrain != null ? vehicle.Powertrain.Load : 0f,
                RevLimiter = vehicle.Powertrain != null && vehicle.Powertrain.RevLimiterActive,
            };
        }
    }
}
