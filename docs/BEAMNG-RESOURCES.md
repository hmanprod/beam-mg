# Ressources BeamNG réutilisables

> Recherche du 2026-12-12 : outils, formats, code open source et données
> communautaires autour de BeamNG.drive, avec ce qu'on peut réellement réutiliser
> pour beam-mg.

## 1. Résumé exécutif

Trois familles de ressources accélèrent le projet sans repartir de zéro :

1. **Maps** : [MapNG](https://github.com/nikkiluzader/mapng) (MIT) transforme
   OpenStreetMap + élévation en niveau BeamNG, et exporte aussi **GeoTIFF et
   GeoJSON**. C'est la plus grosse accélération : les algorithmes de terrain,
   routes, bâtiments, trottoirs, ponts et végétation sont déjà écrits.
2. **Véhicules** : [JBeam Studio](https://github.com/vohhu/jbeam-studio) (MIT),
   [JBeam.editor](https://github.com/JagaTheGhost/JBeam.editor) (MIT),
   [Blender-JBeam-Editor](https://github.com/BeamNG/Blender-JBeam-Editor) (MIT,
   officiel) et
   [vscode-jbeam-editor](https://github.com/BeamNG/vscode-jbeam-editor) (MIT,
   officiel) fournissent parseurs SJSON, édition de nodes/beams, parties/slots et
   export. On peut adapter leur pipeline à notre format JSON.
3. **Référence** : [Rigs of Rods](https://github.com/RigsOfRods/rigs-of-rods)
   (GPL-3.0) est un simulateur soft-body open source. **À étudier, pas à copier**
   dans un jeu non-GPL.

Les **assets** restent le point bloquant : modèles, textures, sons, JBeam et
niveaux BeamNG sont protégés. Les outils MIT ne changent pas cela.

## 2. Outils réutilisables

### 2.1 Maps

| Ressource | Licence | Ce qu'elle apporte | Usage recommandé |
|---|---|---|---|
| **MapNG** | MIT | OSM + élévation → terrain, routes, bâtiments, trottoirs, ponts, végétation, export GeoTIFF/GeoJSON | Générer les données d'Analakely, importer dans Unity |
| **BeamNGTerrainGenerator** | MIT | Générateur C#/.NET 8 de terrain BeamNG depuis DEM/OSM (GDAL, ProjNet) | Référence pour l'importeur terrain Unity |
| **EarthNG** | MIT | Streaming de maps monde réel en Lua (routes, bâtiments, trafic) | Étudier l'approche streaming/tuiles |
| **kn5port** | MIT | Conversion AC/Forza → BeamNG (parse KN5, terrains) | Référence technique ; **pas** un raccourci légal pour les maps AC |

**MapNG — points d'attention**

- Le code est MIT, mais un niveau généré peut contenir des **façades/toits
  BeamNG** et optionnellement de l'imagerie **Esri**. Pour beam-mg : n'utiliser
  que les données OSM/élévation et générer nos propres matériaux/assets.
- Sources de données : OSM (ODbL), ESA WorldCover (CC BY 4.0), Mapterhorn/USGS/
  Copernicus (licences propres), Esri (propriétaire, à éviter).
- Exporte un **heightmap 16 bits** (`assetExports.js`) et des données GeoJSON :
  exactement ce qu'il faut pour Unity Terrain + routes/bâtiments.

### 2.2 Véhicules et JBeam

| Ressource | Licence | Ce qu'elle apporte | Usage recommandé |
|---|---|---|---|
| **Blender-JBeam-Editor** (BeamNG) | MIT | Import/export JBeam, édition nodes/beams/triangles/quads | Base d'un exporteur Blender → notre JSON |
| **vscode-jbeam-editor** (BeamNG) | MIT | Parseur SJSON/JBeam, docs au survol, preview 3D | Référence de parseur et de validation |
| **JBeam Studio** | MIT | Parseur SJSON lossless, assembly `.pc`, slots, hydros, rails, export | Meilleure base pour un convertisseur JBeam → beam-mg |
| **JBeam.editor** | MIT | IDE complet : SJSON, expressions, suspension, DAE/DDS, powertrain | Porte d'entrée pour comprendre tout le format |
| **jbeam_edit** | BSD-3 | CLI de parsing/formatage JBeam | Normaliser des JBeam avant conversion |
| **BlenderBeamNGExport** | GPL-2.0 | Export JBeam depuis Blender | **Éviter** (copyleft) |
| **jbeam-flow** | NOASSERTION | Édition JBeam dans Blender | **Éviter** (licence floue) |

**Ce que JBeam nous apprend directement** :

- format **SJSON** : JSON + commentaires, virgules optionnelles, expressions
  `$variable` ;
- sections : `nodes`, `beams`, `triangles`/`quads`, `hydros`, `wheels`,
  `refNodes`, `slots`/`slots2`, `flexbodies`, `props` ;
- système **parties/slots** : une voiture est une configuration de pièces ;
- coordonnées : **Z-up**, `+X` gauche, `+Y` arrière, avant `−Y` ;
- unités SI (mètres, kg).

Conversion vers Unity (Y-up, `+Z` avant) :

```
(x, y, z)_BeamNG  →  (−x, z, −y)_Unity
```

### 2.3 Physique et validation

| Ressource | Licence | Usage |
|---|---|---|
| Docs BeamNG (JBeam, sections, coordonnées) | documentation publique | Référence de conception, pas de copie d'assets |
| **BeamNGpy** | MIT | API Python pour **BeamNG.tech** (licence séparée) |
| **impactgen** | MIT | Génération de scénarios de crash avec BeamNG.tech |
| **BeamNG_NCAP_Tests** | MIT | Scénarios de crash de référence |
| **Rigs of Rods** | GPL-3.0 | Étude du soft-body, véhicules `.truck` ; **pas** de copie |
| **Torque3D** (BeamNG) | MIT, archivé | Ancien moteur ; peu utile aujourd'hui |

BeamNGpy, impactgen et BNGLink exigent une **licence BeamNG.tech**. Ils peuvent
servir à produire des données de référence (crashs, télémétrie) si le budget le
permet, mais pas à livrer le jeu.

### 2.4 Textures, props, pipelines

| Ressource | Licence | Usage |
|---|---|---|
| **TextureHarvester** (BeamNG) | MIT | Photo → texture PBR tiling ; utile pour les surfaces malgaches (droits photo à gérer) |
| **prefab-exporter** (BeamNG) | MIT | Export de prefabs Blender → BeamNG ; à adapter pour nos props |
| **BNGLink** (BeamNG) | MIT | Streaming BeamNG.tech → Blender/Unreal ; nécessite BeamNG.tech |
| **Blender forest exporter** | non spécifiée | **Éviter** tant que la licence n'est pas claire |

## 3. Ce qu'on ne peut pas réutiliser

| Ressource | Statut | Raison |
|---|---|---|
| Modèles, textures, sons des véhicules officiels BeamNG | propriétaire | EULA ; les docs autorisent l'import pour modder, pas la redistribution |
| JBeam/levels officiels | propriétaire | données de jeu, pas couvertes par la bCDDL |
| Maps et véhicules communautaires | selon l'auteur | souvent « tous droits réservés », parfois NC/SA |
| Assets d'Assetto Corsa/ETS2/Forza/GTA | propriétaire | conversion interdite sans accord |
| Code **GPL** (Rigs of Rods, BlenderBeamNGExport) | copyleft | contaminerait notre code propriétaire |
| Imagerie Esri/Mapbox/Google | propriétaire | nécessite un contrat |
| Façades/toits BeamNG dans un export MapNG | propriétaire | utiliser nos propres assets |

**Exemple piège** : le dépôt `ProgUn1corn/qlourie_astral_r` est annoncé CC0,
mais son dossier véhicule contient une licence **CC BY-NC-SA 4.0** (assets issus
d'Automation). Un dépôt CC0 ne garantit pas que chaque sous-dossier l'est.

## 4. Pistes concrètes, par ordre de rentabilité

### Piste A — Convertisseur JBeam → beam-mg (1–2 semaines)

1. Prendre **JBeam Studio** (MIT) ou **JBeam.editor** (MIT) comme référence de
   parseur SJSON.
2. Écrire `tools/jbeam2json` (Python/Node) qui produit un JSON intermédiaire :
   nodes, beams, propriétés, parties.
3. Définir `vehicle.schema.json` (notre format) et un validateur.
4. Brancher l'export sur `SoftBodyBuilder` / `SoftBodyVehicle`.
5. Tester sur un JBeam de démonstration **légal** (notre propre cube, ou un
   fichier partenaire avec licence).

Gain : on hérite du modèle parties/slots et des conventions de nodes/beams, sans
réinventer le format.

### Piste B — MapNG → Unity (2–4 semaines)

1. Générer une zone d'Analakely dans MapNG Desktop.
2. Exporter **heightmap 16 bits + GeoJSON** (pas le niveau BeamNG complet).
3. Écrire un importeur Unity : terrain, routes, bâtiments, végétation.
4. Remplacer matériaux/façades par nos assets ; attribution OSM/WorldCover.
5. Réutiliser le kit de props du greybox actuel.

Gain : plusieurs mois de pipeline OSM/terrain/routes évités. À terme, on peut
aussi forker MapNG et ajouter un exporteur Unity natif.

### Piste C — Authoring véhicule dans Blender (1–2 semaines)

1. Adapter **Blender-JBeam-Editor** (MIT) ou **JBeam Studio** (MIT) pour exporter
   vers notre JSON au lieu de JBeam.
2. Définir la séparation des pièces (caisse, portes, suspensions, roues) et les
   zones de dégâts.
3. Valider sur un véhicule original ou sous licence partenaire.

### Piste D — Validation BeamNG.tech (optionnelle)

- Si une licence BeamNG.tech est disponible : BeamNGpy/impactgen pour générer
  des crashs de référence et comparer nos déformations.
- Sinon : continuer avec nos tests + vidéos de référence.

## 5. Décisions recommandées

- **Oui** : MapNG, JBeam Studio, JBeam.editor, Blender-JBeam-Editor,
  vscode-jbeam-editor, BeamNGTerrainGenerator, jbeam_edit, TextureHarvester.
- **Étude seulement** : Rigs of Rods (GPL), kn5port (légalité des maps),
  EarthNG (streaming).
- **Non** : assets BeamNG/AC/ETS2, code GPL, dépôts sans licence, imagerie Esri.
- **Toujours** : attribuer les outils MIT/BSD et les données OSM/WorldCover ;
  vérifier les licences **par dossier**, pas seulement à la racine du dépôt.

## 6. Sources

- MapNG : <https://github.com/nikkiluzader/mapng>
- BeamNGTerrainGenerator : <https://github.com/nikkiluzader/BeamNGTerrainGenerator>
- EarthNG : <https://github.com/Alezx311/earthng>
- kn5port : <https://github.com/romangarms/kn5port>
- Blender-JBeam-Editor : <https://github.com/BeamNG/Blender-JBeam-Editor>
- vscode-jbeam-editor : <https://github.com/BeamNG/vscode-jbeam-editor>
- JBeam Studio : <https://github.com/vohhu/jbeam-studio>
- JBeam.editor : <https://github.com/JagaTheGhost/JBeam.editor>
- jbeam_edit : <https://github.com/webdevred/jbeam_edit>
- BeamNGpy : <https://github.com/BeamNG/BeamNGpy>
- impactgen : <https://github.com/BeamNG/impactgen>
- TextureHarvester : <https://github.com/BeamNG/TextureHarvester>
- Rigs of Rods : <https://github.com/RigsOfRods/rigs-of-rods>
- Docs JBeam : <https://documentation.beamng.com/modding/vehicle/intro_jbeam/>
- Docs coordonnées : <https://documentation.beamng.com/modding/vehicle/coordinate_systems/>
- Docs sections : <https://documentation.beamng.com/modding/vehicle/sections/>
- Docs niveaux : <https://documentation.beamng.com/modding/levels/>
- Licence des mods BeamNG : <https://documentation.beamng.com/modding/programming/legal/>
- bCDDL : <https://beamng.com/bCDDL-1.1.txt>
