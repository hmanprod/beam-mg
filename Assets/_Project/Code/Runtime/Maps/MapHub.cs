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
        public Vector3 PortalPosition = new Vector3(10f, 0f, -238f);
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
        private AsyncOperation _loadOperation;
        private float _loadStartedAt;
        private bool _missingSceneReported;
        private GUIStyle _portalLabelStyle;
        private GUIStyle _loadingTitleStyle;
        private GUIStyle _loadingInfoStyle;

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

        /// <summary>Chargement asynchrone en cours (overlay de chargement affiché).</summary>
        public bool IsTravelling => _travelling;

        /// <summary>
        /// Charge l'autre scène de map en asynchrone (F1 ou portail) : la
        /// scène courante reste affichée avec un overlay « Chargement… » et
        /// une barre de progression jusqu'à l'activation de la nouvelle scène.
        /// </summary>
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
            _loadStartedAt = Time.unscaledTime;
            _loadOperation = SceneManager.LoadSceneAsync(OtherScene, LoadSceneMode.Single);
            if (_loadOperation == null)
            {
                // Repli (build sans chargement asynchrone) : chargement direct.
                SceneManager.LoadScene(OtherScene);
            }
        }

        private void OnGUI()
        {
            if (_portalLabelStyle == null)
            {
                _loadingTitleStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 28,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                };
                _loadingTitleStyle.normal.textColor = Color.white;
                _loadingInfoStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 15,
                    alignment = TextAnchor.MiddleCenter,
                };
                _loadingInfoStyle.normal.textColor = new Color(0.85f, 0.92f, 1f);
                _portalLabelStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 13,
                    alignment = TextAnchor.MiddleCenter,
                };
                _portalLabelStyle.normal.textColor = Color.white;
            }

            if (_travelling)
            {
                DrawLoadingOverlay();
                return;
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

        private void DrawLoadingOverlay()
        {
            GUI.color = new Color(0.03f, 0.05f, 0.08f, 0.82f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;

            float progress = _loadOperation != null ? Mathf.Clamp01(_loadOperation.progress / 0.9f) : 0f;
            // Petite animation si l'opération est déjà à 90 % (activation en cours).
            float pulse = 0.5f + 0.5f * Mathf.Sin((Time.unscaledTime - _loadStartedAt) * 5f);
            float w = 420f;
            float barX = (Screen.width - w) * 0.5f;
            float barY = Screen.height * 0.5f + 30f;
            GUI.Label(new Rect(barX, barY - 82f, w, 40f), $"Chargement de {OtherLabel}…", _loadingTitleStyle);
            GUI.Box(new Rect(barX, barY, w, 18f), GUIContent.none);
            GUI.color = new Color(0.35f, 0.75f, 1f, 0.95f);
            GUI.DrawTexture(new Rect(barX + 2f, barY + 2f, (w - 4f) * Mathf.Max(0.05f, progress), 14f),
                Texture2D.whiteTexture);
            GUI.color = Color.white;
            string status = _loadOperation != null && _loadOperation.progress >= 0.9f
                ? "Activation de la scène" + new string('.', 1 + (int)(pulse * 2.99f))
                : $"{Mathf.RoundToInt(progress * 100f)} %";
            GUI.Label(new Rect(barX, barY + 26f, w, 24f), status, _loadingInfoStyle);
        }
    }
}
