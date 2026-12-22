"""Aperçus Cycles du chevalier. Usage : python render.py <blend> <sortie.png> <vue> [samples] [res]"""
import bpy, sys, math
from mathutils import Vector, Matrix

BLEND, OUT, VIEW = sys.argv[1], sys.argv[2], sys.argv[3]
SPP = int(sys.argv[4]) if len(sys.argv) > 4 else 48
RES = int(sys.argv[5]) if len(sys.argv) > 5 else 900
bpy.ops.wm.open_mainfile(filepath=BLEND)
sc = bpy.context.scene
sc.render.engine = 'CYCLES'
sc.cycles.device = 'CPU'
sc.cycles.samples = SPP
sc.cycles.use_denoising = True
sc.cycles.max_bounces = 4
sc.view_settings.view_transform = 'AgX'
sc.view_settings.look = 'AgX - Medium High Contrast'
sc.render.film_transparent = False


def mat(name, base, metal, rough, emit=None, strength=0.0, wear=True):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    bsdf = nt.nodes['Principled BSDF']
    bsdf.inputs['Metallic'].default_value = metal
    if emit:
        bsdf.inputs['Base Color'].default_value = (*base, 1)
        bsdf.inputs['Emission Color'].default_value = (*emit, 1)
        bsdf.inputs['Emission Strength'].default_value = strength
        bsdf.inputs['Roughness'].default_value = rough
        return m
    tex = nt.nodes.new('ShaderNodeTexNoise'); tex.inputs['Scale'].default_value = 60; tex.inputs['Detail'].default_value = 8
    ramp = nt.nodes.new('ShaderNodeMapRange'); ramp.inputs['To Min'].default_value = rough * 0.7; ramp.inputs['To Max'].default_value = rough * 1.3
    nt.links.new(tex.outputs['Fac'], ramp.inputs['Value'])
    nt.links.new(ramp.outputs['Result'], bsdf.inputs['Roughness'])
    bump = nt.nodes.new('ShaderNodeBump'); bump.inputs['Strength'].default_value = 0.08
    tex2 = nt.nodes.new('ShaderNodeTexNoise'); tex2.inputs['Scale'].default_value = 220
    nt.links.new(tex2.outputs['Fac'], bump.inputs['Height'])
    nt.links.new(bump.outputs['Normal'], bsdf.inputs['Normal'])
    if wear:
        geo = nt.nodes.new('ShaderNodeNewGeometry')
        mr = nt.nodes.new('ShaderNodeMapRange'); mr.inputs['From Min'].default_value = 0.52; mr.inputs['From Max'].default_value = 0.6
        nt.links.new(geo.outputs['Pointiness'], mr.inputs['Value'])
        mix = nt.nodes.new('ShaderNodeMix'); mix.data_type = 'RGBA'
        mix.inputs[6].default_value = (*base, 1)
        mix.inputs[7].default_value = (base[0] * 5 + 0.05, base[1] * 5 + 0.05, base[2] * 5 + 0.055, 1)
        nt.links.new(mr.outputs['Result'], mix.inputs['Factor'])
        nt.links.new(mix.outputs[2], bsdf.inputs['Base Color'])
    else:
        bsdf.inputs['Base Color'].default_value = (*base, 1)
    return m


BLUE = (0.25, 0.6, 1.0)
M = {
    'acier': mat('acier', (0.035, 0.035, 0.04), 1.0, 0.42),
    'acier_lame': mat('acier_lame', (0.05, 0.05, 0.055), 1.0, 0.3),
    'acier_clair': mat('acier_clair', (0.09, 0.085, 0.08), 1.0, 0.35),
    'coeur': mat('coeur', (0.02, 0.02, 0.025), 1.0, 0.3),
    'laiton': mat('laiton', (0.05, 0.06, 0.08), 1.0, 0.3),
    'cuir': mat('cuir', (0.035, 0.022, 0.015), 0.0, 0.6, wear=False),
    'maille': mat('maille', (0.04, 0.04, 0.045), 1.0, 0.5, wear=False),
    'tissu': mat('tissu', (0.018, 0.02, 0.026), 0.0, 0.9, wear=False),
    'vide': mat('vide', (0.0, 0.0, 0.0), 0.0, 1.0, wear=False),
    'lueur': mat('lueur', (0.1, 0.3, 0.6), 0.0, 0.4, BLUE, 30.0),
    'lueur_douce': mat('lueur_douce', (0.1, 0.25, 0.5), 0.0, 0.2, BLUE, 8.0),
    'conduit': mat('conduit', (0.03, 0.05, 0.09), 0.5, 0.25, BLUE, 0.8),
    'rune': mat('rune', (0.1, 0.3, 0.6), 0.0, 0.4, BLUE, 15.0),
}
for ob in sc.objects:
    if ob.type == 'MESH' and 'mat' in ob:
        ob.data.materials.clear()
        ob.data.materials.append(M[ob['mat']])

# pose de présentation : l'espadon tenu pointe vers le sol, en avant
names_weapon = {'lame', 'gorge', 'garde', 'quillon', 'ecusson', 'gemme', 'fusee', 'bande', 'pommeau', 'pommeau_bout',
                'manchette', 'paume_r', 'phalanges', 'dos_main_r', 'pouce_r'}
