# ADR 0004 — Solveur soft-body XPBD

- **Statut** : accepté (à valider par le spike)
- **Date** : 2026-12-12
- **Décideurs** : équipe projet
- **Lié** : `docs/ETUDE.md` §2.2, `AGENTS.md` §5

## Contexte

Le cœur du jeu est une physique de déformation crédible. Un châssis rigide avec
des dégâts visuels ne suffit pas : il faut que la structure se déforme, se
plastifie et casse, et que cela change le comportement du véhicule.

Contraintes :

- 1 véhicule joueur : ≤ 400 nodes, ≤ 4 000 beams.
- Simulation ≤ 4 ms/frame, rendu découplé.
- Stable sur 10 000 pas, sans explosion.
- Code portable, sans `UnityEngine`, compatible Burst/Jobs.
- Compatible Web (pas de threads managés).

## Décision

Implémenter un solveur **XPBD** (Extended Position-Based Dynamics) à contraintes
de distance, avec :

- intégration en sous-pas fixes (1–2 kHz), rendu variable ;
- itérations de contraintes bornées (8–16) ;
- déformation plastique au-delà d'un seuil de yield ;
- rupture de beams au-delà d'un seuil de break ;
- contacts nodes ↔ sol/statique avec friction ;
- suspension et pneus appliqués aux nodes de roue ;
- déformation du mesh par skinning vers les nodes, mise à jour à 30–60 Hz.

### Paramètres de départ

| Paramètre | Valeur |
|---|---|
| Pas de frame | 1/60 s |
| Sous-pas | 8–16 (≈ 1–2 kHz) |
| Itérations | 8–16 |
| Compliance | 0 (structure) à 1e-4 (suspension) |
| Damping global | 0,01–0,1 |
| Yield strain | 0,5–2 % selon la pièce |
| Break strain | 5–20 % selon la pièce |
| Gravité | −9,81 m/s² |
| Friction sol | 0,8–1,0 asphalte |

### Structure du code

```
Assets/_Project/Code/Simulation/
  SoftBody/SoftBodyNode.cs
  SoftBody/SoftBodyBeam.cs
  SoftBody/SoftBodyWorld.cs
  SoftBody/SoftBodyBuilder.cs
  Vehicle/...            (plus tard)
```

Aucune référence à `UnityEngine`. Les maths sont des `float3`/`quaternion`
simples ou `Unity.Mathematics` isolé derrière une interface.

## Critères go/no-go (fin du spike, 1 semaine)

1. Un cube de 200 nodes / 1 000 beams tombe, se déforme et reste stable.
2. **10 000 pas** sans NaN, sans explosion, sans dérive incontrôlée.
3. Coût **< 2 ms/frame** pour ce cube sur la machine de dev (Burst activé).
4. Un crash à 50 km/h produit une déformation visible et plausible.
5. Le solveur reste stable avec 4 roues et une suspension simple.
6. Tests EditMode verts (distance, yield, break, stabilité).

Si un critère échoue :

- réduire le nombre de nodes/beams et la fréquence ;
- ajuster compliance/damping ;
- sinon, basculer sur le **fallback rigide** (châssis Rigidbody + pneus raycast)
  et conserver la déformation visuelle.

## Alternatives

- **PhysX/Bullet soft body** : peu adapté aux structures type véhicule, contrôle
  limité sur la plasticité et la rupture.
- **Verlet classique** : plus simple mais moins stable pour les raideurs élevées.
- **Rigid body + dégâts visuels** : moins risqué, mais perd le différenciateur.

## Conséquences

### Positives
- Contrôle total de la déformation, de la rupture et des contacts.
- Code portable, testable hors scène.
- Base pour les véhicules, props destructibles et débris.

### Négatives
- Réglage long et sensible (stabilité, masses, raideurs).
- Nécessite Burst/Jobs pour tenir le budget.
- Les contacts roue/sol restent un point délicat.

## Plan du spike

| Jour | Tâche |
|---|---|
| 1 | Structs, intégration, contraintes de distance, test 2 nodes |
| 2 | Cube, gravité, contact sol, damping |
| 3 | Yield, rupture, tests de stabilité |
| 4 | Suspension + 4 roues, mesure de perf |
| 5 | Crash test, réglage, rapport go/no-go |

## Références

- XPBD : Müller et al., *Small Steps in Physics Simulation* (2019).
- Physique BeamNG : <https://www.beamng.com/game/about/physics/>
