"""Mini fiole d'énergie : ampoule de verre pleine de fluide bleu, sertie entre deux embouts de fer forgé.
Repère : centre à l'origine, axe de la fiole vers +Z (Unity +Y : elle se tient droite dans le poing du bras mécanique).
Deux moitiés (Haut, Bas) : les barreaux cèdent au milieu quand la main la craque.
Usage : python fiole.py <dossier_sortie>"""
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from kit import *

OUT = sys.argv[1]
os.makedirs(OUT, exist_ok=True)
reset()
B = {'FioleEnergie': Bone('FioleEnergie', None, (0, 0, 0))}
FLIP = Matrix.Rotation(math.pi, 4, 'X')

part('Fluide', 'FioleEnergie')
obj_from_bm(lathe([(0.0, -0.037), (0.006, -0.0355), (0.0098, -0.031), (0.0108, -0.02), (0.0112, 0.0), (0.0108, 0.02), (0.0098, 0.028), (0.0, 0.029)], n=24), 'fluide', 'lueur')

part('Verre', 'FioleEnergie')
obj_from_bm(lathe([(0.009, -0.042), (0.0125, -0.036), (0.0136, -0.024), (0.0139, 0.0), (0.0136, 0.024), (0.0125, 0.036), (0.009, 0.042)], n=32), 'verre', 'verre')


def moitie(nom, T):
    part(nom, 'FioleEnergie')
    # embout tourné : collerette, gorge, chapeau, pointe forgée
    prof = [(0.0, 0.034), (0.0135, 0.034), (0.0158, 0.0355), (0.0158, 0.039), (0.0125, 0.0405), (0.0118, 0.043),
            (0.0142, 0.0445), (0.0142, 0.0475), (0.009, 0.051), (0.0055, 0.0535), (0.0068, 0.0565), (0.0048, 0.0605), (0.0, 0.0665)]
    obj_from_bm(transform_bm(lathe(prof, n=28), T), 'embout', 'acier_clair', bevel=0.0004, angle=40)
    obj_from_bm(transform_bm(cyl(0.0126, 0.0022, 28, (0, 0, 0.0418)), T), 'joint', 'lueur_douce')
    # trois barreaux forgés, cassés net près du milieu
    for k in range(3):
        a = k * TAU / 3 + 0.5
        fin = 0.0015 * (k - 1)
        pts = [(math.sin(a) * r, math.cos(a) * r, z) for r, z in ((0.0148, 0.037), (0.0157, 0.026), (0.0162, 0.013), (0.0162, fin))]
        tube([T @ Vector(p) for p in pts], 0.0014, 'barreau', 'acier', res=4)
    rivets([T @ Vector((math.sin(k * TAU / 6) * 0.0158, math.cos(k * TAU / 6) * 0.0158, 0.0372)) for k in range(6)], 0.0011, 'rivets', 'acier_clair')


moitie('Haut', Matrix.Identity(4))
moitie('Bas', FLIP)


for pt in PARTS.values():
    print(pt.name, export_part(pt, B, OUT, None, lambda p: min(1.0, abs(p[2]) / 0.07)))
export_rig(B, OUT, 'FioleEnergie_Rig.json')
