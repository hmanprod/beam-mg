# AGENTS.md — beam-mg

> Mémoire projet pour les agents IA. **À lire avant toute modification.**
> Dernière mise à jour : 2026-12-15

---

## 1. Le projet

**beam-mg** est un sandbox de conduite et de crash inspiré de BeamNG.drive, ancré à
Madagascar. Le cœur du jeu est la **physique soft-body** (déformation et rupture
réelles), pas la course chronométrée.

Dépôt canonique : <https://github.com/hmanprod/beam-mg>.

- Vision retenue : **sandbox crash + freeroam à Madagascar** (voir `docs/ETUDE.md` §1).
- Cible initiale : **desktop** (Windows x64 en priorité, macOS pour le dev).
- Cible future : **mobile**, puis **web en démo** (cible tertiaire), console
  éventuelle. La parité complète web est hors scope
  (voir `docs/adr/0002-web-cible-tertiaire.md`).
- Moteur : **Unity 6.7 LTS + URP** (décision verrouillée, voir §4).

## 2. Piliers du jeu

1. **Crash crédible** : un véhicule se déforme, se casse et perd des pièces.
2. **Freeroam** : rouler librement sur des maps malgaches reconnaissables.
3. **Scénarios** : missions courtes (livraison, poursuite, cascade, time-trial).
4. **Modding** : véhicules et maps ajoutables par la communauté.
5. **Accessibilité** : manette et clavier d'abord, volant ensuite ; mobile à terme.

## 3. Non-objectifs de la v1

- Simulation mécanique complète (moteur pièce par pièce, boîte manuelle détaillée).
- Multijoueur temps réel.
- Monde ouvert à l'échelle de tout Madagascar.
- Export/import Automation, éditeur de véhicules intégral.
- Rendu photoréaliste AAA.

Toute demande qui élargit ce périmètre doit être discutée et documentée dans un ADR.

## 4. Stack technique

| Brique | Choix |
|---|---|
| Moteur | Unity 6.7 LTS (6000.7.0f1) |
| Pipeline de rendu | **URP 17.7** (pas HDRP : compatibilité mobile future) |
| Input | Input System 6.7 (manette, clavier, volant) |
| Caméras | Cinemachine |
| Routes | Package **Splines** |
| Streaming / assets | Addressables |
| Calcul physique | **C# + Burst + Collections + Mathematics** (solveur custom) |
| Modélisation | Blender (export FBX) |
| Données cartes | OpenStreetMap + DEM (voir `docs/ETUDE.md` §3) |
| Audio | Unity Audio au départ, FMOD envisagé si besoin |
| Tests | Unity Test Framework (EditMode + PlayMode) |
| Web (démo) | Unity Web, WebGPU/WebGL2, Burst multithread, headers COOP/COEP |

État des packages au 2026-12-12 : URP 17.7, Input System 6.7, Test Framework
1.9.0 ; Burst 2.0.0, Collections 6.7.0 et Mathematics 1.4.0 fournis par Unity 6.7
(≥ 1.8.26 requis pour le web : OK). Cinemachine, Splines et Addressables sont à
ajouter aux phases concernées.

**Règle d'or** : les packages s'ajoutent un par un, avec justification. Pas de package
« au cas où ».

## 5. Architecture

Séparation stricte entre **simulation** et **moteur** :

```
Assets/_Project/Code/
  Simulation/          # solveur soft-body, véhicule, pneus — AUCUN using UnityEngine
  Burst/               # jobs Burst (miroir du solveur pour la performance)
  Runtime/             # adaptateurs Unity : MonoBehaviours, bridges, input, rendu
  Gameplay/            # modes de jeu, scénarios, UI
  Editor/              # outils d'édition, importeurs
  Tests/               # EditMode + PlayMode
```

- `Simulation/` doit rester **portable** (C# pur, déterministe, sans API Unity).
  Objectif : pouvoir la rebrancher sur un autre moteur si nécessaire.
- `Runtime/` ne contient **aucune formule physique** : uniquement de la glue.
- Un assembly definition par dossier (`Simulation.asmdef` sans référence UnityEngine).
- Pas de `FindObjectOfType`, pas de singletons globaux non documentés.
- Les données de jeu (voitures, maps, scénarios) sont des **assets ScriptableObject**
  ou des fichiers JSON versionnés, pas des constantes en dur.

## 6. Conventions

### Unités et repère
- SI : mètres, kilogrammes, secondes, newtons. **1 unité Unity = 1 mètre.**
- Unity : Y-up, +Z avant, X droite. Blender : Z-up, −Y avant → appliquer les
  transformations à l'export FBX (vérifier l'orientation dans Unity).
