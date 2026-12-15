# Approximate preview of the terrain ground (headless Blender).
#   blender -b --factory-startup --python render_ground_preview.py -- <tex.png> <tuft.png> <out.png> [tile_m] [count]
#
# Not an engine screenshot: it reproduces the *material recipe* (world-space UV,
# one repeat per `tile_m`, grass tuft cards every ~3 m) so the tiling scale and
# tuft density can be judged before launching the game.
import bpy, sys, os, math, random
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:]
tex, tuft, out = argv[0], argv[1], argv[2]
tile = float(argv[3]) if len(argv) > 3 else 2.0
count = int(argv[4]) if len(argv) > 4 else 220
# "r,g,b" -- multiplies the texture, same as `materials[m].color` in game
tint = [float(x) for x in argv[5].split(",")] if len(argv) > 5 else [1.0, 1.0, 1.0]

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
random.seed(11)

# ground plane 26 x 26 m with world-space UVs (one texture repeat every tile metres)
bpy.ops.mesh.primitive_plane_add(size=26, location=(0, 0, 0))
plane = bpy.context.object
me = plane.data
uv = me.uv_layers.active.data
for poly in me.polygons:
    for li in poly.loop_indices:
        v = me.vertices[me.loops[li].vertex_index].co
        uv[li].uv = (v.x / tile, v.y / tile)

img = bpy.data.images.load(tex, check_existing=True)
mat = bpy.data.materials.new("ground")
mat.use_nodes = True
bsdf = mat.node_tree.nodes["Principled BSDF"]
node = mat.node_tree.nodes.new("ShaderNodeTexImage")
node.image = img
if tint != [1.0, 1.0, 1.0]:
    mix = mat.node_tree.nodes.new("ShaderNodeMixRGB")
    mix.blend_type = "MULTIPLY"
    mix.inputs["Fac"].default_value = 1.0
    mix.inputs["Color2"].default_value = (tint[0], tint[1], tint[2], 1.0)
    mat.node_tree.links.new(node.outputs["Color"], mix.inputs["Color1"])
    mat.node_tree.links.new(mix.outputs["Color"], bsdf.inputs["Base Color"])
else:
    mat.node_tree.links.new(node.outputs["Color"], bsdf.inputs["Base Color"])
bsdf.inputs["Roughness"].default_value = 0.9
plane.data.materials.append(mat)

# grass tuft cards
timg = bpy.data.images.load(tuft, check_existing=True)
tmat = bpy.data.materials.new("tuft")
tmat.use_nodes = True
tn = tmat.node_tree
tb = tn.nodes["Principled BSDF"]
tnode = tn.nodes.new("ShaderNodeTexImage")
tnode.image = timg
tn.links.new(tnode.outputs["Color"], tb.inputs["Base Color"])
tn.links.new(tnode.outputs["Alpha"], tb.inputs["Alpha"])
tmat.blend_method = "CLIP"
tmat.alpha_threshold = 0.35
tb.inputs["Roughness"].default_value = 0.9

for i in range(count):
    x = random.uniform(-12.5, 12.5)
    y = random.uniform(-12.5, 12.5)
    a = random.uniform(0, math.pi)
    s = random.uniform(0.8, 1.3)
    for k in (0, 1):
        bpy.ops.mesh.primitive_plane_add(size=1.0, location=(x, y, 0.17 * s))
        p = bpy.context.object
        p.scale = (0.46 * s, 0.34 * s, 1.0)
        p.rotation_euler = (math.radians(90), 0, a + k * math.pi / 2)
        p.data.materials.append(tmat)

sun = bpy.data.lights.new("sun", "SUN")
sun.energy = 4.0
sun.angle = 0.10
so = bpy.data.objects.new("sun", sun)
so.rotation_euler = (0.75, 0.12, 0.55)
scene.collection.objects.link(so)

world = bpy.data.worlds.new("w")
world.use_nodes = True
world.node_tree.nodes["Background"].inputs[0].default_value = (0.55, 0.62, 0.72, 1)
world.node_tree.nodes["Background"].inputs[1].default_value = 0.85
scene.world = world

cam_data = bpy.data.cameras.new("cam")
cam_data.angle = 0.62
cam = bpy.data.objects.new("cam", cam_data)
scene.collection.objects.link(cam)
scene.camera = cam
cam.location = Vector((0.0, -13.0, 12.0))
cam.rotation_euler = ((Vector((0, 0, 0.6)) - cam.location).to_track_quat("-Z", "Y").to_euler())

scene.render.engine = "CYCLES"
scene.cycles.device = "CPU"
scene.cycles.samples = 32
scene.cycles.use_denoising = True
scene.render.resolution_x = 760
scene.render.resolution_y = 520
scene.render.filepath = out
scene.view_settings.view_transform = "Standard"
bpy.ops.render.render(write_still=True)
print("RENDERED|" + out)
