using System;
using IronCrown.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IronCrown.Game
{
    /// <summary>
    /// 新手教程：在一局真正能打的 1v1 里，按步教五件事（选兵 → 采金 → 造房 → 出兵 → 进攻）。
    ///
    /// 为什么不做"独立教学关"：这游戏只有一套规则，独立关卡要另写一套关卡数据、
    /// 另调一套 AI，还得再维护一条不进正式对局的代码路径。用真对局当教程，
    /// 教完直接接着玩，一步不用切。
    ///
    /// 不锁操作：玩家想提前造兵营也不会被拦住，步骤只做"该干什么"的提示，
    /// 条件满足就自动进下一步 —— 教程挡路比没教程更烦人。
    /// </summary>
    public sealed class Tutorial : MonoBehaviour
    {
        private GameObject _canvasGo;
        private TextMeshProUGUI _stepText, _hintText;
        private World _world;
        private SelectionSystem _selection;
        private RectTransform _root;
        private Image _ring;
        private Texture2D _ringTex;

        private int _step;
        private float _delay;
        private bool _done;

        /// <summary>走完全部步骤。</summary>
        public Action OnFinish;
        /// <summary>玩家点了「跳过」。</summary>
        public Action OnSkip;

        /// <summary>步骤数 / 第几步的标题：给无窗口自检用（验证"快捷键一览"这一步真的在）。</summary>
        public static int StepCount { get { return _steps.Length; } }
        public static string TitleOf(int index)
        {
            return index >= 0 && index < _steps.Length ? _steps[index].Title : "";
        }

        public bool IsOpen { get; private set; }

        private sealed class Step
        {
            public string Title;
            public string Hint;
            public Func<World, bool> Done;

            /// <summary>
            /// 这一步至少要有多少资源（0 = 不管）。不够就补到够 —— 见 <see cref="EnsureSupply"/>。
            /// 房屋 50 木、农场 60 木、兵营 150 木，开局只有 200 木：按字面走是**卡死**的。
            /// </summary>
            public int NeedGold, NeedWood, NeedFood;
        }

        private static readonly Step[] _steps =
        {
            new Step
            {
                Title = "先选一个农民",
                Hint = "左键点自己人（脚下有绿圈）；按 R 选中全部军队。",
                Done = null,   // 选择状态不在 World 里，单独判
            },
            new Step
            {
                Title = "派农民干活",
                Hint = "开局 5 个农民：4 个采金、1 个砍树（右键点矿/树）。",
                Done = w => AnyPeasantGathering(w),
            },
            new Step
            {
                Title = "造一座房屋",
                Hint = "选农民 → 底部「房屋」→ 点空地。人口上限靠它涨。",
                Done = w => w.CountBuildings(Team.Player, BuildingType.House) >= 1,
                NeedWood = 60,
            },
            new Step
            {
                Title = "造一座农场",
                Hint = "食物只来自农场里的农民：建好后再派 2 个农民进去。",
                Done = w => w.CountBuildings(Team.Player, BuildingType.Farm) >= 1,
                NeedWood = 70,
            },
            new Step
            {
                Title = "造兵营",
                Hint = "兵营 150 木；建好后点它，底部会出四个兵种。",
                Done = w => w.CountBuildings(Team.Player, BuildingType.Barracks) >= 1,
                NeedWood = 160,
            },
            new Step
            {
                Title = "出第一个兵",
                Hint = "点兵营 → 底部「步兵」。兵要金也要食物。",
                Done = w => CountMilitary(w, Team.Player) >= 1,
                NeedGold = 60, NeedFood = 40,
            },
            new Step
            {
                Title = "凑到 4 个兵",
                Hint = "兵少别出门：4 个兵之前，一波就能把你家拆了。",
                Done = w => CountMilitary(w, Team.Player) >= 4,
            },
            new Step
            {
                Title = "认一下兵种克制",
                Hint = "长枪克骑兵、弓兵克步兵；骑兵 2 人口换机动。",
                Done = w => CountMilitary(w, Team.Player) >= 6,
            },
            new Step
            {
                Title = "全军进攻",
                Hint = "选中部队按 G，或右键点敌方主城。",
                Done = w => AnyUnitFarFromHome(w, 40f),
            },
            new Step
            {
                Title = "看看迷雾外面",
                Hint = "没探索的地方是黑的：派个兵绕一圈，小地图会亮。",
                Done = w => ExploredShare(w) > 0.25f,
            },
            new Step
            {
                Title = "升一级",
                Hint = "选中主城/兵营点「升级」；兵种升级在兵营里买。",
                Done = w => AnyUpgrade(w),
            },
            new Step
            {
                Title = "快捷键一览",
                Hint = "视角：Q/E 转 45° · 滚轮 缩放到光标 · [ ] 俯角 · Home 回正\n"
                     + "指挥：R 全军 · T 屏幕内军队 · G 全军进攻 · 1-9 编队 · Esc 取消 · P 暂停 · F3 AI · F4 参数",
                // 纯展示的一步：看够 20 秒自动过，不要求玩家做任何操作
                Done = w => s_stepShownAt > 0f && w.Time > s_stepShownAt + 20f,
            },
            new Step
            {
                Title = "推过去，拆掉他的主城",
                Hint = "打掉敌方主城就赢；箭塔会还手，先拆兵营。",
                Done = w => NearFoeCastle(w),
            },
        };

        public void Init(Font font)
        {
            Build(font);
            _canvasGo.SetActive(false);
        }

        private static bool AnyPeasantGathering(World w)
        {
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != Team.Player || u.Type != UnitType.Peasant) continue;
                if (u.State != UnitState.Gathering) continue;
                if (w.GetEntity(u.TargetId) is ResNode) return true;
            }
            return false;
        }

        /// <summary>有作战单位离开自家主城超过 <paramref name="dist"/> 米（教程"出门"那一步用）。</summary>
        private static bool AnyUnitFarFromHome(World w, float dist)
        {
            var home = w.NearestCastle(Team.Player, 0f, 0f);
            if (home == null) return false;
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != Team.Player || !u.IsMilitary) continue;
                if (u.DistTo(home.X, home.Z) > dist) return true;
            }
            return false;
        }

        /// <summary>已探索格子占全图的比例（教程"看看迷雾外面"那一步用）。</summary>
        private static float ExploredShare(World w)
        {
            int size = w.Map.Size;
            int total = size * size;
            if (total <= 0) return 0f;

            int seen = 0;
            for (int i = 0; i < w.ExploredCells.Length; i++) if (w.ExploredCells[i]) seen++;
            return seen / (float)total;
        }

        /// <summary>玩家升过任何一级（兵种或建筑）——教程"升一级"那一步用。</summary>
        private static bool AnyUpgrade(World w)
        {
            var p = w.Players[(int)Team.Player];
            for (int i = 0; i < p.UnitLevel.Length; i++) if (p.UnitLevel[i] > 0) return true;

            for (int i = 0; i < w.Buildings.Count; i++)
            {
                var b = w.Buildings[i];
                if (b.Alive && b.Team == Team.Player && b.Level > 1) return true;
            }
            return false;
        }

        private static int CountMilitary(World w, Team team)
        {
            int n = 0;
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (u.Alive && u.Team == team && u.IsMilitary) n++;
            }
            return n;
        }

        /// <summary>有部队摸到敌方主城 25 米内（不用真拆掉，教程不要求打赢）。</summary>
        private static bool NearFoeCastle(World w)
        {
            Building castle = null;
            for (int i = 0; i < w.Buildings.Count; i++)
            {
                var b = w.Buildings[i];
                if (!b.Alive || b.Type != BuildingType.Castle) continue;
                if (w.IsFoe(Team.Player, b.Team)) { castle = b; break; }
            }
            if (castle == null) return w.GameOver;

            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != Team.Player || !u.IsMilitary) continue;
                if (u.DistTo(castle) < 25f) return true;
            }
            return false;
        }

        public void Begin(World world, SelectionSystem selection)
        {
            _world = world;
            _selection = selection;
            _step = 0;
            _delay = 0.6f;
            _done = false;
            IsOpen = true;
            if (_canvasGo != null)
            {
                _canvasGo.SetActive(true);
                _canvasGo.transform.SetAsLastSibling();
            }
            Refresh();
            ApplyAiGrace();   // 立刻按住 AI，别等第一帧
        }

        public void Close()
        {
            if (IsOpen) ReleaseAi();
            IsOpen = false;
            _world = null;
            if (_canvasGo != null) _canvasGo.SetActive(false);
        }

        private void Update()
        {
            if (!IsOpen || _world == null) return;

            // 高亮圈：每帧跟着当前步骤的目标走（镜头动了也要跟住）
            UpdateRing();

            // 玩家在中途输了/赢了：教程就地结束（不然提示会指着已经被拆掉的东西）
            if (_world.GameOver) { Finish(); return; }

            // 新手期按住 AI：新玩家还在第 3 步，AI 的 8 个兵已经打到门口了（2026-12-11 反馈）。
            // 到"全军进攻"那一步就把手松开 —— 教程得教人打仗，不能教人打木桩。
            ApplyAiGrace();

            if (_delay > 0f) { _delay -= Time.unscaledDeltaTime; return; }

            if (!StepDone(_step)) return;

            _step++;
            _delay = 1.0f;   // 让玩家看清"这一步完成了"，别一闪而过
            if (_step >= _steps.Length) { Finish(); return; }
            Refresh();
        }

        private bool StepDone(int index)
        {
            if (index < 0 || index >= _steps.Length) return false;
            if (index == 0) return _selection != null && _selection.SelectedCount > 0;
            return _steps[index].Done != null && _steps[index].Done(_world);
        }

        /// <summary>
        /// 教程前期：敌方 AI 只守不出（<see cref="SimpleAi.HoldAttacks"/>），到了"全军进攻"那一步放开。
        /// 每帧调一次：玩家可能跳步（教程不锁操作），所以不能只在切入点设。
        /// </summary>
        private void ApplyAiGrace()
        {
            if (_world == null) return;
            // “全军进攻”是第 9 步（_step == 8）；到这一步就要松开 AI，别让它多等一拍。
            bool hold = _step < 8;
            for (int i = 0; i < _world.Ais.Count; i++)
            {
                var ai = _world.Ais[i];
                if (ai == null) continue;
                if (ai.Team == Team.Player || _world.IsAlly(Team.Player, ai.Team)) continue;
                ai.HoldAttacks = hold;
            }
        }

        /// <summary>教程结束时把手松开：别让"新手保护"漏到下一局。</summary>
        private void ReleaseAi()
        {
            if (_world == null) return;
            for (int i = 0; i < _world.Ais.Count; i++)
                if (_world.Ais[i] != null) _world.Ais[i].HoldAttacks = false;
        }

        private void Finish()
        {
            if (_done) return;
            _done = true;
            ReleaseAi();
            Close();
            if (OnFinish != null) OnFinish();
        }

        /// <summary>
        /// 「跳过这步」：只把当前这一步标记为看过，接着走下一步（2026-12-13 玩家反馈：
        /// 以前这个按钮直接 Close + OnSkip，等于"跳过整段教程"，和它写的位置对不上）。
        /// 最后一步点它 = 教程结束。
        /// </summary>
        public void SkipStep()
        {
            if (!IsOpen || _world == null || _done) return;
            _step++;
            _delay = 0.2f;          // 不闪，但也别让人等 1 秒
            if (_step >= _steps.Length) { Finish(); return; }
            Refresh();
            ApplyAiGrace();
        }

        private void Refresh()
        {
            if (_stepText == null) return;
            if (_step < 0 || _step >= _steps.Length) return;

            EnsureSupply(_step);

            if (_shownStep != _step)
            {
                _shownStep = _step;
                s_stepShownAt = _world != null ? _world.Time : 0f;
            }

            _stepText.text = "第 " + (_step + 1) + " / " + _steps.Length + " 步　" + _steps[_step].Title;
            _hintText.text = _steps[_step].Hint + _supplyNote;
            UpdateRing();
        }

        /// <summary>上一次补给已经补到第几步（同一关只补一次，别每帧加资源）。</summary>
        private int _suppliedStep = -1;
        private string _supplyNote = "";

        /// <summary>当前这一步是什么时候开始显示的（"看 20 秒就过"的步骤要用）。</summary>
        private int _shownStep = -1;
        /// <summary>静态：步骤表是字段初始化器，里面的 lambda 不能捕获实例成员。</summary>
        private static float s_stepShownAt;

        /// <summary>
        /// 教程补给：每进入一步，把资源补到"这一步的花费 + 一份厚垫"（2026-12-13 玩家要求：
        /// 补给要大方，别让新手在教程里因为差几十木/石卡住）。
        ///
        /// 以前只补差额、而且没有石头 —— 玩家造完兵营就剩几十石，箭塔/城墙根本起不来。
        /// 现在四样都在垫：金 300 / 木 400 / 食 300 / 石 300，**只补到目标值，不多给**，
        /// 所以不会因为反复进出同一步而无限刷资源（`_suppliedStep` 保证一步只补一次）。
        /// </summary>
        private const int SupplyCushionGold = 300;
        private const int SupplyCushionWood = 400;
        private const int SupplyCushionFood = 300;
        private const int SupplyCushionStone = 300;

        private void EnsureSupply(int step)
        {
            if (step < 0 || step >= _steps.Length) return;
            if (_suppliedStep == step) return;
            _suppliedStep = step;

            var s = _steps[step];
            var p = _world.Players[(int)Team.Player];

            int tg = s.NeedGold + SupplyCushionGold;
            int tw = s.NeedWood + SupplyCushionWood;
            int tf = s.NeedFood + SupplyCushionFood;
            int ts = SupplyCushionStone;

            int dg = Math.Max(0, tg - p.Gold);
            int dw = Math.Max(0, tw - p.Wood);
            int df = Math.Max(0, tf - p.Food);
            int ds = Math.Max(0, ts - p.Stone);
            if (dg + dw + df + ds == 0) return;

            p.Gold += dg;
            p.Wood += dw;
            p.Food += df;
            p.Stone += ds;

            var sb = new System.Text.StringBuilder("　教程补给：");
            if (dg > 0) sb.Append("金 +").Append(dg).Append(' ');
            if (dw > 0) sb.Append("木 +").Append(dw).Append(' ');
            if (df > 0) sb.Append("食 +").Append(df).Append(' ');
            if (ds > 0) sb.Append("石 +").Append(ds);
            _supplyNote = sb.ToString().TrimEnd();
        }

        // ---------------- 高亮 ----------------

        /// <summary>
        /// 当前步骤该看哪里：一块地 / 一栋楼 / 一个矿。返回 null 就不画圈。
        /// 教程不锁操作，所以"指给你看"比"拦住你"更重要 —— 玩家不知道往哪点才是真障碍。
        /// </summary>
        private bool StepTarget(out float wx, out float wz)
        {
            wx = 0f; wz = 0f;
            if (_world == null) return false;

            var castle = _world.NearestCastle(Team.Player, 0f, 0f);

            switch (_step)
            {
                case 1:   // 采金：离自己主城最近的金矿
                    {
                        if (castle == null) return false;
                        ResNode best = null;
                        float bestD = float.MaxValue;
                        for (int i = 0; i < _world.Nodes.Count; i++)
                        {
                            var n = _world.Nodes[i];
                            if (!n.Alive || n.Kind != ResType.Gold) continue;
                            float d = n.DistTo(castle);
                            if (d >= bestD) continue;
                            bestD = d;
                            best = n;
                        }
                        if (best == null) return false;
                        wx = best.X; wz = best.Z;
                        return true;
                    }

                case 5:   // 出第一个兵 / 凑兵：自己的兵营（还没造就先指主城）
                case 6:
                case 7:
                    {
                        Building barracks = _world.NearestBuilding(Team.Player, BuildingType.Barracks, 0f, 0f);
                        var b = barracks != null ? barracks : castle;
                        if (b == null) return false;
                        wx = b.X; wz = b.Z;
                        return true;
                    }

                case 8:   // 全军进攻 / 最后一步：敌方主城
                case 11:
                    {
                        for (int i = 0; i < _world.Buildings.Count; i++)
                        {
                            var b = _world.Buildings[i];
                            if (!b.Alive || b.Type != BuildingType.Castle) continue;
                            if (!_world.IsFoe(Team.Player, b.Team)) continue;
                            wx = b.X; wz = b.Z;
                            return true;
                        }
                        return false;
                    }

                default:  // 选农民 / 造房屋：自己的主城
                    {
                        if (castle == null) return false;
                        wx = castle.X; wz = castle.Z;
                        return true;
                    }
            }
        }

        private void UpdateRing()
        {
            if (_ring == null) return;

            float wx, wz;
            var cam = Camera.main;
            if (!IsOpen || cam == null || !StepTarget(out wx, out wz))
            {
                if (_ring.gameObject.activeSelf) _ring.gameObject.SetActive(false);
                return;
            }

            Vector3 sp = cam.WorldToScreenPoint(new Vector3(wx, 0.4f, wz));
            if (sp.z < 0f) { _ring.gameObject.SetActive(false); return; }

            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_root, sp, null, out local))
            {
                _ring.gameObject.SetActive(false);
                return;
            }

            if (!_ring.gameObject.activeSelf) _ring.gameObject.SetActive(true);

            // 呼吸感：大小 100→150、透明度 0.85→0.45
            float t = Mathf.PingPong(Time.unscaledTime * 1.5f, 1f);
            float size = 110f + 45f * t;
            _ring.rectTransform.sizeDelta = new Vector2(size, size);
            _ring.rectTransform.anchoredPosition = local;
            _ring.color = UiTheme.A(UiTheme.Gold, 0.85f - 0.35f * t);
        }

        /// <summary>画一个"圆环"贴图（代码生成，不依赖素材）。</summary>
        private static Texture2D MakeRingTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            float c = (size - 1) * 0.5f;
            float outer = size * 0.48f;
            float inner = size * 0.36f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - c;
                    float dy = y - c;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01((outer - r) / 2.5f) * Mathf.Clamp01((r - inner) / 2.5f);
                    tex.SetPixel(x, y, UiTheme.A(Color.white, a));
                }
            }
            tex.Apply();
            return tex;
        }

        // ---------------- 界面 ----------------

        private void Build(Font font)
        {
            _canvasGo = new GameObject("TutorialCanvas", typeof(RectTransform));
            _canvasGo.transform.SetParent(transform, false);

            var canvas = _canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 130;   // 压住 HUD(10)；教程只在对局中显示，启动页早就关了

            var scaler = _canvasGo.AddComponent<CanvasScaler>();
            HudUI.ConfigureScaler(scaler);
            _canvasGo.AddComponent<GraphicRaycaster>();

            var root = _canvasGo.GetComponent<RectTransform>();
            _root = root;

            // 高亮圈：贴图用代码生成（不依赖任何素材），一个圆环
            _ringTex = MakeRingTexture(64);
            var ringGo = new GameObject("Ring", typeof(RectTransform), typeof(Image));
            ringGo.transform.SetParent(root, false);
            _ring = ringGo.GetComponent<Image>();
            _ring.sprite = Sprite.Create(_ringTex, new Rect(0f, 0f, _ringTex.width, _ringTex.height),
                new Vector2(0.5f, 0.5f));
            _ring.raycastTarget = false;
            _ring.rectTransform.sizeDelta = new Vector2(120f, 120f);
            ringGo.SetActive(false);

            // 顶部居中、缩在顶栏下面：不挡命令条、不挡小地图
            var panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(root, false);
            var prt = panel.GetComponent<RectTransform>();
            prt.anchorMin = new Vector2(0.5f, 1f);
            prt.anchorMax = new Vector2(0.5f, 1f);
            prt.pivot = new Vector2(0.5f, 1f);
            prt.anchoredPosition = new Vector2(0f, -100f);
            // 2026-12-28：快捷键那步的提示实际需要约 932px；原 820 宽/760 文本框会溢出。
            // 加宽到 1000，提示框同时抬到 52 高（两行 17 号字）；步骤标题左移一点给「跳过」让位。
            prt.sizeDelta = new Vector2(1000f, 112f);

            var img = panel.GetComponent<Image>();
            img.sprite = HudUI.RoundedSprite;
            img.type = Image.Type.Sliced;
            img.color = UiTheme.PaperA(0.96f);   // 2026-12-12：教程条也是羊皮纸
            img.raycastTarget = false;

            _stepText = MakeText(panel.transform, "", UiTheme.FontHeading, new Vector2(-48f, 22f), new Vector2(880f, 34f));
            _stepText.fontStyle = FontStyles.Bold;
            _stepText.color = UiTheme.Ink;

            _hintText = MakeText(panel.transform, "", 17, new Vector2(-24f, -22f), new Vector2(950f, 52f));
            _hintText.color = UiTheme.InkSoft;

            // 「跳过这步」贴在右边，别挡住正文（2026-12-13：以前写「跳过」，点一下整段教程都没了）
            var skip = new GameObject("Btn.跳过", typeof(RectTransform), typeof(Image), typeof(Button));
            skip.transform.SetParent(panel.transform, false);
            var srt = skip.GetComponent<RectTransform>();
            srt.anchorMin = new Vector2(1f, 1f);
            srt.anchorMax = new Vector2(1f, 1f);
            srt.pivot = new Vector2(1f, 1f);
            srt.anchoredPosition = new Vector2(-10f, -10f);
            srt.sizeDelta = new Vector2(96f, 30f);

            var simg = skip.GetComponent<Image>();
            simg.sprite = HudUI.RoundedSprite;
            simg.type = Image.Type.Sliced;
            simg.color = UiTheme.PaperDeep;
            simg.raycastTarget = true;

            var btn = skip.GetComponent<Button>();
            btn.targetGraphic = simg;
            UiTheme.StyleButton(btn);
            btn.onClick.AddListener(SkipStep);

            var label = MakeText(skip.transform, "跳过这步", UiTheme.FontBody, Vector2.zero, new Vector2(96f, 30f));
            label.color = UiTheme.Ink;

            _canvasGo.SetActive(false);
        }

        private static TextMeshProUGUI MakeText(Transform parent, string content, int size, Vector2 pos, Vector2 sizeDelta)
        {
            var go = new GameObject("T", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(Shadow));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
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
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Overflow;

            var sh = go.GetComponent<Shadow>();
            UiTheme.StyleSoftTextShadow(sh);

            return t;
        }
    }
}
