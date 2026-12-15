using System.Collections.Generic;
using BeamMG.Simulation.Vehicle;
using UnityEngine;

namespace BeamMG.Runtime.Vehicle
{
    public enum SurfaceType
    {
        Asphalt,
        Gravel,
        Dirt,
        Wet,
    }

    /// <summary>
    /// Zone de surface (boîte XZ) utilisée pour le bruit de roulement et,
    /// plus tard, la friction. Les zones sont déclarées par le terrain d'essai.
    /// </summary>
    public sealed class SurfaceZone : MonoBehaviour
    {
        public static readonly List<SurfaceZone> Active = new List<SurfaceZone>();

        public SurfaceType Surface = SurfaceType.Asphalt;
        public Vector3 Size = new Vector3(1f, 1f, 1f);

        private void OnEnable()
        {
            Register();
        }

        private void OnDisable()
        {
            Unregister();
        }

        /// <summary>Ajoute la zone à la liste active (appelé par OnEnable).</summary>
        public void Register()
        {
            if (!Active.Contains(this))
                Active.Add(this);
        }

        /// <summary>Retire la zone de la liste active (appelé par OnDisable).</summary>
        public void Unregister()
        {
            Active.Remove(this);
        }

        public bool Contains(Vector3 point)
        {
            Vector3 delta = point - transform.position;
            return Mathf.Abs(delta.x) <= Mathf.Abs(Size.x) * 0.5f &&
                   Mathf.Abs(delta.z) <= Mathf.Abs(Size.z) * 0.5f;
        }

        public static SurfaceType Resolve(Vector3 point)
        {
            for (int i = 0; i < Active.Count; i++)
            {
                SurfaceZone zone = Active[i];
                if (zone != null && zone.Contains(point))
                    return zone.Surface;
            }

            return SurfaceType.Asphalt;
        }

        /// <summary>Adhérence relative du pneu (1 = asphalte sec).</summary>
        public static float FrictionFor(SurfaceType surface)
        {
            switch (surface)
            {
                case SurfaceType.Gravel: return 0.72f;
                case SurfaceType.Dirt: return 0.62f;
                case SurfaceType.Wet: return 0.55f;
                default: return 1f;
            }
        }

        /// <summary>Multiplicateur de résistance au roulement.</summary>
        public static float RollingResistanceFor(SurfaceType surface)
        {
            switch (surface)
            {
                case SurfaceType.Gravel: return 2.4f;
                case SurfaceType.Dirt: return 2.0f;
                case SurfaceType.Wet: return 1.25f;
                default: return 1f;
            }
        }

        /// <summary>Échantillon physique du sol (pour SoftBodyVehicle.SurfaceQuery).</summary>
        public static SurfaceSample Sample(Vector3 point)
        {
            SurfaceType surface = Resolve(point);
            return new SurfaceSample
            {
                Friction = FrictionFor(surface),
                RollingResistance = RollingResistanceFor(surface),
            };
        }
    }
}
