using System.Collections.Generic;
using BeamMG.Simulation.SoftBody;
using UnityEngine;

namespace BeamMG.Runtime.Vehicle
{
    /// <summary>
    /// Résout les contacts entre plusieurs véhicules soft-body après leurs
    /// pas de simulation : un <see cref="VehicleContactSolver"/> par paire
    /// (broad-phase sweep-and-prune + narrow-phase sphère/sphère balayée
    /// anti-tunneling) conserve les positions précédentes entre les frames.
    /// Les visuals sont rafraîchis si un contact a déplacé des nodes.
    /// </summary>
    public sealed class VehicleCollisionManager : MonoBehaviour
    {
        public VehicleController[] Controllers;
        public float Restitution = 0.1f;
        public float Friction = 0.35f;
        public int LastContactCount { get; private set; }
        public float LastImpactSpeed { get; private set; }
        private sealed class SolverPair
        {
            public VehicleController A;
            public VehicleController B;
            public VehicleContactSolver Solver;
        }
        private readonly List<SolverPair> _solvers = new List<SolverPair>();

        private VehicleContactSolver GetSolver(VehicleController a, VehicleController b)
        {
            for (int i = 0; i < _solvers.Count; i++)
            {
                if (_solvers[i].A == a && _solvers[i].B == b)
                    return _solvers[i].Solver;
            }
            var pair = new SolverPair { A = a, B = b, Solver = new VehicleContactSolver() };
            _solvers.Add(pair);
            return pair.Solver;
        }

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

                    VehicleContactSolver solver = GetSolver(ca, cb);
                    int contacts = solver.Resolve(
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
