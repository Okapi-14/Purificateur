"""Pack « Paris 1890 » : assets modulaires style Belle Époque / haussmannien, générés dans Blender.
Usage : python paris_assets.py <dossier_textures> <dossier_sortie>
Toutes les unités sont en mètres. Blender Z-up, façades tournées vers -Y (export FBX converti pour Unity)."""
import bpy, bmesh, math, random, sys, os, json
from mathutils import Vector, Matrix
import numpy as np
from scipy.spatial import ConvexHull

TEX, OUT = sys.argv[-2], sys.argv[-1]
os.makedirs(OUT, exist_ok=True)

# ------------------------------------------------------------------ matériaux
TEXTURED = {  # nom -> taille réelle (m) couverte par une répétition de texture
    'Pierre': 2.0, 'Paves': 2.0, 'Fonte': 0.6, 'Zinc': 2.0, 'Bois': 1.0, 'Affiches': 1.0}
FLAT = {  # nom -> (couleur linéaire, métal, rugosité, émission)
    'Menuiserie': ((0.32, 0.31, 0.27), 0.0, 0.55, None),
    'Verre': ((0.015, 0.018, 0.02), 0.0, 0.06, None),
    'VerreLumiere': ((0.9, 0.62, 0.32), 0.0, 0.3, ((1.0, 0.55, 0.22), 3.0)),
    'Laiton': ((0.55, 0.38, 0.16), 1.0, 0.38, None),
    'TerreCuite': ((0.30, 0.11, 0.06), 0.0, 0.8, None),
}

def make_material(name):
    full = 'M_' + name
    if full in bpy.data.materials:
        return bpy.data.materials[full]
    m = bpy.data.materials.new(full)
    m.use_nodes = True
    nt = m.node_tree; bsdf = nt.nodes['Principled BSDF']
    if name in TEXTURED:
        def img(suffix, color):
            n = nt.nodes.new('ShaderNodeTexImage')
            n.image = bpy.data.images.load(f'{TEX}/{name}_{suffix}.png', check_existing=True)
            if not color:
                n.image.colorspace_settings.name = 'Non-Color'
            n.image.alpha_mode = 'CHANNEL_PACKED'
            return n
        bc = img('BaseColor', True); nt.links.new(bc.outputs['Color'], bsdf.inputs['Base Color'])
        nm = img('Normal', False); nn = nt.nodes.new('ShaderNodeNormalMap')
        nt.links.new(nm.outputs['Color'], nn.inputs['Color']); nt.links.new(nn.outputs['Normal'], bsdf.inputs['Normal'])
        mk = img('MaskMap', False)
        sep = nt.nodes.new('ShaderNodeSeparateColor'); nt.links.new(mk.outputs['Color'], sep.inputs['Color'])
        nt.links.new(sep.outputs['Red'], bsdf.inputs['Metallic'])
        inv = nt.nodes.new('ShaderNodeMath'); inv.operation = 'SUBTRACT'; inv.inputs[0].default_value = 1.0
        nt.links.new(mk.outputs['Alpha'], inv.inputs[1]); nt.links.new(inv.outputs[0], bsdf.inputs['Roughness'])
    else:
        c, met, rough, em = FLAT[name]
        bsdf.inputs['Base Color'].default_value = (*c, 1)
        bsdf.inputs['Metallic'].default_value = met
        bsdf.inputs['Roughness'].default_value = rough
        if em:
            bsdf.inputs['Emission Color'].default_value = (*em[0], 1)
            bsdf.inputs['Emission Strength'].default_value = em[1]
    return m