blade = Vector((0.15, 0.55, -1.0)).normalized()
fore = Vector((0, 0.35, -1.0))
z = (fore - blade * fore.dot(blade)).normalized()
x = blade.cross(z)
R = Matrix((x, blade, z)).transposed().to_4x4()
G = Matrix.Translation((0.315, 0.1, 1.05)) @ R
for ob in sc.objects:
    if ob.get('part') in ('Epee', 'Gantelet_R'):
        ob.matrix_world = G @ ob.matrix_world

if VIEW == 'plie':
    def rot(parts, pivot, deg):
        T = Matrix.Translation(pivot) @ Matrix.Rotation(math.radians(deg), 4, 'X') @ Matrix.Translation(-Vector(pivot))
        for ob in sc.objects:
            if ob.get('part') in parts: ob.matrix_world = T @ ob.matrix_world
        return T
    for ob in sc.objects:
        if ob.get('part') in ('Epee', 'Gantelet_R'): ob.hide_render = True
    E = Vector((0.315, 0, 1.50))
    rot({'AvantBrasArmure_R'}, E, 100); rot({'Coude_R'}, E, 50)
    T = rot({'Epaule_L', 'BrasArmure_L', 'Coude_L', 'AvantBrasArmure_L', 'Gantelet_L'}, Vector((-0.315, 0, 1.90)), 70)
    EL = T @ Vector((-0.315, 0, 1.50))
    rot({'AvantBrasArmure_L', 'Gantelet_L'}, EL, 80); rot({'Coude_L'}, EL, 40)
    T = rot({'CuisseArmure_R', 'Genou_R', 'JambeArmure_R'}, Vector((0.125, 0, 1.22)), 70)
    KR = T @ Vector((0.125, 0, 0.64))
    rot({'JambeArmure_R'}, KR, -110); rot({'Genou_R'}, KR, -55)

w = bpy.data.worlds.new('W'); sc.world = w; w.use_nodes = True
w.node_tree.nodes['Background'].inputs[0].default_value = (0.004, 0.006, 0.012, 1)
w.node_tree.nodes['Background'].inputs[1].default_value = 1.0


def light(kind, loc, energy, color, size=1.0, target=(0, 0, 1.6)):
    l = bpy.data.lights.new('L', kind); l.energy = energy; l.color = color
    if kind == 'AREA': l.size = size
    else: l.shadow_soft_size = size
    o = bpy.data.objects.new('L', l); sc.collection.objects.link(o); o.location = loc
    d = Vector(target) - Vector(loc); o.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()


def camera(loc, target, lens):
    c = bpy.data.cameras.new('C'); c.lens = lens
    o = bpy.data.objects.new('C', c); sc.collection.objects.link(o); o.location = loc
    d = Vector(target) - Vector(loc); o.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    sc.camera = o


# sol de pavés mouillés sombres
bpy.ops.mesh.primitive_plane_add(size=20)
fl = bpy.context.object
fm = mat('sol', (0.01, 0.01, 0.012), 0.0, 0.15, wear=False)
fl.data.materials.append(fm)

light('AREA', (-2.5, -2.0, 3.6), 900, (0.55, 0.65, 1.0), 2.0)        # contre-jour froid
light('AREA', (2.6, 2.4, 2.2), 260, (1.0, 0.72, 0.45), 1.5)          # accent chaud (réverbère)
light('AREA', (0.0, 3.5, 1.5), 60, (0.6, 0.7, 1.0), 3.0)             # débouché de face
light('POINT', tuple(Vector((-0.085, 0.2, 1.74))), 6, (0.3, 0.6, 1.0), 0.02)

sc.render.resolution_x = RES
sc.render.resolution_y = int(RES * (1.25 if VIEW in ('face', 'trois_quarts') else 0.75))
if VIEW == 'trois_quarts':
    camera((2.8, 4.3, 1.6), (0, 0, 1.25), 42)
elif VIEW == 'face':
    camera((0.0, 5.0, 1.4), (0, 0, 1.25), 40)
elif VIEW == 'coeur':
    camera((0.25, 0.75, 1.82), (-0.07, 0.08, 1.75), 50)
elif VIEW == 'casque':
    camera((0.45, 0.75, 2.25), (0, 0.02, 2.17), 55)
elif VIEW == 'coeur_seul':
    for ob in sc.objects:
        if ob.type == 'MESH' and ob.get('part') not in ('Coeur',) and ob.name != 'Plane': ob.hide_render = True
    camera((0.05, 0.45, 1.80), (-0.085, 0.085, 1.75), 60)
elif VIEW == 'bras':
    fl.hide_render = True
    light('AREA', (0.4, 0.2, 0.6), 30, (1.0, 0.75, 0.5), 0.5, (0, 0.3, 0))
    light('AREA', (-0.5, 0.6, 0.3), 40, (0.5, 0.65, 1.0), 0.5, (0, 0.3, 0))
    camera((0.28, -0.12, 0.2), (0, 0.3, 0), 45)
elif VIEW == 'plie':
    camera((2.6, 1.6, 1.6), (0, 0.1, 1.3), 40)
elif VIEW == 'dos':
    camera((-1.4, -2.8, 1.9), (0, 0, 1.5), 45)
sc.render.filepath = OUT
bpy.ops.render.render(write_still=True)
