# ADR 0005 — Lab de référence BeamNG local-only

- **Statut** : accepté pour la R&D, **pas** une licence de release
- **Date** : 2026-12-12
- **Décideurs** : équipe projet
- **Lié** : AGENTS.md §8, `docs/BEAMNG-RESOURCES.md`

## Contexte

Pour accélérer l'apprentissage du soft-body et du format JBeam, l'équipe veut
étudier des véhicules BeamNG complets (mesh, JBeam, Lua) et les faire tourner
localement dans beam-mg avant de contacter les auteurs.

Le dépôt `hmanprod/beam-mg` est **public**. Tout asset commité serait publié, ce
qui est incompatible avec les licences des mods.

## Décision

Créer un **lab local, non versionné** :

```
Reference/BeamNG/          # mods téléchargés, gitignoré
Assets/StreamingAssets/BeamNG/  # définitions extraites, gitignoré
Assets/Resources/BeamNG/   # mesh converti, gitignoré
```

Règles :

- Aucun mesh, JBeam, Lua, texture ou son BeamNG n'est commité.
- Les builds sont internes, non distribués, sans vidéo publique.
- Les outils d'analyse (JBeam Studio, JBeam.editor, parseurs MIT) servent à
  **extraire des paramètres**, pas à copier du code dans le jeu.
- La définition `mistral.json` et le mesh OBJ restent locaux.
- Le code générique (`VehicleDefinition`, loader, fallback) peut être public ;
  sans les fichiers locaux, le jeu retombe sur le prototype.
- Avant toute release : licence écrite des auteurs, ou remplacement par des
  assets originaux. Les contacts sont prévus plus tard, à la demande du projet.

## Conséquences

### Positives
- Apprentissage rapide sur un vrai véhicule (148 nodes, 783 beams, FWD).
- Aucun risque de publication accidentelle via le dépôt.
- Le pipeline de conversion est réutilisable pour des véhicules sous licence.

### Négatives
- Les tests CI publics ne peuvent pas vérifier le modèle Mistral ; ils testent
  le fallback prototype.
- Le lab n'est pas reproductible sur une autre machine sans refaire les
  téléchargements.
- Risque juridique résiduel tant que les fichiers restent locaux et non
  distribués ; il disparaît avec une licence ou un remplacement.

## Réexamen

- Contacter les auteurs avant toute diffusion publique.
- Supprimer le lab si une licence n'est pas obtenue.
- Ne jamais ajouter `Reference/`, `StreamingAssets/BeamNG/` ou
  `Resources/BeamNG/` au dépôt.
