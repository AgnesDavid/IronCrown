#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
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
            "CastleTrainPanel",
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
            { "CastleTrainPanel", "TrainPanel" }, // 主城农民面板在下方，兵营面板叠在其上时也不互相换位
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

            // 这个自检会点设置面板，SettingsPanel.ApplyAll 会把全部设置写回 PlayerPrefs。
            // 批处理不会走 BattleBootstrap 启动流程，静态字段原本是 C# 默认值；不先 Load
            // 就会把音量/外观/地图等 26 项全部覆盖成默认（2026-12-16 复查发现）。
            GameSettings.Load();

            // 每个 pass 的增量单独打出来：只报"共 N 个问题"时，日志里找不到是哪一段
            // （2026-12-11 就卡在这上面：明明每段都打印了成功行，却报 2 个问题）。
            problems += Step(log, "主界面", MainPass(log));
            problems += Step(log, "触摸界面", TouchPass(log));
            problems += Step(log, "触摸面板", TouchPanelPass(log));
            problems += Step(log, "地图编辑器触摸", EditorTouchPass(log));
            problems += Step(log, "字形", FontGlyphPass(log));
            problems += Step(log, "主题", ThemePass(log));
            problems += Step(log, "响应式", ResponsivePass(log));
            problems += Step(log, "选中面板", SelectionPass(log));
            problems += Step(log, "启动页", SplashPass(log));
            problems += Step(log, "回放", ReplayPass(log));
            problems += Step(log, "自定义音乐", MusicLibraryPass(log));
            problems += Step(log, "导入导出", TransferPass(log));
            problems += Step(log, "教程", TutorialPass(log));
            problems += Step(log, "参数面板", TuningPassTables(log));
            problems += Step(log, "设置面板", SettingsPass(log));
            problems += Step(log, "下拉菜单", DropdownPass(log));
            problems += Step(log, "结算面板", EndPass(log));
            problems += Step(log, "多阵营UI", MultiSideUiPass(log));
            problems += Step(log, "地图编辑器", EditorPass(log));
            return problems;
        }

        /// <summary>
        /// 2026-12-29：窗口过小时 CanvasScaler 会连字一起缩到看不清。
        /// 这里在无窗口环境验证“最小有效比例 0.75 + 固定布局下限 1700×960”的参考分辨率计算。
        /// </summary>
        private static int ResponsivePass(StringBuilder log)
        {
            int problems = 0;
            const string tag = "[响应式]";
            Vector2[] screens =
            {
                new Vector2(1920f, 1080f), new Vector2(1280f, 720f),
                new Vector2(1024f, 768f), new Vector2(2560f, 1440f),
            };
            foreach (var s in screens)
            {
                float match;
                Vector2 r = HudUI.ReferenceResolution(s.x, s.y, 0.9f, out match);
                float scale = Mathf.Pow(s.x / r.x, 1f - match) * Mathf.Pow(s.y / r.y, match);
                if (s.x == 1280f && (scale < 0.74f || r.x < 1699f || r.y < 959f))
                {
                    problems++;
                    log.AppendLine(tag + " 1280×720 最小可读缩放不对：" + r + " scale=" + scale.ToString("0.000"));
                }
                if (r.x < 1699f || r.y < 959f)
                {
                    problems++;
                    log.AppendLine(tag + " " + s.x + "×" + s.y + " 参考分辨率小于布局下限：" + r);
                }
                if (s.x == 1920f && (Mathf.Abs(r.x - 1920f / 0.9f) > 0.5f || Mathf.Abs(scale - 0.9f) > 0.001f))
                {
                    problems++;
                    log.AppendLine(tag + " 1920×1080 本来够清晰却被改动：" + r + " scale=" + scale.ToString("0.000"));
                }
                log.AppendLine(tag + " " + s.x + "×" + s.y + " → 参考 " + r.x.ToString("0") + "×" + r.y.ToString("0")
                               + "，有效比例 " + scale.ToString("0.00") + "（默认 90%）");
            }
            return problems;
        }

        // ---------------- 触摸界面（Android） ----------------

        /// <summary>
        /// 触摸模式（ForceTouch）在这里真的把 HUD 建出来：
        ///   顶栏 112 高、资源格/时钟/五个 104×96 按钮（含 AI 情报）两两不重叠（1600 与 1500 宽都量）；
