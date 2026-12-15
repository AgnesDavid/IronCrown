# IronCrown / 0 A.D. 长枪兵：组装 + 贴图 + 动画 → 一个 FBX（headless）
#
#   blender -b --factory-startup --python make_0ad_unit.py -- <单位目录> <out.fbx> [out.png]
#
# 0 A.D. 的单位不是一个整模型：
#   body.dae（102 骨骼）+ 头/盔/矛 三个独立 prop dae + 4 个动画 dae（同一套骨骼）。
#
# 做法（比"挂骨骼"更稳）：
#   1. 摆好 prop 的世界位置/缩放；
#   2. 给 prop 的每个顶点打上**对应骨骼的顶点组、权重 1**，再 join 进身体网格 ——
#      身体本来就带 Armature 修改器，join 之后 prop 就跟着那根骨头动，刚体绑定；
#   3. 动画 dae 导进来只取 Action（骨骼同名，FCurve 按名字对得上），
#      挂回原骨架并压成 NLA，导出时 bake_anim_use_all_actions 一起带走。
#
# 已知：prop dae 的节点缩放只有 0.025（头只有几毫米），所以必须显式给缩放。
import bpy, sys, os, math
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index("--") + 1:]
unit_dir, out_fbx = argv[0], argv[1]
out_png = argv[2] if len(argv) > 2 and argv[2] != "-" else None
# spear = 长枪兵（头+盔+枪）；villager = 农民（只戴头，没有盔和枪）
MODE = argv[3] if len(argv) > 3 else "spear"

MESH_DIR = os.path.join(unit_dir, "Meshes")
TEX_DIR = os.path.join(unit_dir, "Textures")
ANIM_DIR = os.path.join(unit_dir, "Anims")

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene


def import_new(path):
    before = set(bpy.data.objects)
    if path.lower().endswith(".dae"):
        bpy.ops.wm.collada_import(filepath=path)
    else:
        bpy.ops.import_scene.fbx(filepath=path)
    return [o for o in bpy.data.objects if o not in before]


def meshes_of(objs):
    return [o for o in objs if o.type == "MESH" and o.data.vertices]


def bbox(objs):
    lo = Vector((1e9, 1e9, 1e9))
    hi = Vector((-1e9, -1e9, -1e9))
    for o in objs:
        for c in o.bound_box:
            w = o.matrix_world @ Vector(c)
            lo = Vector((min(lo[i], w[i]) for i in range(3)))
            hi = Vector((max(hi[i], w[i]) for i in range(3)))
    return lo, hi


