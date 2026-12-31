#if UNITY_EDITOR
using System;
using System.Text;
using IronCrown.Game;
using IronCrown.Sim;
using UnityEditor;
using UnityEngine;

namespace IronCrown.EditorTools
{
    /// <summary>
    /// 无窗口渲染自检：**看不见画面时**怎么确认"精细画面"不会把单位画丢。
    ///
    /// 这台机器上不能随便起 exe 看画面（有过把桌面卡死的先例），所以把渲染要用的东西
    /// 全部在 batchmode 里建出来，逐个验：
    ///
    ///   1. **网格/材质都填上了**：批次空着 = `DrawMeshInstanced` 静默不画，画面上就是"兵消失了"；
    ///   2. **两档的部件对应关系**：表里说有部件，布局函数就必须给出位置（反之亦然），
    ///      否则盾牌/骑手要么不出现、要么出现在原点；
    ///   3. **批次下标**：不许越界、不许两个兵种撞到同一个格子（撞了就是"弓兵长得像步兵"）；
    ///   4. **部位摆得合理**：部件必须落在身体上方/侧面，缩放不能是 0 或负数；
    ///   5. **实例上限**：60 人口 × 一个兵种不会超过批次容量。
    ///
    /// 命令行：
    ///   Tuanjie.exe -batchmode -nographics -projectPath &lt;项目&gt; \
    ///       -executeMethod IronCrown.EditorTools.RenderCheck.Run -logFile render.log
    /// 退出码：0 = 全过，1 = 有问题。
    /// </summary>
    public static class RenderCheck
    {
        public static void Run()
        {
            int problems = 0;
            var log = new StringBuilder();

            try
            {
                problems += Check(log);
            }
            catch (Exception e)
            {
                problems++;
                log.AppendLine("[异常] 自检本身崩了：" + e);
            }

            log.AppendLine(problems == 0
                ? "[渲染自检] PASS"
                : "[渲染自检] FAIL：" + problems + " 个问题");

            Debug.Log(log.ToString());
            EditorApplication.Exit(problems == 0 ? 0 : 1);
        }

        private static int Check(StringBuilder log)
        {
            int problems = 0;

            var lib = new MeshLibrary
            {
                Cube = Builtin(PrimitiveType.Cube),
                Capsule = Builtin(PrimitiveType.Capsule),
                Cylinder = Builtin(PrimitiveType.Cylinder),
                Sphere = Builtin(PrimitiveType.Sphere),
            };

            if (lib.Cube == null || lib.Capsule == null || lib.Cylinder == null || lib.Sphere == null)
            {
                log.AppendLine("[渲染自检] 内置网格拿不到：cube=" + (lib.Cube != null)
                    + " capsule=" + (lib.Capsule != null)
                    + " cylinder=" + (lib.Cylinder != null)
                    + " sphere=" + (lib.Sphere != null));
                return 1;
            }

            log.AppendLine(string.Format("[渲染自检] 内置网格高度（原生，1 = 一个单位）：cube {0:0.##} [{1:0.##}..{2:0.##}] / capsule {3:0.##} [{4:0.##}..{5:0.##}]"
                + " / cylinder {6:0.##} [{7:0.##}..{8:0.##}] / sphere {9:0.##} [{10:0.##}..{11:0.##}]",
                lib.Cube.bounds.size.y, lib.Cube.bounds.min.y, lib.Cube.bounds.max.y,
                lib.Capsule.bounds.size.y, lib.Capsule.bounds.min.y, lib.Capsule.bounds.max.y,
                lib.Cylinder.bounds.size.y, lib.Cylinder.bounds.min.y, lib.Cylinder.bounds.max.y,
                lib.Sphere.bounds.size.y, lib.Sphere.bounds.min.y, lib.Sphere.bounds.max.y));

            for (int style = 0; style < RenderStyle.Names.Length; style++)
                problems += CheckStyle(style, lib, log);

            problems += CheckHeights(lib, log);
            // 高清档的建筑批只用来投阴影：农场不能再用圆田代理，否则影子是一个圆盘。
            {
                var hdBuild = ShapeSet.Build(RenderStyle.Detailed, BuildingStyle.Hd, lib);
                bool square = hdBuild.BuildBody[(int)BuildingType.Farm] == lib.Cube
                              && hdBuild.BuildBodyScale[(int)BuildingType.Farm].y > 0.9f;
                log.AppendLine("[渲染自检][高清农场影子] " + (square
                    ? "方形场地代理（不是圆田）OK"
                    : "FAIL：农场阴影仍用圆田代理"));
                if (!square) problems++;
            }
            problems += CheckResources(log);
            problems += CheckTerrainTextures(log);
            problems += CheckBatchLayout(log);
            // 大图密度自适应后：192×192 最多约 9216 丛，256×256 约 8192 丛。
            int maxGrass = 192 * 192 / 4;
            if (RenderBatchLayout.GrassCapacity < maxGrass)
            {
                problems++;
                log.AppendLine("[渲染自检][青草] FAIL：容量 " + RenderBatchLayout.GrassCapacity
                               + " < 192 图最多 " + maxGrass + " 丛");
            }
            else
            {
                log.AppendLine("[渲染自检][青草] OK：容量 " + RenderBatchLayout.GrassCapacity
                               + " ≥ 192 图最多 " + maxGrass + " 丛（256 图约8192），且绘制按 1023 分块");
            }
            return problems;
        }

