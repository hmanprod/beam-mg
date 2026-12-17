# Audit beam-mg — 2026-12-16

> Audit technique et produit de l'état `9e0945d` (branche `main`, Unity 6.7
> 6000.7.0f1, URP 17.7). Objectif : identifier les prochains pas.
> Références de code entre parenthèses pour vérifier chaque constat.

## Verdict en une page

**Le cœur est solide, la couche produit n'existe pas encore.**

- Le solveur soft-body, la chaîne cinématique, les surfaces, l'audio
  procédural et les dégâts localisés sont réels, testés (99 tests EditMode +
  6 PlayMode, tous verts au dernier run) et `Simulation/` reste pur C# sans
  `UnityEngine` (vérifié : aucun `using UnityEngine` dans `Simulation/`).
- Les deux maps greybox, les portails et le skinning par pièce (2A) donnent
  une bonne base de démonstration.
- En revanche : pas de licence, pas de CI, pas de build joueur récent, pas de
  menu/settings/sauvegarde, pas de scénarios, pas de couche Gameplay (l'asmdef
  `BeamMG.Gameplay` est vide), et le lab BeamNG local reste nécessaire pour la
  Mistral (742 Mo non versionnés, fallback prototype sinon).
- Dette immédiate : le mute global ne survit pas correctement au changement de
  carte (état statique vs propriété d'instance), la doc est en retard sur 2A, et
  le découpage 2A en 45 meshes a un coût rendu/skinning qui n'a pas encore été
  mesuré contre l'ancien mesh fusionné.

## 1. Ce qui marche (preuves)

| Domaine | État | Preuve |
|---|---|---|
| Solveur XPBD | 6 sous-pas / 4 itérations, dégâts localisés, détachement progressif | `SoftBodyWorld.cs` (1 803 lignes), `SoftBodyTests.cs` (31 tests) |
| Véhicule Mistral | 148 nodes / 783 beams, 4 roues, 0–100 ≈ 10 s, 4/4 au sol jusqu'à 123 km/h | `docs/AGENTS.md` §12, `SoftBodyVehicle.cs` |
| Boîte / moteur | Auto, Semi, Manuelle (T), E/Q, embrayage Maj, calage, rupteur, différentiel LSD | `Powertrain.cs` (659 l.), `PowertrainTests.cs` (15) |
| Pneus / suspension | Pacejka compact, glissement combiné, carrossage, ABS/TC, anti-roulis, Ackermann | `PacejkaTire.cs`, `SuspensionTests.cs` |
| Surfaces | Asphalte / humide / gravier / terre, µ + roulement + labourage | `SurfaceZone.cs`, `SurfaceTests.cs`, `SurfaceCircuit` |
| Dégâts | Uniquement sur contact (≥ 4,5 m/s mur / ≥ 7 m/s sol), 0 dégât en spin/slalom/frein à main | `VehicleCollisionTests.cs`, `SoftBodyWorld.NotifyNodeImpact` |
| Pièces 2A | 45 sous-objets skinnés séparément + inventaire `Parts[]` (90) | `VehicleMeshSkinner.cs`, `mistral.json`, `VehiclePartCatalog.cs` |
| Audio | Synthèse moteur temps réel + vent, roulement, grincement, crash, beams | `EngineSynth.cs`, `EngineAudioOutput.cs`, `VehicleAudio.cs` |
| Maps | TestMap + SurfaceCircuit, portails + F1, `MapHub` | `MapHub.cs`, `MapHubPlayModeTests.cs` |
| Outillage | Harness scénarios + télémétrie + captures, Unity CLI/MCP | `Runtime/Testing/*`, `docs/AGENT-TOOLING.md` |

Contraintes respectées : assets BeamNG non commités (`.gitignore`), dépôt léger
(6,1 Mo), `Simulation/` sans dépendance moteur, 3 benchmarks `[Explicit]`
séparés des tests rapides.

## 2. Constats détaillés

### 2.1 Bugs et incohérences concrets (à corriger tout de suite)

1. **Le mute se désynchronise au changement de carte.**
   `VehicleController.AudioMuted` est une propriété d'instance (défaut `false`),
   mais `ToggleMute()` écrit `AudioListener.volume` qui est **statique**
   (`VehicleController.cs:355-359`). En `MapHub.Travel()` →
   `SceneManager.LoadScene()` (`MapHub.cs:99`), le nouveau contrôleur affiche
   `Audio : ON (M = mute)` alors que `AudioListener.volume` vaut toujours 0 :
   aucune erreur, mais plus de son et un HUD qui ment. Il faut lire l'état
   depuis une source partagée (volume maître sauvegardé, ou `AudioMixer`).
   Test à ajouter : mute → changement de scène → état HUD et volume cohérents.
2. **`AudioListener.volume = 1f` en dur** dans `ToggleMute` : incompatible avec
   un futur réglage de volume maître (le mute doit restaurer le volume
   précédent, pas 1).
3. **Dérive documentaire.** `README.md` annonce encore « 90 tests EditMode + 2
   PlayMode » (l. 64) et « 45 sous-objets fusionnés en un seul » (l. 68) ;
   `AGENTS.md` répète 90/2 (l. 341) et « fusionne les 45 sous-objets » (l. 365).
   Réalité : 99 + 6 et 45 bindings séparés. `AGENTS.md` §12 est un paragraphe de
   ~90 lignes difficile à tenir à jour. Coquille README l. 28 : « Boîte : Boîte : ».
4. **Aucune `LICENSE` à la racine** d'un dépôt GitHub public. Sans licence, le
   code est « tous droits réservés » : contributions extérieures, distribution
   ou financement participatif fragilisés. Décision à prendre (propriétaire,
   MIT, Apache-2.0, ou source-available) et à écrire.
5. **`ProjectSettings/ProjectSettings.asset` se modifie tout seul**
   (`SENTIS_ANALYTICS_ENABLED`) : à chaque session il faut penser à
   `git checkout --` avant de committer. À stabiliser (ignorer le toggle ou le
   committer une fois pour toutes) pour éviter les commits sales.
6. **Le pack `com.unity.ai.assistant` (pre-release), `com.unity.ai.inference`,
   `com.unity.collab-proxy`, uGUI, Terrain, ParticleSystem, Timeline, Video,
   etc. sont dans `Packages/manifest.json` sans être utilisés** (vérifié par
   grep : 0 référence dans `Assets/_Project/Code`). Coût d'import, de
   compilation et de taille de build pour rien. `Assets/InputSystem_Actions.inputactions`
   est également inutilisé (le code lit `Keyboard.current` / `Gamepad.current`
   directement).

### 2.2 Physique et simulation

7. **Burst n'est pas dans le runtime.** `SoftBodyBurstRunner` / `SoftBodyStepJob`
   ne sont appelés que par le benchmark `[Explicit]` (`SoftBodyTests.cs:393`).
   Le jeu tourne sur le solveur managé : ~4,4 ms physique + ~3,4 ms visuel pour
   **une** Mistral (chiffres documentés, éditeur, ~60 FPS). C'est dans le budget
   desktop 16,6 ms, mais avec 2 Mistral + débris (2B) + un troisième véhicule,
   la marge disparaît. Décision à prendre : brancher réellement les jobs Burst
   (au moins intégration nodes + collisions sol/murs) ou acter le budget managé
   et le mesurer par test de perf automatisé.
8. **Contacts véhicule-véhicule insuffisants à haute vitesse** (déjà signalé
   dans `AGENTS.md`) : `SoftBodyWorldCollision.Resolve` est un O(N×M) de paires
   node/node (148×148 = 21 904 tests par paire et par pas, `SoftBodyWorldCollision.cs:48-54`)
   sans swept collision : au-delà de ~50–70 km/h les carrosseries peuvent se
   traverser ou s'accrocher. Idem pour les collisions nodes/murs au-delà de
   certaines vitesses.
9. **Pas de couple de réaction moteur sur le châssis**, pas de démarreur / ratés
   / afterfire (listés comme prochains pas dans `AGENTS.md`), pas de traînée
   aérodynamique ni d'appui (`grep` vide sur `Aero`/`Drag`/`Downforce`).
10. **Le modèle pneu n'a pas de relaxation transitoire** (longueur de relaxation
    en glissement) ni de dépendance à la vitesse — pourtant listées dans la
    fiche Skidpad comme critère de réalisme. La validation chiffrée (ISO 4138,
    7401, 3888-1, décélération) n'existe pas encore en tests.
