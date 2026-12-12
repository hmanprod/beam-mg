using System;

namespace BeamMG.Simulation.Vehicle
{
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
        public float SlipRatio;
        public float SpinAngle;
        public float AngularVelocity;

        // Paramètres spécifiques à la roue (0 = utiliser les valeurs du véhicule).
        public float RestLength;
        public float SpringK;
        public float DamperC;
        public float Radius;

        // Géométrie et état visuel.
        public Float3 Offset;
        public Float3 LocalRestPosition;
        public Float3 WorldPosition;
        public Float3 ContactNormal;
        public Float3 WorldForward;

        public Wheel(int anchor, bool isFront, bool isLeft, bool isDriven)
        {
            Anchor = anchor;
            IsFront = isFront;
            IsLeft = isLeft;
            IsDriven = isDriven;
        }
    }
}