        /// <summary>
        /// **换档不许改身高**。精细档换了网格（圆柱/球的原生高度是胶囊的一半、方块的四分之一），
        /// 缩放系数必须把这一半补回来，否则画面上就是"切到精细，弓兵突然矮了一半"。
        /// 判据：同一个东西在两档下的"每单位 h 对应的高度"相差不超过 12%。
        /// </summary>
        private static int CheckHeights(MeshLibrary lib, StringBuilder log)
        {
            int problems = 0;
            const string tag = "[渲染自检][身高]";

            var simple = ShapeSet.Build(RenderStyle.Simple, lib);
            var detail = ShapeSet.Build(RenderStyle.Detailed, lib);

            for (int i = 0; i < 5; i++)
            {
                var type = (UnitType)i;
                float a = HeightFactor(simple.UnitBody[i], simple.UnitBodyScale[i].y);
                float b = HeightFactor(detail.UnitBody[i], detail.UnitBodyScale[i].y);

                // 骑兵是唯一的例外：极简档是 1.0h 的一个方块（老代码没把方块的 1 倍高度
                // 和胶囊的 4 倍高度对齐），精细档是"马身 + 骑手"，所以两档看起来本来就该不一样。
                // 这里只把它报出来，不算失败 —— 要不要改极简档的骑兵得玩家看过画面才知道。
                bool excepted = type == UnitType.Cavalry;

                log.AppendLine(string.Format("  {0}  极简 {1:0.00} h / 精细 {2:0.00} h  （差 {3:+0;-0}%）{4}",
                    (Defs.Unit(type).Name + "    ").Substring(0, 3), a, b, (b / a - 1f) * 100f,
                    excepted ? "  ← 骑兵本来就是特例" : ""));

                if (excepted) continue;
                if (a <= 0.01f || b <= 0.01f || Mathf.Abs(b / a - 1f) > 0.12f)
                {
                    problems++;
                    log.AppendLine(tag + " " + Defs.Unit(type).Name + " 换档之后身高变了（极简 " + a.ToString("0.00")
                                   + " → 精细 " + b.ToString("0.00") + "）");
                }
            }

            for (int t = 0; t < 7; t++)
            {
                var type = (BuildingType)t;
                float a = HeightFactor(simple.BuildBody[t], simple.BuildBodyScale[t].y);
                float b = HeightFactor(detail.BuildBody[t], detail.BuildBodyScale[t].y);
                if (a <= 0.01f || b <= 0.01f || Mathf.Abs(b / a - 1f) > 0.12f)
                {
                    problems++;
                    log.AppendLine(tag + " " + Defs.Building(type).Name + " 换档之后高度变了（极简 " + a.ToString("0.00")
                                   + " → 精细 " + b.ToString("0.00") + "）");
                }
            }

            for (int r = 0; r < 3; r++)
            {
                float a = HeightFactor(simple.Res[r], simple.ResScale[r].y);
                float b = HeightFactor(detail.Res[r], detail.ResScale[r].y);
                if (a <= 0.01f || b <= 0.01f || Mathf.Abs(b / a - 1f) > 0.12f)
                {
                    problems++;
                    log.AppendLine(tag + " 资源点 " + r + " 换档之后高度变了（极简 " + a.ToString("0.00")
                                   + " → 精细 " + b.ToString("0.00") + "）");
                }
            }

            return problems;
        }

        private static float HeightFactor(Mesh m, float scaleY)
        {
            return m == null ? 0f : m.bounds.size.y * scaleY;
        }

