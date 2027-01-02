using System;
using System.IO;
using IronCrown.Sim;
using UnityEngine;

namespace IronCrown.Game
{
    /// <summary>
    /// 性能档的硬件分档。判定只看逻辑线程和内存，GPU 类型目前无法在不创建 D3D 设备的情况下可靠探测，
    /// 所以不把集显/独显写进自动判定；用户可以手动选档或改自定义 JSON。
    /// </summary>
    public enum PerformanceHardwareTier
    {
        Low = 0,
        Balanced = 1,
        High = 2,
    }

    /// <summary>实际 GPU 类型只用于诊断/日志；自动分档仍只看逻辑线程和内存。</summary>
    public enum GpuHardwareKind
    {
        Unknown = 0,
        Integrated = 1,
        Discrete = 2,
    }

    [Serializable]
    public sealed class PerformanceProfileVisual
    {
        public int renderStyle = 1;
        public int buildStyle = 0;
        public int terrainLook = 0;
        public bool shadows = true;
        public int labelMode = 0;
        public int hdBudgetIndex = 0;
    }

    [Serializable]
    public sealed class PerformanceProfileExecution
    {
        /// <summary>0 = 按档位/线程数自动；&gt;0 = 指定 job worker 数（最终仍受引擎最大值限制）。</summary>
        public int maxWorkers = 0;
    }

    [Serializable]
    public sealed class PerformanceProfileRules
    {
        /// <summary>仅在显式打开性能模式时生效；0.5 = 默认，0.75/1.0 = 降低 AI 思考频率。</summary>
        public float aiThinkInterval = 0.5f;
    }

    [Serializable]
    public sealed class PerformanceProfileData
    {
        public int schema = PerformanceProfile.SchemaVersion;
        public PerformanceProfileVisual visual = new PerformanceProfileVisual();
        public PerformanceProfileExecution execution = new PerformanceProfileExecution();
        public PerformanceProfileRules rules = new PerformanceProfileRules();
    }

    public sealed class ResolvedPerformanceProfile
    {
        public int Requested;
        public PerformanceHardwareTier Tier;
        public PerformanceProfileData Data;
        public int Workers;
        public int WorkerMaximum;
        public int CpuThreads;
        public int MemoryMB;
        public float AiThinkInterval;
        public bool PerformanceMode;
    }

    /// <summary>
    /// 面向不同硬件的性能档。三条线严格分开：
    ///   - Visual：只改画面，不影响模拟；
    ///   - Execution：worker 数，不改逐 tick 结果；
    ///   - Rules：只有显式“性能模式”才改（目前是 AI 思考间隔），并随 SimTuning 快照进回放。
    ///
    /// Auto 只做呈现/执行的自适应；性能模式默认关闭。
    /// </summary>
    public static class PerformanceProfile
    {
        public const int SchemaVersion = 1;
        public const int Auto = 0;
        public const int Low = 1;
        public const int Balanced = 2;
        public const int High = 3;
        public const int Custom = 4;
        public const string FileName = "performance-profile.json";
        public const float MinAiThinkInterval = 0.5f;
        public const float MaxAiThinkInterval = 2f;
        public const int MaxCustomWorkers = 64;

        public static readonly string[] Names = { "自动", "低", "均衡", "高", "自定义" };
        public static readonly string[] ModeNames = { "关", "开" };

        private static string _customPathOverride;
        private static PerformanceProfileData _customCache;
        private static int _cliProfile = -1;
        private static int _cliPerformanceMode = -1;
        private static int _cliWorkers = -1;
        private static int _cliLabelMode = -1;
        private static int _cliTimeDilation = -1;
        private static int _cliVisualScaler = -1;
        private static int _cliRunInBackground = -1;
        private static int _cliUnitShadow = -1;
        private static int _cliPathReuse = -1;

        /// <summary>
        /// 对局中把规则变更写进当前 World 的回调（回放/联机由 World.RulesLocked 拒绝）。
        /// 返回 false 表示没有可用录像或状态不允许，规则保持旧值，下一局再按设置套用。
        /// </summary>
        public static Func<float, bool> MidMatchRuleChanger;

