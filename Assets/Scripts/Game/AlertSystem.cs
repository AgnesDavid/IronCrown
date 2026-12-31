using IronCrown.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IronCrown.Game
{
    /// <summary>
    /// 警报：己方建筑挨打时，屏幕四边泛红 + 顶部横幅（点一下跳过去）。
    ///
    /// 只读 <see cref="Entity.LastHurtAt"/> 这个时间戳，不订阅事件、不改任何模拟状态，
    /// 所以它怎么改都不会影响 <see cref="World"/> 的确定性。
    /// 小地图的红框读的是同一个时间戳和同一个 AlertWindow，两边不会出现"横幅说有、地图说没有"。
    /// </summary>
    public sealed class AlertSystem : MonoBehaviour
    {
        /// <summary>挨打后警报持续多少秒。小地图共用这个值。</summary>
        public const float AlertWindow = 5f;

        /// <summary>
        /// 部队的警报窗口，比建筑短得多。
        ///
        /// 建筑挨打要留 5 秒，让你有时间看是哪儿；但"部队正在交战"要是也留 5 秒，
        /// 对面那个兵已经死了，横幅还挂在那儿一两秒 —— 玩家会以为自己的兵还在打空气。
        /// 1.2 秒刚好盖住两次攻击之间的间隔（攻速 1.0~1.4 秒），又不拖尾。
        /// </summary>
        public const float UnitAlertWindow = 1.2f;

        /// <summary>新挨一下时的强闪衰减速度（每秒）。</summary>
        private const float FlashDecay = 2.0f;

        private World _world;

        /// <summary>玩家自己或队友（2v2/3v3）的建筑/单位挨打都要报。</summary>
        private bool Friendly(Team t)
        {
            return _world != null && _world.IsAlly(Team.Player, t);
        }
        private CameraRig _rig;
        private SfxManager _sfx;

        private Image _glow;
        private GameObject _banner;
        private Image _bannerBg;
        private TextMeshProUGUI _bannerText;
        private RectTransform _bannerRt;

        private float _pulse;
        private float _flash;
        private float _lastSeenHurt = -999f;
        private float _targetX;
        private float _targetZ;
        private bool _bannerShown;

        /// <summary>
        /// HUD 引用：横幅要跟着顶栏和状态行（含 FPS 调试行）的实际高度下移，
        /// 否则桌面端 FPS 那一行会被横幅正好盖住（2026-12-31 用户反馈）。
        /// </summary>
        public HudUI Hud;

        public void Init(World world, CameraRig rig, SfxManager sfx, Transform canvasRoot, Font font)
        {
            _world = world;
            _rig = rig;
            _sfx = sfx;

            BuildGlow(canvasRoot);
            BuildBanner(canvasRoot, font);
        }

        /// <summary>换局时重新绑定，别把上一局的"已看过的时间戳"带过来。</summary>
        public void Bind(World world)
        {
            if (world == null) return;
            _world = world;
            _lastSeenHurt = -999f;
            _flash = 0f;
        }

        // ---------------- 每帧 ----------------

        private void Update()
        {
            long perf = PerfAudit.Start();
            UpdateBody();
            PerfAudit.Add(PerfAudit.Alert, perf);
        }

        private void UpdateBody()
        {
            if (_world == null || _glow == null) return;

            float dt = Time.unscaledDeltaTime;
            _pulse += dt;
            _flash = Mathf.Max(0f, _flash - dt * FlashDecay);

            float now = _world.Time;
            Building worstB = null;
            Unit worstU = null;
            float worstBT = -999f, worstUT = -999f;
            int hurtBuildings = 0, hurtUnits = 0;
            bool castleHurt = false;

            for (int i = 0; i < _world.Buildings.Count; i++)
            {
                var b = _world.Buildings[i];
                if (!b.Alive || !Friendly(b.Team)) continue;
                if (now - b.LastHurtAt >= AlertWindow) continue;

                hurtBuildings++;
                if (b.Type == BuildingType.Castle) castleHurt = true;
                if (b.LastHurtAt > worstBT) { worstBT = b.LastHurtAt; worstB = b; }
            }

            for (int i = 0; i < _world.Units.Count; i++)
            {
                var u = _world.Units[i];
                if (!u.Alive || !Friendly(u.Team)) continue;
                if (now - u.LastHurtAt >= UnitAlertWindow) continue;

                hurtUnits++;
                if (u.LastHurtAt > worstUT) { worstUT = u.LastHurtAt; worstU = u; }
            }

            // 新的一下：闪一下 + 响一声（同一个时间戳只触发一次，
            // 否则持续挨打时会每帧放音，听起来就是噪音）
            float newest = Mathf.Max(worstBT, worstUT);
            if (newest > _lastSeenHurt + 0.001f)
            {
                _lastSeenHurt = newest;
                _flash = 1f;
                if (_sfx != null) _sfx.PlayAlert();
            }

            UpdateGlow(hurtBuildings, hurtUnits, castleHurt);
            UpdateBanner(hurtBuildings, hurtUnits, worstB, worstU);
        }

        private void UpdateGlow(int hurtBuildings, int hurtUnits, bool castleHurt)
        {
            bool any = hurtBuildings > 0 || hurtUnits > 0;

            float baseAlpha = 0f;
            if (any)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(_pulse * 5.5f);
                // 2026-12-13 玩家："交战之后画面时不时闪一下" —— 全屏红边呼吸太强，
                // 压到原来的约 1/3；主城挨打仍更明显，但不再整屏闪。
                baseAlpha = 0.035f + 0.03f * pulse;
                if (castleHurt) baseAlpha *= 1.3f;
            }

            float alpha = Mathf.Clamp01(baseAlpha + _flash * 0.18f);
            bool show = alpha > 0.005f;
            if (_glow.gameObject.activeSelf != show) _glow.gameObject.SetActive(show);
            if (!show) return;

            var c = UiTheme.A(UiTheme.Bad, alpha);
            if (_glow.color != c) _glow.color = c;
        }

        private void UpdateBanner(int hurtBuildings, int hurtUnits, Building worstB, Unit worstU)
        {
            // 横幅顶边 = 顶栏 + 状态行 + 6px 间距；调试行开关变化时这里每帧会跟着重算。
            if (_bannerRt != null)
            {
                float top = Hud != null ? Hud.AlertBannerTopY : -100f;
                if (Mathf.Abs(_bannerRt.anchoredPosition.y - top) > 0.01f)
                    _bannerRt.anchoredPosition = new Vector2(0f, top);
            }

            if (hurtBuildings == 0 && hurtUnits == 0)
            {
                if (_bannerShown) { _banner.SetActive(false); _bannerShown = false; }
                return;
            }

            string msg;
            if (worstB != null)
            {
                _targetX = worstB.X;
                _targetZ = worstB.Z;
                msg = hurtBuildings == 1
                    ? "^ " + worstB.Def.Name + " 遭到攻击"
                    : "^ " + hurtBuildings + " 处建筑遭到攻击（" + worstB.Def.Name + "）";
                if (hurtUnits > 0) msg += "　我方部队也在战斗";
            }
            else
            {
                _targetX = worstU.X;
                _targetZ = worstU.Z;
                // 只有我方部队挨打，不写"两支队伍正在交战" —— 很多时候对面只有一个兵甚至已经死了
                msg = hurtUnits == 1 ? "^ 我方 1 个兵在战斗" : "^ 我方 " + hurtUnits + " 个兵在战斗";
            }

            // 13 号太小；Accent 落在玫瑰纸底上只有 2.3–2.9:1，改 15 号深墨。
            _bannerText.text = msg + "　<size=15><color=" + UiTheme.Hex(UiTheme.Ink) + ">点击跳转</color></size>";

            if (!_bannerShown) { _banner.SetActive(true); _bannerShown = true; }

            // 2026-12-12：横幅从"深红底"改成"玫瑰纸底 + 呼吸的红边"——
            // 纸底上写深墨字才看得清，红色靠底色和描边表达（不再靠暗红背景）。
            float k = 0.5f + 0.5f * Mathf.Sin(_pulse * 5.5f);
            _bannerBg.color = Color.Lerp(UiTheme.Tinted(UiTheme.Bad, 0.22f),
                                         UiTheme.Tinted(UiTheme.Bad, 0.38f), k);
        }

        private void JumpToAlert()
        {
            if (_rig != null) _rig.FrameAt(_targetX, _targetZ, _rig.Zoom);
        }

        // ---------------- 构建 ----------------

        private void BuildGlow(Transform parent)
        {
            var go = new GameObject("AlertGlow", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            _glow = go.GetComponent<Image>();
            _glow.sprite = EdgeGlowSprite;
            _glow.type = Image.Type.Sliced;   // 九宫格：四角不拉伸，边缘按需拉长
            _glow.color = UiTheme.A(UiTheme.Bad, 0f);
            _glow.raycastTarget = false;      // 绝对不能吃掉世界点击

            go.SetActive(false);
        }

        private void BuildBanner(Transform parent, Font font)
        {
            var go = new GameObject("AlertBanner", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            _bannerRt = rt;
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, Hud != null ? Hud.AlertBannerTopY : -100f);
            // 后缀升到 15 号后，最长文案需要更多宽度；加宽到 660（仍远小于 1350 最窄画布）。
            // 0.322：高度 46→44，正好排在状态行下、AI 情报面板（-172 起）上，互不压。
            rt.sizeDelta = new Vector2(660f, 44f);

            _bannerBg = go.GetComponent<Image>();
            _bannerBg.sprite = HudUI.RoundedSprite;
            _bannerBg.type = Image.Type.Sliced;
            _bannerBg.color = UiTheme.Tinted(UiTheme.Bad, 0.30f);

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = _bannerBg;
            UiTheme.StyleButton(btn);
            btn.onClick.AddListener(JumpToAlert);

            var textGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(Shadow));
            textGo.transform.SetParent(go.transform, false);
            var trt = textGo.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(14f, 0f);
            trt.offsetMax = new Vector2(-14f, 0f);

            _bannerText = textGo.GetComponent<TextMeshProUGUI>();
            _bannerText.font = UiFont.Asset;
            _bannerText.fontSize = 19;
            _bannerText.fontStyle = FontStyles.Bold;
            _bannerText.alignment = TextAlignmentOptions.Center;
            _bannerText.color = UiTheme.Ink;
            _bannerText.richText = true;
            _bannerText.raycastTarget = false;

            var shadow = textGo.GetComponent<Shadow>();
            UiTheme.StyleSoftTextShadow(shadow);

            go.SetActive(false);
            _banner = go;
        }

        // ---------------- 屏幕边缘红光贴图（运行时生成） ----------------

        private static Sprite _edge;

        private static Sprite EdgeGlowSprite
        {
            get
            {
                if (_edge != null) return _edge;

                const int size = 64;
                const int border = 26;

                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                tex.name = "IronCrown.EdgeGlow";
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;

                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        // 到最近一条边的距离 → 边缘不透明、向内 26 像素渐隐
                        int d = Mathf.Min(Mathf.Min(x, size - 1 - x), Mathf.Min(y, size - 1 - y));
                        float a = 1f - Mathf.Clamp01(d / (float)border);
                        a = Mathf.Pow(a, 1.7f);
                        tex.SetPixel(x, y, UiTheme.A(Color.white, a));
                    }
                }
                tex.Apply();

                _edge = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f),
                    100f, 0, SpriteMeshType.FullRect, new Vector4(border, border, border, border));
                _edge.name = "IronCrown.EdgeGlow";
                return _edge;
            }
        }
    }
}
