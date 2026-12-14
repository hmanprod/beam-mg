using System;

namespace BeamMG.Simulation.Vehicle.Tire
{
    public struct TireForces
    {
        /// <summary>Force longitudinale (N), positive en traction.</summary>
        public float Longitudinal;
        /// <summary>Force latérale (N), positive quand le pneu glisse vers +Right (le véhicule la reçoit en sens inverse).</summary>
        public float Lateral;
        /// <summary>Plafond de friction utilisé (N).</summary>
        public float FrictionLimit;
    }

    /// <summary>
    /// Modèle pneu « Magic Formula » compact (inspiration clean-room des
    /// principes Pacejka utilisés par VDrift : glissement pur, sensibilité à la
    /// charge, glissement combiné, carrossage, résistance au roulement).
    /// C# pur, sans UnityEngine.
    /// </summary>
    public sealed class PacejkaTire
    {
        public const float MaxNormalLoad = 20000f;

        // Charge de référence et friction.
        public float NominalLoad = 3500f;
        public float Friction = 1f;
        public float LoadSensitivity = 0.15f;
        public float MinLoadFactor = 0.6f;
        public float MaxLoadFactor = 1.15f;

        // Glissement pur : F = D * sin(C * atan(B*s - E*(B*s - atan(B*s)))).
        public float LongitudinalB = 13f;
        public float LongitudinalC = 1.65f;
        public float LongitudinalE = 0.3f;
        public float LateralB = 18f;
        public float LateralC = 1.45f;
        public float LateralE = 0.25f;
        public float CamberStiffness = 0.6f;

        // Pondération du glissement combiné.
        public float CombinedLongitudinalB = 6f;
        public float CombinedLateralB = 4.5f;

        // Résistance au roulement : mu_rr = cr0 + cr2 * v^2.
        public float RollingResistance = 0.015f;
        public float RollingQuadratic = 6e-6f;

        public float PeakSlipRatio { get; private set; } = 0.12f;
        public float PeakSlipAngle { get; private set; } = 0.1f;
        public float PeakLongitudinalForceAtNominal { get; private set; }
        public float PeakLateralForceAtNominal { get; private set; }

        public PacejkaTire()
        {
            RefreshPeaks();
        }

        /// <summary>Échantillonne les courbes pures pour trouver les pics réels.</summary>
        public void RefreshPeaks()
        {
            float load = MathF.Max(1f, NominalLoad);

            float peakFx = 0f;
            float peakSlip = 0.12f;
            for (int i = 1; i <= 400; i++)
            {
                float slip = i * 0.0025f;
                float fx = LongitudinalForce(slip, load, 1f);
                if (fx > peakFx)
                {
                    peakFx = fx;
                    peakSlip = slip;
                }
            }

            float peakFy = 0f;
            float peakAngle = 0.1f;
            for (int i = 1; i <= 400; i++)
            {
                float angle = i * 0.002f;
                float fy = LateralForce(angle, load, 0f, 1f);
                if (fy > peakFy)
                {
                    peakFy = fy;
                    peakAngle = angle;
                }
            }

            PeakSlipRatio = peakSlip;
            PeakSlipAngle = peakAngle;
            PeakLongitudinalForceAtNominal = peakFx;
            PeakLateralForceAtNominal = peakFy;
        }

        public float PeakForce(float normalForce, float surfaceFriction = 1f)
        {
            float fz = Clamp(normalForce, 0f, MaxNormalLoad);
            if (fz <= 1e-5f)
                return 0f;

            float loadRatio = fz / MathF.Max(1f, NominalLoad);
            float loadFactor = Clamp(
                1f - LoadSensitivity * (loadRatio - 1f),
                MinLoadFactor,
                MaxLoadFactor);
            return Friction * surfaceFriction * loadFactor * fz;
        }

        /// <summary>Force longitudinale pure (N) pour un glissement donné.</summary>
        public float LongitudinalForce(float slipRatio, float normalForce, float surfaceFriction = 1f)
        {
            if (normalForce <= 1e-4f)
                return 0f;

            float d = PeakForce(normalForce, surfaceFriction);
            float x = LongitudinalB * slipRatio;
            float inner = x - LongitudinalE * (x - MathF.Atan(x));
            return d * MathF.Sin(LongitudinalC * MathF.Atan(inner));
        }

        /// <summary>
        /// Force latérale pure (N), positive pour un glissement positif (le
        /// véhicule reçoit l'opposé). Le carrossage positif pousse vers +Right.
        /// </summary>
        public float LateralForce(
            float slipAngle,
            float normalForce,
            float camber = 0f,
            float surfaceFriction = 1f)
        {
            if (normalForce <= 1e-4f)
                return 0f;

            float d = PeakForce(normalForce, surfaceFriction);
            float x = LateralB * slipAngle;
            float inner = x - LateralE * (x - MathF.Atan(x));
            float shape = d * MathF.Sin(LateralC * MathF.Atan(inner));
            // Négatif ici car l'appelant applique -Lateral : un carrossage
            // positif (haut penché à droite) doit pousser vers +Right.
            return shape - CamberStiffness * normalForce * camber * surfaceFriction;
        }

        /// <summary>Évalue les forces combinées d'un pneu.</summary>
        public TireForces Evaluate(
            float normalForce,
            float slipRatio,
            float slipAngle,
            float camber = 0f,
            float surfaceFriction = 1f)
        {
            if (normalForce <= 1e-4f)
                return default;

            float fx0 = LongitudinalForce(slipRatio, normalForce, surfaceFriction);
            float fy0 = LateralForce(slipAngle, normalForce, camber, surfaceFriction);

            float wx = CombinedLongitudinalB * slipAngle;
            float wy = CombinedLateralB * slipRatio;
            float gx = 1f / MathF.Sqrt(1f + wx * wx);
            float gy = 1f / MathF.Sqrt(1f + wy * wy);

            float fx = fx0 * gx;
            float fy = fy0 * gy;
            float limit = PeakForce(normalForce, surfaceFriction);
            float magnitude = MathF.Sqrt(fx * fx + fy * fy);
            if (magnitude > limit && magnitude > 1e-6f)
            {
                float scale = limit / magnitude;
                fx *= scale;
                fy *= scale;
            }

            return new TireForces
            {
                Longitudinal = fx,
                Lateral = fy,
                FrictionLimit = limit,
            };
        }

        public float RollingResistanceCoefficient(float speed)
        {
            return RollingResistance + RollingQuadratic * speed * speed;
        }

        private static float Clamp(float value, float min, float max) =>
            value < min ? min : (value > max ? max : value);
    }
}
