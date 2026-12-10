# Purificateur (titre provisoire)

Prototype jouable d'un jeu d'action en vue à la première personne : un assassin « purificateur » armé d'une épée affronte un colosse géant dans une arène en ruines inspirée d'un Paris haussmannien gothique. Tout est en greybox (cubes), sons synthétisés au lancement, animations du boss 100 % procédurales.

**Moteur :** Unity 6 (6000.6.12f1), pipeline Built-in, ancien Input Manager.

## Contenu du prototype

- **Mouvement nerveux :** dash (avec frames d'invulnérabilité), glissade, wallrun, escalade de mur avec rétablissement, double saut, accroupi.
- **Combat :** combo de 3 coups, blocage (coûte de la vie), parade parfaite (fait monter la posture du boss), 3 fioles de soin.
- **Lisibilité :** alerte sonore + éclat lumineux 0,3 s avant chaque impact (blanc = parable, rouge = périlleux, il faut esquiver), alertes sur les bords de l'écran selon la direction, intensité réglable.
- **Feedbacks :** hitstop, étincelles, recul de caméra, tremblement, ralenti sur l'exécution.
- **Boss « le Colosse » à 3 phases :** 8 attaques (balayage, écrasement, combo, revers, piétinement, balayage haut, charge, recul). Son point faible (le cœur) change d'emplacement à chaque phase : ventre, dos, tête. On peut le frapper en s'infiltrant jusqu'à lui ou après avoir brisé la posture du boss.
- **Arène :** façades haussmanniennes, fontaine, maison en ruine, aqueduc, façade d'église, colonnades, escaliers de piliers, murs pour wallrun, obstacles partout.

## Contrôles (AZERTY et QWERTY)

| Action | Touche |
|---|---|
| Se déplacer | ZQSD / WASD |
| Sauter / double saut | Espace |
| Dash | Shift |
| Accroupi / glissade (en courant) | Ctrl ou C |
| Attaquer | Clic gauche |
| Bloquer / parer (au bon moment) | Clic droit |
| Soin | R |
| Frappe purificatrice (sur le cœur exposé) | E ou F |
| Pause / options | Échap ou P |

Wallrun : sauter contre un mur en courant le long. Escalade : sauter face à un mur.

## Lancer le projet

1. Ouvrir le dossier avec Unity 6000.6.12f1.
2. Ouvrir `Assets/Scenes/Arena.unity` et lancer.
3. Pour regénérer l'arène : menu **Purificateur > Rebuild Arena Scene**. Pour un build Windows : **Purificateur > Build Windows**.

## Structure

- `Assets/Scripts/` : joueur (`PlayerMotor`, `PlayerCombat`, `SwordViewModel`), boss (`Boss`, `BossBuilder`, `WeakPoint`), `HUD`, `SoundBank`, `FXManager`, `CameraFX`, `GameManager`, `DebugShots` (bot de test).
- `Assets/Editor/ArenaBuilder.cs` : génération de l'arène, des matériaux et de la scène.
- `Assets/Shaders/Greybox.shader` : grille triplanaire en espace monde.

## Test automatique

Lancer le build avec `-shots <dossier>` : un bot teste le mouvement, la parade, l'esquive, un combat contre l'IA et les 3 phases, puis écrit des captures et un `log.txt`.
