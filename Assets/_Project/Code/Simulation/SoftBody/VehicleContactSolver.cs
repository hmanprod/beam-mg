using System;
using System.Collections.Generic;

namespace BeamMG.Simulation.SoftBody
{
    /// <summary>
    /// Contacts continus véhicule-véhicule (P2) : broad-phase sweep-and-prune
    /// sur les AABB balayées des nodes (position précédente → courante), puis
    /// narrow-phase sphère/sphère discrète OU balayée (CCD sur le segment
    /// relatif) pour empêcher les nodes de traverser une carrosserie à haute
    /// vitesse entre deux frames. Conserve les positions précédentes par
    /// paire de véhicules et applique les mêmes impulsions/dégâts localisés
    /// que <see cref="SoftBodyWorldCollision"/>.
    /// </summary>
    public sealed class VehicleContactSolver
    {
        private struct NodeSample
        {
            public int Index;
            public float MinX, MaxX;
            public float MinY, MaxY;
            public float MinZ, MaxZ;
            public Float3 Prev;
            public Float3 Cur;
            public float Radius;
        }

        private NodeSample[] _samplesA = Array.Empty<NodeSample>();
        private NodeSample[] _samplesB = Array.Empty<NodeSample>();
        private Float3[] _prevA = Array.Empty<Float3>();
        private Float3[] _prevB = Array.Empty<Float3>();
        private int _countA;
        private int _countB;
        private bool _initialized;
        private readonly List<int> _activeB = new List<int>(64);

        /// <summary>Couples de nodes testés en narrow-phase au dernier pas (diagnostic broad-phase).</summary>
        public int LastCandidatePairs { get; private set; }
        /// <summary>Contacts résolus au dernier pas.</summary>
        public int LastContactCount { get; private set; }
        /// <summary>Vitesse d'impact maximale au dernier pas (m/s).</summary>
        public float LastImpactSpeed { get; private set; }

        public int Resolve(
            SoftBodyWorld a,
            SoftBodyWorld b,
            float restitution,
            float friction,
            out float impactSpeed)
        {
            LastCandidatePairs = 0;
            LastContactCount = 0;
            LastImpactSpeed = 0f;
            impactSpeed = 0f;

            if (a == null || b == null || a.NodeCount == 0 || b.NodeCount == 0)
                return 0;

            a.BeginVehicleContactFrame();
            b.BeginVehicleContactFrame();

            EnsurePreviousCapacity(a.NodeCount, b.NodeCount);
            if (!_initialized)
            {
                CopyPositions(a, _prevA);
                CopyPositions(b, _prevB);
                _initialized = true;
            }

            BuildSamples(a, _prevA, _samplesA, out _countA);
            BuildSamples(b, _prevB, _samplesB, out _countB);

            if (_countA == 0 || _countB == 0 || !WorldSweptBoundsOverlap())
            {
                FinishFrame(a, b, impactSpeed);
                return 0;
            }

            SortByMinX(_samplesA, _countA);
            SortByMinX(_samplesB, _countB);

            float restitutionClamped = Clamp01(restitution);
            float frictionClamped = Clamp01(friction);
            int contacts = 0;
            _activeB.Clear();
            int bCursor = 0;
            for (int ia = 0; ia < _countA; ia++)
            {
                NodeSample sa = _samplesA[ia];
                while (bCursor < _countB && _samplesB[bCursor].MinX <= sa.MaxX)
                {
                    _activeB.Add(bCursor);
                    bCursor++;
                }
                for (int k = _activeB.Count - 1; k >= 0; k--)
                {
                    if (_samplesB[_activeB[k]].MaxX < sa.MinX)
                    {
                        _activeB[k] = _activeB[_activeB.Count - 1];
                        _activeB.RemoveAt(_activeB.Count - 1);
                    }
                }

                for (int k = 0; k < _activeB.Count; k++)
                {
                    NodeSample sb = _samplesB[_activeB[k]];
                    if (sb.MinY > sa.MaxY || sb.MaxY < sa.MinY ||
                        sb.MinZ > sa.MaxZ || sb.MaxZ < sa.MinZ)
                        continue;
                    LastCandidatePairs++;
                    if (ResolveNodePair(
                            ref sa, ref sb, a, b,
                            restitutionClamped, frictionClamped, ref impactSpeed))
                        contacts++;
                }
            }

            LastContactCount = contacts;
            LastImpactSpeed = impactSpeed;
            FinishFrame(a, b, impactSpeed);
            return contacts;
        }

