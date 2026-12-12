# ADR 0001 — Moteur Unity 6 LTS + URP

- **Statut** : accepté
- **Date** : 2026-12-11
- **Décideurs** : équipe projet

## Contexte

Le projet est un sandbox de conduite/crash inspiré de BeamNG, avec une physique
soft-body custom, des maps ouvertes et une cible desktop puis mobile. La version
web n'est pas une cible principale : elle est traitée comme une **démo
tertiaire** (voir ADR 0002), ce qui retire le principal avantage de Godot.

Les candidats étudiés : Godot 4, Unity 6, Unreal 5, stack web (Three.js + Rapier).
Unreal est surdimensionné et rend le mobile difficile ; la stack web ne permet
pas la physique visée.

## Décision

Utiliser **Unity 6 LTS** avec **URP**.

- URP (et non HDRP) pour conserver un chemin mobile crédible.
- Le solveur physique est écrit en **C# + Burst + Collections + Mathematics**.
- Le code de simulation est isolé dans `Assets/_Project/Code/Simulation/`, sans
  `using UnityEngine`, afin de rester portable.

## Alternatives

- **Godot 4** : excellent pour l'itération et la licence MIT, mais outillage
  terrain/open world, pipeline d'assets véhicules et écosystème mobile moins
  matures. GDExtension C++ nécessaire pour la performance du solveur.
- **Unreal 5** : meilleur rendu, mais complexité C++, build lourd, mobile et
  petites équipes mal servis.

## Conséquences

### Positives
- Terrain, Splines (routes), Addressables, profiler et pipeline FBX natifs.
- Burst/Jobs permettent un solveur performant sans quitter C#.
- Écosystème d'assets et de prestataires large.
- Mobile possible plus tard sans changer de moteur.

### Négatives
- Licence Unity (gratuite sous le seuil de revenus, mais dépendante de Unity).
- Moteur fermé : le contrôle se fait via l'architecture, pas via le code source.
- Risque de tentation HDRP/AAA à éviter pour préserver la cible mobile.

## Mitigation du verrouillage

- `Simulation/` sans dépendance UnityEngine.
- Interfaces étroites entre simulation et rendu/entrées.
- Tests EditMode exécutables hors scène.

## Critères de réexamen

- Le spike P0 ne tient pas le budget (< 2 ms/frame, stable sur 10 000 pas).
- Coût de licence incompatible avec le modèle économique.
- Besoin d'un accès moteur bas niveau impossible à contourner.
