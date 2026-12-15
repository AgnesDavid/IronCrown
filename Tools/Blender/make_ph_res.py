# IronCrown / Poly Haven (CC0) rock -> resource-node FBX (headless Blender)
#
#   blender -b --factory-startup --python make_ph_res.py -- <in.gltf> <mode> <out.fbx> [preview.png]
#     mode = stone | gold
#
# Why this script: the game draws every resource node with `DrawMeshInstanced`,
# so one node must be exactly **one mesh + one material**. Poly Haven rocks are
# photogrammetry (33k-390k verts) on a single 1k atlas, which fits that rule --
# we only have to cut the triangle count down and re-tint the atlas.
#
# Same normalisation as the 0 A.D. pipeline (render code depends on it):
#   XZ centred on the origin, base at z = 0, total height exactly 1.0.
import bpy, sys, os, math, json
import numpy as np
from mathutils import Vector, Matrix, Euler

argv = sys.argv[sys.argv.index("--") + 1:]
src_gltf, mode, out_fbx = argv[0], argv[1], argv[2]
out_png = argv[3] if len(argv) > 3 and argv[3] != "-" else None
copies_arg = int(argv[4]) if len(argv) > 4 else 1
gold_style = argv[5] if len(argv) > 5 else "nugget"   # nugget | vein

TARGET_TRIS = int(os.environ.get("IRONCROWN_TRIS", "1600"))   # per rock copy
COPIES = max(1, copies_arg) # >1 = scatter a pile (stone mine) in one mesh

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

bpy.ops.import_scene.gltf(filepath=src_gltf)
meshes = [o for o in bpy.data.objects if o.type == "MESH"]
if not meshes:
    print("FAIL|no mesh in gltf")
    sys.exit(1)

# --- 1. join whatever the glTF split into one object -------------------------
bpy.ops.object.select_all(action="DESELECT")
for m in meshes:
    m.select_set(True)
bpy.context.view_layer.objects.active = meshes[0]
if len(meshes) > 1:
    bpy.ops.object.join()
ob = bpy.context.object
print("SRC|v=%d|t=%d" % (len(ob.data.vertices), len(ob.data.loop_triangles)
                         if ob.data.loop_triangles else 0))

# glTF imports usually carry a rotation on the object root; bake it so the
# bounds below are in world space.
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

# --- 2. decimate to a game-friendly triangle budget --------------------------
ob.data.calc_loop_triangles()
# Collapse stops early on some photogrammetry A-sets (boulder_01: asked for
# 1600 of 66k tris, got 26k -- the topology is full of tiny non-manifold folds)
# so iterate until the budget is actually met.
for attempt in range(5):
    tris = len(ob.data.loop_triangles)
    if tris <= TARGET_TRIS * 1.15:
        break
    dec = ob.modifiers.new("dec", "DECIMATE")
    dec.decimate_type = "COLLAPSE"
    dec.ratio = float(TARGET_TRIS) / float(tris)
    bpy.ops.object.modifier_apply(modifier=dec.name)
    ob.data.calc_loop_triangles()
    print("DECIMATE|pass=%d|t=%d" % (attempt + 1, len(ob.data.loop_triangles)))
print("DECIMATED|t=%d|v=%d" % (len(ob.data.loop_triangles), len(ob.data.vertices)))

# --- 3. optional scatter -> a pile of rocks in one mesh ----------------------
if COPIES > 1:
    import random
    random.seed(7)
    base = ob
    bb = [base.matrix_world @ Vector(c) for c in base.bound_box]
    half_x = 0.5 * (max(v.x for v in bb) - min(v.x for v in bb))
    half_y = 0.5 * (max(v.y for v in bb) - min(v.y for v in bb))
    span = max(half_x, half_y)
    others = []
    for i in range(COPIES - 1):
        c = base.copy()
        c.data = base.data.copy()
        bpy.context.collection.objects.link(c)
        a = random.uniform(0, math.tau)
        # must sit OUTSIDE the base footprint, otherwise the copies end up
        # buried inside it and the "pile" renders as a single rock.
        # `IRONCROWN_PILE_R` = "min,max" multiplier of the base half-span: a tighter
        # range gives a compact heap instead of a field of boulders (the runtime
        # scales uniformly by height, so a wide mesh also gets a wide footprint).
        rlo, rhi = [float(x) for x in os.environ.get("IRONCROWN_PILE_R", "0.85,1.25").split(",")]
        r = random.uniform(rlo, rhi) * span
        c.location = (math.cos(a) * r, math.sin(a) * r, 0.0)
        c.rotation_euler = (0.0, 0.0, random.uniform(0, math.tau))
        s = random.uniform(0.42, 0.70)
        c.scale = (s, s, s)
        others.append(c)
    bpy.ops.object.select_all(action="DESELECT")
    base.select_set(True)
    for c in others:
        c.select_set(True)
    bpy.context.view_layer.objects.active = base
    bpy.ops.object.join()
    ob = bpy.context.object
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    print("PILE|objects=%d|v=%d" % (COPIES, len(ob.data.vertices)))

