#if UNITY_EDITOR
using System;
using System.IO;
using IronCrown.Game;
using IronCrown.Sim;
using UnityEditor;
using UnityEngine;

namespace IronCrown.EditorTools
{
    /// <summary>
    /// 启动链自检（2026-12-04 加）。盯的是两件"玩家一上手就会撞上、但编辑器里看不出来"的事：
    ///
    ///   1. **换地图尺寸不崩**：开局世界固定 96×96，点「开始游戏」会按设置重建（64/96/128 或自定义图）。
    ///      以前 FogOfWar 只换 world 不换贴图，选 128 就 IndexOutOfRangeException，
    ///      异常把按钮回调打断 → 启动页永远关不掉 → 玩家看到的是"点了没反应"。
    ///   2. **音乐 PCM 缓存能原样读回来**：缓存写坏了不能崩，只能退回现场合成。
    ///
    /// 命令行（不开窗口、不建 D3D 设备）：
    ///   Tuanjie.exe -batchmode -nographics -projectPath &lt;项目&gt; \
    ///       -executeMethod IronCrown.EditorTools.StartupCheck.Run -logFile start.log
    /// 退出码：0 = 全过，1 = 有问题。**不要加 -quit**（方法自己 Exit）。
    /// </summary>
    public static class StartupCheck
    {
        private static int _fail;

        public static void Run()
        {
            _fail = 0;

            CheckFogResize();
            CheckPcmCache();
            CheckRealCache();
            CheckBuildingModels();
            CheckUnitModels();

            Debug.Log(_fail == 0
                ? "[启动自检] PASS：迷雾换图 / PCM 缓存都正常"
                : "[启动自检] FAIL：共 " + _fail + " 项");
            EditorApplication.Exit(_fail == 0 ? 0 : 1);
        }

