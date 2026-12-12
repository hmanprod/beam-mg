namespace BeamMG.Simulation.SoftBody
{
    /// <summary>Boîte statique orientée (mur, rampe, barrière).</summary>
    public struct StaticBox
    {
        public Float3 Center;
        public Float3 HalfExtents;
        public Float3 AxisX;
        public Float3 AxisY;
        public Float3 AxisZ;
        public float Friction;
        public float Restitution;
    }
}