# ------------------------------------------------------------------ constructeur de maillage
class B:
    def __init__(self, name):
        self.name = name; self.v = []; self.f = []  # f: (indices, mat, uvs|None, smooth)

    def verts(self, pts):
        s = len(self.v); self.v.extend([tuple(p) for p in pts]); return s

    def face(self, idx, mat, uvs=None, smooth=False):
        self.f.append((tuple(idx), mat, uvs, smooth))

    def quad(self, pts, mat):
        s = self.verts(pts); self.face(range(s, s + len(pts)), mat)

    # boîte orientée : centre, 3 axes unitaires, demi-tailles
    def obox(self, c, ax, ay, az, h, mat):
        c, ax, ay, az = Vector(c), Vector(ax), Vector(ay), Vector(az)
        P = lambda i, j, k: c + ax * h[0] * i + ay * h[1] * j + az * h[2] * k
        for pts in (
            [P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1)],   # -Y
            [P(1, 1, -1), P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1)],       # +Y
            [P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1)],       # +X
            [P(-1, 1, -1), P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1)],   # -X
            [P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1)],       # +Z
            [P(-1, 1, -1), P(1, 1, -1), P(1, -1, -1), P(-1, -1, -1)],   # -Z
        ):
            self.quad(pts, mat)

    def box(self, mn, mx, mat):
        c = [(a + b) / 2 for a, b in zip(mn, mx)]; h = [(b - a) / 2 for a, b in zip(mn, mx)]
        if min(h) <= 0: return
        self.obox(c, (1, 0, 0), (0, 1, 0), (0, 0, 1), h, mat)

    def beam(self, p0, p1, w, mat, up=(0, 0, 1), d=None):
        p0, p1 = Vector(p0), Vector(p1); ax = (p1 - p0).normalized()
        up = Vector(up)
        if abs(ax.dot(up)) > 0.95: up = Vector((1, 0, 0))
        ay = ax.cross(up).normalized(); az = ay.cross(ax).normalized()
        self.obox((p0 + p1) / 2, ax, ay, az, ((p1 - p0).length / 2, w / 2, (d or w) / 2), mat)

    # polygone 2D (u,v) extrudé le long de n = u x v
    def extrude(self, poly, origin, u, v, depth, mat):
        o, u, v = Vector(origin), Vector(u), Vector(v); n = u.cross(v).normalized()
        area = sum(poly[i][0] * poly[(i + 1) % len(poly)][1] - poly[(i + 1) % len(poly)][0] * poly[i][1] for i in range(len(poly)))
        if area < 0: poly = poly[::-1]
        P = lambda p, k: o + u * p[0] + v * p[1] + n * depth * k
        self.quad([P(p, 1) for p in poly], mat)
        self.quad([P(p, 0) for p in poly[::-1]], mat)
        for i in range(len(poly)):
            a, b = poly[i], poly[(i + 1) % len(poly)]
            self.quad([P(a, 0), P(b, 0), P(b, 1), P(a, 1)], mat)

    # révolution d'un profil (r, z) autour de Z, puis transformation
    def lathe(self, prof, seg, mat, center=(0, 0, 0), rot=None, phase=0.0, uv=None,
              cap_bottom=False, cap_top=False, flute=None, sharp=35, smooth=None):
        smooth = seg > 8 if smooth is None else smooth
        M = rot or Matrix.Identity(3); C = Vector(center)
        def pt(r, z, j):
            th = phase + 2 * math.pi * j / seg
            if flute: r = r * (1 - flute[1] * 0.5 * (1 + math.cos(flute[0] * th)))
            return M @ Vector((r * math.cos(th), r * math.sin(th), z)) + C
        # longueurs cumulées pour UV
        L = [0.0]
        for i in range(1, len(prof)):
            L.append(L[-1] + math.dist(prof[i], prof[i - 1]))
        def is_sharp(i):
            if i == 0 or i == len(prof) - 1: return True
            a = Vector((prof[i][0] - prof[i - 1][0], prof[i][1] - prof[i - 1][1]))
            b = Vector((prof[i + 1][0] - prof[i][0], prof[i + 1][1] - prof[i][1]))
            if a.length == 0 or b.length == 0: return True
            return math.degrees(a.angle(b)) > sharp
        def ring(i):
            return self.verts([pt(prof[i][0], prof[i][1], j) for j in range(seg + 1)])
        prev_end = None
        for k in range(len(prof) - 1):
            r0 = prev_end if (prev_end is not None and not is_sharp(k)) else ring(k)
            r1 = ring(k + 1); prev_end = r1
            for j in range(seg):
                idx = (r0 + j, r0 + j + 1, r1 + j + 1, r1 + j)
                uvs = None
                if uv:
                    ur, vl = uv
                    uvs = [(j / seg * ur, L[k] / vl), ((j + 1) / seg * ur, L[k] / vl),
                           ((j + 1) / seg * ur, L[k + 1] / vl), (j / seg * ur, L[k + 1] / vl)]
                self.face(idx, mat, uvs, smooth)
        for cap, i, rev in ((cap_bottom, 0, True), (cap_top, len(prof) - 1, False)):
            if cap and prof[i][0] > 0:
                pts = [pt(prof[i][0], prof[i][1], j) for j in range(seg)]
                if rev: pts = pts[::-1]
                self.quad(pts, mat)

    def torus(self, R, t, center, rot, mat, seg=16, tseg=6):
        prof = [(R + t * math.cos(a), t * math.sin(a)) for a in
                [-math.pi / 2 + 2 * math.pi * k / tseg for k in range(tseg + 1)]]
        self.lathe(prof, seg, mat, center, rot, sharp=80)

    def sphere(self, c, r, mat, seg=12):
        prof = [(r * math.sin(a), -r * math.cos(a)) for a in [math.pi * k / 8 for k in range(9)]]
        self.lathe(prof, seg, mat, c, sharp=80)

    def rock(self, c, size, mat, seed, flat=0.6):
        rng = np.random.default_rng(seed)
        p = rng.normal(size=(40, 3)); p /= np.linalg.norm(p, axis=1)[:, None]
        p *= rng.uniform(0.7, 1.0, (40, 1)) * np.array(size); p[:, 2] *= flat
        p[:, 2] -= p[:, 2].min()
        hull = ConvexHull(p); cen = p.mean(0)
        for s in hull.simplices:
            a, b, d = p[s]
            if np.dot(np.cross(b - a, d - a), a - cen) < 0: s = s[::-1]
            self.quad([Vector(p[i]) + Vector(c) for i in s], mat)

    def build(self):
        mats = sorted({f[1] for f in self.f})
        me = bpy.data.meshes.new(self.name)
        me.from_pydata(self.v, [], [f[0] for f in self.f])
        for m in mats: me.materials.append(make_material(m))
        uvl = me.uv_layers.new(name='UVMap')
        for poly, (idx, mat, uvs, sm) in zip(me.polygons, self.f):
            poly.material_index = mats.index(mat); poly.use_smooth = sm
            if uvs is None:
                n = poly.normal; ax = max(range(3), key=lambda i: abs(n[i]))
                t = TEXTURED.get(mat, 1.0)
                for li in poly.loop_indices:
                    co = me.vertices[me.loops[li].vertex_index].co
                    if ax == 0: uv = (co.y * (1 if n.x > 0 else -1), co.z)
                    elif ax == 1: uv = (co.x * (-1 if n.y > 0 else 1), co.z)
                    else: uv = (co.x, co.y)
                    uvl.data[li].uv = (uv[0] / t, uv[1] / t)
            else:
                for li, uv in zip(poly.loop_indices, uvs):
                    uvl.data[li].uv = uv
        bm = bmesh.new(); bm.from_mesh(me)
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
        bmesh.ops.triangulate(bm, faces=bm.faces, quad_method='BEAUTY', ngon_method='BEAUTY')
        bm.to_mesh(me); bm.free()
        ob = bpy.data.objects.new(self.name, me)
        bpy.context.scene.collection.objects.link(ob)
        return ob

