# Render resource nodes at game scale (headless Blender).
#   blender -b --factory-startup --python render_res_scene.py -- <out.png> <fbx|height|x|z[|yaw]> ...
# Heights are metres above ground, matching BattleBootstrap.ResHeight.
import bpy, sys, os, math
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:]
out_png = argv[0]

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

for spec in argv[1:]:
    # path|height|x|z[|yaw_deg] -- ":" cannot be used, Windows paths contain one
    parts = spec.split("|")
    path, h, x, z = parts[0], float(parts[1]), float(parts[2]), float(parts[3])
    yaw = float(parts[4]) if len(parts) > 4 else 0.0
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    new = [o for o in bpy.data.objects if o not in before]
    for o in new:
        o.rotation_euler = (o.rotation_euler.x, o.rotation_euler.y,
                            o.rotation_euler.z + math.radians(yaw))
        o.location = (o.location.x + x, o.location.y + z, o.location.z)
        o.scale = (o.scale.x * h, o.scale.y * h, o.scale.z * h)
        # FBX exports from our scripts keep +Z up in Blender; game loads them
        # through Unity's Y-up conversion, so the preview only has to match
        # proportions, not orientation.
    print("ADD|%s|h=%.2f" % (os.path.basename(path), h))

# ground
bpy.ops.mesh.primitive_plane_add(size=40, location=(0, 0, 0))
gm = bpy.data.materials.new("ground")
gm.use_nodes = True
gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.20, 0.23, 0.17, 1)
bpy.context.object.data.materials.append(gm)

sun = bpy.data.lights.new("sun", "SUN")
sun.energy = 3.6
sun.angle = 0.12
so = bpy.data.objects.new("sun", sun)
so.rotation_euler = (0.72, 0.15, 0.6)
scene.collection.objects.link(so)

world = bpy.data.worlds.new("w")
world.use_nodes = True
world.node_tree.nodes["Background"].inputs[0].default_value = (0.42, 0.52, 0.62, 1)
world.node_tree.nodes["Background"].inputs[1].default_value = 0.9
scene.world = world

cam_data = bpy.data.cameras.new("cam")
cam_data.angle = 0.62
cam = bpy.data.objects.new("cam", cam_data)
scene.collection.objects.link(cam)
scene.camera = cam
# game camera: ~50 deg elevation, 16 m out, looking at the middle of the group
cam.location = Vector((0.0, -13.0, 11.0))
cam.rotation_euler = ((Vector((0, 0, 1.2)) - cam.location).to_track_quat("-Z", "Y").to_euler())

scene.render.engine = "CYCLES"
scene.cycles.device = "CPU"
scene.cycles.samples = 48
scene.cycles.use_denoising = True
scene.render.resolution_x = 720
scene.render.resolution_y = 480
scene.render.filepath = out_png
scene.view_settings.view_transform = "Standard"
bpy.ops.render.render(write_still=True)
print("RENDERED|" + out_png)