11. **`Parts[]` (90 pièces) est inutilisé au runtime.** Seul le skinner expose
    les 45 sous-objets ; le graphe de beams ne connaît pas encore la propriété
    sémantique des pièces. `SoftBodyWorld.TryDetachParts` raisonne en
    composantes de beams, pas en `BreakGroups`. C'est exactement le chantier 2B.

### 2.3 Rendu, pièces, 2A→2C

12. **Risque de régression perf du 2A.** Avant : 1 mesh fusionné, 17 submeshes,
    1 `SetVertices`/frame. Maintenant : 45 bindings → 45 `SetVertices` par
    frame, 45 draw calls potentiels (~45 renderers, chacun son matériau), et
    `RecalculateNormals()` sur les 45 meshes tous les 15 frames
    (`VehicleMeshSkinner.cs:473-474`), ce qui crée des pics. À mesurer (HUD
    « Visuel ») et à corriger : combiner visuellement tant que la caisse est
    intacte, ou partager/batcher les matériaux, ou passer les normales en
    shader.
13. **`ToUrpMaterial` ne recopie que la couleur** (`VehicleController.cs:574-589`) :
    toutes les textures, normal maps et masques du modèle Mistral sont perdus,
    et un nouveau `Material` est créé par renderer (pas de batching SRP
    propre). Quick win à fort impact visuel, à faire avant l'art pass complet.
14. **2B/2C non faits** : aucune pièce ne se détache physiquement avec sa propre
    tôle comme objet débris autonome (le bloc détaché reste des nodes simulés
    et le skinner masque les triangles inter-composantes) ; pas de charnières
    (portes, capot, malle), pas de vitres qui se brisent, pas d'optiques qui
    cassent, pas de roues/jantes/disques/étriers détachables. Les disques de
    frein sont des cylindres pleins cachés dans la jante.
15. **Rendu minimal** : roues = cylindres primitifs, pas de traces de pneus,
    pas de particules (fumée, gravier, étincelles), pas de caméra avec
    collision, pas de vue intérieure, pas de rétroviseurs fonctionnels. Normal
    pour un prototype, à cadrer pour l'art pass.

### 2.4 Architecture et dette

