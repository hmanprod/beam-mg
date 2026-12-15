# Étude — beam-mg

> Sandbox de conduite et de crash inspiré de BeamNG.drive, ancré à Madagascar.
> Date : 2026-12-11 · Statut : étude de cadrage, décisions P0

## Décisions verrouillées

| Sujet | Décision |
|---|---|
| Vision | Sandbox crash + freeroam à Madagascar (vision B) |
| Moteur | **Unity 6.7 LTS + URP 17.7**, desktop d'abord, mobile ensuite |
| Web | Cible tertiaire : démo jouable, pas de parité (ADR 0002) |
| Maps | **OSM + DEM en base**, partenariat avec les auteurs de mods malgaches pour 1–2 maps « hero » |
| Véhicules | Originaux ou licences explicites ; mods BeamNG bien notés = référence, pas d'import direct |
| Physique | Solveur soft-body custom (XPBD), moteur de jeu utilisé comme hôte |

Le résumé opérationnel pour les agents se trouve dans `AGENTS.md`. Ce document
explique le **pourquoi** et les choix techniques.

---

# 1. Concept BeamNG — quelle vision retenir ?

## 1.1 Ce qu'est BeamNG.drive

BeamNG.drive est un simulateur de véhicules à **physique soft-body**. Contrairement
aux jeux à corps rigides, la voiture n'est pas un bloc indéformable : c'est un
assemblage de points de masse (**nodes**) reliés par des ressorts (**beams**).

- Les nodes ont une masse et bougent librement.
- Les beams n'ont pas de masse, relient deux nodes, et se comportent comme des
  ressorts amortis (`beamSpring`, `beamDamp`).
