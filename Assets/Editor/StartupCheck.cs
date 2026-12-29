#if UNITY_EDITOR
using System;
using System.Collections.Generic;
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
            string oldOverride = PerformanceProfile.CustomPathOverride;
            string profileFile = Path.Combine(Path.GetTempPath(),
                "ironcrown-performance-check-" + Guid.NewGuid().ToString("N") + ".json");
            PerformanceProfile.CustomPathOverride = profileFile;
            try
            {
                CheckFogResize();
                CheckPcmCache();
                CheckRealCache();
                CheckBuildingModels();
                CheckSettingsOrder();
                CheckSettingsRoundTrip();
                CheckTunablesRoundTrip();
                CheckKeyBindingsRoundTrip();
                CheckReplayTuning();
                CheckReplayNaming();
                CheckPerformanceProfile();
            }
            catch (Exception e)
            {
                _fail++;
                Debug.LogError("[启动自检] 未捕获异常：" + e);
            }
            finally
            {
                PerformanceProfile.CustomPathOverride = oldOverride;
                try { if (File.Exists(profileFile)) File.Delete(profileFile); }
                catch (Exception e) { Debug.LogWarning("[启动自检] 清理临时性能档失败：" + e.Message); }
            }

            Debug.Log(_fail == 0
                ? "[启动自检] PASS：迷雾换图 / PCM 缓存 / 设置顺序 / 全部设置往返 / 自定义参数 / 键位 / 回放参数 / 回放命名 / 性能档都正常"
                : "[启动自检] FAIL：共 " + _fail + " 项");
            EditorApplication.Exit(_fail == 0 ? 0 : 1);
        }

        /// <summary>
        /// 回归 2026-12-15 的「设置明明改了、下次打开又变回去」：
        /// 启动先 Tunables.Load()，它会 ResetDefaults；如果顺序反过来，自动列阵会被重置。
        /// 这里用真实启动入口 BattleBootstrap.LoadSettingsForStartup()，不另写一份假流程。
        /// </summary>
        private static void CheckSettingsOrder()
        {
            const string key = "IronCrown.Settings.AutoFormation";
            bool had = PlayerPrefs.HasKey(key);
            int saved = PlayerPrefs.GetInt(key, 1);
            try
            {
                PlayerPrefs.SetInt(key, 0);
                BattleBootstrap.LoadSettingsForStartup();
                bool off = !GameSettings.AutoFormation && !SimTuning.AutoFormation;

                PlayerPrefs.SetInt(key, 1);
                BattleBootstrap.LoadSettingsForStartup();
                bool on = GameSettings.AutoFormation && SimTuning.AutoFormation;

                if (off && on)
                    Debug.Log("[启动自检] OK   设置持久化：自动列阵关/开都能穿过 Tunables.Load 保留");
                else
                {
                    _fail++;
                    Debug.LogError("[启动自检] FAIL 设置持久化顺序：关=" + off + " 开=" + on);
                }
            }
            catch (Exception e)
            {
                _fail++;
                Debug.LogError("[启动自检] 设置持久化检查崩了：" + e.Message);
            }
            finally
            {
                if (had) PlayerPrefs.SetInt(key, saved);
                else PlayerPrefs.DeleteKey(key);
                BattleBootstrap.LoadSettingsForStartup();
            }
        }

        /// <summary>
        /// 2026-12-15：把 GameSettings 的每个持久字段都写成一个非默认值，Save → 走真实启动入口 Load，
        /// 再逐项对比。这样"某个外观选项下次启动变回去"这类问题会被当场抓出来，
        /// 不再靠玩家玩一局才发现。
        /// 额外覆盖：没有 Schema 标记的当前存档、旧档 4 号/5 号建筑外观、旧 3 号兵外观。
        /// </summary>
        private static void CheckSettingsRoundTrip()
        {
            var snap = SettingsSnapshot.Capture();
            const string schemaKey = "IronCrown.Settings.Schema";
            bool hadSchema = PlayerPrefs.HasKey(schemaKey);
            int oldSchema = PlayerPrefs.GetInt(schemaKey, 0);
            var bad = new List<string>();
            bool crashed = false;
            bool oldSimEnabled = SimulationPacing.Enabled;
            float oldSimMinDilation = SimulationPacing.MinDilation;

            try
            {
                GameSettings.Volume = 0.6f;
                GameSettings.Shadows = false;
                GameSettings.Minimap = false;
                GameSettings.MinimapRotate = false;
                GameSettings.LabelMode = 3;
            GameSettings.LabelAvoid = false;
            GameSettings.ShowDebugInfo = true;
            GameSettings.ClearBodyFont = true;
            GameSettings.LightReport = false;
                GameSettings.SpeedValue = 3.25f;
                GameSettings.SpeedIndex = GameSettings.NearestSpeedIndex(3.25f);
                GameSettings.Fullscreen = false;
                GameSettings.MapSize = 3;
                GameSettings.ResourceIndex = 2;
                GameSettings.Fog = false;
                GameSettings.MapPreset = 1;
                GameSettings.MultiMapSlot = 3;
                GameSettings.Sides = 3;
                GameSettings.SideCounts[0] = 2;
                GameSettings.SideCounts[1] = 5;
                GameSettings.SideCounts[2] = 3;
                GameSettings.SideDifficulties[0] = 0;
                GameSettings.SideDifficulties[1] = 2;
                GameSettings.SideDifficulties[2] = 1;
                GameSettings.AiPersona = 3;
                GameSettings.RecordReplays = false;
                GameSettings.HealMode = 2;
                GameSettings.AutoFormation = false;
                GameSettings.KiteMode = 2;
                GameSettings.ProfileIndex = PerformanceProfile.Custom;
                GameSettings.PerformanceMode = true;
                GameSettings.RunInBackground = false;
                GameSettings.PathReuse = false;
                GameSettings.AutoVisualQuality = false;
                GameSettings.AutoGatherIdlePeasants = false;
                GameSettings.AutoSimThrottle = false;
                GameSettings.SimThrottleMinIndex = 2;
                GameSettings.RegenMode = 3;
                GameSettings.RepairMode = 3;
                GameSettings.RenderStyle = 2;
                GameSettings.HdBudgetIndex = 2;
                GameSettings.UnitShadowIndex = 2;
                GameSettings.BuildStyle = 2;
                GameSettings.TerrainLook = 2;
                GameSettings.MusicMode = 4;
                GameSettings.WindowSizeIndex = 3;
                GameSettings.UiScaleIndex = 4;

                GameSettings.Save();
                BattleBootstrap.LoadSettingsForStartup();

                SameFloat(bad, "音量", GameSettings.Volume, 0.6f);
                SameBool(bad, "阴影", GameSettings.Shadows, false);
                SameBool(bad, "小地图", GameSettings.Minimap, false);
                SameBool(bad, "小地图旋转", GameSettings.MinimapRotate, false);
                SameInt(bad, "血条文字", GameSettings.LabelMode, 3);
            SameBool(bad, "标签避让", GameSettings.LabelAvoid, false);
            SameBool(bad, "显示调试信息", GameSettings.ShowDebugInfo, true);
            SameBool(bad, "正文字体", GameSettings.ClearBodyFont, true);
            SameBool(bad, "结算战报浅色", GameSettings.LightReport, false);
                SameInt(bad, "倍速档位", GameSettings.SpeedIndex, 3);
                SameFloat(bad, "倍速", GameSettings.SpeedValue, 3.25f);
                SameBool(bad, "全屏", GameSettings.Fullscreen, false);
                SameInt(bad, "地图大小", GameSettings.MapSize, 3);
                SameInt(bad, "起始资源", GameSettings.ResourceIndex, 2);
                SameBool(bad, "战争迷雾", GameSettings.Fog, false);
                SameInt(bad, "对战地图", GameSettings.MapPreset, 1);
                SameInt(bad, "新模式自定义地图", GameSettings.MultiMapSlot, 3);
                SameInt(bad, "对局方数", GameSettings.Sides, 3);
                SameInt(bad, "蓝方人数", GameSettings.SideCounts[0], 2);
                SameInt(bad, "红方人数", GameSettings.SideCounts[1], 5);
                SameInt(bad, "紫方人数", GameSettings.SideCounts[2], 3);
                SameInt(bad, "蓝方难度", GameSettings.SideDifficulties[0], 0);
                SameInt(bad, "红方难度", GameSettings.SideDifficulties[1], 2);
                SameInt(bad, "紫方难度", GameSettings.SideDifficulties[2], 1);
                SameInt(bad, "AI 性格", GameSettings.AiPersona, 3);
                SameBool(bad, "保存回放", GameSettings.RecordReplays, false);
                SameInt(bad, "治疗方式", GameSettings.HealMode, 2);
                SameBool(bad, "自动列阵", GameSettings.AutoFormation, false);
                SameInt(bad, "远程风筝模式", GameSettings.KiteMode, 2);
                SameInt(bad, "性能档", GameSettings.ProfileIndex, PerformanceProfile.Custom);
                SameBool(bad, "性能模式", GameSettings.PerformanceMode, true);
                SameBool(bad, "最小化/失焦继续运行", GameSettings.RunInBackground, false);
                SameBool(bad, "路径复用", GameSettings.PathReuse, false);
                SameBool(bad, "自动画质", GameSettings.AutoVisualQuality, false);
                SameBool(bad, "自动画质关闭时 scaler 不运行", VisualQualityScaler.Enabled, false);
                SameBool(bad, "空闲农民自动采集", GameSettings.AutoGatherIdlePeasants, false);
                SameBool(bad, "空闲农民自动采集同步到Sim", SimTuning.AutoGatherIdlePeasants, false);
                SameBool(bad, "自动模拟减速", GameSettings.AutoSimThrottle, false);
                SameInt(bad, "减速下限", GameSettings.SimThrottleMinIndex, 2);
                SameInt(bad, "资源再生", GameSettings.RegenMode, 3);
                SameInt(bad, "建筑自修", GameSettings.RepairMode, 3);
                SameInt(bad, "小兵外观", GameSettings.RenderStyle, 2);
                SameInt(bad, "高清保护", GameSettings.HdBudgetIndex, 2);
                SameInt(bad, "单位阴影", GameSettings.UnitShadowIndex, 2);
                // 设置页的“阴影”一行现在同时承担总开关和单位阴影质量。
                bool qSavedShadows = GameSettings.Shadows;
                int qSavedUnitShadow = GameSettings.UnitShadowIndex;
                GameSettings.Shadows = false;
                GameSettings.UnitShadowIndex = 1;
                SameInt(bad, "阴影质量-关", GameSettings.ShadowQualityIndex, 0);
                GameSettings.Shadows = true;
                SameInt(bad, "阴影质量-混合", GameSettings.ShadowQualityIndex, 2);
                GameSettings.ShadowQualityIndex = 3;
                SameBool(bad, "阴影质量设低模-总开关", GameSettings.Shadows, true);
                SameInt(bad, "阴影质量设低模-单位", GameSettings.UnitShadowIndex, 2);
                GameSettings.ShadowQualityIndex = 0;
                SameBool(bad, "阴影质量设关", GameSettings.Shadows, false);
                GameSettings.Shadows = qSavedShadows;
                GameSettings.UnitShadowIndex = qSavedUnitShadow;
                SameInt(bad, "建筑外观", GameSettings.BuildStyle, 2);
                SameInt(bad, "地形外观", GameSettings.TerrainLook, 2);
                SameInt(bad, "音乐模式", GameSettings.MusicMode, 4);
                SameInt(bad, "窗口大小", GameSettings.WindowSizeIndex, 3);
                SameInt(bad, "界面大小", GameSettings.UiScaleIndex, 4);

                // 缺省值：旧存档没这个键时应继续保持“继续运行”（默认开），
                // 不能因为新增设置让玩家下次启动又退回失焦暂停。
                PlayerPrefs.DeleteKey("IronCrown.Settings.RunInBackground");
                PlayerPrefs.DeleteKey("IronCrown.Settings.PathReuse");
                PlayerPrefs.DeleteKey("IronCrown.Settings.AutoVisualQuality");
                PlayerPrefs.DeleteKey("IronCrown.Settings.AutoGatherIdle");
                PlayerPrefs.DeleteKey("IronCrown.Settings.SimThrottle");
                PlayerPrefs.DeleteKey("IronCrown.Settings.SimThrottleMin");
            PlayerPrefs.DeleteKey("IronCrown.Settings.UnitShadow");
            PlayerPrefs.DeleteKey("IronCrown.Settings.LabelAvoid");
            PlayerPrefs.DeleteKey("IronCrown.Settings.ShowDebugInfo");
            PlayerPrefs.DeleteKey("IronCrown.Settings.ClearBodyFont");
            PlayerPrefs.DeleteKey("IronCrown.Settings.LightReport");
            BattleBootstrap.LoadSettingsForStartup();
                SameBool(bad, "最小化/失焦继续运行默认", GameSettings.RunInBackground, true);
                SameBool(bad, "路径复用默认", GameSettings.PathReuse, true);
                SameBool(bad, "自动画质默认", GameSettings.AutoVisualQuality, true);
                SameBool(bad, "自动画质默认启用 scaler", VisualQualityScaler.Enabled, true);
            SameBool(bad, "空闲农民自动采集默认", GameSettings.AutoGatherIdlePeasants, true);
            SameBool(bad, "空闲农民自动采集默认进Sim", SimTuning.AutoGatherIdlePeasants, true);
            SameBool(bad, "自动模拟减速默认", GameSettings.AutoSimThrottle, true);
            SameBool(bad, "标签避让默认", GameSettings.LabelAvoid, true);
            SameBool(bad, "显示调试信息默认", GameSettings.ShowDebugInfo, false);
            SameBool(bad, "正文字体默认", GameSettings.ClearBodyFont, false);
            SameBool(bad, "结算战报默认浅色", GameSettings.LightReport, true);
                SameInt(bad, "减速下限默认", GameSettings.SimThrottleMinIndex, 1);
                SameInt(bad, "单位阴影默认", GameSettings.UnitShadowIndex, 0);

                // 旧存档迁移：MatchMode=2/AiDifficulty=2/AllyDifficulty=0 → 2 方 3v3，
                // 蓝方难度 0、红方难度 2。
                PlayerPrefs.SetInt("IronCrown.Settings.MatchMode", 2);
                PlayerPrefs.SetInt("IronCrown.Settings.AiDifficulty", 2);
                PlayerPrefs.SetInt("IronCrown.Settings.AllyDifficulty", 0);
                PlayerPrefs.DeleteKey(schemaKey);
                PlayerPrefs.Save();
                BattleBootstrap.LoadSettingsForStartup();
                if (GameSettings.Sides != 2 || GameSettings.SideCounts[0] != 3
                    || GameSettings.SideCounts[1] != 3 || GameSettings.SideCounts[2] != 1
                    || GameSettings.SideDifficulties[0] != 0 || GameSettings.SideDifficulties[1] != 2)
                    bad.Add("旧对局设置迁移不对：方数 " + GameSettings.Sides
                            + "，人数 " + GameSettings.SideCounts[0] + "/" + GameSettings.SideCounts[1]
                            + "，难度 " + GameSettings.SideDifficulties[0] + "/" + GameSettings.SideDifficulties[1]);

                // 三档兵外观 × 三档建筑外观全部试一遍。只测高清档不够：
                // 以前 MigrateMenu(1) 也会把"写实模型+垛口"迁成"纯方块"。
                for (int unit = 0; unit < RenderStyle.Names.Length; unit++)
                {
                    for (int build = 0; build < GameSettings.BuildStyleNames.Length; build++)
                    {
                        GameSettings.RenderStyle = unit;
                        GameSettings.BuildStyle = build;
                        GameSettings.Save();
                        BattleBootstrap.LoadSettingsForStartup();
                        if (GameSettings.RenderStyle != unit || GameSettings.BuildStyle != build)
                            bad.Add("外观 " + unit + "/" + build + " → "
                                    + GameSettings.RenderStyle + "/" + GameSettings.BuildStyle);
                    }
                }

                // 玩家的真实存档目前没有 Schema 标记、但已经是新格式（2 = 高清）。
                // 必须验证"一次迁移"不会把它再降档。
                GameSettings.RenderStyle = 2;
                GameSettings.BuildStyle = 2;
                GameSettings.Save();
                PlayerPrefs.DeleteKey(schemaKey);
                PlayerPrefs.Save();
                BattleBootstrap.LoadSettingsForStartup();
                if (GameSettings.RenderStyle != 2 || GameSettings.BuildStyle != 2)
                    bad.Add("无 Schema 的当前档被降级 → "
                            + GameSettings.RenderStyle + "/" + GameSettings.BuildStyle);

                // 更老的存档：兵 3 = 高清；建筑 4 = 写实+垛口、5 = 高清。
                GameSettings.RenderStyle = 3;
                GameSettings.BuildStyle = 5;
                GameSettings.Save();
                PlayerPrefs.DeleteKey(schemaKey);
                PlayerPrefs.Save();
                BattleBootstrap.LoadSettingsForStartup();
                if (GameSettings.RenderStyle != 2 || GameSettings.BuildStyle != 2)
                    bad.Add("旧 3/5 档迁移 → " + GameSettings.RenderStyle + "/" + GameSettings.BuildStyle);
                GameSettings.BuildStyle = 4;
                GameSettings.Save();
                PlayerPrefs.DeleteKey(schemaKey);
                PlayerPrefs.Save();
                BattleBootstrap.LoadSettingsForStartup();
                if (GameSettings.BuildStyle != 1)
                    bad.Add("旧 4 档迁移 → " + GameSettings.BuildStyle);
            }
            catch (Exception e)
            {
                _fail++;
                crashed = true;
                Debug.LogError("[启动自检] 设置往返检查崩了：" + e);
            }
            finally
            {
                snap.Apply();
                GameSettings.Save();
                if (hadSchema) PlayerPrefs.SetInt(schemaKey, oldSchema);
                else PlayerPrefs.DeleteKey(schemaKey);
                PlayerPrefs.Save();
                SimulationPacing.Enabled = oldSimEnabled;
                SimulationPacing.MinDilation = oldSimMinDilation;
            }

            if (!crashed && bad.Count == 0)
            Debug.Log("[启动自检] OK   设置持久化：全部字段往返一致，外观 3×3、无 Schema 当前档、旧对局/外观迁移均保留");
            else if (!crashed)
            {
                _fail++;
                Debug.LogError("[启动自检] FAIL 设置持久化：" + string.Join("；", bad.ToArray()));
            }
        }

        /// <summary>自定义参数 36 项全量往返，避免"某些参数只改了界面没写盘"。</summary>
        private static void CheckTunablesRoundTrip()
        {
            int n = Tunables.Count;
            var had = new bool[n];
            var raw = new float[n];
            for (int i = 0; i < n; i++)
            {
                string key = Tunables.Prefix + i;
                had[i] = PlayerPrefs.HasKey(key);
                raw[i] = PlayerPrefs.GetFloat(key, Tunables.Default[i]);
            }
            var bad = new List<string>();
            var probe = new float[n];
            bool crashed = false;

            try
            {
                for (int i = 0; i < n; i++)
                {
                    float lo = Tunables.Min[i], hi = Tunables.Max[i];
                    float mid = (lo + hi) * 0.5f;
                    probe[i] = Tunables.Value[i] > mid
                        ? lo + (hi - lo) * 0.25f
                        : lo + (hi - lo) * 0.75f;
                    Tunables.Value[i] = probe[i];
                }
                Tunables.Save();
                for (int i = 0; i < n; i++) Tunables.Value[i] = Tunables.Min[i];
                Tunables.Load();
                for (int i = 0; i < n; i++)
                    SameFloat(bad, "参数 " + Tunables.Labels[i], Tunables.Value[i], probe[i]);
            }
            catch (Exception e)
            {
                _fail++;
                crashed = true;
                Debug.LogError("[启动自检] 参数往返检查崩了：" + e);
            }
            finally
            {
                for (int i = 0; i < n; i++)
                {
                    string key = Tunables.Prefix + i;
                    if (had[i]) PlayerPrefs.SetFloat(key, raw[i]);
                    else PlayerPrefs.DeleteKey(key);
                }
                PlayerPrefs.Save();
                Tunables.Load();
            }

            if (!crashed && bad.Count == 0)
                Debug.Log("[启动自检] OK   参数持久化：" + n + " 项全部往返一致");
            else if (!crashed)
            {
                _fail++;
                Debug.LogError("[启动自检] FAIL 参数持久化：" + string.Join("；", bad.ToArray()));
            }
        }

        /// <summary>19 个可改键位逐个写入再读回。键位直接存枚举整数，没有迁移步骤，也一起钉死。</summary>
        private static void CheckKeyBindingsRoundTrip()
        {
            const string prefix = "IronCrown.Key.";
            var actions = new List<GameAction>();
            foreach (GameAction a in KeyBindings.AllActions()) actions.Add(a);
            var had = new bool[actions.Count];
            var raw = new int[actions.Count];
            for (int i = 0; i < actions.Count; i++)
            {
                string key = prefix + actions[i];
                had[i] = PlayerPrefs.HasKey(key);
                raw[i] = had[i] ? PlayerPrefs.GetInt(key, -1) : -1;
            }

            int changed = 0;
            try
            {
                for (int i = 0; i < actions.Count; i++)
                {
                    KeyBindings.Set(actions[i], KeyCode.F13);
                    if (KeyBindings.Get(actions[i]) == KeyCode.F13) changed++;
                }
            }
            finally
            {
                for (int i = 0; i < actions.Count; i++)
                {
                    string key = prefix + actions[i];
                    if (had[i]) PlayerPrefs.SetInt(key, raw[i]);
                    else PlayerPrefs.DeleteKey(key);
                }
                PlayerPrefs.Save();
            }

            if (changed == actions.Count)
                Debug.Log("[启动自检] OK   键位持久化：" + changed + " 个动作全部读回");
            else
            {
                _fail++;
                Debug.LogError("[启动自检] FAIL 键位持久化：" + changed + "/" + actions.Count);
            }
        }

        /// <summary>
        /// 2026-12-16 回归：回放参数快照漏了 bool 的 AutoFormation。
        /// 它决定 IssueGroupMove 是否自动列阵；录像是关着它录的，回放时如果按当前设置跑，
        /// 阵位/移动轨迹就会分叉。2026-12-25 加 KiteMode（默认仅 AI）后一起验证入快照、
        /// 旧录像缺字段时的默认值，以及离开回放能把玩家自己的参数同步回来。
        /// 2026-12-27 再加空闲农民自动采集开关与金/木/石比例。
        /// </summary>
        private static void CheckReplayTuning()
        {
            string before = SimTuning.Snapshot();
            bool oldAuto = GameSettings.AutoFormation;
            int oldKite = GameSettings.KiteMode;
            bool oldGatherSetting = GameSettings.AutoGatherIdlePeasants;
            bool oldGatherSim = SimTuning.AutoGatherIdlePeasants;
            int[] oldWeights = (int[])SimTuning.AutoGatherWeight.Clone();
            int kiteTarget = oldKite == 2 ? 0 : 2;
            bool gatherTarget = !oldGatherSim;
            int[] weightTarget =
            {
                oldWeights[0] == 9 ? 8 : 9,
                oldWeights[1] == 2 ? 3 : 2,
                oldWeights[2] == 5 ? 4 : 5,
            };
            bool crashed = false;
            bool included = false, roundTrip = false, synced = false, legacyDefault = false;
            try
            {
                SimTuning.AutoFormation = !oldAuto;
                SimTuning.KiteMode = kiteTarget;
                SimTuning.AutoGatherIdlePeasants = gatherTarget;
                SimTuning.AutoGatherWeight[0] = weightTarget[0];
                SimTuning.AutoGatherWeight[1] = weightTarget[1];
                SimTuning.AutoGatherWeight[2] = weightTarget[2];
                string snap = SimTuning.Snapshot();
                included = snap.IndexOf("AutoFormation=") >= 0 && snap.IndexOf("KiteMode=") >= 0
                           && snap.IndexOf("AutoGatherIdlePeasants=") >= 0
                           && snap.IndexOf("AutoGatherWeight#0=") >= 0;
                SimTuning.AutoFormation = oldAuto;
                SimTuning.KiteMode = oldKite;
                SimTuning.AutoGatherIdlePeasants = oldGatherSim;
                SimTuning.AutoGatherWeight[0] = oldWeights[0];
                SimTuning.AutoGatherWeight[1] = oldWeights[1];
                SimTuning.AutoGatherWeight[2] = oldWeights[2];
                SimTuning.Restore(snap);
                roundTrip = SimTuning.AutoFormation == !oldAuto && SimTuning.KiteMode == kiteTarget
                            && SimTuning.AutoGatherIdlePeasants == gatherTarget
                            && SimTuning.AutoGatherWeight[0] == weightTarget[0]
                            && SimTuning.AutoGatherWeight[1] == weightTarget[1]
                            && SimTuning.AutoGatherWeight[2] == weightTarget[2];

                // 模拟退出回放：Sim 里是录像的参数，玩家设置仍是 oldAuto。
                GameSettings.AutoFormation = oldAuto;
                GameSettings.KiteMode = oldKite;
                GameSettings.AutoGatherIdlePeasants = !oldGatherSetting;
                SimTuning.AutoFormation = !oldAuto;
                SimTuning.KiteMode = kiteTarget;
                SimTuning.AutoGatherIdlePeasants = oldGatherSetting;
                BattleBootstrap.RestorePlayerTuning();
                synced = SimTuning.AutoFormation == oldAuto && SimTuning.KiteMode == oldKite
                         && SimTuning.AutoGatherIdlePeasants == !oldGatherSetting;

                // 0.241 之前录的录像没有 KiteMode 字段，回放必须落到新默认值"仅 AI"。
                SimTuning.KiteMode = 0;
                SimTuning.AutoGatherIdlePeasants = true;
                SimTuning.AutoGatherWeight[0] = 0;
                SimTuning.AutoGatherWeight[1] = 0;
                SimTuning.AutoGatherWeight[2] = 0;
                SimTuning.Restore("AutoFormation=1;");
                legacyDefault = SimTuning.KiteMode == 1 && !SimTuning.AutoGatherIdlePeasants;
                legacyDefault &= SimTuning.AutoGatherWeight[0] == 4
                                 && SimTuning.AutoGatherWeight[1] == 3
                                 && SimTuning.AutoGatherWeight[2] == 1;
            }
            catch (Exception e)
            {
                _fail++;
                crashed = true;
                Debug.LogError("[启动自检] 回放参数检查崩了：" + e);
            }
            finally
            {
                GameSettings.AutoFormation = oldAuto;
                GameSettings.KiteMode = oldKite;
                GameSettings.AutoGatherIdlePeasants = oldGatherSetting;
                SimTuning.AutoGatherWeight[0] = oldWeights[0];
                SimTuning.AutoGatherWeight[1] = oldWeights[1];
                SimTuning.AutoGatherWeight[2] = oldWeights[2];
                SimTuning.Restore(before);
            }

            if (crashed) return;
            if (included && roundTrip && synced && legacyDefault)
                Debug.Log("[启动自检] OK   回放参数：AutoFormation/KiteMode/AutoGatherIdlePeasants/AutoGatherWeight 入快照、往返、离开回放同步、旧录像默认值正确");
            else
            {
                _fail++;
                Debug.LogError("[启动自检] FAIL 回放参数：入快照=" + included
                               + " 往返=" + roundTrip + " 离开回放同步=" + synced
                               + " 旧录像默认=" + legacyDefault);
            }
        }

        /// <summary>2026-12-27 玩家：三方对局文件名/列表仍写 6v6、3v6。按联盟人数生成 6v6v6、3v6v6。</summary>
        private static void CheckReplayNaming()
        {
            bool ok = true;
            var h = new ReplayHeader { PerSide = 3, Sides = 0 };
            ok &= Replays.ModeLabel(h) == "3v3";

            h.Sides = 3;
            h.SideCounts[0] = 6; h.SideCounts[1] = 6; h.SideCounts[2] = 6;
            ok &= Replays.ModeLabel(h) == "6v6v6";

            h.SideCounts[0] = 3; h.SideCounts[1] = 6; h.SideCounts[2] = 6;
            ok &= Replays.ModeLabel(h) == "3v6v6";

            h.Sides = 2;
            h.SideCounts[0] = 3; h.SideCounts[1] = 6; h.SideCounts[2] = 0;
            ok &= Replays.ModeLabel(h) == "3v6";

            if (ok)
                Debug.Log("[启动自检] OK   回放命名：旧两方 3v3，三方 6v6v6 / 3v6v6，两方不等人数 3v6");
            else
            {
                _fail++;
                Debug.LogError("[启动自检] FAIL 回放命名：6v6v6/3v6v6/3v6/3v3 至少一项格式不对");
            }
        }

        /// <summary>
        /// 2026-12-25：性能档的硬件分档、worker 上限、规则解析、自定义 JSON 的缺项回退/clamp、
        /// 内置档画面预设，以及离开回放后能否把规则间隔同步回玩家档位。
        /// 自检本身在编辑器里运行，所以只验解析，不真的改编辑器 job worker。
        /// </summary>
        private static void CheckPerformanceProfile()
        {
            int oldProfile = GameSettings.ProfileIndex;
            bool oldMode = GameSettings.PerformanceMode;
            bool oldShadows = GameSettings.Shadows;
            int oldLabel = GameSettings.LabelMode;
            int oldRender = GameSettings.RenderStyle;
            int oldHd = GameSettings.HdBudgetIndex;
            int oldBuild = GameSettings.BuildStyle;
            int oldTerrain = GameSettings.TerrainLook;
            ShadowQuality oldShadowQuality = QualitySettings.shadows;
            string simBefore = SimTuning.Snapshot();
            bool oldFreeze = Tunables.FreezeSim;
            Func<float, bool> oldChanger = PerformanceProfile.MidMatchRuleChanger;
            bool oldAutoSimThrottle = GameSettings.AutoSimThrottle;
            int oldSimThrottleMin = GameSettings.SimThrottleMinIndex;
            bool oldSimEnabled = SimulationPacing.Enabled;
            float oldSimMinDilation = SimulationPacing.MinDilation;

            bool tiers = false, workers = false, rules = false;
            bool customClamp = false, customFallback = false, visualPresets = false, ruleSync = false;
            bool cliOverrides = false, cliLabel = false, gpuClassify = false, pacing = false;
            bool visualScaler = false, ruleGuard = false, throttle = false;
            try
            {
                tiers = PerformanceProfile.DetectTier(4, 8192) == PerformanceHardwareTier.Low
                     && PerformanceProfile.DetectTier(8, 16384) == PerformanceHardwareTier.Balanced
                     && PerformanceProfile.DetectTier(16, 32768) == PerformanceHardwareTier.High;
                workers = PerformanceProfile.WorkersFor(PerformanceHardwareTier.Low, 32, 31) == 4
                       && PerformanceProfile.WorkersFor(PerformanceHardwareTier.Balanced, 32, 31) == 8
                       && PerformanceProfile.WorkersFor(PerformanceHardwareTier.High, 32, 31) == 16
                       && PerformanceProfile.WorkersFor(PerformanceHardwareTier.High, 4, 2) == 2;

                GameSettings.ProfileIndex = PerformanceProfile.Low;
                GameSettings.PerformanceMode = true;
                float lowRule = PerformanceProfile.ResolveCurrent().AiThinkInterval;
                GameSettings.ProfileIndex = PerformanceProfile.Balanced;
                float balancedRule = PerformanceProfile.ResolveCurrent().AiThinkInterval;
                GameSettings.ProfileIndex = PerformanceProfile.High;
                float highRule = PerformanceProfile.ResolveCurrent().AiThinkInterval;
                GameSettings.PerformanceMode = false;
                float offRule = PerformanceProfile.ResolveCurrent().AiThinkInterval;
                rules = Mathf.Abs(lowRule - 1f) < 0.0001f
                     && Mathf.Abs(balancedRule - 0.75f) < 0.0001f
                     && Mathf.Abs(highRule - 0.5f) < 0.0001f
                     && Mathf.Abs(offRule - 0.5f) < 0.0001f;

                string path = PerformanceProfile.CustomFilePath;
                File.WriteAllText(path,
                    "{\"schema\":1,\"visual\":{\"renderStyle\":99,\"buildStyle\":99,\"terrainLook\":99,"
                    + "\"labelMode\":99,\"hdBudgetIndex\":99,\"shadows\":false},"
                    + "\"execution\":{\"maxWorkers\":999},\"rules\":{\"aiThinkInterval\":9}}");
                PerformanceProfile.ReloadCustom();
                PerformanceProfileData custom = PerformanceProfile.LoadCustom();
                customClamp = custom.visual.renderStyle == 2
                           && custom.visual.buildStyle == 2
                           && custom.visual.terrainLook == 3
                && custom.visual.labelMode == 3
                           && custom.visual.hdBudgetIndex == 2
                           && !custom.visual.shadows
                           && custom.execution.maxWorkers == PerformanceProfile.MaxCustomWorkers
                           && Mathf.Abs(custom.rules.aiThinkInterval - 2f) < 0.0001f;

                File.WriteAllText(path, "{\"visual\":{\"labelMode\":1}}");
                PerformanceProfile.ReloadCustom();
                PerformanceProfileData fallback = PerformanceProfile.LoadCustom();
                customFallback = fallback.schema == PerformanceProfile.SchemaVersion
                              && fallback.visual.renderStyle == 1
                              && fallback.visual.buildStyle == 0
                              && fallback.visual.terrainLook == 0
                              && fallback.visual.labelMode == 1
                              && fallback.visual.shadows
                              && fallback.visual.hdBudgetIndex == 0
                              && fallback.execution.maxWorkers == 0
                              && Mathf.Abs(fallback.rules.aiThinkInterval - 0.5f) < 0.0001f;

                GameSettings.ProfileIndex = PerformanceProfile.Low;
                GameSettings.PerformanceMode = true;
                PerformanceProfile.ApplySelectionVisuals(PerformanceProfile.Low);
                bool lowVisual = !GameSettings.Shadows
                              && GameSettings.LabelMode == 2
                              && GameSettings.RenderStyle == 0
                              && GameSettings.BuildStyle == 0
                              && GameSettings.TerrainLook == 2
                              && GameSettings.HdBudgetIndex == 0;
                GameSettings.ProfileIndex = PerformanceProfile.High;
                PerformanceProfile.ApplySelectionVisuals(PerformanceProfile.High);
                bool highVisual = GameSettings.Shadows
                               && GameSettings.LabelMode == 0
                               && GameSettings.RenderStyle == 1
                               && GameSettings.BuildStyle == 0
                               && GameSettings.TerrainLook == 0
                               && GameSettings.HdBudgetIndex == 0;
                visualPresets = lowVisual && highVisual;

                GameSettings.ProfileIndex = PerformanceProfile.Low;
                GameSettings.PerformanceMode = true;
                SimTuning.AiThinkInterval = 0.5f;
                BattleBootstrap.RestorePlayerTuning();
                ruleSync = Mathf.Abs(SimTuning.AiThinkInterval - 1f) < 0.0001f;

                // 对局中：规则变更必须经回调；回调拒绝时 SimTuning 不能被偷偷改掉。
                Tunables.FreezeSim = true;
                SimTuning.AiThinkInterval = 0.5f;
                bool hookCalled = false;
                PerformanceProfile.MidMatchRuleChanger = v =>
                {
                    hookCalled = Mathf.Abs(v - 1f) < 0.0001f;
                    return SimRuleGuard.ApplyRule(SimRuleGuard.RuleAiThinkInterval, v);
                };
                PerformanceProfile.ApplyRuntimeRules();
                bool hookApplied = hookCalled && Mathf.Abs(SimTuning.AiThinkInterval - 1f) < 0.0001f;
                SimTuning.AiThinkInterval = 0.5f;
                PerformanceProfile.MidMatchRuleChanger = v => false;
                PerformanceProfile.ApplyRuntimeRules();
                bool lockRejected = Mathf.Abs(SimTuning.AiThinkInterval - 0.5f) < 0.0001f;
                ruleGuard = hookApplied && lockRejected;
                PerformanceProfile.MidMatchRuleChanger = oldChanger;
                Tunables.FreezeSim = oldFreeze;

                PerformanceProfile.ApplyCommandLine(new[]
                {
                    "--perf-profile", "low", "--perf-mode", "on", "--job-workers", "3"
                });
                ResolvedPerformanceProfile cliLow = PerformanceProfile.ResolveCurrent();
                cliOverrides = cliLow.Requested == PerformanceProfile.Low
                            && cliLow.PerformanceMode
                            && cliLow.Workers == Mathf.Min(3, cliLow.WorkerMaximum)
                            && Mathf.Abs(cliLow.AiThinkInterval - 1f) < 0.0001f;
                PerformanceProfile.ApplyCommandLine(new[]
                {
                    "--perf-profile=high", "--perf-mode=off", "--label-mode=all",
                    "--time-dilation=off", "--visual-scaler=off",
                    "--run-in-background=off"
                });
                ResolvedPerformanceProfile cliHigh = PerformanceProfile.ResolveCurrent();
                cliOverrides = cliOverrides
                            && cliHigh.Requested == PerformanceProfile.High
                            && !cliHigh.PerformanceMode
                            && Mathf.Abs(cliHigh.AiThinkInterval - 0.5f) < 0.0001f
                            && PerformanceProfile.CliTimeDilation == 0
                            && PerformanceProfile.CliVisualScaler == 0
                            && PerformanceProfile.CliRunInBackground == 0
                            && !PerformanceProfile.EffectiveRunInBackground
                            && !PerformanceProfile.EffectiveTimeDilation;
                GameSettings.LabelMode = 0;
                PerformanceProfile.ApplyStartupVisuals();
                cliLabel = GameSettings.LabelMode == (int)LabelMode.All;

                // 自动模拟减速：无命令行覆盖时按存档开关/下限生效，选择后立刻应用。
                PerformanceProfile.ResetCommandLineOverrides();
                GameSettings.AutoSimThrottle = false;
                GameSettings.SimThrottleMinIndex = 2;
                PerformanceProfile.ApplyRuntime();
                bool throttleOff = !SimulationPacing.Enabled
                                && Mathf.Abs(SimulationPacing.MinDilation - 0.5f) < 0.0001f;
                GameSettings.AutoSimThrottle = true;
                GameSettings.SimThrottleMinIndex = 3;
                PerformanceProfile.ApplyRuntime();
                bool throttleOn = SimulationPacing.Enabled
                               && Mathf.Abs(SimulationPacing.MinDilation - 0.75f) < 0.0001f;
                throttle = throttleOff && throttleOn;
                GameSettings.AutoSimThrottle = oldAutoSimThrottle;
                GameSettings.SimThrottleMinIndex = oldSimThrottleMin;
                PerformanceProfile.ApplyRuntime();

                gpuClassify = PerformanceProfile.ClassifyGpu("Intel(R) UHD Graphics 620")
                                  == GpuHardwareKind.Integrated
                           && PerformanceProfile.ClassifyGpu("NVIDIA GeForce RTX 3060")
                                  == GpuHardwareKind.Discrete
                           && PerformanceProfile.ClassifyGpu("AMD Radeon(TM) Graphics")
                                  == GpuHardwareKind.Integrated
                           && PerformanceProfile.ClassifyGpu("AMD Radeon RX 6800 XT")
                                  == GpuHardwareKind.Discrete
                           && PerformanceProfile.ClassifyGpu("")
                                  == GpuHardwareKind.Unknown;

                SimulationPacing.Reset();
                float dSlow = SimulationPacing.ComputeDilation(70f, 1f);
                float dFast = SimulationPacing.ComputeDilation(10f, 1f);
                float dMin = SimulationPacing.ComputeDilation(100f, 2f);
                pacing = Mathf.Abs(dSlow - 0.6071428f) < 0.002f
                      && Mathf.Abs(dFast - 1f) < 0.0001f
                      && Mathf.Abs(dMin - SimulationPacing.MinDilation) < 0.0001f
                      && Mathf.Abs(SimulationPacing.ComputeDilation(0f, 1f) - 1f) < 0.0001f;

                VisualQualityScaler.Reset();
                bool budgets = VisualQualityScaler.LabelBudgetForLevel(0) == 160
                            && VisualQualityScaler.LabelBudgetForLevel(1) == 120
                            && VisualQualityScaler.LabelBudgetForLevel(2) == 80;
                bool pressure = !VisualQualityScaler.IsPressure(20f, 4f)
                             && VisualQualityScaler.IsPressure(21f, 5f)
                             && !VisualQualityScaler.IsPressure(21f, 1f);
                VisualQualityScaler.Observe(30f, 10f);
                bool firstBadWindow = VisualQualityScaler.Level == 0;
                VisualQualityScaler.Observe(30f, 10f);
                bool steppedDown = VisualQualityScaler.Level == 1
                                && VisualQualityScaler.LabelBudget == 120;
                VisualQualityScaler.Observe(10f, 1f);
                VisualQualityScaler.Observe(10f, 1f);
                VisualQualityScaler.Observe(10f, 1f);
                VisualQualityScaler.Observe(10f, 1f);
                visualScaler = budgets && pressure && firstBadWindow && steppedDown
                            && VisualQualityScaler.Level == 0;
            }
            finally
            {
                GameSettings.ProfileIndex = oldProfile;
                GameSettings.PerformanceMode = oldMode;
                GameSettings.Shadows = oldShadows;
                GameSettings.LabelMode = oldLabel;
                GameSettings.RenderStyle = oldRender;
                GameSettings.HdBudgetIndex = oldHd;
                GameSettings.BuildStyle = oldBuild;
                GameSettings.TerrainLook = oldTerrain;
                GameSettings.AutoSimThrottle = oldAutoSimThrottle;
                GameSettings.SimThrottleMinIndex = oldSimThrottleMin;
                PerformanceProfile.ResetCommandLineOverrides();
                SimulationPacing.Reset();
                SimulationPacing.Enabled = oldSimEnabled;
                SimulationPacing.MinDilation = oldSimMinDilation;
                VisualQualityScaler.Enabled = true;
                VisualQualityScaler.Reset();
                QualitySettings.shadows = oldShadowQuality;
                SimTuning.Restore(simBefore);
                PerformanceProfile.MidMatchRuleChanger = oldChanger;
                Tunables.FreezeSim = oldFreeze;
            }

            if (tiers && workers && rules && customClamp && customFallback && visualPresets && ruleSync
                && cliOverrides && cliLabel && gpuClassify && pacing && visualScaler && ruleGuard
                && throttle)
                Debug.Log("[启动自检] OK   性能档：硬件分档/worker 上限/规则解析/自定义 JSON/画面预设/回放恢复/命令行覆盖/GPU 类型识别/时间膨胀计算/自动减速设置/视觉自适应/规则守卫都正常");
            else
            {
                _fail++;
                Debug.LogError("[启动自检] FAIL 性能档：分档=" + tiers + " worker=" + workers
                               + " 规则=" + rules + " 自定义clamp=" + customClamp
                               + " 缺项回退=" + customFallback + " 画面预设=" + visualPresets
                               + " 规则守卫=" + ruleGuard
                               + " 回放恢复=" + ruleSync + " 命令行=" + cliOverrides
                               + " 命令行标签=" + cliLabel + " GPU=" + gpuClassify
                               + " 时间膨胀=" + pacing + " 自动减速设置=" + throttle
                               + " 视觉自适应=" + visualScaler);
            }
        }

        private static void SameInt(List<string> bad, string name, int got, int want)
        {
            if (got != want) bad.Add(name + " 期望 " + want + " 实得 " + got);
        }

        private static void SameBool(List<string> bad, string name, bool got, bool want)
        {
            if (got != want) bad.Add(name + " 期望 " + want + " 实得 " + got);
        }

        private static void SameFloat(List<string> bad, string name, float got, float want)
        {
            if (Mathf.Abs(got - want) > Mathf.Max(1e-4f, Mathf.Abs(want) * 1e-5f))
                bad.Add(name + " 期望 " + want.ToString("0.####") + " 实得 " + got.ToString("0.####"));
        }

        private sealed class SettingsSnapshot
        {
            public float Volume;
            public bool Shadows, Minimap, MinimapRotate, Fullscreen, Fog, RecordReplays, AutoFormation;
            public int LabelMode, SpeedIndex, MapSize, ResourceIndex, MapPreset;
            public int MultiMapSlot;
            public int Sides;
            public int[] SideCounts = new int[3];
            public int[] SideDifficulties = new int[3];
            public int AiPersona, HealMode, KiteMode, RegenMode, RepairMode;
            public int ProfileIndex;
            public bool PerformanceMode;
            public bool RunInBackground;
            public bool PathReuse;
            public bool AutoVisualQuality;
            public bool AutoGatherIdlePeasants;
            public bool AutoSimThrottle;
            public bool LabelAvoid, ShowDebugInfo, ClearBodyFont, LightReport;
            public int SimThrottleMinIndex;
            public int RenderStyle, BuildStyle, TerrainLook, MusicMode, WindowSizeIndex, UiScaleIndex;
            public int HdBudgetIndex;
            public float SpeedValue;

            public static SettingsSnapshot Capture()
            {
                return new SettingsSnapshot
                {
                    Volume = GameSettings.Volume,
                    Shadows = GameSettings.Shadows,
                    Minimap = GameSettings.Minimap,
                    MinimapRotate = GameSettings.MinimapRotate,
                LabelMode = GameSettings.LabelMode,
                LabelAvoid = GameSettings.LabelAvoid,
                ShowDebugInfo = GameSettings.ShowDebugInfo,
                ClearBodyFont = GameSettings.ClearBodyFont,
                LightReport = GameSettings.LightReport,
                    SpeedIndex = GameSettings.SpeedIndex,
                    SpeedValue = GameSettings.SpeedValue,
                    Fullscreen = GameSettings.Fullscreen,
                    MapSize = GameSettings.MapSize,
                    ResourceIndex = GameSettings.ResourceIndex,
                    Fog = GameSettings.Fog,
                    MapPreset = GameSettings.MapPreset,
                    MultiMapSlot = GameSettings.MultiMapSlot,
                    Sides = GameSettings.Sides,
                    SideCounts = (int[])GameSettings.SideCounts.Clone(),
                    SideDifficulties = (int[])GameSettings.SideDifficulties.Clone(),
                    AiPersona = GameSettings.AiPersona,
                    RecordReplays = GameSettings.RecordReplays,
                    HealMode = GameSettings.HealMode,
                    AutoFormation = GameSettings.AutoFormation,
                    KiteMode = GameSettings.KiteMode,
                    ProfileIndex = GameSettings.ProfileIndex,
                    PerformanceMode = GameSettings.PerformanceMode,
                    RunInBackground = GameSettings.RunInBackground,
                    PathReuse = GameSettings.PathReuse,
                    AutoVisualQuality = GameSettings.AutoVisualQuality,
                    AutoGatherIdlePeasants = GameSettings.AutoGatherIdlePeasants,
                    AutoSimThrottle = GameSettings.AutoSimThrottle,
                    SimThrottleMinIndex = GameSettings.SimThrottleMinIndex,
                    RegenMode = GameSettings.RegenMode,
                    RepairMode = GameSettings.RepairMode,
                    RenderStyle = GameSettings.RenderStyle,
                    HdBudgetIndex = GameSettings.HdBudgetIndex,
                    BuildStyle = GameSettings.BuildStyle,
                    TerrainLook = GameSettings.TerrainLook,
                    MusicMode = GameSettings.MusicMode,
                    WindowSizeIndex = GameSettings.WindowSizeIndex,
                    UiScaleIndex = GameSettings.UiScaleIndex,
                };
            }

            public void Apply()
            {
                GameSettings.Volume = Volume;
                GameSettings.Shadows = Shadows;
                GameSettings.Minimap = Minimap;
                GameSettings.MinimapRotate = MinimapRotate;
                GameSettings.LabelMode = LabelMode;
                GameSettings.LabelAvoid = LabelAvoid;
                GameSettings.ShowDebugInfo = ShowDebugInfo;
                GameSettings.ClearBodyFont = ClearBodyFont;
                GameSettings.LightReport = LightReport;
                GameSettings.SpeedIndex = SpeedIndex;
                GameSettings.SpeedValue = SpeedValue;
                GameSettings.Fullscreen = Fullscreen;
                GameSettings.MapSize = MapSize;
                GameSettings.ResourceIndex = ResourceIndex;
                GameSettings.Fog = Fog;
                GameSettings.MapPreset = MapPreset;
                GameSettings.MultiMapSlot = MultiMapSlot;
                GameSettings.Sides = Sides;
                for (int s = 0; s < 3; s++)
                {
                    GameSettings.SideCounts[s] = SideCounts[s];
                    GameSettings.SideDifficulties[s] = SideDifficulties[s];
                }
                GameSettings.AiPersona = AiPersona;
                GameSettings.RecordReplays = RecordReplays;
                GameSettings.HealMode = HealMode;
                GameSettings.AutoFormation = AutoFormation;
                GameSettings.KiteMode = KiteMode;
                GameSettings.ProfileIndex = ProfileIndex;
                GameSettings.PerformanceMode = PerformanceMode;
                GameSettings.RunInBackground = RunInBackground;
                GameSettings.PathReuse = PathReuse;
                GameSettings.AutoVisualQuality = AutoVisualQuality;
                GameSettings.AutoGatherIdlePeasants = AutoGatherIdlePeasants;
                GameSettings.AutoSimThrottle = AutoSimThrottle;
                GameSettings.SimThrottleMinIndex = SimThrottleMinIndex;
                GameSettings.RegenMode = RegenMode;
                GameSettings.RepairMode = RepairMode;
                GameSettings.RenderStyle = RenderStyle;
                GameSettings.HdBudgetIndex = HdBudgetIndex;
                GameSettings.BuildStyle = BuildStyle;
                GameSettings.TerrainLook = TerrainLook;
                GameSettings.MusicMode = MusicMode;
                GameSettings.WindowSizeIndex = WindowSizeIndex;
                GameSettings.UiScaleIndex = UiScaleIndex;
            }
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

                // 2026-12-13：大地图上限 256（第 17 轮把 MapSizes 扩到 256）
                fog.Rebind(World.CreateDefault(256));
                Check(fog.TextureSize == 256, "重绑到 256×256（新上限）也正常（实际 " + fog.TextureSize + "）");
                if (fog.QuadExtent > 0f)
                    Check(Mathf.Approximately(fog.QuadExtent, 256f), "迷雾平面放大到 256（实际 " + fog.QuadExtent + "）");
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
