# IronCrown / 0 A.D. 骑兵：马（四足）+ 骑手（两足）→ 一个带骨骼的 FBX（headless）
#
#   blender -b --factory-startup --python make_0ad_cavalry.py -- <cavalry 目录> <out.fbx> [out.png]
#
# 为什么不能直接套 make_0ad_unit.py：骑兵是**两套骨架**
#   · 马：`horse_tessalian.dae`，四足骨架（86 骨），带 `prop_rider`（鞍）/`prop_hair`（鬃尾）挂点；
#   · 骑手：`m_tunic_short.dae`，和步兵同一套两足骨架（102 骨），但要用 **rider 骑乘动画**摆成坐姿。
#
# 做法（只导出一个骨架，Unity 侧最简单）：
#   1. 马：网格 + 贴图 + 四足动画（idle/gallop/attack）压成 Action 挂 NLA；
#   2. 骑手：导入两足骨架 + rider 的 idle 动画 → `frame_set(1)` 摆成坐姿 →
#      把 Armature 修改器**烘进网格**（modifier_apply）→ 整块平移让 hip 对准马的 `prop_rider`；
#   3. 骑手的所有顶点权重 1.0 绑到马的 `prop_rider` 骨上 → 刚性跟随鞍骨（骑手不做独立动画）；
#   4. 骑手的道具（头/盔/刀）用"姿态骨骼矩阵 + 长轴竖直"规则摆放，再一起刚性绑定；
#   5. 鬃毛/尾巴挂到 `prop_hair`；
#   6. 只导出"马网格 + 马骨架"，顺手清掉 prop 带进来的相机/灯/空物体。
import bpy, sys, os, json, math
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index("--") + 1:]
unit_dir, out_fbx = argv[0], argv[1]
out_png = argv[2] if len(argv) > 2 and argv[2] != "-" else None
# 可选第 4 个参数：换一匹马（只用来看外形，manifest 不动）。0 A.D. 有 9 种马，骨架同名，
# 所以换网格不影响骑手/动画 —— 这也是能"一次装几种、并排出图"的原因。
horse_override = argv[3] if len(argv) > 3 else None

MESH_DIR = os.path.join(unit_dir, "Meshes")
TEX_DIR = os.path.join(unit_dir, "Textures")
ANIM_DIR = os.path.join(unit_dir, "Anims")

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

with open(os.path.join(unit_dir, "unit.json"), encoding="utf-8") as f:
    man = json.load(f)


def import_new(path):
    before = set(bpy.data.objects)
    bpy.ops.wm.collada_import(filepath=path)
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