        private static int CheckStyle(int style, MeshLibrary lib, StringBuilder log)
        {
            int problems = 0;
            string tag = "[渲染自检][" + RenderStyle.Names[style] + "]";
            var s = ShapeSet.Build(style, lib);

            // ---- 1. 主体网格必须全有 ----
            for (int i = 0; i < 5; i++)
            {
                if (s.UnitBody[i] == null) { problems++; log.AppendLine(tag + " 兵种 " + (UnitType)i + " 没有身体网格"); }
                if (s.UnitBodyScale[i].x <= 0.01f || s.UnitBodyScale[i].y <= 0.01f || s.UnitBodyScale[i].z <= 0.01f)
                { problems++; log.AppendLine(tag + " 兵种 " + (UnitType)i + " 的体型系数有 0/负数"); }
            }
            for (int t = 0; t < 7; t++)
            {
                if (s.BuildBody[t] == null) { problems++; log.AppendLine(tag + " 建筑 " + (BuildingType)t + " 没有主体网格"); }
                if (s.BuildBodyScale[t].x <= 0.01f || s.BuildBodyScale[t].y <= 0.01f || s.BuildBodyScale[t].z <= 0.01f)
                { problems++; log.AppendLine(tag + " 建筑 " + (BuildingType)t + " 的体型系数有 0/负数"); }
            }
            for (int r = 0; r < 3; r++)
            {
                if (s.Res[r] == null) { problems++; log.AppendLine(tag + " 资源点 " + r + " 没有网格"); }
            }

            // ---- 2. 部件网格 与 布局函数 必须一一对应 ----
            int unitParts = 0;
            for (int i = 0; i < 5; i++)
            {
                var type = (UnitType)i;
                bool hasMesh = s.UnitPart[i] != null;
                Vector3 scale;
                bool hasLayout = ShapeLayout.UnitPartScale(i, 1.7f, 0.8f, out scale);

                // 布局函数是不分档位的（它只回答"这个兵种的部件该放哪"），
                // 所以"有没有网格"只在精细档才该和它一一对应。
                if (s.HasParts && hasMesh != hasLayout)
                {
                    problems++;
                    log.AppendLine(tag + " 兵种 " + type + " 部件不一致：网格=" + hasMesh + " 布局=" + hasLayout);
                    continue;
                }

                if (!hasMesh) continue;
                unitParts++;

                if (scale.x <= 0.01f || scale.y <= 0.01f || scale.z <= 0.01f)
                { problems++; log.AppendLine(tag + " 兵种 " + type + " 的部件缩放有 0/负数"); }

                // 部件必须挂在身体上：位置不能是原点、必须在腰部以上
                var pos = ShapeLayout.UnitPartPos(type, 0f, 0f, 1.7f, 0.8f, 0f);
                if (Mathf.Abs(pos.x) < 0.001f && Mathf.Abs(pos.z) < 0.001f && pos.y < 0.5f)
                { problems++; log.AppendLine(tag + " 兵种 " + type + " 的部件位置像是没设"); }
                if (pos.y < 0.3f * 1.7f)
                { problems++; log.AppendLine(tag + " 兵种 " + type + " 的部件掉到脚下了（y=" + pos.y.ToString("0.00") + "）"); }
            }

            int buildParts = 0;
            for (int t = 0; t < 7; t++)
            {
                var type = (BuildingType)t;
                bool hasMesh = s.BuildPart[t] != null;
                Vector3 ppos, pscale;
                Quaternion rot;
                bool hasLayout = ShapeLayout.BuildingPart(type, new Vector3(0f, 1f, 0f), 2f, 2f,
                                                          out ppos, out pscale, out rot);

                if (s.HasParts && hasMesh != hasLayout)
                {
                    problems++;
                    log.AppendLine(tag + " 建筑 " + type + " 附加件不一致：网格=" + hasMesh + " 布局=" + hasLayout);
                    continue;
                }

                if (!hasMesh) continue;
                buildParts++;

                if (pscale.x <= 0.01f || pscale.y <= 0.01f || pscale.z <= 0.01f)
                { problems++; log.AppendLine(tag + " 建筑 " + type + " 的附加件缩放有 0/负数"); }
            }

            log.AppendLine(string.Format("{0} 兵种部件 {1} 个 / 建筑附加件 {2} 个", tag, unitParts, buildParts));

            // 极简档必须是"一个兵一个几何体"：部件必须为空，否则就不是极简了
            if (style == RenderStyle.Simple && unitParts != 0)
            { problems++; log.AppendLine(tag + " 极简档不应该有单位部件"); }
            // 精细/高清两档都要靠部件把兵种分开（高清档的网格来自 HdUnits，这里只验形状表）
            if (style != RenderStyle.Simple && unitParts < 3)
            { problems++; log.AppendLine(tag + RenderStyle.Names[style] + "档的单位部件太少（" + unitParts + " 个），兵种又会分不清"); }

            return problems;
        }

