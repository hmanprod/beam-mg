# ADR 0003 — Sourcing des modèles de véhicules

- **Statut** : accepté
- **Date** : 2026-12-12
- **Décideurs** : équipe projet
- **Complète** : AGENTS.md §8 et ETUDE.md §4

## Contexte

La qualité visuelle visée s'inspire des modèles communautaires BeamNG les mieux
notés. Ces mods sont attrayants : bonne modélisation, intérieurs détaillés,
dégâts et configurations déjà pensés pour un jeu de crash.

Mais un mod BeamNG reste protégé par le droit d'auteur de son auteur. La
documentation officielle BeamNG demande aux moddeurs de choisir une licence et de
respecter les licences des assets tiers ; à défaut, il faut une autorisation
explicite ou d'autres assets.

Par ailleurs, beaucoup de mods populaires sont des conversions d'autres jeux
(Forza, Assetto Corsa, GTA) ou embarquent des marques réelles non licenciées :
leur chaîne de droits est cassée.

## Décision

Appliquer une hiérarchie de sourcing :

1. **Modèle original** (in-house ou commandé) — voie par défaut.
2. **Licence explicite d'un moddeur** : sources Blender/FBX, accord écrit,
   garantie de provenance, audit.
3. **Référence visuelle** : un mod bien noté peut guider les proportions et les
   détails, sans copie de géométrie, de textures, de sons ou de nodes/beams.

**Aucun import direct** d'un mesh/texture/config BeamNG ou AC sans licence
explicite compatible et provenance vérifiée.

### Règles associées

- Une note élevée ou un téléchargement gratuit ne vaut pas licence.
- Audit de provenance obligatoire (conversion ? logos ? assets tiers ?).
- Marques fictives par défaut ; aucune marque réelle sans licence.
- Nodes/beams et LOD **reconstruits** pour beam-mg ; le format JBeam n'est pas
  repris.
- Accord et provenance archivés dans `docs/legal/`, crédits dans
  `docs/CREDITS.md`.
- Toute référence utilisée est tracée, même non intégrée.

## Alternatives

- **Importer les meilleurs mods** : rapide, mais risque juridique élevé et
  dépendance à des auteurs/conversions.
- **Tout modéliser from scratch sans référence** : plus sûr, mais plus lent et
  risque de rater les codes visuels attendus.
- **Acheter des modèles commerciaux** : valable, mais l'offre de véhicules
  « crash-ready » est limitée.

## Conséquences

### Positives
- Propriété ou licence claire sur chaque véhicule.
- Optimisation et découpage des pièces maîtrisés.
- Pas de dépendance à un mod qui peut disparaître.

### Négatives
- Coût d'art plus élevé au démarrage.
- Négociation avec les auteurs potentiellement longue.
- Nécessité de rebadger les véhicules réels.

## Critères de réexamen

- Un moddeur propose une licence commerciale compatible → intégration possible.
- Le coût de production originale dépasse le budget → prioriser les licences.
- Un doute de provenance apparaît → retirer l'asset immédiatement.
