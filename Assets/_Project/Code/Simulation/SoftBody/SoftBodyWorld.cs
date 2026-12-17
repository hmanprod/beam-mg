using System;

namespace BeamMG.Simulation.SoftBody
{
    /// <summary>
    /// Solveur soft-body XPBD : nodes, beams, déformation plastique, rupture et
    /// contacts avec un sol plan.
    /// Aucune dépendance à UnityEngine.
    /// </summary>
    public sealed class SoftBodyWorld
    {
        private SoftBodyNode[] _nodes = new SoftBodyNode[64];
        private SoftBodyBeam[] _beams = new SoftBodyBeam[128];
        private bool[] _grounded = new bool[64];
        private float[] _maxStrain = new float[128];
        private Float3[] _forces = new Float3[64];
        private StaticBox[] _staticBoxes = new StaticBox[16];
        private int _staticBoxCount;
        private StaticCylinder[] _staticCylinders = new StaticCylinder[16];
        private int _staticCylinderCount;
        private bool[] _activeBoxes = new bool[16];
        private bool[] _activeCylinders = new bool[16];
        private readonly System.Collections.Generic.List<StaticTriangleMesh> _staticMeshes =
            new System.Collections.Generic.List<StaticTriangleMesh>();
        private Float3 _nodeBoundsMin;
        private Float3 _nodeBoundsMax;
        private float _activeMaxNodeRadius;
        private bool[] _wallContact = new bool[64];
        private Float3[] _wallNormal = new Float3[64];
        private float[] _wallFriction = new float[64];
        private float[] _wallRestitution = new float[64];
        private float[] _wallPenetration = new float[64];
        private Float3[] _preSolveVelocity = new Float3[64];
        private Float3[] _restPositions = new Float3[64];
        private float[] _nodeImpactSpeed = new float[64];
        private float[] _nodeImpactTimer = new float[64];
        private byte[] _nodeImpactSource = new byte[64];
        private bool[] _damageZone = new bool[64];
        private int[] _bfsDistance = new int[64];
        private int[] _bfsQueue = new int[64];
        private int[] _adjOffset = Array.Empty<int>();
        private int[] _adjNodes = Array.Empty<int>();
        private int _adjBeamCount = -1;
        private int _adjNodeCount = -1;

        // Dégâts véhicule-véhicule : contacts accumulés par node pendant la
        // frame (SoftBodyWorldCollision.Resolve) puis appliqués localement.
        private float[] _vehiclePendingImpact = new float[64];
        private bool[] _vehiclePendingActive = new bool[64];
        private float _vehicleSessionIdle;
        private float _vehicleSessionPeak;

        private int _nodeCount;
        private int _beamCount;

        // Détachement progressif : composantes du sous-graphe de beams
        // structuraux (incassables ou très résistants) reliées au châssis
        // principal par des beams « attaches » cassables.
        private int[] _structuralPart = Array.Empty<int>();
        private int[] _partNodeCount = Array.Empty<int>();
        private int[] _bridgeOffset = Array.Empty<int>();
        private int[] _bridgeBeams = Array.Empty<int>();
        private int _detachPartCount;
        private SoftBodyPart[] _parts = Array.Empty<SoftBodyPart>();
        private int _detachBeamCount = -1;

        public Float3 Gravity = new Float3(0f, -9.81f, 0f);
        public float GroundHeight;
        public float GroundFriction = 0.9f;
        public float GroundRestitution;
        public float GlobalDamping = 0.1f;
        public float PlasticCreep = 0.05f;
        public float MaxVelocity = 200f;
        public float MaxPosition = 10000f;
        public int Substeps = 12;
        public int Iterations = 8;
        /// <summary>
        /// Pas de temps de référence pour Substeps (0 = nombre fixe par appel).
        /// Si renseigné (1/60 pour les véhicules), le nombre de sous-pas est
        /// proportionnel à deltaTime afin que le pas interne reste constant :
        /// un appel à 1/120 fait moitié moins de sous-pas qu'à 1/60.
        /// </summary>
        public float SubstepsReferenceDeltaTime;

        /// <summary>
        /// Vitesse normale minimale (m/s) d'un contact de node (mur, sol,
        /// véhicule) pour que ce node soit marqué comme impact et autorise la
        /// déformation/rupture des beams proches. En dessous (et a fortiori
        /// sans contact), les efforts des pneus, du frein à main ou des
        /// virages restent purement élastiques : pas de voiture « en papier ».
        /// </summary>
        public float ImpactDamageMinSpeed = 4.5f;
        /// <summary>
        /// Vitesse verticale minimale (m/s) d'un node frappant le sol pour
        /// autoriser des dégâts. Plus haute que pour les murs : râper le
        /// plancher / talonner en glissant (frein à main, spin) ne doit pas
        /// abîmer la caisse ; seul un atterrissage violent ou un tonneau compte.
        /// </summary>
        public float GroundImpactDamageMinSpeed = 7f;
        /// <summary>Durée (s) pendant laquelle un node marqué reste une source de dégâts.</summary>
        public float ImpactMemorySeconds = 0.12f;
        /// <summary>
        /// Rayon (en nombre de beams) autour des nodes marqués où les beams
        /// peuvent se déformer ou casser : les dégâts restent localisés au
        /// point d'impact au lieu de toucher toute la voiture.
        /// </summary>
        public int DamagePropagationHops = 2;

        // Dégâts des collisions véhicule-véhicule (appliqués localement aux
        // beams proches des nodes en contact : écrasement + ruptures des
        // beams les plus faibles, au lieu de laisser la résolution d'impulsions
        // entre nodes faire exploser toute la caisse).
        /// <summary>Vitesse d'approche minimale (m/s) pour qu'un contact entre véhicules marque/dispense des dégâts.</summary>
        public float VehicleDamageMinSpeed = 2.5f;
        /// <summary>Vitesse d'approche (m/s) à partir de laquelle des beams commencent à casser.</summary>
        public float VehicleImpactBreakThreshold = 5f;
        /// <summary>Nombre de beams cassés par (m/s) au-dessus du seuil (les plus faibles de la zone).</summary>
        public float VehicleImpactBreakPerSpeed = 1f;
        /// <summary>Écrasement maximal (fraction de longueur au repos) des beams au contact.</summary>
        public float VehicleImpactDentMax = 0.05f;
        /// <summary>Rayon (en beams) de la zone écrasée autour des nodes en contact.</summary>
        public int VehicleDamageHops = 2;

        /// <summary>
        /// Rupture en chaîne : quand au moins cette fraction des attaches
        /// cassables d'une pièce est rompue, les attaches restantes cèdent et
        /// la pièce se détache.
        /// </summary>
        public bool ProgressiveDetachment = true;

        /// <summary>
        /// Charnières 2C : les ouvrants (portes, capot, malle) qui atteignent
        /// leur seuil d'attaches rompues restent retenus par deux attaches
        /// (axe) et une butée fragile, au lieu de s'envoler immédiatement.
        /// Désactivé par défaut pour les tests de détachement génériques ;
        /// activé par SoftBodyVehicle.CreateFromDefinition.
        /// </summary>
        public bool HingesEnabled;

        /// <summary>Résistance des deux beams de charnière (sous 5 = encore cassables).</summary>
        public float HingeBeamBreakStrain = 4.5f;

        /// <summary>Résistance de la butée d'ouverture (cède quand l'ouvrant s'ouvre).</summary>
        public float HingeStrapBreakStrain = 1.2f;

        // --- Ouverture interactive des ouvrants (2C) ---
        /// <summary>Angles maximaux par catégorie (degrés).</summary>
        public float HingeDoorMaxAngleDegrees = 65f;
        public float HingeHoodMaxAngleDegrees = 50f;
        public float HingeTailgateMaxAngleDegrees = 70f;
        /// <summary>Vitesse angulaire d'ouverture/fermeture (rad/s).</summary>
        public float HingeAngularSpeed = 2.4f;
        public float DetachBridgeFraction = 0.5f;

        public int NodeCount => _nodeCount;
        public int BeamCount => _beamCount;
        public int StaticMeshCount => _staticMeshes.Count;
        public SoftBodyNode[] Nodes => _nodes;
        public SoftBodyBeam[] Beams => _beams;
        public Float3[] Forces => _forces;

        /// <summary>Nombre de beams cassés pendant le dernier Step.</summary>
        public int BrokenBeamsThisStep { get; private set; }
        /// <summary>Nombre total de beams cassés depuis la création du monde.</summary>
        public int BrokenBeamCount { get; private set; }
        public int LastBrokenBeamIndex { get; private set; } = -1;
        /// <summary>Vitesse d'impact maximale contre le décor pendant le dernier Step (m/s).</summary>
        public float ImpactSpeedThisStep { get; private set; }
        /// <summary>Plus grande déformation de beam mesurée pendant le dernier Step.</summary>
        public float MaxStrainThisStep { get; private set; }

        /// <summary>Origine du dernier dégât : 0 aucun, 1 mur/obstacle, 2 sol, 3 véhicule.</summary>
        public int LastDamageSource { get; private set; }
        /// <summary>Vitesse d'impact (m/s) associée au dernier dégât.</summary>
        public float LastDamageImpactSpeed { get; private set; }
        public float LastDamageX { get; private set; }
        public float LastDamageZ { get; private set; }
        /// <summary>Compteur d'événements de dégâts (pour l'affichage HUD).</summary>
        public int DamageEventCount { get; private set; }

        /// <summary>Déclenché avec l'index du beam qui vient de casser.</summary>
        public event Action<int> BeamBroken;

        /// <summary>Pièce sémantique détachée (2B) ou brisée (vitre/optique, 2C).</summary>
        public event Action<SoftBodyPart> PartBroken;

        /// <summary>Nombre de pièces sémantiques suivies (0 = véhicule sans inventaire, détachement générique).</summary>
        public int PartCount => _parts.Length;

        public SoftBodyPart GetPart(int index) =>
            index >= 0 && index < _parts.Length ? _parts[index] : null;

        /// <summary>
        /// Enregistre les pièces sémantiques (2B). Dès qu'il y en a, le
        /// détachement générique par composantes est désactivé au profit des
        /// attaches explicites de chaque pièce (AttachBeams).
        /// </summary>
        public void SetParts(SoftBodyPart[] parts)
        {
            if (parts == null || parts.Length == 0)
            {
                _parts = Array.Empty<SoftBodyPart>();
                return;
            }

            // Copie défensive : le tableau de l'appelant peut être réutilisé.
            _parts = new SoftBodyPart[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                _parts[i] = parts[i] ?? new SoftBodyPart
                {
                    Id = $"part_{i}",
                    Category = "Other",
                };
                _parts[i].ResetState();
            }
        }

        /// <summary>
        /// Désigne à l'avance l'axe de charnière des ouvrants (paire d'attaches
        /// à l'extrémité de la pièce, la plus éloignée de son centroïde) et
        /// protège ces deux attaches pour qu'elles survivent aux petits chocs.
        /// À appeler après SetParts et après RepairAllBeams.
        /// </summary>
        public void PrepareHinges()
        {
            if (!HingesEnabled)
                return;
            for (int i = 0; i < _parts.Length; i++)
                DesignateHinge(_parts[i]);
            BuildHingeSatellites();
            for (int i = 0; i < _parts.Length; i++)
                CacheHingeClosedPose(_parts[i]);
        }

