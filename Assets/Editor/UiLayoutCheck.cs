#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using IronCrown.Game;
using IronCrown.Sim;
using UnityEditor;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace IronCrown.EditorTools
{
    /// <summary>
    /// 无窗口 UI 自检。这个工程没法"看一眼"就把界面验证掉（启动 exe 会占显卡、可能卡死桌面），
    /// 所以把 HUD 在 batchmode 里真的建出来，用代码点一遍按钮、量一遍矩形：
    ///
    ///   1. **死按钮**：每个可点按钮都模拟一次点击，回调没被触发就是问题。
    ///      这是本项目历史上踩过两次的坑（缺 EventSystem、缺 onClick 监听），
    ///      两次都表现为"按下去有按下态，但什么都不会发生"。
    ///   2. **重叠**：资源栏 / 右上角按钮 / 选中面板 / 底部命令条 / 警报横幅两两不许压住
    ///      （资源格子和顶栏按钮本来画在顶栏上，这几对是白名单里的）。
    ///   3. **出界**：任何一块都不许跑到画布外面。
    ///   4. **字体**：字体加载失败时文字会整片消失，而且**不报任何错**。
    ///   5. **文本超出**：文字需要的宽度超过它自己的框。
    ///
    /// 命令行（不开窗口、不建 D3D 设备）：
    ///   Tuanjie.exe -batchmode -nographics -projectPath &lt;项目&gt; \
    ///       -executeMethod IronCrown.EditorTools.UiLayoutCheck.Run -logFile ui.log
    /// 退出码：0 = 全过，1 = 有问题。
    /// </summary>
    public static class UiLayoutCheck
    {
        /// <summary>所有回调都往这里加一，用来判断"点了有没有反应"。</summary>
        private static int _clicks;

        /// <summary>参与重叠检查的块。名字就是运行时 GameObject 的名字。</summary>
        private static readonly string[] Blocks =
        {
            "TopBar", "CommandBar", "SelPanel", "AlertBanner", "TrainPanel", "MinimapFrame", "AiPanel",
            "Chip.金", "Chip.木", "Chip.食", "Chip.石", "Chip.人",
            "Top.暂停", "Top.速度", "Top.退出", "Top.设置", "Top.AI情报", "Top.主菜单",
        };

        /// <summary>
        /// 设计上就该叠在一起的"底 + 内容"，其余一律不许压。
        /// 支持末尾通配：Chip.* 表示所有资源格子。
        /// </summary>
        private static readonly string[,] AllowedOverlaps =
        {
            { "TopBar", "Chip.*" },        // 资源格子画在顶部条上
            { "TopBar", "Top.*" },         // 暂停/速度/退出/设置 画在顶部条上
            { "CommandBar", "TrainPanel" },// 训练进度浮在命令条右半边
            { "CommandBar", "MinimapFrame" },// 小地图也浮在命令条右下角
        };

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
                ? "[UI 自检] PASS"
                : "[UI 自检] FAIL：" + problems + " 个问题");

            Debug.Log(log.ToString());
            EditorApplication.Exit(problems == 0 ? 0 : 1);
        }

        private static int Check(StringBuilder log)
        {
            int problems = 0;

            // 每个 pass 的增量单独打出来：只报"共 N 个问题"时，日志里找不到是哪一段
            // （2026-12-11 就卡在这上面：明明每段都打印了成功行，却报 2 个问题）。
            problems += Step(log, "主界面", MainPass(log));
            problems += Step(log, "字形", FontGlyphPass(log));
            problems += Step(log, "选中面板", SelectionPass(log));
            problems += Step(log, "启动页", SplashPass(log));
            problems += Step(log, "回放", ReplayPass(log));
            problems += Step(log, "教程", TutorialPass(log));
            problems += Step(log, "参数面板", TuningPass(log));
            problems += Step(log, "设置面板", SettingsPass(log));
            problems += Step(log, "下拉菜单", DropdownPass(log));
            problems += Step(log, "结算面板", EndPass(log));
            problems += Step(log, "地图编辑器", EditorPass(log));
            return problems;
        }

        /// <summary>记一段自检贡献了几个问题（0 不打印）。</summary>
        private static int Step(StringBuilder log, string name, int n)
        {
            if (n > 0) log.AppendLine("[UI 自检] " + name + " 段：+" + n);
            return n;
        }

        /// <summary>细分探针：某一段贡献了几个问题（0 不打印）。</summary>
        private static int Probe(StringBuilder log, string name, int n)
        {
            if (n > 0) log.AppendLine("[UI 自检]   · " + name + "：+" + n);
            return n;
        }

        /// <summary>
        /// 字形覆盖：UI 文案里用到的非 ASCII 符号必须在字体资产里真的有字形。
        /// 玩家已经撞到过一次：`▾`（U+25BE）在楷体 SDF 里没有，展开标记直接显示成一个方框。
        /// 这种错误在画面上只是"一个框"，代码里完全看不出来 —— 只能查表。
        ///
        /// 分两档：**必须有**的（乘号/间隔点/括号/破折号/省略号，文案里到处在用）缺了就是 FAIL；
        /// **有则更好**的（▼▲ 展开三角）缺了只打一行提示 —— 界面对它们有 ASCII 兜底。
        /// </summary>
        private static int FontGlyphPass(StringBuilder log)
        {
            int problems = 0;
            const string tag = "[字形]";

            var font = UiFont.Asset;
            if (font == null)
            {
                log.AppendLine(tag + " 没有字体资产，跳过字形检查");
                return 0;
            }

            const string required = "×·（）「」—…";
            const string optional = "▼▲▾";

            var missing = new StringBuilder();
            for (int i = 0; i < required.Length; i++)
            {
                if (UiFont.Has(required[i])) continue;
                problems++;
                missing.Append(' ').Append(required[i]).Append("(U+").Append(((int)required[i]).ToString("X4")).Append(')');
            }

            if (missing.Length > 0)
                log.AppendLine(tag + " 文案必用符号缺字形：" + missing);

            var soft = new StringBuilder();
            for (int i = 0; i < optional.Length; i++)
            {
                if (UiFont.Has(optional[i])) soft.Append(' ').Append(optional[i]);
            }

            log.AppendLine(tag + " 文案符号 " + required.Length + " 个齐全；可用装饰三角："
                + (soft.Length > 0 ? soft.ToString() : "无（展开标记改用 UiIcons 画出来的三角形）"));

            return problems;
        }

        // ---------------- 10.7 新手教程 ----------------
        /// <summary>
        /// 教程条：能打开、第一步文案非空、「跳过」真的能点（点了要关掉并回调）。
        /// 教程的"条件检测"没法在这里验 —— 那要真的玩一局；这里只管界面和接线。
        /// </summary>
        private static int TutorialPass(StringBuilder log)
        {
            int problems = 0;
            const string tag = "[教程]";

            var go = new GameObject("UiCheckTutorial");
            try
            {
                var tutorial = go.AddComponent<Tutorial>();
                tutorial.Init(null);

                var world = World.CreateDefault(96);
                int skipped = 0;
                tutorial.OnSkip = () => skipped++;
                tutorial.Begin(world, null);

                if (!tutorial.IsOpen) { problems++; log.AppendLine(tag + " Begin 之后 IsOpen 还是 false"); }

                var canvas = Find(go.transform, "TutorialCanvas") as RectTransform;
                var panel = canvas != null ? Find(canvas, "Panel") as RectTransform : null;
                if (panel == null) { problems++; log.AppendLine(tag + " 找不到 Panel"); return problems; }

                ForceCanvasSize(canvas, 1920f, 1080f);
                Canvas.ForceUpdateCanvases();

                var cb = RectTransformUtility.CalculateRelativeRectTransformBounds(canvas, canvas);
                var cr = new Rect(cb.min.x, cb.min.y, cb.size.x, cb.size.y);
                var pb = RectTransformUtility.CalculateRelativeRectTransformBounds(canvas, panel);
                var pr = new Rect(pb.min.x, pb.min.y, pb.size.x, pb.size.y);

                if (pr.yMax > cr.yMax || pr.yMin < cr.yMin)
                {
                    problems++;
                    log.AppendLine(tag + " 教程条上下出界");
                }

                var texts = panel.GetComponentsInChildren<TMP_Text>(true);
                string step = texts.Length > 0 ? texts[0].text : "";
                if (string.IsNullOrEmpty(step) || !step.Contains("第 1"))
                {
                    problems++;
                    log.AppendLine(tag + " 首步文案不对：「" + step + "」");
                }

                var skip = Find(panel, "Btn.跳过");
                if (skip == null) { problems++; log.AppendLine(tag + " 找不到「跳过」"); }
                else
                {
                    var sb2 = RectTransformUtility.CalculateRelativeRectTransformBounds(canvas, skip);
                    var sr = new Rect(sb2.min.x, sb2.min.y, sb2.size.x, sb2.size.y);
                    if (sr.xMax > pr.xMax || sr.yMax > pr.yMax)
                    {
                        problems++;
                        log.AppendLine(tag + " 「跳过」跑到教程条外面去了");
                    }

                    Click(skip.GetComponent<Button>());
                    if (skipped == 0) { problems++; log.AppendLine(tag + " 点「跳过」没触发回调"); }
                    if (tutorial.IsOpen) { problems++; log.AppendLine(tag + " 点「跳过」之后没关掉"); }
                }

                if (Find(go.transform, "Ring") == null)
                {
                    problems++;
                    log.AppendLine(tag + " 缺高亮圈（Ring）—— 教程「指给你看」这一半就没了");
                }

                log.AppendLine(tag + " 首步提示「" + step + "」，「跳过」可用，高亮圈已建");            }
            catch (Exception e)
            {
                problems++;
                log.AppendLine(tag + " 自检崩了：" + e);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }

            return problems;
        }

        // ---------------- 10.6 回放列表 ----------------

        /// <summary>
        /// 回放列表：8 行 + 每行一个「删」+ 底部「关闭」，全部要在窗体内且互不重叠；
        /// 顺便把"存一份录像 → 列出来 → 读回来"这条链走一遍（用临时目录，不碰玩家存档）。
        ///
        /// 这个面板没有第二个人验收（我没法在 headless 里点它），所以几何和存取都要机器验。
        /// </summary>
        private static int ReplayPass(StringBuilder log)
        {
            int problems = 0;
            const string tag = "[回放面板]";

            string dir = Path.Combine(Path.GetTempPath(), "ironcrown_uicheck_replays");
            var go = new GameObject("UiCheckReplays");
            try
            {
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
                Replays.DirOverride = dir;

                // 造一份录像：地图用默认图导出（和实战存盘走同一条路）
                var map = MapData.FromWorld(World.CreateDefault(64));
                var replay = new Replay();
                replay.Header.Map = map;
                replay.Header.PerSide = 1;
                replay.Header.Duration = 516.4f;
                replay.Header.GameOver = true;
                replay.Header.Winner = Team.Player;

                string saved = Replays.Save(replay);
                if (string.IsNullOrEmpty(saved))
                {
                    problems++;
                    log.AppendLine(tag + " 存录像失败");
                    return problems;
                }

                var listed = Replays.List(8);
                if (listed.Count != 1)
                {
                    problems++;
                    log.AppendLine(tag + " 存了一份却列出来 " + listed.Count + " 份");
                }
                else if (!listed[0].Title.Contains("我方胜") || !listed[0].Title.Contains("8:36"))
                {
                    problems++;
                    log.AppendLine(tag + " 列表文案不对：" + listed[0].Title);
                }

                var panel = go.AddComponent<ReplayPanel>();
                panel.Init(null);
                panel.SetOpen(true);

                var canvas = Find(go.transform, "ReplayCanvas") as RectTransform;
                var win = canvas != null ? Find(canvas, "Panel") as RectTransform : null;
                if (win == null)
                {
                    problems++;
                    log.AppendLine(tag + " 找不到 Panel");
                    return problems;
                }

                ForceCanvasSize(canvas, 1920f, 1080f);
                Canvas.ForceUpdateCanvases();

                var wb = RectTransformUtility.CalculateRelativeRectTransformBounds(canvas, win);
                var wr = new Rect(wb.min.x, wb.min.y, wb.size.x, wb.size.y);

                var boxes = new List<KeyValuePair<string, Rect>>();
                string closeName = "Btn.关  闭";
                var close = Find(win, closeName) as RectTransform;
                if (close == null) { problems++; log.AppendLine(tag + " 缺「关闭」按钮"); }

                // 8 行 + 8 个「删」+ 关闭
                var btns = new List<RectTransform>();
                CollectButtons(win, btns);
                foreach (var b in btns)
                {
                    var bb = RectTransformUtility.CalculateRelativeRectTransformBounds(canvas, b);
                    var br = new Rect(bb.min.x, bb.min.y, bb.size.x, bb.size.y);
                    boxes.Add(new KeyValuePair<string, Rect>(b.name, br));

                    const float tol = 1.5f;
                    if (br.xMin < wr.xMin - tol || br.xMax > wr.xMax + tol ||
                        br.yMin < wr.yMin - tol || br.yMax > wr.yMax + tol)
                    {
                        problems++;
                        log.AppendLine(tag + "「" + b.name + "」超出窗体");
                    }
                }

                if (btns.Count != 8 + 8 + 2)
                {
                    problems++;
                    log.AppendLine(tag + " 按钮数不对：" + btns.Count + "（期望 8 行 + 8 删 + 清空 + 关闭 = 18）");
                }

                for (int i = 0; i < boxes.Count; i++)
                    for (int j = i + 1; j < boxes.Count; j++)
                    {
                        if (!boxes[i].Value.Overlaps(boxes[j].Value)) continue;
                        problems++;
                        log.AppendLine(tag + "「" + boxes[i].Key + "」与「" + boxes[j].Key + "」重叠");
                    }

                log.AppendLine(tag + " 1 份录像可列出、18 个按钮都在窗体内（" + wr.width.ToString("0")
                                   + "×" + wr.height.ToString("0") + "）、无重叠");
            }
            catch (Exception e)
            {
                problems++;
                log.AppendLine(tag + " 自检崩了：" + e);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                Replays.DirOverride = null;
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            }

            return problems;
        }

        private static void CollectButtons(Transform root, List<RectTransform> outList)
        {
            var btn = root.GetComponent<UnityEngine.UI.Button>();
            if (btn != null) outList.Add(root as RectTransform);
            for (int i = 0; i < root.childCount; i++) CollectButtons(root.GetChild(i), outList);
        }

        // ---------------- 10.5 启动页 ----------------

        /// <summary>
        /// 启动页：背景图 + 标题 + 5 个按钮 + 一行"本局配置"。
        ///
        /// 这里挡三类真发生过的问题：按钮被挤出画布（4:3 屏）、按钮互相压住（改版时挪错坐标）、
        /// 文字超出自己的框（"本局：……"那行最长的能到 40 多个字）。
        /// 观感（压暗够不够、按钮好不好看）量不出来，只能人看。
        /// </summary>
        private static int SplashPass(StringBuilder log)
        {
            int problems = 0;
            const string tag = "[启动页]";

            var go = new GameObject("UiCheckSplash");
            try
            {
                var splash = go.AddComponent<SplashScreen>();
                splash.Init(null);

                var canvas = Find(go.transform, "Splash") as RectTransform;
                if (canvas == null)
                {
                    problems++;
                    log.AppendLine(tag + " 找不到 Splash 画布");
                    return problems;
                }

                string[] names = { "开 始 游 戏", "设  置", "回  放", "地图编辑", "退  出", "第一次玩？点这里走一遍教程（约 1 分钟）" };

                Vector2[] sizes = { new Vector2(1920f, 1080f), new Vector2(1350f, 1080f) };
                for (int s = 0; s < sizes.Length; s++)
                {
                    ForceCanvasSize(canvas, sizes[s].x, sizes[s].y);
                    Canvas.ForceUpdateCanvases();

                    string label = sizes[s].x.ToString("0") + "×" + sizes[s].y.ToString("0");
                    Rect rect = canvas.rect;
                    var boxes = new List<KeyValuePair<string, Rect>>();

                    for (int i = 0; i < names.Length; i++)
                    {
                        var btn = Find(canvas, "Btn." + names[i]) as RectTransform;
                        if (btn == null)
                        {
                            problems++;
                            log.AppendLine(tag + " 缺按钮「" + names[i] + "」");
                            continue;
                        }

                        var bb = RectTransformUtility.CalculateRelativeRectTransformBounds(canvas, btn);
                        var br = new Rect(bb.min.x, bb.min.y, bb.size.x, bb.size.y);
                        boxes.Add(new KeyValuePair<string, Rect>(names[i], br));

                        const float tol = 1.5f;
                        if (br.xMin < rect.xMin - tol || br.xMax > rect.xMax + tol ||
                            br.yMin < rect.yMin - tol || br.yMax > rect.yMax + tol)
                        {
                            problems++;
                            log.AppendLine(tag + " " + label + "「" + names[i] + "」出界");
                        }
                    }

                    for (int i = 0; i < boxes.Count; i++)
                        for (int j = i + 1; j < boxes.Count; j++)
                        {
                            if (!boxes[i].Value.Overlaps(boxes[j].Value)) continue;
                            problems++;
                            log.AppendLine(tag + " " + label + "「" + boxes[i].Key + "」与「" + boxes[j].Key + "」重叠");
                        }

                    // 标题和"本局配置"必须存在、在画布内、而且不压到按钮上。
                    // （2026-12-03 起不再有任何压暗层 —— 玩家要美术原色，所以文字的位置就是唯一的保障。）
                    string[] texts = { "Title", "Summary" };
                    for (int i = 0; i < texts.Length; i++)
                    {
                        var t = Find(canvas, texts[i]) as RectTransform;
                        if (t == null)
                        {
                            problems++;
                            log.AppendLine(tag + " 缺文字「" + texts[i] + "」");
                            continue;
                        }

                        var tb = RectTransformUtility.CalculateRelativeRectTransformBounds(canvas, t);
                        var tr = new Rect(tb.min.x, tb.min.y, tb.size.x, tb.size.y);

                        // 判"文字放不放得下"看的是渲染宽度，不是那个 1600 宽的排版框 ——
                        // 框比画布宽是正常的（居中对齐），文字真的超出画布才是问题。
                        var tt = t.GetComponent<TMP_Text>();
                        float need = tt != null ? tt.preferredWidth : 0f;
                        if (need > rect.width - 16f)
                        {
                            problems++;
                            log.AppendLine(tag + " " + label + "「" + texts[i] + "」需要 " + need.ToString("0")
                                           + " 宽，画布只有 " + rect.width.ToString("0"));
                        }

                        for (int b = 0; b < boxes.Count; b++)
                        {
                            if (!tr.Overlaps(boxes[b].Value)) continue;
                            problems++;
                            log.AppendLine(tag + " " + label + "「" + texts[i] + "」压住了按钮「" + boxes[b].Key + "」");
                        }
                    }

                    // 不再有遮罩层：Dim / Band 留在场景里会把美术又压暗一次
                    if (Find(canvas, "Band") != null || Find(canvas, "Dim") != null)
                    {
                        problems++;
                        log.AppendLine(tag + " 还有压暗层（Dim / Band）—— 玩家要求撤掉");
                    }

                    if (boxes.Count >= 5)
                    {
                        var play = boxes[0].Value;      // 开始：420 宽
                        var settings = boxes[1].Value;  // 左
                        var replay = boxes[2].Value;    // 中
                        var editor = boxes[3].Value;    // 右
                        var quit = boxes[4].Value;      // 退出：420 宽

                        // 三行对齐：上下两行同宽；中间三个等宽，左右边缘正好贴住上下两行
                        bool aligned = Mathf.Abs(play.width - quit.width) < 1f
                                       && Mathf.Abs(settings.width - replay.width) < 1f
                                       && Mathf.Abs(replay.width - editor.width) < 1f
                                       && Mathf.Abs(settings.xMin - play.xMin) < 2f
                                       && Mathf.Abs(editor.xMax - play.xMax) < 2f;
                        if (!aligned) { problems++; log.AppendLine(tag + " " + label + " 三行按钮没有对齐"); }
                    }
                }

                ForceCanvasSize(canvas, 1920f, 1080f);
                problems += CheckTextWidth(go, log, tag);
                log.AppendLine(tag + " 6 个按钮（含教程入口）+ 标题/本局配置齐备，两种画布尺寸都在画布内、不重叠、无压暗层");
            }
            catch (Exception e)
            {
                problems++;
                log.AppendLine(tag + " 自检崩了：" + e);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }

            return problems;
        }

        // ---------------- 11. 设置面板 ----------------
        /// <summary>
        /// 设置面板：17 行下拉 + 13 个按键行 + 4 个底部按钮，全挤在一块 1180×900 的窗体里。
        ///
        /// 2026-12-03 加「AI 性格」那行时，最后一行「界面大小」被底部按钮压住了半截 ——
        /// 加一行就撞车的毛病人眼看不出来（面板没滚动条），只能靠量：
        ///   ① 每一行都在窗体内；② 任意两个按钮不重叠；③ 底部按钮不压住任何一行。
        /// </summary>
        private static int SettingsPass(StringBuilder log)
        {
            int problems = 0;
            const string tag = "[设置面板]";

            var go = new GameObject("UiCheckSettings");
            try
            {
                var panel = go.AddComponent<SettingsPanel>();
                panel.Init(null, null, null, f => { });
                panel.SetOpen(true);

                var canvas = Find(go.transform, "SettingsCanvas") as RectTransform;
                if (canvas == null)
                {
                    problems++;
                    log.AppendLine(tag + " 找不到 SettingsCanvas");
                    return problems;
                }

                ForceCanvasSize(canvas, 1920f, 1080f);
                Canvas.ForceUpdateCanvases();

                var win = canvas != null ? Find(canvas, "Panel") as RectTransform : null;
                if (win == null)
                {
                    problems++;
                    log.AppendLine(tag + " 找不到 Panel（窗体）");
                    return problems;
                }

                var wb = RectTransformUtility.CalculateRelativeRectTransformBounds(canvas, win);
                var cb = canvas.rect;
                log.AppendLine(string.Format("{0} 窗体 {1:0}×{2:0}  画布 {3:0}×{4:0}",
                    tag, wb.size.x, wb.size.y, cb.width, cb.height));

                if (wb.min.x < cb.xMin - 1f || wb.max.x > cb.xMax + 1f ||
                    wb.min.y < cb.yMin - 1f || wb.max.y > cb.yMax + 1f)
                {
                    problems++;
                    log.AppendLine(tag + " 窗体超出画布");
                }

                // 每一行都得真在：漏一行说明名字改了、行没加上，玩家就看不到那个设置
                string[] rows =
                {
                    "音量", "阴影", "小地图", "血条文字", "全屏", "地图大小", "对战地图",
                    "对局规模", "队友 AI 难度", "起始资源", "敌方 AI 难度", "AI 性格", "战争迷雾", "界面大小",
                    "保存回放", "治疗方式", "资源再生", "建筑自修", "小兵外观", "建筑外观", "音乐",
                };

                var boxes = new List<KeyValuePair<string, Rect>>();
                for (int i = 0; i < rows.Length; i++)
                {
                    var row = Find(win, "Btn." + rows[i]) as RectTransform;
                    if (row == null)
                    {
                        problems++;
                        log.AppendLine(tag + " 缺行「" + rows[i] + "」");
                        continue;
                    }

                    var rb = RectTransformUtility.CalculateRelativeRectTransformBounds(canvas, row);
                    var rr = new Rect(rb.min.x, rb.min.y, rb.size.x, rb.size.y);
                    boxes.Add(new KeyValuePair<string, Rect>(rows[i], rr));

                    if (rr.yMin < wb.min.y - 0.5f || rr.yMax > wb.max.y + 0.5f ||
                        rr.xMin < wb.min.x - 0.5f || rr.xMax > wb.max.x + 0.5f)
                    {
                        problems++;
                        log.AppendLine(string.Format("{0} 「{1}」跑出窗体：y {2:0}..{3:0}（窗体 y {4:0}..{5:0}）",
                            tag, rows[i], rr.yMin, rr.yMax, wb.min.y, wb.max.y));
                    }
                }

                // 底部四个按钮也量进来：它们是最容易被新行压住/压住别人的
                string[] footers = { "自定义参数", "恢复默认", "关  闭" };
                for (int i = 0; i < footers.Length; i++)
                {
                    var b = Find(win, "Btn." + footers[i]) as RectTransform;
                    if (b == null)
                    {
                        problems++;
                        log.AppendLine(tag + " 缺底部按钮「" + footers[i] + "」");
                        continue;
                    }

                    var bb = RectTransformUtility.CalculateRelativeRectTransformBounds(canvas, b);
                    var br = new Rect(bb.min.x, bb.min.y, bb.size.x, bb.size.y);
                    boxes.Add(new KeyValuePair<string, Rect>(footers[i], br));
                }

                int overlaps = 0;
                for (int i = 0; i < boxes.Count; i++)
                    for (int j = i + 1; j < boxes.Count; j++)
                    {
                        if (!boxes[i].Value.Overlaps(boxes[j].Value)) continue;
                        overlaps++;
                        problems++;
                        log.AppendLine(tag + " 重叠：「" + boxes[i].Key + "」与「" + boxes[j].Key + "」");
                    }

                if (overlaps == 0)
                {
                    // 行距也打出来：以后再加行，看这一行就知道还剩多少余量
                    float bottom = 0f;
                    for (int i = 0; i < boxes.Count; i++) bottom = Mathf.Min(bottom, boxes[i].Value.yMin);

                    log.AppendLine(string.Format("{0} 共 {1} 项（{2} 行 + 3 底部），无重叠；"
                        + "最低点 y {3:0}，窗体底 y {4:0}，余量 {5:0}",
                        tag, boxes.Count, rows.Length, bottom, wb.min.y, bottom - wb.min.y));
                }
            }
            catch (Exception e)
            {
                problems++;
                log.AppendLine(tag + " 自检崩了：" + e);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }

            return problems;
        }

        // ---------------- 10. 地图编辑器 ----------------

        /// <summary>
        /// 地图编辑器那一条调色板。要挡的是这台机器上真发生过的四类问题：
        ///   1. 按钮被挤出画布 —— 4:3 屏上「退出」曾经整个看不见；
        ///   2. 调色板压住别的按钮 —— 12 个画笔一行排在窄屏上会顶到右侧按钮；
        ///   3. 画笔点了没反应 —— 用户反馈"只能编辑地形，放不了资源"；
        ///   4. 存盘/读盘走不通 —— 用户根本不知道这两个键是干什么的，所以必须真的写一次文件读回来。
        /// </summary>
        private static int EditorPass(StringBuilder log)
        {
            int problems = 0;
            const string tag = "[地图编辑器]";

            // 2v2 的编辑器世界：每边两座城，才测得出手摆第二座 / 主城位切换
            var baseWorld = World.CreateDefault(96);
            var world = World.CreateCustom(MapData.FromWorld(baseWorld), 2);
            if (world == null) world = baseWorld;
            var go = new GameObject("UiCheckEditor");
            var camGo = new GameObject("UiCheckEditorCam");
            string tempDir = System.IO.Path.Combine(Application.persistentDataPath, "ui_check_maps");
            string oldDir = CustomMaps.DirOverride;

            try
            {
                var cam = camGo.AddComponent<Camera>();
                var rig2 = camGo.AddComponent<CameraRig>();

                var hud = go.AddComponent<HudUI>();
                hud.Init(world, null,
                    t => _clicks++, b => _clicks++, () => _clicks++, t => _clicks++, () => _clicks++);

                CustomMaps.DirOverride = tempDir;
                if (System.IO.Directory.Exists(tempDir)) System.IO.Directory.Delete(tempDir, true);

                var editor = go.AddComponent<MapEditor>();
                editor.Init(world, cam, hud.Font, () => { });

                int plays = 0, loads = 0, exits = 0, fits = 0;
                MapData played = null, loaded = null;
                editor.OnPlay = d => { plays++; played = d; };
                editor.OnLoad = d => { loads++; loaded = d; };
                editor.OnExit = () => { exits++; };
                editor.OnFit = () => { fits++; };

                editor.SetOpen(true);
                Canvas.ForceUpdateCanvases();

                var canvas = Find(go.transform, "MapEditorCanvas") as RectTransform;
                if (canvas == null)
                {
                    problems++;
                    log.AppendLine(tag + " 找不到 MapEditorCanvas");
                    return problems;
                }

                var buttons = canvas.GetComponentsInChildren<Button>(true);
                log.AppendLine(tag + " 按钮 " + buttons.Length + " 个（12 画笔 + 5 右侧 + 2 槽位 + 2 主城位）");
                if (buttons.Length < 21)
                {
                    problems++;
                    log.AppendLine(tag + " 按钮数量太少：期望 21，实际 " + buttons.Length);
                }

                // 1920×1080（16:9）和 1600×1200（4:3 逻辑尺寸）都要放得下、不互相压住
                Vector2[] sizes = { new Vector2(1920f, 1080f), new Vector2(1600f, 1200f) };
                for (int s = 0; s < sizes.Length; s++)
                {
                    ForceCanvasSize(canvas, sizes[s].x, sizes[s].y);

                    string label = sizes[s].x.ToString("0") + "×" + sizes[s].y.ToString("0");
                    Rect rect = canvas.rect;
                    var boxes = new List<KeyValuePair<string, Bounds>>();
                    int outside = 0;

                    for (int i = 0; i < buttons.Length; i++)
                    {
                        var b = buttons[i];
                        var bb = RectTransformUtility.CalculateRelativeRectTransformBounds(canvas, b.transform);
                        boxes.Add(new KeyValuePair<string, Bounds>(PathOf(b.transform), bb));

                        const float tol = 1.5f;
                        if (bb.min.x < rect.xMin - tol || bb.max.x > rect.xMax + tol ||
                            bb.min.y < rect.yMin - tol || bb.max.y > rect.yMax + tol)
                        {
                            outside++;
                            problems++;
                            log.AppendLine("[出界] " + tag + " " + label + "：" + PathOf(b.transform));
                        }
                    }

                    // 按钮之间不许互相压住（同一条上排两行，这个检查能直接抓到手滑写错的坐标）
                    int overlaps = 0;
                    for (int i = 0; i < boxes.Count; i++)
                        for (int j = i + 1; j < boxes.Count; j++)
                        {
                            if (!boxes[i].Value.Intersects(boxes[j].Value)) continue;
                            overlaps++;
                            problems++;
                            log.AppendLine("[重叠] " + tag + " " + label + "：" + boxes[i].Key + " 与 " + boxes[j].Key);
                        }

                    if (outside == 0 && overlaps == 0)
                        log.AppendLine("[布局] " + tag + " " + label + "：全部在画布内，无重叠");
                }

                // 12 个画笔都要能选中（点名匹配，不依赖层级顺序）
                var expected = new Dictionary<string, MapEditor.Brush>
                {
                    { "草地", MapEditor.Brush.Grass }, { "森林", MapEditor.Brush.Forest },
                    { "山", MapEditor.Brush.Mountain }, { "水", MapEditor.Brush.Water },
                    { "沼泽", MapEditor.Brush.Marsh }, { "道路", MapEditor.Brush.Road },
                    { "金矿", MapEditor.Brush.Gold }, { "树林", MapEditor.Brush.Wood },
                    { "石矿", MapEditor.Brush.Stone }, { "删资源", MapEditor.Brush.Erase },
                    { "我方主城", MapEditor.Brush.BaseA }, { "敌方主城", MapEditor.Brush.BaseB },
                };

                int brushesChecked = 0;
                for (int i = 0; i < buttons.Length; i++)
                {
                    var text = buttons[i].GetComponentInChildren<TMP_Text>(true);
                    if (text == null) continue;

                    string name = text.text.Trim();
                    MapEditor.Brush want;
                    if (!expected.TryGetValue(name, out want)) continue;

                    Click(buttons[i]);
                    brushesChecked++;
                    if (editor.Current != want)
                    {
                        problems++;
                        log.AppendLine(tag + " 画笔「" + name + "」点了之后 Current=" + editor.Current + "，期望 " + want);
                    }
                }

                if (brushesChecked != expected.Count)
                {
                    problems++;
                    log.AppendLine(tag + " 只点到 " + brushesChecked + "/" + expected.Count + " 个画笔");
                }

                // 「看全图」必须真的把整张地图装进视野（否则编辑器里只看得到家门口那一圈）
                var fitBtn = FindButton(canvas, "Bar", "B.看全图");
                if (fitBtn == null) { problems++; log.AppendLine(tag + " 找不到「看全图」按钮"); }
                else
                {
                    Click(fitBtn);
                    if (fits != 1) { problems++; log.AppendLine(tag + " 「看全图」没有回调"); }
                }

                rig2.FrameWhole(world.Map.Size);
                // 俯角把 Z 方向压缩：正交视野 size 对应的地面 Z 半宽是 size / sin(pitch)，不是 size * sin。
                float coverZ = rig2.Zoom / Mathf.Sin(rig2.pitch * Mathf.Deg2Rad);
                float coverX = rig2.Zoom * Mathf.Max(1f, cam.aspect);
                float need = world.Map.Size * 0.5f * 0.98f;
                if (coverZ < need || coverX < need)
                {
                    problems++;
                    log.AppendLine(tag + " FrameWhole 视野不足：竖向覆盖 " + coverZ.ToString("0.0")
                                   + "、横向 " + coverX.ToString("0.0") + "，需要 ≥ " + need.ToString("0.0"));
                }
                else
                {
                    log.AppendLine(tag + " 看全图：正交 " + rig2.Zoom.ToString("0.0") + "，竖向覆盖 "
                                   + (coverZ * 2f).ToString("0") + " / 横向 " + (coverX * 2f).ToString("0")
                                   + " ≥ 地图 " + world.Map.Size);
                }

                // 存盘 → 文件里要有魔数；读盘 → 拿回来的数据要能对上这张图
                var saveBtn = FindButton(canvas, "Bar", "B.存 盘");
                var loadBtn = FindButton(canvas, "Bar", "B.读 盘");
                var playBtn = FindButton(canvas, "Bar", "B.试 玩");
                var exitBtn = FindButton(canvas, "Bar", "B.退 出");

                if (saveBtn == null || loadBtn == null || playBtn == null || exitBtn == null)
                {
                    problems++;
                    log.AppendLine(tag + " 右侧按钮缺失（存盘/读盘/试玩/退出）");
                }
                else
                {
                    Click(saveBtn);
                    if (!CustomMaps.Exists(editor.Slot))
                    {
                        problems++;
                        log.AppendLine(tag + " 点「存盘」之后槽位 " + editor.Slot + " 没有文件：" + CustomMaps.PathFor(editor.Slot));
                    }
                    else
                    {
                        string path = CustomMaps.PathFor(editor.Slot);
                        string text = System.IO.File.ReadAllText(path);
                        if (!text.StartsWith("IRONCROWNMAP2"))
                        {
                            problems++;
                            log.AppendLine(tag + " 存出来的文件头不对：" + text.Substring(0, Math.Min(24, text.Length)));
                        }

                        // 4 座城（2v2）必须都写进去：以前只写两座，队友的主城一存盘就丢了
                        var onDisk = CustomMaps.Load(editor.Slot);
                        int c0 = onDisk != null ? onDisk.CountBases(0) : -1;
                        int c1 = onDisk != null ? onDisk.CountBases(1) : -1;
                        if (c0 != 2 || c1 != 2)
                        {
                            problems++;
                            log.AppendLine(tag + " 存盘丢了主城：蓝 " + c0 + " / 红 " + c1 + "（期望 2/2）");
                        }
                        else
                        {
                            log.AppendLine(tag + " 存盘写入主城：蓝 " + c0 + " / 红 " + c1);
                        }
                    }

                    // 对战地图列表要能看见这张图（用户要的："对战地图应该加上自己编辑的地图"）
                    var names = SettingsPanel.MapChoiceNames();
                    if (names.Length != MapLibrary.Count + 1 || !names[names.Length - 1].StartsWith("自定义"))
                    {
                        problems++;
                        log.AppendLine(tag + " 对战地图列表没有把存档算进去：" + string.Join(" / ", names));
                    }
                    else if (CustomMaps.SlotAt(0) != editor.Slot)
                    {
                        problems++;
                        log.AppendLine(tag + " 自定义地图下标映射错了：SlotAt(0)=" + CustomMaps.SlotAt(0)
                                       + "，期望槽位 " + editor.Slot);
                    }
                    else
                    {
                        log.AppendLine(tag + " 对战地图列表：" + names.Length + " 项，最后一项「"
                                       + names[names.Length - 1] + "」→ 槽位 " + CustomMaps.SlotAt(0));
                    }

                    Click(loadBtn);
                    if (loads != 1 || loaded == null)
                    {
                        problems++;
                        log.AppendLine(tag + " 点「读盘」没有把地图读回来（loads=" + loads + "）");
                    }
                    else if (loaded.Size != world.Map.Size)
                    {
                        problems++;
                        log.AppendLine(tag + " 读回来的地图尺寸不对：" + loaded.Size);
                    }
                    else
                    {
                        log.AppendLine(tag + " 存盘→读盘（槽位 " + editor.Slot + "）：尺寸 " + loaded.Size
                                       + "，资源点 " + loaded.Nodes.Count
                                       + "，主城 蓝 " + loaded.CountBases(0) + " 座 / 红 " + loaded.CountBases(1) + " 座");
                        if (loaded.CountBases(0) != 2 || loaded.CountBases(1) != 2)
                        {
                            problems++;
                            log.AppendLine(tag + " 读回来的主城数和存盘时不一致");
                        }
                    }

                    // 主城位档位：2v2 时切到"第 2 座"，挪的必须是队友那座城
                    var baseNext = FindButton(canvas, "Bar", "B.位>");
                    var basePrev = FindButton(canvas, "Bar", "B.位<");
                    if (baseNext == null || basePrev == null)
                    {
                        problems++;
                        log.AppendLine(tag + " 主城位按钮缺失（位< / 位>）");
                    }
                    else
                    {
                        int per = editor.PerSide;
                        if (per != 2) { problems++; log.AppendLine(tag + " 2v2 编辑器里 PerSide=" + per + "，期望 2"); }

                        Click(baseNext);
                        bool stepped = editor.BaseIndex == 2;
                        if (!stepped) { problems++; log.AppendLine(tag + " 点「位>」没换到第 2 座（现在是 " + editor.BaseIndex + "）"); }

                        // 把"我方第 2 座"挪到 (40,10)，检查动的是 1 号槽而不是 0 号槽
                        var first = world.NearestCastle((Team)0, 0f, 0f);
                        int keepX = first != null ? first.CellX : 0;
                        bool moved = editor.MoveBaseSlot(0, 40, 10);
                        var second = world.NearestCastle((Team)1, 0f, 0f);
                        var stillFirst = world.NearestCastle((Team)0, 0f, 0f);
                        bool correctOne = moved && second != null && second.CellX == 40 && second.CellZ == 10
                                          && stillFirst != null && stillFirst.CellX == keepX;
                        if (!correctOne) { problems++; log.AppendLine(tag + " 「我方第 2 座」挪错了城"); }
                        else
                        {
                            log.AppendLine(tag + " 主城位：1→" + editor.BaseIndex + "，挪动的是 1 号槽 (40,10)，0 号槽留在 ("
                                           + keepX + ",...)");
                        }

                        Click(baseNext);   // 2 → 循环回 1
                        if (editor.BaseIndex != 1) { problems++; log.AppendLine(tag + " 主城位翻过界没有回到 1"); }

                        // 存一次：第二座城的新位置要写进文件（这是"手摆 2v2 基地"的核心）
                        Click(saveBtn);
                        var movedOnDisk = CustomMaps.Load(editor.Slot);
                        bool savedPos = movedOnDisk != null && movedOnDisk.BaseAt(0, 1).X == 40
                                        && movedOnDisk.BaseAt(0, 1).Y == 10;
                        if (!savedPos) { problems++; log.AppendLine(tag + " 手摆的第二座城没有被存进文件"); }
                        else log.AppendLine(tag + " 手摆的第二座城已写进文件：蓝方基地 2 = (40,10)");
                    }

                    // 槽位切换：< > 两个按钮必须真的换槽位，而且换过去是空槽时不能读到上一张图
                    int before = editor.Slot;
                    var nextBtn = FindButton(canvas, "Bar", "B.>");
                    var prevBtn = FindButton(canvas, "Bar", "B.<");
                    if (nextBtn == null || prevBtn == null)
                    {
                        problems++;
                        log.AppendLine(tag + " 槽位按钮缺失（< / >）");
                    }
                    else
                    {
                        Click(nextBtn);
                        Click(nextBtn);
                        if (editor.Slot == before)
                        {
                            problems++;
                            log.AppendLine(tag + " 点「>」没有换槽位（还是 " + before + "）");
                        }

                        int after = editor.Slot;
                        if (CustomMaps.Exists(after))
                        {
                            problems++;
                            log.AppendLine(tag + " 空槽位 " + after + " 被误判成有存档");
                        }

                        // 回到有存档的槽位再读一次：应该能读出来
                        Click(prevBtn);
                        Click(prevBtn);
                        if (editor.Slot != before)
                        {
                            problems++;
                            log.AppendLine(tag + " 点「<」没有回到槽位 " + before + "（现在 " + editor.Slot + "）");
                        }

                        Click(loadBtn);
                        if (loads != 2)
                        {
                            problems++;
                            log.AppendLine(tag + " 回到槽位 " + before + " 之后读不出这张图（loads=" + loads + "）");
                        }
                        else
                        {
                            log.AppendLine(tag + " 槽位切换：1→" + after + "→" + editor.Slot + " 正常，空槽读不出旧图");
                        }
                    }

                    Click(playBtn);
                    if (plays != 1 || played == null)
                        { problems++; log.AppendLine(tag + " 点「试玩」没有把地图交出去"); }
                    else if (played.CountBases(0) == 0 || played.CountBases(1) == 0)
                        { problems++; log.AppendLine(tag + " 试玩交出去的地图没有主城位置"); }
                    else
                        log.AppendLine(tag + " 试玩交出去：蓝 " + played.CountBases(0) + " 座 / 红 "
                                       + played.CountBases(1) + " 座主城");

                    Click(exitBtn);
                    if (exits != 1) { problems++; log.AppendLine(tag + " 点「退出」没有回调"); }
                }
            }
            catch (Exception e)
            {
                problems++;
                log.AppendLine(tag + " 自检崩了：" + e);
            }
            finally
            {
                CustomMaps.DirOverride = oldDir;
                try { if (System.IO.Directory.Exists(tempDir)) System.IO.Directory.Delete(tempDir, true); }
                catch { /* 临时目录删不掉不影响结论 */ }
                UnityEngine.Object.DestroyImmediate(go);
                UnityEngine.Object.DestroyImmediate(camGo);
            }

            return problems;
        }

        // ---------------- 9. 结算面板 ----------------

        /// <summary>
        /// 分胜负时弹的那块。自检只保证三件事：能打开、文字填进去了、三个按钮都能点。
        /// （数字对不对要真打一局才知道，这里不做假验证。）
        /// </summary>
        private static int EndPass(StringBuilder log)
        {
            int problems = 0;
            const string tag = "[结算面板]";

            var world = World.CreateDefault(96);
            var go = new GameObject("UiCheckEnd");
            try
            {
                var hud = go.AddComponent<HudUI>();
                hud.Init(world, null,
                    t => _clicks++, b => _clicks++, () => _clicks++, t => _clicks++, () => _clicks++);

                var panel = go.AddComponent<EndPanel>();
                panel.Init(hud.Font);

                int restarts = 0;
                panel.OnRestart = () => restarts++;

                world.GameOver = true;
                world.Winner = Team.Player;
                panel.Show(world);

                if (!panel.IsOpen)
                {
                    problems++;
                    log.AppendLine(tag + " 调用 Show 之后 IsOpen 还是 false");
                }

                var canvas = Find(go.transform, "EndCanvas");
                int texts = canvas != null ? canvas.GetComponentsInChildren<TMP_Text>(true).Length : 0;
                if (texts < 30)
                {
                    problems++;
                    log.AppendLine(tag + " 文字太少（" + texts + " 个），8 行战绩表可能没建出来");
                }

                // 8 行 + 4 个按钮之后，整块内容必须还在窗体内（加行忘改窗体高度就是这里炸）
                var win = canvas != null ? Find(canvas, "Panel") as RectTransform : null;
                if (win == null)
                {
                    problems++;
                    log.AppendLine(tag + " 找不到 Panel");
                }
                else
                {
                    var wb = RectTransformUtility.CalculateRelativeRectTransformBounds(canvas, win);
                    var wr = new Rect(wb.min.x, wb.min.y, wb.size.x, wb.size.y);
                    var parts = win.GetComponentsInChildren<RectTransform>(true);
                    int outside = 0;
                    for (int i = 0; i < parts.Length; i++)
                    {
                        if (parts[i] == win) continue;
                        if (parts[i].GetComponent<Graphic>() == null) continue;   // 只有绘制的才看得见
                        var bb = RectTransformUtility.CalculateRelativeRectTransformBounds(canvas, parts[i]);
                        var br = new Rect(bb.min.x, bb.min.y, bb.size.x, bb.size.y);
                        const float tol = 1.5f;
                        if (br.xMin < wr.xMin - tol || br.xMax > wr.xMax + tol ||
                            br.yMin < wr.yMin - tol || br.yMax > wr.yMax + tol) outside++;
                    }
                    if (outside > 0)
                    {
                        problems++;
                        log.AppendLine(tag + " 有 " + outside + " 个元素超出窗体（" + wr.width.ToString("0")
                                       + "×" + wr.height.ToString("0") + "）");
                    }
                }

                var restartBtn = Find(canvas, "Btn.再来一局");
                if (restartBtn == null)
                {
                    problems++;
                    log.AppendLine(tag + " 找不到「再来一局」");
                }
                else
                {
                    Click(restartBtn.GetComponent<Button>());
                    if (restarts != 1)
                    {
                        problems++;
                        log.AppendLine(tag + " 「再来一局」没触发重开回调");
                    }
                    if (panel.IsOpen)
                    {
                        problems++;
                        log.AppendLine(tag + " 点「再来一局」后面板没关");
                    }
                }

                log.AppendLine(tag + " 能打开、" + texts + " 个文字、「再来一局」可用");
            }
            catch (Exception e)
            {
                problems++;
                log.AppendLine(tag + " 自检本身崩了：" + e);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }

            return problems;
        }

        // ---------------- 8. 下拉菜单（倍速 / 设置里的选项） ----------------

        /// <summary>
        /// 下拉是这次新加的统一交互（点开 → 列表 → 选一项）。它有三个容易坏的地方：
        ///   1. 点触发器没弹出（回调没接上 / 画布顺序不对）；
        ///   2. 弹层跑到屏幕外（底部按钮的菜单最容易掉出去）；
        ///   3. 选了没生效、或者选完不收起。
        /// 这三条都能在没有窗口的情况下量出来，所以必须量。
        /// </summary>
        private static int DropdownPass(StringBuilder log)
        {
            int problems = 0;
            const string tag = "[下拉菜单]";

            var world = World.CreateDefault(96);
            var go = new GameObject("UiCheckDropdown");
            try
            {
                var hud = go.AddComponent<HudUI>();
                hud.Init(world, null,
                    t => _clicks++, b => _clicks++, () => _clicks++, t => _clicks++, () => _clicks++);

                float picked = -1f;
                hud.OnSpeed = s => { picked = s; };
                hud.SetSpeed(1f);

                UiDropdown.Init(hud.CanvasRoot, hud.Font);

                var root = (RectTransform)hud.CanvasRoot;
                ForceCanvasSize(root, 1920f, 1080f);

                // ---- 倍速：2026-12-11 从"四档下拉"改成"直接输入" ----
                var trigger = Find(root, "Top.速度") as RectTransform;
                if (trigger == null)
                {
                    log.AppendLine(tag + " 找不到 Top.速度");
                    return problems + 1;
                }

                Click(trigger.GetComponent<Button>());
                Canvas.ForceUpdateCanvases();

                if (!hud.SpeedEditorOpen)
                {
                    problems++;
                    log.AppendLine(tag + " 点「速度」没弹出输入框");
                }
                else
                {
                    var box = Find(root, "SpeedEdit");
                    if (box == null)
                    {
                        problems++;
                        log.AppendLine(tag + " 输入框节点 SpeedEdit 找不到");
                    }
                    else
                    {
                        var bb = RectTransformUtility.CalculateRelativeRectTransformBounds(root, box);
                        var cb = root.rect;
                        if (bb.min.x < cb.xMin - 0.5f || bb.max.x > cb.xMax + 0.5f
                            || bb.min.y < cb.yMin - 0.5f || bb.max.y > cb.yMax + 0.5f)
                        {
                            problems++;
                            log.AppendLine(tag + " 倍速输入框跑出画布：" + bb.size);
                        }
                    }

                    hud.SubmitSpeedEdit("1.75");
                    if (Mathf.Abs(picked - 1.75f) > 0.01f)
                    {
                        problems++;
                        log.AppendLine(tag + " 输入 1.75 没生效（收到 " + picked.ToString("0.##") + "）");
                    }

                    hud.SubmitSpeedEdit("999");
                    if (Mathf.Abs(picked - GameSettings.SpeedMax) > 0.01f)
                    {
                        problems++;
                        log.AppendLine(tag + " 超出上限没被夹到 " + GameSettings.SpeedMax
                                       + "（收到 " + picked.ToString("0.##") + "）");
                    }
                    else
                    {
                        log.AppendLine(tag + " 倍速输入框：能填 1.75、999 会被夹到 "
                                       + GameSettings.SpeedMax.ToString("0.##") + "、开着时在画布内");
                    }

                    if (hud.SpeedEditorOpen)
                    {
                        problems++;
                        log.AppendLine(tag + " 提交后输入框没收起");
                    }
                }

                // ---- 设置面板里的选项（同一套下拉）----
                float volumeBefore = GameSettings.Volume;
                var settings = go.AddComponent<SettingsPanel>();
                settings.Init(hud.Font, null, null, s => { });
                settings.SetOpen(true);

                // 设置面板有自己的 Canvas。自检把 HUD 画布强设成 1920×1080 时，
                // 它的 CanvasScaler 还在按真实屏幕算，两者缩放不一致 → 弹层坐标会算偏。
                // 这里统一成同一尺寸，模拟"玩家屏幕上所有画布同参"的真实情况。
                var sCanvas = settings.transform.Find("SettingsCanvas") as RectTransform;
                if (sCanvas != null) ForceCanvasSize(sCanvas, 1920f, 1080f);

                Canvas.ForceUpdateCanvases();

                // settings.transform 是普通 Transform（组件挂在一个空对象上），不能强转 RectTransform
                var volRow = Find(settings.transform, "Btn.音量") as RectTransform;
                if (volRow == null)
                {
                    problems++;
                    log.AppendLine(tag + " 设置面板里找不到「音量」行");
                }
                else
                {
                    Click(volRow.GetComponent<Button>());
                    Canvas.ForceUpdateCanvases();

                    if (!UiDropdown.IsOpen) { problems++; log.AppendLine(tag + " 设置里的「音量」点了不弹"); }
                    else
                    {
                        problems += CheckPopupInside(root, volRow, tag + " 音量", log);

                        var last = Find(root, "Item" + (UiDropdown.LastItemCount - 1));
                        if (last != null)
                        {
                            Click(last.GetComponent<Button>());
                            float expected = (UiDropdown.LastItemCount - 1) / 5f;
                            if (Mathf.Abs(GameSettings.Volume - expected) > 0.001f)
                            {
                                problems++;
                                log.AppendLine(tag + " 设置里选了「100%」，音量变成 " + GameSettings.Volume);
                            }
                        }
                        log.AppendLine(tag + " 设置行：共 " + UiDropdown.LastItemCount + " 档，选中后音量="
                                       + Mathf.RoundToInt(GameSettings.Volume * 100f) + "%");
                    }
                }

                GameSettings.Volume = volumeBefore;
                GameSettings.Save();
            }
            catch (Exception e)
            {
                problems++;
                log.AppendLine(tag + " 自检本身崩了：" + e);
            }
            finally
            {
                UiDropdown.Close();
                UnityEngine.Object.DestroyImmediate(go);
            }

            return problems;
        }

        /// <summary>
        /// 弹层必须：①左边缘跟触发器对齐；②紧贴触发器下方（或上方，翻上去的情况）；
        /// ③整个在自己的画布里。
        ///
        /// 为什么不直接跟画布比坐标：触发器可能在**另一个 Canvas** 上（设置面板 200），
        /// 自检里画布尺寸是强设的，两个画布的换算会引入假的偏移。这里统一换算到弹层画布空间再比，
        /// 量的就是"菜单和按钮的相对关系"——这才是玩家真正能看出来的东西。
        /// </summary>
        private static int CheckPopupInside(RectTransform hudRoot, RectTransform trigger, string tag, StringBuilder log)
        {
            var popup = Find(hudRoot, "UiDropdown") as RectTransform;
            var list = popup != null ? Find(popup, "List") as RectTransform : null;
            if (list == null)
            {
                log.AppendLine(tag + " 找不到弹层 List");
                return 1;
            }

            var lb = RectTransformUtility.CalculateRelativeRectTransformBounds(popup, list);
            var tb = RectTransformUtility.CalculateRelativeRectTransformBounds(popup, trigger);
            Rect area = popup.rect;

            int problems = 0;

            if (Mathf.Abs(lb.min.x - tb.min.x) > 10f)
            {
                problems++;
                log.AppendLine(string.Format("{0} 弹层左边缘没和按钮对齐：弹层 {1:0}，按钮 {2:0}", tag, lb.min.x, tb.min.x));
            }

            // 贴着下方（lb.max.y ≈ tb.min.y）或者翻到上方（lb.min.y ≈ tb.max.y）
            float below = Mathf.Abs(lb.max.y - tb.min.y);
            float above = Mathf.Abs(lb.min.y - tb.max.y);
            if (Mathf.Min(below, above) > 10f)
            {
                problems++;
                log.AppendLine(string.Format("{0} 弹层没贴着按钮：下 {1:0} / 上 {2:0}", tag, below, above));
            }

            if (lb.min.x < area.xMin - 1.5f || lb.max.x > area.xMax + 1.5f ||
                lb.min.y < area.yMin - 1.5f || lb.max.y > area.yMax + 1.5f)
            {
                problems++;
                log.AppendLine(string.Format("{0} 弹层超出画布：x {1:0}..{2:0} y {3:0}..{4:0}（画布 x {5:0}..{6:0} y {7:0}..{8:0}）",
                    tag, lb.min.x, lb.max.x, lb.min.y, lb.max.y,
                    area.xMin, area.xMax, area.yMin, area.yMax));
            }

            return problems;
        }

        /// <summary>
        /// 选中面板在"没有选中"时是隐藏的，里面一个字的排版都量不到。
        /// 这一遍真的造一队混合兵、真的选中，把面板里的文字和血条比例打出来 ——
        /// 这是玩家最常看的一块，不能只验证"它在屏幕上没压住别的东西"。
        /// </summary>
        private static int SelectionPass(StringBuilder log)
        {
            int problems = 0;

            var world = World.CreateDefault(96);
            var castle = world.NearestCastle(Team.Player, 0f, 0f);

            for (int i = 0; i < 3; i++)
                world.SpawnUnit(UnitType.Soldier, Team.Player, castle.X + 3f, castle.Z + i * 1.2f);
            for (int i = 0; i < 2; i++)
                world.SpawnUnit(UnitType.Archer, Team.Player, castle.X + 4.5f, castle.Z + i * 1.2f);

            var camGo = new GameObject("SelCam");
            var cam = camGo.AddComponent<Camera>();
            var sel = camGo.AddComponent<SelectionSystem>();
            sel.Init(cam, world);
            sel.SelectAllMilitary();

            var go = new GameObject("UiCheckSel");
            var hud = go.AddComponent<HudUI>();
            hud.Init(world, sel,
                t => _clicks++,
                b => _clicks++,
                () => _clicks++,
                t => _clicks++,
                () => _clicks++);

            go.SendMessage("Update", SendMessageOptions.DontRequireReceiver);

            var root = (RectTransform)hud.CanvasRoot;
            ForceCanvasSize(root, 1920f, 1080f);

            var panelT = Find(root, "SelPanel");
            if (panelT == null)
            {
                log.AppendLine("[选中面板] 找不到 SelPanel");
                UnityEngine.Object.DestroyImmediate(go);
                UnityEngine.Object.DestroyImmediate(camGo);
                return problems + 1;
            }

            log.AppendLine("[选中面板] 来源：" + (SelPanel.LastLoadFromPrefab
                ? "Prefab（Assets/Resources/" + SelPanel.PrefabPath + ".prefab）"
                : "代码现搭（没找到 Prefab，界面应该完全一样）"));
            log.AppendLine("[选中面板] 选中 " + sel.SelectedCount + " 个单位，面板可见=" + panelT.gameObject.activeSelf);
            if (!panelT.gameObject.activeSelf)
            {
                log.AppendLine("[选中面板] 选中了兵却没显示 —— 面板逻辑有问题");
                problems++;
            }

            // 血条比例对不对：满血应该 ≈ 1，受伤后按比例掉
            var fill = Find(root, "SelHpFill");
            if (fill != null)
            {
                var img = fill.GetComponent<Image>();
                if (img != null) log.AppendLine("[选中面板] 血条填充 = " + img.fillAmount.ToString("0.000") + "（满血应为 1）");
            }

            var texts = panelT.GetComponentsInChildren<TMP_Text>(true);
            log.AppendLine("[选中面板] 文字排版：");
            for (int i = 0; i < texts.Length; i++)
            {
                var t = texts[i];
                float need = t.preferredWidth;
                float box = t.rectTransform.rect.width;
                bool over = need > box + 2f;
                if (over) problems++;

                log.AppendLine(string.Format("    {0}{1}   需要 {2:0} / 有 {3:0}",
                    over ? "[超出] " : "", t.text.Replace("\n", "\\n"), need, box));
            }

            UnityEngine.Object.DestroyImmediate(go);
            UnityEngine.Object.DestroyImmediate(camGo);
            return problems;
        }

        private static int MainPass(StringBuilder log)
        {
            int problems = 0;

            var world = World.CreateDefault(96);

            // 造一个兵，"全军进攻"按钮才是可点状态（没兵时它是灰的，测不到点击）
            var home = world.NearestCastle(Team.Player, 0f, 0f);
            if (home != null) world.SpawnUnit(UnitType.Soldier, Team.Player, home.X + 4f, home.Z + 1f);

            // 挂一个 AI 并推进 40 秒：AI 情报面板要有真实数据才量得出文字宽度
            var ai = new SimpleAi(Team.Enemy);
            world.Ais.Add(ai);
            for (int i = 0; i < 40 * 20; i++) world.Tick(0.05f);

            // AI 情报面板最长的一行是"后期基地"：6 种建筑 + 4 个兵种 + Lv 标记。
            // 只在 40 秒的空基地上量，等于没量 —— 所以这里给它塞一套后期阵容，
            // 让 CheckTextWidth 量到的是真实的最长文本。
            var eHome = world.NearestCastle(Team.Enemy, 0f, 0f);
            if (eHome != null)
            {
                world.Map.WorldToCell(eHome.X, eHome.Z, out int ecx, out int ecy);
                world.PlaceBuilding(Team.Enemy, BuildingType.House, ecx + 3, ecy + 4, true);
                world.PlaceBuilding(Team.Enemy, BuildingType.House, ecx + 5, ecy + 4, true);
                world.PlaceBuilding(Team.Enemy, BuildingType.House, ecx + 7, ecy + 4, true);
                world.PlaceBuilding(Team.Enemy, BuildingType.Barracks, ecx - 5, ecy + 5, true);
                world.PlaceBuilding(Team.Enemy, BuildingType.Barracks, ecx - 8, ecy + 5, true);
                world.PlaceBuilding(Team.Enemy, BuildingType.Farm, ecx + 2, ecy - 5, true);
                world.PlaceBuilding(Team.Enemy, BuildingType.Farm, ecx + 5, ecy - 5, true);
                world.PlaceBuilding(Team.Enemy, BuildingType.Tower, ecx - 3, ecy + 3, true);
                world.PlaceBuilding(Team.Enemy, BuildingType.Warehouse, ecx - 3, ecy + 5, true);

                for (int i = 0; i < 6; i++)
                    world.SpawnUnit(UnitType.Soldier, Team.Enemy, eHome.X + 2f + i * 0.9f, eHome.Z + 7f);
                for (int i = 0; i < 4; i++)
                    world.SpawnUnit(UnitType.Archer, Team.Enemy, eHome.X + 2f + i * 0.9f, eHome.Z + 8f);
                for (int i = 0; i < 3; i++)
                    world.SpawnUnit(UnitType.Spearman, Team.Enemy, eHome.X + 2f + i * 0.9f, eHome.Z + 9f);
                for (int i = 0; i < 2; i++)
                    world.SpawnUnit(UnitType.Cavalry, Team.Enemy, eHome.X + 2f + i * 1.4f, eHome.Z + 10f);

                // 升级等级 2：让"升级 步兵 Lv2 …"这行走最长的分支
                world.Players[(int)Team.Enemy].UnitLevel[1] = 2;
                world.Players[(int)Team.Enemy].UnitLevel[2] = 2;
            }

            // 侦察情报行也要量一遍：四种兵都有、都是两位数、还带"几分钟前"，
            // 这是这一行最长的形态（以前只写骑兵/弓兵，短到永远不超框）。
            var pHome = world.NearestCastle(Team.Player, 0f, 0f);
            if (pHome != null && ai != null)
            {
                for (int i = 0; i < 12; i++)
                    world.SpawnUnit(UnitType.Soldier, Team.Player, pHome.X + 2f + (i % 4) * 0.8f, pHome.Z + 2f + (i / 4) * 0.8f);
                for (int i = 0; i < 10; i++)
                    world.SpawnUnit(UnitType.Archer, Team.Player, pHome.X + 6f + (i % 4) * 0.8f, pHome.Z + 2f + (i / 4) * 0.8f);
                for (int i = 0; i < 8; i++)
                    world.SpawnUnit(UnitType.Spearman, Team.Player, pHome.X + 10f + (i % 4) * 0.8f, pHome.Z + 2f + (i / 4) * 0.8f);
                for (int i = 0; i < 14; i++)
                    world.SpawnUnit(UnitType.Cavalry, Team.Player, pHome.X + 2f + (i % 5) * 0.8f, pHome.Z + 6f + (i / 5) * 0.8f);

                ai.DebugObserve(world, pHome.X + 6f, pHome.Z + 4f, 20f);
                world.Time += 95f;   // 让"几分钟前"那段也出现（最长的形态）
            }

            var go = new GameObject("UiCheck");

            // sel 传 null：本检查只关心布局和按钮，不碰框选逻辑
            var hud = go.AddComponent<HudUI>();
            hud.Init(world, null,
                t => _clicks++,
                b => _clicks++,
                () => _clicks++,
                t => _clicks++,
                () => _clicks++);

            // 顶部栏那几个按钮的回调是公开字段，点击时才读，所以 Init 之后再挂也有效
            hud.OnTogglePause = () => _clicks++;
            hud.OnSpeed = f => _clicks++;
            hud.OnQuit = () => _clicks++;
            hud.OnMainMenu = () => _clicks++;
            hud.OnSelectArmy = () => _clicks++;
            hud.OnSelectOnScreen = () => _clicks++;
            hud.OnCycleLabels = () => _clicks++;
            hud.OnOpenSettings = () => _clicks++;
            hud.OnAllAttack = () => _clicks++;
            hud.OnAllRetreat = () => _clicks++;
            hud.OnOpenEditor = () => _clicks++;
            hud.OnSellFood = () => _clicks++;
            hud.OnSellWood = () => _clicks++;

            var alert = go.AddComponent<AlertSystem>();
            alert.Init(world, null, null, hud.CanvasRoot, hud.Font);

            // 下拉弹层：真实游戏里 BattleBootstrap 会建，自检也要建，
            // 否则「速度」按钮点下去静默无反应（会被判成死按钮）
            UiDropdown.Init(hud.CanvasRoot, hud.Font);

            // 小地图也建出来：训练面板现在就在它正上方，这个间距只能量不能猜
            var camGo = new GameObject("CheckCamera");
            camGo.AddComponent<Camera>();
            var rig = camGo.AddComponent<CameraRig>();
            var minimap = go.AddComponent<Minimap>();
            minimap.Init(world, rig, null, (RectTransform)hud.CanvasRoot, new Vector2(-20f, 26f), 210f);

            var root = (RectTransform)hud.CanvasRoot;

            // 选择系统：训练面板"其他生产"那行点下去要真的切选中的建筑，
            // 所以这里挂一个真的 SelectionSystem 进 HUD（以前 hud.Init 传的是 null，点了也不会变）。
            var sel = go.AddComponent<SelectionSystem>();
            sel.Init(camGo.GetComponent<Camera>(), world);
            hud.SetSelection(sel);

            // 跑一帧 Update（SendMessage 能调私有方法）：让资源数字、选中面板、训练面板都真的跑一次
            Canvas.ForceUpdateCanvases();
            go.SendMessage("Update", SendMessageOptions.DontRequireReceiver);
            Canvas.ForceUpdateCanvases();

            log.AppendLine("[画布] " + root.rect.width.ToString("0") + " × " + root.rect.height.ToString("0")
                           + "（参考 1920×1080，按高度匹配）");
            log.AppendLine("[顶栏] 来源：" + (TopBar.LoadedFromPrefab
                ? "Prefab（Assets/Resources/" + TopBar.PrefabPath + ".prefab）"
                : "代码现搭（没找到 Prefab）"));
            log.AppendLine("[字体] " + (hud.Font != null ? hud.Font.name : "<null>"));

            problems += Probe(log, "按钮", CheckButtons(go, hud, log));
            problems += Probe(log, "暂停", CheckPauseLabel(root, hud, log));
            problems += Probe(log, "训练面板", CheckTrainPanel(root, go, world, sel, log));
            problems += Probe(log, "字体", CheckFonts(go, log));

            // AI 情报面板默认是关的，这里打开它 —— 开着的时候也要不压住别的东西
            hud.SetAiPanel(true);
            Canvas.ForceUpdateCanvases();

            // 批处理里画布尺寸由 Screen 决定（本机是 1440×1080），但玩家用的是 1920×1080。
            // 三个宽度都量一遍：批处理实际尺寸、目标分辨率、5:4 最窄情况。
            problems += Probe(log, "布局-实际", CheckBlocks(root, log, "批处理实际"));
            problems += Probe(log, "文字-实际", CheckTextWidth(go, log, "批处理实际"));

            ForceCanvasSize(root, 1920f, 1080f);
            problems += Probe(log, "布局-1920", CheckBlocks(root, log, "1920×1080 目标", true));
            problems += Probe(log, "文字-1920", CheckTextWidth(go, log, "1920×1080 目标"));

            ForceCanvasSize(root, 1350f, 1080f);
            problems += Probe(log, "布局-1350", CheckBlocks(root, log, "1350×1080 最窄（5:4）"));

            ForceCanvasSize(root, 1920f, 1080f);
            DumpBlocks(root, log);
            DumpChips(root, log);
            DumpText(root, log, "AiPanel", "[AI 情报]");

            // 清场：不留 GameObject 给后续可能同进程跑的东西
            UnityEngine.Object.DestroyImmediate(go);
            UnityEngine.Object.DestroyImmediate(camGo);
            return problems;
        }

        // ---------------- 0. 自定义参数面板 ----------------

        /// <summary>
        /// 参数面板是唯一一块"整屏模态 + 20 行 × 4 个控件"的界面：摆错一格就是截图里
        /// 那种"半列数字跑到屏幕外"。所以这里不看截图，直接建出来、打开、逐行量矩形、
        /// 逐类按钮点一遍。
        ///
        /// 顺带守两条容易改坏的：窗体必须**不透明**（半透明会把战场透上来），
        /// 行与行不许叠（LayoutGroup 一旦被手写坐标替换就会出这种问题）。
        /// </summary>
        private static int TuningPass(StringBuilder log)
        {
            int problems = 0;
            const string tag = "[参数面板]";

            // 自检不该弄脏玩家的自定义值：先备份 PlayerPrefs，跑完原样写回。
            var backup = new float[Tunables.Count];
            var had = new bool[Tunables.Count];
            for (int i = 0; i < Tunables.Count; i++)
            {
                had[i] = PlayerPrefs.HasKey(Tunables.Prefix + i);
                backup[i] = PlayerPrefs.GetFloat(Tunables.Prefix + i, 0f);
            }

            GameObject go = null;
            try
            {
                Tunables.Load();

                var world = World.CreateDefault(96);
                go = new GameObject("UiCheckTuning");
                var hud = go.AddComponent<HudUI>();
                hud.Init(world, null,
                    t => _clicks++, b => _clicks++, () => _clicks++, t => _clicks++, () => _clicks++);

                var panel = go.AddComponent<TuningPanel>();
                int restarts = 0;
                panel.Build(hud.CanvasRoot, hud.Font);
                panel.OnApplyRestart = () => restarts++;

                var root = (RectTransform)hud.CanvasRoot;
                ForceCanvasSize(root, 1920f, 1080f);

                panel.SetOpen(true);
                Canvas.ForceUpdateCanvases();

                log.AppendLine(tag + " 来源：" + (panel.LoadedFromPrefab
                    ? "Prefab（Assets/Resources/" + TuningPanel.PrefabPath + ".prefab）"
                    : "代码现搭（没找到 Prefab，界面应该完全一样）"));

                var win = Find(root, TuningPanel.WindowName);
                if (win == null)
                {
                    log.AppendLine(tag + " 找不到 " + TuningPanel.WindowName);
                    return problems + 1;
                }

                // ---- 1. 窗体几何 ----
                var wb = RectTransformUtility.CalculateRelativeRectTransformBounds(root, win);
                var winImg = win.GetComponent<Image>();
                log.AppendLine(string.Format(
                    "{0} 窗体 {1:0}×{2:0}  x {3:0}..{4:0}  y {5:0}..{6:0}  alpha {7:0.00}  画布 {8:0}×{9:0}",
                    tag, wb.size.x, wb.size.y, wb.min.x, wb.max.x, wb.min.y, wb.max.y,
                    winImg != null ? winImg.color.a : -1f, root.rect.width, root.rect.height));

                // 2026-12-11：参数面板改成三栏（参数 31 → 35 项），宽度随之 1020 → 1206。
                // 这里只守"别越界"：太窄会把数值框挤出去，太宽在 1440 屏上贴边。
                if (wb.size.x < 1000f || wb.size.x > 1300f)
                {
                    problems++;
                    log.AppendLine(tag + " 宽度应在 1000~1300 之间，实际 " + wb.size.x.ToString("0"));
                }
                if (wb.size.y < 420f || wb.size.y > 900f)
                {
                    problems++;
                    log.AppendLine(tag + " 高度异常 " + wb.size.y.ToString("0") + "（应在 420..900 之间）");
                }
                float cx = (wb.min.x + wb.max.x) * 0.5f;
                if (Mathf.Abs(cx - root.rect.center.x) > 2f)
                {
                    problems++;
                    log.AppendLine(tag + " 没有水平居中：中心 " + cx.ToString("0") + "，画布中心 " + root.rect.center.x.ToString("0"));
                }
                if (winImg == null || winImg.color.a < 0.99f)
                {
                    problems++;
                    log.AppendLine(tag + " 窗体不是不透明的 —— 会透出后面的战场");
                }

                // 遮罩要盖满整屏，否则边角的 HUD 按钮还能点
                var dim = Find(root, "Dim");
                if (dim == null)
                {
                    problems++;
                    log.AppendLine(tag + " 缺少全屏遮罩 Dim");
                }
                else
                {
                    var db = RectTransformUtility.CalculateRelativeRectTransformBounds(root, dim);
                    if (db.size.x < root.rect.width - 1f || db.size.y < root.rect.height - 1f)
                    {
                        problems++;
                        log.AppendLine(string.Format("{0} 遮罩没盖满画布：{1:0}×{2:0}", tag, db.size.x, db.size.y));
                    }
                    else
                    {
                        var dImg = dim.GetComponent<Image>();
                        if (dImg == null || !dImg.raycastTarget)
                        {
                            problems++;
                            log.AppendLine(tag + " 遮罩不吃点击（后面半屏的按钮会漏点）");
                        }
                    }
                }

                // ---- 2. 逐行量 ----
                var rows = new List<Rect>();
                var rowNames = new List<string>();
                var valueTexts = new TMP_Text[Tunables.Count];

                for (int i = 0; i < Tunables.Count; i++)
                {
                    string name = TuningPanel.RowPrefix + Tunables.Labels[i];
                    var row = Find(root, name);
                    if (row == null)
                    {
                        problems++;
                        log.AppendLine(tag + " 缺行 " + name);
                        continue;
                    }

                    var rb = RectTransformUtility.CalculateRelativeRectTransformBounds(root, row);
                    var rr = new Rect(rb.min.x, rb.min.y, rb.size.x, rb.size.y);

                    if (rr.xMin < wb.min.x - 0.5f || rr.xMax > wb.max.x + 0.5f ||
                        rr.yMin < wb.min.y - 0.5f || rr.yMax > wb.max.y + 0.5f)
                    {
                        problems++;
                        log.AppendLine(string.Format(
                            "{0} {1} 跑出窗体：x {2:0}..{3:0} y {4:0}..{5:0}（窗体 x {6:0}..{7:0} y {8:0}..{9:0}）",
                            tag, name, rr.xMin, rr.xMax, rr.yMin, rr.yMax,
                            wb.min.x, wb.max.x, wb.min.y, wb.max.y));
                    }

                    for (int j = 0; j < rows.Count; j++)
                    {
                        if (!rows[j].Overlaps(rr)) continue;
                        problems++;
                        log.AppendLine(tag + " 两行叠在一起：" + rowNames[j] + " / " + name);
                    }

                    rows.Add(rr);
                    rowNames.Add(name);

                    // 行内三块：名称 / 数值 / 两个按钮
                    var value = Find(row, "Value") as RectTransform;
                    if (value == null)
                    {
                        problems++;
                        log.AppendLine(tag + " " + name + " 里没有 Value");
                    }
                    else
                    {
                        var vt = value.GetComponent<TMP_Text>();
                        valueTexts[i] = vt;

                        var vb = RectTransformUtility.CalculateRelativeRectTransformBounds(root, value);
                        if (vb.min.x < rb.min.x - 0.5f || vb.max.x > rb.max.x + 0.5f)
                        {
                            problems++;
                            log.AppendLine(tag + " " + name + " 的数值跑到行外");
                        }
                        if (vt == null || string.IsNullOrEmpty(vt.text))
                        {
                            problems++;
                            log.AppendLine(tag + " " + name + " 的数值是空的");
                        }
                        else if (vt.preferredWidth > value.rect.width + 2f)
                        {
                            problems++;
                            log.AppendLine(string.Format("{0} {1} 数值「{2}」需要 {3:0}，只有 {4:0}",
                                tag, name, vt.text, vt.preferredWidth, value.rect.width));
                        }
                    }

                    var label = Find(row, "Label") as RectTransform;
                    var lt = label != null ? label.GetComponent<TMP_Text>() : null;
                    if (lt == null || string.IsNullOrEmpty(lt.text))
                    {
                        problems++;
                        log.AppendLine(tag + " " + name + " 里没有名称文字");
                    }
                    else if (lt.preferredWidth > label.rect.width + 2f)
                    {
                        problems++;
                        log.AppendLine(string.Format("{0} {1} 名称「{2}」需要 {3:0}，只有 {4:0}",
                            tag, name, lt.text, lt.preferredWidth, label.rect.width));
                    }

                    CheckRowButton(root, row, "Minus", rr, tag, ref problems, log);
                    CheckRowButton(root, row, "Plus", rr, tag, ref problems, log);
                }

                if (rows.Count != Tunables.Count)
                {
                    problems++;
                    log.AppendLine(tag + " 行数不对：应有 " + Tunables.Count + " 行，实际 " + rows.Count);
                }
                else
                {
                    log.AppendLine(tag + " 共 " + rows.Count + " 行，行高 " + rows[0].height.ToString("0")
                                   + "，行宽 " + rows[0].width.ToString("0") + "，无重叠、全部在窗体内");
                }

                // 游戏速度那一行：2026-12-11 从设置面板挪到这里，而且面板是**从 Prefab 加载**的，
                // 代码改了不重跑 Prefab Builder 就等于没改（这次就是这么翻车的），所以必须有判据。
                var speedRow = Find(panel.transform, "SpeedRow");
                if (speedRow == null || !speedRow.gameObject.activeSelf)
                {
                    problems++;
                    log.AppendLine(tag + " 找不到「游戏速度」那一行（改完要重跑 TuningPrefabBuilder）");
                }
                else
                {
                    var sb = RectTransformUtility.CalculateRelativeRectTransformBounds(panel.transform, speedRow);
                    if (sb.size.x < 50f || sb.size.y < 10f)
                    {
                        problems++;
                        log.AppendLine(tag + " 「游戏速度」行尺寸不对：" + sb.size.ToString("F1"));
                    }

                    // 2026-12-11 玩家要求"速度像别的参数一样能自己填"：这一行必须有输入框，
                    // 点 − / + 要真的改 GameSettings.Speed（不是只改界面上的字）。
                    var sv = Find(speedRow, "Value");
                    var sInput = sv != null ? sv.GetComponent<TMP_InputField>() : null;
                    if (sInput == null)
                    {
                        problems++;
                        log.AppendLine(tag + " 「游戏速度」没有输入框（应该是和别的行一样的 TMP_InputField）");
                    }
                    else
                    {
                        float before = GameSettings.Speed;
                        Click(FindButton(panel.transform, "SpeedRow", "Plus"));
                        float plus = GameSettings.Speed;
                        Click(FindButton(panel.transform, "SpeedRow", "Minus"));
                        float back = GameSettings.Speed;
                        GameSettings.SetSpeed(before);

                        if (plus <= before + 0.001f || Mathf.Abs(back - before) > 0.001f)
                        {
                            problems++;
                            log.AppendLine(string.Format("{0} 「游戏速度」步进不对：{1:0.00} → + {2:0.00} → − {3:0.00}",
                                tag, before, plus, back));
                        }
                        else
                        {
                            log.AppendLine(string.Format("{0} 「游戏速度」行：{1:0}×{2:0}，可输入（步长 {3:0.00}，{4:0.00} → {5:0.00}）",
                                tag, sb.size.x, sb.size.y, GameSettings.SpeedStep, before, plus));
                        }
                    }
                }

                // ---- 3. 加减真的改值、改过的值会变色 ----
                int id = Tunables.IdStartGold;
                var gold = valueTexts[id];
                if (gold != null)
                {
                    string before = gold.text;
                    Color baseColor = gold.color;

                    Click(FindButton(root, TuningPanel.RowPrefix + Tunables.Labels[id], "Minus"));
                    string afterMinus = gold.text;

                    Click(FindButton(root, TuningPanel.RowPrefix + Tunables.Labels[id], "Plus"));
                    string afterPlus = gold.text;

                    log.AppendLine(tag + " 「" + Tunables.Labels[id] + "」" + before + " → − " + afterMinus
                                   + " → + " + afterPlus);

                    if (afterMinus == before)
                    {
                        problems++;
                        log.AppendLine(tag + " 点 − 没有任何变化");
                    }
                    if (afterPlus != before)
                    {
                        problems++;
                        log.AppendLine(tag + " 点 + 没回到原值");
                    }

                    Click(FindButton(root, TuningPanel.RowPrefix + Tunables.Labels[id], "Minus"));
                    if (gold.color == baseColor)
                    {
                        problems++;
                        log.AppendLine(tag + " 改过的值没有变色，看不出哪些项被改过");
                    }
                    Click(FindButton(root, TuningPanel.RowPrefix + Tunables.Labels[id], "Plus"));

                    if (gold.color != baseColor)
                    {
                        problems++;
                        log.AppendLine(tag + " 值改回默认后颜色没恢复");
                    }
                }

                // ---- 4. 恢复默认 / 应用并重开 / 关闭 / 点遮罩关闭 ----
                int beforeInteraction = problems;
                Click(FindButton(root, TuningPanel.RowPrefix + Tunables.Labels[0], "Minus"));
                Click(FindButton(root, TuningPanel.RowPrefix + Tunables.Labels[1], "Minus"));

                var reset = FindButton(root, "Footer", "Reset");
                if (reset == null) { problems++; log.AppendLine(tag + " 找不到「恢复默认」"); }
                else
                {
                    Click(reset);
                    bool allDefault = true;
                    for (int i = 0; i < Tunables.Count; i++)
                        if (Mathf.Abs(Tunables.Value[i] - Tunables.Default[i]) > 0.0005f) allDefault = false;

                    if (!allDefault) { problems++; log.AppendLine(tag + " 「恢复默认」没有把 " + Tunables.Count + " 项全部复位"); }
                    else log.AppendLine(tag + " 「恢复默认」把 " + Tunables.Count + " 项全部复位");
                }

                var apply = FindButton(root, "Footer", "Apply");
                if (apply == null) { problems++; log.AppendLine(tag + " 找不到「应用并重开」"); }
                else
                {
                    Click(apply);
                    if (restarts != 1) { problems++; log.AppendLine(tag + " 「应用并重开」没触发重开回调"); }
                    if (panel.IsOpen) { problems++; log.AppendLine(tag + " 「应用并重开」之后面板没关"); }
                }

                panel.SetOpen(true);
                Canvas.ForceUpdateCanvases();
                if (!panel.IsOpen) { problems++; log.AppendLine(tag + " 面板打不开"); }

                var closeAll = FindButton(root, "Footer", "CloseAll");
                if (closeAll == null) { problems++; log.AppendLine(tag + " 找不到「关闭」"); }
                else Click(closeAll);
                if (panel.IsOpen) { problems++; log.AppendLine(tag + " 「关闭」没关掉面板"); }

                panel.SetOpen(true);
                var closeX = FindButton(Find(root, TuningPanel.WindowName), "Header", "Close");
                if (closeX == null) { problems++; log.AppendLine(tag + " 标题栏没有关闭按钮"); }
                else Click(closeX);
                if (panel.IsOpen) { problems++; log.AppendLine(tag + " 标题栏 × 没关掉面板"); }

                panel.SetOpen(true);
                var dimBtn = Find(root, "Dim");
                if (dimBtn != null && dimBtn.GetComponent<Button>() != null) Click(dimBtn.GetComponent<Button>());
                if (panel.IsOpen) { problems++; log.AppendLine(tag + " 点遮罩没关掉面板"); }

                // ---- 5. 文字不许溢出 + 层级打出来 ----
                problems += CheckTextWidth(go, log, tag);
                DumpPanel(root, log);

                log.AppendLine(tag + " 交互项检查完毕（" + (problems - beforeInteraction) + " 个问题）");
            }
            catch (Exception e)
            {
                problems++;
                log.AppendLine(tag + " 自检本身崩了：" + e);
            }
            finally
            {
                if (go != null) UnityEngine.Object.DestroyImmediate(go);

                // 把玩家的自定义值原样写回，并让 Sim 重新读一次
                for (int i = 0; i < Tunables.Count; i++)
                {
                    if (had[i]) PlayerPrefs.SetFloat(Tunables.Prefix + i, backup[i]);
                    else PlayerPrefs.DeleteKey(Tunables.Prefix + i);
                }
                PlayerPrefs.Save();
                Tunables.Load();
            }

            return problems;
        }

        private static void CheckRowButton(RectTransform root, Transform row, string buttonName, Rect rowRect,
                                           string tag, ref int problems, StringBuilder log)
        {
            var t = Find(row, buttonName);
            if (t == null)
            {
                problems++;
                log.AppendLine(tag + " " + row.name + " 缺 " + buttonName);
                return;
            }

            var b = t.GetComponent<Button>();
            if (b == null || !b.interactable)
            {
                problems++;
                log.AppendLine(tag + " " + row.name + " 的 " + buttonName + " 点不动");
            }

            var bb = RectTransformUtility.CalculateRelativeRectTransformBounds(root, t);
            if (bb.min.x < rowRect.xMin - 0.5f || bb.max.x > rowRect.xMax + 0.5f ||
                bb.min.y < rowRect.yMin - 0.5f || bb.max.y > rowRect.yMax + 0.5f)
            {
                problems++;
                log.AppendLine(tag + " " + row.name + " 的 " + buttonName + " 在行外");
            }
        }

        private static void Click(Button b)
        {
            if (b == null) return;
            var ped = new PointerEventData(EventSystem.current);
            ped.button = PointerEventData.InputButton.Left;
            ExecuteEvents.Execute(b.gameObject, ped, ExecuteEvents.pointerClickHandler);
        }

        private static Button FindButton(Transform root, string parentName, string buttonName)
        {
            if (root == null) return null;
            var parent = Find(root, parentName);
            if (parent == null) return null;
            var t = Find(parent, buttonName);
            return t != null ? t.GetComponent<Button>() : null;
        }

        /// <summary>把面板层级打出来：这类"容器套容器"的结构，看一眼名字和尺寸就知道对不对。</summary>
        private static void DumpPanel(RectTransform root, StringBuilder log)
        {
            var panel = Find(root, TuningPanel.RootName);
            if (panel == null) { log.AppendLine("[参数面板] 层级 <找不到>"); return; }

            log.AppendLine("[参数面板] 层级（名字 × 尺寸）：");
            DumpTree(root, panel, log, 1, 4);
        }

        private static void DumpTree(RectTransform root, Transform t, StringBuilder log, int depth, int maxDepth)
        {
            var rt = t as RectTransform;
            string size = rt != null ? rt.rect.width.ToString("0") + "×" + rt.rect.height.ToString("0") : "?";
            log.AppendLine(new string(' ', depth * 2) + t.name + "  " + size);

            bool isRow = t.name.StartsWith(TuningPanel.RowPrefix, StringComparison.Ordinal);
            if (depth >= maxDepth || isRow) return;

            for (int i = 0; i < t.childCount; i++) DumpTree(root, t.GetChild(i), log, depth + 1, maxDepth);
        }

        // ---------------- 1. 死按钮 ----------------

        private static int CheckButtons(GameObject go, HudUI hud, StringBuilder log)
        {
            var buttons = go.GetComponentsInChildren<Button>(true);
            int clickable = 0, dead = 0, skipped = 0;

            for (int i = 0; i < buttons.Length; i++)
            {
                var b = buttons[i];

                // 灰掉的是"设计上点不动"（买不起/没人口），隐藏的是"当前用不到"
                if (!b.isActiveAndEnabled) { skipped++; continue; }
                if (!b.interactable) { skipped++; continue; }

                clickable++;
                int before = _clicks;
                bool aiBefore = hud != null && hud.AiPanelOpen;
                bool dropBefore = UiDropdown.IsOpen;
                int cmdBefore = hud != null ? hud.CommandRowsState : 0;
                bool speedBefore = hud != null && hud.SpeedEditorOpen;

                var ped = new PointerEventData(EventSystem.current);
                ped.button = PointerEventData.InputButton.Left;
                ExecuteEvents.Execute(b.gameObject, ped, ExecuteEvents.pointerClickHandler);

                // "有反应"的三种表现：回调加了计数、界面状态真的变了（AI 情报走 ToggleAiPanel）、
                // 或者弹出了下拉（倍速按钮只开菜单，不经过任何 Action）
                bool reacted = _clicks != before
                               || (hud != null && hud.AiPanelOpen != aiBefore)
                               || (hud != null && hud.CommandRowsState != cmdBefore)
                               || (hud != null && hud.SpeedEditorOpen != speedBefore)
                               || UiDropdown.IsOpen != dropBefore;

                // 倍速输入框是浮层，留着会挡住后面按钮的点击
                if (hud != null && hud.SpeedEditorOpen) hud.CloseSpeedEditor();

                // 收起按钮会把那一行藏起来，后面的点击就点不到别的按钮了 —— 立刻展开回去
                if (hud != null && hud.CommandRowsState != cmdBefore) hud.ResetCommandRows();

                UiDropdown.Close();   // 弹层留在屏幕上会干扰后面的点击

                if (!reacted)
                {
                    dead++;
                    log.AppendLine("[死按钮] " + PathOf(b.transform) + "（按钮在，按下去什么也没发生）");
                }
            }

            log.AppendLine("[按钮] 可点 " + clickable + " 个 / 点了没反应 " + dead
                           + " 个 / 跳过（灰或隐藏）" + skipped + " 个");
            return dead;
        }

        // ---------------- 1b. 暂停按钮会不会跟着状态变 ----------------

        /// <summary>
        /// 暂停按钮上的字必须反映真实状态：暂停时显示「继续」，否则显示「暂停」。
        /// 以前打开设置会自动暂停，但按钮还写着「暂停」——界面在说谎，而这种错误
        /// 截图里看不出来（字都在）。这里直接把两种状态各写一次，读文字。
        /// </summary>
        /// <summary>
        /// 训练面板：主城造农民 + 两座兵营各造 1 个兵，面板上必须**同时**看得到，
        /// 而且"其他生产"里的小按钮点下去要真的切选中（2026-12-05 玩家报告：
        /// 一造农民，兵营里正在造的兵就从面板上消失了）。
        /// </summary>
        private static int CheckTrainPanel(RectTransform root, GameObject go, World world, SelectionSystem sel, StringBuilder log)
        {
            int problems = 0;

            var castle = world.NearestBuilding(Team.Player, BuildingType.Castle, 0f, 0f);
            if (castle == null)
            {
                log.AppendLine("[训练面板] 没有主城，跳过");
                return 0;
            }

            world.SetStartResources(Team.Player, 9999, 9999, 9999, 9999);
            // 这个世界的玩家人口早就被前面的检查占满了（48/15），先把上限抬起来，
            // 否则 CommandTrain 会被"人口已满"挡掉，测不到面板。
            world.Players[(int)Team.Player].PopCap += 200;

            var b1 = world.PlaceBuilding(Team.Player, BuildingType.Barracks, castle.CellX + 6, castle.CellZ + 2, true);
            var b2 = world.PlaceBuilding(Team.Player, BuildingType.Barracks, castle.CellX - 6, castle.CellZ + 5, true);
            if (b1 != null) b1.SetProgress(1f);
            if (b2 != null) b2.SetProgress(1f);

            if (b1 == null || b2 == null)
            {
                log.AppendLine("[训练面板] 兵营放不下（" + (b1 == null ? "1 " : "") + (b2 == null ? "2 " : "") + "），跳过");
                return 0;
            }

            world.CommandTrain(castle.Id, UnitType.Peasant);
            bool ok1 = world.CommandTrain(b1.Id, UnitType.Soldier);
            bool ok2 = world.CommandTrain(b2.Id, UnitType.Soldier);

            var ps = world.Players[(int)Team.Player];
            log.AppendLine("[训练面板] 诊断：金 " + ps.Gold + " 木 " + ps.Wood + " 食 " + ps.Food
                           + " 人口 " + ps.Pop + "/" + ps.PopCap
                           + " 兵营1 完成=" + b1.Complete + " 队列=" + b1.Queue.Count
                           + " 兵营2 完成=" + b2.Complete + " 队列=" + b2.Queue.Count
                           + " 结果 " + ok1 + "/" + ok2);

            Canvas.ForceUpdateCanvases();
            go.SendMessage("Update", SendMessageOptions.DontRequireReceiver);
            Canvas.ForceUpdateCanvases();

            var panelT = Find(root, "TrainPanel");
            if (panelT == null || !panelT.gameObject.activeSelf)
            {
                problems++;
                log.AppendLine("[训练面板] FAIL 排了三条训练，面板却没显示（队列 " + ok1 + "/" + ok2 + "）");
                return problems;
            }

            // 1) 标题必须写明在造什么（以前只写兵种，多兵营时分不清是哪座）
            string title = "";
            var texts = panelT.GetComponentsInChildren<TextMeshProUGUI>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                if (texts[i].text != null && texts[i].text.Contains("训练中")) { title = texts[i].text; break; }
            }
            if (title.Length == 0)
            {
                problems++;
                log.AppendLine("[训练面板] FAIL 找不到「训练中」标题");
            }
            else
            {
                log.AppendLine("[训练面板] 标题：" + title);
            }

            // 2) "其他生产"那行必须把另外两条列出来（主面板只显示一条）
            var rowT = Find(panelT, "TrainOthers");
            int chips = 0, labelled = 0;
            if (rowT != null && rowT.gameObject.activeSelf)
            {
                for (int i = 0; i < rowT.childCount; i++)
                {
                    var c = rowT.GetChild(i);
                    if (!c.gameObject.activeSelf) continue;
                    chips++;

                    var t = c.GetComponentInChildren<TextMeshProUGUI>(true);
                    if (t != null && !string.IsNullOrEmpty(t.text) && t.text.Contains("×")) labelled++;
                }
            }

            if (chips < 2)
            {
                problems++;
                log.AppendLine("[训练面板] FAIL 只看得到 " + chips + " 条其他生产（期望 2：两座兵营）"
                               + "，队列 主城=农民 兵营1=" + ok1 + " 兵营2=" + ok2);
            }
            else if (labelled < chips)
            {
                problems++;
                log.AppendLine("[训练面板] FAIL 有 " + (chips - labelled) + " 个小按钮没写兵种/数量");
            }
            else
            {
                log.AppendLine("[训练面板] 其他生产 " + chips + " 条，都有兵种和数量");
            }

            // 3) 点第一个小按钮 → 选中那座建筑
            if (chips > 0)
            {
                Transform first = null;
                for (int i = 0; i < rowT.childCount && first == null; i++)
                    if (rowT.GetChild(i).gameObject.activeSelf) first = rowT.GetChild(i);

                var btn = first != null ? first.GetComponent<Button>() : null;
                if (btn == null || !btn.interactable)
                {
                    problems++;
                    log.AppendLine("[训练面板] FAIL 小按钮不可点");
                }
                else
                {
                    int before = sel.SelectedBuildingId;
                    btn.onClick.Invoke();
                    Canvas.ForceUpdateCanvases();

                    if (sel.SelectedBuildingId == before || sel.SelectedBuildingId < 0)
                    {
                        problems++;
                        log.AppendLine("[训练面板] FAIL 点了小按钮选中没变（" + before + " → " + sel.SelectedBuildingId + "）");
                    }
                    else
                    {
                        log.AppendLine("[训练面板] 点小按钮 → 选中建筑 " + sel.SelectedBuildingId + "（之前 " + before + "）");
                    }
                }
            }

            return problems;
        }

        private static int CheckPauseLabel(RectTransform root, HudUI hud, StringBuilder log)
        {
            var btn = Find(root, "Top.暂停");
            var label = btn != null ? btn.GetComponentInChildren<TMP_Text>() : null;
            if (label == null)
            {
                log.AppendLine("[暂停按钮] 找不到 Top.暂停 上的文字");
                return 1;
            }

            hud.SetPaused(true);
            string whenPaused = label.text;
            hud.SetPaused(false);
            string whenRunning = label.text;

            bool ok = whenPaused == "继续" && whenRunning == "暂停";
            log.AppendLine("[暂停按钮] 暂停时「" + whenPaused + "」/ 运行中「" + whenRunning + "」"
                           + (ok ? "" : "  ← 应该分别是「继续」「暂停」"));
            return ok ? 0 : 1;
        }

        // ---------------- 2. 字体 ----------------

        private static int CheckFonts(GameObject go, StringBuilder log)
        {
            var texts = go.GetComponentsInChildren<TMP_Text>(true);
            int noFont = 0;
            for (int i = 0; i < texts.Length; i++)
            {
                if (texts[i].font == null)
                {
                    noFont++;
                    log.AppendLine("[无字体] " + PathOf(texts[i].transform) + " 「" + Trim(texts[i].text) + "」");
                }
            }

            log.AppendLine("[文本] 共 " + texts.Length + " 个，无字体 " + noFont + " 个");
            return noFont;
        }

        // ---------------- 3. 重叠 / 出界 ----------------

        /// <summary>
        /// 把画布强制成指定逻辑尺寸再重新排版。
        /// CanvasScaler 会跟着 Screen 走，批处理里 Screen 不是玩家分辨率，所以先关掉它。
        /// </summary>
        private static void ForceCanvasSize(RectTransform root, float w, float h)
        {
            var scaler = root.GetComponent<CanvasScaler>();
            if (scaler != null) scaler.enabled = false;

            root.sizeDelta = new Vector2(w, h);
            Canvas.ForceUpdateCanvases();
        }

        private static int CheckBlocks(RectTransform root, StringBuilder log, string tag, bool checkAllButtons = false)
        {
            int problems = 0;
            int before = problems;

            var found = new List<string>();
            var bounds = new Dictionary<string, Bounds>();

            for (int i = 0; i < Blocks.Length; i++)
            {
                var t = Find(root, Blocks[i]);
                if (t == null)
                {
                    problems++;
                    log.AppendLine("[缺元素] 找不到 " + Blocks[i]);
                    continue;
                }
                found.Add(Blocks[i]);
                bounds[Blocks[i]] = RectTransformUtility.CalculateRelativeRectTransformBounds(root, t);
            }

            // 两两重叠
            for (int i = 0; i < found.Count; i++)
            {
                for (int j = i + 1; j < found.Count; j++)
                {
                    string a = found[i], b = found[j];
                    if (IsAllowedOverlap(a, b)) continue;
                    if (!bounds[a].Intersects(bounds[b])) continue;

                    problems++;
                    log.AppendLine("[重叠] " + tag + "：" + a + " 与 " + b + "（设计上不该压住）");
                }
            }

            // 出界
            Rect canvas = root.rect;
            for (int i = 0; i < found.Count; i++)
            {
                var bb = bounds[found[i]];
                const float tol = 1.5f;
                if (bb.min.x < canvas.xMin - tol || bb.max.x > canvas.xMax + tol ||
                    bb.min.y < canvas.yMin - tol || bb.max.y > canvas.yMax + tol)
                {
                    problems++;
                    log.AppendLine("[出界] " + tag + "：" + found[i] + " 超出画布 "
                                   + canvas.width.ToString("0") + "×" + canvas.height.ToString("0"));
                }
            }

            if (problems == before)
                log.AppendLine("[布局] " + tag + "：" + found.Count + " 块，无重叠、无出界");

            // 面板不许盖住按钮：这类问题在 Blocks 表里看不出来（按钮不是"块"），
            // 但实际体验就是"按钮还在，只是被一块半透明面板压住了"。
            string[] panels = { "SelPanel", "TrainPanel", "AlertBanner" };
            var buttonsAll = root.GetComponentsInChildren<Button>(true);
            int compared = 0, covered = 0;

            for (int p = 0; p < panels.Length; p++)
            {
                if (!bounds.ContainsKey(panels[p])) continue;

                var panelT = Find(root, panels[p]);
                if (panelT == null) continue;

                for (int i = 0; i < buttonsAll.Length; i++)
                {
                    var b = buttonsAll[i];
                    if (!b.isActiveAndEnabled) continue;
                    if (b.transform.IsChildOf(panelT)) continue;   // 面板自己的按钮不算

                    var bb = RectTransformUtility.CalculateRelativeRectTransformBounds(root, b.transform);
                    compared++;
                    if (!bounds[panels[p]].Intersects(bb)) continue;

                    covered++;
                    problems++;
                    log.AppendLine("[面板压按钮] " + tag + "：" + panels[p] + " 盖住了 " + PathOf(b.transform));
                }
            }

            // 打印比较次数：全绿时也要能看出这条规则真的跑过，而不是空转
            log.AppendLine("[面板压按钮] " + tag + "：比较 " + compared + " 组，压住 " + covered + " 组");

            // 所有按钮都不许跑到画布外面（只在目标分辨率下检查：
            // 更窄的屏幕上底栏本来就放不下，那属于"只支持 16:9"的已知限制）
            if (checkAllButtons)
            {
                var all = root.GetComponentsInChildren<Button>(true);
                for (int i = 0; i < all.Length; i++)
                {
                    var b = all[i];
                    if (!b.isActiveAndEnabled) continue;
                    var bb = RectTransformUtility.CalculateRelativeRectTransformBounds(root, b.transform);
                    if (bb.min.x < canvas.xMin - 1.5f || bb.max.x > canvas.xMax + 1.5f ||
                        bb.min.y < canvas.yMin - 1.5f || bb.max.y > canvas.yMax + 1.5f)
                    {
                        problems++;
                        log.AppendLine("[按钮出界] " + PathOf(b.transform)
                                       + string.Format("  x {0:0}..{1:0}（画布 {2:0}..{3:0}）",
                                           bb.min.x, bb.max.x, canvas.xMin, canvas.xMax));
                    }
                }
            }

            return problems;
        }

        private static bool IsAllowedOverlap(string a, string b)
        {
            for (int i = 0; i < AllowedOverlaps.GetLength(0); i++)
            {
                if (Matches(AllowedOverlaps[i, 0], a) && Matches(AllowedOverlaps[i, 1], b)) return true;
                if (Matches(AllowedOverlaps[i, 0], b) && Matches(AllowedOverlaps[i, 1], a)) return true;
            }
            return false;
        }

        private static bool Matches(string pattern, string name)
        {
            if (pattern.EndsWith("*")) return name.StartsWith(pattern.Substring(0, pattern.Length - 1), StringComparison.Ordinal);
            return pattern == name;
        }

        // ---------------- 4. 文本超出自己的框 ----------------

        private static int CheckTextWidth(GameObject go, StringBuilder log, string tag)
        {
            var texts = go.GetComponentsInChildren<TMP_Text>(true);

            float worst = 0f;
            string worstDesc = null;

            for (int i = 0; i < texts.Length; i++)
            {
                var t = texts[i];
                if (!t.gameObject.activeInHierarchy) continue;

                string s = t.text;
                if (string.IsNullOrEmpty(s)) continue;

                // 这两行是刻意允许溢出的调试/帮助文字
                if (s.Contains("左键框选")) continue;
                if (s.Contains("FPS")) continue;

                float box = t.rectTransform.rect.width;
                if (box <= 0.5f) continue;

                // 开了自适应的文字（资源数字：上限一直显示之后会长到 14 个字）不会溢出，
                // TMP 会自己缩字号 —— 这里跳过，否则每次都要按最大字号算一遍 preferredWidth。
                if (t.enableAutoSizing) continue;

                float need = t.preferredWidth;
                if (need > box + 2f && need - box > worst)
                {
                    worst = need - box;
                    worstDesc = PathOf(t.transform) + " 「" + Trim(s) + "」需要 " + need.ToString("0")
                                + "，只有 " + box.ToString("0");
                }
            }

            if (worstDesc != null)
            {
                log.AppendLine("[文本超出] " + tag + "：" + worstDesc);
                return 1;
            }

            log.AppendLine("[文本宽度] " + tag + "：没有超出自己框的文本");
            return 0;
        }

        // ---------------- 输出 ----------------

        private static void DumpBlocks(RectTransform root, StringBuilder log)
        {
            log.AppendLine("[布局] 名字 / x 范围 / y 范围（画布坐标，左下为原点）");
            for (int i = 0; i < Blocks.Length; i++)
            {
                var t = Find(root, Blocks[i]);
                if (t == null) continue;

                var b = RectTransformUtility.CalculateRelativeRectTransformBounds(root, t);
                log.AppendLine(string.Format("    {0,-12} x {1,6:0} .. {2,6:0}   y {3,6:0} .. {4,6:0}",
                    Blocks[i], b.min.x, b.max.x, b.min.y, b.max.y));
            }
        }

        /// <summary>把某个面板里的文字打出来（含每行需要的宽度），验证内容真的填进去了。</summary>
        private static void DumpText(RectTransform root, StringBuilder log, string panelName, string tag)
        {
            var t = Find(root, panelName);
            if (t == null) { log.AppendLine(tag + " <找不到 " + panelName + ">"); return; }

            log.AppendLine(tag + " 内容：");
            var texts = t.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                var tt = texts[i];
                log.AppendLine(string.Format("    需要 {0:0} / 有 {1:0}  「{2}」",
                    tt.preferredWidth, tt.rectTransform.rect.width, tt.text.Replace("\n", " \\n ")));
            }
        }

        /// <summary>把资源栏里每个格子实际显示的文字打出来 —— 数字/收入格式对不对，这里最直接。</summary>
        private static void DumpChips(RectTransform root, StringBuilder log)
        {
            log.AppendLine("[资源栏] 实际显示的文字");
            string[] chips = { "Chip.金", "Chip.木", "Chip.食", "Chip.石", "Chip.人" };

            for (int i = 0; i < chips.Length; i++)
            {
                var t = Find(root, chips[i]);
                if (t == null) { log.AppendLine("    " + chips[i] + " : <找不到>"); continue; }

                var parts = new List<string>();
                var ts = t.GetComponentsInChildren<TMP_Text>(true);
                for (int k = 0; k < ts.Length; k++) parts.Add(ts[k].text);

                log.AppendLine("    " + chips[i] + " : " + string.Join(" | ", parts.ToArray()));
            }
        }

        // ---------------- 小工具 ----------------

        private static Transform Find(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var r = Find(root.GetChild(i), name);
                if (r != null) return r;
            }
            return null;
        }

        private static string PathOf(Transform t)
        {
            var sb = new StringBuilder(t.name);
            var p = t.parent;
            int guard = 0;
            while (p != null && guard++ < 6)
            {
                sb.Insert(0, p.name + "/");
                p = p.parent;
            }
            return sb.ToString();
        }

        private static string Trim(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("\n", "\\n");
            return s.Length <= 28 ? s : s.Substring(0, 28) + "…";
        }
    }
}
#endif
