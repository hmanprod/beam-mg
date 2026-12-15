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
    /// Zone de surface (boîte XZ orientée par le yaw du transform) utilisée pour
    /// le bruit de roulement et la physique (adhérence / résistance au roulement).
    /// Le test se fait en repère local : Size.x = largeur (axe X local),
    /// Size.z = longueur (axe Z local, avant). Une zone sans rotation (yaw = 0)
    /// se comporte exactement comme l'ancien test AABB. Les zones sont déclarées
    /// par le terrain d'essai ; la première qui contient le point gagne.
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
            // Repère local : rotation Y inverse (yaw). La hauteur est ignorée
            // (zone 2D au sol), comme avant. Pour yaw = 0 : localX = dx, localZ = dz.
            float yaw = transform.eulerAngles.y * Mathf.Deg2Rad;
            float cos = Mathf.Cos(yaw);
            float sin = Mathf.Sin(yaw);
            float localX = delta.x * cos - delta.z * sin;
            float localZ = delta.x * sin + delta.z * cos;
            return Mathf.Abs(localX) <= Mathf.Abs(Size.x) * 0.5f &&
                   Mathf.Abs(localZ) <= Mathf.Abs(Size.z) * 0.5f;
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

        /// <summary>
        /// Traînée de labourage par roue (N/(m/s)²) : 0 sur asphalte/humide,
        /// la roue « dégage » le gravier ou la terre en roulant.
        /// </summary>
        public static float PloughingFor(SurfaceType surface)
        {
            switch (surface)
            {
                case SurfaceType.Gravel: return 0.55f;
                case SurfaceType.Dirt: return 0.9f;
                case SurfaceType.Wet: return 0.02f;
                default: return 0f;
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
                Ploughing = PloughingFor(surface),
            };
        }
    }
}
