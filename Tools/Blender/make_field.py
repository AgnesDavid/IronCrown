# IronCrown / 农田（1×1 m 地块）生成器（headless）
#
#   blender -b --factory-startup --python make_field.py -- <crop.jpg> <soil.jpg> <out_dir>
#
# 为什么自己生成：FingerEmpire 那套建筑里没有农田，`Farm` 一直借用 `风车磨坊`（一个磨坊房子），
# 玩家 2026-12-14 说"农场改成农田好了，不喜欢现在的农场"。0 A.D. 的农田是"地块 + 麦垄"，
# 这里就按那个思路做：土床 + 若干条麦垄，Lv1~3 只改垄数和高度（升级看得出来）。
#
# 贴图用仓库里已有的 `crop.jpg` / `soil.jpg`（FingerEmpire 包自带，风格和建筑一致）。
import bpy, sys, os
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:]
crop_tex, soil_tex, out_dir = argv[0], argv[1], argv[2]
os.makedirs(out_dir, exist_ok=True)

# 等级 → (垄数, 垄高, 垄宽占位比例)
LEVELS = {
    1: (6, 0.16, 0.085),
    2: (7, 0.24, 0.085),
    3: (8, 0.32, 0.090),
}


def mat_with_texture(name, path, tint):
    img = bpy.data.images.load(path, check_existing=True)
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    bsdf = nt.nodes["Principled BSDF"]
    node = nt.nodes.new("ShaderNodeTexImage")
    node.image = img
    nt.links.new(node.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.9
    bsdf.inputs["Base Color"].default_value = tint
    return m


def box(name, sx, sy, sz, loc):
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=loc)
    ob = bpy.context.object
    ob.name = name
    ob.scale = (sx, sy, sz)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    return ob


for lv, (rows, h, w) in LEVELS.items():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    parts = []

    # 土床：1×1，高 0.06，顶面在 z=0.06
    soil = box("soil", 1.0, 1.0, 0.06, (0, 0, 0.03))
    soil.data.materials.append(mat_with_texture("field_soil", soil_tex, (0.30, 0.22, 0.15, 1)))
    parts.append(soil)

    # 田埂：四周一圈略高的边
    edge_h = 0.10
    for name, sx, sy, loc in (
            ("edge_n", 1.00, 0.06, (0, 0.47, edge_h * 0.5)),
            ("edge_s", 1.00, 0.06, (0, -0.47, edge_h * 0.5)),
            ("edge_w", 0.06, 0.88, (-0.47, 0, edge_h * 0.5)),
            ("edge_e", 0.06, 0.88, (0.47, 0, edge_h * 0.5))):
        e = box(name, sx, sy, edge_h, loc)
        e.data.materials.append(mat_with_texture("field_soil2", soil_tex, (0.26, 0.19, 0.13, 1)))
        parts.append(e)

    # 麦垄：沿 X 方向的长条，按等级加高加密。颜色走**麦秸黄**：
    # 第一次用 crop.jpg 渲染出来是一块绿地毯（那是叶菜贴图），改成草秆色 + 金色调才像麦田。
    crop_mat = mat_with_texture("field_crop", crop_tex, (0.86, 0.72, 0.34, 1))
    span = 0.86
    for r in range(rows):
        y = -span * 0.5 + span * (r + 0.5) / rows
        tuft = box("row%d" % r, 0.84, w, h, (0, y, 0.06 + h * 0.5))
        tuft.data.materials.append(crop_mat)
        parts.append(tuft)

    # 合并成一个网格再导出（运行时一个建筑一个 draw 更好管）
    bpy.ops.object.select_all(action="DESELECT")
    for p in parts:
        p.select_set(True)
    bpy.context.view_layer.objects.active = soil
    bpy.ops.object.join()
    field = bpy.context.object
    field.name = "field_Lv%d" % lv

    out = os.path.join(out_dir, "field_Lv%d.fbx" % lv)
    bpy.ops.object.select_all(action="DESELECT")
    field.select_set(True)
    bpy.context.view_layer.objects.active = field
    bpy.ops.export_scene.fbx(filepath=out, use_selection=True, path_mode="COPY", embed_textures=True,
                             bake_space_transform=True, add_leaf_bones=False, bake_anim=False)
    d = field.dimensions
    print("FIELD|Lv%d|rows=%d|h=%.2f|size=%.2f x %.2f x %.2f|%s" % (
        lv, rows, h, d.x, d.y, d.z, out))
