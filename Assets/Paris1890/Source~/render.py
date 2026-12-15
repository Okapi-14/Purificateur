"""Rendus de prévisualisation : planche par asset + scène de rue nocturne. Usage : render.py <blend> <dossier_rendus> [scene|assets] [samples]"""
import bpy, sys, math
from mathutils import Vector

BLEND, OUT, MODE, SPP = sys.argv[-4], sys.argv[-3], sys.argv[-2], int(sys.argv[-1])
bpy.ops.wm.open_mainfile(filepath=BLEND)
sc = bpy.context.scene
sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.samples = SPP
sc.cycles.use_denoising = True
sc.view_settings.view_transform = 'AgX'; sc.view_settings.look = 'AgX - Punchy'
sc.cycles.max_bounces = 4
src = {o.name: o for o in sc.objects}

def world(col, strength):
    w = bpy.data.worlds.new('W') if not sc.world else sc.world
    sc.world = w; w.use_nodes = True
    bg = w.node_tree.nodes['Background']
    bg.inputs[0].default_value = (*col, 1); bg.inputs[1].default_value = strength

def inst(name, loc, rotz=0, scale=1):
    o = bpy.data.objects.new(name + '_i', src[name].data)
    sc.collection.objects.link(o); o.location = loc; o.rotation_euler.z = math.radians(rotz); o.scale = (scale,) * 3
    return o

def light(kind, loc, energy, color=(1, 1, 1), size=1.0, rot=None):
    l = bpy.data.lights.new('L', kind); l.energy = energy; l.color = color
    if kind == 'AREA': l.size = size
    if kind in ('POINT', 'SPOT'): l.shadow_soft_size = size
    o = bpy.data.objects.new('L', l); sc.collection.objects.link(o); o.location = loc
    if rot: o.rotation_euler = [math.radians(r) for r in rot]
    return o

def camera(loc, target, lens=35):
    c = bpy.data.cameras.new('C'); c.lens = lens
    o = bpy.data.objects.new('C', c); sc.collection.objects.link(o); o.location = loc
    d = Vector(target) - Vector(loc); o.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    sc.camera = o; return o

for o in list(sc.objects): o.hide_render = True

