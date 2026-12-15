# Render a unit FBX in a chosen animation pose (headless Blender).
#
#   blender -b --factory-startup --python render_unit_pose.py -- <fbx> <out.png> <clip> <frac> <view>
#     clip : action name (contains-match) or "-" for the rest pose
#     frac : 0..1 position inside the clip
#     view : front | side | back
#
# Why a separate script: the unit FBX carries every 0 A.D. action (idle/walk/run/
# attack...). Looking at the rest pose tells you nothing about whether a prop is
# held correctly *while the clip plays* -- and that is exactly what the player
# sees in game.
import bpy, sys, os
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:]
fbx, out_png, clip, frac = argv[0], argv[1], argv[2], float(argv[3])
view = argv[4] if len(argv) > 4 else "front"
samples = int(argv[5]) if len(argv) > 5 else 24

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
bpy.ops.import_scene.fbx(filepath=fbx)

arm = next((o for o in bpy.data.objects if o.type == "ARMATURE"), None)
if arm is None:
    print("FAIL|no armature")
    sys.exit(1)

acts = sorted(a.name for a in bpy.data.actions)
print("ACTIONS|" + ",".join(acts))

if clip != "-":
    # FBX actions come back named "Biped|attack_ranged" (the FBX stack name is part
    # of the action name). Blender 4.4+ actions are *slotted*: assigning the action
    # without its slot leaves every bone unanimated (that is what produced the
    # "disassembled body" render on the first try), so assign the slot explicitly
    # and then prove that a bone actually moved.
    cand = [a for a in bpy.data.actions if a.name.endswith("|" + clip) or a.name == clip]
    if not cand:
        cand = [a for a in bpy.data.actions if clip.lower() in a.name.lower()]
    if not cand:
        print("FAIL|no action matching " + clip)
        sys.exit(1)
    act = max(cand, key=lambda a: len(a.fcurves))
    if arm.animation_data is None:
        arm.animation_data_create()
    ad = arm.animation_data
    for tr in ad.nla_tracks:
        tr.mute = True
    ad.action = act
    if getattr(act, "slots", None):
        ad.action_slot = act.slots[0]
    print("ACTION|%s|slot=%s" % (
        act.name, ad.action_slot.identifier if getattr(ad, "action_slot", None) else "None"))

    probe = arm.pose.bones.get("forearm_R") or arm.pose.bones.get("hand_R")
    seen = []
    f0, f1 = act.frame_range
    for f in (int(f0), int((f0 + f1) / 2), int(f1)):
        scene.frame_set(f)
        bpy.context.view_layer.update()
        seen.append(tuple(round(v, 4) for v in (arm.matrix_world @ probe.head)))
    print("MOTION|%s|%s" % (probe.name, seen))
    if len(set(seen)) == 1:
        print("FAIL|action assigned but bones do not move")
        sys.exit(1)
    frame = int(round(f0 + (f1 - f0) * frac))
    scene.frame_set(frame)
    print("POSE|%s|frame=%d|range=%.0f-%.0f" % (act.name, frame, f0, f1))
else:
    print("POSE|rest")

bpy.context.view_layer.update()

# posed bounds (evaluated)
dg = bpy.context.evaluated_depsgraph_get()
lo = Vector((1e9, 1e9, 1e9))
hi = Vector((-1e9, -1e9, -1e9))
for o in bpy.data.objects:
    if o.type != "MESH":
        continue
    ev = o.evaluated_get(dg)
    me = ev.to_mesh()
    for v in me.vertices:
        w = ev.matrix_world @ v.co
        lo = Vector((min(lo[i], w[i]) for i in range(3)))
        hi = Vector((max(hi[i], w[i]) for i in range(3)))
    ev.to_mesh_clear()
tall = max(hi.z - lo.z, 0.3)
mid = (hi.z + lo.z) * 0.5
print("BOUNDS|%.3f x %.3f x %.3f|minz=%.3f" % (hi.x - lo.x, hi.y - lo.y, hi.z - lo.z, lo.z))

bpy.ops.mesh.primitive_plane_add(size=8, location=((lo.x + hi.x) * 0.5, (lo.y + hi.y) * 0.5, lo.z))
gm = bpy.data.materials.new("ground")
gm.use_nodes = True
gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.19, 0.21, 0.18, 1)
bpy.context.object.data.materials.append(gm)

sun = bpy.data.lights.new("sun", "SUN")
sun.energy = 3.4
so = bpy.data.objects.new("sun", sun)
so.rotation_euler = (0.95, 0.05, 0.55)
scene.collection.objects.link(so)

world = bpy.data.worlds.new("w")
world.use_nodes = True
world.node_tree.nodes["Background"].inputs[0].default_value = (0.42, 0.50, 0.58, 1)
world.node_tree.nodes["Background"].inputs[1].default_value = 0.75
scene.world = world

cam_data = bpy.data.cameras.new("cam")
cam_data.type = "ORTHO"
cam_data.ortho_scale = tall * 1.30
cam = bpy.data.objects.new("cam", cam_data)
scene.collection.objects.link(cam)
scene.camera = cam
cx = (lo.x + hi.x) * 0.5
cy = (lo.y + hi.y) * 0.5
d = tall * 3.0
if view == "side":
    cam.location = Vector((cx + d, cy, mid))
elif view == "back":
    cam.location = Vector((cx, cy + d, mid))
else:
    cam.location = Vector((cx, cy - d, mid))
cam.rotation_euler = ((Vector((cx, cy, mid)) - cam.location).to_track_quat("-Z", "Y").to_euler())

scene.render.engine = "CYCLES"
scene.cycles.device = "CPU"
scene.cycles.samples = samples
scene.cycles.use_denoising = True
scene.render.resolution_x = 520
scene.render.resolution_y = 780
scene.render.filepath = out_png
scene.view_settings.view_transform = "Standard"
bpy.ops.render.render(write_still=True)
print("RENDERED|" + out_png)
