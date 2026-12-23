"""Props de cimetière détaillés (style Belle Époque / Lies of P), design original.
Usage : python cimetiere_props.py <dossier_textures> <dossier_sortie>"""
import sys, math, json
sys.path.insert(0, '/tmp/paris/scripts')
import paris_assets as P
from paris_assets import B, SQ, ROT_Y, ROT_X
import bpy
import numpy as np

P.TEXTURED.update({'Marbre': 1.2, 'PierreCrypte': 2.0, 'PierreSombre': 2.0, 'PierreMousse': 2.0})
OUT = sys.argv[-1]

def socle(b, w, d, h, mat, z0=0.0):
    """Socle mouluré rectangulaire (lathe 4 côtés)."""
    hw, hd = w / 2, d / 2
    b.box((-hw, -hd, z0), (hw, hd, z0 + h * 0.55), mat)
    b.box((-hw + 0.04, -hd + 0.04, z0 + h * 0.55), (hw - 0.04, hd - 0.04, z0 + h * 0.8), mat)
    b.box((-hw + 0.07, -hd + 0.07, z0 + h * 0.8), (hw - 0.07, hd - 0.07, z0 + h), mat)

def arch_poly(w, h_side, h_top, pointed=False, n=14):
    """Contour (x, z) d'une stèle : côtés droits puis arc plein cintre ou brisé."""
    hw = w / 2; pts = [(-hw, 0), (hw, 0), (hw, h_side)]
    for k in range(1, n):
        t = k / n
        if pointed:
            a = math.pi * t
            x = hw * math.cos(a); zz = h_side + (h_top - h_side) * math.sin(a) ** 0.6 * (1 - 0.0)
            if t > 0.5: x = hw * math.cos(a)
            pts.append((x, h_side + (h_top - h_side) * (1 - abs(1 - 2 * t) ** 1.6)))
        else:
            a = math.pi * t
            pts.append((hw * math.cos(a), h_side + (h_top - h_side) * math.sin(a)))
    pts.append((-hw, h_side))
    return pts

def cross_relief(b, cx, z, size, y, mat, depth=0.02):
    t = size * 0.16
    b.box((cx - t / 2, y - depth, z - size * 0.5), (cx + t / 2, y, z + size * 0.5), mat)
    b.box((cx - size * 0.32, y - depth - 0.004, z + size * 0.12 - t / 2), (cx + size * 0.32, y, z + size * 0.12 + t / 2), mat)

def stele(name, pointed, mat='Marbre'):
    b = B(name)
    socle(b, 1.15, 0.5, 0.28, 'PierreSombre')
    poly = arch_poly(0.9, 1.0, 1.38, pointed)
    b.extrude([(x, z + 0.28) for x, z in poly], (0, 0.09, 0), (1, 0, 0), (0, 0, 1), 0.18, mat)
    # cadre en relief + croix + plaque
    inner = arch_poly(0.72, 0.92, 1.24, pointed)
    outer_band = [(x, z + 0.28) for x, z in inner]
    for i in range(len(outer_band) - 1):
        if i == 0: continue
        b.beam((outer_band[i][0], -0.095, outer_band[i][1]), (outer_band[i + 1][0], -0.095, outer_band[i + 1][1]), 0.03, mat, up=(0, -1, 0))
    b.beam((-0.36, -0.095, 0.38), (-0.36, -0.095, 0.28 + 0.92), 0.03, mat, up=(0, -1, 0))
    cross_relief(b, 0, 1.12, 0.36, -0.09, mat)
    b.box((-0.25, -0.1, 0.5), (0.25, -0.09, 0.78), 'PierreSombre')  # plaque d'épitaphe (sans texte)
    return b.build()

def croix_pierre():
    b = B('Croix_Pierre')
    socle(b, 0.9, 0.7, 0.25, 'PierreSombre')
    b.box((-0.3, -0.22, 0.25), (0.3, 0.22, 0.55), 'PierreCrypte')
    b.box((-0.09, -0.08, 0.55), (0.09, 0.08, 2.0), 'PierreCrypte')
    b.box((-0.48, -0.086, 1.45), (0.48, 0.086, 1.63), 'PierreCrypte')
    b.torus(0.27, 0.035, (0, 0, 1.54), ROT_Y, 'PierreCrypte', 24, 6)
    for (x, z) in ((0, 2.0), (-0.48, 1.54), (0.48, 1.54)):
        b.box((x - 0.11, -0.1, z - 0.03 if x else z - 0.11), (x + 0.11, 0.1, z + 0.03 if x else z + 0.11), 'PierreCrypte')
    return b.build()

