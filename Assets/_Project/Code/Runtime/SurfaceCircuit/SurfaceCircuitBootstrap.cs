using BeamMG.Runtime.Vehicle;
using BeamMG.Simulation;
using BeamMG.Simulation.Vehicle;
using UnityEngine;

namespace BeamMG.Runtime.SurfaceCircuit
{
    /// <summary>
    /// Construit le greybox du « Surface Circuit » (tracé Palmela dérivé de TORCS ;
    /// voir tools/track-conversion/convert_torcs_palmela.py et
    /// docs/maps/surface-circuit.md) :
    /// - sol ocre GroundSize × GroundSize m ;
    /// - rubans visuels par surface (un mesh par secteur continu + deux demi-rubans
    ///   pour le split-µ), chaque ruban portant le matériau de sa surface physique ;
    /// - zones physiques orientées SurfaceZone, dans l'ordre du JSON (ordre de
    ///   parcours) ;
    /// - zone hors-piste Terre (GroundSize × GroundSize) déclarée EN DERNIER :
    ///   Resolve garde le premier match, donc toute zone de piste est prioritaire
    ///   et le hors-piste coûte vraiment cher (μ 0,62, roulement ×2,0) ;
    /// - ligne de départ visuelle, véhicule joueur, caméra de poursuite, soleil.
    /// Aucun collider PhysX : le support des roues vient du solveur (plan y = 0
    /// infini). Le véhicule démarre cap +Z (le tracé est converti pour que la
    /// première droite soit orientée +Z, spawn.YawDeg = 0).
    /// </summary>
    public sealed class SurfaceCircuitBootstrap : MonoBehaviour
    {
        /// <summary>Données du tracé (palmela-derived.json), assignées par SurfaceCircuitSceneBuilder.</summary>
        public TextAsset TrackData;

        private const float RouteHeight = 0.02f;
        private const float StartLineHeight = 0.05f;

        private Material _asphalt;
        private Material _gravel;
        private Material _dirt;
        private Material _wet;
        private Material _white;
        private Material _ochre;

        private void Start()
        {
            Application.targetFrameRate = 60;

            if (TrackData == null)
            {
                Debug.LogError("SurfaceCircuitBootstrap : TrackData manquant (générer la scène via beam-mg/Build Surface Circuit Scene).");
                return;
            }

            SurfaceCircuitData data;
            try
            {
                data = JsonUtility.FromJson<SurfaceCircuitData>(TrackData.text);
            }
            catch (System.Exception exception)
            {
                Debug.LogError($"SurfaceCircuitBootstrap : JSON illisible ({exception.Message}).");
                return;
            }

            if (data == null || data.Zones == null || data.Zones.Length == 0 || data.Ribbons == null)
            {
                Debug.LogError("SurfaceCircuitBootstrap : données de circuit vides ou invalides.");
                return;
            }

            CreateMaterials();
            CreateLighting();
            CreateGround(data.GroundSize);
            CreateRibbons(data);
            CreateStartLine(data);

            // Les zones (piste puis hors-piste) doivent toutes être enregistrées
            // dans SurfaceZone.Active avant la création du véhicule : le contrôleur
            // branche Vehicle.SurfaceQuery sur SurfaceZone.Sample dans Initialize.
            Transform zonesRoot = CreateZones(data);
            CreateOffTrackZone(zonesRoot, data.GroundSize);

            VehicleController vehicle = CreateVehicle("Vehicle", data.Spawn.X, data.Spawn.Z);
            CreateCamera(vehicle.ChassisVisual);
        }

