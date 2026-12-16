"""Bras gauche mécanique du joueur (vue à la première personne) : avant-bras à noyau bleu, main articulée.
Repère : coude à l'origine, avant-bras vers +Y, paume vers +X (vers le centre de l'écran), pouce vers +Z.
Usage : python bras.py <dossier_sortie> [blend]"""
import sys, os, math
import numpy as np
import bpy, bmesh
from mathutils import Vector, Matrix
sys.path.insert(0, os.path.dirname(__file__))
from kit import *

OUT = sys.argv[1]
BLEND = sys.argv[2] if len(sys.argv) > 2 else None
os.makedirs(OUT, exist_ok=True)
reset()

B = {}
def bone(name, parent, pivot, axes=None):
    B[name] = Bone(name, parent, pivot, axes)

WR = 0.30          # poignet
KN = 0.40          # jointures
bone('BrasMeca', None, (0, 0, 0))
bone('Main', 'BrasMeca', (0, WR, 0))
FINGERS = [(0.031, (0.06, 0.038, 0.031)), (0.0105, (0.066, 0.04, 0.032)), (-0.0105, (0.061, 0.038, 0.03)), (-0.03, (0.048, 0.03, 0.026))]
for i, (z, segs) in enumerate(FINGERS):
    y = KN - 0.004 * abs(i - 1.2)
    parent = 'Main'
    for k, l in enumerate(segs):
        bone(f'Doigt{i}_{k}', parent, (0.0, y, z))
        parent = f'Doigt{i}_{k}'
        y += l
TH0 = Vector((0.012, 0.322, 0.042))
TDIR = Vector((0.35, 0.62, 0.7)).normalized()
zu = unity_vec(TDIR); yu = unity_vec((0, -0.6, 0.8)); yu = yu - zu * yu.dot(zu); yu /= np.linalg.norm(yu)
xu = np.cross(yu, zu)
TAX = (tuple(xu), tuple(yu), tuple(zu))
p = TH0
for k, l in enumerate((0.04, 0.03, 0.025)):
    bone(f'Pouce_{k}', 'Main' if k == 0 else f'Pouce_{k-1}', tuple(p), TAX)
    p = p + TDIR * l

TO_Y = Matrix.Rotation(math.radians(-90), 4, 'X')   # axe Z -> +Y

# ------------------------------------------------------------------ avant-bras
part('AvantBras', 'BrasMeca')
obj_from_bm(cyl(0.044, 0.075, 28, (0, 0, 0)), 'coude', 'acier', bevel=0.004, angle=40)
obj_from_bm(cyl(0.047, 0.018, 28, (0, 0, 0.0)), 'coude_bague', 'acier_clair', bevel=0.003, angle=40)
obj_from_bm(cyl(0.02, 0.09, 16, (0, 0, 0), axis='Z'), 'axe', 'lueur_douce')
bm = lathe([(0.046, 0.035), (0.052, 0.09), (0.05, 0.17), (0.043, 0.24), (0.036, 0.285)], n=36, a0=1.75, a1=TAU - 0.5)
bm = transform_bm(bm, TO_Y)
dent(bm, 0.0015, 25, 3)
obj_from_bm(bm, 'coque', 'acier', thick=0.004, bevel=0.0015, angle=45)
for y in (0.06, 0.15, 0.24):
    bm = lathe([(0.053 - y * 0.05, -0.006), (0.056 - y * 0.05, 0.0), (0.053 - y * 0.05, 0.006)], n=36, a0=1.75, a1=TAU - 0.5)
    obj_from_bm(transform_bm(bm, Matrix.Translation((0, y, 0)) @ TO_Y), 'cerclage', 'acier_clair', bevel=0.0, angle=40)
# noyau d'énergie visible par l'ouverture intérieure
obj_from_bm(transform_bm(cyl(0.017, 0.17, 24), Matrix.Translation((0.006, 0.145, -0.004)) @ TO_Y), 'noyau', 'lueur')
obj_from_bm(transform_bm(cyl(0.024, 0.18, 24, caps=False), Matrix.Translation((0.006, 0.145, -0.004)) @ TO_Y), 'manchon', 'conduit', smooth=True)
for y in (0.055, 0.235):
    obj_from_bm(transform_bm(cyl(0.028, 0.014, 24), Matrix.Translation((0.006, y, -0.004)) @ TO_Y), 'bouchon', 'acier_clair', bevel=0.002)
# radius et cubitus : deux jambes de force
for x, z in ((0.03, -0.03), (-0.02, -0.035)):
    tube([(x, 0.02, z), (x * 1.1, 0.15, z - 0.006), (x * 0.8, WR - 0.01, z * 0.6)], 0.0075, 'jambe', 'acier_clair', res=4)