        /// <summary>Oublie les positions précédentes (téléportation/reset de véhicule).</summary>
        public void Reset()
        {
            _initialized = false;
            _prevA = Array.Empty<Float3>();
            _prevB = Array.Empty<Float3>();
            _countA = 0;
            _countB = 0;
        }

        private void FinishFrame(SoftBodyWorld a, SoftBodyWorld b, float impactSpeed)
        {
            CopyPositions(a, _prevA);
            CopyPositions(b, _prevB);
            a.EndVehicleContactDamage();
            b.EndVehicleContactDamage();
        }

        private bool ResolveNodePair(
            ref NodeSample sa,
            ref NodeSample sb,
            SoftBodyWorld worldA,
            SoftBodyWorld worldB,
            float restitution,
            float friction,
            ref float impactSpeed)
        {
            ref SoftBodyNode na = ref worldA.NodeAt(sa.Index);
            ref SoftBodyNode nb = ref worldB.NodeAt(sb.Index);
            if (na.IsStatic || nb.IsStatic)
                return false;
            float invA = na.InverseMass;
            float invB = nb.InverseMass;
            float invSum = invA + invB;
            if (invSum <= 1e-8f)
                return false;

            float radiusSum = sa.Radius + sb.Radius;
            Float3 pA = na.Position;
            Float3 pB = nb.Position;
            Float3 delta = pB - pA;
            float distanceSq = delta.SqrMagnitude;

            Float3 normal;
            float penetration;
            bool discrete = distanceSq < radiusSum * radiusSum;
            if (discrete)
            {
                float distance = MathF.Sqrt(distanceSq);
                normal = distance > 1e-6f ? delta / distance : new Float3(0f, 1f, 0f);
                penetration = radiusSum - distance;
            }
            else
            {
                // Narrow-phase balayée : segment relatif précédent → courant.
                Float3 relativeStart = sb.Prev - sa.Prev;
                Float3 relativeEnd = pB - pA;
                Float3 relativeDelta = relativeEnd - relativeStart;
                float qa = Float3.Dot(relativeDelta, relativeDelta);
                if (qa < 1e-10f)
                    return false;
                float qb = 2f * Float3.Dot(relativeStart, relativeDelta);
                float qc = Float3.Dot(relativeStart, relativeStart) - radiusSum * radiusSum;
                if (qc <= 0f)
                    return false; // commençait déjà en contact : traité au pas précédent
                float discriminant = qb * qb - 4f * qa * qc;
                if (discriminant < 0f)
                    return false;
                float sqrt = MathF.Sqrt(discriminant);
                float tEnter = (-qb - sqrt) / (2f * qa);
                float tExit = (-qb + sqrt) / (2f * qa);
                if (tEnter <= 0f || tEnter > 1f || tExit <= 0f)
                    return false;

                Float3 hitRelative = relativeStart + relativeDelta * tEnter;
                float hitDistance = hitRelative.Magnitude;
                normal = hitDistance > 1e-6f
                    ? hitRelative / hitDistance
                    : (relativeEnd.SqrMagnitude > 1e-10f
                        ? relativeEnd.Normalized
                        : new Float3(0f, 1f, 0f));
                // Replace les positions courantes à la frontière de contact le
                // long de la normale au temps d'impact (anti-tunneling).
                float along = Float3.Dot(delta, normal);
                penetration = radiusSum - along;
                if (penetration <= 0f)
                    return false;
            }

            Float3 correction = normal * (penetration / invSum);
            Float3 moveA = correction * invA;
            Float3 moveB = correction * invB;
            na.Position -= moveA;
            na.PreviousPosition -= moveA;
            nb.Position += moveB;
            nb.PreviousPosition += moveB;

            Float3 relativeVelocity = nb.Velocity - na.Velocity;
            float normalSpeed = Float3.Dot(relativeVelocity, normal);
            if (normalSpeed >= 0f)
                return true;

            float approachSpeed = -normalSpeed;
            if (approachSpeed > impactSpeed)
                impactSpeed = approachSpeed;
            worldA.ReportVehicleContact(sa.Index, approachSpeed);
            worldB.ReportVehicleContact(sb.Index, approachSpeed);

            float normalImpulse = -(1f + restitution) * normalSpeed / invSum;
            na.Velocity -= normal * (normalImpulse * invA);
            nb.Velocity += normal * (normalImpulse * invB);

            Float3 tangential = relativeVelocity - normal * normalSpeed;
            float tangentSpeed = tangential.Magnitude;
            if (tangentSpeed > 1e-4f)
            {
                Float3 tangent = tangential / tangentSpeed;
                float tangentImpulse = -tangentSpeed / invSum;
                float maxFriction = friction * normalImpulse;
                tangentImpulse = Clamp(tangentImpulse, -maxFriction, maxFriction);
                na.Velocity -= tangent * (tangentImpulse * invA);
                nb.Velocity += tangent * (tangentImpulse * invB);
            }
            return true;
        }

