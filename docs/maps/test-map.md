# Map de test — « Terrain d'essai »

> Petit terrain fermé pour valider la physique, la conduite et les dégâts avant
> la vraie map Analakely/Anosy.
> Statut : P1.5 — greybox implémenté · Dernière mise à jour : 2026-12-15

## 1. Objectif

Une map **simple, plate et modulaire**, constructible en 3–5 jours, qui permet de
tester :

- accélération, freinage, vitesse de pointe ;
- virages, slalom, transfert de masse ;
- adhérence sur plusieurs surfaces ;
- suspension (dos d'âne, nids-de-poule, pente) ;
- crashs contrôlés (mur, poteau, rampe, car-to-car) ;
- déformation et rupture des beams ;
- performance (FPS, draw calls, stabilité du solveur).

Ce n'est **pas** la map finale : pas de streaming, pas de trafic IA, pas de
bâtiments détaillés.

## 2. Contraintes

| Élément | Valeur |
|---|---|
| Taille | 700 × 700 m (~0,5 km²) |
| Scène | 1 seule scène Unity, sans streaming |
| Terrain | 1 terrain plat + quelques collines basses |
| Routes | spline fermée + ligne droite + zones libres |
| Budget | ≤ 70 k triangles, ≤ 150 draw calls |
| Textures | 2 k, atlas + splatmap terrain |
| Éclairage | 1 soleil + APV bakés |
| Assets | primitives et kit modulaire, aucun asset externe |

## 3. Plan de masse

```
┌─────────────────────────────────────────────────────────┐
│  Collines basses (LOD / occlusion)                      │
│                                                         │
│  ┌──────────── Crash lab ────────────┐                  │
│  │ mur 0°/30°/45°, poteaux, rampes,  │                  │
│  │ plateforme de chute, car-to-car   │                  │
│  └───────────────────────────────────┘                  │
│                                                         │
│  Ligne droite 600 m  ────────────────────────────────►  │
│  (accélération, freinage, vitesse de pointe)            │
│                                                         │
│      ╭──────────── Boucle handling ~640 m ──────────╮    │
│      │  90°, hairpin, courbe dégressive, chicane  │    │
│      │  slalom                                     │    │
│      ╰─────────────────────────────────────────────╯    │
│                                                         │
│  Bandes de surfaces : asphalte | gravier | terre | humide│
│  Dos d'âne · nids-de-poule · pente 15 % · whoops        │
│                                                         │
│  Yard : props, spawn, reset, zone de réparation         │
└─────────────────────────────────────────────────────────┘
```

## 4. Zones

| Zone | Dimensions | Usage |
|---|---|---|
| Ligne droite | 600 × 10 m | 0–100, 100–0, vitesse max, stabilité |
| Boucle handling | ~640 m | virages, trajectoires, transfert de masse |
| Slalom / chicane | 200 m | réactivité, ESP/ABS |
| Crash lab | 120 × 120 m | murs d'impact, poteaux, rampes 15/25/35° |
| Plateforme de chute | 3 m de haut | suspension, atterrissage, déformation |
| Bandes de surfaces | 4 × 200 m | calibration pneus (μ différents) |
| Zone suspension | 100 m | dos d'âne, nids-de-poule, whoops |
| Pente | 15 % | freinage en descente, motricité |
| Yard | 80 × 80 m | props destructibles, spawn, reset |

## 5. Détails techniques

### Terrain et routes

- Terrain Unity 700 × 700 m, hauteur quasi nulle (quelques ondulations).
- Route principale : **spline fermée** (package Splines) extrudée en mesh, 8 m
  de large, marquages simples.
- Ligne droite : mesh séparé, 10 m de large, 600 m, avec repères tous les 50 m.
- Zones crash : dalle plane en mesh, collider mesh statique.
- Surfaces : matériaux + `PhysicMaterial` distincts (asphalte, gravier, terre,
  humide) pour le modèle pneu.

### Colliders

- Route et terrain : MeshCollider statique (non convex).
- Rampes et murs : colliders convexes / primitives.
- Props : primitives (box, cylinder, capsule).
- Pas de collider sur les décors lointains.

### Props du kit

- barrière béton, barrière métal, stack de pneus, cône, poteau, container,
  rampe modulaire, panneau, caisse destructible.
- Tous des prefabs réutilisables pour la map finale.

### Repères et instrumentation

- Peinture au sol : distances, axes, zones.
- Portiques de chronométrage tous les 100 m (trigger + timer).
- HUD debug : vitesse, RPM, slip, FPS, beams cassés, force d'impact.
- Export CSV des runs pour comparer les réglages.
- Raccourci reset véhicule + spawn menu.

### Rendu

- Soleil directionnel + APV bakés.
- Palette « latérite » : sol ocre, herbe sèche, bitume gris, végétation basse.
- Aucun asset externe ; matériaux URP simples.
- LOD et occlusion activés dès le départ pour mesurer.

## 6. Ordre de construction (3–5 jours)

| Jour | Tâche |
|---|---|
| 1 | Terrain, ligne droite, dalle crash, spline de boucle |
| 2 | Crash lab (murs, rampes, poteaux), plateforme de chute |
| 3 | Bandes de surfaces, zone suspension, pente, yard |
| 4 | Props, chronométrage, HUD debug, spawn/reset |
| 5 | Éclairage, bake, perf, passe visuelle légère |

## 7. Critères d'acceptation

- 60 fps sur la cible desktop (GTX 1060 / RX 580, 1080 p).
- 0–100 km/h plausible pour le véhicule de test (8–12 s).
- Freinage 100–0 km/h < 45 m sur asphalte sec.
- Stable à 150 km/h sur la ligne droite (pas d'explosion du solveur).
- Crash à 50 km/h : déformation visible, pas de traversée de collider.
- 10 minutes de roulage sans instabilité.
- Tous les types de surface produisent un comportement distinct.

## 8. Ce que la map ne fait pas

- Pas de streaming ni de tuiles.
- Pas de trafic IA.
- Pas de bâtiments détaillés ni de POI.
- Pas de cycle jour/nuit.
- Pas de map « jolie » : c'est un laboratoire.

## 9. Suite

Une fois les critères validés :

1. Réutiliser le kit de props et les surfaces pour Analakely/Anosy.
2. Garder cette scène comme **benchmark** (`Assets/_Project/Scenes/Bench_Physics.unity`).
3. Ajouter progressivement des éléments de la map réelle (trottoirs, pentes,
   carrefours) sans changer l'échelle 1:1.

## 10. Implémentation actuelle (2026-12-15)

- Scène : `Assets/_Project/Scenes/TestMap.unity`.
- Génération : `TestMapBootstrap` (runtime) + `TestMapSceneBuilder`
  (menu `beam-mg/Build Test Map Scene`) ; la scène contient aussi un `MapHub`.
- Contenu : sol 700 × 700 m, ligne droite 600 m, boucle ~640 m, crash lab,
  bandes de surfaces, props.
- Accès à Pamela : touche `F1` ou portail cyan à `(10 ; -238)`, à ~16 m à
  droite du spawn `(0 ; -250)`, hors trajectoire → charge `SurfaceCircuit` ;
  un portail orange près du spawn de Pamela ramène à TestMap (voir
  `docs/maps/surface-circuit.md` §6).
- Véhicule : châssis soft-body + 4 suspensions raycast, conduite clavier/manette,
  caméra de poursuite, HUD, reset `R`.
- Tests PlayMode : `TestMap_LoadsAndVehicleRuns`, `ScenarioRunner_AcceleratesAndCaptures`,
  `MapHubPlayModeTests` (bascule).
- Rendu : `RoadMeshBuilder` corrigé (tangente bornée aux extrémités des
  polylignes ouvertes) — la ligne droite et le connecteur, auparavant de largeur
  nulle (invisibles), sont désormais rendus.

Limites : les murs, rampes et barrières sont **collisionnables** via
`SoftBodyBox`. Les piles de pneus, cônes et poteaux restent visuels pour
l'instant (collisions cylindriques à ajouter).
