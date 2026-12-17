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
            BrokenAttachCount = 0;
        }
    }
}
