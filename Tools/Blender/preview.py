# IronCrown / Blender 预览图（headless）
#
#   blender -b --factory-startup --python preview.py -- <out.png> <azimuth> <spacing> <columns> <tint> <file|height|label> ...
#
# 每个模型缩放到同一高度、落地、按 columns 列排成网格，然后一张 Cycles 渲染。
# 用途：不开游戏、不看画面的时候，用它判断模型长什么样（观感 / 剪影 / 贴图有没有丢）。
#
# <tint>：空字符串 = 不染色；"r,g,b" = 只给名字里带 team 的材质乘这个颜色（队伍色 A/B 用）。
#
# 约定：
#   - 相机默认在 -Y 侧（导入后角色一般朝 -Y），azimuth 是绕 Z 的偏移角度；
#   - 标签用 Blender 默认字体，**只支持 ASCII**（中文会变成方框，调用方负责传英文名）；
#   - 只读资产，唯一输出是 <out.png>。
import bpy, sys, os, math
from mathutils import Vector

IMPORTERS = {
    ".fbx": lambda p: bpy.ops.import_scene.fbx(filepath=p),
    ".glb": lambda p: bpy.ops.import_scene.gltf(filepath=p),
    ".gltf": lambda p: bpy.ops.import_scene.gltf(filepath=p),
    ".dae": lambda p: bpy.ops.wm.collada_import(filepath=p),
    ".obj": lambda p: bpy.ops.wm.obj_import(filepath=p),
}


def meshes_in(root):
    """导入链里 mesh 常挂在 empty 下面，必须递归收（只取 top-level 会量到 0）。"""
    out, stack = [], [root]
    while stack:
        o = stack.pop()
        stack.extend(o.children)
        if o.type == "MESH" and o.data.vertices:
            out.append(o)
    return out


def bbox(objs):
    lo = Vector((1e9, 1e9, 1e9))
    hi = Vector((-1e9, -1e9, -1e9))
    for o in objs:
        for c in o.bound_box:
            w = o.matrix_world @ Vector(c)
            lo = Vector((min(lo[i], w[i]) for i in range(3)))
            hi = Vector((max(hi[i], w[i]) for i in range(3)))
    return lo, hi


def apply_team_tint(color):
    """只给 *_team_* 材质上色：整身染色会把贴图洗掉，队伍色本来就只该染布/瓦。"""
    n = 0
    for mat in bpy.data.materials:
        if "team" not in mat.name.lower() or not mat.use_nodes:
            continue
        nt = mat.node_tree
        bsdf = next((x for x in nt.nodes if x.type == "BSDF_PRINCIPLED"), None)
        if bsdf is None:
            continue
        base = bsdf.inputs["Base Color"]
        if base.is_linked:
            src = base.links[0].from_socket
            mix = nt.nodes.new("ShaderNodeMix")
            mix.data_type = "RGBA"
            mix.blend_type = "MULTIPLY"
            mix.inputs[0].default_value = 1.0
            nt.links.new(src, mix.inputs[6])
            mix.inputs[7].default_value = color
            nt.links.new(mix.outputs[2], base)
        else:
            base.default_value = color
        n += 1
    print("TINT    %d team materials" % n)


