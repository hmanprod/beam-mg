using BeamMG.Simulation;
using BeamMG.Simulation.SoftBody;
using UnityEngine;

namespace BeamMG.Runtime.Collision
{
    /// <summary>
    /// Cylindre statique (poteau, cône, pile de pneus) enregistré dans le monde
    /// soft-body. La géométrie suit le transform : axe = up, rayon et hauteur
    /// proportionnels au scale si les champs sont laissés à zéro.
    /// </summary>
    public sealed class SoftBodyCylinder : MonoBehaviour
    {
        public float Radius;
        public float Height;
        public float Friction = 0.6f;
        public float Restitution;

        public void Register(SoftBodyWorld world)
        {
            Vector3 scale = transform.lossyScale;
            float radius = Radius > 0f ? Radius : Mathf.Abs(scale.x) * 0.5f;
            float height = Height > 0f ? Height : Mathf.Abs(scale.y) * 2f;

            world.AddStaticCylinder(
                ToFloat3(transform.position),
                radius,
                height,
                ToFloat3(transform.up),
                Friction,
                Restitution);
        }

        private void OnDrawGizmos()
        {
            Vector3 scale = transform.lossyScale;
            float radius = Radius > 0f ? Radius : Mathf.Abs(scale.x) * 0.5f;
            float halfHeight = (Height > 0f ? Height : Mathf.Abs(scale.y) * 2f) * 0.5f;

            Vector3 center = transform.position;
            Vector3 axis = transform.up;
            Vector3 right = transform.right;
            Vector3 forward = transform.forward;

            Gizmos.color = new Color(0.2f, 0.7f, 1f, 0.6f);
            Gizmos.DrawLine(center - axis * halfHeight, center + axis * halfHeight);
            DrawCircle(center + axis * halfHeight, right, forward, radius);
            DrawCircle(center - axis * halfHeight, right, forward, radius);
        }

        private static void DrawCircle(
            Vector3 center,
            Vector3 right,
            Vector3 forward,
            float radius)
        {
            const int segments = 16;
            Vector3 previous = center + right * radius;

            for (int i = 1; i <= segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                Vector3 point = center +
                                right * (Mathf.Cos(angle) * radius) +
                                forward * (Mathf.Sin(angle) * radius);
                Gizmos.DrawLine(previous, point);
                previous = point;
            }
        }

        private static Float3 ToFloat3(Vector3 value) =>
            new Float3(value.x, value.y, value.z);
    }
}
