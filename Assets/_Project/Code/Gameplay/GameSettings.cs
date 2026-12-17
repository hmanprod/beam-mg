using System;
using System.IO;
using BeamMG.Runtime.Vehicle;
using UnityEngine;

namespace BeamMG.Gameplay
{
    /// <summary>Données persistantes de la partie (réglages + records).</summary>
    [Serializable]
    public sealed class GameSettingsData
    {
        public float MasterVolume = GameAudio.DefaultMasterVolume;
        public float EngineVolume = GameAudio.DefaultEngineVolume;
        public float SfxVolume = GameAudio.DefaultSfxVolume;
        public bool Muted;
        public bool ShowHud = true;
        /// <summary>Meilleur 0–100 km/h en secondes (0 = aucun record).</summary>
        public float BestZeroToHundred;
        /// <summary>Meilleure distance de freinage 100–0 km/h en mètres (0 = aucun).</summary>
        public float BestBrakingDistance;
    }

    /// <summary>
    /// Sauvegarde JSON des réglages et records dans persistentDataPath.
    /// Le chargement réapplique le volume maître et le mute à GameAudio.
    /// </summary>
    public static class GameSettings
    {
        private const string FileName = "settings.json";

        public static GameSettingsData Data { get; private set; } = new GameSettingsData();

        public static string DefaultPath => Path.Combine(Application.persistentDataPath, FileName);

        /// <summary>Charge le fichier (ou les valeurs par défaut) et applique l'audio.</summary>
        public static void Load(string path = null)
        {
            string file = string.IsNullOrEmpty(path) ? DefaultPath : path;
            GameSettingsData data = null;
            try
            {
                if (File.Exists(file))
                {
                    string json = File.ReadAllText(file);
                    if (!string.IsNullOrWhiteSpace(json))
                        data = JsonUtility.FromJson<GameSettingsData>(json);
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"GameSettings : lecture impossible ({file}) : {exception.Message}");
            }

            Data = data ?? new GameSettingsData();
            Sanitize(Data);
            ApplyAudio();
        }

        /// <summary>Écrit les réglages courants en JSON (crée le dossier au besoin).</summary>
        public static bool Save(string path = null)
        {
            string file = string.IsNullOrEmpty(path) ? DefaultPath : path;
            try
            {
                string directory = Path.GetDirectoryName(file);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);
                Sanitize(Data);
                File.WriteAllText(file, JsonUtility.ToJson(Data, prettyPrint: true));
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"GameSettings : écriture impossible ({file}) : {exception.Message}");
                return false;
            }
        }

        /// <summary>Réinitialise les réglages (sans toucher au fichier tant que Save n'est pas appelé).</summary>
        public static void Reset()
        {
            Data = new GameSettingsData();
            ApplyAudio();
        }

        public static void ApplyAudio()
        {
            GameAudio.SetMasterVolume(Data.MasterVolume);
            GameAudio.SetEngineVolume(Data.EngineVolume);
            GameAudio.SetSfxVolume(Data.SfxVolume);
            GameAudio.SetMuted(Data.Muted);
        }

        /// <summary>Enregistre un résultat 0–100 s'il bat le record. Retourne true si record battu.</summary>
        public static bool RecordZeroToHundred(float seconds)
        {
            if (seconds <= 0f)
                return false;
            if (Data.BestZeroToHundred > 0f && seconds >= Data.BestZeroToHundred)
                return false;
            Data.BestZeroToHundred = seconds;
            return true;
        }

        /// <summary>Enregistre une distance de freinage si elle bat le record. Retourne true si record battu.</summary>
        public static bool RecordBrakingDistance(float meters)
        {
            if (meters <= 0f)
                return false;
            if (Data.BestBrakingDistance > 0f && meters >= Data.BestBrakingDistance)
                return false;
            Data.BestBrakingDistance = meters;
            return true;
        }

        private static void Sanitize(GameSettingsData data)
        {
            if (data == null)
                return;
            data.MasterVolume = Mathf.Clamp01(data.MasterVolume);
            data.EngineVolume = Mathf.Clamp01(data.EngineVolume);
            data.SfxVolume = Mathf.Clamp01(data.SfxVolume);
            if (data.BestZeroToHundred < 0f)
                data.BestZeroToHundred = 0f;
            if (data.BestBrakingDistance < 0f)
                data.BestBrakingDistance = 0f;
        }
    }
}