def label(text, x, y, z, size):
    if not text:
        return
    cu = bpy.data.curves.new(type="FONT", name="label")
    cu.body = text
    cu.size = size
    cu.align_x = "CENTER"
    ob = bpy.data.objects.new("label", cu)
    ob.location = (x, y, z)
    ob.rotation_euler = (math.radians(90), 0, 0)
    mat = bpy.data.materials.new("label_mat")
    mat.use_nodes = True
    mat.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.94, 0.92, 0.86, 1)
    mat.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.6
    cu.materials.append(mat)
    bpy.context.scene.collection.objects.link(ob)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:]
    out_png, azimuth, spacing = argv[0], float(argv[1]), float(argv[2])
    columns, tint, elevation = int(argv[3]), argv[4], float(argv[5])
    if tint == "-":
        tint = ""
    items = []
    for spec in argv[6:]:
        path, height, name = spec.rsplit("|", 2)
        items.append((path, float(height), name))

    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"

    # 第一遍：导入 + 统一高度
    slots = []
    for path, target_h, name in items:
        if not os.path.exists(path):
            print("SKIP    missing  " + path)
            continue
        ext = os.path.splitext(path)[1].lower()
        if ext not in IMPORTERS:
            print("SKIP    unsupported  " + path)
            continue

        before = set(bpy.data.objects)
        try:
            IMPORTERS[ext](path)
        except Exception as e:
            print("SKIP    import-fail  %s  %s" % (path, e))
            continue
        new = [o for o in bpy.data.objects if o not in before]

        root = bpy.data.objects.new("slot", None)
        scene.collection.objects.link(root)
        for o in new:
            if o.parent is None:
                o.parent = root
        bpy.context.view_layer.update()

        lo, hi = bbox(meshes_in(root))
        if lo.x > 1e8:
            print("SKIP    no-mesh  " + path)
            for o in new:
                bpy.data.objects.remove(o, do_unlink=True)
            bpy.data.objects.remove(root, do_unlink=True)
            continue

        scale = target_h / max((hi - lo).z, 1e-6)
        root.scale = (scale, scale, scale)
        bpy.context.view_layer.update()
        lo, hi = bbox(meshes_in(root))
        root.name = name
        slots.append({
            "root": root, "name": name, "h": hi.z - lo.z,
            "w": hi.x - lo.x, "d": hi.y - lo.y,
            "cx": (lo.x + hi.x) * 0.5, "cy": (lo.y + hi.y) * 0.5, "z0": lo.z,
        })

    if not slots:
        print("FAIL    nothing placed")
        sys.exit(1)

    # 第二遍：网格排布（列宽按该列最宽算，避免一个宽模型把整排撑开）
    cols = max(1, min(columns, len(slots)))
    col_w = [0.0] * cols
    for i, s in enumerate(slots):
        c = i % cols
        col_w[c] = max(col_w[c], s["w"])
    col_x = [0.0] * cols
    for c in range(1, cols):
        col_x[c] = col_x[c - 1] + col_w[c - 1] + spacing
    cell_h = max(s["h"] for s in slots) + spacing * 1.8
    for i, s in enumerate(slots):
        col, row = i % cols, i // cols
        px, py = col_x[col], -row * cell_h
        s["root"].location.x += px - s["cx"]
        s["root"].location.y += py - s["cy"]
        s["root"].location.z += -s["z0"]
    bpy.context.view_layer.update()
    for i, s in enumerate(slots):
        col, row = i % cols, i // cols
        py = -row * cell_h
        label(s["name"], col_x[col], py, s["h"] * 1.05, max(0.18, cell_h * 0.10))
        print("PLACED  %-22s h=%.2f w=%.2f d=%.2f" % (s["name"], s["h"], s["w"], s["d"]))

    if tint:
        r, g, b = [float(x) for x in tint.split(",")]
        apply_team_tint((r, g, b, 1.0))

    # 地面 + 灯 + 世界
    bpy.ops.mesh.primitive_plane_add(size=2000, location=(0, 0, 0))
    gm = bpy.data.materials.new("ground")
    gm.use_nodes = True
    bsdf = gm.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = (0.17, 0.16, 0.15, 1)
    bsdf.inputs["Roughness"].default_value = 0.9
    bpy.context.object.data.materials.append(gm)

    sun = bpy.data.lights.new("sun", "SUN")
    sun.energy = 2.6
    sun.angle = math.radians(5)
    so = bpy.data.objects.new("sun", sun)
    so.rotation_euler = (math.radians(48), 0, math.radians(35))
    scene.collection.objects.link(so)

    fill = bpy.data.lights.new("fill", "AREA")
    fill.energy = 1200
    fill.size = 40
    fo = bpy.data.objects.new("fill", fill)
    fo.location = (-30, -34, 24)
    fo.rotation_euler = (math.radians(56), 0, math.radians(-38))
    scene.collection.objects.link(fo)

    world = bpy.data.worlds.new("w")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.32, 0.38, 0.47, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = 0.35
    scene.world = world

    lo = Vector((1e9, 1e9, 1e9))
    hi = Vector((-1e9, -1e9, -1e9))
    for s in slots:
        l2, h2 = bbox(meshes_in(s["root"]))
        lo = Vector((min(lo[i], l2[i]) for i in range(3)))
        hi = Vector((max(hi[i], h2[i]) for i in range(3)))
    centre = (lo + hi) * 0.5
    width, height = max(hi.x - lo.x, 1.0), max(hi.z - lo.z, 1.0)

    res_x, res_y = 1600, 900
    aspect = float(res_x) / res_y
    cam_data = bpy.data.cameras.new("cam")
    cam_data.angle = math.radians(34)
    cam = bpy.data.objects.new("cam", cam_data)
    scene.collection.objects.link(cam)
    scene.camera = cam

    tan_h = math.tan(cam_data.angle / 2)
    tan_v = tan_h / aspect
    el = math.radians(elevation)
    az = math.radians(azimuth)
    direction = Vector((math.sin(az) * math.cos(el), -math.cos(az) * math.cos(el), math.sin(el)))
    target = centre + Vector((0, 0, -height * 0.06))

    # 迭代收紧：把包围盒 8 个角投到相机空间，按需要的最大视角反推距离。
    corners = [Vector((x, y, z)) for x in (lo.x, hi.x) for y in (lo.y, hi.y) for z in (lo.z, hi.z)]
    dist = max(width, height) * 1.5
    for _ in range(6):
        cam.location = target + direction * dist
        cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()
        bpy.context.view_layer.update()
        inv = cam.matrix_world.inverted()
        need = 0.0
        for c in corners:
            p = inv @ c
            if p.z >= -0.01:
                continue
            need = max(need, abs(p.x) / (-p.z) / tan_h, abs(p.y) / (-p.z) / tan_v)
        if need <= 0:
            break
        dist *= need * 1.04

    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 32
    scene.cycles.use_denoising = True
    scene.render.resolution_x = res_x
    scene.render.resolution_y = res_y
    scene.render.image_settings.file_format = "PNG"
    scene.render.filepath = out_png
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Punchy"
    bpy.ops.render.render(write_still=True)
    print("RENDERED  " + out_png)


main()
