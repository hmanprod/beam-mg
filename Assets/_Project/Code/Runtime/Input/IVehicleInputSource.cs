namespace BeamMG.Runtime.Input
{
    /// <summary>Source de commandes véhicule (joueur, agent, scénario).</summary>
    public interface IVehicleInputSource
    {
        float Throttle { get; }
        float Steering { get; }
        float Brake { get; }
        float Handbrake { get; }
    }
}
