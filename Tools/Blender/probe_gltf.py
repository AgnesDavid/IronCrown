# Probe: import a glTF/GLB and print mesh stats (headless).
#   blender -b --factory-startup --python probe_gltf.py -- <file.gltf>
import bpy, sys, os
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:]
path = argv[0]

bpy.ops.wm.read_factory_settings(use_empty=True)
if path.lower().endswith((".gltf", ".glb")):
    bpy.ops.import_scene.gltf(filepath=path)
else:
    bpy.ops.wm.collada_import(filepath=path)

meshes = [o for o in bpy.data.objects if o.type == "MESH"]
print("OBJECTS|%d" % len(meshes))
tot_v = tot_t = 0
lo = Vector((1e9, 1e9, 1e9))
hi = Vector((-1e9, -1e9, -1e9))
for o in meshes:
    me = o.data
    me.calc_loop_triangles()
    tot_v += len(me.vertices)
    tot_t += len(me.loop_triangles)
    for c in o.bound_box:
        w = o.matrix_world @ Vector(c)
        lo = Vector((min(lo[i], w[i]) for i in range(3)))
        hi = Vector((max(hi[i], w[i]) for i in range(3)))
    print("MESH|%s|v=%d|t=%d|uv=%d|mats=%s" % (
        o.name, len(me.vertices), len(me.loop_triangles), len(me.uv_layers),
        ",".join(m.name for m in me.materials)))
size = hi - lo
print("TOTAL|v=%d|t=%d|bbox=%.3f x %.3f x %.3f|min=(%.2f,%.2f,%.2f)" % (
    tot_v, tot_t, size.x, size.y, size.z, lo.x, lo.y, lo.z))
for img in bpy.data.images:
    print("IMAGE|%s|%dx%d|%s" % (img.name, img.size[0], img.size[1], img.filepath))
