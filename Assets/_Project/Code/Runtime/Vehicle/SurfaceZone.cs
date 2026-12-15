using System.Collections.Generic;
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
            if (!Active.Contains(this))
                Active.Add(this);
        }

        private void OnDisable()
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
    }
}
