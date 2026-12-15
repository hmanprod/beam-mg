namespace BeamMG.Simulation.Vehicle
{
    /// <summary>
    /// Propriétés physiques du sol sous une roue : adhérence (multiplicateur
    /// de friction pneu, 1 = asphalte sec) et résistance au roulement.
    /// Module C# pur, renseigné par le runtime via <c>SurfaceZone</c>.
    /// </summary>
    public struct SurfaceSample
    {
        public float Friction;
        public float RollingResistance;
    }
}
