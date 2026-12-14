namespace BeamMG.Simulation.SoftBody
{
    /// <summary>Point de masse du solveur soft-body.</summary>
    public struct SoftBodyNode
    {
        public Float3 Position;
        public Float3 PreviousPosition;
        public Float3 Velocity;

        /// <summary>Inverse de la masse. 0 = node statique.</summary>
        public float InverseMass;

        /// <summary>Rayon de collision avec le sol.</summary>
        public float Radius;

        /// <summary>Coefficient de friction locale (0..1).</summary>
        public float Friction;

        /// <summary>Drapeau collision (false = node structurel seulement, comme BeamNG).</summary>
        public bool Collision;

        public bool IsStatic => InverseMass <= 0f;

        public float Mass => InverseMass > 0f ? 1f / InverseMass : 0f;
    }
}
