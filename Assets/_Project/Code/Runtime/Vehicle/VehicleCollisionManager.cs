using BeamMG.Simulation.SoftBody;
using UnityEngine;

namespace BeamMG.Runtime.Vehicle
{
    /// <summary>
    /// Résout les contacts entre plusieurs véhicules soft-body après leurs
    /// pas de simulation (nodes sphère contre nodes sphère). Les visuals sont
    /// rafraîchis si un contact a déplacé des nodes.
    /// </summary>
    public sealed class VehicleCollisionManager : MonoBehaviour
    {
        public VehicleController[] Controllers;
        public float Restitution = 0.1f;
        public float Friction = 0.35f;
        public int LastContactCount { get; private set; }
        public float LastImpactSpeed { get; private set; }

        private void LateUpdate()
        {
            LastContactCount = 0;
            LastImpactSpeed = 0f;
            if (Controllers == null)
                return;

            for (int a = 0; a < Controllers.Length; a++)
            {
                VehicleController ca = Controllers[a];
                if (ca == null || ca.Vehicle == null)
                    continue;

                for (int b = a + 1; b < Controllers.Length; b++)
                {
                    VehicleController cb = Controllers[b];
                    if (cb == null || cb.Vehicle == null)
                        continue;

                    int contacts = SoftBodyWorldCollision.Resolve(
                        ca.Vehicle.World,
                        cb.Vehicle.World,
                        Restitution,
                        Friction,
                        out float impactSpeed);

                    if (contacts <= 0)
                        continue;

                    LastContactCount += contacts;
                    if (impactSpeed > LastImpactSpeed)
                        LastImpactSpeed = impactSpeed;

                    if (impactSpeed > 1.5f)
                    {
                        ca.NotifyImpact(impactSpeed);
                        cb.NotifyImpact(impactSpeed);
                    }

                    ca.RefreshVisuals();
                    cb.RefreshVisuals();
                }
            }
        }
    }
}
