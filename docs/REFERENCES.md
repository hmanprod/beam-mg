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

## Règles

- Ne pas copier de code GPL dans le dépôt.
- Ne pas importer d'assets (modèles, sons, textures) de VDrift/RoR sans
  vérifier leur licence propre.
- Les assets BeamNG restent locaux uniquement (ADR 0005).
