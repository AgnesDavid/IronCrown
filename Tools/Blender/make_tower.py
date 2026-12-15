# IronCrown / crop FingerEmpire arrow-tower levels down to the tower itself.
#
#   blender -b --factory-startup --python make_tower.py -- <src.glb> <dst.glb> [keep_radius]
#
# Why: `箭塔_Lv2..5.glb` contain a tower PLUS a 10 m walled yard. FingerBuildingBuilder
# normalizes by the footprint, so those levels became 3 m wide / 1 m tall slabs while
# Lv1 (tower only) was 8.5 m tall. The player saw "Lv1 too big, after upgrade too small".
# This script keeps only the geometry around the tall tower core (radius ~2.2 m) and
# writes a clean tower-only GLB, so all three levels can be normalized consistently.
import bpy, sys, bmesh, math
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:]
src, dst = argv[0], argv[1]
keep = float(argv[2]) if len(argv) > 2 else 2.15

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=src)

meshes = [o for o in bpy.data.objects if o.type == "MESH"]
if not meshes:
    print("FAIL|no mesh")
    sys.exit(1)
bpy.ops.object.select_all(action="DESELECT")
for o in meshes:
    o.select_set(True)
bpy.context.view_layer.objects.active = meshes[0]
if len(meshes) > 1:
    bpy.ops.object.join()
obj = bpy.context.view_layer.objects.active
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

# Tower centre = centre of the top 25% of vertices (the roof, far from the yard).
zs = [v.co.z for v in obj.data.vertices]
zmax = max(zs)
top = [v.co for v in obj.data.vertices if v.co.z >= zmax * 0.78]
cx = sum(v.x for v in top) / len(top)
cy = sum(v.y for v in top) / len(top)
print("TOWER|zmax=%.3f|top=%d|centre=(%.3f,%.3f)|keep=%.2f" % (zmax, len(top), cx, cy, keep))

bm = bmesh.new()
bm.from_mesh(obj.data)
dead = []
for f in bm.faces:
    # Delete the face if ANY corner is outside the circle. Using the centre alone
    # leaves the 10 m yard ground (one big quad whose centroid is near the tower)
    # behind, which is exactly how the first crop kept a 10.7 m footprint.
    if any((v.co.x - cx) ** 2 + (v.co.y - cy) ** 2 > keep * keep for v in f.verts):
        dead.append(f)
bmesh.ops.delete(bm, geom=dead, context="FACES")
# drop loose vertices
loose = [v for v in bm.verts if not v.link_faces]
if loose:
    bmesh.ops.delete(bm, geom=loose, context="VERTS")
bm.to_mesh(obj.data)
bm.free()

# recentre the tower on the origin in XY, feet at z=0
xs = [v.co.x for v in obj.data.vertices]
ys = [v.co.y for v in obj.data.vertices]
zs = [v.co.z for v in obj.data.vertices]
if not xs:
    print("FAIL|empty after crop")
    sys.exit(1)
ox = (min(xs) + max(xs)) * 0.5
oy = (min(ys) + max(ys)) * 0.5
oz = min(zs)
for v in obj.data.vertices:
    v.co.x -= ox
    v.co.y -= oy
    v.co.z -= oz

print("CROPPED|verts=%d|faces=%d|bbox=(%.3f,%.3f,%.3f)" % (
    len(obj.data.vertices), len(obj.data.polygons),
    max(v.co.x for v in obj.data.vertices) - min(v.co.x for v in obj.data.vertices),
    max(v.co.y for v in obj.data.vertices) - min(v.co.y for v in obj.data.vertices),
    max(v.co.z for v in obj.data.vertices)))

bpy.ops.object.select_all(action="DESELECT")
obj.select_set(True)
bpy.context.view_layer.objects.active = obj
bpy.ops.export_scene.gltf(filepath=dst, export_format="GLB", use_selection=True)
print("EXPORTED|" + dst)