        private void EnsurePreviousCapacity(int countA, int countB)
        {
            if (_prevA.Length != countA)
                _prevA = new Float3[countA];
            if (_prevB.Length != countB)
                _prevB = new Float3[countB];
            if (_samplesA.Length < countA)
                _samplesA = new NodeSample[countA];
            if (_samplesB.Length < countB)
                _samplesB = new NodeSample[countB];
        }

        private static void CopyPositions(SoftBodyWorld world, Float3[] buffer)
        {
            int count = Math.Min(world.NodeCount, buffer.Length);
            for (int i = 0; i < count; i++)
                buffer[i] = world.Nodes[i].Position;
        }

        private void BuildSamples(
            SoftBodyWorld world,
            Float3[] previous,
            NodeSample[] buffer,
            out int count)
        {
            count = 0;
            for (int i = 0; i < world.NodeCount && count < buffer.Length; i++)
            {
                ref SoftBodyNode node = ref world.NodeAt(i);
                if (node.IsStatic || !node.Collision || node.InverseMass <= 0f)
                    continue;
                Float3 current = node.Position;
                Float3 prev = i < previous.Length ? previous[i] : current;
                // Téléportation / reset : évite un balayage fantôme à travers la carte.
                if ((prev - current).SqrMagnitude > 36f)
                    prev = current;
                float radius = node.Radius;
                buffer[count++] = new NodeSample
                {
                    Index = i,
                    MinX = MathF.Min(prev.X, current.X) - radius,
                    MaxX = MathF.Max(prev.X, current.X) + radius,
                    MinY = MathF.Min(prev.Y, current.Y) - radius,
                    MaxY = MathF.Max(prev.Y, current.Y) + radius,
                    MinZ = MathF.Min(prev.Z, current.Z) - radius,
                    MaxZ = MathF.Max(prev.Z, current.Z) + radius,
                    Prev = prev,
                    Cur = current,
                    Radius = radius,
                };
            }
        }

        private bool WorldSweptBoundsOverlap()
        {
            float minAx = float.MaxValue, minAy = float.MaxValue, minAz = float.MaxValue;
            float maxAx = float.MinValue, maxAy = float.MinValue, maxAz = float.MinValue;
            for (int i = 0; i < _countA; i++)
            {
                NodeSample s = _samplesA[i];
                if (s.MinX < minAx) minAx = s.MinX;
                if (s.MinY < minAy) minAy = s.MinY;
                if (s.MinZ < minAz) minAz = s.MinZ;
                if (s.MaxX > maxAx) maxAx = s.MaxX;
                if (s.MaxY > maxAy) maxAy = s.MaxY;
                if (s.MaxZ > maxAz) maxAz = s.MaxZ;
            }
            float minBx = float.MaxValue, minBy = float.MaxValue, minBz = float.MaxValue;
            float maxBx = float.MinValue, maxBy = float.MinValue, maxBz = float.MinValue;
            for (int i = 0; i < _countB; i++)
            {
                NodeSample s = _samplesB[i];
                if (s.MinX < minBx) minBx = s.MinX;
                if (s.MinY < minBy) minBy = s.MinY;
                if (s.MinZ < minBz) minBz = s.MinZ;
                if (s.MaxX > maxBx) maxBx = s.MaxX;
                if (s.MaxY > maxBy) maxBy = s.MaxY;
                if (s.MaxZ > maxBz) maxBz = s.MaxZ;
            }
            return maxAx >= minBx && minAx <= maxBx &&
                   maxAy >= minBy && minAy <= maxBy &&
                   maxAz >= minBz && minAz <= maxBz;
        }

        private static void SortByMinX(NodeSample[] samples, int count)
        {
            // Insertion sort : les tableaux par véhicule sont presque triés
            // d'une frame à l'autre (stable et sans allocation).
            for (int i = 1; i < count; i++)
            {
                NodeSample value = samples[i];
                int j = i - 1;
                while (j >= 0 && samples[j].MinX > value.MinX)
                {
                    samples[j + 1] = samples[j];
                    j--;
                }
                samples[j + 1] = value;
            }
        }

        private static float Clamp(float value, float min, float max) =>
            value < min ? min : (value > max ? max : value);

        private static float Clamp01(float value) => Clamp(value, 0f, 1f);
    }
}
