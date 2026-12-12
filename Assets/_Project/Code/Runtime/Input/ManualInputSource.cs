namespace BeamMG.Runtime.Input
{
    /// <summary>Entrées pilotées par un test, un scénario ou un agent.</summary>
    public sealed class ManualInputSource : IVehicleInputSource
    {
        public float Throttle { get; set; }
        public float Steering { get; set; }
        public float Brake { get; set; }

        public void Set(float throttle, float steering, float brake)
        {
            Throttle = throttle;
            Steering = steering;
            Brake = brake;
        }
    }
}
