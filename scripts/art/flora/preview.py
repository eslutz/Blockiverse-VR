"""Contact sheets for looking at the models. Run inside Blender:

    blender -b -P scripts/art/flora/preview.py -- OUT.png id [id ...]     (@wild, @garden or a prefix* also work)
"""
import fnmatch
import math
import pathlib
import sys

import bpy

HERE = pathlib.Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import build

args = sys.argv[sys.argv.index("--") + 1:]
out, wanted = args[0], args[1:]
models = build.read_models()
names = []
for w in wanted:
    if w == "@garden": names += [n for n in models if n.startswith("garden_")]
    elif w == "@wild": names += [n for n in models if not n.startswith("garden_")]
    else: names += fnmatch.filter(models, w)

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
palette = bpy.data.images.load(str(build.PALETTE))
mat = bpy.data.materials.new("palette")
mat.use_nodes = True
nodes = mat.node_tree.nodes
tex = nodes.new("ShaderNodeTexImage"); tex.image = palette; tex.interpolation = "Closest"
bsdf = nodes["Principled BSDF"]; bsdf.inputs["Roughness"].default_value = .95
bsdf.inputs["Specular IOR Level"].default_value = 0
mat.node_tree.links.new(tex.outputs[0], bsdf.inputs["Base Color"])

tall = max(max(p[1] for p in models[n].points) for n in names)
pitch_x, pitch_z = 1.12, 1.0
cols = min(len(names), max(4, round(math.sqrt(len(names) * 1.9)))) if tall < 1.2 else min(len(names), 8)
rows = math.ceil(len(names) / cols)
ground = bpy.data.materials.new("ground"); ground.use_nodes = True
ground.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (.17, .13, .085, 1)
ground.node_tree.nodes["Principled BSDF"].inputs["Specular IOR Level"].default_value = 0
step = 1.0 + tall * 1.9
for i, n in enumerate(names):
    m = models[n]
    x, y = (i % cols) * pitch_x, -(i // cols) * step
    mesh = bpy.data.meshes.new(n)
    # The OBJ is right handed with +Y up, like Blender's own importer expects.
    mesh.from_pydata([(p[0], -p[2], p[1]) for p in m.points], [], [f[:3] for f in m.faces])
    uv = mesh.uv_layers.new()
    for loop in mesh.loops: uv.data[loop.index].uv = m.uvs[loop.vertex_index]
    mesh.normals_split_custom_set_from_vertices([(q[0], -q[2], q[1]) for q in m.normals])
    mesh.materials.append(mat)
    o = bpy.data.objects.new(n, mesh); o.location = (x, y, 0); scene.collection.objects.link(o)
    bpy.ops.mesh.primitive_cube_add(size=1, location=(x, y, -.5)); bpy.context.object.data.materials.append(ground)

sun = bpy.data.lights.new("sun", "SUN"); sun.energy = 3.4; sun.angle = .05; sun.use_shadow = True
so = bpy.data.objects.new("sun", sun); so.rotation_euler = (math.radians(42), math.radians(-24), 0); scene.collection.objects.link(so)
world = bpy.data.worlds.new("w"); world.use_nodes = True; scene.world = world
world.node_tree.nodes["Background"].inputs[0].default_value = (.55, .7, .85, 1); world.node_tree.nodes["Background"].inputs[1].default_value = .75
cam = bpy.data.cameras.new("cam"); cam.type = "ORTHO"
co = bpy.data.objects.new("cam", cam); scene.collection.objects.link(co); scene.camera = co
tilt = math.radians(28)
w, h = cols * pitch_x, (rows - 1) * step * math.sin(tilt) + (tall + .15) * math.cos(tilt) + 1.0 * math.sin(tilt) + .25
centre = ((cols - 1) * pitch_x / 2, -(rows - 1) * step / 2, tall / 2 - .1)
co.rotation_euler = (math.radians(90) - tilt, 0, 0)
co.location = (centre[0], centre[1] - 30 * math.cos(tilt), centre[2] + 30 * math.sin(tilt))
cam.ortho_scale = max(w, h)
scene.render.resolution_x = 1500; scene.render.resolution_y = max(200, round(1500 * h / w))
if h > w: scene.render.resolution_y = 1500; scene.render.resolution_x = round(1500 * w / h)
scene.render.engine = "BLENDER_EEVEE"
scene.eevee.taa_render_samples = 16
scene.view_settings.view_transform = "Standard"
scene.render.filepath = out
bpy.ops.render.render(write_still=True)