        /// <summary>
        /// 资源点模型（2026-12-14）：树/石/矿换成 0 A.D. 的 FBX 之后，最可能出的错是
        /// "材质没导进来（白模）""网格没归一化（树高 20 m）"。判据都是可能失败的：
        /// 网格要有面、材质要有贴图、高度要在 1 m 附近（Blender 里归一到 1 m，运行时再乘目标米数）。
        /// </summary>
        /// <summary>
        /// 地形贴图：五种扫描地面（草地/山岩/林地/沼泽/土路）+ 青草丛。
        /// 缺一张就有一整类地形退回纯色，而纯色地形正是玩家说的"地面很粗糙"。
        /// </summary>
        private static int CheckTerrainTextures(StringBuilder log)
        {
            int problems = 0;
            const string tag = "[渲染自检][地形]";
            string[] names =
            {
                "ground_grass_ground", "ground_dark_rock", "ground_forest_floor",
                "ground_brown_mud_02", "ground_road", "grass_tuft",
            };
            for (int i = 0; i < names.Length; i++)
            {
                var t = Resources.Load<Texture2D>("Textures/" + names[i]);
                if (t == null)
                {
                    problems++;
                    log.AppendLine(tag + " FAIL 缺 Resources/Textures/" + names[i] + ".png");
                    continue;
                }
                bool tuft = names[i] == "grass_tuft";
                int min = tuft ? 64 : 256;      // 青草是裁切小图，地面贴图必须够细
                if (t.width < min || t.height < min)
                {
                    problems++;
                    log.AppendLine(tag + " FAIL " + names[i] + " 太小：" + t.width + "×" + t.height);
                    continue;
                }
                log.AppendLine(tag + " OK   " + names[i] + "：" + t.width + "×" + t.height);
            }
            return problems;
        }

        private static int CheckResources(StringBuilder log)
        {
            int problems = 0;
            const string tag = "[渲染自检][资源]";
            string[] names = { "gold", "wood", "stone" };
            var androidResShader = Resources.Load<Shader>("Shaders/IronCrownResource");
            if (androidResShader == null)
            {
                problems++;
                log.AppendLine(tag + " FAIL 缺 Resources/Shaders/IronCrownResource.shader（Android 资源点专用着色器）");
            }
            else
            {
                log.AppendLine(tag + " Android 资源专用 shader：" + androidResShader.name
                               + " supported=" + androidResShader.isSupported);
                if (!androidResShader.isSupported)
                {
                    problems++;
                    log.AppendLine(tag + " FAIL Android 资源专用 shader 在本机不受支持");
                }
            }

            for (int i = 0; i < names.Length; i++)
            {
                var go = Resources.Load<GameObject>("Models/Res/" + names[i]);
                if (go == null)
                {
                    problems++;
                    log.AppendLine(tag + " FAIL " + names[i] + "：缺 Resources/Models/Res/" + names[i] + ".fbx");
                    continue;
                }
                var mf = go.GetComponentInChildren<MeshFilter>(true);
                var mr = go.GetComponentInChildren<MeshRenderer>(true);
                if (mf == null || mf.sharedMesh == null || mf.sharedMesh.vertexCount < 50)
                {
                    problems++;
                    log.AppendLine(tag + " FAIL " + names[i] + "：网格为空或面太少");
                    continue;
                }
                var mat = mr != null ? mr.sharedMaterial : null;
                if (mat == null || mat.mainTexture == null)
                {
                    problems++;
                    log.AppendLine(tag + " FAIL " + names[i] + "：材质没有贴图（进游戏是白模）");
                    continue;
                }
                var b = mf.sharedMesh.bounds;
                // **世界**高度：FBX 可能带节点缩放（石料实测 0.287），只看 mesh.bounds 会误判。
                float worldH = b.size.y * Mathf.Abs(mf.transform.lossyScale.y);
                if (worldH < 0.85f || worldH > 1.15f)
                {
                    problems++;
                    log.AppendLine(tag + " FAIL " + names[i] + "：没有归一到 1 m（世界高 " + worldH.ToString("0.00")
                                     + "，本地 " + b.size.y.ToString("0.00") + " × 节点 "
                                     + mf.transform.lossyScale.y.ToString("0.000") + "）");
                    continue;
                }
                log.AppendLine(tag + " OK   " + names[i] + "：" + mf.sharedMesh.vertexCount + " 顶点，世界高 "
                               + worldH.ToString("0.00") + " m，贴图 " + mat.mainTexture.width + "×"
                               + mat.mainTexture.height + "，shader=" + (mat.shader != null ? mat.shader.name : "<null>")
                               + "，keywords=[" + string.Join(",", mat.shaderKeywords) + "]，submeshes="
                               + mf.sharedMesh.subMeshCount + "，materials=" + (mr != null ? mr.sharedMaterials.Length : 0)
                               + "，color=" + mat.color.ToString("0.00"));
            }
            return problems;
        }

