# IronCrown / 0 A.D. cavalry, SPLIT pipeline: horse FBX + rider FBX.
#
#   blender -b --factory-startup --python make_0ad_cavalry2.py -- <cavalry_dir> <out.fbx> <horse|rider> [out.png]
#
# Why split: the old `make_0ad_cavalry.py` baked the rider into one static sitting mesh and
# rigid-bound it to the horse's saddle bone, so the rider never moved (player 2026-12-14:
# "骑兵动作" — 0 A.D. has idle/trot/gallop/attack animations for the rider too).
# Now:
#   horse = horse mesh + horse skeleton + Idle/Walk/Run/Attack (from horse_*.dae)
#   rider = rider mesh + rider props + rider skeleton + Idle/Walk/Run/Attack (from rider anims)
# The rider model is shifted by (horse saddle at idle) - (rider hip at idle) so the two
# separate prefab children line up when both play their Idle clip. Unity side gets two
# Animators (one per model) and drives them with the same Speed/Attack/Gather params.
import bpy, sys, os, json, math
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index("--") + 1:]
unit_dir, out_fbx, mode = argv[0], argv[1], argv[2]
out_png = argv[3] if len(argv) > 3 and argv[3] != "-" else None

MESH_DIR = os.path.join(unit_dir, "Meshes")
TEX_DIR = os.path.join(unit_dir, "Textures")
ANIM_DIR = os.path.join(unit_dir, "Anims")

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

with open(os.path.join(unit_dir, "unit.json"), encoding="utf-8") as f:
    man = json.load(f)


def import_new(path):
    before = set(bpy.data.objects)
    if path.lower().endswith(".fbx"):
        bpy.ops.import_scene.fbx(filepath=path)
    else:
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


def place_on_bone(obj_list, arm, bone, target_h):
    """Place a prop in bone local space with its long axis upright (mane/tack)."""
    s_node = obj_list[0].matrix_world.to_scale().x
    lo, hi = bbox(obj_list)
    local = (hi - lo) / max(s_node, 1e-6)
    k = target_h / max(local.z, 1e-6)
    M = arm.matrix_world @ bone.matrix_local
    zb = (M.to_3x3() @ Vector((0.0, 0.0, 1.0))).normalized()
    R = zb.rotation_difference(Vector((0.0, 0.0, 1.0))).to_matrix().to_4x4()
    for m in obj_list:
        m.matrix_world = M @ R @ Matrix.Scale(k, 4)
    bpy.context.view_layer.update()


def remove_objects(objs):
    for n in [o.name for o in objs]:
        ob = bpy.data.objects.get(n)
        if ob is not None:
            bpy.data.objects.remove(ob, do_unlink=True)


def import_actions(pairs, arm, label):
    """Import animation dae files, rename the best action to <Clip>, put it on NLA.

    Returns (dict clip -> action, pose_arm, pose_action) where the Idle source armature
    is kept alive for pose sampling (Blender 4.4 slotted actions do not reliably apply
    to a different armature object)."""
    frames = {}
    pose_arm = None
    pose_action = None
    for pair in pairs:
        fname, clip = pair.split("|")
        path = os.path.join(ANIM_DIR, fname)
        if not os.path.exists(path):
            print("SKIP|anim-missing|" + fname)
            continue
        new = import_new(path)
        cands = []
        for o in new:
            if o.type != "ARMATURE":
                continue
            if o.animation_data and o.animation_data.action:
                cands.append((o, o.animation_data.action))
        if not cands:
            print("SKIP|anim-no-arm|" + fname)
            remove_objects(new)
            continue
        src_arm, act = max(cands, key=lambda p: len(p[1].fcurves))
        act.name = clip
        act.use_fake_user = True
        frames[clip] = act
        print("ANIM|%s|%s|frames=%.0f-%.0f|fcurves=%d" % (
            label, clip, act.frame_range[0], act.frame_range[1], len(act.fcurves)))
        if clip == "Idle":
            pose_arm = src_arm
            pose_action = act
            # keep the rest of the imported objects around until pose sampling
            keep = set(new)
            # remove non-armature extras? keep all for now; they are purged before export
            for o in new:
                if o not in keep:
                    pass
            # do not remove new objects: pose_arm lives inside
        else:
            remove_objects(new)
    return frames, pose_arm, pose_action