        public static string CustomFilePath
        {
            get
            {
                if (!string.IsNullOrEmpty(_customPathOverride)) return _customPathOverride;
                return Path.Combine(Application.persistentDataPath, FileName);
            }
        }

        /// <summary>测试/自检用：改路径后必须调用 <see cref="ReloadCustom"/>。null 恢复默认路径。</summary>
        public static string CustomPathOverride
        {
            get { return _customPathOverride; }
            set { _customPathOverride = value; _customCache = null; }
        }

        public static int LastAppliedWorkers { get; private set; } = -1;

        public static void ReloadCustom()
        {
            _customCache = null;
        }

        public static int CliProfile { get { return _cliProfile; } }
        public static int CliPerformanceMode { get { return _cliPerformanceMode; } }
        public static int CliWorkers { get { return _cliWorkers; } }
        public static int CliLabelMode { get { return _cliLabelMode; } }
        public static int CliTimeDilation { get { return _cliTimeDilation; } }
        public static int CliVisualScaler { get { return _cliVisualScaler; } }
        public static int CliRunInBackground { get { return _cliRunInBackground; } }
        public static int CliUnitShadow { get { return _cliUnitShadow; } }
        public static int CliPathReuse { get { return _cliPathReuse; } }

        public static void ResetCommandLineOverrides()
        {
            _cliProfile = -1;
            _cliPerformanceMode = -1;
            _cliWorkers = -1;
            _cliLabelMode = -1;
            _cliTimeDilation = -1;
            _cliVisualScaler = -1;
            _cliRunInBackground = -1;
            _cliUnitShadow = -1;
            _cliPathReuse = -1;
        }

        private static bool TryProfileIndex(string value, out int index)
        {
            index = -1;
            if (string.IsNullOrEmpty(value)) return false;
            switch (value.Trim().ToLowerInvariant())
            {
                case "auto": index = Auto; return true;
                case "low": index = Low; return true;
                case "balanced": index = Balanced; return true;
                case "high": index = High; return true;
                case "custom": index = Custom; return true;
                default: return false;
            }
        }

        private static bool TryOnOff(string value, out int state)
        {
            state = -1;
            if (string.IsNullOrEmpty(value)) return false;
            switch (value.Trim().ToLowerInvariant())
            {
                case "on":
                case "1":
                case "true":
                    state = 1;
                    return true;
                case "off":
                case "0":
                case "false":
                    state = 0;
                    return true;
                default:
                    return false;
            }
        }