        private void CacheHingeClosedPose(SoftBodyPart part)
        {
            if (!part.CanHinge || !part.HasHingeAxis || part.HingeBeams.Length != 2)
                return;
            int beamA = part.HingeBeams[0];
            int beamB = part.HingeBeams[1];
            if (beamA < 0 || beamA >= _beamCount || beamB < 0 || beamB >= _beamCount)
                return;
            int bodyAIdx = BodyEndpoint(part, beamA);
            int bodyBIdx = BodyEndpoint(part, beamB);
            Float3 origin = _nodes[bodyAIdx].Position;
            Float3 axis = _nodes[bodyBIdx].Position - origin;
            if (axis.SqrMagnitude < 1e-8f)
                return;
            axis = axis.Normalized;

            int bestRef = -1;
            float bestDistance = -1f;
            for (int i = 0; i < _nodeCount; i++)
            {
                if (i == bodyAIdx || i == bodyBIdx || IsPartNode(part, i) ||
                    IsSatelliteNode(part, i))
                    continue;
                Float3 rel = _nodes[i].Position - origin;
                Float3 perp = rel - axis * Float3.Dot(rel, axis);
                float distance = perp.SqrMagnitude;
                if (distance > bestDistance)
                {
                    bestDistance = distance;
                    bestRef = i;
                }
            }
            Float3 uAxis;
            Float3 vAxis;
            if (bestRef < 0 || bestDistance < 1e-6f)
            {
                // Repli (corps sans node hors axe, ex. fixture de test) :
                // repère fixe monde perpendiculaire à l'axe.
                Float3 candidate = MathF.Abs(axis.Y) < 0.9f
                    ? new Float3(0f, 1f, 0f)
                    : new Float3(1f, 0f, 0f);
                uAxis = candidate - axis * Float3.Dot(candidate, axis);
                if (uAxis.SqrMagnitude < 1e-8f)
                    return;
                uAxis = uAxis.Normalized;
                vAxis = Float3.Cross(axis, uAxis);
                part.HingeWorldFrame = true;
                part.HingeWorldU = uAxis;
                part.HingeWorldV = vAxis;
                part.HingeRefNode = -1;
            }
            else
            {
                Float3 refRel = _nodes[bestRef].Position - origin;
                uAxis = refRel - axis * Float3.Dot(refRel, axis);
                if (uAxis.SqrMagnitude < 1e-8f)
                    return;
                uAxis = uAxis.Normalized;
                vAxis = Float3.Cross(axis, uAxis);
                part.HingeWorldFrame = false;
                part.HingeRefNode = bestRef;
            }

            var rigid = new System.Collections.Generic.List<int>(part.Nodes.Length);
            for (int k = 0; k < part.Nodes.Length; k++)
            {
                if (!rigid.Contains(part.Nodes[k]))
                    rigid.Add(part.Nodes[k]);
            }
            for (int s = 0; s < part.HingeSatellites.Length; s++)
            {
                int[] nodes = part.HingeSatellites[s].Nodes;
                for (int k = 0; k < nodes.Length; k++)
                {
                    if (!rigid.Contains(nodes[k]))
                        rigid.Add(nodes[k]);
                }
            }

            Float3[] locals = new Float3[rigid.Count];
            for (int k = 0; k < rigid.Count; k++)
            {
                int nodeIndex = rigid[k];
                if (nodeIndex < 0 || nodeIndex >= _nodeCount)
                    continue;
                Float3 rel = _nodes[nodeIndex].Position - origin;
                locals[k] = new Float3(
                    Float3.Dot(rel, uAxis),
                    Float3.Dot(rel, vAxis),
                    Float3.Dot(rel, axis));
            }
            part.HingeRigidNodes = rigid.ToArray();
            part.HingeClosedLocal = locals;
        }

        private void ApplyHingePose(SoftBodyPart part, float angle, float angularDeltaSigned, float deltaTime)
        {
            if (part.HingeRigidNodes.Length == 0 ||
                part.HingeClosedLocal.Length != part.HingeRigidNodes.Length ||
                part.HingeBeams.Length != 2)
                return;
            int beamA = part.HingeBeams[0];
            int beamB = part.HingeBeams[1];
            if (beamA < 0 || beamA >= _beamCount || beamB < 0 || beamB >= _beamCount)
                return;
            int bodyAIdx = BodyEndpoint(part, beamA);
            int bodyBIdx = BodyEndpoint(part, beamB);
            Float3 origin = _nodes[bodyAIdx].Position;
            Float3 axis = _nodes[bodyBIdx].Position - origin;
            if (axis.SqrMagnitude < 1e-8f)
                return;
            axis = axis.Normalized;
            Float3 uAxis;
            Float3 vAxis;
            if (part.HingeWorldFrame)
            {
                uAxis = part.HingeWorldU;
                vAxis = part.HingeWorldV;
            }
            else
            {
                if (part.HingeRefNode < 0 || part.HingeRefNode >= _nodeCount)
                    return;
                Float3 refRel = _nodes[part.HingeRefNode].Position - origin;
                uAxis = refRel - axis * Float3.Dot(refRel, axis);
                if (uAxis.SqrMagnitude < 1e-8f)
                    return;
                uAxis = uAxis.Normalized;
                vAxis = Float3.Cross(axis, uAxis);
            }
            Float3 bodyVelocity = (_nodes[bodyAIdx].Velocity + _nodes[bodyBIdx].Velocity) * 0.5f;
            float signedAngle = angle * part.HingeOpenSign;
            float cos = MathF.Cos(signedAngle);
            float sin = MathF.Sin(signedAngle);
            float angularRate = deltaTime > 1e-5f ? angularDeltaSigned / deltaTime : 0f;

            for (int k = 0; k < part.HingeRigidNodes.Length; k++)
            {
                int nodeIndex = part.HingeRigidNodes[k];
                if (nodeIndex < 0 || nodeIndex >= _nodeCount)
                    continue;
                Float3 local = part.HingeClosedLocal[k];
                float u = local.X * cos - local.Y * sin;
                float v = local.X * sin + local.Y * cos;
                Float3 position = origin + uAxis * u + vAxis * v + axis * local.Z;
                ref SoftBodyNode node = ref _nodes[nodeIndex];
                node.Position = position;
                node.PreviousPosition = position;
                Float3 radial = position - origin;
                node.Velocity = bodyVelocity + Float3.Cross(axis, radial) * angularRate;
            }
        }

        /// <summary>
        /// Repère les pièces satellites (rétroviseurs) dont toutes les attaches
        /// vont à un ouvrant : elles doivent tourner avec lui sans être
        /// supprimées ni détachées.
        /// </summary>
        private void BuildHingeSatellites()
        {
            for (int i = 0; i < _parts.Length; i++)
            {
                SoftBodyPart part = _parts[i];
                if (!part.CanHinge)
                    continue;
                var satellites = new System.Collections.Generic.List<SoftBodyPart>();
                for (int j = 0; j < _parts.Length; j++)
                {
                    SoftBodyPart other = _parts[j];
                    if (other == part || other.Nodes.Length == 0 || other.AttachBeams.Length == 0)
                        continue;
                    if (other.IsDetached || other.IsShattered || other.IsGlass || other.IsLight)
                        continue;
                    bool attachedToPart = true;
                    for (int k = 0; k < other.AttachBeams.Length; k++)
                    {
                        int beamIndex = other.AttachBeams[k];
                        if (beamIndex < 0 || beamIndex >= _beamCount)
                        {
                            attachedToPart = false;
                            break;
                        }
                        ref SoftBodyBeam beam = ref _beams[beamIndex];
                        bool aInPart = IsPartNode(part, beam.NodeA);
                        bool bInPart = IsPartNode(part, beam.NodeB);
                        bool aInOther = IsPartNode(other, beam.NodeA);
                        bool bInOther = IsPartNode(other, beam.NodeB);
                        bool connects = (aInPart && bInOther) || (bInPart && aInOther);
                        if (!connects)
                        {
                            attachedToPart = false;
                            break;
                        }
                    }
                    if (attachedToPart)
                        satellites.Add(other);
                }
                part.HingeSatellites = satellites.ToArray();
            }
        }

        private bool IsSatelliteNode(SoftBodyPart part, int nodeIndex)
        {
            for (int i = 0; i < part.HingeSatellites.Length; i++)
            {
                if (IsPartNode(part.HingeSatellites[i], nodeIndex))
                    return true;
            }
            return false;
        }

        private void DesignateHinge(SoftBodyPart part)
        {
            if (part == null || !part.CanHinge)
                return;

            var candidates = new System.Collections.Generic.List<int>(part.AttachBeams.Length);
            for (int k = 0; k < part.AttachBeams.Length; k++)
            {
                int beamIndex = part.AttachBeams[k];
                if (beamIndex < 0 || beamIndex >= _beamCount)
                    continue;
                ref SoftBodyBeam beam = ref _beams[beamIndex];
                if (IsPartNode(part, beam.NodeA) == IsPartNode(part, beam.NodeB))
                    continue;
                candidates.Add(beamIndex);
            }
            if (candidates.Count < 3)
                return;

            Float3 centroid = Float3.Zero;
            for (int i = 0; i < candidates.Count; i++)
                centroid += _nodes[PartEndpoint(part, candidates[i])].Position;
            centroid = centroid / candidates.Count;

            if (!FindHingePair(part, candidates, centroid, out int bestA, out int bestB))
                return;

            part.HingeBeams = new[] { bestA, bestB };
            for (int k = 0; k < 2; k++)
            {
                ref SoftBodyBeam beam = ref _beams[part.HingeBeams[k]];
                beam.BreakStrain = MathF.Max(beam.BreakStrain, HingeBeamBreakStrain);
            }
            InitializeHingeGeometry(part);
        }

        private void InitializeHingeGeometry(SoftBodyPart part)
        {
            part.HasHingeAxis = false;
            part.IsUserControlled = false;
            part.HingeAngle = 0f;
            part.HingeTargetAngle = 0f;
            part.HingeSuppressedBeams = Array.Empty<int>();
            if (part.HingeBeams.Length != 2)
                return;

            int beamA = part.HingeBeams[0];
            int beamB = part.HingeBeams[1];
            if (beamA < 0 || beamA >= _beamCount || beamB < 0 || beamB >= _beamCount)
                return;

            int bodyANode = BodyEndpoint(part, beamA);
            int bodyBNode = BodyEndpoint(part, beamB);
            int partANode = PartEndpoint(part, beamA);
            int partBNode = PartEndpoint(part, beamB);
            Float3 bodyA = _nodes[bodyANode].Position;
            Float3 bodyB = _nodes[bodyBNode].Position;
            Float3 axis = bodyB - bodyA;
            if (axis.SqrMagnitude < 1e-8f)
                axis = _nodes[partBNode].Position - _nodes[partANode].Position;
            if (axis.SqrMagnitude < 1e-8f)
                return;
            axis = axis.Normalized;

            Float3 partCentroid = Float3.Zero;
            int partNodeCount = 0;
            for (int k = 0; k < part.Nodes.Length; k++)
            {
                int nodeIndex = part.Nodes[k];
                if (nodeIndex < 0 || nodeIndex >= _nodeCount)
                    continue;
                partCentroid += _nodes[nodeIndex].Position;
                partNodeCount++;
            }
            if (partNodeCount == 0)
                return;
            partCentroid = partCentroid / partNodeCount;

            Float3 hingeMid = (bodyA + bodyB) * 0.5f;
            Float3 tangent = Float3.Cross(axis, partCentroid - hingeMid);
            float sign;
            if (MathF.Abs(axis.Y) > 0.5f)
            {
                // Charnière verticale (portes) : ouvrir vers l'extérieur.
                Float3 bodySum = Float3.Zero;
                int bodyCount = 0;
                for (int i = 0; i < _nodeCount; i++)
                {
                    if (IsPartNode(part, i))
                        continue;
                    bodySum += _nodes[i].Position;
                    bodyCount++;
                }
                Float3 bodyCenter = bodyCount > 0 ? bodySum / bodyCount : hingeMid;
                Float3 outward = partCentroid - bodyCenter;
                float dot = Float3.Dot(tangent, outward);
                sign = MathF.Abs(dot) > 1e-4f ? (dot >= 0f ? 1f : -1f)
                    : (tangent.Y >= 0f ? 1f : -1f);
            }
            else
            {
                // Charnière horizontale (capot, malle) : lever l'ouvrant.
                sign = MathF.Abs(tangent.Y) > 1e-4f
                    ? (tangent.Y >= 0f ? 1f : -1f)
                    : 1f;
            }

            string category = part.Category ?? string.Empty;
            float maxDegrees = string.Equals(category, "Hood", StringComparison.OrdinalIgnoreCase)
                ? HingeHoodMaxAngleDegrees
                : string.Equals(category, "Tailgate", StringComparison.OrdinalIgnoreCase)
                    ? HingeTailgateMaxAngleDegrees
                    : HingeDoorMaxAngleDegrees;

            part.HingeOpenSign = sign;
            part.HingeMaxAngle = MathF.Max(0f, maxDegrees) * (MathF.PI / 180f);
            part.HasHingeAxis = true;
        }