def apply_texture(obj, tex_path):
    if not os.path.exists(tex_path):
        return False
    img = bpy.data.images.load(tex_path, check_existing=True)
    mat = bpy.data.materials.new(os.path.basename(tex_path) + "@" + obj.name)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = nt.nodes["Principled BSDF"]
    node = nt.nodes.new("ShaderNodeTexImage")
    node.image = img
    nt.links.new(node.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.8
    obj.data.materials.clear()
    obj.data.materials.append(mat)
    return True


# ---------------- 1. 身体 ----------------
def _manifest_body():
    p = os.path.join(unit_dir, "unit.json")
    if not os.path.exists(p):
        return "body.dae"
    import json
    with open(p, encoding="utf-8") as f:
        return json.load(f).get("body") or "body.dae"


body_new = import_new(os.path.join(MESH_DIR, _manifest_body()))
arm = next(o for o in body_new if o.type == "ARMATURE")
# 0 A.D. 的 body 有时不是**一个**网格：`m_tunic_short.dae` 里除了身体还带别的部件（裙摆等）。
# 以前只取 `meshes_of(...)[0]`，等于把其余部件整块丢掉 —— 兵就成"光膀子 + 一截皮裙"，
# 玩家看到的就是"颜色一点也不精细"（2026-12-14 骑兵反馈）。这里全部保留，后面统一 join。
_body_meshes = meshes_of(body_new)
print("BODY-MESHES|" + ",".join("%s:%d" % (o.name, len(o.data.vertices)) for o in _body_meshes))
body = _body_meshes[0]

def apply_color(obj, rgba):
    mat = bpy.data.materials.new("flat_" + obj.name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = rgba
    bsdf.inputs["Roughness"].default_value = 0.7
    obj.data.materials.clear()
    obj.data.materials.append(mat)
    return True


def _manifest_tex():
    p = os.path.join(unit_dir, "unit.json")
    if not os.path.exists(p):
        return None
    import json
    with open(p, encoding="utf-8") as f:
        t = json.load(f).get("bodyTex")
    if t and os.path.exists(os.path.join(TEX_DIR, t)):
        return t
    return None


lo, hi = bbox([body])
body_h = hi.z - lo.z
print("BODY|h=%.3f|feet=%.3f|verts=%d|groups=%d" % (body_h, lo.z, len(body.data.vertices), len(body.vertex_groups)))
tex_body = os.path.join(TEX_DIR, _manifest_tex() or "body.png")
for _bm in _body_meshes:
    if os.path.exists(tex_body):
        apply_texture(_bm, tex_body)
    else:
        apply_color(_bm, (0.42, 0.38, 0.30, 1.0))   # 贴图没下到时用布色，别给白模
if len(_body_meshes) > 1:
    # 其余部件（裙摆等）合进身体，一起受同一套骨骼蒙皮影响
    bpy.ops.object.select_all(action="DESELECT")
    for _bm in _body_meshes:
        _bm.select_set(True)
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.join()
    print("BODY-JOINED|verts=%d|mats=%d" % (len(body.data.vertices), len(body.data.materials)))

# ---------------- 2. 道具 ----------------


# 目标尺寸按身体高度折算；texture 按文件名就近匹配（0 A.D. 的 dae 里材质是空的）
# 0 A.D. 的 prop 贴图是它自己的图集，UV 对不上就退成纯色，别硬贴（会花）
BODY_FILE = "body.dae"
PROPS = [
    ("prop1_head_dude_head.dae",       "head",     0.155, "body.png", None, 0.00),
    ("prop4_helmet_hele_pilos_a1.dae", "helmet",   0.165, None, (0.62, 0.50, 0.24, 1.0), 0.05),
    ("prop3_weaponR_spear_hoplite.dae","weapon_R", 0.680, None, (0.38, 0.30, 0.22, 1.0), 0.00),
]
if MODE == "villager":
    # 农民：只留头。0 A.D. 的农民本来也没盔没枪
    PROPS = PROPS[:1]

# 有 unit.json（Tools/0AD/fetch_unit.ps1 按 0 A.D. 的 actor XML 生成）就以它为准：
# 身体用哪个 dae、每个 prop 挂在哪根骨头，全部来自仓库，不靠猜。
_manifest = os.path.join(unit_dir, "unit.json")
if os.path.exists(_manifest):
    import json
    with open(_manifest, encoding="utf-8") as f:
        man = json.load(f)
    BODY_FILE = man.get("body") or BODY_FILE
    RATIO = {"head": 0.155, "helmet": 0.10, "weapon_bow": 0.72, "weapon_R": 0.42,
             "weapon_L": 0.42, "back": 0.34}
    COLOR = {"helmet": (0.62, 0.50, 0.24, 1.0), "weapon_bow": (0.45, 0.30, 0.16, 1.0),
             "weapon_R": (0.45, 0.30, 0.16, 1.0), "weapon_L": (0.45, 0.30, 0.16, 1.0),
             "back": (0.40, 0.30, 0.20, 1.0)}
    PROPS = []
    for p in man.get("props", []):
        a = p.get("attach")
        tex = p.get("tex") or ("body.png" if a == "head" else None)
        PROPS.append((p["mesh"], a, RATIO.get(a, 0.30), tex, COLOR.get(a), 0.0))
    print("MANIFEST|" + _manifest + "|props=" + str(len(PROPS)))
print("MODE|" + MODE + "|body=" + BODY_FILE + "|props=" + str(len(PROPS)))

joined = [body]


def _bone_for(attach):
    """用**挂点骨**做摆放（`prop-<挂点>`），权重再交给它的**父骨**。

    0 A.D. 每只手/头都有两根骨：`hand_R`（真骨头，跟着动画走）和 `prop-weapon_R`（挂点辅助骨，
    道具模型就是照着它的局部空间做的）。上一版试过直接绑"真骨头"，结果位置全错
    （武器任何情况下都不在手里，玩家 2026-12-14 第二次反馈）；绑挂点骨又会在待机时被摆走。

    正确的组合是：**位置用挂点骨的矩阵**（0 A.D. 设计意图），**权重给挂点骨的父骨**（真正被动画驱动、
    而且就在手/头上）。这样摆在哪就一直在哪，还跟着手走。
    """
    for cand in ("prop-" + attach, attach, "prop_" + attach):
        b = arm.data.bones.get(cand)
        if b is not None:
            return cand, b
    return None, None


for file, bone_name, h_ratio, tex, flat, lift in PROPS:
    path = os.path.join(MESH_DIR, file)
    if not os.path.exists(path):
        print("SKIP|missing|" + file)
        continue
    ms = meshes_of(import_new(path))
    if not ms:
        print("SKIP|no-mesh|" + file)
        continue
    print("PROP-IN|%s|objs=%d|verts=%d|hidden=%s" % (
        file, len(ms), sum(len(m.data.vertices) for m in ms),
        ",".join(str(m.hide_viewport) + "/" + str(m.hide_get()) for m in ms)))

    # 近战武器（矛/剑）用"手"当挂点；弓/头/盔/箭袋继续用 0 A.D. 的挂点骨（它们本来就对）。
    #
    # 2026-12-14 第二次反馈"武器在手里了，但是拿反了"：上一版为了修"剑飘在空中"，把近战武器
    # 改挂 `hand_R` 并强行"长轴朝上"（朝向是猜的）。0 A.D. 的真实规则只有一条：
    # **道具模型是照着挂点骨的局部空间做的**，引擎里就是把道具 parent 到那根骨、再加单位缩放。
    # 所以默认 `bone` 模式：位置/朝向 = 挂点骨自己的矩阵（恒等旋转），权重也给同一根骨。
    # 环境变量 IRONCROWN_ATTACH=up 可以退回上一版的"长轴朝上 + 挂 hand_R"，用于 A/B。
    ATTACH_MODE = os.environ.get("IRONCROWN_ATTACH", "bone")
    WEIGHT_MODE = os.environ.get("IRONCROWN_WEIGHT", "hand")
    FLIP_MODE = os.environ.get("IRONCROWN_FLIP", "auto")

    gname, bone = _bone_for(bone_name)
    if bone is None:
        print("SKIP|no-bone|" + bone_name)
        continue

    attach_is_hand = bone_name in ("weapon_R", "weapon_L")
    if ATTACH_MODE == "bone":
        # 位置/朝向用挂点骨（0 A.D. 的语义），但**权重给真手骨**：
        # 0 A.D. 的动画会摆 `prop-weapon_R`（换武器/收武器），刚性绑在挂点骨上时剑会被"甩"离手心，
        # 玩家看到的就是"剑悬浮着"（2026-12-14 第三次反馈）。绑手骨就一直在手里。
        weight_bone = gname
        if attach_is_hand and WEIGHT_MODE == "hand":
            hand_name = "hand_" + bone_name[-1]
            if arm.data.bones.get(hand_name) is not None:
                weight_bone = hand_name
                print("HAND-WEIGHT|%s|%s" % (file, hand_name))
        elif attach_is_hand:
            print("PROP-WEIGHT|%s|%s" % (file, gname))
        attach_is_hand = False
        print("BONE-SPACE|%s|attach=%s|parent=%s" % (
            file, gname, bone.parent.name if bone.parent else "-"))
    else:
        # 权重给挂点骨的**父骨**：上一版认为那才是真正跟着手/头走的骨头。
        weight_bone = bone.parent.name if bone.parent is not None else gname
        if attach_is_hand:
            hand_name = "hand_" + bone_name[-1]          # weapon_R -> hand_R
            hb = arm.data.bones.get(hand_name)
            if hb is not None:
                gname, bone = hand_name, hb
                weight_bone = hand_name
                print("HAND|%s|%s" % (file, hand_name))

    # prop 的 dae 节点上有个"导出缩放"（实测头 0.0254 / 剑 0.01 / 盔 1.0 / 鞘 0.6976），
    # 那是 0 A.D. 导出流程的产物，不是模型的真实比例。所以：
    #   1. 用 `matrix_world` 的缩放把包围盒换算回**本地几何**尺寸；
    #   2. 缩放系数按本地尺寸算，让每个 prop 的目标大小仍然由 h_ratio 决定。
    s_node = ms[0].matrix_world.to_scale().x
    # prop 的 dae 节点自带旋转（不同道具的导出朝向并不一致：头是竖的、头巾是横的）。
    # 以前把整个 matrix_world 覆盖掉，等于把这一层信息丢了；现在保留旋转、只替换缩放。
    Rn = ms[0].matrix_world.to_quaternion().to_matrix().to_4x4()
    rn_deg = ms[0].matrix_world.to_quaternion().angle * 57.2958
    print("NODE-ROT|%s|%.1fdeg|scale=%.4f" % (file, rn_deg, s_node))
    lo, hi = bbox(ms)
    local = (hi - lo) / max(s_node, 1e-6)
    if local.z < 1e-6:
        print("SKIP|flat|" + file)
        for m in ms:
            bpy.data.objects.remove(m, do_unlink=True)
        continue
    # 装道具的口径是"**长轴**等于 body_h * h_ratio"。绝大多数 prop 的长轴是 Z（剑、矛、盔、头），
    # 但箭/盾这类是横着的（箭：y 1.65 vs z 0.11）—— 直接按 z 算会得到 k=14，把箭放大成一根梁。
    axis_len = local.z
    if max(local.x, local.y) > local.z * 1.5:
        axis_len = max(local.x, local.y)
        print("AXIS|%s|long-axis=%s|%.3f" % (file, "XY", axis_len))
    k = (body_h * h_ratio) / axis_len
    if k > 400:
        print("SKIP|insane-scale|%s|%.0f" % (file, k))
        for m in ms:
            bpy.data.objects.remove(m, do_unlink=True)
        continue

    for m in ms:
        if tex:
            apply_texture(m, os.path.join(TEX_DIR, tex))
        elif flat:
            apply_color(m, flat)

    # **挂到骨骼的局部空间**，不再"平移缩放到骨头"。
    # 0 A.D. 的 prop 是照着挂点骨的局部空间做的：接缝/握把在本地原点，长度沿本地 +Z。
    # 以前按"把包围盒中心搬到骨头 head"来放，位置对、**朝向全丢了** —— 玩家看到的是
    # "剑没在手里，飘在空中"（2026-12-14）。
    M = arm.matrix_world @ bone.matrix_local
    # 弓是例外：弓身长轴必须**竖起来**（握在左手、弓面朝前），照挂点骨恒等放会变成端盘子。
    # 其余 prop（矛/剑/头/盔/箭袋/鞘）用挂点骨局部空间就是对的（实测剑、矛都落在手前、朝前）。
    target_up = ATTACH_MODE == "up" or bone_name == "weapon_bow"
    if not target_up:
        # 照 0 A.D. 的规则：道具直接落在挂点骨的局部空间里，不加任何"朝上/朝前"的补正。
        T = M
        print("ROT|%s|identity(bone space)|residual=0.0000" % file)
    else:
        # 上一版的规则：绑定姿势下让道具长轴竖直（世界 +Z）。旋转要绕**骨头位置**做。
        zb = (M.to_3x3() @ Vector((0.0, 0.0, 1.0))).normalized()
        up = Vector((0.0, 0.0, 1.0))
        Rw = zb.rotation_difference(up)
        res = (Rw @ zb - up).length
        if res > 1e-3:
            Rw = Rw.inverted()
            res = (Rw @ zb - up).length
        Rw4 = Rw.to_matrix().to_4x4()
        P = M.to_translation()
        T = Matrix.Translation(P) @ Rw4 @ Matrix.Translation(-P) @ M
        print("ROT|%s|%.1fdeg|residual=%.4f" % (file, (Rw.angle * 57.2958), res))

    # 额外的"翻面"补正（玩家 2026-12-14 第三次反馈"还是反的"）：
    #   · 剑等短兵：0 A.D. 这套 rig 里在挂点上**刀尖朝后**，绕手翻 180° 才是握的方向；
    #   · 矛是例外（2026-12-14 第五次反馈"长枪兵的长矛还是握反了，其它正确"）：矛的模型在
    #     挂点局部空间里本来就是**矛尖朝前/朝上**，再翻一次反而把矛尖转到身后；
    #   · 弓：竖起来之后弓面还朝着侧面，绕竖轴转 90° 才和拉弓的方向一致。
    # 旋转都绕**挂点位置**做，否则道具会被甩到一边。
    Pv = T.to_translation()
    _is_spear = "spear" in os.path.basename(file).lower()
    # 箭矢也是 0 A.D. 按挂点局部空间做好的，不能再套"短兵翻 180°"的补正 ——
    # 翻完箭头/尾羽就前后颠倒，玩家看到的正是"弓箭手手里的箭拿反了"。
    _is_arrow = "arrow" in os.path.basename(file).lower()
    _flip = FLIP_MODE == "all" or (FLIP_MODE == "auto" and not _is_spear and not _is_arrow)
    if bone_name in ("weapon_R", "weapon_L") and _flip:
        T = Matrix.Translation(Pv) @ Matrix.Rotation(math.pi, 4, 'X') @ Matrix.Translation(-Pv) @ T
        print("FLIP|%s|180deg-X" % file)
    elif bone_name in ("weapon_R", "weapon_L"):
        print("NOFLIP|%s|keeps bone-space direction" % file)
    elif bone_name == "weapon_bow":
        T = Matrix.Translation(Pv) @ Matrix.Rotation(math.pi * 0.5, 4, 'Z') @ Matrix.Translation(-Pv) @ T
        print("FLIP|%s|90deg-Z" % file)
    for m in ms:
        m.matrix_world = T @ Rn @ Matrix.Scale(k, 4)
    # 头巾（`han_bandana.dae`）的模型原点在额头上方，按挂点骨放会变成一圈悬在头顶的"光环"。
    # 只在它身上做一次沿骨轴下移（0.30 单位 ≈ 0.17 m），法线/贴图都不动。
    if "bandana" in file:
        for m in ms:
            m.matrix_world = m.matrix_world @ Matrix.Translation((0.0, 0.0, -0.30))
    bpy.context.view_layer.update()

    for m in ms:
        bpy.ops.object.select_all(action="DESELECT")
        m.select_set(True)
        bpy.context.view_layer.objects.active = m
        bpy.ops.object.parent_clear(type="CLEAR_KEEP_TRANSFORM")
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
        vg = m.vertex_groups.new(name=weight_bone)
        vg.add(list(range(len(m.data.vertices))), 1.0, "REPLACE")

    print("PROP|%s|k=%.4f|bone=%s|weight=%s" % (file, k, gname, weight_bone))
    plo, phi = bbox(ms)
    print("PROP-BOX|%s|min=(%.2f,%.2f,%.2f)|max=(%.2f,%.2f,%.2f)|bonehead=(%.2f,%.2f,%.2f)" % (
        file, plo.x, plo.y, plo.z, phi.x, phi.y, phi.z,
        (arm.matrix_world @ bone.head_local).x, (arm.matrix_world @ bone.head_local).y,
        (arm.matrix_world @ bone.head_local).z))

    bpy.ops.object.select_all(action="DESELECT")
    for m in ms:
        m.select_set(True)
    body.select_set(True)
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.join()
    joined.append(body)

print("JOINED|verts=%d|mats=%d|groups=%d" % (
    len(body.data.vertices), len(body.data.materials), len(body.vertex_groups)))

# ---------------- 2.5 弓兵的箭 ----------------
# 玩家 2026-12-14："弓箭手没有箭吗？" —— 0 A.D. 的弓兵**手上本来就没有箭**（引擎在放箭瞬间
# 生成 projectile），所以再怎么拉弓都是空手。这里给右手塞一支常驻的箭：箭尾在右手掌心、
# 箭头朝前，权重给 `prop-projectile` —— 拉弓时它跟着右手往后走，看起来就是"搭箭待发"。
if (os.environ.get("IRONCROWN_ARROW", "1") == "1"
        and any(p[1] == "weapon_bow" for p in PROPS)
        and not any(p[1] in ("weapon_R", "weapon_L") for p in PROPS)):
    # 只有 actor 自己没给"手里的箭"时才自己造一支（新抓的 archer manifest 已经带
    # `arrow_back -> weapon_R`，再造一支就是两支箭插在同一只手上）。
    ab = arm.data.bones.get("prop-projectile") or arm.data.bones.get("hand_R")
    P = arm.matrix_world @ ab.head_local
    L = 0.72
    parts = []
    bpy.ops.mesh.primitive_cylinder_add(radius=0.008, depth=L, vertices=8,
                                        location=(P.x, P.y - L * 0.5, P.z),
                                        rotation=(math.radians(90), 0, 0))
    shaft = bpy.context.object
    parts.append(shaft)
    bpy.ops.mesh.primitive_cone_add(radius1=0.016, radius2=0.0, depth=0.07, vertices=8,
                                    location=(P.x, P.y - L - 0.03, P.z),
                                    rotation=(math.radians(90), 0, 0))
    tip = bpy.context.object
    parts.append(tip)
    for k2 in (0.0, 1.0):
        bpy.ops.mesh.primitive_cube_add(size=1.0,
                                        location=(P.x, P.y - 0.05, P.z + (0.012 if k2 else -0.012)))
        f = bpy.context.object
        f.scale = (0.004, 0.055, 0.012)
        parts.append(f)

    m_wood = bpy.data.materials.new("arrow_shaft")
    m_wood.use_nodes = True
    m_wood.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.42, 0.29, 0.15, 1)
    m_iron = bpy.data.materials.new("arrow_tip")
    m_iron.use_nodes = True
    m_iron.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.52, 0.54, 0.57, 1)
    m_iron.node_tree.nodes["Principled BSDF"].inputs["Metallic"].default_value = 0.8
    for i, o in enumerate(parts):
        o.data.materials.clear()
        o.data.materials.append(m_iron if i == 1 else m_wood)

    bpy.ops.object.select_all(action="DESELECT")
    for o in parts:
        o.select_set(True)
    bpy.context.view_layer.objects.active = shaft
    bpy.ops.object.join()
    arrow = bpy.context.object
    arrow.name = "arrow"
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    # 箭的**权重也交给真手**（理由同近战武器：`prop-projectile` 会被 0 A.D. 的动画摆走）
    weight_hand = "hand_R" if arm.data.bones.get("hand_R") is not None else ab.name
    vg = arrow.vertex_groups.new(name=weight_hand)
    vg.add(list(range(len(arrow.data.vertices))), 1.0, "REPLACE")
    alo, ahi = bbox([arrow])
    print("ARROW|at=%s|weight=%s|verts=%d|y=%.2f..%.2f|z=%.2f..%.2f" % (
        ab.name, weight_hand, len(arrow.data.vertices), alo.y, ahi.y, alo.z, ahi.z))
    bpy.ops.object.select_all(action="DESELECT")
    arrow.select_set(True)
    body.select_set(True)
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.join()

