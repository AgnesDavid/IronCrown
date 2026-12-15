# IronCrown / 地面细节贴图生成器（headless）
#
#   blender -b --factory-startup --python make_ground_detail.py -- <src.jpg/png> <out.png>
#
# 为什么不是直接拿 leaf.jpg 当地面贴图：那张图是**绿色**的，乘到沙地/泥地上会把它们染绿。
# 地面要的是"只加细节、不改色相"，所以先取亮度、再压到 0.72~1.04 的窄区间：
# 材质仍然是"每类地形一个基色 × 这张细节图"，看起来有纹理但颜色还是原来的。
import bpy, sys, os
import numpy as np

argv = sys.argv[sys.argv.index("--") + 1:]
src, out = argv[0], argv[1]

img = bpy.data.images.load(src, check_existing=False)
w, h = img.size
px = np.empty(w * h * 4, dtype=np.float32)
img.pixels.foreach_get(px)
px = px.reshape(-1, 4)

lum = 0.2126 * px[:, 0] + 0.7152 * px[:, 1] + 0.0722 * px[:, 2]
lo, hi = float(lum.min()), float(lum.max())
n = (lum - lo) / max(1e-6, hi - lo)
detail = 0.72 + 0.32 * n            # 平均约 0.88，最亮略高于 1

out_px = np.empty((w * h, 4), dtype=np.float32)
out_px[:, 0] = detail
out_px[:, 1] = detail
out_px[:, 2] = detail
out_px[:, 3] = 1.0

dst = bpy.data.images.new("ground_detail", width=w, height=h, alpha=False)
dst.pixels.foreach_set(out_px.reshape(-1))
dst.file_format = "PNG"
dst.filepath_raw = out
dst.save()
print("GROUNDDETAIL|%dx%d|src_lum=%.3f..%.3f|out=%.2f..%.2f|%s" % (
    w, h, lo, hi, 0.72, 0.72 + 0.32, out))
