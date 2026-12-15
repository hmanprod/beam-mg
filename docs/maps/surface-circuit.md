# Map de test — « Surface Circuit » (Palmela dérivé)

> Circuit fermé léger pour tester les surfaces (asphalte, humide, gravier, terre,
> split-µ) en roulant, sans toucher à la physique du véhicule ni à TestMap.
> Statut : scène générée, tests EditMode/PlayMode verts, bascule TestMap ⇄ Pamela
> opérationnelle (F1 ou portail).
> Dernière mise à jour : 2026-12-15

## 1. Objectif

Tester les **quatre surfaces** dans un même tour, en séquence, avec un tracé
open-source léger au lieu des bandes statiques de TestMap :

- adhérence latérale en virage (l'ordre attendu suit 1/µ) ;
- freinage / traction sur les lignes droites de chaque secteur ;
- résistance au roulement (coast-down) par surface ;
- **split-µ** : adhérence asymétrique gauche/droite sur la dernière ligne droite ;
- écoute et bascule des sons de roulement aux frontières de secteur ;
- hors-piste réellement pénalisant (Terre, µ 0,62, roulement ×2,0) au lieu de
  l'Asphalte par défaut.

La map est **plate** (pas de dénivelé, pas de bosses) : seule la variable
« surface » est isolée. TestMap reste le banc d'essai du crash lab, des rampes et
de la piste ; ce circuit le complète.

## 2. Source et licence

| Élément | Détail |
|---|---|
| Fichier source | `palmela.xml` — dépôt [`JosePedroDias/torcs-track-editor`](https://github.com/JosePedroDias/torcs-track-editor), `tracks/palmela.xml` |
| Format | TORCS : segments texte `str` / `lft` / `rgt` (`lg`, `arc`, `radius`, `end radius`), largeur déclarée 12 m, plat (`z = 0`) |
| Taille source | 11 541 octets, 58 segments (26 droites, 32 virages dont 9 à rayon variable) |
| Licence | Le dépôt source ne déclare **aucune licence explicite** (auteur du fichier : « todo author »). |
| Conséquence | Le XML **n'est pas versionné** : il vit dans `Reference/torcs-track-editor/tracks/` (lab local gitignoré, ADR 0005). Seuls notre convertisseur et le tracé **redessiné** (centre-ligne recalculée, coordonnées transformées) sont versionnés. Crédit dans `docs/CREDITS.md`. À clarifier avant une diffusion publique large. |

## 3. Conversion (`Scale ×2`)

- **Échelle ×2** : tour de `2 844,0 m`, emprise `357,1 × 585,9 m`, tient dans le
  sol ocre de `700 × 700 m` (marge ≥ 57 m). Largeur de piste conservée : `12 m`.
- **Orientation** : la première droite (départ) est alignée cap **+Z** (le
  véhicule ne sait pas encore apparaître tourné ; `Spawn.YawDeg = 0`). Une fois
  les virages, le tracé revient au point de départ avec le même cap.
- **Fermeture** : l'intégration TORCS brute (rayon linéaire en fonction de
  l'angle) donne un cap final de 361,00° et une dérive de 7,76 m. Le convertisseur
  retire l'erreur de cap (1,00°) et le résidu de position (10,07 m) **dans les
  virages uniquement**, en fraction de leur longueur cumulée : les droites sont
  translatées en bloc et restent parfaitement rectilignes, ce qui permet de les
  représenter par une seule zone OBB exacte. Fermeture finale : 0,000 m / 0,000°.
- **Pas de rendu** : 2° dans les virages, 4 m (unités TORCS) dans les droites
  → 1 260 points de rubans.

## 4. Surfaces : secteurs et split-µ

Les surfaces sont attribuées par **segment TORCS entier** (d'après le milieu du
segment sur le tour), de sorte que chaque frontière tombe sur un joint de segments.
Les quatre secteurs font environ un quart du tour chacun :

| Ordre | Surface | Index `SurfaceType` | µ | Roulement | Début | Longueur | Part | Plus longues droites (m) |
|---|---|---|---|---|---|---|---|---|
| 0 | Asphalte | 0 | 1,00 | ×1,00 | 0,0 m | 726,3 m | 25,5 % | 106 (départ), 64, 32, 28 |
| 1 | Humide | 3 | 0,55 | ×1,25 | 726,3 m | 700,4 m | 24,6 % | 114, 50, 48, 32 |
| 2 | Gravier | 1 | 0,72 | ×2,40 | 1 426,7 m | 694,9 m | 24,4 % | 84, 56, 44, 40 |
| 3 | Terre | 2 | 0,62 | ×2,00 | 2 121,6 m | 722,5 m | 25,4 % | 124 (split), 106, 48, 46 |

Traînée de **labourage** (ploughing, façon table de surfaces Skidpad) ajoutée en plus de µ/roulement : 0 sur Asphalte, 0,02 (Humide), 0,55 (Gravier), 0,9 (Terre) N/(m/s)² par roue — force quadratique opposée au déplacement, appliquée dans `SurfaceSample.Ploughing` / `SurfaceZone.PloughingFor`. Elle raccourcit nettement le roulage libre sur les secteurs loose.

⚠ Les index `Surface` du JSON sont ceux de l'enum C# `BeamMG.Runtime.Vehicle.SurfaceType` :
`Asphalt = 0`, `Gravel = 1`, `Dirt = 2`, `Wet = 3` (et non l'ordre des secteurs).

**Split-µ** — la plus longue droite du secteur Terre est le **dernier segment**
(124,0 m, de 2 720,0 m à 2 844,0 m, juste avant la ligne de départ, cap 0°) :

| Zone | Centre (X, Z) | Yaw | Longueur | Largeur | Surface |
|---|---|---|---|---|---|
| Gauche (conducteur) | (−181,557 ; −142,369) | 0° | 124,0 m | 6,0 m | Asphalte (µ 1,00) |
| Droite | (−175,557 ; −142,369) | 0° | 124,0 m | 6,0 m | Terre (µ 0,62, roulement ×2,0) |

Le ruban visuel est coupé en deux demi-rubans de 6 m (motifs identiques aux
matériaux asphalte / terre) : on voit où sont les roues. En fin de tour, le split
débouche directement sur la ligne de départ, qui marque le retour à l'Asphalte.

**Spawn** : `(−178,557 ; −65,369)`, yaw `0°`, à 15 m après la ligne de départ
(`(−178,557 ; −80,369)`). Les valeurs de repère et les 7 sondes sont dans le JSON
(`Spawn`, `StartLine`, `SplitMu`, `Probes`).

## 5. Comment la physique voit la map (aucune modification de Simulation)

- **`SurfaceZone.Contains`** (`Runtime/Vehicle/SurfaceZone.cs`) passe en repère
  local : `localX = dx·cos(yaw) − dz·sin(yaw)`, `localZ = dx·sin(yaw) + dz·cos(yaw)`,
  test `|localX| ≤ Size.x/2 && |localZ| ≤ Size.z/2` (hauteur ignorée). Pour
  `yaw = 0`, comportement strictement identique à l'ancien test AABB ; les tests
  existants restent valides, un test de zone tournée a été ajouté.
- **Ordre = priorité** : `SurfaceZone.Resolve` renvoie la première zone qui
  contient le point. Les zones sont créées dans l'ordre du JSON (celui du
  parcours), puis le bootstrap ajoute **en dernier** `Zone_OffTrack_Dirt`
  (`700 × 700 m`, Terre) : toute zone de piste gagne sur le hors-piste, et un
  point du sol hors de la piste retombe sur la Terre. ⚠ Ne jamais créer la zone
  hors-piste avant les zones de piste ni réordonner `Zones`.
- **Génération des zones** (584 au total) :
  - droite : **1 zone** OBB (`12 m × longueur`), qui reste exactement alignée sur
    la chaussée grâce à la fermeture par les virages (25 zones de largeur 12 m) ;
  - virage : sous-arcs de **4° max** (557 zones de largeur `12,3 m`), longueur
    `(R + 6 m) × Δφ` pour couvrir le bord extérieur ; la marge latérale de 0,3 m
    couvre la corde du bord intérieur ;
  - split-µ : **2 zones** de `6 m × 124 m` (largeur totale 6 m chacune).
  - Résolution par roue : `SoftBodyVehicle.SurfaceQuery` → `SurfaceZone.Sample`
    (µ multiplie le pic Pacejka, le roulement est multiplié) ; le split-µ
    fonctionne donc roue par roue, sans code spécifique.
- **Visuel = physique** : les rubans (`SurfaceCircuitMeshBuilder`, mesh sans
  collider) portent le matériau de leur surface (bitume gris, bleu-nuit humide,
  gravier, latérite) et sont construits sur la même centre-ligne que les zones.
  Le sol ocre (700 × 700 m) matérialise le hors-piste Terre. La ligne de départ
  est un simple cube blanc plat, sans collider.
- **Sol physique** : plan infini `y = 0` du solveur (`SoftBodyWorld`), aucune
  boîte ni mesh collisionnable sur ce circuit : rien ne perturbe le support des
  roues, aucune déformation possible sur cette map.

## 6. Fichiers et régénération

| Fichier | Rôle |
|---|---|
| `tools/track-conversion/convert_torcs_palmela.py` | Convertisseur autonome (Python 3, sans dépendance) : TORCS → JSON + vérifications hors Unity. |
| `Assets/_Project/Data/SurfaceCircuit/palmela-derived.json` | Données versionnées du tracé (source, secteurs, zones, rubans, sondes). |
| `Assets/_Project/Code/Runtime/SurfaceCircuit/SurfaceCircuitData.cs` | DTOs JsonUtility (PascalCase = clés JSON). |
| `Assets/_Project/Code/Runtime/SurfaceCircuit/SurfaceCircuitMeshBuilder.cs` | Génération des rubans visuels (sans collider). |
| `Assets/_Project/Code/Runtime/SurfaceCircuit/SurfaceCircuitBootstrap.cs` | Construit sol, rubans, ligne de départ, zones (piste puis hors-piste), véhicule, caméra, soleil. |
| `Assets/_Project/Code/Runtime/Maps/MapHub.cs` | Bascule entre maps : `F1` ou portail → charge l'autre scène ; bandeau HUD et libellé du portail. |
| `Assets/_Project/Code/Runtime/Maps/MapPortal.cs` | Portail visuel (deux piliers + linteau, sans collider) et test de proximité XZ. |
| `Assets/_Project/Code/Editor/SurfaceCircuitSceneBuilder.cs` | Menu `beam-mg/Build Surface Circuit Scene` : crée `Scenes/SurfaceCircuit.unity` (bootstrap + `MapHub`) et l'ajoute aux build settings (sans écraser TestMap). |
| `Assets/_Project/Scenes/SurfaceCircuit.unity` | Scène générée par le menu ci-dessus (versionnée). |
| `Assets/_Project/Code/Tests/SurfaceCircuit/SurfaceCircuitDataTests.cs` | EditMode : structure du JSON, sondes, split-µ, rubans, spawn. |
| `Assets/_Project/Code/Tests/PlayMode/SurfaceCircuitPlayModeTests.cs` | PlayMode : charge la scène, résout les sondes par les `SurfaceZone` réelles, vérifie le spawn. |
| `Assets/_Project/Code/Tests/PlayMode/MapHubPlayModeTests.cs` | PlayMode : `Travel()` dans les deux sens TestMap ⇄ SurfaceCircuit, présence du hub et du portail. |
| `Assets/_Project/Code/Tests/Vehicle/SurfaceTests.cs` | Ajout : zone tournée 90° (OBB) ; tests existants inchangés. |

### Régénérer les données (hors Unity)

```bash
# Source non versionnée (une fois) :
mkdir -p Reference/torcs-track-editor/tracks
curl -fsSL -o Reference/torcs-track-editor/tracks/palmela.xml \
  https://raw.githubusercontent.com/JosePedroDias/torcs-track-editor/master/tracks/palmela.xml

# Conversion + vérifications + écriture du JSON :
python3 tools/track-conversion/convert_torcs_palmela.py
```

### Générer la scène (Unity)

Ouvrir le projet, puis menu **`beam-mg/Build Surface Circuit Scene`**.
Le builder crée `Assets/_Project/Scenes/SurfaceCircuit.unity` (racine
`SurfaceCircuit` + `SurfaceCircuitBootstrap`, `TrackData` assigné) et **ajoute**
la scène aux build settings — la scène `TestMap` existante n'est pas modifiée.

### Basculer entre TestMap et Pamela (`MapHub`)

Chaque scène de map embarque un GameObject `MapHub` (créé par son builder) :

| Scène | Portail (X, Z), yaw | Couleur | Destination |
|---|---|---|---|
| TestMap | `(10 ; -238)`, 90° — à ~16 m à droite du spawn `(0 ; -250)`, hors trajectoire | cyan | Surface Circuit (« Pamela ») |
| SurfaceCircuit | `(−168 ; −63)`, 90° — à ~11 m à droite du spawn `(−178,6 ; −65,4)`, hors piste | orange | TestMap |

- **`F1`** charge l'autre scène immédiatement.
- **Portail** : le franchir (centre du véhicule dans la porte : 8 m de large × ±2,5 m ; test de proximité XZ, car le véhicule soft-body n'a pas de Rigidbody et les triggers PhysX ne le voient pas) déclenche le même chargement. Le portail n'est armé qu'après 2 s (anti-rebond au chargement de scène).
- **Changement de scène** (`SceneManager.LoadScene`) : le véhicule réapparaît sain au spawn de la map d'accueil ; les `SurfaceZone` de la scène quittée se désenregistrent via `OnDisable` ; aucune fusion d'état entre les maps.
- **HUD** : bandeau en haut à droite `Carte : <nom> / [F1] Portail : <autre>` ; libellé `▼ <autre> (portail)` projeté au-dessus du portail quand il est dans le champ de la caméra.
- Les deux scènes sont dans les build settings ; si la scène cible manque, `MapHub` journalise un avertissement unique et ne fait rien.

## 7. Vérifications

Sortie du convertisseur (`python3 tools/track-conversion/convert_torcs_palmela.py`) :

```
fermeture brute   : cap +361.00 deg (erreur +1.000 deg), derive 7.76 m (avant correction)
correction lisse  : residu de position 10.07 m reparti dans les virages
longueur          : 2844.0 m (58 segments TORCS)
emprise           : 357.1 x 585.9 m (sol 700 x 700 m)
fermeture         : 0.000000 m, cap final 0.000000 deg
sondes valides    : 7/7
couverture piste  : 17071/17076 points exacts, 5 debord(s) de joint tolere(s) (<= 1.2 m), 0 echec(s)
hors-piste        : 5692/5692 points a +1,5 m du bord = Terre
debord de joint   : 0.04 m max (coin de zone de virage, surface voisine)
garde au sol      : 38.2 m entre troncons non adjacents
OK : circuit verifie hors Unity.
```

- **Couverture** : toute la largeur de la piste (6 décalages latéraux de −5,95 m
  à +5,95 m), tous les ~1 m du tour, résolue avec la réplique exacte de
  `SurfaceZone.Contains` (repère local yaw) et la règle « premier match, puis
  hors-piste Terre ». 17 071 points exacts ; 5 points à moins de 4 cm d'un joint
  de surface résolvent sur la surface voisine (débord de coin d'une zone de
  virage, tolérance de 1,2 m autour des joints).
- **Hors-piste** : 5 692 points à 1,5 m au-delà des bords → Terre.
### Vérifications dans Unity (2026-12-15)

- **Scènes générées** : `SurfaceCircuit.unity` (racine `SurfaceCircuit` + `MapHub`, `TrackData` assigné) et `TestMap.unity` régénérée (racine `TestMap` + `MapHub`) ; les deux sont dans les build settings, sans écrasement mutuel.
- **Tests EditMode** : **96/96** (`SurfaceCircuitDataTests` 5/5, `SurfaceTests` dont la zone tournée 90°, le reste inchangé).
- **Tests PlayMode** : **5/5** (`TestMapPlayModeTests` 2, `SurfaceCircuitPlayModeTests` 1, `MapHubPlayModeTests` 2 — `Travel()` dans les deux sens).
- **Play mode live, captures inspectées** :
  - SurfaceCircuit : spawn sur l'asphalte (4/4 roues au sol, centre y 0,58), **585 `SurfaceZone` actives** (584 + hors-piste, 0 nulle), sondes **7/7**, rubans colorés par surface, portail orange visible depuis le spawn avec son libellé ;
  - franchissement réel du portail → chargement de **TestMap** (véhicule + véhicule garé + 4 bandes de surface, 4/4 roues) ; portail cyan Pamela franchi → retour à **SurfaceCircuit** (spawn, 585 zones).
- **Bug corrigé au passage** : les index `Surface` du JSON s'appuyaient sur un ordre d'enum erroné (Asphalt/Wet/Gravel/Dirt). Les données sont désormais alignées sur `BeamMG.Runtime.Vehicle.SurfaceType` (`Asphalt = 0`, `Gravel = 1`, `Dirt = 2`, `Wet = 3`) : sans cela, le secteur « humide » roulait en gravier et le split-µ droit était humide au lieu de terre.
- **Console** : 0 erreur.

## 8. Protocole de test conseillé (conduite)

1. Générer la scène via le menu, ouvrir `SurfaceCircuit`, vérifier visuellement
   (Scene view / capture) que les rubans colorés coïncident avec le sol et que le
   spawn et la ligne de départ sont sur la première droite (Asphalte).
2. Lancer les tests : EditMode (`SurfaceCircuitDataTests` + `SurfaceTests`) puis
   PlayMode (`SurfaceCircuitPlayModeTests` + `TestMapPlayModeTests` inchangé).
3. Conduite (clavier/manette ou MCP) :
   - tour complet : la surface change 4 fois + split-µ ; comparer le ressenti et
     le bruit de roulement (asphalte → humide → gravier → terre) ;
   - freinages depuis la même vitesse sur les plus longues droites de chaque
     secteur (106 m asphalte au départ, 114 m humide, 84 m gravier, 106 m terre) :
     l'ordre des distances attendu suit 1/µ : asphalte < gravier < terre < humide ;
   - coast-down sur gravier (roulement ×2,4) vs asphalte ;
   - split-µ sur les 124 m finaux : freinage appuyé et accélération franche,
     comparer la trajectoire à un passage centré sur une surface unique ;
   - sortie volontaire hors piste : la voiture doit nettement ralentir et
     patiner plus tôt (Terre, µ 0,62), sans jamais tomber sous le sol.
4. Captures inspectées (règle AGENTS §11.8) avant toute conclusion ; ne pas
   déclarer « validé » sur le seul log des tests.

## 9. Limites connues

- **Plate** : pas de relief, pas de bosses, pas de rampes (isolé la surface) ;
  le support roue reste le plan `y = 0` du solveur.
- **Approximation OBB des virages** : sous-arcs de 4° ; léger débord de coin aux
  joints entre surfaces (mesuré ≤ 0,04 m ici) et largeur d'arc majorée de 0,3 m.
- **Ordre des zones** : la zone hors-piste est la dernière déclarée ; inverser
  l'ordre ou déplacer sa création casserait la priorité de la piste.
- **HUD véhicule** : la surface courante sous la première roue au sol est affichée (`Surface : <nom> · µ … · roulement ×…`) ; le bandeau `MapHub` affiche la carte et le portail.
- **Bascule** : changement de scène complet — le véhicule repart sain au spawn de la map d'accueil (pas de conservation des dégâts). Le raccourci `F1` appelle le même `Travel()` que les portails, validé par les tests ; il n'a pas été exercé par une vraie pression de touche dans cette passe.
- **Pas de tour automatique** : `VehicleScenarioRunner` ne gère qu'une entrée
  constante (pas de waypoints) ; le tour complet se fait à la main ou via MCP.
- **Source** : licence du dépôt TORCS d'origine non explicite ; XML source non
  versionné (voir §2 et `docs/CREDITS.md`). Aucun asset externe (textures,
  modèles, sons) n'est utilisé : primitives et couleurs unies uniquement.

## 10. Suite possible

- (Résolu) Surface courante + µ + roulement affichés dans le HUD du véhicule.
- Ajouter des zones de surface aux **bosses** ou irrégularités quand le support
  roue cessera d'être un plan (surface + relief isolés).
- Convertir d'autres tracés TORCS légers via le même script (paramètres `SCALE`,
  `WIDTH`, `SECTOR_SURFACES`, `SPLIT_ENABLED` en tête de fichier).
