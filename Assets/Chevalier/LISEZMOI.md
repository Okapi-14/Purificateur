# Boss : Sire Aubran, le Cœur-Horloge

Chevalier mort-vivant en armure de plates noircie (2,5 m). On ne voit jamais son visage : l'armet à visière en bec ne laisse passer que l'obscurité et deux braises bleues. Dans sa poitrine, derrière une cage de côtes en fer, bat un cœur mécanique noir dont les pulsations bleues courent dans les veines de l'armure, jusqu'à la gorge de son espadon.

Univers et design originaux : les jeux cités en référence (Dark Souls, Lies of P) ne servent que d'inspiration.

## Lore (proposition)

Aubran fut le premier « purifié » : les horlogers de la ville lui ont remplacé le cœur par une mécanique qui pompe l'énergie vitale des vivants. Le cœur ne s'est jamais arrêté, même quand Aubran est mort. Le bras gauche du purificateur sort du même atelier : il a besoin de cette énergie, et ses propres veines s'allument au contact du cœur. Le coup de grâce n'est donc pas un coup d'épée : le purificateur reprend l'énergie à mains nues.

## Le combat

| Phase | Point faible | Nouveautés |
|---|---|---|
| 1 | Valve dans le dos (la cape est fendue pour la laisser voir) | Taille, combo de 3 coups (le 3e est retardé), estoc (rouge), saut écrasant (rouge), coup de pied |
| 2 | Port lumineux à la gorge (il faut sauter, ou briser sa posture) | La cage s'ouvre, l'épée s'allume, onde du cœur (rouge) |
| 3 | Le cœur, à nu | Il vous empoigne et vous vide de votre énergie (rouge), vague d'énergie rasante à sauter |

- Parer remplit sa posture. Posture brisée : il tombe à genou et son cœur s'expose, quelle que soit la phase.
- Phases 1 et 2 : on frappe le point faible à l'épée.
- Phase 3 : en frappant le cœur, le purificateur range son épée, plonge sa main gauche mécanique dans la poitrine du chevalier, arrache le cœur, le lève devant ses yeux et le broie. Explosion bleue de pétales et de flocons.
- F9 : passer d'un boss à l'autre (Chevalier ↔ Colosse) si les deux scènes sont dans le build.

## Installation dans le projet

1. Ouvrir le projet dans Unity 6.
2. Menu **Purificateur > Chevalier > Tout construire (maillages, prefabs, scène)**.
   Cela importe les maillages de `Data/`, crée les matériaux, les prefabs `Prefabs/Chevalier` et `Prefabs/BrasMeca`, puis la scène `Assets/Scenes/Arena_Chevalier.unity` : une copie de `Arena.unity` où le Colosse est remplacé par le Chevalier et où le joueur reçoit le bras mécanique.
3. Ouvrir `Arena_Chevalier` et lancer. Build : **Purificateur > Chevalier > Build Windows** (dossier `Purificateur_Chevalier` sur le Bureau).
4. Test automatique : lancer l'exe avec `-shots <dossier>` : captures de chaque attaque, des 3 phases et du coup de grâce, plus un `log.txt`.

## Contenu

- `Scripts/KnightBoss.cs` : IA, poses clés, IK, pas, empoignade, onde, vague.
- `Scripts/HeartFinisher.cs` + `MechArm.cs` : le coup de grâce à mains nues.
- `Scripts/HeartPulse.cs` : battement du cœur, pulsations dans les veines (retard selon la distance au cœur).
- `Scripts/KnightCape.cs` : cape en lambeaux simulée (Verlet). `PetalBurst.cs` : explosion de pétales et flocons. `KnightWave.cs` : vague et anneaux d'énergie.
- `Shaders/Armure.shader` : PBR triplanaire, usure des arêtes et veines bleues pilotées par le cœur. `Tissu.shader`, `FX.shader`.
- `Source~/` : scripts Python (Blender en module `bpy`) qui génèrent les modèles et les textures. Unity ignore ce dossier.
  `python chevalier.py <sortie>`, `python bras.py <sortie>`, `python textures.py <sortie>`, puis copier dans `Data/` et `Textures/`.

Modification du code existant : `BossBase` (nouvelle classe mère) remplace `Boss` dans `GameManager`, `BossPart` et le HUD, pour que les deux boss marchent avec le même joueur. Le Colosse ne change pas.
