using UnityEngine;

namespace BeamMG.Runtime.Vehicle
{
    /// <summary>Caméra de poursuite simple, lissée.</summary>
    public sealed class FollowCamera : MonoBehaviour
    {
        public Transform Target;
        public Vector3 Offset = new Vector3(0f, 3.2f, -7f);
        public float Smoothing = 5f;
        public Vector3 LookOffset = new Vector3(0f, 0.8f, 5f);

        private void LateUpdate()
        {
            if (Target == null)
                return;

            Vector3 desiredPosition = Target.position + Target.rotation * Offset;
            float t = 1f - Mathf.Exp(-Smoothing * Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, desiredPosition, t);
            transform.LookAt(Target.position + Target.rotation * LookOffset);
        }
    }
}
