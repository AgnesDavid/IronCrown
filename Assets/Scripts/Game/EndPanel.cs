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
        private TouchPanelView _touchView;
        private Font _font;

        private TextMeshProUGUI _title, _subtitle, _resultHint;
        /// <summary>失败时贴在“败”字旁边的“兵败如山倒”徽章（2026-12-29 玩家要求）。</summary>
        private GameObject _defeatSloganGo;
        private TextMeshProUGUI _defeatSlogan;
        private Image _accentBar;
        private TextMeshProUGUI _mvpName, _mvpScore, _mvpDetail;
        private Image _mvpCard, _mvpBar;
        private readonly TextMeshProUGUI[] _kpiValues = new TextMeshProUGUI[4];
        private Image _emblemDisc;
        private TextMeshProUGUI _emblemText;
        private RawImage _curveImage;
        private Texture2D _curveTexture;
        private Color32[] _curvePixels;
        private TextMeshProUGUI _curveLegend;
        private const int CurveW = 512;
        private const int CurveH = 54;
        private readonly TextMeshProUGUI[][] _values = new TextMeshProUGUI[3][];
        private readonly TextMeshProUGUI[] _sideNames = new TextMeshProUGUI[3];
        private readonly TextMeshProUGUI[] _rowNames = new TextMeshProUGUI[RowNames.Length];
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

        // 两套战报配色（2026-12-29 A/B）：
        //   深色 = 原 Result* 视觉，像一局结束后的仪式感页面；
        //   浅色 = 和 HUD / 设置一致的羊皮纸 + 深墨，默认开启（设置→显示与系统→结算战报）。
        // 这些字段只在 EndPanel.Build 前由 ApplyPalette 写入；运行时只保留一个面板实例。
        private static bool LightPalette;
        private static Color DarkBg, DarkCard, DarkLine, LightText, MutedText, GoldText;
        private static Color WinColor, LoseColor, DrawColor;
        private static Color PrimaryButton, ResultQuit, ResultHeadBand;
        private static Color ResultRowEven, ResultRowOdd, CardOutline, TextShadow, ResultInk;
        private static Color32 CurveGrid;
        private bool _builtLight;

        private static void ApplyPalette(bool light)
        {
            LightPalette = light;
            if (light)
            {
                DarkBg = UiTheme.Paper;
                DarkCard = UiTheme.SurfaceRaised;
                DarkLine = UiTheme.DividerSoft;
                LightText = UiTheme.Ink;
                MutedText = UiTheme.InkSoft;
                GoldText = UiTheme.GoldText;
                WinColor = UiTheme.GoldText;
                LoseColor = UiTheme.Bad;
                DrawColor = UiTheme.InkSoft;
                PrimaryButton = UiTheme.Tinted(UiTheme.Ok, 0.35f);
                ResultQuit = UiTheme.Tinted(UiTheme.Bad, 0.22f);
                ResultHeadBand = UiTheme.Tinted(UiTheme.Accent, 0.16f);
                ResultRowEven = UiTheme.A(UiTheme.Accent, 0.07f);
                ResultRowOdd = UiTheme.A(UiTheme.Accent, 0.025f);
                CardOutline = UiTheme.A(UiTheme.Edge, 0.55f);
                TextShadow = UiTheme.ShadowSoft;
                ResultInk = UiTheme.Ink;
                CurveGrid = new Color32(43, 33, 20, 30);
            }
            else
            {
                DarkBg = UiTheme.ResultBg;
                DarkCard = UiTheme.ResultCard;
                DarkLine = UiTheme.ResultLine;
                LightText = UiTheme.ResultText;
                MutedText = UiTheme.ResultMuted;
                GoldText = UiTheme.ResultGold;
                WinColor = UiTheme.ResultWin;
                LoseColor = UiTheme.ResultLose;
                DrawColor = UiTheme.ResultDraw;
                PrimaryButton = UiTheme.ResultGold;
                ResultQuit = UiTheme.ResultQuit;
                ResultHeadBand = UiTheme.ResultHeadBand;
                ResultRowEven = UiTheme.ResultRowEven;
                ResultRowOdd = UiTheme.ResultRowOdd;
                CardOutline = UiTheme.A(UiTheme.ResultGold, 0.35f);
                TextShadow = UiTheme.ResultShadow;
                ResultInk = UiTheme.ResultInk;
                CurveGrid = new Color32(255, 255, 255, 18);
            }
        }

        public void Init(Font font)
        {
            _font = font;
            _builtLight = GameSettings.LightReport;
            ApplyPalette(_builtLight);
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
            if (world == null) return;
            if (_canvasGo == null || _builtLight != GameSettings.LightReport) Rebuild();
            if (_canvasGo == null) return;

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
            _title.color = draw ? DrawColor : (win ? WinColor : LoseColor);
            if (_accentBar != null)
                _accentBar.color = draw ? DrawColor : (win ? WinColor : LoseColor);
            if (_emblemText != null)
            {
                _emblemText.text = draw ? "和" : (win ? "胜" : "败");
                _emblemText.color = draw ? DrawColor : (win ? WinColor : LoseColor);
            }
            if (_emblemDisc != null)
                _emblemDisc.color = draw ? DrawColor : (win ? WinColor : LoseColor);

            int total = (int)world.Time;
            int lostAll = 0;
            for (int j = 0; j < sideCount; j++) lostAll += Sum(world, world.UnitsLost, sides[j]);
            string winnerText;
            if (draw) winnerText = "双方都没有主城";
            else if (win) winnerText = "我方获胜";
            else if (world.GameOver && world.IsActive(world.Winner))
                winnerText = GameSettings.SideNames[Mathf.Clamp(world.Alliance[(int)world.Winner], 0, 2)] + "获胜";
            else winnerText = "敌方获胜";
            _subtitle.text = string.Format("{0}   ·   用时 {1}:{2:00}   ·   共 {3} 个单位阵亡",
                winnerText, total / 60, total % 60, lostAll);

            // 我方摘要：把一局最重要的四个数拉出来，不用在表里找。
            int playerSide = world.Alliance[0];
            _kpiValues[0].text = Sum(world, world.UnitsKilled, playerSide).ToString();
            _kpiValues[1].text = Sum(world, world.UnitsLost, playerSide).ToString();
            _kpiValues[2].text = Sum(world, world.BuildingsRazed, playerSide).ToString();
            _kpiValues[3].text = Mathf.RoundToInt(SumF(world, world.Gathered, playerSide)).ToString();

            // 本局最佳阵营：击杀、拆建筑、采集、出兵、存活都算分；损失扣分。
            int mvpIndex = 0;
            float mvpBest = float.MinValue;
            for (int j = 0; j < sideCount; j++)
            {
                float sc = SideScore(world, sides[j]);
                if (sc > mvpBest) { mvpBest = sc; mvpIndex = j; }
            }
            int mvpSide = sides[mvpIndex];
            _mvpName.text = SideDisplayName(mvpSide, sideCount, mvpIndex);
            // MVP 名称压在带队伍色的卡片上：深色版向白色提亮（0.35 时只有 4.28–4.45:1，提到 0.42）；
            // 浅色版向墨色压深，保证浅纸卡片上的对比度。
            _mvpName.color = LightPalette
                ? Color.Lerp(SideColor(mvpSide), UiTheme.Ink, 0.15f)
                : Color.Lerp(SideColor(mvpSide), Color.white, 0.42f);
            _mvpScore.text = "综合评分 " + Mathf.RoundToInt(mvpBest);
            _mvpDetail.text = "击杀 " + Sum(world, world.UnitsKilled, mvpSide)
                              + "   ·   拆建筑 " + Sum(world, world.BuildingsRazed, mvpSide)
                              + "   ·   采集 " + Mathf.RoundToInt(SumF(world, world.Gathered, mvpSide));
            if (_mvpBar != null) _mvpBar.color = LightPalette
                ? Color.Lerp(SideColor(mvpSide), UiTheme.Ink, 0.10f)
                : Color.Lerp(SideColor(mvpSide), Color.white, 0.25f);
            if (_mvpCard != null)
                _mvpCard.color = Color.Lerp(DarkCard, SideColor(mvpSide), LightPalette ? 0.16f : 0.24f);

            // 两方沿用"我方/敌方"；三方显示蓝/红/紫。数字列在窗体右侧动态排布。
            float center = 60f;
            float spacing = sideCount >= 3 ? 240f : 320f;
            const float labelX = -520f;
            float firstX = center - (sideCount - 1) * spacing * 0.5f;
            // 行标签 + 可见的数值列作为一个整体居中。
            float tableMin = labelX - 110f;
            float tableMax = labelX + 110f;
            for (int j = 0; j < sideCount; j++)
            {
                float tx = firstX + j * spacing;
                tableMin = Mathf.Min(tableMin, tx - 90f);
                tableMax = Mathf.Max(tableMax, tx + 90f);
            }
            float shift = -(tableMin + tableMax) * 0.5f;
            for (int r = 0; r < RowNames.Length; r++)
                if (_rowNames[r] != null)
                {
                    var rt = (RectTransform)_rowNames[r].transform;
                    rt.anchoredPosition = new Vector2(labelX + shift, 32f - r * 34f);
                }
            for (int j = 0; j < 3; j++)
            {
                bool on = j < sideCount;
                if (_sideNames[j] != null) _sideNames[j].gameObject.SetActive(on);
                for (int r = 0; r < RowNames.Length; r++)
                    if (_values[j] != null && _values[j][r] != null)
                        _values[j][r].gameObject.SetActive(on);
                if (!on) continue;

                int side = sides[j];
                string name = SideDisplayName(side, sideCount, j);
                _sideNames[j].text = name;
                _sideNames[j].color = LightPalette
                    ? Color.Lerp(SideColor(side), UiTheme.Ink, 0.15f)
                    : Color.Lerp(SideColor(side), Color.white, 0.40f);

                float x = firstX + j * spacing + shift;
                ((RectTransform)_sideNames[j].transform).anchoredPosition = new Vector2(x, 64f);
                for (int r = 0; r < RowNames.Length; r++)
                    ((RectTransform)_values[j][r].transform).anchoredPosition =
                        new Vector2(x, 32f - r * 34f);
            }

            float minutes = Mathf.Max(0.5f, world.Time / 60f);
            for (int j = 0; j < sideCount; j++)
                Fill(_values[j], world, sides[j], minutes);
            HighlightBest(sideCount);
            DrawKillCurves(world, sides, sideCount);

            _resultHint.text = draw ? "同归于尽。再来一局换换手气？"
                : (win ? "打得好。要不要换个地图再来一局？" : "");
            bool defeat = !draw && !win;
            if (_resultHint != null) _resultHint.gameObject.SetActive(!defeat);
            if (_defeatSloganGo != null)
            {
                _defeatSloganGo.SetActive(defeat);
                if (defeat)
                {
                    // 紧跟标题实际文字宽度之后，放在“失 败”的“败”字右边；
                    // 标题宽度取决于字体，不写死坐标，换字体也不会压字。
                    float titleWidth = _title != null ? _title.GetPreferredValues(_title.text).x : 0f;
                    float badgeW = 198f;
                    var rt = (RectTransform)_defeatSloganGo.transform;
                    rt.anchoredPosition = new Vector2(-520f + titleWidth + 16f + badgeW * 0.5f, 330f);
                }
            }

            if (_watchBtn != null) _watchBtn.SetActive(!string.IsNullOrEmpty(replayPath));
            _lastReplayPath = replayPath;

            _canvasGo.SetActive(true);
            _canvasGo.transform.SetAsLastSibling();
            IsOpen = true;
            if (_touchView != null) _touchView.OnPanelShown();
        }

        /// <summary>2026-12-29：设置里切换“结算战报浅色/深色”后，下一次打开前按新配色重建。</summary>
        private void Rebuild()
        {
            if (_canvasGo != null)
            {
                _canvasGo.SetActive(false);
                if (Application.isPlaying) Destroy(_canvasGo);
                else DestroyImmediate(_canvasGo);
                _canvasGo = null;
            }
            if (_curveTexture != null)
            {
                if (Application.isPlaying) Destroy(_curveTexture);
                else DestroyImmediate(_curveTexture);
                _curveTexture = null;
            }
            _builtLight = GameSettings.LightReport;
            ApplyPalette(_builtLight);
            Build();
            if (_canvasGo != null) _canvasGo.SetActive(false);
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

        /// <summary>每行最优值上色；只有“损失”越低越好，其余都是越高越好。</summary>
        private void HighlightBest(int sideCount)
        {
            for (int r = 0; r < RowNames.Length; r++)
            {
                bool lowerBetter = r == 1;
                int best = lowerBetter ? int.MaxValue : int.MinValue;
                for (int j = 0; j < sideCount; j++)
                {
                    int v;
                    if (!int.TryParse(_values[j][r].text, out v)) continue;
                    if (lowerBetter ? v < best : v > best) best = v;
                }
                for (int j = 0; j < sideCount; j++)
                {
                    int v;
                    bool isBest = int.TryParse(_values[j][r].text, out v)
                                  && v == best && sideCount > 1;
                    _values[j][r].color = isBest ? GoldText : LightText;
                }
            }
        }

        /// <summary>
        /// 曲线不是装饰：数据来自 World 每 2 秒采样的累计击杀；两采样点之间用
        /// smoothstep 收紧，曲线单调、不穿越数据点。
        /// </summary>
        private void DrawKillCurves(World world, int[] sides, int sideCount)
        {
            if (_curveTexture == null || _curvePixels == null) return;
            Array.Clear(_curvePixels, 0, _curvePixels.Length);
            // 极淡网格线，帮助读高度但不抢曲线。
            for (int g = 0; g <= 3; g++)
            {
                int gy = 2 + (CurveH - 5) * g / 3;
                for (int x = 2; x < CurveW - 2; x++)
                    _curvePixels[gy * CurveW + x] = CurveGrid;
            }

            float totalTime = Mathf.Max(1f, world.Time);
            var finalKills = new int[3];
            for (int j = 0; j < sideCount; j++)
                finalKills[j] = Sum(world, world.UnitsKilled, sides[j]);
            int maxKills = 1;
            for (int j = 0; j < 3; j++) if (finalKills[j] > maxKills) maxKills = finalKills[j];

            var sb = new System.Text.StringBuilder();
            for (int j = 0; j < sideCount; j++)
            {
                int side = sides[j];
                var times = new System.Collections.Generic.List<float>(world.MatchHistory.Count + 2);
                var vals = new System.Collections.Generic.List<int>(world.MatchHistory.Count + 2);
                times.Add(0f);
                vals.Add(0);
                for (int i = 0; i < world.MatchHistory.Count; i++)
                {
                    var h = world.MatchHistory[i];
                    float ht = Mathf.Min(h.Time, totalTime);
                    int hv = side == 0 ? h.Kills0 : (side == 1 ? h.Kills1 : h.Kills2);
                    if (ht <= times[times.Count - 1]) continue;
                    times.Add(ht);
                    vals.Add(hv);
                }
                if (totalTime > times[times.Count - 1])
                {
                    times.Add(totalTime);
                    vals.Add(finalKills[j]);
                }

                Color32 c = CurveLineColor(side);
                c.a = 255;
                int prevY = -1;
                for (int x = 0; x < CurveW; x++)
                {
                    float t = totalTime * x / (CurveW - 1f);
                    int seg = 0;
                    while (seg < times.Count - 2 && t > times[seg + 1]) seg++;
                    float u = times[seg + 1] > times[seg]
                        ? Mathf.Clamp01((t - times[seg]) / (times[seg + 1] - times[seg])) : 0f;
                    u = u * u * (3f - 2f * u);
                    float k = Mathf.Lerp(vals[seg], vals[seg + 1], u);
                    int y = 2 + Mathf.RoundToInt((CurveH - 5) * (k / maxKills));
                    if (prevY >= 0) ChartSegment(x - 1, prevY, x, y, c);
                    prevY = y;
                }

                if (j > 0) sb.Append("   ");
                string name = sideCount == 2 ? (j == 0 ? "我方" : "敌方")
                    : GameSettings.SideNames[Mathf.Clamp(side, 0, 2)];
                // UiTheme.Hex 已经带 #；旧代码又拼了一个 #，TMP 把 <color=##...> 当普通文字，
                // 图例既没染色又超出 270 宽的框。这里只保留一个 #。
                sb.Append("<color=").Append(UiTheme.Hex(CurveLineColor(side)))
                  .Append(">").Append(name).Append(" ").Append(finalKills[j]).Append("</color>");
            }
            if (_curveLegend != null) _curveLegend.text = sb.ToString();
            _curveTexture.SetPixels32(_curvePixels);
            _curveTexture.Apply(false, false);
        }

        private void ChartSegment(int x0, int y0, int x1, int y1, Color32 c)
        {
            int dx = Math.Abs(x1 - x0), sx = x0 < x1 ? 1 : -1;
            int dy = -Math.Abs(y1 - y0), sy = y0 < y1 ? 1 : -1;
            int err = dx + dy;
            while (true)
            {
                for (int oy = -1; oy <= 1; oy++)
                {
                    int yy = y0 + oy;
                    if (yy < 0 || yy >= CurveH) continue;
                    if (x0 >= 0 && x0 < CurveW) _curvePixels[yy * CurveW + x0] = c;
                }
                if (x0 == x1 && y0 == y1) break;
                int e2 = 2 * err;
                if (e2 >= dy) { err += dy; x0 += sx; }
                if (e2 <= dx) { err += dx; y0 += sy; }
            }
        }

        private static string SideDisplayName(int side, int sideCount, int index)
        {
            if (sideCount == 2) return index == 0 ? "我方（含队友）" : "敌方";
            return GameSettings.SideNames[Mathf.Clamp(side, 0, 2)] + (index == 0 ? "（含队友）" : "");
        }

        private static Color SideColor(int side)
        {
            return side == 0 ? UiTheme.TeamPlayer
                : side == 1 ? UiTheme.TeamFoe : UiTheme.TeamFoe2;
        }

        /// <summary>曲线和图例用的队伍色：深色战报向白提亮，浅色战报向墨压深。</summary>
        private static Color CurveLineColor(int side)
        {
            return LightPalette
                ? Color.Lerp(SideColor(side), UiTheme.Ink, 0.15f)
                : Color.Lerp(SideColor(side), Color.white, 0.35f);
        }

        private static float SideScore(World world, int alliance)
        {
            return Sum(world, world.UnitsKilled, alliance) * 10f
                   + Sum(world, world.BuildingsRazed, alliance) * 80f
                   + SumF(world, world.Gathered, alliance) * 0.05f
                   + Sum(world, world.UnitsTrained, alliance) * 2f
                   - Sum(world, world.UnitsLost, alliance) * 6f
                   + AliveUnits(world, alliance) * 3f;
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
            prt.sizeDelta = new Vector2(1320f, 800f);

            var pimg = panel.GetComponent<Image>();
            UiTheme.Card(pimg, 0.99f);   // 纸卡片：圆角 + 纸色 + 深褐描边（模态窗体近乎不透明）
            pimg.color = DarkBg;
            var pOutline = pimg.GetComponent<Outline>();
            if (pOutline != null) pOutline.effectColor = CardOutline;
            pimg.raycastTarget = true;

            // 顶部色条：胜/负/平一眼定位；比整块变色克制。
            var accent = new GameObject("AccentBar", typeof(RectTransform), typeof(Image));
            accent.transform.SetParent(panel.transform, false);
            var art = (RectTransform)accent.transform;
            art.anchorMin = new Vector2(0.5f, 0.5f);
            art.anchorMax = new Vector2(0.5f, 0.5f);
            art.pivot = new Vector2(0.5f, 0.5f);
            art.anchoredPosition = new Vector2(0f, 390f);
            art.sizeDelta = new Vector2(1260f, 6f);
            _accentBar = accent.GetComponent<Image>();
            _accentBar.color = GoldText;
            _accentBar.raycastTarget = false;

            // 结果徽章：圆形光晕 + 内圆 + 胜/败/和字，给结算页一个明确的视觉中心。
            var discGo = new GameObject("ResultDisc", typeof(RectTransform), typeof(Image));
            discGo.transform.SetParent(panel.transform, false);
            var drt = (RectTransform)discGo.transform;
            drt.anchorMin = new Vector2(0.5f, 0.5f);
            drt.anchorMax = new Vector2(0.5f, 0.5f);
            drt.pivot = new Vector2(0.5f, 0.5f);
            drt.anchoredPosition = new Vector2(-575f, 326f);
            drt.sizeDelta = new Vector2(112f, 112f);
            _emblemDisc = discGo.GetComponent<Image>();
            _emblemDisc.sprite = UiIcons.Disc;
            _emblemDisc.color = GoldText;
            _emblemDisc.raycastTarget = false;

            var innerGo = new GameObject("ResultDiscInner", typeof(RectTransform), typeof(Image));
            innerGo.transform.SetParent(panel.transform, false);
            var irt = (RectTransform)innerGo.transform;
            irt.anchorMin = new Vector2(0.5f, 0.5f);
            irt.anchorMax = new Vector2(0.5f, 0.5f);
            irt.pivot = new Vector2(0.5f, 0.5f);
            irt.anchoredPosition = new Vector2(-575f, 326f);
            irt.sizeDelta = new Vector2(94f, 94f);
            var inner = innerGo.GetComponent<Image>();
            inner.sprite = UiIcons.Disc;
            inner.color = DarkBg;
            inner.raycastTarget = false;

            _emblemText = MakeText(panel.transform, "胜", 46, new Vector2(-575f, 326f),
                new Vector2(100f, 64f));
            _emblemText.fontStyle = FontStyles.Bold;

            _title = MakeText(panel.transform, "胜  利", 58, new Vector2(-305f, 332f), new Vector2(430f, 70f));
            _title.gameObject.name = "ResultTitle";
            _title.fontStyle = FontStyles.Bold;
            _title.alignment = TextAlignmentOptions.MidlineLeft;

            // 失败时才显示的“兵败如山倒”小徽章：不做在底部提示里，改为贴在“败”字旁。
            var sloganGo = new GameObject("DefeatSlogan", typeof(RectTransform), typeof(Image));
            sloganGo.transform.SetParent(panel.transform, false);
            var srt = (RectTransform)sloganGo.transform;
            srt.anchorMin = new Vector2(0.5f, 0.5f);
            srt.anchorMax = new Vector2(0.5f, 0.5f);
            srt.pivot = new Vector2(0.5f, 0.5f);
            srt.anchoredPosition = new Vector2(-180f, 330f);
            srt.sizeDelta = new Vector2(198f, 46f);
            var simg = sloganGo.GetComponent<Image>();
            simg.sprite = HudUI.RoundedSprite;
            simg.type = Image.Type.Sliced;
            simg.color = DarkCard;
            simg.raycastTarget = false;
            _defeatSloganGo = sloganGo;

            var sbg = new GameObject("Bar", typeof(RectTransform), typeof(Image));
            sbg.transform.SetParent(sloganGo.transform, false);
            var sbrt = (RectTransform)sbg.transform;
            sbrt.anchorMin = new Vector2(0f, 0.5f);
            sbrt.anchorMax = new Vector2(0f, 0.5f);
            sbrt.pivot = new Vector2(0f, 0.5f);
            sbrt.anchoredPosition = new Vector2(12f, 0f);
            sbrt.sizeDelta = new Vector2(5f, 30f);
            var sbimg = sbg.GetComponent<Image>();
            sbimg.color = LoseColor;
            sbimg.raycastTarget = false;

            _defeatSlogan = MakeText(sloganGo.transform, "兵败如山倒", UiTheme.FontSubheading,
                new Vector2(0f, 0f), new Vector2(160f, 32f));
            _defeatSlogan.fontStyle = FontStyles.Bold;
            _defeatSlogan.color = LoseColor;
            _defeatSlogan.alignment = TextAlignmentOptions.Center;
            _defeatSloganGo.SetActive(false);

            _subtitle = MakeText(panel.transform, "", 17, new Vector2(-305f, 270f), new Vector2(430f, 26f));
            _subtitle.color = MutedText;
            _subtitle.alignment = TextAlignmentOptions.MidlineLeft;

            // 右上角：本局最佳阵营卡。结果之外给一个视觉焦点。
            var mvpGo = new GameObject("MvpCard", typeof(RectTransform), typeof(Image));
            mvpGo.transform.SetParent(panel.transform, false);
            var mrt = (RectTransform)mvpGo.transform;
            mrt.anchorMin = new Vector2(0.5f, 0.5f);
            mrt.anchorMax = new Vector2(0.5f, 0.5f);
            mrt.pivot = new Vector2(0.5f, 0.5f);
            mrt.anchoredPosition = new Vector2(380f, 322f);
            mrt.sizeDelta = new Vector2(500f, 128f);
            _mvpCard = mvpGo.GetComponent<Image>();
            _mvpCard.sprite = HudUI.RoundedSprite;
            _mvpCard.type = Image.Type.Sliced;
            _mvpCard.color = DarkCard;
            _mvpCard.raycastTarget = false;

            var mvpBarGo = new GameObject("MvpBar", typeof(RectTransform), typeof(Image));
            mvpBarGo.transform.SetParent(mvpGo.transform, false);
            var mbrt = (RectTransform)mvpBarGo.transform;
            mbrt.anchorMin = new Vector2(0f, 0.5f);
            mbrt.anchorMax = new Vector2(0f, 0.5f);
            mbrt.pivot = new Vector2(0f, 0.5f);
            mbrt.anchoredPosition = new Vector2(14f, 0f);
            mbrt.sizeDelta = new Vector2(7f, 92f);
            _mvpBar = mvpBarGo.GetComponent<Image>();
            _mvpBar.color = GoldText;
            _mvpBar.raycastTarget = false;

            var mvpLabel = MakeText(panel.transform, "本局最佳", 15, new Vector2(380f, 366f),
                new Vector2(460f, 22f));
            mvpLabel.color = MutedText;
            _mvpName = MakeText(panel.transform, "—", UiTheme.FontDisplay, new Vector2(380f, 340f),
                new Vector2(460f, 38f));
            _mvpName.fontStyle = FontStyles.Bold;
            _mvpScore = MakeText(panel.transform, "", UiTheme.FontBody, new Vector2(380f, 310f),
                new Vector2(460f, 24f));
            _mvpScore.color = MutedText;
            _mvpDetail = MakeText(panel.transform, "", 15, new Vector2(380f, 282f),
                new Vector2(460f, 22f));
            _mvpDetail.color = MutedText;

            var headerRule = new GameObject("HeaderRule", typeof(RectTransform), typeof(Image));
            headerRule.transform.SetParent(panel.transform, false);
            var hrr = (RectTransform)headerRule.transform;
            hrr.anchorMin = new Vector2(0.5f, 0.5f);
            hrr.anchorMax = new Vector2(0.5f, 0.5f);
            hrr.pivot = new Vector2(0.5f, 0.5f);
            hrr.anchoredPosition = new Vector2(0f, 236f);
            hrr.sizeDelta = new Vector2(1240f, 1f);
            headerRule.GetComponent<Image>().color = DarkLine;
            headerRule.GetComponent<Image>().raycastTarget = false;

            // 我方四项摘要 KPI
            var kpiTitle = MakeText(panel.transform, "我方数据", 15, new Vector2(-545f, 214f),
                new Vector2(200f, 22f));
            kpiTitle.alignment = TextAlignmentOptions.MidlineLeft;
            kpiTitle.color = MutedText;
            string[] kpiNames = { "击杀", "损失", "拆建筑", "采回资源" };
            for (int i = 0; i < 4; i++)
            {
                float x = -554f + i * 148f;
                var cardGo = new GameObject("Kpi" + i, typeof(RectTransform), typeof(Image));
                cardGo.transform.SetParent(panel.transform, false);
                var crt = (RectTransform)cardGo.transform;
                crt.anchorMin = new Vector2(0.5f, 0.5f);
                crt.anchorMax = new Vector2(0.5f, 0.5f);
                crt.pivot = new Vector2(0.5f, 0.5f);
                crt.anchoredPosition = new Vector2(x, 160f);
                crt.sizeDelta = new Vector2(132f, 82f);
                var cimg = cardGo.GetComponent<Image>();
                cimg.sprite = HudUI.RoundedSprite;
                cimg.type = Image.Type.Sliced;
                cimg.color = DarkCard;
                cimg.raycastTarget = false;

                var name = MakeText(panel.transform, kpiNames[i], 15, new Vector2(x, 182f),
                    new Vector2(120f, 22f));
                name.color = MutedText;
                _kpiValues[i] = MakeText(panel.transform, "0", UiTheme.FontHeading, new Vector2(x, 152f),
                    new Vector2(120f, 38f));
                _kpiValues[i].fontStyle = FontStyles.Bold;
                _kpiValues[i].color = LightText;
            }

            // 战局曲线：用真实历史采样画累计击杀，结算页不再只有表格。
            var chartCard = new GameObject("KillCurveCard", typeof(RectTransform), typeof(Image));
            chartCard.transform.SetParent(panel.transform, false);
            var chartRt = (RectTransform)chartCard.transform;
            chartRt.anchorMin = new Vector2(0.5f, 0.5f);
            chartRt.anchorMax = new Vector2(0.5f, 0.5f);
            chartRt.pivot = new Vector2(0.5f, 0.5f);
            chartRt.anchoredPosition = new Vector2(320f, 160f);
            chartRt.sizeDelta = new Vector2(560f, 82f);
            var chartImg = chartCard.GetComponent<Image>();
            chartImg.sprite = HudUI.RoundedSprite;
            chartImg.type = Image.Type.Sliced;
            chartImg.color = DarkCard;
            chartImg.raycastTarget = false;

            var chartTitle = MakeText(panel.transform, "累计击杀曲线", 15, new Vector2(160f, 190f),
                new Vector2(200f, 22f));
            chartTitle.alignment = TextAlignmentOptions.MidlineLeft;
            chartTitle.color = MutedText;
            _curveLegend = MakeText(panel.transform, "", 15, new Vector2(445f, 190f),
                new Vector2(270f, 22f));
            _curveLegend.alignment = TextAlignmentOptions.MidlineRight;
            _curveLegend.color = MutedText;

            var curveGo = new GameObject("KillCurve", typeof(RectTransform), typeof(RawImage));
            curveGo.transform.SetParent(panel.transform, false);
            var curveRt = (RectTransform)curveGo.transform;
            curveRt.anchorMin = new Vector2(0.5f, 0.5f);
            curveRt.anchorMax = new Vector2(0.5f, 0.5f);
            curveRt.pivot = new Vector2(0.5f, 0.5f);
            curveRt.anchoredPosition = new Vector2(320f, 148f);
            curveRt.sizeDelta = new Vector2(536f, 54f);
            _curveImage = curveGo.GetComponent<RawImage>();
            _curveImage.raycastTarget = false;
            _curveImage.color = Color.white;
            _curveTexture = new Texture2D(CurveW, CurveH, TextureFormat.RGBA32, false, true)
            {
                name = "EndPanelKillCurve",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            _curvePixels = new Color32[CurveW * CurveH];
            _curveTexture.SetPixels32(_curvePixels);
            _curveTexture.Apply(false, false);
            _curveImage.texture = _curveTexture;

            // 详细对比表：表头底、行底、行名和数值。列位置在 Show 里按 2/3 方动态居中。
            var tableTitle = MakeText(panel.transform, "详细对比", 15, new Vector2(-545f, 92f),
                new Vector2(200f, 22f));
            tableTitle.alignment = TextAlignmentOptions.MidlineLeft;
            tableTitle.color = MutedText;

            var headBand = new GameObject("TableHeadBand", typeof(RectTransform), typeof(Image));
            headBand.transform.SetParent(panel.transform, false);
            var hbrt = (RectTransform)headBand.transform;
            hbrt.anchorMin = new Vector2(0.5f, 0.5f);
            hbrt.anchorMax = new Vector2(0.5f, 0.5f);
            hbrt.pivot = new Vector2(0.5f, 0.5f);
            hbrt.anchoredPosition = new Vector2(0f, 64f);
            hbrt.sizeDelta = new Vector2(1240f, 32f);
            headBand.GetComponent<Image>().color = ResultHeadBand;
            headBand.GetComponent<Image>().raycastTarget = false;

            for (int i = 0; i < RowNames.Length; i++)
            {
                var band = new GameObject("RowBand" + i, typeof(RectTransform), typeof(Image));
                band.transform.SetParent(panel.transform, false);
                var brt = (RectTransform)band.transform;
                brt.anchorMin = new Vector2(0.5f, 0.5f);
                brt.anchorMax = new Vector2(0.5f, 0.5f);
                brt.pivot = new Vector2(0.5f, 0.5f);
                brt.anchoredPosition = new Vector2(0f, 32f - i * 34f);
                brt.sizeDelta = new Vector2(1240f, 30f);
                var bimg = band.GetComponent<Image>();
                bimg.color = i % 2 == 0 ? ResultRowEven : ResultRowOdd;
                bimg.raycastTarget = false;
            }

            float[] colX = { -100f, 220f, 0f };
            for (int j = 0; j < 3; j++)
            {
                _values[j] = new TextMeshProUGUI[RowNames.Length];
                _sideNames[j] = MakeText(panel.transform, "", UiTheme.FontSubheading,
                    new Vector2(colX[j], 64f), new Vector2(200f, 28f));
                _sideNames[j].gameObject.name = "SideName" + j;
            }

            for (int i = 0; i < RowNames.Length; i++)
            {
                float y = 32f - i * 34f;
                var name = MakeText(panel.transform, RowNames[i], 15, new Vector2(-520f, y),
                    new Vector2(220f, 24f));
                _rowNames[i] = name;
                name.alignment = TextAlignmentOptions.MidlineLeft;
                name.color = MutedText;

                for (int j = 0; j < 3; j++)
                {
                    _values[j][i] = MakeText(panel.transform, "0", UiTheme.FontSubheading,
                        new Vector2(colX[j], y), new Vector2(160f, 28f));
                    _values[j][i].fontStyle = FontStyles.Bold;
                    _values[j][i].color = LightText;
                }
            }

            _resultHint = MakeText(panel.transform, "", UiTheme.FontBody, new Vector2(0f, -252f), new Vector2(780f, 24f));
            _resultHint.gameObject.name = "ResultHint";
            _resultHint.color = MutedText;

            // 四个按钮等宽 180、间距 20；主操作最亮，返回菜单/退出更沉
            // 底色只用纸色深浅分主次（主操作最亮、破坏性操作最沉），字统一深墨
            _watchBtn = MakeButton(panel.transform, "再看一遍", new Vector2(-285f, -320f), new Vector2(180f, 52f),
                DarkCard, UiTheme.FontBody, () =>
                {
                    Hide();
                    if (OnWatchReplay != null && _lastReplayPath != null) OnWatchReplay(_lastReplayPath);
                });

            MakeButton(panel.transform, "再来一局", new Vector2(-95f, -320f), new Vector2(180f, 52f),
                PrimaryButton, UiTheme.FontBody, () =>
                {
                    Hide();
                    if (OnRestart != null) OnRestart();
                });

            MakeButton(panel.transform, "返回主菜单", new Vector2(95f, -320f), new Vector2(180f, 52f),
                DarkCard, UiTheme.FontBody, () =>
                {
                    Hide();
                    if (OnMainMenu != null) OnMainMenu();
                });

            MakeButton(panel.transform, "退出", new Vector2(285f, -320f), new Vector2(180f, 52f),
                ResultQuit, UiTheme.FontBody, () =>
                {
                    if (OnQuit != null) OnQuit();
                });

            // 触摸端：结算窗体 1320×800 放大到 2 倍后放进全屏滚动区；
            // 结算没有“关闭”语义（那会绕过主菜单），所以不加右上角返回，靠底部的再来一局/主菜单/退出。
            if (DeviceInput.IsTouch)
                _touchView = TouchPanelView.Wrap(_canvasGo.transform, (RectTransform)panel.transform,
                    TouchPanelView.EndZoom, null, "返回", false);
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
            sh.effectColor = TextShadow;   // 深色战报用干净黑影；浅色战报用暖色软影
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
            float lum = color.r * 0.2126f + color.g * 0.7152f + color.b * 0.0722f;
            t.color = lum > 0.55f ? ResultInk : LightText;
            t.raycastTarget = false;

            return go;
        }
    }
}
