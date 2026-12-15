# IronCrown / Blender 生成标准城墙节（headless）
#
#   blender -b --factory-startup --python make_wall.py -- <out.fbx> <stone_texture>
#
# 为什么不用包里的「城墙直段」：它是 3.69 × 4.86 m 的塔状块，归一化后高 1.24，
# 游戏每格 1 m 铺开就会互相压 1 m，而且没有垛口。这里按**真实比例**做一节：
#   1.0 m × 1.0 m 底面，2.0 m 高，四周垛口 —— 与格子 1:1，不需要拉伸，也不用判断朝向
#   （四面都有垛口，横竖都好看，转角也不会破面）。
#
# 输出 FBX（内嵌贴图），团结直接导入；坐标 Y-up 由 FBX 导出器转换。
import bpy, sys, os

argv = sys.argv[sys.argv.index("--") + 1:]
out_fbx, stone_tex = argv[0], argv[1]

H = 2.0            # 总高
PLINTH = 0.18      # 基座
BODY_TOP = 1.72    # 墙身顶
MERLON_H = H - BODY_TOP
BODY_W = 0.86
MERLON_W = 0.15
MERLON_T = 0.13

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

parts = []


def box(name, cx, cy, z0, sx, sy, sz):
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=(cx, cy, z0 + sz * 0.5))
    o = bpy.context.object
    o.name = name
    o.scale = (sx, sy, sz)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    parts.append(o)
    return o


# 基座 + 墙身
box("plinth", 0.0, 0.0, 0.0, 1.0, 1.0, PLINTH)
box("body", 0.0, 0.0, PLINTH, BODY_W, BODY_W, BODY_TOP - PLINTH)
# 压顶线脚
box("cornice", 0.0, 0.0, BODY_TOP - 0.06, BODY_W + 0.08, BODY_W + 0.08, 0.08)

# 四周垛口：每条边 3 个，四角各 1 个
half = BODY_W * 0.5
step = (BODY_W - MERLON_W) / 2.0
for i in (-1, 0, 1):
    x = i * step
    box("mN%d" % i, x, half - MERLON_T * 0.5, BODY_TOP - 0.02, MERLON_W, MERLON_T, MERLON_H)
    box("mS%d" % i, x, -half + MERLON_T * 0.5, BODY_TOP - 0.02, MERLON_W, MERLON_T, MERLON_H)
    box("mE%d" % i, half - MERLON_T * 0.5, x, BODY_TOP - 0.02, MERLON_T, MERLON_W, MERLON_H)
    box("mW%d" % i, -half + MERLON_T * 0.5, x, BODY_TOP - 0.02, MERLON_T, MERLON_W, MERLON_H)
# 四角立柱
for sx in (-1, 1):
    for sy in (-1, 1):
        box("corner%d%d" % (sx, sy), sx * (half - MERLON_T * 0.5), sy * (half - MERLON_T * 0.5),
            BODY_TOP - 0.02, MERLON_T, MERLON_T, MERLON_H + 0.01)

# 合并成一个网格
bpy.ops.object.select_all(action="DESELECT")
for o in parts:
    o.select_set(True)
bpy.context.view_layer.objects.active = parts[0]
bpy.ops.object.join()
wall = bpy.context.object
wall.name = "WallTile"
# 合并后原点还停在基座中心，先把变换烘进网格，保证脚底 z=0、导出坐标即世界坐标
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

# 贴图：石头（和建筑包同一张，观感一致）。立方投影 UV，0.55 次/米，让石块看着是 20~30 cm。
mat = bpy.data.materials.new("WallStone")
mat.use_nodes = True
nt = mat.node_tree
bsdf = nt.nodes["Principled BSDF"]
tex = nt.nodes.new("ShaderNodeTexImage")
img = bpy.data.images.load(stone_tex)
tex.image = img
nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
bsdf.inputs["Roughness"].default_value = 0.85
wall.data.materials.append(mat)

bpy.ops.object.mode_set(mode="EDIT")
bpy.ops.mesh.select_all(action="SELECT")
bpy.ops.uv.cube_project(cube_size=0.55, correct_aspect=True, scale_to_bounds=False)
bpy.ops.object.mode_set(mode="OBJECT")

# 导出前检查：底面必须是 1×1、脚底 z=0、总高 2.0
me = wall.data
xs = [v.co.x for v in me.vertices]
ys = [v.co.y for v in me.vertices]
zs = [v.co.z for v in me.vertices]
print("WALL|verts=%d|tris=%d|x=%.3f..%.3f|y=%.3f..%.3f|z=%.3f..%.3f" % (
    len(me.vertices), sum(len(p.vertices) - 2 for p in me.polygons),
    min(xs), max(xs), min(ys), max(ys), min(zs), max(zs)))

bpy.ops.object.select_all(action="DESELECT")
wall.select_set(True)
bpy.context.view_layer.objects.active = wall
# bake_space_transform：把 Z-up→Y-up 烘进顶点，不靠根节点旋转。
# 不烘的话团结导入后会多转一次，墙会躺倒（实测：高 2 m 变成 0.5 的"躺平"比例）。
bpy.ops.export_scene.fbx(filepath=out_fbx, use_selection=True, object_types={"MESH"},
                         path_mode="COPY", embed_textures=True, apply_scale_options="FBX_SCALE_ALL",
                         bake_space_transform=True, add_leaf_bones=False)
print("EXPORTED|" + out_fbx)
