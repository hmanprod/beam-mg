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
        public float AntiRollFront;
        public float AntiRollRear;
        public float BrakeBiasFront;
        public float AckermannFactor;

        // Aérodynamique (0 = valeurs par défaut du véhicule : Cd 0,32 / 2,1 m²).
        public float DragCoefficient;
        public float FrontalArea;
        public float DownforceFront;
        public float DownforceRear;

        // Différentiel : 0 partout = ouvert (répartition égale).
        public float DifferentialAntiSlip;
        public float DifferentialAntiSlipTorque;
        public float DifferentialDecelFactor;
        public float DifferentialPreload;
        public float DifferentialMaxLockTorque;
        public TransmissionMode TransmissionMode;
        /// <summary>Échelle du couple de transfert de charge au contact pneu (1 = physique).</summary>
        public float ContactPatchMomentScale = 1f;

        // Inventaire des pièces (étape 2A : métadonnées visuelles ;
        // nodes/beams propres par pièce aux étapes 2B/2C).
        public VehiclePartDefinition[] Parts;
    }

    [Serializable]
    public sealed class VehiclePartDefinition
    {
        public string Id;
        public string Category;
        /// <summary>Nom du groupe OBJ / sous-objet Unity portant cette pièce.</summary>
        public string MeshGroup;
        public string[] BreakGroups;

        // --- 2B : propriété physique exportée par le convertisseur ---
        /// <summary>Vrai si les nodes/beams JBeam de la pièce sont fusionnés dans la simulation.</summary>
        public bool Merged;
        /// <summary>Indices des nodes possédés par la pièce (0 = node partagé/châssis).</summary>
        public int[] Nodes;
        /// <summary>Indices des beams internes à la pièce (deux extrémités possédées).</summary>
        public int[] Beams;
        /// <summary>Indices des attaches cassables vers le reste du véhicule (ou beams fragiles d'une vitre).</summary>
        public int[] AttachBeams;
        public int NodeCount;
        public int BeamCount;
        public int AttachCount;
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
        public float Bounce;
        public float Rebound;
        public float CamberDeg;
        public float ToeDeg;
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

        // Chaîne cinématique (valeurs <= 0 : défauts du Powertrain).
        public float Inertia;
        public float FrictionTorque;
        public float EngineBrakeTorque;
        public int CylinderCount;
        public float Efficiency;
        public float[] GearRatios;
        public float FinalDrive;
        public float ClutchMaxTorque;
        public float ShiftTime;
        public float UpShiftRpm;
        public float DownShiftRpm;
        public float ReverseRatio;
    }
}