ROT_Y = Matrix.Rotation(math.pi / 2, 3, 'X')   # anneau dans le plan XZ (axe Y)
ROT_X = Matrix.Rotation(math.pi / 2, 3, 'Y')   # axe X
SQ = math.sqrt(2)

# ================================================================== ASSETS
def lanterne(b, base_z, cx=0, cy=0):
    """Lanterne parisienne à 4 pans, vitres éclairées."""
    c = (cx, cy, 0)
    b.lathe([(0.03, base_z), (0.09, base_z + 0.04), (0.13, base_z + 0.1), (0.15, base_z + 0.14),
             (0.15, base_z + 0.16), (0.0, base_z + 0.16)], 16, 'Fonte', c)
    z0, z1 = base_z + 0.16, base_z + 0.58
    hw0, hw1 = 0.13, 0.22
    b.lathe([(hw0 * SQ * 0.97, z0), (hw1 * SQ * 0.97, z1)], 4, 'VerreLumiere', c, phase=math.pi / 4)
    for k in range(4):  # montants
        a = math.pi / 4 + k * math.pi / 2
        b.beam((cx + hw0 * SQ * math.cos(a), cy + hw0 * SQ * math.sin(a), z0),
               (cx + hw1 * SQ * math.cos(a), cy + hw1 * SQ * math.sin(a), z1), 0.022, 'Fonte')
    b.lathe([(hw0 * SQ + 0.02, z0 - 0.02), (hw0 * SQ + 0.02, z0 + 0.02)], 4, 'Fonte', c, phase=math.pi / 4, cap_bottom=True)
    b.lathe([(hw1 * SQ + 0.03, z1 - 0.03), (hw1 * SQ + 0.05, z1 + 0.02), (hw1 * SQ + 0.06, z1 + 0.04),
             (0.17, z1 + 0.18), (0.07, z1 + 0.27), (0.05, z1 + 0.27), (0.05, z1 + 0.32), (0.0, z1 + 0.32)],
            4, 'Fonte', c, phase=math.pi / 4, cap_bottom=True)
    b.lathe([(0.0, z1 + 0.32), (0.035, z1 + 0.36), (0.02, z1 + 0.42), (0.008, z1 + 0.5), (0.0, z1 + 0.52)], 12, 'Fonte', c)
    b.sphere((cx, cy, z0 + 0.15), 0.05, 'VerreLumiere')

