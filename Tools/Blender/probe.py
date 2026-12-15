# IronCrown / Blender 资产体检（headless）
#
#   blender -b --factory-startup --python probe.py -- <out.json> <file> [<file> ...]
#
# 输出：每个文件的面数 / 顶点 / 骨骼 / 动画段 / 材质 / 贴图尺寸 / 世界包围盒。
# 只读资产、不写工程目录，唯一的写是 <out.json>。
#
# 为什么用 Blender 量而不是用引擎：团结要开一次批处理（9~11 s）且看不见几何细节；
# 这里一次 2~5 s，还能顺手出图（preview.py）。两边量的口径不一致时以引擎为准。
import bpy, sys, os, json
from mathutils import Vector

IMPORTERS = {
    ".fbx": lambda p: bpy.ops.import_scene.fbx(filepath=p),
    ".glb": lambda p: bpy.ops.import_scene.gltf(filepath=p),
    ".gltf": lambda p: bpy.ops.import_scene.gltf(filepath=p),
    ".dae": lambda p: bpy.ops.wm.collada_import(filepath=p),
    ".obj": lambda p: bpy.ops.wm.obj_import(filepath=p),
}


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def measure():
    tris = verts = meshes = bones = 0
    lo = Vector((1e9, 1e9, 1e9))
    hi = Vector((-1e9, -1e9, -1e9))
    mats = set()
    for o in bpy.context.scene.objects:
        if o.type == "MESH" and o.data.vertices:
            meshes += 1
            me = o.data
            me.calc_loop_triangles()
            tris += len(me.loop_triangles)
            verts += len(me.vertices)
            for m in me.materials:
                if m:
                    mats.add(m.name)
            for c in o.bound_box:
                w = o.matrix_world @ Vector(c)
                lo = Vector((min(lo[i], w[i]) for i in range(3)))
                hi = Vector((max(hi[i], w[i]) for i in range(3)))
        elif o.type == "ARMATURE":
            bones += len(o.data.bones)

    size = (hi - lo) if meshes else Vector((0, 0, 0))
    images = {}
    for im in bpy.data.images:
        if im.size[0] and im.name not in ("Render Result", "Viewer Node"):
            images[im.name] = [im.size[0], im.size[1]]

    actions = []
    for a in bpy.data.actions:
        fr = a.frame_range
        actions.append({"name": a.name, "frames": [round(fr[0], 2), round(fr[1], 2)]})

    return {
        "meshes": meshes,
        "tris": tris,
        "verts": verts,
        "bones": bones,
        "materials": sorted(mats),
        "images": images,
        "actions": actions,
        "size_m": [round(size[i], 3) for i in range(3)],
        "bbox_min": [round(lo[i], 3) for i in range(3)],
        "bbox_max": [round(hi[i], 3) for i in range(3)],
    }


def main():
    argv = sys.argv[sys.argv.index("--") + 1:]
    out_json, files = argv[0], argv[1:]
    report = {"blender": bpy.app.version_string, "files": {}}
    worst = 0

    for path in files:
        ext = os.path.splitext(path)[1].lower()
        entry = {"path": path, "bytes": os.path.getsize(path) if os.path.exists(path) else -1}
        report["files"][path] = entry
        if not os.path.exists(path):
            entry.update(ok=False, error="missing")
            print("PROBE  %-28s MISSING" % os.path.basename(path))
            worst = max(worst, 1)
            continue
        if ext not in IMPORTERS:
            entry.update(ok=False, error="unsupported extension " + ext)
            print("PROBE  %-28s UNSUPPORTED %s" % (os.path.basename(path), ext))
            worst = max(worst, 1)
            continue

        reset()
        try:
            IMPORTERS[ext](path)
            entry.update(measure())
            entry["ok"] = True
        except Exception as e:
            entry.update(ok=False, error="%s: %s" % (type(e).__name__, e))
            worst = max(worst, 1)
            print("PROBE  %-28s FAIL %s" % (os.path.basename(path), entry["error"]))
            continue

        s = entry["size_m"]
        print("PROBE  %-28s %6d tri %4d vert %3d bone %3d clip  %6.2f x %6.2f x %6.2f m  %d mat %d tex" % (
            os.path.basename(path), entry["tris"], entry["verts"], entry["bones"],
            len(entry["actions"]), s[0], s[1], s[2], len(entry["materials"]), len(entry["images"])))
        if not entry["materials"]:
            print("NOTE   %-28s 没有材质（进引擎只会是白模，贴图要在 Blender 里指）" % os.path.basename(path))
        elif not entry["images"]:
            print("NOTE   %-28s 有材质但没有贴图（引擎里是纯色，Kenney 兵就是这样）" % os.path.basename(path))
        if entry["bones"] and not entry["actions"]:
            print("       ^ 注意：有骨骼但没有动画（检查动作文件是否漏了）")

    with open(out_json, "w", encoding="utf-8") as f:
        json.dump(report, f, ensure_ascii=False, indent=1)
    print("PROBE-DONE  %s  (%d files)" % (out_json, len(files)))
    sys.exit(worst)


main()
