using BeamMG.Runtime.Collision;
using BeamMG.Runtime.Vehicle;
using BeamMG.Simulation;
using BeamMG.Simulation.Vehicle;
using UnityEngine;

namespace BeamMG.Runtime.TestMap
{
    /// <summary>
    /// Construit le greybox du terrain d'essai et la première scène jouable :
    /// sol, ligne droite, boucle, crash lab, props, véhicule, caméra et lumière.
    /// </summary>
    public sealed class TestMapBootstrap : MonoBehaviour
    {
        private Material _asphalt;
        private Material _concrete;
        private Material _gravel;
        private Material _dirt;
        private Material _wet;
        private Material _rubber;
        private Material _white;
        private Material _ochre;

        private void Start()
        {
            Application.targetFrameRate = 60;

            CreateMaterials();
            CreateLighting();
            CreateGround();
            CreateRoads();
            CreateCrashLab();
            CreateSurfaceStrips();
            CreateProps();

            VehicleController vehicle = CreateVehicle("Vehicle", 0f, -250f, player: true);
            VehicleController parked = CreateVehicle("ParkedVehicle", 12f, -200f, player: false);

            var collisions = vehicle.gameObject.AddComponent<VehicleCollisionManager>();
            collisions.Controllers = new[] { vehicle, parked };

            CreateCamera(vehicle.ChassisVisual);
        }

        private void CreateMaterials()
        {
            _asphalt = CreateMaterial(new Color(0.16f, 0.16f, 0.17f));
            _concrete = CreateMaterial(new Color(0.55f, 0.54f, 0.5f));
            _gravel = CreateMaterial(new Color(0.42f, 0.36f, 0.28f));
            _dirt = CreateMaterial(new Color(0.55f, 0.32f, 0.18f));
            _wet = CreateMaterial(new Color(0.1f, 0.14f, 0.18f));
            _rubber = CreateMaterial(new Color(0.06f, 0.06f, 0.06f));
            _white = CreateMaterial(new Color(0.9f, 0.9f, 0.85f));
            _ochre = CreateMaterial(new Color(0.62f, 0.38f, 0.2f));
        }

        private void CreateLighting()
        {
            var sun = new GameObject("Sun");
            var light = sun.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, 0.96f, 0.88f);
            light.intensity = 1.15f;
            sun.transform.rotation = Quaternion.Euler(52f, -35f, 0f);
            RenderSettings.sun = light;
        }

        private void CreateGround()
        {
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.position = Vector3.zero;
            ground.transform.localScale = new Vector3(70f, 1f, 70f);
            ground.GetComponent<MeshRenderer>().sharedMaterial = _ochre;
            Destroy(ground.GetComponent<Collider>());
        }

        private void CreateRoads()
        {
            GameObject roads = new GameObject("Roads");

            RoadMeshBuilder.CreateRoad(
                "Straight",
                new[]
                {
                    new Vector3(0f, 0.02f, -300f),
                    new Vector3(0f, 0.02f, 300f),
                },
                10f,
                _asphalt,
                false,
                roads.transform);

            RoadMeshBuilder.CreateRoad(
                "Connector",
                new[]
                {
                    new Vector3(0f, 0.02f, 0f),
                    new Vector3(100f, 0.02f, 0f),
                },
                8f,
                _asphalt,
                false,
                roads.transform);

            RoadMeshBuilder.CreateRoad(
                "Loop",
                new[]
                {
                    new Vector3(100f, 0.02f, -60f),
                    new Vector3(300f, 0.02f, -60f),
                    new Vector3(300f, 0.02f, 60f),
                    new Vector3(100f, 0.02f, 60f),
                },
                8f,
                _asphalt,
                true,
                roads.transform);
        }

        private void CreateCrashLab()
        {
            GameObject lab = new GameObject("CrashLab");
            Vector3 center = new Vector3(-250f, 0f, 0f);

            CreateBox(lab.transform, "Wall_0", center + new Vector3(0f, 1.2f, -24f),
                new Vector3(30f, 2.4f, 0.8f), Quaternion.identity, _concrete, collide: true);
            CreateBox(lab.transform, "Wall_30", center + new Vector3(0f, 1.2f, 0f),
                new Vector3(30f, 2.4f, 0.8f), Quaternion.Euler(0f, 30f, 0f), _concrete, collide: true);
            CreateBox(lab.transform, "Wall_45", center + new Vector3(0f, 1.2f, 24f),
                new Vector3(30f, 2.4f, 0.8f), Quaternion.Euler(0f, 45f, 0f), _concrete, collide: true);

            CreateRamp(lab.transform, "Ramp_15", center + new Vector3(-18f, 0.9f, 42f), 15f);
            CreateRamp(lab.transform, "Ramp_25", center + new Vector3(0f, 1.4f, 48f), 25f);
            CreateRamp(lab.transform, "Ramp_35", center + new Vector3(18f, 1.9f, 54f), 35f);

            CreateCylinder(lab.transform, "Pole_A", center + new Vector3(-24f, 2.5f, -38f),
                new Vector3(0.45f, 2.5f, 0.45f), _concrete, collide: true);
            CreateCylinder(lab.transform, "Pole_B", center + new Vector3(24f, 2.5f, -38f),
                new Vector3(0.45f, 2.5f, 0.45f), _concrete, collide: true);

            CreateBox(lab.transform, "DropPlatform", center + new Vector3(0f, 1.5f, 70f),
                new Vector3(10f, 3f, 8f), Quaternion.identity, _concrete, collide: true);
        }