16. **Trois classes portent trop de responsabilités** :
    - `VehicleController` (811 l.) : input clavier/manette, HUD IMGUI, pas fixe
      + interpolation, visuels, chargement du modèle, mute, reset ;
    - `SoftBodyWorld` (1 803 l.) : intégration, collisions, dégâts, partition,
      détachement ;
    - `SoftBodyVehicle` (1 010 l.) : assemblage depuis la définition, pneus,
      suspension, moteur, différentiel.
    Pas d'urgence à découper « big-bang » : extraire au fil de l'eau
    (`VehicleInput`, `VehicleHud`, `VehicleVisualRig`, `SoftBodyDamage`…), en
    gardant les tests comme filet.
17. **Couche produit absente** : pas de menu principal, pause, écran de
    chargement, réglages (volume, touches, qualité), sauvegarde, sélection de
    véhicule, crédits, ni scénario jouable (livraison, poursuite, cascade).
    L'asmdef `BeamMG.Gameplay` existe mais ne contient aucun fichier. Le HUD
    actuel est en IMGUI (`OnGUI`), appelé plusieurs fois par frame (Layout +
    Repaint), avec allocations de chaînes et parcours des 783 beams à chaque
    appel (`VehicleController.cs:683-740`) ; `MapHub.OnGUI` fait un
    `Camera.main` par événement (`MapHub.cs:123`). À migrer vers UI Toolkit
    avant la slice.
18. **Chargement de scène et ressources synchrones** : `MapHub.Travel` fait
    `SceneManager.LoadScene` bloquant, sans persistance de l'état du véhicule ni
    écran de chargement ; le modèle Mistral est chargé via `Resources.Load`
    (`VehicleController.cs:520`) — acceptable pour le prototype, à remplacer
    par Addressables quand les packs de véhicules/maps arriveront (P3/P4).
19. **SurfaceZone.Resolve** scanne linéairement toutes les zones actives à
    chaque requête (`SurfaceZone.cs:62-73`). Sans souci pour 4 zones, à indexer
    spatialement quand une vraie carte en aura des centaines.
20. **Aucun `.editorconfig` ni analyseur** : le style tient aux conventions
    d'`AGENTS.md`. Peu coûteux à ajouter, utile à plusieurs contributeurs.

### 2.5 Tests, CI, build

21. **Pas de CI** (aucun `.github/`). Les 99 + 6 tests ne tournent que
    manuellement via MCP/Unity CLI. Un workflow GameCI EditMode (rapide) + un
    job PlayMode sur `push`/PR sécuriserait chaque commit. Les benchmarks sont
    `[Explicit]` (bien pour la durée), mais **aucun garde-fou de perf** n'est
    automatisé : une régression 2A de 2 ms passerait inaperçue.
22. **Pas de build joueur récent** : `Builds/` est vide (gitignoré). Aucun
    script de build CLI ni smoke test du binaire. Or le jeu doit fonctionner
    **sans le lab local** (fallback prototype) : c'est à vérifier dans un build,
    pas seulement dans l'éditeur avec le lab présent.
23. **Couverture de tests** : très bonne côté simulation (solveur, pneus,
    suspension, boîte, différentiel, surfaces, collisions). Angles morts :
    topologie/détachement du skinner par pièce, état du mute à travers un
    changement de scène, `MapHub` en cas d'échec de chargement, déterminisme
    (rejouer un scénario donne-t-il exactement le même résultat ?), tests de
    perf dédiés.
24. **Le lab local pèse 742 Mo** (`Reference/`) et les scripts de conversion
    (`dae2obj_config.py`, `build_mistral_definition.py`) sont gitignorés : un
    nouveau clone ne peut pas régénérer l'OBJ ni `mistral.json` sans les
    sources. C'est conforme à l'ADR 0005, mais il faut documenter précisément
    comment un contributeur/machine CI sans lab fait tourner et teste le jeu.

### 2.6 Légal et crédits

25. **Licence du tracé Palmela incertaine** (déjà signalé dans
    `docs/CREDITS.md`) : aucune licence explicite dans le dépôt source TORCS,
    « à clarifier avant toute diffusion publique ». À trancher ou à remplacer
    par un tracé maison.
26. **Crédit DEM à compléter** (`docs/CREDITS.md`, ligne « à compléter »).
    Si la physique Skidpad est portée, ajouter l'attribution MIT/Apache-2.0
    correspondante (déjà notée dans `docs/REFERENCES.md`).
27. **ADR 0002 (web) et le manifeste** : le web est une cible tertiaire ; le
    pipeline Burst/Jobs mentionné dans l'ADR n'est pas encore branché au
    runtime (constat 7), donc l'argument de compatibilité web n'est pas encore
    démontré.

## 3. Prochains pas proposés

L'ordre convenu reste : **finir les pièces (2B, 2C) → conduite réaliste → art
pass**, avec une passe d'hygiène immédiate et la couche produit en parallèle de
l'art pass.

### P0 — Hygiène immédiate (≈ 1 jour, avant toute nouvelle feature)

| # | Action | Pourquoi | Fini quand |
|---|---|---|---|
| 1 | Choisir et ajouter `LICENSE` | dépôt public sans licence | fichier à la racine + mention README |
| 2 | Corriger le mute (état partagé + volume maître) | bug silencieux après portail/F1 | test PlayMode mute → `Travel()` → cohérent |
| 3 | Remettre README/AGENTS à jour (99+6, 2A, 2B à venir) ; découper AGENTS §12 en « État actuel / Connu / Prochain » | dérive doc | plus aucune mention « 90 tests » ni « mesh fusionné » |
| 4 | Nettoyer `Packages/manifest.json` + supprimer `InputSystem_Actions` inutilisé ; ajouter `.editorconfig` | import/build plus légers | projet compile, tests verts |
| 5 | CI GitHub Actions : EditMode sur push + PlayMode ; script de build CLI + smoke test sans lab | rien ne tourne sans humain | badge vert sur `main` |

