"""Outils de modélisation procédurale (bpy + bmesh) et export binaire pour Unity.

Convention : le personnage regarde +Y dans Blender, droite = +X, haut = +Z.
Export : Unity(x, y, z) = Blender(x, z, y), puis passage dans le repère local de l'os.
"""
import bpy, bmesh, math, struct, json, os
import numpy as np
from mathutils import Vector, Matrix, noise

TAU = math.tau


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def link(ob):
    bpy.context.scene.collection.objects.link(ob)
    return ob


# ------------------------------------------------------------------ registre des pièces
class Part:
    """Une pièce rigide : plusieurs objets Blender fusionnés à l'export, rattachés à un os."""
    def __init__(self, name, bone):
        self.name, self.bone, self.objs = name, bone, []


PARTS = {}
CUR = [None]


def part(name, bone):
    p = PARTS.get(name) or Part(name, bone)
    PARTS[name] = p
    CUR[0] = p
    return p


def obj_from_bm(bm, name, mat, smooth=True, thick=0.0, bevel=0.0, bevel_seg=2, angle=35, subsurf=0, offset=-1.0):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    if smooth:
        me.shade_smooth()
    ob = link(bpy.data.objects.new(name, me))
    if thick > 0:
        m = ob.modifiers.new('sol', 'SOLIDIFY')
        m.thickness = thick
        m.offset = offset
        m.use_even_offset = True
        m.use_quality_normals = True
    if subsurf:
        m = ob.modifiers.new('sub', 'SUBSURF')
        m.levels = m.render_levels = subsurf
    if bevel > 0:
        m = ob.modifiers.new('bev', 'BEVEL')
        m.width = bevel
        m.segments = bevel_seg
        m.limit_method = 'ANGLE'
        m.angle_limit = math.radians(angle)
        m.harden_normals = False
    ob['mat'] = mat
    ob['sharp'] = angle
    if CUR[0] is not None:
        CUR[0].objs.append(ob)
        ob['part'] = CUR[0].name
    return ob


# ------------------------------------------------------------------ primitives
def lathe(prof, n=48, a0=-math.pi, a1=math.pi, sx=1.0, sy=1.0, deform=None, cap_bot=False, cap_top=False):
    """Révolution d'un profil [(r, z)] autour de Z. theta = 0 vers l'avant (+Y), theta > 0 vers +X.
    deform(p, theta, j) -> Vector permet de sculpter (crête, pointe, dégâts)."""
    bm = bmesh.new()
    full = abs((a1 - a0) - TAU) < 1e-6
    cols = n if full else n + 1
    grid = []
    for i in range(cols):
        th = a0 + (a1 - a0) * i / n
        row = []
        for j, (r, z) in enumerate(prof):
            p = Vector((math.sin(th) * r * sx, math.cos(th) * r * sy, z))
            if deform:
                p = deform(p, th, j)
            row.append(bm.verts.new(p))
        grid.append(row)
    for i in range(cols if full else cols - 1):
        a, b = grid[i], grid[(i + 1) % cols]
        for j in range(len(prof) - 1):
            bm.faces.new((a[j], a[j + 1], b[j + 1], b[j]))
    if full and cap_bot:
        bm.faces.new([grid[i][0] for i in range(cols)][::-1])
    if full and cap_top:
        bm.faces.new([grid[i][-1] for i in range(cols)])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def box(size, center=(0, 0, 0), rot=None):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if rot is not None:
        bmesh.ops.rotate(bm, cent=Vector((0, 0, 0)), matrix=rot, verts=bm.verts)
    bmesh.ops.translate(bm, vec=Vector(center), verts=bm.verts)
    return bm


def cyl(r, h, n=24, center=(0, 0, 0), axis='Z', r2=None, caps=True):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=caps, cap_tris=False, segments=n, radius1=r,
                          radius2=r if r2 is None else r2, depth=h)
    if axis == 'X':
        bmesh.ops.rotate(bm, cent=Vector(), matrix=Matrix.Rotation(math.pi / 2, 3, 'Y'), verts=bm.verts)
    elif axis == 'Y':
        bmesh.ops.rotate(bm, cent=Vector(), matrix=Matrix.Rotation(math.pi / 2, 3, 'X'), verts=bm.verts)
    bmesh.ops.translate(bm, vec=Vector(center), verts=bm.verts)
    return bm


def sphere(r, center=(0, 0, 0), sub=2, scale=(1, 1, 1)):
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=r)
    bmesh.ops.scale(bm, vec=Vector(scale), verts=bm.verts)
    bmesh.ops.translate(bm, vec=Vector(center), verts=bm.verts)
    return bm


def uvsphere(r, center=(0, 0, 0), seg=24, ring=16, scale=(1, 1, 1)):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=seg, v_segments=ring, radius=r)
    bmesh.ops.scale(bm, vec=Vector(scale), verts=bm.verts)
    bmesh.ops.translate(bm, vec=Vector(center), verts=bm.verts)
    return bm


