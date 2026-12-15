# IronCrown / 多视角体检出图（headless）
#
#   blender -b --factory-startup --python shots.py -- <in.fbx|in.dae> <out_prefix> [views] [width] [height]
#
# 为什么单独写一个：`preview.py` 只出"正面 3/4 俯视"一张，判断不了
# "剑到底在不在手里""马腿前后顺序"这种**朝向**问题 —— 单视角会把横着的剑看成竖的。
# 这里按名字出正面 / 右侧 / 背面 / 顶视四张，一眼能对照。
#
# views 用逗号分隔：front,side,back,top,iso（默认 front,side）。
# 输出：<out_prefix>_front.png 等。
import bpy, sys, os
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:]
src, prefix = argv[0], argv[1]
views = (argv[2] if len(argv) > 2 else "front,side").split(",")
w = int(argv[3]) if len(argv) > 3 else 480
h = int(argv[4]) if len(argv) > 4 else 640

bpy.ops.wm.read_factory_settings(use_empty=True)
if src.lower().endswith(".dae"):
    bpy.ops.wm.collada_import(filepath=src)
else:
    bpy.ops.import_scene.fbx(filepath=src)

meshes = [o for o in bpy.context.scene.objects if o.type == "MESH" and o.data.vertices]
if not meshes:
    print("SHOT|FAIL|no mesh")
    sys.exit(1)

lo = Vector((1e9, 1e9, 1e9))
hi = Vector((-1e9, -1e9, -1e9))
for o in meshes:
    for c in o.bound_box:
        p = o.matrix_world @ Vector(c)
        lo = Vector((min(lo[i], p[i]) for i in range(3)))
        hi = Vector((max(hi[i], p[i]) for i in range(3)))
mid = (lo + hi) * 0.5
size = max((hi - lo).x, (hi - lo).y, (hi - lo).z)
print("BOX|min=(%.2f,%.2f,%.2f)|max=(%.2f,%.2f,%.2f)|mid=(%.2f,%.2f,%.2f)|size=%.2f" % (
    lo.x, lo.y, lo.z, hi.x, hi.y, hi.z, mid.x, mid.y, mid.z, size))

scene = bpy.context.scene
# 地面，方便看"脚有没有踩在地上"
bpy.ops.mesh.primitive_plane_add(size=size * 6, location=(mid.x, mid.y, lo.z))
gm = bpy.data.materials.new("ground")
gm.use_nodes = True
gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.20, 0.20, 0.19, 1)
bpy.context.object.data.materials.append(gm)

sun = bpy.data.lights.new("sun", "SUN")
sun.energy = 3.0
so = bpy.data.objects.new("sun", sun)
so.rotation_euler = (0.85, 0.1, 0.5)
scene.collection.objects.link(so)

world = bpy.data.worlds.new("w")
world.use_nodes = True
world.node_tree.nodes["Background"].inputs[0].default_value = (0.34, 0.40, 0.48, 1)
world.node_tree.nodes["Background"].inputs[1].default_value = 0.7
scene.world = world

cam_data = bpy.data.cameras.new("cam")
cam_data.angle = 0.5
cam = bpy.data.objects.new("cam", cam_data)
scene.collection.objects.link(cam)
scene.camera = cam

scene.render.engine = "CYCLES"
scene.cycles.device = "CPU"
scene.cycles.samples = 24
scene.cycles.use_denoising = True
scene.render.resolution_x = w
scene.render.resolution_y = h
scene.view_settings.view_transform = "AgX"

D = size * 1.9 + 1.0
CAMS = {
    # 名字: (方向单位向量, 是否俯视)
    "front": (0.0, -1.0, 0.12),
    "side": (-1.0, 0.0, 0.12),
    "back": (0.0, 1.0, 0.12),
    "top": (0.0, -0.35, 1.0),
    "iso": (0.55, -0.75, 0.45),
}
for v in views:
    v = v.strip()
    d = CAMS.get(v)
    if d is None:
        print("SHOT|SKIP|unknown view " + v)
        continue
    dv = Vector(d).normalized()
    cam.location = mid + dv * D
    cam.rotation_euler = (mid - cam.location).to_track_quat("-Z", "Y").to_euler()
    out = "%s_%s.png" % (prefix, v)
    scene.render.filepath = out
    bpy.ops.render.render(write_still=True)
    print("SHOT|%s|%s" % (v, out))
