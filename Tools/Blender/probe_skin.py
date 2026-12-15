# Probe: mesh/armature structure of a unit FBX (who is skinned, who has weights).
#   blender -b --factory-startup --python probe_skin.py -- <unit.fbx>
import bpy, sys

argv = sys.argv[sys.argv.index("--") + 1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=argv[0])

for o in bpy.data.objects:
    if o.type != "MESH":
        continue
    vg = [g.name for g in o.vertex_groups]
    mods = [(m.type, getattr(m, "object", None).name if getattr(m, "object", None) else "-")
            for m in o.modifiers]
    unweighted = 0
    for v in o.data.vertices:
        if sum(g.weight for g in v.groups) < 1e-4:
            unweighted += 1
    print("MESH|%s|verts=%d|groups=%d|unweighted=%d|parent=%s|mods=%s|mats=%d" % (
        o.name, len(o.data.vertices), len(vg), unweighted,
        o.parent.name if o.parent else "-", mods, len(o.data.materials)))
    print("  GROUPS|" + ",".join(sorted(vg)[:12]))
