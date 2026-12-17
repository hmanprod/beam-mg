using UnityEngine;

namespace BeamMG.Runtime.Vehicle
{
    /// <summary>
    /// Débris de roue arrachée (2C) : balistique simple (gravité, rebond au
    /// plan du sol, roulis), sans Rigidbody. Le GameObject se détruit après
    /// Lifetime secondes pour ne pas s'accumuler.
    /// </summary>
    public sealed class WheelDebris : MonoBehaviour
    {
        public float Lifetime = 20f;
        public float Restitution = 0.28f;
        public float GroundFriction = 0.65f;
        public float Gravity = 9.81f;

        private Vector3 _velocity;
        private float _spin;
        private float _radius = 0.3f;
        private float _groundHeight;
        private float _age;

        public void Initialize(Vector3 velocity, float spin, float radius, float groundHeight)
        {
            _velocity = velocity;
            _spin = spin;
            _radius = Mathf.Max(0.05f, radius);
            _groundHeight = groundHeight;
            _age = 0f;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;

            _age += dt;
            if (_age >= Lifetime)
            {
                Destroy(gameObject);
                return;
            }

            _velocity.y -= Gravity * dt;
            Vector3 position = transform.position + _velocity * dt;
            float floor = _groundHeight + _radius;
            if (position.y <= floor)
            {
                position.y = floor;
                if (_velocity.y < 0f)
                {
                    _velocity.y = -_velocity.y * Restitution;
                    if (_velocity.y < 0.6f)
                        _velocity.y = 0f;
                }
                _velocity.x *= 1f - GroundFriction * dt * 2f;
                _velocity.z *= 1f - GroundFriction * dt * 2f;
                _spin *= 1f - dt * 1.5f;
            }

            transform.position = position;
            if (Mathf.Abs(_spin) > 0.01f)
                transform.Rotate(Vector3.up, _spin * Mathf.Rad2Deg * dt, Space.Self);
        }
    }
}
