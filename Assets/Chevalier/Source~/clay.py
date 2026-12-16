import bpy, sys, math
from mathutils import Vector
BLEND, OUT = sys.argv[1], sys.argv[2]
views = sys.argv[3].split(',')
bpy.ops.wm.open_mainfile(filepath=BLEND)
sc = bpy.context.scene
sc.render.engine = 'CYCLES'; sc.cycles.samples = 8; sc.cycles.use_denoising = True
m = bpy.data.materials.new('clay'); m.use_nodes = True
m.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (0.6, 0.6, 0.6, 1)
e = bpy.data.materials.new('e'); e.use_nodes = True
e.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (0.1, 0.4, 1, 1)
for ob in sc.objects:
    if ob.type == 'MESH':
        ob.data.materials.clear(); ob.data.materials.append(e if ob.get('mat', '').startswith('lueur') else m)
from mathutils import Matrix
blade = Vector((0.15, 0.55, -1.0)).normalized(); fore = Vector((0, 0.35, -1.0))
z = (fore - blade * fore.dot(blade)).normalized(); x = blade.cross(z)
G = Matrix.Translation((0.315, 0.1, 1.05)) @ Matrix((x, blade, z)).transposed().to_4x4()
for ob in sc.objects:
    if ob.get('part') in ('Epee', 'Gantelet_R'): ob.matrix_world = G @ ob.matrix_world
w = bpy.data.worlds.new('W'); sc.world = w; w.use_nodes = True
w.node_tree.nodes['Background'].inputs[0].default_value = (0.8, 0.8, 0.85, 1)
sc.render.resolution_x = 700; sc.render.resolution_y = 900
c = bpy.data.cameras.new('C'); c.lens = 50
co = bpy.data.objects.new('C', c); sc.collection.objects.link(co); sc.camera = co
P = {'f': ((0, 5, 1.3), (0, 0, 1.25)), 'tq': ((3, 4, 1.6), (0, 0, 1.25)), 's': ((5, 0, 1.3), (0, 0, 1.25)), 'b': ((-1.5, -4.5, 1.6), (0, 0, 1.25)),
     'top': ((0.6, 1.2, 2.3), (0, 0, 1.9)), 'h': ((0.5, 0.9, 2.3), (0, 0, 2.18)), 'heart': ((0.2, 0.6, 1.8), (-0.08, 0.08, 1.75))}
for v in views:
    loc, t = P[v]
    co.location = loc; d = Vector(t) - Vector(loc); co.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    c.lens = 50 if v in ('f', 'tq', 's', 'b') else 60
    sc.render.filepath = f'{OUT}_{v}.png'; bpy.ops.render.render(write_still=True)
