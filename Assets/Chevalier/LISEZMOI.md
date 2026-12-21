# Boss : Sire Aubran, le Cœur-Horloge

Chevalier mort-vivant géant (≈ 11 m, `giantScale` = 4,5) en armure de plates noircie. On ne voit jamais son visage : l'armet à visière en bec ne laisse passer que l'obscurité et deux braises bleues. Dans sa poitrine, derrière une cage de côtes en fer, bat un cœur mécanique noir dont les pulsations bleues courent dans les veines de l'armure, jusqu'à la gorge de son espadon.

Univers et design originaux : les jeux cités en référence (Dark Souls, Lies of P) ne servent que d'inspiration.

## Lore (proposition)

Aubran fut le premier « purifié » : les horlogers de la ville lui ont remplacé le cœur par une mécanique qui pompe l'énergie vitale des vivants. Le cœur ne s'est jamais arrêté, même quand Aubran est mort. Le bras gauche du purificateur sort du même atelier : il a besoin de cette énergie, et ses propres veines s'allument au contact du cœur. Le coup de grâce n'est donc pas un coup d'épée : le purificateur reprend l'énergie à mains nues.

## Le combat

| Phase | Point faible | Nouveautés |
|---|---|---|
| 1 | Épaule droite | Taille et combo qui rasent le sol, estoc (rouge), saut écrasant (rouge), piétinement, demi-tour éclair si on reste dans son dos, **grand bond** à travers l'arène (cercle rouge au sol, grosse explosion), **orbes d'énergie** (parables : une orbe parée lui revient dans la poitrine) |
| 2 | Épaule gauche | La cage s'ouvre, l'épée s'allume, onde du cœur (rouge), vague d'énergie, **rayon de la visière** qui balaie le sol (glisser dessous ou sauter) |
| 3 | La tête | Il vous empoigne et vous vide de votre énergie (rouge), plus d'orbes, plus rapide |

- Parer remplit sa posture. Posture brisée : il s'effondre sur les genoux, le cœur à hauteur d'homme, et le point faible vient devant le cœur.
- Les épaules s'atteignent au double saut quand il s'abaisse (atterrissage d'un grand bond, fin de combo). La tête demande de le faire tomber ou de prendre de la hauteur.
- Après un grand bond, il punit à distance (orbes, rayon) le joueur qui revient vers lui.
- Phase 3 : frapper la tête le fait s'effondrer ; le cœur se découvre. En frappant le cœur, le purificateur range son épée, se hisse face à la poitrine, plonge sa main gauche mécanique, arrache le cœur (il se contracte dans la main), le lève devant ses yeux et le broie. Explosion bleue de pétales et de flocons.
- Articulations : coudes et genoux portent une rotule et une cubitière / genouillère sur un os orienté à mi-angle entre les deux segments, pour que l'armure ne se décolle plus quand il plie.
- F9 : passer d'un boss à l'autre (Chevalier ↔ Colosse) si les deux scènes sont dans le build.

## Installation dans le projet

1. Ouvrir le projet dans Unity 6.
2. Menu **Purificateur > Chevalier > Tout construire (maillages, prefabs, scène)**.
   Cela importe les maillages de `Data/`, crée les matériaux, les prefabs `Prefabs/Chevalier` et `Prefabs/BrasMeca`, puis la scène `Assets/Scenes/Arena_Chevalier.unity` : une copie de `Arena.unity` où le Colosse est remplacé par le Chevalier et où le joueur reçoit le bras mécanique.
3. Ouvrir `Arena_Chevalier` et lancer. Build : **Purificateur > Chevalier > Build Windows** (dossier `Purificateur_Chevalier` sur le Bureau).
4. Ligne de commande : `Unity.exe -batchmode -quit -projectPath … -executeMethod KnightSetup.BatchBuildAll -arena` (avec `-arena`, la scène du cimetière est reconstruite avant, pour les lumières).
5. Test automatique : lancer l'exe avec `-shots <dossier>` : captures de chaque attaque, des 3 phases et du coup de grâce, plus un `log.txt`.

## Contenu

- `Scripts/KnightBoss.cs` : IA, poses clés, IK, pas, empoignade, onde, vague, grand bond, orbes, rayon.
- `Scripts/KnightFX.cs` : orbes, rayon de la visière, cercle d'impact au sol.
- `Scripts/HeartFinisher.cs` + `MechArm.cs` : le coup de grâce à mains nues.
- `Scripts/HeartPulse.cs` : battement du cœur, pulsations dans les veines (retard selon la distance au cœur).
- `Scripts/KnightCape.cs` : cape en lambeaux simulée (Verlet). `PetalBurst.cs` : explosion de pétales et flocons. `KnightWave.cs` : vague et anneaux d'énergie.
- `Shaders/Armure.shader` : PBR triplanaire, usure des arêtes et veines bleues pilotées par le cœur. `Tissu.shader`, `FX.shader`.
- `Source~/` : scripts Python (Blender en module `bpy`) qui génèrent les modèles et les textures. Unity ignore ce dossier.
  `python chevalier.py <sortie>`, `python bras.py <sortie>`, `python textures.py <sortie>`, puis copier dans `Data/` et `Textures/`.

Modification du code existant : `BossBase` (nouvelle classe mère) remplace `Boss` dans `GameManager`, `BossPart` et le HUD, pour que les deux boss marchent avec le même joueur. Le Colosse ne change pas.
