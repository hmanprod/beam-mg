# beam-mg

Sandbox de conduite et de crash inspiré de BeamNG.drive, ancré à Madagascar.
Le cœur du jeu est la **physique soft-body** : les véhicules se déforment, se
cassent et perdent des pièces.

## Statut

**P0–P3 — hygiène, pièces 2A/2B/2C, conduite réaliste (P2), couche produit P3.**
Projet Unity 6.7 (URP 17.7,
Input System 6.7) avec solveur soft-body XPBD : 200 nodes / 1 312 beams à
**1,76 ms/frame** (Burst). Véhicule prototype (75 nodes, 4 suspensions raycast)
qui roule, accélère, freine et tourne. Intégration locale de la Mistral
(148 nodes, 783 beams, traction avant, modèle OBJ) : **boîte automatique
5 rapports + marche arrière** (ratios JBeam 5M 3,58–0,81, R 3,15 + finale
4,11) avec trois modes **automatique / semi-automatique / manuelle** (passages
`E/Q`, marche arrière `Q`/`E` à l'arrêt, embrayage `Maj`, mode `T`), moteur à
courbe de couple JBeam, différentiel ouvert ou **LSD** (vitesse / couple /
précharge), 0–100 km/h en ~10 s, arrêt complet au frein. Modèle pneu **Pacejka
compact** (forces pures + glissement combiné + sensibilité à la charge +
carrossage + **adhérence et roulement par surface** : asphalte 1,0 / gravier
0,72 / terre 0,62 / humide 0,55), ABS et contrôle de traction simplifiés. Suspension à
**amortissement compression/détente séparé (vitesse verticale projetée sur la
normale du sol : plus de rebonds/roues levées à haute vitesse), barre anti-roulis, carrossage/toe,
Ackermann et répartition de freinage**.
Scène `Assets/_Project/Scenes/TestMap.unity` : WASD ou manette, **Espace = frein
à main**, **C = caméra libre autour de la voiture** (souris pour pivoter,
défilement à deux doigts / molette pour zoomer, C à nouveau pour revenir),
R = reset (répare aussi la voiture), **M = mute audio**. Boîte : **T = Auto / Semi / Manu**,
**E/Q = monter/descendre** un rapport (et **Q/E à l'arrêt = marche arrière /
1re**), **Maj = embrayage** (en manuelle : calage possible, redémarrage
embrayage + gaz). Audio : **synthèse temps réel du moteur** (fréquence de tir, charge,
rupteur, passages de rapport, embrayage) + grincement de pneus procédural,
**bruit de roulement par surface** (asphalte / gravier / terre / humide),
**vent**, **impact de crash** et **craquement de beams**.
Murs, rampes et barrières sont collisionnables via `SoftBodyBox` ; les poteaux,
piles de pneus et cônes via `SoftBodyCylinder` ; les maillages statiques via
`SoftBodyMeshCollider` (grille de triangles, façon Rigs of Rods). Contacts avec
friction de Coulomb et restitution. Les ruptures de beams émettent un événement
`BeamBroken` (compteurs par pas) pour la destruction et l'audio. Les beams
JBeam cassent selon `Strength / (Spring × longueur)` ; **seuls les beams
proches d'un node réellement en contact** (mur, obstacle, sol ou autre véhicule
à ≥ 4,5 m/s, ou ≥ 7 m/s verticalement sur le sol) **peuvent se déformer ou
casser** : frein à main prolongé de 45 à 200 km/h,
spin à 48 ou 200 km/h, slalom à 144 km/h ou accélération jusqu'à 200 km/h ne
déforment rien (0 beam) ; **quand une pièce perd la moitié de ses attaches,
les dernières cèdent** et ses vertices sont retirés du skin principal,
triangles de liaison masqués (crash frontal ≥ 100 km/h : détachement du bloc
avant, 1 pièce / 1 276 vertices).
Une seconde voiture est garée sur la carte ; les **collisions
véhicule-véhicule** sont résolues node/sphère contre node/sphère
(`SoftBodyWorldCollision`, restitution + friction) avec **dégâts locaux
directs** (écrasement des beams autour du contact + rupture des plus faibles
selon la vitesse d'approche, une seule fois par session de contact) :
35 km/h → 0 beam cassé, 54 km/h → ~4 par voiture, 90 km/h → ~14.
La simulation tourne en pas fixe 1/60 dans le contrôleur ; **le rendu est
interpolé entre le pas précédent et le pas courant** (nodes, caisse, roues,
pose rigide), donc pas de saccade à haute vitesse même si le framerate varie
ou n'est pas un multiple de 60 (vérifié : vitesse rendue fluide à 35–50 FPS).
Le HUD affiche
**rapport, tr/min, embrayage**, **FPS, temps de frame, temps physique et temps
visuel**, ainsi que l'état des **dégâts** (beams cassés / déformés, %) et le
**dernier choc** (origine mur/obstacle, sol ou véhicule, vitesse, position x/z)
pour distinguer un vrai impact d'une déformation spontanée ; `R` répare. **Déformation structurelle visible** : les beams de carrosserie sont plus ductiles (`BodyBreakStrainScale = 0,5`, limite élastique 2,5 %, `PlasticCreep = 0,18`) que les attaches de pièces (`BreakStrainScale = 0,2`) : la tôle se plie et plastifie avant de casser — à 30 km/h contre un mur : 16 beams cassés / 221 déformés (28,9 % max) ; à 58 km/h : 49 cassés / 426 déformés (41,8 % max), capot et face avant visiblement enfoncés (capture `docs/captures/mistral-crash-deformation.png`).
**Contacts véhicule-véhicule continus** : `VehicleContactSolver` (un par paire de véhicules, `VehicleCollisionManager`) fait une phase large **sweep-and-prune** sur les AABB balayées (position précédente → courante) puis une phase étroite sphère/sphère **discrète ou balayée (CCD)** : un node rapide qui traverserait une carrosserie entre deux frames est arrêté à la frontière de contact, avec impulsion normale/tangentielle, restitution, friction et dégâts localisés (mêmes règles une session par contact, beam faible cassé + dent). Les positions précédentes sont mémorisées par paire et réinitialisées si le véhicule est téléporté (reset). Tests `VehicleCollisionTests` : non-tunneling à 90 m/s, broad-phase (≤ 2 paires testées sur ~3 700), dégâts balayés.
**Pièces 2B** : 21 pièces (pare-chocs, capot, malle, portes, ailes, rétroviseurs, optiques, échappement, vitres) ont leurs propres nodes/beams JBeam fusionnés dans la physique (343 nodes / 2 023 beams) et des attaches cassables ; à 50 % d'attaches rompues la pièce se détache, les vitres/optiques se brisent et disparaissent. Le mute est global (`GameAudio`) et survit aux changements de carte.
**Pièces 2C** : une roue ne s'arrache que sur un impact localisé réel (mur ≥ 12 m/s, sol ≥ 22 m/s) ; elle devient un débris balistique visible (gravité, rebond, disparition après 20 s) puis `R` la restaure. **Ouvrants sur charnière** : une paire d'attaches d'axe est désignée au chargement pour chaque porte, capot et malle (arête la plus éloignée du centroïde des attaches) et protégée des petits chocs ; au seuil de 50 % d'attaches rompues, la pièce reste suspendue à ses deux axes et à une butée fragilisée au lieu de s'envoler, la butée cède à l'ouverture et un axe cassé la détache complètement (`· n ouvrante(s)` au HUD, `R` répare et redésigne l'axe). **Ouverture interactive** : `O` (ou bouton X manette) ouvre puis referme les ouvrants pilotables autour de leur axe, avec limites par catégorie (portes 65°, capot 50°, malle 70°, vitesse 2,4 rad/s), sans aucun dégât ; rétroviseurs solidaires des portes, attaches restaurées à la fermeture, `R` referme et redésigne l'axe, HUD `· n ouvert(s)` ; un ouvrant endommagé ou pendant après crash reste non pilotable. **Vitres et optiques** : une vitre brisée (premier beam fragile rompu) masque son sous-objet et projette 8–20 éclats de verre balistiques (losanges teintés qui rebondissent puis disparaissent, nettoyés au Reset) ; un optique détaché ou brisé éteint son émission (matériau cassé propre au sous-objet, l'autre côté reste allumé), `R` rallume et restaure le tout. **Sous-pièces de roue séparées** : pneu, jante 5 branches, disque et étrier sont quatre sous-objets distincts (OBJ originaux générés par `tools/blender/generate_wheel_parts.py`, headless reproductible) ; pneu/jante/disque tournent avec la roue, l'étrier reste fixe dans le repère du moyeu. Sur les mêmes impacts localisés, le disque (mur ≥ 10 m/s, sol ≥ 18 m/s) puis la roue (12 / 22) puis l'étrier (16 / 26) se détachent séparément en débris balistiques (`BrakeDiscDebris`, `WheelDebris`, `CaliperDebris`) ; `R` restaure l'ensemble. **Passe art** : 16 textures PBR originales (peinture bleu rally avec paillettes/vernis, pneu avec bande de roulement et flancs, jante aluminium brossé, disque acier usiné, étrier rouge, tissu intérieur) générées par `tools/blender/generate_surface_textures.py` (Blender headless, aucune image tierce) et importées en URP (normales en NormalMap, masques métal/rugosité en linéaire). Les sous-parties de roue portent leurs UV et ces textures ; pour le modèle Mistral, des UV planaires par sous-objet sont générées au chargement quand l'OBJ local n'en a pas, et `ToUrpMaterial` applique les textures originales par famille tout en recopiant d'éventuelles textures source ; un cache par matériau source partage les instances URP entre sous-objets (**17 matériaux uniques pour 59 slots** sur la Mistral au lieu d'une allocation par slot). Les feux arrière restent émissifs et s'intensifient au freinage (capture `docs/captures/art-2c-mistral-textures.png`).
**Conduite P2** : traînée aérodynamique 0,5·ρ·Cd·S·v² et appui avant/arrière (Mistral : Cd 0,32, S 2,1 m², Clz 0,05/0,10), couple de réaction moteur sur le châssis, relaxation transitoire du pneu (0,35 m), sous-pas proportionnels au pas de temps, extinction de la force latérale sous 0,8 m/s (la Mistral ne tremble plus au repos). **Audio pneu** : le crissement ne se déclenche qu'au-delà du pic d'adhérence (`TireSlipAudio`, dérive > `max(0,16 rad, 1,4 × pic)`), avec hystérésis naturelle par le glissement relaxé, seuil de patinage longitudinal 0,25, coupure sous 1,5 m/s et atténuation par surface ; la boucle `CreateScreechClip` est un bruit filtré dans trois résonances 640–1620 Hz avec flutter irrégulier (fini le buzzer tonal) et le volume max est réduit à 0,26. La hauteur (`TireSlipAudio.ScreechPitch`) monte légèrement avec la vitesse, surtout frein/frein à main tiré (pitch ≈ 0,82–1,14). **Maintien à l'arrêt** : sans gaz ni frein, la boîte automatique ne fait plus ramper la voiture ; sous 0,8 m/s un frein/freinage automatique la maintient immobile (relâché dès qu'on accélère). **Centre de masse et transferts de charge** : `CenterOfMass` est le barycentre massique du composant principal connecté (BFS sur les beams non cassés, les pièces détachées en sont exclues), `ActiveMass` et la charge nominale des pneus sont recalculées après détachement. Le couple `(contact sol − ancrage) × force pneu` est réinjecté en forces verticales pures sur les ancrages (transfert de charge physique : freinage → avant ~4 670 → 7 100 N / arrière ~5 000 → 2 300 N ; virage droite → extérieur gauche ~7 170 N vs intérieur ~2 230 N). Braquage maximal Mistral porté à **0,56 rad** (~32°) pour réduire la sensation de manque de braquage.
**Validation chiffrée P2** (`DrivingStandardsTests`, sur le prototype) : skidpad ISO 4138 à braquage constant 0,16 — le rayon passe de **27,2 m à 10 m/s** à **51,2 m à 22 m/s** (gradient de sous-virage positif, accélération latérale jusqu'à **8,8 m/s²**, roulis contenu) ; step steer ISO 7401 à 16 m/s (braquage 0,20) — yaw établi **0,67 rad/s**, temps de réponse t90 **~0,53 s**, dépassement **~15 %** ; double changement de voie inspiré ISO 3888-1 à 18 m/s (suivi de voie bouclé, déport cible 3,5 m) — déport max **3,8 m**, retour dans la voie à **-0,11 m**, cap final **~0,00 rad**, vitesse min 16,6 m/s. Les chiffres sont journalisés par les tests.
**Couche produit P3** : `GameDirector` persistant (pause `Échap` + menu IMGUI : volume, mute, défi, reset, quitter), défis chronométrés `F2` (0–100 km/h en secondes, 100–0 km/h en mètres) avec records, `F3` reset, réglages et records dans `settings.json` (`persistentDataPath`), chargement asynchrone des cartes avec overlay « Chargement… » et barre de progression. **AudioMixer** : `BeamMGAudioMixer.mixer` (groupes `Master` → `Engine` et `SFX`, paramètres exposés `MasterVolume`, `EngineVolume`, `SFXVolume`) route le moteur (`EngineSynth`) sur `Engine` et pneus/roulement/vent/crash/beams sur `SFX` ; le menu pause règle les trois volumes, `M` coupe le maître sans écraser les canaux, et `settings.json` persiste `MasterVolume`, `EngineVolume`, `SfxVolume` et `Muted`.
154 tests EditMode + 26 PlayMode verts. Le lab BeamNG local n'est pas versionné
(ADR 0005) ; sans lui, le jeu retombe sur le prototype.
Captures : [`docs/captures/`](docs/captures) (crash 2B avec pièces détachées, crash 2C avec roues arrachées, capot sur charnière, ouvrants ouverts, roue/détail pneu-jante-disque-étrier, rendu textures originales, feux de freinage, menu pause).
Les roues visuelles (pneu, jante, disque, étrier) sont centrées sur leur **node d'ancrage** (elles suivent la déformation
du passage de roue en cas de choc). Le mesh Mistral (**53 sous-objets skinnés séparément**, pièce par pièce — modèle local complété avec la vitre de malle, le lettrage/badge, les baguettes latérales, les bavettes arrière, l'essuie-glace, le volant et les pare-soleil, et **sens des faces corrigé** pour que la carrosserie extérieure des portières/quarter panels et les vitres soient visibles de l'extérieur) est skinné sur les nodes
dans le repère rigide de la caisse (rotation/translation exactes, seule la
déformation soft-body déforme le mesh : plus de caisse « chiffonnée » après un
frein à main ou un tête-à-queue) ; le mesh est recentré horizontalement comme
les nodes (moyenne source JBeam) pour que les passages de roue coïncident avec
les roues ;
(déformation de caisse).
MCP officiel Unity CLI connecté à OpenCode (`capture_game_view`,
`runtime_simulate_key`, `test_run`).

## Documentation

- [`AGENTS.md`](AGENTS.md) — mémoire projet, conventions et règles pour les agents.
- [`docs/ETUDE.md`](docs/ETUDE.md) — concept BeamNG, faisabilité technique,
  stratégie d'import des maps.
- [`docs/BEAMNG-RESOURCES.md`](docs/BEAMNG-RESOURCES.md) — outils et ressources
  BeamNG réutilisables (MapNG, JBeam Studio, etc.).
- [`docs/AGENT-TOOLING.md`](docs/AGENT-TOOLING.md) — harness de scénarios,
  télémétrie, captures et Unity CLI/MCP.
- [`docs/REFERENCES.md`](docs/REFERENCES.md) — sources VDrift/RoR étudiées
  (clean-room, sans copie de code GPL).
- [`docs/CREDITS.md`](docs/CREDITS.md) — attributions et licences.
- [`docs/maps/test-map.md`](docs/maps/test-map.md) — spécification de la map de test.
- [`docs/adr/`](docs/adr/) — décisions d'architecture.

## Décisions verrouillées

| Sujet | Choix |
|---|---|
| Vision | Sandbox crash + freeroam à Madagascar |
| Plateformes | Desktop d'abord, mobile ensuite, web en démo (tertiaire) |
| Moteur | Unity 6 LTS + URP |
| Physique | Solveur soft-body custom (XPBD) en C# + Burst |
| Maps | OSM + DEM en base, partenariats avec les auteurs de mods malgaches |
| Véhicules | Modèles originaux ou licences explicites ; mods BeamNG bien notés = référence, pas d'import direct |

## Stack prévue

Unity 6.7 LTS · URP 17.7 · Input System 6.7 · Burst 2.0 · Cinemachine · Splines · Addressables ·
Burst/Collections/Mathematics · Blender · OpenStreetMap + DEM ·
WebGPU/WebGL2 (démo web).

## Démarrage

Prérequis : Unity **6.7 LTS** (6000.7), Git, Git LFS.

```bash
git lfs install
# Ouvrir la racine du dépôt dans Unity Hub (Unity 6.7)
```

Le projet est initialisé avec URP 17.7 et Input System 6.7. Les assembly
definitions de `Assets/_Project/Code/` sont en place. Pour jouer le greybox :
ouvrir `Assets/_Project/Scenes/TestMap.unity`, lancer Play, puis WASD/manette
(R = reset).

## Structure

```
Assets/_Project/     # contenu maison
├─ Art/              # modèles, textures, matériaux
├─ Audio/
├─ Code/
│  ├─ Simulation/    # solveur, physique — aucun using UnityEngine
│  ├─ Runtime/       # adaptateurs Unity
│  ├─ Gameplay/      # modes de jeu, scénarios, UI
│  ├─ Editor/        # outils
│  └─ Tests/
├─ Data/             # ScriptableObjects, JSON
├─ Scenes/
└─ Settings/         # URP, quality, input

Packages/            # manifeste Unity (URP, Input System)
ProjectSettings/     # version éditeur, player settings
docs/                # étude, ADR, crédits, maps
```

## Licence

**Propriétaire (tous droits réservés)** — voir [`LICENSE`](LICENSE). Aucun droit
d'utilisation, de modification ou de redistribution n'est accordé sans
autorisation écrite préalable. Les assets tiers (OSM, DEM, packs) conservent
leurs licences respectives — voir [`docs/CREDITS.md`](docs/CREDITS.md).