# vérins
for x in (0.038, -0.03):
    tube([(x, 0.04, -0.045), (x * 0.9, 0.17, -0.04)], 0.009, 'verin', 'acier', res=2)
    tube([(x * 0.9, 0.16, -0.04), (x * 0.7, 0.27, -0.03)], 0.005, 'tige', 'acier_clair', res=2)
# conduits lumineux qui s'enroulent vers la main
for k in range(3):
    pts = []
    for i in range(14):
        t = i / 13
        a = k * TAU / 3 + t * 2.4 + 2.2
        r = 0.054 - t * 0.016
        pts.append((math.sin(a) * r * 0.9, 0.03 + t * 0.26, math.cos(a) * r))
    tube(pts, 0.0032, 'filament', 'lueur', res=3)
rivets([(math.sin(a) * 0.053, 0.1, math.cos(a) * 0.053) for a in (2.4, 3.0, 3.6, 4.2, 4.8)], 0.003, 'rivets', 'acier_clair')
# sangles de cuir qui tiennent la prothèse au moignon
for y in (-0.01, 0.025):
    obj_from_bm(transform_bm(cyl(0.05, 0.014, 28), Matrix.Translation((0, y, 0)) @ TO_Y), 'sangle', 'cuir', bevel=0.002)

# ------------------------------------------------------------------ main
part('Paume', 'Main')
obj_from_bm(sphere(0.026, (0, WR, 0), 2), 'poignet', 'acier_clair')
obj_from_bm(box((0.026, 0.1, 0.082), (-0.002, 0.352, 0)), 'paume', 'acier', bevel=0.008, angle=35)
obj_from_bm(box((0.012, 0.09, 0.078), (-0.017, 0.352, 0)), 'dos', 'acier_clair', bevel=0.004, angle=35)
obj_from_bm(transform_bm(cyl(0.017, 0.006, 24), Matrix.Translation((0.012, 0.352, 0.0)) @ Matrix.Rotation(math.pi / 2, 4, 'Y')), 'emetteur', 'lueur')
obj_from_bm(transform_bm(cyl(0.022, 0.006, 24), Matrix.Translation((0.011, 0.352, 0.0)) @ Matrix.Rotation(math.pi / 2, 4, 'Y')), 'emetteur_bague', 'acier_clair', bevel=0.002)
for i, (z, segs) in enumerate(FINGERS):
    obj_from_bm(cyl(0.0105, 0.018, 16, (0, KN - 0.004 * abs(i - 1.2), z)), 'jointure', 'acier_clair', bevel=0.002)
tube([(-0.005, 0.31, -0.03), (-0.008, 0.36, -0.02), (-0.005, 0.395, 0.0)], 0.0025, 'filament_main', 'lueur', res=3)

# ------------------------------------------------------------------ doigts (une pièce par phalange, pivot à l'articulation)
for i, (z, segs) in enumerate(FINGERS):
    y = KN - 0.004 * abs(i - 1.2)
    r = 0.0104
    for k, l in enumerate(segs):
        part(f'Doigt{i}_{k}', f'Doigt{i}_{k}')
        obj_from_bm(box((r * 1.9, l * 0.9, r * 1.8), (0, y + l * 0.5, z)), 'phalange', 'acier', bevel=0.003, angle=35)
        obj_from_bm(cyl(r * 0.85, r * 2.1, 12, (0, y, z)), 'axe', 'acier_clair', bevel=0.0015)
        obj_from_bm(box((r * 0.5, l * 0.5, r * 0.6), (r * 0.8, y + l * 0.5, z)), 'veine', 'lueur', bevel=0.001)
        if k == len(segs) - 1:
            obj_from_bm(box((r * 1.6, 0.008, r * 1.5), (0.002, y + l + 0.002, z), Matrix.Rotation(math.radians(20), 3, 'Z')), 'griffe', 'acier_clair', bevel=0.002)
        y += l
        r *= 0.93
p = TH0
r = 0.011
for k, l in enumerate((0.04, 0.03, 0.025)):
    part(f'Pouce_{k}', f'Pouce_{k}')
    q = TDIR.to_track_quat('Y', 'Z').to_matrix().to_4x4()
    obj_from_bm(transform_bm(box((r * 1.9, l * 0.9, r * 1.8), (0, l * 0.5, 0)), Matrix.Translation(p) @ q), 'phalange', 'acier', bevel=0.003, angle=35)
    obj_from_bm(transform_bm(cyl(r * 0.85, r * 2.1, 12), Matrix.Translation(p) @ q), 'axe', 'acier_clair', bevel=0.0015)
    p = p + TDIR * l
    r *= 0.93


def pulse_fn(p):
    return min(1.0, Vector(p).length / 0.45)


for pt in PARTS.values():
    export_part(pt, B, OUT, None, pulse_fn)
export_rig(B, OUT, 'BrasMeca_Rig.json')
print('ok', len(PARTS))
if BLEND:
    bpy.ops.wm.save_as_mainfile(filepath=BLEND)
