# IronCrown / 0 A.D. 资源点（树 / 石头 / 金属矿）→ 单个网格 FBX（headless）
#
#   blender -b --factory-startup --python make_0ad_res.py -- <unit 目录> <out.fbx> [preview.png]
#
# 为什么单独一个脚本：游戏里的资源点走 `DrawMeshInstanced`，**一个批次 = 一个网格 + 一个材质**，
# 所以每棵树/每堆石头必须合成**一个**网格。0 A.D. 的树本身就是"树干+树叶一个 dae + 一张带 alpha
# 的贴图"，正好合适。
#
# 统一口径（渲染代码按这个写死）：
#   · XZ 以原点为中心，**底面贴 z=0**，总高归一到 **1.0**；
#   · 运行时按每种资源的目标高度（树 4.5 m / 石 2.0 m / 矿 1.5 m）缩放 Y。
import bpy, sys, os

argv = sys.argv[sys.argv.index("--") + 1:]
unit_dir, out_fbx = argv[0], argv[1]
out_png = argv[2] if len(argv) > 2 and argv[2] != "-" else None

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

import json
with open(os.path.join(unit_dir, "unit.json"), encoding="utf-8") as f:
    man = json.load(f)

mesh_rel = man.get("body")
if not mesh_rel:
    print("FAIL|no body mesh in manifest")
    sys.exit(1)

bpy.ops.wm.collada_import(filepath=os.path.join(unit_dir, "Meshes", mesh_rel))
meshes = [o for o in bpy.data.objects if o.type == "MESH" and o.data.vertices]
if not meshes:
    print("FAIL|no mesh imported")
    sys.exit(1)

# 合并成一个网格（0 A.D. 的树/矿石有时是几块拼的）
bpy.ops.object.select_all(action="DESELECT")
for m in meshes:
    m.select_set(True)
bpy.context.view_layer.objects.active = meshes[0]
if len(meshes) > 1:
    bpy.ops.object.join()
ob = bpy.context.object
ob.name = man.get("unit", "res")

# 清掉 DAE 里的空材质，换成 we 的贴图
tex = man.get("bodyTex")
if tex and os.path.exists(os.path.join(unit_dir, "Textures", tex)):
    img = bpy.data.images.load(os.path.join(unit_dir, "Textures", tex), check_existing=True)
    mat = bpy.data.materials.new("res_" + tex)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = nt.nodes["Principled BSDF"]
    node = nt.nodes.new("ShaderNodeTexImage")
    node.image = img
    nt.links.new(node.outputs["Color"], bsdf.inputs["Base Color"])
    # 树叶是**带 alpha 的贴图**：这里也接到 Alpha 上，导出后在 Unity 里再设成 Cutout
    nt.links.new(node.outputs["Alpha"], bsdf.inputs["Alpha"])
    mat.blend_method = "CLIP"
    mat.alpha_threshold = 0.4
    bsdf.inputs["Roughness"].default_value = 0.85
    ob.data.materials.clear()
    ob.data.materials.append(mat)
    print("TEX|%s" % tex)
else:
    print("TEX|missing|%s" % tex)
    m = bpy.data.materials.new("res_flat")
    m.use_nodes = True
    m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.35, 0.32, 0.26, 1)
    ob.data.materials.clear()
    ob.data.materials.append(m)

# 归一口径：XZ 居中、底面 z=0、高度 1.0
from mathutils import Vector
lo = Vector((1e9, 1e9, 1e9))
hi = Vector((-1e9, -1e9, -1e9))
for c in ob.bound_box:
    w = ob.matrix_world @ Vector(c)
    lo = Vector((min(lo[i], w[i]) for i in range(3)))
    hi = Vector((max(hi[i], w[i]) for i in range(3)))
size = hi - lo
h = max(size.z, 1e-6)
k = 1.0 / h
cx = (lo.x + hi.x) * 0.5
cy = (lo.y + hi.y) * 0.5
ob.matrix_world = (
    __import__("mathutils").Matrix.Scale(k, 4)
    @ __import__("mathutils").Matrix.Translation((-cx, -cy, -lo.z))
    @ ob.matrix_world)
bpy.context.view_layer.update()
print("NORM|raw=%.2f x %.2f x %.2f|k=%.4f" % (size.x, size.y, size.z, k))

bpy.ops.object.select_all(action="DESELECT")
ob.select_set(True)
bpy.context.view_layer.objects.active = ob
# **必须烘进网格**：只改 matrix_world 的话，FBX 里缩放留在节点上，Unity 的 mesh.bounds
# 还是原始尺寸（实测树 18.5 m、石 13.5 m），运行时按 1 m 归一化就会全错。
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
bpy.context.view_layer.update()
lo2 = Vector((1e9, 1e9, 1e9))
hi2 = Vector((-1e9, -1e9, -1e9))
for c in ob.bound_box:
    w = ob.matrix_world @ Vector(c)
    lo2 = Vector((min(lo2[i], w[i]) for i in range(3)))
    hi2 = Vector((max(hi2[i], w[i]) for i in range(3)))
print("BAKED|size=%.3f x %.3f x %.3f|minz=%.3f|scale=%s" % (
    hi2.x - lo2.x, hi2.y - lo2.y, hi2.z - lo2.z, lo2.z, tuple(round(v, 3) for v in ob.scale)))
bpy.ops.export_scene.fbx(filepath=out_fbx, use_selection=True, path_mode="COPY", embed_textures=True,
                         bake_space_transform=True, add_leaf_bones=False, bake_anim=False)
print("EXPORTED|" + out_fbx)

if out_png:
    bpy.ops.mesh.primitive_plane_add(size=6, location=(0, 0, 0))
    gm = bpy.data.materials.new("ground")
    gm.use_nodes = True
    gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.22, 0.24, 0.20, 1)
    bpy.context.object.data.materials.append(gm)
    sun = bpy.data.lights.new("sun", "SUN")
    sun.energy = 3.2
    so = bpy.data.objects.new("sun", sun)
    so.rotation_euler = (0.85, 0.1, 0.5)
    scene.collection.objects.link(so)
    world = bpy.data.worlds.new("w")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.35, 0.42, 0.50, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = 0.7
    scene.world = world
    cam_data = bpy.data.cameras.new("cam")
    cam_data.angle = 0.5
    cam = bpy.data.objects.new("cam", cam_data)
    scene.collection.objects.link(cam)
    scene.camera = cam
    cam.location = Vector((2.1, -2.6, 1.35))
    cam.rotation_euler = ((Vector((0, 0, 0.45)) - cam.location).to_track_quat("-Z", "Y").to_euler())
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 24
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 480
    scene.render.resolution_y = 480
    scene.render.filepath = out_png
    scene.view_settings.view_transform = "AgX"
    bpy.ops.render.render(write_still=True)
    print("RENDERED|" + out_png)
