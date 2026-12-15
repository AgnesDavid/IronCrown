# Blender 资产流水线（2026-12-13）

> 为什么有这页：模型一直是"改完看不见"，只能靠人开游戏看 —— 而开 exe 有把桌面卡死的先例。
> Blender 在这里不是用来"画美术"的，而是当**量具 + 相机 + 转换器**：无窗口导入 fbx/glb/dae，
> 量面数/骨骼/贴图/尺寸，渲染一张对比图。一次 2~15 秒，不开窗口、不建 D3D 设备。

## 1. 装在哪、怎么调

| 项 | 值 |
|---|---|
| Blender | `D:\Blender\blender-4.5.17-windows-x64\blender.exe`（4.5.17 LTS，实测 `-b` 可用） |
| 脚本 | `Tools\Blender\probe.py`（体检）、`preview.py`（出图）、`make_wall.py`（生成墙节） |
| 入口 | `Tools\Blender\check.ps1`（纯 ASCII，PowerShell 5.1 可跑） |
| 输出 | `Build\preview\`（`Build\` 是 gitignore 的，不会进仓库） |

```powershell
# 体检：面数 / 顶点 / 骨骼 / 动画段 / 材质 / 贴图 / 包围盒 -> JSON + 控制台表
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\Blender\check.ps1 -Mode stats `
  -Path "Assets\Art\Samples\KayKitAdventurers\knight.glb"

# 出图：统一缩放到 -Height，按 -Columns 排网格（配 -Elevation 俯视，避免互相挡）
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\Blender\check.ps1 -Mode sheet `
  -Out Build\preview\units.png -Height 1.75 -Azimuth 25 -Spacing 1.0 -Columns 4 -Elevation 20 `
  -Path "Assets\Resources\Models\Units\soldier.fbx;Assets\Art\UnitsHD\soldier_idle.fbx" `
  -Label "kenney;mixamo"
```

参数：

| 参数 | 作用 |
|---|---|
| `-Mode stats\|sheet` | 量数据 / 出图 |
| `-Path "a;b"` | 分号分隔（`powershell -File` 会把逗号列表并成一个字符串）；直接跑脚本时也可以用数组 |
| `-Height` | 出图时每个模型缩放到的高度（米） |
| `-Columns` / `-Spacing` / `-Elevation` / `-Azimuth` | 网格列数 / 间距 / 俯角 / 绕 Z 角 |
| `-Tint "r,g,b"` | **只染名字里带 team 的材质**（队伍色 A/B：`1,1,1` = 原色，`-` = 不染） |
| `-Label "A;B"` | 图里的标签，**必须是 ASCII**（Blender 默认字体没有中文） |
| `-Blender` | 显式指定 blender.exe（默认按 `$env:BLENDER_EXE` → `D:\Blender\*\` → Program Files 找） |

## 2. 实测（2026-12-13，本机）

| 任务 | 耗时 | 输出 |
|---|---|---|
| 5 个模型体检 | **2 s** | 一张表 + `stats.json` |
| 4 个单位出图（1100×620，Cycles CPU 40 spp） | **6 s** | `units.png` |
| 28 栋建筑出图（1600×900，32 spp） | **14 s** | `finger_grid.png` |
| 生成 1×1×2 m 墙节 + 导出 FBX | **2 s** | `wall_tile.fbx`（228 面，内嵌贴图） |

对照：引擎批处理一次 9~11 s，而且量不出"哪个模型面数多少、贴图丢没丢"。

## 3. 踩过的坑（都是实测）

| 现象 | 原因 | 处理 |
|---|---|---|
| 出图里模型糊成一片、相机贴脸 | 导入后 mesh 常挂在 **empty** 下面，只收 top-level 会量到 0 | `preview.py` 用 `meshes_in()` 递归收 |
| 参数错位、`could not convert string to float: 'D:...'` | PowerShell 5.1 会把**空字符串参数丢掉** | 空值统一传 `-`（脚本里再转回空） |
| 28 栋建筑挤成一条线、小得看不清 | 网格列宽用了"全局最宽"，被一个 19 m 的野果丛撑爆 | 改成**每列自己的最宽** |
| 后排模型被前排挡住 | 单行 + 低俯角 | 用 `-Columns 5 -Elevation 45` 排成 5×6 |
| 中文文件名在图里变成方块 | Blender 默认字体没有 CJK | `-Label` 传英文名 |
| FBX 导入团结后"躺倒"（2 m 高的墙变成 0.5 的比例） | Blender 默认靠根节点旋转做 Z-up→Y-up，团结又转一次 | 导出加 `bake_space_transform=True` |
| `blender -b` 报 `Extensions: writing cache failed` | sandbox 不让写 `AppData\Roaming\Blender Foundation\...` | 无害，忽略 |

## 4. 它不能做什么

- **不能从零捏 AAA 角色**。这里的价值是"量、修、减面、烘、转格式、出预览"，不是无中生有。
- **渲染结果 ≠ 游戏内观感**：Blender 里是 Cycles + AgX，游戏里是 Built-in 管线 + 自己的光照。
  两边的差距靠"引擎自检 + 人看一眼"补，别拿预览图当验收。
- 预览图的尺寸是**归一化后**的（统一高度或统一底面），不代表游戏里的真实大小；
  真实大小看 `HdBuildingCheck` 的表。