- Masses en kg, vitesses en m/s en interne. Les km/h ne servent qu'à l'affichage.
- Angles en **radians** dans `Simulation/`, degrés uniquement dans l'Inspector/UI.

### Temps
- **Aucune physique dans `Update()`.** Le rendu est variable, la simulation est fixe.
- Pas de temps **fixe** pour la simulation : 1–2 kHz en sous-pas (voir `docs/ETUDE.md` §2.2).
- Le contrôle véhicule (input → couples) tourne à fréquence réduite (100–500 Hz).
- Toute animation liée à la physique (suspension, déformation) est lissée au rendu.

### Code
- C# : `PascalCase` (types, méthodes), `camelCase` (champs privés), `_camelCase`
  (champs sérialisés), constantes en `SCREAMING_SNAKE_CASE`.
- Un fichier = un type public principal.
- **Pas de `System.Threading` managé** : le code partagé desktop/mobile/web doit
  rester compatible Web. Parallélisation uniquement via Burst/Jobs.
- Commentaires en français, identifiants en anglais.
- Commits : `feat:`, `fix:`, `perf:`, `docs:`, `test:`, `chore:`.

### Git
- Git LFS obligatoire pour `*.fbx`, `*.png`, `*.wav`, `*.exr`, `*.asset` lourds.
- Ne jamais committer `Library/`, `Temp/`, `Build/`, `Logs/`, `obj/`.
- Un binaire de plus de 5 Mo sans LFS est refusé.

## 7. Structure du dépôt

```
beam-mg/
├─ AGENTS.md
├─ README.md
├─ docs/
│  ├─ ETUDE.md          # étude concept / faisabilité / maps
│  ├─ BEAMNG-RESOURCES.md  # outils BeamNG réutilisables
│  ├─ AGENT-TOOLING.md  # harness, captures, Unity CLI/MCP
│  ├─ CREDITS.md        # attributions et licences (à tenir à jour)
│  ├─ adr/              # décisions d'architecture (NNNN-titre.md)
│  ├─ legal/            # accords écrits avec les auteurs de mods
│  └─ maps/             # specs de maps (test-map.md)
├─ tools/blender/       # scripts Blender headless reproductibles (roues originales)
├─ Assets/
│  └─ _Project/         # tout le contenu maison
│     ├─ Art/
│     ├─ Audio/
│     ├─ Code/
│     │  ├─ Simulation/   # solveur portable (aucun UnityEngine)
│     │  ├─ Burst/        # jobs Burst
│     │  ├─ Runtime/
│     │  ├─ Gameplay/
│     │  └─ Tests/
│     ├─ Data/
│     ├─ Scenes/
│     └─ Settings/
├─ Packages/
└─ ProjectSettings/
```

`Assets/` hors `_Project/` contient le template Unity (Settings, Scenes,
TutorialInfo) : ne pas y ajouter de contenu de jeu.

## 8. Assets et licences — RÈGLES DURES

Ces règles ne sont pas négociables, même pour un prototype.

### Interdit
- **Extraire ou convertir des assets d'un autre jeu** : KN5 d'Assetto Corsa,
  `.scs` d'ETS2, zips BeamNG, GTA, Forza, etc. Même « juste pour tester ».
- **Importer un modèle de voiture BeamNG/AC** (mesh, textures, configuration
  nodes/beams) même s'il est gratuit, bien noté ou « open » : un téléchargement
  n'est pas une licence.
- Utiliser des textures, modèles ou sons trouvés sur Google/Pinterest sans licence
  explicite.
- Utiliser Google Maps/Bing/Mapbox comme source de terrain ou de texture sans
  contrat en règle.
- Republier une map communautaire sans **accord écrit** de son auteur.