ob.name = "res_" + mode

# --- 4. atlas retint ---------------------------------------------------------
# stone: kill the brown (players read brown rock as "wood"), keep the detail.
# gold : dark grey rock + saturated gold veins baked into the albedo, because
#        the runtime material is a plain Standard with no metallic map.
diff_img = None
for m in ob.data.materials:
    if not m or not m.use_nodes:
        continue
    for n in m.node_tree.nodes:
        if n.type == "TEX_IMAGE" and n.image and "diff" in n.image.name.lower():
            diff_img = n.image
            break
    if diff_img:
        break
if diff_img is None:
    imgs = [i for i in bpy.data.images if i.size[0] > 0]
    diff_img = imgs[0] if imgs else None
if diff_img is None:
    print("FAIL|no texture in gltf")
    sys.exit(1)

W, H = diff_img.size
px = np.empty(W * H * 4, dtype=np.float32)
diff_img.pixels.foreach_get(px)
px = px.reshape(H, W, 4)
rgb = px[:, :, :3].copy()
lum = rgb[:, :, 0] * 0.2126 + rgb[:, :, 1] * 0.7152 + rgb[:, :, 2] * 0.0722

if mode == "stone":
    # luminance -> neutral grey with a faint blue cast; contrast stretched so the
    # facets still read at 1.8 m.
    g = np.clip((lum - 0.16) / 0.62, 0.0, 1.0)
    g = 0.055 + 0.80 * (g ** 0.92)
    out = np.stack([g * 0.97, g * 1.00, g * 1.05], axis=2)
    print("TINT|stone|mean=%.3f" % float(out.mean()))