def croix_fonte():
    b = B('Croix_Fonte')
    socle(b, 0.55, 0.45, 0.22, 'PierreSombre')
    F = 'Fonte'
    b.box((-0.03, -0.03, 0.22), (0.03, 0.03, 1.75), F)
    b.box((-0.42, -0.034, 1.3), (0.42, 0.034, 1.36), F)
    for (x, z, dx, dz) in ((0, 1.75, 0, 1), (-0.42, 1.33, -1, 0), (0.42, 1.33, 1, 0)):
        for k in (-1, 0, 1):  # fleurons trilobés
            ox = x + dx * 0.07 + (k * 0.06 if dz else 0); oz = z + dz * 0.07 + (k * 0.06 if dx else 0)
            b.sphere((ox, 0, oz), 0.045, F, 10)
    b.torus(0.18, 0.012, (0, 0, 1.33), ROT_Y, F, 20, 4)
    for k in range(8):
        a = k * math.pi / 4
        b.beam((0.05 * math.cos(a), 0, 1.33 + 0.05 * math.sin(a)), (0.17 * math.cos(a), 0, 1.33 + 0.17 * math.sin(a)), 0.012, F, up=(0, 1, 0))
    b.box((-0.16, -0.05, 0.95), (0.16, -0.035, 1.12), 'Laiton')  # plaque
    return b.build()

def tombeau():
    b = B('Tombeau_Coffre')
    w, d, h = 1.2, 2.2, 0.95
    socle(b, w + 0.2, d + 0.2, 0.18, 'PierreSombre')
    b.box((-w / 2, -d / 2, 0.18), (w / 2, d / 2, h), 'PierreCrypte')
    for sx in (-1, 1):  # pilastres d'angle
        for sy in (-1, 1):
            b.box((sx * w / 2 - 0.07, sy * d / 2 - 0.07, 0.18), (sx * w / 2 + 0.07, sy * d / 2 + 0.07, h), 'PierreCrypte')
    for sy in (-1, 1):  # panneaux en creux simulés par cadre
        y = sy * (d / 2 + 0.012)
        b.box((-0.35, y - 0.012, 0.32), (0.35, y + 0.012, 0.36), 'PierreCrypte'); b.box((-0.35, y - 0.012, 0.76), (0.35, y + 0.012, 0.8), 'PierreCrypte')
        b.box((-0.37, y - 0.012, 0.32), (-0.33, y + 0.012, 0.8), 'PierreCrypte'); b.box((0.33, y - 0.012, 0.32), (0.37, y + 0.012, 0.8), 'PierreCrypte')
    # couvercle mouluré à deux pans
    lid = [(-w / 2 - 0.12, h), (w / 2 + 0.12, h), (w / 2 + 0.12, h + 0.08), (w / 2 + 0.05, h + 0.12), (0, h + 0.26), (-w / 2 - 0.05, h + 0.12), (-w / 2 - 0.12, h + 0.08)]
    b.extrude(lid, (0, d / 2 + 0.12, 0), (1, 0, 0), (0, 0, 1), d + 0.24, 'PierreSombre')
    b.box((-0.04, -0.7, h + 0.2), (0.04, 0.7, h + 0.27), 'PierreSombre')
    b.box((-0.25, -0.45, h + 0.2), (0.25, -0.38, h + 0.275), 'PierreSombre')
    return b.build()

def dalle():
    b = B('Dalle_Tombe')
    b.box((-0.6, -1.05, 0), (0.6, 1.05, 0.2), 'PierreSombre')
    b.box((-0.52, -0.97, 0.2), (0.52, 0.97, 0.32), 'PierreCrypte')
    b.box((-0.04, -0.6, 0.32), (0.04, 0.6, 0.35), 'PierreCrypte'); b.box((-0.3, -0.3, 0.32), (0.3, -0.22, 0.355), 'PierreCrypte')
    return b.build()

