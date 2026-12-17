using System;

namespace BeamMG.Simulation.Audio
{
    /// <summary>
    /// Calcul pur C# de l'intensité de crissement de pneu (P2/audio). Le
    /// crissement ne démarre qu'au-delà du pic d'adhérence latéral (et non
    /// dès 5° de dérive), reste nul à l'arrêt/parking, et distingue patinage
    /// longitudinal, glissement latéral et frein à main.
    /// </summary>
    public static class TireSlipAudio
    {
        public static float ScreechIntensity(
            float lateralSlip,
            float longitudinalSlip,
            float speed,
            float handbrake,
            float surfaceGrip,
            float peakSlipAngle)
        {
            float lateralThreshold = MathF.Max(0.16f, peakSlipAngle * 1.4f);
            float lateralExcess = MathF.Max(0f, lateralSlip - lateralThreshold) / 0.35f;
            float longitudinalExcess = MathF.Max(0f, longitudinalSlip - 0.25f) / 0.5f;
            float handbrakeTerm = handbrake > 0.1f
                ? (Clamp01(handbrake) - 0.1f) * 0.55f
                : 0f;
            float speedFactor = Clamp01((speed - 1.5f) / 7f);
            float raw = lateralExcess * 0.85f + longitudinalExcess * 0.75f + handbrakeTerm;
            return Clamp01(raw * speedFactor * Clamp01(surfaceGrip));
        }

        /// <summary>
        /// Hauteur (pitch AudioSource) du crissement : légèrement plus aigu
        /// quand la vitesse augmente, surtout frein/frein à main tiré.
        /// </summary>
        public static float ScreechPitch(float speed, float brake, float intensity)
        {
            float speedFactor = Clamp01(speed / 35f);
            float brakeFactor = Clamp01(brake);
            float basePitch = 0.82f + 0.14f * Clamp01(intensity);
            return basePitch + 0.18f * speedFactor * (0.45f + 0.55f * brakeFactor);
        }

        private static float Clamp01(float value) => value < 0f ? 0f : (value > 1f ? 1f : value);
    }
}
