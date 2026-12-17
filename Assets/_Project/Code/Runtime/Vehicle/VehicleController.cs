using BeamMG.Runtime.Collision;
using BeamMG.Runtime.Input;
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
        public float SimulationStep = 1f / 60f;
        public int MaxStepsPerFrame = 4;
        public float MaxDeltaTime = 1f / 30f;
        public bool InputEnabled = true;
        public bool AutoSimulate = true;
        public bool ShowHud = true;
        public bool AudioEnabled = true;
        /// <summary>Audio global coupé (état partagé GameAudio, conservé entre les scènes).</summary>
        public bool AudioMuted => GameAudio.Muted;
        public IVehicleInputSource InputSource;

        [Header("Réglage visuel local")]
        public Vector3 ModelOffset = new Vector3(0f, 0.14f, 0f);
        public Vector3 WheelVisualOffset = Vector3.zero;
        public float WheelTrackOffset = 0f;
        /// <summary>Largeur visuelle du pneu (m) — 175/70 R13 ~ 0,185 m.</summary>
        public float WheelWidth = 0.185f;
        public bool UseMeshSkinning = true;

        private Material _chassisMaterial;
        private Material _wheelMaterial;
        private Material _rimMaterial;
        private Material _discMaterial;
        private readonly System.Collections.Generic.List<Material> _taillightMaterials =
            new System.Collections.Generic.List<Material>();
        private readonly System.Collections.Generic.List<int> _detachedWheelVisuals =
            new System.Collections.Generic.List<int>();
        /// <summary>Nombre de matériaux de feux arrière émissifs pilotés par le freinage.</summary>
        public int TaillightMaterialCount => _taillightMaterials.Count;
        /// <summary>Intensité d'émission courante des feux arrière (0,2 au repos, ~2,6 au freinage).</summary>
        public float BrakeLightIntensity { get; private set; } = 0.2f;
        private GameObject _modelInstance;
        private Transform _modelRoot;
        private VehicleMeshSkinner _meshSkinner;
        private Vector3 _modelLocalPosition;
        private Vector3 _initialCenter;
        private Vector3 _spawnCenter;
        private float _accumulator;

        private readonly System.Diagnostics.Stopwatch _stepTimer =
            new System.Diagnostics.Stopwatch();
        private float _smoothedFrameMs = 16.7f;
        private float _smoothedPhysicsMs;
        private float _smoothedVisualMs;
        private float _fps;
        private float _hudRefreshTimer;
        private string _fpsText = "FPS : --";
        private string _profilingText = "Physique : -- · Visuel : --";

        // Interpolation de rendu : la physique avance en pas fixe 1/60, les
        // visuels sont rendus entre l'état précédent et l'état courant avec
        // alpha = reste d'accumulateur / pas. Supprime les saccades quand le
        // nombre de pas par image varie (FPS non multiples de 60).
        private struct WheelVisualState
        {
            public Vector3 Position;
            public Vector3 Forward;
            public Vector3 ContactNormal;
            public float SpinAngle;
        }

        private Vector3[] _prevNodePositions = System.Array.Empty<Vector3>();
        private Vector3[] _currNodePositions = System.Array.Empty<Vector3>();
        private Vector3[] _interpNodePositions = System.Array.Empty<Vector3>();
        private Vector3 _prevCenter;
        private Vector3 _currCenter;
        private Quaternion _prevRotation = Quaternion.identity;
        private Quaternion _currRotation = Quaternion.identity;
        private WheelVisualState[] _prevWheelStates = System.Array.Empty<WheelVisualState>();
        private WheelVisualState[] _currWheelStates = System.Array.Empty<WheelVisualState>();
        private WheelVisualState[] _interpWheelStates = System.Array.Empty<WheelVisualState>();
        private bool _hasVisualSnapshots;

        public void Initialize(SoftBodyVehicle vehicle, Vector3 spawnPosition)
        {
            Vehicle = vehicle;
            SpawnPosition = spawnPosition;
            int nodeCount = vehicle.World.NodeCount;
            _prevNodePositions = new Vector3[nodeCount];
            _currNodePositions = new Vector3[nodeCount];
            _interpNodePositions = new Vector3[nodeCount];
            int wheelCount = vehicle.Wheels.Length;
            _prevWheelStates = new WheelVisualState[wheelCount];
            _currWheelStates = new WheelVisualState[wheelCount];
            _interpWheelStates = new WheelVisualState[wheelCount];
            Vehicle.SurfaceQuery = point => SurfaceZone.Sample(
                new Vector3(point.X, point.Y, point.Z));

            _chassisMaterial = CreateMaterial(new Color(0.75f, 0.18f, 0.12f));
            _wheelMaterial = CreateMaterial(new Color(0.045f, 0.045f, 0.05f));
            _rimMaterial = CreateMaterial(new Color(0.62f, 0.63f, 0.66f));
            _discMaterial = CreateMaterial(new Color(0.38f, 0.39f, 0.41f));

            ChassisVisual = CreateChassisVisual();
            WheelVisuals = new Transform[vehicle.Wheels.Length];

            for (int i = 0; i < vehicle.Wheels.Length; i++)
                WheelVisuals[i] = CreateWheelVisual(i);

            _initialCenter = ToVector3(Vehicle.Center);
            _spawnCenter = spawnPosition;
            RegisterStaticColliders();
            TryLoadMistralModel();

            if (AudioEnabled)
            {
                var audio = GetComponent<VehicleAudio>();
                if (audio == null)
                    audio = gameObject.AddComponent<VehicleAudio>();
                audio.Initialize(vehicle);
            }

            Vehicle.WheelDetached += OnWheelDetached;
            SyncVisualSnapshots();
            UpdateVisuals(1f);
        }

        private void OnDestroy()
        {
            if (Vehicle != null)
                Vehicle.WheelDetached -= OnWheelDetached;
        }

        private void Update()
        {
            if (Vehicle == null)
                return;

            UpdateFrameStats(Time.unscaledDeltaTime);

            if (!AutoSimulate)
                return;

            ReadInput();

            float dt = Mathf.Min(Time.deltaTime, MaxDeltaTime);
            if (dt <= 0f)
                return;

            _accumulator = Mathf.Min(
                _accumulator + dt,
                SimulationStep * Mathf.Max(1, MaxStepsPerFrame));

            int steps = 0;
            float step = Mathf.Max(1e-4f, SimulationStep);

            _stepTimer.Restart();
            while (_accumulator >= step && steps < MaxStepsPerFrame)
            {
                CaptureSnapshot(_prevNodePositions, _prevWheelStates,
                    out _prevCenter, out _prevRotation);
                Vehicle.Step(step);
                CaptureSnapshot(_currNodePositions, _currWheelStates,
                    out _currCenter, out _currRotation);
                _hasVisualSnapshots = true;
                _accumulator -= step;
                steps++;
            }
            _stepTimer.Stop();

            if (steps > 0)
            {
                _smoothedPhysicsMs = Smooth(
                    _smoothedPhysicsMs,
                    (float)_stepTimer.Elapsed.TotalMilliseconds);
            }

            _stepTimer.Restart();
            float alpha = _hasVisualSnapshots
                ? Mathf.Clamp01(_accumulator / step)
                : 1f;
            UpdateVisuals(alpha);
            _stepTimer.Stop();

            _smoothedVisualMs = Smooth(
                _smoothedVisualMs,
                (float)_stepTimer.Elapsed.TotalMilliseconds);
        }

        private void CaptureSnapshot(
            Vector3[] nodePositions,
            WheelVisualState[] wheelStates,
            out Vector3 center,
            out Quaternion rotation)
        {
            SoftBodyWorld world = Vehicle.World;
            int nodeCount = Mathf.Min(nodePositions.Length, world.NodeCount);
            for (int i = 0; i < nodeCount; i++)
            {
                Float3 p = world.Nodes[i].Position;
                nodePositions[i] = new Vector3(p.X, p.Y, p.Z);
            }

            center = ToVector3(Vehicle.Center);
            Vector3 forward = ToVector3(Vehicle.Forward);
            Vector3 up = ToVector3(Vehicle.Up);
            rotation = forward.sqrMagnitude > 1e-6f && up.sqrMagnitude > 1e-6f
                ? Quaternion.LookRotation(forward.normalized, up.normalized)
                : Quaternion.identity;

            int wheelCount = Mathf.Min(wheelStates.Length, Vehicle.Wheels.Length);
            for (int i = 0; i < wheelCount; i++)
            {
                Wheel wheel = Vehicle.Wheels[i];
                wheelStates[i] = new WheelVisualState
                {
                    Position = ToVector3(wheel.WorldPosition),
                    Forward = ToVector3(wheel.WorldForward),
                    ContactNormal = ToVector3(wheel.ContactNormal),
                    SpinAngle = wheel.SpinAngle,
                };
            }
        }

        /// <summary>Recale les instantanés visuels sur l'état physique courant (reset, collision externe).</summary>
        private void SyncVisualSnapshots()
        {
            if (Vehicle == null)
                return;

            CaptureSnapshot(_currNodePositions, _currWheelStates,
                out _currCenter, out _currRotation);
            System.Array.Copy(_currNodePositions, _prevNodePositions, _currNodePositions.Length);
            System.Array.Copy(_currWheelStates, _prevWheelStates, _currWheelStates.Length);
            _prevCenter = _currCenter;
            _prevRotation = _currRotation;
            _hasVisualSnapshots = true;
        }

        private void UpdateFrameStats(float unscaledDeltaTime)
        {
            if (unscaledDeltaTime <= 0f)
                return;

            _smoothedFrameMs = Smooth(
                _smoothedFrameMs,
                unscaledDeltaTime * 1000f);

            _hudRefreshTimer += unscaledDeltaTime;
            if (_hudRefreshTimer < 0.25f)
                return;

            _hudRefreshTimer = 0f;
            _fps = 1000f / Mathf.Max(0.01f, _smoothedFrameMs);
            _fpsText = $"FPS : {_fps:0} · frame {_smoothedFrameMs:0.0} ms";
            _profilingText =
                $"Physique : {_smoothedPhysicsMs:0.00} ms · Visuel : {_smoothedVisualMs:0.00} ms";
        }

        private static float Smooth(float current, float target) =>
            current <= 0f ? target : Mathf.Lerp(current, target, 0.12f);

        /// <summary>Avance la simulation d'un pas fixe (tests/scénarios).</summary>
        public void SimulateStep(float deltaTime)
        {
            if (Vehicle == null || deltaTime <= 0f)
                return;

            if (InputSource != null)
            {
                Vehicle.Throttle = Mathf.Clamp01(InputSource.Throttle);
                Vehicle.Steering = Mathf.Clamp(InputSource.Steering, -1f, 1f);
                Vehicle.Brake = Mathf.Clamp01(InputSource.Brake);
                Vehicle.Handbrake = Mathf.Clamp01(InputSource.Handbrake);
            }

            Vehicle.Step(deltaTime);
            SyncVisualSnapshots();
            UpdateVisuals(1f);
        }

        private void ReadInput()
        {
            if (!InputEnabled)
                return;

            if (InputSource != null)
            {
                Vehicle.Throttle = Mathf.Clamp01(InputSource.Throttle);
                Vehicle.Steering = Mathf.Clamp(InputSource.Steering, -1f, 1f);
                Vehicle.Brake = Mathf.Clamp01(InputSource.Brake);
                Vehicle.Handbrake = Mathf.Clamp01(InputSource.Handbrake);
                return;
            }

            float throttle = 0f;
            float brake = 0f;
            float handbrake = 0f;
            float clutch = 0f;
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
                    handbrake = 1f;
                if (keyboard.leftShiftKey.isPressed)
                    clutch = 1f;
                if (keyboard.eKey.wasPressedThisFrame)
                    Vehicle.Powertrain.RequestUpshift();
                if (keyboard.qKey.wasPressedThisFrame)
                    Vehicle.Powertrain.RequestDownshift();
                if (keyboard.tKey.wasPressedThisFrame)
                    Vehicle.Powertrain.CycleMode();
                if (keyboard.rKey.wasPressedThisFrame)
                    ResetVehicle();
                if (keyboard.mKey.wasPressedThisFrame)
                    ToggleMute();
            }

            Gamepad gamepad = Gamepad.current;
            if (gamepad != null)
            {
                steer += gamepad.leftStick.ReadValue().x;
                throttle += gamepad.rightTrigger.ReadValue();
                brake += gamepad.leftTrigger.ReadValue();
                if (gamepad.rightShoulder.isPressed)
                    handbrake = 1f;
                if (gamepad.leftShoulder.isPressed)
                    clutch = 1f;
                if (gamepad.dpad.up.wasPressedThisFrame)
                    Vehicle.Powertrain.RequestUpshift();
                if (gamepad.dpad.down.wasPressedThisFrame)
                    Vehicle.Powertrain.RequestDownshift();
                if (gamepad.startButton.wasPressedThisFrame)
                    Vehicle.Powertrain.CycleMode();
                if (gamepad.buttonSouth.wasPressedThisFrame)
                    ResetVehicle();
                if (gamepad.selectButton.wasPressedThisFrame)
                    ToggleMute();
            }

            Vehicle.Throttle = Mathf.Clamp01(throttle);
            Vehicle.Brake = Mathf.Clamp01(brake);
            Vehicle.Handbrake = Mathf.Clamp01(handbrake);
            Vehicle.Steering = Mathf.Clamp(steer, -1f, 1f);
            Vehicle.Powertrain.ClutchPedal = Mathf.Clamp01(clutch);
        }

        /// <summary>Bascule le mute global (M ou bouton Select manette).</summary>
        public void ToggleMute()
        {
            GameAudio.ToggleMute();
        }

        public void ResetToSpawn()
        {
            if (Vehicle == null)
                return;

            Vehicle.Reset(ToFloat3(SpawnPosition));
            RestoreDetachedWheelVisuals();
            _accumulator = 0f;
            SyncVisualSnapshots();
            UpdateVisuals(1f);
        }

        private void ResetVehicle()
        {
            ResetToSpawn();
        }

        /// <summary>Signale un impact (collision véhicule-véhicule) à l'audio.
        /// Les dégâts locaux sont marqués par SoftBodyWorldCollision.Resolve.</summary>
        public void NotifyImpact(float speed)
        {
            VehicleAudio audio = GetComponent<VehicleAudio>();
            if (audio != null)
                audio.TriggerCrash(speed);
        }

        /// <summary>Force la mise à jour des visuels (après une collision externe).</summary>
        public void RefreshVisuals()
        {
            if (Vehicle == null)
                return;
            SyncVisualSnapshots();
            UpdateVisuals(1f);
        }

        private void UpdateVisuals(float alpha = 1f)
        {
            Vector3 position;
            Quaternion rotation;
            Vector3[] nodePositions = null;

            if (_hasVisualSnapshots &&
                _currNodePositions.Length == Vehicle.World.NodeCount)
            {
                position = Vector3.LerpUnclamped(_prevCenter, _currCenter, alpha);
                rotation = Quaternion.SlerpUnclamped(_prevRotation, _currRotation, alpha);

                int nodeCount = _currNodePositions.Length;
                for (int i = 0; i < nodeCount; i++)
                {
                    _interpNodePositions[i] = Vector3.LerpUnclamped(
                        _prevNodePositions[i], _currNodePositions[i], alpha);
                }
                nodePositions = _interpNodePositions;

                int wheelCount = _currWheelStates.Length;
                for (int i = 0; i < wheelCount; i++)
                {
                    WheelVisualState a = _prevWheelStates[i];
                    WheelVisualState b = _currWheelStates[i];
                    WheelVisualState s = _interpWheelStates[i];
                    s.Position = Vector3.LerpUnclamped(a.Position, b.Position, alpha);
                    s.Forward = Vector3.LerpUnclamped(a.Forward, b.Forward, alpha);
                    s.ContactNormal = Vector3.LerpUnclamped(a.ContactNormal, b.ContactNormal, alpha);
                    s.SpinAngle = a.SpinAngle + (b.SpinAngle - a.SpinAngle) * alpha;
                    _interpWheelStates[i] = s;
                }
            }
            else
            {
                position = ToVector3(Vehicle.Center);
                rotation = Quaternion.LookRotation(
                    ToVector3(Vehicle.Forward),
                    ToVector3(Vehicle.Up));
            }

            ChassisVisual.SetPositionAndRotation(position, rotation);

            if (_modelInstance != null)
            {
                if (_meshSkinner != null && _meshSkinner.IsInitialized)
                {
                    _modelRoot.SetPositionAndRotation(_spawnCenter, Quaternion.identity);
                }
                else
                {
                    _modelRoot.SetPositionAndRotation(position, rotation);
                    _modelInstance.transform.localPosition = _modelLocalPosition + ModelOffset;
                }
            }

            for (int i = 0; i < Vehicle.Wheels.Length; i++)
            {
                Wheel wheel = Vehicle.Wheels[i];
                if (wheel.IsDetached || WheelVisuals[i] == null)
                    continue;
                Vector3 wheelPosition;
                Vector3 wheelForward;
                Vector3 contactNormal;
                float spinAngle;

                if (nodePositions != null && i < _interpWheelStates.Length)
                {
                    WheelVisualState state = _interpWheelStates[i];
                    wheelPosition = state.Position;
                    wheelForward = state.Forward;
                    contactNormal = state.ContactNormal;
                    spinAngle = state.SpinAngle;
                }
                else
                {
                    wheelPosition = ToVector3(wheel.WorldPosition);
                    wheelForward = ToVector3(wheel.WorldForward);
                    contactNormal = ToVector3(wheel.ContactNormal);
                    spinAngle = wheel.SpinAngle;
                }

                if (wheelForward.sqrMagnitude < 1e-6f)
                    wheelForward = ToVector3(Vehicle.Forward);
                if (contactNormal.sqrMagnitude < 1e-6f)
                    contactNormal = ToVector3(Vehicle.Up);

                wheelForward.Normalize();
                contactNormal.Normalize();

                Vector3 axle = Vector3.Cross(contactNormal, wheelForward).normalized;
                Quaternion wheelRotation = Quaternion.LookRotation(wheelForward, axle);

                Vector3 trackOffset = ToVector3(Vehicle.Right)
                                       * (wheel.IsLeft ? -WheelTrackOffset : WheelTrackOffset);

                WheelVisuals[i].SetPositionAndRotation(
                    wheelPosition + trackOffset + WheelVisualOffset,
                    wheelRotation * Quaternion.Euler(0f, spinAngle * Mathf.Rad2Deg, 0f));
            }

            if (_meshSkinner != null && _meshSkinner.IsInitialized)
            {
                if (nodePositions != null)
                    _meshSkinner.ApplyInterpolated(nodePositions, position, rotation);
                else
                    _meshSkinner.Apply();
            }

            UpdateBrakeLights();
        }

        /// <summary>
        /// Détache le visuel de la roue et en fait un débris balistique simple
        /// (gravité, rebond au sol, roulis, disparition après quelques secondes).
        /// </summary>
        private void OnWheelDetached(int index)
        {
            if (index < 0 || index >= WheelVisuals.Length)
                return;
            Transform visual = WheelVisuals[index];
            if (visual == null)
                return;

            Wheel wheel = Vehicle.Wheels[index];
            Vector3 velocity = ToVector3(wheel.DetachVelocity);
            velocity.y = Mathf.Max(velocity.y, 0f) + 1.6f;
            float radius = wheel.Radius > 0f ? wheel.Radius : Vehicle.WheelRadius;

            visual.SetParent(null, true);
            WheelDebris debris = visual.gameObject.AddComponent<WheelDebris>();
            debris.Initialize(velocity, wheel.DetachSpin, radius, Vehicle.World.GroundHeight);
            _detachedWheelVisuals.Add(index);
        }

        private void RestoreDetachedWheelVisuals()
        {
            for (int i = 0; i < _detachedWheelVisuals.Count; i++)
            {
                int index = _detachedWheelVisuals[i];
                if (index < 0 || index >= WheelVisuals.Length)
                    continue;
                if (WheelVisuals[index] != null)
                    Destroy(WheelVisuals[index].gameObject);
                WheelVisuals[index] = CreateWheelVisual(index);
            }
            _detachedWheelVisuals.Clear();
        }

        private void UpdateBrakeLights()
        {
            float brake = Mathf.Clamp01(Mathf.Max(Vehicle.Brake, Vehicle.Handbrake));
            float intensity = 0.2f + brake * 2.4f;
            BrakeLightIntensity = intensity;
            if (_taillightMaterials.Count == 0)
                return;

            Color color = new Color(1f, 0.08f, 0.05f) * intensity;
            for (int i = 0; i < _taillightMaterials.Count; i++)
            {
                Material material = _taillightMaterials[i];
                if (material != null)
                    material.SetColor("_EmissionColor", color);
            }
        }

        private void RegisterStaticColliders()
        {
            SoftBodyBox[] boxes = Object.FindObjectsByType<SoftBodyBox>();
            for (int i = 0; i < boxes.Length; i++)
                boxes[i].Register(Vehicle.World);

            SoftBodyCylinder[] cylinders = Object.FindObjectsByType<SoftBodyCylinder>();
            for (int i = 0; i < cylinders.Length; i++)
                cylinders[i].Register(Vehicle.World);

            SoftBodyMeshCollider[] meshes = Object.FindObjectsByType<SoftBodyMeshCollider>();
            for (int i = 0; i < meshes.Length; i++)
                meshes[i].Register(Vehicle.World);
        }

        private void TryLoadMistralModel()
        {
            GameObject prefab = Resources.Load<GameObject>("BeamNG/Mistral/kajzercolt_base");
            if (prefab == null)
                prefab = Resources.Load<GameObject>("BeamNG/Mistral/kajzercolt");
            if (prefab == null)
                return;

            _modelRoot = new GameObject("MistralModelRoot").transform;
            _modelRoot.SetParent(transform, false);

            _modelInstance = Instantiate(prefab, _modelRoot);
            _modelInstance.name = "MistralModel";
            _modelLocalPosition = -(_initialCenter - _spawnCenter);

            if (UseMeshSkinning)
            {
                _modelRoot.SetPositionAndRotation(_spawnCenter, Quaternion.identity);
                _modelInstance.transform.localPosition = Vector3.zero;
            }
            else
            {
                _modelInstance.transform.localPosition = _modelLocalPosition + ModelOffset;
            }

            _modelInstance.transform.localRotation = Quaternion.identity;
            _modelInstance.transform.localScale = Vector3.one;

            MeshRenderer[] renderers = _modelInstance.GetComponentsInChildren<MeshRenderer>();
            for (int i = 0; i < renderers.Length; i++)
            {
                Material[] materials = renderers[i].sharedMaterials;
                for (int m = 0; m < materials.Length; m++)
                {
                    Material converted = ToUrpMaterial(materials[m]);
                    materials[m] = converted;
                    if (converted != null &&
                        converted.HasProperty("_EmissionColor") &&
                        converted.name.IndexOf("taillight", System.StringComparison.OrdinalIgnoreCase) >= 0 &&
                        !_taillightMaterials.Contains(converted))
                        _taillightMaterials.Add(converted);
                }
                renderers[i].sharedMaterials = materials;
            }

            MeshRenderer chassisRenderer = ChassisVisual.GetComponent<MeshRenderer>();
            if (chassisRenderer != null)
                chassisRenderer.enabled = false;

            Transform cabin = ChassisVisual.Find("Cabin");
            if (cabin != null)
            {
                MeshRenderer cabinRenderer = cabin.GetComponent<MeshRenderer>();
                if (cabinRenderer != null)
                    cabinRenderer.enabled = false;
            }

            if (UseMeshSkinning)
            {
                _meshSkinner = _modelRoot.gameObject.AddComponent<VehicleMeshSkinner>();
                _meshSkinner.Initialize(Vehicle.World, Vehicle);
            }
        }

        private static Material ToUrpMaterial(Material source)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                return source;

            Color color = new Color(0.55f, 0.55f, 0.55f);
            if (source != null && source.HasProperty("_Color"))
                color = source.color;

            var material = new Material(shader);
            string sourceName = source != null ? source.name : "Material";
            material.name = sourceName;

            // Palette de lecture (art pass P3) : les MTL locaux ne portent que
            // des gris (Kd 0,55/0,80), on retrouve une voiture lisible par
            // famille de matériaux (carrosserie peinte, vitres sombres, feux
            // émissifs, intérieur et mécanique sombres/métalliques).
            string lower = sourceName.ToLowerInvariant();
            float metallic = 0f;
            float smoothness = 0.35f;
            Color emission = Color.black;
            bool hasEmission = false;

            if (lower.Contains("invis"))
            {
                color = new Color(0.2f, 0.2f, 0.2f);
            }
            else if (lower.Contains("glass"))
            {
                if (lower.Contains("headlight") || lower.Contains("foglight"))
                {
                    color = new Color(0.95f, 0.93f, 0.82f);
                    emission = new Color(1f, 0.95f, 0.82f) * 0.9f;
                    hasEmission = true;
                    smoothness = 0.85f;
                }
                else if (lower.Contains("taillight"))
                {
                    color = new Color(0.55f, 0.04f, 0.03f);
                    emission = new Color(1f, 0.08f, 0.05f) * 0.2f;
                    hasEmission = true;
                    smoothness = 0.85f;
                }
                else if (lower.Contains("signal"))
                {
                    color = new Color(0.85f, 0.42f, 0.05f);
                    emission = new Color(1f, 0.45f, 0.05f) * 0.12f;
                    hasEmission = true;
                    smoothness = 0.8f;
                }
                else
                {
                    color = new Color(0.07f, 0.11f, 0.15f);
                    metallic = 0.15f;
                    smoothness = 0.92f;
                }
            }
            else if (lower.Contains("headlight") || lower.Contains("highbeam") ||
                     lower.Contains("lowbeam") || lower.Contains("foglight"))
            {
                color = new Color(0.95f, 0.93f, 0.82f);
                emission = new Color(1f, 0.95f, 0.82f) * 1.1f;
                hasEmission = true;
                smoothness = 0.8f;
            }
            else if (lower.Contains("taillight") || lower.Contains("chmsl"))
            {
                color = new Color(0.55f, 0.04f, 0.03f);
                emission = new Color(1f, 0.08f, 0.05f) * 0.2f;
                hasEmission = true;
                smoothness = 0.8f;
            }
            else if (lower.Contains("signal") || lower.Contains("hazard"))
            {
                color = new Color(0.85f, 0.42f, 0.05f);
                emission = new Color(1f, 0.45f, 0.05f) * 0.12f;
                hasEmission = true;
                smoothness = 0.75f;
            }
            else if (lower.Contains("interior") || lower.Contains("seat") ||
                     lower.Contains("dash") || lower.Contains("grille") ||
                     lower.Contains("abs-") || lower.Contains("battery") ||
                     lower.Contains("mirror") || lower.Contains("rubber") ||
                     lower.Contains("plastic"))
            {
                color = new Color(0.075f, 0.078f, 0.085f);
                smoothness = 0.3f;
            }
            else if (lower.Contains("mechanical") || lower.Contains("metal") ||
                     lower.Contains("exhaust") || lower.Contains("engines") ||
                     lower.Contains("raceparts") || lower.Contains("valvecover") ||
                     lower.Contains("rollcage") || lower.Contains("hightemp") ||
                     lower.Contains("generic_perf") || lower.Contains("midsize") ||
                     lower.Contains("us_semi") || lower.Contains("generic_rally"))
            {
                color = new Color(0.34f, 0.35f, 0.37f);
                metallic = 0.75f;
                smoothness = 0.55f;
            }
            else if (lower.Contains("_main") || lower.Contains("body") || lower.Contains("paint"))
            {
                // Carrosserie peinte : bleu rally.
                color = new Color(0.13f, 0.32f, 0.62f);
                metallic = 0.25f;
                smoothness = 0.58f;
            }
            else if (lower.Contains("_cf-") || lower.Contains("carbon"))
            {
                color = new Color(0.06f, 0.06f, 0.07f);
                metallic = 0.2f;
                smoothness = 0.7f;
            }
            else if (lower.Contains("decal") || lower.Contains("lettering") ||
                     lower.Contains("sunstrip") || lower.Contains("branded"))
            {
                color = new Color(0.9f, 0.9f, 0.88f);
                smoothness = 0.4f;
            }
            else
            {
                // Défaut : couleur source éclaircie (les MTL sont gris).
                color = new Color(
                    Mathf.Clamp01(color.r * 0.55f + 0.18f),
                    Mathf.Clamp01(color.g * 0.55f + 0.20f),
                    Mathf.Clamp01(color.b * 0.55f + 0.24f));
                smoothness = 0.4f;
            }

            material.color = color;
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Metallic"))
                material.SetFloat("_Metallic", metallic);
            if (material.HasProperty("_Smoothness"))
                material.SetFloat("_Smoothness", smoothness);
            if (hasEmission)
                ConfigureEmission(material, emission);
            return material;
        }

        private static void ConfigureEmission(Material material, Color color)
        {
            if (material == null || !material.HasProperty("_EmissionColor"))
                return;
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }

        private Transform CreateChassisVisual()
        {
            GameObject chassis = GameObject.CreatePrimitive(PrimitiveType.Cube);
            chassis.name = "ChassisVisual";
            chassis.transform.SetParent(transform, false);

            Float3 size = Vehicle.Size;
            chassis.transform.localScale = new Vector3(
                Mathf.Max(0.5f, size.X),
                Mathf.Max(0.5f, size.Y),
                Mathf.Max(0.5f, size.Z));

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
            Wheel wheel = Vehicle.Wheels[index];
            float radius = wheel.Radius > 0f ? wheel.Radius : Vehicle.WheelRadius;

            GameObject wheelObject = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            wheelObject.name = $"Wheel_{index}";
            wheelObject.transform.SetParent(transform, false);
            // Cylindre Unity : rayon 0,5 et hauteur 2 avant échelle. L'axe Y
            // local est aligné sur l'essieu par UpdateVisuals.
            float width = Mathf.Max(0.12f, WheelWidth);
            wheelObject.transform.localScale = new Vector3(
                radius * 2f,
                width * 0.5f,
                radius * 2f);
            RemoveCollider(wheelObject);
            wheelObject.GetComponent<MeshRenderer>().sharedMaterial = _wheelMaterial;

            // Jante / moyeu : disque métallique affleurant sur les deux faces
            // du pneu, pour lire une vraie roue au lieu d'un bloc noir.
            GameObject rimObject = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            rimObject.name = "Rim";
            rimObject.transform.SetParent(wheelObject.transform, false);
            rimObject.transform.localPosition = Vector3.zero;
            rimObject.transform.localRotation = Quaternion.identity;
            rimObject.transform.localScale = new Vector3(0.66f, 1.04f, 0.66f);
            RemoveCollider(rimObject);
            rimObject.GetComponent<MeshRenderer>().sharedMaterial = _rimMaterial;

            // Disque de frein : tourne avec la roue, décalé vers l'intérieur
            // (le signe suit le côté : l'axe local Y de la roue pointe vers +X
            // monde, donc intérieur = -Y à droite, +Y à gauche).
            GameObject discObject = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            discObject.name = "BrakeDisc";
            discObject.transform.SetParent(wheelObject.transform, false);
            discObject.transform.localPosition = new Vector3(
                0f, wheel.IsLeft ? 0.45f : -0.45f, 0f);
            discObject.transform.localRotation = Quaternion.identity;
            discObject.transform.localScale = new Vector3(0.63f, 0.12f, 0.63f);
            RemoveCollider(discObject);
            discObject.GetComponent<MeshRenderer>().sharedMaterial = _discMaterial;
            return wheelObject.transform;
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
            if (Vehicle == null || !ShowHud)
                return;

            int grounded = 0;
            for (int i = 0; i < Vehicle.Wheels.Length; i++)
            {
                if (Vehicle.Wheels[i].IsGrounded)
                    grounded++;
            }

            float speedKmh = Mathf.Abs(Vehicle.Speed) * 3.6f;
            Powertrain powertrain = Vehicle.Powertrain;
            string mode = powertrain.Mode == TransmissionMode.Automatic
                ? "Auto"
                : powertrain.Mode == TransmissionMode.SemiAutomatic
                    ? "Semi"
                    : "Manu";
            string drivetrain;
            if (powertrain.IsShifting)
            {
                drivetrain = $"{mode} · {powertrain.GearName} · {powertrain.Rpm:0} tr/min · PASSAGE";
            }
            else
            {
                string clutch = powertrain.ClutchLocked
                    ? "100%"
                    : $"{powertrain.ClutchEngagement * 100f:0}%";
                drivetrain = $"{mode} · {powertrain.GearName} · {powertrain.Rpm:0} tr/min · Embrayage {clutch}";
                if (powertrain.RevLimiterActive)
                    drivetrain += " · LIMITEUR";
            }

            int broken = Vehicle.World.BrokenBeamCount;
            int deformed = 0;
            float maxRel = 0f;
            for (int i = 0; i < Vehicle.World.BeamCount; i++)
            {
                SoftBodyBeam beam = Vehicle.World.Beams[i];
                if (beam.InitialRestLength <= 1e-4f)
                    continue;
                float rel = Mathf.Abs(beam.RestLength - beam.InitialRestLength) /
                            beam.InitialRestLength;
                if (rel > 5e-4f)
                {
                    deformed++;
                    if (rel > maxRel)
                        maxRel = rel;
                }
            }

            string damageText = broken == 0 && deformed == 0
                ? "Dégâts : aucun"
                : $"Dégâts : {broken} cassé(s) · {deformed} déformé(s) ({maxRel * 100f:0.0}%)";

            string impactText = "Dernier choc : aucun";
            if (Vehicle.World.LastDamageSource != 0)
            {
                string source = Vehicle.World.LastDamageSource == 2
                    ? "sol"
                    : Vehicle.World.LastDamageSource == 3
                        ? "véhicule"
                        : "mur/obstacle";
                impactText = $"Dernier choc : {source} {Vehicle.World.LastDamageImpactSpeed * 3.6f:0} km/h" +
                             $" · x {Vehicle.World.LastDamageX:0.0}, z {Vehicle.World.LastDamageZ:0.0}";
            }

            // Surface sous la première roue au sol (physique par roue via
            // SurfaceZone.Sample) : indispensable pour lire les secteurs du
            // Surface Circuit et le split-µ.
            string surfaceText = "Surface : —";
            for (int i = 0; i < Vehicle.Wheels.Length; i++)
            {
                Wheel wheel = Vehicle.Wheels[i];
                if (!wheel.IsGrounded)
                    continue;
                SurfaceType surface = SurfaceZone.Resolve(ToVector3(wheel.WorldPosition));
                string name = surface == SurfaceType.Gravel
                    ? "Gravier"
                    : surface == SurfaceType.Dirt
                        ? "Terre (hors-piste)"
                        : surface == SurfaceType.Wet
                            ? "Humide"
                            : "Asphalte";
                surfaceText = $"Surface : {name} · µ {SurfaceZone.FrictionFor(surface):0.00} · roulement ×{SurfaceZone.RollingResistanceFor(surface):0.0}";
                break;
            }

            string partsText = "Pièces : —";
            if (Vehicle.PartStates.Length > 0)
            {
                int detachedCount = 0;
                int shatteredCount = 0;
                int hingedCount = 0;
                string lastBroken = null;
                for (int i = 0; i < Vehicle.PartStates.Length; i++)
                {
                    SoftBodyPart part = Vehicle.PartStates[i];
                    if (part.IsDetached)
                    {
                        detachedCount++;
                        lastBroken = ShortPartName(part.Id);
                    }
                    else if (part.IsShattered)
                    {
                        shatteredCount++;
                        lastBroken = ShortPartName(part.Id);
                    }
                    else if (part.IsHinged)
                    {
                        hingedCount++;
                    }
                }

                partsText = $"Pièces : {Vehicle.PartStates.Length} suivies · {detachedCount} détachée(s) · {shatteredCount} brisée(s)";
                if (hingedCount > 0)
                    partsText += $" · {hingedCount} ouvrante(s)";
                else if (lastBroken != null)
                    partsText += $" · {lastBroken}";
            }

            GUI.Box(new Rect(12f, 12f, 390f, 326f), "beam-mg — prototype");
            GUI.Label(new Rect(24f, 38f, 366f, 20f), $"Vitesse : {speedKmh:0} km/h");
            GUI.Label(new Rect(24f, 58f, 366f, 20f), drivetrain);
            string wheelText = $"Roues au sol : {grounded}/4";
            if (Vehicle.DetachedWheelCount > 0)
                wheelText += $" · {Vehicle.DetachedWheelCount} arrachée(s)";
            GUI.Label(new Rect(24f, 78f, 366f, 20f), wheelText);
            GUI.Label(new Rect(24f, 98f, 366f, 20f),
                $"Gaz {Vehicle.Throttle:0.0} · Frein {Vehicle.Brake:0.0} · Main {Vehicle.Handbrake:0.0} · Direction {Vehicle.Steering:0.0}");

            Color previousColor = GUI.color;
            GUI.color = _fps >= 55f
                ? new Color(0.75f, 1f, 0.75f)
                : _fps >= 40f
                    ? new Color(1f, 0.9f, 0.45f)
                    : new Color(1f, 0.55f, 0.45f);
            GUI.Label(new Rect(24f, 118f, 366f, 20f), _fpsText);
            GUI.color = previousColor;

            GUI.Label(new Rect(24f, 138f, 366f, 20f), _profilingText);
            GUI.Label(new Rect(24f, 158f, 366f, 20f),
                "WASD · Espace frein à main · R réparer · M mute");
            GUI.Label(new Rect(24f, 178f, 366f, 20f),
                "C : caméra libre (souris = pivoter, 2 doigts = zoom)");
            GUI.Label(new Rect(24f, 198f, 366f, 20f),
                "E/Q vitesses & marche arrière · Maj embrayage · T boîte");

            GUI.color = broken == 0 && deformed == 0
                ? new Color(0.8f, 1f, 0.8f)
                : new Color(1f, 0.55f, 0.4f);
            GUI.Label(new Rect(24f, 218f, 366f, 20f), damageText);
            GUI.Label(new Rect(24f, 238f, 366f, 20f), impactText);
            GUI.color = previousColor;
            GUI.Label(new Rect(24f, 258f, 366f, 20f), surfaceText);
            GUI.color = AudioMuted
                ? new Color(1f, 0.55f, 0.4f)
                : new Color(0.8f, 1f, 0.8f);
            GUI.Label(new Rect(24f, 278f, 366f, 20f),
                AudioMuted ? "Audio : MUET (M)" : "Audio : ON (M = mute)");
            GUI.color = previousColor;
            GUI.Label(new Rect(24f, 298f, 366f, 20f), partsText);
        }

        private static string ShortPartName(string id)
        {
            if (string.IsNullOrEmpty(id))
                return "?";
            string name = id.StartsWith("kajzercolt_", System.StringComparison.Ordinal)
                ? id.Substring("kajzercolt_".Length)
                : id;
            if (name.EndsWith("_a", System.StringComparison.Ordinal) && name.Length > 2)
                name = name.Substring(0, name.Length - 2);
            return name;
        }
    }
}
