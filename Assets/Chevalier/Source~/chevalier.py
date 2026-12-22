"""Le Chevalier au Cœur d'Engrenages : armure de plates, espadon, cœur mécanique noir à pulsations bleues.
Usage : python chevalier.py <dossier_sortie> [blend]
Toutes les pièces sont rigides et rattachées à un os (le boss est animé par code dans Unity)."""
import sys, os, math, random
import bpy, bmesh
from mathutils import Vector, Matrix, noise
sys.path.insert(0, os.path.dirname(__file__))
from kit import *
import kit

OUT = sys.argv[1] if len(sys.argv) > 1 else '/tmp/chevalier'
BLEND = sys.argv[2] if len(sys.argv) > 2 else None
os.makedirs(OUT, exist_ok=True)
reset()
random.seed(7)

# ------------------------------------------------------------------ squelette (coordonnées Blender, le chevalier regarde +Y)
HIPS = Vector((0, 0, 1.30))
TORSO = Vector((0, 0, 1.42))
NECK = Vector((0, 0, 2.02))
SH = 0.46            # demi-écart des épaules (carrure de colosse)
SHZ = 1.90
UPPER, LOWER = 0.48, 0.52   # bras longs : coude -> centre de la poigne
HIPX, HIPZ = 0.17, 1.22
THIGH, SHIN, ANKLE = 0.58, 0.56, 0.08
HEART = Vector((-0.085, 0.085, 1.74))
BACKV = Vector((0, -0.205, 1.72))
THROAT = Vector((0, 0.125, 1.975))

# Carrure : le buste, le bassin et les membres sont élargis après modélisation (voir « carrure » avant l'export).
TX, TY = 1.55, 1.35          # buste et bassin : largeur, épaisseur
ARM, LEG = 1.5, 1.45         # épaisseur des bras, des jambes
PAUL, GAUNT, SWORD = 1.6, 1.4, 1.3
def tb(v):
    return Vector((v[0] * TX, v[1] * TY, v[2]))

B = {}
def bone(name, parent, pivot, axes=None):
    B[name] = Bone(name, parent, pivot, axes)

bone('Racine', None, (0, 0, 0))
bone('Bassin', 'Racine', HIPS)
bone('Torse', 'Bassin', TORSO)
bone('Tete', 'Torse', NECK)
bone('Coeur', 'Torse', tb(HEART))
for s, sx in (('R', 1), ('L', -1)):
    bone('Bras_' + s, 'Torse', (sx * SH, 0, SHZ), LIMB_DOWN)
    bone('AvantBras_' + s, 'Bras_' + s, (sx * SH, 0, SHZ - UPPER), LIMB_DOWN)
    bone('Main_' + s, 'AvantBras_' + s, (sx * SH, 0, SHZ - UPPER - LOWER), LIMB_DOWN)
    bone('Cuisse_' + s, 'Bassin', (sx * HIPX, 0, HIPZ), LIMB_DOWN)
    bone('Jambe_' + s, 'Cuisse_' + s, (sx * HIPX, 0, HIPZ - THIGH), LIMB_DOWN)
    bone('Pied_' + s, 'Racine', (sx * HIPX, 0, ANKLE))
    # articulations : orientées à mi-chemin entre les deux segments (Unity : Slerp 0,5), elles couvrent le pli
    bone('Coude_' + s, 'Bras_' + s, (sx * SH, 0, SHZ - UPPER), LIMB_DOWN)
    bone('Genou_' + s, 'Cuisse_' + s, (sx * HIPX, 0, HIPZ - THIGH), LIMB_DOWN)
    bone('Tassette_' + s, 'Bassin', tb((sx * 0.13, 0.12, 1.27)))
bone('Arme', 'Main_R', (0, 0, 0))          # repère propre : lame +Y Blender, avant-bras vers +Z Blender
bone('Tabard_Av', 'Bassin', tb((0, 0.175, 1.38)))
bone('Tabard_Ar', 'Bassin', tb((0, -0.17, 1.38)))
bone('Cage', 'Torse', tb(HEART + Vector((0, 0.09, 0))))


def resample(prof, step=0.012):
    out = []
    for (r0, z0), (r1, z1) in zip(prof, prof[1:]):
        n = max(1, int(math.hypot(r1 - r0, z1 - z0) / step))
        for i in range(n):
            t = i / n
            out.append((r0 + (r1 - r0) * t, z0 + (z1 - z0) * t))
    out.append(prof[-1])
    return out


# ------------------------------------------------------------------ cuirasse
CUI_PROF = resample([(0.158, 1.36), (0.150, 1.42), (0.158, 1.50), (0.182, 1.60), (0.204, 1.70),
                     (0.212, 1.79), (0.200, 1.87), (0.165, 1.935), (0.118, 1.975)])
CUI_SX, CUI_SY = 1.2, 0.84


def cuirass_deform(p, th, j):
    x, y, z = p
    if y > 0:  # arête centrale (tapul) et ventre bombé
        k = math.exp(-(x / 0.045) ** 2) * min(1, max(0, (z - 1.40) / 0.12)) * min(1, max(0, (1.93 - z) / 0.1))
        y += 0.022 * k
    else:      # dos plus plat
        y *= 0.92
    return Vector((x, y, z))


def cuirass_point(th, z, push=0.0):
    """Point de la surface de la cuirasse (pour poser veines et rivets)."""
    for (r0, z0), (r1, z1) in zip(CUI_PROF, CUI_PROF[1:]):
        if z0 <= z <= z1:
            r = r0 + (r1 - r0) * (z - z0) / max(1e-6, z1 - z0)
            break
    else:
        r = CUI_PROF[-1][0]
    p = Vector((math.sin(th) * r * CUI_SX, math.cos(th) * r * CUI_SY, z))
    p = cuirass_deform(p, th, 0)
    n = Vector((math.sin(th) / CUI_SX, math.cos(th) / CUI_SY, 0)).normalized()
    return p + n * push


HOLE_C, HOLE_RX, HOLE_RZ = Vector((-0.085, 0, 1.745)), 0.078, 0.088
def in_hole(c, margin=0.0):
    return c.y > 0 and ((c.x - HOLE_C.x) / (HOLE_RX + margin)) ** 2 + ((c.z - HOLE_C.z) / (HOLE_RZ + margin)) ** 2 < 1


