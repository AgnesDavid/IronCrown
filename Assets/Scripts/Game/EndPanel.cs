using System;
using IronCrown.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IronCrown.Game
{
    /// <summary>
    /// 结算面板：一方主城全被拆光时弹出，显示双方的战绩对比，并提供「再来一局 / 继续观战 / 退出」。
    ///
    /// 数据全部来自 `World` 里那几个累计计数（`UnitsKilled` / `UnitsLost` / `BuildingsRazed` /
    /// `Gathered` / `FoodProduced`），**不改模拟逻辑**，只是把它们排成表。
    /// 战绩按联盟聚合：2v2 里两个队友的数字会加在一起，因为玩家关心的是"我们这边"。
    ///
    /// 层级 260：压过设置(200)/参数(210)/启动页(100)，低于下拉(400)。
    /// </summary>
    public sealed class EndPanel : MonoBehaviour
    {
        private GameObject _canvasGo;
        private Font _font;

        private TextMeshProUGUI _title, _subtitle, _resultHint;
        private readonly TextMeshProUGUI[][] _values = new TextMeshProUGUI[3][];
        private readonly TextMeshProUGUI[] _sideNames = new TextMeshProUGUI[3];
        private GameObject _watchBtn;

        /// <summary>上一次 Show 传进来的录像路径（「再看一遍」按钮用）。</summary>
        private string _lastReplayPath;

        public Action OnRestart;
        public Action OnQuit;
        public Action OnMainMenu;

        /// <summary>点「再看一遍」：参数是录像文件路径（没有录像时按钮不显示）。</summary>
        public Action<string> OnWatchReplay;

        public bool IsOpen { get; private set; }

        // 配色一律走 UiTheme（羊皮纸主题）：纸底 + 深墨字，语义色只用在胜负结论上。

        private static readonly string[] RowNames =
        {
            "击杀", "损失", "出兵", "拆建筑", "采回资源", "产出粮食", "采集 / 分", "剩余单位",
        };

        public void Init(Font font)
        {
            _font = font;
            Build();
            _canvasGo.SetActive(false);
        }

        public void Hide()
        {
            IsOpen = false;
            if (_canvasGo != null) _canvasGo.SetActive(false);
        }

        /// <summary>按当前局面填数据并打开。<paramref name="replayPath"/> 非空时多一个「再看一遍」。</summary>
        public void Show(World world, string replayPath = null)
        {
            if (world == null || _canvasGo == null) return;

            // 最多三方：按联盟列出当前参战方（不是按"我方/敌方"两列硬分）。
            int[] sides = new int[3];
            int sideCount = 0;
            for (int s = 0; s < Teams.MaxSides; s++)
            {
                bool active = false;
                for (int i = 0; i < world.PlayerCount; i++)
                    if (world.Alliance[i] == s) { active = true; break; }
                if (active) sides[sideCount++] = s;
            }

            // 胜负与 World.CheckVictory 同口径；同归于尽 = 平局。
            bool mineAlive = HasAnyCastle(world, 0);
            bool anyCastle = false;
            for (int s = 0; s < Teams.MaxSides; s++)
                if (HasAnyCastle(world, s)) { anyCastle = true; break; }
            bool draw = !anyCastle;
            bool win = !draw && mineAlive && world.GameOver && world.IsAlly(Team.Player, world.Winner);
            if (!world.GameOver)
                win = !draw && mineAlive;

            _title.text = draw ? "平  局" : (win ? "胜  利" : "失  败");
            _title.color = draw ? UiTheme.InkSoft : (win ? UiTheme.Ok : UiTheme.Bad);

            int total = (int)world.Time;
            int lostAll = 0;
            for (int j = 0; j < sideCount; j++) lostAll += Sum(world, world.UnitsLost, sides[j]);
            _subtitle.text = string.Format("用时 {0}:{1:00}   ·   共 {2} 个单位阵亡", total / 60, total % 60,
                lostAll);

            // 两方沿用"我方/敌方"；三方显示蓝/红/紫。数字列在窗体右侧动态排布。
            float center = 100f;
            float spacing = sideCount >= 3 ? 220f : 280f;
            float firstX = center - (sideCount - 1) * spacing * 0.5f;
            for (int j = 0; j < 3; j++)
            {
                bool on = j < sideCount;
                if (_sideNames[j] != null) _sideNames[j].gameObject.SetActive(on);
                for (int r = 0; r < RowNames.Length; r++)
                    if (_values[j] != null && _values[j][r] != null)
                        _values[j][r].gameObject.SetActive(on);
                if (!on) continue;

                int side = sides[j];
                string name;
                if (sideCount == 2)
                    name = j == 0 ? "我方（含队友）" : "敌方";
                else
                    name = GameSettings.SideNames[Mathf.Clamp(side, 0, 2)] + (j == 0 ? "（含队友）" : "");
                _sideNames[j].text = name;
                _sideNames[j].color = side == 0 ? UiTheme.TeamPlayer
                    : side == 1 ? UiTheme.TeamFoe : UiTheme.TeamFoe2;

                float x = firstX + j * spacing;
                ((RectTransform)_sideNames[j].transform).anchoredPosition = new Vector2(x, 156f);
                for (int r = 0; r < RowNames.Length; r++)
                    ((RectTransform)_values[j][r].transform).anchoredPosition =
                        new Vector2(x, 116f - r * 40f);
            }

            float minutes = Mathf.Max(0.5f, world.Time / 60f);
            for (int j = 0; j < sideCount; j++)
                Fill(_values[j], world, sides[j], minutes);

            _resultHint.text = draw ? "同归于尽。" : (win ? "打得好。要不要换个地图再来一局？" : "再试一次，这回先补农民。");

            if (_watchBtn != null) _watchBtn.SetActive(!string.IsNullOrEmpty(replayPath));
            _lastReplayPath = replayPath;

            _canvasGo.SetActive(true);
            _canvasGo.transform.SetAsLastSibling();
            IsOpen = true;
        }

        private void Fill(TextMeshProUGUI[] target, World world, int alliance, float minutes)
        {
            if (target[0] == null) return;

            target[0].text = Sum(world, world.UnitsKilled, alliance).ToString();
            target[1].text = Sum(world, world.UnitsLost, alliance).ToString();
            target[2].text = Sum(world, world.UnitsTrained, alliance).ToString();
            target[3].text = Sum(world, world.BuildingsRazed, alliance).ToString();
            target[4].text = Mathf.RoundToInt(SumF(world, world.Gathered, alliance)).ToString();
            target[5].text = Mathf.RoundToInt(SumF(world, world.FoodProduced, alliance)).ToString();
            target[6].text = Mathf.RoundToInt(SumF(world, world.Gathered, alliance) / minutes).ToString();
            target[7].text = AliveUnits(world, alliance).ToString();
        }

        private static int AllianceOf(World world, Team team)
        {
            return world.IsActive(team) ? world.Alliance[(int)team] : 0;
        }

        private static Team FirstFoe(World world)
        {
            for (int i = 1; i < Teams.MaxSlots; i++)
            {
                var t = (Team)i;
                if (world.IsActive(t) && !world.IsAlly(Team.Player, t)) return t;
            }
            return Team.Enemy;
        }

        private static bool HasAnyCastle(World world, int alliance)
        {
            for (int i = 0; i < world.Buildings.Count; i++)
            {
                var b = world.Buildings[i];
                if (!b.Alive || b.Type != BuildingType.Castle) continue;
                if (world.Alliance[(int)b.Team] == alliance) return true;
            }
            return false;
        }

        private static int Sum(World world, int[] perTeam, int alliance)
        {
            int total = 0;
            for (int i = 0; i < Teams.MaxSlots; i++)
            {
                if (!world.IsActive((Team)i)) continue;
                if (world.Alliance[i] != alliance) continue;
                total += perTeam[i];
            }
            return total;
        }

        private static float SumF(World world, float[] perTeam, int alliance)
        {
            float total = 0f;
            for (int i = 0; i < Teams.MaxSlots; i++)
            {
                if (!world.IsActive((Team)i)) continue;
                if (world.Alliance[i] != alliance) continue;
                total += perTeam[i];
            }
            return total;
        }

        private static int AliveUnits(World world, int alliance)
        {
            int n = 0;
            for (int i = 0; i < world.Units.Count; i++)
            {
                var u = world.Units[i];
                if (!u.Alive) continue;
                if (world.Alliance[(int)u.Team] == alliance) n++;
            }
            return n;
        }

        // ---------------- 构建 ----------------

        private void Build()
        {
            _canvasGo = new GameObject("EndCanvas", typeof(RectTransform));
            _canvasGo.transform.SetParent(transform, false);

            var canvas = _canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 260;

            var scaler = _canvasGo.AddComponent<CanvasScaler>();
            HudUI.ConfigureScaler(scaler);   // 和 HUD 同一套自适应规则（4:3 屏按宽度匹配）

            _canvasGo.AddComponent<GraphicRaycaster>();
            var root = _canvasGo.GetComponent<RectTransform>();

            var dim = new GameObject("Dim", typeof(RectTransform), typeof(Image));
            dim.transform.SetParent(root, false);
            Stretch((RectTransform)dim.transform);
            dim.GetComponent<Image>().color = UiTheme.Scrim;   // 模态遮罩：全界面唯一允许的纯黑
            dim.GetComponent<Image>().raycastTarget = true;

            var panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(root, false);
            var prt = (RectTransform)panel.transform;
            prt.anchorMin = new Vector2(0.5f, 0.5f);
            prt.anchorMax = new Vector2(0.5f, 0.5f);
            prt.pivot = new Vector2(0.5f, 0.5f);
            prt.sizeDelta = new Vector2(1120f, 640f);

            var pimg = panel.GetComponent<Image>();
            UiTheme.Card(pimg, 0.99f);   // 纸卡片：圆角 + 纸色 + 深褐描边（模态窗体近乎不透明）
            pimg.raycastTarget = true;

            _title = MakeText(panel.transform, "胜  利", 52, new Vector2(0f, 250f), new Vector2(600f, 64f));
            _title.fontStyle = FontStyles.Bold;

            _subtitle = MakeText(panel.transform, "", 17, new Vector2(0f, 200f), new Vector2(700f, 26f));
            _subtitle.color = UiTheme.InkSoft;

            float[] colX = { -120f, 100f, 320f };
            for (int j = 0; j < 3; j++)
            {
                _values[j] = new TextMeshProUGUI[RowNames.Length];
                _sideNames[j] = MakeText(panel.transform, "", 18,
                    new Vector2(colX[j], 156f), new Vector2(200f, 26f));
                _sideNames[j].gameObject.name = "SideName" + j;
            }

            // 8 行 × 步长 40：116 → -164；提示在 -208，按钮在 -262，窗体半高 320 —— 余量 32
            for (int i = 0; i < RowNames.Length; i++)
            {
                float y = 116f - i * 40f;

                var name = MakeText(panel.transform, RowNames[i], 16, new Vector2(-440f, y), new Vector2(220f, 26f));
                name.alignment = TextAlignmentOptions.MidlineLeft;
                name.color = UiTheme.InkSoft;

                for (int j = 0; j < 3; j++)
                {
                    _values[j][i] = MakeText(panel.transform, "0", 22,
                        new Vector2(colX[j], y), new Vector2(180f, 28f));
                    _values[j][i].fontStyle = FontStyles.Bold;
                    _values[j][i].color = UiTheme.Ink;
                }

                var rule = new GameObject("Rule" + i, typeof(RectTransform), typeof(Image));
                rule.transform.SetParent(panel.transform, false);
                var rrt = (RectTransform)rule.transform;
                rrt.anchorMin = new Vector2(0.5f, 0.5f);
                rrt.anchorMax = new Vector2(0.5f, 0.5f);
                rrt.pivot = new Vector2(0.5f, 0.5f);
                rrt.anchoredPosition = new Vector2(0f, y - 20f);
                rrt.sizeDelta = new Vector2(1040f, 1f);
                var rimg = rule.GetComponent<Image>();
                rimg.color = UiTheme.EdgeSoft;   // 行分隔线：半透明深褐
                rimg.raycastTarget = false;
            }

            _resultHint = MakeText(panel.transform, "", 15, new Vector2(0f, -208f), new Vector2(680f, 24f));
            _resultHint.color = UiTheme.InkSoft;

            // 四个按钮等宽 150、间距 20：-255 / -85 / 85 / 255，总跨 660，窗体 820 装得下
            // 底色只用纸色深浅分主次（主操作最亮、破坏性操作最沉），字统一深墨
            _watchBtn = MakeButton(panel.transform, "再看一遍", new Vector2(-255f, -262f), new Vector2(150f, 52f),
                UiTheme.PaperDeep, 19, () =>
                {
                    Hide();
                    if (OnWatchReplay != null && _lastReplayPath != null) OnWatchReplay(_lastReplayPath);
                });

            MakeButton(panel.transform, "再来一局", new Vector2(-85f, -262f), new Vector2(150f, 52f),
                UiTheme.PaperLight, 19, () =>
                {
                    Hide();
                    if (OnRestart != null) OnRestart();
                });

            MakeButton(panel.transform, "返回主菜单", new Vector2(85f, -262f), new Vector2(150f, 52f),
                UiTheme.PaperShade, 18, () =>
                {
                    Hide();
                    if (OnMainMenu != null) OnMainMenu();
                });

            MakeButton(panel.transform, "退出", new Vector2(255f, -262f), new Vector2(150f, 52f),
                UiTheme.PaperDeep, 19, () =>
                {
                    if (OnQuit != null) OnQuit();
                });
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private TextMeshProUGUI MakeText(Transform parent, string content, int size, Vector2 pos, Vector2 sizeDelta)
        {
            var go = new GameObject("T", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(Shadow));
            go.transform.SetParent(parent, false);

            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = sizeDelta;

            var t = go.GetComponent<TextMeshProUGUI>();
            t.font = UiFont.Asset;
            t.fontSize = size;
            t.text = content;
            t.alignment = TextAlignmentOptions.Center;
            t.raycastTarget = false;
            t.enableWordWrapping = false; t.overflowMode = TextOverflowModes.Overflow;

            var sh = go.GetComponent<Shadow>();
            sh.effectColor = new Color(0.42f, 0.33f, 0.18f, 0.30f);   // 暖色淡影：纸上不要纯黑硬影
            sh.effectDistance = new Vector2(1f, -1f);
            return t;
        }

        private GameObject MakeButton(Transform parent, string label, Vector2 pos, Vector2 size, Color color,
                                      int fontSize, Action onClick)
        {
            var go = new GameObject("Btn." + label, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);

            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            var img = go.GetComponent<Image>();
            img.sprite = HudUI.RoundedSprite;
            img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = true;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            UiTheme.StyleButton(btn);   // 纸底按钮：常态不变、悬停微亮、按下压深（不再用 1.35/1.6 提亮）
            btn.onClick.AddListener(() => onClick());

            var textGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(go.transform, false);
            var trt = (RectTransform)textGo.transform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;

            var t = textGo.GetComponent<TextMeshProUGUI>();
            t.font = UiFont.Asset;
            t.fontSize = fontSize;
            t.text = label;
            t.alignment = TextAlignmentOptions.Center;
            t.color = UiTheme.Ink;
            t.raycastTarget = false;

            return go;
        }
    }
}
