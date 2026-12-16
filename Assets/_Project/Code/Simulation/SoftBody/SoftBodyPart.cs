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

        /// <summary>Nombre d'attaches rompues au dernier contrôle.</summary>
        public int BrokenAttachCount { get; internal set; }

        public int AttachCount => AttachBeams.Length;
        public bool IsGlass => string.Equals(Category, "Glass", StringComparison.OrdinalIgnoreCase);
        public bool IsLight => string.Equals(Category, "Light", StringComparison.OrdinalIgnoreCase);

        public bool IsBroken => IsDetached || IsShattered;

        internal void ResetState()
        {
            IsDetached = false;
            IsShattered = false;
            BrokenAttachCount = 0;
        }
    }
}
