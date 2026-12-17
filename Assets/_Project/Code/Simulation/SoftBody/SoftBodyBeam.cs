namespace BeamMG.Simulation.SoftBody
{
    /// <summary>Contrainte de distance entre deux nodes.</summary>
    public struct SoftBodyBeam
    {
        public int NodeA;
        public int NodeB;

        /// <summary>Longueur de repos, modifiée par la déformation plastique.</summary>
        public float RestLength;

        /// <summary>Longueur de repos d'origine (diagnostic).</summary>
        public float InitialRestLength;

        /// <summary>Souplesse XPBD. 0 = contrainte rigide.</summary>
        public float Compliance;

        /// <summary>Amortissement relatif le long du beam (0..1).</summary>
        public float Damping;

        /// <summary>Déformation relative au-delà de laquelle le beam se plastifie.</summary>
        public float YieldStrain;

        /// <summary>Déformation relative au-delà de laquelle le beam casse.</summary>
        public float BreakStrain;

        /// <summary>Valeur d'origine de BreakStrain (restaurée par RepairAllBeams).</summary>
        public float InitialBreakStrain;

        public bool IsBroken;
    }
}