part('Cuirasse', 'Torse')
bm = lathe(CUI_PROF, n=72, sx=CUI_SX, sy=CUI_SY, deform=cuirass_deform)
cut_faces(bm, in_hole)
dent(bm, 0.004, 9, 1.0)
obj_from_bm(bm, 'cuirasse', 'acier', thick=0.008, bevel=0.002, angle=50)
# lèvre autour du trou (le métal a été arraché vers l'extérieur)
pts = []
for i in range(25):
    a = TAU * i / 24
    x = HOLE_C.x + math.cos(a) * (HOLE_RX + 0.004)
    z = HOLE_C.z + math.sin(a) * (HOLE_RZ + 0.004)
    th = math.asin(max(-1, min(1, x / (0.21 * CUI_SX))))
    pts.append(tuple(cuirass_point(th, z, 0.006 + 0.004 * noise.noise(Vector((a * 3, 0, 0))))))
tube(pts, 0.0075, 'levre', 'acier_clair', res=6)
# plastron inférieur (pansière) qui chevauche le ventre
bm = lathe(resample([(0.172, 1.40), (0.178, 1.46), (0.186, 1.53), (0.192, 1.565)]), n=56, a0=-1.25, a1=1.25,
           sx=CUI_SX * 1.02, sy=CUI_SY * 1.06, deform=cuirass_deform)
obj_from_bm(bm, 'pansiere', 'acier', thick=0.006, bevel=0.002, angle=50)
# bordures roulées (encolure, emmanchures)
tube([tuple(cuirass_point(TAU * i / 40, 1.972, 0.004)) for i in range(41)], 0.009, 'encolure', 'acier_clair', res=4)
for s in (1, -1):
    tube([tuple(Vector((s * 0.235, 0, 1.83)) + Vector((s * 0.03 * math.cos(a), 0.12 * math.sin(a) * 0.9, 0.11 * math.cos(a)))) for a in [i * TAU / 24 for i in range(25)]],
         0.008, 'emmanchure', 'acier_clair', res=4)
# rivets le long de la pansière
rivets([cuirass_point(th, 1.552, 0.012) for th in [-1.1 + 2.2 * i / 14 for i in range(15)]], 0.0065, 'rivets_p', 'acier_clair')
# veines bleues : fissures qui partent du cœur et courent sur la cuirasse
random.seed(3)
for v in range(11):
    a = random.uniform(0, TAU)
    th = math.asin(max(-1, min(1, (HOLE_C.x + math.cos(a) * HOLE_RX) / (0.21 * CUI_SX))))
    z = HOLE_C.z + math.sin(a) * HOLE_RZ
    dth, dz = math.cos(a) * 0.05, math.sin(a) * 0.012
    path = []
    L = random.randint(9, 16)
    for k in range(L):
        path.append(tuple(cuirass_point(th, z, 0.0045)))
        dth += random.uniform(-0.05, 0.05)
        dz += random.uniform(-0.012, 0.012)
        th += dth * 0.55
        z = min(1.93, max(1.43, z + dz * 1.6 + math.sin(a) * 0.01))
    tube(path, 0.0032, f'veine{v}', 'lueur', res=3, taper=[1.4 - 0.9 * k / L for k in range(L)])

# ------------------------------------------------------------------ dos : valve (point faible phase 1) et conduits
part('Valve', 'Torse')
obj_from_bm(cyl(0.048, 0.17, 24, BACKV), 'valve', 'acier', bevel=0.004, angle=40)
obj_from_bm(cyl(0.05, 0.05, 24, BACKV + Vector((0, 0, 0.0))), 'valve_verre', 'lueur_douce', smooth=True)
for dz in (-0.075, 0.075):
    obj_from_bm(cyl(0.056, 0.02, 24, BACKV + Vector((0, 0, dz))), 'valve_bague', 'acier_clair', bevel=0.003)
for dz in (-0.045, 0.045):
    obj_from_bm(cyl(0.052, 0.012, 24, BACKV + Vector((0, 0, dz))), 'valve_cerclage', 'acier_clair', bevel=0.002)
for s in (1, -1):
    tube([tuple(BACKV + Vector((s * 0.02, 0.0, 0.09))), (s * 0.05, -0.19, 1.86), (s * 0.11, -0.12, 1.965),
          (s * 0.12, 0.02, 1.985), (s * 0.08, 0.15, 1.92), (HOLE_C.x + s * 0.03, 0.18, HOLE_C.z + HOLE_RZ + 0.01)],
         0.006, 'conduit', 'conduit', res=8)
part('Torse_Gorgerin', 'Torse')
# gorgerin : lames autour du cou + port lumineux à la gorge (point faible phase 2)
for i, (z0, z1, r) in enumerate(((1.955, 2.0, 0.118), (1.99, 2.035, 0.108), (2.025, 2.07, 0.099))):
    bm = lathe(resample([(r + 0.012, z0), (r + 0.004, (z0 + z1) / 2), (r - 0.006, z1)], 0.01), n=48, sx=1.12, sy=1.0)
    dent(bm, 0.002, 14, i)
    obj_from_bm(bm, 'gorgerin', 'acier', thick=0.005, bevel=0.0015, angle=50)
obj_from_bm(cyl(0.022, 0.03, 20, THROAT, axis='Y'), 'gorge_port', 'acier_clair', bevel=0.003)
obj_from_bm(cyl(0.016, 0.034, 20, THROAT, axis='Y'), 'gorge_verre', 'lueur_douce')
# col de tissu rabattu (camail) sous le gorgerin
bm = lathe(resample([(0.24, 1.84), (0.2, 1.9), (0.155, 1.955), (0.13, 1.985)], 0.01), n=60, a0=0.55, a1=TAU - 0.55,
           sx=1.12, sy=0.92, deform=lambda p, th, j: p + Vector((0, 0, -0.03 * (noise.noise(Vector((th * 3, 0, 0))) + 0.5) if j == 0 else 0)))
obj_from_bm(bm, 'camail', 'tissu', thick=0.012, offset=0.0)