def add_nla(arm, frames):
    if arm.animation_data is None:
        arm.animation_data_create()
    for clip, act in frames.items():
        track = arm.animation_data.nla_tracks.new()
        track.name = clip
        strip = track.strips.new(clip, int(act.frame_range[0]), act)
        strip.name = clip


def pose_bone_world(arm, action, bone_name, frame_offset=2):
    """Evaluate `action` on its own source armature and return a bone head world pos."""
    if arm.animation_data is None:
        arm.animation_data_create()
    ad = arm.animation_data
    for tr in ad.nla_tracks:
        tr.mute = True
    ad.action = action
    if getattr(action, "slots", None):
        try:
            ad.action_slot = action.slots[0]
        except Exception:
            pass
    f0, f1 = action.frame_range
    scene.frame_set(int(round(f0)) + frame_offset)
    bpy.context.view_layer.update()
    pb = arm.pose.bones.get(bone_name)
    if pb is None:
        print("FAIL|no bone|" + bone_name)
        return None
    return arm.matrix_world @ pb.head


def export_selected(objs, out_path):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(filepath=out_path, use_selection=True, path_mode="COPY",
                             embed_textures=True, bake_space_transform=True,
                             add_leaf_bones=False, bake_anim=True,
                             bake_anim_use_all_actions=True)
    print("EXPORTED|" + out_path)


def render_preview(objs, out_png):
    if not out_png:
        return
    lo, hi = bbox(objs)
    tall = max(hi.z - lo.z, 0.3)
    mid = (hi.z + lo.z) * 0.5
    dist = max(tall, hi.y - lo.y) * 1.9
    bpy.ops.mesh.primitive_plane_add(size=40, location=(0, 0, lo.z))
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
    scene.cycles.samples = 24
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 640
    scene.render.resolution_y = 560
    scene.render.filepath = out_png
    scene.view_settings.view_transform = "AgX"
    bpy.ops.render.render(write_still=True)
    print("RENDERED|" + out_png)


# ===================================================================== horse
if mode == "horse":
    horse_new = import_new(os.path.join(MESH_DIR, man["horse"]["body"]))
    h_arm = next(o for o in horse_new if o.type == "ARMATURE")
    horse = meshes_of(horse_new)[0]
    horse_lo, horse_hi = bbox([horse])
    horse_h = horse_hi.z - horse_lo.z
    if man["horse"].get("bodyTex"):
        p = os.path.join(TEX_DIR, man["horse"]["bodyTex"])
        if not apply_texture(horse, p):
            apply_color(horse, (0.40, 0.28, 0.18, 1.0))
    else:
        apply_color(horse, (0.40, 0.28, 0.18, 1.0))

    # mane (ties to prop_hair); tail skipped on purpose (see old pipeline notes)
    hair_bone = h_arm.data.bones.get("prop_hair")
    for t in man.get("tack", []):
        if "hair" not in t["mesh"] or "tail" in t["mesh"]:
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
            for m in objs:
                apply_color(m, (0.16, 0.12, 0.09, 1.0))
        place_on_bone(objs, h_arm, hair_bone, horse_h * 0.35)
        for m in objs:
            bpy.ops.object.select_all(action="DESELECT")
            m.select_set(True)
            bpy.context.view_layer.objects.active = m
            bpy.ops.object.parent_clear(type="CLEAR_KEEP_TRANSFORM")
            bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
            vg = m.vertex_groups.new(name="prop_hair")
            vg.add(list(range(len(m.data.vertices))), 1.0, "REPLACE")
        bpy.ops.object.select_all(action="DESELECT")
        for m in objs:
            m.select_set(True)
        horse.select_set(True)
        bpy.context.view_layer.objects.active = horse
        bpy.ops.object.join()

    frames, pose_arm, pose_action = import_actions(man.get("horseAnims", []), h_arm, "horse")
    add_nla(h_arm, frames)

    # purge everything except horse + armature
    for o in [x for x in bpy.data.objects if x is not horse and x is not h_arm]:
        bpy.data.objects.remove(o, do_unlink=True)
    export_selected([horse, h_arm], out_fbx)
    render_preview([horse], out_png)
    sys.exit(0)

