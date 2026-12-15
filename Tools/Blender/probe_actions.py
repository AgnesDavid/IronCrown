# Probe: list armatures + actions inside a unit FBX (headless).
#   blender -b --factory-startup --python probe_actions.py -- <unit.fbx>
import bpy, sys

argv = sys.argv[sys.argv.index("--") + 1:]
fbx = argv[0]

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=fbx)

arms = [o for o in bpy.data.objects if o.type == "ARMATURE"]
print("ARMATURES|" + ",".join(o.name for o in arms))
for o in arms:
    print("ARM|%s|bones=%d" % (o.name, len(o.data.bones)))

for a in sorted(bpy.data.actions, key=lambda x: x.name):
    bones = sorted(set(fc.data_path.split('"')[1] for fc in a.fcurves if '"' in fc.data_path))
    print("ACT|%s|fc=%d|bones=%d|range=%.0f-%.0f|some=%s" % (
        a.name, len(a.fcurves), len(bones), a.frame_range[0], a.frame_range[1],
        ",".join(bones[:5])))
