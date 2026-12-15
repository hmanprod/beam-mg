# Crédits et licences

Ce fichier doit être mis à jour à chaque ajout d'asset externe. Voir les règles
dans `AGENTS.md` §8.

## Données cartographiques

| Source | Usage | Licence | Attribution requise |
|---|---|---|---|
| OpenStreetMap | routes, bâtiments, usage du sol | ODbL 1.0 | « © les contributeurs d'OpenStreetMap » |
| _à compléter_ | DEM (Copernicus GLO-30 / SRTM) | à vérifier | à vérifier |

L'attribution OSM doit être visible dans le jeu (écran de crédits et/ou mention
sur la carte).

## Tracés de circuit (données dérivées)

| Tracé | Source | Licence | Usage dans beam-mg |
|---|---|---|---|
| Palmela (`palmela.xml`) | dépôt [`JosePedroDias/torcs-track-editor`](https://github.com/JosePedroDias/torcs-track-editor), format TORCS — auteur du fichier non renseigné (« todo author ») | **Aucune licence explicite** dans le dépôt source | Converti en centre-ligne redessinée (échelle ×2, coordonnées recalculées) pour la map `Surface Circuit` (`Assets/_Project/Data/SurfaceCircuit/palmela-derived.json`). Le XML source **n'est pas versionné** (`Reference/torcs-track-editor/`, lab local, ADR 0005). Crédit : TORCS / torcs-track-editor. À clarifier avant toute diffusion publique. |

Aucun autre asset de tracé n'est intégré : les autres maps sont des greybox
maison (primitives et matériaux internes, aucun asset externe).

## Assets commerciaux

| Asset | Auteur / vendeur | Licence | Facture |
|---|---|---|---|
| _aucun pour l'instant_ | | | |

## Mods partenaires

| Mod / map | Auteur | Accord | Portée | Fichier |
|---|---|---|---|---|
| _aucun pour l'instant_ | | | | `docs/legal/` |

## Véhicules

| Véhicule | Auteur | Licence | Sources | Accord |
|---|---|---|---|---|
| _aucun pour l'instant_ | | | | `docs/legal/` |

Aucun asset de véhicule BeamNG/Assetto Corsa n'est intégré sans licence explicite
et provenance vérifiée (voir `docs/adr/0003-vehicules-sourcing.md`).

## Références visuelles (non intégrées)

| Mod / véhicule | Auteur | Usage | Lien |
|---|---|---|---|
| _aucune pour l'instant_ | | | |

## Outils et bibliothèques

| Outil | Licence |
|---|---|
| Unity 6 LTS | licence Unity (gratuite sous le seuil de revenus) |
| Blender | GPL |