        private static bool TryLabelMode(string value, out int mode)
        {
            mode = -1;
            if (string.IsNullOrEmpty(value)) return false;
            switch (value.Trim().ToLowerInvariant())
            {
                case "smart":
                    mode = (int)LabelMode.Smart;
                    return true;
            case "all":
                mode = (int)LabelMode.All;
                return true;
            case "selected":
            case "names":
                mode = (int)LabelMode.SelectedOnly;
                return true;
                case "off":
                    mode = (int)LabelMode.Off;
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// 自动化/排障命令行覆盖（不写回玩家设置）：
        /// --perf-profile auto|low|balanced|high|custom
        /// --perf-mode on|off
        /// --job-workers N
        /// --label-mode smart|all|off
        /// --time-dilation on|off（排障/无干扰 A/B 测试）
        /// --visual-scaler on|off（排障/无干扰 A/B 测试）
        /// --run-in-background on|off（默认取设置；测试时可强制后台继续/失焦停帧）
        /// --unit-shadow real|hybrid|low（默认取设置；A/B 高清/低模单位阴影）
        /// --path-reuse on|off（A/B 工人路径版本复用）
        /// 同时支持 --key=value 和 --key value。
        /// </summary>
        public static void ApplyCommandLine(string[] args)
        {
            ResetCommandLineOverrides();
            if (args == null) return;
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i] ?? string.Empty;
                string key = a;
                string value = null;
                int eq = a.IndexOf('=');
                if (eq > 0)
                {
                    key = a.Substring(0, eq);
                    value = a.Substring(eq + 1);
                }

                if (key != "--perf-profile" && key != "--perf-mode"
                    && key != "--job-workers" && key != "--label-mode"
                    && key != "--time-dilation" && key != "--visual-scaler"
                    && key != "--run-in-background" && key != "--unit-shadow"
                    && key != "--path-reuse")
                    continue;
                if (value == null && i + 1 < args.Length) value = args[++i];
                if (value == null) continue;

                if (key == "--perf-profile")
                {
                    if (TryProfileIndex(value, out int p)) _cliProfile = p;
                }
                else if (key == "--perf-mode")
                {
                    if (TryOnOff(value, out int m)) _cliPerformanceMode = m;
                }
                else if (key == "--job-workers")
                {
                    if (int.TryParse(value, out int workers) && workers > 0)
                        _cliWorkers = workers;
                }
                else if (key == "--label-mode")
                {
                    if (TryLabelMode(value, out int label)) _cliLabelMode = label;
                }
                else if (key == "--time-dilation")
                {
                    if (TryOnOff(value, out int td)) _cliTimeDilation = td;
                }
                else if (key == "--visual-scaler")
                {
                    if (TryOnOff(value, out int vs)) _cliVisualScaler = vs;
                }
                else if (key == "--run-in-background")
                {
                    if (TryOnOff(value, out int bg)) _cliRunInBackground = bg;
                }
                else if (key == "--unit-shadow")
                {
                    string v = value.Trim().ToLowerInvariant();
                    if (v == "real" || v == "0") _cliUnitShadow = 0;
                    else if (v == "hybrid" || v == "1") _cliUnitShadow = 1;
                    else if (v == "low" || v == "2") _cliUnitShadow = 2;
                }
                else if (key == "--path-reuse")
                {
                    if (TryOnOff(value, out int pr)) _cliPathReuse = pr;
                }
            }
        }

        public static string CommandLineOverrideSummary()
        {
            var parts = new System.Collections.Generic.List<string>();
            if (_cliProfile >= 0) parts.Add("profile=" + Names[Mathf.Clamp(_cliProfile, 0, Names.Length - 1)]);
            if (_cliPerformanceMode >= 0) parts.Add("mode=" + ModeNames[_cliPerformanceMode]);
            if (_cliWorkers > 0) parts.Add("workers=" + _cliWorkers);
            if (_cliLabelMode >= 0)
            parts.Add("label=" + ((LabelMode)Mathf.Clamp(_cliLabelMode, 0, 3)));
            if (_cliTimeDilation >= 0) parts.Add("timeDilation=" + ModeNames[_cliTimeDilation]);
            if (_cliVisualScaler >= 0) parts.Add("visualScaler=" + ModeNames[_cliVisualScaler]);
            if (_cliRunInBackground >= 0)
                parts.Add("background=" + (_cliRunInBackground != 0 ? "on" : "off"));
            if (_cliUnitShadow >= 0)
                parts.Add("unitShadow=" + _cliUnitShadow);
            return parts.Count == 0 ? string.Empty : string.Join(" ", parts);
        }

        /// <summary>单位阴影模式：命令行覆盖优先，否则读玩家设置。</summary>
        public static int EffectiveUnitShadowIndex
        {
            get
            {
                return _cliUnitShadow >= 0 ? _cliUnitShadow
                    : Mathf.Clamp(GameSettings.UnitShadowIndex, 0, GameSettings.UnitShadowNames.Length - 1);
            }
        }

        public static bool EffectiveRunInBackground
        {
            get
            {
                return _cliRunInBackground >= 0
                    ? _cliRunInBackground != 0
                    : GameSettings.RunInBackground;
            }
        }

        /// <summary>自动模拟减速是否启用；命令行 --time-dilation 优先于存档设置。</summary>
        public static bool EffectiveTimeDilation
        {
            get
            {
                return _cliTimeDilation >= 0
                    ? _cliTimeDilation != 0
                    : GameSettings.AutoSimThrottle;
            }
        }

