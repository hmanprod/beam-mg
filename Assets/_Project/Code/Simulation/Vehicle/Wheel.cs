using System;

namespace BeamMG.Simulation.Vehicle
{
    /// <summary>Sous-pièces de roue pouvant se détacher séparément (2C).</summary>
    public enum WheelSubPart
    {
        Disc = 0,
        Caliper = 1,
    }

    /// <summary>Une roue pilotée par raycast depuis un node d'ancrage du châssis.</summary>
    public sealed class Wheel
    {
        public int Anchor;
        public bool IsFront;
        public bool IsLeft;
        public bool IsDriven;

        public bool IsGrounded;
        public float Compression;
        public float NormalForce;
        public float SlipAngle;
        /// <summary>Angle de dérive filtré par la longueur de relaxation (rad).</summary>
        public float RelaxedSlipAngle;
        public float SlipRatio;
        public float SpinAngle;
        public float AngularVelocity;

        /// <summary>Couple moteur effectivement affecté à cette roue par le différentiel (Nm).</summary>
        public float DriveTorque;

        // Paramètres spécifiques à la roue (0 = utiliser les valeurs du véhicule).
        public float RestLength;
        public float SpringK;
        public float DamperC;
        public float BounceDamping;
        public float ReboundDamping;
        public float Radius;

        // Géométrie (radians) : carrossage positif = haut penché vers +Right,
        // toe positif = pincement vers le centre du véhicule.
        public float Camber;
        public float Toe;
        public float SteerAngle;

        // Géométrie et état visuel.
        public Float3 Offset;
        public Float3 LocalRestPosition;
        public Float3 WorldPosition;
        public Float3 ContactNormal;
        public Float3 WorldForward;

        // --- Roue arrachée par un impact localisé (2C) ---
        /// <summary>Roue détachée du véhicule : plus de suspension ni de pneu.</summary>
        public bool IsDetached;
        /// <summary>Vitesse du node d'ancrage au moment de l'arrachement (débris).</summary>
        public Float3 DetachVelocity;
        /// <summary>Vitesse de rotation de la roue au moment de l'arrachement (rad/s).</summary>
        public float DetachSpin;

        // --- Sous-pièces de roue détachables séparément (2C) ---
        /// <summary>Disque de frein arraché (seuil plus bas que la roue).</summary>
        public bool IsDiscDetached;
        /// <summary>Étrier de frein arraché (seuil plus haut que la roue).</summary>
        public bool IsCaliperDetached;
        public Float3 DiscDetachVelocity;
        public Float3 CaliperDetachVelocity;

        public Wheel(int anchor, bool isFront, bool isLeft, bool isDriven)
        {
            Anchor = anchor;
            IsFront = isFront;
            IsLeft = isLeft;
            IsDriven = isDriven;
        }
    }
}