def reverbere():
    b = B('Reverbere_Gaz')
    b.lathe([(0.26, 0), (0.26, 0.1), (0.23, 0.13), (0.23, 0.32), (0.19, 0.36)], 8, 'Fonte', phase=math.pi / 8, cap_top=False, smooth=False)
    b.lathe([(0.19, 0.36), (0.17, 0.42), (0.13, 0.62), (0.105, 0.85), (0.12, 0.9), (0.12, 0.96), (0.085, 1.0)], 24, 'Fonte')
    b.lathe([(0.075, 1.0), (0.068, 2.0)], 32, 'Fonte', flute=(12, 0.12))
    b.lathe([(0.068, 2.0), (0.085, 2.04), (0.085, 2.1), (0.062, 2.14)], 24, 'Fonte')
    b.lathe([(0.062, 2.14), (0.052, 3.15)], 32, 'Fonte', flute=(12, 0.12))
    b.lathe([(0.052, 3.15), (0.07, 3.2), (0.07, 3.26), (0.055, 3.3), (0.04, 3.32)], 24, 'Fonte')
    # traverse porte-échelle
    b.beam((-0.38, 0, 3.0), (0.38, 0, 3.0), 0.035, 'Fonte')
    for s in (-1, 1):
        b.sphere((s * 0.4, 0, 3.0), 0.035, 'Fonte', 10)
        b.beam((s * 0.06, 0, 2.86), (s * 0.3, 0, 2.995), 0.02, 'Fonte')
    lanterne(b, 3.3)
    return b.build()

def lanterne_murale():
    b = B('Lanterne_Murale')
    b.box((-0.12, -0.03, -0.25), (0.12, 0.0, 0.25), 'Fonte')  # platine
    b.beam((0, -0.02, 0.1), (0, -0.55, 0.1), 0.04, 'Fonte')
    b.beam((0, -0.02, -0.18), (0, -0.4, 0.08), 0.03, 'Fonte')
    b.torus(0.1, 0.012, (0, -0.25, 0.02), ROT_X, 'Fonte', 12, 4)
    lanterne(b, -0.12, 0, -0.62)
    b.beam((0, -0.55, 0.1), (0, -0.62, 0.04), 0.03, 'Fonte')
    return b.build()

def colonne_morris():
    b = B('Colonne_Morris')
    b.lathe([(0.74, 0), (0.74, 0.22), (0.7, 0.26), (0.66, 0.3), (0.62, 0.34)], 40, 'Fonte', cap_top=False)
    b.lathe([(0.6, 0.34), (0.6, 2.64)], 48, 'Affiches', uv=(2.0, 1.15))
    b.lathe([(0.6, 2.64), (0.64, 2.66), (0.66, 2.72), (0.66, 2.78), (0.62, 2.8), (0.62, 3.1),
             (0.68, 3.12), (0.72, 3.18), (0.72, 3.24)], 40, 'Fonte')
    dome = [(0.72, 3.24)] + [(0.66 * math.cos(a), 3.26 + 0.42 * math.sin(a)) for a in
                             [math.pi / 2 * k / 9 for k in range(10)]]
    b.lathe(dome, 40, 'Zinc', sharp=50)
    b.lathe([(0.0, 3.68), (0.12, 3.7), (0.12, 3.74), (0.05, 3.8), (0.04, 3.95), (0.08, 4.02), (0.0, 4.12)], 16, 'Fonte')
    for k in range(8):  # cartouches de corniche
        a = k * math.pi / 4
        b.obox((0.66 * math.cos(a), 0.66 * math.sin(a), 2.95), (-math.sin(a), math.cos(a), 0),
               (math.cos(a), math.sin(a), 0), (0, 0, 1), (0.08, 0.04, 0.12), 'Fonte')
    return b.build()

def banc():
    b = B('Banc_Public')
    leg = [(-0.32, 0), (-0.24, 0), (-0.19, 0.36), (0.12, 0.36), (0.19, 0), (0.27, 0), (0.21, 0.42),
           (0.33, 0.93), (0.27, 0.95), (0.15, 0.47), (-0.26, 0.47), (-0.3, 0.42)]
    for x in (-0.85, 0.0, 0.85):
        b.extrude(leg, (x - 0.03, 0, 0), (0, 1, 0), (0, 0, 1), 0.06, 'Fonte')
    for y in (-0.27, -0.17, -0.07, 0.03, 0.13):
        b.box((-1.0, y, 0.47), (1.0, y + 0.08, 0.51), 'Bois')
    p0, p1 = Vector((0, 0.17, 0.53)), Vector((0, 0.31, 0.92))
    d = (p1 - p0).normalized(); nrm = Vector((0, -d.z, d.y))
    for k in range(4):
        c = p0 + d * (0.05 + k * 0.1) - nrm * 0.0
        b.obox(c, (1, 0, 0), d, nrm, (1.0, 0.04, 0.018), 'Bois')
    return b.build()

