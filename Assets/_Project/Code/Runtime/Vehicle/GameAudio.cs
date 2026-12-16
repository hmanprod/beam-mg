using UnityEngine;

namespace BeamMG.Runtime.Vehicle
{
    /// <summary>
    /// État audio global de la partie (volume maître + mute), partagé par tous
    /// les contrôleurs et conservé à travers les chargements de scène.
    /// Auparavant le mute était porté par VehicleController (instance) alors
    /// qu'AudioListener.volume est statique : après un portail/F1, le HUD
    /// annonçait « ON » alors que le son restait coupé.
    /// Le mute ne modifie jamais le volume maître lui-même : il masque
    /// simplement AppliedVolume, et le rétablit exactement au démutage.
    /// </summary>
    public static class GameAudio
    {
        public const float DefaultMasterVolume = 1f;

        /// <summary>Volume maître choisi par le joueur (0..1), conservé entre les scènes.</summary>
        public static float MasterVolume { get; private set; } = DefaultMasterVolume;

        /// <summary>Audio coupé par M / bouton Select.</summary>
        public static bool Muted { get; private set; }

        /// <summary>Volume réellement appliqué à AudioListener.</summary>
        public static float AppliedVolume => Muted ? 0f : Mathf.Clamp01(MasterVolume);

        /// <summary>Réapplique l'état au démarrage du jeu (après rechargement de domaine).</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void ApplyOnLoad()
        {
            Apply();
        }

        public static void ToggleMute()
        {
            Muted = !Muted;
            Apply();
        }

        public static void SetMuted(bool muted)
        {
            Muted = muted;
            Apply();
        }

        public static void SetMasterVolume(float volume)
        {
            MasterVolume = Mathf.Clamp01(volume);
            Apply();
        }

        /// <summary>Restaure l'état par défaut (tests, réinitialisation des réglages).</summary>
        public static void Reset()
        {
            MasterVolume = DefaultMasterVolume;
            Muted = false;
            Apply();
        }

        public static void Apply()
        {
            AudioListener.volume = AppliedVolume;
            AudioListener.pause = false;
        }
    }
}