        private void CreateMaterials()
        {
            // Même palette que TestMapBootstrap (latérite : sol ocre, bitume gris).
            _asphalt = CreateMaterial(new Color(0.16f, 0.16f, 0.17f));
            _gravel = CreateMaterial(new Color(0.42f, 0.36f, 0.28f));
            _dirt = CreateMaterial(new Color(0.55f, 0.32f, 0.18f));
            _wet = CreateMaterial(new Color(0.1f, 0.14f, 0.18f));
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

        private void CreateGround(float groundSize)
        {
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.position = Vector3.zero;
            // Plane Unity : 10 × 10 unités à l'échelle 1.
            float scale = groundSize / 10f;
            ground.transform.localScale = new Vector3(scale, 1f, scale);
            ground.GetComponent<MeshRenderer>().sharedMaterial = _ochre;
            Destroy(ground.GetComponent<Collider>());
        }

        private void CreateRibbons(SurfaceCircuitData data)
        {
            var root = new GameObject("Ribbons");
            for (int i = 0; i < data.Ribbons.Length; i++)
            {
                SurfaceCircuitRibbon ribbon = data.Ribbons[i];
                if (ribbon.Points == null || ribbon.Points.Length < 2)
                    continue;

                var points = new Vector3[ribbon.Points.Length];
                for (int p = 0; p < points.Length; p++)
                {
                    SurfaceCircuitPoint point = ribbon.Points[p];
                    points[p] = new Vector3(point.X, RouteHeight, point.Z);
                }

                string name = $"Ribbon_{i:00}_{SurfaceName(ribbon.Surface)}";
                SurfaceCircuitMeshBuilder.CreateRibbon(
                    name, points, ribbon.Width, MaterialFor(ribbon.Surface), root.transform);
            }
        }

        private void CreateStartLine(SurfaceCircuitData data)
        {
            var root = new GameObject("StartLine");
            CreateBox(
                root.transform,
                "StartLineMarker",
                new Vector3(data.StartLine.X, StartLineHeight, data.StartLine.Z),
                new Vector3(data.Width, 0.01f, 1f),
                Quaternion.Euler(0f, data.StartLine.YawDeg, 0f),
                _white);
        }

        private Transform CreateZones(SurfaceCircuitData data)
        {
            var root = new GameObject("SurfaceZones");
            for (int i = 0; i < data.Zones.Length; i++)
            {
                SurfaceCircuitZone zone = data.Zones[i];
                var go = new GameObject($"Zone_{i:000}_{SurfaceName(zone.Surface)}");
                go.transform.SetParent(root.transform, false);
                go.transform.localPosition = new Vector3(zone.CenterX, 0f, zone.CenterZ);
                go.transform.localRotation = Quaternion.Euler(0f, zone.YawDeg, 0f);

                // OnEnable enregistre la zone dans SurfaceZone.Active (ordre = ordre de création).
                var surface = go.AddComponent<SurfaceZone>();
                surface.Surface = (SurfaceType)zone.Surface;
                surface.Size = new Vector3(zone.Width, 1f, zone.Length);
            }

            return root.transform;
        }

        /// <summary>
        /// Hors-piste : DOIT rester la dernière SurfaceZone créée. SurfaceZone.Resolve
        /// parcourt Active dans l'ordre d'enregistrement et garde le premier match :
        /// toute zone de piste, créée avant, est donc prioritaire. Sans cette zone,
        /// le sol hors piste retomberait sur l'Asphalte par défaut (μ 1,0).
        /// </summary>
        private static void CreateOffTrackZone(Transform parent, float groundSize)
        {
            var go = new GameObject("Zone_OffTrack_Dirt");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;

            var surface = go.AddComponent<SurfaceZone>();
            surface.Surface = SurfaceType.Dirt;
            surface.Size = new Vector3(groundSize, 1f, groundSize);
        }

        private VehicleController CreateVehicle(string name, float x, float z)
        {
            VehicleDefinition definition = VehicleDefinitionLoader.LoadFromStreamingAssets("BeamNG/mistral.json");

            // La Mistral locale est basse (centre ~0,59 m) : spawn à 0,65 m pour ne
            // pas la faire atterrir en crabe (même valeur que TestMapBootstrap).
            // Le prototype garde sa hauteur d'origine. Le véhicule démarre cap +Z.
            Vector3 spawn = definition != null
                ? new Vector3(x, 0.65f, z)
                : new Vector3(x, 2f, z);

            var vehicleGo = new GameObject(name);
            var controller = vehicleGo.AddComponent<VehicleController>();
            controller.InputEnabled = true;
            controller.ShowHud = true;
            controller.AudioEnabled = true;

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

        private Material MaterialFor(int surface)
        {
            switch ((SurfaceType)surface)
            {
                case SurfaceType.Gravel: return _gravel;
                case SurfaceType.Dirt: return _dirt;
                case SurfaceType.Wet: return _wet;
                default: return _asphalt;
            }
        }

        private static string SurfaceName(int surface)
        {
            switch ((SurfaceType)surface)
            {
                case SurfaceType.Gravel: return "Gravel";
                case SurfaceType.Dirt: return "Dirt";
                case SurfaceType.Wet: return "Wet";
                default: return "Asphalt";
            }
        }

        private static GameObject CreateBox(
            Transform parent,
            string name,
            Vector3 position,
            Vector3 scale,
            Quaternion rotation,
            Material material)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.rotation = rotation;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            Destroy(go.GetComponent<Collider>());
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
