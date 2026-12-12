# ADR 0002 — Web comme cible tertiaire (démo)

- **Statut** : accepté
- **Date** : 2026-12-12
- **Décideurs** : équipe projet
- **Amende** : ADR 0001 (le web n'était pas un critère moteur)

## Contexte

La décision initiale excluait le web, en s'appuyant sur les limites historiques
de Unity Web (pas de multithread managé, pas de WebGPU).

Depuis :

- **Unity 6.4+** supporte officiellement le **Job System + Burst en multithread**
  sur le Web (Burst ≥ 1.8.26), via WebAssembly et `SharedArrayBuffer`.
- **Unity 6.6+** propose **WebGPU** hors expérimental, avec fallback WebGL2.
- Notre solveur soft-body est en C# + Burst, sans `System.Threading` managé : il
  est donc compatible avec ce modèle d'exécution.

Le web redevient techniquement crédible, mais reste contraint (headers, taille,
mémoire, GPU, QA).

## Décision

Traiter le web comme une **cible tertiaire** :

1. **Desktop** — cible principale.
2. **Mobile** — après la vertical slice.
3. **Web** — **démo jouable uniquement** (1 véhicule, 1 quartier, freeroam court,
   1 scénario), évaluée en P4.

Pas de parité fonctionnelle, pas de mobile web, pas de support navigateur étendu.

### Conditions techniques

- Parallélisation via **Burst/Jobs uniquement** ; aucun `System.Threading` managé
  dans le code partagé.
- Activer **Enable Native C/C++ Multithreading** et Burst ≥ 1.8.26.
- Servir avec `Cross-Origin-Opener-Policy: same-origin`,
  `Cross-Origin-Embedder-Policy: require-corp`,
  `Cross-Origin-Resource-Policy: cross-origin`.
- WebGPU en priorité, WebGL2 en fallback.

### Critères go/no-go (P4)

- 30 fps minimum sur laptop récent, navigateur desktop.
- Build initial ≤ 200 Mo, chargement < 30 s en bonne connexion.
- Solveur stable, ressenti acceptable.
- En cas d'échec : abandon de la démo web, sans impact sur desktop/mobile.

## Alternatives

- **Parité web complète** : coût de QA, de streaming et d'optimisation trop
  élevé pour le bénéfice attendu.
- **Rester sur « abandonné »** : prive le projet d'une vitrine jouable, alors que
  le coût marginal d'une démo est faible.

## Conséquences

### Positives
- Démo navigateur possible (portfolio, presse, communauté).
- Contraintes web bénéfiques : build propre, pas de threads managés, budgets
  explicites.

### Négatives
- Headers et hosting à gérer (GitHub Pages ne suffit pas sans `coi-serviceworker`).
- Une plateforme de plus à tester.
- Risque de dérive vers une promesse de parité.

## Réexamen

- Promouvoir le web si la démo tient les critères avec une marge confortable.
- Le retirer si le coût de maintenance dépasse 10 % du temps de dev.