if MODE == 'pluie':
    import random
    random.seed(4)
    for im in bpy.data.images:
        for k in ('Paves', 'Pierre'):
            if im.filepath.endswith(f'/{k}_BaseColor.png') or im.filepath.endswith(f'/{k}_Normal.png') or im.filepath.endswith(f'/{k}_MaskMap.png'):
                im.filepath = im.filepath.replace(f'/{k}_', f'/{k}Mouille_'); im.reload()
    sc.render.resolution_x, sc.render.resolution_y = 1600, 900
    world((0.01, 0.015, 0.03), 1.0)
    for i in range(-3, 4):
        inst('Facade_Haussmann_Travee_Eclairee' if i % 3 == 0 else 'Facade_Haussmann_Travee', (i * 3.6, 6, 0))
        inst('Facade_Haussmann_Travee' if i % 2 else 'Facade_Haussmann_Travee_Eclairee', (i * 3.6, -6, 0), 180)
    for y in (-4.6, 4.6):
        inst('Facade_Haussmann_Travee', (14.5, y, 0), -90)
    for i in range(-3, 6):
        for j in (-1, 0, 1):
            inst('Sol_Paves_4x4', (i * 4, j * 4, 0))
    lamps = [(-8, 4.4), (3.5, 4.4), (-2, -4.4), (9.5, -4.4)]
    for x, y in lamps:
        o = inst('Reverbere_Gaz', (x, y, 0)); o.visible_shadow = False
        light('POINT', (x, y, 3.85), 450, (1.0, 0.5, 0.18), 0.15)
    inst('Pilier_Brise', (6.5, 1.0, 0), 20); inst('Pilier_Corniche', (-1.5, -3.4, 0))
    inst('Debris_Pierres', (7.6, -0.6, 0), 60); inst('Debris_Pierres', (-1.0, 3.4, 0), 200)
    inst('Colonne_Morris', (11.0, 3.2, 0)); inst('Banc_Public', (-4.5, 4.6, 0), 180)
    inst('Tonneau', (1.0, -4.7, 0)); inst('Caisse_Bois', (1.8, -4.6, 0), 15)
    # contre-jour froid dans la brume au bout de la rue
    sp = light('SPOT', (26, 0, 11), 60000, (0.55, 0.7, 1.0), 1.5)
    sp.rotation_euler = (Vector((-4, 0, 0)) - sp.location).to_track_quat('-Z', 'Y').to_euler()
    sp.data.spot_size = math.radians(42); sp.data.spot_blend = 0.6
    light('SUN', (0, 0, 30), 0.25, (0.5, 0.6, 1.0), rot=(50, 0, 90))
    bpy.ops.mesh.primitive_cube_add(size=1, location=(4, 0, 9)); fog = bpy.context.active_object
    fog.scale = (60, 20, 18); m = bpy.data.materials.new('Brume'); m.use_nodes = True
    nt = m.node_tree; nt.nodes.remove(nt.nodes['Principled BSDF'])
    vs = nt.nodes.new('ShaderNodeVolumePrincipled'); vs.inputs['Density'].default_value = 0.03
    vs.inputs['Color'].default_value = (0.75, 0.8, 0.9, 1); vs.inputs['Anisotropy'].default_value = 0.6
    nt.links.new(vs.outputs[0], nt.nodes['Material Output'].inputs['Volume']); fog.data.materials.append(m)
    sc.cycles.volume_step_rate = 3
    # pluie : traits fins
    import bmesh as _bm
    me = bpy.data.meshes.new('Pluie'); bm = _bm.new()
    for _ in range(9000):
        x = random.uniform(-8.5, 18); y = random.uniform(-5.5, 5.5); z = random.uniform(0, 14)
        L = random.uniform(0.3, 0.6); w = 0.003; dx = 0.06
        vs_ = [bm.verts.new(p) for p in ((x, y - w, z), (x, y + w, z), (x + dx, y + w, z + L), (x + dx, y - w, z + L))]
        bm.faces.new(vs_)
    bm.to_mesh(me); bm.free()
    rain = bpy.data.objects.new('Pluie', me); sc.collection.objects.link(rain)
    rm = bpy.data.materials.new('Pluie'); rm.use_nodes = True; nt = rm.node_tree; nt.nodes.clear()
    em = nt.nodes.new('ShaderNodeEmission'); em.inputs[0].default_value = (0.7, 0.8, 1.0, 1); em.inputs[1].default_value = 0.55
    tr = nt.nodes.new('ShaderNodeBsdfTransparent'); mx = nt.nodes.new('ShaderNodeMixShader'); mx.inputs[0].default_value = 0.6
    out = nt.nodes.new('ShaderNodeOutputMaterial')
    nt.links.new(em.outputs[0], mx.inputs[1]); nt.links.new(tr.outputs[0], mx.inputs[2]); nt.links.new(mx.outputs[0], out.inputs[0])
    me.materials.append(rm); rain.visible_shadow = False
    sc.view_settings.exposure = 0.2
    camera((-13.5, -0.8, 1.25), (6, 0.4, 3.6), 22)
    sc.render.filepath = f'{OUT}/pluie_rue.png'
    bpy.ops.render.render(write_still=True)
