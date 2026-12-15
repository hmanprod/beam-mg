using BeamMG.Runtime.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace BeamMG.Runtime.Maps
{
    /// <summary>
    /// Bascule entre les maps greybox sans quitter la partie : F1 ou le portail
    /// de l'autre map charge l'autre scène (TestMap ⇄ SurfaceCircuit « Pamela »).
    /// Un MapHub est placé dans chaque scène de map (TestMapSceneBuilder et
    /// SurfaceCircuitSceneBuilder) et configuré dans l'Inspector : pas de
    /// persistance, pas de singleton, aucun effet sur la physique.
    /// Le portail est créé au démarrage à PortalPosition puis armé après Cooldown
    /// secondes, pour ne pas se déclencher pendant le chargement de la scène.
    /// </summary>
    public sealed class MapHub : MonoBehaviour
    {
        public string CurrentLabel = "TestMap";
        public string OtherScene = "SurfaceCircuit";
        public string OtherLabel = "Pamela";
        public Vector3 PortalPosition = new Vector3(322f, 0f, 150f);
        public float PortalYawDeg = 90f;
        public float PortalWidth = 8f;
        public Color PortalColor = new Color(0.2f, 0.8f, 1f);
        public Key SwitchKey = Key.F1;
        public float Cooldown = 2f;

        private MapPortal _portal;
        private VehicleController _vehicle;
        private float _armedAt;
        private float _nextVehicleLookup;
        private bool _travelling;
        private bool _missingSceneReported;
        private GUIStyle _portalLabelStyle;

        private void Start()
        {
            _portal = MapPortal.Create(
                $"MapPortal_{OtherLabel}", OtherLabel, PortalPosition, PortalYawDeg, PortalWidth, PortalColor);
            _armedAt = Time.time + Mathf.Max(0f, Cooldown);
        }

        private void Update()
        {
            if (_travelling)
                return;

            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard[SwitchKey].wasPressedThisFrame)
            {
                Travel();
                return;
            }

            if (Time.time < _armedAt)
                return;

            if (_vehicle == null)
            {
                if (Time.time < _nextVehicleLookup)
                    return;
                _nextVehicleLookup = Time.time + 0.25f;
                // Contrat de nom déjà utilisé par les tests PlayMode : le véhicule joueur s'appelle "Vehicle".
                GameObject vehicleGo = GameObject.Find("Vehicle");
                if (vehicleGo == null)
                    return;
                _vehicle = vehicleGo.GetComponent<VehicleController>();
                if (_vehicle == null)
                    return;
            }

            // Le transform racine du véhicule ne bouge pas : la position réelle est
            // celle du châssis visuel (suit Vehicle.Center à chaque pas).
            if (_portal != null && _vehicle.ChassisVisual != null &&
                _portal.Contains(_vehicle.ChassisVisual.position))
                Travel();
        }

        /// <summary>Charge l'autre scène de map (F1 ou franchissement du portail).</summary>
        public void Travel()
        {
            if (_travelling)
                return;

            if (string.IsNullOrEmpty(OtherScene) || !Application.CanStreamedLevelBeLoaded(OtherScene))
            {
                if (!_missingSceneReported)
                {
                    _missingSceneReported = true;
                    Debug.LogWarning(
                        $"MapHub : scène '{OtherScene}' absente des build settings. " +
                        "Générer la scène via son menu (beam-mg/Build ...).");
                }
                return;
            }

            _travelling = true;
            SceneManager.LoadScene(OtherScene);
        }

        private void OnGUI()
        {
            if (_portalLabelStyle == null)
            {
                _portalLabelStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 13,
                    alignment = TextAnchor.MiddleCenter,
                };
                _portalLabelStyle.normal.textColor = Color.white;
            }

            // Bandeau en haut à droite : le HUD du véhicule occupe le haut à gauche.
            var box = new Rect(Screen.width - 330f, 12f, 318f, 52f);
            GUI.Box(box, GUIContent.none);
            GUI.Label(new Rect(box.x + 10f, box.y + 6f, box.width - 20f, 20f),
                $"Carte : {CurrentLabel}");
            GUI.Label(new Rect(box.x + 10f, box.y + 26f, box.width - 20f, 20f),
                $"[{SwitchKey}] Portail : {OtherLabel}");

            // Libellé du portail dans la vue quand il est dans le champ de la caméra.
            Camera cam = Camera.main;
            if (_portal != null && cam != null)
            {
                Vector3 world = _portal.transform.position + Vector3.up * (_portal.Height + 1.4f);
                Vector3 screen = cam.WorldToScreenPoint(world);
                if (screen.z > 0.5f &&
                    screen.x > -80f && screen.x < Screen.width + 80f &&
                    screen.y > -40f && screen.y < Screen.height + 40f)
                {
                    GUI.Label(
                        new Rect(screen.x - 150f, Screen.height - screen.y - 12f, 300f, 24f),
                        $"▼ {OtherLabel} (portail)", _portalLabelStyle);
                }
            }
        }
    }
}
