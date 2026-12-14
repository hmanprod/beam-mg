namespace BeamMG.Simulation.SoftBody
{
    /// <summary>Cylindre statique orienté (poteau, cône, pile de pneus).</summary>
    public struct StaticCylinder
    {
        public Float3 Center;
        public Float3 Axis;
        public Float3 AxisX;
        public Float3 AxisZ;
        public float Radius;
        public float HalfHeight;
        public float Friction;
        public float Restitution;
    }
}
