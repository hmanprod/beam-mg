# Références étudiées (clean-room)

Sources publiques consultées pour comprendre les **principes** de simulation.
Aucun code source ni asset de ces projets n'est copié dans beam-mg : les
implémentations C# sont originales, à partir de formules de physique standard
(Pacejka, Heywood, Coulomb).

## VDrift (GPLv3, `github.com/VDrift/vdrift`)

| Fichier | Ce qui a été retenu |
|---|---|
| `src/physics/cartire2.cpp` | Étude du principe Pacejka : glissement pur Fx/Fy, sensibilité à la charge via `dFz`, glissement combiné, `Mz`, résistance au roulement linéaire + quadratique |
| `src/physics/cartire3.cpp` | Modèle brush : patch de contact, pression, déformation de carcasse, friction statique/cinétique, carrossage |
| `src/physics/carsuspension.cpp` | Amortissement compression/détente séparé, barre anti-roulis, camber/caster/toe, Ackermann, cinématique wishbone/MacPherson |
| `src/physics/carclutch.h` | Capacité d'embrayage = friction × rayon × aire × pression |
| `src/physics/cardifferential.h` | Différentiel ouvert/LSD : anti-slip vitesse, anti-slip couple (1/1.5/2 voies), torque split |
| `docs/Car_sounds.md` | Couches moteur par RPM avec charge on/off ; sons partagés (squeal, surfaces, crash, vent, freins, passages) |
| `docs/Car_parameters.md` | Structure des données véhicule (moteur, embrayage, boîte, différentiel, suspension, pneus, freins, aéro) |

## Rigs of Rods (GPLv3, `github.com/RigsOfRods/rigs-of-rods`)

| Dossier / fichier | Ce qui a été retenu |
|---|---|
| `source/main/physics/flex/FlexBody.cpp`, `FlexMesh.cpp` | Flexbodies : vertices liés à des sous-ensembles de nodes, groupes de pièces |
| `source/main/physics/collision/Collisions.cpp`, `DynamicCollisions.cpp`, `PointColDetector.h` | Collisions nœuds/terrain triangulaire, collisions dynamiques entre acteurs, self-collision |
| `source/main/physics/ActorForcesEuler.cpp` | Sémantique des forces de beams, déformation et rupture |
| `source/main/physics/Differentials.cpp` | Différentiel dans le réseau de beams |

## Skidpad (MIT / Apache-2.0, `github.com/CS-Software-LLC/skidpad`)

Physique véhicule déterministe (Rust/WASM pour le web) construite depuis la
littérature publiée, avec validation chiffrée. Étudié en clean-room pour
l'étape « conduite réaliste » : aucun code copié à ce jour (port C# éventuel
avec attribution MIT/Apache si nécessaire).

| Sujet | Ce qui est retenu |
|---|---|
| Pneus Magic Formula | glissement combiné, sensibilité à la charge, moment d'alignement, **relaxation transitoire** |
| Surfaces | table par contact : grip, roulement et **labourage (ploughing)** — repris dans `SurfaceSample.Ploughing` |
| Validation | manoeuvres ISO 4138 (skidpad), 7401 (step steer), 3888-1 (double lane change), FMVSS 126, coast-down ; comparaison croisée Project Chrono / données NHTSA |
| Stabilité | invariance au pas de temps, pas de jitter au repos, freinage roues bloquées sans chatter (tests comme fonctionnalités) |
| Groupe motopropulseur | moteur/embrayage/boîte/différentiels résolus implicitement avec les roues |

## Règles

- Ne pas copier de code GPL dans le dépôt.
- Ne pas importer d'assets (modèles, sons, textures) de VDrift/RoR sans
  vérifier leur licence propre.
- Les assets BeamNG restent locaux uniquement (ADR 0005).