def cercueil():
    b = B('Cercueil')
    # forme hexagonale classique vue de dessus (épaules)
    poly = [(-0.25, -1.1), (0.25, -1.1), (0.42, 0.55), (0.3, 1.1), (-0.3, 1.1), (-0.42, 0.55)]
    b.extrude(poly, (0, 0, 0), (1, 0, 0), (0, 1, 0), 0.62, 'Bois')
    lid = [(x * 1.06, y * 1.03) for x, y in poly]
    b.extrude(lid, (0, 0, 0.62), (1, 0, 0), (0, 1, 0), 0.08, 'Bois')
    b.extrude([(x * 0.85, y * 0.88) for x, y in poly], (0, 0, 0.7), (1, 0, 0), (0, 1, 0), 0.05, 'Bois')
    for s in (-1, 1):
        for yy in (-0.6, 0.0, 0.6):
            x = s * (0.33 + 0.1 * (yy + 1.1) / 1.65 * (1 if yy < 0.55 else 0))
            b.beam((x + s * 0.04, yy - 0.12, 0.38), (x + s * 0.04, yy + 0.12, 0.38), 0.025, 'Laiton')
    b.box((-0.03, -0.55, 0.75), (0.03, 0.55, 0.78), 'Laiton'); b.box((-0.2, 0.25, 0.75), (0.2, 0.31, 0.785), 'Laiton')
    return b.build()

def pique():
    """Pointe de lance pour les barreaux de grille (posée sur le haut d'un barreau de 8 cm)."""
    b = B('Pique_Fonte')
    b.lathe([(0.0, 0.0), (0.05, 0.0), (0.05, 0.03), (0.035, 0.05), (0.06, 0.1), (0.07, 0.14), (0.02, 0.28), (0.0, 0.3)], 4, 'Fonte', phase=math.pi / 4, smooth=False)
    return b.build()

def rosace():
    """Rosace : anneau, rayons et lobes en fonte, verre éclairé. Diamètre 1 m, face -Y."""
    b = B('Rosace')
    b.lathe([(0.47, 0.0), (0.0, 0.0)], 40, 'VerreLumiere', rot=ROT_Y)
    b.torus(0.47, 0.04, (0, -0.03, 0), ROT_Y, 'Fonte', 40, 6)
    b.torus(0.14, 0.025, (0, -0.03, 0), ROT_Y, 'Fonte', 24, 6)
    for k in range(12):
        a = k * math.pi / 6
        b.beam((0.14 * math.cos(a), -0.03, 0.14 * math.sin(a)), (0.45 * math.cos(a), -0.03, 0.45 * math.sin(a)), 0.025, 'Fonte', up=(0, 1, 0))
        a2 = a + math.pi / 12
        b.torus(0.07, 0.012, (0.33 * math.cos(a2), -0.03, 0.33 * math.sin(a2)), ROT_Y, 'Fonte', 14, 4)
    b.torus(0.52, 0.05, (0, -0.05, 0), ROT_Y, 'PierreCrypte', 40, 6)
    return b.build()

def urne():
    b = B('Urne_Funeraire')
    b.lathe([(0.2, 0), (0.2, 0.06), (0.12, 0.1), (0.08, 0.16), (0.16, 0.26), (0.22, 0.4), (0.2, 0.52), (0.12, 0.6), (0.14, 0.64), (0.14, 0.68), (0.05, 0.72), (0.06, 0.8), (0, 0.84)], 24, 'PierreCrypte')
    return b.build()

if __name__ == '__main__':
    P.clear()
    stats = {}
    for f in (lambda: stele('Stele_Ronde', False), lambda: stele('Stele_Gothique', True, 'PierreCrypte'), croix_pierre, croix_fonte,
              tombeau, dalle, cercueil, pique, rosace, urne):
        ob = f()
        P.export_fbx(ob, f'{OUT}/{ob.name}.fbx')
        stats[ob.name] = {'tris': len(ob.data.polygons), 'dim': [round(d, 2) for d in ob.dimensions]}
        print(ob.name, stats[ob.name])
    json.dump(stats, open(f'{OUT}/stats.json', 'w'), indent=1)
    bpy.ops.wm.save_as_mainfile(filepath=f'{OUT}/Cimetiere_Props.blend')