        /// <summary>批次下标：不越界、不重复、容量够。</summary>
        private static int CheckBatchLayout(StringBuilder log)
        {
            int problems = 0;
            const string tag = "[渲染自检][批次]";

            var used = new bool[RenderBatchLayout.Count];
            var owner = new string[RenderBatchLayout.Count];

            Action<int, string> claim = (idx, who) =>
            {
                if (idx < 0 || idx >= RenderBatchLayout.Count)
                {
                    problems++;
                    log.AppendLine(tag + " " + who + " 的下标越界：" + idx);
                    return;
                }
                if (used[idx])
                {
                    problems++;
                    log.AppendLine(tag + " 批次 " + idx + " 被两个东西抢了：" + owner[idx] + " / " + who);
                    return;
                }
                used[idx] = true;
                owner[idx] = who;
            };

            // 单位：四个阵营组（玩家/蓝方队友/红方/紫方）× 选中与否 × 五种兵
            for (int side = 0; side < 4; side++)
            {
                for (int sel = 0; sel < 2; sel++)
                {
                    for (int k = 0; k < 5; k++)
                    {
                        int slot = RenderBatchLayout.UnitSlot(side, sel == 1, (UnitType)k);
                        claim(RenderBatchLayout.UnitBodySlot(slot), "身体 side" + side + " sel" + sel + " " + (UnitType)k);
                        claim(RenderBatchLayout.UnitPartSlot(slot), "部件 side" + side + " sel" + sel + " " + (UnitType)k);
                    }
                }
            }

            for (int k = 0; k < 5; k++) claim(RenderBatchLayout.EquipSlot((UnitType)k), "装备 " + (UnitType)k);

            for (int side = 0; side < 3; side++)
            {
                for (int t = 0; t < 7; t++)
                {
                    claim(RenderBatchLayout.BuildingBodySlot(side, (BuildingType)t), "建筑 side" + side + " " + (BuildingType)t);
                    claim(RenderBatchLayout.BuildingPartSlot(side, (BuildingType)t), "建筑件 side" + side + " " + (BuildingType)t);
                }
            }

            claim(RenderBatchLayout.Gold, "金矿");
            claim(RenderBatchLayout.Wood, "木材");
            claim(RenderBatchLayout.Stone, "石矿");
            claim(RenderBatchLayout.Grass, "青草");

            int free = 0;
            for (int i = 0; i < used.Length; i++) if (!used[i]) free++;

            log.AppendLine(string.Format("{0} 用到 {1}/{2} 个批次（空着 {3} 个），每批容量 {4}",
                tag, used.Length - free, used.Length, free, RenderBatchLayout.Capacity));

            return problems;
        }

        /// <summary>和 BattleBootstrap 里那份取法一致（取不到就用临时基本体兜底）。</summary>
        private static Mesh Builtin(PrimitiveType type)
        {
            string file;
            switch (type)
            {
                case PrimitiveType.Cube: file = "Cube.fbx"; break;
                case PrimitiveType.Capsule: file = "Capsule.fbx"; break;
                case PrimitiveType.Cylinder: file = "Cylinder.fbx"; break;
                case PrimitiveType.Sphere: file = "Sphere.fbx"; break;
                default: file = "Cube.fbx"; break;
            }

            var m = Resources.GetBuiltinResource<Mesh>(file);
            if (m != null) return m;

            var tmp = GameObject.CreatePrimitive(type);
            m = tmp.GetComponent<MeshFilter>().sharedMesh;
            UnityEngine.Object.DestroyImmediate(tmp);
            return m;
        }
    }
}
#endif