### P1 — Pièces 2B puis 2C (ordre convenu, ≈ 1–2 semaines)

**2B — Pièces physiques et débris**
- Exporter du lab la propriété des nodes/beams par pièce
  (`build_mistral_definition.py` → `Parts[]` : nodes, beams, breakGroups) et
  l'utiliser dans `SoftBodyVehicle`/`SoftBodyWorld` (les `BreakGroups` JBeam
  deviennent de vraies attaches).
- À la rupture : la pièce (pare-chocs, porte, capot, échappement…) se détache
  avec sa tôle, devient un débris autonome (mesh + corps rigide/soft-body
  simple), avec pooling et budget max de débris ; le skinner libère le binding.
- Critères d'acceptation : crash 100 km/h → pièce(s) attendue(s) détachée(s)
  visible(s) et comptée(s) ; aucune pièce ne se détache en spin/slalom/frein à
  main jusqu'à 200 km/h (0 dégât) ; ≤ X débris actifs ; frame ≤ 16,6 ms.
- Tests : catégories/parties, mapping breakGroups → nœuds, détachement
  déclenché uniquement par impact, budget débris, PlayMode crash scénarisé.

**2C — Ouvrants, vitres, optiques, roues**
- Charnières (portes, capot, malle) : contrainte de rotation avec limites,
  ouverture par interaction, rabattement en crash, détachement si charnière
  cassée.
- Vitres : fragmentation (remplacement de mesh par éclats + son), optiques :
  casse du verre + extinction de l'émission ; rétroviseurs, échappement.
- Roues : jante + pneu + disque + étrier séparés, détachables (roue arrachée,
  disque qui frotte/étincelle) ; étrier fixe sur le porte-moyeu.
- Profiter de 2C pour corriger les points 12–13 (coût 45 meshes, matériaux sans
  textures, disques cachés).

### P2 — Conduite réaliste (blueprint Skidpad, ≈ 1–2 semaines)

1. **Contacts continus** : véhicule-véhicule (swept / capsules / broad-phase)
   et haute vitesse contre murs/obstacles ; plus d'interpénétration à 90 km/h.
2. **Modèle pneu** : relaxation transitoire (longueur de relaxation en
   glissement), dépendance vitesse/charge, échauffement éventuel.
3. **Aéro** : traînée (Cx·S) et appui (Cz avant/arrière) ; couple de réaction
   moteur sur le châssis ; démarreur/afterfire.
4. **Validation chiffrée** (tests/fonctionnalités, pas seulement benchmarks) :
   skidpad ISO 4138 (rayon vs vitesse), step steer 7401, double changement de
   voie 3888-1, décélération 100–0 sur chaque surface, coast-down, invariance au
   pas de temps, absence de jitter au repos.
5. Recaler les chiffres existants (0–100, freinage, dégâts) après chaque
   changement de modèle et les figer en tests.

### P3 — Vertical slice / produit (en parallèle de l'art pass, ≈ 2–3 semaines)

1. **Gameplay** (enfin remplir l'asmdef) : état de jeu, scénarios (livraison,
   poursuite, cascade) réutilisant `VehicleScenarioRunner`/télémétrie.
2. **UI** : UI Toolkit (menu principal, pause, réglages, crédits, HUD propre),
   `AudioMixer` (groupes moteur/crash/surfaces/UI, le mute devient un snapshot
   du groupe Master), remapping clavier/manette, sauvegarde JSON des réglages.