        /// <summary>
        /// 只做一件事：把真实的四条分轨合成出来写进缓存，等价于"第一次启动游戏"。
        /// 之后跑 <see cref="Run"/> 的 <see cref="CheckRealCache"/> 就能校验真实数据，
        /// 不用为了验证缓存去启动 exe（2026-12-05：启动 GUI 必须先问用户）。
        /// </summary>
        public static void FillCache()
        {
            try
            {
                var data = new float[BgmSynth.LayerCount][];
                var watch = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < data.Length; i++) data[i] = BgmSynth.Render(i);

                bool ok = BgmPcmCache.TrySave(BgmPcmCache.DefaultPath, data);
                long size = 0;
                try { size = new FileInfo(BgmPcmCache.DefaultPath).Length; } catch { }

                var back = ok ? BgmPcmCache.TryLoad(BgmPcmCache.DefaultPath) : null;
                bool good = back != null && back.Length == data.Length;
                if (good)
                {
                    for (int i = 0; i < data.Length && good; i++)
                        good = back[i] != null && back[i].Length == data[i].Length;
                }

                Debug.Log(string.Format("[启动自检] 缓存预生成：合成 {0} ms，写入 {1}（{2:N0} 字节），读回 {3}",
                    watch.ElapsedMilliseconds, ok, size, good ? "一致" : "不一致"));
                EditorApplication.Exit(ok && good ? 0 : 1);
            }
            catch (Exception e)
            {
                Debug.LogError("[启动自检] 缓存预生成失败：" + e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// 建筑模型：七种建筑都要能由 Kenney 模块拼出一个网格，而且归一化到单位立方体
        /// （渲染时按 (Size, 高度, Size) 再缩放，归一化错了建筑会突然变大/变小）。
        /// </summary>
        private static void CheckBuildingModels()
        {
            int ok = 0;
            for (int i = 0; i < 7; i++)
            {
                var type = (BuildingType)i;
                var m = BuildingModels.Get(type);
                if (m == null)
                {
                    _fail++;
                    Debug.LogError("[启动自检] FAIL 建筑模型拼不出来：" + Defs.Building(type).Name
                                   + "（检查 Resources/Models/Town 下的 FBX 是否可读）");
                    continue;
                }

                var b = m.bounds;
                bool unit = Mathf.Abs(b.size.x - 1f) < 0.05f
                            && Mathf.Abs(b.size.y - 1f) < 0.05f
                            && Mathf.Abs(b.size.z - 1f) < 0.05f;

                if (!unit || m.vertexCount < 12)
                {
                    _fail++;
                    Debug.LogError("[启动自检] FAIL " + Defs.Building(type).Name + " 网格不对："
                                   + "顶点 " + m.vertexCount + "，包围盒 " + b.size.ToString("F2"));
                    continue;
                }

                ok++;
                Debug.Log("[启动自检] OK   " + Defs.Building(type).Name + " 模型：顶点 "
                          + m.vertexCount + "，包围盒 " + b.size.ToString("F2"));
            }
            Check(ok == 7, "七种建筑都能拼出模型（" + ok + "/7）");

            // "加固石砌"档：同一套零件 + 垛口/角柱，必须也能拼出来、也必须归一化成 1.00³
            int fort = 0;
            for (int i = 0; i < 7; i++)
            {
                var type = (BuildingType)i;
                var fm = BuildingModels.Get(type, true);
                if (fm == null)
                {
                    _fail++;
                    Debug.LogError("[启动自检] FAIL 加固石砌拼不出来：" + Defs.Building(type).Name);
                    continue;
                }

                var fb = fm.bounds;
                bool funit = Mathf.Abs(fb.size.x - 1f) < 0.05f
                             && Mathf.Abs(fb.size.y - 1f) < 0.05f
                             && Mathf.Abs(fb.size.z - 1f) < 0.05f;
                if (!funit)
                {
                    _fail++;
                    Debug.LogError("[启动自检] FAIL 加固石砌 " + Defs.Building(type).Name
                                   + " 包围盒 " + fb.size.ToString("F2"));
                    continue;
                }
                fort++;
            }
            Check(fort == 7, "七种建筑的「加固石砌」档都能拼出来（" + fort + "/7）");

            // 材质必须开实例化：漏了这一句，DrawMeshInstanced 每帧抛异常，
            // 表现就是"选了低多边形模型，建筑全都不见了"（2026-12-10 线上踩到）。
            var sh = Shader.Find("Standard");
            if (sh != null)
            {
                var mat = BuildingModels.CreateMaterial(sh, Color.white);
                Check(mat != null && mat.enableInstancing, "模型材质开了实例化（DrawMeshInstanced 的硬性条件）");
                if (mat != null) UnityEngine.Object.DestroyImmediate(mat);
            }
            else
            {
                Debug.Log("[启动自检] 跳过材质实例化检查：batchmode 下 Shader.Find(\"Standard\") 为空");
            }
        }

        /// <summary>
        /// 兵种模型：五个兵种都要能加载出人物网格，归一化成单位立方体，且材质能实例化。
        /// </summary>
        private static void CheckUnitModels()
        {
            int ok = 0;
            for (int i = 0; i < 5; i++)
            {
                var type = (UnitType)i;
                var m = UnitModels.Get(type);
                if (m == null)
                {
                    _fail++;
                    Debug.LogError("[启动自检] FAIL 兵种模型加载不出来：" + Defs.Unit(type).Name);
                    continue;
                }

                var b = m.bounds;
                bool unit = Mathf.Abs(b.size.x - 1f) < 0.05f
                            && Mathf.Abs(b.size.y - 1f) < 0.05f
                            && Mathf.Abs(b.size.z - 1f) < 0.05f;
                var tex = UnitModels.TextureOf(type);
                if (!unit || tex == null || m.vertexCount < 12)
                {
                    _fail++;
                    Debug.LogError("[启动自检] FAIL " + Defs.Unit(type).Name + " 模型/贴图不对："
                                   + "顶点 " + m.vertexCount + "，包围盒 " + b.size.ToString("F2")
                                   + "，贴图 " + (tex != null ? tex.name : "<null>"));
                    continue;
                }

                ok++;
                Debug.Log("[启动自检] OK   " + Defs.Unit(type).Name + " 模型：顶点 " + m.vertexCount
                          + "，贴图 " + tex.name + "，包围盒 " + b.size.ToString("F2"));
            }
            Check(ok == 5, "五个兵种都有模型（" + ok + "/5）");

            var sh = Shader.Find("Standard");
            if (sh != null)
            {
                var mat = UnitModels.CreateMaterial(sh, UnitType.Soldier, Color.white);
                Check(mat != null && mat.enableInstancing, "兵种模型材质开了实例化");
                if (mat != null) UnityEngine.Object.DestroyImmediate(mat);
            }
        }

        /// <summary>
        /// 把网格从上往下拍成一张 ASCII 俯视图（只取低于 55% 高度的三角形 —— 屋顶/尖顶不算）。
        /// 拼配方的错误在数值上只有一个包围盒，看不出"墙跑到中间去了"；
        /// 农场十字架那次就是缺这一张图（2026-12-11）。
        /// </summary>
        private static void DumpTopView(string name, Mesh m)
        {
            const int N = 20;
            var v = m.vertices;
            var tri = m.triangles;
            var b = m.bounds;
            float yMax = b.min.y + b.size.y * 0.55f;

            var sb = new System.Text.StringBuilder();
            sb.Append("[俯视] ").Append(name).AppendLine();
            for (int gz = N - 1; gz >= 0; gz--)
            {
                sb.Append("       ");
                for (int gx = 0; gx < N; gx++)
                {
                    float x = b.min.x + (gx + 0.5f) * b.size.x / N;
                    float z = b.min.z + (gz + 0.5f) * b.size.z / N;

                    bool hit = false;
                    for (int k = 0; k + 2 < tri.Length && !hit; k += 3)
                    {
                        Vector3 a = v[tri[k]], c = v[tri[k + 1]], d = v[tri[k + 2]];
                        if ((a.y + c.y + d.y) / 3f > yMax) continue;

                        // 竖直的面投影到 XZ 会退化成一条线：这种三角形必须跳过，
                        // 否则"点在三角形内"的判定对任何点都成立（第一版俯视图全黑就是这么来的）
                        float area = (c.x - a.x) * (d.z - a.z) - (d.x - a.x) * (c.z - a.z);
                        if (Mathf.Abs(area) < 1e-5f) continue;

                        hit = InTri(x, z, a.x, a.z, c.x, c.z, d.x, d.z);
                    }
                    sb.Append(hit ? '#' : '.');
                }
                sb.AppendLine();
            }
            Debug.Log(sb.ToString());
        }

        private static bool InTri(float px, float pz, float ax, float az, float bx, float bz, float cx, float cz)
        {
            float d1 = (px - bx) * (az - bz) - (ax - bx) * (pz - bz);
            float d2 = (px - cx) * (bz - cz) - (bx - cx) * (pz - cz);
            float d3 = (px - ax) * (cz - az) - (cx - ax) * (pz - az);
            bool neg = d1 < 0f || d2 < 0f || d3 < 0f;
            bool pos = d1 > 0f || d2 > 0f || d3 > 0f;
            return !(neg && pos);
        }

        private static void Check(bool ok, string what)
        {
            if (ok)
            {
                Debug.Log("[启动自检] OK   " + what);
                return;
            }
            _fail++;
            Debug.LogError("[启动自检] FAIL " + what);
        }

        // ---------------- 1. 迷雾换图 ----------------

        private static void CheckFogResize()
        {
            GameObject go = null;
            try
            {
                go = new GameObject("StartupCheck.Fog");
                var fog = go.AddComponent<FogOfWar>();

                // 开局：和 BattleBootstrap.mapSize 一样是 96
                fog.Init(World.CreateDefault(96));
                Check(fog.TextureSize == 96, "迷雾初始尺寸 96（实际 " + fog.TextureSize + "）");

                // 点开始：设置里选了 128（这台机器上 MapSize=2 就是它）
                fog.Rebind(World.CreateDefault(128));
                Check(fog.TextureSize == 128, "重绑到 128×128 后贴图跟着换（实际 " + fog.TextureSize + "）");
                if (fog.QuadExtent > 0f)
                    Check(Mathf.Approximately(fog.QuadExtent, 128f), "迷雾平面也跟着放大到 128（实际 " + fog.QuadExtent + "）");
                else
                    Debug.Log("[启动自检] 跳过平面尺寸：没有 IronCrown/Fog 着色器（batchmode 下正常）");

                // 再换回 64：既验证缩小不报错，也验证旧像素没有被当成新图
                fog.Rebind(World.CreateDefault(64));
                Check(fog.TextureSize == 64, "再重绑到 64×64 也正常（实际 " + fog.TextureSize + "）");
                if (fog.QuadExtent > 0f)
                    Check(Mathf.Approximately(fog.QuadExtent, 64f), "迷雾平面缩回 64（实际 " + fog.QuadExtent + "）");
            }
            catch (Exception e)
            {
                _fail++;
                Debug.LogError("[启动自检] FAIL 迷雾换图抛异常：" + e);
            }
            finally
            {
                if (go != null) UnityEngine.Object.DestroyImmediate(go);
            }
        }

        // ---------------- 2. PCM 缓存往返 ----------------

        private static void CheckPcmCache()
        {
            string path = Path.Combine(Path.GetTempPath(), "ironcrown_bgmcache_" + Guid.NewGuid().ToString("N") + ".pcm");
            try
            {
                const int n = 1200;
                var data = new float[BgmSynth.LayerCount][];
                for (int i = 0; i < data.Length; i++)
                {
                    data[i] = new float[n];
                    for (int k = 0; k < n; k++)
                        data[i][k] = Mathf.Sin(2f * Mathf.PI * (k / 32f) * (i + 1)) * 0.7f;
                }

                Check(BgmPcmCache.TrySave(path, data), "PCM 缓存写入");

                var back = BgmPcmCache.TryLoad(path);
                Check(back != null, "PCM 缓存读回");
                if (back != null)
                {
                    Check(back.Length == data.Length, "缓存层数一致（" + back.Length + " / " + data.Length + "）");
                    float worst = 0f;
                    for (int i = 0; i < back.Length && i < data.Length; i++)
                    {
                        if (back[i] == null || back[i].Length != n) { worst = 9f; break; }
                        for (int k = 0; k < n; k++)
                            worst = Mathf.Max(worst, Mathf.Abs(back[i][k] - data[i][k]));
                    }
                    // 16 位量化：误差上限 1/65534 ≈ 1.5e-5，留到 1e-4 足够
                    Check(worst < 1e-4f, "缓存内容一致（最大误差 " + worst.ToString("E2") + "）");
                }

                // 坏文件必须被拒，而不是让游戏读出噪声
                var junk = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };
                File.WriteAllBytes(path, junk);
                Check(BgmPcmCache.TryLoad(path) == null, "坏缓存被拒绝（不崩、退回合成）");
            }
            catch (Exception e)
            {
                _fail++;
                Debug.LogError("[启动自检] FAIL PCM 缓存自检抛异常：" + e);
            }
            finally
            {
                try { if (File.Exists(path)) File.Delete(path); } catch { }
            }
        }

        // ---------------- 3. 真缓存（跑过一次游戏之后才有） ----------------

        private static void CheckRealCache()
        {
            string path = BgmPcmCache.DefaultPath;
            if (!File.Exists(path))
            {
                Debug.Log("[启动自检] 跳过真缓存：还没生成过 " + path);
                return;
            }

            var data = BgmPcmCache.TryLoad(path);
            Check(data != null, "真缓存能读（" + path + "）");
            if (data == null) return;

            Check(data.Length == BgmSynth.LayerCount,
                "真缓存分轨数 " + data.Length + " / " + BgmSynth.LayerCount);
            for (int i = 0; i < data.Length; i++)
            {
                Check(data[i] != null && data[i].Length == BgmSynth.SampleCount,
                    "真缓存第 " + i + " 条长度 " + (data[i] == null ? -1 : data[i].Length) + " / " + BgmSynth.SampleCount);
            }
        }

        // ---------------- 4. 零件尺寸探针（改配方前先量一遍） ----------------

        /// <summary>
        /// 把 Resources/Models/Town 下每个零件的**原始**包围盒、顶点数打出来，
        /// 外加七种建筑合并后的包围盒。拼配方时"墙段厚度轴是 +X、长度轴是 Z"这种约定
        /// 只能靠实测确认 —— 农场栅栏穿到田里那次（2026-12-11），就是因为懒了一手没量。
        ///
        /// 用法：
        ///   Tuanjie.exe -batchmode -nographics -projectPath &lt;项目&gt; \
        ///       -executeMethod IronCrown.EditorTools.StartupCheck.DumpParts -logFile parts.log
        /// </summary>
        public static void DumpParts()
        {
            var guids = AssetDatabase.FindAssets("t:GameObject", new[] { "Assets/Resources/Models/Town" });
            Debug.Log("[零件] 共 " + guids.Length + " 个资源");
            foreach (var g in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(g);
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var mf = go != null ? go.GetComponentInChildren<MeshFilter>() : null;
                var mesh = mf != null ? mf.sharedMesh : null;
                if (mesh == null)
                {
                    Debug.LogWarning("[零件] 读不到网格：" + path);
                    continue;
                }

                var b = mesh.bounds;
                Debug.Log(string.Format("[零件] {0,-26} 顶点 {1,5}  尺寸 ({2:0.00}, {3:0.00}, {4:0.00})  中心 ({5:0.00}, {6:0.00}, {7:0.00})",
                    System.IO.Path.GetFileNameWithoutExtension(path), mesh.vertexCount,
                    b.size.x, b.size.y, b.size.z, b.center.x, b.center.y, b.center.z));
            }

            for (int i = 0; i < 7; i++)
            {
                var type = (BuildingType)i;
                var m = BuildingModels.Get(type);
                if (m == null) { Debug.Log("[零件] " + type + " 合并失败"); continue; }
                var b = m.bounds;

                // 中心区检测：正常建筑是"墙在四周、中间是空的"。
                // 如果这个数很大，说明墙/栅栏落到了正中间（农场十字架就是这么发现的）。
                int center = 0, centerLow = 0;
                var v = m.vertices;
                var tri = m.triangles;
                for (int k = 0; k + 2 < tri.Length; k += 3)
                {
                    Vector3 c = (v[tri[k]] + v[tri[k + 1]] + v[tri[k + 2]]) / 3f;
                    if (Mathf.Abs(c.x) > b.size.x * 0.2f || Mathf.Abs(c.z) > b.size.z * 0.2f) continue;
                    center++;
                    if (c.y < b.size.y * 0.55f) centerLow++;
                }

                Debug.Log(string.Format("[零件] 合并 {0,-10} 顶点 {1,5}  尺寸 ({2:0.00}, {3:0.00}, {4:0.00})  中心区三角 {5}/{6}（下半 {7}）",
                    type, m.vertexCount, b.size.x, b.size.y, b.size.z, center, tri.Length / 3, centerLow));

                // 俯视图：只画"墙"那一段高度（屋顶、尖顶会被排除），
                // 正常建筑应该是一个边框，而不是一整块或者一条十字。
                DumpTopView(type.ToString(), m);

                // 加固档也拍一张：垛口应该让边框变厚一圈
                var fm = BuildingModels.Get(type, true);
                if (fm != null) DumpTopView(type + "（加固）", fm);
            }

            EditorApplication.Exit(0);
        }
    }
}
#endif