# ---------------- 3. 动画 ----------------
# 一个动画 dae 里可能有两套骨架/两个 Action：实测 `run_relax.dae` 是
#   BipedAction（10 条 fcurve，只有 3 条路径）+ Biped.001Action（1020 条，真正的那段）。
# 以前按"文件名的顺序"命名，于是**空壳抢到了 run_relax 这个名字**，Unity 拿到它 →
# 兵移动时腿一动不动（玩家 2026-12-14："移动状态下没有迈步动作"）。
# 现在：同一个文件里只留 fcurve 最多的那个 Action，并强制用文件名的名字。
if os.path.isdir(ANIM_DIR):
    for f in sorted(os.listdir(ANIM_DIR)):
        if not f.lower().endswith(".dae"):
            continue
        stem = os.path.splitext(f)[0]
        new = import_new(os.path.join(ANIM_DIR, f))
        cands = []
        for o in new:
            if o.type != "ARMATURE":
                continue
            if o.animation_data and o.animation_data.action:
                cands.append(o.animation_data.action)
        if cands:
            best = max(cands, key=lambda a: len(a.fcurves))
            for a in cands:
                if a is not best:
                    print("DROP|%s|stub fcurves=%d" % (a.name, len(a.fcurves)))
                    a.name = stem + "_stub"
                    a.use_fake_user = False
                    bpy.data.actions.remove(a)
                    continue
            best.name = stem
            best.use_fake_user = True
            print("ANIM|%s|frames=%.0f-%.0f|fcurves=%d" % (
                best.name, best.frame_range[0], best.frame_range[1], len(best.fcurves)))
        # 先记名字再删：删掉的对象不能再读 .name（ReferenceError）
        names = [o.name for o in new]
        for n in names:
            ob = bpy.data.objects.get(n)
            if ob is not None:
                bpy.data.objects.remove(ob, do_unlink=True)

