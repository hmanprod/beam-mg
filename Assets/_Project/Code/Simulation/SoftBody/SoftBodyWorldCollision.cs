using System;

namespace BeamMG.Simulation.SoftBody
{
    /// <summary>
    /// Contacts sphère/sphère entre les nodes de deux mondes soft-body
    /// distincts (véhicule contre véhicule). Réimplémentation C# simple des
    /// collisions point/point de Rigs of Rods : séparation de position
    /// pondérée par les masses, impulsion normale avec restitution et friction.
    /// </summary>
    public static class SoftBodyWorldCollision
    {

        public static int Resolve(
            SoftBodyWorld a,
            SoftBodyWorld b,
            float restitution = 0.1f,
            float friction = 0.35f)
        {
            return Resolve(a, b, restitution, friction, out _);
        }

        public static int Resolve(
            SoftBodyWorld a,
            SoftBodyWorld b,
            float restitution,
            float friction,
            out float impactSpeed)
        {
            impactSpeed = 0f;
            if (a == null || b == null || a.NodeCount == 0 || b.NodeCount == 0)
                return 0;

            a.BeginVehicleContactFrame();
            b.BeginVehicleContactFrame();

            if (!BoundsOverlap(a, b))
            {
                a.EndVehicleContactDamage();
                b.EndVehicleContactDamage();
                return 0;
            }

            float restitutionClamped = Clamp01(restitution);
            float frictionClamped = Clamp01(friction);
            int contacts = 0;

            for (int i = 0; i < a.NodeCount; i++)
            {
                ref SoftBodyNode na = ref a.NodeAt(i);
                if (na.IsStatic || !na.Collision)
                    continue;

                for (int j = 0; j < b.NodeCount; j++)
                {
                    ref SoftBodyNode nb = ref b.NodeAt(j);
                    if (nb.IsStatic || !nb.Collision)
                        continue;

                    float radiusSum = na.Radius + nb.Radius;
                    Float3 delta = nb.Position - na.Position;
                    float distanceSq = delta.SqrMagnitude;
                    if (distanceSq >= radiusSum * radiusSum)
                        continue;

                    float distance = MathF.Sqrt(distanceSq);
                    Float3 normal = distance > 1e-6f
                        ? delta / distance
                        : new Float3(0f, 1f, 0f);
                    float penetration = radiusSum - distance;

                    float invA = na.InverseMass;
                    float invB = nb.InverseMass;
                    float invSum = invA + invB;
                    if (invSum <= 1e-8f)
                        continue;

                    Float3 correction = normal * (penetration / invSum);
                    Float3 moveA = correction * invA;
                    Float3 moveB = correction * invB;

                    na.Position -= moveA;
                    na.PreviousPosition -= moveA;
                    nb.Position += moveB;
                    nb.PreviousPosition += moveB;

                    Float3 relative = nb.Velocity - na.Velocity;
                    float normalSpeed = Float3.Dot(relative, normal);
                    if (normalSpeed < 0f)
                    {
                        float approachSpeed = -normalSpeed;
                        if (approachSpeed > impactSpeed)
                            impactSpeed = approachSpeed;

                        // Dégâts localisés véhicule-véhicule : les nodes en
                        // contact sont accumulés pour cette frame puis traités
                        // en fin de résolution (écrasement + ruptures locales).
                        a.ReportVehicleContact(i, approachSpeed);
                        b.ReportVehicleContact(j, approachSpeed);

                        float normalImpulse =
                            -(1f + restitutionClamped) * normalSpeed / invSum;

                        na.Velocity -= normal * (normalImpulse * invA);
                        nb.Velocity += normal * (normalImpulse * invB);

                        Float3 tangential = relative - normal * normalSpeed;
                        float tangentSpeed = tangential.Magnitude;
                        if (tangentSpeed > 1e-4f)
                        {
                            Float3 tangent = tangential / tangentSpeed;
                            float tangentImpulse = -tangentSpeed / invSum;
                            float maxFriction = frictionClamped * normalImpulse;
                            tangentImpulse = Clamp(
                                tangentImpulse,
                                -maxFriction,
                                maxFriction);

                            na.Velocity -= tangent * (tangentImpulse * invA);
                            nb.Velocity += tangent * (tangentImpulse * invB);
                        }
                    }

                    contacts++;
                }
            }

            a.EndVehicleContactDamage();
            b.EndVehicleContactDamage();
            return contacts;
        }

        private static bool BoundsOverlap(SoftBodyWorld a, SoftBodyWorld b)
        {
            GetBounds(a, out Float3 minA, out Float3 maxA);
            GetBounds(b, out Float3 minB, out Float3 maxB);
            return maxA.X >= minB.X && minA.X <= maxB.X &&
                   maxA.Y >= minB.Y && minA.Y <= maxB.Y &&
                   maxA.Z >= minB.Z && minA.Z <= maxB.Z;
        }

        private static void GetBounds(SoftBodyWorld world, out Float3 min, out Float3 max)
        {
            Float3 p = world.Nodes[0].Position;
            float r = world.Nodes[0].Radius;
            min = new Float3(p.X - r, p.Y - r, p.Z - r);
            max = new Float3(p.X + r, p.Y + r, p.Z + r);

            for (int i = 1; i < world.NodeCount; i++)
            {
                Float3 q = world.Nodes[i].Position;
                float radius = world.Nodes[i].Radius;
                min = new Float3(
                    MathF.Min(min.X, q.X - radius),
                    MathF.Min(min.Y, q.Y - radius),
                    MathF.Min(min.Z, q.Z - radius));
                max = new Float3(
                    MathF.Max(max.X, q.X + radius),
                    MathF.Max(max.Y, q.Y + radius),
                    MathF.Max(max.Z, q.Z + radius));
            }
        }

        private static float Clamp(float value, float min, float max) =>
            value < min ? min : (value > max ? max : value);

        private static float Clamp01(float value) => Clamp(value, 0f, 1f);
    }
}