        public static GpuHardwareKind ClassifyGpu(string name)
        {
            if (string.IsNullOrEmpty(name)) return GpuHardwareKind.Unknown;
            string s = name.ToLowerInvariant();
            if (s.Contains("nvidia") || s.Contains("geforce") || s.Contains("quadro")
                || s.Contains("rtx") || s.Contains("gtx")
                || s.Contains("radeon rx") || s.Contains("radeon pro") || s.Contains("firepro")
                || s.Contains("intel arc"))
                return GpuHardwareKind.Discrete;
            if (s.Contains("intel") || s.Contains("iris") || s.Contains("uhd")
                || s.Contains("hd graphics") || s.Contains("radeon(tm) graphics")
                || s.Contains("amd radeon graphics") || s.Contains("vega")
                || s.Contains("apple") || s.Contains("mali") || s.Contains("adreno")
                || s.Contains("powervr"))
                return GpuHardwareKind.Integrated;
            return GpuHardwareKind.Unknown;
        }

        public static string GpuKindName(GpuHardwareKind kind)
        {
            return kind == GpuHardwareKind.Discrete ? "独显"
                 : kind == GpuHardwareKind.Integrated ? "集显" : "未知";
        }

        public static string GpuDescription()
        {
            string name = SystemInfo.graphicsDeviceName;
            if (string.IsNullOrEmpty(name)) name = "未知";
            int mem = Math.Max(0, SystemInfo.graphicsMemorySize);
            return name + "（" + GpuKindName(ClassifyGpu(name)) + "，" + mem + "MB）";
        }

        public static string TierName(PerformanceHardwareTier tier)
        {
            return tier == PerformanceHardwareTier.Low ? "低"
                 : tier == PerformanceHardwareTier.High ? "高"
                 : "均衡";
        }

        /// <summary>4 线程/8GB 及以下按低档；8 线程/16GB 及以下按均衡；再高按高档。</summary>
        public static PerformanceHardwareTier DetectTier(int threads, int memoryMB)
        {
            if (threads <= 4 || memoryMB <= 8192) return PerformanceHardwareTier.Low;
            if (threads <= 8 || memoryMB <= 16384) return PerformanceHardwareTier.Balanced;
            return PerformanceHardwareTier.High;
        }

        /// <summary>
        /// 给主线程/渲染/系统至少留 2 个线程，再按档位封顶；最终不能超过引擎实际允许的 worker 数。
        /// 高档的上限 16 是起点，不是架构承诺。
        /// </summary>
        public static int WorkersFor(PerformanceHardwareTier tier, int threads, int maxWorkers)
        {
            threads = Math.Max(1, threads);
            maxWorkers = Math.Max(1, maxWorkers);
            int cap = tier == PerformanceHardwareTier.Low ? 4
                    : tier == PerformanceHardwareTier.High ? 16
                    : 8;
            int desired = Math.Max(1, threads - 2);
            return Math.Min(Math.Min(desired, cap), maxWorkers);
        }

        public static PerformanceProfileVisual DefaultVisual()
        {
            return new PerformanceProfileVisual
            {
                renderStyle = 1,
                buildStyle = 0,
                terrainLook = 0,
                shadows = true,
                labelMode = 0,
                hdBudgetIndex = 0,
            };
        }

        public static PerformanceProfileVisual LowVisual()
        {
            return new PerformanceProfileVisual
            {
                renderStyle = 0,
                buildStyle = 0,
                terrainLook = 2,
                shadows = false,
                labelMode = 2,
                hdBudgetIndex = 0,
            };
        }

        private static PerformanceProfileData DefaultCustomData()
        {
            return new PerformanceProfileData
            {
                schema = SchemaVersion,
                visual = DefaultVisual(),
                execution = new PerformanceProfileExecution { maxWorkers = 0 },
                rules = new PerformanceProfileRules { aiThinkInterval = 0.5f },
            };
        }

