namespace BeamMG.Simulation.Vehicle
{
    /// <summary>
    /// Propriétés physiques du sol sous une roue : adhérence (multiplicateur
    /// de friction pneu, 1 = asphalte sec), résistance au roulement et traînée
    /// de labourage (ploughing : force quadratique opposée au déplacement,
    /// nulle sur asphalte sec, forte sur gravier/terre — table de surfaces
    /// façon Skidpad).
    /// Module C# pur, renseigné par le runtime via <c>SurfaceZone</c>.
    /// </summary>
    public struct SurfaceSample
    {
        public float Friction;
        public float RollingResistance;
        /// <summary>Coefficient de traînée quadratique par roue, en N/(m/s)².</summary>
        public float Ploughing;
    }
}
