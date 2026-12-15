# Probe: body armature bone frames + weapon prop local geometry.
#   blender -b --factory-startup --python probe_weapon.py -- <unit dir> <weapon mesh basename>
import bpy, sys, os, json
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:]
unit_dir = argv[0]
weapon = argv[1] if len(argv) > 1 else None

MESH = os.path.join(unit_dir, "Meshes")
man = json.load(open(os.path.join(unit_dir, "unit.json"), encoding="utf-8")) if os.path.exists(
    os.path.join(unit_dir, "unit.json")) else {}

bpy.ops.wm.read_factory_settings(use_empty=True)


def import_new(path):
    before = set(bpy.data.objects)
    bpy.ops.wm.collada_import(filepath=path)
    return [o for o in bpy.data.objects if o not in before]


body_file = man.get("body") or "body.dae"
new = import_new(os.path.join(MESH, body_file))
arm = next(o for o in new if o.type == "ARMATURE")

print("BONES|" + str(len(arm.data.bones)))
for name in sorted(b.name for b in arm.data.bones):
    if any(k in name.lower() for k in ("hand", "weapon", "prop", "wrist", "finger")):
        b = arm.data.bones[name]
        h = arm.matrix_world @ b.head_local
        t = arm.matrix_world @ b.tail_local
        m = b.matrix_local.to_3x3()
        # bone local axes expressed in world space
        x = (m @ Vector((1, 0, 0))).normalized()
        y = (m @ Vector((0, 1, 0))).normalized()
        z = (m @ Vector((0, 0, 1))).normalized()
        print("BONE|%s|head=(%.3f,%.3f,%.3f)|tail=(%.3f,%.3f,%.3f)|len=%.3f|"
              "X=(%.2f,%.2f,%.2f)|Y=(%.2f,%.2f,%.2f)|Z=(%.2f,%.2f,%.2f)" % (
                  name, h.x, h.y, h.z, t.x, t.y, t.z, (t - h).length,
                  x.x, x.y, x.z, y.x, y.y, y.z, z.x, z.y, z.z))

if weapon:
    ms = [o for o in import_new(os.path.join(MESH, weapon)) if o.type == "MESH" and o.data.vertices]
    for o in ms:
        # local geometry bbox (no world transform) -> where is the grip and which way does it point
        xs = [v.co.x for v in o.data.vertices]
        ys = [v.co.y for v in o.data.vertices]
        zs = [v.co.z for v in o.data.vertices]
        print("LOCAL|%s|verts=%d|x=%.3f..%.3f|y=%.3f..%.3f|z=%.3f..%.3f|nodematrix=%s" % (
            o.name, len(o.data.vertices), min(xs), max(xs), min(ys), max(ys), min(zs), max(zs),
            tuple(round(v, 3) for v in o.matrix_world.to_scale())))
        # cross-section width near both ends of the long axis (thin end = the point)
        for tag, sel in (("zmin", [v.co for v in o.data.vertices if v.co.z < min(zs) + (max(zs) - min(zs)) * 0.15]),
                         ("zmax", [v.co for v in o.data.vertices if v.co.z > max(zs) - (max(zs) - min(zs)) * 0.15])):
            if not sel:
                continue
            cx = sum(v.x for v in sel) / len(sel)
            cy = sum(v.y for v in sel) / len(sel)
            r = max(((v.x - cx) ** 2 + (v.y - cy) ** 2) ** 0.5 for v in sel)
            print("END|%s|%s|n=%d|radius=%.4f" % (o.name, tag, len(sel), r))