# ===================================================================== rider
if mode != "rider":
    print("FAIL|mode must be horse or rider")
    sys.exit(1)

rider_new = import_new(os.path.join(MESH_DIR, man["rider"]["body"]))
r_arm = next(o for o in rider_new if o.type == "ARMATURE")
rider_meshes = meshes_of(rider_new)
rider = rider_meshes[0]
if len(rider_meshes) > 1:
    bpy.ops.object.select_all(action="DESELECT")
    for m in rider_meshes:
        m.select_set(True)
    bpy.context.view_layer.objects.active = rider
    bpy.ops.object.join()
rlo, rhi = bbox([rider])
rider_h = rhi.z - rlo.z
print("RIDER|h=%.3f|verts=%d|groups=%d" % (rider_h, len(rider.data.vertices), len(rider.vertex_groups)))
if man["rider"].get("bodyTex"):
    p = os.path.join(TEX_DIR, man["rider"]["bodyTex"])
    if not apply_texture(rider, p):
        apply_color(rider, (0.42, 0.38, 0.30, 1.0))

# ---- rider props: rest-pose bone space, weight to hand/head ----
PROP_COLOR = {
    "head": (0.62, 0.47, 0.36, 1.0),
    "helmet": (0.74, 0.66, 0.42, 1.0),
    "weapon_R": (0.56, 0.57, 0.60, 1.0),
    "weapon_L": (0.56, 0.57, 0.60, 1.0),
    "weapon_bow": (0.45, 0.30, 0.16, 1.0),
    "back": (0.40, 0.30, 0.20, 1.0),
}
RATIO = {"head": 0.155, "helmet": 0.062, "weapon_R": 0.34, "weapon_L": 0.34, "weapon_bow": 0.72, "back": 0.34}
for p in man["rider"].get("props", []):
    path = os.path.join(MESH_DIR, p["mesh"])
    if not os.path.exists(path):
        print("SKIP|missing|" + p["mesh"])
        continue
    objs = meshes_of(import_new(path))
    if not objs:
        print("SKIP|no-mesh|" + p["mesh"])
        continue
    gname, bone = bone_for(r_arm, p["attach"])
    if bone is None:
        print("SKIP|no-bone|" + p["attach"])
        remove_objects(objs)
        continue
    fallback = PROP_COLOR.get(p["attach"], (0.45, 0.35, 0.22, 1.0))
    tp = os.path.join(TEX_DIR, p["tex"]) if p.get("tex") else None
    for m in objs:
        if tp is None or not apply_texture(m, tp):
            apply_color(m, fallback)
    s_node = objs[0].matrix_world.to_scale().x
    rn_q = objs[0].matrix_world.to_quaternion()
    Rn = rn_q.to_matrix().to_4x4()
    lo, hi = bbox(objs)
    local = (hi - lo) / max(s_node, 1e-6)
    axis_len = local.z
    if max(local.x, local.y) > local.z * 1.5:
        axis_len = max(local.x, local.y)
    k = (rider_h * RATIO.get(p["attach"], 0.30)) / max(axis_len, 1e-6)
    weight = gname
    if p["attach"] in ("weapon_R", "weapon_L"):
        hn = "hand_" + p["attach"][-1]
        if r_arm.data.bones.get(hn) is not None:
            weight = hn
    M = r_arm.matrix_world @ bone.matrix_local
    T = M @ Rn @ Matrix.Scale(k, 4)
    if p["attach"] in ("weapon_R", "weapon_L") and "spear" not in p["mesh"].lower():
        Pv = T.to_translation()
        T = Matrix.Translation(Pv) @ Matrix.Rotation(math.pi, 4, 'X') @ Matrix.Translation(-Pv) @ T
    elif p["attach"] == "weapon_bow":
        Pv = T.to_translation()
        T = Matrix.Translation(Pv) @ Matrix.Rotation(math.pi * 0.5, 4, 'Z') @ Matrix.Translation(-Pv) @ T
    for m in objs:
        m.matrix_world = T
    for m in objs:
        bpy.ops.object.select_all(action="DESELECT")
        m.select_set(True)
        bpy.context.view_layer.objects.active = m
        bpy.ops.object.parent_clear(type="CLEAR_KEEP_TRANSFORM")
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
        vg = m.vertex_groups.new(name=weight)
        vg.add(list(range(len(m.data.vertices))), 1.0, "REPLACE")
    bpy.ops.object.select_all(action="DESELECT")
    for m in objs:
        m.select_set(True)
    rider.select_set(True)
    bpy.context.view_layer.objects.active = rider
    bpy.ops.object.join()
    print("RIDER-PROP|%s|k=%.4f|weight=%s" % (p["mesh"], k, weight))

