using UnityEngine;
using UnityEngine.InputSystem;

namespace BeamMG.Runtime.Vehicle
{
    /// <summary>
    /// Caméra de poursuite lissée. La touche C bascule en caméra libre :
    /// la souris orbite autour de la voiture (curseur verrouillé) et le
    /// défilement à deux doigts / molette zoome. C à nouveau revient à la
    /// poursuite. Pensé pour inspecter les dégâts.
    /// </summary>
    public sealed class FollowCamera : MonoBehaviour
    {
        public Transform Target;
        public Vector3 Offset = new Vector3(0f, 3.2f, -7f);
        public float Smoothing = 5f;
        public Vector3 LookOffset = new Vector3(0f, 0.8f, 5f);

        [Header("Caméra libre (touche C)")]
        public Key OrbitKey = Key.C;
        public Vector3 OrbitPivotOffset = new Vector3(0f, 0.55f, 0f);
        public float OrbitSensitivity = 0.20f;
        public float OrbitMinPitch = -10f;
        public float OrbitMaxPitch = 78f;
        public float OrbitMinDistance = 2.5f;
        public float OrbitMaxDistance = 18f;
        public float OrbitZoomFactor = 0.35f;
        public float OrbitSmoothing = 20f;

        private bool _orbiting;
        private float _orbitYaw;
        private float _orbitPitch;
        private float _orbitDistance = 7f;

        private void OnDisable()
        {
            if (_orbiting)
                ExitOrbit();
        }

        private void LateUpdate()
        {
            if (Target == null)
                return;

            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard[OrbitKey].wasPressedThisFrame)
            {
                if (_orbiting)
                    ExitOrbit();
                else
                    BeginOrbit();
            }

            if (_orbiting)
            {
                Mouse mouse = Mouse.current;
                if (mouse != null)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    _orbitYaw -= delta.x * OrbitSensitivity;
                    _orbitPitch = Mathf.Clamp(
                        _orbitPitch + delta.y * OrbitSensitivity,
                        OrbitMinPitch,
                        OrbitMaxPitch);

                    float scroll = mouse.scroll.ReadValue().y;
                    if (Mathf.Abs(scroll) > 0.0001f)
                    {
                        // Molette : ~120 par cran. Trackpad macOS : valeurs
                        // beaucoup plus petites et fractionnaires.
                        float normalized = Mathf.Abs(scroll) > 20f
                            ? scroll / 120f
                            : scroll / 8f;
                        normalized = Mathf.Clamp(normalized, -2f, 2f);
                        _orbitDistance = Mathf.Clamp(
                            _orbitDistance * Mathf.Exp(-normalized * OrbitZoomFactor),
                            OrbitMinDistance,
                            OrbitMaxDistance);
                    }
                }

                Vector3 pivot = Target.TransformPoint(OrbitPivotOffset);
                Quaternion rotation = Quaternion.Euler(_orbitPitch, _orbitYaw, 0f);
                Vector3 desired = pivot + rotation * new Vector3(0f, 0f, -_orbitDistance);
                float t = 1f - Mathf.Exp(-OrbitSmoothing * Time.deltaTime);
                transform.position = Vector3.Lerp(transform.position, desired, t);
                transform.LookAt(pivot);
                return;
            }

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
            _orbiting = true;

            if (Application.isPlaying)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        private void ExitOrbit()
        {
            _orbiting = false;
            if (Application.isPlaying)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }
    }
}
