using System;

namespace BeamMG.Runtime.SurfaceCircuit
{
    /// <summary>
    /// Données du « Surface Circuit » (tracé Palmela dérivé de TORCS), lues depuis
    /// Assets/_Project/Data/SurfaceCircuit/palmela-derived.json.
    /// Génération hors Unity : tools/track-conversion/convert_torcs_palmela.py.
    /// Champs en PascalCase : noms identiques aux clés JSON (JsonUtility).
    /// </summary>
    [Serializable]
    public sealed class SurfaceCircuitData
    {
        public string Name;
        public string Source;
        public float Scale;
        public float Width;
        public float Length;
        public float GroundSize;
        public SurfaceCircuitSpawn Spawn;
        public SurfaceCircuitStartLine StartLine;
        public SurfaceCircuitSplitMu SplitMu;
        public SurfaceCircuitSector[] Sectors;
        public SurfaceCircuitZone[] Zones;
        public SurfaceCircuitRibbon[] Ribbons;
        public SurfaceCircuitProbe[] Probes;
    }

    /// <summary>Point de spawn : position XZ et cap (degrés, yaw Unity).</summary>
    [Serializable]
    public struct SurfaceCircuitSpawn
    {
        public float X;
        public float Z;
        public float YawDeg;
    }

    /// <summary>Ligne de départ visuelle (travers de la piste), position XZ et cap.</summary>
    [Serializable]
    public struct SurfaceCircuitStartLine
    {
        public float X;
        public float Z;
        public float YawDeg;
    }

    /// <summary>
    /// Segment split-µ (adhérence asymétrique gauche/droite) : repère de lecture
    /// pour les tests et la documentation. Les zones et rubans correspondants sont
    /// déjà décrits dans Zones et Ribbons.
    /// </summary>
    [Serializable]
    public struct SurfaceCircuitSplitMu
    {
        public bool Enabled;
        public int SurfaceLeft;
        public int SurfaceRight;
        public float CenterX;
        public float CenterZ;
        public float YawDeg;
        public float Length;
        public float HalfWidth;
        public float StartDistance;
        public float EndDistance;
    }

    /// <summary>Secteur de surface : portion du tour (distance curviligne depuis le départ).</summary>
    [Serializable]
    public struct SurfaceCircuitSector
    {
        public int Surface;
        public float StartDistance;
        public float Length;
    }

    /// <summary>
    /// Zone physique orientée (OBB au sol) : centre XZ, yaw en degrés,
    /// Length le long de l'axe Z local (sens de parcours), Width le long de X local.
    /// </summary>
    [Serializable]
    public struct SurfaceCircuitZone
    {
        public int Surface;
        public float CenterX;
        public float CenterZ;
        public float YawDeg;
        public float Length;
        public float Width;
    }

    /// <summary>Point du ruban visuel (XZ monde, Y fixé à la hauteur de route par le bootstrap).</summary>
    [Serializable]
    public struct SurfaceCircuitPoint
    {
        public float X;
        public float Z;
    }

    /// <summary>
    /// Ruban visuel d'une surface continue. Points déjà décalés pour les
    /// demi-rubans du split-µ (LateralOffset documentaire : -HalfWidth/2 à gauche,
    /// +HalfWidth/2 à droite).
    /// </summary>
    [Serializable]
    public struct SurfaceCircuitRibbon
    {
        public int Surface;
        public float Width;
        public float LateralOffset;
        public SurfaceCircuitPoint[] Points;
    }

    /// <summary>Point sonde : coordonnées XZ et surface attendue (index de SurfaceType).</summary>
    [Serializable]
    public struct SurfaceCircuitProbe
    {
        public string Label;
        public float X;
        public float Z;
        public int Surface;
    }
}