3. **Flux de maps** : chargement asynchrone + écran de chargement, conservation
   du véhicule/état entre TestMap et SurfaceCircuit, puis pipeline OSM/DEM
   Analakely–Anosy (P3 de l'étude) et Addressables.
4. **Art pass** : matériaux URP avec textures/normal maps, roues/jantes
   crédibles, traces de pneus, particules, caméra collision, éclairage.

### P4 — Performance et plateformes (après 2B, à mesure)

- Trancher Burst runtime vs managé ; profil cible : 2 Mistral + débris ≤ 16,6
  ms ; optimiser le skinner (point 12) ; sortir le HUD d'`OnGUI`.
- Mobile : entrées tactiles, paliers de qualité, budget mémoire ; web démo
  seulement après que Burst/Jobs tourne réellement.

## 4. Décisions à prendre par le porteur du projet

1. **Licence** du dépôt (propriétaire ? MIT/Apache ? source-available ?).
2. **Burst runtime** maintenant (coût d'ingénierie) ou après 2B/2C (risque de
   devoir refaire le profiling) ?
3. **Périmètre 2B** : détachement de toutes les pièces listées ou d'abord un
   noyau (pare-chocs, capot, malle, portes, échappement) ?
4. **Priorité vertical slice vs 2B/2C** : confirme-t-on l'ordre convenu
   (2B → 2C → conduite → art) ou veut-on une démo jouable (menu + 1 scénario)
   avant la fin des pièces ?
5. **Build de référence** : macOS d'abord (poste actuel) ou Windows cible
   principale ?
6. **Palmela** : conserver le tracé dérivé (et clarifier la licence) ou le
   remplacer par un tracé maison ?

## 5. Statut d'exécution (mise à jour 2026-12-16)

### P0 — fait
- `LICENSE` propriétaire à la racine (à remplacer par une licence open source sur
  décision du porteur) + section Licence du README.
- Mute : `GameAudio` statique (volume maître + mute, `AudioListener.volume =
  AppliedVolume`), `VehicleController.AudioMuted => GameAudio.Muted` ; le HUD et
  le volume restent cohérents après `Travel()`. Tests : toggle + restauration du
  volume maître + persistance à travers TestMap → SurfaceCircuit.
- `Packages/manifest.json` allégé (retirés : ai.assistant, ai.inference,
  collab-proxy, ugui), `InputSystem_Actions.inputactions` supprimé, `.editorconfig`.
- CI GitHub Actions `.github/workflows/ci.yml` (EditMode, PlayMode, build macOS),
  script de build `BeamMG.Editor.BuildScript` (menu + CLI).
- `README.md` / `AGENTS.md` remis à jour (2A/2B, compteurs de tests, licence).

### P1 2B — noyau fait
- Convertisseur : `DETACHABLE_PARTS` (21 pièces) fusionnées dans
  `mistral.json` → 343 nodes / 2 023 beams ; chaque pièce exporte `Nodes`,
  `Beams`, `AttachBeams` (attaches vers le reste du véhicule) + compteurs.
- `SoftBodyPart` + `SoftBodyWorld.SetParts/UpdateParts` : détachement en chaîne
  à 50 % d'attaches rompues (`PartBroken`), vitres/optiques brisées au premier
  beam rompu. `SoftBodyVehicle.PartStates`, `GetDetachedPartNames()`,
  `GetShatteredPartNames()`. Le détachement générique est remplacé quand des
  pièces sémantiques existent.
- Skinner : masque les sous-objets brisés (`RefreshPartVisibility`) ; les pièces
  détachées restent rendues par leurs nodes.

### P2 — noyau fait
- Aéro : traînée 0,5·ρ·Cd·S·v² et appui avant/arrière répartis sur les nodes
  d'ancrage (`SoftBodyVehicle.ApplyAero`, champs `DragCoefficient`/`FrontalArea`/
  `DownforceFront`/`DownforceRear` dans la définition ; Mistral : Cd 0,32,
  S 2,1 m², Clz 0,05/0,10).