def pilier(broken, seed=3):
    b = B('Pilier_Brise' if broken else 'Pilier_Corniche')
    s = lambda pr: [(r * SQ, z) for r, z in pr]
    b.lathe(s([(0.62, 0), (0.62, 0.38), (0.56, 0.42), (0.52, 0.5), (0.46, 0.55), (0.46, 0.6)]), 4, 'Pierre',
            phase=math.pi / 4, smooth=False)
    if not broken:
        b.lathe(s([(0.42, 0.6), (0.42, 3.9), (0.47, 3.95), (0.5, 4.05), (0.56, 4.15), (0.62, 4.22),
                   (0.62, 4.45), (0.0, 4.45)]), 4, 'Pierre', phase=math.pi / 4, smooth=False)
        return b.build()
    rng = np.random.default_rng(seed); a = 0.42; N = 6; zb = 0.6
    xs = np.linspace(-a, a, N + 1)
    H = 2.4 + rng.uniform(-0.12, 0.12, (N + 1, N + 1)) + np.linspace(-0.45, 0.35, N + 1)[:, None] + np.linspace(-0.15, 0.2, N + 1)[None, :]
    H[1:-1, 1:-1] -= rng.uniform(0.0, 0.2, (N - 1, N - 1))
    for i in range(N):
        for j in range(N):
            b.quad([(xs[i], xs[j], H[i, j]), (xs[i + 1], xs[j], H[i + 1, j]),
                    (xs[i + 1], xs[j + 1], H[i + 1, j + 1]), (xs[i], xs[j + 1], H[i, j + 1])], 'Pierre')
    for i in range(N):
        b.quad([(xs[i], -a, zb), (xs[i + 1], -a, zb), (xs[i + 1], -a, H[i + 1, 0]), (xs[i], -a, H[i, 0])], 'Pierre')
        b.quad([(xs[i + 1], a, zb), (xs[i], a, zb), (xs[i], a, H[i, N]), (xs[i + 1], a, H[i + 1, N])], 'Pierre')
        b.quad([(a, xs[i], zb), (a, xs[i + 1], zb), (a, xs[i + 1], H[N, i + 1]), (a, xs[i], H[N, i])], 'Pierre')
        b.quad([(-a, xs[i + 1], zb), (-a, xs[i], zb), (-a, xs[i], H[0, i]), (-a, xs[i + 1], H[0, i + 1])], 'Pierre')
    for k, (x, y, sz) in enumerate([(0.9, -0.3, 0.35), (0.75, 0.5, 0.22), (-0.8, 0.7, 0.28), (1.2, 0.3, 0.15)]):
        b.rock((x, y, 0), (sz, sz * 0.8, sz), 'Pierre', seed + k)
    return b.build()

def tonneau():
    b = B('Tonneau')
    prof = [(0.25, 0.0)] + [(0.25 + 0.05 * math.sin(math.pi * t / 8), 0.85 * t / 8) for t in range(1, 9)]
    b.lathe(prof, 28, 'Bois', uv=(1.8, 1.0), cap_bottom=True, cap_top=False)
    b.lathe([(0.245, 0.83), (0.245, 0.80), (0.0, 0.80)], 28, 'Bois')
    for z in (0.08, 0.26, 0.59, 0.77):
        r = 0.25 + 0.05 * math.sin(math.pi * z / 0.85) + 0.006
        b.lathe([(r, z - 0.025), (r, z + 0.025)], 28, 'Fonte')
    return b.build()

def caisse():
    b = B('Caisse_Bois')
    s = 0.36
    b.box((-s, -s, 0), (s, s, 2 * s), 'Bois')
    e, t = s + 0.015, 0.05
    for x in (-1, 1):
        for y in (-1, 1):
            b.box((x * e - t, y * e - t, 0), (x * e + t, y * e + t, 2 * s), 'Bois')
    for z in (0.03, 2 * s - 0.03):
        b.box((-e, -e, z - 0.03), (e, -s + 0.0, z + 0.03), 'Bois'); b.box((-e, s, z - 0.03), (e, e, z + 0.03), 'Bois')
        b.box((-e, -e, z - 0.03), (-s, e, z + 0.03), 'Bois'); b.box((s, -e, z - 0.03), (e, e, z + 0.03), 'Bois')
    b.beam((-s + 0.03, -e, 0.06), (s - 0.03, -e, 2 * s - 0.06), 0.07, 'Bois', up=(0, -1, 0), d=0.03)
    return b.build()