        private static PerformanceProfileData BuiltinData(PerformanceHardwareTier tier, bool lowVisual)
        {
            var data = DefaultCustomData();
            data.visual = lowVisual ? LowVisual() : DefaultVisual();
            data.rules.aiThinkInterval = tier == PerformanceHardwareTier.Low ? 1f
                : tier == PerformanceHardwareTier.Balanced ? 0.75f
                : 0.5f;
            return data;
        }

        private static void Sanitize(PerformanceProfileData data)
        {
            if (data == null) return;
            if (data.visual == null) data.visual = DefaultVisual();
            if (data.execution == null) data.execution = new PerformanceProfileExecution();
            if (data.rules == null) data.rules = new PerformanceProfileRules();

            data.schema = data.schema <= 0 ? SchemaVersion : data.schema;
            data.visual.renderStyle = IronCrown.Game.RenderStyle.Clamp(data.visual.renderStyle);
            data.visual.buildStyle = Mathf.Clamp(data.visual.buildStyle, 0, GameSettings.BuildStyleNames.Length - 1);
            data.visual.terrainLook = Mathf.Clamp(data.visual.terrainLook, 0, GameSettings.TerrainLookNames.Length - 1);
            data.visual.labelMode = Mathf.Clamp(data.visual.labelMode, 0, 3);
            data.visual.hdBudgetIndex = Mathf.Clamp(data.visual.hdBudgetIndex, 0, GameSettings.HdBudgetNames.Length - 1);
            data.execution.maxWorkers = Mathf.Clamp(data.execution.maxWorkers, 0, MaxCustomWorkers);
            data.rules.aiThinkInterval = Mathf.Clamp(data.rules.aiThinkInterval, MinAiThinkInterval, MaxAiThinkInterval);
        }

