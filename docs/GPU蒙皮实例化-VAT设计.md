# GPU 蒙皮实例化 / VAT 设计（2026-12-18）

> 现状：近景高清仍然每兵一个 `SkinnedMeshRenderer` + `Animator`，远景区已走
> `DrawMeshInstanced` 批次（距离 LOD，0.9.0.100）。本文是把它改成 GPU 蒙皮/VAT 的
> 落地设计；**尚未实现**，不要把本文件当成已完成。

## 1. 资产实测（HdUnitCheck 诊断输出）

| 兵种 | SkinnedMeshRenderer | 网格顶点 | 骨骼 | 材质 | Animator |
|---|---:|---:|---:|---:|---:|
| 农民 | 1 | 811 | 102 | 2 | 1 |
| 步兵 | 1 | 1286 | 102 | 5 | 1 |
| 弓兵 | 1 | 1195 | 102 | 6 | 1 |
| 长枪兵 | 1 | 1017 | 102 | 4 | 1 |
| 骑兵 | 2 | 2304 | 188 | 6 | 2 |

控制器状态包含 Idle / Walk / Run / Attack / Gather（骑兵拆成 horse/rider 两个控制器）。
只有 5 个兵种，网格规模很小，适合烘焙成 VAT；难点不在顶点数量，而在**多材质、队伍色、
动画状态机、骑兵双骨架和阴影接收**。

## 2. 数据方案

1. **烘焙**：对每个兵种、每个 SkinnedMeshRenderer，枚举控制器里的 clip；用
   `AnimationClip.SampleAnimation` 采样每帧，`SkinnedMeshRenderer.BakeMesh` 取顶点位置。
   位置写入 `Texture2D`（RGBAFloat 或 RGBAHalf），横轴=顶点索引，纵轴=帧，Point 采样。
   一个兵种一份纹理；骑兵 horse/rider 各一份。帧率先按 12~15fps，运行时两帧插值。
2. **静态网格**：原 `sharedMesh` 保留作索引/顶点属性源；渲染时只读 UV/法线/顶点 ID，
   位置由纹理替换。法线暂不烘焙（先保留绑定姿态法线，接受近景轻微光照偏差），
   后续再把法线写入第二张纹理。
3. **队伍色**：现有 `HdUnits.IsCloth` 规则只染布料。VAT 材质按子网格生成：
   布料子网格用每实例 `_Color`（team tint），非布料子网格用白色；每个子网格单独
   `DrawMeshInstanced`，避免整身染色。
4. **材质**：从原 0 A.D. 材质克隆出 VAT shader 材质，保留主贴图/基础色；
   自定义 shader 做简单方向光+环境光，近似原 PBR；阴影接收可先用
   `receiveShadows` false，后续补 shadow receiver。

## 3. 每实例数据（关键）

不能用“每帧/每状态一个 draw”，否则多材质×状态×帧会把 draw call 打回去。
建议用 `Graphics.DrawMeshInstanced` 的 MaterialPropertyBlock 数组：

- `UNITY_INSTANCING_BUFFER` 中声明每实例 `_Anim` (Vector4) 和 `_Color`；
- `_Anim` 记录 `(clipBaseFrame, frame, blend, 1)`，shader 在顶点阶段采样两帧并插值；
- 每批每次提交矩阵、帧数据、队伍色；每个材质/子网格一批，最多 1023 实例。
- Unity 官方 API 说明：DrawMeshInstanced 的 per-instance arrays 通过
  MaterialPropertyBlock `SetVectorArray/SetFloatArray/SetMatrixArray` 提供：
  <https://docs.unity3d.com/2021.2/Documentation/ScriptReference/Graphics.DrawMeshInstanced.html>。

## 4. 状态映射

HdUnits 现有逻辑可以直接提供状态：

- `Dead` → 死亡片段（目前倒地主要是程序化旋转，VAT 需烘焙 death 或让尸体继续走批次）；
- `Attacking` → Attack（带 attack 保持时间）；
- `Gathering` → Gather；
- 移动/返回 → Run，或按 HdUnits 的 speed 选择 Walk（农民走路、其它跑）；
- 默认 → Idle。

动画速度乘以 `HdUnits.GaitPlayback` 的参考速度比例，保持脚不打滑。
需要为每个 clip 记录时长；状态机尽量只做硬切（现有控制器本来就是硬切），
避免额外的混合复杂度。

## 5. 与距离 LOD / 阴影 / 内存的关系

- 近景：VAT 实例化（仍保留真正 HD 网格与动画）；
- 远景：现有批次低模；
- 影子：继续使用当前低模 `ShadowsOnly` 代理（不再改）；
- 池：VAT 只保留**数据纹理/静态网格**，不再每兵一个 Animator/SkinnedMeshRenderer；
  可以直接去掉 400 个 HD GameObject 池，内存大头自然消失。

## 6. 实施顺序（建议）

1. Editor 启动时烘焙 5 类 VAT 纹理，输出尺寸/内存/帧数日志；先不接正式渲染。
2. 写一个 standalone VAT shader + 用 200 个静态实例验证位置/UV/颜色；
3. 接 `HdUnits` 的可见单位列表（先只替换农民，保留旧 HdUnits 作为回退）；
4. 逐类替换 5 个兵种；对比 `HdUnitCheck` 的画面与 `[渲染统计]` FPS；
5. 骑兵双骨架、死亡/攻击/采集状态、队伍色、阴影接收；
6. 最后移除 `HdUnits` 的 per-unit prefab 池（或保留一个 fallback 档）。

风险：自定义 shader 光照与 PBR 的差异、布料染色、骑兵双骨架同步、旧 HdUnits
在外观档/地图编辑器里的回退；必须每一步都在真实画面里 A/B，不能只靠批处理。