# ------------------------------------------------------------------ cage d'os de fer devant le cœur (arrachée en phase 3)
for i, dz in enumerate((-0.055, -0.018, 0.02, 0.057)):
    part(f'Cage_{i}', 'Cage')
    w = HOLE_RX * math.sqrt(max(0.05, 1 - (dz / HOLE_RZ) ** 2)) + 0.012
    z = HOLE_C.z + dz
    p0 = cuirass_point(math.asin((HOLE_C.x - w) / (0.21 * CUI_SX)), z, 0.004)
    p1 = cuirass_point(math.asin((HOLE_C.x + w) / (0.21 * CUI_SX)), z, 0.004)
    mid = (p0 + p1) / 2 + Vector((0, 0.022, -0.006 * i))
    tube([tuple(p0), tuple((p0 + mid) / 2 + Vector((0, 0.008, 0))), tuple(mid), tuple((p1 + mid) / 2 + Vector((0, 0.008, 0))), tuple(p1)],
         0.0065, 'cote', 'acier', res=6)
part('Cage_Sternum', 'Cage')
tube([tuple(cuirass_point(math.asin(HOLE_C.x / (0.21 * CUI_SX)), HOLE_C.z + HOLE_RZ + 0.005, 0.004)),
      tuple(HOLE_C + Vector((0, 0.205, 0))), tuple(cuirass_point(math.asin(HOLE_C.x / (0.21 * CUI_SX)), HOLE_C.z - HOLE_RZ - 0.005, 0.004))],
     0.007, 'sternum', 'acier_clair', res=6)

# ------------------------------------------------------------------ le cœur mécanique
def heart_bms(c):
    """Cœur anatomique en plaques noires : deux ventricules, pointe inclinée, aorte et veines caves en tuyaux."""
    bms = []
    bm = uvsphere(0.07, (0, 0, 0), 40, 28)
    for v in bm.verts:
        x, y, z = v.co
        k = 1 + 0.55 * min(0, z / 0.07)              # pointe vers le bas
        x, y = x * k, y * k * 0.86
        x -= 0.025 * min(0, z / 0.07) ** 2            # pointe qui part vers la gauche du corps
        x += 0.008 * math.sin(v.co.z * 40)            # sillon interventriculaire
        z *= 1.12
        v.co = Vector((x, y, z))
    dent(bm, 0.003, 30, 2)
    bms.append(('acier', bm))
    return bms


def build_heart(prefix, center):
    c = Vector(center)
    for m, bm in heart_bms(c):
        transform_bm(bm, Matrix.Translation(c) @ Matrix.Rotation(math.radians(-14), 4, 'Y'))
        obj_from_bm(bm, prefix + '_coque', 'coeur', bevel=0.0, angle=60)
    # coutures lumineuses entre les plaques (méridiens + ceinture)
    for k in range(5):
        a = -1.2 + k * 0.6
        pts = []
        for i in range(13):
            t = -1.25 + 2.5 * i / 12
            r = 0.071 * (1 + 0.55 * min(0, math.sin(t)))
            p = Vector((math.sin(a) * math.cos(t) * r, math.cos(a) * math.cos(t) * r * 0.86 + 0.0035, math.sin(t) * 0.0784))
            p.x -= 0.025 * min(0, math.sin(t)) ** 2
            pts.append(tuple(Matrix.Translation(c) @ Matrix.Rotation(math.radians(-14), 4, 'Y') @ p))
        tube(pts, 0.0022, prefix + '_couture', 'lueur', res=4)
    # hublot : lunette, engrenages et noyau bleu
    w = c + Vector((0.012, 0.058, 0.012))
    rot = Matrix.Rotation(math.radians(-90), 4, 'X')  # disques face à +Y
    for r, h, m, dy in ((0.032, 0.012, 'acier_clair', 0.0), (0.024, 0.004, 'lueur', -0.006)):
        bm = cyl(r, h, 32)
        transform_bm(bm, Matrix.Translation(w + Vector((0, dy, 0))) @ rot)
        obj_from_bm(bm, prefix + '_hublot', m, bevel=0.0015 if m != 'lueur' else 0, angle=40)
    for gx, gz, gr, n in ((0.008, 0.006, 0.014, 12), (-0.011, -0.008, 0.009, 9)):
        bm = cyl(gr, 0.004, 24)
        for i in range(n):
            a = TAU * i / n
            t = box((0.005, 0.004, 0.006), (math.cos(a) * gr, math.sin(a) * gr, 0), Matrix.Rotation(a, 3, 'Z'))
            me = bpy.data.meshes.new('t'); t.to_mesh(me); t.free(); bm.from_mesh(me); bpy.data.meshes.remove(me)
        transform_bm(bm, Matrix.Translation(w + Vector((gx, 0.006, gz))) @ rot)
        obj_from_bm(bm, prefix + '_engrenage', 'laiton', bevel=0.0, angle=30)
    bm = lathe([(0.033, -0.004), (0.036, 0.0), (0.033, 0.006), (0.028, 0.008)], n=32)
    transform_bm(bm, Matrix.Translation(w + Vector((0, 0.008, 0))) @ rot)
    obj_from_bm(bm, prefix + '_lunette', 'acier_clair', bevel=0.0)
    # gros vaisseaux : aorte (crosse), artère pulmonaire, veines caves
    tube([tuple(c + Vector(p)) for p in ((0.005, 0.0, 0.06), (0.008, 0.0, 0.1), (-0.015, -0.01, 0.125), (-0.04, -0.02, 0.11), (-0.05, -0.025, 0.08))],
         0.0135, prefix + '_aorte', 'acier', res=8)
    tube([tuple(c + Vector(p)) for p in ((0.02, 0.02, 0.055), (0.035, 0.03, 0.09), (0.06, 0.015, 0.105))], 0.011, prefix + '_pulmo', 'acier', res=8)
    tube([tuple(c + Vector(p)) for p in ((-0.035, -0.02, 0.04), (-0.05, -0.035, 0.07), (-0.05, -0.04, 0.1))], 0.009, prefix + '_cave', 'conduit', res=8)
    for p in ((0.008, 0.0, 0.095), (0.035, 0.03, 0.09), (-0.05, -0.035, 0.07)):
        obj_from_bm(cyl(0.0165, 0.008, 16, c + Vector(p)), prefix + '_collier', 'acier_clair', bevel=0.001)
    # pistons latéraux
    for s in (1, -1):
        p0 = c + Vector((s * 0.06, -0.01, 0.03)); p1 = c + Vector((s * 0.05, 0.0, -0.035))
        tube([tuple(p0), tuple(p1)], 0.0075, prefix + '_piston', 'acier_clair', res=2)
        tube([tuple(p0 + (p1 - p0) * 0.5), tuple(p1 + (p1 - p0) * 0.15)], 0.0048, prefix + '_tige', 'laiton', res=2)
    rivets([c + Vector((math.sin(a) * 0.066, math.cos(a) * 0.058, 0.03)) for a in [i * TAU / 10 for i in range(10)]], 0.0035, prefix + '_rivets', 'acier_clair')


