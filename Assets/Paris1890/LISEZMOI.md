# Pack Paris 1890 (Belle Époque / haussmannien)

12 assets modulaires et 6 jeux de textures PBR tileables, pensés pour une ambiance nocturne façon Lies of P.
Univers et designs originaux : rien n'est repris d'un jeu existant.

## Installation dans Unity 6
1. Glisser le dossier `Paris1890` dans `Assets/` (le chemin doit être `Assets/Paris1890`).
2. Menu **Tools > Paris 1890 > Installer le pack**.
   Le script détecte le pipeline (Built-in, URP ou HDRP), règle l'import des textures,
   crée les matériaux dans `Materials/`, les branche sur les FBX et génère les prefabs dans `Prefabs/`.
3. Utiliser les prefabs. Le réverbère et la lanterne murale ont déjà une Point Light orange dans la lanterne
   (shadow near plane à 0,4 m pour que les vitres ne bloquent pas la lumière).

HDRP : si un matériau s'affiche mal, le sélectionner une fois dans l'inspecteur pour que HDRP le revalide.

## Pluie, glow et rayons de lumière (v2)
Après l'installation, menu **Tools > Paris 1890 > Créer la scène de démo (rue sous la pluie)** :
une rue complète, sol et façades mouillés, lampes avec halo, contre-jour froid dans la brume,
pluie avec éclaboussures, poussière lumineuse et post-process (URP : bloom, ACES, vignette). Lancer Play pour la pluie.

Prefabs d'effets (dossier `FX/`), à poser dans ton arène :
- `FX_Pluie` : suit la caméra tout seul, les gouttes s'écrasent sur les colliders (éclaboussures au sol).
- `FX_Rayon_Lumiere` : faisceau visible (3 plans croisés, fondu de profil). L'orienter vers la zone à éclairer,
  avec une Spot Light froide derrière. C'est ce qui donne l'effet « lumière divine » des références.
- `FX_Poussiere_Lumineuse` : particules qui flottent dans la lumière (à placer dans les rayons).
- `FX_Halo` : halo additif face caméra, pour une fenêtre ou une bougie. Les réverbères en ont déjà un.
- `Prefabs/Mouille/` : versions mouillées (pierre plus sombre et brillante, flaques sur les pavés).

Pour que le sol mouillé reflète vraiment les lampes : garder la Reflection Probe de la scène de démo (temps réel),
et en HDRP activer les Screen Space Reflections. Le shader d'effets marche en URP et Built-in (pas en HDRP).

## Assets (1 unité = 1 m)
| Asset | Taille (m) | Triangles |
|---|---|---|
| Facade_Haussmann_Travee (+ _Eclairee, fenêtres allumées) | 3,6 x 22 de haut | 11,9 k |
| Reverbere_Gaz | 4,4 de haut | 1,6 k |
| Lanterne_Murale | 1,2 | 650 |
| Colonne_Morris | 4,1 de haut | 2,1 k |
| Banc_Public | 2,0 | 240 |
| Pilier_Corniche / Pilier_Brise | 4,45 / 3,0 de haut | 92 / 380 |
| Tonneau, Caisse_Bois, Debris_Pierres | | < 800 |
| Sol_Paves_4x4 | 4 x 4 | 12 |

Les façades se répètent tous les **3,6 m** (pivot au centre, pied de façade à y = 0, façade tournée vers l'avant).
Alterner `_Travee` et `_Travee_Eclairee` pour varier les fenêtres. Le sol pavé se répète tous les 4 m.

## Textures (dossier Textures)
`Pierre`, `Paves`, `Fonte`, `Zinc`, `Bois`, `Affiches` : `_BaseColor` (sRGB), `_Normal` (OpenGL, format Unity),
`_MaskMap` (R = métal, G = occlusion, A = lissé ; compatible URP, HDRP et Built-in).

## Ambiance conseillée (comme sur les aperçus)
- Ciel nuit bleu très sombre, une directionnelle lune bleutée faible.
- Brouillard volumétrique (HDRP : Local Volumetric Fog ; URP : fog exponentiel gris-bleu).
- Lampes orange 2 700 K environ, post-process : bloom léger, tonemapping ACES, vignette.

## Source~
Le `.blend` et les scripts Python qui génèrent tout (textures et modèles). Unity ignore ce dossier.
Pour modifier un asset : éditer `paris_assets.py` puis
`python paris_assets.py <dossier_textures> <dossier_sortie>` avec le module `bpy` (pip install bpy).