        private static void WriteCustomFile(string path, PerformanceProfileData data)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, JsonUtility.ToJson(data, true), new System.Text.UTF8Encoding(false));
        }

        private static bool HasJsonField(string json, string field)
        {
            return json.IndexOf("\"" + field + "\"", StringComparison.Ordinal) >= 0;
        }

        /// <summary>
        /// JsonUtility 遇到缺失的嵌套字段会写成 0/false，而不是保留构造时的默认值。
        /// 这个文件是给人手改的，缺项应按默认值展示，不能因为少写一行就把画质悄悄降成 0。
        /// </summary>
        private static void FillMissingDefaults(string json, PerformanceProfileData data)
        {
            if (!HasJsonField(json, "schema")) data.schema = SchemaVersion;
            if (!HasJsonField(json, "renderStyle")) data.visual.renderStyle = 1;
            if (!HasJsonField(json, "buildStyle")) data.visual.buildStyle = 0;
            if (!HasJsonField(json, "terrainLook")) data.visual.terrainLook = 0;
            if (!HasJsonField(json, "shadows")) data.visual.shadows = true;
            if (!HasJsonField(json, "labelMode")) data.visual.labelMode = 0;
            if (!HasJsonField(json, "hdBudgetIndex")) data.visual.hdBudgetIndex = 0;
            if (!HasJsonField(json, "maxWorkers")) data.execution.maxWorkers = 0;
            if (!HasJsonField(json, "aiThinkInterval")) data.rules.aiThinkInterval = 0.5f;
        }

        /// <summary>
        /// 读取/创建用户覆盖文件。缺失字段保持默认值（先构造默认对象再 FromJsonOverwrite），
        /// 非法/越界值 clamp；文件损坏时使用内存默认值并保留用户的原始文件。
        /// </summary>
        public static PerformanceProfileData LoadCustom()
        {
            if (_customCache != null) return _customCache;
            var data = DefaultCustomData();
            string path = CustomFilePath;
            try
            {
                if (!File.Exists(path))
                {
                    WriteCustomFile(path, data);
                }
                else
                {
                    string json = File.ReadAllText(path, System.Text.Encoding.UTF8);
                    if (!string.IsNullOrWhiteSpace(json))
                    {
                        JsonUtility.FromJsonOverwrite(json, data);
                        if (data.visual == null) data.visual = new PerformanceProfileVisual();
                        if (data.execution == null) data.execution = new PerformanceProfileExecution();
                        if (data.rules == null) data.rules = new PerformanceProfileRules();
                        FillMissingDefaults(json, data);
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[性能档] 自定义配置读取失败，使用默认值：" + e.Message);
                data = DefaultCustomData();
            }
            Sanitize(data);
            _customCache = data;
            return data;
        }

        public static void EnsureCustomFile()
        {
            try
            {
                string path = CustomFilePath;
                if (!File.Exists(path)) WriteCustomFile(path, DefaultCustomData());
            }
            catch (Exception e)
            {
                Debug.LogWarning("[性能档] 自定义配置创建失败：" + e.Message);
            }
        }

        private static int RuntimeWorkerMaximum(int threads)
        {
            int max = Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerMaximumCount;
            if (max <= 0) max = threads;
            return Math.Max(1, max);
        }

        public static ResolvedPerformanceProfile ResolveCurrent()
        {
            int requested = _cliProfile >= 0
                ? Mathf.Clamp(_cliProfile, Auto, Custom)
                : Mathf.Clamp(GameSettings.ProfileIndex, Auto, Custom);
            bool performanceMode = _cliPerformanceMode >= 0
                ? _cliPerformanceMode != 0
                : GameSettings.PerformanceMode;
            int threads = Math.Max(1, SystemInfo.processorCount);
            int memoryMB = Math.Max(0, SystemInfo.systemMemorySize);
            int maxWorkers = RuntimeWorkerMaximum(threads);
            PerformanceHardwareTier hardwareTier = DetectTier(threads, memoryMB);
            PerformanceHardwareTier effectiveTier;
            PerformanceProfileData data;

            if (requested == Auto)
            {
                effectiveTier = hardwareTier;
                data = BuiltinData(effectiveTier, effectiveTier == PerformanceHardwareTier.Low);
            }
            else if (requested == Custom)
            {
                effectiveTier = hardwareTier;
                data = LoadCustom();
            }
            else
            {
                effectiveTier = (PerformanceHardwareTier)(requested - Low);
                data = BuiltinData(effectiveTier, requested == Low);
            }

            int workers;
            if (requested == Custom && data.execution.maxWorkers > 0)
                workers = Mathf.Clamp(data.execution.maxWorkers, 1, maxWorkers);
            else
                workers = WorkersFor(effectiveTier, threads, maxWorkers);
            if (_cliWorkers > 0)
                workers = Mathf.Clamp(_cliWorkers, 1, maxWorkers);

            float interval = performanceMode
                ? Mathf.Clamp(data.rules.aiThinkInterval, MinAiThinkInterval, MaxAiThinkInterval)
                : 0.5f;

            return new ResolvedPerformanceProfile
            {
                Requested = requested,
                Tier = effectiveTier,
                Data = data,
                Workers = workers,
                WorkerMaximum = maxWorkers,
                CpuThreads = threads,
                MemoryMB = memoryMB,
                AiThinkInterval = interval,
                PerformanceMode = performanceMode,
            };
        }

        private static void ApplyVisual(PerformanceProfileVisual visual)
        {
            if (visual == null) return;
            GameSettings.Shadows = visual.shadows;
            GameSettings.LabelMode = Mathf.Clamp(visual.labelMode, 0, 3);
            GameSettings.RenderStyle = IronCrown.Game.RenderStyle.Clamp(visual.renderStyle);
            GameSettings.HdBudgetIndex = Mathf.Clamp(visual.hdBudgetIndex, 0, GameSettings.HdBudgetNames.Length - 1);
            GameSettings.BuildStyle = Mathf.Clamp(visual.buildStyle, 0, GameSettings.BuildStyleNames.Length - 1);
            GameSettings.TerrainLook = Mathf.Clamp(visual.terrainLook, 0, GameSettings.TerrainLookNames.Length - 1);
        }

        /// <summary>
        /// 选档时立即套用该档的画面预设（用户自己点的档位，覆盖画面是可预期的）。
        /// 自动档按硬件解析到低/均衡/高：低档会降画面，均衡/高档视觉上是默认画面。
        /// </summary>
        public static void ApplySelectionVisuals(int requested)
        {
            if (requested == Custom) ReloadCustom();
            VisualQualityScaler.Reset();
            ResolvedPerformanceProfile r = ResolveCurrent();
            ApplyVisual(r.Data.visual);
        }

        /// <summary>
        /// 启动时只做“自动/显式低配 → 低画面”和“自定义 JSON 画面”；
        /// 均衡/高档保留玩家当前画面，不自动把用户挑好的外观冲掉。
        /// </summary>
        public static void ApplyStartupVisuals()
        {
            EnsureCustomFile();
            ResolvedPerformanceProfile r = ResolveCurrent();
            if (r.Requested == Custom || r.Requested == Low || (r.Requested == Auto && r.Tier == PerformanceHardwareTier.Low))
                ApplyVisual(r.Data.visual);
            if (_cliLabelMode >= 0) GameSettings.LabelMode = Mathf.Clamp(_cliLabelMode, 0, 3);
        }

        public static void ApplyWorkers()
        {
            ResolvedPerformanceProfile r = ResolveCurrent();
            LastAppliedWorkers = r.Workers;
            if (!Application.isPlaying) return;   // 自检/编辑模式不要改编辑器的 job worker

            int max = Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerMaximumCount;
            if (max <= 0) max = r.CpuThreads;
            int wanted = Mathf.Clamp(r.Workers, 1, Math.Max(1, max));
            int current = Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount;
            if (current != wanted)
            {
                Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount = wanted;
                Debug.Log("[性能档] workers " + wanted + "/" + max + "（" + Names[r.Requested] + "）");
            }
        }

        public static void ApplyRulesToSim()
        {
            SimTuning.AiThinkInterval = ResolveCurrent().AiThinkInterval;
        }

        /// <summary>按当前设置同步执行与规则；画面不在这里改（选档/启动时单独处理）。</summary>
        public static void ApplyRuntime()
        {
            ApplyWorkers();
            ApplyRuntimeRules();
            SimulationPacing.Enabled = EffectiveTimeDilation;
            SimulationPacing.MinDilation = GameSettings.SimThrottleMin;
            if (Application.isPlaying) Application.runInBackground = EffectiveRunInBackground;
        }

        /// <summary>只同步规则部分；对局中走已录制的 Rule 事件，未开局则直接套用。</summary>
        public static void ApplyRuntimeRules()
        {
            if (!Tunables.FreezeSim)
            {
                ApplyRulesToSim();
                return;
            }

            float wanted = ResolveCurrent().AiThinkInterval;
            if (Mathf.Abs(wanted - SimTuning.AiThinkInterval) <= 0.0001f) return;

            var changer = MidMatchRuleChanger;
            if (changer != null && changer(wanted))
            {
                Debug.Log("[规则守卫] 对局中性能档规则已写入回放事件：AI 思考 "
                          + wanted.ToString("0.##") + "s");
                return;
            }
            Debug.Log("[规则守卫] 对局中规则变更未应用（无录像/回放或联机锁定），下一局生效：AI 思考 "
                      + wanted.ToString("0.##") + "s");
        }

        public static string DescribeCurrent()
        {
            ResolvedPerformanceProfile r = ResolveCurrent();
            string profile = r.Requested == Auto
                ? "自动→" + TierName(r.Tier)
                : Names[r.Requested];
            string mode = r.PerformanceMode ? "开" : "关";
            return profile + "｜worker " + r.Workers + "/" + r.WorkerMaximum
                 + "｜AI 思考 " + r.AiThinkInterval.ToString("0.##") + "s"
                 + "｜性能模式 " + mode
                 + "｜" + r.CpuThreads + "T/" + (r.MemoryMB / 1024) + "GB";
        }

        public static void LogCurrent(string tag)
        {
            string cli = CommandLineOverrideSummary();
            Debug.Log("[性能档] " + tag + "：" + DescribeCurrent()
                      + "；GPU=" + GpuDescription()
                      + "；画质=" + QualityBudgetDescription()
                      + "；自定义=" + CustomFilePath
                      + "；最小化/失焦=" + (EffectiveRunInBackground ? "继续" : "暂停")
                      + "；自动减速=" + (EffectiveTimeDilation
                          ? GameSettings.SimThrottleMinNames[Mathf.Clamp(GameSettings.SimThrottleMinIndex, 0,
                              GameSettings.SimThrottleMinNames.Length - 1)]
                          : "关")
                      + (cli.Length > 0 ? "；命令行=" + cli : string.Empty));
        }

        /// <summary>
        /// 0.326：把当前 QualitySettings 的实际预算写进日志，避免再凭编辑器/Windows 的档位推断 Android。
        /// 0.325 的 APK 里 QualitySettings.m_CurrentQuality=2（Medium：1 级联/20m/Low 阴影分辨率/无 MSAA），
        /// Windows 是 5（Ultra：4 级联/150m/2× MSAA）；真机基线先看这一行。
        /// </summary>
        public static string QualityBudgetDescription()
        {
            int level = 0;
            if (QualitySettings.names != null && QualitySettings.names.Length > 0)
                level = Mathf.Clamp(QualitySettings.GetQualityLevel(), 0, QualitySettings.names.Length - 1);
            string name = QualitySettings.names != null && QualitySettings.names.Length > 0
                ? QualitySettings.names[level] : "?";
            string aa = QualitySettings.antiAliasing <= 0 ? "关" : QualitySettings.antiAliasing + "×";
            return name + "（" + Application.platform + "；级联 " + QualitySettings.shadowCascades
                   + "，阴影距离 " + QualitySettings.shadowDistance.ToString("0") + "m"
                   + "，阴影分辨率 " + QualitySettings.shadowResolution
                   + "，MSAA " + aa + "）";
        }
    }

    /// <summary>
    /// 只给诊断窗口用的主线程分段计时。正常玩法 Enabled=false，只有一个 bool 判断的开销。
    /// 由 MeasureWindow 在窗口开始时清零、结束时输出每帧平均毫秒数。
    /// </summary>
    public static class PerfAudit
    {
        public const int RenderBatches = 0, HdUnits = 1, HdVat = 2, HdBuildings = 3, Labels = 4,
            Hud = 5, HudTraining = 6, Alert = 7, Minimap = 8, MinimapRedraw = 9, MinimapAlert = 10,
            MinimapView = 11, MinimapIntel = 12, Fog = 13, Arrows = 14, Particles = 15, CameraRig = 16,
            Sim = 17, Sfx = 18;

        private static readonly string[] Names =
        {
            "renderBatches", "hdUnits", "hdVat", "hdBuildings", "labels", "hud", "hudTraining",
            "alert", "minimap", "minimapRedraw", "minimapAlert", "minimapView", "minimapIntel",
            "fog", "arrows", "particles", "cameraRig", "sim", "sfx",
        };

        private static readonly double[] _ms = new double[Names.Length];
        public static bool Enabled;

        public static void BeginWindow()
        {
            Enabled = true;
            System.Array.Clear(_ms, 0, _ms.Length);
        }

        public static long Start()
        {
            return Enabled ? System.Diagnostics.Stopwatch.GetTimestamp() : 0L;
        }

        public static void Add(int seg, long start)
        {
            if (!Enabled || start == 0L) return;
            _ms[seg] += (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0
                        / System.Diagnostics.Stopwatch.Frequency;
        }

        public static string EndWindow(string tag, int frames)
        {
            Enabled = false;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new System.Text.StringBuilder(320);
            sb.Append("[PerfSeg] tag=").Append(tag).Append(" frames=").Append(frames);
            if (frames > 0)
            {
                double invFrames = 1.0 / frames;
                for (int i = 0; i < Names.Length; i++)
                {
                    sb.Append(' ').Append(Names[i]).Append('=')
                      .Append((_ms[i] * invFrames).ToString("0.###", inv));
                }
            }
            return sb.ToString();
        }
    }
}