part('Coeur', 'Coeur')
build_heart('coeur', HEART)

# ------------------------------------------------------------------ casque (armet à visière en bec), aucun visage visible
part('Casque', 'Tete')
HZ = 2.0
def skull_deform(p, th, j):
    x, y, z = p
    if y < 0 and z < HZ + 0.09:          # couvre-nuque évasé
        f = (HZ + 0.09 - z) / 0.09
        x *= 1 + 0.18 * f; y *= 1 + 0.3 * f
    return Vector((x, y, z))
SKULL = resample([(0.098, HZ + 0.005), (0.108, HZ + 0.05), (0.121, HZ + 0.11), (0.127, HZ + 0.18), (0.124, HZ + 0.25),
                  (0.112, HZ + 0.31), (0.088, HZ + 0.36), (0.055, HZ + 0.392), (0.0, HZ + 0.405)])
bm = lathe(SKULL, n=64, sx=0.93, sy=1.1, deform=skull_deform)
cut_faces(bm, lambda c: c.y > 0.05 and HZ + 0.21 < c.z < HZ + 0.25 and abs(c.x) < 0.08)  # fente des yeux
dent(bm, 0.0025, 11, 4)
obj_from_bm(bm, 'crane', 'acier', thick=0.006, bevel=0.0015, angle=50)
# intérieur : obscurité totale + une lueur froide tout au fond
obj_from_bm(sphere(0.1, (0, 0.0, HZ + 0.2), 3, (0.85, 0.95, 1.2)), 'vide', 'vide')
obj_from_bm(sphere(0.007, (-0.032, 0.07, HZ + 0.212), 2), 'oeil_g', 'lueur')
obj_from_bm(sphere(0.006, (0.034, 0.07, HZ + 0.212), 2), 'oeil_d', 'lueur')


def visor_deform(zc, beak):
    def f(p, th, j):
        x, y, z = p
        c = max(0.0, math.cos(th))
        y += beak * c ** 6 * math.exp(-((z - zc) / 0.07) ** 2)
        return Vector((x, y, z))
    return f


for nm, prof, beak in (('visiere_haute', [(0.131, HZ + 0.249), (0.135, HZ + 0.275), (0.13, HZ + 0.31)], 0.02),
                       ('visiere_basse', [(0.127, HZ + 0.035), (0.135, HZ + 0.08), (0.138, HZ + 0.13), (0.137, HZ + 0.18), (0.133, HZ + 0.222)], 0.075)):
    bm = lathe(resample(prof, 0.008), n=48, a0=-1.35, a1=1.35, sx=0.95, sy=1.12, deform=visor_deform(HZ + 0.17, beak))
    if nm == 'visiere_basse':  # fentes de respiration
        cut_faces(bm, lambda c: c.x > 0.02 and c.y > 0.08 and HZ + 0.07 < c.z < HZ + 0.15 and int((c.z - HZ) / 0.013) % 2 == 0 and c.x < 0.09)
    dent(bm, 0.002, 13, 5 if beak > 0.05 else 6)
    obj_from_bm(bm, nm, 'acier', thick=0.005, bevel=0.0015, angle=50)
# arête sommitale (crête)
crest = [(0.0, -0.13, HZ + 0.24), (0.0, -0.1, HZ + 0.36), (0.0, 0.0, HZ + 0.43), (0.0, 0.08, HZ + 0.39), (0.0, 0.125, HZ + 0.3)]
tube(crest, 0.007, 'crete', 'acier_clair', res=8)
for s in (1, -1):  # pivots de visière
    obj_from_bm(cyl(0.016, 0.012, 20, (s * 0.124, 0.0, HZ + 0.2), axis='X'), 'pivot', 'acier_clair', bevel=0.002)
rivets([(math.sin(a) * 0.112 * 0.93, math.cos(a) * 0.112 * 1.1, HZ + 0.05) for a in [math.pi * 0.35 + i * 0.25 for i in range(11)]], 0.004, 'rivets_c', 'acier_clair')
# fêlure lumineuse sur la tempe gauche
tube([(-0.1, 0.06, HZ + 0.27), (-0.11, 0.03, HZ + 0.3), (-0.105, -0.01, HZ + 0.33), (-0.085, -0.04, HZ + 0.355)], 0.0028, 'felure', 'lueur', res=3)