- Un seuil de **déformation** (`beamDeform`) rend la déformation permanente.
- Un seuil de **rupture** (`beamStrength`) casse le beam : la pièce peut se détacher.
- La simulation tourne à très haute fréquence (de l'ordre du kHz) pour rester stable.

Le résultat : des crashs viscéraux, une usure réaliste, et un gameplay émergent
(rouler vite devient dangereux, les dégâts changent le comportement du véhicule).

## 1.2 Les piliers de BeamNG

1. **Physique crédible** : le crash est le cœur du jeu, pas un effet visuel.
2. **Freeroam** : de grandes maps ouvertes, sans objectif imposé.
3. **Scénarios** : missions scénarisées (livraison, poursuite, cascade).
4. **Personnalisation** : véhicules modulables (moteur, suspension, roues…).
5. **Modding** : éditeur de monde, véhicules et maps communautaires.
6. **Simulation « décomplexée »** : on peut tout casser, sans pénalité.

## 1.3 Ce qu'on garde, ce qu'on coupe

| Élément BeamNG | beam-mg v1 | Commentaire |
|---|---|---|
| Soft-body + déformation permanente | **Gardé** | Différenciateur principal |
| Rupture de pièces | **Gardé** | Version simplifiée |
| Freeroam | **Gardé** | Maps malgaches |
| Scénarios | **Gardé** | 3–5 scénarios au lancement |
| Personnalisation véhicule | Partiel | Couleurs, roues, suspensions ; pas d'éditeur complet |
| Simulation moteur/boîte fine | **Coupé** | Courbe de couple + boîte auto/séquentielle suffisent |
| 12 mondes ouverts | **Coupé** | 1 map v1, 2–3 maps en alpha |
| Export Automation | **Coupé** | Hors périmètre |
| Multijoueur | **Coupé** | Après la v1 |
| Modding | **Gardé** | Priorité P5 |

## 1.4 Trois visions possibles

| | A. Clone BeamNG | B. Sandbox crash à Madagascar | C. Simu course/drift façon AC |
|---|---|---|---|
| Proposition | Tout BeamNG, en mieux | Le crash + le freeroam, sur des lieux malgaches | Chronos, drift, circuits |
| Différenciation | Faible | **Forte** (maps uniques) | Moyenne |
| Coût | Très élevé | Élevé mais cadrable | Moyen |
| Risque | Très haut | Haut | Moyen |
| Faisable en petite équipe | Non | **Oui, avec périmètre strict** | Oui |

**Vision retenue : B.**

## 1.5 Positionnement

- **Promesse** : « Casse des voitures dans les rues de Tana. »
- **Public** : joueurs de BeamNG, GTA-like, simulation accessible ; diaspora
  malgache ; communauté AC locale ; curieux de maps inhabituelles.
- **USP** :
  1. Maps malgaches authentiques (Analakely, Anosy, RN7, Imerintsiatosika).
  2. Physique de dégâts crédible mais lisible.
  3. Accessible manette/clavier, mobile à terme.
  4. Modding ouvert.

## 1.6 Boucle de jeu v1

```
Spawn → choisir véhicule → rouler librement → provoquer/craindre le crash
      → observer les dégâts → réparer/changer de véhicule → recommencer
                     ↘ scénario court (livraison, poursuite, cascade)
```

Pas de progression obligatoire, pas d'économie, pas de garage complexe en v1.

## 1.7 Périmètre v1 (vertical slice)

- 1 véhicule jouable (berline ou 4×4 simple).
- 1 map : quartier Analakely–Anosy, 2–4 km², échelle 1:1.
- 3 scénarios + freeroam.
- Dégâts : déformation, vitres, pièces détachables (portes, pare-chocs).
- Audio : moteur, pneus, impacts.
- UI minimale : menu, HUD, pause, réglages.
- Sauvegarde locale de la progression/scénarios.

Hors v1 : multijoueur, éditeur de véhicule, météo dynamique, cycle jour/nuit
complet, trafic IA dense, **version web complète** (seule une démo est visée).

---

# 2. Faisabilité technique

## 2.1 Choix du moteur : Unity 6

L'ancien abandon du web a retiré le principal avantage de Godot, mais la
situation a évolué : Unity 6.4+ supporte Burst/Jobs en multithread sur le Web et
Unity 6.6+ propose WebGPU hors expérimental. Le web redevient donc possible, mais
comme **cible tertiaire (démo)** et non comme parité (ADR 0002). Comparatif
orienté projet :

| Critère | Godot 4 | Unity 6 |
|---|---|---|
| Solveur custom performant | GDExtension C++/Rust | **C# + Burst/Jobs** (productif, proche natif) |
| Terrain / open world / streaming | à construire | **Terrain, Addressables, Splines natifs** |
| Pipeline d'assets véhicules | limité | **asset store, FBX, outillage mature** |
| Rendu voiture | Forward+ correct | **URP/HDRP, profiler, post-process** |
| Mobile futur | correct | **plus mature** |
| Modding / Workshop | via plugins | **Addressables + Steamworks** |
| Licence | MIT | gratuit < 200 k$ de revenus |
| Recrutement | niche | **large** |

**Décision : Unity 6.7 LTS + URP 17.7.**

**Anti-lock-in** : le solveur vit dans `Assets/_Project/Code/Simulation/`, sans
`using UnityEngine`, avec des types mathématiques propres ou `Unity.Mathematics`
isolés derrière une interface. Il doit rester portable vers Godot ou un runtime
custom.

### Spike de validation (P0, 1 semaine)

Avant d'engager P1 :

1. Cube de 200 nodes / 1 000 beams en C# + Burst.
2. Chute et impact au sol, déformation permanente.
3. Mesure : coût CPU par pas, stabilité sur 10 000 pas, tenue à 2 kHz.
4. **Go/no-go** : si < 2 ms/frame pour 1 véhicule et stable → on continue.
   Sinon → fallback rigide (voir 2.2.9) et on réduit la promesse « soft-body ».

## 2.2 Architecture physique

### 2.2.1 Modèle de données

```csharp
struct Node {
    float3 position;
    float3 previous;
    float3 velocity;
    float  mass;          // kg
    float  invMass;       // 0 = statique
    float  radius;        // m, pour les contacts
}

struct Beam {
    int   nodeA, nodeB;
    float restLength;     // m, modifiable par déformation plastique
    float compliance;     // souplesse XPBD
    float damping;
    float yieldStrain;    // seuil de déformation permanente
    float breakStrain;    // seuil de rupture
    bool  broken;
}
```

### 2.2.2 Solveur XPBD

XPBD (Extended Position-Based Dynamics) est retenu pour sa stabilité et sa
simplicité : contraintes de distance, itérations bornées, pas de raideur qui
explose.

```
pour chaque frame (dt fixe, ex. 1/60 s) :
  pour chaque sous-pas (N = 8 à 16, soit 1–2 kHz) :
    intégrer les positions prédites (gravité)
    pour iteration in 1..K (K = 8 à 16) :
      résoudre les contraintes de distance des beams
      appliquer les contacts nodes ↔ sol / statique
    mettre à jour les vitesses
    appliquer yield et rupture
```

Contrainte de distance :

```
C   = |pB - pA| - restLength
λ   = C / (wA + wB + α)
pA += wA · λ · n
pB -= wB · λ · n
```

avec `α = compliance / dt²`, `n` la direction normalisée A→B, `w` les masses
inverses.

### 2.2.3 Déformation et rupture

- **Yield** : si `|strain| = |(|d| - restLength) / restLength| > yieldStrain`,
  alors `restLength` dérive progressivement vers `|d|` (facteur plastique).
  La déformation est donc permanente.
- **Rupture** : si `|strain| > breakStrain`, le beam est marqué `broken` et
  n'applique plus de force. Les pièces détachables sont des sous-ensembles de
  beams avec un seuil bas.
- **Dégâts locaux sur contact uniquement** : chaque contact de node (mur,
  boîte, cylindre, maillage) dont la vitesse normale d'approche atteint
  `ImpactDamageMinSpeed` (4,5 m/s) marque ce node (`NotifyNodeImpact`) pour
  0,12 s ; pour le sol il faut `GroundImpactDamageMinSpeed = 7 m/s` (vertical)
  afin que talonner ou râper le plancher en glissant ne compte pas — seul un
  atterrissage violent ou un tonneau abîme la caisse ; un contact déjà en cours ne relance pas la fenêtre (seule une
  frappe nettement plus forte la rouvre), ce qui évite qu'un frottement
  prolongé ne ronge la voiture. Un BFS sur le graphe de beams
  (`DamagePropagationHops = 2`) limite le fluage/rupture aux beams proches des
  nodes marqués : les dégâts restent localisés au point d'impact. Sans node
  marqué, les beams restent purement élastiques. Vérifié en live : 0 beam
  déformé/cassé sur frein à main prolongé (10 s) de 45 à 200 km/h (plein champ
  et sur la ligne droite jusqu'à 100 km/h), spin 48/200 km/h, slalom 144 km/h,
  accélération jusqu'à 200 km/h.
- **Véhicule-véhicule** : `SoftBodyWorldCollision.Resolve` résout les contacts
  node/sphère (restitution + friction) mais les dégâts ne passent pas par la
  déformation XPBD (trop chaotique entre deux mondes) : les nodes en contact
  sont accumulés par frame puis `EndVehicleContactDamage` applique **une fois
  par session de contact** un écrasement local des beams proches
  (`VehicleImpactDentMax = 0,05`) et la rupture des beams cassables les plus
  faibles de la zone (`VehicleImpactBreakThreshold = 5 m/s`,
  `VehicleImpactBreakPerSpeed = 1`). Mesuré : 35 km/h → 0 beam cassé, 54 km/h
  → ~4 par voiture, 90 km/h → ~14, 140 km/h → 32/16 + pièces. Limite connue :
  la résolution physique node/node legacy laisse encore les carrosseries
  s'interpénétrer à vitesse élevée (contacts continus à venir).
- **Fluage** : `PlasticCreep = 0,03` sur le véhicule (au lieu de 0,05) pour un
  écrasement progressif sans étirement irréaliste des beams.
- **Détachement progressif** : les pièces sont les composantes du sous-graphe
  de beams structurels (incassables ou `breakStrain > 5`), reliées au châssis
  par des beams « attaches » cassables. Quand ≥ 50 % des attaches d'une pièce
  (≥ 3 nodes) sont rompues, les restantes cèdent (`DetachBridgeFraction`).
  Mistral : bloc avant = 24 nodes tenus par 52 attaches → détachement à
  ≥ 90–100 km/h (1 pièce, 1 276 vertices, 68 beams cassés au total).
- **Limites** : clamp de vitesse, masse minimale, pas de beams de longueur nulle.

### 2.2.4 Suspension et roues

- **v1 (prototype)** : suspension **raycast** depuis 4 nodes d'ancrage du châssis ;
  la roue n'est pas encore un node soft-body.
- Chaque roue porte un **offset de moyeu** (hub − strut top) : son centre n'est
  pas directement sous l'ancrage.
- Le raycast échantillonne le **sol + les boîtes statiques + les cylindres bas**
  (rampes, plateformes, cônes, piles de pneus), pas seulement le plan `y = 0`.
- Le mesh est recentré horizontalement comme les nodes (`NodeSourceMean` = moyenne
  des nodes source) : passages de roue alignés sur les roues (avant/arrière).
- Amortissement de suspension : vitesse verticale = `dot(v_anchor, normale du sol)`
  et non `dot(v_anchor, Up caisse)` — un corps piqué à 100 km/h projetait sa
  vitesse horizontale sur Up et l'amortisseur soulevait la voiture (2/4 roues au
  sol, rebonds). Vérifié : 4/4 roues au sol, y constant, Fz total = poids de 0 à
  123 km/h.
- Le **visuel des roues** (pneu 0,185 m + jante, rayon 0,2876 m) est centré sur
  le **node d'ancrage** de la roue + offset de suspension : il suit la
  suspension et reste solidaire du passage de roue même caisse déformée ; la
  **caisse** est skinnée sur les
  nodes **dans le repère rigide de la caisse** (centre + Forward/Up) : les
  déplacements de nodes sont relatifs à ce repère, donc un mouvement rigide
  (rotation/tête-à-queue) ne déforme jamais le mesh — seules les vraies
  déformations soft-body apparaissent (corrige la caisse « en papier » lors
  des freins à main avec direction) ;
  nodes soft-body (mesh combiné, 4 influences par vertex).
- **Phase 2 (implémentée, clean-room VDrift)** : amortissement **compression
  (`Bounce`) / détente (`Rebound`) séparés**, **barres anti-roulis** avant et
  arrière (`F = k·(x_gauche − x_droite)`), **carrossage et toe statiques** par
  roue (poussée de carrossage via le pneu), **Ackermann** (la roue intérieure
  braque davantage), **biais de freinage** avant/arrière (`BrakeBiasFront`),
  frein à main sur l'essieu arrière.
- **Modèle pneu actuel** : `PacejkaTire` (clean-room, inspiré des principes
  VDrift `cartire2` sans copie de code) — Magic Formula séparée longitudinale
  et latérale, charge de référence = charge statique par roue, sensibilité à
  la charge, glissement combiné par pondération + plafond de friction,
  carrossage, friction de surface, résistance au roulement `cr0 + cr2·v²`,
  pics mesurés par échantillonnage (~0,12 de slip, ~0,12 rad d'angle). Inertie
  de roue et intégration semi-implicite ; ABS/TC simplifiés. **Surfaces** :
  `SoftBodyVehicle.SurfaceQuery` échantillonne `SurfaceZone` sous chaque roue
  (`SurfaceSample` : adhérence asphalte 1,0 / gravier 0,72 / terre 0,62 /
  humide 0,55 ; roulement ×1,0 / ×2,4 / ×2,0 / ×1,25) appliqué au pneu et à la
  résistance au roulement (mesuré en live : 10,1 m/s sur asphalte, 9,3 gravier,
  8,4 terre, 7,4 humide après 2,5 s plein gaz). Le modèle brush
  (`cartire3`) et la Pacejka complète avec `Mz` restent des variantes futures.
- Conversion BeamNG → Unity : `(x, y, z) → (−x, z, −y)` (BeamNG a +X à gauche,
  Unity +X à droite).
- La compression de suspension donne la charge verticale `Fz`, appliquée au node
  d'ancrage.
- Les forces de pneu (longitudinales et latérales) sont appliquées au même node,
  puis propagées au châssis par le solveur.
- **Évolution** : roue soft-body reliée par beams, pour simuler les dégâts de
  suspension et la perte de roue.
- Modèle pneu v2 : courbe pic/glissement, ABS/TC, charge et friction
  combinée. Évolution possible vers une Pacejka à plus de coefficients ou un
  modèle brush, et un différentiel réel.
- Le volant agit sur l'angle de roue ; l'anti-roulis est optionnel.

### 2.2.5 Groupe motopropulseur

- **Implémenté (3 modes)** : `TransmissionMode` = **Automatique** (défaut),
  **Semi-automatique** (passages demandés `E/Q`, protection anti-surchauffe
  automatique, embrayage auto) et **Manuelle** (passages `E/Q` embrayage
  enfoncé `Maj`, pédale d'embrayage manuelle, calage moteur au ralenti
  embrayage collé sans gaz, redémarrage embrayage + gaz), cycle en jeu via
  `T`. Moteur à courbe de couple JBeam (ralenti 800, limiteur 6700, inertie
  0.08, friction 12, frein moteur 33), boîte 5 rapports aux **ratios réels
  JBeam 5M** (3.58, 1.94, 1.34, 0.97, 0.81) + finale **4.11** (config base_gx),
  coupure et synchronisation de régime, frein moteur, couple aux roues
  motrices. **Marche arrière** : rapport `Gear = -1` (ratio `-3,15` Mistral),
  sélectionnée à l'arrêt par `Q` (ou `E` pour revenir en 1re) en auto/semi,
  ou embrayage enfoncé en manuelle ; la vitesse roue négative × rapport négatif
  redonne une entrée de boîte positive. `Simulation/Vehicle/Powertrain.cs`.
- **Différentiel (phase 3, clean-room VDrift)** : ouvert par défaut (couple
  réparti également, vitesses libres) ; LSD optionnel avec précharge,
  blocage vitesse (`LsdSpeedStiffness`), blocage couple (`LsdTorqueRatio`),
  facteur décélération 1-way/2-way (`LsdDecelFactor`) et plafond
  (`LsdMaxLockTorque`). Le couple est transféré de la roue rapide vers la lente.
- **À venir** : couple de réaction moteur sur le châssis, démarreur.
- Freins : couple de freinage par roue, biais avant/arrière, ABS optionnel.

### 2.2.6 Aérodynamique

- Traînée `F = 0.5 · ρ · Cd · A · v²`, appliquée au centre de masse.
- Portance/downforce simples par essieu.
- Pas de CFD, pas de turbulence.

### 2.2.7 Déformation du mesh

- Chaque vertex du mesh est lié à 1–4 nodes par des poids précalculés
  (au build ou à l'import).
- Mise à jour des positions au rendu à 30–60 Hz, pas à 2 kHz.
- Recalcul des normales à fréquence réduite.
- Option : compute shader pour de gros meshes ; sinon CPU + jobs.
- Les vitres et pièces cassées utilisent des meshes séparés activés à la rupture.

### 2.2.8 Stabilité et déterminisme

- Pas de physique Unity (Rigidbody/PhysX) pour le véhicule joueur : le solveur
  possède ses propres intégrations et contacts.
- Ordre d'itération fixe, pas d'allocation dans la boucle, `NativeArray`.
- Déterminisme visé mais non garanti en v1 (pas de multijoueur). Les replays
  enregistrent les inputs, pas les positions.
- Tests de non-régression : 10 000 pas sans explosion, énergie bornée.

### 2.2.9 Fallback

Si le solveur n'est pas stable ou trop coûteux :

1. Châssis **Rigidbody** + 4 pneus raycast (conduite correcte).
2. Déformation **visuelle** par mesh swap / vertex displacement sur choc.
3. Le soft-body revient en P2/P3 si le spike est concluant.

Ce fallback permet de sortir une vertical slice même si la physique complète
glisse. Il doit rester documenté comme dégradation, pas comme solution finale.

### 2.2.10 Résultats du spike (2026-12-12)

| Mesure | Résultat |
|---|---|
| Cube de test | 200 nodes, 1 312 beams |
| C# managé, 12 sous-pas / 8 itérations | 23,5 ms/frame |
| **Burst, 8 sous-pas / 6 itérations** | **1,76 ms/frame** |
| Véhicule prototype | 75 nodes, 340 beams, 3,25 ms/frame (managé) |
| Mistral, 6 sous-pas / 4 itérations + broad-phase | 148 nodes, 783 beams, 4,2–4,5 ms/frame (managé) |
| Skinning du mesh Mistral (45 meshes fusionnés) | 3,4–3,7 ms/frame |
| FPS éditeur mesuré (HUD) | 59–60 FPS, frame 16,8 ms |
| Stabilité | 10 000 pas sans NaN |
| Impact | déformation + rupture de beams |
| Tests EditMode | 90/90 verts + 2 PlayMode |
| Collisions statiques | boîtes, cylindres et maillages triangulaires (`StaticTriangleMesh`) avec friction/restitution ; nodes sans collision ignorés |
| Véhicule-véhicule | `SoftBodyWorldCollision` : contacts node/sphère entre mondes, séparation pondérée par masse, restitution + friction ; seconde voiture garée dans `TestMap` |
| Rupture | événement `BeamBroken`, compteurs par pas ; seuils JBeam `Strength/(Spring×L) × BreakStrainScale (0,2)` ; dégâts locaux sur contact uniquement (`NotifyNodeImpact`, `ImpactDamageMinSpeed = 4,5 m/s`, mémoire 0,12 s, BFS 2 sauts) ; mur : 30 km/h ~4, 50 ~8, 70 ~22, 85 ~32, 100 ~63 + 1 pièce détachée (bloc avant, 1 276 vertices) ; véhicule-véhicule : écrasement + ruptures locales une fois par session (35 km/h 0, 54 ~4, 90 ~14) ; reset `RepairAllBeams` + `ResetToRest` ; skinner : poids par composante, triangles inter-composantes masqués |
| Audio | `EngineSynth` temps réel : harmoniques, bruit filtré, rupteur, passage ; grincement, roulement par surface (`SurfaceZone`), vent, crash, craquement `BeamBroken` |

Code : `Assets/_Project/Code/Simulation/SoftBody/` (solveur portable),
`Assets/_Project/Code/Burst/SoftBody/` (job Burst), tests dans
`Assets/_Project/Code/Tests/SoftBody/`.

Conclusion : le cœur soft-body est faisable et tient le budget. Un premier
véhicule (châssis soft-body + 4 suspensions raycast) roule, accélère, freine et
tourne. Reste la map de test, le rendu et le réglage du ressenti. Pour 400 nodes /
4 000 beams, prévoir un job parallèle ou 6–8 sous-pas pour rester sous 4 ms.

## 2.3 Rendu et monde

- **URP Forward+** sur desktop, **Forward** sur mobile (bascule par quality level).
- **Terrain Unity** pour le relief + meshes de route générés depuis des splines.
- **Streaming** : scènes additives par tuiles de 512 m, chargées via Addressables.
- **HLOD** : combinaison bake des bâtiments lointains, impostors pour la végétation.
- **Occlusion culling** bakée par tuile.
- **Éclairage** : soleil directionnel + Adaptive Probe Volumes bakés ; cycle
  jour/nuit plus tard.
- **Véhicules** : 3 LOD + mesh de dégâts, shader avec masque de saleté/rayures.
- **Post-process** : tonemapping, bloom, légère aberration ; motion blur optionnel.

## 2.4 Audio

- **Implémenté (procédural, prototype)** : `EngineSynth` en synthèse temps réel
  sur le thread audio via `OnAudioFilterRead`. Fréquence de tir
  `RPM/60 × cylindres/2`, harmoniques d'ordre moteur, bruit filtré, charge,
  limiteur (stroboscope 11 Hz), coupure et synchronisation aux passages de
  rapport, embrayage qui patine, sifflement de boîte discret. Piloté par
  `Powertrain`. Grincement de pneus séparé (slip + frein à main).
- **Événements implémentés** : bruit de roulement par surface via `SurfaceZone`
  (asphalte / gravier / terre / humide), vent selon la vitesse, impact de crash
  (thump + bruit filtré + transitoire, volume selon `ImpactSpeedThisStep` et
  collisions véhicule-véhicule), craquement métallique sur `BeamBroken`.
- **À venir** : démarreur, coupure moteur, afterfire, impacts localisés
  (position 3D), ambiance (ville, circulation).
- FMOD si le nombre d'événements dépasse ce que l'audio Unity gère proprement.

## 2.5 Outils et modding

- Format véhicule : JSON (nodes, beams, masses, pièces) + FBX + textures.
- Format map : tuiles FBX + manifest JSON (routes, POI, spawns).
- Validation à l'import : schéma JSON, limites de taille, pas de code exécutable.
- Distribution : Addressables par pack ; Steam Workshop en P5.
- Objectif : un moddeur doit pouvoir ajouter une voiture sans recompiler le jeu.

## 2.6 Budgets de performance

Voir `AGENTS.md` §9. Ordres de grandeur retenus :

| | Desktop min | Mobile futur |
|---|---|---|
| Frame | 16,6 ms (60 fps) | 33 ms (30 fps) |
| Simulation | ≤ 4 ms | ≤ 3 ms |
| Rendu | ≤ 10 ms | ≤ 20 ms |
| Draw calls | ≤ 1 500 | ≤ 500 |
| RAM | ≤ 6 Go | ≤ 2 Go |

Charge solveur estimée : 400 nodes, 4 000 beams, 12 sous-pas, 8 itérations
≈ 384 000 résolutions de contraintes par frame — largement dans le budget Burst.

## 2.7 Planning et charge

Hypothèse : 1 développeur à plein temps, assets achetés ou produits simplement.

| Phase | Durée | Livrable |
|---|---|---|
| P0 Cadrage | 1–2 sem. | docs, git + LFS, spike solveur |
| P1 Prototype physique | 2–3 mois | 1 caisse, crash, 60 fps |
| P1.5 Map de test | 1 sem. | proving ground 700 × 700 m |
| P2 Conduite | 1,5–2 mois | moteur/pneus/suspension/inputs |
| P3 Pipeline carte | 2–3 mois | quartier Analakely/Anosy |
| P4 Vertical slice | 1,5–2 mois | 1 voiture + 1 map + 1 scénario |
| P4.5 Démo web | 3–4 sem. | build navigateur de la slice |
| **Total slice + démo web** | **≈ 10–13 mois** | démo desktop + web |
| Alpha / early access | +9–12 mois | contenu, outils, polish |

À 3–5 personnes, diviser par ~2 sur les phases parallélisables (art, map, audio).

## 2.8 Risques

| Risque | Prob. | Impact | Mitigation |
|---|---|---|---|
| Solveur instable / explosion | Haute | Haut | Spike P0, tests, fallback rigide |
| Contacts roue/sol médiocres | Haute | Haut | Modèle simple, tuning, référence AC |
| Scope creep | Haute | Haut | Périmètre v1 strict, ADR obligatoire |
| Coût de production des maps | Haute | Haut | Pipeline OSM, assets modulaires, 1 map |
| Problème légal (assets) | Moyenne | Haut | Règles §8, accords écrits |
| Perf mobile | Moyenne | Moyen | Budgets, LOD physique, report mobile |
| Équipe/budget | Haute | Haut | Phasage, early access, périmètre |
| Web : headers, taille, GPU | Moyenne | Faible | Démo uniquement, hosting adapté, budget dédié |
| Multijoueur tentant trop tôt | Moyenne | Moyen | Hors v1, décision en ADR |

## 2.9 Cible web (démo)

### Faisabilité vérifiée

- **Unity 6.4+** : le Job System + Burst tourne officiellement en multithread sur
  le Web (Burst ≥ 1.8.26), à condition d'activer **Enable Native C/C++
  Multithreading** et de servir la page avec les headers `COOP`/`COEP`/`CORP`
  (SharedArrayBuffer).
- **Unity 6.6+** : **WebGPU** sort du statut expérimental ; fallback WebGL2.
- Notre solveur étant en C# + Burst (sans `System.Threading` managé), il est
  compatible avec ce modèle.

### Contraintes

| Contrainte | Conséquence |
|---|---|
| Headers COOP/COEP/CORP | GitHub Pages ne les configure pas → `coi-serviceworker` ou Cloudflare Pages/Netlify |
| Taille du build | Unity Web est lourd : viser ≤ 200 Mo initiaux, streaming Addressables |
| Mémoire | ≤ 2 Go, éviter les grosses textures et les scènes non streamées |
| WebGPU | pas universel → fallback WebGL2, qualité réduite |
| Mobile web | hors périmètre |
| QA | plateforme supplémentaire à tester |

### Périmètre de la démo

- 1 véhicule, 1 quartier, freeroam court + 1 scénario.
- Graphismes réduits (qualité Web), pas de trafic dense.
- Objectif : vitrine jouable et test de la physique dans un navigateur.

### Critères go/no-go (évalués en P4)

- 30 fps minimum sur un laptop récent, navigateur desktop.
- Build initial ≤ 200 Mo, chargement < 30 s en bonne connexion.
- Le solveur reste stable et le ressenti acceptable.
- Si échec : la démo web est abandonnée sans impacter desktop/mobile.

---

# 3. Import de maps existantes

## 3.1 Formats par jeu

| Jeu | Format | Import technique | Statut légal |
|---|---|---|---|
| Assetto Corsa | `.kn5` (mesh+textures), `surfaces.ini`, `fast_lane.ai`, `models.ini` | Oui via outils tiers (3DSimEd, importeurs Blender, kn5 tools) | **Non** : assets copyrightés, EULA interdit la redistribution |
| ETS2 | `.scs` (archive), éditeur de map interne, échelle 1:19 | Partiel, via éditeur | **Non** pour les assets de base ; mods encadrés |
| BeamNG | zip de level : `main.mission`, heightmap PNG, DAE/glTF, forest, decals | Oui, format ouvert | **Variable** : vérifier la licence de chaque mod |
| GTA / Forza | formats propriétaires | Non | **Illégal** |

Conclusion : **aucun import direct n'est utilisable pour un jeu commercial**
sans accord écrit. La géométrie peut servir de **référence de mesure**, pas de
source d'asset.

## 3.2 Cadre légal à retenir

- Un mesh, une texture, un son sont protégés même s'ils sont « gratuits ».
- Une map communautaire AC reste la propriété de son auteur.
- OpenStreetMap est utilisable sous ODbL : attribution + partage à l'identique
  de la base dérivée. Les cartes produites peuvent avoir leur propre licence,
  avec attribution.
- Les images satellite Google/Bing/Mapbox ne sont **pas** des sources libres.
- Les DEM Copernicus/SRTM ont leurs propres licences : les consigner.

## 3.3 Pipeline recommandé : OSM + DEM

```
OpenStreetMap (routes, bâtiments, usage du sol)
        +
DEM (Copernicus GLO-30 / SRTM)
        ↓  Overpass / Geofabrik, projection UTM 38S (EPSG:32738)
Blender (Blender-OSM + GIS)
        ↓  routes par tags, bâtiments extrudés, découpe en tuiles 512 m
Export FBX + manifest JSON
        ↓
Unity (URP) : splines, terrain, colliders, POI, Addressables
```

### 3.3.1 Étapes détaillées

1. **Extraction** : `madagascar-latest.osm.pbf` (Geofabrik) ou requête Overpass
   limitée à Antananarivo.
2. **Filtrage** : `highway`, `building`, `landuse`, `natural`, `waterway`,
   `railway`, `barrier`, `place`.
3. **Projection** : UTM 38S pour Tana, mètres, échelle 1:1.
4. **Relief** : DEM 30 m lissé ; le relief de Tana est vallonné, il faut éviter
   les routes qui flottent ou s'enfoncent.
5. **Routes** : largeur par tag (autoroute 12 m, primaire 10 m, résidentielle
   6 m, chemin 2 m), trottoirs, marquages ; génération de splines pour le
   gameplay et l'IA.
6. **Bâtiments** : extrusion `building:levels × 3 m`, toits simples, façades
   modulaires ; decimation et atlas de textures.
7. **Découpe** : tuiles de 512 × 512 m, une scène additive par tuile, manifest
   avec bounds, routes, POI, spawns.
8. **Unity** : import, colliders simplifiés (mesh collider par tuile ou
   heightmap), baking d'occlusion et de lumière, labels Addressables.
9. **QA** : échelle vérifiée sur des distances connues, continuité des routes,
   trous de collision, budget triangles.

### 3.3.2 Qualité des données à Tana

- Centre-ville (Analakely, Anosy, Isoraka) : densité OSM correcte.
- Périphérie et pistes : incomplètes, à compléter par relevés terrain ou imagerie
  autorisée.
- Noms de rues parfois absents ou en doublon : prévoir une passe de nettoyage.
- Prévoir une **carte de référence** et une passe manuelle sur les axes du jeu.

## 3.4 Ce que l'écosystème malgache propose déjà

### Assetto Corsa (le plus actif)

- Map **Analakely / Anosy** (partagée par la communauté, Facebook).
- **Revy Miodina** (track mod, Assetto World / CrashMods).
- **Imerikasinina** (map partagée par des pilotes locaux).
- **Serana Racing Kart, Imerintsiatosika** (overtake.gg).
- **Spéciale TMF Rally Madagascar** (BEGUE Racing).

Ce sont des **tracks** de 2–8 km (drift, rallye, kart), pas des mondes ouverts.
Excellents pour les POI et le ressenti local, insuffisants comme base de freeroam.

### ETS2

- **Map Madagascar by Nati Nanol** (documentation publique).
- **Ets Map Mada V2** (avec véhicules et trafic).
- Échelle 1:19, orientée camion, pas adaptée au crash à échelle 1:1.

## 3.5 Partenariat avec les auteurs

Démarche recommandée, dans cet ordre :

1. Identifier les auteurs (Facebook, Discord, Overtake, Assetto World).
2. Se présenter, montrer le projet, demander un **échange** (crédit, early access,
   éventuel partage de revenus).
3. Demander les **sources** (Blender/FBX), pas les fichiers compilés.
4. Faire signer un accord écrit couvrant :
   - droit d'utiliser et modifier ;
   - droit de décliner sur mobile/console ;
   - durée et territoire ;
   - crédit exact ;
   - propriété des ajouts ;
   - sortie du jeu / retrait de la map.
5. Archiver dans `docs/legal/` et créditer dans `docs/CREDITS.md`.

Un accord verbal ne suffit pas. En cas de refus, la reconstruction OSM reste
possible et évite toute dépendance.

## 3.6 Map v1 : périmètre proposé

- **Zone** : Analakely – Anosy – Avenue de l'Indépendance – Soarano, ~2–4 km².
- **POI** : Lac Anosy, marché d'Analakely, gare de Soarano, Rova en silhouette,
  Avenue de l'Indépendance, collines environnantes.
- **Voirie** : 15–25 km de routes jouables.
- **Budget** : 150–300 k triangles routes/bâtiments, 50–100 k props,
  atlas 2–4 k, 1 soleil + APV.
- **Gameplay** : freeroam + 3 scénarios (livraison, poursuite, cascade).
- **Échelle** : 1:1, topologie simplifiée si nécessaire pour la jouabilité.

## 3.7 Import direct vs reconstruction

| Critère | Import AC (avec accord) | Reconstruction OSM |
|---|---|---|
| Légalité | possible si accord écrit | **oui, ODbL** |
| Fidélité visuelle | **haute** | moyenne à haute |
| Freeroam | non (track) | **oui** |
| Performance | meshes lourds à retravailler | **maîtrisée** |
| Délai | jours–semaines | semaines–mois |
| Risque | retrait, dépendance | **faible** |
| Mobile futur | à réoptimiser | **pipeline réutilisable** |

## 3.8 Recommandation

**Base OSM reconstruite + 1–2 maps « hero » en partenariat.**

- La base OSM garantit un monde ouvert légal, optimisé et extensible (autres
  villes : Toamasina, Nosy Be, RN7).
- Les maps partenaires apportent la caution et la précision de la communauté
  locale, sans dépendre entièrement d'elles.
- Ne jamais importer un KN5/SCS sans accord écrit, même en prototype.

## 3.9 Map de test — proving ground

Pour P1/P2, ne pas attendre le pipeline OSM. Construire une **petite map fermée
de 700 × 700 m** (~0,5 km²), plate et modulaire, dédiée aux tests :

- ligne droite de 600 m (accélération, freinage, vitesse max) ;
- boucle handling de ~640 m (virages, slalom, chicane) ;
- crash lab (murs 0/30/45°, poteaux, rampes, chute, car-to-car) ;
- bandes de surfaces (asphalte, gravier, terre, humide) pour calibrer les pneus ;
- zone suspension (dos d'âne, nids-de-poule, pente 15 %) ;
- yard à props destructibles, spawn et reset ;
- HUD debug et portiques de chronométrage.

Budget : ≤ 70 k triangles, ≤ 150 draw calls, 1 seule scène, aucun asset externe.
Construction : 3–5 jours avec primitives et kit modulaire. La scène sert ensuite
de **benchmark** (`Scenes/Bench_Physics`) et de réservoir de prefabs pour
Analakely/Anosy.

Spécification complète : [`docs/maps/test-map.md`](maps/test-map.md).

Pour la map réelle, **MapNG** (MIT) implémente déjà OSM + DEM → terrain, routes,
bâtiments, trottoirs, ponts et exporte heightmap/GeoJSON. Voir
[`docs/BEAMNG-RESOURCES.md`](BEAMNG-RESOURCES.md) §2.1 et §4.

**Implémentation** : le greybox est généré par `TestMapBootstrap` dans la scène
`Assets/_Project/Scenes/TestMap.unity` (menu `beam-mg/Build Test Map Scene`).
Le véhicule se conduit à la manette ou au clavier (WASD, Espace = frein à main,
E/Q = rapports et marche arrière à l'arrêt, Maj = embrayage, T = mode de boîte
auto/semi/manuelle, C = caméra libre à la souris, R = reset/réparation), avec caméra de poursuite et HUD (dégâts et dernier choc affichés : origine, vitesse, position). Les murs, rampes et barrières sont des boîtes statiques
(`SoftBodyBox`) ; les poteaux, piles de pneus et cônes sont des cylindres
statiques (`SoftBodyCylinder`) que la caisse ne traverse pas. Les roues peuvent
rouler sur les cylindres bas (cônes, pneus) via l'échantillonnage de support.

---

# 4. Modèles de véhicules

## 4.1 Principe

La qualité visuelle visée s'inspire des **modèles communautaires BeamNG les mieux
notés**. Mais on ne les importe pas : on applique une hiérarchie de sourcing qui
protège le projet.

1. **Modèle original** (in-house ou commandé) — préféré.
2. **Licence explicite d'un moddeur** (sources + accord écrit) — meilleur rapport
   qualité/effort si l'auteur accepte.
3. **Référence visuelle** d'un mod bien noté — autorisé pour les proportions et
   les détails, sans copie de géométrie ni de textures.

L'import direct d'un mod reste **interdit par défaut** (voir 4.6).

## 4.2 Ce que signifie « bien noté »

Critères de shortlist :

- note ≥ 4/5 et volume de téléchargements significatif ;
- auteur identifiable, joignable et actif ;
- licence lisible sur la fiche du mod ;
- provenance propre : pas de conversion Forza/AC/GTA, pas de logos non licenciés ;
- sources Blender/FBX disponibles ou acceptées sur demande ;
- budget technique compatible (triangles, matériaux, textures) ;
- pas de dépendance à des scripts ou assets d'autres jeux.

**Une bonne note ne vaut pas licence.** La documentation officielle BeamNG
rappelle que l'auteur doit choisir une licence, et que tout asset non créé from
scratch doit respecter les termes d'origine, sinon il faut une autorisation
explicite ou d'autres assets.

## 4.3 Voie 1 — modèle original

- Modélisation à partir de photos, plans et cotes publiques.
- Marques fictives ou génériques (voir 4.7).
- Avantage : propriété totale, optimisation libre, aucun risque de retrait.
- Coût : le plus élevé en temps d'art.

## 4.4 Voie 2 — licence d'un moddeur

Checklist avant intégration :

1. Contacter l'auteur et présenter le projet.
2. Demander les **sources** (Blender/FBX), pas seulement le fichier compilé.
3. Obtenir un accord écrit couvrant :
   - usage commercial et modification ;
   - déclinaison mobile et web ;
   - redistribution dans le jeu ;
   - crédit exact ;
   - durée, territoire, résiliation ;
   - **garantie de provenance** (l'auteur détient les droits).
4. Auditer la provenance : historique de création, références, conversions
   éventuelles, marques et logos.
5. Rebadger si le véhicule reprend une marque réelle sans licence.
6. Archiver dans `docs/legal/`, créditer dans `docs/CREDITS.md`.
7. Reconstruire les nodes/beams et les LOD pour notre moteur : un mesh importé ne
   suffit pas.

## 4.5 Voie 3 — référence visuelle

Autorisé :

- observer captures, proportions, implantation intérieure, architecture de
  suspension ;
- comparer le rendu de notre modèle au mod ;
- utiliser des photos réelles et des fiches techniques comme source principale.

Interdit :

- copier la géométrie (photogrammétrie, retopologie du mesh du mod) ;
- réutiliser ses textures, matériaux ou sons ;
- reprendre tel quel son fichier de nodes/beams.

## 4.6 Import direct — non

Un mod BeamNG contient un mesh (DAE/glTF), des textures et une configuration
véhicule. Le fait qu'il soit gratuit ou populaire ne transfère aucun droit.

Risques :

- violation du droit d'auteur de l'auteur du mod ;
- mod déjà converti depuis un autre jeu (chaîne de droits cassée) ;
- marques et logos réels non licenciés ;
- retrait DMCA, blocage de distribution, mauvaise réputation.

Seule exception : licence explicite compatible (CC0, CC-BY, CC-BY-SA si le
partage à l'identique est acceptable) **et** provenance vérifiée.

## 4.7 Marques et véhicules réels

- Les formes et les badges des voitures réelles peuvent être protégés
  (marques, dessins et modèles). BeamNG utilise des marques fictives pour cette
  raison.
- Recommandation : **badges et noms fictifs**, inspirés de véhicules courants à
  Madagascar (berline compacte, 4×4, taxi-brousse, utilitaire).
- Aucun logo réel sans licence écrite.
- Les plaques, publicités et enseignes des maps doivent aussi être génériques.

## 4.8 Contraintes techniques d'un véhicule

| Élément | Budget / règle |
|---|---|
| LOD0 | ≤ 100 k triangles |
| LOD1 | ≤ 30 k |
| LOD2 | ≤ 8 k + impostor |
| Matériaux | 4–6, textures 2 k (4 k pour l'intérieur si justifié) |
| Nodes / beams | ≤ 400 / ≤ 4 000 |
| Pièces | caisse, vitres, portes, capot, pare-chocs, roues, phares, rétros, intérieur |
| Dégâts | yield + rupture, pièces détachables |
| Skinning | chaque vertex lié à 1–4 nodes |
| Unités | mètres, kg, +Z avant, origine au centre de masse |
| Format | FBX + JSON (nodes, beams, pièces, roues, moteur, audio) |

Les nodes/beams sont **reconstruits** pour beam-mg : le format JBeam de BeamNG
n'est pas repris.

## 4.9 Décision

- Politique de sourcing acceptée : ADR 0003.
- v1 : **1 véhicule original ou sous licence**, avec les mods BeamNG bien notés
  comme référence et benchmark de qualité.
- Aucun asset de véhicule BeamNG/AC n'entre dans le dépôt sans licence explicite
  archivée.

## 4.10 Lab local Mistral (R&D)

Une Mistral (auteur kajzer) a été extraite localement pour apprendre :

- 148 nodes, 783 beams, 980 kg, traction avant ;
- suspension avant 27 000 N/m / 3 800 Ns/m, arrière 21 000 / 3 000 ;
- moteur 1.3 SOHC, couple max ~139 Nm ;
- modèle OBJ converti depuis le DAE, filtré `base_gx`, **skinné sur les 4
  nodes les plus proches** (Read/Write activé localement) ;
- le mesh suit donc la déformation du châssis.

Cette intégration est **locale et non versionnée** : voir
`docs/adr/0005-reference-lab.md`. Le mesh est filtré sur la config `base_gx`
(pas d'aileron ni de pièces rally/race) ; le fichier OBJ reste gitignoré.
Sans les fichiers locaux, le jeu retombe sur le prototype à boîte. Aucun asset n'est commité ; une licence écrite ou un
remplacement est requis avant toute release.

---

# 5. Décisions restant à documenter (ADR)

1. `0001-moteur-unity-6.md` — acté.
2. `0002-web-cible-tertiaire.md` — acté.
3. `0003-vehicules-sourcing.md` — acté.
4. `0004-solveur-xpbd.md` — acté, à valider par le spike.
5. `0005-format-vehicule.md` — schéma JSON, unités, versionnage.
6. `0006-pipeline-map-osm.md` — outils, tuiles, licences.
7. `0007-modding.md` — packs, validation, distribution.
8. `0008-mobile.md` — LOD physique, contrôles, budgets (plus tard).

---

# 6. Sources

- Physique BeamNG (nodes, beams, déformation, rupture) :
  <https://www.beamng.com/game/about/physics/>
- Documentation BeamNG : <https://documentation.beamng.com/>
- Mods et maps BeamNG : <https://www.beamng.com/resources/>
- Licence et protection des mods BeamNG :
  <https://documentation.beamng.com/modding/programming/legal/>
- Licence OpenStreetMap : <https://www.openstreetmap.org/copyright>
- Données OSM Madagascar : <https://download.geofabrik.de/africa/madagascar.html>
- Map Madagascar ETS2 (Nati Nanol) : <https://nati-nl.github.io/map-madagascar-site/>
- Revy Miodina (Assetto Corsa) : <https://www.assettoworld.com/track/revy_miodina>
- Communauté AC malgache : pages Facebook et Overtake.gg citées en §3.4.
- Unity Web, multithreading Burst :
  <https://docs.unity.com/en-us/engine/6000.6/manual/platform-specific/webgl/develop/web-multithreading/burst>
- Unity Web, introduction au multithreading :
  <https://docs.unity.com/en-us/engine/6000.6/manual/platform-specific/webgl/develop/web-multithreading/intro>
- Unity Web, APIs graphiques :
  <https://docs.unity.com/en-us/engine/6000.6/manual/platform-specific/webgl/develop/graphics>
