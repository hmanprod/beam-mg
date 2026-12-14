using UnityEngine;
using UnityEngine.InputSystem;

namespace BeamMG.Runtime.Vehicle
{
    /// <summary>
    /// Caméra de poursuite lissée. Maintenir le clic gauche de la souris passe
    /// en caméra libre : glisser orbite autour de la voiture (pour inspecter
    /// les dégâts), la molette zoome. Relâcher revient à la poursuite.
    /// </summary>
    public sealed class FollowCamera : MonoBehaviour
    {
        public Transform Target;
        public Vector3 Offset = new Vector3(0f, 3.2f, -7f);
        public float Smoothing = 5f;
        public Vector3 LookOffset = new Vector3(0f, 0.8f, 5f);

        [Header("Caméra libre (clic gauche)")]
        public Vector3 OrbitPivotOffset = new Vector3(0f, 0.55f, 0f);
        public float OrbitSensitivity = 0.25f;
        public float OrbitMinPitch = -10f;
        public float OrbitMaxPitch = 78f;
        public float OrbitMinDistance = 2.5f;
        public float OrbitMaxDistance = 18f;
        public float OrbitZoomFactor = 0.0015f;
        public float OrbitSmoothing = 20f;

        private bool _orbiting;
        private float _orbitYaw;
        private float _orbitPitch;
        private float _orbitDistance = 7f;

        private void LateUpdate()
        {
            if (Target == null)
                return;

            Mouse mouse = Mouse.current;
            bool orbitHeld = mouse != null && mouse.leftButton.isPressed;

            if (orbitHeld)
            {
                if (!_orbiting)
                    BeginOrbit();

                Vector2 delta = mouse.delta.ReadValue();
                _orbitYaw -= delta.x * OrbitSensitivity;
                _orbitPitch = Mathf.Clamp(
                    _orbitPitch + delta.y * OrbitSensitivity,
                    OrbitMinPitch,
                    OrbitMaxPitch);

                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.001f)
                {
                    _orbitDistance = Mathf.Clamp(
                        _orbitDistance * Mathf.Exp(-scroll * OrbitZoomFactor),
                        OrbitMinDistance,
                        OrbitMaxDistance);
                }

                Vector3 pivot = Target.TransformPoint(OrbitPivotOffset);
                Quaternion rotation = Quaternion.Euler(_orbitPitch, _orbitYaw, 0f);
                Vector3 desired = pivot + rotation * new Vector3(0f, 0f, -_orbitDistance);
                float t = 1f - Mathf.Exp(-OrbitSmoothing * Time.deltaTime);
                transform.position = Vector3.Lerp(transform.position, desired, t);
                transform.LookAt(pivot);
                _orbiting = true;
                return;
            }

            _orbiting = false;

            Vector3 desiredPosition = Target.position + Target.rotation * Offset;
            float smooth = 1f - Mathf.Exp(-Smoothing * Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, desiredPosition, smooth);
            transform.LookAt(Target.position + Target.rotation * LookOffset);
        }

        private void BeginOrbit()
        {
            Vector3 pivot = Target.TransformPoint(OrbitPivotOffset);
            Vector3 offset = transform.position - pivot;
            float distance = Mathf.Max(0.01f, offset.magnitude);
            _orbitDistance = Mathf.Clamp(distance, OrbitMinDistance, OrbitMaxDistance);
            _orbitYaw = Mathf.Atan2(-offset.x, -offset.z) * Mathf.Rad2Deg;
            _orbitPitch = Mathf.Clamp(
                Mathf.Asin(Mathf.Clamp(offset.y / distance, -1f, 1f)) * Mathf.Rad2Deg,
                OrbitMinPitch,
                OrbitMaxPitch);
        }
    }
}