def transform_bm(bm, mat):
    bmesh.ops.transform(bm, matrix=mat, verts=bm.verts)
    return bm


def tube(points, radius, name, mat, res=10, taper=None, caps=True):
    """Tuyau le long d'une polyligne lissée (courbe NURBS -> maillage)."""
    cu = bpy.data.curves.new(name, 'CURVE')
    cu.dimensions = '3D'
    cu.bevel_depth = radius
    cu.bevel_resolution = 3
    cu.use_fill_caps = caps
    cu.resolution_u = res
    sp = cu.splines.new('NURBS')
    sp.points.add(len(points) - 1)
    for i, p in enumerate(points):
        sp.points[i].co = (*p, 1)
        if taper:
            sp.points[i].radius = taper[i]
    sp.use_endpoint_u = True
    sp.order_u = min(4, len(points))
    ob = link(bpy.data.objects.new(name, cu))
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))
    bpy.data.objects.remove(ob)
    bm = bmesh.new()
    bm.from_mesh(me)
    return obj_from_bm(bm, name, mat, bevel=0)


def rivets(points, r, name, mat, normal_push=None):
    bm = bmesh.new()
    for p in points:
        s = sphere(r, p, sub=1, scale=(1, 1, 0.6) if normal_push is None else (1, 1, 1))
        me = bpy.data.meshes.new('t')
        s.to_mesh(me)
        s.free()
        bm.from_mesh(me)
        bpy.data.meshes.remove(me)
    return obj_from_bm(bm, name, mat)


def merge_bms(bms):
    out = bmesh.new()
    for b in bms:
        me = bpy.data.meshes.new('t')
        b.to_mesh(me)
        b.free()
        out.from_mesh(me)
        bpy.data.meshes.remove(me)
    return out


def dent(bm, amp, freq, seed=0.0):
    """Bosses et coups : déplace les sommets le long de leur normale."""
    bm.normal_update()
    for v in bm.verts:
        n = noise.noise(v.co * freq + Vector((seed, seed * 1.7, seed * 0.3)))
        v.co += v.normal * n * amp
    return bm


def cut_faces(bm, pred):
    """Supprime les faces dont le centre vérifie pred(centre) (ouverture dans une plaque)."""
    kill = [f for f in bm.faces if pred(f.calc_center_median())]
    bmesh.ops.delete(bm, geom=kill, context='FACES')
    return bm


# ------------------------------------------------------------------ export
def unity_vec(v):
    return np.array([v[0], v[2], v[1]], dtype=np.float64)


class Bone:
    def __init__(self, name, parent, pivot, axes=None):
        """pivot : coordonnées Blender. axes : (X, Y, Z) du repère local de l'os, en coordonnées Unity monde."""
        self.name, self.parent = name, parent
        self.pivot = unity_vec(pivot)
        self.axes = np.eye(3) if axes is None else np.array(axes, dtype=np.float64)


LIMB_DOWN = ((1, 0, 0), (0, 0, 1), (0, -1, 0))  # os de membre au repos : +Z vers le bas, +Y vers l'avant


def quat_from_axes(ax):
    """Quaternion Unity (x, y, z, w) d'une base (X, Y, Z) : colonnes de la matrice de rotation."""
    m = np.array(ax).T  # colonnes = axes
    t = m[0, 0] + m[1, 1] + m[2, 2]
    if t > 0:
        s = math.sqrt(t + 1.0) * 2
        w = 0.25 * s
        x = (m[2, 1] - m[1, 2]) / s
        y = (m[0, 2] - m[2, 0]) / s
        z = (m[1, 0] - m[0, 1]) / s
    elif m[0, 0] > m[1, 1] and m[0, 0] > m[2, 2]:
        s = math.sqrt(1.0 + m[0, 0] - m[1, 1] - m[2, 2]) * 2
        w = (m[2, 1] - m[1, 2]) / s
        x = 0.25 * s
        y = (m[0, 1] + m[1, 0]) / s
        z = (m[0, 2] + m[2, 0]) / s
    elif m[1, 1] > m[2, 2]:
        s = math.sqrt(1.0 + m[1, 1] - m[0, 0] - m[2, 2]) * 2
        w = (m[0, 2] - m[2, 0]) / s
        x = (m[0, 1] + m[1, 0]) / s
        y = 0.25 * s
        z = (m[1, 2] + m[2, 1]) / s
    else:
        s = math.sqrt(1.0 + m[2, 2] - m[0, 0] - m[1, 1]) * 2
        w = (m[1, 0] - m[0, 1]) / s
        x = (m[0, 2] + m[2, 0]) / s
        y = (m[1, 2] + m[2, 1]) / s
        z = 0.25 * s
    return [x, y, z, w]


def evaluated_mesh(ob):
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))
    me.transform(ob.matrix_world)
    if ob.get('sharp', 0) and ob['sharp'] < 180:
        me.set_sharp_from_angle(angle=math.radians(ob['sharp']))
    return me