else:
    # Rock: mid cool grey (NOT near-black -- the node has to read as stone at
    # RTS zoom), with gold pushed in as bold chunks. Hairline veins were tested
    # first and they vanish at 1.6 m on screen; coverage here is ~25-30%.
    base = np.clip(lum * 0.80, 0.03, 0.55)
    out = np.stack([base * 0.92, base * 0.96, base * 1.00], axis=2)

    def vnoise(w, h, cells, seed):
        rng = np.random.default_rng(seed)
        grid = rng.random((cells + 1, cells + 1))
        ys = np.linspace(0, cells, h, endpoint=False)
        xs = np.linspace(0, cells, w, endpoint=False)
        y0 = ys.astype(int); x0 = xs.astype(int)
        fy = (ys - y0)[:, None]; fx = (xs - x0)[None, :]
        fy = fy * fy * (3 - 2 * fy); fx = fx * fx * (3 - 2 * fx)
        a = grid[np.ix_(y0, x0)]; b = grid[np.ix_(y0, x0 + 1)]
        c = grid[np.ix_(y0 + 1, x0)]; d = grid[np.ix_(y0 + 1, x0 + 1)]
        top = a + (b - a) * fx
        bot = c + (d - c) * fx
        return top + (bot - top) * fy

    def smooth(e0, e1, x):
        t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
        return t * t * (3 - 2 * t)

    if gold_style == "vein":
        n = vnoise(W, H, 5, 11) * 0.6 + vnoise(W, H, 13, 12) * 0.3 + vnoise(W, H, 41, 13) * 0.1
        vein = np.clip(1.0 - np.abs(n - 0.5) / 0.085, 0.0, 1.0) ** 1.2
        patch = smooth(0.42, 0.66, vnoise(W, H, 3, 21))
        mask = np.clip(vein * (0.45 + 0.75 * patch), 0.0, 1.0)
    elif gold_style == "mix":
        # lumps + the streaks that run out of them: reads as ore at 1.5 m
        # without turning the boulder into a flat yellow patch
        v = (vnoise(W, H, 14, 31) * 0.50 + vnoise(W, H, 30, 32) * 0.32
             + vnoise(W, H, 60, 33) * 0.18)
        lumps = smooth(0.575, 0.625, v + (vnoise(W, H, 80, 34) - 0.5) * 0.05)
        n = vnoise(W, H, 6, 35) * 0.65 + vnoise(W, H, 17, 36) * 0.35
        streak = np.clip(1.0 - np.abs(n - 0.5) / 0.030, 0.0, 1.0) ** 1.3
        streak *= smooth(0.45, 0.70, vnoise(W, H, 4, 37))
        mask = np.clip(np.maximum(lumps, streak * 0.85), 0.0, 1.0)
    elif gold_style == "crack":
        # Gold sits in the rock's own crevices. Poly Haven ships an "arm" map
        # (R = baked AO, G = roughness, B = metal); AO is exactly the cavity
        # mask we need, so the gold follows real cracks instead of random UV noise.
        # The glTF importer may split the packed ARM map into separate images,
        # so read the file straight off disk next to the .gltf instead of
        # guessing which node holds it.
        import glob
        arm_paths = glob.glob(os.path.join(os.path.dirname(os.path.abspath(src_gltf)),
                                           "textures", "*arm*"))
        if not arm_paths:
            print("FAIL|crack style needs the arm/ao map, looked in ")
            sys.exit(1)
        arm_img = bpy.data.images.load(arm_paths[0], check_existing=False)
        arm_img.colorspace_settings.name = "Non-Color"
        ap = np.empty(arm_img.size[0] * arm_img.size[1] * 4, dtype=np.float32)
        arm_img.pixels.foreach_get(ap)
        ap = ap.reshape(arm_img.size[1], arm_img.size[0], 4)
        if (arm_img.size[0], arm_img.size[1]) != (W, H):
            # nearest-neighbour resample; the maps are shipped in matching sizes
            yi = (np.arange(H) * arm_img.size[1] // H)
            xi = (np.arange(W) * arm_img.size[0] // W)
            ap = ap[np.ix_(yi, xi)]
        ao = ap[:, :, 0]
        print("AO|p10=%.3f|p50=%.3f|p90=%.3f" % (
            float(np.percentile(ao, 10)), float(np.percentile(ao, 50)),
            float(np.percentile(ao, 90))))
        cav = 1.0 - ao                                   # bright = crevice
        crack = smooth(0.10, 0.55, cav)
        patch = smooth(0.40, 0.70, vnoise(W, H, 4, 51))
        mask = np.clip(crack * (0.55 + 0.65 * patch), 0.0, 1.0)
    else:
        # chunky nuggets: coarse blobs whose edge is chewed up by finer octaves,
        # otherwise the gold reads as painted-on continents
        v = (vnoise(W, H, 9, 31) * 0.50 + vnoise(W, H, 20, 32) * 0.32
             + vnoise(W, H, 48, 33) * 0.18)
        jitter = (vnoise(W, H, 64, 34) - 0.5) * 0.055
        mask = smooth(0.560, 0.615, v + jitter)

    gold = np.array([1.00, 0.66, 0.08], dtype=np.float32)
    hot = np.array([1.00, 0.80, 0.24], dtype=np.float32)
    grain = vnoise(W, H, 96, 41)                       # per-pixel gold grain
    m3 = mask[:, :, None]
    shade = 0.72 + 0.42 * grain[:, :, None]
    # rusty halo around the nuggets: gold ore stains the rock it sits in
    halo = smooth(0.02, 0.30, mask) * (1.0 - smooth(0.30, 0.55, mask))
    out = out * (1.0 - 0.35 * halo[:, :, None])
    # contact shadow right at the patch border, otherwise the gold looks like
    # yellow paint laid on top instead of metal sitting in the rock
    edge = (mask * (1.0 - mask) * 4.0)[:, :, None]
    out = out * (1.0 - 0.45 * edge)
    out = out * (1.0 - m3) + (gold * shade) * m3
    core = smooth(0.55, 0.90, mask)[:, :, None]
    out = out * (1.0 - core) + (hot * shade) * core
    print("TINT|gold|style=%s|coverage=%.3f|mean=%.3f" % (
        gold_style, float((mask > 0.5).mean()), float(out.mean())))

px[:, :, :3] = np.clip(out, 0.0, 1.0)
tex_name = os.path.splitext(os.path.basename(out_fbx))[0] + "_albedo.png"
tex_path = os.path.join(os.path.dirname(os.path.abspath(out_fbx)), tex_name)
new_img = bpy.data.images.new(tex_name, W, H, alpha=False)
new_img.pixels.foreach_set(px.reshape(-1))
new_img.filepath_raw = tex_path
new_img.file_format = "PNG"
new_img.save()
print("ATLAS|" + tex_path)

mat = bpy.data.materials.new("res_" + mode)
mat.use_nodes = True
nt = mat.node_tree
bsdf = nt.nodes["Principled BSDF"]
node = nt.nodes.new("ShaderNodeTexImage")
node.image = new_img
node.image.colorspace_settings.name = "sRGB"
nt.links.new(node.outputs["Color"], bsdf.inputs["Base Color"])
bsdf.inputs["Roughness"].default_value = 0.82
bsdf.inputs["Metallic"].default_value = 0.0
ob.data.materials.clear()
ob.data.materials.append(mat)

# --- 5. normalise: XZ centred, base at z=0, height 1.0 ----------------------
lo = Vector((1e9, 1e9, 1e9)); hi = Vector((-1e9, -1e9, -1e9))
for c in ob.bound_box:
    w = ob.matrix_world @ Vector(c)
    lo = Vector((min(lo[i], w[i]) for i in range(3)))
    hi = Vector((max(hi[i], w[i]) for i in range(3)))
size = hi - lo
h = max(size.z, 1e-6)
k = 1.0 / h
ob.matrix_world = (Matrix.Scale(k, 4)
                   @ Matrix.Translation((-(lo.x + hi.x) * 0.5, -(lo.y + hi.y) * 0.5, -lo.z))
                   @ ob.matrix_world)
bpy.context.view_layer.update()
# bake it: leaving the scale on the node makes Unity report the raw bounds
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
bpy.context.view_layer.update()
lo2 = Vector((1e9, 1e9, 1e9)); hi2 = Vector((-1e9, -1e9, -1e9))
for c in ob.bound_box:
    w = ob.matrix_world @ Vector(c)
    lo2 = Vector((min(lo2[i], w[i]) for i in range(3)))
    hi2 = Vector((max(hi2[i], w[i]) for i in range(3)))
print("NORM|raw=%.2f x %.2f x %.2f|k=%.4f" % (size.x, size.y, size.z, k))
print("BAKED|size=%.3f x %.3f x %.3f|minz=%.3f|scale=%s" % (
    hi2.x - lo2.x, hi2.y - lo2.y, hi2.z - lo2.z, lo2.z,
    tuple(round(v, 3) for v in ob.scale)))

# --- 6. export --------------------------------------------------------------
# The albedo is written next to the .fbx and referenced by a plain relative
# name. Embedding it instead (embed_textures=True) exported a `*.fbm/` hint
# that Unity resolved to "no texture" for these PNGs, while the 0 A.D. DDS
# tree kept working -- so keep the texture external and let Unity import it.
bpy.ops.object.select_all(action="DESELECT")
ob.select_set(True)
bpy.context.view_layer.objects.active = ob
bpy.ops.export_scene.fbx(filepath=out_fbx, use_selection=True, path_mode="COPY",
                         embed_textures=False, bake_space_transform=True,
                         add_leaf_bones=False, bake_anim=False)
print("EXPORTED|" + out_fbx)

# --- 7. preview -------------------------------------------------------------
if out_png:
    bpy.ops.mesh.primitive_plane_add(size=6, location=(0, 0, 0))
    gm = bpy.data.materials.new("ground")
    gm.use_nodes = True
    gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.22, 0.24, 0.20, 1)
    bpy.context.object.data.materials.append(gm)
    sun = bpy.data.lights.new("sun", "SUN")
    sun.energy = 3.4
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
    cam.location = Vector((1.9, -2.3, 1.25))
    cam.rotation_euler = ((Vector((0, 0, 0.42)) - cam.location).to_track_quat("-Z", "Y").to_euler())
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 32
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 420
    scene.render.resolution_y = 420
    scene.render.filepath = out_png
    scene.view_settings.view_transform = "Standard"
    bpy.ops.render.render(write_still=True)
    print("RENDERED|" + out_png)
