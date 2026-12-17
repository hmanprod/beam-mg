using BeamMG.Runtime.Maps;
using BeamMG.Runtime.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace BeamMG.Gameplay
{
    /// <summary>
    /// Chef d'orchestre de la partie (assemblée BeamMG.Gameplay) : créé
    /// automatiquement dans les scènes de jeu, persiste entre les cartes.
    /// Il charge les réglages JSON, applique le volume/mute, gère la pause
    /// (Échap), les défis (F2 pour changer, F3 pour réinitialiser) et affiche
    /// le menu de pause + le HUD du défi.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class GameDirector : MonoBehaviour
    {
        public static GameDirector Instance { get; private set; }

        public bool IsPaused { get; private set; }
        public GameScenario Scenario => _tracker.Scenario;
        public DrivingChallengeTracker Tracker => _tracker;

        private readonly DrivingChallengeTracker _tracker = new DrivingChallengeTracker();
        private VehicleController _vehicle;
        private float _nextVehicleLookup;
        private bool _stylesReady;
        private GUIStyle _titleStyle;
        private GUIStyle _infoStyle;
        private GUIStyle _centerStyle;

        // Le bootstrap doit fonctionner quel que soit le point d'entrée (build,
        // Editor, tests PlayMode) : le premier chargement de scène peut arriver
        // avant que le RuntimeInitializeOnLoadMethod ne s'exécute, donc on
        // s'abonne aussi à sceneLoaded pour créer le directeur sur la première
        // scène de jeu rencontrée.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (Instance != null)
                return;
            if (FindAnyObjectByType<MapHub>() == null && FindAnyObjectByType<VehicleController>() == null)
                return;

            var go = new GameObject("GameDirector");
            DontDestroyOnLoad(go);
            go.AddComponent<GameDirector>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            GameSettings.Load();
            _tracker.SetScenario(GameScenario.FreeRoam, 0f);
        }

        private void OnDestroy()
        {
            if (Instance != this)
                return;
            Instance = null;
            if (IsPaused)
                Time.timeScale = 1f;
        }

        private void OnApplicationQuit()
        {
            GameSettings.Save();
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.escapeKey.wasPressedThisFrame)
                    TogglePause();
                else if (IsPaused && keyboard.equalsKey.wasPressedThisFrame)
                    AdjustVolume(0.1f);
                else if (IsPaused && keyboard.minusKey.wasPressedThisFrame)
                    AdjustVolume(-0.1f);
                else if (IsPaused && keyboard.pKey.wasPressedThisFrame)
                    TogglePause();

                if (!IsPaused)
                {
                    if (keyboard.f2Key.wasPressedThisFrame)
                        CycleScenario();
                    else if (keyboard.f3Key.wasPressedThisFrame)
                        ResetChallenge();
                }
            }

            if (IsPaused)
                return;

            VehicleController controller = ResolveVehicle();
            if (controller == null)
                return;

            if (controller.Vehicle == null)
                return;

            // Changement de carte : le véhicule est recréé, on repart de zéro
            // pour la mesure en cours (le défi et le record sont conservés).
            if (controller != _lastController)
            {
                _lastController = controller;
                _tracker.ResetRun();
                ApplyShowHud(controller);
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;

            bool completed = _tracker.Update(
                dt,
                Mathf.Abs(controller.Vehicle.Speed) * 3.6f,
                controller.Vehicle.Throttle,
                controller.Vehicle.Brake);
            if (completed)
                RecordCurrentResult();
        }

        private VehicleController _lastController;

        private VehicleController ResolveVehicle()
        {
            if (_vehicle != null)
                return _vehicle;
            if (Time.unscaledTime < _nextVehicleLookup)
                return null;
            _nextVehicleLookup = Time.unscaledTime + 0.25f;
            GameObject vehicleGo = GameObject.Find("Vehicle");
            if (vehicleGo != null)
                _vehicle = vehicleGo.GetComponent<VehicleController>();
            return _vehicle;
        }

        // ---------------------------------------------------------------- API

        public void TogglePause() => SetPaused(!IsPaused);

        public void SetPaused(bool paused)
        {
            IsPaused = paused;
            Time.timeScale = paused ? 0f : 1f;
            if (!paused)
                GameSettings.Save();
        }

        /// <summary>Change de défi (F2) : Libre → 0–100 → 100–0 → Libre.</summary>
        public void CycleScenario()
        {
            GameScenario next = _tracker.Scenario switch
            {
                GameScenario.FreeRoam => GameScenario.ZeroToHundred,
                GameScenario.ZeroToHundred => GameScenario.Braking100,
                _ => GameScenario.FreeRoam,
            };
            SelectScenario(next);
        }

        public void SelectScenario(GameScenario scenario)
        {
            float best = scenario switch
            {
                GameScenario.ZeroToHundred => GameSettings.Data.BestZeroToHundred,
                GameScenario.Braking100 => GameSettings.Data.BestBrakingDistance,
                _ => 0f,
            };
            _tracker.SetScenario(scenario, best);
        }

        public void ResetChallenge()
        {
            VehicleController controller = ResolveVehicle();
            if (controller != null)
                controller.ResetToSpawn();
            _tracker.ResetRun();
        }

        public void AdjustVolume(float delta)
        {
            GameSettings.Data.MasterVolume = Mathf.Clamp01(GameSettings.Data.MasterVolume + delta);
            GameSettings.ApplyAudio();
            SaveSettings();
        }

        public void SaveSettings()
        {
            GameSettings.Save();
        }

        private void RecordCurrentResult()
        {
            if (_tracker.Scenario == GameScenario.ZeroToHundred)
            {
                if (GameSettings.RecordZeroToHundred(_tracker.CurrentResult))
                    GameSettings.Save();
            }
            else if (_tracker.Scenario == GameScenario.Braking100)
            {
                if (GameSettings.RecordBrakingDistance(_tracker.CurrentResult))
                    GameSettings.Save();
            }

            SelectScenarioForHudOnly();
        }

        // Après un résultat, le tracker garde CurrentResult/HasResult mais le
        // record (Best) vient d'être mis à jour : on rafraîchit Best sans
        // effacer le résultat affiché.
        private void SelectScenarioForHudOnly()
        {
            if (_tracker.Scenario == GameScenario.ZeroToHundred)
                _tracker.Best = GameSettings.Data.BestZeroToHundred;
            else if (_tracker.Scenario == GameScenario.Braking100)
                _tracker.Best = GameSettings.Data.BestBrakingDistance;
        }

        private static void ApplyShowHud(VehicleController controller)
        {
            if (controller != null)
                controller.ShowHud = GameSettings.Data.ShowHud;
        }

        // ---------------------------------------------------------------- GUI

        private void EnsureStyles()
        {
            if (_stylesReady)
                return;
            _titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 26,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
            };
            _titleStyle.normal.textColor = Color.white;
            _infoStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true,
            };
            _infoStyle.normal.textColor = Color.white;
            _centerStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 18,
                alignment = TextAnchor.MiddleCenter,
            };
            _centerStyle.normal.textColor = Color.white;
            _stylesReady = true;
        }

        private void OnGUI()
        {
            EnsureStyles();
            if (IsPaused)
                DrawPauseMenu();
            else
                DrawChallengeHud();
        }

        private void DrawChallengeHud()
        {
            // Sous le bandeau de MapHub (haut droite).
            var box = new Rect(Screen.width - 330f, 70f, 318f, 46f);
            GUI.Box(box, GUIContent.none);
            GUI.Label(new Rect(box.x + 10f, box.y + 5f, box.width - 20f, 18f),
                $"Défi : {ScenarioLabel(_tracker.Scenario)} (F2) · F3 reset", _infoStyle);
            GUI.Label(new Rect(box.x + 10f, box.y + 23f, box.width - 20f, 18f),
                _tracker.Info, _infoStyle);
        }

        private void DrawPauseMenu()
        {
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;

            float width = 460f;
            float height = 444f;
            var panel = new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height);
            GUI.Box(panel, GUIContent.none);
            GUI.Label(new Rect(panel.x, panel.y + 14f, panel.width, 40f), "PAUSE", _titleStyle);

            float y = panel.y + 62f;
            if (GUI.Button(new Rect(panel.x + 40f, y, panel.width - 80f, 34f), "Reprendre (Échap)"))
                SetPaused(false);
            y += 44f;

            GUI.Label(new Rect(panel.x + 40f, y, 160f, 24f), $"Volume : {Mathf.RoundToInt(GameSettings.Data.MasterVolume * 100f)} %", _infoStyle);
            float volume = GUI.HorizontalSlider(new Rect(panel.x + 200f, y + 6f, panel.width - 240f, 18f),
                GameSettings.Data.MasterVolume, 0f, 1f);
            if (Mathf.Abs(volume - GameSettings.Data.MasterVolume) > 0.001f)
            {
                GameSettings.Data.MasterVolume = volume;
                GameSettings.ApplyAudio();
            }
            y += 36f;

            GUI.Label(new Rect(panel.x + 40f, y, 160f, 24f), $"Moteur : {Mathf.RoundToInt(GameSettings.Data.EngineVolume * 100f)} %", _infoStyle);
            float engineVolume = GUI.HorizontalSlider(new Rect(panel.x + 200f, y + 6f, panel.width - 240f, 18f),
                GameSettings.Data.EngineVolume, 0f, 1f);
            if (Mathf.Abs(engineVolume - GameSettings.Data.EngineVolume) > 0.001f)
            {
                GameSettings.Data.EngineVolume = engineVolume;
                GameSettings.ApplyAudio();
            }
            y += 36f;

            GUI.Label(new Rect(panel.x + 40f, y, 160f, 24f), $"Effets : {Mathf.RoundToInt(GameSettings.Data.SfxVolume * 100f)} %", _infoStyle);
            float sfxVolume = GUI.HorizontalSlider(new Rect(panel.x + 200f, y + 6f, panel.width - 240f, 18f),
                GameSettings.Data.SfxVolume, 0f, 1f);
            if (Mathf.Abs(sfxVolume - GameSettings.Data.SfxVolume) > 0.001f)
            {
                GameSettings.Data.SfxVolume = sfxVolume;
                GameSettings.ApplyAudio();
            }
            y += 36f;

            bool muted = GameSettings.Data.Muted;
            GameAudio.SetMuted(GameSettings.Data.Muted); // garde le HUD synchrone avec M
            GameSettings.Data.Muted = GameAudio.Muted;
            if (GUI.Button(new Rect(panel.x + 40f, y, panel.width - 80f, 32f),
                GameAudio.Muted ? "Audio : MUET (M / clic)" : "Audio : ON (M / clic)"))
            {
                GameAudio.ToggleMute();
                GameSettings.Data.Muted = GameAudio.Muted;
                GameSettings.Save();
            }
            y += 40f;

            if (GUI.Button(new Rect(panel.x + 40f, y, panel.width - 80f, 32f),
                $"Défi : {ScenarioLabel(_tracker.Scenario)} (F2)"))
                CycleScenario();
            y += 40f;

            if (GUI.Button(new Rect(panel.x + 40f, y, (panel.width - 96f) * 0.5f, 32f), "Réinitialiser (R)"))
            {
                ResetChallenge();
                SetPaused(false);
            }
            if (GUI.Button(new Rect(panel.x + 56f + (panel.width - 96f) * 0.5f, y, (panel.width - 96f) * 0.5f, 32f), "Quitter"))
            {
                GameSettings.Save();
                Application.Quit();
            }
            y += 40f;

            GUI.Label(new Rect(panel.x + 20f, y, panel.width - 40f, 40f),
                muted ? "Audio coupé — M pour remettre le son" : "Volume : touches + / - en pause", _centerStyle);
        }

        private static string ScenarioLabel(GameScenario scenario)
        {
            switch (scenario)
            {
                case GameScenario.ZeroToHundred: return "0–100 km/h";
                case GameScenario.Braking100: return "100–0 km/h";
                default: return "Libre";
            }
        }
    }
}