///   右下角 5×3 命令卡（按钮 108×96，在 1080p/420dpi 手机上约 49×44dp）；
        ///   无选中 / 选中农民 / 放置 / 选中建筑 四种情境真的点一遍按钮；
        ///   小地图在左下、选中面板在左上，彼此不压。
        ///   桌面命令条/升级栏/训练面板在触摸下必须隐藏。
        /// </summary>
        private static int TouchPass(StringBuilder log)
        {
            const string tag = "[触摸]";
            int problems = 0;
            int oldScale = GameSettings.UiScaleIndex;
            bool oldTouch = DeviceInput.ForceTouch;
            bool oldDebug = GameSettings.ShowDebugInfo;
            DeviceInput.ForceTouch = true;
            GameSettings.UiScaleIndex = GameSettings.UiScales.Length - 1;
            GameSettings.ShowDebugInfo = true;   // 触摸 HUD 也必须显示空闲农民/FPS 状态行（0.322）

            GameObject host = null, camGo = null, splashGo = null;
            try
            {
                // 默认手机规格：2400×1080（20:9，420dpi）；参考分辨率应为 1600×900，缩放 1.2
                float match;
                Vector2 rf = HudUI.ReferenceResolution(2400f, 1080f, GameSettings.UiScale, out match);
                float sc = Mathf.Pow(2400f / rf.x, 1f - match) * Mathf.Pow(1080f / rf.y, match);
                if (Mathf.Abs(rf.x - 1600f) > 0.5f || Mathf.Abs(rf.y - 900f) > 0.5f
                    || Mathf.Abs(sc - 1.2f) > 0.01f)
                {
                    problems++;
                    log.AppendLine(tag + " 手机参考分辨率不对：" + rf + " scale=" + sc.ToString("0.000"));
                }
                if (GameSettings.DefaultUiScaleIndex != GameSettings.UiScales.Length - 1)
                {
                    problems++;
                    log.AppendLine(tag + " 触摸默认界面大小不是 120%");
                }
                log.AppendLine(tag + " 2400×1080 → 参考 " + rf.x.ToString("0") + "×" + rf.y.ToString("0")
                               + "，缩放 " + sc.ToString("0.00") + "（默认 120%）");

                var world = World.CreateDefault(96);
                var p = world.Players[(int)Team.Player];
                p.Gold += 1000;
                p.Wood += 1000;
                p.Food += 1000;
                p.Stone += 1000;
                var castle = world.NearestCastle(Team.Player, 0f, 0f);
                if (castle != null) world.SpawnUnit(UnitType.Soldier, Team.Player, castle.X + 3f, castle.Z + 1f);
                else { problems++; log.AppendLine(tag + " 默认世界没有我方主城"); }

                host = new GameObject("TouchUiCheck");
                camGo = new GameObject("TouchCheckCamera");
                var cam = camGo.AddComponent<Camera>();
                var rig = camGo.AddComponent<CameraRig>();
                var sel = host.AddComponent<SelectionSystem>();
                sel.Init(cam, world);
                int trainClicks = 0, placeClicks = 0, armyClicks = 0;
                float speedAsked = -1f;
                int rotL = 0, rotR = 0, tiltU = 0, tiltD = 0;
                var hud = host.AddComponent<HudUI>();
                hud.Init(world, sel,
                    t => trainClicks++,
                    b => { placeClicks++; sel.BeginPlace(b); },
                    () => { },
                    t => { },
                    () => { });
                hud.OnSelectArmy = () => armyClicks++;
                hud.OnSelectOnScreen = () => { };
                hud.OnAllAttack = () => { };
                hud.OnAllAttackSustained = () => { };
                hud.OnAllRetreat = () => { };
                hud.OnSellFood = () => { };
                hud.OnSellWood = () => { };
                hud.OnRotateLeft = () => { rotL++; if (rig != null) rig.ApplyTouchYaw(-rig.rotateStep); };
                hud.OnRotateRight = () => { rotR++; if (rig != null) rig.ApplyTouchYaw(rig.rotateStep); };
                hud.OnTiltUp = () => { tiltU++; if (rig != null) rig.ApplyTouchTilt(8f); };
                hud.OnTiltDown = () => { tiltD++; if (rig != null) rig.ApplyTouchTilt(-8f); };
                hud.OnTogglePause = () => { };
                hud.OnSpeed = f => { speedAsked = f; };
                hud.OnQuit = () => { };
                hud.OnMainMenu = () => { };
                hud.OnOpenSettings = () => { };
                hud.OnOpenEditor = () => { };
                hud.OnCycleLabels = () => { };
                UiDropdown.Init(hud.CanvasRoot, hud.Font);
                var minimap = host.AddComponent<Minimap>();
                minimap.Init(world, rig, sel, (RectTransform)hud.CanvasRoot, new Vector2(18f, 18f), Minimap.TouchBaseSize);

                var root = (RectTransform)hud.CanvasRoot;
                ForceCanvasSize(root, 1600f, 900f);
                PumpTouch(host);

                // ---- 顶栏 ----
                var top = Find(root, "TopBar") as RectTransform;
                if (top == null)
                {
                    problems++;
                    log.AppendLine(tag + " 找不到顶栏");
                }
                else if (Mathf.Abs(top.rect.height - TopBar.TouchBarHeight) > 1f)
                {
                    problems++;
                    log.AppendLine(tag + " 顶栏高度不是 " + TopBar.TouchBarHeight + "：" + top.rect.height.ToString("0"));
                }
                var q = Find(root, "Top.退出");
                if (q != null && q.gameObject.activeSelf) { problems++; log.AppendLine(tag + " 退出按钮应在触摸顶栏隐藏"); }
                q = Find(root, "Top.AI情报");
                if (q == null || !q.gameObject.activeSelf) { problems++; log.AppendLine(tag + " 触摸顶栏应显示 AI 情报按钮"); }

                // ---- 资源栏 / 状态行 / FPS（0.322：手机上也必须看得见）----
                if (top != null)
                {
                    string[] chips = { "Chip.金", "Chip.木", "Chip.食", "Chip.石", "Chip.人" };
                    Rect canvasRect = root.rect;
                    for (int i = 0; i < chips.Length; i++)
                    {
                        var chip = Find(root, chips[i]) as RectTransform;
                        if (chip == null || !chip.gameObject.activeSelf)
                        {
                            problems++;
                            log.AppendLine(tag + " 资源格缺失或隐藏：" + chips[i]);
                            continue;
                        }
                        Bounds cbb = RectBounds(root, chip);
                        if (cbb.min.x < canvasRect.xMin - 1f || cbb.max.x > canvasRect.xMax + 1f
                            || cbb.min.y < canvasRect.yMin - 1f || cbb.max.y > canvasRect.yMax + 1f)
                        {
                            problems++;
                            log.AppendLine(tag + " 资源格出界：" + chips[i]);
                        }
                        var amount = Find(chip, "Amount");
                        var at = amount != null ? amount.GetComponent<TextMeshProUGUI>() : null;
                        if (at == null || string.IsNullOrEmpty(at.text.Trim()))
                        {
                            problems++;
                            log.AppendLine(tag + " 资源数字为空：" + chips[i]);
                        }
                    }

                    var infoT = Find(root, "StatusInfo") as RectTransform;
                    var perfT = Find(root, "StatusPerf") as RectTransform;
                    var bgT = Find(root, "StatusBackdrop") as RectTransform;
                    if (infoT == null || perfT == null || bgT == null)
                    {
                        problems++;
                        log.AppendLine(tag + " 触摸 HUD 缺少空闲农民/调试状态行或底板");
                    }
                    else
                    {
                        hud.RefreshDebugInfo();
                        hud.SendMessage("RefreshTexts", SendMessageOptions.DontRequireReceiver);
                        Canvas.ForceUpdateCanvases();
                        var it = infoT.GetComponent<TextMeshProUGUI>();
                        var pt = perfT.GetComponent<TextMeshProUGUI>();
                        bool rowsOn = infoT.gameObject.activeSelf && perfT.gameObject.activeSelf
                                      && bgT.gameObject.activeSelf;
                        if (!rowsOn)
                        {
                            problems++;
                            log.AppendLine(tag + " 触摸 HUD 状态行被隐藏：info=" + infoT.gameObject.activeSelf
                                + " perf=" + perfT.gameObject.activeSelf + " bg=" + bgT.gameObject.activeSelf);
                        }
                        if (it == null || !it.text.Contains("空闲农民"))
                        {
                            problems++;
                            log.AppendLine(tag + " 触摸 HUD 第一行没有「空闲农民」：" + (it != null ? it.text : "<null>"));
                        }
                        if (pt == null || !pt.text.Contains("FPS(1s)"))
                        {
                            problems++;
                            log.AppendLine(tag + " 触摸 HUD 开了调试信息仍没有 FPS(1s)：" + (pt != null ? pt.text : "<null>"));
                        }
                        Bounds tb = RectBounds(root, top);
                        Bounds ib = RectBounds(root, infoT);
                        Bounds pb = RectBounds(root, perfT);
                        Bounds bb = RectBounds(root, bgT);
                        if (ib.max.y > tb.min.y + 1f || pb.max.y > tb.min.y + 1f || bb.max.y > tb.min.y + 1f)
                        {
                            problems++;
                            log.AppendLine(tag + " 触摸状态行压住顶栏");
                        }
                        if (ib.min.y < bb.min.y - 1f || pb.min.y < bb.min.y - 1f)
                        {
                            problems++;
                            log.AppendLine(tag + " 触摸状态行超出浅纸底板");
                        }
                        else
                        {
                            log.AppendLine(tag + " 触摸状态行：空闲农民/FPS 均显示；第一行 "
                                + it.fontSize.ToString("0") + " 号、调试行 " + pt.fontSize.ToString("0")
                                + " 号；底板高 " + bb.size.y.ToString("0"));
                        }

                        // 关掉调试信息：第二行收起，第一行和资源栏仍在。
                        GameSettings.ShowDebugInfo = false;
                        hud.RefreshDebugInfo();
                        Canvas.ForceUpdateCanvases();
                        if (perfT.gameObject.activeSelf || !infoT.gameObject.activeSelf || !bgT.gameObject.activeSelf)
                        {
                            problems++;
                            log.AppendLine(tag + " 关闭调试信息后状态行显隐不对：perf=" + perfT.gameObject.activeSelf
                                + " info=" + infoT.gameObject.activeSelf + " bg=" + bgT.gameObject.activeSelf);
                        }
                        GameSettings.ShowDebugInfo = true;
                        hud.RefreshDebugInfo();
                        Canvas.ForceUpdateCanvases();
                    }
                }

                string[] topItems =
                {
                    "Chip.金", "Chip.木", "Chip.食", "Chip.石", "Chip.人",
                    "Clock", "Peace", "Top.暂停", "Top.速度", "Top.AI情报", "Top.设置", "Top.主菜单",
                };
                problems += TouchOverlaps(root, topItems, 1600f, log, tag + " 顶栏(1600)");
                ForceCanvasSize(root, 1500f, 900f);
                problems += TouchOverlaps(root, topItems, 1500f, log, tag + " 顶栏(1500)");
                ForceCanvasSize(root, 1600f, 900f);
                var topButtonSize = Find(root, "Top.暂停") as RectTransform;
                if (topButtonSize != null)
                {
                    float w = topButtonSize.rect.width, h = topButtonSize.rect.height;
                    if (w < 100f || h < 95f)
                    {
                        problems++;
                        log.AppendLine(tag + " 顶栏按钮太小：" + w.ToString("0") + "×" + h.ToString("0"));
                    }
                    log.AppendLine(tag + " 顶栏按钮 " + w.ToString("0") + "×" + h.ToString("0")
                                   + " 单位 ≈ " + Dp(w).ToString("0") + "×" + Dp(h).ToString("0") + " dp（420dpi/1080p）");
                }

                // 0.325：手机上 AI 情报不能只靠 F3（没有键盘）。顶栏点开后应进入全屏滚动页，不压 HUD。
                {
                    var aiBtnRt = Find(root, "Top.AI情报") as RectTransform;
                    var aiBtn = aiBtnRt != null ? aiBtnRt.GetComponent<Button>() : null;
                    if (aiBtn == null)
                    {
                        problems++;
                        log.AppendLine(tag + " 找不到顶栏 AI 情报按钮");
                    }
                    else
                    {
                        Click(aiBtn);
                        PumpTouch(host);
                        var aiCanvas = Find(host.transform, "AiInfoCanvas") as RectTransform;
                        var aiRoot = Find(host.transform, "AiPanel") as RectTransform;
                        if (aiCanvas != null) { ForceCanvasSize(aiCanvas, 1600f, 900f); Canvas.ForceUpdateCanvases(); }
                        var aiView = aiRoot != null ? aiRoot.GetComponent<TouchPanelView>() : null;
                        if (aiView != null) { aiView.RefreshLayout(); Canvas.ForceUpdateCanvases(); }
                        if (!hud.AiPanelOpen || aiCanvas == null || !aiCanvas.gameObject.activeSelf
                            || aiRoot == null || !aiRoot.gameObject.activeSelf || aiView == null)
                        {
                            problems++;
                            log.AppendLine(tag + " 点 AI 情报按钮没有打开全屏面板：open=" + hud.AiPanelOpen
                                + " canvas=" + (aiCanvas != null) + " root=" + (aiRoot != null)
                                + " view=" + (aiView != null));
                        }
                        else
                        {
                            problems += TouchPanelWrapChecks(aiCanvas, aiRoot, TouchPanelView.AiZoom,
                                "AI 情报", true, log, tag);
                            var aiBack = Find(aiCanvas, "TouchPanelBack") as RectTransform;
                            if (aiBack != null)
                            {
                                Click(aiBack.GetComponent<Button>());
                                PumpTouch(host);
                                if (hud.AiPanelOpen || aiCanvas.gameObject.activeSelf)
                                {
                                    problems++;
                                    log.AppendLine(tag + " 点 AI 情报页返回后没有关掉");
                                }
                            }
                            log.AppendLine(tag + " AI 情报：触摸顶栏按钮可打开全屏滚动页，返回可关");
                        }
                    }
                }

                // ---- 倍速直接输入（0.322：手机上不再只有 0.5/1/2/4 四档下拉）----
                {
                    var speedBtnT = Find(root, "Top.速度") as RectTransform;
                    var speedBtn = speedBtnT != null ? speedBtnT.GetComponent<Button>() : null;
                    if (speedBtn == null) { problems++; log.AppendLine(tag + " 找不到顶栏速度按钮"); }
                    else
                    {
                        Click(speedBtn);
                        PumpTouch(host);
                        if (!hud.SpeedEditorOpen)
                        {
                            problems++;
                            log.AppendLine(tag + " 点速度按钮没有打开输入弹层");
                        }
                        var edit = Find(root, "SpeedEdit") as RectTransform;
                        var input = edit != null ? edit.GetComponentInChildren<TMP_InputField>(true) : null;
                        if (edit == null || input == null)
                        {
                            problems++;
                            log.AppendLine(tag + " 找不到触摸倍速输入弹层/输入框");
                        }
                        else
                        {
                            if (edit.rect.width < 600f || edit.rect.height < 240f || input.pointSize < 36)
                            {
                                problems++;
                                log.AppendLine(tag + " 触摸倍速弹层太小："
                                    + edit.rect.width.ToString("0") + "×" + edit.rect.height.ToString("0")
                                    + "，输入字号 " + input.pointSize.ToString("0"));
                            }
                            hud.SubmitSpeedEdit("7.5");
                            PumpTouch(host);
                            if (Mathf.Abs(speedAsked - 7.5f) > 0.001f || hud.SpeedEditorOpen)
                            {
                                problems++;
                                log.AppendLine(tag + " 直接输入 7.5 没有生效：值=" + speedAsked.ToString("0.##")
                                    + " open=" + hud.SpeedEditorOpen);
                            }
                            else
                            {
                                log.AppendLine(tag + " 倍速直接输入 7.5 生效；弹层 "
                                    + edit.rect.width.ToString("0") + "×" + edit.rect.height.ToString("0")
                                    + "、输入字号 " + input.pointSize.ToString("0"));
                            }
                        }

                        // 快捷档位仍在：重新打开后点 ×2。
                        speedAsked = -1f;
                        Click(speedBtn);
                        PumpTouch(host);
                        var edit2 = Find(root, "SpeedEdit") as RectTransform;
                        var b2 = edit2 != null ? TouchButtonByText(edit2, "×2") : null;
                        if (b2 != null)
                        {
                            Click(b2);
                            PumpTouch(host);
                            if (Mathf.Abs(speedAsked - 2f) > 0.001f)
                            {
                                problems++;
                                log.AppendLine(tag + " 倍速快捷档位 ×2 没有生效：" + speedAsked.ToString("0.##"));
                            }
                        }
                        else
                        {
                            problems++;
                            log.AppendLine(tag + " 倍速弹层缺少 ×2 快捷档");
                        }
                        hud.CloseSpeedEditor();
                        PumpTouch(host);
                    }
                }

                // ---- 命令卡 ----
                // ---- 手机镜头按钮：左转/右转/俯视+/俯视-（0.323）----
                {
                    var pad = Find(root, "TouchCameraPad") as RectTransform;
                    if (pad == null)
                    {
                        problems++;
                        log.AppendLine(tag + " 找不到手机镜头按钮组 TouchCameraPad");
                    }
                    else
                    {
                        Bounds pb = RectBounds(root, pad);
                        Rect cc = root.rect;
                        if (pb.min.x < cc.xMin - 1f || pb.max.x > cc.xMax + 1f
                            || pb.min.y < cc.yMin - 1f || pb.max.y > cc.yMax + 1f)
                        {
                            problems++;
                            log.AppendLine(tag + " 手机镜头按钮组出界");
                        }
                        string[] camNames = { "Cam.左转", "Cam.右转", "Cam.俯视+", "Cam.俯视-" };
                        for (int i = 0; i < camNames.Length; i++)
                        {
                            var cb = Find(root, camNames[i]) as RectTransform;
                            if (cb == null || cb.GetComponent<Button>() == null
                                || cb.rect.width < 100f || cb.rect.height < 90f)
                            {
                                problems++;
                                log.AppendLine(tag + " 镜头按钮缺失或太小：" + camNames[i]);
                            }
                        }
                        var mm = Find(root, "MinimapFrame") as RectTransform;
                        var sp = Find(root, "SelPanel") as RectTransform;
                        if (mm != null && pb.Intersects(RectBounds(root, mm)))
                        {
                            problems++;
                            log.AppendLine(tag + " 手机镜头按钮压住小地图（底 " + pb.min.y.ToString("0")
                                + " / 小地图顶 " + RectBounds(root, mm).max.y.ToString("0") + "）");
                        }
                        if (sp != null && pb.Intersects(RectBounds(root, sp)))
                        {
                            problems++;
                            log.AppendLine(tag + " 手机镜头按钮压住选中面板");
                        }

                        // 回调 + CameraRig 状态：左转 -22.5°、右转 +22.5°；俯视 +/-8°。
                        var bL = Find(root, "Cam.左转") as RectTransform;
                        var bR = Find(root, "Cam.右转") as RectTransform;
                        var bU = Find(root, "Cam.俯视+") as RectTransform;
                        var bD = Find(root, "Cam.俯视-") as RectTransform;
                        if (bL != null && bR != null && bU != null && bD != null)
                        {
                            float yaw0 = rig != null ? rig.YawTarget : 0f;
                            Click(bL.GetComponent<Button>());
                            float yaw1 = rig != null ? rig.YawTarget : 0f;
                            Click(bR.GetComponent<Button>());
                            float yaw2 = rig != null ? rig.YawTarget : 0f;
                            float pitch0 = rig != null ? rig.pitch : 0f;
                            Click(bU.GetComponent<Button>());
                            float pitch1 = rig != null ? rig.pitch : 0f;
                            Click(bD.GetComponent<Button>());
                            float pitch2 = rig != null ? rig.pitch : 0f;
                            bool ok = rotL == 1 && rotR == 1 && tiltU == 1 && tiltD == 1
                                      && Mathf.Abs(yaw1 - (yaw0 - rig.rotateStep)) < 0.01f
                                      && Mathf.Abs(yaw2 - yaw0) < 0.01f
                                      && Mathf.Abs(pitch1 - Mathf.Min(rig.maxPitch, pitch0 + 8f)) < 0.01f
                                      && Mathf.Abs(pitch2 - pitch0) < 0.01f;
                            if (!ok)
                            {
                                problems++;
                                log.AppendLine(tag + " 镜头按钮效果不对：rotL=" + rotL + " rotR=" + rotR
                                    + " tiltU=" + tiltU + " tiltD=" + tiltD
                                    + " yaw " + yaw0.ToString("0.0") + "→" + yaw1.ToString("0.0") + "→" + yaw2.ToString("0.0")
                                    + " pitch " + pitch0.ToString("0.0") + "→" + pitch1.ToString("0.0") + "→" + pitch2.ToString("0.0"));
                            }
                            else
                            {
                                log.AppendLine(tag + " 镜头按钮：" + pad.rect.width.ToString("0") + "×"
                                    + pad.rect.height.ToString("0") + "（4 个 100×92），左/右转 ±" + rig.rotateStep.ToString("0.#")
                                    + "°、俯仰 ±8° 生效");
                            }
                        }
                    }
                }

                // ---- 命令卡 ----
                var card = Find(root, "TouchCommandCard");
                if (card == null)
                {
                    problems++;
                    log.AppendLine(tag + " 找不到触摸命令卡");
                }
                else
                {
                    var cardRt = (RectTransform)card;
                    // 0.322：无选中时卡片默认收起，右下角常驻「命令 展开」按钮；点开后才出现无选中的常用命令。
                    if (card.gameObject.activeSelf || hud.TouchCardExpanded)
                    {
                        problems++;
                        log.AppendLine(tag + " 无选中时命令卡应默认收起，实际 active="
                            + card.gameObject.activeSelf + " expanded=" + hud.TouchCardExpanded);
                    }
                    var toggle = Find(root, "TouchCardToggle") as RectTransform;
                    if (toggle == null)
                    {
                        problems++;
                        log.AppendLine(tag + " 找不到常驻「命令 展开」按钮");
                    }
                    else
                    {
                        if (toggle.rect.width < 160f || toggle.rect.height < 90f)
                        {
                            problems++;
                            log.AppendLine(tag + " 命令展开按钮太小：" + toggle.rect.width.ToString("0")
                                + "×" + toggle.rect.height.ToString("0"));
                        }
                        var tbtn = toggle.GetComponent<Button>();
                        if (tbtn == null)
                        {
                            problems++;
                            log.AppendLine(tag + " 命令展开按钮没有 Button");
                        }
                        else
                        {
                            Click(tbtn);
                            PumpTouch(host);
                            if (!card.gameObject.activeSelf || !hud.TouchCardExpanded)
                            {
                                problems++;
                                log.AppendLine(tag + " 点「命令 展开」后命令卡没有出现：active="
                                    + card.gameObject.activeSelf + " expanded=" + hud.TouchCardExpanded);
                            }
                            log.AppendLine(tag + " 命令按钮：默认收起，点开后命令卡出现（"
                                + toggle.rect.width.ToString("0") + "×" + toggle.rect.height.ToString("0") + "）");
                        }
                    }
                    var buttons = card.GetComponentsInChildren<Button>(true);
                    if (buttons.Length != 15)
                    {
                        problems++;
                        log.AppendLine(tag + " 命令卡按钮数不是 15：" + buttons.Length);
                    }
                    if (Mathf.Abs(cardRt.rect.width - 592f) > 0.5f || Mathf.Abs(cardRt.rect.height - 362f) > 0.5f)
                    {
                        problems++;
                        log.AppendLine(tag + " 命令卡外框尺寸不对：" + cardRt.rect.width.ToString("0") + "×" + cardRt.rect.height.ToString("0"));
                    }
                    for (int i = 0; i < buttons.Length; i++)
                    {
                        var rt = (RectTransform)buttons[i].transform;
                        if (Mathf.Abs(rt.rect.width - 108f) > 0.5f || Mathf.Abs(rt.rect.height - 96f) > 0.5f)
                        {
                            problems++;
                            log.AppendLine(tag + " 命令卡按钮尺寸不对：" + rt.rect.width.ToString("0") + "×" + rt.rect.height.ToString("0"));
                            break;
                        }
                    }
                    Bounds cb = RectBounds(root, cardRt);
                    Rect canvas = root.rect;
                    if (cb.min.x < canvas.xMin - 1.5f || cb.max.x > canvas.xMax + 1.5f ||
                        cb.min.y < canvas.yMin - 1.5f || cb.max.y > canvas.yMax + 1.5f)
                    {
                        problems++;
                        log.AppendLine(tag + " 命令卡出界");
                    }
                    log.AppendLine(tag + " 命令卡 5×3 按钮 108×96 单位 ≈ "
                                   + Dp(108f).ToString("0") + "×" + Dp(96f).ToString("0") + " dp；"
                                   + "距左/下 " + (cb.min.x - canvas.xMin).ToString("0") + " / "
                                   + (cb.min.y - canvas.yMin).ToString("0"));

                    var cmd = Find(root, "CommandBar");
                    if (cmd != null && cmd.gameObject.activeSelf) { problems++; log.AppendLine(tag + " 桌面命令条没有隐藏"); }
                    var uh = Find(root, "UpgradeHeader");
                    if (uh != null && uh.gameObject.activeSelf) { problems++; log.AppendLine(tag + " 桌面升级栏没有隐藏"); }
                    var tp = Find(root, "TrainPanel");
                    if (tp != null && tp.gameObject.activeSelf) { problems++; log.AppendLine(tag + " 桌面训练面板没有隐藏"); }
                    var ctp = Find(root, "CastleTrainPanel");
                    if (ctp != null && ctp.gameObject.activeSelf) { problems++; log.AppendLine(tag + " 桌面主城训练面板没有隐藏"); }

                    var minT = Find(root, "MinimapFrame") as RectTransform;
                    if (minT != null)
                    {
                        Bounds mb = RectBounds(root, minT);
                        if (mb.Intersects(cb)) { problems++; log.AppendLine(tag + " 小地图与命令卡重叠"); }
                        if (mb.min.x - canvas.xMin > 80f || mb.min.y - canvas.yMin > 80f)
                        {
                            problems++;
                            log.AppendLine(tag + " 小地图应在左下角：距左 " + (mb.min.x - canvas.xMin).ToString("0")
                                           + " / 距下 " + (mb.min.y - canvas.yMin).ToString("0"));
                        }

                        // 0.325：取消反向补偿。小地图 Canvas 尺寸固定为 TouchBaseSize+12=272；
                        // “界面大小”通过 CanvasScaler 改变物理尺寸（120% 与 80% 的参考分辨率不同）。
                        int oldUi = GameSettings.UiScaleIndex;
                        GameSettings.UiScaleIndex = 0;
                        PumpTouch(host);
                        var mf80 = Find(root, "MinimapFrame") as RectTransform;
                        float w80 = mf80 != null ? mf80.rect.width : 0f;
                        float wantFrame = Minimap.TouchBaseSize + 12f;
                        if (mf80 == null || Mathf.Abs(w80 - wantFrame) > 1.5f)
                        {
                            problems++;
                            log.AppendLine(tag + " 80% 界面时小地图外框不对：外框 " + w80.ToString("0")
                                + "，应为 " + wantFrame.ToString("0") + "（TouchBaseSize+12）");
                        }
                        else
                        {
                            log.AppendLine(tag + " 小地图外框 " + w80.ToString("0")
                                + " 单位（TouchBaseSize=" + Minimap.TouchBaseSize.ToString("0")
                                + "；物理大小随界面大小变化）");
                        }
                        var pad80 = Find(root, "TouchCameraPad") as RectTransform;
                        float wantPadY = 18f + wantFrame + 10f;
                        if (pad80 == null || Mathf.Abs(pad80.anchoredPosition.y - wantPadY) > 1.5f)
                        {
                            problems++;
                            log.AppendLine(tag + " 80% 界面时镜头按钮没有贴在小地图上方：y="
                                + (pad80 != null ? pad80.anchoredPosition.y.ToString("0") : "null")
                                + "，应为 " + wantPadY.ToString("0"));
                        }
                        else if (mf80 != null && RectBounds(root, pad80).Intersects(RectBounds(root, mf80)))
                        {
                            problems++;
                            log.AppendLine(tag + " 80% 界面时镜头按钮压住小地图");
                        }
                        float m12, m08;
                        var ref12 = HudUI.ReferenceResolution(2400f, 1080f, 1.2f, out m12);
                        var ref08 = HudUI.ReferenceResolution(2400f, 1080f, 0.8f, out m08);
                        if (ref08.x <= ref12.x + 1f || Mathf.Abs(ref12.x - 1600f) > 0.5f)
                        {
                            problems++;
                            log.AppendLine(tag + " 界面大小没有改变参考分辨率：120%=" + ref12 + "，80%=" + ref08);
                        }
                        else
                        {
                            log.AppendLine(tag + " 界面大小：120% 参考 " + ref12.x.ToString("0") + "×"
                                + ref12.y.ToString("0") + " → 80% 参考 " + ref08.x.ToString("0") + "×"
                                + ref08.y.ToString("0") + "（物理缩放生效）");
                        }
                        GameSettings.UiScaleIndex = oldUi;
                        PumpTouch(host);
                    }

                    // 无选中 → 13 个按钮都亮，标题"命令"
                    var headerT = Find(card, "Text");
                    var header = headerT != null ? headerT.GetComponent<TextMeshProUGUI>() : null;
                    if (header == null || !header.text.StartsWith("命令", StringComparison.Ordinal))
                    {
                        problems++;
                        log.AppendLine(tag + " 无选中时命令卡标题不对：" + (header != null ? header.text : "<null>"));
                    }
                    int active0 = 0;
                    for (int i = 0; i < buttons.Length; i++) if (buttons[i].gameObject.activeInHierarchy) active0++;
                    if (active0 != 13)
                    {
                        problems++;
                        log.AppendLine(tag + " 无选中时应显示 13 个按钮，实际 " + active0);
                    }

                    // 点"框选" → 进入框选待命；再点一次 → 退出
                    var bBox = TouchButtonByText(card, "框选");
                    if (bBox == null) { problems++; log.AppendLine(tag + " 找不到「框选」按钮"); }
                    else
                    {
                        Click(bBox);
                        PumpTouch(host);
                        if (!sel.BoxSelectArmed)
                        {
                            problems++;
                            log.AppendLine(tag + " 点「框选」没有进入框选待命");
                        }
                        var bBox2 = TouchButtonByText(card, "框选");
                        if (bBox2 == null) { problems++; log.AppendLine(tag + " 进入框选后按钮不见了"); }
                        else
                        {
                            Click(bBox2);
                            PumpTouch(host);
                            if (sel.BoxSelectArmed)
                            {
                                problems++;
                                log.AppendLine(tag + " 再点「框选」没有退出");
                            }
                        }
                    }

                    // 点"农民" → 选中所有农民
                    var bPeasant = TouchButtonByText(card, "农民");
                    if (bPeasant == null) { problems++; log.AppendLine(tag + " 找不到「农民」按钮"); }
                    else
                    {
                        Click(bPeasant);
                        PumpTouch(host);
                        if (sel.SelectedCount <= 0)
                        {
                            problems++;
                            log.AppendLine(tag + " 点「农民」没有选中任何农民");
                        }
                        headerT = Find(card, "Text");
                        header = headerT != null ? headerT.GetComponent<TextMeshProUGUI>() : null;
                        if (header != null && !header.text.StartsWith("已选农民", StringComparison.Ordinal))
                        {
                            problems++;
                            log.AppendLine(tag + " 选中农民后标题不对：" + header.text);
                        }

                        // 点"兵营" → 进入放置
                        var bPlace = TouchButtonByText(card, "兵营");
                        if (bPlace == null) { problems++; log.AppendLine(tag + " 找不到「兵营」按钮"); }
                        else
                        {
                            Click(bPlace);
                            PumpTouch(host);
                            if (!sel.IsPlacing || sel.PlacingType != BuildingType.Barracks || placeClicks != 1)
                            {
                                problems++;
                                log.AppendLine(tag + " 点兵营没有进入放置：placing=" + sel.IsPlacing
                                               + " type=" + sel.PlacingType + " clicks=" + placeClicks);
                            }
                            headerT = Find(card, "Text");
                            header = headerT != null ? headerT.GetComponent<TextMeshProUGUI>() : null;
                            if (header != null && !header.text.StartsWith("放置", StringComparison.Ordinal))
                            {
                                problems++;
                                log.AppendLine(tag + " 放置模式标题不对：" + header.text);
                            }
                            var bCancel = TouchButtonByText(card, "取消放置");
                            if (bCancel == null) { problems++; log.AppendLine(tag + " 放置模式没有「取消放置」按钮"); }
                            else
                            {
                                Click(bCancel);
                                PumpTouch(host);
                                if (sel.IsPlacing)
                                {
                                    problems++;
                                    log.AppendLine(tag + " 点取消放置后还在放置");
                                }
                            }
                        }
                    }

                    // 点"全军"要真的走回调
                    sel.ClearSelection();
                    PumpTouch(host);
                    var bArmy = TouchButtonByText(card, "全军");
                    if (bArmy == null) { problems++; log.AppendLine(tag + " 找不到「全军」按钮"); }
                    else
                    {
                        Click(bArmy);
                        if (armyClicks != 1)
                        {
                            problems++;
                            log.AppendLine(tag + " 点全军没有触发回调：" + armyClicks);
                        }
                    }

                    // 选中主城 → 训练农民 + 选中面板在左上
                    if (castle != null)
                    {
                        sel.ClearSelection();
                        sel.SelectBuilding(castle.Id);
                        PumpTouch(host);
                        headerT = Find(card, "Text");
                        header = headerT != null ? headerT.GetComponent<TextMeshProUGUI>() : null;
                        if (header != null && !header.text.StartsWith("已选建筑", StringComparison.Ordinal))
                        {
                            problems++;
                            log.AppendLine(tag + " 选中建筑后标题不对：" + header.text);
                        }
                        var selT = Find(root, "SelPanel") as RectTransform;
                        if (selT == null || !selT.gameObject.activeSelf)
                        {
                            problems++;
                            log.AppendLine(tag + " 选中建筑后选中面板没有出现");
                        }
                        else
                        {
                            if (selT.anchorMin.y < 0.99f)
                            {
                                problems++;
                                log.AppendLine(tag + " 选中面板没有锚在左上");
                            }
                            Bounds sb = RectBounds(root, selT);
                            Bounds tb = top != null ? RectBounds(root, top) : default(Bounds);
                            if (top != null && sb.max.y > tb.min.y + 1f)
                            {
                                problems++;
                                log.AppendLine(tag + " 选中面板压住顶栏：面板顶 " + sb.max.y.ToString("0")
                                               + " / 顶栏底 " + tb.min.y.ToString("0"));
                            }
                            var statusBg2 = Find(root, "StatusBackdrop") as RectTransform;
                            if (statusBg2 != null && sb.max.y > RectBounds(root, statusBg2).min.y + 1f)
                            {
                                problems++;
                                log.AppendLine(tag + " 选中面板压住空闲农民/FPS 状态行：面板顶 " + sb.max.y.ToString("0")
                                               + " / 状态条底 " + RectBounds(root, statusBg2).min.y.ToString("0"));
                            }
                            Bounds cb2 = RectBounds(root, card);
                            if (sb.Intersects(cb2)) { problems++; log.AppendLine(tag + " 选中面板与命令卡重叠"); }
                            var minT2 = Find(root, "MinimapFrame") as RectTransform;
                            if (minT2 != null && sb.Intersects(RectBounds(root, minT2)))
                            {
                                problems++;
                                log.AppendLine(tag + " 选中面板与小地图重叠");
                            }
                        }
                        var bTrain = TouchButtonByText(card, "农民\n");
                        if (bTrain == null) { problems++; log.AppendLine(tag + " 主城没有「农民」训练按钮"); }
                        else
                        {
                            Click(bTrain);
                            if (trainClicks != 1)
                            {
                                problems++;
                                log.AppendLine(tag + " 点训练农民没有触发回调：" + trainClicks);
                            }
                        }
                    }

                    // 再点常驻按钮应能收起：选中状态下不强制弹回，按钮文字回到「命令 展开」。
                    var toggle2 = Find(root, "TouchCardToggle") as RectTransform;
                    if (toggle2 != null && toggle2.GetComponent<Button>() != null)
                    {
                        Click(toggle2.GetComponent<Button>());
                        PumpTouch(host);
                        if (card.gameObject.activeSelf || hud.TouchCardExpanded)
                        {
                            problems++;
                            log.AppendLine(tag + " 点「命令 收起」后命令卡没有收起：active="
                                + card.gameObject.activeSelf + " expanded=" + hud.TouchCardExpanded);
                        }
                        var tl = toggle2.GetComponentInChildren<TextMeshProUGUI>(true);
                        if (tl == null || !tl.text.Contains("展开"))
                        {
                            problems++;
                            log.AppendLine(tag + " 收起后按钮文字不是「命令 展开」：" + (tl != null ? tl.text : "<null>"));
                        }
                    }
                }

                // ---- 触摸框选：Arm → 世界拖框 → 真的选出己方单位；取消路径不改变选择 ----
                {
                    sel.CancelPlacement();
                    sel.DisarmTouchBoxSelect();
                    var home2 = world.NearestCastle(Team.Player, 0f, 0f);
                    if (home2 == null)
                    {
                        problems++;
                        log.AppendLine(tag + " 框选测试找不到主城");
                    }
                    else
                    {
                        // 俯视一整块基地，远大于屏幕的框足以把己方单位全罩住；
                        // 不依赖无窗口批处理的 Screen 像素尺寸。
                        cam.orthographic = true;
                        cam.orthographicSize = 120f;
                        cam.nearClipPlane = 0.1f;
                        cam.farClipPlane = 2000f;
                        cam.transform.position = new Vector3(home2.X, 500f, home2.Z);
                        cam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

                        sel.ClearSelection();
                        sel.ToggleTouchBoxSelect();
                        if (!sel.BoxSelectArmed)
                        {
                            problems++;
                            log.AppendLine(tag + " 触摸框选按钮置位后 BoxSelectArmed 仍为 false");
                        }
                        sel.TouchBoxBegin(new Vector3(-100000f, -100000f, 0f));
                        sel.TouchBoxUpdate(new Vector3(100000f, 100000f, 0f));
                        sel.TouchBoxEnd(new Vector3(100000f, 100000f, 0f), false);
                        var boxed = new List<int>();
                        sel.CopySelected(boxed);
                        if (boxed.Count == 0)
                        {
                            problems++;
                            log.AppendLine(tag + " 触摸框选拖完没有选中任何己方单位");
                        }
                        else
                        {
                            log.AppendLine(tag + " 触摸框选：拖动后选中 " + boxed.Count + " 个己方单位");
                        }
                        if (sel.BoxSelectArmed || sel.TouchBoxActive)
                        {
                            problems++;
                            log.AppendLine(tag + " 触摸框选结束后没有复位（Armed/Active）");
                        }

                        // 取消的拖动只结束框选，不应清掉当前选择
                        sel.TouchBoxBegin(new Vector3(10f, 10f, 0f));
                        sel.TouchBoxUpdate(new Vector3(1000f, 1000f, 0f));
                        sel.TouchBoxEnd(new Vector3(1000f, 1000f, 0f), true);
                        var afterCancel = new List<int>();
                        sel.CopySelected(afterCancel);
                        if (afterCancel.Count != boxed.Count)
                        {
                            problems++;
                            log.AppendLine(tag + " 取消框选改变了当前选择："
                                + boxed.Count + " → " + afterCancel.Count);
                        }
                    }
                }

                // ---- 安全区：HUD 的元素必须搬进 SafeArea 容器；挖孔时容器收进安全区 ----
                var safeRt = hud.SafeAreaRoot;
                if (safeRt == null || safeRt.name != "SafeArea" || safeRt.GetComponent<SafeAreaFitter>() == null)
                {
                    problems++;
                    log.AppendLine(tag + " HUD 缺少 SafeArea 容器或 SafeAreaFitter");
                }
                else
                {
                    var safeTop = Find(root, "TopBar") as RectTransform;
                    if (safeTop == null || !safeTop.IsChildOf(safeRt))
                    {
                        problems++;
                        log.AppendLine(tag + " HUD 顶栏没有挂进 SafeArea");
                    }
                    // Rect(x, y, width, height)：左右各挖 80px，安全区 x=80..2320
                    SafeAreaFitter.SetTestSafeArea(2400, 1080, new Rect(80f, 0f, 2240f, 1080f));
                    var fitter = safeRt.GetComponent<SafeAreaFitter>();
                    fitter.ApplyNow();
                    float wantMin = 80f / 2400f;
                    float wantMax = 2320f / 2400f;
                    if (Mathf.Abs(safeRt.anchorMin.x - wantMin) > 0.001f
                        || Mathf.Abs(safeRt.anchorMax.x - wantMax) > 0.001f
                        || Mathf.Abs(safeRt.anchorMin.y) > 0.001f
                        || Mathf.Abs(safeRt.anchorMax.y - 1f) > 0.001f)
                    {
                        problems++;
                        log.AppendLine(tag + " 安全区锚点不对：" + safeRt.anchorMin + " → " + safeRt.anchorMax
                            + "，应为 (" + wantMin.ToString("0.0000") + ",0) → (" + wantMax.ToString("0.0000") + ",1)");
                    }
                    else
                    {
                        log.AppendLine(tag + " 安全区：2400×1080 / 左右各 80px 挖孔 → 锚点 "
                            + wantMin.ToString("0.0000") + "…" + wantMax.ToString("0.0000"));
                    }
                    // 挖孔时资源栏/顶栏按钮必须仍在安全区内（用户反馈"Android 看不到资源"）。
                    Canvas.ForceUpdateCanvases();
                    var safeChip = Find(root, "Chip.金") as RectTransform;
                    var safeMenu = Find(root, "Top.主菜单") as RectTransform;
                    if (safeChip != null && safeMenu != null)
                    {
                        Rect rr = root.rect;
                        float sMin = rr.xMin + rr.width * wantMin;
                        float sMax = rr.xMin + rr.width * wantMax;
                        Bounds c0 = RectBounds(root, safeChip);
                        Bounds m0 = RectBounds(root, safeMenu);
                        if (c0.min.x < sMin - 1f || m0.max.x > sMax + 1f)
                        {
                            problems++;
                            log.AppendLine(tag + " 安全区内资源栏/主菜单按钮被裁：资源左 " + c0.min.x.ToString("0")
                                + "，安全区左 " + sMin.ToString("0") + "；主菜单右 " + m0.max.x.ToString("0")
                                + "，安全区右 " + sMax.ToString("0"));
                        }
                        else
                        {
                            log.AppendLine(tag + " 安全区内容：资源左 " + c0.min.x.ToString("0")
                                + " ≥ " + sMin.ToString("0") + "，主菜单右 " + m0.max.x.ToString("0")
                                + " ≤ " + sMax.ToString("0"));
                        }
                    }
                    SafeAreaFitter.ClearTestSafeArea();
                    fitter.ApplyNow();
                    Canvas.ForceUpdateCanvases();
                    if (Mathf.Abs(safeRt.anchorMin.x) > 0.001f || Mathf.Abs(safeRt.anchorMax.x - 1f) > 0.001f
                        || Mathf.Abs(safeRt.anchorMin.y) > 0.001f || Mathf.Abs(safeRt.anchorMax.y - 1f) > 0.001f)
                    {
                        problems++;
                        log.AppendLine(tag + " 关掉模拟安全区后 HUD 没有恢复全屏");
                    }
                }

                // ---- 启动页触摸布局 ----
                splashGo = new GameObject("TouchSplashCheck");
                var splash = splashGo.AddComponent<SplashScreen>();
                splash.Init(null);
                int editorClicks = 0;
                splash.OnOpenEditor = () => editorClicks++;
                var spRoot = splashGo.transform.Find("Splash") as RectTransform;
                if (spRoot != null) ForceCanvasSize(spRoot, 1600f, 900f);
                else { problems++; log.AppendLine(tag + " 启动页画布没建出来"); }
                if (spRoot != null)
                {
                    problems += TouchButtonSize(spRoot, "Btn.开 始 游 戏", 520f, 96f, log, tag);
                    problems += TouchButtonSize(spRoot, "Btn.设  置", 164f, 96f, log, tag);
                    problems += TouchButtonSize(spRoot, "Btn.回  放", 164f, 96f, log, tag);
                    problems += TouchButtonSize(spRoot, "Btn.退  出", 520f, 96f, log, tag);
                    var mapBtn = Find(spRoot, "Btn.地图编辑") as RectTransform;
                    if (mapBtn == null)
                    {
                        problems++;
                        log.AppendLine(tag + " 触摸启动页缺少地图编辑入口");
                    }
                    else
                    {
                        problems += TouchButtonSize(spRoot, "Btn.地图编辑", 164f, 96f, log, tag);
                        Click(mapBtn.GetComponent<Button>());
                        if (editorClicks != 1)
                        {
                            problems++;
                            log.AppendLine(tag + " 点地图编辑没有触发回调：" + editorClicks);
                        }
                    }
                    if (Find(spRoot, "Btn.第一次玩？点这里走一遍教程（约 1 分钟）") != null)
                    {
                        problems++;
                        log.AppendLine(tag + " 触摸启动页不应出现键鼠教程入口");
                    }
                }
            }
            catch (Exception e)
            {
                problems++;
                log.AppendLine(tag + " 异常：" + e);
            }
            finally
            {
                if (splashGo != null) UnityEngine.Object.DestroyImmediate(splashGo);
                if (host != null) UnityEngine.Object.DestroyImmediate(host);
                if (camGo != null) UnityEngine.Object.DestroyImmediate(camGo);
                SafeAreaFitter.ClearTestSafeArea();
                DeviceInput.ForceTouch = oldTouch;
                GameSettings.UiScaleIndex = oldScale;
                GameSettings.ShowDebugInfo = oldDebug;
            }
            if (problems == 0) log.AppendLine(tag + " PASS：顶栏/命令卡/上下文点击/布局/启动页都正常");
            return problems;
        }

        private static float Dp(float units)
        {
            // 2400×1080 / 420dpi 的参考手机：1 单位 = 1.2 px，1 dp = 2.625 px
            return units * 1.2f / (420f / 160f);
        }

        /// <summary>
        /// 触摸端面板浏览（0.321）：设置 / 参数 / 回放 / 结算在 ForceTouch 下必须被包进
        /// 全屏双向 ScrollRect，窗体按各自缩放放大（行高/按钮达到可点尺寸），内容大于视口，
        /// 能真的滚动到右下；有返回语义的面板点右上「返回」必须关掉；设置重开回到左上角。
        /// 桌面（ForceTouch=false）走的仍是原来的固定窗体，由后面的 SettingsPass 等钉住。
        /// </summary>
        private static int TouchPanelPass(StringBuilder log)
        {
            const string tag = "[触摸面板]";
            int problems = 0;
            int oldScale = GameSettings.UiScaleIndex;
            bool oldTouch = DeviceInput.ForceTouch;
            DeviceInput.ForceTouch = true;
            GameSettings.UiScaleIndex = GameSettings.UiScales.Length - 1;
            // 参数面板关闭时会 Tunables.Save()；这里必须先 Load，否则会把未加载的静态默认值
            // 写进 PlayerPrefs，后面的设置/地图编辑器断言会跟着漂。
            Tunables.Load();
            // 这个 pass 会打开再关闭参数面板（关闭即 Tunables.Save），所以自己备份并恢复，
            // 不能把测试产生的任何值留给后面的回放/地图编辑器检查。
            var tuneBackup = new float[Tunables.Count];
            var tuneHad = new bool[Tunables.Count];
            for (int i = 0; i < Tunables.Count; i++)
            {
                tuneHad[i] = PlayerPrefs.HasKey(Tunables.Prefix + i);
                tuneBackup[i] = PlayerPrefs.GetFloat(Tunables.Prefix + i, 0f);
            }

            GameObject settingsGo = null, tuningGo = null, replayGo = null, endGo = null;
            try
            {
                // ---------------- 设置 ----------------
                settingsGo = new GameObject("TouchPanelSettings");
                var settings = settingsGo.AddComponent<SettingsPanel>();
                settings.Init(null, null, null, f => { });
                settings.SetOpen(true);
                var sCanvas = Find(settingsGo.transform, "SettingsCanvas") as RectTransform;
                if (sCanvas == null)
                {
                    problems++;
                    log.AppendLine(tag + " 设置面板没有 SettingsCanvas");
                }
                else
                {
                    ForceCanvasSize(sCanvas, 1600f, 900f);
                    var sWin = Find(sCanvas, "Panel") as RectTransform;
                    float settingsZoom = TouchPanelView.EffectiveZoom(TouchPanelView.SettingsZoom);
                    problems += TouchPanelWrapChecks(sCanvas, sWin, settingsZoom,
                        "设置", true, log, tag);
                    if (sWin != null)
                    {
                        problems += TouchPanelScrollChecks(sWin, "设置", log, tag);

                        // 0.325：42 单位行按 1.35 倍≈57 单位；界面大小由 CanvasScaler 缩放，不再反向补偿。
                        var row = Find(sWin, "Btn.阴影") as RectTransform;
                        if (row == null)
                        {
                            problems++;
                            log.AppendLine(tag + " 设置面板找不到「阴影」行");
                        }
                        else if (row.rect.height * settingsZoom < 54f)
                        {
                            problems++;
                            log.AppendLine(tag + " 设置行触摸后仍太小：" + (row.rect.height * settingsZoom).ToString("0") + " 单位");
                        }

                        // 0.325：设置里的下拉菜单要跟面板一起放大（行高 (42-2)×面板倍率、字号 17×面板倍率）。
                        UiDropdown.Init(sCanvas, null);
                        var rowBtn = row != null ? row.GetComponent<Button>() : null;
                        if (rowBtn != null)
                        {
                            Click(rowBtn);
                            Canvas.ForceUpdateCanvases();
                            var dropRoot = UiDropdown.CanvasRoot;
                            var dItem = dropRoot != null ? Find(dropRoot, "Item0") as RectTransform : null;
                            var dList = dropRoot != null ? Find(dropRoot, "List") as RectTransform : null;
                            float dFont = dItem != null ? dItem.GetComponentInChildren<TMP_Text>(true).fontSize : 0f;
                            float wantDropItemH = 40f * settingsZoom;
                            float wantDropFont = 17f * settingsZoom;
                            if (!UiDropdown.IsOpen || dItem == null || dList == null
                                || dItem.rect.height < wantDropItemH - 2f || dFont < wantDropFont - 2f)
                            {
                                problems++;
                                log.AppendLine(tag + " 设置下拉没有随面板放大：open=" + UiDropdown.IsOpen
                                    + " itemH=" + (dItem != null ? dItem.rect.height.ToString("0.0") : "null")
                                    + " font=" + dFont.ToString("0.0")
                                    + "，期望 itemH≈" + wantDropItemH.ToString("0.0")
                                    + " font≈" + wantDropFont.ToString("0.0"));
                            }
                            else
                            {
                                Bounds lb = RectBounds(dropRoot, dList);
                                Rect da = dropRoot.rect;
                                if (lb.min.x < da.xMin - 1f || lb.max.x > da.xMax + 1f
                                    || lb.min.y < da.yMin - 1f || lb.max.y > da.yMax + 1f)
                                {
                                    problems++;
                                    log.AppendLine(tag + " 设置下拉列表跑出屏幕");
                                }
                                log.AppendLine(tag + " 设置下拉随面板放大：行高 " + dItem.rect.height.ToString("0")
                                    + "、字号 " + dFont.ToString("0") + "（面板倍率 " + settingsZoom.ToString("0.00") + "）");
                            }
                            UiDropdown.Close();
                            Canvas.ForceUpdateCanvases();
                        }

                        // 0.325：取消 80% 反向补偿。界面大小通过 CanvasScaler 缩放；面板 localScale 保持基准倍率，
                        // 这样玩家改百分比时面板/小地图/文字都会真实变大变小。
                        int oldUiScale = GameSettings.UiScaleIndex;
                        GameSettings.UiScaleIndex = 0;
                        var sView80 = sWin.GetComponent<TouchPanelView>();
                        if (sView80 != null) { sView80.RefreshLayout(); Canvas.ForceUpdateCanvases(); }
                        float want80 = TouchPanelView.EffectiveZoom(TouchPanelView.SettingsZoom);
                        if (Mathf.Abs(want80 - settingsZoom) > 0.001f
                            || Mathf.Abs(sWin.localScale.x - want80) > 0.001f)
                        {
                            problems++;
                            log.AppendLine(tag + " 80% 界面时面板倍率异常：zoom="
                                + sWin.localScale.x.ToString("0.000") + "，应为 " + want80.ToString("0.000"));
                        }
                        else
                        {
                            log.AppendLine(tag + " 界面大小缩放：120% → ×" + settingsZoom.ToString("0.00")
                                + "，80% → ×" + want80.ToString("0.00")
                                + "（localScale 不反向补偿，CanvasScaler 负责物理缩小）");
                        }
                        // 80% 时下拉仍按面板倍率 1.35 放大（行高 40×1.35=54、字号 23）。
                        if (rowBtn != null)
                        {
                            Click(rowBtn);
                            Canvas.ForceUpdateCanvases();
                            var dropRoot = UiDropdown.CanvasRoot;
                            var dItem = dropRoot != null ? Find(dropRoot, "Item0") as RectTransform : null;
                            float dFont = dItem != null ? dItem.GetComponentInChildren<TMP_Text>(true).fontSize : 0f;
                            float wantItemH = 40f * want80;   // 行容器 42*zoom，Item 高度再减上下各 1*zoom
                            float wantFont = 17f * want80;
                            if (dItem == null || Mathf.Abs(dItem.rect.height - wantItemH) > 2f
                                || Mathf.Abs(dFont - wantFont) > 2f)
                            {
                                problems++;
                                log.AppendLine(tag + " 80% 时下拉没有跟随面板放大：open=" + UiDropdown.IsOpen
                                    + " scale=" + UiDropdown.LastScale.ToString("0.00") + " itemH="
                                    + (dItem != null ? dItem.rect.height.ToString("0.0") : "null")
                                    + " font=" + dFont.ToString("0.0") + "，期望行高 " + wantItemH.ToString("0.0")
                                    + " / 字号 " + wantFont.ToString("0.0"));
                            }
                            else
                            {
                                log.AppendLine(tag + " 80% 时下拉跟随面板：行高 " + dItem.rect.height.ToString("0")
                                    + "、字号 " + dFont.ToString("0") + "（×" + UiDropdown.LastScale.ToString("0.00") + "）");
                            }
                            UiDropdown.Close();
                            Canvas.ForceUpdateCanvases();
                        }
                        GameSettings.UiScaleIndex = oldUiScale;
                        if (sView80 != null) { sView80.RefreshLayout(); Canvas.ForceUpdateCanvases(); }

                        var sBack = Find(sCanvas, "TouchPanelBack") as RectTransform;
                        if (sBack == null)
                        {
                            problems++;
                            log.AppendLine(tag + " 设置面板没有常驻返回按钮");
                        }
                        else
                        {
                            Click(sBack.GetComponent<Button>());
                            if (settings.IsOpen)
                            {
                                problems++;
                                log.AppendLine(tag + " 点设置面板的返回按钮没有关上");
                            }
                        }

                        // 重开必须回到左上角（否则手机上会从上次滚到一半的位置开始）
                        settings.SetOpen(true);
                        Canvas.ForceUpdateCanvases();
                        var sView = sWin.GetComponent<TouchPanelView>();
                        if (sView != null)
                        {
                            sView.RefreshLayout();
                            Canvas.ForceUpdateCanvases();
                            var sc = sView.Scroll;
                            if (sc != null && (Mathf.Abs(sc.horizontalNormalizedPosition) > 0.02f
                                || sc.verticalNormalizedPosition < 0.98f))
                            {
                                problems++;
                                log.AppendLine(tag + " 设置重开后滚动位置没有回到左上："
                                    + sc.horizontalNormalizedPosition.ToString("0.00") + ", "
                                    + sc.verticalNormalizedPosition.ToString("0.00"));
                            }
                        }
                    }
                }

                // ---------------- 规则与数据（0.323 手机浏览） ----------------
                // 设置面板刚经历过关闭/重开，ScreenSpaceOverlay 根 Canvas 会回到批处理屏幕尺寸；
                // 重新钉成 1600×900，规则页的 TouchPanelView 才能按手机参考宽度量。
                if (sCanvas != null) { ForceCanvasSize(sCanvas, 1600f, 900f); Canvas.ForceUpdateCanvases(); }
                RulesPage.Reset();
                bool rulesShown = sCanvas != null && RulesPage.Show(sCanvas);
                var rulesRoot = RulesPage.Root;
                if (!rulesShown || rulesRoot == null || !rulesRoot.activeSelf)
                {
                    problems++;
                    log.AppendLine(tag + " 手机规则与数据页打不开");
                }
                else
                {
                    var rView = rulesRoot.GetComponentInChildren<TouchPanelView>(true);
                    var rPanel = Find(rulesRoot.transform, "Panel") as RectTransform;
                    float rZoom = TouchPanelView.EffectiveZoom(TouchPanelView.RulesZoom);
                    bool ok = rView != null && rPanel != null && rView.Scroll != null
                              && Mathf.Abs(rPanel.localScale.x - rZoom) < 0.001f;
                    string body = "";
                    var texts = rulesRoot.GetComponentsInChildren<TMP_Text>(true);
                    for (int i = 0; i < texts.Length; i++)
                        if (texts[i].text.Length > body.Length) body = texts[i].text;
                    float rowH = 0f, cellFont = 0f;
                    var all = rulesRoot.GetComponentsInChildren<Transform>(true);
                    int rowSeen = 0;
                    for (int i = 0; i < all.Length; i++)
                    {
                        if (all[i].name != "RuleRow") continue;
                        var rrt = all[i] as RectTransform;
                        if (rrt == null) continue;
                        rowSeen++;
                        // 第 1 行是表头（42），第 2 行才是数据行（38）。
                        if (rowSeen >= 2) { rowH = rrt.rect.height; break; }
                        rowH = rrt.rect.height;
                    }
                    var firstRow = Find(rulesRoot.transform, "RuleRow");
                    if (firstRow != null)
                    {
                        var ct = firstRow.GetComponentInChildren<TMP_Text>(true);
                        if (ct != null) cellFont = ct.fontSize;
                    }
                    if (!ok || body.Length < 300 || rowH < 36f || cellFont < 18f)
                    {
                        problems++;
                        log.AppendLine(tag + " 手机规则页检查失败：view=" + (rView != null)
                            + " panel=" + (rPanel != null) + " scroll=" + (rView != null && rView.Scroll != null)
                            + " scale=" + (rPanel != null ? rPanel.localScale.x.ToString("0.00") : "null")
                            + " 字数=" + body.Length + " 行高=" + rowH.ToString("0.0") + " 字号=" + cellFont.ToString("0.0"));
                    }
                    else
                    {
                        problems += TouchPanelScrollChecks(rPanel, "规则", log, tag);
                        log.AppendLine(tag + " 规则页：TouchPanelView ×" + rZoom.ToString("0.00") + "，行高 "
                            + rowH.ToString("0") + "、字号 " + cellFont.ToString("0") + "、正文 " + body.Length + " 字");
                        var rBack = Find(rulesRoot.transform, "TouchPanelBack") as RectTransform;
                        if (rBack == null)
                        {
                            problems++;
                            log.AppendLine(tag + " 规则页缺少常驻返回按钮");
                        }
                        else
                        {
                            Click(rBack.GetComponent<Button>());
                            if (rulesRoot.activeSelf)
                            {
                                problems++;
                                log.AppendLine(tag + " 点规则页返回按钮没有关掉");
                            }
                        }
                    }
                }
                RulesPage.Reset();

                // ---------------- 参数（F4） ----------------
                tuningGo = new GameObject("TouchPanelTuning");
                var world = World.CreateDefault(64);
                var hud = tuningGo.AddComponent<HudUI>();
                hud.Init(world, null, t => { }, b => { }, () => { }, t => { }, () => { });
                var tuning = tuningGo.AddComponent<TuningPanel>();
                tuning.Build(hud.CanvasRoot, hud.Font);
                tuning.SetOpen(true);
                var tCanvas = (RectTransform)hud.CanvasRoot;
                ForceCanvasSize(tCanvas, 1600f, 900f);
                var tWin = Find(tCanvas, TuningPanel.WindowName) as RectTransform;
                problems += TouchPanelWrapChecks(tCanvas, tWin,
                    TouchPanelView.EffectiveZoom(TouchPanelView.TuningZoom),
                    "参数", true, log, tag);
                if (tWin != null)
                {
                    problems += TouchPanelScrollChecks(tWin, "参数", log, tag);
                    var tBack = Find(tCanvas, "TouchPanelBack") as RectTransform;
                    if (tBack == null)
                    {
                        problems++;
                        log.AppendLine(tag + " 参数面板没有常驻返回按钮");
                    }
                    else
                    {
                        Click(tBack.GetComponent<Button>());
                        if (tuning.IsOpen)
                        {
                            problems++;
                            log.AppendLine(tag + " 点参数面板的返回按钮没有关上");
                        }
                    }
                }

                // ---------------- 回放 ----------------
                replayGo = new GameObject("TouchPanelReplay");
                var replay = replayGo.AddComponent<ReplayPanel>();
                replay.Init(null);
                replay.SetOpen(true);
                var rCanvas = Find(replayGo.transform, "ReplayCanvas") as RectTransform;
                if (rCanvas == null)
                {
                    problems++;
                    log.AppendLine(tag + " 回放面板没有 ReplayCanvas");
                }
                else
                {
                    ForceCanvasSize(rCanvas, 1600f, 900f);
                    var rWin = Find(rCanvas, "Panel") as RectTransform;
                    problems += TouchPanelWrapChecks(rCanvas, rWin,
                        TouchPanelView.EffectiveZoom(TouchPanelView.ReplayZoom),
                        "回放", true, log, tag);
                    if (rWin != null)
                    {
                        // 列表自己的 ScrollRect 必须还在：手机列表上拖动优先滚列表
                        var inner = rWin.GetComponentInChildren<ScrollRect>(true);
                        if (inner == null || !inner.enabled)
                        {
                            problems++;
                            log.AppendLine(tag + " 回放列表自己的 ScrollRect 不见了");
                        }
                        problems += TouchPanelScrollChecks(rWin, "回放", log, tag);
                        var rBack = Find(rCanvas, "TouchPanelBack") as RectTransform;
                        if (rBack == null)
                        {
                            problems++;
                            log.AppendLine(tag + " 回放面板没有常驻返回按钮");
                        }
                        else
                        {
                            Click(rBack.GetComponent<Button>());
                            if (replay.IsOpen)
                            {
                                problems++;
                                log.AppendLine(tag + " 点回放面板的返回按钮没有关上");
                            }
                        }
                    }
                }

                // ---------------- 结算 ----------------
                endGo = new GameObject("TouchPanelEnd");
                var endWorld = World.CreateDefault(64);
                endWorld.GameOver = true;
                endWorld.Winner = Team.Player;
                var end = endGo.AddComponent<EndPanel>();
                end.Init(null);
                end.Show(endWorld);
                var eCanvas = Find(endGo.transform, "EndCanvas") as RectTransform;
                if (eCanvas == null)
                {
                    problems++;
                    log.AppendLine(tag + " 结算面板没有 EndCanvas");
                }
                else
                {
                    ForceCanvasSize(eCanvas, 1600f, 900f);
                    var eWin = Find(eCanvas, "Panel") as RectTransform;
                    // 结算没有关闭语义：不应有“返回”按钮
                    problems += TouchPanelWrapChecks(eCanvas, eWin,
                        TouchPanelView.EffectiveZoom(TouchPanelView.EndZoom),
                        "结算", false, log, tag);
                    if (eWin != null)
                    {
                        problems += TouchPanelScrollChecks(eWin, "结算", log, tag);
                        if (!end.IsOpen)
                        {
                            problems++;
                            log.AppendLine(tag + " 结算面板包滚动后 IsOpen 变 false");
                        }
                    }
                }
            }
            catch (Exception e)
            {
                problems++;
                log.AppendLine(tag + " 异常：" + e);
            }
            finally
            {
                if (settingsGo != null) UnityEngine.Object.DestroyImmediate(settingsGo);
                if (tuningGo != null) UnityEngine.Object.DestroyImmediate(tuningGo);
                if (replayGo != null) UnityEngine.Object.DestroyImmediate(replayGo);
                if (endGo != null) UnityEngine.Object.DestroyImmediate(endGo);
                for (int i = 0; i < Tunables.Count; i++)
                {
                    if (tuneHad[i]) PlayerPrefs.SetFloat(Tunables.Prefix + i, tuneBackup[i]);
                    else PlayerPrefs.DeleteKey(Tunables.Prefix + i);
                }
                PlayerPrefs.Save();
                Tunables.Load();
                DeviceInput.ForceTouch = oldTouch;
                GameSettings.UiScaleIndex = oldScale;
            }
            if (problems == 0) log.AppendLine(tag + " PASS：设置/参数/回放/结算都可全屏滚动、放大并有返回");
            return problems;
        }

        /// <summary>
        /// 0.322 手机地图编辑器：入口恢复后，单指触摸必须能真的在地图上落笔（这里画一格水），
        /// 不再只有 Input.GetMouseButton 的桌面路径。双指平移/缩放由 TouchController 的 EditorMode 负责，
        /// 这里只钉住编辑器自身能建起来且触摸绘制生效。
        /// </summary>
        private static int EditorTouchPass(StringBuilder log)
        {
            const string tag = "[地图编辑器-触摸]";
            int problems = 0;
            int oldScale = GameSettings.UiScaleIndex;
            bool oldTouch = DeviceInput.ForceTouch;
            DeviceInput.ForceTouch = true;
            GameSettings.UiScaleIndex = GameSettings.UiScales.Length - 1;

            GameObject host = null, camGo = null;
            try
            {
                var world = World.CreateDefault(64);
                host = new GameObject("TouchEditorCheck");
                camGo = new GameObject("TouchEditorCam");
                var cam = camGo.AddComponent<Camera>();
                var hud = host.AddComponent<HudUI>();
                hud.Init(world, null, t => { }, b => { }, () => { }, t => { }, () => { });
                var editor = host.AddComponent<MapEditor>();
                editor.Init(world, cam, hud.Font, () => { });
                editor.SetOpen(true);

                var canvas = Find(host.transform, "MapEditorCanvas") as RectTransform;
                if (canvas == null)
                {
                    problems++;
                    log.AppendLine(tag + " 找不到 MapEditorCanvas");
                }
                else
                {
                    ForceCanvasSize(canvas, 1600f, 900f);
                    Canvas.ForceUpdateCanvases();
                    var bar = Find(canvas, "Bar") as RectTransform;
                    if (bar == null) { problems++; log.AppendLine(tag + " 找不到工具栏 Bar"); }
                    else if (bar.rect.height < 300f) { problems++; log.AppendLine(tag + " 工具栏高度异常：" + bar.rect.height.ToString("0")); }

                    // 手机工具栏沿用桌面紧凑尺寸；存盘/试玩/退出/看全图/导入/导出 必须另有 160×96 的大按钮。
                    string[] quick = { "Touch.存盘", "Touch.试玩", "Touch.退出", "Touch.看全图", "Touch.导入", "Touch.导出" };
                    for (int i = 0; i < quick.Length; i++)
                    {
                        var qb = Find(canvas, quick[i]) as RectTransform;
                        if (qb == null || qb.rect.width < 160f || qb.rect.height < 96f
                            || qb.GetComponent<Button>() == null)
                        {
                            problems++;
                            log.AppendLine(tag + " 缺少或尺寸不对：" + quick[i]);
                        }
                    }
                }

                // 俯视整张 64×64 图；找一个草格，用触摸画成水，确认真的落到地图数据上。
                cam.orthographic = true;
                cam.orthographicSize = 40f;
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 1000f;
                cam.transform.position = new Vector3(world.Map.Size * 0.5f, 200f, world.Map.Size * 0.5f);
                cam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

                // 取最靠近地图中心的草格，避免选到镜头边缘、屏幕坐标为负而误判。
                int gx = -1, gy = -1;
                float bestD = float.MaxValue;
                for (int y = 0; y < world.Map.Size; y++)
                    for (int x = 0; x < world.Map.Size; x++)
                        if (world.Map.GetTerrain(x, y) == IronCrown.Sim.Terrain.Grass)
                        {
                            float dx = x - world.Map.Size * 0.5f, dy = y - world.Map.Size * 0.5f;
                            float d = dx * dx + dy * dy;
                            if (d < bestD) { bestD = d; gx = x; gy = y; }
                        }
                if (gx < 0)
                {
                    problems++;
                    log.AppendLine(tag + " 默认地图找不到草格");
                }
                else
                {
                    float wx, wz;
                    world.Map.CellToWorld(gx, gy, out wx, out wz);
                    Vector2 screen = cam.WorldToScreenPoint(new Vector3(wx, 0f, wz));
                    if (screen.x < 0f || screen.y < 0f || screen.x > Screen.width || screen.y > Screen.height)
                    {
                        problems++;
                        log.AppendLine(tag + " 测试屏幕坐标不在屏内：" + screen.x.ToString("0") + ","
                            + screen.y.ToString("0") + "（屏幕 " + Screen.width + "×" + Screen.height + "）");
                    }
                    editor.Current = MapEditor.Brush.Water;
                    editor.DebugTouchTap(screen);
                    if (world.Map.GetTerrain(gx, gy) != IronCrown.Sim.Terrain.Water)
                    {
                        problems++;
                        log.AppendLine(tag + " 单指触摸没有把草地画成水：格 (" + gx + "," + gy + ") 仍是 "
                            + world.Map.GetTerrain(gx, gy));
                    }
                    else
                    {
                        log.AppendLine(tag + " 单指触摸绘制生效：格 (" + gx + "," + gy + ") 草 → 水；屏幕坐标 "
                            + screen.x.ToString("0") + "," + screen.y.ToString("0"));
                    }
                }
            }
            catch (Exception e)
            {
                problems++;
                log.AppendLine(tag + " 异常：" + e);
            }
            finally
            {
                if (host != null) UnityEngine.Object.DestroyImmediate(host);
                if (camGo != null) UnityEngine.Object.DestroyImmediate(camGo);
                DeviceInput.ForceTouch = oldTouch;
                GameSettings.UiScaleIndex = oldScale;
            }
            if (problems == 0) log.AppendLine(tag + " PASS：手机地图编辑器可打开，单指绘制生效");
            return problems;
        }

        private static int TouchPanelWrapChecks(RectTransform canvasRoot, RectTransform win, float zoom,
            string label, bool expectBack, StringBuilder log, string tag)
        {
            int problems = 0;
            if (canvasRoot == null || win == null)
            {
                problems++;
                log.AppendLine(tag + " " + label + "：找不到窗体的包装");
                return problems;
            }
            var view = win.GetComponent<TouchPanelView>();
            var scroll = view != null ? view.Scroll : null;
            if (view == null || scroll == null || scroll.content == null || scroll.viewport == null)
            {
                problems++;
                log.AppendLine(tag + " " + label + "：没有 TouchPanelView/ScrollRect");
                return problems;
            }

            if (Mathf.Abs(win.localScale.x - zoom) > 0.001f || Mathf.Abs(win.localScale.y - zoom) > 0.001f)
            {
                problems++;
                log.AppendLine(tag + " " + label + "：窗体缩放 " + win.localScale.x.ToString("0.00")
                    + "，应为 " + zoom.ToString("0.00"));
            }
            if (!win.IsChildOf(scroll.content))
            {
                problems++;
                log.AppendLine(tag + " " + label + "：窗体没有在滚动 Content 里");
            }
            if (!scroll.horizontal || !scroll.vertical)
            {
                problems++;
                log.AppendLine(tag + " " + label + "：ScrollRect 不是双向滚动");
            }
                if (scroll.viewport.GetComponent<RectMask2D>() == null)
                {
                    problems++;
                    log.AppendLine(tag + " " + label + "：视口没有 RectMask2D");
                }
                if (scroll.GetComponent<SafeAreaFitter>() == null)
                {
                    problems++;
                    log.AppendLine(tag + " " + label + "：滚动区没有 SafeAreaFitter");
                }
            var rootImg = scroll.GetComponent<Image>();
            var viewImg = scroll.viewport.GetComponent<Image>();
            if (rootImg == null || !rootImg.raycastTarget || viewImg == null || !viewImg.raycastTarget)
            {
                problems++;
                log.AppendLine(tag + " " + label + "：滚动区/视口没有吃掉触摸（raycastTarget）");
            }
            Vector2 expected = win.rect.size * zoom;
            Vector2 got = scroll.content.rect.size;
            if ((expected - got).sqrMagnitude > 4f)
            {
                problems++;
                log.AppendLine(tag + " " + label + "：Content 尺寸 " + got.x.ToString("0") + "×" + got.y.ToString("0")
                    + "，应为 " + expected.x.ToString("0") + "×" + expected.y.ToString("0"));
            }
            var scrollRt = (RectTransform)scroll.transform;
            Rect canvasRect = canvasRoot.rect;
            if (Mathf.Abs(scrollRt.rect.width - canvasRect.width) > 2f
                || Mathf.Abs(scrollRt.rect.height - canvasRect.height) > 2f)
            {
                problems++;
                log.AppendLine(tag + " " + label + "：滚动区不是全屏（"
                    + scrollRt.rect.width.ToString("0") + "×" + scrollRt.rect.height.ToString("0")
                    + "，画布 " + canvasRect.width.ToString("0") + "×" + canvasRect.height.ToString("0") + "）");
            }

            var back = Find(canvasRoot, "TouchPanelBack") as RectTransform;
            if (expectBack)
            {
                if (back == null)
                {
                    problems++;
                    log.AppendLine(tag + " " + label + "：缺常驻返回按钮");
                }
                else
                {
                    var img = back.GetComponent<Image>();
                    var btn = back.GetComponent<Button>();
                    if (btn == null || img == null || !img.raycastTarget)
                    {
                        problems++;
                        log.AppendLine(tag + " " + label + "：返回按钮不可点");
                    }
                    if (back.rect.width < 160f || back.rect.height < 90f)
                    {
                        problems++;
                        log.AppendLine(tag + " " + label + "：返回按钮太小 " + back.rect.width.ToString("0")
                            + "×" + back.rect.height.ToString("0"));
                    }
                    if (back.parent != scroll.transform)
                    {
                        problems++;
                        log.AppendLine(tag + " " + label + "：返回按钮没有挂在安全区滚动区里");
                    }
                }
            }
            else if (back != null)
            {
                problems++;
                log.AppendLine(tag + " " + label + "：不应有返回按钮");
            }

            log.AppendLine(tag + " " + label + "：窗体 " + win.rect.width.ToString("0") + "×"
                + win.rect.height.ToString("0") + " ×" + zoom.ToString("0.0") + " → Content "
                + got.x.ToString("0") + "×" + got.y.ToString("0") + "；返回="
                + (back != null ? "有" : "无"));
            return problems;
        }

        private static int TouchPanelScrollChecks(RectTransform win, string label, StringBuilder log, string tag)
        {
            int problems = 0;
            var view = win.GetComponent<TouchPanelView>();
            if (view == null || view.Scroll == null) return 1;
            view.RefreshLayout();
            Canvas.ForceUpdateCanvases();
            var scroll = view.Scroll;
            var content = (RectTransform)scroll.content;
            var viewport = scroll.viewport;
            float cw = content.rect.width, ch = content.rect.height;
            float vw = viewport.rect.width, vh = viewport.rect.height;
            // 至少有一个方向要能滚；回放 1.5 倍后宽度 1470 已放进 1600 视口，只纵向滚动是好事（0.322）。
            if (cw <= vw + 1f && ch <= vh + 1f)
            {
                problems++;
                log.AppendLine(tag + " " + label + "：放大后内容没有超过视口（内容 "
                    + cw.ToString("0") + "×" + ch.ToString("0") + "，视口 "
                    + vw.ToString("0") + "×" + vh.ToString("0") + "）");
                return problems;
            }

            scroll.horizontalNormalizedPosition = cw > vw + 1f ? 1f : 0f;
            scroll.verticalNormalizedPosition = ch > vh + 1f ? 0f : 1f;
            Canvas.ForceUpdateCanvases();
            Vector2 pos = content.anchoredPosition;
            float xMin = cw > vw + 1f ? -(cw - vw) : 0f;
            float yMax = ch > vh + 1f ? ch - vh : 0f;
            if (Mathf.Abs(pos.x - xMin) > 3f || Mathf.Abs(pos.y - yMax) > 3f)
            {
                problems++;
                log.AppendLine(tag + " " + label + "：滚不到右下，anchored=" + pos.x.ToString("0") + ","
                    + pos.y.ToString("0") + "，应为 " + xMin.ToString("0") + "," + yMax.ToString("0"));
            }
            else
            {
                log.AppendLine(tag + " " + label + "：可滚到右下（内容 " + cw.ToString("0") + "×"
                    + ch.ToString("0") + " / 视口 " + vw.ToString("0") + "×" + vh.ToString("0") + "）");
            }
            return problems;
        }

        private static void PumpTouch(GameObject host)
        {
            for (int i = 0; i < 8; i++)
            {
                host.SendMessage("Update", SendMessageOptions.DontRequireReceiver);
                Canvas.ForceUpdateCanvases();
            }
        }

        private static Bounds RectBounds(RectTransform root, Transform t)
        {
            return RectTransformUtility.CalculateRelativeRectTransformBounds(root, t);
        }

        private static int TouchOverlaps(RectTransform root, string[] names, float canvasW, StringBuilder log, string tag)
        {
            int problems = 0;
            var list = new List<Transform>();
            for (int i = 0; i < names.Length; i++)
            {
                var t = Find(root, names[i]);
                if (t == null) { problems++; log.AppendLine(tag + " 缺 " + names[i]); continue; }
                list.Add(t);
            }
            for (int i = 0; i < list.Count; i++)
            {
                for (int j = i + 1; j < list.Count; j++)
                {
                    if (RectBounds(root, list[i]).Intersects(RectBounds(root, list[j])))
                    {
                        problems++;
                        log.AppendLine(tag + " " + list[i].name + " 与 " + list[j].name + " 重叠");
                    }
                }
            }
            return problems;
        }

        private static Button TouchButtonByText(Transform card, string prefix)
        {
            var bs = card.GetComponentsInChildren<Button>(false);
            for (int i = 0; i < bs.Length; i++)
            {
                var t = bs[i].GetComponentInChildren<TextMeshProUGUI>(true);
                if (t != null && t.text.StartsWith(prefix, StringComparison.Ordinal)) return bs[i];
            }
            return null;
        }

        private static int TouchButtonSize(RectTransform root, string name, float w, float h, StringBuilder log, string tag)
        {
            int problems = 0;
            var t = Find(root, name) as RectTransform;
            if (t == null)
            {
                problems++;
                log.AppendLine(tag + " 启动页缺按钮 " + name);
                return problems;
            }
            if (Mathf.Abs(t.rect.width - w) > 1f || Mathf.Abs(t.rect.height - h) > 1f)
            {
                problems++;
                log.AppendLine(tag + " 启动页按钮尺寸不对 " + name + "：" + t.rect.width.ToString("0") + "×" + t.rect.height.ToString("0"));
            }
            return problems;
        }

        /// <summary>
        /// 主题守卫：纸底正文/状态色的对比度必须 ≥4.5，且 UI 脚本里不允许再出现裸 `new Color(...)`。
        /// 特效/渲染/相机文件有自己的调色职责，明确列在豁免表里；新增 UI 文件必须走 UiTheme。
        /// </summary>
        private static int ThemePass(StringBuilder log)
        {
            int problems = 0;
            var textColors = new (string Name, Color Color)[]
            {
                ("Ink", UiTheme.Ink),
                ("InkSoft", UiTheme.InkSoft),
                ("Heading", UiTheme.Heading),
                ("BodyStrong", UiTheme.BodyStrong),
                ("ValueText", UiTheme.ValueText),
                ("Subheading", UiTheme.Subheading),
                ("SubtleText", UiTheme.SubtleText),
                ("InkFaint", UiTheme.InkFaint),
                ("Chevron", UiTheme.Chevron),
                ("GoldText", UiTheme.GoldText),
                ("SectionHeading", UiTheme.SectionHeading),
                ("DirtyValue", UiTheme.DirtyValue),
                ("Ok", UiTheme.Ok),
                ("Warn", UiTheme.Warn),
                ("Bad", UiTheme.Bad),
                ("Info", UiTheme.Info),
            };
            // 正文不仅出现在 Paper 上：设置行/多数卡片是 RowSurface（更暗，对比度更低）。
            // 2026-12-28 用户要求“所有文字都检查”，这里把两种常见纸底一起守住。
            var lightSurfaces = new (string Name, Color Color)[]
            {
                ("Paper", UiTheme.Paper),
                ("RowSurface", UiTheme.RowSurface),
            };
            for (int i = 0; i < textColors.Length; i++)
            {
                for (int s = 0; s < lightSurfaces.Length; s++)
                {
                    float ratio = Contrast(textColors[i].Color, lightSurfaces[s].Color);
                    if (ratio < 4.5f)
                    {
                        problems++;
                        log.AppendLine($"[主题] {textColors[i].Name} / {lightSurfaces[s].Name} 对比度 {ratio:0.00} < 4.5");
                    }
                }
            }
            var resultColors = new (string Name, Color Color)[]
            {
                ("ResultText", UiTheme.ResultText),
                ("ResultMuted", UiTheme.ResultMuted),
                ("ResultGold", UiTheme.ResultGold),
                ("ResultWin", UiTheme.ResultWin),
                ("ResultLose", UiTheme.ResultLose),
                ("ResultDraw", UiTheme.ResultDraw),
            };
            // 结算页的文字不只在 ResultBg 上，也落在 ResultCard（MVP/表格卡片）上。
            for (int i = 0; i < resultColors.Length; i++)
            {
                for (int s = 0; s < 2; s++)
                {
                    Color bg = s == 0 ? UiTheme.ResultBg : UiTheme.ResultCard;
                    string bgName = s == 0 ? "ResultBg" : "ResultCard";
                    float ratio = Contrast(resultColors[i].Color, bg);
                    if (ratio < 4.5f)
                    {
                        problems++;
                        log.AppendLine($"[主题] {resultColors[i].Name} / {bgName} 对比度 {ratio:0.00} < 4.5");
                    }
                }
            }
            int resourceChecked = 0;
            for (int i = 0; i < UiTheme.ResourceHex.Length; i++)
            {
                Color c;
                if (!ColorUtility.TryParseHtmlString(UiTheme.ResourceHex[i], out c)) continue;
                resourceChecked++;
                for (int s = 0; s < lightSurfaces.Length; s++)
                {
                    float ratio = Contrast(c, lightSurfaces[s].Color);
                    if (ratio < 4.5f)
                    {
                        problems++;
                        log.AppendLine($"[主题] 资源色 {UiTheme.ResourceHex[i]} / {lightSurfaces[s].Name} 对比度 {ratio:0.00} < 4.5");
                    }
                }
            }
            // 亮字压在深色底上：F4「应用并重开」按钮（Ok）。2026-12-29 起 F4 表头改浅色（见 extraPairs）。
            var darkPairs = new (string Name, Color Ink, Color Bg)[]
            {
                ("InkOnDark / Ok", UiTheme.InkOnDark, UiTheme.Ok),
            };
            for (int i = 0; i < darkPairs.Length; i++)
            {
                float ratio = Contrast(darkPairs[i].Ink, darkPairs[i].Bg);
                if (ratio < 4.5f)
                {
                    problems++;
                    log.AppendLine($"[主题] {darkPairs[i].Name} 对比度 {ratio:0.00} < 4.5");
                }
            }
            // 实际界面里还大量使用“叠出来的底色”（半透明纸、强调带、选中行、禁用底、浅纸浮层、纸签）。
            // 2026-12-29：所有深色底板改为浅纸浮层；这里守住对应的“深墨字 / 浅纸”配对。
            Color summaryBand = Over(UiTheme.A(UiTheme.Accent, 0.07f), UiTheme.Paper);
            Color headerBand = Over(UiTheme.A(UiTheme.PaperDeep, 0.55f), UiTheme.Paper);
            Color hudOnDark = Over(UiTheme.HudPlate, Color.black);   // 最深地形/背景
            Color hudOnBright = Over(UiTheme.HudPlate, Color.white); // 雪地/最亮地形
            Color barWorst = Over(UiTheme.PaperA(UiTheme.BarPaperAlpha), Color.black);
            Color disabledPaperDeep = Multiply(UiTheme.PaperDeep, UiTheme.ButtonDisabledTint);
            Color badgePlayer = UiTheme.Tinted(UiTheme.OverlayTeamPlayer, 0.28f);
            Color badgeFoe = UiTheme.Tinted(UiTheme.OverlayTeamFoe, 0.28f);
            Color badgeFoe2 = UiTheme.Tinted(UiTheme.OverlayTeamFoe2, 0.28f);
            Color reportLightCard = UiTheme.SurfaceRaised;
            Color reportLightPrimary = UiTheme.Tinted(UiTheme.Ok, 0.35f);
            Color reportLightQuit = UiTheme.Tinted(UiTheme.Bad, 0.22f);
            Color reportLightHead = UiTheme.Tinted(UiTheme.Accent, 0.16f);
            Color reportLightRow = Over(UiTheme.A(UiTheme.Accent, 0.07f), UiTheme.Paper);
            var extraPairs = new (string Name, Color Ink, Color Bg)[]
            {
                ("Ink / SummaryBand", UiTheme.Ink, summaryBand),
                ("InkSoft / SummaryBand", UiTheme.InkSoft, summaryBand),
                ("Ok / SummaryBand", UiTheme.Ok, summaryBand),
                ("Warn / SummaryBand", UiTheme.Warn, summaryBand),
                ("Bad / SummaryBand", UiTheme.Bad, summaryBand),
                ("Info / SummaryBand", UiTheme.Info, summaryBand),
                ("SectionHeading / HeaderBand", UiTheme.SectionHeading, headerBand),
                ("InkSoft / HeaderBand", UiTheme.InkSoft, headerBand),
                ("InkFaint / HeaderBand", UiTheme.InkFaint, headerBand),
                ("Ink / PaperDeep", UiTheme.Ink, UiTheme.PaperDeep),
                ("BodyStrong / PaperDeep", UiTheme.BodyStrong, UiTheme.PaperDeep),
                ("InkSoft / PaperDeep", UiTheme.InkSoft, UiTheme.PaperDeep),
                ("InkFaint / PaperDeep", UiTheme.InkFaint, UiTheme.PaperDeep),
                ("Ink / ButtonNeutral", UiTheme.Ink, UiTheme.ButtonNeutral),
                ("BodyStrong / ButtonNeutral", UiTheme.BodyStrong, UiTheme.ButtonNeutral),
                ("Ink / ButtonMuted", UiTheme.Ink, UiTheme.ButtonMuted),
                ("BodyStrong / ButtonMuted", UiTheme.BodyStrong, UiTheme.ButtonMuted),
                ("Ink / ButtonQuiet", UiTheme.Ink, UiTheme.ButtonQuiet),
                ("BodyStrong / ButtonQuiet", UiTheme.BodyStrong, UiTheme.ButtonQuiet),
                ("Ink / Disabled PaperDeep", UiTheme.Ink, disabledPaperDeep),
                ("BodyStrong / Disabled PaperDeep", UiTheme.BodyStrong, disabledPaperDeep),
                ("Ink / TabActiveFill", UiTheme.Ink, UiTheme.TabActiveFill),
                ("Ink / TableHeaderFill", UiTheme.Ink, UiTheme.TableHeaderFill),
                ("InkSoft / TableHeaderFill", UiTheme.InkSoft, UiTheme.TableHeaderFill),
                ("Ink / TableValueFill", UiTheme.Ink, UiTheme.TableValueFill),
                // 失败口号徽章：浅色版是 Bad 字压 SurfaceRaised；深色版 ResultLose/ResultCard 已有守卫。
                ("Bad / TableValueFill", UiTheme.Bad, UiTheme.TableValueFill),
                ("Ink / RowSelected", UiTheme.Ink, UiTheme.RowSelected),
                ("InkOnDark / SplashButtonStart", UiTheme.InkOnDark, UiTheme.SplashButtonStart),
                ("InkOnDark / ResultBg", UiTheme.InkOnDark, UiTheme.ResultBg),
                ("Ink / SurfaceRaised", UiTheme.Ink, UiTheme.SurfaceRaised),
                ("Ink / TeamBadgePlayer", UiTheme.Ink, badgePlayer),
                ("Ink / TeamBadgeFoe", UiTheme.Ink, badgeFoe),
                ("Ink / TeamBadgeFoe2", UiTheme.Ink, badgeFoe2),
                ("Ink / Hud paper over dark", UiTheme.Ink, hudOnDark),
                ("Ink / Hud paper over white", UiTheme.Ink, hudOnBright),
                ("InkSoft / Hud paper over dark", UiTheme.InkSoft, hudOnDark),
                ("InkSoft / Hud paper over white", UiTheme.InkSoft, hudOnBright),
                ("Warn / Hud paper over dark", UiTheme.Warn, hudOnDark),
                ("Ok / Hud paper over dark", UiTheme.Ok, hudOnDark),
                ("Bad / Hud paper over dark", UiTheme.Bad, hudOnDark),
                // 2026-12-29 去掉头顶标签底板：亮字 + 深色四向描边。这里守住“字/描边”对比度；
                // 具体有没有底板由 UnitLabels 的结构自检和真实 Player 截图把关。
                ("InkOnDark / WorldLabelOutline", UiTheme.InkOnDark, UiTheme.WorldLabelOutline),
                ("WorldNamePlayer / WorldLabelOutline", UiTheme.WorldNamePlayer, UiTheme.WorldLabelOutline),
                ("WorldNameEnemy / WorldLabelOutline", UiTheme.WorldNameEnemy, UiTheme.WorldLabelOutline),
                ("WorldNameEnemy2 / WorldLabelOutline", UiTheme.WorldNameEnemy2, UiTheme.WorldLabelOutline),
                ("WorldResGold / WorldLabelOutline", UiTheme.WorldResGold, UiTheme.WorldLabelOutline),
                ("WorldResWood / WorldLabelOutline", UiTheme.WorldResWood, UiTheme.WorldLabelOutline),
                ("WorldResOther / WorldLabelOutline", UiTheme.WorldResOther, UiTheme.WorldLabelOutline),
                ("WorldHpOk / WorldLabelOutline", UiTheme.WorldHpOk, UiTheme.WorldLabelOutline),
                // 2026-12-29：结算战报浅色版（和 HUD 同一套纸/墨），深色版的结果色仍由上面的 6×2 守卫。
                ("Ink / Report light card", UiTheme.Ink, reportLightCard),
                ("InkSoft / Report light card", UiTheme.InkSoft, reportLightCard),
                ("GoldText / Report light card", UiTheme.GoldText, reportLightCard),
                ("Ink / Report light primary", UiTheme.Ink, reportLightPrimary),
                ("Ink / Report light quit", UiTheme.Ink, reportLightQuit),
                ("Ink / Report light head band", UiTheme.Ink, reportLightHead),
                ("Ink / Report light row", UiTheme.Ink, reportLightRow),
                ("Ink / BarPaper over black", UiTheme.Ink, barWorst),
                ("InkSoft / BarPaper over black", UiTheme.InkSoft, barWorst),
                ("InkFaint / BarPaper over black", UiTheme.InkFaint, barWorst),
                ("Ok / BarPaper over black", UiTheme.Ok, barWorst),
                ("Warn / BarPaper over black", UiTheme.Warn, barWorst),
            };
            for (int i = 0; i < extraPairs.Length; i++)
            {
                float ratio = Contrast(extraPairs[i].Ink, extraPairs[i].Bg);
                if (ratio < 4.5f)
                {
                    problems++;
                    log.AppendLine($"[主题] {extraPairs[i].Name} 对比度 {ratio:0.00} < 4.5");
                }
            }

            var allowed = new HashSet<string>
            {
                "UiTheme.cs",
                "ArrowFx.cs",
                "BattleBootstrap.cs",
                "CameraRig.cs",
                "HdBuildings.cs",
                "HdUnits.cs",
                "HdVatRenderer.cs",
                "ParticleFx.cs",
            };
            string dir = Path.Combine(Application.dataPath, "Scripts", "Game");
            int rawHits = 0;
            int scanned = 0;
            if (Directory.Exists(dir))
            {
                foreach (string file in Directory.GetFiles(dir, "*.cs"))
                {
                    string name = Path.GetFileName(file);
                    if (allowed.Contains(name)) continue;
                    scanned++;
                    string[] lines = File.ReadAllLines(file, Encoding.UTF8);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string t = lines[i].TrimStart();
                        if (t.StartsWith("//")) continue;
                        if (!lines[i].Contains("new Color(")) continue;
                        rawHits++;
                        if (rawHits <= 8)
                            log.AppendLine($"[主题] 裸色：{name}:{i + 1}");
                    }
                }
            }
            if (rawHits > 0)
            {
                problems++;
                log.AppendLine($"[主题] UI 源码仍有 {rawHits} 处裸色（应改用 UiTheme token / 辅助函数，渲染特效文件已豁免）");
            }
            else
            {
                log.AppendLine($"[主题] 纸底 {textColors.Length} 项 × {lightSurfaces.Length} 面 + 战报 {resultColors.Length} 项 × 2 底"
                               + $" + 资源色 {resourceChecked} 项 + 深色底 {darkPairs.Length} 项 + 实际叠底 {extraPairs.Length} 项对比度通过；"
                               + $"UI 源码 {scanned} 个文件 0 处裸色");
            }

            // Prefab 里烘的是生成时的颜色：改了 UiTheme 却没重跑 Builder，源码/自检会绿但运行仍旧色。
            // 这里用最小但可失败的检查钉住当前资源格与关键按钮颜色，提醒重生成。
            string uiDir = Path.Combine(Application.dataPath, "Resources", "UI");
            int prefabChecks = 0;
            string topBarPath = Path.Combine(uiDir, "TopBar.prefab");
            if (File.Exists(topBarPath))
            {
                string topBar = File.ReadAllText(topBarPath, Encoding.UTF8);
                for (int i = 0; i < UiTheme.ResourceHex.Length; i++)
                {
                    string hex = UiTheme.ResourceHex[i].Substring(1);
                    if (topBar.Contains(hex)) continue;
                    problems++;
                    log.AppendLine($"[主题] TopBar.prefab 缺少资源色 #{hex}，可能没重跑 TopBarPrefabBuilder");
                }
                RequirePrefabFontFloor(topBar, "TopBar.prefab", log, ref problems);
                prefabChecks++;
            }
            string tuningPath = Path.Combine(uiDir, "TuningPanel.prefab");
            if (File.Exists(tuningPath))
            {
                string tuning = File.ReadAllText(tuningPath, Encoding.UTF8);
                // 2026-12-29：F4 表头比行深一档（TableHeaderFill）、数值格比行浅一档（TableValueFill），
                // 当前页签仍是 PaperLight；「应用并重开」仍是 Ok 底 + 米白字。
                // 静态守卫盯住这些容易漏重建的颜色。
                if (!tuning.Contains(ColorField("m_fontColor", UiTheme.InkOnDark)))
                {
                    problems++;
                    log.AppendLine("[主题] TuningPanel.prefab 缺少 InkOnDark 文字色，可能没重跑 TuningPrefabBuilder");
                }
                if (!tuning.Contains(ColorField("m_Color", UiTheme.TableHeaderFill)))
                {
                    problems++;
                    log.AppendLine("[主题] TuningPanel.prefab 缺少表头底色（TableHeaderFill），可能没重跑 TuningPrefabBuilder");
                }
                if (!tuning.Contains(ColorField("m_Color", UiTheme.TableValueFill)))
                {
                    problems++;
                    log.AppendLine("[主题] TuningPanel.prefab 缺少数值格底色（TableValueFill），可能没重跑 TuningPrefabBuilder");
                }
                if (!tuning.Contains(ColorField("m_Color", UiTheme.Ok)))
                {
                    problems++;
                    log.AppendLine("[主题] TuningPanel.prefab 的「应用并重开」底色不是 UiTheme.Ok，可能没重跑 TuningPrefabBuilder");
                }
                RequirePrefabFontFloor(tuning, "TuningPanel.prefab", log, ref problems);
                prefabChecks++;
            }
            string selPath = Path.Combine(uiDir, "SelPanel.prefab");
            if (File.Exists(selPath))
            {
                string sel = File.ReadAllText(selPath, Encoding.UTF8);
                if (!sel.Contains(ColorField("m_Color", UiTheme.Ok)))
                {
                    problems++;
                    log.AppendLine("[主题] SelPanel.prefab 的 Ok 填充不是当前 token，可能没重跑 SelPanelPrefabBuilder");
                }
                RequirePrefabFontFloor(sel, "SelPanel.prefab", log, ref problems);
                prefabChecks++;
            }
            if (prefabChecks > 0)
                log.AppendLine($"[主题] Prefab 颜色同步检查 {prefabChecks} 个通过");
            return problems;
        }

        /// <summary>把 Unity 序列化颜色写成当前 token 的样子，避免 guard 里再手抄一遍 RGB。</summary>
        private static string ColorField(string field, Color c)
        {
            // Unity 把 Color 写成最多 5 位小数（0.7422 / 0.63256）。这里必须用同一精度：
            // Lerp 出来的综合色（如 TabActiveFill）用 3 位小数永远匹配不上，会把正常 Prefab 误报成旧色。
            return field + ": {r: " + c.r.ToString("0.#####", CultureInfo.InvariantCulture)
                + ", g: " + c.g.ToString("0.#####", CultureInfo.InvariantCulture)
                + ", b: " + c.b.ToString("0.#####", CultureInfo.InvariantCulture)
                + ", a: " + c.a.ToString("0.#####", CultureInfo.InvariantCulture) + "}";
        }

        /// <summary>Prefab 里的字号是烘死的：任何场景文字都不得低于 15，否则重跑 Builder 后才发现就晚了。</summary>
        private static void RequirePrefabFontFloor(string yaml, string name, StringBuilder log, ref int problems)
        {
            float min = float.MaxValue;
            string worst = "字号";
            foreach (Match m in Regex.Matches(yaml, @"m_fontSize(?:Min)?:\s*([0-9.]+)"))
            {
                float v;
                if (!float.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) continue;
                if (v < min) { min = v; worst = m.Value.Trim(); }
            }
            if (min < 15f)
            {
                problems++;
                log.AppendLine($"[主题] {name} 里有低于 15 的字号（{worst}），可能没重跑 Builder 或新加了小字");
            }
        }

        private static Color Over(Color fg, Color bg)
        {
            float a = fg.a;
            return new Color(fg.r * a + bg.r * (1f - a), fg.g * a + bg.g * (1f - a),
                fg.b * a + bg.b * (1f - a), 1f);
        }

        private static Color Multiply(Color a, Color b)
        {
            return new Color(a.r * b.r, a.g * b.g, a.b * b.b, 1f);
        }

        private static float Contrast(Color a, Color b)
        {
            float la = RelativeLuminance(a);
            float lb = RelativeLuminance(b);
            float hi = Math.Max(la, lb);
            float lo = Math.Min(la, lb);
            return (hi + 0.05f) / (lo + 0.05f);
        }

        private static float RelativeLuminance(Color c)
        {
            return 0.2126f * Linear(c.r) + 0.7152f * Linear(c.g) + 0.0722f * Linear(c.b);
        }

        private static float Linear(float v)
        {
            return v <= 0.03928f ? v / 12.92f : Mathf.Pow((v + 0.055f) / 1.055f, 2.4f);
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

        // ---------------- 10.6b 导入导出纯逻辑（0.325） ----------------
        /// <summary>
        /// 地图/回放的校验、空槽位选择、重名、BOM、MapPreset 下标保持、导入/导出命名。
        /// 不弹系统对话框（原生对话框只能由用户手动验证），全部用临时目录和真实序列化文本测试。
        /// </summary>
        private static int TransferPass(StringBuilder log)
        {
            int problems = 0;
            const string tag = "[导入导出]";
            string mapDir = Path.Combine(Path.GetTempPath(), "ironcrown_uicheck_maps_transfer");
            string replayDir = Path.Combine(Path.GetTempPath(), "ironcrown_uicheck_replays_transfer");
            string oldMapDir = CustomMaps.DirOverride;
            string oldReplayDir = Replays.DirOverride;
            int oldSlots = CustomMaps.Slots;
            int oldMapPreset = GameSettings.MapPreset;
            int oldSides = GameSettings.Sides;
            int[] oldCounts = (int[])GameSettings.SideCounts.Clone();
            try
            {
                if (Directory.Exists(mapDir)) Directory.Delete(mapDir, true);
                if (Directory.Exists(replayDir)) Directory.Delete(replayDir, true);
                CustomMaps.DirOverride = mapDir;
                Replays.DirOverride = replayDir;
                CustomMaps.Slots = 4;
                GameSettings.Sides = 2;
                GameSettings.SideCounts[0] = 1;
                GameSettings.SideCounts[1] = 1;
                GameSettings.SideCounts[2] = 1;

                var map = MapData.FromWorld(World.CreateDefault(64));
                string mapText = map.Serialize();
                MapData parsed;
                string err;
                if (!MapTransfer.TryParse(mapText, out parsed, out err) || parsed == null || parsed.Size != 64)
                {
                    problems++;
                    log.AppendLine(tag + " 合法地图解析失败：" + err);
                }
                if (!MapTransfer.TryParse("\uFEFF" + mapText, out parsed, out err))
                {
                    problems++;
                    log.AppendLine(tag + " 带 BOM 的地图解析失败：" + err);
                }
                if (MapTransfer.TryParse("hello", out parsed, out err))
                {
                    problems++;
                    log.AppendLine(tag + " 非地图文件没有被拒绝");
                }
                if (MapTransfer.TryParse("IRONCROWNMAP2\nsize 99999999\n", out parsed, out err))
                {
                    problems++;
                    log.AppendLine(tag + " 超大尺寸地图没有被解析前拦截");
                }
                else if (err == null || !err.Contains("尺寸"))
                {
                    problems++;
                    log.AppendLine(tag + " 超大尺寸地图的错误提示不对：" + err);
                }

                // 空槽位：优先当前槽（空），否则第一个空槽；全满返回 0。
                CustomMaps.Save(2, map);
                CustomMaps.Save(3, map);
                if (MapTransfer.NextEmptySlot(1) != 1 || MapTransfer.NextEmptySlot(2) != 1
                    || MapTransfer.NextEmptySlot(4) != 4)
                {
                    problems++;
                    log.AppendLine(tag + " 空槽位选择不对：" + MapTransfer.NextEmptySlot(1) + "/"
                        + MapTransfer.NextEmptySlot(2) + "/" + MapTransfer.NextEmptySlot(4));
                }

                // MapPreset 是列表下标：导入到更靠前的新槽后，原选中的自定义槽位不能漂移。
                GameSettings.MapPreset = MapLibrary.Count + 1;   // 槽位列表 {2,3} 中的槽位 3
                int oldSelected = MapTransfer.CaptureSelectedCustomSlot();
                CustomMaps.Save(1, map);                         // 模拟导入到第一个空槽 1
                MapTransfer.RestoreSelectedCustomSlot(oldSelected);
                if (oldSelected != 3 || GameSettings.MapPreset != MapLibrary.Count + 2)
                {
                    problems++;
                    log.AppendLine(tag + " MapPreset 下标没有保持：oldSlot=" + oldSelected
                        + " MapPreset=" + GameSettings.MapPreset + "（期望 " + (MapLibrary.Count + 2) + "）");
                }

                CustomMaps.Save(4, map);                         // 1..4 全满
                if (MapTransfer.NextEmptySlot(2) != 0)
                {
                    problems++;
                    log.AppendLine(tag + " 槽位全满时仍返回空槽：" + MapTransfer.NextEmptySlot(2));
                }

                string nm = MapTransfer.NameFromFile("测试地图?.txt", "fallback");
                if (string.IsNullOrEmpty(nm) || nm.Length > 16 || nm.Contains("?") || nm.Contains("/"))
                {
                    problems++;
                    log.AppendLine(tag + " 导入地图名清洗不对：" + nm);
                }
                CustomMaps.SetName(1, "测试图");
                if (MapTransfer.SuggestedExportName(1) != "测试图")
                {
                    problems++;
                    log.AppendLine(tag + " 地图导出建议名不对：" + MapTransfer.SuggestedExportName(1));
                }

                if (!MapTransfer.CompatibleWithCurrentMode(map))
                {
                    problems++;
                    log.AppendLine(tag + " 1v1 默认地图被判定为与当前模式不兼容");
                }
                GameSettings.SideCounts[0] = 2;
                GameSettings.SideCounts[1] = 2;
                if (MapTransfer.CompatibleWithCurrentMode(map))
                {
                    problems++;
                    log.AppendLine(tag + " 只有 1 座主城的图被判定为兼容 2v2");
                }
                GameSettings.SideCounts[0] = 1;
                GameSettings.SideCounts[1] = 1;

                // 回放：合法、BOM、重名、非法、内嵌地图与开局规模不匹配。
                var replay = new Replay();
                replay.Header.Map = map;
                replay.Header.PerSide = 1;
                replay.Header.Duration = 60f;
                replay.Header.GameOver = true;
                replay.Header.Winner = Team.Player;
                string replayText = replay.Serialize();
                Replay parsedReplay;
                if (!ReplayTransfer.TryValidate(replayText, out parsedReplay, out err) || parsedReplay == null)
                {
                    problems++;
                    log.AppendLine(tag + " 合法回放校验失败：" + err);
                }
                if (!ReplayTransfer.TryValidate("\uFEFF" + replayText, out parsedReplay, out err))
                {
                    problems++;
                    log.AppendLine(tag + " 带 BOM 回放校验失败：" + err);
                }
                if (ReplayTransfer.TryValidate("hello", out parsedReplay, out err))
                {
                    problems++;
                    log.AppendLine(tag + " 非法回放没有被拒绝");
                }
                string saved1, saved2, importErr;
                if (!ReplayTransfer.ImportText("测试回放.icr", replayText, out saved1, out importErr)
                    || string.IsNullOrEmpty(saved1) || !File.Exists(saved1))
                {
                    problems++;
                    log.AppendLine(tag + " 回放导入失败：" + importErr);
                }
                if (!ReplayTransfer.ImportText("测试回放.icr", replayText, out saved2, out importErr)
                    || string.IsNullOrEmpty(saved2) || saved2 == saved1 || !File.Exists(saved2))
                {
                    problems++;
                    log.AppendLine(tag + " 回放重名导入没有自动改名：" + importErr);
                }
                else if (!Path.GetFileName(saved2).Contains("-2"))
                {
                    problems++;
                    log.AppendLine(tag + " 回放重名文件后缀不对：" + Path.GetFileName(saved2));
                }
                var listed = Replays.List(10);
                if (listed.Count != 2)
                {
                    problems++;
                    log.AppendLine(tag + " 回放导入后列表数量不对：" + listed.Count);
                }

                replay.Header.Sides = 2;
                replay.Header.SideCounts[0] = 2;
                replay.Header.SideCounts[1] = 2;
                replay.Header.SideCounts[2] = 1;
                if (ReplayTransfer.TryValidate(replay.Serialize(), out parsedReplay, out err))
                {
                    problems++;
                    log.AppendLine(tag + " 内嵌地图覆盖不了开局规模的回放没有被拒绝");
                }

                if (problems == 0) log.AppendLine(tag + " PASS：地图/回放校验、空槽位、重名、BOM、MapPreset 与导出命名都正常");
                else log.AppendLine(tag + " FAIL：" + problems + " 个问题");
            }
            catch (Exception e)
            {
                problems++;
                log.AppendLine(tag + " 异常：" + e);
            }
            finally
            {
                CustomMaps.DirOverride = oldMapDir;
                Replays.DirOverride = oldReplayDir;
                CustomMaps.Slots = oldSlots;
                GameSettings.MapPreset = oldMapPreset;
                GameSettings.Sides = oldSides;
                for (int i = 0; i < oldCounts.Length && i < GameSettings.SideCounts.Length; i++)
                    GameSettings.SideCounts[i] = oldCounts[i];
                GameSettings.Save();
                try { if (Directory.Exists(mapDir)) Directory.Delete(mapDir, true); } catch { }
                try { if (Directory.Exists(replayDir)) Directory.Delete(replayDir, true); } catch { }
            }
            return problems;
        }

        // ---------------- 10.7 新手教程 ----------------
        /// <summary>
        /// 教程条：能打开、第一步文案非空、「跳过这步」只跳当前一步（2026-12-13 改：
        /// 以前这个按钮是"跳过整段教程"，玩家反馈和它写的位置对不上）。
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

                // 教程补给要"给足"（2026-12-13 玩家要求）：第一步就该有金/木/食/石四样垫底
                var p0 = world.Players[(int)Team.Player];
                if (p0.Gold < 300 || p0.Wood < 400 || p0.Food < 300 || p0.Stone < 300)
                {
                    problems++;
                    log.AppendLine(tag + " 教程补给不足：金 " + p0.Gold + " 木 " + p0.Wood
                                   + " 食 " + p0.Food + " 石 " + p0.Stone + "（期望 ≥300/400/300/300）");
                }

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

                // 13 步逐条都能放进提示框（其中第 13 步是两行快捷键）。
                problems += CheckTextWidth(go, log, tag + "-第1步");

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
                    Canvas.ForceUpdateCanvases();
                    string after = texts.Length > 0 ? texts[0].text : "";
                    if (!tutorial.IsOpen)
                    {
                        problems++;
                        log.AppendLine(tag + " 点「跳过这步」把整段教程关掉了 —— 应该只跳这一步");
                    }
                    if (!after.Contains("第 2"))
                    {
                        problems++;
                        log.AppendLine(tag + " 点「跳过这步」没有进到第 2 步：「" + after + "」");
                    }

                    problems += CheckTextWidth(go, log, tag + "-第2步");
                    // 继续把后面的步骤跳到屏幕上逐条量宽度/字号；快捷键那一步（两行）也在这里被量到。
                    for (int guard = 0; guard < Tutorial.StepCount - 2 && tutorial.IsOpen; guard++)
                    {
                        var skipNow = Find(panel, "Btn.跳过");
                        if (skipNow == null) break;
                        var skipBtn = skipNow.GetComponent<Button>();
                        if (skipBtn == null) break;
                        Click(skipBtn);
                        Canvas.ForceUpdateCanvases();
                        if (!tutorial.IsOpen) break;
                        problems += CheckTextWidth(go, log, tag + "-第" + (guard + 3) + "步");
                    }
                }

                if (Find(go.transform, "Ring") == null)
                {
                    problems++;
                    log.AppendLine(tag + " 缺高亮圈（Ring）—— 教程「指给你看」这一半就没了");
                }

                log.AppendLine(tag + " 首步提示「" + step + "」，「跳过这步」可用，高亮圈已建");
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

                // 造 12 份：一屏只能放 8 行，必须真的出现可滚动的余量。
                for (int i = 0; i < 12; i++)
                {
                    string saved = Replays.Save(replay, "scroll" + i);
                    if (string.IsNullOrEmpty(saved))
                    {
                        problems++;
                        log.AppendLine(tag + " 存录像失败（第 " + i + " 份）");
                        return problems;
                    }
                }

                var listed = Replays.List(Replays.MaxFiles);
                if (listed.Count != 12)
                {
                    problems++;
                    log.AppendLine(tag + " 存了 12 份却列出来 " + listed.Count + " 份");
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

                // 列表必须真的能滚：内容高于视口，而且右边有 Scrollbar 手柄。
                var scroll = canvas.GetComponentInChildren<ScrollRect>(true);
                bool scrollOk = false;
                string scrollWhy = "";
                if (scroll == null || scroll.viewport == null || scroll.content == null)
                {
                    scrollWhy = "缺 ScrollRect/Viewport/Content";
                }
                else
                {
                    float ch = scroll.content.rect.height;
                    float vh = scroll.viewport.rect.height;
                    bool bar = scroll.verticalScrollbar != null && scroll.verticalScrollbar.handleRect != null
                               && scroll.verticalScrollbarVisibility == ScrollRect.ScrollbarVisibility.Permanent;
                    scrollOk = ch > vh + 1f && bar;
                    scrollWhy = "contentH=" + ch.ToString("0") + " viewportH=" + vh.ToString("0") + " bar=" + bar;
                }
                if (!scrollOk)
                {
                    problems++;
                    log.AppendLine(tag + " 回放列表滚不起来（" + scrollWhy + "）");
                }

                var viewportRt = Find(win, "Viewport") as RectTransform;
                var contentRt = Find(win, "Content") as RectTransform;
                var contentBoxes = new List<KeyValuePair<string, Rect>>();
                var panelBoxes = new List<KeyValuePair<string, Rect>>();
                string closeName = "Btn.关  闭";
                var close = Find(win, closeName) as RectTransform;
                if (close == null) { problems++; log.AppendLine(tag + " 缺「关闭」按钮"); }
                var importReplay = Find(win, "Btn.导入回放") as RectTransform;
                if (importReplay == null || importReplay.GetComponent<Button>() == null)
                {
                    problems++;
                    log.AppendLine(tag + " 缺「导入回放」按钮");
                }
                var exportReplay = Find(win, "Btn.导出") as RectTransform;
                if (exportReplay == null || exportReplay.GetComponent<Button>() == null)
                {
                    problems++;
                    log.AppendLine(tag + " 缺回放行「导出」按钮");
                }

                // 只量当前活跃的 12 行 × 2 + 清空 + 关闭；内容里的行只要求横向不超出视口，
                // 纵向超出视口是滚动列表的正常状态。
                var btns = new List<RectTransform>();
                CollectButtons(win, btns);
                foreach (var b in btns)
                {
                    var bb = RectTransformUtility.CalculateRelativeRectTransformBounds(canvas, b);
                    var br = new Rect(bb.min.x, bb.min.y, bb.size.x, bb.size.y);
                    bool inContent = contentRt != null && b.IsChildOf(contentRt);
                    if (inContent)
                    {
                        contentBoxes.Add(new KeyValuePair<string, Rect>(b.name, br));
                        if (viewportRt != null)
                        {
                            var vb = RectTransformUtility.CalculateRelativeRectTransformBounds(canvas, viewportRt);
                            var vr = new Rect(vb.min.x, vb.min.y, vb.size.x, vb.size.y);
                            if (br.xMin < vr.xMin - 1.5f || br.xMax > vr.xMax + 1.5f)
                            {
                                problems++;
                                log.AppendLine(tag + "「" + b.name + "」横向超出滚动视口");
                            }
                        }
                        continue;
                    }

                    panelBoxes.Add(new KeyValuePair<string, Rect>(b.name, br));

                    const float tol = 1.5f;
                    if (br.xMin < wr.xMin - tol || br.xMax > wr.xMax + tol ||
                        br.yMin < wr.yMin - tol || br.yMax > wr.yMax + tol)
                    {
                        problems++;
                        log.AppendLine(tag + "「" + b.name + "」超出窗体");
                    }
                }

                if (btns.Count != 12 + 12 + 12 + 3)
                {
                    problems++;
                    log.AppendLine(tag + " 按钮数不对：" + btns.Count + "（期望 12 行 + 12 导出 + 12 删 + 清空 + 关闭 + 导入回放 = 39）");
                }

                // 2026-12-15 玩家截图：列表整块跑到面板右半边。这里钉住"第一列必须贴近视口左缘"。
                if (viewportRt != null && contentBoxes.Count > 0)
                {
                    float minRowX = float.MaxValue;
                    for (int i = 0; i < contentBoxes.Count; i++)
                        minRowX = Mathf.Min(minRowX, contentBoxes[i].Value.xMin);
                    var vb = RectTransformUtility.CalculateRelativeRectTransformBounds(canvas, viewportRt);
                    if (minRowX > vb.min.x + 12f)
                    {
                        problems++;
                        log.AppendLine(tag + " 列表没有贴着视口左缘：minX=" + minRowX.ToString("0")
                                       + " 视口左缘=" + vb.min.x.ToString("0"));
                    }
                    else
                    {
                        log.AppendLine(tag + " 列表左对齐：首列 minX=" + minRowX.ToString("0")
                                       + "，视口左缘=" + vb.min.x.ToString("0"));
                    }
                }

                for (int i = 0; i < contentBoxes.Count; i++)
                    for (int j = i + 1; j < contentBoxes.Count; j++)
                    {
                        if (!contentBoxes[i].Value.Overlaps(contentBoxes[j].Value)) continue;
                        problems++;
                        log.AppendLine(tag + "「" + contentBoxes[i].Key + "」与「" + contentBoxes[j].Key + "」重叠");
                    }

                for (int i = 0; i < panelBoxes.Count; i++)
                    for (int j = i + 1; j < panelBoxes.Count; j++)
                    {
                        if (!panelBoxes[i].Value.Overlaps(panelBoxes[j].Value)) continue;
                        problems++;
                        log.AppendLine(tag + "「" + panelBoxes[i].Key + "」与「" + panelBoxes[j].Key + "」重叠");
                    }

                problems += CheckTextWidth(go, log, tag + "-录像列表");

                log.AppendLine(tag + " 12 份录像可列出、39 个活跃按钮、右侧滚动条 " + scrollWhy
                               + "；窗体 " + wr.width.ToString("0") + "×" + wr.height.ToString("0")
                               + " 内的按钮无重叠");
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
            // 回放列表把 60 行都建好、只激活有录像的行；这里只收活跃按钮，
            // 否则会把被裁在滚动视口外面的行也当"出界/重叠"。
            if (!root.gameObject.activeInHierarchy) return;
            var btn = root.GetComponent<UnityEngine.UI.Button>();
            if (btn != null) outList.Add(root as RectTransform);
            for (int i = 0; i < root.childCount; i++) CollectButtons(root.GetChild(i), outList);
        }

        // ---------------- 10.4b 自定义音乐面板（0.327） ----------------
        private static int MusicLibraryPass(StringBuilder log)
        {
            int problems = 0;
            const string tag = "[自定义音乐]";
            string dir = Path.Combine(Path.GetTempPath(), "ironcrown_uicheck_music");
            string oldDir = CustomMusic.DirOverride;
            string oldSelected = CustomMusic.SelectedName;
            int oldMode = GameSettings.MusicMode;
            var go = new GameObject("UiCheckMusicLibrary");
            try
            {
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
                CustomMusic.DirOverride = dir;
                CustomMusic.SelectedName = "";
                for (int i = 0; i < 12; i++)
                {
                    string saved, err;
                    if (!CustomMusic.ImportBytes("Track" + i.ToString("00") + ".mp3",
                            new byte[] { (byte)(i + 1) }, out saved, out err))
                    {
                        problems++;
                        log.AppendLine(tag + " 预置曲目失败：" + err);
                    }
                }

                var panel = go.AddComponent<MusicLibraryPanel>();
                bool closed = false;
                panel.OnClosed = () => closed = true;
                panel.Init(null);
                panel.SetOpen(true);

                var canvas = Find(go.transform, "MusicLibraryCanvas") as RectTransform;
                var win = canvas != null ? Find(canvas, "Panel") as RectTransform : null;
                if (win == null)
                {
                    problems++;
                    log.AppendLine(tag + " 找不到 Panel");
                    return problems;
                }
                ForceCanvasSize(canvas, 1920f, 1080f);
                Canvas.ForceUpdateCanvases();

                var import = Find(win, "Btn.导入音乐") as RectTransform;
                var bundled = Find(win, "Btn.改用内置曲") as RectTransform;
                var close = Find(win, "Btn.关  闭") as RectTransform;
                if (import == null || import.GetComponent<Button>() == null) { problems++; log.AppendLine(tag + " 缺导入按钮"); }
                if (bundled == null || bundled.GetComponent<Button>() == null) { problems++; log.AppendLine(tag + " 缺改用内置曲按钮"); }
                if (close == null || close.GetComponent<Button>() == null) { problems++; log.AppendLine(tag + " 缺关闭按钮"); }

                var scroll = canvas.GetComponentInChildren<ScrollRect>(true);
                bool scrollOk = scroll != null && scroll.viewport != null && scroll.content != null
                                && scroll.content.rect.height > scroll.viewport.rect.height + 1f
                                && scroll.verticalScrollbar != null;
                if (!scrollOk)
                {
                    problems++;
                    log.AppendLine(tag + " 12 首曲子应可滚动（scroll=" + (scroll != null) + "）");
                }

                var row0 = Find(win, "Row0") as RectTransform;
                var row1 = Find(win, "Row1") as RectTransform;
                var row0Text = row0 != null ? row0.GetComponentInChildren<TextMeshProUGUI>(true) : null;
                if (row0 == null || row1 == null || row0Text == null
                    || !row0Text.text.Contains("Track00.mp3"))
                {
                    problems++;
                    log.AppendLine(tag + " 行没有列出导入曲目：" + (row0Text != null ? row0Text.text : "<无 Row0>"));
                }

                Click(row0 != null ? row0.GetComponent<Button>() : null);
                Canvas.ForceUpdateCanvases();
                string selectedText = row0Text != null ? row0Text.text : "";
                bool selectedOk = GameSettings.MusicMode == GameSettings.MusicModeCustom
                                  && CustomMusic.SelectedName == "Track00.mp3"
                                  && selectedText.StartsWith("当前 · Track00.mp3");
                if (!selectedOk)
                {
                    problems++;
                    log.AppendLine(tag + " 点行选用失败：mode=" + GameSettings.MusicMode + " sel="
                                   + CustomMusic.SelectedName + " text=" + selectedText);
                }

                Click(bundled != null ? bundled.GetComponent<Button>() : null);
                Canvas.ForceUpdateCanvases();
                bool bundledOk = GameSettings.MusicMode == GameSettings.MusicModeBundled;
                if (!bundledOk)
                {
                    problems++;
                    log.AppendLine(tag + " 改用内置曲失败：mode=" + GameSettings.MusicMode);
                }

                Click(row0 != null ? row0.GetComponent<Button>() : null);
                Canvas.ForceUpdateCanvases();
                int before = CustomMusic.Count;
                var del0 = Find(win, "Del0") as RectTransform;
                Click(del0 != null ? del0.GetComponent<Button>() : null);
                Canvas.ForceUpdateCanvases();
                bool deleteOk = CustomMusic.Count == before - 1
                                && GameSettings.MusicMode == GameSettings.MusicModeCustom
                                && row0Text != null && row0Text.text.Contains("Track01.mp3");
                if (!deleteOk)
                {
                    problems++;
                    log.AppendLine(tag + " 删除当前曲后没有自动切到下一首：count=" + CustomMusic.Count
                                   + " mode=" + GameSettings.MusicMode + " row0="
                                   + (row0Text != null ? row0Text.text : "?"));
                }

                Click(close != null ? close.GetComponent<Button>() : null);
                if (panel.IsOpen || !closed)
                {
                    problems++;
                    log.AppendLine(tag + " 关闭按钮没有关闭/回调（open=" + panel.IsOpen + " closed=" + closed + "）");
                }

                // 触摸端：同一个面板必须被 TouchPanelView 包成全屏滚动 + 返回。
                bool oldTouch = DeviceInput.ForceTouch;
                var touchGo = new GameObject("UiCheckMusicLibraryTouch");
                try
                {
                    DeviceInput.ForceTouch = true;
                    var touchPanel = touchGo.AddComponent<MusicLibraryPanel>();
                    touchPanel.Init(null);
                    touchPanel.SetOpen(true);
                    var touchView = touchGo.GetComponentInChildren<TouchPanelView>(true);
                    if (touchView == null)
                    {
                        problems++;
                        log.AppendLine(tag + " 触摸模式没有 TouchPanelView 包裹");
                    }
                    else if (Mathf.Abs(touchView.Zoom - TouchPanelView.EffectiveZoom(TouchPanelView.ReplayZoom)) > 0.001f)
                    {
                        problems++;
                        log.AppendLine(tag + " 触摸倍率不对：" + touchView.Zoom);
                    }
                }
                finally
                {
                    DeviceInput.ForceTouch = oldTouch;
                    UnityEngine.Object.DestroyImmediate(touchGo);
                }

                if (problems == 0)
                    log.AppendLine("[自定义音乐面板] 12 首列表可滚动；点行切自定义、改用内置曲、删除后自动选下一首、关闭回调、触摸包裹都正常");
            }
            catch (Exception e)
            {
                problems++;
                log.AppendLine(tag + " 自检崩了：" + e);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                CustomMusic.DirOverride = oldDir;
                if (string.IsNullOrEmpty(oldSelected)) PlayerPrefs.DeleteKey("IronCrown.Music.CustomSelected");
                else CustomMusic.SelectedName = oldSelected;
                PlayerPrefs.Save();
                GameSettings.MusicMode = oldMode;
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            }
            return problems;
        }

        // ---------------- 10.5 启动页 ----------------

        /// <summary>
        /// 启动页：背景图 + 标题 + 6 个按钮 + 一行"本局配置"。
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

                string[] names = { "开 始 游 戏", "设  置", "回  放", "地图编辑",
                    "第一次玩？点这里走一遍教程（约 1 分钟）", "退  出" };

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
                    string[] texts = { "VeniTitle", "RiseTitle", "Title", "Summary" };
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

                    // 2026-12-29：用户要求去掉启动页的深色底板；中心标题和本局配置改回直接压美术，
                    // 靠「深墨绿 + 金色」描边保证清晰。这里禁止深色底板回潮，并确认描边还在。
                    if (Find(canvas, "TitlePlate") != null || Find(canvas, "SummaryPlate") != null)
                    {
                        problems++;
                        log.AppendLine(tag + " " + label + " 出现了标题深色底板（玩家要求全部去掉）");
                    }
                    string[] outlined = { "Title", "Summary" };
                    for (int oi = 0; oi < outlined.Length; oi++)
                    {
                        var t = Find(canvas, outlined[oi]);
                        if (t == null || t.GetComponents<Outline>().Length < 1)
                        {
                            problems++;
                            log.AppendLine(tag + " " + label + "「" + outlined[oi] + "」缺深色/金色描边");
                        }
                    }

                    if (boxes.Count >= 5)
                    {
                        var play = boxes[0].Value;      // 开始：420 宽
                        var settings = boxes[1].Value;  // 左
                        var replay = boxes[2].Value;    // 回放
                        var editor = boxes[3].Value;    // 地图编辑
                        var tutorial = boxes[4].Value;  // 新手教程
                        var quit = boxes[5].Value;      // 退出：420 宽

                        // 三行对齐：上下两行同宽；中间三个等宽，左右边缘正好贴住上下两行
                        bool aligned = Mathf.Abs(play.width - quit.width) < 1f
                                       && Mathf.Abs(settings.width - replay.width) < 1f
                                       && Mathf.Abs(replay.width - editor.width) < 1f
                                       && Mathf.Abs(tutorial.width - play.width) < 1f
                                       && Mathf.Abs(settings.xMin - play.xMin) < 2f
                                       && Mathf.Abs(editor.xMax - play.xMax) < 2f;
                       if (!aligned) { problems++; log.AppendLine(tag + " " + label + " 三行按钮没有对齐"); }
                        // 教程在退出上方：y 更大（屏幕坐标）
                        if (tutorial.center.y <= quit.center.y) { problems++; log.AppendLine(tag + " 新手教程不在退出上方"); }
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

                // 分页布局：每一页都真的点开量一遍。行名覆盖所有设置行，
                // 漏一行=玩家再也看不到那个设置；键位页还单独量 18 个键位的宽度。
                string[][] pages =
                {
                    new[]
                    {
                        "音量", "音乐", "阴影", "小地图", "血条文字", "界面大小", "标签避让", "结算战报",
                        "小兵外观", "建筑外观", "地形外观", "窗口大小", "战争迷雾",
                        "高清保护", "远程风筝", "正文字体",
                    },
                    new[]
                    {
                        "对局方数", "每方人数", "AI 难度", "AI 性格", "起始资源", "地图大小",
                        "对战地图", "自定义地图", "治疗方式", "资源再生", "自动列阵", "建筑自修", "保存回放",
                    },
                    new string[0],
                    new[]
                    {
                        "性能档", "性能模式", "最小化/失焦继续运行", "路径复用", "自动画质",
                        "自动模拟减速", "减速下限", "空闲农民自动采集", "显示调试信息",
                        "兵营面板上限", "选择光圈上限",
                    },
                };

                var tabBtns = new Button[SettingsPanel.TabCount];
                for (int i = 0; i < tabBtns.Length; i++)
                {
                    var tab = Find(win, "Tab." + SettingsPanel.TabTitles[i]) as RectTransform;
                    tabBtns[i] = tab != null ? tab.GetComponent<Button>() : null;
                    if (tabBtns[i] == null)
                    {
                        problems++;
                        log.AppendLine(tag + " 缺分页「" + SettingsPanel.TabTitles[i] + "」");
                    }
                }

                string[] footers = { "自定义音乐", "规则与数据", "自定义参数", "恢复默认", "关  闭" };
                var footerRts = new List<Transform>(footers.Length);
                for (int i = 0; i < footers.Length; i++)
                {
                    var b = Find(win, "Btn." + footers[i]);
                    if (b == null)
                    {
                        problems++;
                        log.AppendLine(tag + " 缺底部按钮「" + footers[i] + "」");
                        continue;
                    }
                    footerRts.Add(b);
                }

                int totalRows = 0;
                int expectedRows = 0;
                for (int p = 0; p < pages.Length; p++) expectedRows += pages[p].Length;
                for (int p = 0; p < SettingsPanel.TabCount; p++)
                {
                    if (tabBtns[p] != null) tabBtns[p].onClick.Invoke();
                    Canvas.ForceUpdateCanvases();
                    if (panel.CurrentTab != p)
                    {
                        problems++;
                        log.AppendLine(tag + " 点分页「" + SettingsPanel.TabTitles[p] + "」没切过去（现在 "
                                       + panel.CurrentTab + "）");
                    }

                    var boxes = new List<KeyValuePair<string, Rect>>();
                    for (int i = 0; i < tabBtns.Length; i++)
                    {
                        if (tabBtns[i] == null) continue;
                        var bb = RectTransformUtility.CalculateRelativeRectTransformBounds(canvas, tabBtns[i].transform);
                        boxes.Add(new KeyValuePair<string, Rect>("分页." + SettingsPanel.TabTitles[i],
                            new Rect(bb.min.x, bb.min.y, bb.size.x, bb.size.y)));
                    }
                    for (int i = 0; i < footerRts.Count; i++)
                    {
                        var bb = RectTransformUtility.CalculateRelativeRectTransformBounds(canvas, footerRts[i]);
                        boxes.Add(new KeyValuePair<string, Rect>(footers[i],
                            new Rect(bb.min.x, bb.min.y, bb.size.x, bb.size.y)));
                    }

                    for (int i = 0; i < pages[p].Length; i++)
                    {
                        string name = pages[p][i];
                        string rowName = name == "音量" ? "VolumeRow" : "Btn." + name;
                        var row = Find(win, rowName) as RectTransform;
                        if (row == null)
                        {
                            problems++;
                            log.AppendLine(tag + " 缺行「" + name + "」");
                            continue;
                        }
                        totalRows++;
                        if (!row.gameObject.activeInHierarchy) continue;   // 条件行/当前页隐藏

                        var rb = RectTransformUtility.CalculateRelativeRectTransformBounds(canvas, row);
                        var rr = new Rect(rb.min.x, rb.min.y, rb.size.x, rb.size.y);
                        boxes.Add(new KeyValuePair<string, Rect>(name, rr));

                        if (rr.yMin < wb.min.y - 0.5f || rr.yMax > wb.max.y + 0.5f ||
                            rr.xMin < wb.min.x - 0.5f || rr.xMax > wb.max.x + 0.5f)
                        {
                            problems++;
                            log.AppendLine(string.Format("{0} 「{1}」跑出窗体：y {2:0}..{3:0}（窗体 y {4:0}..{5:0}）",
                                tag, name, rr.yMin, rr.yMax, wb.min.y, wb.max.y));
                        }
                    }

                    int overlaps = 0;
                    for (int i = 0; i < boxes.Count; i++)
                        for (int j = i + 1; j < boxes.Count; j++)
                        {
                            if (!boxes[i].Value.Overlaps(boxes[j].Value)) continue;
                            overlaps++;
                            problems++;
                            log.AppendLine(tag + " 页「" + SettingsPanel.TabTitles[p] + "」重叠：「"
                                           + boxes[i].Key + "」与「" + boxes[j].Key + "」");
                        }

                    float bottom = 0f;
                    for (int i = 0; i < boxes.Count; i++) bottom = Mathf.Min(bottom, boxes[i].Value.yMin);
                    log.AppendLine(string.Format("{0} 页「{1}」：{2} 个可点项，重叠 {3}；最低点 y {4:0}，窗体底 y {5:0}，余量 {6:0}",
                        tag, SettingsPanel.TabTitles[p], boxes.Count, overlaps, bottom, wb.min.y, bottom - wb.min.y));

                    problems += CheckTextWidth(go, log, tag + "-" + SettingsPanel.TabTitles[p]);
                }

                // 性能页的两项界面上限：不是下拉，而是可直接输入的数值框。
                {
                    int[] caps = { Tunables.IdBarracksListCap, Tunables.IdSelectionRingCap };
                    bool capsOk = true;
                    bool capsInk = true;
                    for (int i = 0; i < caps.Length; i++)
                    {
                        var row = Find(win, "Btn." + Tunables.Labels[caps[i]]) as RectTransform;
                        var value = row != null ? Find(row, "Value") : null;
                        var input = value != null ? value.GetComponent<TMP_InputField>() : null;
                        if (input == null || input.text != Tunables.Format(caps[i]))
                        {
                            problems++;
                            capsOk = false;
                            log.AppendLine(tag + " 性能上限「" + Tunables.Labels[caps[i]] + "」不是可输入的数值框");
                        }
                        else if (input.textComponent != null
                                 && input.textComponent.color != UiTheme.Ink)
                        {
                            capsInk = false;
                            problems++;
                            log.AppendLine(tag + " 性能上限「" + Tunables.Labels[caps[i]]
                                           + "」数字不是深墨色（TMP 默认白字会看不清）");
                        }
                    }
                    if (capsOk)
                        log.AppendLine(tag + " 性能上限可直接输入：兵营面板上限 / 选择光圈上限");
                    if (capsOk && capsInk)
                        log.AppendLine(tag + " 性能上限数值文字：浅纸底 + 深墨字");
                }

                if (totalRows != expectedRows)
                {
                    problems++;
                    log.AppendLine(tag + " 行数不对：应为 " + expectedRows + "，实测 " + totalRows);
                }

                // 按键页：18 个动作都要有按钮，而且长键名/长动作名不许挤出按钮。
                var actions = KeyBindings.AllActions();
                int keyFound = 0;
                for (int i = 0; i < actions.Length; i++)
                {
                    var a = (GameAction)actions.GetValue(i);
                    var keyGo = Find(win, "Key." + a) as RectTransform;
                    if (keyGo == null)
                    {
                        problems++;
                        log.AppendLine(tag + " 缺键位按钮「" + KeyBindings.LabelOf(a) + "」");
                        continue;
                    }
                    keyFound++;
                    var keyText = keyGo.GetComponentInChildren<TMP_Text>(true);
                    if (keyText != null && keyText.preferredWidth > keyText.rectTransform.rect.width + 2f)
                    {
                        problems++;
                        log.AppendLine(tag + " 键位文字超出按钮：「" + keyText.text + "」需要 "
                                       + keyText.preferredWidth.ToString("0") + "，只有 "
                                       + keyText.rectTransform.rect.width.ToString("0"));
                    }
                }
                if (keyFound != actions.Length)
                {
                    problems++;
                    log.AppendLine(tag + " 键位数不对：应为 " + actions.Length + "，实测 " + keyFound);
                }

                // ---- 规则与数据页：**通过按钮点开**（不是直接调 Show），确认接线和射线都通 ----
                try
                {
                    var rulesBtn = Find(win, "Btn.规则与数据");
                    var btnComp = rulesBtn != null ? rulesBtn.GetComponent<Button>() : null;
                    bool clicked = false;
                    if (btnComp != null && btnComp.onClick != null)
                    {
                        btnComp.onClick.Invoke();
                        clicked = true;
                    }

                    var rp = RulesPage.Root;
                    string body = "";
                    bool hotkeyDoc = false, touchDoc = false, transferDoc = false, autoGatherDoc = false;
                    bool gameFileDoc = false, gameMusicDoc = false;
                    if (rp != null)
                    {
                        var texts = rp.GetComponentsInChildren<TextMeshProUGUI>(true);
                        for (int i = 0; i < texts.Length; i++)
                        {
                            if (texts[i].text.Length > body.Length) body = texts[i].text;
                            if (texts[i].text.Contains("快捷键") && texts[i].text.Contains("左键"))
                                hotkeyDoc = true;
                            if (texts[i].text.Contains("手机触控")) touchDoc = true;
                    if (texts[i].text.Contains("adb push")) transferDoc = true;
                    if (texts[i].text.Contains("空闲农民自动采集")) autoGatherDoc = true;
                    if (texts[i].text.Contains("导入回放") && texts[i].text.Contains("导 出")) gameFileDoc = true;
                    if (texts[i].text.Contains("自定义音乐") && texts[i].text.Contains("32MB")) gameMusicDoc = true;
                        }
                    }
                    bool open = rp != null && rp.activeSelf;

                    bool hasScroll = false, hasBar = false, scrollWorks = false;
                    string scrollWhy = "";
                    if (rp != null)
                    {
                        var sr = rp.GetComponentInChildren<ScrollRect>(true);
                        if (sr == null) scrollWhy = "no ScrollRect";
                        else if (sr.viewport == null) scrollWhy = "no viewport";
                        else if (sr.content == null) scrollWhy = "no content";
                        else
                        {
                            hasScroll = true;
                            hasBar = sr.verticalScrollbar != null && sr.verticalScrollbar.handleRect != null
                                     && sr.verticalScrollbarVisibility == ScrollRect.ScrollbarVisibility.Permanent;
                            var vg = sr.viewport.GetComponent<Graphic>();
                            float ch = sr.content.rect.height;
                            float vh = sr.viewport.rect.height;
                            scrollWorks = vg != null && vg.raycastTarget && ch > vh + 1f;
                            scrollWhy = "graphic=" + (vg != null) + " raycast=" + (vg != null && vg.raycastTarget)
                                        + " contentH=" + ch.ToString("0") + " viewportH=" + vh.ToString("0")
                                        + " bar=" + hasBar;
                        }
                    }

                    bool ok = clicked && open && hasScroll && hasBar && scrollWorks && body.Length > 300
                              && hotkeyDoc && touchDoc && transferDoc && autoGatherDoc && gameFileDoc && gameMusicDoc;
                    if (!ok) problems++;
                    log.AppendLine(tag + " 规则与数据：" + (ok
                        ? "按钮可点、页面已打开，" + body.Length + " 字、快捷键/手机触控/电脑手机互传/游戏内导入导出/自定义音乐/自动采集说明齐、右侧滚动条存在且可滚"
                        : "失败（clicked=" + clicked + " open=" + open + " scroll=" + hasScroll + " bar=" + hasBar
                          + " scrollWorks=" + scrollWorks + "(" + scrollWhy + ") 字数=" + body.Length
                          + " 快捷键=" + hotkeyDoc + " 手机触控=" + touchDoc + " 互传=" + transferDoc
                          + " 自动采集=" + autoGatherDoc + " 导入导出=" + gameFileDoc
                          + " 自定义音乐=" + gameMusicDoc + "）"));

                    RulesPage.Hide();
                    if (rp != null) UnityEngine.Object.DestroyImmediate(rp);
                }
                catch (Exception e)
                {
                    problems++;
                    log.AppendLine(tag + " 规则与数据页崩了：" + e.Message);
                }

                // 非标准模式：内置/自定义地图两行同一位置，只能显示一行。
                int oldSides = GameSettings.Sides;
                int oldC0 = GameSettings.SideCounts[0], oldC1 = GameSettings.SideCounts[1],
                    oldC2 = GameSettings.SideCounts[2];
                int oldTab = panel.CurrentTab;
                GameSettings.Sides = 3;
                GameSettings.NormalizeMode();
                panel.SetOpen(true);
                panel.ShowTab(1);
                Canvas.ForceUpdateCanvases();
                var rowStandardMap = Find(win, "Btn.对战地图");
                var rowMultiMap = Find(win, "Btn.自定义地图");
                bool mapRowsSwitched = rowStandardMap != null && !rowStandardMap.gameObject.activeInHierarchy
                                        && rowMultiMap != null && rowMultiMap.gameObject.activeInHierarchy;
                if (!mapRowsSwitched)
                {
                    problems++;
                    log.AppendLine(tag + " 三方模式下没有切到“自定义地图”行（原对战地图行应隐藏）");
                }
                else log.AppendLine(tag + " 三方模式：对战地图行隐藏、自定义地图行显示");
                GameSettings.Sides = oldSides;
                GameSettings.SideCounts[0] = oldC0;
                GameSettings.SideCounts[1] = oldC1;
                GameSettings.SideCounts[2] = oldC2;
                GameSettings.NormalizeMode();
                panel.SetOpen(true);
                panel.ShowTab(oldTab);
                Canvas.ForceUpdateCanvases();

                // 2026-12-29：正文字体开关——开时小字必须换成无衬线、20 号及以上标题仍保留楷体；
                // 关时必须全部回到楷体。设置走 ApplyAll，和玩家点下拉后的路径一致。
                {
                    bool oldClear = GameSettings.ClearBodyFont;
                    bool sansAvailable = UiFont.SansAvailable;
                    int smallSans = 0, bigKaiti = 0, smallKaiti = 0;
                    if (sansAvailable)
                    {
                        // 先把正文字体强制回楷体，保证下面 true 这一步一定发生一次真实切换
                        // （静态 UiFont 可能被前面的 HUD 测试留在开启状态）。
                        GameSettings.ClearBodyFont = false;
                        panel.ApplyAll();
                        Canvas.ForceUpdateCanvases();

                        GameSettings.ClearBodyFont = true;
                        panel.ApplyAll();
                        Canvas.ForceUpdateCanvases();
                        var allTexts = go.GetComponentsInChildren<TMP_Text>(true);
                        for (int ti = 0; ti < allTexts.Length; ti++)
                        {
                            var tx = allTexts[ti];
                            if (tx == null) continue;
                            if (tx.fontSize >= UiFont.TitleMinSize)
                            {
                                if (tx.font == UiFont.Display) bigKaiti++;
                            }
                            else if (tx.font == UiFont.Sans) smallSans++;
                        }

                        GameSettings.ClearBodyFont = false;
                        panel.ApplyAll();
                        Canvas.ForceUpdateCanvases();
                        var backTexts = go.GetComponentsInChildren<TMP_Text>(true);
                        for (int ti = 0; ti < backTexts.Length; ti++)
                        {
                            var tx = backTexts[ti];
                            if (tx != null && tx.fontSize < UiFont.TitleMinSize && tx.font == UiFont.Display)
                                smallKaiti++;
                        }

                        GameSettings.ClearBodyFont = oldClear;
                        panel.ApplyAll();
                        Canvas.ForceUpdateCanvases();
                    }

                    bool fontOk = sansAvailable && smallSans >= 5 && bigKaiti >= 1 && smallKaiti >= 5;
                    if (!fontOk)
                    {
                        problems++;
                        log.AppendLine(tag + " 正文字体开关不通过（sans=" + sansAvailable + " 小字无衬线=" + smallSans
                            + " 大标题楷体=" + bigKaiti + " 关后小字楷体=" + smallKaiti + "）");
                    }
                    else log.AppendLine(tag + " 正文字体开关：小字无衬线 " + smallSans + " 个，标题保留楷体 "
                        + bigKaiti + " 个；关闭后小字回楷体 " + smallKaiti + " 个");
                }

                log.AppendLine(tag + " " + SettingsPanel.TabCount + " 页 / " + expectedRows + " 行 / " + keyFound + " 键位 / "
                               + footerRts.Count + " 底部按钮，逐页检查完毕");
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
                UiDropdown.Init(hud.CanvasRoot, hud.Font);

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
                hud.SetVisible(false);   // 真游戏里打开编辑器会藏 HUD；选图下拉必须能脱离它显示
                Canvas.ForceUpdateCanvases();

                var canvas = Find(go.transform, "MapEditorCanvas") as RectTransform;
                if (canvas == null)
                {
                    problems++;
                    log.AppendLine(tag + " 找不到 MapEditorCanvas");
                    return problems;
                }

                var buttons = canvas.GetComponentsInChildren<Button>(true);
                log.AppendLine(tag + " 按钮 " + buttons.Length + " 个（11 画笔 + 2 尺寸调整 + 7 右侧 + 2 槽位 + 2 主城位 + 导入导出 + 其它）");
                if (buttons.Length < 27)
                {
                    problems++;
                    log.AppendLine(tag + " 按钮数量太少：期望 27，实际 " + buttons.Length);
                }

                var barNode = Find(canvas, "Bar");
                var baseLabelNode = Find(canvas, "BaseLabel0");
                if (barNode != null && baseLabelNode != null &&
                    baseLabelNode.GetSiblingIndex() > barNode.GetSiblingIndex())
                {
                    problems++;
                    log.AppendLine(tag + " 主城编号压在顶部工具栏之上（应先于 Bar 绘制）");
                }

                if (CustomMaps.Slots < 100)
                {
                    problems++;
                    log.AppendLine(tag + " 自定义地图槽位只有 " + CustomMaps.Slots + "，期望 100");
                }
                var slotPickBtn = FindButton(canvas, "Bar", "B.选 图");
                if (slotPickBtn == null)
                {
                    problems++;
                    log.AppendLine(tag + " 缺少「选 图」按钮");
                }
                else
                {
                    Click(slotPickBtn);
                    if (!UiDropdown.IsOpen)
                    {
                        problems++;
                        log.AppendLine(tag + " 点「选 图」没有弹出列表");
                    }
                    else
                    {
                        var drop = UiDropdown.CanvasRoot;
                        var dropList = drop != null ? Find(drop, "List") as RectTransform : null;
                        if (drop == null || dropList == null)
                        {
                            problems++;
                            log.AppendLine(tag + " 选图列表找不到 List");
                        }
                        else
                        {
                            // List 现在包含滚动用 Content（比视口高）；bounds 会把整棵子树算进来，
                            // 所以这里量 List 自己的四个角，而不是它的子树。
                            var lc = new Vector3[4];
                            dropList.GetWorldCorners(lc);
                            float minX = float.MaxValue, maxX = float.MinValue;
                            float minY = float.MaxValue, maxY = float.MinValue;
                            for (int ci = 0; ci < 4; ci++)
                            {
                                var lp = drop.InverseTransformPoint(lc[ci]);
                                if (lp.x < minX) minX = lp.x;
                                if (lp.x > maxX) maxX = lp.x;
                                if (lp.y < minY) minY = lp.y;
                                if (lp.y > maxY) maxY = lp.y;
                            }
                            Rect da = drop.rect;
                            if (minX < da.xMin - 2f || maxX > da.xMax + 2f ||
                                minY < da.yMin - 2f || maxY > da.yMax + 2f)
                            {
                                problems++;
                                log.AppendLine(tag + " 选图列表跑出下拉画布（缩放/位置不对）");
                            }
                            else
                            {
                                log.AppendLine(tag + " 选图列表：在画布内（下拉缩放正常）");
                            }
                        }
                        UiDropdown.Close();
                    }
                }

                // 1920×1080（16:9）、1600×1200（4:3）和最窄的 1350×1080（5:4）都要放得下、不互相压住。
                // 2026-12-15 玩家截图里槽位/主城压在一起；新布局按 1350 宽的安全区排。
            Vector2[] sizes =
            {
                new Vector2(1920f, 1080f), new Vector2(1600f, 1200f),
                new Vector2(1350f, 1080f), new Vector2(1280f, 720f),
            };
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

                    // 按钮之间不叠，不代表文字不压按钮。2026-12-15 玩家截图里就是
                    // 「槽位 1 · 有存档」压在槽位按钮上。这里把不属于按钮的标签单独量。
                    int labelHits = 0;
                    var freeLabels = new List<KeyValuePair<string, Rect>>();
                    var freeTexts = canvas.GetComponentsInChildren<TMP_Text>(true);
                    foreach (var ft in freeTexts)
                    {
                        if (!ft.gameObject.activeInHierarchy || string.IsNullOrEmpty(ft.text)) continue;
                        if (ft.GetComponentInParent<Button>() != null) continue;        // 按钮自己的字
                        if (ft.GetComponentInParent<TMP_InputField>() != null) continue; // 输入框占位/文本

                        var fb = RectTransformUtility.CalculateRelativeRectTransformBounds(canvas, ft.transform);
                        var fr = new Rect(fb.min.x, fb.min.y, fb.size.x, fb.size.y);
                        foreach (var kv in boxes)
                        {
                            var br = new Rect(kv.Value.min.x, kv.Value.min.y, kv.Value.size.x, kv.Value.size.y);
                            if (!fr.Overlaps(br)) continue;
                            labelHits++;
                            problems++;
                            log.AppendLine("[标签重叠] " + tag + " " + label + "：文字「" + ft.text
                                           + "」压住按钮 " + kv.Key);
                            break;
                        }
                        for (int k = 0; k < freeLabels.Count; k++)
                        {
                            if (!fr.Overlaps(freeLabels[k].Value)) continue;
                            labelHits++;
                            problems++;
                            log.AppendLine("[标签重叠] " + tag + " " + label + "：文字「" + ft.text
                                           + "」和「" + freeLabels[k].Key + "」重叠");
                        }
                        freeLabels.Add(new KeyValuePair<string, Rect>(ft.text, fr));
                    }

                    if (outside == 0 && overlaps == 0 && labelHits == 0)
                        log.AppendLine("[布局] " + tag + " " + label + "：按钮全部在画布内，无重叠；文字不压按钮");
                }

                problems += CheckTextWidth(canvas.gameObject, log, tag);

                // 地表/资源/单位/建筑逐按钮平铺；单位和建筑要选中对应类型。
                var expected = new Dictionary<string, MapEditor.Brush>
                {
                    { "草地", MapEditor.Brush.Grass },
                    { "山", MapEditor.Brush.Mountain }, { "水", MapEditor.Brush.Water },
                    { "沼泽", MapEditor.Brush.Marsh }, { "道路", MapEditor.Brush.Road },
                    { "金矿", MapEditor.Brush.Gold }, { "树林", MapEditor.Brush.Wood },
                    { "石矿", MapEditor.Brush.Stone },
                    { "删对象", MapEditor.Brush.RemoveObject }, { "移对象", MapEditor.Brush.MoveObject },
                };
                var unitExpected = new Dictionary<string, int>
                {
                    { "农民", 0 }, { "步兵", 1 }, { "弓兵", 2 }, { "长枪兵", 3 }, { "骑兵", 4 },
                };
                var buildingExpected = new Dictionary<string, int>
                {
                    { "兵营", 1 }, { "房屋", 2 }, { "农场", 3 },
                    { "箭塔", 4 }, { "城墙", 5 }, { "仓库", 6 }, { "瞭望塔", 7 },
                };

                int brushesChecked = 0;
                for (int i = 0; i < buttons.Length; i++)
                {
                    var text = buttons[i].GetComponentInChildren<TMP_Text>(true);
                    if (text == null) continue;

                    string name = text.text.Trim();
                    MapEditor.Brush want;
                    int unitIndex, buildingIndex;
                    if (expected.TryGetValue(name, out want))
                    {
                        Click(buttons[i]);
                        brushesChecked++;
                        if (editor.Current != want)
                        {
                            problems++;
                            log.AppendLine(tag + " 画笔「" + name + "」点了之后 Current=" + editor.Current +
                                           "，期望 " + want);
                        }
                    }
                    else if (unitExpected.TryGetValue(name, out unitIndex))
                    {
                        Click(buttons[i]);
                        brushesChecked++;
                        if (editor.Current != MapEditor.Brush.UnitPlace || editor.UnitPlaceIndex != unitIndex)
                        {
                            problems++;
                            log.AppendLine(tag + " 单位按钮「" + name + "」不对：Current=" + editor.Current +
                                           " index=" + editor.UnitPlaceIndex);
                        }
                    }
                    else if (buildingExpected.TryGetValue(name, out buildingIndex))
                    {
                        Click(buttons[i]);
                        brushesChecked++;
                        if (editor.Current != MapEditor.Brush.BuildingPlace ||
                            editor.BuildingPlaceIndex != buildingIndex)
                        {
                            problems++;
                            log.AppendLine(tag + " 建筑按钮「" + name + "」不对：Current=" + editor.Current +
                                           " index=" + editor.BuildingPlaceIndex);
                        }
                    }
                }

                if (brushesChecked != expected.Count + unitExpected.Count + buildingExpected.Count)
                {
                    problems++;
                    log.AppendLine(tag + " 只点到 " + brushesChecked + "/" +
                                   (expected.Count + unitExpected.Count + buildingExpected.Count) +
                                   " 个单位/建筑/地表按钮");
                }

                var blueBtn = FindButton(canvas, "Bar", "B.蓝");
                var redBtn = FindButton(canvas, "Bar", "B.红");
                var mainCityBtn = FindButton(canvas, "Bar", "B.主城");
                if (blueBtn == null || redBtn == null || mainCityBtn == null)
                {
                    problems++;
                    log.AppendLine(tag + " 缺少主城/队伍按钮");
                }
                else
                {
                    Click(blueBtn);
                    Click(mainCityBtn);
                    bool blueMain = editor.Current == MapEditor.Brush.BaseA && editor.BaseSide == 0;
                    Click(redBtn);
                    Click(mainCityBtn);
                    bool redMain = editor.Current == MapEditor.Brush.BaseB && editor.BaseSide == 1;
                    if (!blueMain || !redMain)
                    {
                        problems++;
                        log.AppendLine(tag + " 主城按钮选方失败：蓝=" + blueMain + " 红=" + redMain);
                    }
                }

                if (FindButton(canvas, "Bar", "B.森林") != null)
                {
                    problems++;
                    log.AppendLine(tag + " 「森林」刷子还在，玩家已经要求删掉");
                }

                // 刷子尺寸：1~9 任意整数，点 + 到 5×5、再点 - 到 4×4；
                // 最后用 5×5 刷山，确认真的刷出 25 格（不是只改标签）。
                var sizePlus = FindButton(canvas, "Bar", "B.尺寸+");
                var sizeMinus = FindButton(canvas, "Bar", "B.尺寸-");
                if (sizePlus == null || sizeMinus == null)
                {
                    problems++;
                    log.AppendLine(tag + " 缺刷子尺寸 +/- 按钮");
                }
                else
                {
                    for (int i = 0; i < 4; i++) Click(sizePlus);
                    int up5 = editor.BrushSize;
                    Click(sizeMinus);
                    int down4 = editor.BrushSize;
                    Click(sizePlus);
                    int back5 = editor.BrushSize;
                    if (up5 != 5 || down4 != 4 || back5 != 5)
                    {
                        problems++;
                        log.AppendLine(tag + " 刷子尺寸调整不对：+4=" + up5 + " -1=" + down4 + " +1=" + back5);
                    }
                    else
                    {
                        log.AppendLine(tag + " 刷子尺寸：+/- 可调 1→5→4→5（含偶数）");
                    }
                }

                editor.Current = MapEditor.Brush.Mountain;
                editor.DebugPaint(30, 30);
                int painted = 0;
                for (int z = 28; z <= 32; z++)
                    for (int x = 28; x <= 32; x++)
                        if (world.Map.GetTerrain(x, z) == IronCrown.Sim.Terrain.Mountain) painted++;
                if (painted != 25)
                {
                    problems++;
                    log.AppendLine(tag + " 5×5 刷子只刷出 " + painted + "/25 格山");
                }
                else
                {
                    log.AppendLine(tag + " 刷子尺寸：5×5 在 (30,30) 实测刷出 25 格山");
                }

                // 场景预置对象：放一个单位和一个建筑，并进入存盘数据；试玩/存档不能丢。
                editor.BaseSide = 0;
                editor.BaseIndex = 1;
                editor.UnitPlaceIndex = 0;
                int unitsBefore = world.ScenarioUnitIds.Count;
                editor.Current = MapEditor.Brush.UnitPlace;
                editor.DebugPaint(60, 60);
                bool placedUnit = world.ScenarioUnitIds.Count == unitsBefore + 1;
                int bldBefore = world.ScenarioBuildingIds.Count;
                editor.BuildingPlaceIndex = 1;
                editor.Current = MapEditor.Brush.BuildingPlace;
                editor.DebugPaint(64, 60);
                bool placedBuilding = world.ScenarioBuildingIds.Count == bldBefore + 1;
                int extraBefore = world.ScenarioUnitIds.Count;
                editor.Current = MapEditor.Brush.UnitPlace;
                editor.DebugPaint(80, 50);
                bool extraUnit = world.ScenarioUnitIds.Count == extraBefore + 1;
                editor.Current = MapEditor.Brush.RemoveObject;
                editor.DebugPaint(80, 50);
                bool selectedUnit = editor.SelectedObjectCount == 1;
                editor.DeleteSelectedObjects();
                bool removedUnit = world.ScenarioUnitIds.Count == extraBefore;
                log.AppendLine(tag + " 场景对象：单位=" + placedUnit + " 建筑=" + placedBuilding
                                   + " 额外单位/选择/删除=" + extraUnit + "/" + selectedUnit + "/" + removedUnit);
                if (!placedUnit || !placedBuilding || !extraUnit || !selectedUnit || !removedUnit)
                {
                    problems++;
                    log.AppendLine(tag + " 场景对象笔刷没把单位/建筑放进世界");
                }

                // 两步移动：先点对象，再点目标格；单位和建筑都要跟着走。
                int moveUnitId = -1, moveBldId = -1;
                for (int i = 0; i < world.Units.Count; i++)
                    if (world.ScenarioUnitIds.Contains(world.Units[i].Id)) moveUnitId = world.Units[i].Id;
                for (int i = 0; i < world.Buildings.Count; i++)
                    if (world.ScenarioBuildingIds.Contains(world.Buildings[i].Id)) moveBldId = world.Buildings[i].Id;
                editor.Current = MapEditor.Brush.MoveObject;
                editor.DebugPaint(60, 60);
                editor.DebugPaint(70, 50);
                var movedUnit = world.GetEntity(moveUnitId) as Unit;
                int mux = -1, muy = -1;
                if (movedUnit != null) world.Map.WorldToCell(movedUnit.X, movedUnit.Z, out mux, out muy);
                bool movedUnitOk = movedUnit != null && mux == 70 && muy == 50;
                editor.DebugPaint(64, 60);
                editor.DebugPaint(66, 60);
                var movedBld = world.GetEntity(moveBldId) as Building;
                bool movedBldOk = movedBld != null && movedBld.CellX == 66 && movedBld.CellZ == 60;
                log.AppendLine(tag + " 场景对象移动：单位=" + movedUnitOk + " 建筑=" + movedBldOk);
                if (!movedUnitOk || !movedBldOk)
                {
                    problems++;
                    log.AppendLine(tag + " 场景对象两步移动失败");
                }

                // 删资源：按钮之前只置 Alive=false、不设 DiedAt，渲染层会把死节点一直画着。
                var victimNode = world.Nodes[0];
                int vnx, vny;
                world.Map.WorldToCell(victimNode.X, victimNode.Z, out vnx, out vny);
                int nodesBefore = world.Nodes.Count;
                editor.BrushSize = 1;
                editor.Current = MapEditor.Brush.Erase;
                editor.DebugPaint(vnx, vny);
                bool nodeErased = world.Nodes.Count == nodesBefore - 1;
                editor.Current = victimNode.Kind == ResType.Gold ? MapEditor.Brush.Gold
                    : victimNode.Kind == ResType.Wood ? MapEditor.Brush.Wood : MapEditor.Brush.Stone;
                editor.DebugPaint(vnx, vny);
                bool nodeRestored = world.Nodes.Count == nodesBefore;
                log.AppendLine(tag + " 删资源：移除=" + nodeErased + " 重放恢复=" + nodeRestored);
                if (!nodeErased || !nodeRestored)
                {
                    problems++;
                    log.AppendLine(tag + " 删资源笔刷没有真正移除节点");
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
                var importBtn = FindButton(canvas, "Bar", "B.导 入");
                var exportBtn = FindButton(canvas, "Bar", "B.导 出");

                if (saveBtn == null || loadBtn == null || playBtn == null || exitBtn == null)
                {
                    problems++;
                    log.AppendLine(tag + " 右侧按钮缺失（存盘/读盘/试玩/退出）");
                }
                if (importBtn == null || exportBtn == null)
                {
                    problems++;
                    log.AppendLine(tag + " 导入/导出按钮缺失（B.导 入 / B.导 出）");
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
                        int pu = onDisk != null ? onDisk.PlacedUnits.Count : -1;
                        int pb = onDisk != null ? onDisk.PlacedBuildings.Count : -1;
                        if (pu != 1 || pb != 1)
                        {
                            problems++;
                            log.AppendLine(tag + " 存盘丢了场景对象：单位 " + pu + " / 建筑 " + pb);
                        }
                        else
                        {
                            log.AppendLine(tag + " 存盘写入场景对象：单位 1 / 建筑 1");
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
                                       + "，主城 蓝 " + loaded.CountBases(0) + " 座 / 红 " + loaded.CountBases(1) + " 座"
                                       + "，场景单位 " + loaded.PlacedUnits.Count
                                       + " / 建筑 " + loaded.PlacedBuildings.Count);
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

                    // 2026-12-17：三方/不等人数地图编辑器——紫方主城笔刷必须出现，主城位按方人数。
                    var threeMap = MapLibrary.BuildMultiSide(3, new[] { 2, 1, 2 }, 96);
                    var world3 = World.CreateCustom(threeMap, 3, new[] { 2, 1, 2 });
                    if (world3 == null)
                    {
                        problems++;
                        log.AppendLine(tag + " 三方编辑器世界造不出来");
                    }
                    else
                    {
                        editor.Bind(world3);
                        Canvas.ForceUpdateCanvases();
                        var purpleBtn = FindButton(canvas, "Bar", "B.紫");
                        var mainBtn = FindButton(canvas, "Bar", "B.主城");
                        if (purpleBtn == null || !purpleBtn.gameObject.activeInHierarchy ||
                            mainBtn == null || !mainBtn.gameObject.activeInHierarchy)
                        {
                            problems++;
                            log.AppendLine(tag + " 三方模式没有显示「紫」队伍或「主城」按钮");
                        }
                        else
                        {
                            Click(purpleBtn);
                            Click(mainBtn);
                            bool picked = editor.Current == MapEditor.Brush.BaseC && editor.BaseSide == 2;
                            var next3 = FindButton(canvas, "Bar", "B.位>");
                            if (next3 != null) Click(next3);
                            bool sideCountOk = editor.BaseIndex == 2;   // 紫方 2 人：1/2 → 2/2
                            var md3 = MapData.FromWorld(world3);
                            bool basesOk = md3.CountBases(0) == 2 && md3.CountBases(1) == 1
                                           && md3.CountBases(2) == 2;
                            if (!picked || !sideCountOk || !basesOk)
                            {
                                problems++;
                                log.AppendLine(tag + " 三方主城笔刷/主城位不对：picked=" + picked
                                               + " BaseSide=" + editor.BaseSide + " BaseIndex=" + editor.BaseIndex
                                               + " 主城=" + md3.CountBases(0) + "/" + md3.CountBases(1)
                                               + "/" + md3.CountBases(2));
                            }
                            else
                            {
                                log.AppendLine(tag + " 三方编辑器：紫方主城笔刷可选，主城位 1→2/2，"
                                               + "MapData 保留 2/1/2 座主城");
                            }
                        }
                    }

                    // 非标准模式地图选择：自动平衡图 + 编辑器存档；选中的槽位要能回显名字。
                    int oldMultiSlot = GameSettings.MultiMapSlot;
                    int oldSidesForMap = GameSettings.Sides;
                    int oldC0ForMap = GameSettings.SideCounts[0], oldC1ForMap = GameSettings.SideCounts[1],
                        oldC2ForMap = GameSettings.SideCounts[2];
                    try
                    {
                        // 这张存档是 2v2 的；把“当前模式”设成它能覆盖的 2v2，避免选择器按人数过滤后为空
                        GameSettings.Sides = 2;
                        GameSettings.SideCounts[0] = 2;
                        GameSettings.SideCounts[1] = 2;
                        GameSettings.SideCounts[2] = 1;
                        GameSettings.NormalizeMode();
                        GameSettings.MultiMapSlot = editor.Slot;
                        var choices = SettingsPanel.MultiMapChoiceNames();
                        bool pickOk = choices.Length >= 2 && choices[0] == "自动平衡图"
                                      && SettingsPanel.CurrentMultiMapName() != "自动平衡图";
                        if (!pickOk)
                        {
                            problems++;
                            log.AppendLine(tag + " 新模式地图选择不对：choices=" + choices.Length
                                           + "，当前=" + SettingsPanel.CurrentMultiMapName());
                        }
                        else log.AppendLine(tag + " 新模式地图选择：自动平衡图 + "
                                            + (choices.Length - 1) + " 张编辑器存档，回显正常");
                        // 这张图只有 2 座主城/方；把每方改成 3 人后必须从可选列表消失，不能选了一开局又静默退回。
                        GameSettings.SideCounts[0] = 3;
                        GameSettings.NormalizeMode();
                        bool filtered = SettingsPanel.MultiMapChoiceNames().Length == 1
                                        && SettingsPanel.CurrentMultiMapName() == "自动平衡图";
                        if (!filtered)
                        {
                            problems++;
                            log.AppendLine(tag + " 人数超过存档主城数后，自定义图没有被过滤掉");
                        }
                        else log.AppendLine(tag + " 人数超过存档主城数后，自定义图已从列表隐藏");
                    }
                    finally
                    {
                        GameSettings.MultiMapSlot = oldMultiSlot;
                        GameSettings.Sides = oldSidesForMap;
                        GameSettings.SideCounts[0] = oldC0ForMap;
                        GameSettings.SideCounts[1] = oldC1ForMap;
                        GameSettings.SideCounts[2] = oldC2ForMap;
                        GameSettings.NormalizeMode();
                    }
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
            bool oldLightReport = GameSettings.LightReport;
            GameSettings.LightReport = true;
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

                problems += CheckTextWidth(go, log, tag);

                // 2026-12-29：结算战报浅色/深色两套配色，用 Show 触发按当前设置重建。
                var lightBgImg = canvas != null ? Find(canvas, "Panel")?.GetComponent<Image>() : null;
                bool lightOk = lightBgImg != null && RelativeLuminance(lightBgImg.color) > 0.55f;
                GameSettings.LightReport = false;
                panel.Show(world);
                var darkCanvas = Find(go.transform, "EndCanvas");
                var darkBgImg = darkCanvas != null ? Find(darkCanvas, "Panel")?.GetComponent<Image>() : null;
                bool darkOk = darkBgImg != null && RelativeLuminance(darkBgImg.color) < 0.2f;
                GameSettings.LightReport = true;
                panel.Show(world);
                canvas = Find(go.transform, "EndCanvas");
                if (!lightOk || !darkOk)
                {
                    problems++;
                    log.AppendLine(tag + " 战报 A/B 配色不通过（浅=" + lightOk + " 深=" + darkOk + "）");
                }
                else log.AppendLine(tag + " 战报 A/B：浅色羊皮纸 / 深色战报两套都能按设置重建");

                // 2026-12-29：失败时“兵败如山倒”贴在“败”字右边并突出显示，不再留在底部提示里。
                world.GameOver = true;
                world.Winner = Team.Enemy;
                panel.Show(world);
                var defeatCanvas = Find(go.transform, "EndCanvas");
                var slogan = defeatCanvas != null ? Find(defeatCanvas, "DefeatSlogan") : null;
                var hint = defeatCanvas != null ? Find(defeatCanvas, "ResultHint") : null;
                var resultTitle = defeatCanvas != null ? Find(defeatCanvas, "ResultTitle") : null;
                bool sloganOk = DefeatSloganOk(slogan, hint, resultTitle, defeatCanvas);
                if (!sloganOk)
                {
                    problems++;
                    log.AppendLine(tag + " 失败口号不通过：找不到 DefeatSlogan / 底部提示未隐藏 / 不在标题右边");
                }
                else log.AppendLine(tag + " 失败口号：兵败如山倒贴在败字右侧，底部提示已隐藏");
                world.Winner = Team.Player;
                panel.Show(world);
                canvas = Find(go.transform, "EndCanvas");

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
                GameSettings.LightReport = oldLightReport;
                UnityEngine.Object.DestroyImmediate(go);
            }

            return problems;
        }

        /// <summary>2026-12-29：失败口号必须在“败”字右侧、底部提示隐藏，且仍落在原标题框内。</summary>
        private static bool DefeatSloganOk(Transform slogan, Transform hint, Transform title, Transform canvas)
        {
            if (slogan == null || hint == null || title == null || canvas == null) return false;
            if (!slogan.gameObject.activeInHierarchy || hint.gameObject.activeInHierarchy) return false;
            var sb = RectTransformUtility.CalculateRelativeRectTransformBounds(canvas, slogan);
            var tb = RectTransformUtility.CalculateRelativeRectTransformBounds(canvas, title);
            return sb.min.x > tb.min.x + 60f && sb.max.x <= tb.max.x + 2f;
        }

        /// <summary>
        /// 3v3v3：F3 情报面板必须进入分页（8 个 AI → 1/8），不能把 6 个芯片挤坏；
        /// 结算面板必须三列都在（蓝/红/紫），不能还是两列。
        /// </summary>
        private static int MultiSideUiPass(StringBuilder log)
        {
            int problems = 0;
            const string tag = "[多阵营UI]";
            World world = null;
            var go = new GameObject("UiCheckMultiSide");
            try
            {
                var data = MapLibrary.BuildMultiSide(3, new[] { 3, 3, 3 }, 96);
                world = World.CreateCustom(data, 3, new[] { 3, 3, 3 });
                if (world == null)
                {
                    log.AppendLine(tag + " 3v3v3 世界造不出来");
                    return 1;
                }
                for (int i = 1; i < world.PlayerCount; i++) world.Ais.Add(new SimpleAi((Team)i));

                var hud = go.AddComponent<HudUI>();
                hud.Init(world, null,
                    t => _clicks++, b => _clicks++, () => _clicks++, t => _clicks++, () => _clicks++);
                var root = (RectTransform)hud.CanvasRoot;
                ForceCanvasSize(root, 1920f, 1080f);
                hud.SetAiPanel(true);
                Canvas.ForceUpdateCanvases();

                var pager = Find(root, "FoePager");
                TMP_Text pagerLabel = null;
                if (pager != null)
                {
                    var labels = pager.GetComponentsInChildren<TMP_Text>(true);
                    for (int i = 0; i < labels.Length; i++)
                        if (labels[i].text.Contains("/")) { pagerLabel = labels[i]; break; }
                }
                var next = FindButton(root, "FoePager", "Pager>");
                var prev = FindButton(root, "FoePager", "Pager<");
                if (!hud.AiPanelOpen)
                {
                    problems++;
                    log.AppendLine(tag + " 3v3v3 的 F3 面板没打开");
                }
                else if (pager == null || !pager.gameObject.activeSelf || pagerLabel == null
                         || next == null || prev == null)
                {
                    problems++;
                    log.AppendLine(tag + " 8 个 AI 时 F3 分页控件缺失（pager="
                                   + (pager != null ? pager.gameObject.activeSelf.ToString() : "null")
                                   + "，label=" + (pagerLabel != null ? pagerLabel.text : "null") + "）");
                }
                else
                {
                    string before = pagerLabel.text;
                    Click(next);
                    Canvas.ForceUpdateCanvases();
                    string afterNext = pagerLabel.text;
                    Click(prev);
                    Canvas.ForceUpdateCanvases();
                    string afterPrev = pagerLabel.text;
                    log.AppendLine(tag + " F3 分页：8 个 AI，页码 " + before + " → " + afterNext
                                   + " → " + afterPrev);
                    if (before != "1/8" || afterNext != "2/8" || afterPrev != "1/8")
                    {
                        problems++;
                        log.AppendLine(tag + " F3 分页页码不对（期望 1/8 → 2/8 → 1/8）");
                    }
                }

                // 结算面板：同一个小队规模，但用 3 方数据。
                var end = go.AddComponent<EndPanel>();
                end.Init(hud.Font);
                world.GameOver = true;
                world.Winner = Team.Player;
                end.Show(world);
                Canvas.ForceUpdateCanvases();

                int sideNames = 0;
                for (int j = 0; j < 3; j++)
                {
                    var t = Find(go.transform, "SideName" + j);
                    var tx = t != null ? t.GetComponent<TMP_Text>() : null;
                    bool active = tx != null && tx.gameObject.activeInHierarchy && !string.IsNullOrEmpty(tx.text);
                    if (active) sideNames++;
                    log.AppendLine(tag + " 结算方列" + j + "：" + (tx != null ? tx.text : "<缺>")
                                   + (active ? "" : "（未显示）"));
                }
                if (sideNames != 3)
                {
                    problems++;
                    log.AppendLine(tag + " 结算面板只显示了 " + sideNames + " 个方列，期望 3");
                }
                else
                {
                    log.AppendLine(tag + " 结算面板 3 个方列都显示了（蓝/红/紫）");
                }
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
                var volRow = Find(settings.transform, "Btn.音乐") as RectTransform;
                if (volRow == null)
                {
                    problems++;
                    log.AppendLine(tag + " 设置面板里找不到「音乐」行");
                }
                else
                {
                    Click(volRow.GetComponent<Button>());
                    Canvas.ForceUpdateCanvases();

                    if (!UiDropdown.IsOpen) { problems++; log.AppendLine(tag + " 设置里的「音乐」点了不弹"); }
                    else
                    {
                        problems += CheckPopupInside(root, volRow, tag + " 音乐", log);
                        if (UiDropdown.LastItemCount != GameSettings.MusicModeNames.Length)
                        {
                            problems++;
                            log.AppendLine(tag + " 音乐下拉档数不对：实测 " + UiDropdown.LastItemCount
                                           + "，期望 " + GameSettings.MusicModeNames.Length);
                        }

                        var dropRoot = UiDropdown.CanvasRoot;
                        if (dropRoot != null)
                            problems += CheckTextWidth(dropRoot.gameObject, log, tag + "-音乐下拉");

                        var last = Find(root, "Item" + (UiDropdown.LastItemCount - 1));
                        if (last != null)
                        {
                            Click(last.GetComponent<Button>());
                            int expected = UiDropdown.LastItemCount - 1;
                            if (GameSettings.MusicMode != expected)
                            {
                                problems++;
                                log.AppendLine(tag + " 设置里选了最后一项，音乐模式变成 " + GameSettings.MusicMode);
                            }
                        }
                        log.AppendLine(tag + " 设置行：共 " + UiDropdown.LastItemCount + " 档，选中后音乐模式="
                                       + GameSettings.MusicMode);
                    }

                    // 音乐行没有下拉，滚动测试改用同一个设置行作触发器。
                    // 滚动：超过 10 项不再分页，改成 ScrollRect + 右侧滚动条。
                    var scrollOpts = new List<string>();
                    for (int pi = 0; pi < 25; pi++) scrollOpts.Add("选项 " + pi);
                    int scrollPick = -1;
                    UiDropdown.Show(volRow, scrollOpts, 0, idx => scrollPick = idx);
                    var ddRoot = UiDropdown.CanvasRoot;
                    var listGo = ddRoot != null ? Find(ddRoot, "List") : null;
                    var scrollRect = listGo != null ? listGo.GetComponent<ScrollRect>() : null;
                    var viewport = listGo != null ? Find(listGo, "Viewport") as RectTransform : null;
                    var scrollBar = listGo != null ? Find(listGo, "Scrollbar") : null;
                    var lastItem = ddRoot != null ? Find(ddRoot, "Item24") : null;
                    if (!UiDropdown.IsOpen || scrollRect == null || viewport == null ||
                        scrollBar == null || lastItem == null ||
                        scrollRect.content == null || scrollRect.content.rect.height <= viewport.rect.height)
                    {
                        problems++;
                        log.AppendLine(tag + " 25 项下拉没有滚动列表/滚动条");
                    }
                    else
                    {
                        log.AppendLine(tag + " 下拉滚动：25 项全部建出，内容高 " +
                                       scrollRect.content.rect.height.ToString("0") + " > 视口 " +
                                       viewport.rect.height.ToString("0") + "，带右侧滚动条");
                        Click(lastItem.GetComponent<Button>());
                        if (scrollPick != 24)
                        {
                            problems++;
                            log.AppendLine(tag + " 下拉滚到最后一项时选中下标=" + scrollPick + "，期望 24");
                        }
                    }
                }

                // 长选项回归（2026-12-28）：选项字号 16、选中行还要留 24px 给 ">" 标记。
                // 旧实现按 15 号 + 40px 估宽，列表比文字窄，选中长选项会被裁掉。
                var longOpts = new List<string> { "团结 Terrain 山体（实验）" };
                UiDropdown.Show(volRow, longOpts, 0, idx => { });
                Canvas.ForceUpdateCanvases();
                if (!UiDropdown.IsOpen)
                {
                    problems++;
                    log.AppendLine(tag + " 长选项下拉没能打开");
                }
                else
                {
                    var longRoot = UiDropdown.CanvasRoot;
                    if (longRoot != null)
                        problems += CheckTextWidth(longRoot.gameObject, log, tag + "-长选项");
                    UiDropdown.Close();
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

            // 玩家 0.9.0.93 反馈：大军选中时骑兵计数只显示 ×1/×2，实际有 78/210。
            // 根本原因是选中面板标题 450 宽装不下五种兵全名 + 大数字，TMP 截断了最后一项。
            // 这里用跟玩家接近的数量真的全选一遍，要求最后一项「骑×78」完整出现。
            for (int i = 0; i < 120; i++)
                world.SpawnUnit(UnitType.Soldier, Team.Player, castle.X + 3f, castle.Z + i * 1.2f);
            for (int i = 0; i < 130; i++)
                world.SpawnUnit(UnitType.Archer, Team.Player, castle.X + 4.5f, castle.Z + i * 1.2f);
            for (int i = 0; i < 140; i++)
                world.SpawnUnit(UnitType.Spearman, Team.Player, castle.X + 6f, castle.Z + i * 1.2f);
            for (int i = 0; i < 78; i++)
                world.SpawnUnit(UnitType.Cavalry, Team.Player, castle.X + 7.5f, castle.Z + i * 1.2f);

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
            var selTitleT = Find(root, "SelTitle");
            var selTitleText = selTitleT != null ? selTitleT.GetComponent<TMP_Text>() : null;
            if (selTitleText == null)
            {
                log.AppendLine("[选中面板] 找不到 SelTitle");
                problems++;
            }
            else
            {
                log.AppendLine("[选中面板] 标题实际文本：" + selTitleText.text);
                bool hasAll = selTitleText.text.Contains("步×120")
                              && selTitleText.text.Contains("弓×130")
                              && selTitleText.text.Contains("枪×140")
                              && selTitleText.text.Contains("骑×78");
                log.AppendLine("[选中面板] 五兵种大数字完整显示（最后一项 骑×78）：" + hasAll);
                if (!hasAll) problems++;
            }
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

            problems += CheckTextWidth(go, log, "[选中面板]");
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
            hud.OnAllAttackSustained = () => _clicks++;
            hud.OnAllRetreat = () => _clicks++;
            hud.OnOpenEditor = () => _clicks++;
            hud.OnSellFood = () => _clicks++;
            hud.OnSellWood = () => _clicks++;

            var alert = go.AddComponent<AlertSystem>();
            alert.Hud = hud;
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
            problems += Probe(log, "训练面板", CheckTrainPanel(root, go, world, sel, hud, log));
            problems += Probe(log, "HUD可读性", CheckStatusReadability(root, hud, log));
            problems += Probe(log, "警报位置", CheckAlertPlacement(root, go, world, hud, log));
            problems += Probe(log, "头顶标签", CheckUnitLabels(go, root, hud, world, log));
            problems += Probe(log, "字体", CheckFonts(go, log));
            problems += Probe(log, "教程", CheckTutorialSteps(log));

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
            problems += Probe(log, "命令条-1920", CheckCommandButtons(root, log, "1920×1080"));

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
        /// <summary>
        /// 2026-12-20：自定义参数已改成四张可编辑表（基础/单位/生产/升级）。
        /// 旧的三栏列表页签已撤；这里按新表格验证全部 97 个 Cell，并测直接改表 + 恢复默认 + 关闭保存。
        /// </summary>
        private static int TuningPassTables(StringBuilder log)
        {
            int problems = 0;
            const string tag = "[参数面板]";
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

            var win = Find(root, TuningPanel.WindowName);
                if (win == null)
                {
                    problems++;
                    log.AppendLine(tag + " 找不到窗口");
                    return problems;
                }
                var wb = RectTransformUtility.CalculateRelativeRectTransformBounds(root, win);
                log.AppendLine(string.Format(tag + " 表格版窗体 {0:0}×{1:0}，画布 {2:0}×{3:0}",
                    wb.size.x, wb.size.y, root.rect.width, root.rect.height));
                if (wb.size.x < 1000f || wb.size.x > 1300f || wb.size.y < 400f || wb.size.y > 1000f)
                {
                    problems++;
                    log.AppendLine(tag + " 窗体尺寸异常 " + wb.size);
                }
            var dim = Find(root, "Dim");
                if (dim == null || !dim.GetComponent<Image>().raycastTarget)
                {
                    problems++;
                    log.AppendLine(tag + " 缺少吃点击的全屏遮罩");
                }

                string[] tabNames = { "Tab.BaseTable", "Tab.UnitTable", "Tab.BuildingTable", "Tab.UpTable", "Tab.OtherTable" };
                string[] pageNames = { "Page.BaseTable", "Page.UnitTable", "Page.BuildingTable", "Page.UpTable", "Page.OtherTable" };
        int[] expected = { 29, 55, 51, 16, 2 };
                var tabs = new Button[tabNames.Length];
                bool tabsOk = true;
                for (int p = 0; p < tabNames.Length; p++)
                {
                tabs[p] = FindButton(root, "Tabs", tabNames[p]);
                    if (tabs[p] == null) tabsOk = false;
                }
                if (!tabsOk)
                {
                    problems++;
                    log.AppendLine(tag + " 缺少基础/单位/建筑/升级/其它页签");
                }
                else
                {
                    var seen = new HashSet<int>();
                    bool frameStable = true;
                    bool contentFits = true;
                    float firstWinW = -1f, firstWinH = -1f;
                    for (int p = 0; p < tabs.Length; p++)
                    {
                        Click(tabs[p]);
                        Canvas.ForceUpdateCanvases();
                        var page = Find(root, pageNames[p]);
                        if (page == null || !page.gameObject.activeInHierarchy)
                        {
                            problems++;
                            log.AppendLine(tag + " " + pageNames[p] + " 没显示");
                            continue;
                        }
                        var pageNow = RectTransformUtility.CalculateRelativeRectTransformBounds(root, win);
                        if (firstWinW < 0f)
                        {
                            firstWinW = pageNow.size.x;
                            firstWinH = pageNow.size.y;
                        }
                        else if (Mathf.Abs(pageNow.size.x - firstWinW) > 0.5f
                                 || Mathf.Abs(pageNow.size.y - firstWinH) > 0.5f)
                        {
                            problems++;
                            frameStable = false;
                            log.AppendLine(tag + " 切换页签后窗体尺寸跳动：" + pageNow.size
                                           + "（首张 " + firstWinW.ToString("0") + "×" + firstWinH.ToString("0") + "）");
                        }
                        var body = Find(win, "Body") as RectTransform;
                        var pageRt = page as RectTransform;
                        if (body != null && pageRt != null)
                        {
                            var pb = RectTransformUtility.CalculateRelativeRectTransformBounds(root, pageRt);
                            var bb = RectTransformUtility.CalculateRelativeRectTransformBounds(root, body);
                            if (pb.size.y > bb.size.y + 0.5f)
                            {
                                problems++;
                                contentFits = false;
                                log.AppendLine(tag + " " + pageNames[p] + " 内容高 " + pb.size.y.ToString("0")
                                               + "，超过固定正文高度 " + bb.size.y.ToString("0"));
                            }
                        }
                        int cells = 0;
                        for (int i = 0; i < Tunables.Count; i++)
                        {
                            var cell = Find(root, "Cell." + i) as RectTransform;
                            if (cell == null || !cell.gameObject.activeInHierarchy) continue;
                            cells++;
                            seen.Add(i);
                            var value = Find(cell, "Value");
                            var vt = value != null ? value.GetComponent<TMP_Text>() : null;
                            if (vt == null || string.IsNullOrEmpty(vt.text))
                            {
                                problems++;
                                log.AppendLine(tag + " Cell." + i + " 没有数值");
                            }
                            else if (vt.GetComponent<TMP_InputField>() == null)
                            {
                                problems++;
                                log.AppendLine(tag + " Cell." + i + " 不能直接输入");
                            }
                        }
                        if (cells != expected[p])
                        {
                            problems++;
                            log.AppendLine(tag + " " + pageNames[p] + " 数值格 " + cells + "，期望 " + expected[p]);
                        }
                        else
                        {
                            log.AppendLine(tag + " " + pageNames[p] + "：" + cells + " 个可输入数值格");
                        }
                    }
                    if (frameStable && contentFits)
                        log.AppendLine(tag + " 五页窗体统一 " + firstWinW.ToString("0") + "×" + firstWinH.ToString("0")
                                       + "，切页不跳，内容均在正文高度内");
                    int visibleCount = Tunables.Count - 2;   // 两项界面上限已归设置→性能
                    if (seen.Count != visibleCount)
                    {
                        problems++;
                        log.AppendLine(tag + " 五张表只覆盖 " + seen.Count + "/" + visibleCount + " 项");
                    }
                    else
                    {
                        log.AppendLine(tag + " 基础表+单位表+建筑表+升级表+其它表覆盖全部 " + visibleCount + " 项（另 2 项在设置→性能）");
                    }
                }

        // 速度仍是独立一行（不属于 Tunables），只放在基础页里；先切回基础页再检查。
        if (tabsOk)
        {
            Click(tabs[0]);
            Canvas.ForceUpdateCanvases();
        }
        var speedRow = Find(panel.transform, "SpeedRow");
        var sv = speedRow != null ? Find(speedRow, "Value") : null;
                if (sv == null || sv.GetComponent<TMP_InputField>() == null)
                {
            problems++;
            log.AppendLine(tag + " 游戏速度输入框缺失");
        }
        else if (!speedRow.gameObject.activeInHierarchy)
        {
            problems++;
            log.AppendLine(tag + " 游戏速度行没有跟随基础页显示");
        }

                // 直接改表格格子，再恢复默认
                if (tabsOk)
                {
                    Click(tabs[0]);
                    Canvas.ForceUpdateCanvases();
                    var cell = Find(root, "Cell." + Tunables.IdStartGold);
                    var input = cell != null ? Find(cell, "Value").GetComponent<TMP_InputField>() : null;
                    if (input == null)
                    {
                        problems++;
                        log.AppendLine(tag + " 起始金表格格没有输入框");
                    }
                    else
                    {
                        input.text = "123";
                        input.onEndEdit.Invoke("123");
                        if (Mathf.Abs(Tunables.Value[Tunables.IdStartGold] - 123f) > 0.01f)
                        {
                            problems++;
                            log.AppendLine(tag + " 表格输入 123 没写进 Tunables");
                        }
                        else
                        {
                            log.AppendLine(tag + " 表格输入：起始金 123 已生效（四表共享 Tunables）");
                        }
                    }

                    var reset = FindButton(root, "Footer", "Reset");
                    if (reset == null)
                    {
                        problems++;
                        log.AppendLine(tag + " 找不到恢复默认");
                    }
                    else
                    {
                        Click(reset);
                        bool allDefault = true;
                        for (int i = 0; i < Tunables.Count; i++)
                        {
                            if (i == Tunables.IdBarracksListCap || i == Tunables.IdSelectionRingCap)
                                continue;   // 这两项已归设置→性能，F4 恢复默认不动它们
                            if (Mathf.Abs(Tunables.Value[i] - Tunables.Default[i]) > 0.0005f) allDefault = false;
                        }
                        if (!allDefault) problems++;
                        else log.AppendLine(tag + " 恢复默认：" + (Tunables.Count - 2) + " 项全部复位（2 项性能上限保留）");
                    }
                }

                // 2026-12-29：F4「其它」页两个槽位值必须真的写到 Replays / CustomMaps（立即生效）。
                if (tabsOk)
                {
                    Click(tabs[4]);
                    Canvas.ForceUpdateCanvases();
                    int[] slotIds = { Tunables.IdReplaySlots, Tunables.IdCustomMapSlots };
                    bool slotOk = true;
                    for (int si = 0; si < slotIds.Length; si++)
                    {
                        int id = slotIds[si];
                        var cell = Find(root, "Cell." + id);
                        var input = cell != null ? Find(cell, "Value")?.GetComponent<TMP_InputField>() : null;
                        if (input == null)
                        {
                            problems++;
                            slotOk = false;
                            log.AppendLine(tag + " 「" + Tunables.Labels[id] + "」没有输入框");
                            continue;
                        }
                        int oldVal = Mathf.RoundToInt(Tunables.Value[id]);
                        int probe = oldVal == 120 ? 130 : 120;
                        input.text = probe.ToString();
                        input.onEndEdit.Invoke(probe.ToString());
                        bool applied = id == Tunables.IdReplaySlots
                            ? Replays.MaxFiles == probe
                            : CustomMaps.Slots == probe;
                        if (!applied)
                        {
                            problems++;
                            slotOk = false;
                            log.AppendLine(tag + " 「" + Tunables.Labels[id] + "」写入 " + probe + " 没立即生效");
                        }
                        input.text = oldVal.ToString();
                        input.onEndEdit.Invoke(oldVal.ToString());
                    }
                    if (slotOk)
                        log.AppendLine(tag + " 其它页槽位：" + Replays.MaxFiles + " 份回放 / "
                                       + CustomMaps.Slots + " 个地图槽位，输入后立即生效");
                }

                var apply = FindButton(root, "Footer", "Apply");
                if (apply != null)
                {
                    Click(apply);
                    if (restarts != 1 || panel.IsOpen)
                    {
                        problems++;
                        log.AppendLine(tag + " 应用并重开回调/关闭异常");
                    }
                }

                // 关闭 × 也必须落盘
                panel.SetOpen(true);
                Canvas.ForceUpdateCanvases();
                if (tabsOk)
                {
                    Click(tabs[0]);
                    Canvas.ForceUpdateCanvases();
                    var cell = Find(root, "Cell." + Tunables.IdStartGold);
                    var input = cell != null ? Find(cell, "Value").GetComponent<TMP_InputField>() : null;
                    if (input != null)
                    {
                        input.text = "250";
                        input.onEndEdit.Invoke("250");
                    }
                }
                float expectSaved = Tunables.Value[Tunables.IdStartGold];
                var closeX = FindButton(Find(root, TuningPanel.WindowName), "Header", "Close");
                if (closeX != null) Click(closeX);
                float saved = PlayerPrefs.GetFloat(Tunables.Prefix + Tunables.IdStartGold, -9999f);
                if (Mathf.Abs(saved - expectSaved) > 0.5f)
                {
                    problems++;
                    log.AppendLine(tag + " × 关闭后没有保存：" + saved + " vs " + expectSaved);
                }
                else
                {
                    log.AppendLine(tag + " × 关闭后已保存（起始金=" + saved.ToString("0") + "）");
                }
                if (panel.IsOpen) { problems++; log.AppendLine(tag + " × 没关掉面板"); }

                problems += CheckTextWidth(go, log, tag);
                DumpPanel(root, log);
            }
            catch (Exception e)
            {
                problems++;
                log.AppendLine(tag + " 表格自检崩了：" + e);
            }
            finally
            {
                if (go != null) UnityEngine.Object.DestroyImmediate(go);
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
                // 2026-12-17：参数扩到 51 项，三栏后窗体 1206×961；仍在 1080 画布内
                // （上下各留约 60 px）。上限从 900 放到 1000，再高就该改分页/滚动，而不是继续压行高。
                if (wb.size.y < 420f || wb.size.y > 1000f)
                {
                    problems++;
                    log.AppendLine(tag + " 高度异常 " + wb.size.y.ToString("0") + "（应在 420..1000 之间）");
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

                // ---- 2. 逐行量（两页：基础 / 更多；只量当前页真正激活的行）----
                var rows = new List<Rect>();
                var rowNames = new List<string>();
                var valueTexts = new TMP_Text[Tunables.Count];
                var pageBaseTab = FindButton(root, "Header", "Tab.Base");
                var pageMoreTab = FindButton(root, "Header", "Tab.More");
                var pageUpgradeTab = FindButton(root, "Header", "Tab.Upgrade");
                if (pageBaseTab == null || pageMoreTab == null || pageUpgradeTab == null)
                {
                    problems++;
                    log.AppendLine(tag + " 找不到分页按钮 Tab.Base / Tab.More / Tab.Upgrade");
                }
                int totalRows = 0;
                float sampleH = 0f, sampleW = 0f;
                var pageTabs = new[] { pageBaseTab, pageMoreTab, pageUpgradeTab };
                for (int page = 0; page < pageTabs.Length; page++)
                {
                    if (pageTabs[page] != null) Click(pageTabs[page]);
                    Canvas.ForceUpdateCanvases();
                    wb = RectTransformUtility.CalculateRelativeRectTransformBounds(root, win);
                    rows.Clear();
                    rowNames.Clear();
                    int pageRows = 0;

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
                        if (!row.gameObject.activeInHierarchy) continue;   // 另一页的行

                        var rb = RectTransformUtility.CalculateRelativeRectTransformBounds(root, row);
                        var rr = new Rect(rb.min.x, rb.min.y, rb.size.x, rb.size.y);
                        if (sampleH <= 0f)
                        {
                            sampleH = rr.height;
                            sampleW = rr.width;
                        }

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
                        totalRows++;
                        pageRows++;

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

                    if (pageRows == 0)
                    {
                        problems++;
                        log.AppendLine(tag + " 第 " + (page + 1) + " 页没有参数行");
                    }
                    else log.AppendLine(tag + " 第 " + (page + 1) + " 页：" + pageRows + " 行");
                }

                if (totalRows != Tunables.Count)
                {
                    problems++;
                    log.AppendLine(tag + " 行数不对：应有 " + Tunables.Count + " 行，实际 " + totalRows);
                }
                else
                {
                    log.AppendLine(tag + " 共 " + totalRows + " 行（三页），行高 " + sampleH.ToString("0")
                                   + "，行宽 " + sampleW.ToString("0") + "，无重叠、全部在窗体内");
                }

                var baseTableTab = FindButton(root, "Header", "Tab.BaseTable");
                var unitTableTab = FindButton(root, "Header", "Tab.UnitTable");
                var upTableTab = FindButton(root, "Header", "Tab.UpTable");
                if (baseTableTab == null || unitTableTab == null || upTableTab == null)
                {
                    problems++;
                    log.AppendLine(tag + " 缺少基础表/单位表/升级表页签");
                }
                else
                {
                    Click(baseTableTab);
                    Canvas.ForceUpdateCanvases();
                    wb = RectTransformUtility.CalculateRelativeRectTransformBounds(root, win);
                    var basePage = Find(root, "Page.BaseTable");
                    var baseCell = Find(root, "Cell." + Tunables.IdStartGold) as RectTransform;
                    if (basePage == null || !basePage.gameObject.activeInHierarchy || baseCell == null)
                    {
                        problems++;
                        log.AppendLine(tag + " 基础表页签没切到表格/缺数值格");
                    }
                    else
                    {
                        var cb = RectTransformUtility.CalculateRelativeRectTransformBounds(root, baseCell);
                        if (cb.min.x < wb.min.x - 0.5f || cb.max.x > wb.max.x + 0.5f ||
                            cb.min.y < wb.min.y - 0.5f || cb.max.y > wb.max.y + 0.5f)
                        {
                            problems++;
                            log.AppendLine(tag + " 基础表数值格跑出窗体");
                        }
                        else
                        {
                            log.AppendLine(tag + " 基础表：26 项非单位参数可输入，表格在窗体内");
                        }
                    }

                    Click(unitTableTab);
                    Canvas.ForceUpdateCanvases();
                    wb = RectTransformUtility.CalculateRelativeRectTransformBounds(root, win);
                    var unitPage = Find(root, "Page.UnitTable");
                    var unitCell = Find(root, "Cell." + Tunables.IdCostGoldPeasant) as RectTransform;
                    if (unitPage == null || !unitPage.gameObject.activeInHierarchy || unitCell == null)
                    {
                        problems++;
                        log.AppendLine(tag + " 单位表页签没切到表格/缺数值格");
                    }
                    else
                    {
                        log.AppendLine(tag + " 单位表：5 个单位 × 11 项(血攻甲射程速度人口金木食训练间隔)可输入");
                    }

                    Click(upTableTab);
                    Canvas.ForceUpdateCanvases();
                    wb = RectTransformUtility.CalculateRelativeRectTransformBounds(root, win);
                    var upPage = Find(root, "Page.UpTable");
                    var upCell = Find(root, "Cell." + Tunables.IdUpgradeUnitAttack) as RectTransform;
                    if (upPage == null || !upPage.gameObject.activeInHierarchy || upCell == null)
                    {
                        problems++;
                        log.AppendLine(tag + " 升级表页签没切到表格/缺数值格");
                    }
                    else
                    {
                        var ub = RectTransformUtility.CalculateRelativeRectTransformBounds(root, upCell);
                        if (ub.min.x < wb.min.x - 0.5f || ub.max.x > wb.max.x + 0.5f ||
                            ub.min.y < wb.min.y - 0.5f || ub.max.y > wb.max.y + 0.5f)
                        {
                            problems++;
                            log.AppendLine(tag + " 升级表数值格跑出窗体");
                        }
                        else
                        {
                            log.AppendLine(tag + " 升级表：16 项参数可输入数值格，表格在窗体内");
                        }
                    }

                    int tableCells = 0;
                    for (int i = 0; i < Tunables.Count; i++)
                    {
                        var cell = Find(root, "Cell." + i);
                        if (cell == null) continue;
                        tableCells++;
                        var value = Find(cell, "Value");
                        var vt = value != null ? value.GetComponent<TMP_Text>() : null;
                        if (vt == null || string.IsNullOrEmpty(vt.text))
                        {
                            problems++;
                            log.AppendLine(tag + " 表格 Cell." + i + " 没有数值");
                        }
                    }
                    if (tableCells != Tunables.Count)
                    {
                        problems++;
                        log.AppendLine(tag + " 表格只覆盖 " + tableCells + "/" + Tunables.Count + " 项参数");
                    }
                    else
                    {
                        log.AppendLine(tag + " 基础表+单位表+升级表覆盖全部 " + Tunables.Count + " 项参数");
                    }
                }

                // 后面的步进/输入/恢复默认检查都在基础页
                if (pageBaseTab != null)
                {
                    Click(pageBaseTab);
                    Canvas.ForceUpdateCanvases();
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
                else
                {
                    // 2026-12-15 玩家反馈"改过的下次打开像没保存"：参数面板直接点 × 关闭也必须落盘，
                    // 不能只有「应用并重开」才写 PlayerPrefs。
                    var plus0 = FindButton(root, TuningPanel.RowPrefix + Tunables.Labels[0], "Plus");
                    if (plus0 != null) Click(plus0);
                    float expectSaved = Tunables.Value[Tunables.IdStartGold];
                    Click(closeX);
                    float saved = PlayerPrefs.GetFloat(Tunables.Prefix + Tunables.IdStartGold, -9999f);
                    if (Mathf.Abs(saved - expectSaved) > 0.5f)
                    {
                        problems++;
                        log.AppendLine(tag + " 点 × 关闭后参数没有保存：期望 " + expectSaved + "，PlayerPrefs=" + saved);
                    }
                    else
                    {
                        log.AppendLine(tag + " 点 × 关闭后参数已保存（起始金 = " + saved.ToString("0.00") + "）");
                    }
                }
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
                bool trainHiddenBefore = hud != null && hud.TrainingPanelsHidden;

                var ped = new PointerEventData(EventSystem.current);
                ped.button = PointerEventData.InputButton.Left;
                ExecuteEvents.Execute(b.gameObject, ped, ExecuteEvents.pointerClickHandler);

                // "有反应"的三种表现：回调加了计数、界面状态真的变了（AI 情报走 ToggleAiPanel）、
                // 或者弹出了下拉（倍速按钮只开菜单，不经过任何 Action）
                bool reacted = _clicks != before
                               || (hud != null && hud.AiPanelOpen != aiBefore)
                               || (hud != null && hud.CommandRowsState != cmdBefore)
                               || (hud != null && hud.SpeedEditorOpen != speedBefore)
                               || (hud != null && hud.TrainingPanelsHidden != trainHiddenBefore)
                               || UiDropdown.IsOpen != dropBefore;

                // 倍速输入框是浮层，留着会挡住后面按钮的点击
                if (hud != null && hud.SpeedEditorOpen) hud.CloseSpeedEditor();

                // 收起按钮会把那一行藏起来，后面的点击就点不到别的按钮了 —— 立刻展开回去
                if (hud != null && hud.CommandRowsState != cmdBefore) hud.ResetCommandRows();
                if (hud != null && hud.TrainingPanelsHidden != trainHiddenBefore)
                    hud.SetTrainingPanelsHidden(trainHiddenBefore);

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
        private static int CheckTrainPanel(RectTransform root, GameObject go, World world, SelectionSystem sel,
            HudUI hud, StringBuilder log)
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

            var castleT = Find(root, "CastleTrainPanel");
            if (castleT == null || !castleT.gameObject.activeSelf)
            {
                problems++;
                log.AppendLine("[训练面板] FAIL 主城训练面板没显示");
            }
            else
            {
                string ctitle = "";
                var ctexts = castleT.GetComponentsInChildren<TextMeshProUGUI>(true);
                for (int i = 0; i < ctexts.Length; i++)
                    if (ctexts[i].text != null && ctexts[i].text.Contains("主城训练")) { ctitle = ctexts[i].text; break; }
                if (ctitle.Length == 0)
                {
                    problems++;
                    log.AppendLine("[训练面板] FAIL 找不到主城训练标题");
                }
                else log.AppendLine("[训练面板] 主城面板：" + ctitle);
            }

            // 1) 标题必须写明在造什么（以前只写兵种，多兵营时分不清是哪座）
            string title = "";
            var texts = panelT.GetComponentsInChildren<TextMeshProUGUI>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                if (texts[i].text != null && (texts[i].text.Contains("训练中") || texts[i].text.Contains("兵营训练"))) { title = texts[i].text; break; }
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

            if (chips < 1)
            {
                problems++;
                log.AppendLine("[训练面板] FAIL 只看得到 " + chips + " 条其他兵营（期望 1：兵营2）"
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

            // 4) 27 座兵营：2 列布局 + 列表必须能滚（27 个其他兵营 > 6 行可见）
            {
                int oldStart = world.Buildings.Count;
                int placed = 0;
                for (int gy = 6; gy < world.Map.Size - 6 && placed < 25; gy += 4)
                    for (int gx = 6; gx < world.Map.Size - 6 && placed < 25; gx += 4)
                    {
                        var bx = world.PlaceBuilding(Team.Player, BuildingType.Barracks, gx, gy, true);
                        if (bx != null) { bx.SetProgress(1f); placed++; }
                    }
                go.SendMessage("Update", SendMessageOptions.DontRequireReceiver);
                Canvas.ForceUpdateCanvases();
                var listT = Find(panelT, "TrainList") as RectTransform;
                var scroll = listT != null ? listT.GetComponent<ScrollRect>() : null;
                bool canScroll = scroll != null && scroll.content != null && scroll.viewport != null
                                 && scroll.content.rect.height > scroll.viewport.rect.height + 1f
                                 && scroll.verticalScrollbar != null;
                if (!canScroll || placed < 20)
                {
                    problems++;
                    log.AppendLine("[训练面板] FAIL 27 兵营应可滚动（placed=" + placed + "，可滚=" + canScroll + "）");
                }
                else log.AppendLine("[训练面板] 27 兵营滚动列表通过（contentH="
                                    + scroll.content.rect.height.ToString("0") + " > viewportH="
                                    + scroll.viewport.rect.height.ToString("0") + "）");
                for (int i = oldStart; i < world.Buildings.Count; i++)
                    if (world.Buildings[i].Team == Team.Player && world.Buildings[i].Type == BuildingType.Barracks)
                        world.Buildings[i].Alive = false;
                // 把测试用的 25 座兵营从面板上撤掉，否则后面 CheckBlocks 会把
                // 被 RectMask2D 裁掉的内容按钮也算进 TrainPanel 的包围盒。
                go.SendMessage("Update", SendMessageOptions.DontRequireReceiver);
                Canvas.ForceUpdateCanvases();
            }

            // 5) 2026-12-27 玩家：训练面板收起后，重新展开按钮正好压在「部队升级」标题上。
            // 2026-12-29：玩家说标题像按钮，改成无底板分节标题；标题/副标题用浅字 + 深描边。
            hud.SetTrainingPanelsHidden(true);
            go.SendMessage("Update", SendMessageOptions.DontRequireReceiver);
            Canvas.ForceUpdateCanvases();

            var toggleT = Find(root, "TrainToggle");
            var upHead = Find(root, "UpgradeHeader");
            var upHint = Find(root, "UpgradeHeaderHint");
            var upBg = Find(root, "UpgradeHeaderBg");
            if (toggleT == null || !toggleT.gameObject.activeSelf)
            {
                problems++;
                log.AppendLine("[训练面板] FAIL 收起后找不到重新展开按钮（TrainToggle）");
            }
            else if (upHead == null || upHint == null)
            {
                problems++;
                log.AppendLine("[训练面板] FAIL 找不到「部队升级」标题或副标题");
            }
            else
            {
                var tb = RectTransformUtility.CalculateRelativeRectTransformBounds(root, toggleT);
                var hb = RectTransformUtility.CalculateRelativeRectTransformBounds(root, upHead);
                var cb = RectTransformUtility.CalculateRelativeRectTransformBounds(root, upHint);
                bool overlap = tb.Intersects(hb) || tb.Intersects(cb);
                if (overlap)
                {
                    problems++;
                    log.AppendLine("[训练面板] FAIL 收起后的展开按钮压住「部队升级」标题/副标题");
                }
                else
                {
                    log.AppendLine("[训练面板] 收起后的展开按钮在右侧，不再压住「部队升级」标题");
                }
                var headText = upHead.GetComponent<TextMeshProUGUI>();
                var hintText = upHint.GetComponent<TextMeshProUGUI>();
                var headOutlines = upHead.GetComponents<Outline>();
                var hintOutlines = upHint.GetComponents<Outline>();
                bool noPlate = upBg == null;   // 2026-12-29：圆角底板已删，标题不能看起来像按钮
                bool notButton = upHead.GetComponent<Button>() == null && upHint.GetComponent<Button>() == null;
                bool outlined = headOutlines.Length >= 2 && hintOutlines.Length >= 2
                    && headOutlines[0].effectColor.a >= 0.8f && hintOutlines[0].effectColor.a >= 0.8f;
                bool readable = headText != null && hintText != null
                    && headText.fontSize >= 15f && hintText.fontSize >= 15f
                    && headText.color.a >= 0.9f && hintText.color.a >= 0.9f
                    && noPlate && notButton && outlined;
                if (readable)
                {
                    // 亮字与深色描边本身的对比度也要够，否则描边只是“看起来有”，字仍会糊。
                    readable = Contrast(headText.color, headOutlines[0].effectColor) >= 4.5f
                        && Contrast(hintText.color, hintOutlines[0].effectColor) >= 4.5f;
                }
                if (!readable)
                {
                    problems++;
                    log.AppendLine("[训练面板] FAIL 部队升级标题仍是按钮样式或缺深色描边（noPlate="
                        + noPlate + " notButton=" + notButton + " outlined=" + outlined + "）");
                }
                else log.AppendLine("[训练面板] 部队升级标题/副标题：无底板分节标题 + 深色描边（不再像按钮）");
            }
            hud.SetTrainingPanelsHidden(false);
            go.SendMessage("Update", SendMessageOptions.DontRequireReceiver);
            Canvas.ForceUpdateCanvases();

            // 6) 0.326：训练栏文本缓存。稳定帧不能重复重建字符串；队列/标题/时间变化必须当帧刷新。
            {
                world.SetStartResources(Team.Player, 9999, 9999, 9999, 9999);
                world.Players[(int)Team.Player].PopCap += 200;
                sel.SelectBuilding(b1.Id);
                b1.QueueTimer = 1.23f;
                go.SendMessage("Update", SendMessageOptions.DontRequireReceiver);
                Canvas.ForceUpdateCanvases();

                int buildsAtRest = hud.TrainingTextBuilds;
                for (int i = 0; i < 5; i++)
                    go.SendMessage("Update", SendMessageOptions.DontRequireReceiver);
                Canvas.ForceUpdateCanvases();
                int buildsAfterIdle = hud.TrainingTextBuilds;

                bool okQueue = world.CommandTrain(b1.Id, UnitType.Soldier);
                b1.QueueTimer = 2.34f;
                go.SendMessage("Update", SendMessageOptions.DontRequireReceiver);
                Canvas.ForceUpdateCanvases();
                int buildsAfterChange = hud.TrainingTextBuilds;

                string cacheTitle = "", cacheQueue = "", cacheTime = "";
                var pT = Find(root, "TrainPanel");
                if (pT != null)
                {
                    var allTexts = pT.GetComponentsInChildren<TextMeshProUGUI>(true);
                    for (int i = 0; i < allTexts.Length; i++)
                    {
                        string s = allTexts[i].text ?? "";
                        if (s.Contains("兵营训练")) cacheTitle = s;
                        else if (s.Contains("队列 ")) cacheQueue = s;
                        else if (s.Contains(" / ") && s.EndsWith("秒")) cacheTime = s;
                    }
                }
                bool okQueueText = okQueue && cacheQueue.Contains("队列 " + b1.Queue.Count + "/")
                                   && cacheQueue.Contains("步兵");
                bool okTitle = cacheTitle.Contains("兵营训练") && cacheTitle.Contains("步兵");
                bool okTime = cacheTime.Contains("2.3 /");
                bool okCache = buildsAfterIdle == buildsAtRest && buildsAfterChange > buildsAfterIdle;
                if (okCache && okQueueText && okTitle && okTime)
                {
                    log.AppendLine("[训练面板] 缓存：稳定帧 5 次更新重建 0 次（累计 " + buildsAfterIdle
                                   + "），加队列/推进计时当帧重建 " + (buildsAfterChange - buildsAfterIdle)
                                   + " 次；标题/队列/时间即时更新");
                }
                else
                {
                    problems++;
                    log.AppendLine("[训练面板] FAIL 缓存/即时刷新：稳定帧 " + buildsAtRest + "→" + buildsAfterIdle
                                   + "，变化后=" + buildsAfterChange + " okQueue=" + okQueue
                                   + " 队列=" + okQueueText + " 标题=" + okTitle + " 时间=" + okTime
                                   + " queueText=「" + cacheQueue + "」 title=「" + cacheTitle + "」 time=「" + cacheTime + "」");
                }
            }

            return problems;
        }

        /// <summary>
        /// 头顶标签（2026-12-29 玩家要求）：彻底没有底板，文字是亮色 + 四向深描边；
        /// 同时验证“标签避让”关闭后至少不会比开启时显示得更少。
        /// </summary>
        private static int CheckUnitLabels(GameObject host, RectTransform root, HudUI hud, World world, StringBuilder log)
        {
            int problems = 0;
            bool oldAvoid = GameSettings.LabelAvoid;
            bool oldFog = GameSettings.Fog;
            var camGo = new GameObject("LabelCheckCamera");
            var labelsGo = new GameObject("LabelCheckHost");
            try
            {
                var cam = camGo.AddComponent<Camera>();
                cam.fieldOfView = 55f;
                cam.nearClipPlane = 0.3f;
                cam.farClipPlane = 400f;
                var home = world.NearestCastle(Team.Player, 0f, 0f);
                float cx = home != null ? home.X : world.Map.Size * 0.5f;
                float cz = home != null ? home.Z : world.Map.Size * 0.5f;
                camGo.transform.position = new Vector3(cx, 24f, cz - 26f);
                camGo.transform.rotation = Quaternion.LookRotation(new Vector3(cx, 0.5f, cz) - camGo.transform.position);

                var labels = labelsGo.AddComponent<UnitLabels>();
                labels.Init(root, cam, hud.Font);
                labels.SetMode(LabelMode.All);
                labels.SetOccluders(hud.LabelOccluders);
                labels.Bind(world);

                GameSettings.Fog = false;   // 让资源点的标签也进入测试视野
                GameSettings.LabelAvoid = true;
                // LateUpdate 是私有的，每 3 帧才真正刷新一次。
                for (int i = 0; i < 3; i++) labels.SendMessage("LateUpdate", SendMessageOptions.DontRequireReceiver);
                int onCount = labels.ActiveCount;

                GameSettings.LabelAvoid = false;
                for (int i = 0; i < 3; i++) labels.SendMessage("LateUpdate", SendMessageOptions.DontRequireReceiver);
                int offCount = labels.ActiveCount;

                var labelRoot = root.Find("UnitLabels");
                int checkedLabels = 0, plateCount = 0, missingOutlines = 0;
                if (labelRoot != null)
                {
                    for (int i = 0; i < labelRoot.childCount; i++)
                    {
                        var child = labelRoot.GetChild(i);
                        if (!child.gameObject.activeSelf) continue;
                        if (child.name != "Label") continue;
                        checkedLabels++;
                        if (child.GetComponent<Image>() != null) plateCount++;
                        var texts = child.GetComponentsInChildren<TMP_Text>(true);
                        for (int ti = 0; ti < texts.Length; ti++)
                            if (texts[ti].GetComponents<Outline>().Length < 2) missingOutlines++;
                    }
                }

                bool ok = offCount >= 1 && checkedLabels >= 1 && plateCount == 0 && missingOutlines == 0
                          && offCount >= onCount;
                if (!ok)
                {
                    problems++;
                    log.AppendLine("[标签] FAIL 开启避让=" + onCount + " 关闭避让=" + offCount
                        + " 检查标签=" + checkedLabels + " 带底板=" + plateCount
                        + " 缺描边文字=" + missingOutlines);
                }
                else
                {
                    log.AppendLine("[标签] 无底板标签 " + checkedLabels + " 个，全部文字带双层描边；"
                        + "避让开=" + onCount + " / 关=" + offCount);
                }

                // 2026-12-29：新增「仅选中/悬停（血条常驻）」：血条全显示，名字只给选中/悬停。
                var homeBuilding = world.NearestCastle(Team.Player, 0f, 0f);
                var selection = labelsGo.AddComponent<SelectionSystem>();
                selection.Init(cam, world);
                labels.SetSelection(selection);
                labels.SetMode(LabelMode.SelectedOnly);
                GameSettings.LabelAvoid = false;
                selection.SelectBuilding(homeBuilding != null ? homeBuilding.Id : -1);
                for (int i = 0; i < 3; i++) labels.SendMessage("LateUpdate", SendMessageOptions.DontRequireReceiver);
                int selectedOnlyCount = labels.ActiveCount;

                labelRoot = root.Find("UnitLabels");
                int visibleRoots = 0, visibleNames = 0;
                if (labelRoot != null)
                {
                    for (int i = 0; i < labelRoot.childCount; i++)
                    {
                        var child = labelRoot.GetChild(i);
                        if (!child.gameObject.activeSelf || child.name != "Label") continue;
                        visibleRoots++;
                        if (child.childCount > 0 && child.GetChild(0).gameObject.activeSelf) visibleNames++;
                    }
                }
                bool onlySelectedName = visibleRoots > 0 && visibleNames == 1;

                Unit hoverUnit = null;
                for (int i = 0; i < world.Units.Count; i++)
                {
                    var u = world.Units[i];
                    if (u.Alive && u.Team == Team.Player) { hoverUnit = u; break; }
                }
                selection.DebugSetHover(hoverUnit);
                for (int i = 0; i < 3; i++) labels.SendMessage("LateUpdate", SendMessageOptions.DontRequireReceiver);
                int hoverNames = 0;
                if (labelRoot != null)
                {
                    for (int i = 0; i < labelRoot.childCount; i++)
                    {
                        var child = labelRoot.GetChild(i);
                        if (!child.gameObject.activeSelf || child.name != "Label") continue;
                        if (child.childCount > 0 && child.GetChild(0).gameObject.activeSelf) hoverNames++;
                    }
                }
                bool hoverName = hoverUnit != null && hoverNames == 2;
                if (!onlySelectedName || !hoverName)
                {
                    problems++;
                    log.AppendLine("[标签] 仅选中/悬停模式失败：常驻标签 " + selectedOnlyCount
                                   + "，常驻显示根 " + visibleRoots + "，选中名字 " + visibleNames
                                   + "，悬停后名字 " + hoverNames + "（悬停对象=" + (hoverUnit != null) + "）");
                }
                else
                {
                    log.AppendLine("[标签] 仅选中/悬停：血条常驻 " + selectedOnlyCount
                                   + " 个；名字选中 1 个、悬停 1 个后共 2 个");
                }
            }
            catch (Exception e)
            {
                problems++;
                log.AppendLine("[标签] 检查崩了：" + e.Message);
            }
            finally
            {
                GameSettings.LabelAvoid = oldAvoid;
                GameSettings.Fog = oldFog;
                var labelRoot = root != null ? root.Find("UnitLabels") : null;
                if (labelRoot != null) UnityEngine.Object.DestroyImmediate(labelRoot.gameObject);
                UnityEngine.Object.DestroyImmediate(labelsGo);
                UnityEngine.Object.DestroyImmediate(camGo);
            }
            return problems;
        }

        private static int CheckStatusReadability(RectTransform root, HudUI hud, StringBuilder log)
        {
            int problems = 0;
            var bg = Find(root, "StatusBackdrop");
            var info = Find(root, "StatusInfo");
            var perf = Find(root, "StatusPerf");
            var bgImg = bg != null ? bg.GetComponent<Image>() : null;
            if (bgImg == null || bgImg.color.a < 0.9f || RelativeLuminance(bgImg.color) <= 0.55f)
            {
                problems++;
                log.AppendLine("[HUD可读性] FAIL 顶部两行状态没有不透明浅纸底板");
            }
            if (info == null || perf == null)
            {
                problems++;
                log.AppendLine("[HUD可读性] FAIL 找不到顶部状态文字 StatusInfo/StatusPerf");
            }
            else
            {
                var it = info.GetComponent<TextMeshProUGUI>();
                var pt = perf.GetComponent<TextMeshProUGUI>();
                bool oldShow = GameSettings.ShowDebugInfo;

                // 调试行打开：FPS(1s) 必须恢复，状态条仍是浅纸 + 深墨。
                GameSettings.ShowDebugInfo = true;
                hud.RefreshDebugInfo();
                hud.SendMessage("RefreshTexts", SendMessageOptions.DontRequireReceiver);
                Canvas.ForceUpdateCanvases();
                var bgRt = bg != null ? bg.GetComponent<RectTransform>() : null;
                float shownHeight = bgRt != null ? bgRt.rect.height : 0f;
                bool ok = it != null && pt != null && it.color.a >= 0.9f && pt.color.a >= 0.9f
                    && perf.gameObject.activeSelf && pt.text.Contains("FPS(1s)");
                if (ok && bgImg != null)
                {
                    Color dark = Over(bgImg.color, Color.black);
                    Color bright = Over(bgImg.color, Color.white);
                    ok = Contrast(it.color, dark) >= 4.5f && Contrast(it.color, bright) >= 4.5f
                        && Contrast(pt.color, dark) >= 4.5f && Contrast(pt.color, bright) >= 4.5f;
                }
                if (!ok)
                {
                    problems++;
                    log.AppendLine("[HUD可读性] FAIL 调试信息打开时顶部状态字/ FPS 1 秒均值不通过");
                }
                else
                {
                    // 调试行关闭（设置→性能→显示调试信息）：只隐藏第二行，第一行玩家统计保留，
                    // 浅纸底板自动缩成一行高度，不再占一整块 56px 的板。
                    GameSettings.ShowDebugInfo = false;
                    hud.RefreshDebugInfo();
                    Canvas.ForceUpdateCanvases();
                    float hiddenHeight = bgRt != null ? bgRt.rect.height : 0f;
                    bool hiddenOk = !perf.gameObject.activeSelf && info.gameObject.activeSelf
                        && hiddenHeight > 20f && hiddenHeight < shownHeight - 10f;
                    if (!hiddenOk)
                    {
                        problems++;
                        log.AppendLine("[HUD可读性] FAIL 隐藏调试信息后 StatusPerf 仍在/状态条没缩短（"
                            + "perf=" + perf.gameObject.activeSelf + " info=" + info.gameObject.activeSelf
                            + " shownH=" + shownHeight.ToString("0") + " hiddenH=" + hiddenHeight.ToString("0") + "）");
                    }
                    else
                    {
                        log.AppendLine("[HUD可读性] 状态条：浅纸 + 深墨；调试行开时 " + shownHeight.ToString("0")
                            + "px、关时 " + hiddenHeight.ToString("0") + "px（FPS(1s) 使用 1 秒均值）");
                    }
                }

                GameSettings.ShowDebugInfo = oldShow;
                hud.RefreshDebugInfo();
                hud.SendMessage("RefreshTexts", SendMessageOptions.DontRequireReceiver);
                Canvas.ForceUpdateCanvases();
            }

            // 2026-12-29：放置提示、浮动提示、胜负大字的底板由深色改成浅纸浮层。
            // 必须仍是不透明浅纸（不能退回成"文字直接压地形"或深色板），文字色由 ThemePass 的
            // Ink / InkSoft / Ok / Bad / HudPlate 叠底检查守住。
            string[] plates =
            {
                "PlaceHintBackdrop", "ToastBackdrop", "VictoryBackdrop",
            };
            for (int i = 0; i < plates.Length; i++)
            {
                var plate = Find(root, plates[i]);
                var img = plate != null ? plate.GetComponent<Image>() : null;
                if (img == null || img.color.a < 0.9f || RelativeLuminance(img.color) <= 0.55f)
                {
                    problems++;
                    log.AppendLine("[HUD可读性] FAIL " + plates[i] + " 缺失、太透明或不是浅纸底板（地形上的文字会读不清）");
                }
            }
            return problems;
        }

        /// <summary>
        /// 警报横幅必须排在状态行（含 FPS 调试行）下面。0.321 及以前横幅固定在 -94，
        /// 桌面打开「显示调试信息」后正好压住 FPS 那一行（2026-12-31 用户反馈）。
        /// </summary>
        private static int CheckAlertPlacement(RectTransform root, GameObject go, World world, HudUI hud, StringBuilder log)
        {
            int problems = 0;
            const string tag = "[警报]";
            var banner = Find(root, "AlertBanner") as RectTransform;
            var status = Find(root, "StatusBackdrop") as RectTransform;
            if (banner == null || status == null)
            {
                log.AppendLine(tag + " FAIL 找不到 AlertBanner 或 StatusBackdrop");
                return 1;
            }

            Building hurt = null;
            float oldHurt = 0f;
            for (int i = 0; i < world.Buildings.Count; i++)
            {
                var b = world.Buildings[i];
                if (b.Alive && world.IsAlly(Team.Player, b.Team)) { hurt = b; break; }
            }
            if (hurt == null)
            {
                log.AppendLine(tag + " FAIL 找不到可触发警报的己方建筑");
                return 1;
            }
            oldHurt = hurt.LastHurtAt;
            hurt.LastHurtAt = world.Time;

            bool oldShow = GameSettings.ShowDebugInfo;
            for (int pass = 0; pass < 2; pass++)
            {
                GameSettings.ShowDebugInfo = pass == 0;
                hud.RefreshDebugInfo();
                go.SendMessage("Update", SendMessageOptions.DontRequireReceiver);
                Canvas.ForceUpdateCanvases();

                Bounds bb = RectBounds(root, banner);
                Bounds sb = RectBounds(root, status);
                if (!banner.gameObject.activeSelf)
                {
                    problems++;
                    log.AppendLine(tag + " FAIL 调试行" + (pass == 0 ? "开" : "关") + "时警报横幅没有出现");
                    continue;
                }
                if (bb.max.y > sb.min.y + 1f)
                {
                    problems++;
                    log.AppendLine(tag + " FAIL 调试行" + (pass == 0 ? "开" : "关") + "时横幅压住状态行：横幅顶 "
                        + bb.max.y.ToString("0.0") + " > 状态条底 " + sb.min.y.ToString("0.0"));
                }
                else
                {
                    log.AppendLine(tag + " 调试行" + (pass == 0 ? "开" : "关") + "：横幅顶 "
                        + bb.max.y.ToString("0.0") + "，状态条底 " + sb.min.y.ToString("0.0") + "（不重叠）");
                }
            }

            hurt.LastHurtAt = oldHurt;
            GameSettings.ShowDebugInfo = oldShow;
            hud.RefreshDebugInfo();
            go.SendMessage("Update", SendMessageOptions.DontRequireReceiver);
            Canvas.ForceUpdateCanvases();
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

        /// <summary>
        /// 教程步骤表单：至少 13 步、必须有「升级」和「快捷键一览」。
        /// 这两步都是"只改数据、不改逻辑"的步骤，最容易在后续重构里被顺手删掉。
        /// </summary>
        private static int CheckTutorialSteps(StringBuilder log)
        {
            int n = Tutorial.StepCount;
            bool hasKeys = false, hasUpgrade = false;
            for (int i = 0; i < n; i++)
            {
                var t = Tutorial.TitleOf(i);
                if (t.Contains("快捷键")) hasKeys = true;
                if (t.Contains("升级")) hasUpgrade = true;
                if (t.Contains("升一级")) hasUpgrade = true;
            }

            int problems = 0;
            if (n < 13) { problems++; log.AppendLine("[教程] 只有 " + n + " 步（应 ≥13）"); }
            if (!hasKeys) { problems++; log.AppendLine("[教程] 缺「快捷键一览」"); }
            if (!hasUpgrade) { problems++; log.AppendLine("[教程] 缺「升级」步骤"); }

            log.AppendLine("[教程] " + n + " 步，快捷键=" + hasKeys + "，升级=" + hasUpgrade);
            return problems;
        }

        /// <summary>
        /// 底部两行命令按钮的**两两重叠 / 出界**检查。
        ///
        /// `Blocks` 只列了顶栏、命令条底板、面板这些"块"，从来没量过 `Btn.*` / `Sm.*`
        /// 这些真正的按钮 —— 所以玩家截图里"下面两行的按钮叠在一起"时，自检仍然是 PASS
        /// （2026-12-12 反馈）。这里把两行里的按钮全量量一遍，三种画布宽度都跑。
        /// </summary>
        private static int CheckCommandButtons(RectTransform root, StringBuilder log, string tag)
        {
            var boxes = new List<KeyValuePair<string, Rect>>();
            var buttons = root.GetComponentsInChildren<Button>(true);
            var canvasRect = root.rect;

            for (int i = 0; i < buttons.Length; i++)
            {
                var b = buttons[i];
                if (b == null) continue;
                if (!b.name.StartsWith("Btn.") && !b.name.StartsWith("Sm.")) continue;

                var rt = b.transform as RectTransform;
                if (rt == null) continue;
                var bb = RectTransformUtility.CalculateRelativeRectTransformBounds(root, rt);
                boxes.Add(new KeyValuePair<string, Rect>(b.name,
                    new Rect(bb.min.x, bb.min.y, bb.size.x, bb.size.y)));
            }

            int problems = 0;
            const float tol = 1.5f;

            for (int i = 0; i < boxes.Count; i++)
            {
                var r = boxes[i].Value;
                // 画布 rect 是**以中心为原点**的（pivot 0.5），不能拿 0..width 比
                if (r.xMin < canvasRect.xMin - tol || r.xMax > canvasRect.xMax + tol ||
                    r.yMin < canvasRect.yMin - tol || r.yMax > canvasRect.yMax + tol)
                {
                    problems++;
                    log.AppendLine("[命令条] " + tag + "「" + boxes[i].Key + "」出界（"
                                   + r.xMin.ToString("0") + ".." + r.xMax.ToString("0") + "）");
                }

                for (int j = i + 1; j < boxes.Count; j++)
                {
                    if (!r.Overlaps(boxes[j].Value)) continue;
                    problems++;
                    log.AppendLine("[命令条] " + tag + "「" + boxes[i].Key + "」与「"
                                   + boxes[j].Key + "」重叠");
                }
            }

            if (boxes.Count < 10)
            {
                problems++;
                log.AppendLine("[命令条] " + tag + " 只找到 " + boxes.Count + " 个按钮（应当 ≥10）");
            }

            log.AppendLine("[命令条] " + tag + "：" + boxes.Count + " 个按钮，"
                           + (problems == 0 ? "无出界、无重叠" : problems + " 处问题"));
            return problems;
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
            string[] panels = { "SelPanel", "TrainPanel", "CastleTrainPanel", "AlertBanner" };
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

        // ---------------- 4. 字号下限与文本超出自己的框 ----------------

        /// <summary>
        /// 2026-12-28 玩家要求检查“这个游戏所有的文字”。这里把两个能机器验的硬指标合在一起：
        ///   1. 屏幕 UI 字号（含自动缩放下限、富文本 &lt;size&gt; 后缀）必须 ≥15；
        ///   2. 文字需要的宽度不得超过它自己的框。
        /// 字号检查覆盖所有子物体（含隐藏页签/面板），宽度只量当前激活的文本。
        /// </summary>
        private static int CheckTextWidth(GameObject go, StringBuilder log, string tag)
        {
            const float MinFont = 15f;
            var texts = go.GetComponentsInChildren<TMP_Text>(true);
            int problems = 0;
            int fontProblems = 0;
            int fontLogged = 0;
            float worst = 0f;
            string worstDesc = null;

            for (int i = 0; i < texts.Length; i++)
            {
                var t = texts[i];
                string s = t.text;

                // 自动缩放的字号必须把下限也抬到 15；普通文字直接看 fontSize。
                float floor = t.enableAutoSizing ? t.fontSizeMin : t.fontSize;
                if (floor < MinFont - 0.01f)
                {
                    fontProblems++;
                    if (fontLogged++ < 8)
                        log.AppendLine("[字号] " + tag + "：" + PathOf(t.transform) + " 字号 "
                                       + floor.ToString("0.#") + " < 15 「" + Trim(s) + "」");
                }

                if (string.IsNullOrEmpty(s)) continue;

                // 富文本里的 <size=13> 不会体现在 TMP 的 fontSize 字段上，单独扫一遍。
                foreach (Match m in Regex.Matches(s, @"<size\s*=\s*([0-9.]+)"))
                {
                    float rich;
                    if (!float.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture,
                            out rich)) continue;
                    if (rich >= MinFont - 0.01f) continue;
                    fontProblems++;
                    if (fontLogged++ < 8)
                        log.AppendLine("[字号] " + tag + "：" + PathOf(t.transform) + " 富文本字号 "
                                       + rich.ToString("0.#") + " < 15 「" + Trim(s) + "」");
                }

                if (!t.gameObject.activeInHierarchy) continue;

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

            if (fontProblems > 0)
            {
                problems += fontProblems;
                log.AppendLine("[字号] " + tag + "：共 " + fontProblems + " 个文字低于 15 号（应 ≥15，含隐藏页）");
            }

            if (worstDesc != null)
            {
                problems++;
                log.AppendLine("[文本超出] " + tag + "：" + worstDesc);
            }

            if (problems == 0)
                log.AppendLine("[文本宽度] " + tag + "：没有超出自己框的文本；字号全部 ≥15");
            return problems;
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
