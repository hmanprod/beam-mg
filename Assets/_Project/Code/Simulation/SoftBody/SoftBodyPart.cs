using System;

namespace BeamMG.Simulation.SoftBody
{
    /// <summary>
    /// Pièce sémantique du véhicule (2B/2C) : propriétaire d'un lot de nodes et
    /// de beams, avec ses attaches cassables vers le reste du châssis.
    /// Une pièce se détache quand assez d'attaches ont rompu (rupture en chaîne
    /// des attaches restantes). Les vitres (categorie Glass) n'ont pas de nodes
    /// propres : leurs beams fragiles cassent et la pièce est marquée brisée.
    /// </summary>
    public sealed class SoftBodyPart
    {
        public string Id;
        public string Category;
        public int[] Nodes = Array.Empty<int>();
        public int[] Beams = Array.Empty<int>();
        public int[] AttachBeams = Array.Empty<int>();

        /// <summary>Fraction d'attaches rompues qui déclenche le détachement.</summary>
        public float DetachFraction = 0.5f;

        /// <summary>La pièce s'est séparée du châssis (toutes ses attaches ont cédé).</summary>
        public bool IsDetached { get; internal set; }

        /// <summary>Vitre/optique brisée (pas de nodes propres).</summary>
        public bool IsShattered { get; internal set; }

        /// <summary>
        /// Pièce ouvrante retenue par une charnière (2C) : deux attaches
        /// intactes laissent la pièce pivoter au lieu de s'envoler. Le strap
        /// (troisième attache, fragilisée) limite l'ouverture puis cède.
        /// </summary>
        public bool IsHinged { get; internal set; }

        /// <summary>Index des deux beams formant l'axe de charnière.</summary>
        public int[] HingeBeams = Array.Empty<int>();

        /// <summary>Attache servant de butée d'ouverture (-1 = aucune).</summary>
        public int StrapBeam = -1;

        // --- Ouverture interactive sur charnière (2C) ---
        /// <summary>Vrai si l'ouvrant est piloté par le joueur (O) autour de son axe.</summary>
        public bool IsUserControlled { get; internal set; }

        /// <summary>Angle d'ouverture courant (rad, 0 = fermé).</summary>
        public float HingeAngle;

        /// <summary>Angle visé par l'ouverture interactive (borné à HingeMaxAngle).</summary>
        public float HingeTargetAngle;

        /// <summary>Limite d'ouverture de la catégorie (rad).</summary>
        public float HingeMaxAngle;

        /// <summary>Signe de rotation (+1/-1) qui ouvre l'ouvrant vers l'extérieur.</summary>
        public float HingeOpenSign = 1f;

        /// <summary>Vrai si l'axe de charnière est exploitable (paire de beams valide).</summary>
        public bool HasHingeAxis;

        /// <summary>Attaches intactes supprimées temporairement pour ouvrir (restaurées à la fermeture).</summary>
        internal int[] HingeSuppressedBeams = Array.Empty<int>();

        /// <summary>Petites pièces exclusivement fixées à cet ouvrant (rétroviseurs) qui le suivent.</summary>
        internal SoftBodyPart[] HingeSatellites = Array.Empty<SoftBodyPart>();

        // Pose fermée mise en cache dans le repère de charnière (pour refermer
        // sans à-coup : les attaches restaurées retrouvent leur longueur au repos).
        internal int HingeRefNode = -1;
        internal bool HingeWorldFrame;
        internal Float3 HingeWorldU;
        internal Float3 HingeWorldV;
        internal int[] HingeRigidNodes = Array.Empty<int>();
        internal Float3[] HingeClosedLocal = Array.Empty<Float3>();

        /// <summary>Nombre d'attaches rompues au dernier contrôle.</summary>
        public int BrokenAttachCount { get; internal set; }

        public int AttachCount => AttachBeams.Length;
        public bool IsGlass => string.Equals(Category, "Glass", StringComparison.OrdinalIgnoreCase);
        public bool IsLight => string.Equals(Category, "Light", StringComparison.OrdinalIgnoreCase);

        /// <summary>Catégories qui s'ouvrent sur charnière au lieu de se détacher.</summary>
        public bool CanHinge =>
            Nodes.Length >= 2 &&
            AttachBeams.Length >= 4 &&
            (string.Equals(Category, "Door", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(Category, "Hood", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(Category, "Tailgate", StringComparison.OrdinalIgnoreCase));

        public bool IsBroken => IsDetached || IsShattered;

        internal void ResetState()
        {
            IsDetached = false;
            IsShattered = false;
            IsHinged = false;
            HingeBeams = Array.Empty<int>();
            StrapBeam = -1;
            IsUserControlled = false;
            HingeAngle = 0f;
            HingeTargetAngle = 0f;
            HingeMaxAngle = 0f;
            HingeOpenSign = 1f;
            HasHingeAxis = false;
            HingeSuppressedBeams = Array.Empty<int>();
            HingeSatellites = Array.Empty<SoftBodyPart>();
            HingeRefNode = -1;
            HingeWorldFrame = false;
            HingeWorldU = Float3.Zero;
            HingeWorldV = Float3.Zero;
            HingeRigidNodes = Array.Empty<int>();
            HingeClosedLocal = Array.Empty<Float3>();
            BrokenAttachCount = 0;
        }
    }
}