# ------------------------------------------------------------------ épaulières (sur l'os du bras), canons, cubitières, gantelets
def pauldron(s):
    part('Epaule_' + ('R' if s > 0 else 'L'), 'Bras_' + ('R' if s > 0 else 'L'))
    c = Vector((s * SH, 0, SHZ))
    M = Matrix.Translation(c + Vector((s * 0.0, 0, 0.03))) @ Matrix.Rotation(math.radians(-s * 16), 4, 'Y') @ Matrix.Scale(0.8, 4)
    bm = lathe(resample([(0.0, 0.1), (0.07, 0.093), (0.12, 0.07), (0.158, 0.03), (0.172, -0.01), (0.176, -0.03)], 0.01),
               n=48, sx=1.0, sy=1.06)
    dent(bm, 0.003, 10, 7 + s)
    obj_from_bm(transform_bm(bm, M), 'spalliere', 'acier', thick=0.007, bevel=0.002, angle=50)
    for i in range(4):
        z0 = -0.035 - i * 0.045
        a0 = math.pi / 2 * s - 1.75
        bm = lathe(resample([(0.178 + i * 0.006, z0 + 0.012), (0.182 + i * 0.007, z0 - 0.02), (0.178 + i * 0.008, z0 - 0.052)], 0.01),
                   n=36, a0=a0, a1=a0 + 3.5, sx=1.0, sy=1.06)
        dent(bm, 0.002, 12, i + s * 3)
        obj_from_bm(transform_bm(bm, M), 'lame', 'acier', thick=0.006, bevel=0.0015, angle=50)
        rivets([M @ Vector((math.sin(a) * (0.186 + i * 0.007), math.cos(a) * (0.186 + i * 0.007) * 1.06, z0 - 0.005))
                for a in (math.pi / 2 * s - 1.2, math.pi / 2 * s, math.pi / 2 * s + 1.2)], 0.0055, 'rivet', 'acier_clair')
    # garde-cou relevée (haute-pièce)
    hp = [M @ Vector((-s * 0.07, y, 0.09 - 1.2 * y * y)) for y in (-0.13, -0.065, 0.0, 0.065, 0.13)]
    tube([tuple(p) for p in hp], 0.006, 'hautepiece', 'acier_clair', res=6)
    bm = lathe([(0.0, 0.0), (0.06, -0.01)], n=6)  # pointe décorative
    # canon d'arrière-bras : descend jusqu'au coude (il s'emboîte sous la cubitière)
    side = 'R' if s > 0 else 'L'
    part('BrasArmure_' + side, 'Bras_' + side)
    bm = lathe(resample([(0.074, SHZ - 0.05), (0.072, SHZ - 0.2), (0.066, SHZ - 0.34), (0.06, SHZ - UPPER + 0.005)], 0.015), n=36, sx=1.0, sy=1.0)
    transform_bm(bm, Matrix.Translation((s * SH, 0, 0)))
    dent(bm, 0.002, 12, 9 + s)
    obj_from_bm(bm, 'canon', 'acier', thick=0.005, bevel=0.0015, angle=50)
    for z in (SHZ - 0.12, SHZ - 0.25):
        obj_from_bm(cyl(0.071, 0.016, 32, (s * SH, 0, z)), 'sangle', 'cuir', bevel=0.002)
    # rotule d'épaule (cotte de mailles) : comble l'aisselle quand le bras se lève
    obj_from_bm(sphere(0.088, (s * SH, -0.005, SHZ - 0.01), 3), 'rotule_epaule', 'maille')
    # coude : rotule de mailles + cubitière à ailette, sur l'os « Coude » (mi-angle bras/avant-bras)
    E = Vector((s * SH, 0, SHZ - UPPER))
    part('Coude_' + side, 'Coude_' + side)
    obj_from_bm(sphere(0.064, E, 3), 'rotule_coude', 'maille')
    bm = lathe(resample([(0.0, 0.082), (0.05, 0.074), (0.074, 0.042), (0.082, 0.0), (0.08, -0.012)], 0.01), n=32, sx=1.0, sy=0.95)
    transform_bm(bm, Matrix.Translation(E + Vector((0, -0.022, 0))) @ Matrix.Rotation(math.radians(90), 4, 'X'))
    obj_from_bm(bm, 'cubitiere', 'acier', thick=0.006, bevel=0.0015, angle=50)
    w = sphere(0.08, E + Vector((s * 0.062, -0.03, 0)), 2, (0.18, 1.0, 1.0))
    obj_from_bm(w, 'ailette', 'acier', bevel=0.0, angle=60)
    rivets([E + Vector((0, -0.1, 0))], 0.008, 'rivet', 'acier_clair')
    # avant-bras : canon qui remonte dans la rotule du coude
    part('AvantBrasArmure_' + side, 'AvantBras_' + side)
    bm = lathe(resample([(0.058, E.z - 0.005), (0.064, E.z - 0.06), (0.064, E.z - 0.18), (0.054, E.z - 0.32), (0.052, E.z - 0.36)], 0.015), n=36)
    transform_bm(bm, Matrix.Translation((E.x, 0, 0)))
    dent(bm, 0.002, 12, 11 + s)
    obj_from_bm(bm, 'canon_av', 'acier', thick=0.005, bevel=0.0015, angle=50)
    # poignet : rotule sous la manchette du gantelet
    obj_from_bm(sphere(0.05, (E.x, 0, E.z - 0.385), 3), 'rotule_poignet', 'maille')
    tube([(E.x + s * 0.045, 0.035, E.z - 0.09), (E.x + s * 0.055, 0.01, E.z - 0.2), (E.x + s * 0.046, -0.02, E.z - 0.33)], 0.0028, 'veine_bras', 'lueur', res=4)


for s in (1, -1):
    pauldron(s)


def gauntlet_cuff(M, flare=0.078):
    bm = lathe(resample([(0.05, 0.0), (0.06, 0.05), (flare, 0.11)], 0.012), n=32)
    obj_from_bm(transform_bm(bm, M), 'manchette', 'acier', thick=0.005, bevel=0.0015, angle=50)


def finger(M, length, curl, name, mat='acier', r=0.0105, segs=(0.42, 0.33, 0.25)):
    """Doigt de gantelet : 3 phalanges en plaques qui se recouvrent, recourbées de curl (radians) chacune."""
    T = M.copy()
    for k, f in enumerate(segs):
        l = length * f
        bm = box((r * 2.0, l * 1.15, r * 1.6), (0, l * 0.5, 0))
        obj_from_bm(transform_bm(bm, T), name, mat, bevel=0.003, bevel_seg=2, angle=40)
        T = T @ Matrix.Translation((0, l, 0)) @ Matrix.Rotation(-curl, 4, 'X')
        r *= 0.92


# gantelet gauche : main griffue entrouverte (au bout de l'avant-bras)
part('Gantelet_L', 'AvantBras_L')
W = Vector((-SH, 0, SHZ - UPPER - LOWER))  # centre de la paume
gauntlet_cuff(Matrix.Translation(W + Vector((0, 0, 0.1))) @ Matrix.Rotation(math.pi, 4, 'X'))
obj_from_bm(box((0.04, 0.095, 0.1), W + Vector((0, 0.0, 0.035))), 'paume', 'cuir', bevel=0.012, angle=30)
obj_from_bm(box((0.05, 0.1, 0.085), W + Vector((-0.012, 0.0, 0.04))), 'dos_main', 'acier', bevel=0.008, angle=40)
for i, (dy, ln) in enumerate(((0.035, 0.11), (0.012, 0.12), (-0.012, 0.115), (-0.034, 0.095))):
    M = Matrix.Translation(W + Vector((-0.005, dy, -0.012))) @ Matrix.Rotation(math.radians(90), 4, 'X') @ Matrix.Rotation(math.radians(180), 4, 'Z')
    M = Matrix.Translation(W + Vector((-0.005, dy, -0.012))) @ Matrix.Rotation(math.radians(-90), 4, 'X')
    M = M @ Matrix.Rotation(math.radians(-8), 4, 'Z')
    finger(Matrix.Translation(W + Vector((-0.005, dy, -0.012))) @ Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, -1, 0, 0), (0, 0, 0, 1))) @ Matrix.Rotation(math.radians(-6), 4, 'Z'),
           ln, math.radians(28), 'doigt')
