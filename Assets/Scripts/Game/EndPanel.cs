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
        private readonly TextMeshProUGUI[] _leftValues = new TextMeshProUGUI[8];
        private readonly TextMeshProUGUI[] _rightValues = new TextMeshProUGUI[8];
        private TextMeshProUGUI _leftName, _rightName;
        private GameObject _watchBtn;

        /// <summary>上一次 Show 传进来的录像路径（「再看一遍」按钮用）。</summary>
        private string _lastReplayPath;

        public Action OnRestart;
        public Action OnQuit;
        public Action OnMainMenu;

        /// <summary>点「再看一遍」：参数是录像文件路径（没有录像时按钮不显示）。</summary>
        public Action<string> OnWatchReplay;

        public bool IsOpen { get; private set; }

        private static readonly Color Ink = new Color(0.90f, 0.93f, 0.98f, 1f);
        private static readonly Color Dim = new Color(0.58f, 0.64f, 0.73f, 1f);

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

            var mine = AllianceOf(world, Team.Player);
            var foe = AllianceOf(world, FirstFoe(world));

            // 胜负按"谁的主城还在"判，和 World.CheckVictory 的口径一致（同归于尽 = 平局）
            bool mineAlive = HasAnyCastle(world, mine);
            bool foeAlive = HasAnyCastle(world, foe);
            bool draw = !mineAlive && !foeAlive;
            bool win = mineAlive && !foeAlive;

            _title.text = draw ? "平  局" : (win ? "胜  利" : "失  败");
            _title.color = draw ? Dim : (win ? new Color(0.62f, 0.92f, 0.66f) : new Color(0.95f, 0.52f, 0.45f));

            int total = (int)world.Time;
            _subtitle.text = string.Format("用时 {0}:{1:00}   ·   共 {2} 个单位阵亡", total / 60, total % 60,
                Sum(world, world.UnitsLost, mine) + Sum(world, world.UnitsLost, foe));

            _leftName.text = "我方（含队友）";
            _rightName.text = "敌方";

            float minutes = Mathf.Max(0.5f, world.Time / 60f);
            Fill(_leftValues, world, mine, minutes);
            Fill(_rightValues, world, foe, minutes);

            _resultHint.text = win ? "打得好。要不要换个地图再来一局？" : "再试一次，这回先补农民。";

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
            dim.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.66f);
            dim.GetComponent<Image>().raycastTarget = true;

            var panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(root, false);
            var prt = (RectTransform)panel.transform;
            prt.anchorMin = new Vector2(0.5f, 0.5f);
            prt.anchorMax = new Vector2(0.5f, 0.5f);
            prt.pivot = new Vector2(0.5f, 0.5f);
            prt.sizeDelta = new Vector2(820f, 640f);

            var pimg = panel.GetComponent<Image>();
            pimg.sprite = HudUI.RoundedSprite;
            pimg.type = Image.Type.Sliced;
            pimg.color = new Color(0.075f, 0.092f, 0.125f, 1f);
            pimg.raycastTarget = true;

            _title = MakeText(panel.transform, "胜  利", 52, new Vector2(0f, 250f), new Vector2(600f, 64f));
            _title.fontStyle = FontStyles.Bold;

            _subtitle = MakeText(panel.transform, "", 17, new Vector2(0f, 200f), new Vector2(700f, 26f));
            _subtitle.color = Dim;

            _leftName = MakeText(panel.transform, "我方", 18, new Vector2(-220f, 156f), new Vector2(200f, 26f));
            _leftName.color = new Color(0.62f, 0.82f, 0.98f);
            _rightName = MakeText(panel.transform, "敌方", 18, new Vector2(220f, 156f), new Vector2(200f, 26f));
            _rightName.color = new Color(0.95f, 0.62f, 0.55f);

            // 8 行 × 步长 40：116 → -164；提示在 -208，按钮在 -262，窗体半高 320 —— 余量 32
            for (int i = 0; i < RowNames.Length; i++)
            {
                float y = 116f - i * 40f;

                var name = MakeText(panel.transform, RowNames[i], 16, new Vector2(0f, y), new Vector2(200f, 26f));
                name.color = Dim;

                _leftValues[i] = MakeText(panel.transform, "0", 22, new Vector2(-220f, y), new Vector2(200f, 28f));
                _leftValues[i].fontStyle = FontStyles.Bold;
                _leftValues[i].color = Ink;

                _rightValues[i] = MakeText(panel.transform, "0", 22, new Vector2(220f, y), new Vector2(200f, 28f));
                _rightValues[i].fontStyle = FontStyles.Bold;
                _rightValues[i].color = Ink;

                var rule = new GameObject("Rule" + i, typeof(RectTransform), typeof(Image));
                rule.transform.SetParent(panel.transform, false);
                var rrt = (RectTransform)rule.transform;
                rrt.anchorMin = new Vector2(0.5f, 0.5f);
                rrt.anchorMax = new Vector2(0.5f, 0.5f);
                rrt.pivot = new Vector2(0.5f, 0.5f);
                rrt.anchoredPosition = new Vector2(0f, y - 20f);
                rrt.sizeDelta = new Vector2(620f, 1f);
                var rimg = rule.GetComponent<Image>();
                rimg.color = new Color(1f, 1f, 1f, 0.06f);
                rimg.raycastTarget = false;
            }

            _resultHint = MakeText(panel.transform, "", 15, new Vector2(0f, -208f), new Vector2(680f, 24f));
            _resultHint.color = Dim;

            // 四个按钮等宽 150、间距 20：-255 / -85 / 85 / 255，总跨 660，窗体 820 装得下
            _watchBtn = MakeButton(panel.transform, "再看一遍", new Vector2(-255f, -262f), new Vector2(150f, 52f),
                new Color(0.15f, 0.26f, 0.36f), 19, () =>
                {
                    Hide();
                    if (OnWatchReplay != null && _lastReplayPath != null) OnWatchReplay(_lastReplayPath);
                });

            MakeButton(panel.transform, "再来一局", new Vector2(-85f, -262f), new Vector2(150f, 52f),
                new Color(0.13f, 0.34f, 0.24f), 19, () =>
                {
                    Hide();
                    if (OnRestart != null) OnRestart();
                });

            MakeButton(panel.transform, "返回主菜单", new Vector2(85f, -262f), new Vector2(150f, 52f),
                new Color(0.18f, 0.22f, 0.30f), 18, () =>
                {
                    Hide();
                    if (OnMainMenu != null) OnMainMenu();
                });

            MakeButton(panel.transform, "退出", new Vector2(255f, -262f), new Vector2(150f, 52f),
                new Color(0.16f, 0.17f, 0.20f), 19, () =>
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
            sh.effectColor = new Color(0f, 0f, 0f, 0.75f);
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
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.35f, 1.35f, 1.40f, 1f);
            colors.pressedColor = new Color(1.6f, 1.6f, 1.7f, 1f);
            colors.fadeDuration = 0.06f;
            btn.colors = colors;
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
            t.color = new Color(0.94f, 0.95f, 0.97f);
            t.raycastTarget = false;

            return go;
        }
    }
}