def debris():
    b = B('Debris_Pierres')
    rng = np.random.default_rng(7)
    for k in range(9):
        a = rng.uniform(0, 2 * math.pi); r = rng.uniform(0, 1.1); sz = rng.uniform(0.12, 0.45)
        b.rock((r * math.cos(a), r * math.sin(a), 0), (sz, sz * rng.uniform(0.6, 1), sz), 'Pierre', 20 + k, rng.uniform(0.4, 0.8))
    # morceau de corniche tombé
    prof = [(0, 0), (0.35, 0), (0.35, 0.08), (0.3, 0.12), (0.24, 0.2), (0.1, 0.25), (0, 0.25)]
    b.extrude(prof, (-0.6, 0.6, 0), (0, 1, 0), (0, 0, 1), 0.9, 'Pierre')
    return b.build()

def sol_paves():
    b = B('Sol_Paves_4x4')
    b.box((-2, -2, -0.1), (2, 2, 0), 'Paves')
    return b.build()

# ------------------------------------------------------------------ façade haussmannienne (1 travée)
W = 3.6; X0, X1 = -W / 2, W / 2; D = 0.5

def wall(b, z0, z1, ow=0, zb=0, zt=0, cx=0):
    if ow == 0:
        b.box((X0, 0, z0), (X1, D, z1), 'Pierre'); return
    b.box((X0, 0, z0), (cx - ow / 2, D, z1), 'Pierre'); b.box((cx + ow / 2, 0, z0), (X1, D, z1), 'Pierre')
    b.box((cx - ow / 2, 0, z0), (cx + ow / 2, D, zb), 'Pierre'); b.box((cx - ow / 2, 0, zt), (cx + ow / 2, D, z1), 'Pierre')

def window(b, cx, w, zb, zt, lit, y=0.2, transom=0.55):
    x0, x1 = cx - w / 2, cx + w / 2; f = 0.07
    gm = 'VerreLumiere' if lit else 'Verre'
    b.quad([(x0, y + 0.035, zb), (x1, y + 0.035, zb), (x1, y + 0.035, zt), (x0, y + 0.035, zt)], gm)
    M = 'Menuiserie'
    b.box((x0, y, zb), (x0 + f, y + 0.07, zt), M); b.box((x1 - f, y, zb), (x1, y + 0.07, zt), M)
    b.box((x0, y, zt - f), (x1, y + 0.07, zt), M); b.box((x0, y, zb), (x1, y + 0.07, zb + 0.12), M)
    zt2 = zt - transom
    b.box((x0, y - 0.01, zt2 - 0.04), (x1, y + 0.07, zt2 + 0.04), M)
    b.box((cx - 0.035, y - 0.015, zb), (cx + 0.035, y + 0.07, zt2), M)
    n = 3; hh = (zt2 - zb - 0.12) / n
    for k in range(1, n):
        z = zb + 0.12 + hh * k
        b.box((x0, y + 0.01, z - 0.02), (x1, y + 0.06, z + 0.02), M)

def surround(b, cx, w, zb, zt, pediment):
    t = 0.16
    b.box((cx - w / 2 - t, -0.05, zb), (cx - w / 2, 0, zt + t), 'Pierre')
    b.box((cx + w / 2, -0.05, zb), (cx + w / 2 + t, 0, zt + t), 'Pierre')
    b.box((cx - w / 2 - t, -0.05, zt), (cx + w / 2 + t, 0, zt + t), 'Pierre')
    if pediment:
        z = zt + t
        prof = [(0, z), (-0.05, z), (-0.05, z + 0.05), (-0.1, z + 0.09), (-0.16, z + 0.14), (-0.2, z + 0.16),
                (-0.2, z + 0.24), (0, z + 0.24)]
        b.extrude(prof, (cx - w / 2 - 0.32, 0, 0), (0, 1, 0), (0, 0, 1), w + 0.64, 'Pierre')
        for s in (-1, 1):  # consoles
            xc = cx + s * (w / 2 + 0.24)
            b.extrude([(0, z), (0, z - 0.42), (-0.05, z - 0.36), (-0.12, z - 0.12), (-0.16, z)],
                      (xc - 0.06, 0, 0), (0, 1, 0), (0, 0, 1), 0.12, 'Pierre')
        # clé
        b.extrude([(-0.12, zt + t), (0.12, zt + t), (0.08, zt - 0.12), (-0.08, zt - 0.12)], (cx, 0, 0), (1, 0, 0), (0, 0, 1), 0.08, 'Pierre')

def cornice(b, z, depth, height, x0=X0, x1=X1):
    d, h = depth, height
    prof = [(0, z), (-d * 0.15, z), (-d * 0.15, z + h * 0.15), (-d * 0.3, z + h * 0.3), (-d * 0.55, z + h * 0.45),
            (-d * 0.8, z + h * 0.6), (-d * 0.9, z + h * 0.62), (-d * 0.9, z + h * 0.75), (-d, z + h * 0.78),
            (-d, z + h), (0, z + h)]
    b.extrude(prof, (x0, 0, 0), (0, 1, 0), (0, 0, 1), x1 - x0, 'Pierre')

