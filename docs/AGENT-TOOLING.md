# Agent tooling — boucle de test autonome

> Comment un agent peut piloter, tester et **voir** beam-mg sans dépendre
> uniquement de l'éditeur ouvert.

## 1. Architecture retenue

```
Unity CLI officiel          # éditeur, tests, builds, MCP stdio
        ↓
VehicleScenarioRunner       # scénarios à pas fixe
        ↓
VehicleTelemetry + PNG      # preuves chiffrées + visuelles
        ↓
Modèle multimodal           # inspection des captures
```

MCP n'est **pas** la base : c'est une couche optionnelle de pilotage de
l'éditeur. Le harness fonctionne avec ou sans MCP.

## 1.1 État actuel (2026-12-12)

- Unity CLI **1.3.0**, éditeur **6000.7.0f1**, Pipeline **1.1.0**.
- Serveur Pipeline actif sur le port **7800**.
- MCP officiel `unity mcp` connecté à OpenCode (stdio), **222 outils**.
- Skills Unity installés pour OpenCode via `unity skill install opencode`.
- Smoke test réel : Play Mode → `runtime_simulate_key W` → capture Game view
  **1280×720** à **67 km/h**, **4/4 roues au sol**, 0 erreur console.

Outils MCP utiles :

| Outil | Usage |
|---|---|
| `capture_game_view` | PNG de la Game view (screen ou camera) |
| `capture_scene_view` | PNG de la Scene view |
| `runtime_simulate_key` | clavier Input System dans le jeu |
| `runtime_simulate_pointer` | souris Input System |
| `console_get` | logs/erreurs |
| `test_run` / `test_status` | tests EditMode/PlayMode |
| `scene_get_hierarchy` | arbre de scène |

### Configuration OpenCode

Le MCP officiel est un serveur **local stdio** :

```jsonc
"mcp": {
  "servers": {
    "unity": {
      "type": "local",
      "command": [
        "/Users/heryr/.unity/bin/unity",
        "mcp",
        "--project-path",
        "/chemin/vers/unity/Beam-MG"
      ],
      "cwd": "/chemin/vers/unity/Beam-MG"
    }
  }
}
```

`unity mcp configure --list` ne liste pas OpenCode ; l'entrée ci-dessus est
ajoutée manuellement. Le serveur Unity CLI écoute en local uniquement.

## 2. Harness C#

| Fichier | Rôle |
|---|---|
| `Runtime/Input/IVehicleInputSource.cs` | interface throttle/steering/brake/handbrake |
| `Runtime/Input/ManualInputSource.cs` | commandes directes |
| `Runtime/Input/ScriptedInputSource.cs` | keyframes interpolées |
| `Runtime/Testing/VehicleScenario.cs` | scénario + rapport |
| `Runtime/Testing/VehicleScenarioRunner.cs` | exécution à pas fixe |
| `Runtime/Testing/VehicleTelemetry.cs` | vitesse, position, roues, axes |
| `Runtime/Testing/VehicleCaptureService.cs` | capture RenderTexture → PNG |
| `Runtime/Vehicle/VehicleMeshSkinner.cs` | skinning mesh combiné ↔ nodes (4 influences) |
| `Runtime/Vehicle/VehicleAudio.cs` | moteur, grincement, surfaces, vent, crash, beams |
| `Runtime/Vehicle/SurfaceZone.cs` | zones de surface : bruit de roulement + adhérence/roulement physique (`SurfaceSample`) |
| `Runtime/Vehicle/EngineAudioOutput.cs` | OnAudioFilterRead → EngineSynth (thread audio) |
| `Simulation/Audio/EngineSynth.cs` | synthèse moteur temps réel C# pur, testable |

Le skinning nécessite **Read/Write** sur l'OBJ local ; l'Editor script
`MistralModelImportSettings` l'active automatiquement.

### Utilisation

1. Ajouter `VehicleScenarioRunner` et `VehicleCaptureService` sur le GameObject
   du véhicule.
2. Renseigner `Controller`, `Capture`, `Scenario`.
3. Lancer `RunScenario()` (coroutine) ou l'appeler depuis un test PlayMode.

Le runner :

- désactive l'auto-simulation du contrôleur ;
- remet le véhicule au spawn ;
- applique les entrées à **1/60 s fixe** ;
- échantillonne la télémétrie ;
- capture côté + arrière à `SettleSeconds + CaptureAtSeconds` ;
- écrit `report.json` + `side.png` + `rear.png` ;
- laisse `LastReport` disponible pour les assertions.

### Champs de scénario

```json
{
  "Name": "acceleration",
  "SettleSeconds": 0.8,
  "DurationSeconds": 2.0,
  "Throttle": 1.0,
  "Steering": 0.0,
  "Brake": 0.0,
  "CaptureAtSeconds": 1.0,
  "StepsPerFrame": 1
}
```

`StepsPerFrame` > 1 accélère les tests ; garder 1 pour une capture par frame.

## 3. Règles d'évidence

Un agent ne peut pas dire « c'est bon » avec seulement une compilation.

Pour chaque fonctionnalité :

1. tests EditMode/PlayMode exécutés ;
2. scénario exécuté ;
3. `report.json` lu (vitesse, roues au sol, `Finite`) ;
4. captures **inspectées** (pas seulement un chemin de fichier) ;
5. Console Unity vérifiée ;
6. défauts restants listés.

## 4. Unity CLI

Déjà installé sur la machine (`unity` 1.3.0). Commandes utiles :

```bash
unity pipeline install
unity mcp configure --list
unity editors -i
unity open ./Beam-MG
```

`unity mcp` est un serveur MCP **stdio** officiel. Il remplace le MCP déprécié
du package `com.unity.ai.assistant`. Ne pas le confondre avec un serveur HTTP
`localhost:8080`.

OpenCode n'est pas dans la liste des clients configurés automatiquement par
`unity mcp configure`. Le configurer comme serveur **local** (`command: unity`,
`args: ["mcp", "--project-path", "..."]`) et vérifier avec `/mcps`.

## 5. MCP for Unity (CoplayDev)

Optionnel. Le MCP officiel Unity CLI couvre déjà la capture Game view, la
simulation clavier/souris, les tests et l'édition de scène. CoplayDev n'apporte
un plus que pour des outils d'édition spécifiques. MIT, installable via :

```text
https://github.com/CoplayDev/unity-mcp.git?path=/MCPForUnity#v10.0.0
```

ou `openupm add com.coplaydev.unity-mcp`.

Points d'attention :

- installation standard = configuration automatique du client, souvent stdio ;
- le README ne documente pas d'endpoint HTTP 8080 ;
- ne pas faire tourner deux serveurs MCP en parallèle sur le même éditeur ;
- garder le serveur sur `127.0.0.1` ;
- les suppressions d'assets et modifications destructrices restent soumises à
  validation humaine.

## 6. Limites actuelles

- Scénario constant (throttle/steer/brake) ; les keyframes existent mais ne sont
  pas encore branchés au runner.
- Pas d'événement de collision exposé dans la télémétrie.
- Captures côté/arrière fixes ; pas encore de caméra libre.
- Le modèle Mistral reste local et non versionné (ADR 0005).

## 7. Références

- Unity CLI : <https://docs.unity.com/en-us/unity-cli>
- Remplacement du MCP in-editor : <https://docs.unity.com/en-us/unity-cli/replace-mcp-server-unity-cli>
- MCP for Unity : <https://github.com/CoplayDev/unity-mcp>
- OpenCode MCP : <https://opencode.ai/docs/mcp-servers>
