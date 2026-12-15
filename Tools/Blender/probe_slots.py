# Probe: how to drive a FBX-imported armature with one of its baked actions
# (Blender 4.4+ slotted actions). Prints bone motion so we can tell whether the
# pose was really applied.
import bpy, sys

argv = sys.argv[sys.argv.index("--") + 1:]
fbx = argv[0]
want = argv[1] if len(argv) > 1 else "attack_ranged"

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=fbx)
arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")

print("BLENDER|%s" % bpy.app.version_string)
print("HAS_SLOT_API|%s" % hasattr(arm, "animation_data"))

act = next(a for a in bpy.data.actions if a.name.endswith("|" + want) or a.name == want)
print("ACT|%s|slots=%d" % (act.name, len(getattr(act, "slots", []))))
for s in getattr(act, "slots", []):
    print("SLOT|%s|type=%s|handle=%s" % (s.identifier, s.target_id_type, s.handle))

if arm.animation_data is None:
    arm.animation_data_create()
arm.animation_data.action = act
ad = arm.animation_data
print("ASSIGNED|action=%s|slot=%s" % (
    ad.action.name if ad.action else "None",
    ad.action_slot.identifier if getattr(ad, "action_slot", None) else "None"))

bone = arm.pose.bones.get("forearm_R") or arm.pose.bones.get("hand_R")
for f in (1, 15, 30):
    bpy.context.scene.frame_set(f)
    bpy.context.view_layer.update()
    print("FRAME|%d|%s|head=(%.3f,%.3f,%.3f)" % (
        f, bone.name, *(arm.matrix_world @ bone.head)))