# 把 Action 挂到原骨架上（NLA），导出器 bake_anim_use_all_actions 才能一起带走
if arm.animation_data is None:
    arm.animation_data_create()
for a in bpy.data.actions:
    if a.name in ("Idle", "Walk", "Run", "Attack"):
        continue
    track = arm.animation_data.nla_tracks.new()
    track.name = a.name
    track.strips.new(a.name, int(a.frame_range[0]), a)

# ---------------- 3.5 清掉 prop 带进来的"外来对象" ----------------
# 0 A.D. 的 prop dae 里除了网格，还带**它自己的骨架/相机/灯光**：
#   弓兵的 bow_greek.dae  → Bow_Armature(4 骨) + Camera + Light
#   剑兵的盔 dae          → 5 个空 prop-crest 之类的空物体
# 以前 `select_all` 一起导出，Unity 导入时 **importCameras 默认是开的**，于是兵种 Prefab 里
# 藏着一台 Camera：那个兵一生成，场景里就多了一台 depth 更大的摄像机，用天空盒清屏 ——
# 玩家看到的是"整个战场一片白/天空色，地图和建筑都没了，UI 和血条还在"（2026-12-14 实测）。
# 导出只保留"身体网格 + 它的骨架"。
for _o in [o for o in bpy.data.objects if o is not body and o is not arm]:
    print("PURGE|%s|%s" % (_o.type, _o.name))
    bpy.data.objects.remove(_o, do_unlink=True)

