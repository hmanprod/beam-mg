using UnityEngine;
using UnityEngine.Audio;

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
        public const float DefaultEngineVolume = 1f;
        public const float DefaultSfxVolume = 1f;
        public const float MuteDecibels = -80f;
        private const string MixerResourcePath = "BeamMG/Audio/BeamMGAudioMixer";

        private static AudioMixer _mixer;
        private static AudioMixerGroup _engineOutputGroup;
        private static AudioMixerGroup _sfxOutputGroup;
        private static bool _mixerLookupDone;

        /// <summary>Volume maître choisi par le joueur (0..1), conservé entre les scènes.</summary>
        public static float MasterVolume { get; private set; } = DefaultMasterVolume;

        /// <summary>Volume du groupe moteur (0..1), multiplié par le maître.</summary>
        public static float EngineVolume { get; private set; } = DefaultEngineVolume;

        /// <summary>Volume du groupe effets (pneus, vent, crash, beams) (0..1).</summary>
        public static float SfxVolume { get; private set; } = DefaultSfxVolume;

        /// <summary>Vrai si l'AudioMixer BeamMGAudioMixer est chargé.</summary>
        public static bool HasMixer
        {
            get
            {
                EnsureMixer();
                return _mixer != null;
            }
        }

        /// <summary>Groupe AudioMixer du moteur (EngineSynth).</summary>
        public static AudioMixerGroup EngineOutputGroup
        {
            get
            {
                EnsureMixer();
                return _engineOutputGroup;
            }
        }

        /// <summary>Groupe AudioMixer des effets (pneus, vent, crash, beams).</summary>
        public static AudioMixerGroup SfxOutputGroup
        {
            get
            {
                EnsureMixer();
                return _sfxOutputGroup;
            }
        }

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

        public static void SetEngineVolume(float volume)
        {
            EngineVolume = Mathf.Clamp01(volume);
            Apply();
        }

        public static void SetSfxVolume(float volume)
        {
            SfxVolume = Mathf.Clamp01(volume);
            Apply();
        }

        /// <summary>Restaure l'état par défaut (tests, réinitialisation des réglages).</summary>
        public static void Reset()
        {
            MasterVolume = DefaultMasterVolume;
            EngineVolume = DefaultEngineVolume;
            SfxVolume = DefaultSfxVolume;
            Muted = false;
            Apply();
        }

        private static void EnsureMixer()
        {
            if (_mixerLookupDone)
                return;
            _mixerLookupDone = true;
            try
            {
                _mixer = Resources.Load<AudioMixer>(MixerResourcePath);
            }
            catch
            {
                _mixer = null;
            }
            if (_mixer == null)
                return;
            AudioMixerGroup[] engineGroups = _mixer.FindMatchingGroups("Engine");
            if (engineGroups != null && engineGroups.Length > 0)
                _engineOutputGroup = engineGroups[0];
            AudioMixerGroup[] sfxGroups = _mixer.FindMatchingGroups("SFX");
            if (sfxGroups != null && sfxGroups.Length > 0)
                _sfxOutputGroup = sfxGroups[0];
        }

        private static float ToDecibels(float linear)
        {
            linear = Mathf.Clamp01(linear);
            return linear <= 0.0001f ? MuteDecibels : Mathf.Log10(linear) * 20f;
        }

        /// <summary>Lit un paramètre exposé du mixer en linéaire (0..1).</summary>
        public static bool TryGetMixerVolume(string parameter, out float linear)
        {
            EnsureMixer();
            linear = 0f;
            if (_mixer == null || string.IsNullOrEmpty(parameter))
                return false;
            if (!_mixer.GetFloat(parameter, out float decibels))
                return false;
            linear = decibels <= MuteDecibels + 0.1f ? 0f : Mathf.Pow(10f, decibels / 20f);
            return true;
        }

        public static void Apply()
        {
            EnsureMixer();
            if (_mixer != null)
            {
                // Le maître, le moteur et les effets passent par les groupes
                // AudioMixer ; AudioListener reste à 1 pour ne pas atténuer deux fois.
                AudioListener.volume = 1f;
                _mixer.SetFloat("MasterVolume", ToDecibels(AppliedVolume));
                _mixer.SetFloat("EngineVolume", ToDecibels(EngineVolume));
                _mixer.SetFloat("SFXVolume", ToDecibels(SfxVolume));
            }
            else
            {
                // Repli sans mixer (asset absent) : comportement historique.
                AudioListener.volume = AppliedVolume;
            }
            AudioListener.pause = false;
        }
    }
}