def railing(b, x0, x1, y, zb, h=1.0, rings=True):
    F = 'Fonte'
    b.box((x0, y - 0.035, zb + h - 0.045), (x1, y + 0.035, zb + h), F)
    b.box((x0, y - 0.02, zb), (x1, y + 0.02, zb + 0.04), F)
    zf = zb + h - 0.26
    b.box((x0, y - 0.015, zf - 0.02), (x1, y + 0.015, zf), F)
    n = max(2, int((x1 - x0) / 0.11))
    for k in range(n + 1):
        x = x0 + (x1 - x0) * k / n
        b.box((x - 0.01, y - 0.01, zb + 0.04), (x + 0.01, y + 0.01, zf - 0.02), F)
        if k % 3 == 1:  # volutes simplifiées
            b.torus(0.07, 0.008, (x, y, zb + 0.4), ROT_Y, F, 14, 4)
    if rings:
        m = max(1, int((x1 - x0) / 0.19))
        for k in range(m):
            x = x0 + (x1 - x0) * (k + 0.5) / m
            b.torus(0.085, 0.009, (x, y, zf + 0.11), ROT_Y, F, 16, 4)

def balcony(b, z, depth=0.62):
    b.box((X0, -depth, z - 0.16), (X1, 0, z), 'Pierre')
    b.box((X0, -depth - 0.04, z - 0.1), (X1, -depth + 0.02, z - 0.02), 'Pierre')
    for x in (X0 + 0.45, X1 - 0.45):
        b.extrude([(0, 0), (0, -0.72), (-0.08, -0.66), (-0.16, -0.48), (-0.3, -0.3), (-0.45, -0.18), (-0.55, -0.12),
                   (-0.58, 0)], (x - 0.1, 0, z - 0.16), (0, 1, 0), (0, 0, 1), 0.2, 'Pierre')
    railing(b, X0, X1, -depth + 0.06, z)

