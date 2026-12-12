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

## 2. Harness C#

| Fichier | Rôle |
|---|---|
| `Runtime/Input/IVehicleInputSource.cs` | interface throttle/steering/brake |
| `Runtime/Input/ManualInputSource.cs` | commandes directes |
| `Runtime/Input/ScriptedInputSource.cs` | keyframes interpolées |
| `Runtime/Testing/VehicleScenario.cs` | scénario + rapport |
| `Runtime/Testing/VehicleScenarioRunner.cs` | exécution à pas fixe |
| `Runtime/Testing/VehicleTelemetry.cs` | vitesse, position, roues, axes |
| `Runtime/Testing/VehicleCaptureService.cs` | capture RenderTexture → PNG |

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

Optionnel. MIT, installable via :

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
