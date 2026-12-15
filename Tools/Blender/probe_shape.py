# Probe: cross-section profile along the long axis of a weapon prop.
#   blender -b --factory-startup --python probe_shape.py -- <unit dir> <mesh.dae> [slices]
# Prints, per slice: vertex count, bbox of the slice. The grip is the narrow round
# section, the blade is flat (one axis much larger than the other) and the tip is
# where the profile collapses to almost nothing at one extreme.
import bpy, sys, os

argv = sys.argv[sys.argv.index("--") + 1:]
unit_dir, mesh = argv[0], argv[1]
slices = int(argv[2]) if len(argv) > 2 else 16

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.wm.collada_import(filepath=os.path.join(unit_dir, "Meshes", mesh))
objs = [o for o in bpy.data.objects if o.type == "MESH" and o.data.vertices]
for o in objs:
    zs = [v.co.z for v in o.data.vertices]
    lo, hi = min(zs), max(zs)
    print("OBJ|%s|verts=%d|z=%.3f..%.3f" % (o.name, len(o.data.vertices), lo, hi))
    step = (hi - lo) / slices
    for i in range(slices):
        a = lo + step * i
        b = a + step
        sel = [v.co for v in o.data.vertices if a <= v.co.z < b or (i == slices - 1 and v.co.z == hi)]
        if not sel:
            print("SLICE|%2d|z=%+.3f|n=0" % (i, a))
            continue
        xs = [c.x for c in sel]
        ys = [c.y for c in sel]
        print("SLICE|%2d|z=%+.3f|n=%3d|x=%.3f..%.3f(w=%.3f)|y=%.3f..%.3f(w=%.3f)" % (
            i, a, len(sel), min(xs), max(xs), max(xs) - min(xs),
            min(ys), max(ys), max(ys) - min(ys)))