finger(Matrix.Translation(W + Vector((0.025, 0.04, 0.02))) @ Matrix.Rotation(math.radians(-150), 4, 'X') @ Matrix.Rotation(math.radians(30), 4, 'Z'), 0.085, math.radians(20), 'pouce', segs=(0.5, 0.5))

# ------------------------------------------------------------------ arme : espadon noirci (repère de l'arme : lame +Y, avant-bras +Z)
part('Epee', 'Arme')
def blade():
    bm = bmesh.new()
    rings = []
    y0, y1 = 0.115, 1.72
    n = 70
    random.seed(11)
    nicks = [(random.uniform(0.3, 1.5), random.uniform(0.004, 0.012), random.choice((1, -1))) for _ in range(9)]
    for i in range(n + 1):
        t = i / n
        y = y0 + (y1 - y0) * t
        w = 0.056 * (1 - 0.3 * t) if t < 0.92 else 0.056 * 0.72 * (1 - (t - 0.92) / 0.08) ** 0.8
        w = max(w, 0.0008)
        th = 0.0075 * (1 - 0.5 * t) + 0.0006
        wu, wd = w, w
        for (ny, d, side) in nicks:
            k = math.exp(-((y - ny) / 0.012) ** 2) * d
            if side > 0: wu -= k
            else: wd -= k
        sec = [(0, wu), (th, wu * 0.55), (th * 0.75, 0.006), (th * 0.75, -0.006), (th, -wd * 0.55), (0, -wd),
               (-th, -wd * 0.55), (-th * 0.75, -0.006), (-th * 0.75, 0.006), (-th, wu * 0.55)]
        rings.append([bm.verts.new((x, y, z)) for x, z in sec])
    for a, b in zip(rings, rings[1:]):
        for k in range(len(a)):
            bm.faces.new((a[k], b[k], b[(k + 1) % len(a)], a[(k + 1) % len(a)]))
    bm.faces.new(rings[0][::-1])
    tip = bm.verts.new((0, y1 + 0.03, 0))
    for k in range(len(rings[-1])):
        bm.faces.new((rings[-1][k], tip, rings[-1][(k + 1) % len(rings[-1])]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm
obj_from_bm(blade(), 'lame', 'acier_lame', angle=25)
# gorge (fuller) lumineuse, visible à partir de la phase 2
for sx in (1, -1):
    bm = bmesh.new()
    vs = []
    for i in range(30):
        y = 0.16 + 1.1 * i / 29
        th = (0.0075 * (1 - 0.5 * (y - 0.115) / 1.6) + 0.0006) * 0.75 + 0.0004
        vs.append((bm.verts.new((sx * th, y, 0.0045)), bm.verts.new((sx * th, y, -0.0045))))
    for (a, b), (c, d) in zip(vs, vs[1:]):
        bm.faces.new((a, c, d, b) if sx > 0 else (a, b, d, c))
    obj_from_bm(bm, 'gorge', 'rune', smooth=False)
# garde : quillons recourbés vers la lame
tube([(0.0, 0.1, -0.2), (0.0, 0.09, -0.12), (0.0, 0.1, 0.0), (0.0, 0.09, 0.12), (0.0, 0.1, 0.2)], 0.012, 'garde', 'acier',
     res=8, taper=[0.6, 1.0, 1.3, 1.0, 0.6])
for s in (1, -1):
    obj_from_bm(sphere(0.016, (0, 0.13, s * 0.205), 2), 'quillon', 'acier_clair')
obj_from_bm(box((0.03, 0.07, 0.07), (0, 0.105, 0)), 'ecusson', 'acier_clair', bevel=0.008, angle=30)
obj_from_bm(cyl(0.011, 0.018, 16, (0, 0.105, 0), axis='X'), 'gemme', 'lueur_douce')
# fusée longue (deux mains) avec bandes de cuir
obj_from_bm(cyl(0.017, 0.36, 20, (0, -0.1, 0), axis='Y', r2=0.015), 'fusee', 'cuir', bevel=0.0)
for i in range(10):
    obj_from_bm(cyl(0.0185, 0.012, 20, (0, 0.06 - i * 0.034, 0), axis='Y'), 'bande', 'cuir', bevel=0.003)
obj_from_bm(cyl(0.032, 0.022, 24, (0, -0.3, 0), axis='Y'), 'pommeau', 'acier_clair', bevel=0.006, angle=30)
obj_from_bm(cyl(0.012, 0.03, 12, (0, -0.325, 0), axis='Y'), 'pommeau_bout', 'acier', bevel=0.003)
# gantelet droit : poing serré autour de la fusée
part('Gantelet_R', 'Arme')
gauntlet_cuff(Matrix.Translation((0, 0, -0.06)) @ Matrix.Rotation(math.pi, 4, 'X'))
obj_from_bm(box((0.085, 0.095, 0.06), (0, 0.0, -0.035)), 'paume_r', 'cuir', bevel=0.014, angle=30)
for i, y in enumerate((0.032, 0.011, -0.011, -0.032)):
    bm = lathe([(0.03, -0.009), (0.033, 0.0), (0.03, 0.009)], n=20, a0=-2.2, a1=1.3)
    transform_bm(bm, Matrix.Translation((0, y, 0)) @ Matrix.Rotation(math.radians(90), 4, 'Y') @ Matrix.Rotation(math.radians(90), 4, 'X') @ Matrix.Rotation(math.pi / 2, 4, 'Y'))
    bm2 = lathe([(0.026, -0.0105), (0.032, -0.006), (0.033, 0.0), (0.032, 0.006), (0.026, 0.0105)], n=20, a0=-1.4, a1=2.3)
    transform_bm(bm2, Matrix.Translation((0, y, 0)) @ Matrix.Rotation(math.radians(-90), 4, 'X'))
    obj_from_bm(bm2, 'phalanges', 'acier', thick=0.006, offset=1.0, bevel=0.0015, angle=40)
obj_from_bm(box((0.055, 0.1, 0.04), (0.0, 0.0, -0.06)), 'dos_main_r', 'acier', bevel=0.01, angle=40)
finger(Matrix.Translation((0.03, 0.045, -0.03)) @ Matrix.Rotation(math.radians(-60), 4, 'Z'), 0.07, math.radians(40), 'pouce_r', segs=(0.5, 0.5))

# ------------------------------------------------------------------ bassin : ceinture, faltes, cotte de mailles, tassettes, tabards
part('Bassin', 'Bassin')
bm = lathe(resample([(0.172, 1.395), (0.176, 1.44)], 0.01), n=56, sx=1.25, sy=0.82)
obj_from_bm(bm, 'ceinture', 'cuir', thick=0.008, offset=1.0, bevel=0.0)
obj_from_bm(box((0.07, 0.02, 0.06), (0.0, 0.15, 1.418)), 'boucle', 'acier_clair', bevel=0.004, angle=30)
for i, (z0, r) in enumerate(((1.40, 0.186), (1.345, 0.196), (1.29, 0.206))):
    bm = lathe(resample([(r - 0.006, z0), (r, z0 - 0.03), (r + 0.004, z0 - 0.062)], 0.01), n=56, a0=-2.3, a1=2.3, sx=1.22, sy=0.86)
    dent(bm, 0.0025, 11, 20 + i)
    obj_from_bm(bm, 'falte', 'acier', thick=0.006, bevel=0.0015, angle=50)
bm = lathe(resample([(0.205, 1.25), (0.225, 1.15), (0.245, 1.06)], 0.012), n=64, sx=1.18, sy=0.92,
           deform=lambda p, th, j: p + Vector((0, 0, 0.015 * noise.noise(Vector((th * 4, 0, 0))) if j == 0 else 0)) if False else p)
obj_from_bm(bm, 'mailles', 'maille', thick=0.006)
for s in (1, -1):
    part('Tassette_' + ('R' if s > 0 else 'L'), 'Tassette_' + ('R' if s > 0 else 'L'))
    for i in range(3):
        z = 1.25 - i * 0.065
        c = Vector((s * 0.13, 0.12 + 0.012 * i, z))
        bm = lathe(resample([(0.13, 0.03), (0.135, -0.02), (0.132, -0.045)], 0.01), n=20, a0=-0.55, a1=0.55, sx=1.0, sy=1.0)
        transform_bm(bm, Matrix.Translation(c + Vector((0, -0.12, 0))) @ Matrix.Rotation(math.radians(s * 12), 4, 'Z'))
        dent(bm, 0.002, 12, 30 + i * s)
        obj_from_bm(bm, 'tassette', 'acier', thick=0.006, bevel=0.0015, angle=50)
    rivets([(s * 0.13 + s * 0.035, 0.135, 1.245), (s * 0.13 - s * 0.035, 0.135, 1.245)], 0.005, 'rivet', 'acier_clair')


def tabard(name, y, sign):
    part(name, name)
    bm = bmesh.new()
    rows, cols = 12, 9
    random.seed(len(name))
    cut = [random.uniform(0.0, 0.22) for _ in range(cols)]
    grid = []
    for r in range(rows + 1):
        row = []
        for c in range(cols):
            u = c / (cols - 1)
            x = (u - 0.5) * 0.26 * (1 + 0.25 * r / rows)
            t = r / rows
            z = 1.39 - t * (0.78 - cut[c])
            yy = y + sign * (0.02 * t + 0.03 * math.sin(u * math.pi) * t)
            row.append(bm.verts.new((x, yy, z)))
        grid.append(row)
    for r in range(rows):
        for c in range(cols - 1):
            bm.faces.new((grid[r][c], grid[r + 1][c], grid[r + 1][c + 1], grid[r][c + 1]))
    uv = bm.loops.layers.uv.new()
    for f in bm.faces:
        for l in f.loops:
            l[uv].uv = (l.vert.co.x / 0.34 + 0.5, (1.39 - l.vert.co.z) / 0.78)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    obj_from_bm(bm, name, 'tissu', thick=0.006, offset=0.0)


tabard('Tabard_Av', 0.185, 1)
tabard('Tabard_Ar', -0.175, -1)

# ------------------------------------------------------------------ jambes
for s in (1, -1):
    side = 'R' if s > 0 else 'L'
    part('CuisseArmure_' + side, 'Cuisse_' + side)
    x = s * HIPX
    bm = lathe(resample([(0.108, HIPZ - 0.02), (0.104, HIPZ - 0.2), (0.09, HIPZ - 0.4), (0.078, HIPZ - 0.52), (0.07, HIPZ - THIGH + 0.01)], 0.015), n=40,
               a0=-1.9, a1=1.9, sx=1.0, sy=1.05, deform=lambda p, th, j: p + Vector((0, 0.012 * math.exp(-(p.x / 0.03) ** 2), 0)))
    transform_bm(bm, Matrix.Translation((x, 0, 0)))
    dent(bm, 0.002, 12, 40 + s)
    obj_from_bm(bm, 'cuissot', 'acier', thick=0.006, bevel=0.0015, angle=50)
    bm = lathe(resample([(0.098, HIPZ - 0.04), (0.08, HIPZ - 0.5), (0.072, HIPZ - THIGH + 0.02)], 0.02), n=24, a0=1.9, a1=TAU - 1.9)
    transform_bm(bm, Matrix.Translation((x, 0, 0)))
    obj_from_bm(bm, 'cuisse_cuir', 'cuir', thick=0.006)
    # rotule de hanche (mailles) : comble le haut de cuisse quand il lève la jambe
    obj_from_bm(sphere(0.105, (x, 0, HIPZ - 0.01), 3), 'rotule_hanche', 'maille')
    # genou : rotule + genouillère à ailette sur l'os « Genou » (mi-angle cuisse/jambe)
    K = Vector((x, 0, HIPZ - THIGH))
    part('Genou_' + side, 'Genou_' + side)
    obj_from_bm(sphere(0.078, K, 3), 'rotule_genou', 'maille')
    bm = lathe(resample([(0.0, 0.092), (0.055, 0.083), (0.085, 0.048), (0.096, 0.0), (0.094, -0.014)], 0.01), n=32, sx=1.0, sy=0.92)
    transform_bm(bm, Matrix.Translation(K + Vector((0, 0.022, 0))) @ Matrix.Rotation(math.radians(-90), 4, 'X'))
    obj_from_bm(bm, 'genouillere', 'acier', thick=0.006, bevel=0.0015, angle=50)
    obj_from_bm(sphere(0.075, K + Vector((s * 0.07, 0.02, 0)), 2, (0.17, 0.95, 1.0)), 'ailette_g', 'acier', angle=60)
    rivets([K + Vector((0, 0.115, 0))], 0.009, 'rivet', 'acier_clair')
    part('JambeArmure_' + side, 'Jambe_' + side)
    bm = lathe(resample([(0.07, K.z - 0.005), (0.08, K.z - 0.06), (0.086, K.z - 0.17), (0.075, K.z - 0.32), (0.058, K.z - 0.46), (0.062, K.z - 0.53)], 0.015), n=40,
               sx=1.0, sy=1.1, deform=lambda p, th, j: p + Vector((0, 0.01 * math.exp(-(p.x / 0.025) ** 2) * (1 if p.y > 0 else 0), 0)))
    transform_bm(bm, Matrix.Translation((x, 0, 0)))
    dent(bm, 0.002, 12, 50 + s)
    obj_from_bm(bm, 'greve', 'acier', thick=0.005, bevel=0.0015, angle=50)
    # cheville : rotule au bout de la jambe (le pied ne suit que le lacet)
    obj_from_bm(sphere(0.064, (x, 0, ANKLE + 0.01), 3), 'rotule_cheville', 'maille')
    part('Soleret_' + side, 'Pied_' + side)
    A = Vector((x, 0, ANKLE))
    for i in range(5):
        y = -0.05 + i * 0.05
        r = 0.068 - i * 0.008
        bm = lathe(resample([(r, -0.03), (r + 0.004, 0.0), (r, 0.035)], 0.01), n=20, a0=-1.75, a1=1.75, sx=1.0, sy=1.0)
        transform_bm(bm, Matrix.Translation(A + Vector((0, y, -0.03))) @ Matrix.Rotation(math.radians(-90), 4, 'X') @ Matrix.Rotation(math.radians(90), 4, 'Z') @ Matrix.Rotation(math.radians(-90), 4, 'Z'))
        obj_from_bm(bm, 'lame_pied', 'acier', thick=0.005, bevel=0.0015, angle=50)
    obj_from_bm(box((0.1, 0.32, 0.025), A + Vector((0, 0.06, -0.068))), 'semelle', 'cuir', bevel=0.008, angle=30)
    obj_from_bm(cyl(0.06, 0.07, 28, A + Vector((0, -0.02, 0.0))), 'cheville', 'acier', bevel=0.004, angle=40)


# ------------------------------------------------------------------ export
def emissive_fn(name, p, tri):
    return 0.0


def pulse_fn(p):
    return min(1.0, (Vector(p) - tb(HEART)).length / 2.0)


def mat_fix():
    for p in PARTS.values():
        for ob in p.objs:
            if ob['mat'] == 'conduit':
                pass


stats = {}
# ------------------------------------------------------------------ carrure (comme le Colosse : épaules immenses, membres épais, petite tête)
def about(c, sx, sy, sz):
    c = Vector(c)
    return Matrix.Translation(c) @ Matrix.Diagonal((sx, sy, sz, 1.0)) @ Matrix.Translation(-c)

TORSO_PARTS = {'Cuirasse', 'Valve', 'Torse_Gorgerin', 'Cage_0', 'Cage_1', 'Cage_2', 'Cage_3', 'Cage_Sternum', 'Coeur',
               'Bassin', 'Tassette_R', 'Tassette_L', 'Tabard_Av', 'Tabard_Ar'}
for p in PARTS.values():
    n = p.name
    sd = 1 if n.endswith('_R') else -1
    M = None
    if n in TORSO_PARTS: M = about((0, 0, 0), TX, TY, 1.0)
    elif n.startswith('Epaule_'): M = Matrix.Translation((sd * 0.05, 0, 0.02)) @ about((sd * SH, 0, SHZ + 0.03), PAUL, PAUL, PAUL)
    elif n.split('_')[0] in ('BrasArmure', 'Coude', 'AvantBrasArmure'): M = about((sd * SH, 0, 0), ARM, ARM, 1.0)
    elif n == 'Gantelet_L': M = about((-SH, 0, SHZ - UPPER - LOWER), GAUNT, GAUNT, GAUNT)
    elif n.split('_')[0] in ('CuisseArmure', 'Genou', 'JambeArmure'): M = about((sd * HIPX, 0, 0), LEG, LEG, 1.0)
    elif n.startswith('Soleret_'): M = about((sd * HIPX, 0, 0), 1.35, 1.3, 1.15)
    elif n == 'Epee': M = about((0, 0, 0), SWORD, SWORD, SWORD)
    elif n == 'Gantelet_R': M = about((0, 0, 0), GAUNT, GAUNT, GAUNT)
    if M is not None:
        for ob in p.objs:
            ob.matrix_world = M @ ob.matrix_world
bpy.context.view_layer.update()
# semelles posées au sol (sinon les pieds du géant semblent s'enfoncer dans les pavés)
for s_ in ('R', 'L'):
    objs = PARTS['Soleret_' + s_].objs
    low = min((ob.matrix_world @ Vector(c)).z for ob in objs for c in ob.bound_box)
    for ob in objs:
        ob.matrix_world = Matrix.Translation((0, 0, 0.004 - low)) @ ob.matrix_world
bpy.context.view_layer.update()

for p in PARTS.values():
    stats[p.name] = export_part(p, B, OUT, emissive_fn, pulse_fn)
export_rig(B, OUT, 'Chevalier_Rig.json', {
    'sockets': {'valve': list(unity_vec(tb(BACKV))), 'gorge': list(unity_vec(tb(THROAT))), 'coeur': list(unity_vec(tb(HEART))),
                'epaule_r': list(unity_vec((SH + 0.02, -0.02, SHZ + 0.19))), 'epaule_l': list(unity_vec((-SH - 0.02, -0.02, SHZ + 0.19))),
                'tete': list(unity_vec((0.0, -0.05, 2.43)))},
    'lengths': {'bras': UPPER, 'avantbras': LOWER, 'cuisse': THIGH, 'jambe': SHIN, 'cheville': ANKLE, 'lame': 1.74 * SWORD},
})
tv = sum(v for v, t in stats.values()); tt = sum(t for v, t in stats.values())
print('parts', len(stats), 'verts', tv, 'tris', tt)
for k, (v, t) in sorted(stats.items(), key=lambda kv: -kv[1][1]):
    print(f'  {k:22s} {v:7d} v {t:7d} t')
if BLEND:
    bpy.ops.wm.save_as_mainfile(filepath=BLEND)