- Couple de réaction moteur sur le châssis (`ApplyEngineReaction`, échelle 0,35).
- Relaxation transitoire du pneu (`Wheel.RelaxedSlipAngle`, longueur 0,35 m,
  contournée sous ~1,4 m/s pour ne pas pomper d'énergie au repos) + extinction
  de la force latérale sous 0,8 m/s.
- Sous-pas proportionnels au pas de temps (`SubstepsReferenceDeltaTime = 1/60`)
  : 1/120 → 4 sous-pas au lieu de 8 (invariance au pas).
- Contacts véhicule-véhicule continus : `VehicleContactSolver` (un par paire
  dans `VehicleCollisionManager`, `SoftBody` pur C#) mémorise les positions
  précédentes des nodes par véhicule, construit les AABB balayées
  précédent→courant, trie par `MinX` et fait un **sweep-and-prune** avec liste
  active ; la phase étroite résout le contact discret sphère/sphère existant
  ou, si les sphères se sont croisées entre deux frames, le **temps d'impact**
  du segment relatif (CCD) puis replace les positions à la frontière de
  contact le long de la normale au TOI, avec impulsion normale/tangentielle,
  restitution, friction et dégâts localisés (session unique par contact).
  Téléportation/reset > 6 m ignorée par le balayage. Tests : 3 `EditMode`
  supplémentaires dans `VehicleCollisionTests` (non-tunneling à 90 m/s,
  broad-phase ≤ 2 paires testées sur ~3 721, dégâts balayés une fois).
- Validation : `DrivingRealismTests` (8 tests : traînée en v², coast-down,
  appui, réaction moteur, relaxation, freinage par surface, repos borné,
  invariance au pas) + `Mistral_AtRest_StaysStill_NoJitter` (PlayMode).
- Validation chiffrée `DrivingStandardsTests` (3 EditMode, prototype) :
  - ISO 4138 skidpad, braquage constant 0,16, vitesses cibles 10/14/18/22 m/s :
    rayons 27,2 / 27,7 / 37,9 / 51,2 m (sous-virage positif), accélération
    latérale jusqu'à 8,8 m/s², Up.Y ≥ 0,8.
  - ISO 7401 step steer 0,20 à 16 m/s : yaw établi 0,67 rad/s, max 0,77
    rad/s (dépassement ~15 %), t90 ~0,53 s, réponse bornée.
  - ISO 3888-1 double changement de voie à 18 m/s (suivi de voie bouclé,
    déport cible 3,5 m) : déport max 3,8 m, retour voie -0,11 m, cap final
    ~0,00 rad, cap max 0,17 rad, vitesse min 16,6 m/s, Up.Y min 1,00.
- Recalibrage : seuil gravier/asphalte 0,5 → 0,4 m (la traînée raccourcit
  davantage le freinage sur sol glissant). Limite connue : le prototype
  caisse-boîte oscille encore légèrement au repos (pas la Mistral).
- Déformation ductile de la carrosserie : `BodyBreakStrainScale = 0.5`
  (contre `BreakStrainScale = 0.2` pour les attaches de pièces), limite
  élastique des beams structurels 2,5 %, `PlasticCreep = 0.18`. La structure
  se plastifie avant de rompre : choc 30 km/h → 16 beams cassés / 221 déformés
  (28,9 % max) au lieu de 40/73 (7,2 %) ; choc 58 km/h → 49 / 426 (41,8 %)
  au lieu de 220 / 277 (11 %) ; la peau extérieure (skinner) suit les nodes
  déformés (capture `docs/captures/mistral-crash-deformation.png`). Les
  seuils de détachement des pièces/roues restent portés par les attaches et
  les tests PlayMode existants. Test `Mistral_ModerateCrash_ProducesVisibleStructuralDeformation`.
- Centre de masse et transferts de charge : `CenterOfMass` massique du composant
  principal (BFS sur beams non cassés, exclut les pièces détachées) remplace la
  moyenne géométrique ; `ActiveMass` et `Tire.NominalLoad` mis à jour au
  détachement. Couple `(contact sol − ancrage) × force pneu` appliqué en
  forces verticales pures aux ancrages (`ApplyChassisCouple`,
  `ContactPatchMomentScale = 1` sur définitions, 0 sur le prototype de test
  pour préserver ses tests ISO). Mesures Mistral : freinage avant
  4 670 → ~7 100 N / arrière ~5 000 → ~2 300 N ; virage droite extérieur
  ~7 170 N vs intérieur ~2 230 N. Braquage max Mistral 0,5 → 0,56 rad.
  Test PlayMode `LoadTransferPlayModeTests.Mistral_LoadTransfer_CoGAndDetachedPartMass`.
- Audio pneu réaliste : le crissement permanent en virage venait d'un seuil
  latéral à 0,09 rad et d'une boucle à deux sinus fixes (buzzer tonal). Nouveau
  calcul pur `TireSlipAudio.ScreechIntensity` : seuil latéral
  `max(0,16 rad, 1,4 × PeakSlipAngle)`, seuil longitudinal 0,25, terme frein à
  main, coupure sous 1,5 m/s, atténuation par surface ; utilise le glissement
  relaxé. Nouvelle boucle `CreateScreechClip` = bruit large dans 3 résonances
  (640/1 040/1 620 Hz) modulées + flutter irrégulier, crossfade de boucle,
  volume max 0,26 et pitch 0,9–1,12. Tests : `TireSlipAudio_IgnoresNormalCornering_TriggersOnRealSliding`,
  `ScreechClip_IsFiniteAndAudible`, `TireSlipAudio_ScreechPitch_RisesWithSpeedAndBraking`
  (pitch 0,82–1,14 : plus aigu à haute vitesse, surtout frein/frein à main tiré).
- Maintien à l'arrêt (anti-creeping BVA) : `SoftBodyVehicle.AutoHoldEnabled`,
  sous 0,8 m/s avec gaz/frein/frein à main relâchés et couple moteur nul,
  `ApplyWheel` applique un frein automatique (fraction 0,5) et un amortissement
  horizontal (2,0) aux roues au sol ; la voiture reste immobile sans frein
  (dérive < 1 cm sur 10 s) et le maintien se relâche au démarrage. Test
  PlayMode `Mistral_AtRest_NoCreepWithoutBrake_AutoHoldReleasesOnThrottle`.

### P3 — noyau fait
- `BeamMG.Gameplay` : `GameSettings` (JSON `settings.json` dans
  `persistentDataPath` : volume maître, mute, HUD, records ; réappliqué à
  `GameAudio`), `DrivingChallengeTracker` (machine à états pure C# : 0–100 s,
  100–0 m, annulation, records), `GameDirector` (bootstrap par `sceneLoaded`,
  pause `Échap` → `Time.timeScale = 0`, menu pause IMGUI, HUD de défi `F2`,
  reset `F3`, sauvegarde à la reprise/fermeture).
- `MapHub.Travel()` asynchrone (`LoadSceneAsync`) + overlay de chargement
  (barre de progression, `IsTravelling`).
- AudioMixer : `Assets/_Project/Resources/BeamMG/Audio/BeamMGAudioMixer.mixer`
  (groupes `Master` → `Engine`, `SFX` ; paramètres exposés `MasterVolume`,
  `EngineVolume`, `SFXVolume`). `EngineAudioOutput` route le moteur vers
  `Engine` ; `VehicleAudio` route pneus/roulement/vent/crash/beams vers `SFX`.
  `GameAudio` applique les trois paramètres en dB (`-80 dB` pour 0/mute),
  laisse `AudioListener.volume = 1` quand le mixer est chargé (pas de double
  atténuation) et conserve l'ancien repli sinon ; `GameSettings` persiste
  `EngineVolume`/`SfxVolume` (+ `MasterVolume`, `Muted`), le menu pause propose
  trois sliders, le mute ne coupe que le maître. Tests : `AudioMixerPlayModeTests`
  (routage des 6 sources, volumes maître/moteur/effets, mute, `GameSettings`).
- Tests : `GameplayTests` (8 EditMode), `GameplayPlayModeTests` (3 PlayMode :
  pause fige la simulation, réglages persistés sur disque, overlay async) +
  `AudioMixerPlayModeTests` (1 PlayMode : routage Engine/SFX et paramètres
  exposés du mixer).
- Art : palette URP par famille de matériaux dans `ToUrpMaterial` (les MTL
  locaux ne portent que des gris) — carrosserie bleu rally, vitres sombres,
  optiques chaudes émissives, feux arrière rouges émissifs, intérieur sombre,
  mécanique métallique ; captures dans `docs/captures/`.

### P1 2C — fait (charnières incluses)
- Roues détachables : `Wheel.IsDetached`, `SoftBodyVehicle.UpdateWheelDamage`
  (impact node mémorisé par le solveur dans un rayon de 0,8 m autour du centre
  de roue ; mur ≥ 12 m/s, sol ≥ 22 m/s), événement `WheelDetached`, compteur
  `DetachedWheelCount`, HUD `Roues au sol : x/4 · n arrachée(s)`. Roue arrachée
  = plus de suspension ni de pneu ; visuel transformé en `WheelDebris`
  (balistique, rebond, 20 s) ; `Reset`/`R` nettoie les débris et recrée les
  roues.
- Feux : matériaux `headlight`/`highbeam`/`foglight` émissifs allumés,
  `taillight` rouges pilotés par `Brake`/`Handbrake` (`BrakeLightIntensity`
  0,2 → 2,6 ; `TaillightMaterialCount` = 2 sur la Mistral).
- Charnières (portes, capot, malle) : `SoftBodyWorld.PrepareHinges` choisit
  l'axe de charnière (paire d'attaches de part et de caisse distinctes, la plus
  éloignée du centroïde des points d'attache de la pièce) et protège ses deux
  beams (`HingeBeamBreakStrain = 4.5`) ; les attaches de serrure restent
  fragiles. Au seuil de 50 % (`TryHingePart`), la pièce passe `IsHinged` :
  l'axe et une butée fragilisée restent, toutes les autres attaches cassent ;
  la butée cède à l'ouverture, un axe cassé détache complètement la pièce.
  `BreakStrain` d'origine restauré par `RepairAllBeams`, axe redésigné par
  `Reset`. HUD : `· n ouvrante(s)`. Vérifié en live : capot sur charnière après
  choc (55/58 attaches cassées, axe intact) et capot maintenu au seuil par
  rupture contrôlée ; capture `docs/captures/parts-2c-hinges.png`.
- Disques/étriers/jantes séparés : `tools/blender/generate_wheel_parts.py`
  (Blender 5.3 headless) génère quatre OBJ originaux normalisés (`tire`,
  `rim` 5 branches, `brake_disc`, `caliper`) dans
  `Assets/_Project/Resources/BeamMG/Wheel/`. `Wheel` expose `IsDiscDetached`,
  `IsCaliperDetached`, `DiscDetachVelocity`, `CaliperDetachVelocity` ; mêmes
  impacts localisés que la roue avec seuils propres (mur/sol : disque 10/18,
  roue 12/22, étrier 16/26 m/s), événement `WheelSubPartDetached`, compteurs
  `DetachedDiscCount`/`DetachedCaliperCount`. Visuel : racine de roue (pose),
  `spinRoot` (pneu + jante + disque tournent), étrier séparé sans spin ;
  chaque sous-partie arrachée devient un `WheelDebris` indépendant
  (`BrakeDiscDebris_i`, `WheelDebris_i`, `CaliperDebris_i`), `Reset` recrée
  roues et étriers et nettoie tous les débris. Capture
  `docs/captures/parts-2c-wheel-parts.png` (jante, pneu, disque et étrier
  visibles).
- Ouverture interactive et limites d'angle : `O` (bouton X manette) →
  `SoftBodyWorld.ToggleOuvrants` (ou `SetOuvrantOpen(part, open)` par pièce).
  Un ouvrant sain supprime temporairement ses attaches non-charnière sans
  compter de dégât (aucun beam cassé, aucun `DamageEvent`) et tourne
  rigidement autour de son axe dans le repère de charnière mémorisé
  (`CacheHingeClosedPose` + `ApplyHingePose`, pose fermée référencée sur la
  caisse et un node de référence ; les satellites comme les rétroviseurs
  suivent). Limites : portes 65°, capot 50°, malle 70°, vitesse 2,4 rad/s.
  À la fermeture, la pièce est resnapée à sa pose fermée avant restauration
  des attaches (pas de saut ni de dégât). Un ouvrant endommagé ou en charnière
  passive de crash n'est pas pilotable ; un axe cassé pendant l'ouverture
  détache la pièce ; `R` referme et redésigne l'axe. HUD : `· n ouvert(s)`.
  Vérifié en live sur la Mistral (4 ouvrants ouverts, 0 beam cassé,
  0 dégât, fermeture stable) ; capture `docs/captures/parts-2c-ouvrants.png`.
- Vitres et optiques : à la casse d'une vitre sans nodes propres (`OnPartBroken`
  → `SpawnGlassShards`), le sous-objet est masqué et 8–20 éclats de verre
  balistiques (`GlassShard_*`, `WheelDebris`, losange teinté, rebond, 8 s)
  jaillisent de sa boîte englobante monde (`TryGetPartWorldBounds`) ;
  `Reset` nettoie les éclats et restaure la vitre. Un optique détaché ou
  brisé éteint son propre matériau (`ExtinguishLight` : clone non émissif
  par slot du renderer du sous-objet via `TryGetPartRenderer`, sans éteindre
  l'autre côté ; `ExtinguishedLightCount`) ; `R` restaure les matériaux
  d'origine. Vérifié en live : vitre conducteur brisée → 8 éclats + HUD
  `1 brisée(s) · doorglass_L` ; tests PlayMode dédiés.
- Passe art (textures originales) : `tools/blender/generate_surface_textures.py`
  (Blender headless) génère 16 PNG PBR procéduraux dans
  `Assets/_Project/Resources/BeamMG/Textures/` (`rally_paint`, `rubber`,
  `rim_metal`, `brake_steel`, `caliper_red`, `interior_fabric` ;
  albedo/normal/mask URP R=metallic, A=smoothness). `ArtTextureImportSettings`
  importe les normales en NormalMap, les masques en linéaire, wrap Repeat, et
  passe les OBJ de roue en Read/Write. `VehicleController.EnsureModelUvs`
  génère des UV planaires par sous-objet (~0,8 motif/m) quand l'OBJ Mistral
  local n'en a pas (skinner et ordre des sommets inchangés) ; `ToUrpMaterial`
  recopie d'éventuelles textures source puis applique les textures originales
  par famille (carrosserie, intérieur, mécanique) et les matériaux de roue sont
  texturés. Cache de conversion par matériau source (`convertedCache` dans
  `TryLoadMistralModel`) : **17 matériaux URP uniques pour 59 slots** sur la
  Mistral (mutualisation/batching, `ConvertedMaterialCount`) au lieu d'une
  instance par slot. Capture avant/après : `parts-2c-wheel-parts.png` et
  `art-2c-mistral-textures.png`.
- Tests : `WheelDamageTests` (6 EditMode) + `HingeTests` (7 EditMode) +
  `WheelSubPartTests` (6 EditMode : seuils disque/étrier/roue, impacts
  successifs, sol, reset, conduite normale) + `HingeOpeningTests` (7 EditMode :
  ouverture/fermeture sans dégât, limites par catégorie, charnière passive non
  pilotable, ouvrant endommagé, axe cassé en ouverture, satellite rétroviseur,
  repair/reset) + `Parts2CPlayModeTests` (8 PlayMode sur la Mistral : crash
  94 km/h → roue + débris puis reset, capot sur charnière puis reset, ouvrants
  O ouverts/fermés sans dégât puis reset, éclats de verre puis reset, vitre de
  malle présente + cassable, optique éteint puis rallumé au reset, sous-pièces
  de roue en débris séparés puis reset, émission des feux au freinage,
  déformation structurelle visible à 30 km/h) + `ArtPassPlayModeTests` (3 PlayMode :
  UV + textures des sous-parties de roue, UV + textures sur les renderers
  Mistral, matériaux URP mutualisés entre sous-objets).
- Modèle local Mistral complété (conversion DAE, sortie gitignorée) : alias
  `tailgateglass`/`tailgateglass_int` → groupe `kajzercolt_tailgate_glass`
  (vitre de malle enfin visible et cassable), ajout lettrage `GX`/`Mistral` +
  badge Hirochi, baguettes latérales plastique `sidetrim_b`, bavettes arrière,
  essuie-glace arrière, volant et pare-soleil ; catégorisation
  `tailgate_glass` corrigée en `Glass` dans `build_mistral_definition.py`
  (elle était classée `Tailgate` et ne se brisait jamais). **Sens des faces
  inversé** (miroir de repère `(x,z,y) → (-x,z,-y)`) corrigé dans
  `dae2obj_config.py` : les faces étaient orientées vers l'intérieur pour les
  portières, quarter panels arrière, vitres, baguettes, optiques et lettrages,
  ce qui les faisait disparaître au backface-culling URP (portières/arrière
  semblaient n'avoir que l'intérieur). Le skinner passe de 45 à **53
  sous-objets** ; capture `docs/captures/mistral-body-complete.png` ; test
  `Mistral_TailgateGlass_HasVisualBindingAndShatters`.
- Crash 94 km/h vérifié en live : 4 roues arrachées, 4 débris, HUD
  `Roues au sol : 0/4 · 4 arrachée(s)`.
- **Non fait (reporté)** : coût des 53 sous-objets skinnés (point 12 de
  l'audit) : les matériaux URP sont mutualisés mais le skinner fait encore un
  `SetVertices` par sous-objet et un `RecalculateNormals` périodique par frame. La
  charnière passive de crash reste non pilotée (seuls les ouvrants sains
  s'ouvrent) ; les éclats de verre sont des losanges simples sans fragmentation
  procédurale du maillage de vitre.

### P0/P1 restant
- 2B : débris autonomes poolés + budget, libération des bindings, mesure perf
  (la Mistral à 343 nodes / 2 023 beams mesure ~10,6 ms/pas en managé dans
  l'éditeur — au-dessus du budget 16,6 ms avec le rendu ; Burst runtime ou
  réduction du jeu de pièces à arbitrer), tests de détachement dédiés, capture
  visuelle de crash.
- 2C restant : coût des 45 sous-objets skinnés (SetVertices/normales, point 12 ;
  matériaux désormais mutualisés), fragmentation plus fine des vitres si besoin.
- P2 restant : Burst runtime (contacts continus et scénarios ISO 4138 / 7401 /
  3888-1 sont faits).
- P3 restant : UI Toolkit (menus IMGUI pour l'instant), scénarios de défi
  scénarisés (agent `VehicleScenarioRunner` toujours séparé du `GameDirector`),
  options graphiques, P4 mobile.