### Autorisé et encadré
- **OpenStreetMap** : licence ODbL. Attribution visible « © les contributeurs
  d'OpenStreetMap » dans le jeu + `docs/CREDITS.md`. Conserver les données sources
  et les scripts du pipeline dans le dépôt (partage à l'identique de la base dérivée).
- **DEM** (Copernicus GLO-30, SRTM) : vérifier la licence de chaque source et la
  consigner dans `CREDITS.md`.
- **Assets sous licence commerciale** (asset store, packs) : conserver la facture et
  la référence de licence.
- **Mods partenaires** : accord écrit précisant le droit d'utiliser, modifier,
  décliner sur mobile, la durée, le crédit et l'éventuel partage de revenus.
  Archiver dans `docs/legal/`.
- **Modèles de voitures** : originaux, ou sous **licence explicite** d'un moddeur
  (sources Blender/FBX + accord écrit). Les mods BeamNG bien notés servent de
  **référence visuelle**, jamais de source d'assets.

### Sourcing des véhicules

Ordre de priorité :

1. Modèle original (in-house ou commandé).
2. Licence explicite d'un moddeur, avec sources et audit de provenance.
3. Mod bien noté utilisé comme **référence** (proportions, intérieur), sans copie
   de géométrie ni de textures.

Règles :

- Une note élevée ou un téléchargement gratuit **ne vaut pas licence**.
- Vérifier que le mod n'est pas déjà une conversion d'un autre jeu (Forza, AC,
  GTA) ou qu'il n'embarque pas de logos/marques non licenciés.
- Exiger une garantie écrite que l'auteur détient les droits.
- Pas de marque réelle sans licence : utiliser des badges fictifs, comme BeamNG.
- Toute référence utilisée est consignée dans `docs/CREDITS.md`.

En cas de doute : **demander avant d'intégrer**. Un asset douteux bloque la sortie.

Lab de référence local : voir `docs/adr/0005-reference-lab.md`. Aucun asset
BeamNG n'est commité ; les fichiers vivent dans `Reference/` (gitignoré) et les
builds internes ne sont pas distribués.

Outils et formats réutilisables (MapNG, JBeam Studio, parseurs JBeam) :
voir `docs/BEAMNG-RESOURCES.md`.

## 9. Budgets de performance

### Desktop (cible minimale : GTX 1060 / RX 580, 1080p)
- 60 fps stables, frame CPU ≤ 16,6 ms.
- Simulation véhicule ≤ 4 ms/frame (1 véhicule actif).
- Rendu ≤ 10 ms, ≤ 1 500 draw calls, ≤ 2 M triangles visibles.
- RAM ≤ 6 Go, VRAM ≤ 4 Go.
- Un véhicule : ≤ 400 nœuds, ≤ 4 000 beams.

### Mobile (plus tard)
- 30 fps minimum, simulation ≤ 3 ms, RAM ≤ 2 Go, ≤ 500 draw calls.
- Physique LOD : soft-body complet pour le véhicule du joueur, rigide pour le trafic.

### Web (démo, plus tard)
- Navigateur desktop récent (WebGPU, fallback WebGL2), 30–60 fps.
- Build initial ≤ 200 Mo, assets streamés, RAM ≤ 2 Go.
- Headers `COOP`/`COEP`/`CORP` obligatoires pour le multithread (SharedArrayBuffer).
- Pas de promesse mobile web.

Toute régression > 10 % doit être justifiée dans la PR/commit.

## 10. Qualité et tests

- Tests EditMode pour le solveur : conservation de l'énergie, erreur de contrainte,
  comportement au yield, rupture de beams, stabilité sur 10 000 pas.
- Tests PlayMode : scènes `TestMap` et `SurfaceCircuit` + scénario
  `VehicleScenarioRunner` (accélération, captures PNG, rapport JSON) + bascule
  de map `MapHub` (`MapHubPlayModeTests`).
- Tests solveur et véhicule : `Assets/_Project/Code/Tests/`
  (154 tests EditMode + 26 tests PlayMode, plus les benchmarks `[Explicit]`).
- Harness agent : `VehicleScenarioRunner`, `VehicleCaptureService`, sources
  d'entrée (`docs/AGENT-TOOLING.md`).
- Les 3 benchmarks sont `[Explicit]` : exécution manuelle, pas dans le run
  standard.
- MCP officiel : `unity mcp` (stdio) connecté à OpenCode, 222 outils ;
  `capture_game_view`, `runtime_simulate_key`, `test_run`.
- Scène de benchmark dédiée (`Assets/_Project/Scenes/Bench_Physics.unity`) avec
  budget mesuré.
- Map de test : `Assets/_Project/Scenes/TestMap.unity`, greybox généré par
  `BeamMG.Editor.TestMapSceneBuilder` (menu `beam-mg/Build Test Map Scene`).
  Spécification : `docs/maps/test-map.md`.
- Map de test des surfaces : `Assets/_Project/Scenes/SurfaceCircuit.unity`
  (« Pamela », tracé TORCS dérivé ×2, 2 844 m, 4 secteurs de surface + split-µ),
  générée par `BeamMG.Editor.SurfaceCircuitSceneBuilder` (menu
  `beam-mg/Build Surface Circuit Scene`) ; données
  `Assets/_Project/Data/SurfaceCircuit/palmela-derived.json` produites par
  `tools/track-conversion/convert_torcs_palmela.py`. Spécification :
  `docs/maps/surface-circuit.md`.
- Bascule entre maps : un `MapHub` (Runtime/Maps) dans chaque scène de map ;
  `F1` ou le portail de l'autre map (à ~11–16 m du spawn, hors trajectoire)
  charge l'autre scène (`TestMap` ⇄ `SurfaceCircuit`).
- Aucun merge si les tests du solveur échouent.
- Profiler Unity avant/après toute optimisation ; joindre les chiffres au commit.

Commandes (adapter le chemin Unity) :

```bash
# Tests EditMode
Unity -batchmode -projectPath . -runTests -testPlatform EditMode \
      -testResults TestResults/editmode.xml -quit

# Build Windows
Unity -batchmode -projectPath . -executeMethod BuildScript.BuildWindows -quit
```

## 11. Workflow attendu d'un agent

1. Lire `AGENTS.md` puis la section pertinente de `docs/ETUDE.md`.
2. Vérifier s'il existe un ADR sur le sujet (`docs/adr/`).
3. Pour toute décision structurante : créer un ADR avant de coder.
4. Modifier le moins de fichiers possible, respecter l'architecture §5.
5. Lancer les tests concernés et rapporter les chiffres de perf.
6. Mettre à jour `docs/CREDITS.md` si un asset est ajouté.
7. Ne jamais « corriger » la physique en trichant dans le rendu ou l'UI.
8. Pour un changement visuel ou gameplay : lancer un scénario, lire
   `report.json`, puis **inspecter réellement** les captures PNG. Ne jamais
   déclarer « validé » sans image inspectée.
9. Les scénarios utilisent un **pas fixe** (1/60 s), pas `Time.deltaTime`, pour
   être reproductibles.

## 12. Roadmap résumée

| Phase | Contenu | Sortie |
|---|---|---|
| P0 | Cadrage, docs, git + LFS, spike solveur 1 semaine | go/no-go physique |
| P1 | Prototype soft-body (XPBD, déformation, rupture) | 1 caisse qui crash à 60 fps |
| P1.5 | Map de test (proving ground) | terrain d'essai 700 × 700 m |
| P2 | Conduite : moteur, pneus, suspension, inputs | boucle de conduite |
| P3 | Pipeline carte OSM → Blender → Unity | quartier Analakely/Anosy |
| P4 | Vertical slice | 1 voiture + 1 map + 1 scénario |
| P5 | Outils, modding, contenu | alpha |
| P6 | Mobile, web démo (puis console éventuelle) | — |

Détail, estimations et risques : `docs/ETUDE.md`.

État au 2026-12-17 : spike solveur, véhicule prototype, scène de test,
**Mistral local**, **skinning mesh**, **modèle pneu Pacejka compact** (inspiré
des principes VDrift, clean-room : glissement pur/combiné, charge, carrossage,
résistance au roulement) + ABS/TC, **suspension/direction phase 2** (bounce et
rebound séparés, barres anti-roulis avant/arrière, carrossage et toe statiques,
Ackermann, biais de freinage avant/arrière),
**collisions cylindriques avec friction/restitution**, **collisions maillage
triangulaire statique** (`StaticTriangleMesh` + `SoftBodyMeshCollider`, grille
XZ), **événements de rupture de beams** (`BeamBroken`, compteurs par pas),
**détachement de pièces progressif** (`BeamPartition` + rupture en chaîne :
pièces = composantes du sous-graphe de beams structurels, attaches cassables
comptées ; à ≥ 50 % d'attaches rompues les restantes cèdent → bloc avant
détaché à ≥ 100 km/h, 1 pièce / 1 276 vertices ; poids recalculés par
composante, triangles inter-composantes masqués), **dégâts locaux sur contact
uniquement** (`NotifyNodeImpact` par node, `ImpactDamageMinSpeed = 4,5 m/s`
pour murs/obstacles et `GroundImpactDamageMinSpeed = 7 m/s` pour le sol,
mémoire 0,12 s sans rafraîchissement, BFS `DamagePropagationHops = 2` : frein
à main prolongé 45–200 km/h / spin 48 ou 200 km/h / slalom 144 km/h / pleine
accélération = 0 déformation ; creep plastique 0,03), **collisions véhicule-véhicule**
(`SoftBodyWorldCollision` node/node, seconde voiture garée + dégâts locaux
directs une fois par session : écrasement des beams proches, ruptures des
plus faibles selon la vitesse d'approche — 35 km/h 0, 54 ~4, 90 ~14 par
voiture), **frein à main**,
**chaîne cinématique 3 modes** (auto / semi-auto / manuelle via `T`, moteur à
courbe de couple, embrayage auto ou pédale `Maj`, boîte 5 rapports + **marche
arrière** R 3,15 aux ratios JBeam 5M + finale 4,11, calage/redémarrage en
manuelle, différentiel ouvert/LSD vitesse-couple-précharge, rupteur, frein
moteur), **adhérence + roulement par surface dans la physique**
(`SurfaceSample` : asphalte 1,0 / gravier 0,72 / terre 0,62 / humide 0,55),
**déformation ductile** : `BodyBreakStrainScale = 0,5` / yield 2,5 % / `PlasticCreep = 0,18` pour les beams structurels (hors `AttachBeams`, qui gardent `BreakStrainScale = 0,2` pour les seuils de détachement) : la carrosserie se plie visiblement avant de casser (30 km/h : 16 cassés / 221 déformés / 28,9 % max ; 58 km/h : 49 / 426 / 41,8 %) ; test PlayMode `Mistral_ModerateCrash_ProducesVisibleStructuralDeformation`, capture `docs/captures/mistral-crash-deformation.png`. **rupture calibrée** (`BreakStrainScale = 0,2` : mur 30 km/h ~4, 50 ~8, 70 ~22,
85 ~32, 100 ~63 + pièce détachée ; reset qui répare géométrie, beams et
mémoire d'impact),
**audio temps réel** (EngineSynth DSP
piloté par régime/charge/embrayage/rapports + grincement, roulement par surface
via `SurfaceZone`, vent, crash sur impact, craquement `BeamBroken`), **caméra
libre via la touche C** (souris orbite, défilement 2 doigts/molette zoome, curseur
verrouillé) et **MCP Unity CLI**
validés (154 tests EditMode + 26 PlayMode ; châssis 200 nodes à **1,76 ms Burst**,
roues visuelles 0,185 m + jante centrées sur le node d'ancrage (suivent les ailes
déformées ; mesh ré-aligné horizontalement sur les nodes via `NodeSourceMean`),
centre de roue rafraîchi après le pas solveur (supprime le retard visuel d'un pas :
0,53 m à 115 km/h, pneu aligné sur l'amortisseur en roulant),
amortissement de suspension projeté sur la normale du sol (corrige le pompage
vertical/roues levées au-delà de ~85 km/h), véhicule 75 nodes à 3,25 ms managé, Mistral 148 nodes / 783 beams, 0–100 km/h
en ~10 s, capture MCP 90 km/h 4/4, arrêt complet au frein, voiture bloquée par
un poteau). Le contrôleur simule en **pas fixe 1/60** et **interpole le rendu**
entre les deux derniers pas (`alpha = reste accumulateur / pas` : positions de
nodes, pose caisse, roues et spin interpolées vers le skinner ; vitesse rendue
fluide ~24 m/s ±0,9 malgré 1–2 pas/image à 35–50 FPS). La géométrie de la
Mistral est centrée sur le centre du châssis au chargement (plus de chute de
0,75 m au spawn) et `GlobalDamping` du véhicule est à **0,01 /s**. Les flags
`collision`/`friction` des nodes JBeam sont importés (136 nodes
collisionnables sur 148).
Le HUD mesure **FPS / frame / physique / visuel** et affiche **rapport, tr/min,
embrayage, limiteur**, l'état **Dégâts** (cassés / déformés / % max) et le
**Dernier choc** (`LastDamageSource` 1 mur/obstacle, 2 sol, 3 véhicule, vitesse
d'impact, x/z) : après broad-phase des colliders, la Mistral tient
**~60 FPS** en éditeur (physique **~4,4 ms**, visuel **~3,4 ms**). Le skinner
applique les déplacements de nodes dans le repère rigide courant de la caisse
(`Center`/`Forward`/`Up` : LBS invariant en rotation, vérifié en live après un
spin à 215° sans déformation visuelle),
skinne les **53 sous-objets séparément** sur la Mistral locale complétée (un binding par pièce, 20 matériaux ; 45 à l'origine + vitre de malle, finitions, volant, pare-soleil), le
recale verticalement sur les nodes et met en cache les déplacements de nodes.
Le grincement de pneus n'est déclenché qu'au-delà de la zone de pic
(`|slipAngle| > 0.09 rad` ou patinage), pas en croisière. Aucun asset BeamNG n'est commité.
Prochaine étape : contacts véhicule-véhicule continus (les nodes/sphères
actuels laissent encore les carrosseries s'interpénétrer à vitesse élevée),
couple de réaction moteur sur le châssis, démarreur/afterfire, impacts
localisés 3D, puis polish visuel. Les dégâts locaux sur contact, le
détachement de pièces (bloc avant à ≥ 100 km/h), la marche arrière et la
friction par surface sont opérationnels et vérifiés en live. **Circuit de test
des surfaces** : scène `SurfaceCircuit.unity` (« Pamela », tracé TORCS Palmela
redessiné ×2, 2 844 m, 39 m de marge au sol) avec 4 secteurs (Asphalte → Humide
→ Gravier → Terre) et split-µ asphalte/terre sur les 124 m finaux ; `MapHub`
(F1 ou portail près du spawn) bascule TestMap ⇄ SurfaceCircuit. HUD : surface courante/µ/roulement ; labourage quadratique par roue (0 asphalte, 0,02 humide, 0,55 gravier, 0,9 terre N/(m/s)²). 154 tests EditMode + 26 tests
PlayMode verts (2026-12-17) ; `RoadMeshBuilder` corrigé (ligne droite et
connecteur de TestMap visibles). **Pièces (2A)** : OBJ régénéré avec groupes
sémantiques par pièce (45 sous-objets : portes, capot, malle, pare-chocs, ailes,
vitres, optiques, échappement, intérieur...) skinnés pièce par pièce
(`VehicleMeshSkinner` sans fusion globale, compteurs de détachement agrégés,
`VehiclePartCatalog`) ; inventaire `Parts[]` (90 pièces base_gx, catégories,
breakGroups) dans la définition JSON ; disques de frein visuels dans les roues.
**Pièces 2B** : 21 pièces (pare-chocs, capot, malle, portes, ailes, rétroviseurs,
optiques, échappement, vitres) ont leurs propres nodes/beams fusionnés dans la
physique (343 nodes / 2 023 beams, 195 nodes de pièces) et des attaches
explicites (`AttachBeams`) ; à 50 % d'attaches rompues les restantes cèdent en
chaîne (`SoftBodyWorld.UpdateParts`, `SoftBodyPart`), les vitres/optiques sans
nodes propres se brisent et sont masquées. HUD : ligne « Pièces : N suivies ·
X détachée(s) · Y brisée(s) ». Mute global partagé (`GameAudio`, survit à
`MapHub.Travel()`). **2C** : roues détachables sur impact localisé seulement
(mur ≥ 12 m/s, sol ≥ 22 m/s ; `Wheel.IsDetached`, `WheelDebris`, compteur HUD
`Roues au sol : x/4 · n arrachée(s)`, reset restauré), feux émissifs pilotés
par le freinage (`BrakeLightIntensity`), palette URP par famille de matériaux.
**Charnières 2C** : `SoftBodyWorld.PrepareHinges` désigne l'axe (paire d'attaches distinctes la plus éloignée du centroïde des attaches de la pièce) et protège ses deux beams (`HingeBeamBreakStrain = 4.5`, toujours sous `StructuralBreakStrain = 5`) ; au seuil de 50 %, `TryHingePart` garde l'axe et une butée fragilisée (`×0.5`, plafonnée à 1,2), casse les autres attaches, puis la pièce reste `IsHinged` tant que l'axe tient ; la butée cède à l'ouverture, un axe cassé détache la pièce (`PartBroken`). `RepairAllBeams` restaure `BreakStrain` d'origine, `SoftBodyVehicle.Reset` ré-désigne l'axe après réparation. HUD : `· n ouvrante(s)` pour les charnières de crash. **Ouverture interactive** : `O`/bouton X → `SoftBodyWorld.ToggleOuvrants` / `SetOuvrantOpen` ; les ouvrants sains suppriment temporairement leurs attaches (sans compteur/événement de dégât), tournent autour de l'axe dans le repère de charnière (pose fermée mise en cache dans le repère `bodyA/bodyB/node de référence`, `ApplyHingePose` rigide à chaque pas, satellites type rétroviseurs entraînés), limites portes 65° / capot 50° / malle 70°, vitesse `HingeAngularSpeed = 2.4 rad/s` ; à la fermeture `FinishClosingHinge` resnap la pose fermée avant de restaurer les attaches (évite tout à-coup), HUD `· n ouvert(s)`. Un ouvrant endommagé ou en charnière passive de crash n'est pas pilotable ; un axe cassé pendant l'ouverture détache la pièce. **Vitres/optiques 2C** : `VehicleController.OnPartBroken` → `SpawnGlassShards` (éclats `GlassShard_*` balistiques via `WheelDebris`, bounds du sous-objet via `VehicleMeshSkinner.TryGetPartWorldBounds`, 8–20 selon la taille, matériau verre teinté, cleanup Reset + compteur `GlassShardSpawnCount`) et `ExtinguishLight` (clone non émissif par slot du renderer du sous-objet via `TryGetPartRenderer`, `ExtinguishedLightCount`, liste `_lightSwaps` restaurée par `RestoreBrokenLights` au Reset). **Sous-pièces de roue 2C** : `tools/blender/generate_wheel_parts.py` (Blender headless, `Blender -b --python ...`) génère les OBJ originaux normalisés pneu/jante/disque/étrier dans `Assets/_Project/Resources/BeamMG/Wheel/` (verts/faces procéduraux, UV ; aucun asset tiers). `Wheel` porte `IsDiscDetached`/`IsCaliperDetached`, seuils localisés par sous-pièce (disque mur 10 / sol 18, roue 12 / 22, étrier 16 / 26), événement `WheelSubPartDetached`, compteurs `DetachedDiscCount`/`DetachedCaliperCount` ; `VehicleController` sépare spinRoot (pneu/jante/disque) et étrier fixe, transforme chaque sous-partie arrachée en `WheelDebris` nommé (`WheelDebris_i`, `BrakeDiscDebris_i`, `CaliperDebris_i`) et reconstruit tout au reset. **Passe art 2C** : `tools/blender/generate_surface_textures.py` (headless) génère 16 PNG PBR originaux dans `Assets/_Project/Resources/BeamMG/Textures/` (rally_paint, rubber, rim_metal, brake_steel, caliper_red, interior_fabric ; albedo/normal/mask URP R=metallic/A=smoothness) ; `ArtTextureImportSettings` met les `_normal` en NormalMap, les `_mask` en linéaire et les OBJ de roue en Read/Write. `EnsureModelUvs` génère des UV planaires par sous-objet (0,8 motif/m) quand l'OBJ Mistral local n'en a pas ; `ToUrpMaterial` recopie les textures source puis applique les textures originales par famille (carrosserie, intérieur, mécanique) ; matériaux de roue texturés (pneu/jante/disque/étrier). Cache `convertedCache` par nom de matériau source dans `TryLoadMistralModel` : 17 matériaux URP uniques pour 59 slots (mutualisation/batching, `ConvertedMaterialCount`), test `Mistral_Materials_AreSharedAcrossRenderers`. Capture `docs/captures/art-2c-mistral-textures.png`. **Contacts véhicule-véhicule continus P2** : `VehicleContactSolver` par paire (`VehicleCollisionManager`), broad-phase sweep-and-prune sur AABB balayées, narrow-phase sphère/sphère discrète + CCD (segment relatif précédent→courant, arrêt à la frontière de contact anti-tunneling), positions précédentes conservées par paire (garde téléportation > 6 m), mêmes impulsions/restitution/friction et dégâts localisés une session ; tests `VehicleCollisionTests.SweptCollision_*`. **CoG / transferts de charge** : `SoftBodyVehicle.CenterOfMass` = barycentre massique du composant principal (BFS beams non cassés, hors pièces détachées), `ActiveMass` et `Tire.NominalLoad` recalculés sur changement de beams ; `Center` pointe sur `CenterOfMass`. `ApplyWheel` applique la force pneu à l'ancrage + couple `(contact − ancrage) × F` via `ApplyChassisCouple` (forces verticales pures tangage/roulis, `ContactPatchMomentScale` = 1 sur définitions, 0 sur le prototype de test pour garder les tests ISO historiques ; `ContactPatchMomentEnabled`). Test PlayMode `LoadTransferPlayModeTests.Mistral_LoadTransfer_CoGAndDetachedPartMass`. `MaxSteerAngle = 0.56 rad` sur la Mistral (0.5 sur prototype). **Maintien à l'arrêt** : `SoftBodyVehicle.AutoHoldEnabled` (défaut true) — sous `AutoHoldMaxSpeed = 0.8 m/s`, si gaz/frein/frein à main relâchés et couple moteur nul, applique un frein automatique `AutoHoldBrakeFraction = 0.5` + amortissement horizontal `AutoHoldDamping = 2.0` aux roues au sol ; supprime le creeping BVA et l'élan résiduel, relâché dès que le gaz est pressé. **P2** : aéro
(traînée + appui), réaction moteur, relaxation pneu, sous-pas proportionnels
au pas, `DrivingRealismTests` + **validation chiffrée** `DrivingStandardsTests`
(3 tests : skidpad ISO 4138 rayon vs vitesse — 27,2 m à 10 m/s → 51,2 m à
22 m/s, accel latérale ~8,8 m/s² ; step steer ISO 7401 (braquage 0,20) — yaw 0,67 rad/s,
t90 ~0,53 s, dépassement ~15 % ; double changement de voie ISO 3888-1 à
18 m/s — déport max 3,8 m, retour voie -0,11 m, cap final ~0). **P3** : `BeamMG.Gameplay` (`GameSettings` JSON,
`DrivingChallengeTracker` 0–100 / 100–0, `GameDirector` pause `Échap` +
menu + HUD défi `F2`/`F3`), `MapHub.Travel()` asynchrone avec overlay.
**Audio pneu P2** : `BeamMG.Simulation.Audio.TireSlipAudio.ScreechIntensity` (seuil latéral `max(0.16, 1.4*PeakSlipAngle)`, seuil longitudinal 0.25, handbrake, vitesse >1.5 m/s, grip surface) ; `VehicleAudio.Update` utilise `Wheel.RelaxedSlipAngle` et la nouvelle boucle `CreateScreechClip` (3 résonances 640/1040/1620 Hz excitées par bruit + flutter, crossfade de boucle), `MaxScreechVolume = 0.26`, pitch de base 0.82 + 0.14·intensité + 0.18·(vitesse/35)·(0.45 + 0.55·frein) via `TireSlipAudio.ScreechPitch` (~0.82–1.14, plus aigu à haute vitesse surtout au freinage). Tests `TireSlipAudio_IgnoresNormalCornering_TriggersOnRealSliding` et `TireSlipAudio_ScreechPitch_RisesWithSpeedAndBraking`. **AudioMixer P3** : asset `Assets/_Project/Resources/BeamMG/Audio/BeamMGAudioMixer.mixer` (Master → Engine, SFX ; paramètres exposés `MasterVolume`, `EngineVolume`, `SFXVolume`). `GameAudio` charge le mixer via `Resources.Load`, route `EngineOutputGroup`/`SfxOutputGroup` (`EngineAudioOutput` + `VehicleAudio`), applique les volumes en dB (`-80 dB` pour 0/mute, `AudioListener.volume = 1` quand le mixer est présent, repli historique sinon), expose `HasMixer`, `TryGetMixerVolume`, `SetEngineVolume`, `SetSfxVolume` ; `GameSettings` persiste `EngineVolume`/`SfxVolume`, le menu pause a 3 sliders (maître/moteur/effets), le mute ne coupe que le maître. Test PlayMode `AudioMixerPlayModeTests`.
Captures dans `docs/captures/`.

## 13. Références

- Physique BeamNG : <https://www.beamng.com/game/about/physics/>
- Documentation BeamNG : <https://documentation.beamng.com/>
- Licence OSM : <https://www.openstreetmap.org/copyright>
- Unity Web : multithreading Burst <https://docs.unity.com/en-us/engine/6000.6/manual/platform-specific/webgl/develop/web-multithreading/burst>
- Unity Web : WebGPU <https://docs.unity.com/en-us/engine/6000.6/manual/platform-specific/webgl/develop/graphics>
- Dépôt : <https://github.com/hmanprod/beam-mg>
- Map de test : `docs/maps/test-map.md`
- Ressources BeamNG réutilisables : `docs/BEAMNG-RESOURCES.md`
- Harness agent : `docs/AGENT-TOOLING.md`
- Maps Madagascar communautaires : voir `docs/ETUDE.md` §3.4–3.5