# ---- rider animations ----
r_frames, rider_pose_arm, rider_pose_action = import_actions(man.get("riderAnims", []), r_arm, "rider")
add_nla(r_arm, r_frames)

# ---- alignment: rider hip (idle) on horse saddle (idle) ----
horse_pose_arm = None
horse_pose_action = None
horse_idle = None
for pair in man.get("horseAnims", []):
    fname, clip = pair.split("|")
    if clip == "Idle":
        horse_idle = fname
        break
if horse_idle:
    new = import_new(os.path.join(ANIM_DIR, horse_idle))
    for o in new:
        if o.type == "ARMATURE" and o.animation_data and o.animation_data.action:
            horse_pose_arm = o
            horse_pose_action = o.animation_data.action
            break

saddle_w = None
temp_horse_action = None
if horse_pose_arm is not None and horse_pose_action is not None:
    saddle_w = pose_bone_world(horse_pose_arm, horse_pose_action, "prop_rider")
    temp_horse_action = horse_pose_action
hip_w = None
if rider_pose_arm is not None and rider_pose_action is not None:
    hip_w = pose_bone_world(rider_pose_arm, rider_pose_action, "hip")

if saddle_w is not None and hip_w is not None:
    offset = saddle_w - hip_w
    print("SEAT-OFFSET|dx=%.3f|dy=%.3f|dz=%.3f" % (offset.x, offset.y, offset.z))
    # Alignment is applied at runtime in Unity (HdUnits.LateUpdate): the rider child is
    # moved every frame so its hip bone sits on the horse's prop_rider bone. Shifting the
    # rest data here made the deform explode (hip -> saddle via edit bones + vertices did
    # not stay consistent with the exported action), so the FBX keeps the identity pose
    # and Unity does the attach.
    print("SEAT-ALIGN|unity-runtime (fbx unshifted)")
else:
    print("WARN|no seat alignment (missing horse/rider idle pose)")

# restore NLA-only state: clear active action so exporter uses the NLA tracks
for arm_o in (r_arm,):
    if arm_o.animation_data is not None:
        arm_o.animation_data.action = None

# drop temporary actions imported only for alignment, so the FBX has exactly
# the four rider clips (Idle/Walk/Run/Attack)
keep_actions = set(r_frames.values())
for a in list(bpy.data.actions):
    if a not in keep_actions:
        print("DROP-ACTION|" + a.name)
        bpy.data.actions.remove(a)

# purge everything except rider + armature (also removes source pose armatures)
for o in [x for x in bpy.data.objects if x is not rider and x is not r_arm]:
    bpy.data.objects.remove(o, do_unlink=True)

export_selected([rider, r_arm], out_fbx)
render_preview([rider], out_png)
sys.exit(0)