        private void CreateSurfaceStrips()
        {
            GameObject strips = new GameObject("SurfaceStrips");
            float z = 250f;
            var stripSize = new Vector3(18f, 0.04f, 180f);

            AddSurfaceZone(
                CreateBox(strips.transform, "Wet", new Vector3(-45f, 0.03f, z),
                    stripSize, Quaternion.identity, _wet),
                SurfaceType.Wet, stripSize);
            AddSurfaceZone(
                CreateBox(strips.transform, "Dirt", new Vector3(-15f, 0.03f, z),
                    stripSize, Quaternion.identity, _dirt),
                SurfaceType.Dirt, stripSize);
            AddSurfaceZone(
                CreateBox(strips.transform, "Gravel", new Vector3(15f, 0.03f, z),
                    stripSize, Quaternion.identity, _gravel),
                SurfaceType.Gravel, stripSize);
            AddSurfaceZone(
                CreateBox(strips.transform, "Asphalt", new Vector3(45f, 0.03f, z),
                    stripSize, Quaternion.identity, _asphalt),
                SurfaceType.Asphalt, stripSize);
        }

        private static void AddSurfaceZone(GameObject box, SurfaceType surface, Vector3 size)
        {
            var zone = box.AddComponent<SurfaceZone>();
            zone.Surface = surface;
            zone.Size = size;
        }

        private void CreateProps()
        {
            GameObject props = new GameObject("Props");

            for (int i = 0; i < 10; i++)
            {
                float z = -220f + i * 50f;

                CreateCylinder(props.transform, $"Tires_L_{i}", new Vector3(-7.5f, 0.4f, z),
                    new Vector3(1.1f, 0.4f, 1.1f), _rubber, collide: true);
                CreateBox(props.transform, $"Barrier_R_{i}", new Vector3(7.5f, 0.5f, z),
                    new Vector3(0.6f, 1f, 4f), Quaternion.identity, _white, collide: true);
            }

            for (int i = 0; i < 8; i++)
            {
                float angle = i * 45f;
                float x = 250f + Mathf.Cos(angle * Mathf.Deg2Rad) * 35f;
                float z = Mathf.Sin(angle * Mathf.Deg2Rad) * 35f;
                CreateCylinder(props.transform, $"YardCone_{i}", new Vector3(x, 0.35f, z),
                    new Vector3(0.5f, 0.35f, 0.5f), _white, collide: true);
            }
        }

        private VehicleController CreateVehicle(string name, float x, float z, bool player)
        {
            VehicleDefinition definition = VehicleDefinitionLoader.LoadFromStreamingAssets("BeamNG/mistral.json");

            // La Mistral locale est basse (centre ~0,59 m) : spawner à 2 m la
            // faisait atterrir en crabe. Le prototype garde sa hauteur d'origine.
            Vector3 spawn = definition != null
                ? new Vector3(x, 0.65f, z)
                : new Vector3(x, 2f, z);

            var vehicleGo = new GameObject(name);
            var controller = vehicleGo.AddComponent<VehicleController>();
            controller.InputEnabled = player;
            controller.ShowHud = player;
            controller.AudioEnabled = player;

            SoftBodyVehicle vehicle = definition != null
                ? SoftBodyVehicle.CreateFromDefinition(definition, new Float3(spawn.x, spawn.y, spawn.z))
                : SoftBodyVehicle.CreatePrototype(new Float3(spawn.x, spawn.y, spawn.z));

            controller.Initialize(vehicle, spawn);

            return controller;
        }

        private void CreateCamera(Transform target)
        {
            var cameraGo = new GameObject("Main Camera");
            cameraGo.tag = "MainCamera";

            var camera = cameraGo.AddComponent<Camera>();
            camera.fieldOfView = 62f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 2000f;

            cameraGo.AddComponent<AudioListener>();
            var follow = cameraGo.AddComponent<FollowCamera>();
            follow.Target = target;

            cameraGo.transform.position = target.position + new Vector3(0f, 4f, -8f);
        }

        private void CreateRamp(Transform parent, string name, Vector3 position, float angle)
        {
            CreateBox(
                parent,
                name,
                position,
                new Vector3(9f, 0.5f, 14f),
                Quaternion.Euler(-angle, 0f, 0f),
                _concrete,
                collide: true);
        }

        private static GameObject CreateBox(
            Transform parent,
            string name,
            Vector3 position,
            Vector3 scale,
            Quaternion rotation,
            Material material,
            bool collide = false)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.rotation = rotation;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            Destroy(go.GetComponent<Collider>());

            if (collide)
            {
                var softBodyBox = go.AddComponent<SoftBodyBox>();
                softBodyBox.Size = scale;
                softBodyBox.Friction = 0.6f;
            }

            return go;
        }

        private static GameObject CreateCylinder(
            Transform parent,
            string name,
            Vector3 position,
            Vector3 scale,
            Material material,
            bool collide = false)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            Destroy(go.GetComponent<Collider>());

            if (collide)
            {
                var softBodyCylinder = go.AddComponent<SoftBodyCylinder>();
                softBodyCylinder.Radius = Mathf.Abs(scale.x) * 0.5f;
                softBodyCylinder.Height = Mathf.Abs(scale.y) * 2f;
                softBodyCylinder.Friction = 0.6f;
            }

            return go;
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
    }
}