        private bool CanControlHinge(SoftBodyPart part)
        {
            if (!HingesEnabled || part == null || !part.HasHingeAxis || !part.CanHinge)
                return false;
            if (part.IsDetached || part.IsShattered || part.HingeBeams.Length != 2)
                return false;
            for (int k = 0; k < 2; k++)
            {
                int beamIndex = part.HingeBeams[k];
                if (beamIndex < 0 || beamIndex >= _beamCount || _beams[beamIndex].IsBroken)
                    return false;
            }
            if (part.IsUserControlled)
                return true;
            if (part.IsHinged)
                return false; // charnière passive de crash : non pilotable
            // Un ouvrant déjà endommagé ne s'ouvre pas proprement à la main.
            for (int k = 0; k < part.AttachBeams.Length; k++)
            {
                int beamIndex = part.AttachBeams[k];
                if (beamIndex == part.HingeBeams[0] || beamIndex == part.HingeBeams[1])
                    continue;
                if (beamIndex >= 0 && beamIndex < _beamCount && _beams[beamIndex].IsBroken)
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Ouvre ou ferme tous les ouvrants pilotables (O). Sans effet sur les
        /// ouvrants déjà détachés ou pendants après un crash.
        /// </summary>
        public bool ToggleOuvrants()
        {
            if (!HingesEnabled || _parts.Length == 0)
                return false;
            bool anyOpen = false;
            for (int i = 0; i < _parts.Length; i++)
            {
                SoftBodyPart part = _parts[i];
                if (CanControlHinge(part) && part.IsUserControlled)
                {
                    anyOpen = true;
                    break;
                }
            }
            bool open = !anyOpen;
            bool changed = false;
            for (int i = 0; i < _parts.Length; i++)
            {
                if (SetOuvrantOpen(_parts[i], open))
                    changed = true;
            }
            return changed;
        }

        /// <summary>Ouvre (true) ou ferme (false) un ouvrant pilotable.</summary>
        public bool SetOuvrantOpen(SoftBodyPart part, bool open)
        {
            if (!CanControlHinge(part))
                return false;
            if (!open)
            {
                if (!part.IsUserControlled)
                    return false;
                if (part.HingeTargetAngle == 0f && part.HingeAngle <= 1e-4f)
                {
                    FinishClosingHinge(part);
                    return true;
                }
                part.HingeTargetAngle = 0f;
                return true;
            }

            if (part.IsUserControlled)
            {
                if (part.HingeTargetAngle >= part.HingeMaxAngle - 1e-5f)
                    return false;
                part.HingeTargetAngle = part.HingeMaxAngle;
                return true;
            }

            var suppressed = new System.Collections.Generic.List<int>();
            for (int k = 0; k < part.AttachBeams.Length; k++)
            {
                int beamIndex = part.AttachBeams[k];
                if (beamIndex == part.HingeBeams[0] || beamIndex == part.HingeBeams[1])
                    continue;
                if (beamIndex < 0 || beamIndex >= _beamCount)
                    continue;
                if (_beams[beamIndex].IsBroken)
                    continue;
                // Les liens vers un satellite (rétroviseur) restent actifs :
                // le satellite tourne avec l'ouvrant.
                ref SoftBodyBeam attachBeam = ref _beams[beamIndex];
                if (IsSatelliteNode(part, attachBeam.NodeA) ||
                    IsSatelliteNode(part, attachBeam.NodeB))
                    continue;
                suppressed.Add(beamIndex);
            }
            if (suppressed.Count == 0)
                return false;

            // Suppression sans compteur ni événement de casse : ouvrir une
            // portière n'est pas un dégât.
            for (int k = 0; k < suppressed.Count; k++)
                _beams[suppressed[k]].IsBroken = true;

            part.HingeSuppressedBeams = suppressed.ToArray();
            part.IsUserControlled = true;
            part.IsHinged = true;
            part.StrapBeam = -1;
            part.HingeAngle = 0f;
            part.HingeTargetAngle = part.HingeMaxAngle;
            part.BrokenAttachCount = CountBrokenAttaches(part);
            return true;
        }

        private void FinishClosingHinge(SoftBodyPart part)
        {
            // Remet d'abord l'ouvrant (et ses satellites) exactement à sa pose
            // fermée dans le repère de charnière courant : les attaches
            // restaurées retrouvent leur longueur de repos sans à-coup.
            ApplyHingePose(part, 0f, 0f, 0f);
            for (int k = 0; k < part.HingeSuppressedBeams.Length; k++)
            {
                int beamIndex = part.HingeSuppressedBeams[k];
                if (beamIndex < 0 || beamIndex >= _beamCount)
                    continue;
                ref SoftBodyBeam beam = ref _beams[beamIndex];
                beam.IsBroken = false;
                beam.RestLength = beam.InitialRestLength;
                beam.BreakStrain = beam.InitialBreakStrain;
                _maxStrain[beamIndex] = 0f;
            }
            part.HingeSuppressedBeams = Array.Empty<int>();
            part.IsUserControlled = false;
            part.IsHinged = false;
            part.StrapBeam = -1;
            part.HingeAngle = 0f;
            part.HingeTargetAngle = 0f;
            part.BrokenAttachCount = CountBrokenAttaches(part);
        }

        private void UpdateUserHinges(float deltaTime)
        {
            if (!HingesEnabled || _parts.Length == 0 || deltaTime <= 0f)
                return;
            float maxStep = MathF.Max(0f, HingeAngularSpeed) * deltaTime;
            for (int p = 0; p < _parts.Length; p++)
            {
                SoftBodyPart part = _parts[p];
                if (!part.IsUserControlled)
                    continue;
                if (part.IsDetached || part.IsShattered || !part.HasHingeAxis)
                {
                    part.IsUserControlled = false;
                    part.HingeTargetAngle = 0f;
                    continue;
                }

                bool hingeIntact = true;
                for (int k = 0; k < part.HingeBeams.Length; k++)
                {
                    int beamIndex = part.HingeBeams[k];
                    if (beamIndex < 0 || beamIndex >= _beamCount || _beams[beamIndex].IsBroken)
                    {
                        hingeIntact = false;
                        break;
                    }
                }
                if (!hingeIntact)
                {
                    part.IsUserControlled = false;
                    part.HingeTargetAngle = 0f;
                    part.HingeAngle = 0f;
                    part.HingeSuppressedBeams = Array.Empty<int>();
                    continue;
                }

                float target = ClampValue(part.HingeTargetAngle, 0f, part.HingeMaxAngle);
                float oldAngle = part.HingeAngle;
                float newAngle = oldAngle;
                if (target > oldAngle)
                    newAngle = MathF.Min(target, oldAngle + maxStep);
                else if (target < oldAngle)
                    newAngle = MathF.Max(target, oldAngle - maxStep);

                float angularDeltaSigned = (newAngle - oldAngle) * part.HingeOpenSign;
                ApplyHingePose(part, newAngle, angularDeltaSigned, deltaTime);
                part.HingeAngle = newAngle;

                if (part.HingeTargetAngle <= 0f && part.HingeAngle <= 1e-4f)
                    FinishClosingHinge(part);
            }
        }

        private bool FindHingePair(
            SoftBodyPart part,
            System.Collections.Generic.List<int> candidates,
            Float3 centroid,
            out int bestA,
            out int bestB)
        {
            bestA = -1;
            bestB = -1;
            float bestScore = float.MinValue;
            for (int i = 0; i < candidates.Count; i++)
            {
                int a = candidates[i];
                int partA = PartEndpoint(part, a);
                int bodyA = BodyEndpoint(part, a);
                float distanceA = (_nodes[partA].Position - centroid).Magnitude;
                for (int j = i + 1; j < candidates.Count; j++)
                {
                    int b = candidates[j];
                    int partB = PartEndpoint(part, b);
                    int bodyB = BodyEndpoint(part, b);
                    // Deux attaches partageant un node ne forment pas un axe.
                    if (partA == partB || bodyA == bodyB)
                        continue;
                    float distanceB = (_nodes[partB].Position - centroid).Magnitude;
                    float score = (distanceA + distanceB) * 0.5f;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestA = a;
                        bestB = b;
                    }
                }
            }
            return bestA >= 0 && bestB >= 0;
        }

        public ref SoftBodyNode NodeAt(int index) => ref _nodes[index];
        public ref SoftBodyBeam BeamAt(int index) => ref _beams[index];

        public void AddForce(int nodeIndex, Float3 force)
        {
            if (nodeIndex < 0 || nodeIndex >= _nodeCount)
                throw new ArgumentOutOfRangeException(nameof(nodeIndex));

            _forces[nodeIndex] += force;
        }

        public void ClearForces() => Array.Clear(_forces, 0, _nodeCount);



        /// <summary>
        /// Marque un node précis comme impacté (collision véhicule-véhicule
        /// résolue hors du Step, ou impact scripté) : seuls les beams proches
        /// de ce node pourront se déformer ou casser.
        /// </summary>
        public void NotifyNodeImpact(int nodeIndex, float normalSpeed)
        {
            NotifyNodeImpact(nodeIndex, normalSpeed, 1);
        }

        /// <summary>Vitesse d'impact normal (m/s) mémorisée pour ce node (0 si aucun).</summary>
        public float NodeImpactSpeed(int nodeIndex) =>
            nodeIndex >= 0 && nodeIndex < _nodeCount ? _nodeImpactSpeed[nodeIndex] : 0f;

        /// <summary>Source du dernier impact du node : 1 mur, 2 sol, 3 véhicule.</summary>
        public byte NodeImpactSource(int nodeIndex) =>
            nodeIndex >= 0 && nodeIndex < _nodeCount ? _nodeImpactSource[nodeIndex] : (byte)0;

        /// <param name="source">1 = mur/obstacle, 2 = sol, 3 = véhicule.</param>
        public void NotifyNodeImpact(int nodeIndex, float normalSpeed, byte source)
        {
            if (nodeIndex < 0 || nodeIndex >= _nodeCount)
                return;
            if (normalSpeed < ImpactDamageMinSpeed)
                return;

            // Un contact déjà en cours ne relance pas la fenêtre de dégâts
            // (sinon un frottement ou un contact prolongé finit par ronger
            // toute la voiture). Seule une frappe nettement plus forte
            // rouvre la fenêtre.
            bool active = _nodeImpactTimer[nodeIndex] > 0f;
            if (active && normalSpeed < _nodeImpactSpeed[nodeIndex] * 1.5f + 1f)
                return;

            _nodeImpactSpeed[nodeIndex] = normalSpeed;
            _nodeImpactTimer[nodeIndex] = ImpactMemorySeconds;
            _nodeImpactSource[nodeIndex] = source;
        }

        /// <summary>
        /// Impact scripté / externe global : marque tous les nodes comme
        /// impactés (outils, tests, dégâts scénarisés).
        /// </summary>
        public void NotifyExternalImpact(float speed)
        {
            if (speed < ImpactDamageMinSpeed)
                return;
            for (int i = 0; i < _nodeCount; i++)
                NotifyNodeImpact(i, speed);
        }

        /// <summary>Casse un beam immédiatement (dégâts scriptés, tests, événements).</summary>
        public bool BreakBeam(int index)
        {
            if (index < 0 || index >= _beamCount)
                return false;

            ref SoftBodyBeam beam = ref _beams[index];
            if (beam.IsBroken)
                return false;

            beam.IsBroken = true;
            BrokenBeamsThisStep++;
            BrokenBeamCount++;
            LastBrokenBeamIndex = index;
            BeamBroken?.Invoke(index);
            return true;
        }

        /// <summary>
        /// Répare tous les beams (longueur au repos, dégâts et compteurs
        /// remis à zéro). Utilisé par le reset du véhicule.
        /// </summary>
        public void RepairAllBeams()
        {
            for (int i = 0; i < _beamCount; i++)
            {
                ref SoftBodyBeam beam = ref _beams[i];
                beam.IsBroken = false;
                beam.RestLength = beam.InitialRestLength;
                beam.BreakStrain = beam.InitialBreakStrain;
                _maxStrain[i] = 0f;
            }

            BrokenBeamCount = 0;
            BrokenBeamsThisStep = 0;
            LastBrokenBeamIndex = -1;
            Array.Clear(_nodeImpactSpeed, 0, _nodeCount);
            Array.Clear(_nodeImpactTimer, 0, _nodeCount);
            Array.Clear(_nodeImpactSource, 0, _nodeCount);
            Array.Clear(_damageZone, 0, _nodeCount);
            LastDamageSource = 0;
            LastDamageImpactSpeed = 0f;
            LastDamageX = 0f;
            LastDamageZ = 0f;
            DamageEventCount = 0;
            for (int i = 0; i < _parts.Length; i++)
                _parts[i].ResetState();
        }

        public int AddStaticBox(
            Float3 center,
            Float3 halfExtents,
            Float3 axisX,
            Float3 axisY,
            Float3 axisZ,
            float friction = 0.6f,
            float restitution = 0f)
        {
            EnsureStaticBoxCapacity(_staticBoxCount + 1);

            _staticBoxes[_staticBoxCount] = new StaticBox
            {
                Center = center,
                HalfExtents = new Float3(
                    MathF.Abs(halfExtents.X),
                    MathF.Abs(halfExtents.Y),
                    MathF.Abs(halfExtents.Z)),
                AxisX = axisX.SqrMagnitude > 1e-8f ? axisX.Normalized : new Float3(1f, 0f, 0f),
                AxisY = axisY.SqrMagnitude > 1e-8f ? axisY.Normalized : new Float3(0f, 1f, 0f),
                AxisZ = axisZ.SqrMagnitude > 1e-8f ? axisZ.Normalized : new Float3(0f, 0f, 1f),
                Friction = Clamp01(friction),
                Restitution = Clamp01(restitution),
            };

            return _staticBoxCount++;
        }

        public int AddStaticCylinder(
            Float3 center,
            float radius,
            float height,
            Float3 axis,
            float friction = 0.6f,
            float restitution = 0f)
        {
            EnsureStaticCylinderCapacity(_staticCylinderCount + 1);

            Float3 unitAxis = axis.SqrMagnitude > 1e-8f
                ? axis.Normalized
                : new Float3(0f, 1f, 0f);
            Float3 helper = MathF.Abs(Float3.Dot(unitAxis, Float3.Up)) > 0.9f
                ? new Float3(1f, 0f, 0f)
                : Float3.Up;
            Float3 axisX = Float3.Cross(helper, unitAxis).Normalized;
            Float3 axisZ = Float3.Cross(unitAxis, axisX).Normalized;

            _staticCylinders[_staticCylinderCount] = new StaticCylinder
            {
                Center = center,
                Axis = unitAxis,
                AxisX = axisX,
                AxisZ = axisZ,
                Radius = MathF.Max(0f, radius),
                HalfHeight = MathF.Max(0f, height) * 0.5f,
                Friction = Clamp01(friction),
                Restitution = Clamp01(restitution),
            };

            return _staticCylinderCount++;
        }

        /// <summary>
        /// Enregistre un maillage statique triangulaire (sommets et indices en
        /// coordonnées monde). Retourne son index, ou -1 si invalide.
        /// </summary>
        public int AddStaticTriangleMesh(
            Float3[] vertices,
            int[] triangles,
            float friction = 0.6f,
            float restitution = 0f)
        {
            StaticTriangleMesh mesh = StaticTriangleMesh.Build(
                vertices,
                triangles,
                Clamp01(friction),
                Clamp01(restitution));
            if (mesh == null)
                return -1;

            _staticMeshes.Add(mesh);
            return _staticMeshes.Count - 1;
        }

        public void ResetVelocities()
        {
            for (int i = 0; i < _nodeCount; i++)
            {
                ref SoftBodyNode node = ref _nodes[i];
                node.Velocity = Float3.Zero;
                node.PreviousPosition = node.Position;
            }

            ClearForces();
        }

        /// <summary>
        /// Cherche la surface de support la plus haute sous une position (sol + boîtes).
        /// Utilisé par les roues raycast pour grimper les rampes.
        /// </summary>
        public bool TrySampleSupport(Float3 position, out Float3 supportPoint, out Float3 normal)
        {
            supportPoint = new Float3(position.X, GroundHeight, position.Z);
            normal = new Float3(0f, 1f, 0f);

            for (int i = 0; i < _staticBoxCount; i++)
            {
                ref StaticBox box = ref _staticBoxes[i];

                Float3 local = position - box.Center;
                float lx = Float3.Dot(local, box.AxisX);
                float lz = Float3.Dot(local, box.AxisZ);

                if (MathF.Abs(lx) > box.HalfExtents.X || MathF.Abs(lz) > box.HalfExtents.Z)
                    continue;

                Float3 top = box.Center
                             + box.AxisX * lx
                             + box.AxisY * box.HalfExtents.Y
                             + box.AxisZ * lz;

                // Ignore les faces trop hautes (murs) : une roue ne doit pas
                // grimper instantanément sur le sommet d'un mur.
                if (top.Y <= position.Y + 0.4f && top.Y > supportPoint.Y + 1e-4f)
                {
                    supportPoint = top;
                    normal = box.AxisY;
                }
            }

            for (int i = 0; i < _staticCylinderCount; i++)
            {
                ref StaticCylinder cylinder = ref _staticCylinders[i];

                // Seuls les cylindres verticaux servent de surface de roulement
                // (cônes, piles de pneus). Les poteaux restent des obstacles.
                if (MathF.Abs(cylinder.Axis.Y) < 0.9f)
                    continue;

                Float3 delta = position - cylinder.Center;
                float dx = delta.X;
                float dz = delta.Z;
                if (dx * dx + dz * dz > cylinder.Radius * cylinder.Radius)
                    continue;

                float topY = cylinder.Center.Y +
                             cylinder.HalfHeight * MathF.Sign(cylinder.Axis.Y);
                if (topY <= position.Y + 0.4f && topY > supportPoint.Y + 1e-4f)
                {
                    supportPoint = new Float3(position.X, topY, position.Z);
                    normal = new Float3(0f, 1f, 0f);
                }
            }

            for (int m = 0; m < _staticMeshes.Count; m++)
            {
                StaticTriangleMesh mesh = _staticMeshes[m];
                int cell = mesh.CellIndexAt(position);
                int start = mesh.CellOffsets[cell];
                int end = mesh.CellOffsets[cell + 1];

                for (int k = start; k < end; k++)
                {
                    int t = mesh.CellTriangles[k] * 3;
                    Float3 a = mesh.Vertices[mesh.Triangles[t]];
                    Float3 b = mesh.Vertices[mesh.Triangles[t + 1]];
                    Float3 c = mesh.Vertices[mesh.Triangles[t + 2]];

                    float x1 = b.X - a.X, z1 = b.Z - a.Z;
                    float x2 = c.X - a.X, z2 = c.Z - a.Z;
                    float det = x1 * z2 - x2 * z1;
                    if (MathF.Abs(det) < 1e-7f)
                        continue;

                    float px = position.X - a.X;
                    float pz = position.Z - a.Z;
                    float u = (px * z2 - x2 * pz) / det;
                    float v = (x1 * pz - px * z1) / det;
                    if (u < -1e-4f || v < -1e-4f || u + v > 1.0001f)
                        continue;

                    float y = a.Y + u * (b.Y - a.Y) + v * (c.Y - a.Y);
                    if (y > position.Y + 0.4f || y <= supportPoint.Y + 1e-4f)
                        continue;

                    Float3 triNormal = Float3.Cross(b - a, c - a);
                    if (triNormal.SqrMagnitude < 1e-10f)
                        continue;
                    triNormal = triNormal.Normalized;
                    if (triNormal.Y < 0f)
                        triNormal = triNormal * -1f;

                    supportPoint = new Float3(position.X, y, position.Z);
                    normal = triNormal;
                }
            }

            return true;
        }

        public int AddNode(
            Float3 position,
            float mass,
            float radius = 0.05f,
            float friction = 1f,
            bool collision = true)
        {
            EnsureNodeCapacity(_nodeCount + 1);

            _nodes[_nodeCount] = new SoftBodyNode
            {
                Position = position,
                PreviousPosition = position,
                Velocity = Float3.Zero,
                InverseMass = mass > 0f ? 1f / mass : 0f,
                Radius = Math.Max(0f, radius),
                Friction = Clamp01(friction),
                Collision = collision,
            };
            _grounded[_nodeCount] = false;
            _restPositions[_nodeCount] = position;
            return _nodeCount++;
        }

        /// <param name="restLength">Longueur de repos. Valeur négative = distance actuelle.</param>
        public int AddBeam(
            int nodeA,
            int nodeB,
            float restLength = -1f,
            float compliance = 0f,
            float damping = 0f,
            float yieldStrain = 0.05f,
            float breakStrain = 10f)
        {
            if (nodeA < 0 || nodeA >= _nodeCount)
                throw new ArgumentOutOfRangeException(nameof(nodeA));
            if (nodeB < 0 || nodeB >= _nodeCount)
                throw new ArgumentOutOfRangeException(nameof(nodeB));
            if (nodeA == nodeB)
                throw new ArgumentException("Un beam ne peut pas relier un node à lui-même.");

            EnsureBeamCapacity(_beamCount + 1);

            if (restLength < 0f)
                restLength = (_nodes[nodeB].Position - _nodes[nodeA].Position).Magnitude;

            _beams[_beamCount] = new SoftBodyBeam
            {
                NodeA = nodeA,
                NodeB = nodeB,
                RestLength = Math.Max(1e-4f, restLength),
                InitialRestLength = Math.Max(1e-4f, restLength),
                Compliance = Math.Max(0f, compliance),
                Damping = Clamp01(damping),
                YieldStrain = Math.Max(0f, yieldStrain),
                BreakStrain = Math.Max(0f, breakStrain),
                InitialBreakStrain = Math.Max(0f, breakStrain),
                IsBroken = false,
            };
            return _beamCount++;
        }

        public void Translate(Float3 offset)
        {
            for (int i = 0; i < _nodeCount; i++)
            {
                ref SoftBodyNode node = ref _nodes[i];
                node.Position += offset;
                node.PreviousPosition += offset;
                _restPositions[i] += offset;
            }
        }

        /// <summary>
        /// Remet les nodes dans leur géométrie d'origine (positions au repos,
        /// vitesses nulles). Utilisé par le reset/réparation du véhicule.
        /// </summary>
        public void ResetToRest()
        {
            for (int i = 0; i < _nodeCount; i++)
            {
                ref SoftBodyNode node = ref _nodes[i];
                node.Position = _restPositions[i];
                node.PreviousPosition = _restPositions[i];
                node.Velocity = Float3.Zero;
            }

            ClearForces();
            ImpactSpeedThisStep = 0f;
            Array.Clear(_nodeImpactSpeed, 0, _nodeCount);
            Array.Clear(_nodeImpactTimer, 0, _nodeCount);
            Array.Clear(_nodeImpactSource, 0, _nodeCount);
            Array.Clear(_damageZone, 0, _nodeCount);
            LastDamageSource = 0;
            LastDamageImpactSpeed = 0f;
            LastDamageX = 0f;
            LastDamageZ = 0f;
            DamageEventCount = 0;
            Array.Clear(_vehiclePendingActive, 0, _nodeCount);
            Array.Clear(_vehiclePendingImpact, 0, _nodeCount);
            _vehicleSessionIdle = 0f;
            _vehicleSessionPeak = 0f;
        }

        public void Step(float deltaTime)
        {
            if (deltaTime <= 0f || _nodeCount == 0)
                return;

            int substeps = Math.Max(1, Substeps);
            if (SubstepsReferenceDeltaTime > 1e-5f)
            {
                substeps = Math.Max(1, (int)MathF.Round(
                    Substeps * deltaTime / SubstepsReferenceDeltaTime));
            }
            float dt = deltaTime / substeps;

            Array.Clear(_grounded, 0, _nodeCount);
            UpdateStaticContactCulling();
            for (int i = 0; i < _nodeCount; i++)
            {
                if (_nodeImpactTimer[i] <= 0f)
                    continue;
                _nodeImpactTimer[i] -= deltaTime;
                if (_nodeImpactTimer[i] <= 0f)
                {
                    _nodeImpactTimer[i] = 0f;
                    _nodeImpactSpeed[i] = 0f;
                    _nodeImpactSource[i] = 0;
                }
            }

            if (_vehicleSessionIdle > 0f)
            {
                _vehicleSessionIdle -= deltaTime;
                if (_vehicleSessionIdle <= 0f)
                {
                    _vehicleSessionIdle = 0f;
                    _vehicleSessionPeak = 0f;
                }
            }

            BrokenBeamsThisStep = 0;
            ImpactSpeedThisStep = 0f;
            MaxStrainThisStep = 0f;

            for (int s = 0; s < substeps; s++)
            {
                Array.Clear(_maxStrain, 0, _beamCount);
                Array.Clear(_wallContact, 0, _nodeCount);
                Array.Clear(_wallPenetration, 0, _nodeCount);

                Integrate(dt);
                CaptureStrains();

                int iterations = Math.Max(0, Iterations);
                for (int it = 0; it < iterations; it++)
                {
                    SolveDistanceConstraints(dt);
                    SolveGroundContacts();
                    SolveStaticBoxes();
                    SolveStaticCylinders();
                    SolveStaticTriangleMeshes();
                }

                FinalizeVelocities(dt);
                ApplyBeamDamping();
                ApplyYieldAndBreak();
                Sanitize();
            }

            UpdateUserHinges(deltaTime);
            ApplyGroundFriction(deltaTime);
            ClearForces();
        }

        private void Integrate(float dt)
        {
            float damping = 1f / (1f + Math.Max(0f, GlobalDamping) * dt);

            for (int i = 0; i < _nodeCount; i++)
            {
                ref SoftBodyNode node = ref _nodes[i];
                if (node.IsStatic)
                    continue;

                node.Velocity += (Gravity + _forces[i] * node.InverseMass) * dt;
                node.Velocity *= damping;
                _preSolveVelocity[i] = node.Velocity;
                node.PreviousPosition = node.Position;
                node.Position += node.Velocity * dt;
            }
        }

        private void CaptureStrains()
        {
            for (int i = 0; i < _beamCount; i++)
            {
                ref SoftBodyBeam beam = ref _beams[i];
                if (beam.IsBroken || beam.RestLength <= 1e-5f)
                    continue;

                Float3 delta = _nodes[beam.NodeB].Position - _nodes[beam.NodeA].Position;
                float strain = MathF.Abs((delta.Magnitude - beam.RestLength) / beam.RestLength);
                if (strain > _maxStrain[i])
                    _maxStrain[i] = strain;
            }
        }

        private void SolveDistanceConstraints(float dt)
        {
            float invDt2 = 1f / (dt * dt);

            for (int i = 0; i < _beamCount; i++)
            {
                ref SoftBodyBeam beam = ref _beams[i];
                if (beam.IsBroken)
                    continue;

                ref SoftBodyNode a = ref _nodes[beam.NodeA];
                ref SoftBodyNode b = ref _nodes[beam.NodeB];

                float wA = a.InverseMass;
                float wB = b.InverseMass;
                float wSum = wA + wB;
                if (wSum <= 0f)
                    continue;

                Float3 delta = b.Position - a.Position;
                float distance = delta.Magnitude;
                if (distance < 1e-6f)
                    continue;

                Float3 direction = delta / distance;
                float constraint = distance - beam.RestLength;
                float alpha = beam.Compliance * invDt2;
                float lambda = constraint / (wSum + alpha);

                a.Position += direction * (wA * lambda);
                b.Position -= direction * (wB * lambda);
            }
        }

        private void SolveGroundContacts()
        {
            for (int i = 0; i < _nodeCount; i++)
            {
                ref SoftBodyNode node = ref _nodes[i];
                if (node.IsStatic || !node.Collision)
                    continue;

                float minY = GroundHeight + node.Radius;
                if (node.Position.Y < minY)
                {
                    node.Position.Y = minY;
                    _grounded[i] = true;
                }
            }
        }

        private void UpdateStaticContactCulling()
        {
            if (_nodeCount == 0)
            {
                Array.Clear(_activeBoxes, 0, _staticBoxCount);
                Array.Clear(_activeCylinders, 0, _staticCylinderCount);
                return;
            }

            _nodeBoundsMin = _nodes[0].Position;
            _nodeBoundsMax = _nodes[0].Position;
            float maxNodeRadius = _nodes[0].Radius;

            for (int i = 1; i < _nodeCount; i++)
            {
                Float3 position = _nodes[i].Position;
                _nodeBoundsMin = new Float3(
                    MathF.Min(_nodeBoundsMin.X, position.X),
                    MathF.Min(_nodeBoundsMin.Y, position.Y),
                    MathF.Min(_nodeBoundsMin.Z, position.Z));
                _nodeBoundsMax = new Float3(
                    MathF.Max(_nodeBoundsMax.X, position.X),
                    MathF.Max(_nodeBoundsMax.Y, position.Y),
                    MathF.Max(_nodeBoundsMax.Z, position.Z));
                maxNodeRadius = MathF.Max(maxNodeRadius, _nodes[i].Radius);
            }

            _activeMaxNodeRadius = maxNodeRadius;

            for (int i = 0; i < _staticBoxCount; i++)
            {
                ref StaticBox box = ref _staticBoxes[i];
                float radius = box.HalfExtents.Magnitude + maxNodeRadius;
                _activeBoxes[i] = OverlapsBounds(
                    box.Center,
                    radius,
                    _nodeBoundsMin,
                    _nodeBoundsMax);
            }

            for (int i = 0; i < _staticCylinderCount; i++)
            {
                ref StaticCylinder cylinder = ref _staticCylinders[i];
                float radius = MathF.Sqrt(
                    cylinder.Radius * cylinder.Radius +
                    cylinder.HalfHeight * cylinder.HalfHeight) + maxNodeRadius;
                _activeCylinders[i] = OverlapsBounds(
                    cylinder.Center,
                    radius,
                    _nodeBoundsMin,
                    _nodeBoundsMax);
            }
        }

        private static bool OverlapsBounds(
            Float3 center,
            float radius,
            Float3 boundsMin,
            Float3 boundsMax)
        {
            float dx = MathF.Max(
                0f,
                MathF.Max(boundsMin.X - center.X, center.X - boundsMax.X));
            float dy = MathF.Max(
                0f,
                MathF.Max(boundsMin.Y - center.Y, center.Y - boundsMax.Y));
            float dz = MathF.Max(
                0f,
                MathF.Max(boundsMin.Z - center.Z, center.Z - boundsMax.Z));

            return dx * dx + dy * dy + dz * dz <= radius * radius;
        }

        private void SolveStaticBoxes()
        {
            if (_staticBoxCount == 0)
                return;

            for (int i = 0; i < _nodeCount; i++)
            {
                ref SoftBodyNode node = ref _nodes[i];
                if (node.IsStatic || !node.Collision)
                    continue;

                float radius = node.Radius;

                for (int b = 0; b < _staticBoxCount; b++)
                {
                    if (!_activeBoxes[b])
                        continue;

                    ref StaticBox box = ref _staticBoxes[b];

                    Float3 offset = node.Position - box.Center;
                    float lx = Float3.Dot(offset, box.AxisX);
                    float ly = Float3.Dot(offset, box.AxisY);
                    float lz = Float3.Dot(offset, box.AxisZ);

                    float cx = ClampValue(lx, -box.HalfExtents.X, box.HalfExtents.X);
                    float cy = ClampValue(ly, -box.HalfExtents.Y, box.HalfExtents.Y);
                    float cz = ClampValue(lz, -box.HalfExtents.Z, box.HalfExtents.Z);

                    Float3 closest = box.Center
                        + box.AxisX * cx
                        + box.AxisY * cy
                        + box.AxisZ * cz;

                    Float3 delta = node.Position - closest;
                    float distanceSq = delta.SqrMagnitude;
                    if (distanceSq > radius * radius)
                        continue;

                    Float3 normal;
                    float penetration;

                    if (distanceSq > 1e-8f)
                    {
                        float distance = MathF.Sqrt(distanceSq);
                        normal = delta / distance;
                        penetration = radius - distance;
                    }
                    else
                    {
                        // Node inside the box: push through the nearest face.
                        float dx = box.HalfExtents.X - MathF.Abs(lx);
                        float dy = box.HalfExtents.Y - MathF.Abs(ly);
                        float dz = box.HalfExtents.Z - MathF.Abs(lz);

                        if (dx <= dy && dx <= dz)
                        {
                            normal = box.AxisX * (lx >= 0f ? 1f : -1f);
                            penetration = dx + radius;
                        }
                        else if (dy <= dz)
                        {
                            normal = box.AxisY * (ly >= 0f ? 1f : -1f);
                            penetration = dy + radius;
                        }
                        else
                        {
                            normal = box.AxisZ * (lz >= 0f ? 1f : -1f);
                            penetration = dz + radius;
                        }
                    }

                    node.Position += normal * penetration;
                    _wallContact[i] = true;
                    _wallNormal[i] = normal;
                    _wallFriction[i] = box.Friction;
                    _wallRestitution[i] = box.Restitution;
                    _wallPenetration[i] = MathF.Max(_wallPenetration[i], penetration);
                }
            }
        }

        private void SolveStaticCylinders()
        {
            if (_staticCylinderCount == 0)
                return;

            for (int i = 0; i < _nodeCount; i++)
            {
                ref SoftBodyNode node = ref _nodes[i];
                if (node.IsStatic || !node.Collision)
                    continue;

                float nodeRadius = node.Radius;

                for (int c = 0; c < _staticCylinderCount; c++)
                {
                    if (!_activeCylinders[c])
                        continue;

                    ref StaticCylinder cylinder = ref _staticCylinders[c];

                    Float3 offset = node.Position - cylinder.Center;
                    float axial = Float3.Dot(offset, cylinder.Axis);
                    Float3 radial = offset - cylinder.Axis * axial;
                    float radialLength = radial.Magnitude;

                    Float3 radialDirection;
                    if (radialLength > 1e-6f)
                        radialDirection = radial / radialLength;
                    else
                        radialDirection = cylinder.AxisX;

                    Float3 normal;
                    float penetration;

                    bool inside = radialLength <= cylinder.Radius &&
                                  MathF.Abs(axial) <= cylinder.HalfHeight;

                    if (inside)
                    {
                        // Node dans le cylindre : sortir par la face la plus proche.
                        float radialPenetration = cylinder.Radius - radialLength;
                        float axialPenetration =
                            cylinder.HalfHeight - MathF.Abs(axial);

                        if (radialPenetration <= axialPenetration)
                        {
                            normal = radialDirection;
                            penetration = radialPenetration + nodeRadius;
                        }
                        else
                        {
                            normal = cylinder.Axis * (axial >= 0f ? 1f : -1f);
                            penetration = axialPenetration + nodeRadius;
                        }
                    }
                    else
                    {
                        float clampedAxial = ClampValue(
                            axial,
                            -cylinder.HalfHeight,
                            cylinder.HalfHeight);
                        float clampedRadial = MathF.Min(
                            radialLength,
                            cylinder.Radius);

                        Float3 closest = cylinder.Center
                            + cylinder.Axis * clampedAxial
                            + radialDirection * clampedRadial;

                        Float3 delta = node.Position - closest;
                        float distanceSq = delta.SqrMagnitude;
                        if (distanceSq > nodeRadius * nodeRadius)
                            continue;

                        if (distanceSq > 1e-8f)
                        {
                            float distance = MathF.Sqrt(distanceSq);
                            normal = delta / distance;
                            penetration = nodeRadius - distance;
                        }
                        else
                        {
                            normal = radialDirection;
                            penetration = nodeRadius;
                        }
                    }

                    node.Position += normal * penetration;
                    _wallContact[i] = true;
                    _wallNormal[i] = normal;
                    _wallFriction[i] = cylinder.Friction;
                    _wallRestitution[i] = cylinder.Restitution;
                    _wallPenetration[i] = MathF.Max(_wallPenetration[i], penetration);
                }
            }
        }

        private void SolveStaticTriangleMeshes()
        {
            if (_staticMeshes.Count == 0)
                return;

            float maxRadius = _activeMaxNodeRadius;

            for (int m = 0; m < _staticMeshes.Count; m++)
            {
                StaticTriangleMesh mesh = _staticMeshes[m];
                // Marge de cellule : le maillage doit être actif avant que le
                // node n'entre dans son rayon, sinon un pas rapide peut le
                // traverser avant l'activation.
                float margin = maxRadius + mesh.CellSize;

                // Broad-phase AABB globale.
                if (_nodeBoundsMax.X + margin < mesh.Min.X ||
                    _nodeBoundsMin.X - margin > mesh.Max.X ||
                    _nodeBoundsMax.Y + margin < mesh.Min.Y ||
                    _nodeBoundsMin.Y - margin > mesh.Max.Y ||
                    _nodeBoundsMax.Z + margin < mesh.Min.Z ||
                    _nodeBoundsMin.Z - margin > mesh.Max.Z)
                    continue;

                for (int i = 0; i < _nodeCount; i++)
                {
                    ref SoftBodyNode node = ref _nodes[i];
                    if (node.IsStatic || !node.Collision)
                        continue;

                    float radius = node.Radius;
                    int cell = mesh.CellIndexAt(node.Position);
                    int start = mesh.CellOffsets[cell];
                    int end = mesh.CellOffsets[cell + 1];

                    for (int k = start; k < end; k++)
                    {
                        int t = mesh.CellTriangles[k] * 3;
                        Float3 a = mesh.Vertices[mesh.Triangles[t]];
                        Float3 b = mesh.Vertices[mesh.Triangles[t + 1]];
                        Float3 c = mesh.Vertices[mesh.Triangles[t + 2]];

                        Float3 closest = StaticTriangleMesh.ClosestPointOnTriangle(
                            node.Position, a, b, c);
                        Float3 delta = node.Position - closest;
                        float distanceSq = delta.SqrMagnitude;
                        if (distanceSq > radius * radius)
                            continue;

                        Float3 normal;
                        float penetration;

                        if (distanceSq > 1e-8f)
                        {
                            float distance = MathF.Sqrt(distanceSq);
                            normal = delta / distance;
                            penetration = radius - distance;
                        }
                        else
                        {
                            Float3 faceNormal = Float3.Cross(b - a, c - a);
                            if (faceNormal.SqrMagnitude < 1e-10f)
                                continue;

                            faceNormal = faceNormal.Normalized;
                            if (Float3.Dot(node.Position - a, faceNormal) < 0f)
                                faceNormal = faceNormal * -1f;
                            normal = faceNormal;
                            penetration = radius;
                        }

                        node.Position += normal * penetration;
                        _wallContact[i] = true;
                        _wallNormal[i] = normal;
                        _wallFriction[i] = mesh.Friction;
                        _wallRestitution[i] = mesh.Restitution;
                        _wallPenetration[i] = MathF.Max(_wallPenetration[i], penetration);
                    }
                }
            }
        }

        private void FinalizeVelocities(float dt)
        {
            float invDt = 1f / dt;
            float maxSpeedSq = MaxVelocity * MaxVelocity;

            for (int i = 0; i < _nodeCount; i++)
            {
                ref SoftBodyNode node = ref _nodes[i];
                if (node.IsStatic)
                    continue;

                Float3 velocity = (node.Position - node.PreviousPosition) * invDt;

                if (_grounded[i])
                {
                    velocity.Y = MathF.Abs(velocity.Y) * Clamp01(GroundRestitution);
                    float groundImpact = -_preSolveVelocity[i].Y;
                    if (groundImpact > ImpactSpeedThisStep)
                        ImpactSpeedThisStep = groundImpact;
                    if (groundImpact >= GroundImpactDamageMinSpeed)
                        NotifyNodeImpact(i, groundImpact, 2);
                }

                if (_wallContact[i])
                {
                    Float3 normal = _wallNormal[i];
                    float preNormal = Float3.Dot(_preSolveVelocity[i], normal);
                    float postNormal = Float3.Dot(velocity, normal);
                    float normalBudget = 0f;

                    if (preNormal < 0f)
                    {
                        float wallImpact = -preNormal;
                        if (wallImpact > ImpactSpeedThisStep)
                            ImpactSpeedThisStep = wallImpact;
                        NotifyNodeImpact(i, wallImpact, 1);

                        // Rebond sur la vitesse normale d'avant résolution
                        // (la projection de position, elle, annule la vitesse).
                        float restitution = Clamp01(_wallRestitution[i]);
                        float bounce = MathF.Abs(preNormal) > 0.5f
                            ? restitution
                            : 0f;
                        velocity -= normal * postNormal;
                        velocity += normal * (-preNormal * bounce);
                        normalBudget = MathF.Max(
                            MathF.Abs(preNormal),
                            _wallPenetration[i] / MathF.Max(dt, 1e-5f));
                    }
                    else if (postNormal < 0f)
                    {
                        velocity -= normal * postNormal;
                        normalBudget = MathF.Abs(postNormal) +
                                       _wallPenetration[i] / MathF.Max(dt, 1e-5f);
                    }

                    // Friction de Coulomb simplifiée : l'impulsion tangentielle
                    // est plafonnée à mu * impulsion normale.
                    if (normalBudget > 0f)
                    {
                        Float3 normalVelocity = normal * Float3.Dot(velocity, normal);
                        Float3 tangent = velocity - normalVelocity;
                        float tangentSpeed = tangent.Magnitude;
                        if (tangentSpeed > 1e-5f)
                        {
                            float friction = Clamp01(_wallFriction[i]);
                            float maxDelta = friction * normalBudget;
                            float scale = MathF.Max(0f, 1f - maxDelta / tangentSpeed);
                            velocity = normalVelocity + tangent * scale;
                        }
                    }

                    velocity *= 0.995f;
                }

                if (velocity.SqrMagnitude > maxSpeedSq)
                    velocity = velocity.Normalized * MaxVelocity;

                node.Velocity = velocity;
            }
        }

        private void ApplyGroundFriction(float deltaTime)
        {
            float friction = Clamp01(GroundFriction) * Math.Min(1f, deltaTime * 8f);

            for (int i = 0; i < _nodeCount; i++)
            {
                ref SoftBodyNode node = ref _nodes[i];
                if (!_grounded[i] || node.IsStatic)
                    continue;

                float localFriction = Clamp01(friction * node.Friction);
                node.Velocity.X *= 1f - localFriction;
                node.Velocity.Z *= 1f - localFriction;
            }
        }

        private void ApplyBeamDamping()
        {
            for (int i = 0; i < _beamCount; i++)
            {
                ref SoftBodyBeam beam = ref _beams[i];
                if (beam.IsBroken || beam.Damping <= 0f)
                    continue;

                ref SoftBodyNode a = ref _nodes[beam.NodeA];
                ref SoftBodyNode b = ref _nodes[beam.NodeB];

                float wSum = a.InverseMass + b.InverseMass;
                if (wSum <= 0f)
                    continue;

                Float3 delta = b.Position - a.Position;
                float distance = delta.Magnitude;
                if (distance < 1e-6f)
                    continue;

                Float3 direction = delta / distance;
                float relativeSpeed = Float3.Dot(b.Velocity - a.Velocity, direction);
                float impulse = -relativeSpeed * beam.Damping;

                a.Velocity -= direction * (impulse * a.InverseMass / wSum);
                b.Velocity += direction * (impulse * b.InverseMass / wSum);
            }
        }

        /// <summary>Début de frame de résolution des contacts véhicule-véhicule.</summary>
        public void BeginVehicleContactFrame()
        {
            for (int i = 0; i < _nodeCount; i++)
            {
                _vehiclePendingActive[i] = false;
                _vehiclePendingImpact[i] = 0f;
            }
        }

        /// <summary>Signale un node en contact avec un autre véhicule (vitesse d'approche en m/s).</summary>
        public void ReportVehicleContact(int nodeIndex, float approachSpeed)
        {
            if (nodeIndex < 0 || nodeIndex >= _nodeCount)
                return;
            if (approachSpeed < VehicleDamageMinSpeed)
                return;
            if (!_vehiclePendingActive[nodeIndex] ||
                approachSpeed > _vehiclePendingImpact[nodeIndex])
            {
                _vehiclePendingActive[nodeIndex] = true;
                _vehiclePendingImpact[nodeIndex] = approachSpeed;
            }
        }

        /// <summary>
        /// Applique les dégâts localisés du contact véhicule-véhicule de la
        /// frame. Une seule fois par « session » de contact (ou si une frappe
        /// nettement plus forte survient) pour éviter qu'un contact prolongé
        /// ne ronge la voiture image après image.
        /// </summary>
        public void EndVehicleContactDamage()
        {
            float frameMax = 0f;
            for (int i = 0; i < _nodeCount; i++)
            {
                if (_vehiclePendingActive[i] && _vehiclePendingImpact[i] > frameMax)
                    frameMax = _vehiclePendingImpact[i];
            }

            if (frameMax < VehicleDamageMinSpeed)
                return;

            bool contactOngoing = _vehicleSessionIdle > 0f;
            bool harderHit = frameMax > _vehicleSessionPeak * 1.35f + 1.5f;
            if (!contactOngoing || harderHit)
            {
                ApplyDirectVehicleDamage(frameMax);
                if (!contactOngoing || frameMax > _vehicleSessionPeak)
                    _vehicleSessionPeak = frameMax;
            }

            // Tant que le contact dure, la session reste ouverte : on ne
            // redispense pas de dégâts image après image (pas de voiture
            // qui se désintègre pendant qu'elle frotte contre l'autre).
            _vehicleSessionIdle = 0.2f;
        }

        private void ApplyDirectVehicleDamage(float vMax)
        {
            int n = _nodeCount;
            int tail = 0;
            for (int i = 0; i < n; i++)
            {
                _bfsDistance[i] = int.MaxValue;
                if (_vehiclePendingActive[i])
                {
                    _bfsDistance[i] = 0;
                    _bfsQueue[tail++] = i;
                }
            }

            if (tail == 0)
                return;

            EnsureAdjacency();
            int hops = Math.Max(0, VehicleDamageHops);
            int head = 0;
            while (head < tail)
            {
                int node = _bfsQueue[head++];
                int distance = _bfsDistance[node];
                if (distance >= hops)
                    continue;

                int start = _adjOffset[node];
                int end = _adjOffset[node + 1];
                for (int k = start; k < end; k++)
                {
                    int next = _adjNodes[k];
                    int nextDistance = distance + 1;
                    if (nextDistance >= _bfsDistance[next])
                        continue;
                    _bfsDistance[next] = nextDistance;
                    _bfsQueue[tail++] = next;
                }
            }

            float speedFactor = ClampValue((vMax - VehicleDamageMinSpeed) / 18f, 0f, 1.6f);
            float baseDent = MathF.Max(0f, VehicleImpactDentMax) * speedFactor;
            bool damaged = false;

            // Écrasement local : les beams proches du contact se raccourcissent
            // progressivement (effet de tôle froissée, y compris sur les côtés
            // où aucun beam n'est cassable).
            if (baseDent > 0f)
            {
                for (int b = 0; b < _beamCount; b++)
                {
                    ref SoftBodyBeam beam = ref _beams[b];
                    if (beam.IsBroken)
                        continue;

                    float weight = MathF.Max(
                        NodeDentWeight(beam.NodeA),
                        NodeDentWeight(beam.NodeB));
                    if (weight <= 0f)
                        continue;

                    float amount = baseDent * weight;
                    if (amount > 0.12f)
                        amount = 0.12f;
                    beam.RestLength = MathF.Max(1e-4f, beam.RestLength * (1f - amount));
                    damaged = true;
                }
            }

            // Ruptures : on casse les beams les plus faibles de la zone.
            if (vMax > VehicleImpactBreakThreshold && VehicleImpactBreakPerSpeed > 0f)
            {
                int target = (int)MathF.Floor(
                    (vMax - VehicleImpactBreakThreshold) * VehicleImpactBreakPerSpeed);
                for (int count = 0; count < target; count++)
                {
                    int best = -1;
                    float bestThreshold = float.MaxValue;
                    for (int b = 0; b < _beamCount; b++)
                    {
                        ref SoftBodyBeam beam = ref _beams[b];
                        if (beam.IsBroken)
                            continue;
                        if (beam.BreakStrain <= 0f || beam.BreakStrain > StructuralBreakStrain)
                            continue;

                        float weight = MathF.Max(
                            NodeDentWeight(beam.NodeA),
                            NodeDentWeight(beam.NodeB));
                        if (weight <= 0f)
                            continue;

                        if (beam.BreakStrain < bestThreshold)
                        {
                            bestThreshold = beam.BreakStrain;
                            best = b;
                        }
                    }

                    if (best < 0)
                        break;
                    if (BreakBeam(best))
                        damaged = true;
                }
            }

            if (damaged)
            {
                for (int i = 0; i < _nodeCount; i++)
                {
                    if (!_vehiclePendingActive[i])
                        continue;
                    LastDamageX = _nodes[i].Position.X;
                    LastDamageZ = _nodes[i].Position.Z;
                    break;
                }

                LastDamageSource = 3;
                LastDamageImpactSpeed = vMax;
                DamageEventCount++;
            }
        }

        private float NodeDentWeight(int node)
        {
            int distance = _bfsDistance[node];
            if (distance == int.MaxValue)
                return 0f;
            return 1f / (1f + distance);
        }

        private const float StructuralBreakStrain = 5f;

        private static bool IsStructuralBeam(in SoftBodyBeam beam) =>
            beam.BreakStrain <= 0f || beam.BreakStrain > StructuralBreakStrain;

        private void ApplyYieldAndBreak()
        {
            float creep = Clamp01(PlasticCreep);

            // Seuls les beams proches d'un node réellement impacté (contact
            // contre le décor, le sol ou un autre véhicule) peuvent fluer ou
            // casser. Un frein à main, un spin ou une accélération à haute
            // vitesse n'ont pas de node marqué : la caisse reste élastique.
            UpdateDamageZone();
            bool damaged = false;

            for (int i = 0; i < _beamCount; i++)
            {
                ref SoftBodyBeam beam = ref _beams[i];
                float maxStrain = _maxStrain[i];
                if (maxStrain > MaxStrainThisStep)
                    MaxStrainThisStep = maxStrain;

                bool inZone = _damageZone[beam.NodeA] || _damageZone[beam.NodeB];
                if (!inZone || beam.IsBroken || beam.RestLength <= 1e-5f)
                    continue;

                if (beam.BreakStrain > 0f && maxStrain >= beam.BreakStrain)
                {
                    BreakBeam(i);
                    damaged = true;
                    continue;
                }

                if (maxStrain <= beam.YieldStrain)
                    continue;

                Float3 delta = _nodes[beam.NodeB].Position - _nodes[beam.NodeA].Position;
                beam.RestLength += (delta.Magnitude - beam.RestLength) * creep;
                beam.RestLength = Math.Max(1e-4f, beam.RestLength);
                damaged = true;
            }

            if (damaged)
                RecordDamageFromMarkedNodes();

            if (_parts.Length > 0)
            {
                UpdateParts();
            }
            else if (ProgressiveDetachment)
            {
                TryDetachParts();
            }
        }

        /// <summary>
        /// Contrôle les attaches des pièces sémantiques (2B/2C). Appelé après
        /// la rupture des beams d'un pas : si une part assez grande d'attaches
        /// est rompue, les restantes cèdent en chaîne et la pièce se détache.
        /// Une vitre (sans nodes propres) est marquée brisée dès qu'un de ses
        /// beams fragiles rompt.
        /// </summary>
        private void UpdateParts()
        {
            for (int p = 0; p < _parts.Length; p++)
            {
                SoftBodyPart part = _parts[p];
                if (part.IsBroken || part.AttachBeams.Length == 0)
                    continue;

                int broken = 0;
                for (int k = 0; k < part.AttachBeams.Length; k++)
                {
                    int beamIndex = part.AttachBeams[k];
                    if (beamIndex >= 0 && beamIndex < _beamCount && _beams[beamIndex].IsBroken)
                        broken++;
                }

                part.BrokenAttachCount = broken;
                if (broken == 0)
                    continue;

                int total = part.AttachBeams.Length;
                if (part.Nodes.Length == 0)
                {
                    // Vitre / optique sans nodes propres : le premier beam
                    // fragile rompu suffit à la briser. Une pièce avec un seul
                    // node propre (pare-brise JBeam) se détache normalement.
                    if (part.IsGlass || part.IsLight)
                    {
                        part.IsShattered = true;
                        PartBroken?.Invoke(part);
                    }
                    continue;
                }

                // Pièce déjà sur charnière : tant que les deux beams d'axe
                // tiennent, elle reste attachée (elle peut s'ouvrir) ; si un
                // beam d'axe casse, elle se détache complètement.
                if (part.IsHinged)
                {
                    bool hingeIntact = true;
                    for (int k = 0; k < part.HingeBeams.Length; k++)
                    {
                        int hingeBeam = part.HingeBeams[k];
                        if (hingeBeam < 0 || hingeBeam >= _beamCount || _beams[hingeBeam].IsBroken)
                        {
                            hingeIntact = false;
                            break;
                        }
                    }

                    if (hingeIntact)
                    {
                        part.BrokenAttachCount = CountBrokenAttaches(part);
                        continue;
                    }

                    part.IsHinged = false;
                    part.IsUserControlled = false;
                    part.HingeTargetAngle = 0f;
                    part.HingeAngle = 0f;
                    part.HingeSuppressedBeams = Array.Empty<int>();
                }

                float fraction = ClampValue(part.DetachFraction, 0.01f, 1f);
                int threshold = Math.Max(1, (int)Math.Ceiling(total * fraction));
                if (broken < threshold)
                    continue;

                // Charnière : l'ouvrant reste retenu par deux attaches au lieu
                // de s'envoler au premier seuil atteint.
                if (HingesEnabled && part.CanHinge && TryHingePart(part))
                {
                    part.BrokenAttachCount = CountBrokenAttaches(part);
                    continue;
                }

                // Rupture en chaîne des attaches restantes.
                for (int k = 0; k < total; k++)
                {
                    int beamIndex = part.AttachBeams[k];
                    if (beamIndex >= 0 && beamIndex < _beamCount && !_beams[beamIndex].IsBroken)
                        BreakBeam(beamIndex);
                }

                part.BrokenAttachCount = total;
                part.IsHinged = false;
                part.IsDetached = true;
                part.IsUserControlled = false;
                part.HingeTargetAngle = 0f;
                part.HingeAngle = 0f;
                part.HingeSuppressedBeams = Array.Empty<int>();
                PartBroken?.Invoke(part);
            }
        }

        private int CountBrokenAttaches(SoftBodyPart part)
        {
            int broken = 0;
            for (int k = 0; k < part.AttachBeams.Length; k++)
            {
                int beamIndex = part.AttachBeams[k];
                if (beamIndex >= 0 && beamIndex < _beamCount && _beams[beamIndex].IsBroken)
                    broken++;
            }
            return broken;
        }

        private static bool IsPartNode(SoftBodyPart part, int nodeIndex)
        {
            for (int i = 0; i < part.Nodes.Length; i++)
            {
                if (part.Nodes[i] == nodeIndex)
                    return true;
            }
            return false;
        }

        private int PartEndpoint(SoftBodyPart part, int beamIndex)
        {
            ref SoftBodyBeam beam = ref _beams[beamIndex];
            return IsPartNode(part, beam.NodeA) ? beam.NodeA : beam.NodeB;
        }

        private int BodyEndpoint(SoftBodyPart part, int beamIndex)
        {
            ref SoftBodyBeam beam = ref _beams[beamIndex];
            return IsPartNode(part, beam.NodeA) ? beam.NodeB : beam.NodeA;
        }

        /// <summary>
        /// Transforme le détachement d'un ouvrant en charnière : garde les deux
        /// attaches les plus proches l'une de l'autre (l'arête de charnière),
        /// fragilise l'attache la plus éloignée (butée d'ouverture) et casse
        /// les autres. Retourne false si la géométrie ne s'y prête pas.
        /// </summary>
        private bool TryHingePart(SoftBodyPart part)
        {
            var intact = new System.Collections.Generic.List<int>(part.AttachBeams.Length);
            for (int k = 0; k < part.AttachBeams.Length; k++)
            {
                int beamIndex = part.AttachBeams[k];
                if (beamIndex < 0 || beamIndex >= _beamCount || _beams[beamIndex].IsBroken)
                    continue;
                ref SoftBodyBeam beam = ref _beams[beamIndex];
                if (IsPartNode(part, beam.NodeA) == IsPartNode(part, beam.NodeB))
                    continue;
                intact.Add(beamIndex);
            }
            if (intact.Count < 3)
                return false;

            int bestA = -1;
            int bestB = -1;
            bool designated = part.HingeBeams.Length == 2 &&
                              intact.Contains(part.HingeBeams[0]) &&
                              intact.Contains(part.HingeBeams[1]);
            if (designated)
            {
                bestA = part.HingeBeams[0];
                bestB = part.HingeBeams[1];
            }
            else
            {
                // Repli géométrique : arête la plus éloignée du centroïde des
                // points d'attache de la pièce.
                Float3 centroid = Float3.Zero;
                for (int i = 0; i < intact.Count; i++)
                    centroid += _nodes[PartEndpoint(part, intact[i])].Position;
                centroid = centroid / intact.Count;
                if (!FindHingePair(part, intact, centroid, out bestA, out bestB))
                    return false;
            }

            Float3 hingeMid = (_nodes[PartEndpoint(part, bestA)].Position +
                               _nodes[PartEndpoint(part, bestB)].Position) * 0.5f;
            int strap = -1;
            float farthest = -1f;
            for (int i = 0; i < intact.Count; i++)
            {
                int candidate = intact[i];
                if (candidate == bestA || candidate == bestB)
                    continue;
                float distance = (_nodes[PartEndpoint(part, candidate)].Position - hingeMid).Magnitude;
                if (distance > farthest)
                {
                    farthest = distance;
                    strap = candidate;
                }
            }
            if (strap < 0)
                return false;

            for (int i = 0; i < intact.Count; i++)
            {
                int beamIndex = intact[i];
                ref SoftBodyBeam beam = ref _beams[beamIndex];
                if (beamIndex == bestA || beamIndex == bestB)
                {
                    beam.BreakStrain = MathF.Max(beam.BreakStrain, HingeBeamBreakStrain);
                }
                else if (beamIndex == strap)
                {
                    // Fragilisation relative : la butée doit céder avant
                    // l'axe, même quand son seuil d'origine est déjà bas.
                    beam.BreakStrain = MathF.Max(
                        0.003f,
                        MathF.Min(beam.BreakStrain * 0.5f, HingeStrapBreakStrain));
                }
                else
                {
                    BreakBeam(beamIndex);
                }
            }

            part.IsHinged = true;
            part.HingeBeams = new[] { bestA, bestB };
            part.StrapBeam = strap;
            return true;
        }

        private void RecordDamageFromMarkedNodes()
        {
            float best = 0f;
            int bestNode = -1;
            for (int i = 0; i < _nodeCount; i++)
            {
                if (_nodeImpactTimer[i] > 0f && _nodeImpactSpeed[i] > best)
                {
                    best = _nodeImpactSpeed[i];
                    bestNode = i;
                }
            }

            if (bestNode < 0)
                return;

            byte source = _nodeImpactSource[bestNode];
            LastDamageSource = source == 0 ? 1 : source;
            LastDamageImpactSpeed = best;
            LastDamageX = _nodes[bestNode].Position.X;
            LastDamageZ = _nodes[bestNode].Position.Z;
            DamageEventCount++;
        }

        /// <summary>
        /// Reconstruit les composantes « pièces » (sous-graphe des beams
        /// structuraux) et leurs attaches cassables vers le châssis principal.
        /// </summary>
        private void EnsureDetachGroups()
        {
            _detachBeamCount = _beamCount;
            int n = _nodeCount;
            if (n == 0)
            {
                _detachPartCount = 0;
                _structuralPart = Array.Empty<int>();
                _partNodeCount = Array.Empty<int>();
                _bridgeOffset = Array.Empty<int>();
                _bridgeBeams = Array.Empty<int>();
                return;
            }

            var parent = new int[n];
            var size = new int[n];
            for (int i = 0; i < n; i++)
            {
                parent[i] = i;
                size[i] = 1;
            }

            for (int b = 0; b < _beamCount; b++)
            {
                ref SoftBodyBeam beam = ref _beams[b];
                if (!IsStructuralBeam(beam))
                    continue;
                UnionNodes(parent, size, beam.NodeA, beam.NodeB);
            }

            int mainRoot = 0;
            int mainSize = -1;
            for (int i = 0; i < n; i++)
            {
                int root = FindNode(parent, i);
                if (size[root] > mainSize)
                {
                    mainSize = size[root];
                    mainRoot = root;
                }
            }

            var rootPart = new int[n];
            for (int i = 0; i < n; i++)
                rootPart[i] = -1;

            rootPart[mainRoot] = 0;
            int partCount = 1;
            _structuralPart = new int[n];
            for (int i = 0; i < n; i++)
            {
                int root = FindNode(parent, i);
                if (rootPart[root] < 0)
                    rootPart[root] = partCount++;
                _structuralPart[i] = rootPart[root];
            }

            _partNodeCount = new int[partCount];
            for (int i = 0; i < n; i++)
                _partNodeCount[_structuralPart[i]]++;

            // Attaches : beams cassables dont les deux extrémités sont dans
            // deux pièces différentes.
            var counts = new int[partCount];
            for (int b = 0; b < _beamCount; b++)
            {
                ref SoftBodyBeam beam = ref _beams[b];
                if (IsStructuralBeam(beam))
                    continue;

                int pa = _structuralPart[beam.NodeA];
                int pb = _structuralPart[beam.NodeB];
                if (pa == pb)
                    continue;
                if (pa != 0) counts[pa]++;
                if (pb != 0) counts[pb]++;
            }

            _bridgeOffset = new int[partCount + 1];
            for (int p = 1; p < partCount; p++)
                _bridgeOffset[p + 1] = _bridgeOffset[p] + counts[p];

            _bridgeBeams = new int[_bridgeOffset[partCount]];
            var cursor = new int[partCount];
            for (int p = 0; p < partCount; p++)
                cursor[p] = _bridgeOffset[p];

            for (int b = 0; b < _beamCount; b++)
            {
                ref SoftBodyBeam beam = ref _beams[b];
                if (IsStructuralBeam(beam))
                    continue;

                int pa = _structuralPart[beam.NodeA];
                int pb = _structuralPart[beam.NodeB];
                if (pa == pb)
                    continue;
                if (pa != 0) _bridgeBeams[cursor[pa]++] = b;
                if (pb != 0) _bridgeBeams[cursor[pb]++] = b;
            }

            _detachPartCount = partCount;
        }

        /// <summary>
        /// Calcule les nodes situés à moins de DamagePropagationHops beams
        /// d'un node impacté (BFS sur le graphe de beams). Zone vide = aucun
        /// impact en cours, donc aucun dégât possible.
        /// </summary>
        private void UpdateDamageZone()
        {
            int n = _nodeCount;
            int tail = 0;
            for (int i = 0; i < n; i++)
            {
                _bfsDistance[i] = int.MaxValue;
                _damageZone[i] = false;
                if (_nodeImpactTimer[i] > 0f)
                {
                    _bfsDistance[i] = 0;
                    _damageZone[i] = true;
                    _bfsQueue[tail++] = i;
                }
            }

            if (tail == 0)
                return;

            EnsureAdjacency();
            int hops = Math.Max(0, DamagePropagationHops);
            int head = 0;
            while (head < tail)
            {
                int node = _bfsQueue[head++];
                int distance = _bfsDistance[node];
                if (distance >= hops)
                    continue;

                int start = _adjOffset[node];
                int end = _adjOffset[node + 1];
                for (int k = start; k < end; k++)
                {
                    int next = _adjNodes[k];
                    int nextDistance = distance + 1;
                    if (nextDistance >= _bfsDistance[next])
                        continue;

                    _bfsDistance[next] = nextDistance;
                    _damageZone[next] = true;
                    _bfsQueue[tail++] = next;
                }
            }
        }

        /// <summary>Liste d'adjacence des nodes (CSR), reconstruite si les beams changent.</summary>
        private void EnsureAdjacency()
        {
            int n = _nodeCount;
            if (_adjBeamCount == _beamCount && _adjNodeCount == n)
                return;

            _adjBeamCount = _beamCount;
            _adjNodeCount = n;

            if (_adjOffset.Length < n + 1)
                _adjOffset = new int[n + 1];
            Array.Clear(_adjOffset, 0, n + 1);

            for (int b = 0; b < _beamCount; b++)
            {
                ref SoftBodyBeam beam = ref _beams[b];
                _adjOffset[beam.NodeA + 1]++;
                _adjOffset[beam.NodeB + 1]++;
            }

            for (int i = 0; i < n; i++)
                _adjOffset[i + 1] += _adjOffset[i];

            int total = _adjOffset[n];
            if (_adjNodes.Length < total)
                _adjNodes = new int[Math.Max(total, 16)];

            var cursor = new int[n];
            Array.Copy(_adjOffset, cursor, n);
            for (int b = 0; b < _beamCount; b++)
            {
                ref SoftBodyBeam beam = ref _beams[b];
                _adjNodes[cursor[beam.NodeA]++] = beam.NodeB;
                _adjNodes[cursor[beam.NodeB]++] = beam.NodeA;
            }
        }

        private void TryDetachParts()
        {
            if (_detachBeamCount != _beamCount)
                EnsureDetachGroups();
            if (_detachPartCount <= 1)
                return;

            float fraction = ClampValue(DetachBridgeFraction, 0.01f, 1f);
            for (int p = 1; p < _detachPartCount; p++)
            {
                // Les pièces minuscules (un seul node) restent gérées par la
                // rupture normale de leurs beams.
                if (_partNodeCount[p] < 3)
                    continue;

                int start = _bridgeOffset[p];
                int end = _bridgeOffset[p + 1];
                int total = end - start;
                if (total <= 1)
                    continue;

                int broken = 0;
                for (int k = start; k < end; k++)
                {
                    if (_beams[_bridgeBeams[k]].IsBroken)
                        broken++;
                }

                if (broken == 0 || broken >= total)
                    continue;
                if (broken < total * fraction)
                    continue;

                // Rupture en chaîne : les attaches restantes cèdent.
                for (int k = start; k < end; k++)
                {
                    int beamIndex = _bridgeBeams[k];
                    if (!_beams[beamIndex].IsBroken)
                        BreakBeam(beamIndex);
                }
            }
        }

        private static int FindNode(int[] parent, int x)
        {
            int root = x;
            while (parent[root] != root)
                root = parent[root];

            while (parent[x] != x)
            {
                int next = parent[x];
                parent[x] = root;
                x = next;
            }

            return root;
        }

        private static void UnionNodes(int[] parent, int[] size, int a, int b)
        {
            int ra = FindNode(parent, a);
            int rb = FindNode(parent, b);
            if (ra == rb)
                return;

            if (size[ra] < size[rb])
            {
                int swap = ra;
                ra = rb;
                rb = swap;
            }

            parent[rb] = ra;
            size[ra] += size[rb];
        }

        private void Sanitize()
        {
            float maxPositionSq = MaxPosition * MaxPosition;

            for (int i = 0; i < _nodeCount; i++)
            {
                ref SoftBodyNode node = ref _nodes[i];
                if (node.IsStatic)
                    continue;

                if (!node.Position.IsFinite)
                {
                    node.Position = node.PreviousPosition.IsFinite ? node.PreviousPosition : Float3.Zero;
                    node.Velocity = Float3.Zero;
                    node.PreviousPosition = node.Position;
                    continue;
                }

                if (node.Position.SqrMagnitude > maxPositionSq)
                {
                    node.Position = node.Position.Normalized * MaxPosition;
                    node.Velocity = Float3.Zero;
                    node.PreviousPosition = node.Position;
                }
            }

            for (int i = 0; i < _beamCount; i++)
            {
                ref SoftBodyBeam beam = ref _beams[i];
                if (!float.IsFinite(beam.RestLength) || beam.RestLength < 1e-4f)
                    beam.RestLength = beam.InitialRestLength;
            }
        }

        private void EnsureNodeCapacity(int required)
        {
            if (required <= _nodes.Length)
                return;

            int size = Math.Max(required, _nodes.Length * 2);
            Array.Resize(ref _nodes, size);
            Array.Resize(ref _grounded, size);
            Array.Resize(ref _forces, size);
            Array.Resize(ref _wallContact, size);
            Array.Resize(ref _wallNormal, size);
            Array.Resize(ref _wallFriction, size);
            Array.Resize(ref _wallRestitution, size);
            Array.Resize(ref _wallPenetration, size);
            Array.Resize(ref _preSolveVelocity, size);
            Array.Resize(ref _restPositions, size);
            Array.Resize(ref _nodeImpactSpeed, size);
            Array.Resize(ref _nodeImpactTimer, size);
            Array.Resize(ref _nodeImpactSource, size);
            Array.Resize(ref _damageZone, size);
            Array.Resize(ref _bfsDistance, size);
            Array.Resize(ref _bfsQueue, size);
            Array.Resize(ref _vehiclePendingImpact, size);
            Array.Resize(ref _vehiclePendingActive, size);
        }

        private void EnsureBeamCapacity(int required)
        {
            if (required <= _beams.Length)
                return;

            int size = Math.Max(required, _beams.Length * 2);
            Array.Resize(ref _beams, size);
            Array.Resize(ref _maxStrain, size);
        }

        private void EnsureStaticBoxCapacity(int required)
        {
            if (required <= _staticBoxes.Length)
                return;

            int size = Math.Max(required, _staticBoxes.Length * 2);
            Array.Resize(ref _staticBoxes, size);
            Array.Resize(ref _activeBoxes, size);
        }

        private void EnsureStaticCylinderCapacity(int required)
        {
            if (required <= _staticCylinders.Length)
                return;

            int size = Math.Max(required, _staticCylinders.Length * 2);
            Array.Resize(ref _staticCylinders, size);
            Array.Resize(ref _activeCylinders, size);
        }

        private static float ClampValue(float value, float min, float max) =>
            value < min ? min : (value > max ? max : value);

        private static float Clamp01(float value) =>
            value < 0f ? 0f : (value > 1f ? 1f : value);
    }
}