elif MODE == 'scene':
    sc.render.resolution_x, sc.render.resolution_y = 1600, 900
    world((0.03, 0.04, 0.065), 1.0)
    # rue : deux rangées de façades se faisant face, pavés au centre
    for i in range(-3, 4):
        inst('Facade_Haussmann_Travee_Eclairee' if i % 3 == 0 else 'Facade_Haussmann_Travee', (i * 3.6, 6, 0))
        inst('Facade_Haussmann_Travee' if i % 2 else 'Facade_Haussmann_Travee_Eclairee', (i * 3.6, -6, 0), 180)
    for i in range(-3, 4):
        for j in (-1, 0, 1):
            inst('Sol_Paves_4x4', (i * 4, j * 4, 0))
    for x in (-8, 3.5):
        inst('Reverbere_Gaz', (x, 4.4, 0))
    inst('Reverbere_Gaz', (-2, -4.4, 0))
    inst('Colonne_Morris', (7.5, -3.6, 0))
    inst('Banc_Public', (-4.5, 4.6, 0), 180)
    inst('Pilier_Brise', (1.2, 1.4, 0), 20); inst('Pilier_Corniche', (-1.5, -3.4, 0), 0)
    for y in (-3.6, 0, 3.6):
        inst('Facade_Haussmann_Travee_Eclairee' if y == 0 else 'Facade_Haussmann_Travee', (14.5, y, 0), -90)
    inst('Debris_Pierres', (2.6, 0.2, 0), 60); inst('Debris_Pierres', (-1.0, 3.6, 0), 200)
    inst('Tonneau', (6.0, 4.6, 0)); inst('Tonneau', (6.6, 4.3, 0), 40); inst('Caisse_Bois', (5.6, 3.8, 0), 15)
    inst('Caisse_Bois', (5.9, 3.85, 0.72), 40)
    inst('Lanterne_Murale', (9.2, 5.95, 3.6))
    for o in [o for o in sc.objects if o.name.startswith(('Reverbere', 'Lanterne'))]: o.visible_shadow = False
    sc.view_settings.exposure = 0.35
    for x, y in ((-8, 4.4), (3.5, 4.4), (-2, -4.4)):
        light('POINT', (x, y, 3.85), 550, (1.0, 0.55, 0.22), 0.15)
    light('POINT', (9.2, 5.3, 3.75), 350, (1.0, 0.55, 0.22), 0.1)
    light('SUN', (0, 0, 30), 1.4, (0.55, 0.65, 1.0), rot=(60, 0, -120)).data.angle = math.radians(2)
    # brume volumétrique
    bpy.ops.mesh.primitive_cube_add(size=1, location=(0, 0, 7)); fog = bpy.context.active_object
    fog.scale = (40, 18, 14); m = bpy.data.materials.new('Brume'); m.use_nodes = True
    nt = m.node_tree; nt.nodes.remove(nt.nodes['Principled BSDF'])
    vs = nt.nodes.new('ShaderNodeVolumePrincipled'); vs.inputs['Density'].default_value = 0.035
    vs.inputs['Color'].default_value = (0.7, 0.75, 0.85, 1)
    nt.links.new(vs.outputs[0], nt.nodes['Material Output'].inputs['Volume']); fog.data.materials.append(m)
    sc.cycles.volume_step_rate = 4
    camera((-13.5, -1.5, 1.75), (4, 1.0, 4.2), 24)
    sc.render.filepath = f'{OUT}/scene_rue.png'
    bpy.ops.render.render(write_still=True)
    camera((-1.0, -1.5, 1.6), (4.5, 6, 9.5), 22)
    sc.render.filepath = f'{OUT}/scene_facade.png'
    bpy.ops.render.render(write_still=True)
else:
    sc.render.resolution_x, sc.render.resolution_y = 640, 640
    world((0.05, 0.055, 0.065), 1.0)
    ground = inst('Sol_Paves_4x4', (0, 0, 0), scale=3)
    k = light('AREA', (4, -5, 6), 900, (1.0, 0.85, 0.7), 4, rot=(45, 0, 35))
    r = light('AREA', (-5, 3, 4), 300, (0.6, 0.7, 1.0), 4, rot=(60, 0, -120))
    names = [n for n in src if n != 'Sol_Paves_4x4']
    for n in names + ['Sol_Paves_4x4']:
        for o in sc.objects:
            if o.type == 'MESH': o.hide_render = True
        ob = inst(n, (0, 0, 0)); ob.hide_render = False
        ground.hide_render = (n.startswith('Facade') or n == 'Sol_Paves_4x4')
        bpy.context.view_layer.update()
        bb = [ob.matrix_world @ Vector(c) for c in ob.bound_box]
        mn = Vector([min(v[i] for v in bb) for i in range(3)]); mx = Vector([max(v[i] for v in bb) for i in range(3)])
        c = (mn + mx) / 2; size = (mx - mn).length
        d = Vector((0.75, -1.6, 0.45)).normalized()
        if n.startswith('Facade'): d = Vector((0.45, -1.6, 0.15)).normalized()
        if n == 'Sol_Paves_4x4': d = Vector((0.3, -0.6, 1.2)).normalized()
        cam = camera(c + d * size * 1.25, c, 50)
        k.location = c + Vector((size, -size, size * 1.2)); r.location = c + Vector((-size, size * 0.6, size * 0.8))
        for L in (k, r): L.rotation_euler = (c - L.location).to_track_quat('-Z', 'Y').to_euler()
        k.data.energy = 120 * size ** 2; r.data.energy = 40 * size ** 2
        sc.render.filepath = f'{OUT}/asset_{n}.png'
        bpy.ops.render.render(write_still=True)
        bpy.data.objects.remove(ob); bpy.data.objects.remove(cam)
