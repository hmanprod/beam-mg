using BeamMG.Simulation;
using BeamMG.Simulation.SoftBody;
using UnityEngine;

namespace BeamMG.Runtime.Collision
{
    /// <summary>
    /// Boîte statique enregistrée dans le solveur soft-body (mur, rampe, barrière).
    /// Ce n'est pas un collider PhysX : la collision est résolue par notre solveur.
    /// </summary>
    public sealed class SoftBodyBox : MonoBehaviour
    {
        public Vector3 Size = Vector3.one;
        public float Friction = 0.6f;
        public float Restitution;

        public void Register(SoftBodyWorld world)
        {
            Vector3 size = Size;
            if (size.sqrMagnitude < 1e-6f)
                size = transform.lossyScale;

            world.AddStaticBox(
                ToFloat3(transform.position),
                ToFloat3(size * 0.5f),
                ToFloat3(transform.right),
                ToFloat3(transform.up),
                ToFloat3(transform.forward),
                Friction,
                Restitution);
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.5f, 0.1f, 0.5f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(Vector3.zero, Size);
        }

        private static Float3 ToFloat3(Vector3 value) => new Float3(value.x, value.y, value.z);
    }
}
