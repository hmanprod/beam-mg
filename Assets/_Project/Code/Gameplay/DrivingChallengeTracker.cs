using System;
using System.Globalization;

namespace BeamMG.Gameplay
{
    /// <summary>Défis de conduite disponibles dans la slice verticale.</summary>
    public enum GameScenario
    {
        FreeRoam = 0,
        ZeroToHundred = 1,
        Braking100 = 2,
    }

    /// <summary>
    /// Machine à états des défis (0–100 km/h chronométré, freinage 100–0
    /// mètres). Classe pure C# (sans UnityEngine) pour être testée en EditMode ;
    /// GameDirector l'alimente chaque frame avec la vitesse et les pédales.
    /// </summary>
    public sealed class DrivingChallengeTracker
    {
        public GameScenario Scenario { get; private set; } = GameScenario.FreeRoam;

        /// <summary>Défi en cours de mesure.</summary>
        public bool IsRunning { get; private set; }

        /// <summary>Résultat disponible pour le défi courant (avant ResetRun).</summary>
        public bool HasResult { get; private set; }

        /// <summary>Secondes (0–100) ou mètres (freinage) du dernier résultat.</summary>
        public float CurrentResult { get; private set; }

        /// <summary>Record à battre (secondes ou mètres, 0 = aucun).</summary>
        public float Best { get; set; }

        /// <summary>Texte prêt à afficher dans le HUD.</summary>
        public string Info { get; private set; } = string.Empty;

        private float _standstillTime;
        private float _elapsed;
        private bool _armedForBraking;

        public void SetScenario(GameScenario scenario, float best = 0f)
        {
            Scenario = scenario;
            Best = best;
            ResetRun();
            Info = DefaultInfo();
        }

        /// <summary>Réinitialise la mesure en cours (garde le défi et le record).</summary>
        public void ResetRun()
        {
            IsRunning = false;
            HasResult = false;
            CurrentResult = 0f;
            _standstillTime = 0f;
            _elapsed = 0f;
            _armedForBraking = false;
            Info = DefaultInfo();
        }

        /// <summary>
        /// Avance la mesure. Retourne true au pas exact où un résultat est
        /// obtenu (pour que l'appelant enregistre le record).
        /// </summary>
        public bool Update(float dt, float speedKmh, float throttle, float brake)
        {
            if (dt <= 0f)
                return false;

            switch (Scenario)
            {
                case GameScenario.ZeroToHundred:
                    return UpdateZeroToHundred(dt, speedKmh, throttle, brake);
                case GameScenario.Braking100:
                    return UpdateBraking100(dt, speedKmh, throttle, brake);
                default:
                    Info = DefaultInfo();
                    return false;
            }
        }

        private bool UpdateZeroToHundred(float dt, float speedKmh, float throttle, float brake)
        {
            bool completed = false;
            if (HasResult)
                return false;

            if (!IsRunning)
            {
                if (throttle > 0.1f && speedKmh > 0.5f && speedKmh < 100f)
                {
                    IsRunning = true;
                    _elapsed = 0f;
                }
                else if (speedKmh < 1f && throttle <= 0.1f)
                {
                    _standstillTime += dt;
                    if (_standstillTime > 0.25f)
                        Info = "0–100 : accélérez pour lancer le chrono";
                }
            }

            if (IsRunning)
            {
                _elapsed += dt;
                if (speedKmh >= 100f)
                {
                    IsRunning = false;
                    HasResult = true;
                    CurrentResult = _elapsed;
                    completed = true;
                }
                else if ((brake > 0.3f && speedKmh < 0.3f) || _elapsed > 60f)
                {
                    IsRunning = false;
                    Info = "0–100 : essai annulé";
                }
                else
                {
                    Info = $"0–100 : {_elapsed.ToString("0.00", CultureInfo.InvariantCulture)} s · " +
                           $"{speedKmh.ToString("0", CultureInfo.InvariantCulture)} km/h";
                }
            }

            if (HasResult)
                Info = FormatZeroToHundred();
            return completed;
        }

        private bool UpdateBraking100(float dt, float speedKmh, float throttle, float brake)
        {
            bool completed = false;
            if (HasResult)
                return false;

            if (!IsRunning)
            {
                _armedForBraking = speedKmh >= 99f;
                if (_armedForBraking && brake > 0.3f && throttle < 0.1f)
                {
                    IsRunning = true;
                    _elapsed = 0f;
                    CurrentResult = 0f;
                }
                else
                {
                    Info = _armedForBraking
                        ? "100–0 : freinez (Espace)"
                        : "100–0 : atteignez 100 km/h";
                }
            }

            if (IsRunning)
            {
                _elapsed += dt;
                CurrentResult += Math.Max(0f, speedKmh) / 3.6f * dt;
                if (speedKmh < 1f)
                {
                    IsRunning = false;
                    HasResult = true;
                    completed = true;
                }
                else if (speedKmh > 115f || _elapsed > 15f)
                {
                    IsRunning = false;
                    Info = "100–0 : essai annulé";
                }
                else
                {
                    Info = $"100–0 : {CurrentResult.ToString("0.0", CultureInfo.InvariantCulture)} m · " +
                           $"{speedKmh.ToString("0", CultureInfo.InvariantCulture)} km/h";
                }
            }

            if (HasResult)
                Info = FormatBraking();
            return completed;
        }

        private string DefaultInfo()
        {
            switch (Scenario)
            {
                case GameScenario.ZeroToHundred: return "0–100 : départ arrêté";
                case GameScenario.Braking100: return "100–0 : atteignez 100 km/h";
                default: return "Libre";
            }
        }

        private string FormatZeroToHundred()
        {
            string text = $"0–100 : {CurrentResult.ToString("0.00", CultureInfo.InvariantCulture)} s";
            if (Best > 0f)
                text += $" · record {Best.ToString("0.00", CultureInfo.InvariantCulture)} s";
            return text;
        }

        private string FormatBraking()
        {
            string text = $"100–0 : {CurrentResult.ToString("0.0", CultureInfo.InvariantCulture)} m";
            if (Best > 0f)
                text += $" · record {Best.ToString("0.0", CultureInfo.InvariantCulture)} m";
            return text;
        }
    }
}
