using BeamMG.Simulation;
using BeamMG.Simulation.SoftBody;
using BeamMG.Simulation.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BeamMG.Runtime.Vehicle
{
    /// <summary>
    /// Pilote le prototype soft-body, lit les entrées et synchronise les visuels
    /// (caisse + 4 roues). Aucun Rigidbody : toute la physique vient du solveur.
    /// </summary>
    public sealed class VehicleController : MonoBehaviour
    {
        public SoftBodyVehicle Vehicle { get; private set; }
        public Transform ChassisVisual { get; private set; }
        public Transform[] WheelVisuals { get; private set; }

        public Vector3 SpawnPosition = new Vector3(0f, 2f, -250f);
        public float MaxDeltaTime = 1f / 30f;

        private Quaternion[] _wheelBaseRotations;
        private Material _chassisMaterial;
        private Material _wheelMaterial;

        public void Initialize(SoftBodyVehicle vehicle, Vector3 spawnPosition)
        {
            Vehicle = vehicle;
            SpawnPosition = spawnPosition;

            _chassisMaterial = CreateMaterial(new Color(0.75f, 0.18f, 0.12f));
            _wheelMaterial = CreateMaterial(new Color(0.08f, 0.08f, 0.09f));

            ChassisVisual = CreateChassisVisual();
            WheelVisuals = new Transform[vehicle.Wheels.Length];
            _wheelBaseRotations = new Quaternion[vehicle.Wheels.Length];

            for (int i = 0; i < vehicle.Wheels.Length; i++)
            {
                WheelVisuals[i] = CreateWheelVisual(i);
                _wheelBaseRotations[i] = Quaternion.Euler(0f, 0f, 90f);
            }

            UpdateVisuals();
        }

        private void Update()
        {
            if (Vehicle == null)
                return;

            ReadInput();

            float dt = Mathf.Min(Time.deltaTime, MaxDeltaTime);
            if (dt <= 0f)
                return;

            Vehicle.Step(dt);
            UpdateVisuals();
        }

        private void ReadInput()
        {
            float throttle = 0f;
            float brake = 0f;
            float steer = 0f;

            Keyboard keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed)
                    throttle = 1f;
                if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed)
                    brake = 1f;
                if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed)
                    steer -= 1f;
                if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed)
                    steer += 1f;
                if (keyboard.spaceKey.isPressed)
                    brake = 1f;
                if (keyboard.rKey.wasPressedThisFrame)
                    ResetVehicle();
            }

            Gamepad gamepad = Gamepad.current;
            if (gamepad != null)
            {
                steer += gamepad.leftStick.ReadValue().x;
                throttle += gamepad.rightTrigger.ReadValue();
                brake += gamepad.leftTrigger.ReadValue();
                if (gamepad.buttonSouth.wasPressedThisFrame)
                    ResetVehicle();
            }

            Vehicle.Throttle = Mathf.Clamp01(throttle);
            Vehicle.Brake = Mathf.Clamp01(brake);
            Vehicle.Steering = Mathf.Clamp(steer, -1f, 1f);
        }

        private void ResetVehicle()
        {
            Vehicle.Reset(ToFloat3(SpawnPosition));
            UpdateVisuals();
        }

        private void UpdateVisuals()
        {
            Float3 center = Vehicle.Center;
            Vector3 position = ToVector3(center);
            Quaternion rotation = Quaternion.LookRotation(
                ToVector3(Vehicle.Forward),
                ToVector3(Vehicle.Up));

            ChassisVisual.SetPositionAndRotation(position, rotation);

            for (int i = 0; i < Vehicle.Wheels.Length; i++)
            {
                Wheel wheel = Vehicle.Wheels[i];
                SoftBodyNode anchor = Vehicle.World.Nodes[wheel.Anchor];
                Vector3 wheelPosition = ToVector3(anchor.Position)
                                        - ToVector3(Vehicle.Up) * (Vehicle.RestLength - wheel.Compression);

                WheelVisuals[i].SetPositionAndRotation(
                    wheelPosition,
                    rotation * _wheelBaseRotations[i] * Quaternion.Euler(0f, wheel.SpinAngle * Mathf.Rad2Deg, 0f));
            }
        }

        private Transform CreateChassisVisual()
        {
            GameObject chassis = GameObject.CreatePrimitive(PrimitiveType.Cube);
            chassis.name = "ChassisVisual";
            chassis.transform.SetParent(transform, false);
            chassis.transform.localScale = new Vector3(1.8f, 1.2f, 4.2f);
            RemoveCollider(chassis);
            chassis.GetComponent<MeshRenderer>().sharedMaterial = _chassisMaterial;

            GameObject cabin = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cabin.name = "Cabin";
            cabin.transform.SetParent(chassis.transform, false);
            cabin.transform.localPosition = new Vector3(0f, 0.72f, -0.25f);
            cabin.transform.localScale = new Vector3(1.35f, 0.65f, 1.8f);
            RemoveCollider(cabin);
            cabin.GetComponent<MeshRenderer>().sharedMaterial = CreateMaterial(new Color(0.1f, 0.12f, 0.15f));

            return chassis.transform;
        }

        private Transform CreateWheelVisual(int index)
        {
            GameObject wheel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            wheel.name = $"Wheel_{index}";
            wheel.transform.SetParent(transform, false);
            wheel.transform.localScale = new Vector3(
                Vehicle.WheelRadius * 2f,
                Vehicle.WheelRadius * 0.7f,
                Vehicle.WheelRadius * 2f);
            RemoveCollider(wheel);
            wheel.GetComponent<MeshRenderer>().sharedMaterial = _wheelMaterial;
            return wheel.transform;
        }

        private static void RemoveCollider(GameObject go)
        {
            Collider collider = go.GetComponent<Collider>();
            if (collider != null)
                Destroy(collider);
        }

        private static Material CreateMaterial(Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                shader = Shader.Find("Standard");

            var material = new Material(shader) { color = color };
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            return material;
        }

        private static Vector3 ToVector3(Float3 value) => new Vector3(value.X, value.Y, value.Z);
        private static Float3 ToFloat3(Vector3 value) => new Float3(value.x, value.y, value.z);

        private void OnGUI()
        {
            if (Vehicle == null)
                return;

            int grounded = 0;
            for (int i = 0; i < Vehicle.Wheels.Length; i++)
            {
                if (Vehicle.Wheels[i].IsGrounded)
                    grounded++;
            }

            float speedKmh = Mathf.Abs(Vehicle.Speed) * 3.6f;
            GUI.Box(new Rect(12f, 12f, 260f, 116f), "beam-mg — prototype");
            GUI.Label(new Rect(24f, 38f, 240f, 20f), $"Vitesse : {speedKmh:0} km/h");
            GUI.Label(new Rect(24f, 58f, 240f, 20f), $"Roues au sol : {grounded}/4");
            GUI.Label(new Rect(24f, 78f, 240f, 20f),
                $"Gaz {Vehicle.Throttle:0.0} · Frein {Vehicle.Brake:0.0} · Direction {Vehicle.Steering:0.0}");
            GUI.Label(new Rect(24f, 98f, 240f, 20f), "WASD / manette · R = reset");
        }
    }
}