def facade(lit, name):
    b = B(name); cx = 0
    # RDC à bossages + porte cochère
    ow, zt = 2.3, 3.45
    wall(b, 0, 4.2, ow, 0, zt)
    for k, z in enumerate(np.arange(0.35, 4.2, 0.48)):
        z1 = min(z + 0.44, 4.2)
        b.box((X0, -0.06, z), (cx - ow / 2 - 0.02, 0, z1), 'Pierre'); b.box((cx + ow / 2 + 0.02, -0.06, z), (X1, 0, z1), 'Pierre')
        if z > zt: b.box((cx - ow / 2 - 0.02, -0.06, z), (cx + ow / 2 + 0.02, 0, z1), 'Pierre')
    b.box((X0, -0.1, 0), (cx - ow / 2, 0, 0.35), 'Pierre'); b.box((cx + ow / 2, -0.1, 0), (X1, 0, 0.35), 'Pierre')
    b.extrude([(-0.22, zt + 0.75), (0.22, zt + 0.75), (0.14, zt - 0.05), (-0.14, zt - 0.05)], (cx, 0, 0), (1, 0, 0), (0, 0, 1), 0.12, 'Pierre')
    # porte cochère : vantaux bois à panneaux + imposte vitrée à grille
    yd = 0.28
    b.box((cx - ow / 2, yd, 0), (cx + ow / 2, yd + 0.08, 2.75), 'Bois')
    for s in (-1, 1):
        for zz in ((0.25, 1.15), (1.35, 2.55)):
            b.box((cx + s * 0.12 if s > 0 else cx - ow / 2 + 0.14, yd - 0.04, zz[0]),
                  (cx + ow / 2 - 0.14 if s > 0 else cx - 0.12, yd, zz[1]), 'Bois')
        b.box((cx + s * 0.02 - 0.02, yd - 0.05, 0), (cx + s * 0.02 + 0.02, yd, 2.75), 'Bois')
        b.sphere((cx + s * 0.25, yd - 0.06, 1.3), 0.04, 'Laiton', 10)
    b.box((cx - ow / 2, yd - 0.04, 2.75), (cx + ow / 2, yd + 0.08, 2.85), 'Bois')
    b.quad([(cx - ow / 2, yd + 0.04, 2.85), (cx + ow / 2, yd + 0.04, 2.85), (cx + ow / 2, yd + 0.04, zt), (cx - ow / 2, yd + 0.04, zt)],
           'VerreLumiere' if lit else 'Verre')
    for k in range(9):
        x = cx - ow / 2 + ow * (k + 0.5) / 9
        b.box((x - 0.012, yd - 0.01, 2.85), (x + 0.012, yd + 0.03, zt), 'Fonte')
    b.torus(0.25, 0.015, (cx, yd - 0.01, 3.15), ROT_Y, 'Fonte', 20, 4)
    cornice(b, 4.2, 0.22, 0.3)
    # étages
    floors = [  # z0, z1, zb, zt, type
        (4.5, 7.8, 4.55, 7.25, 'balcon'), (7.8, 10.9, 7.85, 10.25, 'garde'),
        (10.9, 13.8, 10.95, 13.15, 'garde'), (13.8, 16.6, 13.85, 15.9, 'balcon')]
    lit_floors = {0, 2} if lit else set()
    w = 1.3
    for i, (z0, z1, zb, zt, kind) in enumerate(floors):
        wall(b, z0, z1, w, zb, zt)
        window(b, cx, w, zb, zt, i in lit_floors)
        surround(b, cx, w, zb, zt, pediment=(i <= 1))
        if kind == 'balcon':
            balcony(b, z0 + 0.0)
        else:
            railing(b, cx - w / 2, cx + w / 2, -0.03, zb, 0.95, rings=False)
            b.box((cx - w / 2 - 0.08, -0.08, zb - 0.06), (cx + w / 2 + 0.08, 0.05, zb), 'Pierre')
        if i in (1, 2):
            cornice(b, z1 - 0.12, 0.08, 0.12)
    b.box((X0, 0, 4.2), (X1, D, 4.5), 'Pierre')
    cornice(b, 16.6, 0.6, 0.62)
    # toiture mansardée en zinc + lucarne
    zr = 17.22
    roof = [(0.25, zr), (3.6, zr), (3.6, 20.4), (1.7, 20.4), (1.05, 19.95)]
    b.extrude(roof, (X0, 0, 0), (0, 1, 0), (0, 0, 1), W, 'Zinc')
    b.box((X0, 1.0, 19.9), (X1, 1.12, 20.0), 'Zinc')
    dw = 1.0
    b.box((cx - dw / 2 - 0.18, 0.05, zr), (cx - dw / 2, 1.2, 19.35), 'Pierre')
    b.box((cx + dw / 2, 0.05, zr), (cx + dw / 2 + 0.18, 1.2, 19.35), 'Pierre')
    b.box((cx - dw / 2, 0.05, zr), (cx + dw / 2, 1.2, 17.45), 'Pierre')
    b.box((cx - dw / 2, 0.05, 19.05), (cx + dw / 2, 1.2, 19.35), 'Pierre')
    window(b, cx, dw, 17.45, 19.05, lit, y=0.3, transom=0.35)
    b.box((cx - dw / 2 - 0.26, -0.02, 19.33), (cx + dw / 2 + 0.26, 1.3, 19.43), 'Pierre')
    b.extrude([(cx - dw / 2 - 0.3, 19.43), (cx + dw / 2 + 0.3, 19.43), (cx, 19.95)], (0, 1.6, 0), (1, 0, 0), (0, 0, 1), 1.62, 'Zinc')
    # souche de cheminée + mitrons
    b.box((1.0, 2.4, 20.0), (1.65, 3.2, 21.7), 'Pierre')
    b.box((0.95, 2.35, 21.7), (1.7, 3.25, 21.82), 'Pierre')
    for k, x in enumerate((1.13, 1.33, 1.53)):
        b.lathe([(0.075, 21.82), (0.09, 21.86), (0.07, 22.05 + 0.05 * k), (0.085, 22.1 + 0.05 * k), (0.06, 22.12 + 0.05 * k)],
                12, 'TerreCuite', (x, 2.8, 0))
    return b.build()

# ================================================================== export + rendus
def clear():
    for o in list(bpy.data.objects): bpy.data.objects.remove(o, do_unlink=True)

def export_fbx(ob, path):
    bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, apply_scale_options='FBX_SCALE_ALL',
                             axis_forward='-Z', axis_up='Y', bake_space_transform=True,
                             mesh_smooth_type='FACE', path_mode='STRIP', use_mesh_modifiers=False)

BUILDERS = [reverbere, lanterne_murale, colonne_morris, banc, lambda: pilier(False), lambda: pilier(True),
            tonneau, caisse, debris, sol_paves,
            lambda: facade(False, 'Facade_Haussmann_Travee'), lambda: facade(True, 'Facade_Haussmann_Travee_Eclairee')]

if __name__ == '__main__':
    clear()
    stats = {}
    for f in BUILDERS:
        ob = f()
        export_fbx(ob, f'{OUT}/{ob.name}.fbx')
        stats[ob.name] = {'triangles': len(ob.data.polygons), 'dimensions_m': [round(d, 2) for d in ob.dimensions]}
        print(ob.name, stats[ob.name])
    json.dump(stats, open(f'{OUT}/stats.json', 'w'), indent=1)
    bpy.ops.wm.save_as_mainfile(filepath=f'{OUT}/Paris1890_Assets.blend')