def apply_color(obj, rgba):
    mat = bpy.data.materials.new("flat_" + obj.name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = rgba
    bsdf.inputs["Roughness"].default_value = 0.7
    obj.data.materials.clear()
    obj.data.materials.append(mat)


def bone_for(arm, attach):
    for cand in ("prop-" + attach, attach, "prop_" + attach):
        b = arm.data.bones.get(cand)
        if b is not None:
            return cand, b
    return None, None


def place_on_bone(obj_list, arm, bone, target_h, r_axis_z=None):
    """把一个 prop 摆到骨骼的局部空间：长轴竖直（可选额外旋转），大小按 target_h 归一。"""
    s_node = obj_list[0].matrix_world.to_scale().x
    lo, hi = bbox(obj_list)
    local = (hi - lo) / max(s_node, 1e-6)
    k = target_h / max(local.z, 1e-6)
    M = arm.matrix_world @ bone.matrix_local
    if r_axis_z is not None:
        r_axis_z.append((M.to_3x3() @ Vector((0.0, 0.0, 1.0))).normalized())
    zb = (M.to_3x3() @ Vector((0.0, 0.0, 1.0))).normalized()
    R = zb.rotation_difference(Vector((0.0, 0.0, 1.0))).to_matrix().to_4x4()
    for m in obj_list:
        m.matrix_world = M @ R @ Matrix.Scale(k, 4)
    bpy.context.view_layer.update()
    return k


def bind_and_join(mesh_objs, body, bone_name):
    """把这些网格整体权重 1.0 绑到某个骨头上，然后 join 进 body。"""
    for m in mesh_objs:
        bpy.ops.object.select_all(action="DESELECT")
        m.select_set(True)
        bpy.context.view_layer.objects.active = m
        bpy.ops.object.parent_clear(type="CLEAR_KEEP_TRANSFORM")
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
        vg = m.vertex_groups.new(name=bone_name)
        vg.add(list(range(len(m.data.vertices))), 1.0, "REPLACE")
    bpy.ops.object.select_all(action="DESELECT")
    for m in mesh_objs:
        m.select_set(True)
    body.select_set(True)
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.join()


# ---------------- 1. 马 ----------------
horse_mesh = horse_override or man["horse"]["body"]
if horse_override:
    print("HORSE-OVERRIDE|" + horse_override)
horse_new = import_new(os.path.join(MESH_DIR, horse_mesh))
h_arm = next(o for o in horse_new if o.type == "ARMATURE")
horse = meshes_of(horse_new)[0]
lo, hi = bbox([horse])
horse_h = hi.z - lo.z
print("HORSE|h=%.3f|feet=%.3f|verts=%d|groups=%d" % (
    horse_h, lo.z, len(horse.data.vertices), len(horse.vertex_groups)))

if man["horse"].get("bodyTex"):
    p = os.path.join(TEX_DIR, man["horse"]["bodyTex"])
    if not apply_texture(horse, p):
        apply_color(horse, (0.40, 0.28, 0.18, 1.0))
else:
    apply_color(horse, (0.40, 0.28, 0.18, 1.0))

# ---------------- 2. 马的四足动画 ----------------
horse_frames = {}
if os.path.isdir(ANIM_DIR):
    for pair in man.get("horseAnims", []):
        fname, clip = pair.split("|")
        path = os.path.join(ANIM_DIR, fname)
        if not os.path.exists(path):
            print("SKIP|anim-missing|" + fname)
            continue
        new = import_new(path)
        for o in new:
            if o.type != "ARMATURE":
                continue
            if o.animation_data and o.animation_data.action:
                act = o.animation_data.action
                act.name = clip
                act.use_fake_user = True
                horse_frames[clip] = act
                print("ANIM|%s|frames=%.0f-%.0f|fcurves=%d" % (
                    clip, act.frame_range[0], act.frame_range[1], len(act.fcurves)))
        for o in [x.name for x in new]:
            ob = bpy.data.objects.get(o)
            if ob is not None:
                bpy.data.objects.remove(ob, do_unlink=True)

if h_arm.animation_data is None:
    h_arm.animation_data_create()
for clip, act in horse_frames.items():
    track = h_arm.animation_data.nla_tracks.new()
    track.name = clip
    track.strips.new(clip, int(act.frame_range[0]), act)

# ---------------- 3. 骑手：摆坐姿 + 烘网格 ----------------
rider_new = import_new(os.path.join(MESH_DIR, man["rider"]["body"]))
r_arm = next(o for o in rider_new if o.type == "ARMATURE")
rider = meshes_of(rider_new)[0]
rlo, rhi = bbox([rider])
rider_h = rhi.z - rlo.z
print("RIDER|h=%.3f|verts=%d|groups=%d" % (rider_h, len(rider.data.vertices), len(rider.vertex_groups)))

if man["rider"].get("bodyTex"):
    p = os.path.join(TEX_DIR, man["rider"]["bodyTex"])
    if not apply_texture(rider, p):
        apply_color(rider, (0.42, 0.38, 0.30, 1.0))

# 骑乘 idle：只有一帧用于"摆姿势"，不导出（骑手是刚性的）
seat_anim = next((pair.split("|")[0] for pair in man.get("riderAnims", []) if pair.endswith("|Idle")), None)
seat_action = None
seat_arm = None
seat_objs = []
if seat_anim:
    new = import_new(os.path.join(ANIM_DIR, seat_anim))
    seat_objs = new
    for o in new:
        if o.type == "ARMATURE" and o.animation_data and o.animation_data.action:
            seat_arm = o
            seat_action = o.animation_data.action
            print("SEAT|%s|frames=%.0f-%.0f" % (seat_anim, seat_action.frame_range[0], seat_action.frame_range[1]))

if seat_arm is not None:
    # Blender 4.4+ 的 action 是 slotted 的，从动画 dae 导进来的 action 直接挂到骑手骨架上骨骼不会动
    # （实测骑手就那样"站着"坐在马上）。这里改成**逐骨复制姿态通道**：导入的那套骨架自己的动画
    # 是能播的，把它的 pose 通道抄到我们的骨架上，就等于把这一帧坐姿搬过来，不依赖 action 的槽位。
    frame = int(seat_action.frame_range[0]) + 2
    # 源骨架自己的 action 也可能没接上槽位（4.4+），先给它绑槽位再取帧，否则抄到的是 rest pose。
    sad = seat_arm.animation_data
    if sad is not None and getattr(sad, "action_slot", None) is None and getattr(seat_action, "slots", None):
        sad.action_slot = seat_action.slots[0]
    scene.frame_set(frame)
    bpy.context.view_layer.update()
    copied = 0
    for pb in seat_arm.pose.bones:
        tb = r_arm.pose.bones.get(pb.name)
        if tb is None:
            continue
        tb.rotation_mode = pb.rotation_mode
        tb.location = pb.location
        tb.rotation_quaternion = pb.rotation_quaternion
        tb.rotation_euler = pb.rotation_euler
        tb.scale = pb.scale
        copied += 1
    bpy.context.view_layer.update()
    print("SEAT-APPLY|copied=%d|frame=%d" % (copied, frame))

    for o in [x.name for x in seat_objs]:
        ob = bpy.data.objects.get(o)
        if ob is not None:
            bpy.data.objects.remove(ob, do_unlink=True)

# hip（坐姿下的骨盆）与马的 prop_rider（鞍）对齐
hip = r_arm.pose.bones.get("hip")
saddle_bone = h_arm.data.bones.get("prop_rider")
if hip is None or saddle_bone is None:
    print("FAIL|no hip or prop_rider")
    sys.exit(1)
hip_w = (r_arm.matrix_world @ hip.matrix).to_translation()
saddle_w = h_arm.matrix_world @ saddle_bone.head_local
offset = saddle_w - hip_w
print("SEAT-OFFSET|dx=%.3f|dy=%.3f|dz=%.3f" % (offset.x, offset.y, offset.z))

# 把坐姿烘进网格：应用 Armature 修改器（此后网格就是"摆好姿势的静态模型"）
bpy.context.view_layer.objects.active = rider
for mod in list(rider.modifiers):
    if mod.type == "ARMATURE":
        bpy.ops.object.modifier_apply(modifier=mod.name)
bpy.ops.object.select_all(action="DESELECT")
rider.select_set(True)
bpy.context.view_layer.objects.active = rider
bpy.ops.object.parent_clear(type="CLEAR_KEEP_TRANSFORM")
rider.matrix_world = Matrix.Translation(offset) @ rider.matrix_world
bpy.context.view_layer.update()
rbox_lo, rbox_hi = bbox([rider])
print("RIDER-SEATED|min=(%.2f,%.2f,%.2f)|max=(%.2f,%.2f,%.2f)" % (
    rbox_lo.x, rbox_lo.y, rbox_lo.z, rbox_hi.x, rbox_hi.y, rbox_hi.z))

# 骑手道具：用**姿态**骨骼矩阵（不是 rest），再叠加同一个 offset
# 0 A.D. 里这些 prop 的 actor 没有 baseTex（贴图在材质 XML 里），所以这里按挂点给一个近似色，
# 别让它们进游戏是白模。
PROP_COLOR = {
    "head": (0.62, 0.47, 0.36, 1.0),
    "helmet": (0.74, 0.66, 0.42, 1.0),
    "weapon_R": (0.56, 0.57, 0.60, 1.0),
    "weapon_L": (0.56, 0.57, 0.60, 1.0),
    "weapon_bow": (0.45, 0.30, 0.16, 1.0),
    "back": (0.40, 0.30, 0.20, 1.0),
}
rider_props = []
for p in man["rider"].get("props", []):
    path = os.path.join(MESH_DIR, p["mesh"])
    if not os.path.exists(path):
        print("SKIP|missing|" + p["mesh"])
        continue
    objs = meshes_of(import_new(path))
    if not objs:
        print("SKIP|no-mesh|" + p["mesh"])
        continue
    gname, _b = bone_for(r_arm, p["attach"])
    pb = r_arm.pose.bones.get(gname) if gname else None
    if pb is None:
        print("SKIP|no-bone|" + p["attach"])
        continue
    fallback = PROP_COLOR.get(p["attach"], (0.45, 0.35, 0.22, 1.0))
    tp = os.path.join(TEX_DIR, p["tex"]) if p.get("tex") else None
    for m in objs:
        if tp is None or not apply_texture(m, tp):
            apply_color(m, fallback)
    # 姿态骨骼的世界矩阵（含 offset 前的世界坐标）
    s_node = objs[0].matrix_world.to_scale().x
    lo2, hi2 = bbox(objs)
    local = (hi2 - lo2) / max(s_node, 1e-6)
    # 头盔按 0.10 摆出来是骑手身高的 1/10（≈0.39 m），实测把整个头都包进去了（玩家看到的
    # 是"一个黑帽子，没有脸"）。0 A.D. 的头盔本来只有头高的 1.3 倍左右，压到 0.062。
    ratio = {"head": 0.155, "helmet": 0.062, "weapon_R": 0.34, "weapon_L": 0.34, "back": 0.34}
    k = (rider_h * ratio.get(p["attach"], 0.30)) / max(local.z, 1e-6)
    M = r_arm.matrix_world @ pb.matrix
    # 与步兵一致：道具直接落在挂点骨的局部空间里（0 A.D. 的语义），不再"长轴朝上"猜方向。
    # 2026-12-14 玩家反馈"武器拿反了 / 弓和动作不对应"，根因就是把朝向猜出来的。
    # 近战武器在这套 rig 里还要整体翻 180°（同步兵，见 make_0ad_unit.py 的 FLIP 注释）。
    if p["attach"] in ("weapon_R", "weapon_L"):
        Pv = M.to_translation()
        M = Matrix.Translation(Pv) @ Matrix.Rotation(math.pi, 4, 'X') @ Matrix.Translation(-Pv) @ M
    for m in objs:
        m.matrix_world = Matrix.Translation(offset) @ M @ Matrix.Scale(k, 4)
    bpy.context.view_layer.update()
    print("RIDER-PROP|%s|k=%.4f|bone=%s" % (p["mesh"], k, gname))
    rider_props.extend(objs)

# ---------------- 4. 鬃毛 / 尾巴 ----------------
tack_objs = []
hair_bone = h_arm.data.bones.get("prop_hair")
for t in man.get("tack", []):
    # 只接**鬃毛**。尾巴那根挂点也在 prop_hair 上，用"长轴竖直"规则摆出来会变成一根
    # 挂在肚子下面的怪东西，还跟着尾巴一起晃（玩家 2026-12-14："马下面有个奇怪的东西"）。
    # 缰绳的挂点是 root，硬挂会从马嘴里穿出去，也不接。
    if "hair" not in t["mesh"] or "tail" in t["mesh"]:
        print("SKIP|tack|" + t["mesh"])
        continue
    path = os.path.join(MESH_DIR, t["mesh"])
    if not os.path.exists(path):
        continue
    objs = meshes_of(import_new(path))
    if not objs or hair_bone is None:
        continue
    if t.get("tex"):
        tp = os.path.join(TEX_DIR, t["tex"])
        for m in objs:
            if not apply_texture(m, tp):
                apply_color(m, (0.16, 0.12, 0.09, 1.0))
    else:
        # 鬃毛/尾巴的 actor 不带 baseTex（色在材质里），不给颜色就是白毛
        for m in objs:
            apply_color(m, (0.16, 0.12, 0.09, 1.0))
    place_on_bone(objs, h_arm, hair_bone, horse_h * 0.35)
    print("HORSE-PROP|%s" % t["mesh"])
    tack_objs.extend(objs)

# ---------------- 5. 绑定 + 合并 ----------------
if rider_props:
    bind_and_join(rider_props, horse, "prop_rider")
if tack_objs:
    bind_and_join(tack_objs, horse, "prop_hair")

# 骑手整块刚性绑到鞍骨
bpy.ops.object.select_all(action="DESELECT")
rider.select_set(True)
bpy.context.view_layer.objects.active = rider
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
vg = rider.vertex_groups.new(name="prop_rider")
vg.add(list(range(len(rider.data.vertices))), 1.0, "REPLACE")
bpy.ops.object.select_all(action="DESELECT")
rider.select_set(True)
horse.select_set(True)
bpy.context.view_layer.objects.active = horse
bpy.ops.object.join()

print("JOINED|verts=%d|mats=%d|groups=%d" % (
    len(horse.data.vertices), len(horse.data.materials), len(horse.vertex_groups)))

# ---------------- 6. 清理 + 导出 ----------------
for _o in [o for o in bpy.data.objects if o is not horse and o is not h_arm]:
    print("PURGE|%s|%s" % (_o.type, _o.name))
    bpy.data.objects.remove(_o, do_unlink=True)

bpy.ops.object.select_all(action="DESELECT")
horse.select_set(True)
h_arm.select_set(True)
bpy.context.view_layer.objects.active = horse
bpy.ops.export_scene.fbx(filepath=out_fbx, use_selection=True, path_mode="COPY", embed_textures=True,
                         bake_space_transform=True, add_leaf_bones=False,
                         bake_anim=True, bake_anim_use_all_actions=True)
print("EXPORTED|" + out_fbx)

# ---------------- 7. 出图 ----------------
if out_png:
    blo, bhi = bbox([horse])
    tall = bhi.z - blo.z
    mid = (bhi.z + blo.z) * 0.5
    dist = max(tall, bhi.y - blo.y) * 1.9

    bpy.ops.mesh.primitive_plane_add(size=40, location=(0, 0, blo.z))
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
    cam.location = Vector((dist * 0.42, -dist * 0.95, mid + tall * 0.25))
    cam.rotation_euler = ((Vector((0, 0, mid)) - cam.location).to_track_quat("-Z", "Y").to_euler())

    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 32
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 720
    scene.render.resolution_y = 620
    scene.render.filepath = out_png
    scene.view_settings.view_transform = "AgX"
    bpy.ops.render.render(write_still=True)
    print("RENDERED|" + out_png)
