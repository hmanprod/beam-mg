using System;

namespace BeamMG.Simulation.Vehicle
{
    /// <summary>
    /// Définition de véhicule chargée depuis un JSON (format beam-mg).
    /// Les données extraites d'un JBeam restent locales tant qu'aucune licence
    /// n'est obtenue.
    /// </summary>
    [Serializable]
    public sealed class VehicleDefinition
    {
        public string Name;
        public float Mass;
        public VehicleNodeDefinition[] Nodes;
        public VehicleBeamDefinition[] Beams;
        public VehicleWheelDefinition[] Wheels;
        public VehicleEngineDefinition Engine;
    }

    [Serializable]
    public sealed class VehicleNodeDefinition
    {
        public string Id;
        public float X;
        public float Y;
        public float Z;
        public float Mass;
        public float Radius;
        public bool Collision = true;
        public float Friction = 1f;
    }

    [Serializable]
    public sealed class VehicleBeamDefinition
    {
        public int A;
        public int B;
        public float Spring;
        public float Damp;
        public float Deform;
        public float Strength;
    }

    [Serializable]
    public sealed class VehicleWheelDefinition
    {
        public int Anchor;
        public bool IsFront;
        public bool IsLeft;
        public bool IsDriven;
        public float RestLength;
        public float Spring;
        public float Damp;
        public float Radius;
        public float OffsetX;
        public float OffsetY;
        public float OffsetZ;
    }

    [Serializable]
    public sealed class VehicleEngineDefinition
    {
        public float IdleRpm;
        public float MaxRpm;
        public float[] TorqueRpm;
        public float[] TorqueNm;
    }
}