def curvature(P, N, tris, nverts):
    """Convexité par sommet (usure des arêtes) et creux (occlusion) à partir des voisins."""
    acc = np.zeros(nverts)
    cnt = np.zeros(nverts)
    for a, b in ((0, 1), (1, 2), (2, 0)):
        i, j = tris[:, a], tris[:, b]
        d = P[j] - P[i]
        l = np.linalg.norm(d, axis=1) + 1e-9
        k = -np.einsum('ij,ij->i', N[i], d) / l  # > 0 : le voisin est "derrière" -> arête convexe
        np.add.at(acc, i, k)
        np.add.at(cnt, i, 1)
        np.add.at(acc, j, np.einsum('ij,ij->i', N[j], d) / l)
        np.add.at(cnt, j, 1)
    return acc / np.maximum(cnt, 1)


def export_part(p, bones, outdir, emissive_fn, pulse_fn):
    """Écrit Mesh_<nom>.bytes : sommets dans le repère de l'os, sous-maillages par matériau."""
    bone = bones[p.bone]
    pos, nrm, uvs, mats, tri = [], [], [], [], []
    base = 0
    for ob in p.objs:
        me = evaluated_mesh(ob)
        me.calc_loop_triangles()
        cn = np.array([v.vector[:] for v in me.corner_normals])
        co = np.array([v.co[:] for v in me.vertices])
        loops_v = np.array([l.vertex_index for l in me.loops])
        uvl = me.uv_layers.active
        uv = np.array([d.uv[:] for d in uvl.data]) if uvl else np.zeros((len(me.loops), 2))
        # un sommet par coin, puis soudure des coins identiques
        key = np.round(np.hstack([loops_v[:, None] * 1.0, cn * 1000, uv * 1000]))
        _, first, inv = np.unique(key, axis=0, return_index=True, return_inverse=True)
        inv = inv.reshape(-1)
        P = co[loops_v[first]]
        N = cn[first]
        UV = uv[first]
        T = np.array([inv[list(t.loops)] for t in me.loop_triangles], dtype=np.int64).reshape(-1, 3)
        pos.append(P); nrm.append(N); uvs.append(UV)
        tri.append((ob['mat'], T + base))
        base += len(P)
        bpy.data.meshes.remove(me)
    P = np.vstack(pos); N = np.vstack(nrm); UV = np.vstack(uvs)
    # attributs de couleur (calculés en coordonnées Blender monde)
    allT = np.vstack([t for _, t in tri])
    conv = curvature(P, N, allT, len(P))
    R = np.clip(conv * 6.0, 0, 1)            # usure des arêtes vives
    G = np.clip(1.0 + conv * 5.0, 0.25, 1)    # 1 = dégagé, < 1 = creux
    B = np.array([emissive_fn(p.name, P[i], tri) for i in range(len(P))]) if emissive_fn else np.zeros(len(P))
    A = np.array([pulse_fn(P[i]) for i in range(len(P))]) if pulse_fn else np.zeros(len(P))
    # matériau émissif : masque plein
    for m, T in tri:
        if m in ('lueur', 'lueur_douce', 'conduit', 'rune'):
            B[np.unique(T)] = 1.0
    C = (np.clip(np.stack([R, G, B, A], 1), 0, 1) * 255).astype(np.uint8)
    # vers Unity : échange Y/Z, puis repère local de l'os
    PU = P[:, [0, 2, 1]] - bone.pivot
    NU = N[:, [0, 2, 1]]
    ax = bone.axes
    PL = PU @ ax.T
    NL = NU @ ax.T
    groups = {}
    for m, T in tri:
        groups.setdefault(m, []).append(T[:, [0, 2, 1]])  # inversion du sens (changement de main)
    with open(os.path.join(outdir, f'Mesh_{p.name}.bytes'), 'wb') as f:
        f.write(b'KMSH')
        f.write(struct.pack('<iii', 1, len(P), len(groups)))
        f.write(PL.astype('<f4').tobytes())
        f.write(NL.astype('<f4').tobytes())
        f.write(UV.astype('<f4').tobytes())
        f.write(C.tobytes())
        for m, Ts in groups.items():
            idx = np.vstack(Ts).astype('<i4').reshape(-1)
            nb = m.encode('utf-8')
            f.write(struct.pack('<i', len(nb)))
            f.write(nb)
            f.write(struct.pack('<i', len(idx)))
            f.write(idx.tobytes())
    return len(P), int(sum(len(T) for _, T in tri))


def export_rig(bones, outdir, fname, extra=None):
    data = {'bones': [], 'parts': []}
    for b in bones.values():
        data['bones'].append({'name': b.name, 'parent': b.parent, 'pos': b.pivot.tolist(),
                              'rot': quat_from_axes(b.axes)})
    for p in PARTS.values():
        data['parts'].append({'name': p.name, 'bone': p.bone, 'mesh': f'Mesh_{p.name}'})
    if extra:
        data.update(extra)
    with open(os.path.join(outdir, fname), 'w') as f:
        json.dump(data, f, indent=1)