# ---------------- 4. 导出 ----------------
bpy.ops.object.select_all(action="DESELECT")
body.select_set(True)
arm.select_set(True)
bpy.context.view_layer.objects.active = body
bpy.ops.export_scene.fbx(filepath=out_fbx, use_selection=True, path_mode="COPY", embed_textures=True,
                         bake_space_transform=True, add_leaf_bones=False,
                         bake_anim=True, bake_anim_use_all_actions=True)
print("EXPORTED|" + out_fbx)

# ---------------- 5. 出图 ----------------
if out_png:
    bpy.ops.mesh.primitive_plane_add(size=40, location=(0, 0, 0))
    gm = bpy.data.materials.new("ground")
    gm.use_nodes = True
    gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.17, 0.16, 0.15, 1)
    bpy.context.object.data.materials.append(gm)

    sun = bpy.data.lights.new("sun", "SUN")
    sun.energy = 3.2
    so = bpy.data.objects.new("sun", sun)
    so.rotation_euler = (0.9, 0, 0.6)
    scene.collection.objects.link(so)

    world = bpy.data.worlds.new("w")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.32, 0.38, 0.47, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = 0.6
    scene.world = world

    cam_data = bpy.data.cameras.new("cam")
    cam_data.angle = 0.55
    cam = bpy.data.objects.new("cam", cam_data)
    scene.collection.objects.link(cam)
    scene.camera = cam

    # 按成品包围盒取景（道具挂上去之后高度可能比 body 高）
    blo, bhi = bbox([body])
    tall = bhi.z - blo.z
    mid = (bhi.z + blo.z) * 0.5
    dist = tall * 2.2
    cam.location = Vector((dist * 0.35, -dist * 0.95, mid + tall * 0.12))
    cam.rotation_euler = ((Vector((0, 0, mid)) - cam.location).to_track_quat("-Z", "Y").to_euler())
    print("FRAME|h=%.2f|mid=%.2f|dist=%.2f" % (tall, mid, dist))

    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 32
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 560
    scene.render.resolution_y = 820
    scene.render.filepath = out_png
    scene.view_settings.view_transform = "AgX"
    bpy.ops.render.render(write_still=True)
    print("RENDERED|" + out_png)
