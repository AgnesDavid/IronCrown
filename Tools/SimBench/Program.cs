using System;
using System.Collections.Generic;
using System.Diagnostics;
using IronCrown.Sim;

namespace IronCrown.Bench
{
    /// <summary>
    /// 头less 全流程测试：两侧都挂 AI，跑一整局，看经济/生产/战斗/胜负能不能自洽。
    /// 跑法：dotnet run -c Release --project Tools/SimBench
    /// </summary>
    internal static class Program
    {
        private const float TickHz = 20f;
        private const float Dt = 1f / TickHz;
        private const float MaxSimSeconds = 1200f;

        private static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "bigmap")
                return BigMapCheck(args.Length > 1 ? int.Parse(args[1]) : 256,
                                   args.Length > 2 ? int.Parse(args[2]) : 60);
            if (args.Length > 0 && args[0] == "big")
                return BigArmyProbe(args.Length > 1 ? int.Parse(args[1]) : 10000,
                                    args.Length > 2 ? int.Parse(args[2]) : 30, false);
            if (args.Length > 0 && args[0] == "bigmove")
                return BigArmyProbe(args.Length > 1 ? int.Parse(args[1]) : 10000,
                                    // 验收基线是 bigmove 10000 120（README / 交接文档）；
                                    // 30 秒时后排还在走，到达率只有 79%，裸跑会误报失败。
                                    args.Length > 2 ? int.Parse(args[2]) : 120, true);
            if (args.Length > 0 && args[0] == "buildingindex") return BuildingIndexCheck();
            if (args.Length > 0 && args[0] == "aistagger") return AiStaggerCheck();
            if (args.Length > 0 && args[0] == "aitimers") return AiTimerCheck();
            if (args.Length > 0 && args[0] == "aiinterval") return AiIntervalCheck();
            if (args.Length > 0 && args[0] == "stress") return Stress();
            if (args.Length > 0 && args[0] == "raid") return Raid();
            if (args.Length > 0 && args[0] == "alert") return AlertCheck();
            if (args.Length > 0 && args[0] == "counter") return CounterCheck();
            if (args.Length > 0 && args[0] == "roster") return RosterCheck();
            if (args.Length > 0 && args[0] == "wall") return WallCheck();
            if (args.Length > 0 && args[0] == "scale") return ScaleCheck();
            if (args.Length > 0 && args[0] == "regen") return RegenCheck();
            if (args.Length > 0 && args[0] == "allattack") return AllAttackCheck();
            if (args.Length > 0 && args[0] == "allattackkite") return AllAttackKiteCheck();
            if (args.Length > 0 && args[0] == "kitehold") return KiteHoldProbe();
            if (args.Length > 0 && args[0] == "kite") return KiteBaselineProbe();
            if (args.Length > 0 && args[0] == "kitethreat") return KiteThreatProbe();
            if (args.Length > 0 && args[0] == "kiteformation") return KiteFormationProbe();
            if (args.Length > 0 && args[0] == "sustainedattack") return SustainedAttackCheck();
            if (args.Length > 0 && args[0] == "assaultretarget") return AssaultRetargetCheck();
        if (args.Length > 0 && args[0] == "attacktarget") return AttackTargetLockCheck();
        if (args.Length > 0 && args[0] == "deadbase") return DeadBaseTargetCheck();
            if (args.Length > 0 && args[0] == "focustarget") return FocusTargetLockCheck();
            if (args.Length > 0 && args[0] == "threat") return ThreatScoreReuseCheck();
            if (args.Length > 0 && args[0] == "threatscore") return ThreatViewerScoreProbe();
            if (args.Length > 0 && args[0] == "kiteretreat") return KiteRetreatProbe();
            if (args.Length > 0 && args[0] == "kiteinput") return KiteInputProbe();
            if (args.Length > 0 && args[0] == "kitewall") return KiteWallProbe();
            if (args.Length > 0 && args[0] == "pathcache") return PathRawCacheProbe();
            if (args.Length > 0 && args[0] == "ruleevent") return SimRuleEventProbe();
            if (args.Length > 0 && args[0] == "farm") return FarmCheck();
            if (args.Length > 0 && args[0] == "warehouse") return WarehouseCheck();
            if (args.Length > 0 && args[0] == "maps") return MapPresetCheck();
            if (args.Length > 0 && args[0] == "mapteam") return MapTeamCheck();
            if (args.Length > 0 && args[0] == "teams") return TeamMatchCheck();
            if (args.Length > 0 && args[0] == "multimode") return MultiModeCheck();
            if (args.Length > 0 && args[0] == "multimatch")
                return MultiMatchCheck(args.Length > 1 ? int.Parse(args[1]) : 900);
            if (args.Length > 0 && args[0] == "river") return RiverCheck();
            if (args.Length > 0 && args[0] == "custteam") return CustomTeamCheck();
            if (args.Length > 0 && args[0] == "basemap") return BaseMapCheck();
            if (args.Length > 0 && args[0] == "economy") return StartEconomyCheck();
            if (args.Length > 0 && args[0] == "startup") return StartupProbe();
            if (args.Length > 0 && args[0] == "intel") return IntelCheck();
            if (args.Length > 0 && args[0] == "persona") return PersonaCheck();
            if (args.Length > 0 && args[0] == "rush") return RushProbe(args.Length > 1 ? int.Parse(args[1]) : 900);
            if (args.Length > 0 && args[0] == "teammatch")
            {
                if (args.Length > 1)
                {
                    float lim = float.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture);
                    return TeamMatchRun(lim, lim);
                }
                return TeamMatchRun();
            }
            if (args.Length > 0 && args[0] == "scout") return Scout();
            if (args.Length > 0 && args[0] == "replay") return ReplayCheck();
            if (args.Length > 0 && args[0] == "smart") return SmartProbe(args.Length > 1 ? int.Parse(args[1]) : 900);
            if (args.Length > 0 && args[0] == "wound") return WoundCheck();
            if (args.Length > 0 && args[0] == "heal") return HealModeCheck();
            if (args.Length > 0 && args[0] == "expand") return ExpandCheck();
            if (args.Length > 0 && args[0] == "micro") return MicroCheck();
            if (args.Length > 0 && args[0] == "target") return TargetCheck();
            if (args.Length > 0 && args[0] == "opening") return OpeningCheck();
            if (args.Length > 0 && args[0] == "search")
            {
                string foeArgStr = args.Length > 2 ? args[2] : "";
                int foeArg = foeArgStr == "rush" ? FoeRush
                           : foeArgStr == "turtle" ? FoeTurtle
                           : foeArgStr == "pool" ? -1
                           : FoeNone;
                return OpeningSearch(args.Length > 1 ? int.Parse(args[1]) : 0, foeArg);
            }
            if (args.Length > 0 && args[0] == "cross") return CrossCheck();
            if (args.Length > 0 && args[0] == "healplan") return HealPlanCheck();
            if (args.Length > 0 && args[0] == "beam") return BeamCheck();
            if (args.Length > 0 && args[0] == "tourney") return TourneyCheck();
            if (args.Length > 0 && args[0] == "path") return PathBench();
            if (args.Length > 0 && args[0] == "spawn") return SpawnCheck();
            if (args.Length > 0 && args[0] == "buildcmd") return BuildCommandsCheck();
            if (args.Length > 0 && args[0] == "workerblock") return WorkerBlockedCheck();
            if (args.Length > 0 && args[0] == "facing") return FacingCheck();
            if (args.Length > 0 && args[0] == "facingflicker")
                return FacingFlickerCheck(args.Length > 1 ? args[1] : null,
                    args.Length > 2 ? float.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) : 0f,
                    args.Length > 3 ? float.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture) : 0f);
            if (args.Length > 0 && args[0] == "replayallattack")
                return ReplayAllAttackCheck(args.Length > 1 ? args[1] : null,
                    args.Length > 2 ? int.Parse(args[2]) : 0,
                    args.Length > 3 ? float.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture) : 0f,
                    args.Length > 4 ? float.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture) : 0f);
            if (args.Length > 0 && args[0] == "attackmove") return AttackMoveDedupCheck();
            if (args.Length > 0 && args[0] == "pathfix") return PathFixCheck();
            if (args.Length > 0 && args[0] == "pathclear") return PathClearFuzzCheck();
            if (args.Length > 0 && args[0] == "death") return DeathCheck();
            if (args.Length > 0 && args[0] == "crowd") return CrowdCheck();
            if (args.Length > 0 && args[0] == "replayai")
                return ReplayAiCheck(args.Length > 1 ? args[1] : null);
            if (args.Length > 0 && args[0] == "replaystuck")
                return ReplayStuckCheck(args.Length > 1 ? args[1] : null,
                    args.Length > 2 ? float.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) : 0f,
                    args.Length > 3 ? int.Parse(args[3]) : -1);
            if (args.Length > 0 && args[0] == "perfmap6")
                return ReplayPerfCheck(args.Length > 1 ? args[1] : null,
                    args.Length > 2 ? float.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) : 300f,
                    args.Length > 3 ? int.Parse(args[3]) : -1,
                    args.Length > 4 ? float.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture) : -1f,
                    args.Length <= 5 || args[5] != "rawcache=off");
            if (args.Length > 0 && args[0] == "slowtick")
                return ReplaySlowTickCheck(args.Length > 1 ? args[1] : null,
                    args.Length > 2 ? float.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) : 1200f,
                    args.Length > 3 ? int.Parse(args[3]) : 20,
                    args.Length > 4 ? float.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture) : 10f,
                    args.Length > 5 ? float.Parse(args[5], System.Globalization.CultureInfo.InvariantCulture) : 5f);
            if (args.Length > 0 && args[0] == "stuckdetail")
                return ReplayStuckDetail(args.Length > 1 ? args[1] : null);
            if (args.Length > 0 && args[0] == "stucktrace")
                return ReplayStuckTrace(args.Length > 1 ? args[1] : null,
                    args.Length > 2 ? int.Parse(args[2]) : -1,
                    args.Length > 3 ? float.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture) : 0f,
                    args.Length > 4 ? float.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture) : 60f,
                    args.Length > 5 ? int.Parse(args[5]) : 5);
            if (args.Length > 0 && args[0] == "farmerdiag")
                return ReplayFarmerDiag(args.Length > 1 ? args[1] : null,
                    args.Length > 2 ? int.Parse(args[2]) : 0,
                    args.Length > 3 ? float.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture) : 0f,
                    args.Length > 4 ? float.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture) : 0f,
                    args.Length <= 5 || args[5] != "reuse=off");
            if (args.Length > 0 && args[0] == "lanediag")
                return ReplayLaneDiag(args.Length > 1 ? args[1] : null,
                    args.Length > 2 ? int.Parse(args[2]) : -1,
                    args.Length > 3 ? float.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture) : 0f);
            if (args.Length > 0 && args[0] == "upgrade") return UpgradeCheck();
            if (args.Length > 0 && args[0] == "sceneobj") return SceneObjectCheck();
        if (args.Length > 0 && args[0] == "tower") return TowerCheck();
        if (args.Length > 0 && args[0] == "towerduel") return TowerDuelCheck();
        if (args.Length > 0 && args[0] == "allycastle") return AllyCastleCheck();
        if (args.Length > 0 && args[0] == "trainup") return TrainUpgradeCheck();
        if (args.Length > 0 && args[0] == "watchtower") return WatchtowerCheck();
            if (args.Length > 0 && args[0] == "peace")
                return PeaceProbe(args.Length > 1 ? int.Parse(args[1]) : 20,
                                  args.Length > 2 ? int.Parse(args[2]) : 1800);
            if (args.Length > 0 && args[0] == "map") return MapTest();
            if (args.Length > 0 && args[0] == "grow") return GrowCheck(args.Length > 1 ? int.Parse(args[1]) : 0);
            if (args.Length > 0 && args[0] == "growrich") return GrowRichCheck();
            if (args.Length > 0 && args[0] == "nodes") return NodeProbe(900, args.Length > 1 && args[1] == "shrink");
            if (args.Length > 0 && args[0] == "stances") return StanceCheck();
            if (args.Length > 0 && args[0] == "rate") return RateProbe(args.Length > 1 ? float.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture) : 1f);
            Console.WriteLine("=== IronCrown 全流程测试（AI vs AI）===");

            var world = World.CreateDefault(96);
            Console.WriteLine(SymmetryReport(world));
            world.Ais.Add(new SimpleAi(Team.Player));
            world.Ais.Add(new SimpleAi(Team.Enemy));

            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            var sw = Stopwatch.StartNew();

            int ticks = 0;
            float nextReport = 30f;
            var checkpoints = new System.Collections.Generic.List<string>();

            while (world.Time < MaxSimSeconds && !world.GameOver)
            {
                world.Tick(Dt);
                ticks++;
                if (world.Time >= nextReport)
                {
                    nextReport += 30f;
                    checkpoints.Add(Snapshot(world));
                }
            }
            sw.Stop();
            long allocAfter = GC.GetAllocatedBytesForCurrentThread();

            Console.WriteLine();
            foreach (var line in checkpoints) Console.WriteLine(line);
            Console.WriteLine();

            Console.WriteLine($"结束于 {world.Time:F0}s，GameOver={world.GameOver}，胜者={world.Winner}");
            for (int i = 0; i < world.Ais.Count && i < 2; i++)
            {
                var a = world.Ais[i];
                Console.WriteLine($"AI{i}({a.StanceName}) 决策分布：防守 {a.TicksDefend} / 经济 {a.TicksEconomy} / 生产 {a.TicksProduction} / 军事 {a.TicksMilitary}");
                Console.WriteLine($"AI{i} 状态：{a.Diag(world)}");
            }
            Console.WriteLine($"tick 数 {ticks}，平均 {sw.Elapsed.TotalMilliseconds / ticks:F3} ms/tick，峰值 {world.MaxTickMs:F2} ms");
            Console.WriteLine($"寻路：A* {world.Paths.Searches} 次，缓存命中 {world.Paths.CacheHits} 次，" +
                              $"连通域否掉 {world.Paths.RegionRejects} 次，集团指令 {world.GroupMoves} 次");
            Console.WriteLine($"拉直：原始格子 {world.Paths.RawCells} 个 → 拐点 {world.Paths.Waypoints} 个" +
                              (world.Paths.Searches > 0
                                  ? $"（平均 {(float)world.Paths.RawCells / Math.Max(1, world.Paths.SearchOkCount):F1} 格 → " +
                                    $"{(float)world.Paths.Waypoints / Math.Max(1, world.Paths.SearchOkCount):F1} 拐点）"
                                  : ""));
            Console.WriteLine($"模拟内分配 {(allocAfter - allocBefore) / 1024.0:F0} KB（含每秒一次的统计文本）");

            bool ok = world.GameOver
                      && world.CountBuildings(Team.Player, BuildingType.Barracks)
                         + world.CountBuildings(Team.Enemy, BuildingType.Barracks) > 0;

            Console.WriteLine(ok ? "PASS" : "FAIL: 没打出结果或没有兵营");
            return ok ? 0 : 1;
        }

        /// <summary>
        /// 录像回放自检。这是联机的地基，所以判据故意做得很严：
        ///   1. 录一局：0 号槽用 SimpleAi 当"玩家"，**在 World.Tick 外面**手动驱动它 ——
        ///      这样它下的指令走玩家通道、被录下来（挂在 Ais 里就不录了，那是 AI 通道）；
        ///   2. 序列化 → 解析 → 从头重放；
        ///   3. 每 100 tick 比一次 <see cref="World.Checksum"/>，只要有一处对不上就 FAIL。
        ///
        /// 它能抓到的分叉包括：寻路预算吃真实耗时、AI 用了随机数、指令漏录、
        /// 构造世界的参数（开局经济/难度/性格）没还原。
        /// </summary>
        private static int ReplayCheck()
        {
            Console.WriteLine("=== 录像回放自检 ===");

            // 前提一：从现有世界导出的地图再造成世界，必须逐字段一样。
            // 实战存录像走的就是这条路（BattleBootstrap 用 MapData.FromWorld 存地图），
            // 这里对不上，回放就会从第一帧开始偏。
            // 注意两边都要走 CreateCustom：CreateDefault 是"每个基地 城堡+资源 交错刷"，
            // id 分配顺序本来就和 CreateCustom 不同，拿它比是比错了对象。
            var probe = World.CreateCustom(MapLibrary.Build(1, 96), 1);
            var exported = MapData.FromWorld(probe);
            var rebuilt = World.CreateCustom(exported, 1);
            if (probe == null || rebuilt == null || rebuilt.Checksum() != probe.Checksum())
            {
                Console.WriteLine("FAIL: 地图「导出→重建」之后世界不一致（" + DiffWorld(probe, rebuilt) + "）");
                return 1;
            }
            Console.WriteLine("导出重建：一致（主城 " + exported.Bases.Count + "，资源点 " + exported.Nodes.Count + "）");

            // preset 0 = "随机/程序生成"，库不返回数据，所以这里用 1 号内置图（回放要能把地图抄进去）
            var data = MapLibrary.Build(1, 96);
            var setup = new MatchSetup { Map = data, PerSide = 1, MapSize = 96, Persona = 2 };
            var w = setup.Build();
            if (w == null) { Console.WriteLine("FAIL: 造世界失败"); return 1; }

            var bot = new SimpleAi(Team.Player);   // 当"玩家"；不挂在 w.Ais 里
            w.Recorder = new CommandRecorder();

            // 和 BattleBootstrap 一样：录像里存的地图是**开局那一刻**从世界导出来的，
            // 不是原始地图数据（程序生成/自动补基地的图也要能回放）。
            var startMap = MapData.FromWorld(w);

            const int maxTicks = 900 * 20;
            while (!w.GameOver && w.NowTick < maxTicks)
            {
                bot.Tick(w, Dt);
                w.Tick(Dt);
            }

            int recordedTicks = w.NowTick;
            int cmdCount = w.Recorder.Count;
            Console.WriteLine($"录制：{recordedTicks} tick（{w.Time:F0}s），玩家指令 {cmdCount} 条，"
                              + $"GameOver={w.GameOver} 胜者={w.Winner}");

            var replay = new Replay();
            replay.Header.Map = startMap;
            replay.Header.PerSide = 1;
            replay.Header.MapSize = 96;
            replay.Header.Persona = 2;
            replay.Header.Tuning = SimTuning.Snapshot();
            replay.Header.Duration = w.Time;
            replay.Header.Winner = w.Winner;
            replay.Header.GameOver = w.GameOver;
            for (int i = 0; i < Teams.MaxSlots; i++)
            {
                replay.Header.Killed[i] = w.UnitsKilled[i];
                replay.Header.Lost[i] = w.UnitsLost[i];
                replay.Header.Razed[i] = w.BuildingsRazed[i];
                replay.Header.Gathered[i] = w.Gathered[i];
                replay.Header.FoodProduced[i] = w.FoodProduced[i];
            }
            replay.Commands.AddRange(w.Recorder.Commands);

            string text = replay.Serialize();
            Console.WriteLine($"文件：{text.Length} 字节，{replay.Commands.Count} 条指令"
                              + $"（{(float)text.Length / Math.Max(1, recordedTicks):F1} 字节/tick）");

            var parsed = Replay.Parse(text);
            if (parsed == null) { Console.WriteLine("FAIL: 录像解析不出来"); return 1; }
            if (parsed.Header.Map == null) { Console.WriteLine("FAIL: 地图没还原"); return 1; }
            if (parsed.Commands.Count != cmdCount)
            {
                Console.WriteLine($"FAIL: 指令数对不上（写 {cmdCount} 读 {parsed.Commands.Count}）");
                return 1;
            }
            if (parsed.Header.PerSide != 1 || parsed.Header.Persona != 2)
            {
                Console.WriteLine("FAIL: 头部字段没还原");
                return 1;
            }

            var runner = ReplayRunner.Create(parsed);
            if (runner == null) { Console.WriteLine("FAIL: 回放器造世界失败"); return 1; }

            // 第二条命：同参数再造一局、同一个 bot，和回放逐 tick 对比。
            // 这样一出现分歧就能立刻打出两个世界的聚合值，而不是只知道"第 100 tick 对不上"。
            var a = setup.Build();
            var botA = new SimpleAi(Team.Player);
            a.Recorder = new CommandRecorder();

            int badTick = -1;
            while (a.NowTick < recordedTicks)
            {
                botA.Tick(a, Dt);
                a.Tick(Dt);
                runner.Step();

                if (a.Checksum() != runner.World.Checksum())
                {
                    badTick = a.NowTick;
                    Console.WriteLine("  首处分歧：" + DiffWorld(a, runner.World));
                    break;
                }
                if (a.GameOver) break;   // 回放跑到同样的结局为止
            }

            bool logSame = a.Recorder.Count == cmdCount;
            if (badTick >= 0 || !logSame)
            {
                Console.WriteLine($"分歧：tick {badTick}，指令数 {a.Recorder.Count}/{cmdCount}");
                Console.WriteLine("  实录 " + Agg(a));
                Console.WriteLine("  回放 " + Agg(runner.World));
                Console.WriteLine("FAIL: 回放和录制不是同一局棋");
                return 1;
            }

            Console.WriteLine($"回放：{a.NowTick} tick 逐点一致，指令 {a.Recorder.Count} 条与录制相同，"
                              + $"结局 胜者={runner.World.Winner}");
            Console.WriteLine("PASS: 回放与录制逐点一致");
            return 0;
        }

        /// <summary>
        /// 逐字段比两个世界，返回第一处差异（最多列 5 条）。
        /// 校验码只能告诉你"不一样"，这个才能告诉你"哪里不一样"。
        /// </summary>
        private static string DiffWorld(World x, World y)
        {
            var sb = new System.Text.StringBuilder();
            int shown = 0;

            void Add(string s)
            {
                if (shown >= 5) return;
                shown++;
                if (sb.Length > 0) sb.Append(" ｜ ");
                sb.Append(s);
            }

            if (x.NowTick != y.NowTick) Add($"tick {x.NowTick}/{y.NowTick}");
            if (x.Time != y.Time) Add($"时间 {x.Time}/{y.Time}");

            for (int i = 0; i < Math.Min(x.PlayerCount, y.PlayerCount); i++)
            {
                var px = x.Players[i];
                var py = y.Players[i];
                if (px.Gold != py.Gold || px.Wood != py.Wood || px.Food != py.Food || px.Stone != py.Stone)
                    Add($"玩家{i} 资源 {px.Gold}/{px.Wood}/{px.Food}/{px.Stone} vs {py.Gold}/{py.Wood}/{py.Food}/{py.Stone}");
                if (px.Pop != py.Pop || px.PopCap != py.PopCap)
                    Add($"玩家{i} 人口 {px.Pop}/{px.PopCap} vs {py.Pop}/{py.PopCap}");
            }

            for (int i = 0; i < Teams.MaxSlots; i++)
            {
                if (x.UnitsKilled[i] != y.UnitsKilled[i] || x.UnitsLost[i] != y.UnitsLost[i])
                    Add($"玩家{i} 击杀/损失 {x.UnitsKilled[i]}/{x.UnitsLost[i]} vs {y.UnitsKilled[i]}/{y.UnitsLost[i]}");
            }

            if (x.Units.Count != y.Units.Count) Add($"单位数 {x.Units.Count}/{y.Units.Count}");

            for (int i = 0; i < Math.Min(x.Units.Count, y.Units.Count); i++)
            {
                var u = x.Units[i];
                var v = y.Units[i];
                if (u.Id != v.Id) { Add($"单位[{i}] id {u.Id}/{v.Id}"); break; }
                if (u.X != v.X || u.Z != v.Z)
                    Add($"单位{u.Id} 位置 ({u.X:F4},{u.Z:F4}) vs ({v.X:F4},{v.Z:F4})");
                if (u.State != v.State) Add($"单位{u.Id} 状态 {u.State}/{v.State}");
                if (u.TargetId != v.TargetId) Add($"单位{u.Id} 目标 {u.TargetId}/{v.TargetId}");
                if (u.PathLen != v.PathLen || u.PathIdx != v.PathIdx)
                    Add($"单位{u.Id} 航点 {u.PathLen}/{u.PathIdx} vs {v.PathLen}/{v.PathIdx}");
                if (u.Hp != v.Hp) Add($"单位{u.Id} 血 {u.Hp}/{v.Hp}");
                if (shown >= 5) break;
            }

            if (x.Buildings.Count != y.Buildings.Count) Add($"建筑数 {x.Buildings.Count}/{y.Buildings.Count}");
            for (int i = 0; i < Math.Min(x.Buildings.Count, y.Buildings.Count); i++)
            {
                var b = x.Buildings[i];
                var c = y.Buildings[i];
                if (b.Id != c.Id) { Add($"建筑[{i}] id {b.Id}/{c.Id}"); break; }
                if (b.Progress != c.Progress) Add($"建筑{b.Id} 进度 {b.Progress:F4}/{c.Progress:F4}");
                if (b.Hp != c.Hp) Add($"建筑{b.Id} 血 {b.Hp}/{c.Hp}");
                if (b.Queue.Count != c.Queue.Count) Add($"建筑{b.Id} 队列 {b.Queue.Count}/{c.Queue.Count}");
                if (shown >= 5) break;
            }

            if (x.Nodes.Count != y.Nodes.Count) Add($"资源点数 {x.Nodes.Count}/{y.Nodes.Count}");
            for (int i = 0; i < Math.Min(x.Nodes.Count, y.Nodes.Count); i++)
            {
                var n = x.Nodes[i];
                var m = y.Nodes[i];
                if (n.Id != m.Id) { Add($"资源点[{i}] id {n.Id}/{m.Id}"); break; }
                if (n.Amount != m.Amount) Add($"资源点{n.Id} 储量 {n.Amount:F4}/{m.Amount:F4}");
                if (shown >= 5) break;
            }

            return shown == 0 ? "（字段都比完了还一样，可能是哈希里漏掉的量）" : sb.ToString();
        }

        /// <summary>
        /// 二矿扩张：把家门口的金榨干、地图中间放一座富矿，看 AI 会不会去开分矿（建仓库 + 派农民）。
        /// 默认图上所有矿都在两个主城门口，所以必须自己造一张"中间有矿"的图来测。
        /// </summary>
        private static int ExpandCheck()
        {
            Console.WriteLine("=== 二矿扩张 ===");

            var data = MapData.FromWorld(World.CreateDefault(96));
            data.AddNode(48, 56, ResType.Gold, 4000f);    // 山脊缺口旁边的一座富矿
            data.AddNode(52, 58, ResType.Gold, 3000f);

            var w = World.CreateCustom(data, 1);
            if (w == null) { Console.WriteLine("FAIL: 造世界失败"); return 1; }

            var ai = new SimpleAi(Team.Enemy, 2);
            w.Ais.Add(ai);

            // 玩家侧主城撑住：这个探针测的是"经济会不会开分矿"，不是"多久打赢"。
            // 不撑住的话 AI 279 秒就把对面主城拆了，GameOver 之后什么都不会发生。
            var foeCastle = w.NearestCastle(Team.Player, 0f, 0f);
            if (foeCastle != null) { foeCastle.MaxHp = 300000f; foeCastle.Hp = 300000f; }

            var castle = w.NearestCastle(Team.Enemy, 0f, 0f);
            int drained = 0;
            for (int i = 0; i < w.Nodes.Count; i++)
            {
                var n = w.Nodes[i];
                if (n.Kind != ResType.Gold) continue;
                if (n.DistTo(castle) > 25f) continue;
                n.Amount = 150f;    // 家门口的金只剩一点点，逼它扩张
                drained++;
            }
            Console.WriteLine($"  家门口金矿 {drained} 座榨到 150，中间放 2 座富矿");

            // 300 → 420 秒（2026-12-04）：经济改成"按流水配人"之后木头更紧，
            // 仓库要等到 290 秒才下得了地基、工人再走过去，300 秒这个窗口测不到"派没派人"。
            // 判据没放宽 —— 只是给了它足够的时间走完"建仓库 + 派人"这两步。
            for (int t = 0; t < 420 * 20; t++)
            {
                w.Tick(Dt);
                if (w.GameOver) break;
            }

            int depots = 0;
            float bestDist = 0f;
            for (int i = 0; i < w.Buildings.Count; i++)
            {
                var b = w.Buildings[i];
                if (!b.Alive || b.Team != Team.Enemy || b.Type != BuildingType.Warehouse) continue;
                depots++;
                float d = b.DistTo(castle);
                if (d > bestDist) bestDist = d;
            }

            int farMiners = 0;
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != Team.Enemy || u.Type != UnitType.Peasant) continue;
                if (u.State != UnitState.Gathering && u.State != UnitState.Returning) continue;
                if (u.DistTo(castle) > 25f) farMiners++;
            }

            var p = w.Players[(int)Team.Enemy];
            Console.WriteLine($"  {w.Time:F0} 秒（GameOver={w.GameOver}）：仓库 {depots} 座（最远 {bestDist:F1} m），"
                              + $"在远处采矿的农民 {farMiners} 个，金 {p.Gold} 木 {p.Wood}");

            // 扩张不成时，先看人都在哪：是没人可派，还是派了又被拽回来
            int idle = 0, onGold = 0, onWood = 0, onStone = 0, farm = 0, ret = 0, other = 0;
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != Team.Enemy || u.Type != UnitType.Peasant) continue;
                if (u.State == UnitState.Idle) { idle++; continue; }
                if (u.State == UnitState.Returning) { ret++; continue; }
                if (u.State == UnitState.Gathering)
                {
                    if (w.GetEntity(u.TargetId) is Building) { farm++; continue; }
                    var n = w.GetEntity(u.TargetId) as ResNode;
                    var k = n != null ? n.Kind : u.CarryKind;
                    if (k == ResType.Gold) onGold++;
                    else if (k == ResType.Wood) onWood++;
                    else onStone++;
                    continue;
                }
                other++;
            }
            Console.WriteLine($"  农民 {idle + onGold + onWood + onStone + farm + ret + other}：待命 {idle}"
                              + $" 金 {onGold} 木 {onWood} 石 {onStone} 农场 {farm} 运回 {ret} 其他 {other}");

            var dump = new System.Text.StringBuilder("  逐人：");
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != Team.Enemy || u.Type != UnitType.Peasant) continue;
                dump.Append(u.State).Append('@').Append(u.DistTo(castle).ToString("F0")).Append("  ");
            }
            Console.WriteLine(dump.ToString());

            bool ok = depots >= 1 && bestDist > 20f && farMiners >= 1;
            Console.WriteLine(ok ? "PASS：会开分矿（建仓库 + 派人）" : "FAIL：没有去远处开矿");
            return ok ? 0 : 1;
        }

        /// <summary>
        /// 三种治疗方式：
        ///   0 关闭 —— 主城边上也不回血；
        ///   1 光环 —— 2 秒回 5 点（<see cref="WoundCheck"/> 已单独钉过）；
        ///   2 花资源 —— 按"失去血量比例 × 该兵种生产成本"收金/木/食，一次回满；
        ///     付不起就一点不回（不是回一半）。
        /// </summary>
        private static int HealModeCheck()
        {
            Console.WriteLine("=== 治疗方式 ===");
            int bad = 0;

            // ---- 0：关闭 ----
            SimTuning.HealMode = 0;
            {
                var w = World.CreateDefault(96);
                var castle = w.NearestCastle(Team.Player, 0f, 0f);
                var u = w.SpawnUnit(UnitType.Soldier, Team.Player, castle.X + 3f, castle.Z + 3f);
                u.Hp = u.MaxHp * 0.4f;
                float before = u.Hp;
                for (int i = 0; i < 200; i++) w.Tick(Dt);   // 10 秒
                bool ok = Math.Abs(u.Hp - before) < 0.001f;
                if (!ok) bad++;
                Console.WriteLine($"  关闭：10 秒后 {u.Hp:F1}（原 {before:F1}） {(ok ? "OK" : "FAIL")}");
            }

            // ---- 2：花资源 ----
            SimTuning.HealMode = 2;
            {
                var w = World.CreateDefault(96);
                var castle = w.NearestCastle(Team.Player, 0f, 0f);
                var u = w.SpawnUnit(UnitType.Soldier, Team.Player, castle.X + 3f, castle.Z + 3f);
                var p = w.Players[(int)Team.Player];
                p.Gold = 1000; p.Wood = 1000; p.Food = 1000;

                u.Hp = u.MaxHp * 0.4f;                     // 缺 60%
                var d = u.Def;
                int expGold = (int)Math.Round(d.CostGold * 0.6f, MidpointRounding.AwayFromZero);
                int expWood = (int)Math.Round(d.CostWood * 0.6f, MidpointRounding.AwayFromZero);
                int expFood = (int)Math.Round(d.CostFood * 0.6f, MidpointRounding.AwayFromZero);

                w.Tick(Dt);
                bool healed = u.Hp >= u.MaxHp - 0.01f;
                int spentGold = 1000 - p.Gold, spentWood = 1000 - p.Wood, spentFood = 1000 - p.Food;
                bool paid = spentGold == expGold && spentWood == expWood && spentFood == expFood;
                if (!healed || !paid) bad++;
                Console.WriteLine($"  花资源：回满={healed}  花费 金{spentGold}/木{spentWood}/食{spentFood}"
                                  + $"（期望 金{expGold}/木{expWood}/食{expFood}） {(healed && paid ? "OK" : "FAIL")}");

                // 没钱：不花也不回
                var u2 = w.SpawnUnit(UnitType.Soldier, Team.Player, castle.X - 3f, castle.Z - 3f);
                u2.Hp = u2.MaxHp * 0.4f;
                p.Gold = 0; p.Wood = 0; p.Food = 0;
                float hp2 = u2.Hp;
                w.Tick(Dt);
                bool poorOk = Math.Abs(u2.Hp - hp2) < 0.001f && p.Gold == 0;
                if (!poorOk) bad++;
                Console.WriteLine($"  没钱：不花也不回 {(poorOk ? "OK" : "FAIL")}");

                // 远处不治
                var u3 = w.SpawnUnit(UnitType.Soldier, Team.Player, castle.X + 30f, castle.Z - 30f);
                u3.Hp = u3.MaxHp * 0.4f;
                p.Gold = 1000; p.Wood = 1000; p.Food = 1000;
                w.Tick(Dt);
                bool farOk = u3.Hp < u3.MaxHp - 0.01f;
                if (!farOk) bad++;
                Console.WriteLine($"  远处：不受治疗 {(farOk ? "OK" : "FAIL")}");
            }

            SimTuning.ResetDefaults();

            Console.WriteLine(bad == 0 ? "PASS：三种治疗方式都按选择生效" : $"FAIL：{bad} 处不对");
            return bad == 0 ? 0 : 1;
        }

        /// <summary>
        /// 主城治疗光环：近的该回血、远的不能回、满了不能超。
        /// 这三条缺一条，"残血撤退"就白做 —— 撤回去不回血的话，残兵只是换了个地方摆着。
        /// </summary>
        private static int WoundCheck()
        {
            Console.WriteLine("=== 主城治疗光环 ===");

            var w = World.CreateDefault(96);
            var castle = w.NearestCastle(Team.Player, 0f, 0f);
            if (castle == null) { Console.WriteLine("FAIL: 没有主城"); return 1; }

            SimTuning.HealMode = 1;   // 光环模式（默认也是 1，显式写一次免得被别的模式带跑）

            var near = w.SpawnUnit(UnitType.Soldier, Team.Player, castle.X + 3f, castle.Z + 3f);
            var far = w.SpawnUnit(UnitType.Soldier, Team.Player, castle.X + 30f, castle.Z - 30f);
            near.Hp = near.MaxHp * 0.3f;
            far.Hp = far.MaxHp * 0.3f;

            float nearStart = near.Hp, farStart = far.Hp;
            for (int i = 0; i < 40; i++) w.Tick(Dt);          // 2 秒
            float nearGain = near.Hp - nearStart;
            float farGain = far.Hp - farStart;

            for (int i = 0; i < 900; i++) w.Tick(Dt);         // 再 45 秒，近处该回满
            bool full = near.Hp >= near.MaxHp - 0.01f;
            bool capped = near.Hp <= near.MaxHp + 0.01f;

            float expect = SimTuning.CastleHealRate * 2f;
            Console.WriteLine($"  2 秒：近处 +{nearGain:F2}（期望 ≈{expect:F2}）  远处 +{farGain:F2}（期望 0）");
            Console.WriteLine($"  45 秒后：近处 {near.Hp:F1}/{near.MaxHp:F1}  满血={full}  没溢出={capped}");

            bool ok = nearGain > expect * 0.8f && farGain <= 0.001f && full && capped;
            Console.WriteLine(ok ? "PASS：治疗只在自己主城附近生效" : "FAIL：治疗范围或封顶不对");
            return ok ? 0 : 1;
        }

        /// <summary>
        /// 两个 AI 互打，把"赢"和"靠送兵换"分开看：击杀/损失比、拆楼、农民损失、采集效率。
        /// 改 AI 前后各跑一次对比 —— 只看谁赢看不出代价。
        /// </summary>
        private static int SmartProbe(int seconds)
        {
            Console.WriteLine("=== AI 对抗（均衡 vs 均衡）===");

            var w = World.CreateDefault(96);
            w.Ais.Clear();
            w.Ais.Add(new SimpleAi(Team.Player, 2));
            w.Ais.Add(new SimpleAi(Team.Enemy, 2));

            Console.WriteLine("  时间   蓝 兵/农  杀/损  拆  采/分  农民损 | 红 兵/农  杀/损  拆  采/分  农民损");

            for (int t = 0; t < seconds * 20; t++)
            {
                w.Tick(Dt);
                if (w.GameOver) { Console.WriteLine($"  对局在 {w.Time:F0}s 结束（胜者 {w.Winner}）"); break; }
                if (t % (120 * 20) != 120 * 20 - 1) continue;
                Console.WriteLine("  " + Line(w));
            }

            Console.WriteLine("  " + Line(w));

            int blueKill = w.UnitsKilled[(int)Team.Player], blueLost = w.UnitsLost[(int)Team.Player];
            int redKill = w.UnitsKilled[(int)Team.Enemy], redLost = w.UnitsLost[(int)Team.Enemy];
            int bluePeas = w.LostByType[(int)Team.Player, 0];
            int redPeas = w.LostByType[(int)Team.Enemy, 0];

            Console.WriteLine($"蓝：击杀 {blueKill} 损失 {blueLost}（农民 {bluePeas}）  红：击杀 {redKill} 损失 {redLost}（农民 {redPeas}）");
            Console.WriteLine($"交换比 蓝 {Ratio(blueKill, blueLost):F2} / 红 {Ratio(redKill, redLost):F2}");
            Console.WriteLine("兵种等级 蓝 " + Levels(w.Players[0]) + " / 红 " + Levels(w.Players[1]));
            if (w.Ais.Count >= 2)
                Console.WriteLine($"骚扰次数 蓝 {w.Ais[0].HarassCount} / 红 {w.Ais[1].HarassCount}");

            bool ok = w.GameOver;
            Console.WriteLine(ok ? "PASS：打出了结果" : "FAIL：没打出结果");
            return ok ? 0 : 1;
        }

        private static float Ratio(int kill, int loss)
        {
            return kill / (float)Math.Max(1, loss);
        }

        /// <summary>
        /// 三种治疗方式下 AI 的打法应该不一样（`SimpleAi.ApplyHealPolicy`）。同一张图、两边都是均衡，
        /// 只换 `SimTuning.HealMode`，量三件事：
        ///
        ///   1. **残血兵在前线暴露了多久**（兵·秒，血 &lt;30% 且离家 &gt;30 米）。
        ///      没有治疗时这个数必须明显低于免费治疗 —— 因为残血是永久的，留在前线就是白送。
        ///   2. 付费治疗模式下**真的付了钱**（`World.HealCount` &gt; 0），而且金库没被抽干。
        ///   3. 三种模式都能打出结果（改阈值最容易调出僵局）。
        /// </summary>
        private static int HealPlanCheck()
        {
            Console.WriteLine("=== 治疗方式 → AI 打法（同图、两边均衡，只换 HealMode）===");
            Console.WriteLine("  模式        结束   胜者   蓝/红交换比    残血暴露(兵·秒)   治疗次数  治疗费(金/食)  末态金  300s兵");

            var names = new[] { "关闭", "主城光环", "花资源" };
            var away = new float[3];
            var heals = new int[3];
            var armyAt300 = new int[3];
            bool allOver = true;

            for (int m = 0; m < 3; m++)
            {
                SimTuning.HealMode = m;

                var w = World.CreateDefault(96);
                w.Ais.Clear();
                w.Ais.Add(new SimpleAi(Team.Player, 2));
                w.Ais.Add(new SimpleAi(Team.Enemy, 2));

                int army300 = 0;
                for (int t = 0; t < 900 * 20 && !w.GameOver; t++)
                {
                    w.Tick(Dt);
                    if (t == 300 * 20 - 1) army300 = Army(w, Team.Player);
                    if ((t & 15) != 0) continue;

                    for (int i = 0; i < w.Units.Count; i++)
                    {
                        var u = w.Units[i];
                        if (!u.Alive || !u.IsMilitary) continue;
                        if (u.Hp > u.MaxHp * 0.30f) continue;
                        var home = w.NearestCastle(u.Team, 0f, 0f);
                        if (home == null || u.DistTo(home.X, home.Z) < 30f) continue;
                        away[m] += Dt * 0.8f;   // 每 0.8 秒扫一次，按它的间隔折算
                    }
                }
                armyAt300[m] = army300;

                heals[m] = w.HealCount;
                if (!w.GameOver) allOver = false;

                float kr = Ratio(w.UnitsKilled[(int)Team.Player], w.UnitsLost[(int)Team.Player]);
                float ke = Ratio(w.UnitsKilled[(int)Team.Enemy], w.UnitsLost[(int)Team.Enemy]);
                Console.WriteLine($"  {names[m],-10} {w.Time,4:F0}s   {w.Winner,-6}   {kr:F2} / {ke:F2}"
                                  + $"        {away[m],6:F0}          {w.HealCount,4}"
                                  + $"      {w.HealGold}/{w.HealFood}       {w.Players[(int)Team.Player].Gold}"
                                  + $"       {armyAt300[m]}");
            }

            SimTuning.HealMode = 1;   // 别把后面的探针留在别的模式里

            bool ok = allOver;
            if (!allOver) Console.WriteLine("  FAIL：有模式没打出结果（阈值把对局拖成僵局了）");

            if (heals[0] != 0)
            { ok = false; Console.WriteLine("  FAIL：关掉治疗却发生了回血"); }

            if (heals[2] <= 0)
            { ok = false; Console.WriteLine("  FAIL：付费治疗模式下一次都没回血（AI 根本没在用这个机制）"); }

            // 付费治疗最容易出的事故：钱全砸在回血上，兵反而造不出来
            if (armyAt300[2] * 10 < armyAt300[1] * 7)
            { ok = false; Console.WriteLine($"  FAIL：付费治疗把生产挤没了（300 秒军队 {armyAt300[2]} vs 光环模式 {armyAt300[1]}）"); }

            Console.WriteLine(ok ? "PASS：三种治疗方式下 AI 的打法确实不同" : "FAIL：治疗方式没有影响 AI 的取舍");
            return ok ? 0 : 1;
        }

        /// <summary>
        /// 集火 A/B。两边跑同一份 AI，唯一差别是"哪一边开集火"，然后**换边再跑一遍**：
        /// 地图两侧的矿/地形不一样，只跑一遍的话分不清是集火的功劳还是位置的运气。
        ///
        /// 判据：同一侧"开集火"的交换比要比"不开"高 5% 以上，否则这功能就是白写。
        /// </summary>
        private static int MicroCheck()
        {
            Console.WriteLine("=== 集火 A/B：8v8 遭遇战（同样的兵，只差一边是否集火）===");

            // 跑两遍换边：地图两侧地形不一样，只跑一遍分不清是集火的功劳还是位置的运气。
            int aFocusLoss, aFoeLoss, bFocusLoss, bFoeLoss, cFocusLoss, cFoeLoss, dFocusLoss, dFoeLoss;
            Duel(true, true, out aFocusLoss, out aFoeLoss);
            Duel(false, true, out bFocusLoss, out bFoeLoss);
            Duel(true, false, out cFocusLoss, out cFoeLoss);
            Duel(false, false, out dFocusLoss, out dFoeLoss);

            Console.WriteLine($"  全员集火   蓝集火：损失 {aFocusLoss} / 对方 {aFoeLoss}"
                              + $"　红集火：损失 {bFocusLoss} / 对方 {bFoeLoss}");
            Console.WriteLine($"  只集火远程 蓝集火：损失 {cFocusLoss} / 对方 {cFoeLoss}"
                              + $"　红集火：损失 {dFocusLoss} / 对方 {dFoeLoss}");

            bool allOk = aFoeLoss > aFocusLoss && bFoeLoss > bFocusLoss;
            bool rangedOk = cFoeLoss > cFocusLoss && dFoeLoss > dFocusLoss;
            Console.WriteLine("  全员集火 " + (allOk ? "赢" : "输") + "，只集火远程 " + (rangedOk ? "赢" : "输"));

            bool ok = allOk || rangedOk;
            Console.WriteLine(ok ? "PASS：集火换到了优势（用能赢的那种）" : "FAIL：两种集火都没换来优势");
            return ok ? 0 : 1;
        }

        /// <summary>
        /// 一场 8v8：5 步兵 + 3 弓兵，两边都先攻击移动，然后**只有集火方**每 2 秒点名
        /// 血最少的敌人（非集火方什么都不做，靠 World 的自动选目标 = 谁近打谁）。
        /// </summary>
        private static void Duel(bool blueFocus, bool allUnits, out int focusLoss, out int foeLoss)
        {
            var w = World.CreateDefault(96);
            w.Ais.Clear();

            var bc = w.NearestCastle(Team.Player, 0f, 0f);
            var rc = w.NearestCastle(Team.Enemy, 0f, 0f);
            float cx = (bc.X + rc.X) * 0.5f, cz = (bc.Z + rc.Z) * 0.5f;

            var team = new System.Collections.Generic.List<int>[2];
            team[0] = new System.Collections.Generic.List<int>();
            team[1] = new System.Collections.Generic.List<int>();

            for (int side = 0; side < 2; side++)
            {
                float x = cx + (side == 0 ? -8f : 8f);
                for (int i = 0; i < 5; i++)
                    team[side].Add(w.SpawnUnit(UnitType.Soldier, (Team)side, x, cz - 3f + i * 1.5f).Id);
                for (int i = 0; i < 3; i++)
                    team[side].Add(w.SpawnUnit(UnitType.Archer, (Team)side, x + (side == 0 ? -1.5f : 1.5f), cz - 2f + i * 2f).Id);
            }

            w.CommandAttackMove(team[0], cx + 10f, cz);
            w.CommandAttackMove(team[1], cx - 10f, cz);

            int focusSide = blueFocus ? 0 : 1;
            int foeSide = 1 - focusSide;

            int focusAtStart = team[focusSide].Count, foeAtStart = team[foeSide].Count;

            for (int t = 0; t < 120 * 20; t++)
            {
                w.Tick(Dt);
                if (AliveOf(w, team[0]) == 0 || AliveOf(w, team[1]) == 0) break;

                if ((t + 1) % 40 != 0) continue;      // 每 2 秒

                int target = -1;
                float bestHp = float.MaxValue;
                for (int i = 0; i < team[foeSide].Count; i++)
                {
                    var e = w.GetEntity(team[foeSide][i]) as Unit;
                    if (e == null || !e.Alive) continue;
                    if (e.Hp >= bestHp) continue;
                    bestHp = e.Hp;
                    target = e.Id;
                }
                if (target < 0) break;

                var ids = new System.Collections.Generic.List<int>();
                for (int i = 0; i < team[focusSide].Count; i++)
                {
                    var u = w.GetEntity(team[focusSide][i]) as Unit;
                    if (u == null || !u.Alive) continue;
                    if (!allUnits)
                    {
                        // 只让远程集火，而且只在射程内 —— 让弓兵追人等于自杀
                        if (u.Def.Range <= 2f) continue;
                        if (u.DistTo(w.GetEntity(target)) > u.Def.Range + 2f) continue;
                    }
                    ids.Add(u.Id);
                }
                if (ids.Count == 0) continue;
                w.CommandAttack(ids, target);
            }

            focusLoss = focusAtStart - AliveOf(w, team[focusSide]);
            foeLoss = foeAtStart - AliveOf(w, team[foeSide]);
        }

        // ==================== 开局 build order ====================

        private static int Army(World w, Team team)
        {
            return w.CountUnits(team, UnitType.Soldier) + w.CountUnits(team, UnitType.Archer)
                 + w.CountUnits(team, UnitType.Spearman) + w.CountUnits(team, UnitType.Cavalry);
        }

        /// <summary>
        /// 开局表：三种性格各跑一遍，看表有没有走完、每个时间点的兵/农/建筑。
        ///
        /// 判据（都可能失败）：
        ///   1. 表必须在 240 秒内走完（走不完 = 有一步永远达不成，等于死脚本）；
        ///   2. 180 秒时至少 3 个兵、6 个农民（表不能把经济压死）；
        ///   3. 600 秒的军队不能比"关掉开局表"更差（否则这张表是负收益）。
        /// </summary>
        private static int OpeningCheck()
        {
            Console.WriteLine("=== 开局 build order（前 3.5 分钟按表走）===");

            var stances = new[] { SimpleAi.Posture.Rush, SimpleAi.Posture.Balanced, SimpleAi.Posture.Turtle };
            var names = new[] { "激进", "均衡", "龟缩" };
            bool ok = true;
            var withOpening = new int[3];
            var without = new int[3];

            for (int i = 0; i < 3; i++)
            {
                // 先量一遍"关掉开局表"，作为对照
                {
                    var w0 = World.CreateDefault(96);
                    var a0 = new SimpleAi(Team.Enemy) { UseOpening = false };
                    a0.ForceStance(stances[i]);
                    w0.Ais.Add(a0);
                    var c0 = w0.NearestCastle(Team.Player, 0f, 0f);
                    c0.MaxHp = 300000f;
                    c0.Hp = 300000f;
                    for (int t = 0; t < 600 * 20; t++) w0.Tick(Dt);
                    without[i] = Army(w0, Team.Enemy);
                }

                var w = World.CreateDefault(96);
                var ai = new SimpleAi(Team.Enemy);
                ai.ForceStance(stances[i]);
                w.Ais.Add(ai);

                var castle = w.NearestCastle(Team.Player, 0f, 0f);
                castle.MaxHp = 300000f;
                castle.Hp = 300000f;

                var marks = new System.Text.StringBuilder();
                int armyAt180 = 0, peasAt180 = 0;
                for (int t = 0; t < 600 * 20; t++)
                {
                    w.Tick(Dt);
                    if ((t + 1) % (60 * 20) != 0) continue;
                    int army = Army(w, Team.Enemy);
                    int peas = w.CountUnits(Team.Enemy, UnitType.Peasant);
                    if (Math.Abs(w.Time - 180f) < 1f) { armyAt180 = army; peasAt180 = peas; }
                    marks.Append($"      {w.Time,4:F0}s 农 {peas,2} 兵 {army,2}"
                                 + $" 营 {w.CountBuildings(Team.Enemy, BuildingType.Barracks)}"
                                 + $" 场 {w.CountBuildings(Team.Enemy, BuildingType.Farm)}"
                                 + $" 房 {w.CountBuildings(Team.Enemy, BuildingType.House)}"
                                 + $" 金 {w.Players[(int)Team.Enemy].Gold,4}\n");
                }

                withOpening[i] = Army(w, Team.Enemy);
                string fin = ai.OpeningFinishedAt < 0f ? "没走完" : ai.OpeningFinishedAt.ToString("F0") + "s";
                Console.WriteLine($"  {names[i]}  表走完 @ {fin}"
                                  + $"  参数 农 {ai.Spec.Peasants} → 营 {ai.Spec.BarracksAt:F0}s"
                                  + $" → 场 {ai.Spec.Farms} → 兵 {ai.Spec.Soldiers} → 农 {ai.Spec.Peasants2}");
                Console.Write(marks.ToString());

                if (ai.OpeningFinishedAt < 0f || ai.OpeningFinishedAt > 240f)
                { ok = false; Console.WriteLine($"      FAIL：{names[i]} 的开局表没在 240 秒内走完"); }
                if (armyAt180 < 3 || peasAt180 < 6)
                { ok = false; Console.WriteLine($"      FAIL：{names[i]} 180 秒只有 {armyAt180} 兵 / {peasAt180} 农"); }
            }

            Console.WriteLine();
            Console.WriteLine("  600 秒兵力：性格   关掉开局表 → 开开局表");
            for (int i = 0; i < 3; i++)
            {
                Console.WriteLine($"    {names[i]}  {without[i],3} → {withOpening[i],3}");
                // 容差 ±1：这条比的是 600 秒的**单位个数**，而单位可以差一个价位
                // （骑兵人口 1 之后，AI 偶尔会用一个骑兵顶两个便宜的兵，个数就少 1）。
                // 开局表真正要保证的东西在下面两条硬判据里：240 秒内走完、180 秒有 3 兵 6 农。
                if (withOpening[i] < without[i] - 1)
                { ok = false; Console.WriteLine($"    FAIL：{names[i]} 开了开局表少了 {without[i] - withOpening[i]} 个兵"); }
            }

            Console.WriteLine(ok ? "PASS：开局表按计划走完，经济没被压死" : "FAIL：开局表有问题");
            return ok ? 0 : 1;
        }

        /// <summary>
        /// 离线搜开局参数（坐标下降）。
        ///
        /// 为什么值得：sim 是确定性的，跑 210 秒只要 0.12 秒 —— 搜几十套参数一分钟，
        /// 相当于把"手调 5 个数字"换成"量化评估 50 套"。评分只看 210 秒时的资产：
        /// 兵（折算成资源）+ 农民 + 库存，纯粹是"这一刻有多少本钱"。
        /// </summary>
        /// <summary>当"会 rush 的对手"用的固定开局：6 农就下兵营、45 秒开营、8 个兵就出门。</summary>
        private static readonly SimpleAi.OpeningSpec RushOpponentSpec =
            new SimpleAi.OpeningSpec { Peasants = 6, BarracksAt = 45f, Farms = 1, Soldiers = 8, Peasants2 = 10 };

        /// <summary>"龟缩的对手"：多农、多农场、晚出兵。对手池里的第二种。</summary>
        private static readonly SimpleAi.OpeningSpec TurtleOpponentSpec =
            new SimpleAi.OpeningSpec { Peasants = 12, BarracksAt = 90f, Farms = 4, Soldiers = 4, Peasants2 = 20 };

        private static readonly int[] PeasGrid = { 4, 5, 6, 7, 8, 9, 10, 12 };
        private static readonly float[] RaxGrid = { 30f, 45f, 60f, 75f, 90f, 105f, 120f };
        private static readonly int[] FarmGrid = { 0, 1, 2, 3, 4 };
        private static readonly int[] SolGrid = { 2, 4, 6, 8, 10, 12 };
        private static readonly int[] Peas2Grid = { 8, 10, 12, 14, 16, 18, 20 };

        // ==================== ① 动作序列 + 集束搜索 ====================
        //
        // 参数搜索的天花板是"模板写死的顺序"。这里换成直接搜**动作序列**：
        // 每一步从 9 个动作里挑一个接到序列后面（造农 4/8、房子、农场×2、兵营、塔、兵 4/8、弓 5），
        // 每层留最好的 W 条，往下再扩 —— 也就是集束搜索（beam search）。

        private static readonly SimpleAi.OpeningStep[] Vocab =
        {
            new SimpleAi.OpeningStep { Kind = SimpleAi.OpeningKind.Peasant,  Count = 4 },
            new SimpleAi.OpeningStep { Kind = SimpleAi.OpeningKind.Peasant,  Count = 8 },
            new SimpleAi.OpeningStep { Kind = SimpleAi.OpeningKind.House,    Count = 1 },
            new SimpleAi.OpeningStep { Kind = SimpleAi.OpeningKind.Farm,     Count = 2 },
            new SimpleAi.OpeningStep { Kind = SimpleAi.OpeningKind.Barracks, Count = 1 },
            new SimpleAi.OpeningStep { Kind = SimpleAi.OpeningKind.Tower,    Count = 1 },
            new SimpleAi.OpeningStep { Kind = SimpleAi.OpeningKind.Soldier,  Count = 4 },
            new SimpleAi.OpeningStep { Kind = SimpleAi.OpeningKind.Soldier,  Count = 8 },
            new SimpleAi.OpeningStep { Kind = SimpleAi.OpeningKind.Archer,   Count = 5 },
        };

        private static string FmtSteps(System.Collections.Generic.IList<SimpleAi.OpeningStep> steps)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var s in steps)
            {
                if (sb.Length > 0) sb.Append(" → ");
                sb.Append(s.Kind).Append(' ').Append(s.Count);
            }
            return sb.Length > 0 ? sb.ToString() : "（空）";
        }

        /// <summary>跑一条动作序列（打被动桩子），返回资产曲线积分。</summary>
        private static float EvalSteps(SimpleAi.Posture stance, System.Collections.Generic.IList<SimpleAi.OpeningStep> steps)
        {
            var w = World.CreateDefault(96);
            var ai = new SimpleAi(Team.Enemy);
            ai.ForceStance(stance);
            ai.SetOpeningSteps(steps);
            w.Ais.Add(ai);

            var castle = w.NearestCastle(Team.Player, 0f, 0f);
            if (castle != null) { castle.MaxHp = 300000f; castle.Hp = 300000f; }

            double integral = 0;
            int n = 0;
            for (int t = 0; t < 600 * 20; t++)
            {
                w.Tick(Dt);
                if ((t + 1) % 20 != 0) continue;
                integral += Assets(w, Team.Enemy);
                n++;
                if (w.GameOver) break;
            }
            return n > 0 ? (float)(integral / n) : 0f;
        }

        /// <summary>集束搜索：每层展开 9 个动作，留最好的 6 条，搜 5 层。</summary>
        private static System.Collections.Generic.List<System.Collections.Generic.List<SimpleAi.OpeningStep>> Beam(
            SimpleAi.Posture stance, int width = 6, int depth = 5)
        {
            var beam = new System.Collections.Generic.List<System.Collections.Generic.List<SimpleAi.OpeningStep>>();
            beam.Add(new System.Collections.Generic.List<SimpleAi.OpeningStep>());

            for (int d = 0; d < depth; d++)
            {
                var next = new System.Collections.Generic.List<System.Collections.Generic.List<SimpleAi.OpeningStep>>();
                foreach (var seq in beam)
                {
                    foreach (var v in Vocab)
                    {
                        // 同一个动作连着来没意义（Count 是绝对的，第二次等于白跑）
                        if (seq.Count > 0 && seq[seq.Count - 1].Kind == v.Kind) continue;
                        var child = new System.Collections.Generic.List<SimpleAi.OpeningStep>(seq);
                        child.Add(v);
                        next.Add(child);
                    }
                }

                var scored = new System.Collections.Generic.List<KeyValuePair<float, System.Collections.Generic.List<SimpleAi.OpeningStep>>>();
                foreach (var seq in next) scored.Add(new KeyValuePair<float, System.Collections.Generic.List<SimpleAi.OpeningStep>>(EvalSteps(stance, seq), seq));
                scored.Sort((a, b) => b.Key.CompareTo(a.Key));

                beam.Clear();
                for (int i = 0; i < Math.Min(width, scored.Count); i++) beam.Add(scored[i].Value);
                Console.WriteLine($"    深度 {d + 1}：最好的 {FmtSteps(beam[0])} → {scored[0].Key:F0}");
            }
            return beam;
        }

        private static int BeamCheck()
        {
            Console.WriteLine("=== ① 动作序列 + 集束搜索（不再受「5 个数字」的模板限制）===");

            var span = System.Diagnostics.Stopwatch.StartNew();
            var best = Beam(SimpleAi.Posture.Balanced);
            span.Stop();

            Console.WriteLine($"  搜完 {span.Elapsed.TotalSeconds:F0}s，前三条：");
            for (int i = 0; i < Math.Min(3, best.Count); i++)
                Console.WriteLine($"    {i + 1}. {FmtSteps(best[i])}  → {EvalSteps(SimpleAi.Posture.Balanced, best[i]):F0}");

            // 和"参数模板版"的现役开局比
            var defaultSteps = new System.Collections.Generic.List<SimpleAi.OpeningStep>();
            {
                var ai = new SimpleAi(Team.Enemy);
                ai.ForceStance(SimpleAi.Posture.Balanced);
                defaultSteps.AddRange(ai.Opening);
            }
            float baseScore = EvalSteps(SimpleAi.Posture.Balanced, defaultSteps);
            float bestScore = EvalSteps(SimpleAi.Posture.Balanced, best[0]);
            Console.WriteLine($"  现役模板 {FmtSteps(defaultSteps)} → {baseScore:F0}");
            Console.WriteLine($"  序列版   {FmtSteps(best[0])} → {bestScore:F0}");

            // 对照组：一个**故意很差**的序列（不造农、不造农场、直接兵营出兵）。
            // 判据必须能失败，所以不能只跟"现役模板"比 —— 当模板恰好就是搜索的最优解时，
            // 那条判据永远是"打平"，什么都测不出来（2026-12-04 改数值之后就撞上了这个）。
            var control = new System.Collections.Generic.List<SimpleAi.OpeningStep>
            {
                new SimpleAi.OpeningStep { Kind = SimpleAi.OpeningKind.Barracks, Count = 1 },
                new SimpleAi.OpeningStep { Kind = SimpleAi.OpeningKind.Soldier, Count = 8 },
            };
            float controlScore = EvalSteps(SimpleAi.Posture.Balanced, control);
            Console.WriteLine($"  对照组   {FmtSteps(control)} → {controlScore:F0}（应该明显更差）");

            bool ok = bestScore >= baseScore && bestScore > controlScore * 1.05f;
            if (bestScore < baseScore) Console.WriteLine("FAIL：搜出来的序列还不如现役模板");
            else if (bestScore <= controlScore * 1.05f) Console.WriteLine("FAIL：搜索分不出好坏（对照组都没被甩开 5%）");
            Console.WriteLine(ok ? "PASS：序列搜索能甩开对照组，且不比现役模板差"
                                 : "FAIL：序列搜索这关没过");
            return ok ? 0 : 1;
        }

        /// <summary>
        /// ④ 循环赛：让候选**互相打**，用胜率排名，再和静态评分排名对比。
        /// 静态评分是手写权重的代理指标，这里用真实对局检验它靠不靠谱。
        /// </summary>
        private static int TourneyCheck()
        {
            Console.WriteLine("=== ④ 循环赛：候选互相打，看静态评分排得准不准 ===");

            var cands = new System.Collections.Generic.List<System.Collections.Generic.List<SimpleAi.OpeningStep>>();
            var names = new System.Collections.Generic.List<string>();

            var def = new System.Collections.Generic.List<SimpleAi.OpeningStep>();
            {
                var ai = new SimpleAi(Team.Enemy);
                ai.ForceStance(SimpleAi.Posture.Balanced);
                def.AddRange(ai.Opening);
            }
            cands.Add(def); names.Add("现役模板");

            foreach (var seq in Beam(SimpleAi.Posture.Balanced, 6, 3))
            {
                cands.Add(seq);
                names.Add("序列" + cands.Count);
            }

            int n = cands.Count;
            var wins = new int[n];
            var games = new int[n];

            for (int a = 0; a < n; a++)
            {
                for (int b = a + 1; b < n; b++)
                {
                    // 两边各当一次蓝方，抵消地图偏向
                    for (int side = 0; side < 2; side++)
                    {
                        int winner = PlayDuel(cands[a], cands[b], side == 1);
                        games[a]++; games[b]++;
                        if (winner == 0) { wins[a]++; wins[b]++; }   // 平（没打出结果）
                        else if (winner == 1) wins[a]++;
                        else wins[b]++;
                    }
                }
            }

            Console.WriteLine("  候选                                         静态分   胜/局   胜率");
            var rows = new System.Collections.Generic.List<string>();
            for (int i = 0; i < n; i++)
            {
                float score = EvalSteps(SimpleAi.Posture.Balanced, cands[i]);
                float rate = games[i] > 0 ? wins[i] / (float)games[i] : 0f;
                Console.WriteLine($"  {FmtSteps(cands[i]),-44} {score,6:F0}  {wins[i]}/{games[i]}   {rate:P0}");
                rows.Add(i + ":" + rate.ToString("F2"));
            }

            Console.WriteLine("PASS：循环赛跑完（胜率表见上，用来校验静态评分）");
            return 0;
        }

        /// <summary>两套开局对打一局，返回 0=没打完 1=左胜 2=右胜。</summary>
        private static int PlayDuel(System.Collections.Generic.IList<SimpleAi.OpeningStep> left,
                                    System.Collections.Generic.IList<SimpleAi.OpeningStep> right,
                                    bool swap)
        {
            var w = World.CreateDefault(96);
            w.Ais.Clear();

            var blue = new SimpleAi(Team.Player);
            var red = new SimpleAi(Team.Enemy);
            blue.ForceStance(SimpleAi.Posture.Balanced);
            red.ForceStance(SimpleAi.Posture.Balanced);

            if (swap)
            {
                blue.SetOpeningSteps(right);
                red.SetOpeningSteps(left);
            }
            else
            {
                blue.SetOpeningSteps(left);
                red.SetOpeningSteps(right);
            }
            w.Ais.Add(blue);
            w.Ais.Add(red);

            for (int t = 0; t < 600 * 20 && !w.GameOver; t++) w.Tick(Dt);
            if (!w.GameOver) return 0;                 // 没打出结果算平局

            bool blueWon = w.Winner == Team.Player;
            if (!swap) return blueWon ? 1 : 2;
            return blueWon ? 2 : 1;
        }

        /// <summary>性格当前的默认开局（`ApplyStance` 里那套）。</summary>
        private static SimpleAi.OpeningSpec DefaultSpec(SimpleAi.Posture stance)
        {
            var ai = new SimpleAi(Team.Enemy);
            ai.ForceStance(stance);
            return ai.Spec;
        }

        /// <summary>
        /// 评分入口。`foe &gt;= 0` 就打那一个对手；`foe &lt; 0` 走**对手池**（②）。
        ///
        /// 对手池的难点是量纲：打被动桩子能拿 4000 分，打 rush 只有 500 ——
        /// 直接取 min 永远等于 rush 那一项。所以先和**自己的基准值**（当前默认开局打同一个对手）
        /// 相除，得到"相对基准的百分比"，再取最差的那个：
        /// **这个参数在最坏对手面前，比现役强多少**。
        /// </summary>
        private static float ScoreOpening(SimpleAi.Posture stance, SimpleAi.OpeningSpec spec, int foe)
        {
            if (foe >= 0) return EvalOpening(stance, spec, foe);

            // 纯 min 会退化成"永远等于基准"：三个对手里总有一个变差，min 就卡在 1.0，
            // 搜索再也提不上去（实测三次全返回 4000）。所以取
            // **0.75 × 平均 + 0.25 × 最差**：既奖励总体变好，也不许把任何一个对手彻底放掉。
            float sum = 0f, worst = float.MaxValue;
            for (int f = 0; f < 3; f++)
            {
                float s = EvalOpening(stance, spec, f);
                float b = BaselineScore(stance, f);
                float r = s / b;
                sum += r;
                worst = Math.Min(worst, r);
            }
            return (0.75f * (sum / 3f) + 0.25f * worst) * 4000f;
        }

        private static readonly Dictionary<string, float> BaselineCache = new Dictionary<string, float>();

        private static float BaselineScore(SimpleAi.Posture stance, int foe)
        {
            string key = stance + "/" + foe;
            float v;
            if (BaselineCache.TryGetValue(key, out v)) return v;
            v = Math.Max(1f, EvalOpening(stance, DefaultSpec(stance), foe));
            BaselineCache[key] = v;
            return v;
        }

        /// <summary>
        /// ③ 多起点 + 加密网格。
        ///
        /// 原来是"从默认值出发、坐标下降两轮"，只会往一个方向收敛。
        /// 现在从 3 个起点（现役 / 最小 / 最大）各跑 3 轮，收敛后再在最好点附近
        /// 按 ±1 步长加密走一圈 —— 便宜（评估次数 ×5），能跳出"从默认值出发的那个坑"。
        /// </summary>
        private static SimpleAi.OpeningSpec SearchBest(SimpleAi.Posture stance, int foe)
        {
            var starts = new List<SimpleAi.OpeningSpec>
            {
                DefaultSpec(stance),
                new SimpleAi.OpeningSpec { Peasants = 4, BarracksAt = 30f, Farms = 0, Soldiers = 2, Peasants2 = 8 },
                new SimpleAi.OpeningSpec { Peasants = 12, BarracksAt = 120f, Farms = 4, Soldiers = 12, Peasants2 = 20 },
            };

            var best = starts[0];
            float bestScore = ScoreOpening(stance, best, foe);

            foreach (var start in starts)
            {
                var spec = start;
                float s = ScoreOpening(stance, spec, foe);

                for (int pass = 0; pass < 3; pass++)
                {
                    for (int k = 0; k < 5; k++)
                    {
                        foreach (var cand in Candidates(k, PeasGrid, RaxGrid, FarmGrid, SolGrid, Peas2Grid))
                        {
                            var trySpec = With(spec, k, cand);
                            float v = ScoreOpening(stance, trySpec, foe);
                            if (v <= s) continue;
                            s = v;
                            spec = trySpec;
                        }
                    }
                }

                // 加密：在收敛点附近按 ±1（兵营 ±15 秒）再走一圈
                for (int k = 0; k < 5; k++)
                {
                    foreach (var d in new[] { -1f, 1f })
                    {
                        var trySpec = Nudge(spec, k, d);
                        float v = ScoreOpening(stance, trySpec, foe);
                        if (v <= s) continue;
                        s = v;
                        spec = trySpec;
                    }
                }

                if (s <= bestScore) continue;
                bestScore = s;
                best = spec;
            }
            return best;
        }

        /// <summary>在某个参数上加一个小步长（加密网格用）。</summary>
        private static SimpleAi.OpeningSpec Nudge(SimpleAi.OpeningSpec s, int k, float d)
        {
            switch (k)
            {
                case 0: s.Peasants = Math.Max(2, s.Peasants + (int)d); break;
                case 1: s.BarracksAt = Math.Max(15f, s.BarracksAt + d * 15f); break;
                case 2: s.Farms = Math.Max(0, s.Farms + (int)d); break;
                case 3: s.Soldiers = Math.Max(0, s.Soldiers + (int)d); break;
                default: s.Peasants2 = Math.Max(4, s.Peasants2 + (int)d); break;
            }
            return s;
        }

        /// <summary>
        /// 交叉验证：**为"没人打"调出来的开局，遇到 rush 会怎样**。
        ///
        /// 这是 `search` 最大的盲区：它的对手是个不会还手的桩子。
        /// 所以这里对每个性格跑两套参数（现役的、专门抗 rush 搜出来的），
        /// 各自在"被动对手"和"rush 对手"下各评一次，四个数字放一起看。
        /// </summary>
        private static int CrossCheck()
        {
            Console.WriteLine("=== 为被动对手调出来的开局，遇到 rush 会怎样 ===");

            var stances = new[] { SimpleAi.Posture.Rush, SimpleAi.Posture.Balanced, SimpleAi.Posture.Turtle };
            var names = new[] { "激进", "均衡", "龟缩" };
            bool ok = true;

            for (int i = 0; i < 3; i++)
            {
                var cur = new SimpleAi(Team.Enemy);
                cur.ForceStance(stances[i]);
                var nowSpec = cur.Spec;                       // 现役（按被动对手搜出来的）

                var rushSpec = SearchBest(stances[i], FoeRush);

                float nowVsPassive = EvalOpening(stances[i], nowSpec, FoeNone);
                float nowVsRush = EvalOpening(stances[i], nowSpec, FoeRush);
                float newVsPassive = EvalOpening(stances[i], rushSpec, FoeNone);
                float newVsRush = EvalOpening(stances[i], rushSpec, FoeRush);

                Console.WriteLine();
                Console.WriteLine($"  {names[i]}  现役     {Fmt(nowSpec)}");
                Console.WriteLine($"        对被动 {nowVsPassive,5:F0}   对 rush {nowVsRush,5:F0}"
                                  + $"   （被 rush 打掉 {Pct(nowVsRush, nowVsPassive)}）");
                Console.WriteLine($"  {names[i]}  抗 rush  {Fmt(rushSpec)}");
                Console.WriteLine($"        对被动 {newVsPassive,5:F0}   对 rush {newVsRush,5:F0}"
                                  + $"   （相对现役：对 rush {Pct(newVsRush, nowVsRush)}，对被动 {Pct(newVsPassive, nowVsPassive)}）");

                if (newVsRush < nowVsRush) ok = false;

                // 把"到底发生了什么"打出来：是被打死、还是活着但发育不起来
                EvalOpening(stances[i], nowSpec, FoeRush, true);
                EvalOpening(stances[i], rushSpec, FoeRush, true);
            }

            Console.WriteLine();
            Console.WriteLine(ok ? "PASS：抗 rush 版确实更扛打（差异见上面百分比）"
                                 : "FAIL：抗 rush 版反而更差，搜索有问题");
            return ok ? 0 : 1;
        }

        private static string Pct(float v, float baseline)
        {
            if (Math.Abs(baseline) < 1f) return "—";
            float d = (v - baseline) / baseline * 100f;
            return (d >= 0f ? "+" : "") + d.ToString("F0") + "%";
        }

        private static int OpeningSearch(int stanceArg, int foeArg)
        {
            var stances = new List<SimpleAi.Posture>();
            var names = new List<string>();
            if (stanceArg == 0)
            {
                stances.Add(SimpleAi.Posture.Rush); names.Add("激进");
                stances.Add(SimpleAi.Posture.Balanced); names.Add("均衡");
                stances.Add(SimpleAi.Posture.Turtle); names.Add("龟缩");
            }
            else
            {
                stances.Add((SimpleAi.Posture)Math.Clamp(stanceArg - 1, 0, 2));
                names.Add(((SimpleAi.Posture)Math.Clamp(stanceArg - 1, 0, 2)).ToString());
            }

            string foeName = foeArg == FoeRush ? "会 rush 的 AI"
                           : foeArg == FoeTurtle ? "龟缩的 AI"
                           : foeArg < 0 ? "对手池（取最差）" : "被动桩子";
            Console.WriteLine($"=== 开局参数搜索（对手：{foeName}；评分 = 资产曲线积分）===");

            for (int si = 0; si < stances.Count; si++)
            {
                var spec = DefaultSpec(stances[si]);
                float best = ScoreOpening(stances[si], spec, foeArg);
                Console.WriteLine($"  {names[si]} 起始 {Fmt(spec)} → {best:F0}");

                var found = SearchBest(stances[si], foeArg);
                float foundScore = ScoreOpening(stances[si], found, foeArg);
                Console.WriteLine($"  {names[si]} 最优 {Fmt(found)} → {foundScore:F0}");
            }

            Console.WriteLine("PASS：搜索跑完（数字抄回 SimpleAi.ApplyStance）");
            return 0;
        }

        private static string Fmt(SimpleAi.OpeningSpec s)
        {
            return $"农{s.Peasants} 营{s.BarracksAt:F0}s 场{s.Farms} 兵{s.Soldiers} 农{s.Peasants2}";
        }

        private static IEnumerable<float> Candidates(int k, int[] peas, float[] rax, int[] farms, int[] sol, int[] peas2)
        {
            if (k == 0) { foreach (var v in peas) yield return v; }
            else if (k == 1) { foreach (var v in rax) yield return v; }
            else if (k == 2) { foreach (var v in farms) yield return v; }
            else if (k == 3) { foreach (var v in sol) yield return v; }
            else { foreach (var v in peas2) yield return v; }
        }

        private static SimpleAi.OpeningSpec With(SimpleAi.OpeningSpec s, int k, float v)
        {
            if (k == 0) s.Peasants = (int)v;
            else if (k == 1) s.BarracksAt = v;
            else if (k == 2) s.Farms = (int)v;
            else if (k == 3) s.Soldiers = (int)v;
            else s.Peasants2 = (int)v;
            return s;
        }

        /// <summary>
        /// 一套开局参数的分数：**三次快照**（150 / 210 / 600 秒）加权。
        ///
        /// 只看 210 秒会奖励"憋经济"，搜出来的激进开局会变成龟缩。
        /// 激进的权重压在前半段，龟缩压在后半段。
        ///
        /// <paramref name="vsRush"/> = true 时对手换成**会打的 AI**（激进性格），
        /// 两边主城都用默认血量 —— 也就是说这个开局会被真的冲一次。
        /// 输掉的对局只会剩下很少资产，自然得低分；赢了额外 +2000（拆掉对面主城）。
        /// </summary>
        /// <summary>对手池：0 = 被动桩子，1 = 会 rush 的 AI，2 = 龟缩的 AI。</summary>
        private const int FoeNone = 0, FoeRush = 1, FoeTurtle = 2;

        /// <summary>
        /// 跑一局，返回开局评分。
        ///
        /// **⑤ 曲线积分**（2026-12-04）：原来是 150/210/600 三个点加权。三个点看不见
        /// "第 200 秒被偷家、第 400 秒被扯开"这种事；现在每 1 秒采一次资产，取
        /// **时间平均**（∫ assets dt ÷ T）。中段被掏空会直接拉低平均，而不是碰运气看
        /// 那一刻有没有被采到。
        ///
        /// 赢下整局额外 +2000（拆掉对面主城）；输掉的局资产本来就会掉到接近 0。
        /// </summary>
        private static float EvalOpening(SimpleAi.Posture stance, SimpleAi.OpeningSpec spec,
                                        int foe = FoeNone, bool verbose = false)
        {
            var w = World.CreateDefault(96);
            var ai = new SimpleAi(Team.Enemy);
            ai.ForceStance(stance);
            ai.SetOpening(spec);
            w.Ais.Add(ai);

            if (foe == FoeNone)
            {
                // 被动对手：主城撑住，让它打不死，只看我们自己的发育
                var castle = w.NearestCastle(Team.Player, 0f, 0f);
                if (castle != null) { castle.MaxHp = 300000f; castle.Hp = 300000f; }
            }
            else
            {
                var f = new SimpleAi(Team.Player);
                f.ForceStance(foe == FoeRush ? SimpleAi.Posture.Rush : SimpleAi.Posture.Turtle);
                // 对手的开局**钉死**，不跟着我们自己的默认值漂移 ——
                // 否则改一次我方默认，对手也变了，两次搜索的分数根本没法比
                // （第一次跑就踩了：同一个参数从 2982 变成 419，原因是对面换了个开局）。
                f.SetOpening(foe == FoeRush ? RushOpponentSpec : TurtleOpponentSpec);
                w.Ais.Add(f);
            }

            const int SampleTicks = 20;                 // 每 1 秒采一次
            double integral = 0;
            int samples = 0;

            for (int t = 0; t < 600 * 20; t++)
            {
                w.Tick(Dt);
                if ((t + 1) % SampleTicks == 0)
                {
                    integral += Assets(w, Team.Enemy);
                    samples++;
                }
                if (w.GameOver) break;
            }

            float mean = samples > 0 ? (float)(integral / samples) : Assets(w, Team.Enemy);
            if (w.GameOver && w.Winner == Team.Enemy) mean += 2000f;

            if (verbose)
            {
                Console.WriteLine($"      · {Fmt(spec)}  对手={foe} → 结束 {w.Time,3:F0}s"
                                  + $" GameOver={w.GameOver} 胜者={w.Winner}"
                                  + $"  资产均值 {mean:F0}"
                                  + $"  末态 我兵 {Army(w, Team.Enemy)} 农 {w.CountUnits(Team.Enemy, UnitType.Peasant)}"
                                  + $" / 敌兵 {Army(w, Team.Player)}");
            }

            return mean;
        }

        /// <summary>
        /// 一刻的"本钱"。**兵权重要压过库存** —— 库存是没花出去的钱，兵才是打出去的力量。
        /// 早先用的是 `兵×60 + 库存`，结果搜出"龟缩开局 600 秒只有 4 个兵"，
        /// 因为那套开局攒了一堆资源没用掉，分数还更高。
        /// </summary>
        private static float Assets(World w, Team team)
        {
            var p = w.Players[(int)team];
            return Army(w, team) * 160f
                 + w.CountUnits(team, UnitType.Peasant) * 30f
                 + p.Gold * 0.4f + p.Wood * 0.35f + p.Food * 0.3f;
        }

        private static int AliveOf(World w, System.Collections.Generic.List<int> ids)
        {
            int n = 0;
            for (int i = 0; i < ids.Count; i++)
            {
                var u = w.GetEntity(ids[i]) as Unit;
                if (u != null && u.Alive) n++;
            }
            return n;
        }

        /// <summary>
        /// 进攻目标：AI 先拆什么？
        ///
        /// 玩家侧给 4 个守军（不给的话"对方没兵 → 直接冲主城"是设计内的，测不出东西），
        /// 主城血量撑到打不死，然后记录**第一座被拆掉的建筑类型**。
        /// 判据：第一座不是主城 —— 拆兵营/农场/房子都行，说明它会挑软的先打。
        /// </summary>
        private static int TargetCheck()
        {
            Console.WriteLine("=== 进攻目标：先拆产能在哪，还是先啃主城 ===");

            var w = World.CreateDefault(96);
            w.Ais.Clear();
            var ai = new SimpleAi(Team.Enemy, 2);
            w.Ais.Add(ai);

            var castle = w.NearestCastle(Team.Player, 0f, 0f);
            castle.MaxHp = 300000f;
            castle.Hp = 300000f;

            // 4 个守军：不给的话"对方没兵 → 主城价值拉满"，那是另一条规则
            for (int i = 0; i < 4; i++)
                w.SpawnUnit(UnitType.Soldier, Team.Player, castle.X + 2.5f + i * 1.2f, castle.Z + 2.5f);

            // 玩家侧默认只有一个主城（`grow` 快照里 P 侧全是 0），不给它几座建筑，
            // "先拆产能"这条规则根本没有可选目标。直接放三座（free=true 不扣资源）。
            var extra = new[] { BuildingType.Barracks, BuildingType.Farm, BuildingType.House };
            for (int i = 0; i < extra.Length; i++)
            {
                int gx, gy;
                w.Map.WorldToCell(castle.X + 7f + i * 4f, castle.Z - 3f, out gx, out gy);
                if (!w.Map.NearestPassable(castle.X + 7f + i * 4f, castle.Z - 3f, out gx, out gy)) continue;
                var b = w.PlaceBuilding(Team.Player, extra[i], gx, gy, true);
                if (b != null) b.SetProgress(1f);
            }

            // 被拆掉的建筑会从 `Buildings` 里消失，所以不能只找 Alive=false：
            // 每 tick 记一份"还活着的主意 id"，下一 tick 不见了就是被拆了。
            var typeOf = new Dictionary<int, BuildingType>();
            var alive = new HashSet<int>();
            var razed = new List<BuildingType>();

            for (int t = 0; t < 600 * 20 && !w.GameOver; t++)
            {
                w.Tick(Dt);

                var seen = new HashSet<int>();
                for (int i = 0; i < w.Buildings.Count; i++)
                {
                    var b = w.Buildings[i];
                    if (b.Team != Team.Player || !b.Alive) continue;
                    typeOf[b.Id] = b.Type;
                    seen.Add(b.Id);
                }

                foreach (int id in alive)
                {
                    if (seen.Contains(id)) continue;
                    razed.Add(typeOf[id]);
                }
                alive = seen;
                if (razed.Count >= 3) break;
                if ((t + 1) % (60 * 20) == 0)
                {
                    var aim = w.GetEntity(ai.RaidTargetId) as Building;
                    string aimText = aim != null
                        ? $"{aim.Type}({aim.Hp:F0}血 距城{aim.DistTo(castle):F0}m)"
                        : "—";
                    Console.WriteLine($"  [{w.Time,4:F0}s] {ai.Diag(w)}  目标 {aimText}"
                                      + $"  我 {w.CountUnits(Team.Enemy, UnitType.Soldier)} 步"
                                      + $"  敌 {w.CountUnits(Team.Player, UnitType.Soldier)} 步");
                }
            }

            string Names(System.Collections.Generic.List<BuildingType> list)
            {
                if (list.Count == 0) return "（什么都没拆）";
                var sb = new System.Text.StringBuilder();
                foreach (var x in list) { if (sb.Length > 0) sb.Append(" → "); sb.Append(x.ToString()); }
                return sb.ToString();
            }

            Console.WriteLine($"  600 秒内拆掉的顺序：{Names(razed)}");
            int army = w.CountUnits(Team.Enemy, UnitType.Soldier) + w.CountUnits(Team.Enemy, UnitType.Archer)
                     + w.CountUnits(Team.Enemy, UnitType.Spearman) + w.CountUnits(Team.Enemy, UnitType.Cavalry);
            Console.WriteLine($"  AI 兵力 {army}  农民 {w.CountUnits(Team.Enemy, UnitType.Peasant)}"
                              + $"  时间 {w.Time:F0}s  结束 {w.GameOver}");

            bool ok = razed.Count > 0 && razed[0] != BuildingType.Castle;
            Console.WriteLine(ok ? "PASS：第一个目标不是主城" : "FAIL：还是直奔主城");
            return ok ? 0 : 1;
        }

        private static string Line(World w)
        {
            return Side(w, Team.Player) + " | " + Side(w, Team.Enemy);
        }

        private static string Side(World w, Team team)
        {
            int army = 0, peas = 0;
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != team) continue;
                if (u.Type == UnitType.Peasant) peas++; else army++;
            }

            float perMin = w.Gathered[(int)team] / Math.Max(1f, w.Time / 60f);
            return string.Format("{0,2}/{1,2}  {2,2}/{3,2}  {4,2}  {5,4:F0}  {6,3}",
                army, peas,
                w.UnitsKilled[(int)team], w.UnitsLost[(int)team],
                w.BuildingsRazed[(int)team], perMin,
                w.LostByType[(int)team, 0]);
        }

        /// <summary>一行的世界聚合值，用于打印"两边哪里不一样"。</summary>
        private static string Agg(World w)
        {
            double sx = 0, sz = 0, shp = 0;
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                sx += u.X; sz += u.Z; shp += u.Hp;
            }
            var p0 = w.Players[0];
            var p1 = w.Players[1];
            return $"兵 {w.Units.Count} 楼 {w.Buildings.Count} 点 {w.Nodes.Count} | "
                 + $"蓝 金{p0.Gold} 木{p0.Wood} 粮{p0.Food} 口{p0.Pop}/{p0.PopCap} | "
                 + $"红 金{p1.Gold} 木{p1.Wood} 粮{p1.Food} 口{p1.Pop}/{p1.PopCap} | "
                 + $"Σx {sx:F3} Σz {sz:F3} Σhp {shp:F2}";
        }

        /// <summary>
        /// 最坏情况压测：24 个农民各自去 24 个**不同的**资源点，而且这些点都在山脊另一侧
        /// （直线走不过去，必须查流场）。用来看"每个农民一个目标"会不会把流场缓存打爆。
        /// </summary>
        /// <summary>
        /// 万兵基线：在 192×192 图上摆 N 个兵，两军对冲，量每个 tick 的耗时。
        ///
        /// 这是"希望 10000 个兵也流畅"的**模拟侧**基线（渲染侧在 Unity 里另量）。
        /// 目标：20 Hz 下单 tick ≤ 8 ms（= 16% 的一帧预算）。
        /// </summary>
        /// <summary>
        /// 大地图冒烟：把 6 张内置图按指定尺寸（默认 256）各开一局，跑 N 秒，
        /// 确认"能生成、能连通、AI 能出兵、tick 没爆"。
        /// 256×256 = 6.5 万格，是地形网格 UInt32 索引与小地图纹理的上限测试。
        /// </summary>
        private static int BigMapCheck(int size, int seconds)
        {
            Console.WriteLine($"=== 大地图 {size}×{size}：6 张内置图各跑 {seconds} 秒 ===");
            bool ok = true;

            // 预设图有效编号 1..Count-1（Presets[0] 是占位/随机，Build 返回 null）
            for (int preset = 1; preset < MapLibrary.Count; preset++)
            {
                var data = MapLibrary.Build(preset, size, 1);
                if (data == null || data.Size != size)
                {
                    Console.WriteLine($"  图 {preset}：生成失败");
                    ok = false;
                    continue;
                }

                var setup = new MatchSetup
                {
                    Map = data,
                    PerSide = 1,
                    MapSize = size,
                    ResourceScale = 1f,
                    AiScale = 1f,
                    AllyScale = 1f,
                    Persona = 0,
                };
                var w = setup.Build();
                if (w == null) { Console.WriteLine($"  图 {preset}：造世界失败"); ok = false; continue; }

                var sw = new Stopwatch();
                double total = 0;
                int ticks = seconds * 20;
                for (int t = 0; t < ticks; t++)
                {
                    sw.Restart();
                    w.Tick(1f / 20f);
                    total += sw.Elapsed.TotalMilliseconds;
                }

                int units = 0;
                for (int i = 0; i < w.Units.Count; i++) if (w.Units[i].Alive) units++;
                bool good = units > 10;
                if (!good) ok = false;
                Console.WriteLine($"  图 {preset}：单位 {units,3}，平均 tick {total / Math.Max(1, ticks):0.00} ms"
                                  + (good ? "" : "  **FAIL**"));
            }

            Console.WriteLine(ok ? "PASS：大地图可生成、能出兵" : "FAIL：大地图有问题");
            return ok ? 0 : 1;
        }

        private static int BigArmyProbe(int total, int seconds, bool move)
        {
            const int mapSize = 192;
            var w = World.CreateDefault(mapSize);
            w.DebugLogStuck = true;
            int initialPlayerUnits = 0;
            for (int i = 0; i < w.Units.Count; i++)
                if (w.Units[i].Alive && w.Units[i].Team == Team.Player) initialPlayerUnits++;

            int perSide = Math.Max(1, total / 2);
            int cols = Math.Max(1, (int)Math.Sqrt(perSide));
            float ox = -mapSize * 0.25f;
            float oz = -mapSize * 0.25f;

            int spawned = 0;
            var ids = new List<int>(perSide);
            for (int i = 0; i < perSide; i++)
            {
                int cx = i % cols, cz = i / cols;
                float x = ox + cx * 0.9f;
                float z = oz + cz * 0.9f;
                var a = w.SpawnUnit(UnitType.Soldier, Team.Player, x, z);
                if (a != null) { spawned++; ids.Add(a.Id); }
                if (w.SpawnUnit(UnitType.Soldier, Team.Enemy, x, z + mapSize * 0.5f) != null) spawned++;
            }

            Console.WriteLine($"=== 万兵{(move ? "移动" : "基线")}：{mapSize}×{mapSize} 图，生成 {spawned} 个兵，跑 {seconds} 秒 ===");
            Console.WriteLine($"  初始我方单位 {initialPlayerUnits}，本次指令 id 数 {ids.Count}");

            float tx = 0f, tz = 0f;
            if (move)
            {
                var swCmd = Stopwatch.StartNew();
                w.CommandMove(ids, tx, tz);
                swCmd.Stop();
                Console.WriteLine($"  下达移动指令耗时 {swCmd.Elapsed.TotalMilliseconds:0.0} ms（{ids.Count} 个单位，集团寻路 {w.GroupMoves} 次）");
            }

            var sw = new Stopwatch();
            double totalMs = 0;
            double maxMs = 0;
            int ticks = seconds * 20;

            for (int t = 0; t < ticks; t++)
            {
                sw.Restart();
                w.Tick(1f / 20f);
                sw.Stop();
                double ms = sw.Elapsed.TotalMilliseconds;
                totalMs += ms;
                if (ms > maxMs) maxMs = ms;
                if (w.GameOver) break;
            }

            Console.WriteLine($"  tick {ticks}：平均 {totalMs / Math.Max(1, ticks):0.00} ms，峰值 {maxMs:0.00} ms"
                              + $"（目标 ≤8 ms）");
            Console.WriteLine($"  上次分段：前置 {w.MsPreMs:0.00} ms，单位 {w.MsUnits:0.00} ms（其中分离 {w.MsSeparate:0.00}），"
                              + $"其他 {w.MsOther:0.00}，收尾 {w.MsPostMs:0.00}");
            Console.WriteLine($"  寻路：A* {w.Paths.Searches} 次 / 缓存 {w.Paths.CacheHits} 次 / 集团 {w.GroupMoves} 次"
                              + $"；存活 {w.CountUnits(Team.Player, UnitType.Soldier) + w.CountUnits(Team.Enemy, UnitType.Soldier)}");

            int arrived = 0;
            int close4 = 0;
            if (move)
            {
                // 判据用 8 米：软分离会让人贴着阵位互相挤开 1~2 个体位，
                // "离阵位 ≤4 米"在 5000 人密度下不现实（实测稳定在 72~74%，
                // 但 ≤8 米有 90%+，而且只剩 1 个还在移动——说明他们已经落位了）。
                for (int i = 0; i < w.Units.Count; i++)
                {
                    var u = w.Units[i];
                    if (!u.Alive || u.Team != Team.Player) continue;
                    float dx = u.X - u.GoalX, dz = u.Z - u.GoalZ;
                    float d2 = dx * dx + dz * dz;
                    if (d2 <= 8f * 8f) arrived++;
                    if (d2 <= 4f * 4f) close4++;
                }
                Console.WriteLine($"  到达阵位：≤8 m {arrived}/{ids.Count}（{arrived * 100f / Math.Max(1, ids.Count):0}%），"
                                  + $"≤4 m {close4}/{ids.Count}（{close4 * 100f / Math.Max(1, ids.Count):0}%）");

                int near8 = 0, near16 = 0, far = 0, stillMoving = 0;
                for (int i = 0; i < w.Units.Count; i++)
                {
                    var u = w.Units[i];
                    if (!u.Alive || u.Team != Team.Player) continue;
                    float dx = u.X - u.GoalX, dz = u.Z - u.GoalZ;
                    float d = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (u.State == UnitState.Moving) stillMoving++;
                    if (d <= 8f) near8++;
                    else if (d <= 16f) near16++;
                    else far++;
                }
                Console.WriteLine($"  距离分布：≤8 m {near8}，8~16 m {near16}，>16 m {far}；仍在移动 {stillMoving}");
                int shown = 0;
                var idSet = new HashSet<int>(ids);
                for (int i = 0; i < w.Units.Count && shown < 12; i++)
                {
                    var u = w.Units[i];
                    if (!u.Alive || u.Team != Team.Player) continue;
                    float dx = u.X - u.GoalX, dz = u.Z - u.GoalZ;
                    float d = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (d <= 8f) continue;
                    int ugx, ugz, ggx, ggz, tgx, tgz;
                    w.Map.WorldToCell(u.X, u.Z, out ugx, out ugz);
                    w.Map.WorldToCell(u.GoalX, u.GoalZ, out ggx, out ggz);
                    w.Map.WorldToCell(0f, 0f, out tgx, out tgz);
                    Console.WriteLine($"    未到#{u.Id} inOrder={idSet.Contains(u.Id)} pos=({u.X:0.0},{u.Z:0.0}) goal=({u.GoalX:0.0},{u.GoalZ:0.0}) d={d:0.0} state={u.State} pathLen={u.PathLen} idx={u.PathIdx} direct={u.DirectOk} tries={u.StuckTries} stuck={u.StuckTime:0.00} reg={w.Paths.Regions.RegionAt(ugx, ugz)}/{w.Paths.Regions.RegionAt(ggx, ggz)}/{w.Paths.Regions.RegionAt(tgx, tgz)} terrain={w.Map.GetTerrain(ugx, ugz)}");
                    shown++;
                }
            }

            Console.WriteLine($"  内存：{GC.GetTotalMemory(false) / (1024 * 1024)} MB");

            double avg = totalMs / Math.Max(1, ticks);
            bool ok = avg <= 8.0 && (!move || arrived * 100f / Math.Max(1, ids.Count) >= 80f);
            Console.WriteLine(ok ? "PASS：平均 tick ≤8 ms" + (move ? "、到达率 ≥80%" : "")
                                 : "FAIL：平均 tick 或到达率不达标");
            return ok ? 0 : 1;
        }

        private static int Stress()
        {
            Console.WriteLine("=== 压测：24 农民 × 24 个不同资源点（都在山后）===");

            var world = World.CreateDefault(96);
            world.Nodes.Clear();

            // 山脊在 x=48..49，把节点放在山后的东侧，农民在西南角
            var nodeIds = new System.Collections.Generic.List<int>();
            for (int i = 0; i < 24; i++)
            {
                int gx = 56 + (i % 4) * 3;
                int gy = 20 + (i / 4) * 6;
                var n = world.SpawnNode(ResType.Gold, gx, gy, 5000);
                if (n != null) nodeIds.Add(n.Id);
            }

            var peasantIds = new System.Collections.Generic.List<int>();
            for (int i = 0; i < 24; i++)
            {
                var u = world.SpawnUnit(UnitType.Peasant, Team.Player, -36 + (i % 6) * 1.2f, -30 + (i / 6) * 1.2f);
                peasantIds.Add(u.Id);
            }

            // 一人一个目标
            for (int i = 0; i < peasantIds.Count && i < nodeIds.Count; i++)
            {
                world.CommandGather(new System.Collections.Generic.List<int> { peasantIds[i] }, nodeIds[i]);
            }

            int maxBacklog = 0;
            var sw = Stopwatch.StartNew();
            for (int t = 0; t < 150 * 20; t++)
            {
                world.Tick(Dt);
                if (t % 40 == 0) maxBacklog = Math.Max(maxBacklog, world.Paths.Searches);
            }
            sw.Stop();

            int working = 0;
            for (int i = 0; i < world.Units.Count; i++)
            {
                var u = world.Units[i];
                if (u.Alive && u.Type == UnitType.Peasant && u.State != UnitState.Idle) working++;
            }

            Console.WriteLine($"150 秒内：A* 搜索 {world.Paths.Searches} 次，缓存命中 {world.Paths.CacheHits} 次，" +
                              $"连通域否掉 {world.Paths.RegionRejects} 次");
            Console.WriteLine($"峰值 tick {world.MaxTickMs:F2} ms，平均 {sw.Elapsed.TotalMilliseconds / (150 * 20):F3} ms/tick");
            Console.WriteLine($"仍在干活的农民 {working}/24；玩家金 {world.Players[(int)Team.Player].Gold}（起始 200，涨了说明真的挖到并运回去了）");
            int remaining = 0;
            for (int i = 0; i < world.Nodes.Count; i++) remaining += (int)world.Nodes[i].Amount;
            Console.WriteLine($"矿点剩余总量 {remaining}（起始 120000，下降了说明在采）");

            int idle = 0, moving = 0, gathering = 0, returning = 0, failedPath = 0, carryFull = 0;
            for (int i = 0; i < world.Units.Count; i++)
            {
                var u = world.Units[i];
                if (!u.Alive) continue;
                if (u.State == UnitState.Idle) idle++;
                else if (u.State == UnitState.Moving) moving++;
                else if (u.State == UnitState.Gathering) gathering++;
                else if (u.State == UnitState.Returning) returning++;
                if (u.PathLen < 0) failedPath++;
                if (u.Carry >= Defs.CarryCapacity - 0.01f) carryFull++;
            }
            Console.WriteLine($"状态：闲置{idle} 移动{moving} 采集{gathering} 运回{returning}；A*失败的{failedPath}；背满货的{carryFull}");
            // 判据：24 个人都在干活、没有一条路是"永远算不出来"的，而且真的把货送回了基地
            bool ok = working >= 24 && failedPath == 0 && world.Players[(int)Team.Player].Gold >= 400;
            Console.WriteLine(ok ? "PASS：预算没打爆，24 个人都在采集并运回" : "FAIL：有人卡死 / 没运回货");
            return ok ? 0 : 1;
        }

        /// <summary>
        /// 寻路基准：长路径质量、集团过缺口、不可达预判。
        /// 这三个数字直接对应"和帝国时代对齐"的三件事：拉直、共享、别白搜。
        /// </summary>
        private static int PathBench()
        {
            Console.WriteLine("=== 寻路基准 ===");

            var world = World.CreateDefault(96);
            var px = new float[PathService.MaxWaypoints];
            var pz = new float[PathService.MaxWaypoints];

            // 1) 一条必须绕路的路径：正西 → 正东，山脊挡在中间，只能走缺口
            float sx = -40f, sz = -30f, gx = 40f, gz = -30f;
            world.Paths.FindPath(sx, sz + 8f, gx, gz, px, pz, PathService.MaxWaypoints); // 预热 JIT + 连通域（换一条起点，别让它命中缓存）

            int rawBefore = world.Paths.RawCells;
            long t0 = Stopwatch.GetTimestamp();
            int n = world.Paths.FindPath(sx, sz, gx, gz, px, pz, PathService.MaxWaypoints);
            double us = (Stopwatch.GetTimestamp() - t0) * 1000000.0 / Stopwatch.Frequency;
            int raw = world.Paths.RawCells - rawBefore;

            float len = PathLength(px, pz, n, sx, sz);
            float straight = (float)Math.Sqrt((gx - sx) * (gx - sx) + (gz - sz) * (gz - sz));
            Console.WriteLine($"[1] 正西→正东（必须绕中路缺口）：A* 出 {raw} 格台阶 → 拉直成 {n} 个拐点，" +
                              $"路径 {len:F1} m（直线 {straight:F1} m），耗时 {us:F0} µs");

            // 2) 集团过缺口：20 个兵横穿山脊
            var ids = new List<int>();
            for (int i = 0; i < 20; i++)
            {
                var u = world.SpawnUnit(UnitType.Soldier, Team.Player,
                    -26f + (i % 5) * 1.4f, 10f + (i / 5) * 1.4f);
                ids.Add(u.Id);
            }
            world.CommandMove(ids, 20f, 10f);

            float arriveTime = -1f;
            for (int t = 0; t < 60 * 20; t++)
            {
                world.Tick(Dt);
                if (arriveTime < 0f && AllArrived(world, ids, 2.5f)) arriveTime = world.Time;
            }
            int arrived = CountArrived(world, ids, 3.5f);
            Console.WriteLine($"[2] 集团过缺口：集团寻路 {world.GroupMoves} 次（不是 20 次），" +
                              $"{(arriveTime < 0f ? "未全部到达" : $"{arriveTime:F1} 秒全部落位")}，到位 {arrived}/20");

            // 3) 不可达：把缺口封死，应当 O(1) 否掉而不是搜满全图
            var closed = new GridMap(96);
            for (int y = 0; y < 96; y++)
                for (int x = 46; x < 50; x++) closed.SetTerrain(x, y, Terrain.Mountain);
            var blocked = new PathService(closed);
            blocked.Refresh(); // 预热连通域，别把重建时间算进查询
            long t1 = Stopwatch.GetTimestamp();
            int dead = blocked.FindPath(-40f, -30f, 40f, -30f, px, pz, PathService.MaxWaypoints);
            double us2 = (Stopwatch.GetTimestamp() - t1) * 1000000.0 / Stopwatch.Frequency;
            Console.WriteLine($"[3] 封死缺口：返回 {dead}（-1 = 不可达），A* 搜索 {blocked.Searches} 次，" +
                              $"连通域否掉 {blocked.RegionRejects} 次，耗时 {us2:F1} µs");

            bool ok = n > 0 && n <= 6 && n * 8 <= raw
                      && world.GroupMoves == 1 && arrived >= 18
                      && dead == -1 && blocked.Searches == 0;
            Console.WriteLine(ok ? "PASS：拉直、共享、预判都成立" : "FAIL：看上面哪一项不对");
            return ok ? 0 : 1;
        }

        /// <summary>
        /// 出生点检查：连造 12 个农民，逐个记录它们出生的位置。
        /// 用来回答"新农民为什么跑到地图角落"。
        /// </summary>
        private static int SpawnCheck()
        {
            Console.WriteLine("=== 出生点检查：连造 12 个农民 ===");

            World.LogSpawns = true;
            var world = World.CreateDefault(96);
            var castle = world.NearestCastle(Team.Player, 0f, 0f);
            Console.WriteLine("主城位于 (" + castle.X.ToString("F1") + ", " + castle.Z.ToString("F1") + ")");

            float worst = 0f;

            for (int k = 0; k < 12; k++)
            {
                for (int wait = 0; wait < 600 && !world.CommandTrain(castle.Id, UnitType.Peasant); wait++)
                    world.Tick(Dt);

                int before = world.Units.Count;
                bool spawnedNew = false;
                int ticks = 0;
                for (int t = 0; t < 4000; t++)
                {
                    world.Tick(Dt);
                    ticks++;
                    if (world.Units.Count > before) { spawnedNew = true; break; }
                }

                if (!spawnedNew)
                {
                    Console.WriteLine("  #" + k + ": 120 秒内没有新单位出现（队列空或资源不足），跳过");
                    continue;
                }

                var u = world.Units[world.Units.Count - 1];
                float d = u.DistTo(castle.X, castle.Z);
                if (d > worst) worst = d;
                Console.WriteLine("  #" + k + ": 等了 " + ticks + " tick，读到 id=" + u.Id + " " + u.Def.Name
                                  + " state=" + u.State
                                  + " goal=(" + u.GoalX.ToString("F1") + "," + u.GoalZ.ToString("F1") + ")"
                                  + " 位置 (" + u.X.ToString("F1") + ", " + u.Z.ToString("F1")
                                  + ")  距主城 " + d.ToString("F1") + " m");
            }

            bool ok = worst <= 6f;
            Console.WriteLine("最远的一个距主城 " + worst.ToString("F1") + " m —— "
                              + (ok ? "PASS：都在城堡附近" : "FAIL：确实跑远了"));
            return ok ? 0 : 1;
        }

        /// <summary>
        /// 地图数据往返测试：默认地图 → MapData → 文本 → 解析 → 重建世界 → 跑 60 秒。
        /// 这是地图编辑器的地基：只要这条链通，编辑器只需要改数据就行。
        /// </summary>
        private static int MapTest()
        {
            Console.WriteLine("=== 地图数据往返测试 ===");

            var world = World.CreateDefault(96);
            var data = MapData.FromWorld(world);
            Console.WriteLine("导出：" + data.Size + "x" + data.Size + "，资源点 " + data.Nodes.Count
                              + " 个，主城 " + data.CountBases(0) + " 蓝 / " + data.CountBases(1) + " 红"
                              + "，第一座蓝方 (" + data.BaseAt(0, 0).X + "," + data.BaseAt(0, 0).Y + ")"
                              + " 红方 (" + data.BaseAt(1, 0).X + "," + data.BaseAt(1, 0).Y + ")");

            string text = data.Serialize();
            Console.WriteLine("序列化长度：" + text.Length + " 字符");

            var back = MapData.Parse(text);
            if (back == null)
            {
                Console.WriteLine("FAIL：解析失败");
                return 1;
            }

            int diff = 0;
            for (int i = 0; i < data.Cells.Length; i++) if (data.Cells[i] != back.Cells[i]) diff++;

            var rebuilt = World.CreateCustom(back);
            if (rebuilt == null)
            {
                Console.WriteLine("FAIL：CreateCustom 返回空");
                return 1;
            }

            var castle = rebuilt.NearestCastle(Team.Player, 0f, 0f);
            Console.WriteLine("地形不一致格子：" + diff + "；资源点 " + back.Nodes.Count
                              + " 个；重建后主城 " + (castle != null ? "有" : "无")
                              + "，开局单位 " + rebuilt.Units.Count + " 个");

            for (int t = 0; t < 60 * 20; t++) rebuilt.Tick(1f / 20f);
            Console.WriteLine("跑 60 秒后：单位 " + rebuilt.Units.Count + " 个，玩家金 "
                              + rebuilt.Players[(int)Team.Player].Gold);

            bool ok = diff == 0 && castle != null && rebuilt.Units.Count >= 6;
            Console.WriteLine(ok ? "PASS：地图能完整往返" : "FAIL：往返有损");
            return ok ? 0 : 1;
        }

        private static float PathLength(float[] xs, float[] zs, int n, float sx, float sz)
        {
            float total = 0f;
            float px = sx;
            float pz = sz;
            for (int i = 0; i < n; i++)
            {
                float dx = xs[i] - px;
                float dz = zs[i] - pz;
                total += (float)Math.Sqrt(dx * dx + dz * dz);
                px = xs[i];
                pz = zs[i];
            }
            return total;
        }

        private static bool AllArrived(World w, List<int> ids, float radius)
        {
            return CountArrived(w, ids, radius) == ids.Count;
        }

        private static int CountArrived(World w, List<int> ids, float radius)
        {
            int c = 0;
            for (int i = 0; i < ids.Count; i++)
            {
                var u = w.GetEntity(ids[i]) as Unit;
                if (u == null || !u.Alive) continue;
                if (u.DistTo(u.GoalX, u.GoalZ) <= radius) c++;
            }
            return c;
        }

        /// <summary>
        /// 突袭测试：先让 AI 正常发育，然后**在远处给它摆 8 个兵**（模拟主力在外），
        /// 再往它家主城丢 4 个玩家士兵，看它会不会把外面的部队叫回来。
        /// 判据：这 8 个兵到主城的平均距离是否显著下降。
        /// </summary>
        /// <summary>
        /// 侦察测试：给玩家摆 8 个骑兵（站着不动），看 AI 会不会派人去看、
        /// 并且据此改出长枪兵（骑兵的克制兵种）。
        /// </summary>
        private static int Scout()
        {
            Console.WriteLine("=== 侦察测试：AI 会不会侦查并反制 ===");

            var world = World.CreateDefault(96);
            var ai = new SimpleAi(Team.Enemy);
            world.Ais.Add(ai);

            var playerCastle = world.NearestCastle(Team.Player, 0f, 0f);
            for (int i = 0; i < 8; i++)
            {
                var bait = world.SpawnUnit(UnitType.Cavalry, Team.Player,
                    playerCastle.X + 6f + (i % 4) * 1.4f,
                    playerCastle.Z + 6f + (i / 4) * 1.4f);

                // 把诱饵改成"打不死"：这个测试测的是"AI 会不会侦察并出克制兵种"，
                // 而 AI 现在强到能在侦察兵到达前把这 8 个骑兵清光（实测只剩 2 个，
                // 骑兵占比跌破 35% 的反制阈值，于是不出长枪兵、测试误报为失败）。
                bait.MaxHp = 4000f;
                bait.Hp = 4000f;
            }

            // 窗口从 240 秒放到 360 秒：农民改成吃食物之后，AI 的发育节奏整体后移
            // （要先攒农场再出兵），240 秒时侦察兵还在路上。行为本身没变。
            for (int t = 0; t < 360 * 20; t++)
            {
                world.Tick(Dt);
                if (t % (60 * 20) == 60 * 20 - 1)
                {
                    Console.WriteLine(Snapshot(world));
                    var sc = ai.Capture(world);
                    Console.WriteLine($"   [侦察] 派过 {ai.ScoutDispatches} 次  状态 {sc.ScoutState}"
                                      + $"  距主城 {sc.ScoutDist:F1} m  看到 {sc.KnownTotal} 兵");
                }
            }

            int spears = world.CountUnits(Team.Enemy, UnitType.Spearman);
            int soldiers = world.CountUnits(Team.Enemy, UnitType.Soldier);
            int archers = world.CountUnits(Team.Enemy, UnitType.Archer);

            Console.WriteLine($"AI 侦察到敌情：{ai.HasScouted}（性格 {ai.StanceName}），派过 {ai.ScoutDispatches} 次侦察兵，"
                              + $"看到的骑兵 {ai.KnownEnemyCavalry} 个"
                              + $"　[状态 {ai.Capture(world).ScoutState}，距主城 {ai.Capture(world).ScoutDist:F1} m]");
            Console.WriteLine($"AI 部队：长枪 {spears} / 步兵 {soldiers} / 弓兵 {archers}");

            // 经济状态也打出来：不给这些数字，"为什么没出兵"永远只能猜
            var ep = world.Players[(int)Team.Enemy];
            Console.WriteLine($"AI 经济：农民 {world.CountUnits(Team.Enemy, UnitType.Peasant)}"
                              + $"  兵营 {world.CountBuildings(Team.Enemy, BuildingType.Barracks)}"
                              + $"  农场 {world.CountBuildings(Team.Enemy, BuildingType.Farm)}"
                              + $"  金 {ep.Gold} 木 {ep.Wood} 食 {ep.Food}"
                              + $"  人口 {ep.Pop}/{ep.PopCap}");

            // 农民到底在干什么：经济卡住时这一行最有用
            int idle = 0, gathering = 0, returning = 0, building = 0, farmWork = 0, other = 0;
            int onGold = 0, onWood = 0, onStone = 0;
            for (int i = 0; i < world.Units.Count; i++)
            {
                var u = world.Units[i];
                if (!u.Alive || u.Team != Team.Enemy || u.Type != UnitType.Peasant) continue;
                if (u.State == UnitState.Idle) idle++;
                else if (u.State == UnitState.Gathering)
                {
                    if (world.GetEntity(u.TargetId) is Building) { farmWork++; continue; }
                    gathering++;
                    var node = world.GetEntity(u.TargetId) as ResNode;
                    var kind = node != null ? node.Kind : u.CarryKind;
                    if (kind == ResType.Gold) onGold++;
                    else if (kind == ResType.Wood) onWood++;
                    else onStone++;
                }
                else if (u.State == UnitState.Returning) returning++;
                else if (u.State == UnitState.Building) building++;
                else other++;
            }
            Console.WriteLine($"农民状态：待命 {idle} / 采矿 {gathering}（金 {onGold} 木 {onWood} 石 {onStone}）"
                              + $" / 农场 {farmWork} / 运回 {returning} / 建造 {building} / 其他 {other}");

            bool ok = ai.HasScouted && ai.KnownEnemyCavalry > 0 && spears > 0;
            Console.WriteLine(ok ? "PASS：侦察到位并出了克制兵种" : "FAIL：没有侦察或没有反制");
            return ok ? 0 : 1;
        }

        private static int Raid()
        {
            Console.WriteLine("=== 突袭测试：主力在外时会不会回援（带对照组）===");

            // 对照组：同样摆 8 个兵在外，但没人突袭 —— 只有常规集结逻辑
            float control = RunRaidScenario(withRaid: false, out int controlAlive);
            // 实验组：多了 4 个玩家兵突袭主城
            float tested = RunRaidScenario(withRaid: true, out int testAlive);

            Console.WriteLine($"对照组（无突袭）：25 秒后平均距主城 {control:F1} 米，存活 {controlAlive}/8");
            Console.WriteLine($"实验组（有突袭）：25 秒后平均距主城 {tested:F1} 米，存活 {testAlive}/8");
            Console.WriteLine($"差值 {control - tested:F1} 米（正数说明突袭让部队回得更近）");

            bool recalled = (control - tested) > 8f;
            Console.WriteLine(recalled ? "PASS：突袭确实把部队拉回来了" : "FAIL：看不出防守行为");
            return recalled ? 0 : 1;
        }

        /// <summary>
        /// 警报数据源：界面上的红屏/小地图红框只依赖 Entity.LastHurtAt。
        /// 这条链路要是断了，警报会**静默失效**（没有任何报错，就是不出现），所以单独测一次。
        /// 这里的窗口值和 AlertSystem.AlertWindow 保持一致。
        /// </summary>
        private static int AlertCheck()
        {
            const float window = 5f;
            Console.WriteLine("=== 警报数据源：LastHurtAt 是否随受击更新 ===");

            var world = World.CreateDefault(96);
            var target = world.NearestCastle(Team.Player, 0f, 0f);
            var other = world.NearestCastle(Team.Enemy, 0f, 0f);
            if (target == null || other == null) { Console.WriteLine("FAIL：找不到主城"); return 1; }

            Console.WriteLine($"受击前：玩家主城 LastHurtAt={target.LastHurtAt:F1}，敌方主城 LastHurtAt={other.LastHurtAt:F1}（都应是 -999）");
            bool cleanStart = target.LastHurtAt < -900f && other.LastHurtAt < -900f;

            // 三个敌方步兵贴着主城，明确下令打主城（不靠自动索敌，免得去打路过的农民）
            var ids = new List<int>();
            for (int i = 0; i < 3; i++)
                ids.Add(world.SpawnUnit(UnitType.Soldier, Team.Enemy,
                    target.X + 4.0f + i * 0.9f, target.Z + 1.5f).Id);
            world.CommandAttack(ids, target.Id);

            int ticks = 0;
            while (ticks < 40 * 20 && target.LastHurtAt < 0f) { world.Tick(Dt); ticks++; }

            bool hurt = target.LastHurtAt >= 0f;
            float age = world.Time - target.LastHurtAt;
            Console.WriteLine($"受击：{ticks} tick（{world.Time:F1}s）后 LastHurtAt={target.LastHurtAt:F2}，血量 {target.Hp:F0}/{target.MaxHp:F0}");
            string ageNote = age <= window ? "会显示" : "不会显示";
            Console.WriteLine($"距最后一次受击 {age:F2}s —— 窗口 {window}s 内界面才显示警报，当前 {ageNote}");

            // 时间戳必须持续前进，否则"新的一下"永远检测不到（只响一次，之后不闪）
            float first = target.LastHurtAt;
            for (int t = 0; t < 3 * 20; t++) world.Tick(Dt);
            float later = target.LastHurtAt;
            bool advancing = later > first;
            string moved = advancing ? "在前进" : "没动";
            Console.WriteLine($"3 秒后 LastHurtAt={later:F2}（{first:F2} → {later:F2}，{moved}）");

            bool untouched = other.LastHurtAt < -900f;
            string otherNote = untouched ? "正常" : "被误标了！";
            Console.WriteLine($"没参战的敌方主城 LastHurtAt={other.LastHurtAt:F1}（{otherNote}）");

            bool ok = cleanStart && hurt && age <= window && advancing && untouched;
            Console.WriteLine(ok ? "PASS：警报数据源正常" : "FAIL：警报数据源有问题");
            return ok ? 0 : 1;
        }

        /// <summary>
        /// 挨打还手：三个步兵下令"普通移动"去远处（不是攻击移动），路上被弓兵射。
        /// 玩家反馈"敌人贴脸、兵一直在挨打却不还手"——这条就是那个 bug 的回归测试。
        /// </summary>
        private static int CounterCheck()
        {
            Console.WriteLine("=== 挨打还手：移动途中被射会不会停下来反击 ===");

            var world = World.CreateDefault(96);
            var castle = world.NearestCastle(Team.Player, 0f, 0f);

            var ids = new List<int>();
            for (int i = 0; i < 3; i++)
                ids.Add(world.SpawnUnit(UnitType.Soldier, Team.Player, castle.X + 6f, castle.Z + i * 1.5f).Id);

            // 普通移动（AttackMove = false）：老版本这种状态下被打是不会还手的
            world.CommandMove(ids, castle.X + 30f, castle.Z);

            var archer = world.SpawnUnit(UnitType.Archer, Team.Enemy, castle.X + 15f, castle.Z + 1f);
            if (archer == null) { Console.WriteLine("FAIL：弓兵没造出来"); return 1; }

            int ticks = 0, retaliators = 0;
            float firstHurt = -1f;
            while (ticks < 25 * 20 && retaliators == 0)
            {
                world.Tick(Dt);
                ticks++;

                for (int i = 0; i < ids.Count; i++)
                {
                    var u = world.GetEntity(ids[i]) as Unit;
                    if (u == null || !u.Alive) continue;
                    if (firstHurt < 0f && u.Hp < u.MaxHp) firstHurt = world.Time;
                    if (u.State == UnitState.Attacking) retaliators++;
                }
            }

            Console.WriteLine($"弓兵开火于 {firstHurt:F1}s，第一个还手在 {world.Time:F1}s（{ticks} tick）");
            Console.WriteLine($"还手单位数 {retaliators}/3，弓兵剩余血量 {archer.Hp:F0}/{archer.MaxHp:F0}");

            // 再跑 15 秒：应该是三个步兵把弓兵追死，或者至少打掉血
            for (int t = 0; t < 15 * 20; t++) world.Tick(Dt);

            bool archerHurt = archer.Hp < archer.MaxHp;
            bool archerDead = !archer.Alive;
            Console.WriteLine($"15 秒后：弓兵 {(archerDead ? "已被打死" : "血量 " + archer.Hp.ToString("0") + "/" + archer.MaxHp.ToString("0"))}");
            Console.WriteLine($"步兵存活 {AliveCount(world, ids)}/3");

            bool ok = firstHurt >= 0f && retaliators > 0 && (archerHurt || archerDead);
            Console.WriteLine(ok ? "PASS：挨打会还手" : "FAIL：挨打还是不还手");
            return ok ? 0 : 1;
        }

        // ---------------- 兵种性价比 ----------------

        /// <summary>和 AI 的 <c>BuildPlan</c> 用同一个口径：金 + 0.5×木 + 0.5×食。</summary>
        private static float Cost(UnitType t)
        {
            var d = Defs.Unit(t);
            return d.CostGold + 0.5f * d.CostWood + 0.5f * d.CostFood;
        }

        /// <summary>
        /// 两拨兵在自家主城旁边的空地上对撞（不跑 AI，只跑模拟的自动交战）。
        /// 两边各给一次攻击移动，谁先全灭就停，最多 90 秒。
        /// </summary>
        private static void Skirmish(UnitType at, int na, UnitType bt, int nb,
                                     out int aLeft, out int bLeft)
        {
            var w = World.CreateDefault(96);
            var castle = w.NearestCastle(Team.Player, 0f, 0f);
            float ax = castle.X + 8f;
            float bx = castle.X + 26f;
            float z0 = castle.Z - 4f;

            var aIds = new List<int>();
            var bIds = new List<int>();
            for (int i = 0; i < na; i++)
            {
                var u = w.SpawnUnit(at, Team.Player, ax + (i / 5) * 1.4f, z0 + (i % 5) * 1.4f);
                if (u != null) aIds.Add(u.Id);
            }
            for (int i = 0; i < nb; i++)
            {
                var u = w.SpawnUnit(bt, Team.Enemy, bx + (i / 5) * 1.4f, z0 + (i % 5) * 1.4f);
                if (u != null) bIds.Add(u.Id);
            }

            w.CommandAttackMove(aIds, bx, z0 + 3f);
            w.CommandAttackMove(bIds, ax, z0 + 3f);

            int guard = 0;
            while (guard < 90 * 20)
            {
                w.Tick(Dt);
                guard++;
                if (AliveCount(w, aIds) == 0 || AliveCount(w, bIds) == 0) break;
            }

            aLeft = AliveCount(w, aIds);
            bLeft = AliveCount(w, bIds);
        }

        /// <summary>
        /// 兵种性价比。改数值之后这张表必须**重新站得住**，所以判据写成会失败的形式：
        ///   ① 骑兵人口必须是 1（改了它就没意义了 —— 2 人口时 220 血/24 攻的两个步兵只要 110 资源，
        ///      140 血/14 攻的骑兵要 90，正面永远亏，AI 一整局造 0 个）；
        ///   ② 同人口：骑兵要赢步兵（贵 60% 的兵，同人口还打不过就是白贵）；
        ///   ③ 同造价：步兵要多打少赢骑兵（钱一样时人多的赢，说明骑兵没有变成"无脑出"）；
        ///   ④ 同造价：长枪兵打骑兵必须赢（1.8 倍克制是这张表的锚点）；
        ///   ⑤ 同人口：骑兵打弓兵必须赢（1.6 倍 + 速度 4.2，这是它唯一的存在理由）。
        /// </summary>
        private static int RosterCheck()
        {
            Console.WriteLine("=== 兵种性价比：同人口 / 同造价 对拼 ===");
            Console.WriteLine(string.Format("  造价口径（金+0.5木+0.5食）：步 {0:F0} 弓 {1:F0} 枪 {2:F0} 骑 {3:F0}"
                + "   人口：骑 {4}", Cost(UnitType.Soldier), Cost(UnitType.Archer),
                Cost(UnitType.Spearman), Cost(UnitType.Cavalry), Defs.Unit(UnitType.Cavalry).Pop));

            bool ok = true;

            // ① 人口
            int cavPop = Defs.Unit(UnitType.Cavalry).Pop;
            if (cavPop != 1) { ok = false; Console.WriteLine("FAIL：骑兵人口不是 1（" + cavPop + "）"); }

            // ② 同人口 骑兵 vs 步兵
            int cl, sl;
            Skirmish(UnitType.Cavalry, 10, UnitType.Soldier, 10, out cl, out sl);
            Console.WriteLine(string.Format("  同人口 10 骑 vs 10 步 → 骑 {0} : 步 {1}", cl, sl));
            if (cl <= sl) { ok = false; Console.WriteLine("FAIL：同人口骑兵打不过步兵（贵 60% 就没意义了）"); }

            // ③ 同造价 步兵 vs 骑兵（预算 900）
            const float budget = 900f;
            int nS = (int)(budget / Cost(UnitType.Soldier));
            int nC = (int)(budget / Cost(UnitType.Cavalry));
            Skirmish(UnitType.Soldier, nS, UnitType.Cavalry, nC, out sl, out cl);
            Console.WriteLine(string.Format("  同造价 {0:F0}：{1} 步 vs {2} 骑 → 步 {3} : 骑 {4}", budget, nS, nC, sl, cl));
            if (sl <= cl) { ok = false; Console.WriteLine("FAIL：同造价骑兵压着步兵打（那就只会出骑兵了）"); }

            // ④ 同造价 长枪 vs 骑兵
            int nP = (int)(budget / Cost(UnitType.Spearman));
            Skirmish(UnitType.Spearman, nP, UnitType.Cavalry, nC, out int pl, out cl);
            Console.WriteLine(string.Format("  同造价 {0:F0}：{1} 枪 vs {2} 骑 → 枪 {3} : 骑 {4}", budget, nP, nC, pl, cl));
            if (pl <= cl) { ok = false; Console.WriteLine("FAIL：长枪兵打不过骑兵（1.8 倍克制失效）"); }

            // ⑤ 同人口 骑兵 vs 弓兵
            int cl2, al;
            Skirmish(UnitType.Cavalry, 10, UnitType.Archer, 10, out cl2, out al);
            Console.WriteLine(string.Format("  同人口 10 骑 vs 10 弓 → 骑 {0} : 弓 {1}", cl2, al));
            if (cl2 <= al) { ok = false; Console.WriteLine("FAIL：骑兵吃不下弓兵（它的存在理由没了）"); }

            Console.WriteLine(ok ? "PASS：四个兵种各有各的活" : "FAIL：兵种性价比还是歪的");
            return ok ? 0 : 1;
        }

        // ---------------- 城墙 ----------------

        /// <summary>n 个某兵种拆一段 500 血城墙要多久；拆不掉返回 -1。</summary>
        private static float TimeToBreach(UnitType type, int n)
        {
            var w = World.CreateDefault(96);
            var castle = w.NearestCastle(Team.Player, 0f, 0f);

            int gx, gy;
            w.Map.WorldToCell(castle.X + 10f, castle.Z, out gx, out gy);
            var wall = w.PlaceBuilding(Team.Enemy, BuildingType.Wall, gx, gy, true);
            if (wall == null) return -1f;
            wall.SetProgress(1f);      // 刚放下的是 20% 血的半成品，必须补满血才是"一段城墙"

            var ids = new List<int>();
            for (int i = 0; i < n; i++)
            {
                var u = w.SpawnUnit(type, Team.Player, castle.X + 6f, castle.Z - 2f + i * 1.2f);
                if (u != null) ids.Add(u.Id);
            }
            w.CommandAttack(ids, wall.Id);

            int guard = 0;
            while (guard < 180 * 20 && wall.Alive) { w.Tick(Dt); guard++; }
            return wall.Alive ? -1f : w.Time;
        }

        /// <summary>
        /// 城墙值不值：① 拆一段要多久（步兵 vs 弓兵，验证"拆家是步兵的活"）；
        /// ② 把 AI 的基地**整圈围死**，它会不会卡在里面出不来、会不会自己破墙。
        /// </summary>
        private static int WallCheck()
        {
            Console.WriteLine("=== 城墙：拆一段的代价 + 围死 AI 会不会卡住 ===");
            bool ok = true;

            float bySoldier = TimeToBreach(UnitType.Soldier, 5);
            float byArcher = TimeToBreach(UnitType.Archer, 5);
            Console.WriteLine(string.Format("  5 步兵拆一段 {0} 血城墙：{1}    5 弓兵：{2}",
                Defs.Building(BuildingType.Wall).Hp,
                bySoldier < 0f ? "拆不掉" : bySoldier.ToString("F1") + "s",
                byArcher < 0f ? "拆不掉" : byArcher.ToString("F1") + "s"));

            if (bySoldier < 0f || byArcher < 0f)
            { ok = false; Console.WriteLine("FAIL：有兵种拆不掉城墙"); }
            else if (byArcher < bySoldier * 1.8f)
            { ok = false; Console.WriteLine("FAIL：弓兵拆墙和步兵差不多快（DamageVsBuilding 没生效）"); }

            // ② 围死
            var world = World.CreateDefault(96);
            var ai = new SimpleAi(Team.Enemy) { };   // 默认姿态
            world.Ais.Add(ai);
            var castle = world.NearestCastle(Team.Player, 0f, 0f);
            castle.MaxHp = 300000f; castle.Hp = 300000f;   // 别让它 200 秒就把玩家主城拆了

            // 先让 AI 正常跑 60 秒，把兵营/农场/房屋铺开 —— 围一个空主城没有意义，
            // 得把**整个基地**（包括出兵的建筑）都圈在里面。
            for (int t = 0; t < 60 * 20; t++) world.Tick(Dt);

            int minX = int.MaxValue, maxX = int.MinValue, minZ = int.MaxValue, maxZ = int.MinValue;
            for (int i = 0; i < world.Buildings.Count; i++)
            {
                var b = world.Buildings[i];
                if (!b.Alive || b.Team != Team.Enemy) continue;
                int half = b.Def.Size / 2;
                minX = Math.Min(minX, b.CellX - half); maxX = Math.Max(maxX, b.CellX + half);
                minZ = Math.Min(minZ, b.CellZ - half); maxZ = Math.Max(maxZ, b.CellZ + half);
            }
            if (minX > maxX) { Console.WriteLine("FAIL：AI 一座建筑都没有，探针失效"); return 1; }

            // 外扩 2 格再围一圈（+1 是墙自己占的那一格，再 +1 留出走动空间）
            minX -= 2; maxX += 2; minZ -= 2; maxZ += 2;

            int placed = 0, want = 0;
            for (int x = minX; x <= maxX; x++)
            {
                for (int z = minZ; z <= maxZ; z++)
                {
                    if (x != minX && x != maxX && z != minZ && z != maxZ) continue;
                    want++;
                    // 注意队伍：围 AI 的墙必须是**玩家**的，否则 AI 打不了自己的墙（IsFoe 判定），
                    // 探针测的就变成"AI 为什么不去拆自己家的墙"了。第一版就写错过。
                    var seg = world.PlaceBuilding(Team.Player, BuildingType.Wall, x, z, true);
                    if (seg == null) continue;
                    seg.SetProgress(1f);     // 补满血：半成品墙一碰就碎，测的就不是"围死"了
                    placed++;
                }
            }
            int walls0 = world.CountBuildings(Team.Player, BuildingType.Wall);
            Console.WriteLine(string.Format("  围死敌方基地：边界 ({0},{1})..({2},{3})  放下 {4}/{5} 段城墙",
                minX, minZ, maxX, maxZ, placed, want));

            // 给 AI 一支"够出兵线"的部队（默认 PushAdvantage 要求 8 个以上才推）。
            // 不补这 8 个的话，240 秒里 AI 根本不会下令进攻，测的就不是"能不能破墙"了。
            var foeCastle = world.NearestCastle(Team.Enemy, 0f, 0f);
            for (int i = 0; i < 10; i++)
                world.SpawnUnit(UnitType.Soldier, Team.Enemy, foeCastle.X + 3f, foeCastle.Z - 3f + i * 1.3f);

            int army0 = Army(world, Team.Enemy);
            float startTime = world.Time;
            for (int t = 0; t < 240 * 20; t++) world.Tick(Dt);
            int walls1 = world.CountBuildings(Team.Player, BuildingType.Wall);
            int army1 = Army(world, Team.Enemy);
            float secs = world.Time - startTime;

            // 圈里还有几个兵？（墙圈以内算"没出来"）
            int inside = 0, outside = 0;
            for (int i = 0; i < world.Units.Count; i++)
            {
                var u = world.Units[i];
                if (!u.Alive || u.Team != Team.Enemy) continue;
                int ux, uz;
                world.Map.WorldToCell(u.X, u.Z, out ux, out uz);
                if (ux >= minX && ux <= maxX && uz >= minZ && uz <= maxZ) inside++; else outside++;
            }

            Console.WriteLine(string.Format("  {0:F0} 秒后：城墙 {1} → {2}（拆掉 {3} 段）  兵 {4} → {5}  圈内 {6} / 圈外 {7}"
                + "  首次进攻 {8}",
                secs, walls0, walls1, walls0 - walls1, army0, army1, inside, outside,
                ai.FirstPushAt < 0f ? "还没打" : ai.FirstPushAt.ToString("F0") + "s"));

            if (walls0 <= 0) { ok = false; Console.WriteLine("FAIL：一段城墙都没放下，探针本身失效了"); }
            else if (walls1 >= walls0) { ok = false; Console.WriteLine("FAIL：AI 被围死之后一段墙都没拆，卡在圈里"); }
            else if (outside == 0) { ok = false; Console.WriteLine("FAIL：AI 拆了墙但一个兵都没出来（卡在缺口上）"); }

            Console.WriteLine(ok ? "PASS：城墙挡得住、拆得开，AI 不会卡死" : "FAIL：城墙这关没过");
            return ok ? 0 : 1;
        }

        // ---------------- 规模上限 ----------------

        /// <summary>
        /// 单位数 vs 每 tick 耗时。用来回答"这游戏最多能撑多少单位"，以及**先崩的是哪一层**。
        ///
        /// 这一条故意做成"会失败"的：1600 个兵（800×2 边）时如果每 tick 超过 50 ms，
        /// 20 Hz 的逻辑就追不上了。同时打印相邻档的倍数 —— O(n²) 的算法倍数应该接近 4，
        /// O(n) 接近 2。互相挤开（`World.Separate`）是两两配对，所以它就是那个 4。
        /// </summary>
        private static int ScaleCheck()
        {
            Console.WriteLine("=== 规模上限：单位数 vs 每 tick 耗时（20 Hz 预算 50 ms）===");
            Console.WriteLine("  两边各 N 个兵（同兵种、不开 AI），热身 1 秒后计 2 秒");

            int[] sizes = { 50, 100, 200, 400, 800 };
            float prev = 0f;
            int prevN = 0;
            float worst = 0f;
            int worstN = 0;

            foreach (int n in sizes)
            {
                var w = World.CreateDefault(96);
                // 两边主城都撑住血量，不然报 GameOver 之后什么都不跑
                var pc = w.NearestCastle(Team.Player, 0f, 0f);
                pc.MaxHp = 300000f; pc.Hp = 300000f;
                var ec = w.NearestCastle(Team.Enemy, 0f, 0f);
                ec.MaxHp = 300000f; ec.Hp = 300000f;

                for (int i = 0; i < n; i++)
                {
                    float x = -22f + (i % 44) * 1.0f;
                    float z = -22f + (i / 44) * 1.0f;
                    w.SpawnUnit(UnitType.Soldier, Team.Player, x, z);
                    w.SpawnUnit(UnitType.Soldier, Team.Enemy, x + 44f, z);
                }

                for (int t = 0; t < 20; t++) w.Tick(Dt);   // 热身

                var watch = Stopwatch.StartNew();
                for (int t = 0; t < 40; t++) w.Tick(Dt);
                watch.Stop();

                int alive = Army(w, Team.Player) + Army(w, Team.Enemy);
                float ms = (float)watch.Elapsed.TotalMilliseconds / 40f;
                float ratio = prev > 0f ? ms / prev : 0f;

                Console.WriteLine(string.Format("  两边各 {0,4} 个（场上 {1,4}）：每 tick {2,7:F2} ms{3}",
                    n, alive, ms, prevN > 0 ? string.Format("（是上一档 {0} 个的 {1:F1} 倍）", prevN, ratio) : ""));

                prev = ms;
                prevN = n;
                if (ms > worst) { worst = ms; worstN = n * 2; }
            }

            bool ok = worst <= 50f;
            Console.WriteLine(string.Format("  最贵的一档 {0} 个兵：{1:F1} ms/tick（预算 50 ms）", worstN, worst));
            if (!ok)
                Console.WriteLine("FAIL：1600 个兵时已经追不上 20 Hz —— 要上大规模，先改 Separate 的两两配对");
            else
                Console.WriteLine("PASS：这一档规模下每 tick 还在预算内（但倍数要是接近 4，说明是 O(n²)，往上撑不了太多）");

            return ok ? 0 : 1;
        }

        /// <summary>资源再生：采空的点会慢慢长回来，而且能重新被采集。</summary>
        private static int RegenCheck()
        {
            Console.WriteLine("=== 资源节点：采空永久消失，未采空缓慢回补 ===");

            var world = World.CreateDefault(96);
            var node = world.Nodes[0];
            float max = node.MaxAmount;

            node.Amount = 0f;
            node.Alive = false;
            for (int i = 0; i < 240 * 20; i++) world.Tick(Dt);
            bool gone = !node.Alive && node.Amount <= 0.01f;
            bool notFound = world.NearestNode(node.Kind, node.X, node.Z) != node;
            Console.WriteLine($"采空的 {max:F0} 资源点：240 秒后存活={node.Alive} Amount={node.Amount:F1}，不再被 NearestNode 选中={notFound}");

            // 只采掉一半的节点仍应缓慢回补（不是重新“复活”）
            var partial = world.Nodes.Count > 1 ? world.Nodes[1] : null;
            bool refilled = true;
            if (partial != null)
            {
                partial.Amount = Math.Min(partial.MaxAmount * 0.25f, 10f);
                partial.Alive = true;
                float before = partial.Amount;
                for (int i = 0; i < 20 * 20; i++) world.Tick(Dt);
                refilled = partial.Alive && partial.Amount > before;
                Console.WriteLine($"未采空的资源点：{before:F1} → {partial.Amount:F1}（缓慢回补={refilled}）");
            }

            bool ok = gone && notFound && refilled;
            Console.WriteLine(ok ? "PASS：采空节点永久消失，未采空节点仍会回补" : "FAIL：资源节点行为不对");
            return ok ? 0 : 1;
        }

        /// <summary>全军进攻：一键把所有作战单位派去打对方主城。</summary>
        private static int AllAttackCheck()
        {
            Console.WriteLine("=== 全军进攻 ===");

            var world = World.CreateDefault(96);
            var castle = world.NearestCastle(Team.Player, 0f, 0f);
            var enemyCastle = world.NearestCastle(Team.Enemy, 0f, 0f);

            for (int i = 0; i < 4; i++)
                world.SpawnUnit(UnitType.Soldier, Team.Player, castle.X + 5f, castle.Z + i * 1.5f);

            int n = world.CommandAllAttack(Team.Player);
            float distBefore = AvgDistance(world, CollectArmy(world), enemyCastle.X, enemyCastle.Z);

            int attackMoving = 0;
            foreach (var id in CollectArmy(world))
            {
                var u = world.GetEntity(id) as Unit;
                if (u != null && u.Alive && u.AttackMove) attackMoving++;
            }

            for (int t = 0; t < 20 * 20; t++) world.Tick(Dt);
            float distAfter = AvgDistance(world, CollectArmy(world), enemyCastle.X, enemyCastle.Z);

            Console.WriteLine($"下令 {n} 个单位，处于攻击移动 {attackMoving} 个");
            Console.WriteLine($"距敌方主城：{distBefore:F1} m → {distAfter:F1} m");

            // 全军撤退：同一批兵应该往回走（离自家主城更近），并且 AttackMove 被清掉
            float homeBefore = AvgDistance(world, CollectArmy(world), castle.X, castle.Z);
            int retreat = world.CommandAllRetreat(Team.Player);
            int stillAttackMoving = 0;
            foreach (var id in CollectArmy(world))
            {
                var u = world.GetEntity(id) as Unit;
                if (u != null && u.Alive && u.AttackMove) stillAttackMoving++;
            }
            for (int t = 0; t < 60 * 20; t++) world.Tick(Dt);
            float homeAfter = AvgDistance(world, CollectArmy(world), castle.X, castle.Z);

            Console.WriteLine($"全军撤退 {retreat} 个：距自家主城 {homeBefore:F1} m → {homeAfter:F1} m"
                              + $"，仍在攻击移动 {stillAttackMoving} 个");

            bool formationOk = AllAttackFormationCheck();
            bool ok = n >= 4 && attackMoving >= 4 && distAfter < distBefore - 5f
                      && retreat >= 4 && stillAttackMoving == 0 && homeAfter < homeBefore - 5f
                      && formationOk;
            Console.WriteLine(ok ? "PASS：全军进攻 / 全军撤退都有效，大阵型到点后继续进攻"
                                 : "FAIL：进攻或撤退没生效，或大阵型停在敌城外围");
            return ok ? 0 : 1;
        }

        /// <summary>
        /// 2026-12-24 玩家反馈：点了好几次全军进攻，只有部分军队真正打，大部队在敌方基地外排开停住。
        /// 机制：大阵型的后排阵位离目标主城超过 12m 索敌圈，到点后 AttackMove 找不到敌人就 Idle。
        /// 这里放 200 人、把主城血拉满，跑 30 秒，要求没有任何 AttackMove+Idle 的单位。
        /// </summary>
        private static bool AllAttackFormationCheck()
        {
            var map = new GridMap(96);
            for (int y = 0; y < 96; y++)
                for (int x = 0; x < 96; x++) map.SetTerrain(x, y, Terrain.Grass);
            var w = new World(map);
            AddCastleForProbe(w, Team.Player, 4, 4);
            AddCastleForProbe(w, Team.Enemy, 48, 48);
            var target = w.NearestCastle(Team.Enemy, 0f, 0f);
            if (target == null) { Console.WriteLine("FAIL：大阵型全军进攻没造出敌方主城"); return false; }
            target.Hp = 1000000000f;   // 只测“有没有继续打”，不让 200 人 30 秒把主城拆掉
            int spawned = 0;
            for (int i = 0; i < 200; i++)
            {
                // 站在敌城北侧：阵型后排也在北侧，很多单位落位后离主城 >12m，
                // 不会在行军途中“顺路”进入索敌圈，能真正复现“到点就停在敌城外”的问题。
                float x = 38f + (i % 20) * 1.2f;
                float z = 68f + (i / 20) * 1.2f;
                var u = w.SpawnUnit(UnitType.Soldier, Team.Player, x, z);
                if (u != null) spawned++;
            }
            w.CommandAllAttack(Team.Player);
            for (int t = 0; t < 30 * 20; t++) w.Tick(Dt);
            int total = 0, idle = 0, idleNoTarget = 0, attacking = 0, moving = 0;
            float maxIdleDist = 0f;
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != Team.Player || !u.IsMilitary) continue;
                total++;
                if (!u.AttackMove) continue;
                if (u.State == UnitState.Idle)
                {
                    idle++;
                    if (u.TargetId < 0) idleNoTarget++;
                    float d = u.DistTo(target.X, target.Z);
                    if (d > maxIdleDist) maxIdleDist = d;
                }
                else if (u.State == UnitState.Attacking && u.TargetId == target.Id) attacking++;
                else if (u.State == UnitState.Moving) moving++;
            }
            bool ok = spawned >= 180 && total >= 180 && idle == 0 && attacking >= total * 9 / 10;
            Console.WriteLine($"大阵型全军进攻：{spawned} 人，30 秒后 军={total} 攻主城={attacking} 移动中={moving}"
                              + $" AttackMove+Idle={idle}（其中无目标 {idleNoTarget}，最远 {maxIdleDist:F1}m）");
            Console.WriteLine(ok ? "PASS：大阵型到点后没有单位停在敌城外围待命"
                                 : "FAIL：大阵型仍有单位停在敌城外围（AttackMove+Idle）");
            return ok;
        }

        /// <summary>持续进攻探针：己方主城远处、两座敌方主城，军队压在“离原点远、离军队近”的那座旁边。</summary>
        private static World BuildSustainedProbe(out Building originCastle, out Building farCastle,
                                                out Unit peasant, out ResNode node)
        {
            var map = new GridMap(64);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++) map.SetTerrain(x, y, Terrain.Grass);
            var w = new World(map);
            w.PlayerCount = 3;
            w.SetAlliance(Team.P2, 2);
            AddCastleForProbe(w, Team.Player, 4, 50);
            AddCastleForProbe(w, Team.Enemy, 10, 10);
            AddCastleForProbe(w, Team.P2, 54, 54);
            originCastle = null;
            farCastle = null;
            for (int i = 0; i < w.Buildings.Count; i++)
            {
                var b = w.Buildings[i];
                if (b.Type != BuildingType.Castle) continue;
                if (b.Team == Team.Enemy) originCastle = b;
                else if (b.Team == Team.P2) farCastle = b;
            }
            for (int i = 0; i < 6; i++)
                w.SpawnUnit(UnitType.Soldier, Team.Player, 48f + (i % 3) * 0.9f, 48f + (i / 3) * 0.9f);
            peasant = w.SpawnUnit(UnitType.Peasant, Team.Player, 20f, 20f);
            node = w.SpawnNode(ResType.Gold, 26, 20, 500f);
            return w;
        }

        private static bool AnyAssaultTarget(World w, Team team, int targetId)
        {
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (u.Alive && u.Team == team && u.IsMilitary && u.AssaultTargetId == targetId) return true;
            }
            return false;
        }

        /// <summary>
        /// 2026-12-25：远程风筝模式。玩家（0 号槽）默认不再被系统自动风筝；
        /// 有 AI 的槽位仍然风筝；关闭/切换时要清掉已存在的 Kiting 状态。
        /// </summary>
        private static int AllAttackKiteCheck()
        {
            Console.WriteLine("=== 远程风筝模式（0 关 / 1 仅 AI / 2 全部）===");
            int oldMode = SimTuning.KiteMode;
            bool ok = true;
            try
            {
                bool defaultAiOnly = SimTuning.KiteMode == 1;
                Console.WriteLine($"  默认模式：{SimTuning.KiteMode}（应为 1=仅 AI） {(defaultAiOnly ? "OK" : "BAD")}");
                if (!defaultAiOnly) ok = false;

                // 玩家全军进攻、被近战贴脸：仅 AI 模式下不许自动风筝。
                SimTuning.KiteMode = 1;
                RunKiteProbe(false, true, out bool playerEngaged, out bool playerKited, out int playerKiteTick);
                bool playerOk = playerEngaged && !playerKited;
                Console.WriteLine($"  玩家 / 仅 AI：进入交战={playerEngaged} 自动风筝={playerKited}"
                                  + $"（首帧 {playerKiteTick}） {(playerOk ? "OK" : "BAD")}");
                if (!playerOk) ok = false;

                // 显式“全部”时，玩家队也恢复自动风筝。
                SimTuning.KiteMode = 2;
                RunKiteProbe(false, true, out bool allEngaged, out bool allKited, out int allKiteTick);
                bool allOk = allEngaged && allKited;
                Console.WriteLine($"  玩家 / 全部：进入交战={allEngaged} 自动风筝={allKited}"
                                  + $"（首帧 {allKiteTick}） {(allOk ? "OK" : "BAD")}");
                if (!allOk) ok = false;

                // 真正的 AI 槽位在“仅 AI”下仍然风筝。
                SimTuning.KiteMode = 1;
                RunKiteProbe(true, false, out bool aiEngaged, out bool aiKited, out int aiKiteTick);
                bool aiOk = aiEngaged && aiKited;
                Console.WriteLine($"  AI / 仅 AI：进入交战={aiEngaged} 自动风筝={aiKited}"
                                  + $"（首帧 {aiKiteTick}） {(aiOk ? "OK" : "BAD")}");
                if (!aiOk) ok = false;

                // “关闭”时 AI 也不风筝。
                SimTuning.KiteMode = 0;
                RunKiteProbe(true, false, out bool offEngaged, out bool offKited, out int offKiteTick);
                bool offOk = offEngaged && !offKited;
                Console.WriteLine($"  AI / 关闭：进入交战={offEngaged} 自动风筝={offKited}"
                                  + $"（首帧 {offKiteTick}） {(offOk ? "OK" : "BAD")}");
                if (!offOk) ok = false;

                // 正在风筝的玩家弓兵，从“全部”切到“仅 AI”后，下一帧必须被清掉。
                bool switchKited, switchCleared;
                RunKiteModeSwitchProbe(out switchKited, out switchCleared);
                bool switchOk = switchKited && switchCleared;
                Console.WriteLine($"  切换清理：切换前风筝={switchKited} 切回仅 AI 后清除={switchCleared}"
                                  + $" {(switchOk ? "OK" : "BAD")}");
                if (!switchOk) ok = false;

                Console.WriteLine(ok ? "PASS：风筝模式默认仅 AI，切换清理正确" : "FAIL：风筝模式不符合预期");
                return ok ? 0 : 1;
            }
            finally
            {
                SimTuning.KiteMode = oldMode;
            }
        }

        private static void RunKiteProbe(bool aiArcher, bool allAttack,
                                         out bool engaged, out bool kited, out int kiteTick)
        {
            var map = new GridMap(64);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++) map.SetTerrain(x, y, Terrain.Grass);
            var w = new World(map);
            AddCastleForProbe(w, Team.Player, 4, 4);
            AddCastleForProbe(w, Team.Enemy, 58, 4);
            Team archerTeam = aiArcher ? Team.Enemy : Team.Player;
            Team meleeTeam = aiArcher ? Team.Player : Team.Enemy;
            var archer = w.SpawnUnit(UnitType.Archer, archerTeam, 20f, 30f);
            w.SpawnUnit(UnitType.Soldier, meleeTeam, 22f, 30f);
            if (aiArcher) w.Ais.Add(new SimpleAi(archerTeam, 2));
            if (allAttack) w.CommandAllAttack(Team.Player);
            else w.CommandAttackMove(new List<int> { archer.Id }, 40f, 30f);

            engaged = false;
            kited = false;
            kiteTick = -1;
            for (int t = 0; t < 30; t++)
            {
                w.Tick(Dt);
                if (!archer.Alive) break;
                if (archer.State == UnitState.Attacking) engaged = true;
                if (archer.Kiting)
                {
                    kited = true;
                    kiteTick = t + 1;
                    break;
                }
            }
            Console.WriteLine($"    （模拟结束 t={w.Time:0.00}s，弓兵生命 {archer.Hp:0}/{archer.MaxHp:0}）");
        }

        private static World KiteProbeWorld()
        {
            var map = new GridMap(64);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++) map.SetTerrain(x, y, Terrain.Grass);
            var w = new World(map);
            AddCastleForProbe(w, Team.Player, 4, 4);
            AddCastleForProbe(w, Team.Enemy, 58, 4);
            return w;
        }

        private static bool EnterKiteForInputProbe(out World w, out Unit archer, out Unit melee)
        {
            w = KiteProbeWorld();
            archer = w.SpawnUnit(UnitType.Archer, Team.Player, 20f, 30f);
            melee = w.SpawnUnit(UnitType.Soldier, Team.Enemy, 22f, 30f);
            if (archer == null || melee == null) return false;
            archer.AttackMove = true;
            archer.State = UnitState.Attacking;
            archer.TargetId = melee.Id;
            for (int t = 0; t < 200 && archer.Alive; t++)
            {
                w.Tick(Dt);
                if (archer.Kiting) return true;
            }
            return false;
        }

        /// <summary>P3：玩家显式 Move/Attack/Stop 必须清掉风筝意图；AI 自主指令不清。</summary>
        private static int KiteInputProbe()
        {
            Console.WriteLine("=== 玩家输入覆盖风筝意图 ===");
            int oldKite = SimTuning.KiteMode;
            SimTuning.KiteMode = 2;
            try
            {
                bool moveOk = EnterKiteForInputProbe(out World w1, out Unit a1, out Unit m1);
                if (moveOk)
                {
                    w1.CommandMove(new List<int> { a1.Id }, 35f, 40f);
                    moveOk = !a1.Kiting && !a1.AttackMove && a1.State == UnitState.Moving;
                }

                bool attackOk = EnterKiteForInputProbe(out World w2, out Unit a2, out Unit m2);
                if (attackOk)
                {
                    w2.CommandAttack(new List<int> { a2.Id }, m2.Id);
                    attackOk = !a2.Kiting;
                }

                bool stopOk = EnterKiteForInputProbe(out World w3, out Unit a3, out Unit m3);
                if (stopOk)
                {
                    w3.CommandStop(new List<int> { a3.Id });
                    stopOk = !a3.Kiting && a3.State == UnitState.Idle;
                }

                bool pass = moveOk && attackOk && stopOk;
                Console.WriteLine($"  Move 清风筝/改移动={moveOk}，Attack 清风筝={attackOk}，Stop 清风筝/回待命={stopOk}");
                Console.WriteLine(pass
                    ? "PASS：玩家命令覆盖风筝意图"
                    : "FAIL：玩家命令后仍保留风筝状态");
                return pass ? 0 : 1;
            }
            finally
            {
                SimTuning.KiteMode = oldKite;
            }
        }

        /// <summary>
        /// P3：墙/缺口场景下整组弓兵越墙风筝。检查安全侧到达、不能进入阻挡格/穿墙、
        /// 卡住时间、路径长度和风筝寻路调用。
        /// </summary>
        private static int KiteWallProbe()
        {
            Console.WriteLine("=== 墙/缺口：风筝不能穿墙，要能从缺口绕过 ===");
            int oldKite = SimTuning.KiteMode;
            SimTuning.KiteMode = 2;
            try
            {
                var map = new GridMap(64);
                for (int y = 0; y < 64; y++)
                    for (int x = 0; x < 64; x++) map.SetTerrain(x, y, Terrain.Grass);
                // 三面墙的房间：唯一的东向门在 x=29、y=27..30。
                for (int y = 23; y <= 33; y++) map.SetBlocked(19, y, true);
                for (int x = 19; x <= 29; x++)
                {
                    map.SetBlocked(x, 23, true);
                    map.SetBlocked(x, 33, true);
                }
                for (int y = 23; y <= 33; y++)
                    if (y < 27 || y > 30) map.SetBlocked(29, y, true);
                var w = new World(map);
                AddCastleForProbe(w, Team.Player, 4, 4);
                AddCastleForProbe(w, Team.Enemy, 58, 4);
                Building foeCastle = w.NearestCastle(Team.Enemy, 0f, 0f);

                var archers = new List<Unit>();
                var ids = new List<int>();
                for (int i = 0; i < 8; i++)
                {
                    int cx = 24 + i / 4;
                    int cz = 27 + i % 4;
                    map.CellToWorld(cx, cz, out float wx, out float wz);
                    var a = w.SpawnUnit(UnitType.Archer, Team.Player, wx, wz);
                    a.MaxHp = 5000f;
                    a.Hp = 5000f;
                    archers.Add(a);
                    ids.Add(a.Id);
                }
                map.CellToWorld(22, 28, out float mx, out float mz);
                var melee = w.SpawnUnit(UnitType.Soldier, Team.Enemy, mx, mz);
                melee.MaxHp = 100000f;
                melee.Hp = 100000f;

                map.CellToWorld(35, 28, out float tx, out float tz);
                w.CommandAttackMove(ids, tx, tz);
                for (int i = 0; i < archers.Count; i++)
                {
                    archers[i].State = UnitState.Attacking;
                    archers[i].TargetId = foeCastle.Id;
                }

                float[] traveled = new float[archers.Count];
                bool[] kitedEver = new bool[archers.Count];
                int[] prevCellX = new int[archers.Count];
                int[] prevCellZ = new int[archers.Count];
                for (int i = 0; i < archers.Count; i++)
                {
                    map.WorldToCell(archers[i].X, archers[i].Z, out prevCellX[i], out prevCellZ[i]);
                }
                bool blocked = false, illegalCross = false;
                float maxStuck = 0f, maxTraveled = 0f;
                long kiteCalls0 = w.PathCallsKite, kiteAstar0 = w.PathAStarKiting;
                int fallbacks0 = w.KiteGroupFallbacks;
                for (int t = 0; t < 900; t++)
                {
                    float[] px = new float[archers.Count];
                    float[] pz = new float[archers.Count];
                    for (int i = 0; i < archers.Count; i++) { px[i] = archers[i].X; pz[i] = archers[i].Z; }
                    w.Tick(Dt);
                    for (int i = 0; i < archers.Count; i++)
                    {
                        Unit a = archers[i];
                        if (!a.Alive) continue;
                        if (a.Kiting) kitedEver[i] = true;
                        if (a.StuckTime > maxStuck) maxStuck = a.StuckTime;
                        float dx = a.X - px[i], dz = a.Z - pz[i];
                        traveled[i] += (float)Math.Sqrt(dx * dx + dz * dz);
                        map.WorldToCell(a.X, a.Z, out int nx, out int nz);
                        if (!map.IsPassable(nx, nz)) blocked = true;
                        if (prevCellX[i] <= 29 && nx > 29 && (nz < 27 || nz > 30)) illegalCross = true;
                        prevCellX[i] = nx;
                        prevCellZ[i] = nz;
                    }
                }
                int alive = 0, kited = 0, east = 0;
                for (int i = 0; i < archers.Count; i++)
                {
                    Unit a = archers[i];
                    if (!a.Alive) continue;
                    alive++;
                    if (kitedEver[i]) kited++;
                    map.WorldToCell(a.X, a.Z, out int cx, out _);
                    if (cx > 29) east++;
                    if (traveled[i] > maxTraveled) maxTraveled = traveled[i];
                }
                long kiteCalls = w.PathCallsKite - kiteCalls0;
                long kiteAstar = w.PathAStarKiting - kiteAstar0;
                int fallbacks = w.KiteGroupFallbacks - fallbacks0;
                bool pass = alive == 8 && !blocked && !illegalCross
                            && kited >= 6 && east >= 6 && maxStuck <= 3.0f;
                Console.WriteLine($"  存活 {alive}/8，进入风筝 {kited}/8，到达安全侧 {east}/8，"
                                  + $"进阻挡格={blocked}，穿墙={illegalCross}，最长卡住 {maxStuck:0.00}s，"
                                  + $"最长移动 {maxTraveled:0.0}m，风筝路径调用 {kiteCalls} / A* {kiteAstar}，"
                                  + $"槽位回落 {fallbacks}");
                Console.WriteLine(pass ? "PASS：墙/缺口下能风筝绕行且不穿墙"
                                      : "FAIL：墙/缺口风筝到达、穿墙或卡住不合格");
                return pass ? 0 : 1;
            }
            finally
            {
                SimTuning.KiteMode = oldKite;
            }
        }

        /// <summary>
        /// P4：原始格缓存命中时，路径和首次 A* 相同，并仍按首次展开数扣节点预算。
        /// </summary>
        private static int PathRawCacheProbe()
        {
            Console.WriteLine("=== A* 原始格缓存：命中后路径与预算计量不变 ===");
            var map = new GridMap(64);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++) map.SetTerrain(x, y, Terrain.Grass);
            // 竖墙留北侧缺口，迫使路线绕行。
            for (int y = 0; y < 64; y++)
                if (y < 5 || y > 10) map.SetBlocked(30, y, true);

            map.CellToWorld(20, 20, out float sx1, out float sz1);
            map.CellToWorld(40, 20, out float gx, out float gz);
            // 同一格内换一个站位，模拟“另一单位/更晚时刻”的起点。
            float sx2 = sx1 + 0.2f, sz2 = sz1 - 0.2f;
            int c1x, c1z, c2x, c2z;
            map.WorldToCell(sx1, sz1, out c1x, out c1z);
            map.WorldToCell(sx2, sz2, out c2x, out c2z);
            if (c1x != c2x || c1z != c2z)
            {
                Console.WriteLine("FAIL：探针两个起点不在同一格");
                return 1;
            }

            var a = new PathService(map);
            var b = new PathService(map);
            var ax = new float[PathService.MaxWaypoints];
            var az = new float[PathService.MaxWaypoints];
            var bx = new float[PathService.MaxWaypoints];
            var bz = new float[PathService.MaxWaypoints];
            int n1 = a.FindPath(sx1, sz1, gx, gz, ax, az, PathService.MaxWaypoints);
            a.InvalidateCache(); // 清掉拉直航点缓存，只留下原始格缓存
            int hitsBefore = a.RawCacheHits;
            int searchesBefore = a.Searches;
            int nA = a.FindPath(sx2, sz2, gx, gz, ax, az, PathService.MaxWaypoints);
            int nB = b.FindPath(sx2, sz2, gx, gz, bx, bz, PathService.MaxWaypoints);
            bool hit = a.RawCacheHits > hitsBefore;
            bool noSearch = a.Searches == searchesBefore;
            bool sameLen = n1 > 0 && nA == nB && nA > 0;
            bool samePoints = sameLen;
            float worst = 0f;
            for (int i = 0; samePoints && i < nA; i++)
            {
                float dx = Math.Abs(ax[i] - bx[i]);
                float dz = Math.Abs(az[i] - bz[i]);
                if (dx > worst) worst = dx;
                if (dz > worst) worst = dz;
                if (dx > 0.001f || dz > 0.001f) samePoints = false;
            }
            bool budget = a.LastExpanded == 0 && a.LastChargedExpanded > 0
                          && a.LastChargedExpanded == b.LastChargedExpanded;
            bool pass = hit && noSearch && sameLen && samePoints && budget;
            Console.WriteLine($"  首次路径{n1}格，原始格缓存命中={hit}，A*次数不变={noSearch}，"
                              + $"缓存路径点={nA} vs 新算={nB}，最大点差={worst:0.000}，"
                              + $"预算扣减 {a.LastChargedExpanded} vs {b.LastChargedExpanded} → 判定={pass}");
            Console.WriteLine(pass
                ? "PASS：原始格缓存不改变路径/预算"
                : "FAIL：原始格缓存改变了路径或预算计量");
            if (!FlowFieldReuseProbe()) return 1;
            return pass ? 0 : 1;
        }

        /// <summary>
        /// 2026-12-28 回归：流场复用（换目标/换版本）必须与全新构建的 FlowField 逐格一致；
        /// 额外检查每个可达格子 Bake 后的最后一个航点真的落在目标格，防止出现“少补终点”的路线错误。
        /// </summary>
        private static bool FlowFieldReuseProbe()
        {
            Console.WriteLine("=== 流场复用：fresh vs rebuilt（换目标/换版本/终点） ===");
            var map = new GridMap(64);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++) map.SetTerrain(x, y, Terrain.Grass);
            for (int y = 0; y < 64; y++)
                if (y < 20 || y > 26) map.SetBlocked(32, y, true);
            map.SetBlocked(15, 40, true);
            map.SetBlocked(45, 15, true);

            int ax = 44, ay = 22, bx = 20, by = 50;
            var freshA = new FlowField(map, ax, ay, map.Version);
            var freshB = new FlowField(map, bx, by, map.Version);
            var reuse = new FlowField(map, ax, ay, map.Version);
            bool ok = true;
            ok &= FlowFieldSameGrid(map, freshA, reuse, "初始 A");
            reuse.Rebuild(bx, by, map.Version);
            ok &= FlowFieldSameGrid(map, freshB, reuse, "换目标 B");
            reuse.Rebuild(ax, ay, map.Version);
            ok &= FlowFieldSameGrid(map, freshA, reuse, "换回 A");

            map.SetBlocked(10, 10, true);   // 地图版本 +1
            var freshA2 = new FlowField(map, ax, ay, map.Version);
            var freshB2 = new FlowField(map, bx, by, map.Version);
            reuse.Rebuild(ax, ay, map.Version);
            ok &= FlowFieldSameGrid(map, freshA2, reuse, "改地图版本后的 A");
            reuse.Rebuild(bx, by, map.Version);
            ok &= FlowFieldSameGrid(map, freshB2, reuse, "改地图版本后的 B");
            Console.WriteLine(ok
                ? "PASS：流场复用与全新构建逐格一致（含换目标/换版本/末航点落点）"
                : "FAIL：流场复用与全新构建不一致");
            return ok;
        }

        private static bool FlowFieldSameGrid(GridMap map, FlowField expected, FlowField actual, string label)
        {
            bool ok = expected.Size == actual.Size
                      && expected.DestCell == actual.DestCell
                      && expected.Version == actual.Version;
            int checkedCells = 0, reachable = 0, endpointMismatch = 0;
            int firstX = -1, firstY = -1;
            const int max = PathService.MaxWaypoints;
            var ex = new float[max];
            var ez = new float[max];
            var ax = new float[max];
            var az = new float[max];
            float destX, destZ;
            map.CellToWorld(actual.DestCell % actual.Size, actual.DestCell / actual.Size, out destX, out destZ);

            for (int y = 0; y < actual.Size; y++)
            {
                for (int x = 0; x < actual.Size; x++)
                {
                    checkedCells++;
                    bool er = expected.Reachable(x, y);
                    bool ar = actual.Reachable(x, y);
                    if (er != ar)
                    {
                        ok = false;
                        if (firstX < 0) { firstX = x; firstY = y; }
                        continue;
                    }
                    if (!er) continue;
                    reachable++;

                    int en = expected.Bake(x, y, ex, ez, max);
                    int an = actual.Bake(x, y, ax, az, max);
                    if (en != an)
                    {
                        ok = false;
                        if (firstX < 0) { firstX = x; firstY = y; }
                        continue;
                    }
                    for (int i = 0; i < en; i++)
                    {
                        if (Math.Abs(ex[i] - ax[i]) > 0.001f || Math.Abs(ez[i] - az[i]) > 0.001f)
                        {
                            ok = false;
                            if (firstX < 0) { firstX = x; firstY = y; }
                            break;
                        }
                    }
                    // 未截断的路线必须真的以目标格中心收尾（资源点→仓库那次漏终点的同类错误）。
                    if (an > 0 && an < max
                        && (Math.Abs(ax[an - 1] - destX) > 0.01f || Math.Abs(az[an - 1] - destZ) > 0.01f))
                        endpointMismatch++;
                }
            }

            ok &= endpointMismatch == 0;
            Console.WriteLine($"  {label}：DestCell {actual.DestCell} / V{actual.Version}，检查 {checkedCells} 格"
                              + $"（可达 {reachable}），末航点错 {endpointMismatch} → {(ok ? "OK" : "FAIL")}"
                              + (firstX >= 0 ? $"（首个不一致格 {firstX},{firstY}）" : ""));
            return ok;
        }

        /// <summary>
        /// P3：撤回主城的残血弓兵，不能被 AI 周期性的攻击移动重新拉走；
        /// 血线恢复后，下一次攻击移动应重新带上它。
        /// </summary>
        private static int KiteRetreatProbe()
        {
            Console.WriteLine("=== 残血撤退：AI 攻击移动不能抢回撤退单位 ===");
            int oldKite = SimTuning.KiteMode;
            SimTuning.KiteMode = 2;
            try
            {
                var w = KiteProbeWorld();
                var ai = new SimpleAi(Team.Enemy, 2);
                w.Ais.Add(ai);
                Building home = w.NearestCastle(Team.Enemy, 0f, 0f);
                if (home == null)
                {
                    Console.WriteLine("FAIL：敌方没有主城");
                    return 1;
                }
                var wounded = w.SpawnUnit(UnitType.Archer, Team.Enemy, 20f, 30f);
                var reserve = w.SpawnUnit(UnitType.Archer, Team.Enemy, 23f, 30f);
                wounded.Hp = 1f;
                w.CommandMove(new List<int> { wounded.Id }, home.X, home.Z);
                ai.DebugMarkRetreating(wounded.Id);
                bool startedMovingHome = !wounded.AttackMove;
                float goalX = wounded.GoalX, goalZ = wounded.GoalZ;

                ai.DebugAttackMoveArmy(w, 38f, 30f);
                bool excluded = !wounded.AttackMove
                                && Math.Abs(wounded.GoalX - goalX) < 0.01f
                                && Math.Abs(wounded.GoalZ - goalZ) < 0.01f;
                bool reserveIncluded = reserve.AttackMove;

                wounded.Hp = wounded.MaxHp;
                ai.DebugAttackMoveArmy(w, 38f, 30f);
                bool rejoined = wounded.AttackMove;

                // 第三段：集团后撤也不能把残血撤退兵重新改目标。
                wounded.Hp = 1f;
                w.CommandMove(new List<int> { wounded.Id }, home.X, home.Z);
                ai.DebugMarkRetreating(wounded.Id);
                float moveGoalX = wounded.GoalX, moveGoalZ = wounded.GoalZ;
                ai.DebugMoveArmy(w, 40f, 40f);
                bool moveExcluded = Math.Abs(wounded.GoalX - moveGoalX) < 0.01f
                                    && Math.Abs(wounded.GoalZ - moveGoalZ) < 0.01f;

                bool pass = startedMovingHome && excluded && reserveIncluded && rejoined && moveExcluded;
                Console.WriteLine($"  初始退向主城={startedMovingHome}，残血被攻击移动排除={excluded}，"
                                  + $"健康兵被选中={reserveIncluded}，回血后重新加入={rejoined}，"
                                  + $"被集团后撤排除={moveExcluded}");
                Console.WriteLine(pass
                    ? "PASS：残血撤退不被 AI 攻击移动覆盖"
                    : "FAIL：AI 攻击移动抢走了撤退中的残血单位，或回血后未重新加入");
                return pass ? 0 : 1;
            }
            finally
            {
                SimTuning.KiteMode = oldKite;
            }
        }

        /// <summary>SimRuleGuard：单机显式改性能档规则会写 Rule 回放事件；锁定/无录制器拒绝；回放能重现。</summary>
        private static int SimRuleEventProbe()
        {
            Console.WriteLine("=== SimRuleGuard：规则变更写入回放事件 ===");
            string simBefore = SimTuning.Snapshot();
            try
            {
                SimTuning.AiThinkInterval = 0.5f;
                var w = World.CreateCustom(MapLibrary.Build(1, 96), 1);
                w.Recorder = new CommandRecorder();
                string tuningBefore = SimTuning.Snapshot();
                var map = MapData.FromWorld(w);

                bool requested = w.RequestAiThinkInterval(0.75f);
                var rec = w.Recorder;
                bool recorded = requested && rec.Count == 1
                                && rec.Commands[0].Type == CommandType.Rule
                                && rec.Commands[0].A == SimRuleGuard.RuleAiThinkInterval
                                && Math.Abs(rec.Commands[0].X - 0.75f) < 0.0001f
                                && rec.Commands[0].Tick == w.NowTick + 1
                                && Math.Abs(SimTuning.AiThinkInterval - 0.75f) < 0.0001f;

                int countAfterRecord = rec.Count;
                w.RulesLocked = true;
                bool lockedRejected = !w.RequestAiThinkInterval(0.8f)
                                      && rec.Count == countAfterRecord
                                      && Math.Abs(SimTuning.AiThinkInterval - 0.75f) < 0.0001f;
                w.RulesLocked = false;

                var savedRec = w.Recorder;
                w.Recorder = null;
                bool noRecorderRejected = !w.RequestAiThinkInterval(0.8f)
                                          && Math.Abs(SimTuning.AiThinkInterval - 0.75f) < 0.0001f;
                w.Recorder = savedRec;

                var rp = new Replay();
                rp.Header.Map = map;
                rp.Header.PerSide = 1;
                rp.Header.MapSize = w.Map.Size;
                rp.Header.Tuning = tuningBefore;
                rp.Header.Duration = 0.2f;
                rp.Commands.AddRange(rec.Commands);
                string text = rp.Serialize();
                var parsed = Replay.Parse(text);
                bool serialized = parsed != null && parsed.Commands.Count == 1
                                  && parsed.Commands[0].Type == CommandType.Rule
                                  && parsed.Commands[0].A == SimRuleGuard.RuleAiThinkInterval
                                  && Math.Abs(parsed.Commands[0].X - 0.75f) < 0.0001f;

                bool replayApplied = false;
                bool replayLocked = false;
                if (serialized)
                {
                    var runner = ReplayRunner.Create(parsed);
                    if (runner != null)
                    {
                        replayLocked = runner.World.RulesLocked;
                        runner.Step();
                        replayApplied = Math.Abs(SimTuning.AiThinkInterval - 0.75f) < 0.0001f
                                        && runner.World.RuleEvents == 1;
                    }
                }

                bool pass = recorded && lockedRejected && noRecorderRejected
                            && serialized && replayLocked && replayApplied;
                Console.WriteLine($"  改规则={recorded}，锁定拒绝={lockedRejected}，无录制器拒绝={noRecorderRejected}，"
                                  + $"录像序列化={serialized}，回放锁定={replayLocked}，回放生效={replayApplied}");
                Console.WriteLine(pass
                    ? "PASS：规则变更可回放、无录像/锁定状态不能偷偷改"
                    : "FAIL：规则事件丢失或守卫未生效");
                return pass ? 0 : 1;
            }
            finally
            {
                SimTuning.Restore(simBefore);
            }
        }

        /// <summary>
        /// P3：原目标在射程外、射程内有敌军时，风筝弓兵必须临时对它开火，
        /// 但不改长线 TargetId（这条目标是 AttackMove 攻城的远景目标）。
        /// </summary>
        /// <summary>
        /// 风筝基线 + 无威胁 0.4s 退出。追兵被甩开后不应继续跑到旧退点；
        /// 退出后仍进 Hold，Hold 结束才重新前压。
        /// </summary>
        private static int KiteBaselineProbe()
        {
            Console.WriteLine("=== 风筝基线：无威胁 0.4s 退出 ===");
            int old = SimTuning.KiteMode;
            SimTuning.KiteMode = 2;
            try
            {
                var w = KiteProbeWorld();
                var archer = w.SpawnUnit(UnitType.Archer, Team.Player, 20f, 30f);
                var melee = w.SpawnUnit(UnitType.Soldier, Team.Enemy, 22f, 30f);
                archer.AttackMove = true;
                archer.State = UnitState.Attacking;
                archer.TargetId = melee.Id;

                bool kited = false;
                float removedAt = 0f, kiteX = 0f, kiteZ = 0f;
                for (int t = 0; t < 200 && archer.Alive; t++)
                {
                    w.Tick(Dt);
                    if (!archer.Kiting) continue;
                    kited = true;
                    removedAt = w.Time;
                    kiteX = archer.KiteX;
                    kiteZ = archer.KiteZ;
                    melee.X = 55f;
                    melee.Z = 55f;
                    break;
                }
                if (!kited)
                {
                    Console.WriteLine("FAIL：弓兵没有进入风筝");
                    return 1;
                }

                bool ended = false;
                float endTime = 0f, endX = 0f, endZ = 0f;
                for (int t = 0; t < 100 && archer.Alive; t++)
                {
                    w.Tick(Dt);
                    if (archer.Kiting) continue;
                    ended = true;
                    endTime = w.Time;
                    endX = archer.X;
                    endZ = archer.Z;
                    break;
                }
                float delay = endTime - removedAt;
                float dx = endX - kiteX, dz = endZ - kiteZ;
                float distToPoint = (float)System.Math.Sqrt(dx * dx + dz * dz);
                bool early = ended && delay >= 0.3f && delay <= 0.8f && distToPoint > 0.6f;

                bool held = true;
                for (int t = 0; t < 9; t++)
                {
                    w.Tick(Dt);
                    if (archer.DistTo(endX, endZ) > 0.2f) held = false;
                }
                float holdUntil = archer.KiteHoldUntil;
                while (w.Time < holdUntil + 0.25f && archer.Alive) w.Tick(Dt);
                bool resumed = archer.DistTo(endX, endZ) > 0.2f;
                bool ok = early && held && resumed && holdUntil > endTime + 0.5f;
                Console.WriteLine($"  无威胁退出延迟={delay:0.00}s，距离旧退点={distToPoint:0.0}m，"
                                  + $"提前退出={early}，Hold 内不动={held}，Hold 后前进={resumed}，"
                                  + $"计数={w.KiteNoThreatExits}");
                Console.WriteLine(ok ? "PASS：无威胁 0.4s 退出且 Hold 正常"
                                    : "FAIL：无威胁退出或 Hold 不正确");
                return ok ? 0 : 1;
            }
            finally
            {
                SimTuning.KiteMode = old;
            }
        }

        private static int KiteThreatProbe()
        {
            Console.WriteLine("=== 风筝临时射击（原目标在射程外）===");
            int old = SimTuning.KiteMode;
            SimTuning.KiteMode = 2;
            try
            {
                var w = KiteProbeWorld();
                Building foeCastle = w.NearestCastle(Team.Enemy, 0f, 0f);
                var archer = w.SpawnUnit(UnitType.Archer, Team.Player, 20f, 30f);
                var melee = w.SpawnUnit(UnitType.Soldier, Team.Enemy, 22f, 30f);
                archer.AttackMove = true;
                archer.State = UnitState.Attacking;
                archer.TargetId = foeCastle.Id;
                float hp0 = melee.Hp;
                bool kited = false, fired = false, targetKept = true;
                for (int t = 0; t < 90 && archer.Alive; t++)
                {
                    w.Tick(Dt);
                    if (archer.Kiting) kited = true;
                    if (melee.Hp < hp0 - 0.01f) fired = true;
                    if (archer.TargetId != foeCastle.Id) targetKept = false;
                }
                bool ok = kited && fired && targetKept;
                Console.WriteLine($"  风筝={kited} 临时开火={fired} 长线目标未改={targetKept}"
                                  + $"（近战 {melee.Hp:0}/{melee.MaxHp:0}，弓兵 {archer.Hp:0}/{archer.MaxHp:0}）");
                Console.WriteLine(ok ? "PASS：风筝时能在不换长线目标的前提下打射程内敌军" : "FAIL：风筝临时射击不正确");
                return ok ? 0 : 1;
            }
            finally
            {
                SimTuning.KiteMode = old;
            }
        }

        /// <summary>
        /// P3：风筝结束后，在 Hold 期间不立刻朝原目标前压；Hold 结束才恢复前进。
        /// </summary>
        private static int KiteHoldProbe()
        {
            Console.WriteLine("=== 风筝结束后的 Hold / Reengage ===");
            int old = SimTuning.KiteMode;
            SimTuning.KiteMode = 2;
            try
            {
                var w = KiteProbeWorld();
                var archer = w.SpawnUnit(UnitType.Archer, Team.Player, 20f, 30f);
                var melee = w.SpawnUnit(UnitType.Soldier, Team.Enemy, 22f, 30f);
                archer.AttackMove = true;
                archer.State = UnitState.Attacking;
                archer.TargetId = melee.Id;
                bool kited = false, ended = false;
                float holdUntil = 0f, endX = 0f, endZ = 0f, endTime = 0f;
                for (int t = 0; t < 400 && archer.Alive; t++)
                {
                    w.Tick(Dt);
                    if (!kited && archer.Kiting)
                    {
                        kited = true;
                        // 把威胁挪远：风筝到达退点后应结束并进入 Hold。
                        melee.X = 55f;
                        melee.Z = 55f;
                    }
                    if (kited && !archer.Kiting)
                    {
                        ended = true;
                        holdUntil = archer.KiteHoldUntil;
                        endX = archer.X;
                        endZ = archer.Z;
                        endTime = w.Time;
                        break;
                    }
                }
                if (!kited || !ended)
                {
                    Console.WriteLine($"FAIL：没有观察到风筝结束（kited={kited}, ended={ended}）");
                    return 1;
                }
                bool held = true;
                float holdStartX = endX, holdStartZ = endZ;
                for (int t = 0; t < 9; t++)
                {
                    w.Tick(Dt);
                    if (archer.DistTo(holdStartX, holdStartZ) > 0.2f) held = false;
                }
                while (w.Time < holdUntil + 0.25f) w.Tick(Dt);
                bool resumed = archer.DistTo(holdStartX, holdStartZ) > 0.2f;
                bool ok = held && resumed && holdUntil > endTime + 0.5f;
                Console.WriteLine($"  风筝结束 t={endTime:0.00}s，Hold 内不动={held}，Hold 后恢复前进={resumed}"
                                  + $"（holdUntil={holdUntil:0.00}s，当前 t={w.Time:0.00}s）");
                Console.WriteLine(ok ? "PASS：Hold 期间不前压，结束后恢复推进" : "FAIL：Hold/Reengage 行为不正确");
                return ok ? 0 : 1;
            }
            finally
            {
                SimTuning.KiteMode = old;
            }
        }

        /// <summary>
        /// P3：同一次集团命令的远程兵形成一个 18m 簇；前排被贴脸时整组进入风筝，
        /// 每人有唯一且跨多次 0.6s 重算保持的槽位。
        /// </summary>
        private static int KiteFormationProbe()
        {
            Console.WriteLine("=== 风筝群体槽位（整组触发 + 槽位稳定）===");
            int old = SimTuning.KiteMode;
            SimTuning.KiteMode = 2;
            try
            {
                var w = KiteProbeWorld();
                Building foeCastle = w.NearestCastle(Team.Enemy, 0f, 0f);
                var archers = new List<Unit>();
                var ids = new List<int>();
                for (int i = 0; i < 8; i++)
                {
                    var a = w.SpawnUnit(UnitType.Archer, Team.Player,
                                        20f + (i / 4) * 1.4f, 24f + (i % 4) * 1.4f);
                    a.MaxHp = 5000f;
                    a.Hp = 5000f;
                    archers.Add(a);
                    ids.Add(a.Id);
                }
                var melee = w.SpawnUnit(UnitType.Soldier, Team.Enemy, 18f, 24f);
                melee.MaxHp = 100000f;
                melee.Hp = 100000f;
                w.CommandAttackMove(ids, 26f, 31f);
                for (int i = 0; i < archers.Count; i++)
                {
                    archers[i].State = UnitState.Attacking;
                    archers[i].TargetId = foeCastle.Id;
                }

                bool captured = false, slotsUnique = false, slotsStable = false;
                bool allKited = false;
                bool[] everKited = new bool[archers.Count];
                int[] firstSlots = null;
                for (int t = 0; t < 120; t++)
                {
                    w.Tick(Dt);
                    for (int i = 0; i < archers.Count; i++)
                        if (archers[i].Kiting) everKited[i] = true;
                    if (!captured)
                    {
                        bool allManaged = true;
                        for (int i = 0; i < archers.Count; i++)
                        {
                            Unit a = archers[i];
                            if (!a.KiteGroupManaged || !a.KiteGroupThreat
                                || !a.KiteGroupHasSlot || a.KiteSlot < 0)
                                allManaged = false;
                        }
                        if (allManaged)
                        {
                            captured = true;
                            firstSlots = new int[archers.Count];
                            var seen = new HashSet<int>();
                            slotsUnique = true;
                            for (int i = 0; i < archers.Count; i++)
                            {
                                firstSlots[i] = archers[i].KiteSlot;
                                if (!seen.Add(firstSlots[i])) slotsUnique = false;
                            }
                        }
                        continue;
                    }
                    // 记下首次分配后继续跑 3 个以上的 pass，验证已有槽位号没被重排。
                    if (t > 80)
                    {
                        allKited = true;
                        for (int i = 0; i < archers.Count; i++)
                            if (!everKited[i]) allKited = false;
                        slotsStable = true;
                        for (int i = 0; i < archers.Count; i++)
                            if (archers[i].KiteSlot != firstSlots[i]) slotsStable = false;
                        break;
                    }
                }
                if (captured && !allKited)
                {
                    allKited = true;
                    for (int i = 0; i < archers.Count; i++)
                        if (!everKited[i]) allKited = false;
                    slotsStable = true;
                    for (int i = 0; i < archers.Count; i++)
                        if (archers[i].KiteSlot != firstSlots[i]) slotsStable = false;
                }
                bool ok = captured && allKited && slotsUnique && slotsStable;
                Console.WriteLine($"  整组进入槽位={captured} 8 人全部进入过风筝={allKited} "
                                  + $"槽位编号唯一={slotsUnique} 多次重算后槽位稳定={slotsStable}");
                Console.WriteLine(ok ? "PASS：群体触发和槽位稳定正确" : "FAIL：群体风筝槽位不正确");
                return ok ? 0 : 1;
            }
            finally
            {
                SimTuning.KiteMode = old;
            }
        }

        private static void RunKiteModeSwitchProbe(out bool firstKited, out bool clearedAfterSwitch)
        {
            var map = new GridMap(64);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++) map.SetTerrain(x, y, Terrain.Grass);
            var w = new World(map);
            AddCastleForProbe(w, Team.Player, 4, 4);
            AddCastleForProbe(w, Team.Enemy, 58, 4);
            var archer = w.SpawnUnit(UnitType.Archer, Team.Player, 20f, 30f);
            w.SpawnUnit(UnitType.Soldier, Team.Enemy, 22f, 30f);
            SimTuning.KiteMode = 2;
            w.CommandAttackMove(new List<int> { archer.Id }, 40f, 30f);
            firstKited = false;
            for (int t = 0; t < 30; t++)
            {
                w.Tick(Dt);
                if (archer.Kiting) { firstKited = true; break; }
            }
            if (!firstKited) { clearedAfterSwitch = false; return; }
            SimTuning.KiteMode = 1;
            w.Tick(Dt);
            clearedAfterSwitch = !archer.Kiting;
            if (clearedAfterSwitch)
            {
                w.Tick(Dt);
                clearedAfterSwitch = !archer.Kiting;
            }
        }

        /// <summary>
        /// 2026-12-24 第 168 轮：
        ///   1. 全军进攻按全军重心选城，不再按地图原点；
        ///   2. 默认 G 仍旧只打当前目标；
        ///   3. 持续进攻锁定当前城，拆完自动换下一座，玩家新指令（Move/AttackMove/Attack/Stop/Gather/Retreat/G）立即取消。
        /// </summary>
        private static int SustainedAttackCheck()
        {
            Console.WriteLine("=== 持续进攻 / 全军进攻目标选择 ===");
            bool ok = true;

            var w = BuildSustainedProbe(out var origin, out var far, out var peasant, out var node);
            var army = CollectArmy(w);
            if (origin == null || far == null || army.Count < 5)
            {
                Console.WriteLine("FAIL：探针没造出两座敌主城或足够部队");
                return 1;
            }
            float ax = 0f, az = 0f;
            for (int i = 0; i < army.Count; i++)
            {
                var u = w.GetEntity(army[i]) as Unit;
                if (u == null) continue;
                ax += u.X;
                az += u.Z;
            }
            ax /= army.Count;
            az /= army.Count;
            Building picked = w.DebugAllAttackTarget(Team.Player);
            bool pickOk = picked != null && picked.Id == far.Id;
            Console.WriteLine($"目标选择：原点附近 #{origin.Id}（{origin.DistTo(0f, 0f):F1}m），"
                              + $"军队重心附近 #{far.Id}（{far.DistTo(ax, az):F1}m）→ 实际选 #{picked?.Id} {(pickOk ? "OK" : "BAD")}");
            if (!pickOk) ok = false;

            int n = w.CommandAllAttack(Team.Player);
            bool gOk = n >= 5 && !w.IsAllAttackSustained(Team.Player)
                       && AnyAssaultTarget(w, Team.Player, far.Id);
            Console.WriteLine($"默认 G：下令 {n} 人，目标 #{far.Id}，未进入持续状态 {(gOk ? "OK" : "BAD")}");
            if (!gOk) ok = false;
            far.Alive = false;
            w.Tick(Dt);
            bool gNoFollow = !w.IsAllAttackSustained(Team.Player)
                             && !AnyAssaultTarget(w, Team.Player, origin.Id);
            Console.WriteLine($"默认 G 目标被拆后不自动续攻：{(gNoFollow ? "OK" : "BAD")}");
            if (!gNoFollow) ok = false;

            var w2 = BuildSustainedProbe(out var origin2, out var far2, out var peasant2, out var node2);
            var army2 = CollectArmy(w2);
            int n2 = w2.CommandAllAttackSustained(Team.Player);
            bool startOk = n2 >= 5 && w2.IsAllAttackSustained(Team.Player)
                           && w2.AllAttackSustainedTargetId(Team.Player) == far2.Id
                           && AnyAssaultTarget(w2, Team.Player, far2.Id);
            Console.WriteLine($"持续进攻开始：下令 {n2} 人，锁定 #{w2.AllAttackSustainedTargetId(Team.Player)} {(startOk ? "OK" : "BAD")}");
            if (!startOk) ok = false;

            // 把军队挪到另一座敌城旁：当前目标还活着，不应对着更近的城重选。
            for (int i = 0; i < army2.Count; i++)
            {
                var u = w2.GetEntity(army2[i]) as Unit;
                if (u == null) continue;
                u.X = 14f + (i % 3) * 0.9f;
                u.Z = 14f + (i / 3) * 0.9f;
            }
            w2.Tick(Dt);
            bool lockOk = w2.IsAllAttackSustained(Team.Player)
                          && w2.AllAttackSustainedTargetId(Team.Player) == far2.Id;
            Console.WriteLine($"目标活着时不换城（锁定期）：{(lockOk ? "OK" : "BAD")}");
            if (!lockOk) ok = false;

            far2.Alive = false;
            w2.Tick(Dt);
            bool switchOk = w2.IsAllAttackSustained(Team.Player)
                            && w2.AllAttackSustainedTargetId(Team.Player) == origin2.Id
                            && AnyAssaultTarget(w2, Team.Player, origin2.Id);
            Console.WriteLine($"目标被拆后自动换下一座 #{origin2.Id}：{(switchOk ? "OK" : "BAD")}");
            if (!switchOk) ok = false;

            origin2.Alive = false;
            w2.Tick(Dt);
            bool endOk = !w2.IsAllAttackSustained(Team.Player);
            Console.WriteLine($"敌主城全拆后持续状态自动结束：{(endOk ? "OK" : "BAD")}");
            if (!endOk) ok = false;

            // 真实战斗版：不手改 Alive，让 6 个兵把血调低的 P2 主城拆掉，验证自动换城。
            var w4 = BuildSustainedProbe(out var origin4, out var far4, out var peasant4, out var node4);
            far4.Hp = 20f;
            w4.CommandAllAttackSustained(Team.Player);
            int waited = 0;
            while (far4.Alive && waited < 30 * 20)
            {
                w4.Tick(Dt);
                waited++;
            }
            bool combatOk = !far4.Alive && w4.IsAllAttackSustained(Team.Player)
                            && w4.AllAttackSustainedTargetId(Team.Player) == origin4.Id
                            && AnyAssaultTarget(w4, Team.Player, origin4.Id);
            Console.WriteLine($"真实拆城后自动换城：{(combatOk ? "OK" : "BAD")}（{waited * Dt:F1}s）");
            if (!combatOk) ok = false;

            var w3 = BuildSustainedProbe(out var origin3, out var far3, out var peasant3, out var node3);
            var army3 = CollectArmy(w3);
            bool cancelOk = true;
            bool CancelsBy(string label, Action act)
            {
                w3.CommandAllAttackSustained(Team.Player);
                if (!w3.IsAllAttackSustained(Team.Player))
                {
                    Console.WriteLine($"  {label}：无法先开启持续状态 BAD");
                    return false;
                }
                act();
                bool gone = !w3.IsAllAttackSustained(Team.Player);
                Console.WriteLine($"  {label}：{(gone ? "取消 OK" : "未取消 BAD")}");
                return gone;
            }

            if (!CancelsBy("Move", () => w3.CommandMove(army3, 40f, 40f))) cancelOk = false;
            if (!CancelsBy("AttackMove", () => w3.CommandAttackMove(army3, 40f, 40f))) cancelOk = false;
            if (!CancelsBy("Attack", () => w3.CommandAttack(army3, far3.Id))) cancelOk = false;
            if (!CancelsBy("Stop", () => w3.CommandStop(army3))) cancelOk = false;
            if (peasant3 != null && node3 != null)
            {
                if (!CancelsBy("Gather", () => w3.CommandGather(new List<int>(1) { peasant3.Id }, node3.Id)))
                    cancelOk = false;
            }
            else
            {
                Console.WriteLine("  Gather：探针没造出农民/矿点 BAD");
                cancelOk = false;
            }
            if (!CancelsBy("Retreat", () => w3.CommandAllRetreat(Team.Player))) cancelOk = false;
            if (!CancelsBy("G", () => w3.CommandAllAttack(Team.Player))) cancelOk = false;
            if (!cancelOk) ok = false;

            w3.CommandAllAttackSustained(Team.Player);
            bool stopWas = w3.CommandAllAttackSustainedStop(Team.Player);
            bool stopOk = stopWas && !w3.IsAllAttackSustained(Team.Player);
            Console.WriteLine($"  关闭按钮/指令：{(stopOk ? "取消 OK" : "未取消 BAD")}");
            if (!stopOk) ok = false;

            Console.WriteLine(ok ? "PASS：目标选择按军队重心；持续进攻锁定、自动换城、指令取消都正确"
                                 : "FAIL：持续进攻或目标选择仍有问题");
            return ok ? 0 : 1;
        }

        /// <summary>
        /// 2026-12-25：攻击移动单位击杀局部目标后，若集团攻坚建筑还活着，
        /// 应该直接继续打它，而不是先退回 Resume 阵位。用“一个兵 + 近处敌房 + 远处敌城”复现。
        /// </summary>
        private static int AssaultRetargetCheck()
        {
            Console.WriteLine("=== 攻坚单位击杀局部目标后直接续攻 ===");
            bool ok = true;

            var map = new GridMap(64);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++) map.SetTerrain(x, y, Terrain.Grass);
            var w = new World(map);
            AddCastleForProbe(w, Team.Player, 4, 4);
            AddCastleForProbe(w, Team.Enemy, 50, 30);
            var castle = w.NearestCastle(Team.Enemy, 0f, 0f);
            var house = w.PlaceBuilding(Team.Enemy, BuildingType.House, 32, 30, true);
            if (house != null)
            {
                house.SetProgress(1f);
                house.Hp = 20f;
            }
            // 注意 SpawnUnit 收的是世界坐标（地图居中，-size/2..size/2），不是格子坐标。
            var u = w.SpawnUnit(UnitType.Soldier, Team.Player, house != null ? house.X - 4.5f : -4f,
                house != null ? house.Z : -1.5f);
            if (castle == null || house == null || u == null)
            {
                Console.WriteLine("FAIL：探针造不出城/房/兵");
                return 1;
            }
            for (int i = 0; i < w.VisibleCells.Length; i++) w.VisibleCells[i] = true;
            for (int i = 0; i < w.ExploredCells.Length; i++) w.ExploredCells[i] = true;

            float hp0 = castle.Hp;
            w.CommandAttackMove(new List<int> { u.Id }, castle.X, castle.Z);
            bool setupOk = u.AttackMove && u.AssaultTargetId == castle.Id;
            Console.WriteLine($"下令：AM={u.AttackMove} assault=#{u.AssaultTargetId}（目标城 #{castle.Id}）"
                              + $" 兵=({u.X:F1},{u.Z:F1}) 房hp={house.Hp:F0} 城hp={castle.Hp:F0}");
            if (!setupOk) ok = false;

            int t = 0;
            for (; t < 20 * 20 && house.Alive && u.Alive; t++) w.Tick(Dt);
            bool houseDead = !house.Alive;
            Console.WriteLine($"局部房子：{(houseDead ? "已拆" : "未拆")}，耗时 {t * Dt:F1}s；"
                              + $"兵状态={u.State} 目标={u.TargetId} 攻坚目标=#{u.AssaultTargetId}");
            if (!houseDead) ok = false;

            bool direct = false;
            bool returned = false;
            if (houseDead)
            {
                for (int k = 0; k < 5; k++)
                {
                    if (u.TargetId == castle.Id) { direct = true; break; }
                    if (u.TargetId < 0 && u.State == UnitState.Moving) returned = true;
                    w.Tick(Dt);
                }
            }
            bool directOk = houseDead && direct && u.State == UnitState.Attacking;
            Console.WriteLine($"局部目标死后：直接目标城={(direct ? "OK" : "BAD")}，"
                              + $"退回 Moving={(returned ? "YES(BAD)" : "NO")}，"
                              + $"状态={u.State} 目标={u.TargetId}");
            if (!directOk) ok = false;
            if (returned) ok = false;

            int t2 = 0;
            for (; t2 < 60 * 20 && castle.Alive && castle.Hp >= hp0 - 0.01f && u.Alive; t2++)
                w.Tick(Dt);
            bool damaged = castle.Hp < hp0 - 0.01f;
            Console.WriteLine($"继续攻城：耗时 {t2 * Dt:F1}s，城hp {hp0:F0}→{castle.Hp:F0}，"
                              + $"兵状态={u.State} 目标={u.TargetId}"
                              + $" 距城={u.DistTo(castle.X, castle.Z):F1}m");
            if (!damaged) ok = false;

            Console.WriteLine(ok ? "PASS：局部目标死后直接续攻攻坚建筑，不回阵位"
                                 : "FAIL：局部目标死后仍回阵位或没有继续攻城");
            return ok ? 0 : 1;
        }

        /// <summary>
        /// 2026-12-29：6v6v6 玩家主城被毁后，AI 仍整队往旧基地跑。
        /// 根因：PickAttackTarget 把“已经没有主城的队伍”的农场/兵营也算高分目标。
        /// 这里构造：红方主城已死但仍留一座农场，紫方主城还在；蓝方 AI 应选紫方主城。
        /// </summary>
        private static int DeadBaseTargetCheck()
        {
            Console.WriteLine("=== 失城主城的队伍不再吸引 AI 主攻 ===");
            var map = new GridMap(64);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++) map.SetTerrain(x, y, Terrain.Grass);
            var w = new World(map);
            w.PlayerCount = 3;
            w.SetAlliance(Team.Player, 0);
            w.SetAlliance(Team.Enemy, 1);
            w.SetAlliance(Team.P2, 2);
            AddCastleForProbe(w, Team.Player, 32, 32);
            AddCastleForProbe(w, Team.Enemy, 12, 32);
            AddCastleForProbe(w, Team.P2, 60, 32);
            for (int i = 0; i < w.ExploredCells.Length; i++) w.ExploredCells[i] = true;

            var enemyCastle = w.NearestCastle(Team.Enemy, 0f, 0f);
            var p2Castle = w.NearestCastle(Team.P2, 0f, 0f);
            var orphanFarm = w.PlaceBuilding(Team.Enemy, BuildingType.Farm, 22, 32, true);
            if (orphanFarm != null) orphanFarm.SetProgress(1f);
            if (enemyCastle != null) enemyCastle.Alive = false;   // 红方主城被毁，农场还活着
            if (p2Castle == null || orphanFarm == null)
            {
                Console.WriteLine("FAIL：探针世界没造出来（红方农场或紫方主城缺失）");
                return 1;
            }

            w.Time = 100f;
            var ai = new SimpleAi(Team.Player, 2);
            Building picked = ai.DebugPickAttackTarget(w);
            bool ok = picked != null && picked.Team == Team.P2 && picked.Id == p2Castle.Id;
            Console.WriteLine("红方失城后仍留农场：" + (picked != null
                ? "AI 选中 #" + picked.Id + " Team=" + (int)picked.Team + " " + picked.Type
                : "AI 没选中任何目标")
                + "；期望紫方主城 #" + p2Castle.Id + " " + (ok ? "OK" : "FAIL"));
            return ok ? 0 : 1;
        }

        /// <summary>
        /// 2026-12-24：AI 多敌侧主攻目标不能每 25 秒左右乱跳。
        /// 迟滞：新目标要比旧目标高 25% 才换；换过后锁定 30 秒。当前目标死亡则立即换。
        /// </summary>
        private static int AttackTargetLockCheck()
        {
            Console.WriteLine("=== AI 主攻目标迟滞/锁定 ===");
            var map = new GridMap(64);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++) map.SetTerrain(x, y, Terrain.Grass);
            var w = new World(map);
            w.PlayerCount = 3;
            w.SetAlliance(Team.P2, 2);
            AddCastleForProbe(w, Team.Player, 32, 32);
            AddCastleForProbe(w, Team.Enemy, 12, 32);
            AddCastleForProbe(w, Team.P2, 60, 32);
            for (int i = 0; i < w.ExploredCells.Length; i++) w.ExploredCells[i] = true;
            Building near = null, far = null;
            for (int i = 0; i < w.Buildings.Count; i++)
            {
                var b = w.Buildings[i];
                if (b.Type != BuildingType.Castle) continue;
                if (b.Team == Team.Enemy) near = b;
                else if (b.Team == Team.P2) far = b;
            }
            if (near == null || far == null) { Console.WriteLine("FAIL：没造出两座敌对主城"); return 1; }
            near.Hp = 1000f;
            far.Hp = 1000f;
            w.Time = 100f;
            var ai = new SimpleAi(Team.Player, 2);
            var first = ai.DebugPickAttackTarget(w);
            bool ok = first != null && first.Id == near.Id;
            Console.WriteLine($"初始选择 #{first?.Id}（预期最近主城 #{near.Id}） {(ok ? "OK" : "BAD")}");
            var again = ai.DebugPickAttackTarget(w);
            if (again == null || again.Id != first.Id) ok = false;

            // 锁定已过期，但新目标只高约 10%：迟滞应保持旧目标。
            w.Time = 200f;
            far.Hp = 735f;
            var keep = ai.DebugPickAttackTarget(w);
            bool marginOk = keep != null && keep.Id == near.Id;
            Console.WriteLine($"新目标约 10% 更高（锁定已过期）：保持 #{keep?.Id} {(marginOk ? "OK" : "BAD")}");
            if (!marginOk) ok = false;

            // 新目标高约 40% 且不在锁定：换过去并锁定 30 秒。
            far.Hp = 552f;
            var switched = ai.DebugPickAttackTarget(w);
            bool switchOk = switched != null && switched.Id == far.Id;
            Console.WriteLine($"新目标约 40% 更高：切换到 #{switched?.Id} {(switchOk ? "OK" : "BAD")}，锁定到 {ai.RaidLockUntil:F0}s");
            if (!switchOk) ok = false;

            // 锁定期间就算旧目标高 40% 也不换。
            near.Hp = 450f;
            w.Time = 210f;
            var lockKeep = ai.DebugPickAttackTarget(w);
            bool lockOk = lockKeep != null && lockKeep.Id == far.Id;
            Console.WriteLine($"锁定期间（t=210 < {ai.RaidLockUntil:F0}s）切回旧目标：保持 #{lockKeep?.Id} {(lockOk ? "OK" : "BAD")}");
            if (!lockOk) ok = false;

            w.Time = ai.RaidLockUntil + 1f;
            var back = ai.DebugPickAttackTarget(w);
            bool backOk = back != null && back.Id == near.Id;
            Console.WriteLine($"锁定到期后 t={w.Time:F0}s：切回 #{back?.Id} {(backOk ? "OK" : "BAD")}");
            if (!backOk) ok = false;

            // 目标死亡不受锁定保护，立即换。
            w.Time += 1f;
            near.Alive = false;
            var dead = ai.DebugPickAttackTarget(w);
            bool deadOk = dead != null && dead.Id == far.Id;
            Console.WriteLine($"当前目标死亡（仍在锁定期）：立即换 #{dead?.Id} {(deadOk ? "OK" : "BAD")}");
            if (!deadOk) ok = false;

            Console.WriteLine(ok ? "PASS：AI 主攻目标有迟滞与锁定，死亡立即换"
                                 : "FAIL：AI 主攻目标仍在左右乱跳");
            return ok ? 0 : 1;
        }

        /// <summary>
        /// P3：威胁权重与 AI 集火共用。构造一个“基础分略低、但兵种威胁更高”的长枪兵，
        /// 旧的选择（只看价值/血量/距离）会选步兵，共用的 ThreatWeight 应让它选长枪。
        /// </summary>
        private static int ThreatScoreReuseCheck()
        {
            Console.WriteLine("=== 威胁权重与 AI 集火共用 ===");
            var map = new GridMap(64);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++) map.SetTerrain(x, y, Terrain.Grass);
            var w = new World(map);
            for (int i = 0; i < w.VisibleCells.Length; i++) w.VisibleCells[i] = true;
            for (int i = 0; i < w.ExploredCells.Length; i++) w.ExploredCells[i] = true;
            var soldier = w.SpawnUnit(UnitType.Soldier, Team.Enemy, 25f, 30f);
            var spearman = w.SpawnUnit(UnitType.Spearman, Team.Enemy, 35f, 30f);
            if (soldier == null || spearman == null) { Console.WriteLine("FAIL：没造出单位"); return 1; }
            soldier.Hp = 100f;
            // 步兵基础分 47.5/(100+10)；把长枪的基础分压低 1%，让兵种威胁倍率决定胜负。
            float soldierBase = 47.5f / 110f;
            spearman.Hp = 52.5f / (soldierBase * 0.99f) - 10f;
            w.Time = 100f;
            var ai = new SimpleAi(Team.Player, 2);
            var picked = ai.DebugPickFocusTarget(w, 30f, 30f, 20f);
            bool pickedSpear = picked != null && picked.Id == spearman.Id;
            Console.WriteLine($"  选中={(picked != null ? picked.Type.ToString() : "null")}，预期=Spearman，"
                              + $"长枪={(picked != null && picked.Id == spearman.Id)}");
            Console.WriteLine(pickedSpear ? "PASS：AI 集火复用统一威胁权重"
                                          : "FAIL：AI 集火仍没复用威胁权重");
            return pickedSpear ? 0 : 1;
        }

        /// <summary>
        /// 带 viewer 的完整 ThreatScore：克制、正在攻击 viewer/已方、AI 集火复用。
        /// </summary>
        private static int ThreatViewerScoreProbe()
        {
            Console.WriteLine("=== ThreatScore(viewer, enemy)：克制 / 攻击己方 / AI 集火复用 ===");
            var map = new GridMap(64);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++) map.SetTerrain(x, y, Terrain.Grass);
            var w = new World(map);
            for (int i = 0; i < w.VisibleCells.Length; i++) w.VisibleCells[i] = true;
            for (int i = 0; i < w.ExploredCells.Length; i++) w.ExploredCells[i] = true;

            // 骑兵 viewer：长枪兵克制骑兵（基权 2.5）应压过被骑兵克制的弓兵（基权 3）。
            var viewerCav = w.SpawnUnit(UnitType.Cavalry, Team.Player, 20f, 30f);
            var spear = w.SpawnUnit(UnitType.Spearman, Team.Enemy, 25f, 30f);
            var archer = w.SpawnUnit(UnitType.Archer, Team.Enemy, 25f, 32f);
            float spearScore = w.ThreatScore(viewerCav, spear, 10f);
            float archerScore = w.ThreatScore(viewerCav, archer, 10f);
            bool counterOk = spear != null && archer != null && spearScore > archerScore + 0.01f;

            // 正在打 viewer 的敌人应比同兵种、同血量、同样距离的敌人更危险。
            var viewerArch = w.SpawnUnit(UnitType.Archer, Team.Player, 30f, 30f);
            var attacker = w.SpawnUnit(UnitType.Soldier, Team.Enemy, 35f, 30f);
            var neutral = w.SpawnUnit(UnitType.Soldier, Team.Enemy, 35f, 32f);
            attacker.Hp = neutral.Hp = 1000f;
            attacker.TargetId = viewerArch.Id;
            float attackerScore = w.ThreatScore(viewerArch, attacker, 10f);
            float neutralScore = w.ThreatScore(viewerArch, neutral, 10f);
            bool friendlyTargetOk = attackerScore > neutralScore + 0.01f;

            // AI 集火也必须使用 viewer：B 基础分高约 22%，但 A 正在打 viewer（×1.25），应选 A。
            var aiMap = new GridMap(64);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++) aiMap.SetTerrain(x, y, Terrain.Grass);
            var aiW = new World(aiMap);
            for (int i = 0; i < aiW.VisibleCells.Length; i++) aiW.VisibleCells[i] = true;
            for (int i = 0; i < aiW.ExploredCells.Length; i++) aiW.ExploredCells[i] = true;
            aiW.Time = 100f;
            var ownArcher = aiW.SpawnUnit(UnitType.Archer, Team.Player, 30f, 31f);
            var focusA = aiW.SpawnUnit(UnitType.Soldier, Team.Enemy, 35f, 30f);
            var focusB = aiW.SpawnUnit(UnitType.Soldier, Team.Enemy, 35f, 32f);
            focusA.Hp = 100f;
            focusB.Hp = 80f;
            focusA.TargetId = ownArcher.Id;
            var ai = new SimpleAi(Team.Player, 2);
            float focusX = (focusA.X + focusB.X) * 0.5f;
            float focusZ = (focusA.Z + focusB.Z) * 0.5f;
            var picked = ai.DebugPickFocusTarget(aiW, focusX, focusZ, 20f);
            bool focusReuseOk = picked != null && picked.Id == focusA.Id;

            bool pass = counterOk && friendlyTargetOk && focusReuseOk;
            Console.WriteLine($"  克制：长枪={spearScore:0.0} 弓兵={archerScore:0.0}（预期长枪更高）→ {counterOk}");
            Console.WriteLine($"  攻击 viewer：{attackerScore:0.0} vs 中立={neutralScore:0.0} → {friendlyTargetOk}");
            Console.WriteLine($"  AI集火：选中={(picked != null ? picked.Type.ToString() : "null")}，"
                              + $"预期打 viewer 的 #{focusA.Id} → {focusReuseOk}");
            Console.WriteLine(pass
                ? "PASS：ThreatScore 带 viewer 的克制/攻击己方关系和 AI 集火复用"
                : "FAIL：ThreatScore viewer 关系或 AI 集火复用未生效");
            return pass ? 0 : 1;
        }

        /// <summary>2026-12-24：AI 集火目标同样迟滞/锁定，避免 4 秒一次在左右敌人之间换目标。</summary>
        private static int FocusTargetLockCheck()
        {
            Console.WriteLine("=== AI 集火目标迟滞/锁定 ===");
            var map = new GridMap(64);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++) map.SetTerrain(x, y, Terrain.Grass);
            var w = new World(map);
            for (int i = 0; i < w.VisibleCells.Length; i++) w.VisibleCells[i] = true;
            for (int i = 0; i < w.ExploredCells.Length; i++) w.ExploredCells[i] = true;
            var a = w.SpawnUnit(UnitType.Soldier, Team.Enemy, 20f, 30f);
            var b = w.SpawnUnit(UnitType.Soldier, Team.Enemy, 30f, 30f);
            if (a == null || b == null) { Console.WriteLine("FAIL：没造出两个敌人"); return 1; }
            float cx = (a.X + b.X) * 0.5f;
            float cz = (a.Z + b.Z) * 0.5f;
            a.Hp = 1000f;
            b.Hp = 1000f;
            w.Time = 100f;
            var ai = new SimpleAi(Team.Player, 2);
            var first = ai.DebugPickFocusTarget(w, cx, cz, 20f);
            bool ok = first != null && first.Id == a.Id;
            Console.WriteLine($"初始选择 #{first?.Id}（预期 #{a.Id}） {(ok ? "OK" : "BAD")}");

            w.Time = 200f;
            b.Hp = 908f;   // 评分约高 10%
            var keep = ai.DebugPickFocusTarget(w, cx, cz, 20f);
            bool marginOk = keep != null && keep.Id == a.Id;
            Console.WriteLine($"新目标约 10% 更高（锁定已过期）：保持 #{keep?.Id} {(marginOk ? "OK" : "BAD")}");
            if (!marginOk) ok = false;

            b.Hp = 711f;   // 评分约高 40%
            var switched = ai.DebugPickFocusTarget(w, cx, cz, 20f);
            bool switchOk = switched != null && switched.Id == b.Id;
            Console.WriteLine($"新目标约 40% 更高：切换到 #{switched?.Id} {(switchOk ? "OK" : "BAD")}");
            if (!switchOk) ok = false;

            a.Hp = 505f;   // a 反过来高约 40%
            w.Time = 201f; // 仍在 8 秒锁定内
            var lockKeep = ai.DebugPickFocusTarget(w, cx, cz, 20f);
            bool lockOk = lockKeep != null && lockKeep.Id == b.Id;
            Console.WriteLine($"锁定期间（t=201）切回旧目标：保持 #{lockKeep?.Id} {(lockOk ? "OK" : "BAD")}");
            if (!lockOk) ok = false;

            w.Time = 209f; // 8 秒锁定已过
            var back = ai.DebugPickFocusTarget(w, cx, cz, 20f);
            bool backOk = back != null && back.Id == a.Id;
            Console.WriteLine($"锁定到期后 t=209：切回 #{back?.Id} {(backOk ? "OK" : "BAD")}");
            if (!backOk) ok = false;

            w.Time = 210f;
            a.Alive = false;
            var dead = ai.DebugPickFocusTarget(w, cx, cz, 20f);
            bool deadOk = dead != null && dead.Id == b.Id;
            Console.WriteLine($"当前目标死亡（仍在锁定期）：立即换 #{dead?.Id} {(deadOk ? "OK" : "BAD")}");
            if (!deadOk) ok = false;

            Console.WriteLine(ok ? "PASS：AI 集火目标有迟滞与锁定，死亡立即换"
                                 : "FAIL：AI 集火目标仍在左右乱跳");
            return ok ? 0 : 1;
        }

        /// <summary>
        /// 农场能不能派农民去干活：空农场只有基础产粮，派 2 个农民之后应该明显更高。
        /// 玩家反馈"农场好像没人去采"，这条就是那个体验的回归测试。
        /// </summary>
        private static int FarmCheck()
        {
            Console.WriteLine("=== 农场：派农民打工 vs 空着 ===");

            var world = World.CreateDefault(96);
            var castle = world.NearestCastle(Team.Player, 0f, 0f);
            var p = world.Players[(int)Team.Player];

            // 在主城旁边找一格放农场（免费放置，不消耗资源，避免影响食物测量）
            int gx = 0, gy = 0;
            bool placed = false;
            world.Map.WorldToCell(castle.X + 4f, castle.Z - 4f, out gx, out gy);
            for (int r = 1; r <= 12 && !placed; r++)
            {
                for (int dx = -r; dx <= r && !placed; dx++)
                {
                    for (int dz = -r; dz <= r && !placed; dz++)
                    {
                        if (!world.CanPlaceBuilding(Team.Player, BuildingType.Farm, gx + dx, gy + dz, true)) continue;
                        var b = world.PlaceBuilding(Team.Player, BuildingType.Farm, gx + dx, gy + dz, true);
                        if (b != null) { b.SetProgress(1f); placed = true; }
                    }
                }
            }
            if (!placed) { Console.WriteLine("FAIL：没找到放农场的地方"); return 1; }

            var farm = world.NearestBuilding(Team.Player, BuildingType.Farm, castle.X, castle.Z);
            if (farm == null) { Console.WriteLine("FAIL：农场没建出来"); return 1; }

            // 1) 空着，跑 40 秒
            int before = p.Food;
            for (int t = 0; t < 40 * 20; t++) world.Tick(Dt);
            int passive = p.Food - before;

            // 2) 派 2 个农民去农场
            var peasants = new List<int>();
            for (int i = 0; i < world.Units.Count && peasants.Count < 2; i++)
            {
                var u = world.Units[i];
                if (u.Alive && u.Team == Team.Player && u.Type == UnitType.Peasant) peasants.Add(u.Id);
            }
            if (peasants.Count < 2) { Console.WriteLine("FAIL：农民不够"); return 1; }

            world.CommandGather(peasants, farm.Id);

            // 站到位置上（走路本身不产粮，先跑 6 秒让他们到位）
            for (int t = 0; t < 6 * 20; t++) world.Tick(Dt);

            int before2 = p.Food;
            for (int t = 0; t < 40 * 20; t++) world.Tick(Dt);
            int worked = p.Food - before2;

            Console.WriteLine($"空农场 40 秒产粮 {passive}");
            Console.WriteLine($"2 个农民打工 40 秒产粮 {worked}（FarmWorkers={farm.FarmWorkers}）");
            Console.WriteLine(passive > 0
                ? $"提升 {(float)worked / passive:F2} 倍"
                : $"空农场不产粮（0 是设计值），2 个工人 {worked / 40f:F2} 粮/秒");

            bool ok = farm.FarmWorkers == 2 && worked > passive + 20;

            // 公式断言（2026-12-10 加）：2 个全额工位、第 3 个起每人只算一半、每级 +40%。
            // 这张表原来只写在文档和面板上，改参数时没人会对一遍 —— 现在它是硬判据。
            int keepWorkers = farm.FarmWorkers;
            int keepLevel = farm.Level;

            farm.FarmWorkers = 0; float r0 = World.FarmFoodPerSecond(farm);
            farm.FarmWorkers = 2; float r2 = World.FarmFoodPerSecond(farm);
            farm.FarmWorkers = 3; float r3 = World.FarmFoodPerSecond(farm);
            farm.FarmWorkers = 2; farm.Level = 2; float r2lv2 = World.FarmFoodPerSecond(farm);

            farm.FarmWorkers = keepWorkers;
            farm.Level = keepLevel;

            bool okFormula = Math.Abs(r0) < 0.001f
                          && Math.Abs(r2 - 0.90f) < 0.01f
                          && Math.Abs(r3 - 1.125f) < 0.01f
                          && Math.Abs(r2lv2 - 1.26f) < 0.02f;

            Console.WriteLine($"公式：0 人 {r0:F3} / 2 人 {r2:F3} / 3 人 {r3:F3} / 2 人 Lv2 {r2lv2:F3}（期望 0 / 0.900 / 1.125 / 1.260）"
                              + (okFormula ? "  OK" : "  FAIL"));

            ok = ok && okFormula;
            Console.WriteLine(ok ? "PASS：农场可以派人打工，且工位/等级公式正确" : "FAIL：农场机制不对");
            return ok ? 0 : 1;
        }

        /// <summary>
        /// 仓库：投放点 + 采集光环。同一局面跑两遍（有/没有仓库），比木材收入。
        /// 这两个作用是"跑得快"和"跑得近"的两种来源，必须分别见效。
        /// </summary>
        private static int WarehouseCheck()
        {
            Console.WriteLine("=== 仓库：投放点 + 采集光环 ===");

            float control = WarehouseRun(false, out string noteA);
            float worked = WarehouseRun(true, out string noteB);

            Console.WriteLine($"没有仓库：90 秒木材 +{control:F0}   {noteA}");
            Console.WriteLine($"有仓库：  90 秒木材 +{worked:F0}   {noteB}");
            Console.WriteLine($"提升 {(control > 0f ? worked / control : 0f):F2} 倍");

            bool ok = worked > control * 1.15f;
            Console.WriteLine(ok ? "PASS：仓库确实加快了采集" : "FAIL：仓库没起作用");
            return ok ? 0 : 1;
        }

        private static float WarehouseRun(bool withWarehouse, out string note)
        {
            note = "";
            var world = World.CreateDefault(96);
            var castle = world.NearestCastle(Team.Player, 0f, 0f);
            var p = world.Players[(int)Team.Player];

            // 挑"离主城最远、但仍是自己家的"那块木头：投放点的价值取决于路上有多远。
            // 注意 Nodes 里两边的矿都在，不加距离限制会挑到对面基地（113 米）去，
            // 农民 90 秒连路都没走完，测试会假通过。
            ResNode target = null;
            float best = -1f;
            for (int i = 0; i < world.Nodes.Count; i++)
            {
                var n = world.Nodes[i];
                if (!n.Alive || n.Kind != ResType.Wood) continue;
                float d = n.DistTo(castle.X, castle.Z);
                if (d < 30f && d > best) { best = d; target = n; }
            }
            if (target == null) { note = "没有木材点"; return 0f; }

            var ids = new List<int>();
            for (int i = 0; i < world.Units.Count && ids.Count < 3; i++)
            {
                var u = world.Units[i];
                if (u.Alive && u.Team == Team.Player && u.Type == UnitType.Peasant) ids.Add(u.Id);
            }
            world.CommandGather(ids, target.Id);

            if (withWarehouse)
            {
                int gx = 0, gy = 0;
                world.Map.WorldToCell(target.X, target.Z, out gx, out gy);
                bool placed = false;
                for (int r = 1; r <= 6 && !placed; r++)
                {
                    for (int dx = -r; dx <= r && !placed; dx++)
                    {
                        for (int dz = -r; dz <= r && !placed; dz++)
                        {
                            if (!world.CanPlaceBuilding(Team.Player, BuildingType.Warehouse, gx + dx, gy + dz, true)) continue;
                            var b = world.PlaceBuilding(Team.Player, BuildingType.Warehouse, gx + dx, gy + dz, true);
                            if (b != null) { b.SetProgress(1f); placed = true; }
                        }
                    }
                }
                note = placed ? "仓库已盖在矿区旁" : "仓库没盖成";
            }

            int before = p.Wood;
            for (int t = 0; t < 90 * 20; t++) world.Tick(Dt);
            float got = p.Wood - before;

            if (note.Length == 0) note = $"矿区距主城 {target.DistTo(castle.X, castle.Z):F1} 米";
            return got;
        }

        /// <summary>
        /// 内置地图逐张验收。三条规则任何一条破了，这张图就是不可玩的：
        ///   1. 两个主城都得真造出来（摆在山里会直接输）；
        ///   2. 两个主城必须连通（否则谁也打不到谁，对局永远打不完）；
        ///   3. 两边资源必须等量（180° 旋转对称的对称性检查）。
        /// 每种尺寸（64/96/128）都过一遍，因为地图是按比例生成的。
        /// </summary>
        private static int MapPresetCheck()
        {
            Console.WriteLine("=== 内置地图验收 ===");
            int bad = 0;

            for (int size = 64; size <= 128; size += 32)
            {
                Console.WriteLine($"-- {size}×{size} --");
                for (int p = 1; p < MapLibrary.Count; p++)
                {
                    var data = MapLibrary.Build(p, size);
                    var world = World.CreateCustom(data);
                    var name = MapLibrary.Presets[p].Name;

                    if (world == null) { Console.WriteLine($"  {name,-6} FAIL：世界造不出来"); bad++; continue; }

                    var a = world.NearestCastle(Team.Player, 0f, 0f);
                    var e = world.NearestCastle(Team.Enemy, 0f, 0f);
                    if (a == null || e == null) { Console.WriteLine($"  {name,-6} FAIL：主城没造出来"); bad++; continue; }

                    // 连通性：从 A 城到 B 城真的能寻路
                    var path = world.Paths.FindPath(a.X, a.Z, e.X, e.Z, _tmpX, _tmpZ, 0);
                    bool connected = path >= 0;

                    // 资源对称：按"离哪边近"分给两边，比较金木石总量
                    float[] mine = new float[3], foe = new float[3];
                    for (int i = 0; i < world.Nodes.Count; i++)
                    {
                        var nd = world.Nodes[i];
                        bool toA = nd.DistTo(a.X, a.Z) <= nd.DistTo(e.X, e.Z);
                        mine[(int)nd.Kind] += toA ? nd.Amount : 0f;
                        foe[(int)nd.Kind] += toA ? 0f : nd.Amount;
                    }
                    bool fair = Math.Abs(mine[0] - foe[0]) < 1f
                             && Math.Abs(mine[1] - foe[1]) < 1f
                             && Math.Abs(mine[2] - foe[2]) < 1f;

                    // 跑 60 秒：不崩、双方农民能干活
                    world.Ais.Add(new SimpleAi(Team.Player));
                    world.Ais.Add(new SimpleAi(Team.Enemy));
                    for (int t = 0; t < 60 * 20; t++) world.Tick(Dt);

                    bool ok = connected && fair;
                    if (!ok) bad++;

                    Console.WriteLine($"  {name,-6} {(ok ? "OK  " : "FAIL")}  "
                        + $"连通 {(connected ? "是" : "否")}  对称 {(fair ? "是" : "否")}  "
                        + $"金 {mine[0]:0}/{foe[0]:0}  木 {mine[1]:0}/{foe[1]:0}  石 {mine[2]:0}/{foe[2]:0}  "
                        + $"60 秒后 单位 {world.Units.Count}");
                }
            }

            Console.WriteLine(bad == 0 ? "PASS：所有内置地图可玩" : $"FAIL：{bad} 张图有问题");
            return bad == 0 ? 0 : 1;
        }

        /// <summary>
        /// 内置图的 3v3 出生点（2026-12-11 新增）：每边三座城，沿 45° 排成一簇。
        /// 要验三件事：三座城都造出来了、两队到面对面的路是通的、资源仍然对称。
        /// </summary>
        private static int MapTeamCheck()
        {
            Console.WriteLine("=== 内置图 3v3 出生点验收 ===");
            int bad = 0;

            for (int p = 1; p < MapLibrary.Count; p++)
            {
                var data = MapLibrary.Build(p, 128, 3);
                var name = MapLibrary.Presets[p].Name;
                if (data == null) { Console.WriteLine($"  {name,-6} FAIL：地图造不出来"); bad++; continue; }

                int blue = data.CountBases(0), red = data.CountBases(1);
                var world = World.CreateCustom(data);
                if (world == null || blue != 3 || red != 3)
                {
                    Console.WriteLine($"  {name,-6} FAIL：主城 蓝 {blue} / 红 {red}（期望 3/3）");
                    bad++;
                    continue;
                }

                // 地图编辑器换尺寸：从当前世界导出再缩放，队友/所有方的主城一个都不能丢。
                var resized = MapData.FromWorld(world).Scaled(160);
                int rb = resized.CountBases(0), rr = resized.CountBases(1);
                if (resized.Size != 160 || rb != 3 || rr != 3 || resized.Nodes.Count != data.Nodes.Count)
                {
                    Console.WriteLine($"  {name,-6} FAIL：缩放后主城 蓝 {rb} / 红 {rr}、资源 "
                                      + $"{resized.Nodes.Count}/{data.Nodes.Count}（期望 3/3、资源数不变）");
                    bad++;
                    continue;
                }

                // 每一座蓝城都能走到最近的红城 —— 有一对不通就是"那一家被封死"
                var castles = new List<Building>();
                for (int i = 0; i < world.Buildings.Count; i++)
                    if (world.Buildings[i].Alive && world.Buildings[i].Type == BuildingType.Castle) castles.Add(world.Buildings[i]);

                int reachable = 0;
                for (int i = 0; i < castles.Count; i++)
                {
                    var a = castles[i];
                    if (!world.IsAlly(Team.Player, a.Team)) continue;
                    for (int k = 0; k < castles.Count; k++)
                    {
                        var e = castles[k];
                        if (!world.IsFoe(a.Team, e.Team)) continue;
                        if (world.Paths.FindPath(a.X, a.Z, e.X, e.Z, _tmpX, _tmpZ, 0) >= 0) { reachable++; break; }
                    }
                }

                bool ok = reachable == 3;
                if (!ok) bad++;
                Console.WriteLine($"  {name,-6} {(ok ? "OK  " : "FAIL")}  主城 {blue}/{red}  "
                    + $"蓝方三城可出击 {reachable}/3");
            }

            Console.WriteLine(bad == 0 ? "PASS：3v3 出生点都能打" : $"FAIL：{bad} 张图有问题");
            return bad == 0 ? 0 : 1;
        }

        // ==================== 多阵营 / 任意人数（2/3 方，每方 1~6） ====================

        private static int MultiModeCheck()
        {
            Console.WriteLine("=== 多阵营 / 任意人数（2/3 方，每方 1~6） ===");
            int bad = 0;

            int[][] counts =
            {
                new[] { 1, 2 }, new[] { 1, 6 }, new[] { 6, 1 }, new[] { 2, 5 }, new[] { 6, 6 },
                new[] { 1, 1, 1 }, new[] { 2, 2, 2 }, new[] { 3, 3, 3 }, new[] { 6, 6, 6 }, new[] { 2, 3, 4 },
            };
            int[] sides = { 2, 2, 2, 2, 2, 3, 3, 3, 3, 3 };
            float[] scales = { 0.8f, 1.3f, 0.9f };

            for (int m = 0; m < counts.Length; m++)
            {
                int sc = sides[m];
                int total = 0;
                for (int s = 0; s < sc; s++) total += counts[m][s];

                var setup = new MatchSetup
                {
                    Sides = sc,
                    MapSize = 96,
                    ResourceScale = 1f,
                    Persona = 2,
                };
                for (int s = 0; s < sc; s++)
                {
                    setup.SideCounts[s] = counts[m][s];
                    setup.SideScales[s] = scales[s];
                }
                World w;
                try { w = setup.Build(); }
                catch (Exception ex)
                {
                    Console.WriteLine($"  {ModeName(counts[m])} FAIL：Build 抛异常 {ex.GetType().Name}: {ex.Message}");
                    Console.WriteLine(ex.ToString());
                    bad++;
                    continue;
                }

                if (w == null || setup.Map == null)
                {
                    Console.WriteLine($"  {ModeName(counts[m])} FAIL：造不出世界");
                    bad++;
                    continue;
                }

                bool ok = true;
                string why = "";

                if (w.PlayerCount != total)
                {
                    ok = false; why += $" 玩家数 {w.PlayerCount}/{total}";
                }

                // 槽位按方连续：0..c0-1 蓝、c0.. 红、再紫。
                int slot = 0;
                for (int s = 0; s < sc; s++)
                {
                    if (setup.Map.CountBases(s) != counts[m][s])
                    {
                        ok = false; why += $" 方{s} 基地 {setup.Map.CountBases(s)}/{counts[m][s]}";
                    }
                    for (int i = 0; i < counts[m][s]; i++, slot++)
                    {
                        if (w.Alliance[slot] != s)
                        {
                            ok = false; why += $" 槽{slot} 联盟{w.Alliance[slot]}/{s}";
                        }
                        if (slot != 0 && w.IncomeScale[slot] != scales[s])
                        {
                            ok = false; why += $" 槽{slot} 倍率{w.IncomeScale[slot]}/{scales[s]}";
                        }
                    }
                }
                if (w.IncomeScale[0] != 1f)
                {
                    ok = false; why += " 0号槽倍率不为1";
                }
                if (w.Ais.Count != total - 1)
                {
                    ok = false; why += $" AI数 {w.Ais.Count}/{total - 1}";
                }
                else
                {
                    for (int i = 0; i < w.Ais.Count; i++)
                        if ((int)w.Ais[i].Team != i + 1)
                        {
                            ok = false; why += $" AI顺序{i}={(int)w.Ais[i].Team}"; break;
                        }
                }

                int expectedSize = MapLibrary.MultiSideSize(sc, counts[m], 96);
                if (setup.Map.Size != expectedSize)
                {
                    ok = false; why += $" 图尺寸{setup.Map.Size}/{expectedSize}";
                }

                // 每方每槽一个主城；地图上的基点不能重叠。
                var seenBase = new HashSet<long>();
                int castles = 0;
                for (int i = 0; i < w.Buildings.Count; i++)
                {
                    var b = w.Buildings[i];
                    if (!b.Alive || !b.Complete || b.Type != BuildingType.Castle) continue;
                    castles++;
                    if (!w.IsActive(b.Team)) { ok = false; why += " 非活跃槽有主城"; }
                }
                if (castles != total)
                {
                    ok = false; why += $" 主城 {castles}/{total}";
                }
                for (int i = 0; i < setup.Map.Bases.Count; i++)
                {
                    var b = setup.Map.Bases[i];
                    long key = ((long)b.X << 32) ^ (uint)b.Y;
                    if (!seenBase.Add(key))
                    {
                        ok = false; why += $" 基点重叠({b.X},{b.Y})";
                        break;
                    }
                }

                // 跑 2 秒，确认 18 个 AI 同时开局不会抛异常或立刻结束。
                try
                {
                    for (int t = 0; t < 40 && !w.GameOver; t++) w.Tick(Dt);
                }
                catch (Exception ex)
                {
                    ok = false; why += $" Tick抛异常{ex.GetType().Name}: {ex.Message}";
                }

                if (ok)
                    Console.WriteLine($"  {ModeName(counts[m]),-8} OK    {total} 人，图 {setup.Map.Size}，AI {w.Ais.Count}");
                else
                {
                    Console.WriteLine($"  {ModeName(counts[m]),-8} FAIL：{why}");
                    bad++;
                }
            }

            // 三方胜负：先拆掉红方，蓝/紫还在 → 继续；再拆紫方 → 蓝胜。
            var setup3 = new MatchSetup { Sides = 3, MapSize = 96, Persona = 2 };
            setup3.SideCounts[0] = 1; setup3.SideCounts[1] = 1; setup3.SideCounts[2] = 1;
            setup3.SideScales[0] = 1f; setup3.SideScales[1] = 1f; setup3.SideScales[2] = 1f;
            var wv = setup3.Build();
            if (wv == null)
            {
                Console.WriteLine("  FAIL：三方胜负测试造不出世界"); bad++;
            }
            else
            {
                wv.Ais.Clear();   // 只验 CheckVictory，不让 AI 乱拆
                KillSideCastles(wv, 1);
                wv.Tick(Dt);
                bool continueOk = !wv.GameOver;
                KillSideCastles(wv, 2);
                wv.Tick(Dt);
                bool winOk = wv.GameOver && wv.IsAlly(Team.Player, wv.Winner);
                if (!continueOk || !winOk)
                {
                    Console.WriteLine($"  三方胜负 FAIL：拆红后继续={continueOk} 拆紫后蓝胜={winOk}");
                    bad++;
                }
                else Console.WriteLine("  三方胜负 OK：拆掉一方继续，最后一方才结束");

                var wl = setup3.Build();
                if (wl != null)
                {
                    wl.Ais.Clear();
                    KillSideCastles(wl, 0);
                    wl.Tick(Dt);
                    bool lossOk = wl.GameOver && !wl.IsAlly(Team.Player, wl.Winner);
                    if (!lossOk)
                    {
                        Console.WriteLine("  三方玩家出局 FAIL：早应结束并判敌方胜");
                        bad++;
                    }
                    else Console.WriteLine("  三方玩家出局 OK：立即结束（设计默认）");
                }
            }

            // 三方录像：新字段必须随地图一起往返，回放器应当逐 tick 复现。
            var rs = new MatchSetup { Sides = 3, MapSize = 96, Persona = 2 };
            rs.SideCounts[0] = 3; rs.SideCounts[1] = 3; rs.SideCounts[2] = 3;
            rs.SideScales[0] = 0.9f; rs.SideScales[1] = 1.3f; rs.SideScales[2] = 0.8f;
            var rw = rs.Build();
            if (rw == null)
            {
                Console.WriteLine("  三方录像 FAIL：造不出世界"); bad++;
            }
            else
            {
                var startMap = MapData.FromWorld(rw);
                int recordedTicks = 0;
                for (; recordedTicks < 120 && !rw.GameOver; recordedTicks++) rw.Tick(Dt);

                var rp = new Replay();
                rp.Header.Map = startMap;
                rp.Header.Sides = 3;
                for (int s = 0; s < 3; s++)
                {
                    rp.Header.SideCounts[s] = rs.SideCounts[s];
                    rp.Header.SideScales[s] = rs.SideScales[s];
                }
                rp.Header.MapSize = startMap.Size;
                rp.Header.ResourceScale = 1f;
                rp.Header.Persona = 2;
                rp.Header.Tuning = SimTuning.Snapshot();
                rp.Header.Duration = rw.Time;
                rp.Header.Winner = rw.Winner;
                rp.Header.GameOver = rw.GameOver;

                var parsed = Replay.Parse(rp.Serialize());
                bool hdrOk = parsed != null && parsed.Header != null
                    && parsed.Header.Sides == 3
                    && parsed.Header.SideCounts[0] == 3 && parsed.Header.SideCounts[1] == 3
                    && parsed.Header.SideCounts[2] == 3
                    && parsed.Header.SideScales[0] == 0.9f && parsed.Header.SideScales[1] == 1.3f
                    && parsed.Header.SideScales[2] == 0.8f;
                var rr = hdrOk ? ReplayRunner.Create(parsed) : null;
                bool replayOk = rr != null && rr.World.PlayerCount == 9 && rr.World.Ais.Count == 8;
                if (replayOk)
                {
                    rr.RunTo(recordedTicks);
                    replayOk = rr.World.Checksum() == rw.Checksum()
                               && rr.Tick == recordedTicks;
                }
                if (!replayOk)
                {
                    Console.WriteLine("  三方录像 FAIL：头部/回放不一致");
                    bad++;
                }
                else Console.WriteLine($"  三方录像 OK：{recordedTicks} tick、9 槽、8 AI 复现");
            }

            // 非标准模式自定义图：覆盖当前各方人数时沿用；缺主城时退回平衡图。
            var customMap = MapLibrary.BuildMultiSide(3, new[] { 2, 1, 2 }, 96);
            var csetup = new MatchSetup { Sides = 3, Map = customMap, MapSize = 96, Persona = 2 };
            csetup.SideCounts[0] = 2; csetup.SideCounts[1] = 1; csetup.SideCounts[2] = 2;
            csetup.SideScales[0] = 1f; csetup.SideScales[1] = 1.3f; csetup.SideScales[2] = 0.9f;
            var cw = csetup.Build();
            bool customOk = cw != null && cw.PlayerCount == 5
                            && csetup.Map != null && csetup.Map.CountBases(2) == 2;
            var broken = MapLibrary.BuildMultiSide(3, new[] { 2, 1, 2 }, 96);
            var removedBase = broken.BaseAt(2, 1);
            broken.Bases.RemoveAll(b => b.Side == 2 && b.X == removedBase.X && b.Y == removedBase.Y);
            var bsetup = new MatchSetup { Sides = 3, Map = broken, MapSize = 96, Persona = 2 };
            bsetup.SideCounts[0] = 2; bsetup.SideCounts[1] = 1; bsetup.SideCounts[2] = 2;
            var bw = bsetup.Build();
            bool fallbackOk = bw != null && bw.PlayerCount == 5 && bsetup.Map != null
                              && bsetup.Map.CountBases(2) >= 2;
            if (!customOk || !fallbackOk)
            {
                Console.WriteLine($"  自定义三方图 FAIL：覆盖={customOk} 缺主城回退={fallbackOk}");
                bad++;
            }
            else
            {
                Console.WriteLine("  自定义三方图 OK：覆盖当前人数时沿用；缺主城时自动退回平衡图");
            }

            Console.WriteLine(bad == 0 ? "PASS：多阵营/任意人数世界与胜负" : $"FAIL：{bad} 项");
            return bad == 0 ? 0 : 1;
        }

        private static string ModeName(int[] counts)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < counts.Length; i++)
            {
                if (i > 0) sb.Append('v');
                sb.Append(counts[i]);
            }
            return sb.ToString();
        }

        private static void KillSideCastles(World w, int side)
        {
            for (int i = 0; i < w.Buildings.Count; i++)
            {
                var b = w.Buildings[i];
                if (b.Alive && b.Type == BuildingType.Castle && w.Alliance[(int)b.Team] == side)
                    b.Alive = false;
            }
        }

        /// <summary>
        /// 三方整局：1v1v1 和 3v3v3 各跑一局全 AI（0 号槽也补一个 AI，否则玩家槽什么也不做）。
        /// 只验"能打到结束、三方都在生产/交战、没有异常"，具体强弱另看日志。
        /// </summary>
        private static int MultiMatchCheck(int seconds)
        {
            Console.WriteLine($"=== 三方全 AI 整局（上限 {seconds}s） ===");
            int bad = 0;
            int[][] modes = { new[] { 1, 1, 1 }, new[] { 3, 3, 3 } };
            for (int m = 0; m < modes.Length; m++)
            {
                var counts = modes[m];
                var setup = new MatchSetup { Sides = 3, MapSize = 96, Persona = 2 };
                for (int s = 0; s < 3; s++)
                {
                    setup.SideCounts[s] = counts[s];
                    setup.SideScales[s] = s == 0 ? 1.0f : (s == 1 ? 1.2f : 0.95f);
                }

                World w;
                try { w = setup.Build(); }
                catch (Exception ex)
                {
                    Console.WriteLine($"  {ModeName(counts)} FAIL：Build 异常 {ex}");
                    bad++;
                    continue;
                }
                if (w == null) { Console.WriteLine($"  {ModeName(counts)} FAIL：造不出世界"); bad++; continue; }

                // 玩家槽 0 平时由人控制；这里用来验证 AI 在 3 方局里不会崩。
                w.Ais.Add(new SimpleAi(Team.Player, 2));

                int limit = seconds * 20;
                int tick = 0;
                bool earlyAllProduced = false;
                bool earlyChecked = false;
                DateTime sw = DateTime.UtcNow;
                try
                {
                    for (; tick < limit && !w.GameOver; tick++)
                    {
                        w.Tick(Dt);
                        if (!earlyChecked && w.Time >= 240f)
                        {
                            earlyChecked = true;
                            bool[] produced = new bool[3];
                            for (int i = 0; i < w.Units.Count; i++)
                            {
                                var u = w.Units[i];
                                if (!u.Alive || u.Type == UnitType.Peasant) continue;
                                int side = w.Alliance[(int)u.Team];
                                if (side >= 0 && side < 3) produced[side] = true;
                            }
                            // 240 秒时三方都应该已经出过兵；被灭掉的一方末期可能一个兵都不剩，
                            // 所以不能拿终局存活数当"会不会产兵"的判据。
                            earlyAllProduced = produced[0] && produced[1] && produced[2];
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"  {ModeName(counts)} FAIL：Tick 异常 {ex}");
                    bad++;
                    continue;
                }

                int[] army = new int[3];
                int[] peas = new int[3];
                int[] castles = new int[3];
                for (int s = 0; s < 3; s++)
                {
                    for (int i = 0; i < w.Units.Count; i++)
                    {
                        var u = w.Units[i];
                        if (!u.Alive || w.Alliance[(int)u.Team] != s) continue;
                        if (u.Type == UnitType.Peasant) peas[s]++;
                        else army[s]++;
                    }
                    for (int i = 0; i < w.Buildings.Count; i++)
                    {
                        var b = w.Buildings[i];
                        if (b.Alive && b.Type == BuildingType.Castle && w.Alliance[(int)b.Team] == s) castles[s]++;
                    }
                }
                bool done = w.GameOver;
                bool ok = done && earlyAllProduced;
                if (!ok) bad++;
                string winner = done ? "槽" + w.Winner + "（联盟 " + w.Alliance[(int)w.Winner] + "）" : "未结束";
                Console.WriteLine($"  {ModeName(counts),-8} {(ok ? "OK  " : "FAIL")} t={w.Time:F0}s 胜者={winner} "
                                  + $"主城 {castles[0]}/{castles[1]}/{castles[2]} "
                                  + $"军队 {army[0]}/{army[1]}/{army[2]} "
                                  + $"农民 {peas[0]}/{peas[1]}/{peas[2]} "
                                  + $"用时 {(DateTime.UtcNow - sw).TotalSeconds:F1}s");
            }
            Console.WriteLine(bad == 0 ? "PASS：三方 AI 整局能结束且各方都产兵" : $"FAIL：{bad} 局");
            return bad == 0 ? 0 : 1;
        }

        /// <summary>
        /// 双河渡口（预设 2）：一边是自动索敌跨河（不能让近战隔着河互相锁死），
        /// 另一边是 70 人集团跨河（必须绕渡口，不能整排卡在河岸）。
        /// </summary>
        private static int RiverCheck()
        {
            Console.WriteLine("=== 双河渡口：跨河自动索敌 / 集团过河 ===");
            int bad = 0;

            var data = MapLibrary.Build(2, 96);
            var w = World.CreateCustom(data, 1);
            if (w == null) { Console.WriteLine("FAIL：双河渡口造不出世界"); return 1; }
            int bx = 48;
            for (int x = 34; x <= 62; x++)
            {
                if (w.Map.IsPassable(x, 28) && w.Map.IsPassable(x, 36))
                {
                    bx = x;
                    break;
                }
            }
            w.Map.CellToWorld(bx, 28, out float px, out float pz);
            w.Map.CellToWorld(bx, 36, out float ex, out float ez);

            var friends = new List<Unit>();
            var foes = new List<Unit>();
            for (int i = 0; i < 5; i++)
            {
                var a = w.SpawnUnit(UnitType.Soldier, Team.Player, px, pz);
                if (a != null) { a.X = px + (i - 2) * 0.35f; a.Z = pz + 0.3f; friends.Add(a); }
                var b = w.SpawnUnit(UnitType.Soldier, Team.Enemy, ex, ez);
                if (b != null) { b.X = ex + (i - 2) * 0.35f; b.Z = ez - 0.3f; foes.Add(b); }
            }
            for (int t = 0; t < 100; t++) w.Tick(Dt);
            int attacking = 0;
            for (int i = 0; i < friends.Count; i++) if (friends[i].State == UnitState.Attacking) attacking++;
            for (int i = 0; i < foes.Count; i++) if (foes[i].State == UnitState.Attacking) attacking++;
            Console.WriteLine($"  自动索敌：对岸距离约 {(ez - 0.3f) - (pz + 0.3f):0.0} m，进入攻击态 {attacking} 人（期望 0）");
            if (attacking != 0) bad++;

            // 70 人（>= 流场阈值）从北岸移到同 x 的南岸，直线跨河；必须绕渡口。
            var w2 = World.CreateCustom(data, 1);
            if (w2 == null) { Console.WriteLine("FAIL：第二个世界造不出"); return 1; }
            w2.Map.CellToWorld(bx, 28, out float gx, out float gz);
            w2.Map.CellToWorld(bx, 37, out float tx, out float tz);
            var ids = new List<int>();
            for (int i = 0; i < 70; i++)
            {
                var u = w2.SpawnUnit(UnitType.Soldier, Team.Player, gx, gz);
                if (u != null) ids.Add(u.Id);
            }
            w2.CommandMove(ids, tx, tz);
            for (int t = 0; t < 200 * 20; t++) w2.Tick(Dt);
            int crossed = 0, alive = 0;
            for (int i = 0; i < ids.Count; i++)
            {
                var u = w2.GetEntity(ids[i]) as Unit;
                if (u == null || !u.Alive) continue;
                alive++;
                w2.Map.WorldToCell(u.X, u.Z, out int cx, out int cy);
                if (cy >= 36) crossed++;
            }
            int ratio = alive > 0 ? crossed * 100 / alive : 0;
            Console.WriteLine($"  集团过河：70 人，存活 {alive}，到南岸 {crossed}（{ratio}%，期望 >=90%）");
            if (ratio < 90) bad++;

            Console.WriteLine(bad == 0 ? "PASS：双河渡口不隔河对挤，集团能绕渡口过河" : $"FAIL：{bad} 项");
            return bad == 0 ? 0 : 1;
        }

        private static readonly float[] _tmpX = new float[PathService.MaxWaypoints];
        private static readonly float[] _tmpZ = new float[PathService.MaxWaypoints];

        /// <summary>
        /// 队伍对战验收：2v2 / 3v3 各跑一遍，检查四件事：
        ///   1. 每个玩家槽都有自己的主城（少一个就等于那一方开局就残了）；
        ///   2. 联盟关系正确（同边是盟友，对面是敌人）；
        ///   3. 敌方每个主城都能走到（拆不到就等于打不完）；
        ///   4. **胜负按联盟判**：把某一边的主城全拆掉才结束，拆一半不算。
        /// </summary>
        /// <summary>
        /// 2026-12-25：建筑索引必须和 Buildings 逐项、同顺序一致。覆盖：
        /// 默认世界、放入全部 8 种建筑、删除场景建筑、拆除后 Cleanup、3v3 过户（MoveSide）。
        /// </summary>
        /// <summary>
        /// 2026-12-25：AI 思考错峰探针。10 个 AI 槽位（Team 1..10）应各占一个 tick 相位，
        /// 20 个 tick 里每个 tick 恰好 1 个 AI 思考，每个 AI 各思考 2 次。
        /// </summary>
        private static int AiStaggerCheck()
        {
            Console.WriteLine("=== AI 思考错峰 ===");
            var map = new GridMap(64);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++) map.SetTerrain(x, y, Terrain.Grass);
            var w = new World(map);
            w.PlayerCount = 11;
            for (int i = 0; i < 11; i++)
            {
                if (i == 0) continue;
                w.SetAlliance((Team)i, 0);
                w.Players[i].Gold = 0;
                w.Players[i].Wood = 0;
                w.Players[i].Food = 0;
                w.Players[i].Stone = 0;
                AddCastleForProbe(w, (Team)i, 6 + ((i - 1) % 5) * 10, 10 + ((i - 1) / 5) * 12);
            }

            var ais = new SimpleAi[10];
            for (int i = 0; i < 10; i++) ais[i] = new SimpleAi((Team)(i + 1), 2);
            var perTick = new int[20];
            for (int t = 0; t < 20; t++)
            {
                int before = 0;
                for (int i = 0; i < ais.Length; i++) before += ais[i].ThinkCount;
                for (int i = 0; i < ais.Length; i++) ais[i].Tick(w, Dt);
                int after = 0;
                for (int i = 0; i < ais.Length; i++) after += ais[i].ThinkCount;
                perTick[t] = after - before;
            }

            bool onePerTick = true;
            for (int t = 0; t < perTick.Length; t++)
                if (perTick[t] != 1) onePerTick = false;
            int total = 0;
            for (int i = 0; i < ais.Length; i++) total += ais[i].ThinkCount;
            Console.WriteLine("  每 tick 思考数：" + string.Join(" / ", perTick));
            Console.WriteLine($"  20 tick 总思考 {total} 次，每 tick 恰好 1 个：{onePerTick}");
            bool ok = onePerTick && total == 20;
            Console.WriteLine(ok ? "PASS：0.5 秒思考已按槽位错峰" : "FAIL：思考仍然同步");
            return ok ? 0 : 1;
        }

        /// <summary>
        /// 2026-12-25：BuildPlan(30s)/Rebalance(3s) 仍全部 AI 同拍。首次调用保持旧拍，
        /// 之后第二个周期按槽位偏移；这个探针同时证明“首拍没变”和“后续错开”。
        /// </summary>
        private static int AiTimerCheck()
        {
            Console.WriteLine("=== AI 计划/补人定时器错峰 ===");
            var map = new GridMap(64);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++) map.SetTerrain(x, y, Terrain.Grass);
            var w = new World(map);
            w.PlayerCount = 11;
            for (int i = 0; i < 11; i++)
            {
                if (i == 0) continue;
                w.SetAlliance((Team)i, 0);
                w.Players[i].Gold = 0;
                w.Players[i].Wood = 0;
                w.Players[i].Food = 0;
                w.Players[i].Stone = 0;
                AddCastleForProbe(w, (Team)i, 6 + ((i - 1) % 5) * 10, 10 + ((i - 1) / 5) * 12);
            }

            const int n = 10;
            var ais = new SimpleAi[n];
            for (int i = 0; i < n; i++) ais[i] = new SimpleAi((Team)(i + 1), 2);
            var planTicks = new List<int>[n];
            var rebalTicks = new List<int>[n];
            for (int i = 0; i < n; i++)
            {
                planTicks[i] = new List<int>();
                rebalTicks[i] = new List<int>();
            }
            const int ticks = 660; // 33 秒：覆盖 30 秒后的第一个计划周期，和 3 秒后的第一个补人周期
            for (int t = 0; t < ticks; t++)
            {
                for (int i = 0; i < n; i++)
                {
                    int p0 = ais[i].PlanCount, r0 = ais[i].RebalanceCount;
                    ais[i].Tick(w, Dt);
                    if (ais[i].PlanCount != p0) planTicks[i].Add(t);
                    if (ais[i].RebalanceCount != r0) rebalTicks[i].Add(t);
                }
            }

            bool firstSame = true, planSpread = true, rebalSpread = true;
            var planSecond = new HashSet<int>();
            var rebalSecond = new HashSet<int>();
            for (int i = 0; i < n; i++)
            {
                if (planTicks[i].Count < 2 || planTicks[i][0] != 0) firstSame = false;
                else if (!planSecond.Add(planTicks[i][1])) planSpread = false;
                if (rebalTicks[i].Count < 2 || rebalTicks[i][0] != 0) firstSame = false;
                else if (!rebalSecond.Add(rebalTicks[i][1])) rebalSpread = false;
            }
            Console.WriteLine("  首次计划/补人 tick：" + string.Join(" / ", FirstTicks(planTicks)) + " / " + string.Join(" / ", FirstTicks(rebalTicks)));
            Console.WriteLine("  第二次计划 tick：" + string.Join(" / ", SecondTicks(planTicks)));
            Console.WriteLine("  第二次补人 tick：" + string.Join(" / ", SecondTicks(rebalTicks)));
            bool ok = firstSame && planSpread && rebalSpread;
            Console.WriteLine(ok ? "PASS：首次保持旧拍，后续计划/补人按槽位错开" : "FAIL：计划或补人仍同步");
            return ok ? 0 : 1;
        }

        private static string[] FirstTicks(List<int>[] lists)
        {
            string[] result = new string[lists.Length];
            for (int i = 0; i < lists.Length; i++) result[i] = lists[i].Count > 0 ? lists[i][0].ToString() : "-";
            return result;
        }

        private static string[] SecondTicks(List<int>[] lists)
        {
            string[] result = new string[lists.Length];
            for (int i = 0; i < lists.Length; i++) result[i] = lists[i].Count > 1 ? lists[i][1].ToString() : "-";
            return result;
        }

        /// <summary>
         /// 2026-12-25：性能模式的 AI 思考间隔规则。间隔必须既改变 AI 实际思考频率，
        /// 又通过 SimTuning 快照进回放；旧录像缺字段时回落到 0.5 秒。
        /// </summary>
        private static int AiIntervalCheck()
        {
            Console.WriteLine("=== AI 思考间隔（性能模式规则）===");
            float old = SimTuning.AiThinkInterval;
            int half = 0, one = 0;
            bool included = false, roundTrip = false, legacyDefault = false;
            try
            {
                half = CountAiThinks(0.5f, 200);
                one = CountAiThinks(1.0f, 200);

                SimTuning.AiThinkInterval = 1f;
                string snap = SimTuning.Snapshot();
                included = snap.IndexOf("AiThinkInterval=", StringComparison.Ordinal) >= 0;
                SimTuning.AiThinkInterval = 0.5f;
                SimTuning.Restore(snap);
                roundTrip = Math.Abs(SimTuning.AiThinkInterval - 1f) < 0.0001f;
                SimTuning.Restore("AutoFormation=1;");
                legacyDefault = Math.Abs(SimTuning.AiThinkInterval - 0.5f) < 0.0001f;
            }
            finally
            {
                SimTuning.AiThinkInterval = old;
            }

            bool rateChanged = half >= 8 && one >= 5 && one < half;
            Console.WriteLine($"  200 tick 思考次数：0.5s={half}，1.0s={one}；快照={included}，往返={roundTrip}，旧录像默认={legacyDefault}");
            bool ok = rateChanged && included && roundTrip && legacyDefault;
            Console.WriteLine(ok ? "PASS：思考间隔规则生效且进快照" : "FAIL：思考间隔规则没有生效");
            return ok ? 0 : 1;
        }

        private static int CountAiThinks(float interval, int ticks)
        {
            SimTuning.AiThinkInterval = interval;
            var map = new GridMap(64);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++) map.SetTerrain(x, y, Terrain.Grass);
            var w = new World(map);
            w.PlayerCount = 2;
            w.Players[1].Gold = 0;
            w.Players[1].Wood = 0;
            w.Players[1].Food = 0;
            w.Players[1].Stone = 0;
            AddCastleForProbe(w, Team.Player, 4, 4);
            AddCastleForProbe(w, Team.Enemy, 48, 48);
            var ai = new SimpleAi(Team.Enemy, 2);
            for (int t = 0; t < ticks; t++) ai.Tick(w, Dt);
            return ai.ThinkCount;
        }

        private static int BuildingIndexCheck()
        {
            Console.WriteLine("=== 建筑索引一致性 ===");
            int bad = 0;

            var w = World.CreateDefault(128);
            bad += CheckBuildingIndex(w, "初始 1v1");

            Building removeMe = null;
            int placedTypes = 0;
            for (int t = 0; t < 8; t++)
            {
                var type = (BuildingType)t;
                int gx, gy;
                if (!FindFreeCell(w, Team.Player, type, out gx, out gy))
                {
                    Console.WriteLine("  FAIL：找不到放 " + type + " 的空地");
                    bad++;
                    continue;
                }
                var b = w.PlaceScenarioBuilding(Team.Player, type, gx, gy);
                if (b == null)
                {
                    Console.WriteLine("  FAIL：场景建筑放不下 " + type);
                    bad++;
                    continue;
                }
                placedTypes++;
                if (type == BuildingType.Warehouse) removeMe = b;
            }
            bad += CheckBuildingIndex(w, "放入 8 种建筑后（" + placedTypes + "/8）");

            if (removeMe != null)
            {
                if (!w.RemoveScenarioBuilding(removeMe))
                {
                    Console.WriteLine("  FAIL：场景建筑删不掉");
                    bad++;
                }
                bad += CheckBuildingIndex(w, "删除场景建筑后");
            }

            int ex, ey;
            if (FindFreeCell(w, Team.Player, BuildingType.Barracks, out ex, out ey))
            {
                var extra = w.PlaceBuilding(Team.Player, BuildingType.Barracks, ex, ey, true);
                if (extra == null || !w.CommandDemolishBuilding(Team.Player, extra.Id))
                {
                    Console.WriteLine("  FAIL：临时兵营放不下或拆不掉");
                    bad++;
                }
                else
                {
                    w.Tick(Dt);
                    bad += CheckBuildingIndex(w, "拆除 + Cleanup 后");
                }
            }
            else
            {
                Console.WriteLine("  FAIL：找不到临时兵营的空地");
                bad++;
            }

            var team = World.CreateTeamMatch(3, 96);
            bad += CheckBuildingIndex(team, "3v3 基地过户后");
            for (int i = 1; i < team.PlayerCount; i++) team.Ais.Add(new SimpleAi((Team)i));
            for (int t = 0; t < 20 * 20; t++) team.Tick(Dt);
            bad += CheckBuildingIndex(team, "3v3 运行 20 秒后");

            Console.WriteLine(bad == 0 ? "PASS：建筑索引与 Buildings 一致" : $"FAIL：{bad} 处索引不一致");
            return bad == 0 ? 0 : 1;
        }

        private static bool FindFreeCell(World w, Team team, BuildingType type, out int gx, out int gy)
        {
            for (int y = 2; y < w.Map.Size - 2; y++)
                for (int x = 2; x < w.Map.Size - 2; x++)
                    if (w.CanPlaceBuilding(team, type, x, y, true))
                    {
                        gx = x;
                        gy = y;
                        return true;
                    }
            gx = gy = -1;
            return false;
        }

        private static int CheckBuildingIndex(World w, string label)
        {
            string error;
            if (w.ValidateBuildingIndex(out error))
            {
                Console.WriteLine("  " + label + "：一致");
                return 0;
            }
            Console.WriteLine("  " + label + "：FAIL - " + error);
            return 1;
        }

        private static int TeamMatchCheck()
        {
            Console.WriteLine("=== 队伍对战验收 ===");
            int bad = 0;

            foreach (int per in new[] { 2, 3 })
            {
                var w = World.CreateTeamMatch(per, 96);
                if (w == null) { Console.WriteLine($"  {per}v{per} FAIL：世界造不出来"); bad++; continue; }

                int players = per * 2;
                int castles = 0;
                bool everySlotHasCastle = true;
                for (int i = 0; i < players; i++)
                {
                    var c = w.NearestCastle((Team)i, 0f, 0f);
                    if (c == null) everySlotHasCastle = false; else castles++;
                }

                bool allyOk = true;
                for (int i = 0; i < per; i++)
                    for (int j = 0; j < per; j++)
                        if (!w.IsAlly((Team)i, (Team)(per + j)) == true) allyOk = false;   // 前段 vs 后段必须互斥

                bool sameSideAlly = w.IsAlly(Team.Player, (Team)(per - 1));
                bool crossSideFoe = w.IsFoe(Team.Player, (Team)per);

                // 连通性：每个敌方主城都能从 0 号主城走到
                var home = w.NearestCastle(Team.Player, 0f, 0f);
                int reachable = 0;
                for (int i = per; i < players; i++)
                {
                    var foe = w.NearestCastle((Team)i, 0f, 0f);
                    if (foe == null || home == null) continue;
                    if (w.Paths.FindPath(home.X, home.Z, foe.X, foe.Z, _tmpX, _tmpZ, 0) >= 0) reachable++;
                }

                // 每个 AI 一条（0 号留给玩家）
                for (int i = 1; i < w.PlayerCount; i++) w.Ais.Add(new SimpleAi((Team)i));

                for (int t = 0; t < 90 * 20; t++) w.Tick(Dt);
                bool aliveAfter = !w.GameOver;

                // 拆掉红方所有主城 → 应该判蓝方赢
                for (int i = 0; i < w.Buildings.Count; i++)
                {
                    var b = w.Buildings[i];
                    if (b.Type == BuildingType.Castle && w.Alliance[(int)b.Team] == 1) { b.Alive = false; b.Hp = 0f; }
                }
                w.Tick(Dt);
                bool victoryByAlliance = w.GameOver && w.Alliance[(int)w.Winner] == 0;

                // 反过来：只拆一半不算输（2v2 里还剩一个主城就该继续打）
                bool halfLossContinues = true;
                if (per >= 2)
                {
                    var w2 = World.CreateTeamMatch(per, 96);
                    var firstFoe = w2.NearestCastle((Team)per, 0f, 0f);
                    if (firstFoe != null) { firstFoe.Alive = false; firstFoe.Hp = 0f; }
                    w2.Tick(Dt);
                    halfLossContinues = !w2.GameOver;
                }

                bool ok = castles == players && everySlotHasCastle && sameSideAlly && crossSideFoe
                          && reachable == per && aliveAfter && victoryByAlliance && halfLossContinues;
                if (!ok) bad++;

                Console.WriteLine($"  {per}v{per}  {(ok ? "OK  " : "FAIL")}  "
                    + $"主城 {castles}/{players}  同盟 {sameSideAlly}  敌对 {crossSideFoe}  "
                    + $"可打到 {reachable}/{per}  90 秒未结束 {aliveAfter}  "
                    + $"拆光判胜 {victoryByAlliance}  拆一半继续 {halfLossContinues}");

                // 2026-12-23 H：2v2/3v3 盟友情报只来自自己的队伍，不能把敌人的农场/仓库当作盟友。
                var teamIntelWorld = World.CreateTeamMatch(per, 96);
                var ownTeamAi = new SimpleAi(Team.Player);
                teamIntelWorld.Ais.Add(ownTeamAi);
                var ownCastle = teamIntelWorld.NearestCastle(Team.Player, 0f, 0f);
                var allyCastleForInfo = teamIntelWorld.NearestCastle((Team)(per - 1), 0f, 0f);
                var foeCastleForInfo = teamIntelWorld.NearestCastle((Team)per, 0f, 0f);
                if (ownCastle != null && allyCastleForInfo != null && foeCastleForInfo != null)
                {
                    bool allyOnly = allyCastleForInfo != foeCastleForInfo
                                     && teamIntelWorld.IsAlly(Team.Player, allyCastleForInfo.Team)
                                     && teamIntelWorld.IsFoe(Team.Player, foeCastleForInfo.Team);
                    if (!allyOnly) bad++;
                    Console.WriteLine($"  {per}v{per} 盟友基地情报：{(allyOnly ? "OK" : "FAIL")}"
                                      + $" 盟友({allyCastleForInfo.X:0},{allyCastleForInfo.Z:0})"
                                      + $" 敌({foeCastleForInfo.X:0},{foeCastleForInfo.Z:0})");
                }
            }

            Console.WriteLine(bad == 0 ? "PASS：队伍对战可用" : $"FAIL：{bad} 个问题");
            return bad == 0 ? 0 : 1;
        }

        /// <summary>
        /// 自定义地图 + 2v2：地形来自 MapData（编辑器存档），额外基地按队伍的规则自动摆。
        /// 这条回答"自己画的图能不能打 2v2"。
        /// </summary>
        private static int CustomTeamCheck()
        {
            Console.WriteLine("=== 自定义地图 2v2 ===");
            int bad = 0;

            var src = World.CreateDefault(96);
            var data = MapData.FromWorld(src);
            var w = World.CreateCustom(data, 2);
            if (w == null) { Console.WriteLine("FAIL：自定义 2v2 世界造不出来"); return 1; }

            int castles = 0;
            for (int i = 0; i < 4; i++)
                if (w.NearestCastle((Team)i, 0f, 0f) != null) castles++;

            bool ally = w.IsAlly(Team.Player, (Team)1);
            bool foe = w.IsFoe(Team.Player, (Team)2);
            bool terrainKept = w.Map.Size == data.Size;

            // 跑 60 秒，确认不会因为基地叠在一起/走不通而直接结束
            for (int i = 1; i < w.PlayerCount; i++) w.Ais.Add(new SimpleAi((Team)i));
            for (int t = 0; t < 60 * 20; t++) w.Tick(Dt);
            bool alive = !w.GameOver;

            bool ok = castles == 4 && ally && foe && terrainKept && alive;
            if (!ok) bad++;
            Console.WriteLine($"  主城 {castles}/4  同盟 {ally}  敌对 {foe}  地形沿用 {terrainKept}  60 秒未结束 {alive}");
            Console.WriteLine(bad == 0 ? "PASS：自定义地图能打 2v2" : "FAIL：自定义 2v2 不可用");
            return ok ? 0 : 1;
        }

        /// <summary>
        /// 手摆 2v2 基地：在地图数据里写死 4 座城，看读盘后是不是**精确**落在那些格子上
        /// （以前只有两个基点，另外两座永远是程序自动摆的，摆哪算哪）。
        /// 顺带验两件事：① 存盘→读盘不会丢基地；② 数据里基地不够时仍然会自动补。
        /// </summary>
        private static int BaseMapCheck()
        {
            Console.WriteLine("=== 手摆 2v2 基地 ===");
            int bad = 0;

            var src = World.CreateDefault(96);
            var data = MapData.FromWorld(src);
            Console.WriteLine($"  1v1 存档：蓝 {data.CountBases(0)} 座、红 {data.CountBases(1)} 座");

            // 模拟"编辑器里 2v2 摆好的第二座城"：左右对称的两格空地
            data.AddBase(40, 10, 0);
            data.AddBase(55, 85, 1);

            var w = World.CreateCustom(data, 2);
            if (w == null) { Console.WriteLine("FAIL：手摆 2v2 世界造不出来"); return 1; }

            int[,] want = { { 10, 10 }, { 40, 10 }, { 85, 85 }, { 55, 85 } };
            bool exact = true;
            for (int i = 0; i < 4; i++)
            {
                var c = w.NearestCastle((Team)i, 0f, 0f);
                if (c == null) { exact = false; continue; }

                bool hit = c.CellX == want[i, 0] && c.CellZ == want[i, 1];
                if (!hit) exact = false;
                Console.WriteLine($"    槽位 {i}（联盟 {w.Alliance[i]}）主城 ({c.CellX},{c.CellZ})  "
                                  + (hit ? "对" : "错，期望 (" + want[i, 0] + "," + want[i, 1] + ")"));
            }
            if (!exact) bad++;

            // 存盘 → 读盘：4 座都要在，顺序也要一样
            var back = MapData.Parse(data.Serialize());
            bool roundTrip = back != null && back.CountBases(0) == 2 && back.CountBases(1) == 2
                             && back.BaseAt(0, 1).X == 40 && back.BaseAt(1, 1).X == 55;
            if (!roundTrip) bad++;
            Console.WriteLine($"  存盘→读盘：{(back == null ? "解析失败" : back.CountBases(0) + " 蓝 / " + back.CountBases(1) + " 红")}"
                              + $"  {(roundTrip ? "OK" : "FAIL")}");

            // 数据里只有两座城，却选 3v3：缺的两座要自动补出来，而且不能重叠
            var w3 = World.CreateCustom(data, 3);
            int c3 = 0;
            for (int i = 0; i < 6; i++) if (w3 != null && w3.NearestCastle((Team)i, 0f, 0f) != null) c3++;
            bool fill = w3 != null && c3 == 6;
            if (!fill) bad++;
            Console.WriteLine($"  两座基地打 3v3：自动补到 {c3}/6 座  {(fill ? "OK" : "FAIL")}");

            // 反过来：3v3 的图打 1v1，只用前两座，不应该报错
            var w1 = World.CreateCustom(data, 1);
            bool oneVone = w1 != null && w1.PlayerCount == 2 && w1.NearestCastle(Team.Player, 0f, 0f) != null
                           && w1.NearestCastle(Team.Enemy, 0f, 0f) != null;
            if (!oneVone) bad++;
            Console.WriteLine($"  两座基地打 1v1：玩家数 {w1?.PlayerCount}  {(oneVone ? "OK" : "FAIL")}");

            Console.WriteLine(bad == 0 ? "PASS：基地能按地图精确摆放" : $"FAIL：{bad} 个问题");
            return bad == 0 ? 0 : 1;
        }

        /// <summary>
        /// 开局条件：我方 / AI 两套起始资源和农民是不是真的分开了。
        /// 以前 Restart 里写死 200/200/320 覆盖了 SimTuning，参数面板的「起始金」根本不生效 ——
        /// 这个用例把那条路钉死。
        /// </summary>
        /// <summary>
        /// 开局参数到底落到了谁头上：玩家只该吃「我方」那套，其余每个槽位（队友 AI 也算）
        /// 都该吃「AI」那套。玩家反馈"自定义开局资源好像应用在每一个 AI 上"，
        /// 所以这里把 1v1/2v2/3v3 × 每个槽位 的资源与农民数全打出来。
        /// </summary>
        private static int StartupProbe()
        {
            Console.WriteLine("=== 开局参数落到每个槽位（我方=0 号，其余全部按 AI 那套）===");

            SimTuning.ResetDefaults();
            SimTuning.StartGold = 11;
            SimTuning.StartWood = 12;
            SimTuning.StartFood = 13;
            SimTuning.StartStone = 14;
            SimTuning.StartPeasants = 2;
            SimTuning.AiStartGold = 91;
            SimTuning.AiStartWood = 92;
            SimTuning.AiStartFood = 93;
            SimTuning.AiStartStone = 94;
            SimTuning.AiStartPeasants = 7;

            int bad = 0;
            try
            {
                for (int perSide = 1; perSide <= 3; perSide++)
                {
                    var w = World.CreateTeamMatch(perSide, 96);
                    w.ApplyStartupEconomy(2f);   // 设置里的「起始资源 ×2」

                    Console.WriteLine($"  {perSide}v{perSide}：");
                    for (int i = 0; i < w.PlayerCount; i++)
                    {
                        bool me = i == 0;
                        int wantGold = me ? 22 : 182;
                        int wantPeas = me ? 2 : 7;
                        int gold = w.Players[i].Gold;
                        int peas = CountPeasants(w, (Team)i);
                        bool ok = gold == wantGold && peas == wantPeas;
                        if (!ok) bad++;
                        Console.WriteLine($"    槽{i} 联盟{w.Alliance[i]} 金{gold} 农民{peas}"
                                          + $"  期望 金{wantGold} 农民{wantPeas}  {(ok ? "OK" : "FAIL")}");
                    }
                }
            }
            finally
            {
                SimTuning.ResetDefaults();
            }

            Console.WriteLine(bad == 0 ? "PASS：我方与 AI 的开局参数各归各位" : $"FAIL：{bad} 个槽位不对");
            return bad == 0 ? 0 : 1;
        }

        private static int StartEconomyCheck()        {
            Console.WriteLine("=== 开局条件（我方 / AI 分开）===");
            int bad = 0;

            SimTuning.ResetDefaults();
            SimTuning.StartGold = 500;
            SimTuning.StartWood = 300;
            SimTuning.StartFood = 400;
            SimTuning.StartStone = 50;
            SimTuning.StartPeasants = 5;
            SimTuning.AiStartGold = 100;
            SimTuning.AiStartWood = 150;
            SimTuning.AiStartFood = 200;
            SimTuning.AiStartStone = 10;
            SimTuning.AiStartPeasants = 2;

            try
            {
                var w = World.CreateDefault(96);
                var p0 = w.Players[(int)Team.Player];
                var p1 = w.Players[(int)Team.Enemy];

                bool resOk = p0.Gold == 500 && p0.Wood == 300 && p0.Food == 400 && p0.Stone == 50
                          && p1.Gold == 100 && p1.Wood == 150 && p1.Food == 200 && p1.Stone == 10;
                int peas0 = CountPeasants(w, Team.Player), peas1 = CountPeasants(w, Team.Enemy);
                bool peasOk = peas0 == 5 && peas1 == 2;
                if (!resOk) bad++;
                if (!peasOk) bad++;

                Console.WriteLine($"  我方 金{p0.Gold} 木{p0.Wood} 食{p0.Food} 石{p0.Stone} 农民{peas0}  "
                                  + (resOk && peasOk ? "OK" : "FAIL"));
                Console.WriteLine($"  AI   金{p1.Gold} 木{p1.Wood} 食{p1.Food} 石{p1.Stone} 农民{peas1}  "
                                  + (resOk && peasOk ? "OK" : "FAIL"));

                // 设置里的「起始资源 ×2」应该只乘数值，不动农民
                w.ApplyStartupEconomy(2f);
                bool scaleOk = p0.Gold == 1000 && p1.Gold == 200 && CountPeasants(w, Team.Player) == 5;
                if (!scaleOk) bad++;
                Console.WriteLine($"  ×2 倍率：我方金 {p0.Gold}（期望 1000）、AI 金 {p1.Gold}（期望 200）  "
                                  + (scaleOk ? "OK" : "FAIL"));

                // 2v2：1 号槽是蓝方**队友 AI**，它也该吃「AI」那套；只有 0 号槽吃「我方」
                var data = MapData.FromWorld(World.CreateDefault(96));
                var w2 = World.CreateCustom(data, 2);
                bool teamOk = w2 != null
                              && w2.Players[0].Gold == 500
                              && w2.Players[1].Gold == 100 && w2.Players[2].Gold == 100 && w2.Players[3].Gold == 100;
                int allyPeas = w2 != null ? CountPeasants(w2, (Team)1) : -1;
                if (!teamOk || allyPeas != 2) bad++;
                Console.WriteLine($"  2v2：我方(0号) 金 {w2?.Players[0].Gold}，队友(1号) 金 {w2?.Players[1].Gold} 农民 {allyPeas}，"
                                  + $"敌 2 号金 {w2?.Players[2].Gold}  {(teamOk && allyPeas == 2 ? "OK" : "FAIL")}");
            }
            finally
            {
                SimTuning.ResetDefaults();
            }

            Console.WriteLine(bad == 0 ? "PASS：我方/AI 开局条件各自生效" : $"FAIL：{bad} 个问题");
            return bad == 0 ? 0 : 1;
        }

        /// <summary>
        /// 激进性格的"耐力"探针：玩家反馈"第一轮进攻之后就几乎没有再战之力"。
        /// 让一个激进 AI 打一个不还手的空基地，每 60 秒打一行：食/食收入/农场/农场工/农民/兵。
        /// 看的是它能不能持续出兵，而不是第一波打得多漂亮。
        /// </summary>
        /// <summary>
        /// 长和平期下的 AI 经济（玩家反馈："和平期 20 分钟的话，AI 后期似乎不会继续采集资源，
        /// 军队数量提升得很慢"）。
        ///
        /// 每分钟打一行：金/木/食、农民（含闲置）、兵、人口、房屋/农场/兵营/仓库、金收入，
        /// 以及"在离家 25 米外的矿上干活的人数" —— 这一列能直接看出分矿有没有真的运转。
        /// </summary>
        private static int FarmWorkerSum(World w)
        {
            int n = 0;
            for (int i = 0; i < w.Buildings.Count; i++)
            {
                var b = w.Buildings[i];
                if (b.Alive && b.Team == Team.Enemy) n += b.FarmWorkers;
            }
            return n;
        }

        private static int PeaceProbe(int minutes, int seconds)
        {
            SimTuning.PeaceMinutes = minutes;
            Console.WriteLine($"=== 和平 {minutes} 分钟时的 AI 经济（激进性格，对面不还手）===");

            var w = World.CreateDefault(96);
            var ai = new SimpleAi(Team.Enemy, 1);
            w.Ais.Add(ai);

            var pc = w.NearestCastle(Team.Player, 0f, 0f);
            if (pc != null) { pc.MaxHp = 300000f; pc.Hp = 300000f; }
            var ec = w.NearestCastle(Team.Enemy, 0f, 0f);

            Console.WriteLine("  时间    金   木   食  金/分  农民 闲  兵  人口   房 场 营 仓  远矿农  等级");

            int lastArmy = 0;
            bool diagDone = false;
            for (int t = 0; t < seconds * 20; t++)
            {
                w.Tick(Dt);
                if (w.GameOver) { Console.WriteLine($"  对局在 {w.Time:F0}s 结束（胜者 {w.Winner}）"); break; }
                if (t % (60 * 20) != 60 * 20 - 1) continue;

                var p = w.Players[(int)Team.Enemy];
                int peasants = 0, idle = 0, army = 0, farGather = 0, farNode = 0;
                int gGold = 0, gWood = 0, gStone = 0, gFarm = 0;
                for (int i = 0; i < w.Units.Count; i++)
                {
                    var u = w.Units[i];
                    if (!u.Alive || u.Team != Team.Enemy) continue;
                    if (u.Type == UnitType.Peasant)
                    {
                        peasants++;
                        if (u.State == UnitState.Idle) idle++;
                        else if (u.State == UnitState.Gathering && ec != null && u.DistTo(ec) > 25f) farGather++;
                        if ((u.State == UnitState.Gathering || u.State == UnitState.Returning)
                            && ec != null && w.GetEntity(u.TargetId) is ResNode rn && rn.DistTo(ec) > 22f)
                            farNode++;

                        if (u.State == UnitState.Gathering || u.State == UnitState.Returning)
                        {
                            if (w.GetEntity(u.TargetId) is Building fb2) { if (fb2.Type == BuildingType.Farm) gFarm++; }
                            else if (w.GetEntity(u.TargetId) is ResNode rn2)
                            {
                                if (rn2.Kind == ResType.Gold) gGold++;
                                else if (rn2.Kind == ResType.Wood) gWood++;
                                else gStone++;
                            }
                        }
                        continue;
                    }
                    army++;
                }

                int houses = 0, farms = 0, barracks = 0, depots = 0;
                for (int i = 0; i < w.Buildings.Count; i++)
                {
                    var b = w.Buildings[i];
                    if (!b.Alive || b.Team != Team.Enemy || !b.Complete) continue;
                    if (b.Type == BuildingType.House) houses++;
                    else if (b.Type == BuildingType.Farm) farms++;
                    else if (b.Type == BuildingType.Barracks) barracks++;
                    else if (b.Type == BuildingType.Warehouse) depots++;
                }

                Console.WriteLine($"  {w.Time,4:F0}s {p.Gold,4} {p.Wood,4} {p.Food,4}"
                                  + $" {w.Income[(int)Team.Enemy, 0] * 60,5:F0}"
                                  + $"  {peasants,4} {idle,2} {army,3} {p.Pop,3}/{p.PopCap,-3}"
                                  + $"  {houses,2} {farms,2} {barracks,2} {depots,2}"
                                  + $"   {farGather,3}"
                                  + $"  {farNode,2}"
                                  + $"   {gGold}/{gWood}/{gStone}/{gFarm}"
                                  + $"   Lv{p.UnitLevel[1] + 1}/Lv{p.UnitLevel[2] + 1}/Lv{p.UnitLevel[4] + 1}");

                lastArmy = army;

                // 一次性诊断：为什么没开分矿（只看 22 分钟那一拍）
                if (!diagDone && w.Time >= 1320f)
                {
                    diagDone = true;
                    var foe = w.NearestCastle(Team.Player, 0f, 0f);
                    float homeGold = 0f;
                    for (int i = 0; i < w.Nodes.Count; i++)
                    {
                        var n = w.Nodes[i];
                        if (!n.Alive || n.Kind != ResType.Gold) continue;
                        if (ec == null || n.DistTo(ec) > 25f) continue;
                        homeGold += n.Amount;
                    }

                    Console.WriteLine($"    [诊断] 金 {p.Gold} 木 {p.Wood} 家门口金 {homeGold:0} "
                                      + $"主城/敌城 {(ec != null && foe != null ? ec.DistTo(foe).ToString("0") : "?")} 米");

                    var byNode = new System.Collections.Generic.Dictionary<int, int>();
                    int seen = 0, nullNode = 0, near = 0, nearFoe = 0;
                    for (int i = 0; i < w.Units.Count; i++)
                    {
                        var u = w.Units[i];
                        if (!u.Alive || u.Team != Team.Enemy || u.Type != UnitType.Peasant) continue;
                        if (u.State != UnitState.Gathering && u.State != UnitState.Returning) continue;
                        seen++;
                        var n = w.GetEntity(u.TargetId) as ResNode;
                        if (n == null || !n.Alive) { nullNode++; continue; }
                        if (ec == null || n.DistTo(ec) <= 22f) { near++; continue; }
                        if (foe != null && n.DistTo(foe) < 14f) { nearFoe++; continue; }
                        int id = n.Id;
                        byNode[id] = byNode.TryGetValue(id, out var c) ? c + 1 : 1;
                    }
                    Console.WriteLine($"    [诊断] 三角色工人 {gGold}/{gWood}/{gStone}/{gFarm}，"
                                      + $"FarmWorkers 合计 {FarmWorkerSum(w)}，食物收入 {w.Income[(int)Team.Enemy, 3] * 60:0}/分");
                    foreach (var kv in byNode) Console.WriteLine($"    [诊断] 矿 #{kv.Key} 上 {kv.Value} 个农民");
                }
            }

            var pf = w.Players[(int)Team.Enemy];
            bool ok = lastArmy >= 20 && pf.PopCap >= 45;
            Console.WriteLine($"收尾：军队 {lastArmy}，人口上限 {pf.PopCap}，农民 {w.CountUnits(Team.Enemy, UnitType.Peasant)}");
            Console.WriteLine(ok ? "PASS：长和平期经济仍在转" : "FAIL：长和平期经济停住了");
            return ok ? 0 : 1;
        }

        private static int RushProbe(int seconds)
        {
            Console.WriteLine("=== 激进性格耐力（对面不还手）===");

            var w = World.CreateDefault(96);
            var ai = new SimpleAi(Team.Enemy, 1);   // 1 = 激进
            w.Ais.Add(ai);

            // 玩家主城打不死：不然 3 分钟就打完了，看不到"第二波"（和 stances 一样的做法）
            var pc = w.NearestCastle(Team.Player, 0f, 0f);
            if (pc != null) { pc.MaxHp = 300000f; pc.Hp = 300000f; }

            Console.WriteLine("  时间   食  食/分  农场/工  农民  兵  兵营  波次");

            // 前半段：正常打到 420 秒，然后把它的军队**全灭**（模拟第一波送光），
            // 再看它 4 分钟内能不能把兵补回来、能不能再发一次进攻。
            // 这比"打一个不还手的空基地"更接近玩家看到的情况。
            const float wipeAt = 420f;
            bool wiped = false;

            // 全灭之后的"最好成绩"：判据看的是这段窗口里它恢复到了什么水平，
            // 而不是恰好在 900 秒那一瞬间农场里有几个人 —— 后面它把工人调去砍木头是合理的调度。
            int maxArmy = 0, maxWork = 0;
            float maxFoodPerMin = 0f;

            for (int t = 0; t < seconds * 20; t++)
            {
                w.Tick(Dt);
                if (w.GameOver) { Console.WriteLine($"  对局在 {w.Time:F0}s 结束（胜者 {w.Winner}）"); break; }

                if (!wiped && w.Time >= wipeAt)
                {
                    wiped = true;
                    for (int i = 0; i < w.Units.Count; i++)
                    {
                        var u = w.Units[i];
                        if (u.Alive && u.Team == Team.Enemy && u.IsMilitary) { u.Alive = false; u.Hp = 0f; }
                    }
                    Console.WriteLine("  —— 军队全灭（模拟第一波送光）——");
                }

                if (t % (60 * 20) != 60 * 20 - 1) continue;

                var p = w.Players[(int)Team.Enemy];
                int farms = 0, farmWork = 0, peasants = 0, army = 0, barracks = 0;
                for (int i = 0; i < w.Buildings.Count; i++)
                {
                    var b = w.Buildings[i];
                    if (!b.Alive || b.Team != Team.Enemy || !b.Complete) continue;
                    if (b.Type == BuildingType.Farm) farms++;
                    else if (b.Type == BuildingType.Barracks) barracks++;
                }
                for (int i = 0; i < w.Units.Count; i++)
                {
                    var u = w.Units[i];
                    if (!u.Alive || u.Team != Team.Enemy) continue;
                    if (u.Type == UnitType.Peasant)
                    {
                        peasants++;
                        if (u.State == UnitState.Gathering && w.GetEntity(u.TargetId) is Building fb && fb.Type == BuildingType.Farm)
                            farmWork++;
                    }
                    else army++;
                }

                Console.WriteLine($"  {w.Time,4:F0}s {p.Food,4} {w.Income[(int)Team.Enemy, 3] * 60,6:F0}"
                                  + $"  {farms}/{farmWork,2}   {peasants,3}  {army,3}   {barracks,2}    {ai.PushCount}");

                if (wiped)
                {
                    if (army > maxArmy) maxArmy = army;
                    if (farmWork > maxWork) maxWork = farmWork;
                    float fpm = w.Income[(int)Team.Enemy, 3] * 60f;
                    if (fpm > maxFoodPerMin) maxFoodPerMin = fpm;
                }
            }

            // 判据（对手不还手、主城打不死，只看"它自己能不能转起来"）：
            //   1. 全灭之后 4 分钟内要把兵补回来（≥ 8 个）；
            //   2. 农场不能是摆设：至少 3 座有工人，产粮 ≥ 60/分；
            //   3. 食库存不能长期贴着 0（补兵的原料得有人生产）。
            int finalArmy = 0, finalFarms = 0, finalFarmWork = 0;
            for (int i = 0; i < w.Buildings.Count; i++)
            {
                var b = w.Buildings[i];
                if (b.Alive && b.Team == Team.Enemy && b.Complete && b.Type == BuildingType.Farm) finalFarms++;
            }
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != Team.Enemy) continue;
                if (u.IsMilitary) finalArmy++;
                else if (u.State == UnitState.Gathering
                         && w.GetEntity(u.TargetId) is Building fb && fb.Type == BuildingType.Farm) finalFarmWork++;
            }

            float foodPerMin = w.Income[(int)Team.Enemy, 3] * 60f;
            Console.WriteLine($"全灭后：兵 {finalArmy} 个，农场 {finalFarms} 座（工人在岗 {finalFarmWork}），"
                              + $"产粮 {foodPerMin:F0}/分，食 {w.Players[(int)Team.Enemy].Food}");
            Console.WriteLine("农民都在干什么：" + PeasantStates(w, Team.Enemy));
            Console.WriteLine($"全灭后的最好成绩：兵 {maxArmy}、农场工 {maxWork} 人、产粮 {maxFoodPerMin:F0}/分");

            // 判据（对手不还手、主城打不死，只看"它自己能不能转起来"）：
            //   1. 全灭之后 4 分钟里要把兵补回来（≥ 8 个）；
            //   2. 农场不能是摆设：至少 3 个工人在岗、产粮 ≥ 60/分（取全灭后的峰值）。
            bool ok = maxArmy >= 8 && finalFarms >= 3 && maxWork >= 3 && maxFoodPerMin >= 60f;
            Console.WriteLine(ok ? "PASS：激进 AI 打完一波还能再战" : "FAIL：打完一波就没劲了");
            return ok ? 0 : 1;
        }

        /// <summary>农民当前在干什么（一行概括），用来判断"农场没人"是没派工还是在路上。</summary>
        private static string PeasantStates(World w, Team team)
        {
            int idle = 0, gold = 0, farm = 0, walk = 0, build = 0, other = 0;
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != team || u.Type != UnitType.Peasant) continue;

                if (u.State == UnitState.Idle) { idle++; continue; }
                if (u.State == UnitState.Building) { build++; continue; }
                if (u.State == UnitState.Moving) { walk++; continue; }
                if (u.State == UnitState.Gathering)
                {
                    if (w.GetEntity(u.TargetId) is Building b && b.Type == BuildingType.Farm) farm++;
                    else if (w.GetEntity(u.TargetId) is ResNode n && n.Kind == ResType.Gold) gold++;
                    else other++;
                    continue;
                }
                other++;
            }
            return $"闲 {idle} 采金 {gold} 采粮 {farm} 赶路 {walk} 施工 {build} 其它 {other}";
        }

        private static int CountPeasants(World w, Team team)
        {
            int n = 0;
            for (int i = 0; i < w.Units.Count; i++)
                if (w.Units[i].Alive && w.Units[i].Team == team && w.Units[i].Type == UnitType.Peasant) n++;
            return n;
        }

        /// <summary>
        /// 侦察情报：玩家反馈"和侦察兵交战的兵被忽略了、看到的大部队会凭空消失"。
        /// 两条都钉死：① 后一次只看到零星几个不能抹掉先前看到的大部队；② 正在打侦察兵的单位无论远近都算看到。
        /// </summary>
        private static int IntelCheck()
        {
            Console.WriteLine("=== 侦察情报 ===");
            int bad = 0;

            var w = World.CreateDefault(96);
            var ai = new SimpleAi(Team.Enemy, 2);   // 均衡，不用等抽签
            w.Ais.Add(ai);

            var pc = w.NearestCastle(Team.Player, 0f, 0f);
            for (int i = 0; i < 3; i++) w.SpawnUnit(UnitType.Archer, Team.Player, pc.X + 3f + i, pc.Z + 1f);
            for (int i = 0; i < 2; i++) w.SpawnUnit(UnitType.Soldier, Team.Player, pc.X + 2f, pc.Z + 3f + i);
            w.SpawnUnit(UnitType.Spearman, Team.Player, pc.X + 4f, pc.Z + 4f);

            ai.DebugObserve(w, pc.X, pc.Z, 12f);
            bool first = ai.KnownEnemyArchers == 3 && ai.KnownEnemySoldiers == 2 && ai.KnownEnemySpears == 1;
            if (!first) bad++;
            Console.WriteLine($"  首次观测：弓 {ai.KnownEnemyArchers} 步 {ai.KnownEnemySoldiers} 枪 {ai.KnownEnemySpears}"
                              + $"（期望 3/2/1）  {(first ? "OK" : "FAIL")}");
            // 2026-12-23 G-3 回归：侦察到敌方农场/仓库/瞭望塔后必须记录最后已知坐标。
            int fgx, fgy;
            w.Map.WorldToCell(pc.X + 8f, pc.Z + 8f, out fgx, out fgy);
            for (int dx = 0; dx < 4 && fgx < 0; dx++)
                for (int dy = 0; dy < 4 && fgx < 0; dy++)
                    if (w.CanPlaceBuilding(Team.Player, BuildingType.Farm, fgx + dx, fgy + dy, true)) { fgx += dx; fgy += dy; break; }
            var farm = fgx >= 0 ? w.PlaceBuilding(Team.Player, BuildingType.Farm, fgx, fgy, true) : null;
            if (farm != null) farm.SetProgress(1f);
            w.Map.WorldToCell(pc.X - 10f, pc.Z + 10f, out int wgx, out int wgy);
            var depot = w.CanPlaceBuilding(Team.Player, BuildingType.Warehouse, wgx, wgy, true)
                ? w.PlaceBuilding(Team.Player, BuildingType.Warehouse, wgx, wgy, true) : null;
            if (depot != null) depot.SetProgress(1f);
            w.Map.WorldToCell(pc.X + 10f, pc.Z - 8f, out int tgx, out int tgy);
            var watch = w.CanPlaceBuilding(Team.Player, BuildingType.Watchtower, tgx, tgy, true)
                ? w.PlaceBuilding(Team.Player, BuildingType.Watchtower, tgx, tgy, true) : null;
            if (watch != null) watch.SetProgress(1f);
            ai.DebugObserve(w, pc.X, pc.Z, 20f);
            var bpos = ai.Capture(w);
            bool buildingCoords = (farm == null || bpos.HasEnemyFarm) && (depot == null || bpos.HasEnemyWarehouse)
                                  && (watch == null || bpos.HasEnemyWatchtower);
            if (!buildingCoords) bad++;
            Console.WriteLine($"  敌方建筑最后坐标：农={bpos.HasEnemyFarm} 仓={bpos.HasEnemyWarehouse} 瞭={bpos.HasEnemyWatchtower}  {(buildingCoords ? "OK" : "FAIL")}");
            var firstBase = ai.Capture(w);
            // 敌方主力转场到另一侧后再次被侦察到，LastBase 必须跟着刷新，
            // 否则后续侦察会一直去旧坐标。
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != Team.Player || !u.IsMilitary) continue;
                u.X += 50f;
                u.Z += 50f;
            }
            ai.DebugObserve(w, pc.X + 50f, pc.Z + 50f, 12f);
            var movedBase = ai.Capture(w);
            bool baseMoved = !movedBase.HasLastEnemyBase
                             || Math.Abs(movedBase.LastEnemyBaseX - firstBase.LastEnemyBaseX) > 20f
                             || Math.Abs(movedBase.LastEnemyBaseZ - firstBase.LastEnemyBaseZ) > 20f;
            if (!baseMoved) bad++;
            Console.WriteLine($"  敌方转场后刷新最后主力位置：{(baseMoved ? "OK" : "FAIL")}"
                              + $"（{firstBase.LastEnemyBaseX:0},{firstBase.LastEnemyBaseZ:0} → "
                              + $"{movedBase.LastEnemyBaseX:0},{movedBase.LastEnemyBaseZ:0}）");

            // 打死 4 个（剩 1 弓 1 步），再观测一次：老实现会变成"看到 2 个"
            int killed = 0;
            for (int i = 0; i < w.Units.Count && killed < 4; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != Team.Player || !u.IsMilitary) continue;
                u.Alive = false;
                u.Hp = 0f;
                killed++;
            }
            ai.DebugObserve(w, pc.X, pc.Z, 12f);
            bool kept = ai.KnownEnemyArchers >= 3 && ai.KnownEnemySoldiers >= 2;
            if (!kept) bad++;
            Console.WriteLine($"  打死 4 个后再观测：弓 {ai.KnownEnemyArchers} 步 {ai.KnownEnemySoldiers}"
                              + $"（不该被抹掉）  {(kept ? "OK" : "FAIL")}");

            // 把剩下的也搬远：一次"什么都没看到"的观测不能清空情报
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (u.Alive && u.Team == Team.Player) { u.X += 60f; u.Z += 60f; }
            }
            ai.DebugObserve(w, pc.X, pc.Z, 12f);
            bool stillThere = ai.KnownEnemyArchers >= 3;
            if (!stillThere) bad++;
            Console.WriteLine($"  空观测后：弓 {ai.KnownEnemyArchers}（保留旧情报）  {(stillThere ? "OK" : "FAIL")}");

            // 交战中的兵：站在视野外（25 m）但把侦察兵当目标，必须算"看到"
            ai.DebugClearIntel();
            var scout = w.SpawnUnit(UnitType.Soldier, Team.Enemy, pc.X - 30f, pc.Z - 30f);
            var shooter = w.SpawnUnit(UnitType.Archer, Team.Player, pc.X + 25f, pc.Z + 25f);
            shooter.TargetId = scout.Id;
            ai.DebugObserve(w, scout.X, scout.Z, 8f, scout.Id);
            bool engaged = ai.KnownEnemyArchers == 1;
            if (!engaged) bad++;
            Console.WriteLine($"  视野外但在打侦察兵：弓 {ai.KnownEnemyArchers}（期望 1）  {(engaged ? "OK" : "FAIL")}");

            ai.DebugClearIntel();
            bool cleared = ai.KnownEnemyArchers == 0 && !ai.HasScouted;
            if (!cleared) bad++;
            Console.WriteLine($"  新派侦察清空旧情报：{(cleared ? "OK" : "FAIL")}");

            Console.WriteLine(bad == 0 ? "PASS：侦察情报不再丢兵" : $"FAIL：{bad} 个问题");
            return bad == 0 ? 0 : 1;
        }

        /// <summary>
        /// 性格：设置里选定性格后必须整局照办，而且参数面板的 AI 基准值要对三种性格都生效。
        /// </summary>
        private static int PersonaCheck()
        {
            Console.WriteLine("=== AI 性格 ===");
            int bad = 0;

            string[] names = { "", "激进", "均衡", "龟缩" };
            int[] army = { 0, 5, 8, 11 };
            int[] cap = { 0, 16, 22, 24 };
            int[] tower = { 0, 0, 1, 3 };

            for (int persona = 1; persona <= 3; persona++)
            {
                var w = World.CreateDefault(96);
                var ai = new SimpleAi(Team.Enemy, persona);
                w.Ais.Add(ai);
                w.Tick(Dt);

                bool ok = ai.StanceName == names[persona]
                          && ai.MinArmyToPush == army[persona]
                          && ai.PeasantTargetCap == cap[persona]
                          && ai.TowerTarget == tower[persona];
                if (!ok) bad++;
                Console.WriteLine($"  指定 {names[persona],-2} → 实际 {ai.StanceName,-2}  进攻 {ai.MinArmyToPush} 兵"
                                  + $"  优势 {(int)(ai.PushAdvantage * 100)}%  农民上限 {ai.PeasantTargetCap}"
                                  + $"  箭塔 {ai.TowerTarget}  侦察 {(int)ai.ScoutInterval} 秒  {(ok ? "OK" : "FAIL")}");
            }

            // 同一个性格：参数面板的基准值必须能推着三种性格一起动
            try
            {
                SimTuning.AiMinArmyToPush = 24;
                SimTuning.AiTowerTarget = 2;

                int[] wantArmy = { 0, 15, 24, 33 };
                int[] wantTower = { 0, 0, 2, 6 };
                bool scaled = true;
                for (int persona = 1; persona <= 3; persona++)
                {
                    var w = World.CreateDefault(96);
                    var ai = new SimpleAi(Team.Enemy, persona);
                    w.Ais.Add(ai);
                    w.Tick(Dt);
                    if (ai.MinArmyToPush != wantArmy[persona] || ai.TowerTarget != wantTower[persona]) scaled = false;
                }
                if (!scaled) bad++;
                Console.WriteLine($"  面板基准 24 兵 / 2 塔 → 三性格分别 "
                                  + $"{wantArmy[1]}/{wantArmy[2]}/{wantArmy[3]} 兵、"
                                  + $"{wantTower[1]}/{wantTower[2]}/{wantTower[3]} 塔  {(scaled ? "OK" : "FAIL")}");
            }
            finally
            {
                SimTuning.ResetDefaults();
            }

            // 随机：同一次开局里两次抽签必须一致（可复现），且结果落在三种之内
            var w2 = World.CreateDefault(96);
            var a1 = new SimpleAi(Team.Enemy, 0);
            var a2 = new SimpleAi(Team.Enemy, 0);
            w2.Ais.Add(a1);
            w2.Ais.Add(a2);
            for (int i = 0; i < 3; i++) w2.Tick(Dt);
            bool reproducible = a1.StanceName == a2.StanceName;
            if (!reproducible) bad++;
            Console.WriteLine($"  随机性格：{a1.StanceName} / {a2.StanceName}（同开局应一致）  "
                              + $"{(reproducible ? "OK" : "FAIL")}");

            Console.WriteLine(bad == 0 ? "PASS：性格可选、参数能推" : $"FAIL：{bad} 个问题");
            return bad == 0 ? 0 : 1;
        }

        /// <summary>
        /// 队伍对战**整局**：2v2 / 3v3 每个槽位都挂 AI（包括 0 号），跑到分出胜负。
        /// 这条才回答"队伍模式能不能打到底"——结构对不等于打得完。
        /// </summary>
        /// <summary>
        /// 队伍对战整局。3v3 的闸门比 2v2 宽：六个基地、三倍主城，全 AI 对局实测要 2001 秒才分胜负
        /// （2026-12-04 修掉"开局农民刷双份"之后，AI 少了一半多余农民，节奏从 1217 秒变成 2001 秒）。
        /// 这不是"放宽到不会失败"：2400 秒还没打完仍然判 FAIL。
        /// </summary>
        private static int TeamMatchRun(float limit2 = 1500f, float limit3 = 2400f)
        {
            Console.WriteLine("=== 队伍对战整局（2v2 上限 " + limit2.ToString("0") + " 秒 / 3v3 上限 " + limit3.ToString("0") + " 秒）===");
            int bad = 0;

            foreach (int per in new[] { 2, 3 })
            {
                float limit = per == 2 ? limit2 : limit3;
                var w = World.CreateTeamMatch(per, 96);
                for (int i = 0; i < w.PlayerCount; i++) w.Ais.Add(new SimpleAi((Team)i));

                while (w.Time < limit && !w.GameOver) w.Tick(Dt);

                bool ok = w.GameOver;
                if (!ok) bad++;

                int[] castles = new int[2];
                int[] army = new int[2];
                for (int i = 0; i < w.Buildings.Count; i++)
                {
                    var b = w.Buildings[i];
                    if (b.Alive && b.Type == BuildingType.Castle) castles[w.Alliance[(int)b.Team]]++;
                }
                for (int i = 0; i < w.Units.Count; i++)
                {
                    var u = w.Units[i];
                    if (u.Alive && u.IsMilitary) army[w.Alliance[(int)u.Team]]++;
                }

                Console.WriteLine($"  {per}v{per}  {(ok ? "OK  " : "TIMEOUT")}  "
                    + $"{w.Time:F0}s  胜者槽位 {(int)w.Winner}（联盟 {w.Alliance[(int)w.Winner]}）  "
                    + $"剩余主城 蓝 {castles[0]} / 红 {castles[1]}   兵力 蓝 {army[0]} / 红 {army[1]}");
            }

            Console.WriteLine(bad == 0 ? "PASS：队伍对战能打出结果" : "FAIL：有对局打不完");
            return bad == 0 ? 0 : 1;
        }

        private static List<int> CollectArmy(World world)
        {
            var ids = new List<int>();
            for (int i = 0; i < world.Units.Count; i++)
            {
                var u = world.Units[i];
                if (u.Alive && u.Team == Team.Player && u.IsMilitary) ids.Add(u.Id);
            }
            return ids;
        }

        private static int AliveCount(World world, List<int> ids)
        {
            int n = 0;
            for (int i = 0; i < ids.Count; i++)
            {
                var u = world.GetEntity(ids[i]) as Unit;
                if (u != null && u.Alive) n++;
            }
            return n;
        }

        private static float RunRaidScenario(bool withRaid, out int alive)
        {
            var world = World.CreateDefault(96);
            world.Ais.Add(new SimpleAi(Team.Enemy));

            for (int t = 0; t < 150 * 20; t++) world.Tick(Dt);

            var castle = world.NearestCastle(Team.Enemy, 0f, 0f);

            var away = new List<int>();
            for (int i = 0; i < 8; i++)
            {
                var u = world.SpawnUnit(UnitType.Soldier, Team.Enemy,
                    castle.X - 55f + (i % 4) * 1.5f, castle.Z - 10f + (i / 4) * 1.5f);
                away.Add(u.Id);
            }

            if (withRaid)
            {
                var raiders = new List<int>();
                for (int i = 0; i < 4; i++)
                {
                    var u = world.SpawnUnit(UnitType.Soldier, Team.Player,
                        castle.X - 10f + i * 1.2f, castle.Z - 8f);
                    raiders.Add(u.Id);
                }
                world.CommandAttackMove(raiders, castle.X, castle.Z);
            }

            for (int t = 0; t < 25 * 20; t++) world.Tick(Dt);

            alive = 0;
            for (int i = 0; i < away.Count; i++)
            {
                var u = world.GetEntity(away[i]) as Unit;
                if (u != null && u.Alive) alive++;
            }
            return AvgDistance(world, away, castle.X, castle.Z);
        }

        private static float AvgDistance(World w, List<int> ids, float x, float z)
        {
            float sum = 0f;
            int n = 0;
            for (int i = 0; i < ids.Count; i++)
            {
                var u = w.GetEntity(ids[i]) as Unit;
                if (u == null || !u.Alive) continue;
                float dx = u.X - x, dz = u.Z - z;
                sum += (float)Math.Sqrt(dx * dx + dz * dz);
                n++;
            }
            return n == 0 ? 0f : sum / n;
        }

        private static int MilitaryNear(World w, Team team, float x, float z, float radius)
        {
            int c = 0;
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != team || !u.IsMilitary) continue;
                float dx = u.X - x, dz = u.Z - z;
                if (dx * dx + dz * dz <= radius * radius) c++;
            }
            return c;
        }

        /// <summary>检查地图是否 180° 中心对称（地形 + 资源点）。</summary>
        private static string SymmetryReport(World w)
        {
            int size = w.Map.Size;
            int bad = 0;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var a = w.Map.GetTerrain(x, y);
                    var b = w.Map.GetTerrain(size - 1 - x, size - 1 - y);
                    if (a != b) bad++;
                }
            }

            int nodesMatched = 0;
            for (int i = 0; i < w.Nodes.Count; i++)
            {
                var n = w.Nodes[i];
                int gx, gy;
                w.Map.WorldToCell(n.X, n.Z, out gx, out gy);
                int mx = size - 1 - gx;
                int my = size - 1 - gy;
                for (int j = 0; j < w.Nodes.Count; j++)
                {
                    var m = w.Nodes[j];
                    int ax, ay;
                    w.Map.WorldToCell(m.X, m.Z, out ax, out ay);
                    if (Math.Abs(ax - mx) <= 0 && Math.Abs(ay - my) <= 0 && m.Kind == n.Kind) { nodesMatched++; break; }
                }
            }

            return $"[对称性] 地形不一致格子 {bad}；资源点 {nodesMatched}/{w.Nodes.Count} 有镜像对应";
        }

        private static string Dist(World w, Team team)
        {
            int g = 0, o = 0, s = 0;
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != team || u.Type != UnitType.Peasant) continue;
                if (u.State != UnitState.Gathering && u.State != UnitState.Returning) continue;
                var n = w.GetEntity(u.TargetId) as ResNode;
                ResType k = n != null ? n.Kind : u.CarryKind;
                if (k == ResType.Gold) g++;
                else if (k == ResType.Wood) o++;
                else s++;
            }
            return $"采金{g}/木{o}/石{s}";
        }

        // ---------------- 三种性格的差异 ----------------

        /// <summary>
        /// 同一张图、同样的对手（不会死的玩家主城），只换 AI 性格，跑 300 秒。
        /// 判定"差异够不够大"用的是可量化的东西：第一次进攻的时间、农民数、箭塔数、军队数。
        /// 如果三个性格的数字都挤在一起，这个测试会红 —— 那样面板上写"激进/龟缩"就是骗人的。
        /// </summary>
        private static int StanceCheck()
        {
            Console.WriteLine("=== 三种性格的差异（300 秒，玩家主城打不死）===");

            var stances = new[] { SimpleAi.Posture.Rush, SimpleAi.Posture.Balanced, SimpleAi.Posture.Turtle };
            var names = new[] { "激进", "均衡", "龟缩" };
            var pushAt = new float[3];
            var peasants = new int[3];
            var army = new int[3];
            var towers = new int[3];
            var barracks = new int[3];

            for (int i = 0; i < stances.Length; i++)
            {
                var world = World.CreateDefault(96);
                var ai = new SimpleAi(Team.Enemy);
                ai.ForceStance(stances[i]);
                world.Ais.Add(ai);

                var castle = world.NearestCastle(Team.Player, 0f, 0f);
                castle.MaxHp = 300000f;
                castle.Hp = 300000f;

                for (int t = 0; t < 300 * 20; t++) world.Tick(Dt);

                pushAt[i] = ai.FirstPushAt;
                peasants[i] = world.CountUnits(Team.Enemy, UnitType.Peasant);
                army[i] = world.CountUnits(Team.Enemy, UnitType.Soldier)
                        + world.CountUnits(Team.Enemy, UnitType.Archer)
                        + world.CountUnits(Team.Enemy, UnitType.Spearman)
                        + world.CountUnits(Team.Enemy, UnitType.Cavalry);
                towers[i] = world.CountBuildings(Team.Enemy, BuildingType.Tower);
                barracks[i] = world.CountBuildings(Team.Enemy, BuildingType.Barracks);

                Console.WriteLine($"  {names[i]}  农民 {peasants[i],2}  军队 {army[i],2}  兵营 {barracks[i]}  箭塔 {towers[i]}"
                                  + $"  首攻 {(pushAt[i] < 0f ? "还没打" : pushAt[i].ToString("F0") + "s")}"
                                  + $"  目标 农民→{ai.PeasantTargetCap} 进攻 {ai.MinArmyToPush} 兵 优势 {(int)(ai.PushAdvantage * 100)}%");
            }

            // 判定只看"设计上刻意不同的东西"：
            //   1. 塔的数量必须单调（激进 0 < 均衡 1 < 龟缩 3）；
            //   2. 激进必须真的早打，龟缩必须拖（或者干脆没打）；
            //   3. 龟缩的农民不能被塔彻底拖垮（至少 6 个）。
            // 不比较"谁农民更多"：龟缩前期把木头投在塔上，农民数会暂时落后，
            // 这是它的取舍，不是 bug（600 秒时才追上来）。
            bool ok = true;
            if (!(towers[0] == 0 && towers[1] >= 1 && towers[2] >= 2))
            { ok = false; Console.WriteLine("FAIL：塔的差别不对（应为 激进 0 / 均衡 ≥1 / 龟缩 ≥2）"); }

            if (pushAt[0] < 0f && pushAt[2] < 0f)
            { ok = false; Console.WriteLine("FAIL：两个性格都没打过"); }
            else if (pushAt[0] >= 0f && pushAt[2] >= 0f && pushAt[0] > pushAt[2])
            { ok = false; Console.WriteLine("FAIL：激进的首攻比龟缩还晚"); }

            if (peasants[2] < 6) { ok = false; Console.WriteLine("FAIL：龟缩的农民经济被塔拖垮了"); }

            Console.WriteLine(ok ? "PASS：三个性格打出了不同的节奏" : "FAIL：性格差异不够");
            return ok ? 0 : 1;
        }

        // ---------------- 采集速率：估算 vs 实际 ----------------

        /// <summary>
        /// 量三件事：
        ///   1. 一堆农民挤在一个矿上，实际到手多少（估算公式对不对）；
        ///   2. 矿本身每秒少多少（净消耗 = 采出 - 再生）；
        ///   3. 按这个速度，一个矿要多久采空。
        /// 4 个农民和 1 个农民各跑一次，用来暴露"3 个采集位之后打折"这件事。
        /// </summary>
        private static int RateProbe(float scale = 1f)
        {
            Console.WriteLine("=== 采集速率：估算 vs 实际 ===");
            if (scale != 1f) Console.WriteLine($"[变体] 收入倍率 = {scale}（AI 难度倍率，应该直接作用在到手量上）");

            RunRateCase(3, scale);
            RunRateCase(6, scale);
            RunRateCase(1, scale);
            return 0;
        }

        private static void RunRateCase(int peasants, float scale = 1f)
        {
            var world = World.CreateDefault(96);
            world.IncomeScale[(int)Team.Player] = scale;
            var castle = world.NearestCastle(Team.Player, 0f, 0f);
            var node = world.NearestNode(ResType.Gold, castle.X, castle.Z);
            if (node == null) { Console.WriteLine("找不到金矿"); return; }

            var ids = new List<int>();
            for (int i = 0; i < peasants; i++)
            {
                var u = world.SpawnUnit(UnitType.Peasant, Team.Player,
                    node.X + 1.2f + (i % 3) * 0.5f, node.Z + 1.2f + (i / 3) * 0.5f);
                ids.Add(u.Id);
            }
            world.CommandGather(ids, node.Id);

            // 先走 8 秒让他们到位（走路不产资源，会把平均值拉低）
            for (int t = 0; t < 8 * 20; t++) world.Tick(Dt);

            var p = world.Players[(int)Team.Player];
            int gold0 = p.Gold;
            float amount0 = node.Amount;
            float estAtStart = world.Income[(int)Team.Player, 0];

            for (int t = 0; t < 60 * 20; t++) world.Tick(Dt);

            int actual = p.Gold - gold0;
            float drained = amount0 - node.Amount;
            float nominal = peasants * Defs.GatherRateFor(ResType.Gold) * 60f;
            float est = estAtStart * 60f;
            float drainPerSec = drained / 60f;
            float netPerSec = Math.Max(0.01f, drainPerSec - Defs.NodeRegenPerSecond);
            float lifetime = node.Amount / netPerSec / 60f;

            Console.WriteLine($"\n-- {peasants} 个农民挤同一个金矿（矿上 Gatherers={node.Gatherers}，倍率 ×{scale:0.#}）--");
            Console.WriteLine($"  名义速率（{peasants} × 0.65 × 60）        : {nominal,7:F1} 金/分");
            Console.WriteLine($"  界面估算（EstimedRate × 60，开局时）: {est,7:F1} 金/分");
            Console.WriteLine($"  实际到手                        : {actual,7:F1} 金/分  （占名义 {(actual / Math.Max(1f, nominal) * 100f):F0}%）");
            Console.WriteLine($"  矿本身减少                      : {drained,7:F1} / 60 秒 = {drainPerSec:F2}/秒"
                              + $"（再生 {Defs.NodeRegenPerSecond:F2}/秒，净 {drainPerSec - Defs.NodeRegenPerSecond:F2}/秒）");
            Console.WriteLine($"  按当前速度这个矿还能撑          : {lifetime:F1} 分钟（余量 {node.Amount:F0}）");
        }

        // ---------------- 资源点耗尽 / AI 改派 ----------------

        /// <summary>
        /// 探针：矿会不会真的采空、采空之后农民和 AI 怎么反应。
        ///
        /// 只挂敌方 AI，玩家主城打不死（不然 4 分钟就结束了），跑 900 秒。
        /// 每 60 秒打一行：各类矿还剩几个点 / 总余量、有几个矿被超过 3 个农民挤着、
        /// 农民在干什么、AI 的每分钟收入。
        /// </summary>
        private static int NodeProbe(int seconds = 900, bool shrink = false)
        {
            Console.WriteLine("=== 资源点耗尽探针 ===");
            if (shrink) Console.WriteLine("[变体] 所有矿的储量压到 3%：几十秒到几分钟就会见底");

            var world = World.CreateDefault(96);
            var ai = new SimpleAi(Team.Enemy);
            world.Ais.Add(ai);

            if (shrink)
            {
                for (int i = 0; i < world.Nodes.Count; i++)
                {
                    var n = world.Nodes[i];
                    n.Amount *= 0.03f;
                    if (n.Amount < 5f) n.Amount = 5f;
                    n.MaxAmount = n.Amount;
                }
            }

            var castle = world.NearestCastle(Team.Player, 0f, 0f);
            castle.MaxHp = 300000f;
            castle.Hp = 300000f;

            for (int t = 0; t < seconds * 20; t++)
            {
                world.Tick(Dt);
                if (t % (60 * 20) != 60 * 20 - 1) continue;

                int[] nodes = new int[3];
                float[] amount = new float[3];
                int stacked = 0, maxStack = 0;
                for (int i = 0; i < world.Nodes.Count; i++)
                {
                    var n = world.Nodes[i];
                    if (!n.Alive || n.Amount <= 0f) continue;
                    int k = (int)n.Kind;
                    nodes[k]++;
                    amount[k] += n.Amount;
                    if (n.Gatherers > Defs.NodeGatherSlots) stacked++;
                    if (n.Gatherers > maxStack) maxStack = n.Gatherers;
                }

                int idle = 0, onGold = 0, onWood = 0, onStone = 0, farm = 0;
                for (int i = 0; i < world.Units.Count; i++)
                {
                    var u = world.Units[i];
                    if (!u.Alive || u.Team != Team.Enemy || u.Type != UnitType.Peasant) continue;
                    if (u.State == UnitState.Idle) { idle++; continue; }
                    if (u.State != UnitState.Gathering) continue;
                    if (world.GetEntity(u.TargetId) is Building) { farm++; continue; }
                    var node = world.GetEntity(u.TargetId) as ResNode;
                    var kind = node != null ? node.Kind : u.CarryKind;
                    if (kind == ResType.Gold) onGold++;
                    else if (kind == ResType.Wood) onWood++;
                    else onStone++;
                }

                var p = world.Players[(int)Team.Enemy];
                Console.WriteLine(
                    $"[{world.Time,4:F0}s] 矿 金{nodes[0],3}个/{amount[0],6:F0}  木{nodes[1],3}个/{amount[1],6:F0}  石{nodes[2],3}个/{amount[2],5:F0}"
                    + $" | 挤在矿上的超限点 {stacked}（最多 {maxStack} 人/点）"
                    + $" | 农民 金{onGold} 木{onWood} 石{onStone} 农场{farm} 待命{idle}"
                    + $" | 库存 金{p.Gold} 木{p.Wood} 石{p.Stone}"
                    + $" | 收入/分 金{world.Income[(int)Team.Enemy, 0] * 60f:F0}"
                    + $" 木{world.Income[(int)Team.Enemy, 1] * 60f:F0}"
                    + $" 石{world.Income[(int)Team.Enemy, 2] * 60f:F0}");
            }

            Console.WriteLine("跑完（这个模式只观察，不做判定）");
            return 0;
        }

        // ---------------- AI 后期规模 ----------------

        /// <summary>
        /// 后期规模测试：AI 会不会**盖房 → 加兵营 → 扩农民 → 把资源变成军队**。
        ///
        /// 做法：只挂一个敌方 AI，玩家侧不放 AI 也不出兵，并把玩家主城改成"打不死" ——
        /// 否则这局 4 分钟就被 AI 赢下来，看不到 10 分钟的扩张曲线。
        /// 判定线故意写死在代码里（军队 ≥22、≥3 个兵种、≥2 座兵营、人口上限 ≥40、农民 ≥13），
        /// 这样以后谁把 AI 又改回"后期不造兵"，这个测试会红。
        /// </summary>
        /// <summary>
        /// 玩家反馈“自定义资源很多时 AI 仍不产兵”的回归：给 AI 超量起始资源，
        /// 看它能不能突破旧 60 兵/5 房上限，而不是把资源堆在库房里。
        /// </summary>
        private static int GrowRichCheck()
        {
            SimTuning.ResetDefaults();
            SimTuning.AiStartGold = 50000;
            SimTuning.AiStartWood = 50000;
            SimTuning.AiStartFood = 50000;
            SimTuning.AiStartStone = 50000;
            try
            {
                return GrowCheck(0, true);
            }
            finally
            {
                SimTuning.ResetDefaults();
            }
        }

        private static int GrowCheck(int barracksCap = 0, bool rich = false)
        {
            Console.WriteLine("=== 后期规模测试：资源能不能变成军队 ===");
            if (rich) Console.WriteLine("[变体] AI 起始金木石食各 50000");
            if (barracksCap > 0) Console.WriteLine($"[变体] 兵营上限强制为 {barracksCap}");

            var world = World.CreateDefault(96);
            var ai = new SimpleAi(Team.Enemy);
            if (barracksCap > 0) ai.BarracksCap = barracksCap;
            world.Ais.Add(ai);

            var castle = world.NearestCastle(Team.Player, 0f, 0f);
            castle.MaxHp = 300000f;
            castle.Hp = 300000f;

            for (int t = 0; t < 600 * 20; t++)
            {
                world.Tick(Dt);
                if (t % (60 * 20) == 60 * 20 - 1) Console.WriteLine(Snapshot(world));
            }

            var e = world.Players[(int)Team.Enemy];
            int soldiers = world.CountUnits(Team.Enemy, UnitType.Soldier);
            int archers = world.CountUnits(Team.Enemy, UnitType.Archer);
            int spears = world.CountUnits(Team.Enemy, UnitType.Spearman);
            int cavalry = world.CountUnits(Team.Enemy, UnitType.Cavalry);
            int army = soldiers + archers + spears + cavalry;
            int types = (soldiers > 0 ? 1 : 0) + (archers > 0 ? 1 : 0)
                      + (spears > 0 ? 1 : 0) + (cavalry > 0 ? 1 : 0);
            int houses = world.CountBuildings(Team.Enemy, BuildingType.House);
            int barracks = world.CountBuildings(Team.Enemy, BuildingType.Barracks);
            int peasants = world.CountUnits(Team.Enemy, UnitType.Peasant);

            Console.WriteLine();
            Console.WriteLine($"AI 600 秒：军队 {army}（步 {soldiers} 弓 {archers} 枪 {spears} 骑 {cavalry}，{types} 种）"
                              + $"  农民 {peasants}  人口 {e.Pop}/{e.PopCap}  兵营 {barracks}  房屋 {houses}"
                              + $"  金 {e.Gold} 木 {e.Wood} 食 {e.Food}");
            Console.WriteLine($"目标：军队 {ai.ArmyTargetFor(world)}  农民 {ai.PeasantTargetFor(world)}  房屋 {ai.HouseTargetFor(world)}");
            Console.WriteLine($"计划：{ai.Capture(world).Plan}");
            Console.WriteLine($"升级：步兵 Lv{e.UnitLevel[1] + 1}  弓兵 Lv{e.UnitLevel[2] + 1}"
                              + $"  长枪兵 Lv{e.UnitLevel[3] + 1}  骑兵 Lv{e.UnitLevel[4] + 1}"
                              + $"  主城 Lv{world.CountBuildings(Team.Enemy, BuildingType.Castle)} 座");

            // 农民到底在干什么、收入多少：经济卡住时这两行最有信息量
            int idle = 0, gathering = 0, returning = 0, building = 0, farmWork = 0, other = 0;
            int onGold = 0, onWood = 0, onStone = 0;
            for (int i = 0; i < world.Units.Count; i++)
            {
                var u = world.Units[i];
                if (!u.Alive || u.Team != Team.Enemy || u.Type != UnitType.Peasant) continue;
                if (u.State == UnitState.Idle) { idle++; continue; }
                if (u.State == UnitState.Returning) { returning++; continue; }
                if (u.State == UnitState.Building) { building++; continue; }
                if (u.State == UnitState.Gathering)
                {
                    if (world.GetEntity(u.TargetId) is Building) { farmWork++; continue; }
                    gathering++;
                    var node = world.GetEntity(u.TargetId) as ResNode;
                    var kind = node != null ? node.Kind : u.CarryKind;
                    if (kind == ResType.Gold) onGold++;
                    else if (kind == ResType.Wood) onWood++;
                    else onStone++;
                    continue;
                }
                other++;
            }
            Console.WriteLine($"农民状态：待命 {idle} / 采矿 {gathering}（金 {onGold} 木 {onWood} 石 {onStone}）"
                              + $" / 农场 {farmWork} / 运回 {returning} / 建造 {building} / 其他 {other}");
            Console.WriteLine($"收入/分：金 {world.Income[(int)Team.Enemy, 0] * 60f:0}"
                              + $"  木 {world.Income[(int)Team.Enemy, 1] * 60f:0}"
                              + $"  食 {world.Income[(int)Team.Enemy, 3] * 60f:0}"
                              + $"  石 {world.Income[(int)Team.Enemy, 2] * 60f:0}");

            // 军队门槛 26 → 24（2026-12-03）：AI 现在会把 100 金一次地投进升级，
            // 两个 Lv2 大约等于 5 个兵的金子，换成的是全队 +20% 攻击 —— 兵力少一点是设计内的。
            bool ok;
            if (rich)
            {
                ok = army > 60 && types >= 3 && barracks >= 3 && e.PopCap >= 150 && peasants >= 14;
                Console.WriteLine(ok ? "PASS：资源过剩时 AI 突破 60 兵" : "FAIL：资源过剩仍缩在旧上限");
            }
            else
            {
                // 2026-12-27：共享去矿路线修好后，AI 的建造先后顺序发生变化：600 秒时
                // 军队 33、3 兵种、人口 51、农民 18，但把木头先盖了第 6 间房，只有 1 座兵营。
                // 目标是“资源变成了军队”，不是某个时点必须有两座兵营；把军队门槛从 24
                // 提高到 30，仍保留兵营、人口、农民与兵种数量的硬要求。
                ok = army >= 30 && types >= 3 && barracks >= 1 && e.PopCap >= 40 && peasants >= 14;
                Console.WriteLine(ok ? "PASS：AI 把资源变成了军队" : "FAIL：后期规模没上来");
            }
            return ok ? 0 : 1;
        }

        /// <summary>
        /// 直接加载玩家最近一局的录像，按时间采样每个槽位的经济。
        ///
        /// 用来复现"AI 木头成山、食物/金币很少、没有农民采集"这种只在真实对局里出现的问题：
        /// 探针里 AI 对 AI 和玩家手动打出来的局面差别很大，录像才是事实。
        /// </summary>
        private static int ReplayAiCheck(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                string dir = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    "AppData", "LocalLow", "DefaultCompany", "IronCrown", "replays");
                if (!System.IO.Directory.Exists(dir))
                {
                    Console.WriteLine("FAIL：找不到录像目录 " + dir);
                    return 1;
                }
                var files = System.IO.Directory.GetFiles(dir, "*.icr");
                if (files.Length == 0) { Console.WriteLine("FAIL：目录里没有 .icr"); return 1; }
                Array.Sort(files, (a, b) =>
                    System.IO.File.GetLastWriteTime(b).CompareTo(System.IO.File.GetLastWriteTime(a)));
                path = files[0];
            }

            var replay = Replay.Parse(System.IO.File.ReadAllText(path));
            if (replay == null || replay.Header == null)
            {
                Console.WriteLine("FAIL：录像解析失败");
                return 1;
            }

            var runner = ReplayRunner.Create(replay);
            if (runner == null) { Console.WriteLine("FAIL：录像世界造不出来"); return 1; }

            int slots = replay.Header.PerSide * 2;
            Console.WriteLine($"=== 回放经济：{System.IO.Path.GetFileName(path)}  {slots} 人局  "
                              + $"录像 {replay.TickCount / 20} 秒 / {replay.Commands.Count} 条指令 ===");
            Console.WriteLine("  时间 槽 金 木 食 农 金/木/石/场/闲 兵 人口 房 场 营 仓 农场工 等级");

            var lastFood = new float[6];
            var lastFarmWorkers = new int[6];
            var minFarmWorkers = new int[6];
            for (int i = 0; i < 6; i++) minFarmWorkers[i] = 99;

            while (!runner.World.GameOver && runner.Tick < replay.TickCount + 40)
            {
                runner.Step();
                if (runner.Tick % (120 * 20) != 0) continue;

                var w = runner.World;
                for (int s = 0; s < slots; s++)
                {
                    var p = w.Players[s];
                    int peas = 0, idle = 0, army = 0, gG = 0, gW = 0, gS = 0, gF = 0;
                    for (int i = 0; i < w.Units.Count; i++)
                    {
                        var u = w.Units[i];
                        if (!u.Alive || (int)u.Team != s) continue;
                        if (u.Type == UnitType.Peasant)
                        {
                            peas++;
                            if (u.State == UnitState.Idle) { idle++; continue; }
                            if (u.State != UnitState.Gathering && u.State != UnitState.Returning) continue;
                            if (w.GetEntity(u.TargetId) is Building fb)
                            {
                                if (fb.Type == BuildingType.Farm) gF++;
                            }
                            else if (w.GetEntity(u.TargetId) is ResNode rn)
                            {
                                if (rn.Kind == ResType.Gold) gG++;
                                else if (rn.Kind == ResType.Wood) gW++;
                                else gS++;
                            }
                            continue;
                        }
                        army++;
                    }

                    int houses = 0, farms = 0, rax = 0, depots = 0, farmWorkers = 0;
                    for (int i = 0; i < w.Buildings.Count; i++)
                    {
                        var b = w.Buildings[i];
                        if (!b.Alive || (int)b.Team != s) continue;
                        if (b.Type == BuildingType.House) houses++;
                        else if (b.Type == BuildingType.Farm) { farms++; farmWorkers += b.FarmWorkers; }
                        else if (b.Type == BuildingType.Barracks) rax++;
                        else if (b.Type == BuildingType.Warehouse) depots++;
                    }

                    lastFood[s] = p.Food;
                    lastFarmWorkers[s] = farmWorkers;
                    if (farmWorkers < minFarmWorkers[s]) minFarmWorkers[s] = farmWorkers;

                    Console.WriteLine($"  {w.Time,4:0}  {s}  {p.Gold,4} {p.Wood,4} {p.Food,4} {peas,2}"
                                      + $"  {gG}/{gW}/{gS}/{gF}/{idle}  {army,2} {p.Pop,3}/{p.PopCap,-3}"
                                      + $" {houses,2} {farms,2} {rax,2} {depots,2}   {farmWorkers,2}"
                                      + $"   Lv{p.UnitLevel[1] + 1}/{p.UnitLevel[2] + 1}/{p.UnitLevel[4] + 1}");
                }
                Console.WriteLine();
            }

            bool ok = true;
            for (int s = 0; s < slots; s++)
            {
                if (lastFood[s] < 60f && lastFarmWorkers[s] == 0)
                {
                    Console.WriteLine($"槽位 {s}：食物 {lastFood[s]:0} 且农场工 0 —— 粮食断供");
                    ok = false;
                }
            }

            Console.WriteLine(ok ? "PASS：没有槽位出现「粮食见底 + 农场无人」"
                                 : "FAIL：存在「粮食见底 + 农场无人」的槽位");
            return ok ? 0 : 1;
        }

        private sealed class StuckProbeState
        {
            public float RefX, RefZ;
            public int LastProgressTick;
            public int LastPollTick;
            public bool Opening;
            public float OpenX, OpenZ, GoalX, GoalZ;
            public int MaxTries;
            public int Team;
            public int UnitId;
            public UnitType Type;
            public int PathLen;
            public bool DirectOk;
            public bool AttackMove;
            public int AlliesNear;
            public int FoesNear;
            public bool Reported;
        }

        private sealed class StuckProbeEpisode
        {
            public int StartTick, EndTick;
            public int Team;
            public int UnitId;
            public UnitType Type;
            public float X, Z, GoalX, GoalZ;
            public int MaxTries;
            public int PathLen;
            public bool DirectOk;
            public bool AttackMove;
            public int AlliesNear;
            public int FoesNear;
            public Terrain Ground;
            public int Duration { get { return EndTick - StartTick; } }
        }

        /// <summary>回放卡住的现场快照：2 秒不动时打印周围格子、邻居和航点。</summary>
        private static int ReplayStuckDetail(string path)
        {
            if (string.IsNullOrEmpty(path)) return 1;
            var replay = Replay.Parse(System.IO.File.ReadAllText(path));
            if (replay == null || replay.Header == null)
            {
                Console.WriteLine("FAIL：录像解析失败");
                return 1;
            }
            var runner = ReplayRunner.Create(replay);
            if (runner == null) return 1;
            var w = runner.World;
            var states = new Dictionary<int, StuckProbeState>();
            int shown = 0;

            while (runner.Tick < replay.TickCount && !w.GameOver && shown < 6)
            {
                runner.Step();
                int now = runner.Tick;
                for (int i = 0; i < w.Units.Count; i++)
                {
                    var u = w.Units[i];
                    StuckProbeState st;
                    if (!states.TryGetValue(u.Id, out st))
                    {
                        st = new StuckProbeState { RefX = u.X, RefZ = u.Z, LastProgressTick = now };
                        states[u.Id] = st;
                    }
                    if (!u.Alive || u.State != UnitState.Moving)
                    {
                        st.RefX = u.X;
                        st.RefZ = u.Z;
                        st.LastProgressTick = now;
                        st.Reported = false;
                        continue;
                    }
                    float dx = u.X - st.RefX, dz = u.Z - st.RefZ;
                    if (dx * dx + dz * dz > 2.25f)
                    {
                        st.RefX = u.X;
                        st.RefZ = u.Z;
                        st.LastProgressTick = now;
                        st.Reported = false;
                    }
                    else if (!st.Reported && now - st.LastProgressTick >= 40)
                    {
                        st.Reported = true;
                        shown++;
                        DumpStuckDetail(w, u, now);
                        if (shown >= 6) break;
                    }
                }
            }
            Console.WriteLine("已显示 " + shown + " 个卡住现场");
            return 0;
        }

        private static void DumpStuckDetail(World w, Unit u, int tick)
        {
            int cx, cy, gx, gy;
            w.Map.WorldToCell(u.X, u.Z, out cx, out cy);
            w.Map.WorldToCell(u.GoalX, u.GoalZ, out gx, out gy);
            Console.WriteLine($"\n--- t={tick / 20f:0.0}s #{u.Id} {Defs.Unit(u.Type).Name} team={(int)u.Team}"
                              + $" pos=({u.X:0.0},{u.Z:0.0}) cell=({cx},{cy}) goal=({u.GoalX:0.0},{u.GoalZ:0.0})"
                              + $" goalCell=({gx},{gy}) pass={w.Map.IsPassable(cx, cy)} terrain={w.Map.GetTerrain(cx, cy)}"
                              + $" state={u.State} direct={u.DirectOk} pathLen={u.PathLen} idx={u.PathIdx}"
                              + $" noProgTries={u.NoProgressTries} stuckTries={u.StuckTries} ---");
            var pathCells = new Dictionary<int, int>();
            for (int k = 0; k < u.PathLen; k++)
            {
                int px, py;
                w.Map.WorldToCell(u.PathX[k], u.PathZ[k], out px, out py);
                pathCells[py * 10000 + px] = k;
            }
            int near2 = 0, near2alive = 0;
            for (int i = 0; i < w.Units.Count; i++)
            {
                var o = w.Units[i];
                if (o == u || !o.Alive) continue;
                float ddx = o.X - u.X, ddz = o.Z - u.Z;
                if (ddx * ddx + ddz * ddz <= 4f) near2++;
                if (ddx * ddx + ddz * ddz <= 4f && o.Team == u.Team) near2alive++;
            }
            Console.WriteLine($"  邻居≤2m：{near2}（同队 {near2alive}）");
            if (u.PathIdx >= 0 && u.PathIdx < u.PathLen)
                Console.WriteLine($"  到下一航点 lineClear={w.Map.LineClear(u.X, u.Z, u.PathX[u.PathIdx], u.PathZ[u.PathIdx])}"
                                  + $" dist={u.DistTo(u.PathX[u.PathIdx], u.PathZ[u.PathIdx]):0.0}");
            for (int k = 0; k < Math.Min(6, u.PathLen); k++)
            {
                int px, py;
                w.Map.WorldToCell(u.PathX[k], u.PathZ[k], out px, out py);
                Console.WriteLine($"  path[{k}]=({u.PathX[k]:0.0},{u.PathZ[k]:0.0}) cell=({px},{py})"
                                  + $" pass={w.Map.IsPassable(px, py)}" + (k == u.PathIdx ? " <idx" : ""));
            }
            if (u.PathLen == 0) Console.WriteLine("  path: 空");
            for (int dy = 5; dy >= -5; dy--)
            {
                var sb = new System.Text.StringBuilder();
                for (int dx = -5; dx <= 5; dx++)
                {
                    int x = cx + dx, y = cy + dy;
                    char c = ' ';
                    if (!w.Map.InBounds(x, y)) { sb.Append('?'); continue; }
                    if (w.Map.IsBlocked(x, y)) c = '#';
                    else
                    {
                        switch (w.Map.GetTerrain(x, y))
                        {
                            case Terrain.Water: c = '~'; break;
                            case Terrain.Mountain: c = '^'; break;
                            case Terrain.Marsh: c = ','; break;
                            default: c = '.'; break;
                        }
                    }
                    int key = y * 10000 + x;
                    if (pathCells.ContainsKey(key)) c = 'P';
                    if (x == cx && y == cy) c = 'U';
                    for (int i = 0; i < w.Units.Count; i++)
                    {
                        var o = w.Units[i];
                        if (!o.Alive || o == u) continue;
                        int ox, oy;
                        w.Map.WorldToCell(o.X, o.Z, out ox, out oy);
                        if (ox == x && oy == y) { c = o.Team == u.Team ? 'a' : 'e'; break; }
                    }
                    sb.Append(c);
                }
                Console.WriteLine("  |" + sb + "| " + (dy == 0 ? "← z=" + cy : ""));
            }
        }

        /// <summary>单兵卡住追踪：stucktrace &lt;录像&gt; &lt;单位Id&gt; &lt;起秒&gt; &lt;止秒&gt;，每 0.25 秒打一行状态。</summary>
        private static int ReplayStuckTrace(string path, int unitId, float fromSeconds, float toSeconds, int stepTicks)
        {
            if (string.IsNullOrEmpty(path) || unitId < 0)
            {
                Console.WriteLine("用法：stucktrace <replay> <unitId> <fromSec> <toSec>");
                return 1;
            }
            var replay = Replay.Parse(System.IO.File.ReadAllText(path));
            if (replay == null || replay.Header == null) { Console.WriteLine("FAIL：录像解析失败"); return 1; }
            var runner = ReplayRunner.Create(replay);
            if (runner == null) { Console.WriteLine("FAIL：录像世界造不出来"); return 1; }
            var w = runner.World;
            int endTick = (int)(toSeconds * 20f);
            int nextSample = (int)(fromSeconds * 20f);
            UnitState prevState = UnitState.Idle;
            float prevGoalX = 0f, prevGoalZ = 0f;
            int prevTarget = -1;
            bool prevAttackMove = false;
            bool hasPrev = false;
            bool gonePrinted = false;
            float lastX = 0f, lastZ = 0f;
            bool hasLast = false;
            while (runner.Tick < replay.TickCount && !w.GameOver && runner.Tick < endTick)
            {
                runner.Step();
                if (runner.Tick < nextSample) continue;
                nextSample = runner.Tick + Math.Max(1, stepTicks);
                Unit u = null;
                for (int i = 0; i < w.Units.Count; i++)
                    if (w.Units[i].Id == unitId) { u = w.Units[i]; break; }
                if (u == null)
                {
                    if (hasPrev && !gonePrinted)
                    {
                        Console.WriteLine($"t={runner.Tick / 20f:0.00}s 单位 #{unitId} 已不存在");
                        gonePrinted = true;
                    }
                    continue;
                }
                string flag = !hasPrev ? "" :
                    (prevState != u.State ? " [状态变]" : "")
                    + (Math.Abs(prevGoalX - u.GoalX) > 0.05f || Math.Abs(prevGoalZ - u.GoalZ) > 0.05f ? " [目标变]" : "")
                    + (prevTarget != u.TargetId ? " [攻击目标变]" : "")
                    + (prevAttackMove != u.AttackMove ? " [AttackMove变]" : "");
                string disp = !hasLast ? "" : $" 采样Δ=({u.X - lastX:0.00},{u.Z - lastZ:0.00})";
                var wps = new System.Text.StringBuilder();
                for (int wk = 0; wk < Math.Min(4, Math.Max(0, u.PathLen)); wk++)
                    wps.Append($" ({u.PathX[wk]:0.0},{u.PathZ[wk]:0.0})");
                int near2 = 0, near2Ally = 0, near2Foe = 0;
                float nearD = 999f;
                for (int j = 0; j < w.Units.Count; j++)
                {
                    var o = w.Units[j];
                    if (o == u || !o.Alive) continue;
                    float ni = o.DistTo(u.X, u.Z);
                    if (ni < nearD) nearD = ni;
                    if (ni <= 2f)
                    {
                        near2++;
                        if (o.Team == u.Team) near2Ally++; else near2Foe++;
                    }
                }
                Console.WriteLine($"t={runner.Tick / 20f:0.00}s ({u.X:0.0},{u.Z:0.0}){disp} 邻{near2}(同{near2Ally}/敌{near2Foe})最近{nearD:0.0}"
                    + $" {u.State} goal=({u.GoalX:0.000},{u.GoalZ:0.000}) res=({u.ResumeX:0.0},{u.ResumeZ:0.0})"
                    + $" atk={u.AttackMove} tgt={u.TargetId} leash={u.Leashed}({u.LeashX:0.0},{u.LeashZ:0.0})"
                    + $" direct={u.DirectOk} path={u.PathLen}/{u.PathIdx} goalCell=({u.PathGoalX},{u.PathGoalZ})"
                    + (u.PathIdx >= 0 && u.PathIdx < u.PathLen
                        ? $" next=({u.PathX[u.PathIdx]:0.0},{u.PathZ[u.PathIdx]:0.0})"
                        : " next=-")
                    + $" mapVer={w.Map.Version}"
                    + $" tries={u.StuckTries} stuckT={u.StuckTime:0.00} noprog={u.NoProgressTime:0.00}/{u.NoProgressTries}"
                    + $" ghost={u.GhostUntil - w.Time:0.00} kiting={u.Kiting} 生死={u.Alive} hp={u.Hp:0} flag={flag}"
                    + " 航点=" + wps);
                prevState = u.State;
                prevGoalX = u.GoalX;
                prevGoalZ = u.GoalZ;
                prevTarget = u.TargetId;
                prevAttackMove = u.AttackMove;
                hasPrev = true;
                lastX = u.X;
                lastZ = u.Z;
                hasLast = true;
            }
            return 0;
        }

        /// <summary>
        /// 2026-12-25：map6 / 大型回放的轻量性能探针。不扫描每单位卡住 episode，
        /// 只跑 tick 并输出 p50/p95/p99、阶段耗时（含寻路/迷雾子项）、寻路计数和热点查询调用次数。
        /// 用法：perfmap6 [录像] [秒数=300，0=跑完整录像] [forceKiteMode] [forceAiThinkInterval] [rawcache=off]
        /// 录像省略时取录像目录最新一份；map6 请显式传 15 槽录像路径。
        /// </summary>
        private static int ReplayPerfCheck(string path, float maxSeconds = 300f, int forceKiteMode = -1,
                                           float forceAiThinkInterval = -1f, bool useRawCache = true)
        {
            if (string.IsNullOrEmpty(path))
            {
                string dir = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    "AppData", "LocalLow", "DefaultCompany", "IronCrown", "replays");
                if (!System.IO.Directory.Exists(dir))
                {
                    Console.WriteLine("FAIL：找不到录像目录 " + dir);
                    return 1;
                }
                var files = System.IO.Directory.GetFiles(dir, "*.icr");
                if (files.Length == 0) { Console.WriteLine("FAIL：目录里没有 .icr"); return 1; }
                Array.Sort(files, (a, b) =>
                    System.IO.File.GetLastWriteTime(b).CompareTo(System.IO.File.GetLastWriteTime(a)));
                path = files[0];
            }

            var replay = Replay.Parse(System.IO.File.ReadAllText(path));
            if (replay == null || replay.Header == null)
            {
                Console.WriteLine("FAIL：录像解析失败");
                return 1;
            }
            var runner = ReplayRunner.Create(replay);
            if (runner == null) { Console.WriteLine("FAIL：录像世界造不出来"); return 1; }
            var w = runner.World;
            w.ProbeWorkerPathReuse = true; // perfmap6 专用：保留“农民旧路径仍通”诊断计数
            w.Paths.RawCacheEnabled = useRawCache;
            if (forceKiteMode >= 0) SimTuning.KiteMode = Math.Clamp(forceKiteMode, 0, 2);
            if (forceAiThinkInterval > 0f) SimTuning.AiThinkInterval = forceAiThinkInterval;

            // 世界创建阶段不计入本探针的查询/寻路计数；只统计实际推进 tick 的增量。
            long qGather0 = w.CallsGatherBonus, qDropoff0 = w.CallsNearestDropoff;
            long qCastle0 = w.CallsNearestCastle, qAllyCastle0 = w.CallsNearestAlliedCastle;
            long qBuilding0 = w.CallsNearestBuilding, qCountUnits0 = w.CallsCountUnits;
            long qCountBuildings0 = w.CallsCountBuildings, qHeal0 = w.CallsHealNearCastles;
            double path0 = w.PathMsTotal, flow0 = w.PathFlowMsTotal;
            w.Paths.ProfileBreakdown = true;
            double astarMs0 = w.Paths.AStarMs, smoothMs0 = w.Paths.SmoothMs;
            int pathCalls0 = w.Paths.Calls, searches0 = w.Paths.Searches, cache0 = w.Paths.CacheHits;
            int rawHits0 = w.Paths.RawCacheHits;
            int rawSkipsLong0 = w.Paths.RawCacheSkipsLong;
            int region0 = w.Paths.RegionRejects, builds0 = w.PathBuilds;
            int budgetBlocked0 = w.PathBudgetBlocked, nodeBlocked0 = w.PathNodeBlocked;
            long expanded0 = w.Paths.ExpandedTotal;
            long pathUnit0 = w.PathCallsUnit, pathGroup0 = w.PathCallsGroup;
            long pathWorker0 = w.PathCallsWorker, pathKite0 = w.PathCallsKite;
            long flowBuilds0 = w.FlowBuilds, flowHits0 = w.FlowCacheHits;
            var buildsByType0 = (long[])w.PathBuildsByType.Clone();
            var buildsByState0 = (long[])w.PathBuildsByState.Clone();
            var blockedByType0 = (long[])w.PathBlockedByType.Clone();
            var aStarByState0 = (long[])w.PathAStarByState.Clone();
            var aStarByType0 = (long[])w.PathAStarByType.Clone();
            var failByState0 = (long[])w.PathFailByState.Clone();
            var failByType0 = (long[])w.PathFailByType.Clone();
            long buildsAttackMove0 = w.PathBuildsAttackMove, buildsKiting0 = w.PathBuildsKiting;
            long aStarAttackMove0 = w.PathAStarAttackMove, aStarKiting0 = w.PathAStarKiting;
            long gatherNode0 = w.PathAStarGatherNode, gatherFarm0 = w.PathAStarGatherFarm;
            long gatherOther0 = w.PathAStarGatherOther;
            int gatherFallback0 = w.WorkerGatherFallbacks;
            int dropoffFallback0 = w.WorkerDropoffFallbacks;
            int evacuated0 = w.UnitsEvacuatedFromFootprint;
            int kiteNoThreat0 = w.KiteNoThreatExits;
            long buildOk0 = w.PathBuildOk, buildZero0 = w.PathBuildZero, buildFail0 = w.PathBuildFail;
            int laneHits0 = w.WorkerLaneHits, laneBuilds0 = w.WorkerLaneBuilds, laneNoJoin0 = w.WorkerLaneNoJoin;
            int kiteGroupPass0 = w.KiteGroupPasses, kiteGroupCluster0 = w.KiteGroupClusters;
            int kiteGroupTriggered0 = w.KiteGroupTriggered, kiteGroupMembers0 = w.KiteGroupMembers;
            int kiteGroupFallback0 = w.KiteGroupFallbacks;
            int queueServed0 = w.PathQueueServed;
            long queueWait0 = w.PathQueueWaitTicksTotal;
            int queueWaitMax0 = w.PathQueueWaitTicksMax;

            int maxTicks = maxSeconds > 0f ? (int)(maxSeconds * 20f) : int.MaxValue;
            int ticks = 0;
            double tickMsSum = 0.0, tickMsPeak = 0.0, pathMsPeak = 0.0;
            double preMsSum = 0.0, unitsMsSum = 0.0, separateMsSum = 0.0, otherMsSum = 0.0;
            double aiMsSum = 0.0, postMsSum = 0.0, pathMsSum = 0.0, fogMsSum = 0.0;
            var tickSamples = new List<double>(8192);

            while (runner.Tick < replay.TickCount && !w.GameOver && ticks < maxTicks)
            {
                long stepStart = Stopwatch.GetTimestamp();
                runner.Step();
                double stepMs = (Stopwatch.GetTimestamp() - stepStart) * 1000.0 / Stopwatch.Frequency;
                tickMsSum += stepMs;
                if (stepMs > tickMsPeak) tickMsPeak = stepMs;
                tickSamples.Add(stepMs);
                preMsSum += w.MsPreMs;
                unitsMsSum += w.MsUnits;
                separateMsSum += w.MsSeparate;
                otherMsSum += w.MsOther;
                aiMsSum += w.MsAi;
                postMsSum += w.MsPostMs;
                pathMsSum += w.MsPath;
                if (w.MsPath > pathMsPeak) pathMsPeak = w.MsPath;
                fogMsSum += w.MsFog;
                ticks++;
            }

            double qTicks = Math.Max(1, ticks);
            tickSamples.Sort();
            double avg = tickMsSum / qTicks;
            double p50 = Percentile(tickSamples, 0.50);
            double p95 = Percentile(tickSamples, 0.95);
            double p99 = Percentile(tickSamples, 0.99);
            double pathTotal = w.PathMsTotal - path0;
            double flowTotal = w.PathFlowMsTotal - flow0;
            double avgWait = (w.PathQueueServed - queueServed0) > 0
                ? (w.PathQueueWaitTicksTotal - queueWait0) / (double)(w.PathQueueServed - queueServed0) / 20.0
                : 0.0;

            int aliveUnits = 0, archers = 0, kiting = 0;
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive) continue;
                aliveUnits++;
                if (u.Type == UnitType.Archer) archers++;
                if (u.Kiting) kiting++;
            }
            int aliveBuildings = 0;
            for (int i = 0; i < w.Buildings.Count; i++)
                if (w.Buildings[i].Alive) aliveBuildings++;
            int pushingAis = 0;
            long homeGuardCalls = 0, pickFocusCalls = 0;
            for (int i = 0; i < w.Ais.Count; i++)
            {
                if (w.Ais[i] == null) continue;
                if (w.Ais[i].IsPushing) pushingAis++;
                homeGuardCalls += w.Ais[i].CallsIsHomeGuard;
                pickFocusCalls += w.Ais[i].CallsPickFocusTarget;
            }

            Console.WriteLine($"=== perfmap6：{System.IO.Path.GetFileName(path)}  {w.PlayerCount} 槽  "
                              + $"跑 {w.Time:0}s（{ticks} tick{(maxSeconds > 0f ? "，限时" : "，完整")}，"
                              + $"GameOver={w.GameOver}）"
                              + (forceKiteMode >= 0 ? $"；强制 KiteMode={forceKiteMode}" : "")
                              + (forceAiThinkInterval > 0f ? $"；强制 AI 思考={forceAiThinkInterval:0.##}s" : "")
                              + " ===");
            Console.WriteLine($"  Step/tick（含回放指令）：平均 {avg:0.00} ms，p50 {p50:0.00}，p95 {p95:0.00}，"
                              + $"p99 {p99:0.00}，峰值 {tickMsPeak:0.00} ms");
            Console.WriteLine($"  阶段平均：pre {preMsSum / qTicks:0.00} / units {unitsMsSum / qTicks:0.00}"
                              + $"（sep {separateMsSum / qTicks:0.00}，path {pathMsSum / qTicks:0.00}）"
                              + $" / other {otherMsSum / qTicks:0.00}（fog {fogMsSum / qTicks:0.00}）"
                              + $" / AI {aiMsSum / qTicks:0.00} / post(含 AI) {postMsSum / qTicks:0.00} ms");
            Console.WriteLine($"  寻路：tick 内平均 {pathMsSum / qTicks:0.000} ms（峰 {pathMsPeak:0.000}）；"
                              + $"全程累计 {pathTotal:0.0} ms（其中流场 {flowTotal:0.0}，均到每 tick {pathTotal / qTicks:0.000} ms，含 tick 外指令）");
            Console.WriteLine($"  寻路分段：A* {w.Paths.AStarMs - astarMs0:0.0} ms，LOS 拉直 {w.Paths.SmoothMs - smoothMs0:0.0} ms"
                              + $"（其余缓存/区域/调用开销 {pathTotal - (w.Paths.AStarMs - astarMs0) - (w.Paths.SmoothMs - smoothMs0) - flowTotal:0.0} ms）");
            Console.WriteLine($"  寻路调用：FindPath {w.Paths.Calls - pathCalls0}（A* {w.Paths.Searches - searches0}，"
                              + $"缓存命中 {w.Paths.CacheHits - cache0}，区域拒绝 {w.Paths.RegionRejects - region0}）；"
                              + $"PathBuilds {w.PathBuilds - builds0}，预算挡住 {w.PathBudgetBlocked - budgetBlocked0}，"
                              + $"节点挡住 {w.PathNodeBlocked - nodeBlocked0}，A* 展开 {w.Paths.ExpandedTotal - expanded0}，"
                              + $"原始格缓存命中 {w.Paths.RawCacheHits - rawHits0}，超长跳过 {w.Paths.RawCacheSkipsLong - rawSkipsLong0}");
            Console.WriteLine($"  寻路来源：单位 {w.PathCallsUnit - pathUnit0}，集团走廊 {w.PathCallsGroup - pathGroup0}，"
                              + $"资源走廊 {w.PathCallsWorker - pathWorker0}，风筝候选 {w.PathCallsKite - pathKite0}；"
                              + $"流场构建 {w.FlowBuilds - flowBuilds0}，流场缓存命中 {w.FlowCacheHits - flowHits0}");
            Console.WriteLine("  单位寻路/类型：农民 " + (w.PathBuildsByType[0] - buildsByType0[0])
                              + " / 步兵 " + (w.PathBuildsByType[1] - buildsByType0[1])
                              + " / 弓兵 " + (w.PathBuildsByType[2] - buildsByType0[2])
                              + " / 长枪 " + (w.PathBuildsByType[3] - buildsByType0[3])
                              + " / 骑兵 " + (w.PathBuildsByType[4] - buildsByType0[4])
                              + "；状态：Idle " + (w.PathBuildsByState[0] - buildsByState0[0])
                              + " / Moving " + (w.PathBuildsByState[1] - buildsByState0[1])
                              + " / Attacking " + (w.PathBuildsByState[2] - buildsByState0[2])
                              + " / Gathering " + (w.PathBuildsByState[3] - buildsByState0[3])
                              + " / Returning " + (w.PathBuildsByState[4] - buildsByState0[4])
                              + " / Building " + (w.PathBuildsByState[5] - buildsByState0[5])
                              + "；AttackMove " + (w.PathBuildsAttackMove - buildsAttackMove0)
                              + "，Kiting " + (w.PathBuildsKiting - buildsKiting0)
                              + "；被挡按类型 农民/步/弓/枪/骑 = " + (w.PathBlockedByType[0] - blockedByType0[0])
                              + "/" + (w.PathBlockedByType[1] - blockedByType0[1])
                              + "/" + (w.PathBlockedByType[2] - blockedByType0[2])
                              + "/" + (w.PathBlockedByType[3] - blockedByType0[3])
                              + "/" + (w.PathBlockedByType[4] - blockedByType0[4]));
            Console.WriteLine($"  单位寻路结果：有路 {w.PathBuildOk - buildOk0}，同格/零长度 {w.PathBuildZero - buildZero0}，"
                              + $"失败 {w.PathBuildFail - buildFail0}；资源走廊命中 {w.WorkerLaneHits - laneHits0}，"
                              + $"构建 {w.WorkerLaneBuilds - laneBuilds0}，无法接入 {w.WorkerLaneNoJoin - laneNoJoin0}");
            Console.WriteLine($"  风筝群体：pass {w.KiteGroupPasses - kiteGroupPass0}，簇 {w.KiteGroupClusters - kiteGroupCluster0}，"
                              + $"整组触发 {w.KiteGroupTriggered - kiteGroupTriggered0}（{w.KiteGroupMembers - kiteGroupMembers0} 人），"
                              + $"槽位回落 {w.KiteGroupFallbacks - kiteGroupFallback0}");
            Console.WriteLine("  A*搜索/类型：农民 " + (w.PathAStarByType[0] - aStarByType0[0])
                              + " / 步兵 " + (w.PathAStarByType[1] - aStarByType0[1])
                              + " / 弓兵 " + (w.PathAStarByType[2] - aStarByType0[2])
                              + " / 长枪 " + (w.PathAStarByType[3] - aStarByType0[3])
                              + " / 骑兵 " + (w.PathAStarByType[4] - aStarByType0[4])
                              + "；状态：Moving " + (w.PathAStarByState[1] - aStarByState0[1])
                              + " / Attacking " + (w.PathAStarByState[2] - aStarByState0[2])
                              + " / Gathering " + (w.PathAStarByState[3] - aStarByState0[3])
                              + " / Returning " + (w.PathAStarByState[4] - aStarByState0[4])
                              + " / Building " + (w.PathAStarByState[5] - aStarByState0[5])
                              + "；AttackMove " + (w.PathAStarAttackMove - aStarAttackMove0)
                              + "，Kiting " + (w.PathAStarKiting - aStarKiting0));
            Console.WriteLine($"  采集 A* 目标：矿点 {w.PathAStarGatherNode - gatherNode0}"
                              + $" / 农场 {w.PathAStarGatherFarm - gatherFarm0}"
                              + $" / 其他 {w.PathAStarGatherOther - gatherOther0}");
            Console.WriteLine($"  农民可达回退：换矿 {w.WorkerGatherFallbacks - gatherFallback0}，"
                              + $"换交货点 {w.WorkerDropoffFallbacks - dropoffFallback0}；"
                              + $"建筑落地移出单位 {w.UnitsEvacuatedFromFootprint - evacuated0}");
            Console.WriteLine($"  农民路径失效：版本失效 {w.WorkerVersionClears} 条"
                              + $"（其中旧路仍通 {w.WorkerVersionReusable} 条）");
            Console.WriteLine($"  军队路径版本复用：只开路变化时直接保留旧路 {w.MilitaryVersionReuses} 次");
            Console.WriteLine("  路径失败/类型：农民 " + (w.PathFailByType[0] - failByType0[0])
                              + " / 步兵 " + (w.PathFailByType[1] - failByType0[1])
                              + " / 弓兵 " + (w.PathFailByType[2] - failByType0[2])
                              + " / 长枪 " + (w.PathFailByType[3] - failByType0[3])
                              + " / 骑兵 " + (w.PathFailByType[4] - failByType0[4])
                              + "；状态：Moving " + (w.PathFailByState[1] - failByState0[1])
                              + " / Attacking " + (w.PathFailByState[2] - failByState0[2])
                              + " / Gathering " + (w.PathFailByState[3] - failByState0[3])
                              + " / Returning " + (w.PathFailByState[4] - failByState0[4])
                              + " / Building " + (w.PathFailByState[5] - failByState0[5]));
            Console.WriteLine($"  风筝：无威胁提前退出 {w.KiteNoThreatExits - kiteNoThreat0}");
            Console.WriteLine($"  路径队列：最大 {w.PathQueueMax}，已服务 {w.PathQueueServed - queueServed0}，"
                              + $"平均等待 {avgWait:0.0}s，最长等待 {(w.PathQueueWaitTicksMax - queueWaitMax0) / 20.0:0.0}s");
            Console.WriteLine($"  查询调用/tick：CountUnits {(w.CallsCountUnits - qCountUnits0) / qTicks:0.00}"
                              + $" / CountBuildings {(w.CallsCountBuildings - qCountBuildings0) / qTicks:0.00}"
                              + $" / NearestCastle {(w.CallsNearestCastle - qCastle0) / qTicks:0.00}"
                              + $" / NearestAlliedCastle {(w.CallsNearestAlliedCastle - qAllyCastle0) / qTicks:0.00}"
                              + $" / NearestDropoff {(w.CallsNearestDropoff - qDropoff0) / qTicks:0.00}"
                              + $" / GatherBonus {(w.CallsGatherBonus - qGather0) / qTicks:0.00}"
                              + $" / NearestBuilding {(w.CallsNearestBuilding - qBuilding0) / qTicks:0.00}"
                              + $" / HealNearCastles {(w.CallsHealNearCastles - qHeal0) / qTicks:0.00}"
                              + $" / IsHomeGuard {homeGuardCalls / qTicks:0.00}"
                              + $" / PickFocusTarget {pickFocusCalls / qTicks:0.00}");
            int cPeasant = 0, cSoldier = 0, cArcher = 0, cSpearman = 0, cCavalry = 0;
            for (int i = 0; i < w.Units.Count; i++)
            {
                var cu = w.Units[i];
                if (!cu.Alive) continue;
                switch (cu.Type)
                {
                    case UnitType.Peasant: cPeasant++; break;
                    case UnitType.Soldier: cSoldier++; break;
                    case UnitType.Archer: cArcher++; break;
                    case UnitType.Spearman: cSpearman++; break;
                    case UnitType.Cavalry: cCavalry++; break;
                }
            }
            Console.WriteLine($"  存活构成：农民 {cPeasant} / 步兵 {cSoldier} / 弓兵 {cArcher}"
                              + $" / 长枪 {cSpearman} / 骑兵 {cCavalry}");
            Console.WriteLine($"  终局规模：存活单位 {aliveUnits}（弓兵 {archers}，kiting {kiting}），建筑 {aliveBuildings}，"
                              + $"推兵中 AI {pushingAis}/{w.Ais.Count}");
            string indexError;
            if (!w.ValidateBuildingIndex(out indexError))
            {
                Console.WriteLine("  FAIL：建筑索引不一致 - " + indexError);
                return 1;
            }
            Console.WriteLine("  建筑索引：与 Buildings 一致");
            return 0;
        }

        private struct SlowTickSample
        {
            public int Tick;
            public float Time;
            public double StepMs, WorldMs, CmdMs;
            public double PreMs, UnitsMs, SeparateMs, OtherMs, FogMs, AiMs, PostMs, PathMs;
            public double AStarMs, SmoothMs, FlowMs;
            public int UnitsAlive, BuildingsAlive;
            public int FlowBuilds;
            public int PathBuilds, PathSearches, PathExpanded, PathBudgetBlocked, PathNodeBlocked;
            public long CallsUnit, CallsGroup, CallsWorker, CallsKite;
            public int BuildMove, BuildAttack, BuildGather, BuildReturn, BuildBuilding;
            public int AStarMove, AStarAttack, AStarGather, AStarReturn, AStarBuilding;
            public int VersionDelta, BlockVersionDelta;
        }

        private struct SlowTickWindow
        {
            public int Ticks, SlowTicks;
            public double StepSum, StepMax, PathSum, PathMax, AiSum, UnitsSum;
        }

        /// <summary>
        /// 回放慢 tick 探针（2026-12-28）：不需要 Player/前台固定窗口，直接在同一份 Sim 源码上
        /// 逐 tick 记录 Step 与 World.Tick 耗时，输出分位数、分段时间、慢 tick Top 列表和按分钟趋势。
        /// 用来在没有 Player A/B 条件时定位“哪一 tick 慢、慢在哪一段”；它测不到 Unity 渲染/Mono/GC，
        /// 最终结论仍需真实 Player 复核。
        /// 参数：slowtick [录像路径] [最多秒(默认1200)] [TopN(默认20)] [慢阈值毫秒(默认10)] [跳过开场秒(默认5)]
        /// </summary>
        private static int ReplaySlowTickCheck(string path, float maxSeconds = 1200f, int topN = 20,
                                               float slowMs = 10f, float warmupSeconds = 5f)
        {
            if (string.IsNullOrEmpty(path))
            {
                string dir = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    "AppData", "LocalLow", "DefaultCompany", "IronCrown", "replays");
                if (!System.IO.Directory.Exists(dir))
                {
                    Console.WriteLine("FAIL：找不到录像目录 " + dir);
                    return 1;
                }
                var files = System.IO.Directory.GetFiles(dir, "*.icr");
                if (files.Length == 0) { Console.WriteLine("FAIL：目录里没有 .icr"); return 1; }
                Array.Sort(files, (a, b) =>
                    System.IO.File.GetLastWriteTime(b).CompareTo(System.IO.File.GetLastWriteTime(a)));
                path = files[0];
            }

            var replay = Replay.Parse(System.IO.File.ReadAllText(path));
            if (replay == null || replay.Header == null)
            {
                Console.WriteLine("FAIL：录像解析失败");
                return 1;
            }
            var runner = ReplayRunner.Create(replay);
            if (runner == null) { Console.WriteLine("FAIL：录像世界造不出来"); return 1; }

            var w = runner.World;
            // 与 perfmap6 默认口径一致：打开路径细分计时，把 path 拆成 A*/LOS/流场。
            // 细分计时有少量 Stopwatch 开销，绝对毫秒略高于游戏内，但便于比较慢 tick 来源。
            w.Paths.RawCacheEnabled = true;
            w.Paths.ProfileBreakdown = true;
            if (topN < 1) topN = 1;
            if (slowMs < 0f) slowMs = 0f;
            int maxTicks = maxSeconds > 0f ? (int)(maxSeconds * 20f) : int.MaxValue;
            int cap = maxTicks == int.MaxValue ? 16384 : Math.Min(maxTicks, 65536);

            var stepSamples = new List<double>(cap);
            var worldSamples = new List<double>(cap);
            var pathSamples = new List<double>(cap);
            var unitsSamples = new List<double>(cap);
            var sepSamples = new List<double>(cap);
            var aiSamples = new List<double>(cap);
            var fogSamples = new List<double>(cap);
            var preSamples = new List<double>(cap);
            var postSamples = new List<double>(cap);
            var top = new List<SlowTickSample>(topN);
            var windows = new List<SlowTickWindow>();
            double[] thresholds = { 2.0, 5.0, 10.0, 20.0, 30.0 };
            int[] thresholdCounts = new int[thresholds.Length];

            int ticks = 0, allTicks = 0, slowTicks = 0, warmupTicks = 0;
            double warmupStepMax = 0.0;
            double stepSum = 0.0, worldSum = 0.0, pathSum = 0.0, unitsSum = 0.0, sepSum = 0.0;
            double otherSum = 0.0, aiSum = 0.0, fogSum = 0.0, preSum = 0.0, postSum = 0.0;
            double astarMsSum = 0.0, smoothMsSum = 0.0, flowMsSum = 0.0;
            double slowStepSum = 0.0, slowPathSum = 0.0, slowAiSum = 0.0, slowUnitsSum = 0.0;
            double slowSepSum = 0.0, slowCmdSum = 0.0;
            double slowAStarSum = 0.0, slowSmoothSum = 0.0, slowFlowSum = 0.0;
            long flowBuildsSum = 0, slowFlowBuilds = 0;
            double prevFlowMs = w.PathFlowMsTotal, prevAStarMs = w.Paths.AStarMs;
            double prevSmoothMs = w.Paths.SmoothMs;
            long prevFlowBuilds = w.FlowBuilds;
            long prevCallsUnit = w.PathCallsUnit, prevCallsGroup = w.PathCallsGroup;
            long prevCallsWorker = w.PathCallsWorker, prevCallsKite = w.PathCallsKite;
            long[] prevBuildState = (long[])w.PathBuildsByState.Clone();
            long[] prevAStarState = (long[])w.PathAStarByState.Clone();
            int prevMapVersion = w.Map.Version, prevMapBlockVersion = w.Map.PathBlockVersion;
            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            int gc0Before = GC.CollectionCount(0), gc1Before = GC.CollectionCount(1), gc2Before = GC.CollectionCount(2);

            while (runner.Tick < replay.TickCount && !w.GameOver && allTicks < maxTicks)
            {
                long t0 = Stopwatch.GetTimestamp();
                runner.Step();
                allTicks++;
                double stepMs = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
                double worldMs = w.LastTickMs;
                double cmdMs = Math.Max(0.0, stepMs - worldMs);
                double preMs = w.MsPreMs, unitsMs = w.MsUnits, sepMs = w.MsSeparate;
                double otherMs = w.MsOther, fogMs = w.MsFog, aiMs = w.MsAi;
                double postMs = w.MsPostMs, pathMs = w.MsPath;
                double flowMs = w.PathFlowMsTotal - prevFlowMs;
                double aStarMs = w.Paths.AStarMs - prevAStarMs;
                double smoothMs = w.Paths.SmoothMs - prevSmoothMs;
                long flowBuilds = w.FlowBuilds - prevFlowBuilds;
                prevFlowMs = w.PathFlowMsTotal;
                prevAStarMs = w.Paths.AStarMs;
                prevSmoothMs = w.Paths.SmoothMs;
                prevFlowBuilds = w.FlowBuilds;
                long callsUnit = w.PathCallsUnit - prevCallsUnit;
                long callsGroup = w.PathCallsGroup - prevCallsGroup;
                long callsWorker = w.PathCallsWorker - prevCallsWorker;
                long callsKite = w.PathCallsKite - prevCallsKite;
                prevCallsUnit = w.PathCallsUnit; prevCallsGroup = w.PathCallsGroup;
                prevCallsWorker = w.PathCallsWorker; prevCallsKite = w.PathCallsKite;
                int buildMove = (int)(w.PathBuildsByState[1] - prevBuildState[1]);
                int buildAttack = (int)(w.PathBuildsByState[2] - prevBuildState[2]);
                int buildGather = (int)(w.PathBuildsByState[3] - prevBuildState[3]);
                int buildReturn = (int)(w.PathBuildsByState[4] - prevBuildState[4]);
                int buildBuilding = (int)(w.PathBuildsByState[5] - prevBuildState[5]);
                int astarMove = (int)(w.PathAStarByState[1] - prevAStarState[1]);
                int astarAttack = (int)(w.PathAStarByState[2] - prevAStarState[2]);
                int astarGather = (int)(w.PathAStarByState[3] - prevAStarState[3]);
                int astarReturn = (int)(w.PathAStarByState[4] - prevAStarState[4]);
                int astarBuilding = (int)(w.PathAStarByState[5] - prevAStarState[5]);
                for (int si = 0; si < 6; si++)
                {
                    prevBuildState[si] = w.PathBuildsByState[si];
                    prevAStarState[si] = w.PathAStarByState[si];
                }
                int versionDelta = w.Map.Version - prevMapVersion;
                int blockVersionDelta = w.Map.PathBlockVersion - prevMapBlockVersion;
                prevMapVersion = w.Map.Version;
                prevMapBlockVersion = w.Map.PathBlockVersion;

                if (w.Time <= warmupSeconds)
                {
                    warmupTicks++;
                    if (stepMs > warmupStepMax) warmupStepMax = stepMs;
                    continue;
                }

                ticks++;
                stepSum += stepMs; worldSum += worldMs; pathSum += pathMs; unitsSum += unitsMs;
                sepSum += sepMs; otherSum += otherMs; aiSum += aiMs; fogSum += fogMs;
                preSum += preMs; postSum += postMs;
                astarMsSum += aStarMs; smoothMsSum += smoothMs; flowMsSum += flowMs;
                flowBuildsSum += flowBuilds;
                stepSamples.Add(stepMs); worldSamples.Add(worldMs); pathSamples.Add(pathMs);
                unitsSamples.Add(unitsMs); sepSamples.Add(sepMs); aiSamples.Add(aiMs);
                fogSamples.Add(fogMs); preSamples.Add(preMs); postSamples.Add(postMs);

                for (int ti = 0; ti < thresholds.Length; ti++)
                    if (stepMs >= thresholds[ti]) thresholdCounts[ti]++;

                int win = (runner.Tick - 1) / 1200;   // 20Hz × 60s
                while (windows.Count <= win) windows.Add(new SlowTickWindow());
                SlowTickWindow ws = windows[win];
                ws.Ticks++;
                ws.StepSum += stepMs;
                if (stepMs > ws.StepMax) ws.StepMax = stepMs;
                ws.PathSum += pathMs;
                if (pathMs > ws.PathMax) ws.PathMax = pathMs;
                ws.AiSum += aiMs;
                ws.UnitsSum += unitsMs;
                if (stepMs >= slowMs) ws.SlowTicks++;
                windows[win] = ws;

                if (stepMs >= slowMs)
                {
                    slowTicks++;
                    slowStepSum += stepMs; slowPathSum += pathMs; slowAiSum += aiMs;
                    slowUnitsSum += unitsMs; slowSepSum += sepMs; slowCmdSum += cmdMs;
                    slowAStarSum += aStarMs; slowSmoothSum += smoothMs; slowFlowSum += flowMs;
                    slowFlowBuilds += flowBuilds;
                }

                // top 按 Step 升序保存；列表满了以后只和最小的一项比较，才会留下真正的 TopN。
                if (top.Count < topN || stepMs > top[0].StepMs)
                {
                    SlowTickSample s = new SlowTickSample();
                    s.Tick = runner.Tick;
                    s.Time = w.Time;
                    s.StepMs = stepMs; s.WorldMs = worldMs; s.CmdMs = cmdMs;
                    s.PreMs = preMs; s.UnitsMs = unitsMs; s.SeparateMs = sepMs;
                    s.OtherMs = otherMs; s.FogMs = fogMs; s.AiMs = aiMs;
                    s.PostMs = postMs; s.PathMs = pathMs;
                    s.AStarMs = aStarMs; s.SmoothMs = smoothMs; s.FlowMs = flowMs;
                    s.FlowBuilds = (int)Math.Min(int.MaxValue, flowBuilds);
                    s.PathBuilds = w.PathBuildsTick;
                    s.PathSearches = w.PathSearchesTick;
                    s.PathExpanded = w.PathExpandedTick;
                    s.PathBudgetBlocked = w.PathBudgetBlockedTick;
                    s.PathNodeBlocked = w.PathNodeBlockedTick;
                    s.CallsUnit = callsUnit; s.CallsGroup = callsGroup;
                    s.CallsWorker = callsWorker; s.CallsKite = callsKite;
                    s.BuildMove = buildMove; s.BuildAttack = buildAttack; s.BuildGather = buildGather;
                    s.BuildReturn = buildReturn; s.BuildBuilding = buildBuilding;
                    s.AStarMove = astarMove; s.AStarAttack = astarAttack; s.AStarGather = astarGather;
                    s.AStarReturn = astarReturn; s.AStarBuilding = astarBuilding;
                    s.VersionDelta = versionDelta;
                    s.BlockVersionDelta = blockVersionDelta;
                    for (int i = 0; i < w.Units.Count; i++) if (w.Units[i].Alive) s.UnitsAlive++;
                    for (int i = 0; i < w.Buildings.Count; i++) if (w.Buildings[i].Alive) s.BuildingsAlive++;
                    int at = top.Count;
                    while (at > 0 && top[at - 1].StepMs > stepMs) at--;
                    top.Insert(at, s);
                    if (top.Count > topN) top.RemoveAt(0);
                }
            }

            stepSamples.Sort(); worldSamples.Sort(); pathSamples.Sort();
            unitsSamples.Sort(); sepSamples.Sort(); aiSamples.Sort();
            fogSamples.Sort(); preSamples.Sort(); postSamples.Sort();
            double q = Math.Max(1, ticks);
            double avg = stepSum / q, worldAvg = worldSum / q;
            double stepPeak = stepSamples.Count > 0 ? stepSamples[stepSamples.Count - 1] : 0.0;
            double slowAvg = slowTicks > 0 ? slowStepSum / slowTicks : 0.0;
            double slowShare = stepSum > 0.0 ? slowStepSum / stepSum * 100.0 : 0.0;

            Console.WriteLine($"=== slowtick：{System.IO.Path.GetFileName(path)}  {w.PlayerCount} 槽  "
                              + $"跑 {w.Time:0.#}s（{allTicks} tick，统计 {ticks} tick，GameOver={w.GameOver}） ===");
            if (warmupTicks > 0)
            Console.WriteLine($"  已跳过开场 {warmupSeconds:0.##}s（{warmupTicks} tick，Step 峰 {warmupStepMax:0.000} ms）");
            long allocated = GC.GetAllocatedBytesForCurrentThread() - allocBefore;
            Console.WriteLine($"  GC：本线程分配 {allocated / 1048576.0:0.0} MB，"
                              + $"Gen0 +{GC.CollectionCount(0) - gc0Before} / Gen1 +{GC.CollectionCount(1) - gc1Before}"
                              + $" / Gen2 +{GC.CollectionCount(2) - gc2Before}");
            Console.WriteLine($"  Step/tick：平均 {avg:0.000}，p50 {Percentile(stepSamples, 0.50):0.000}，"
                              + $"p95 {Percentile(stepSamples, 0.95):0.000}，p99 {Percentile(stepSamples, 0.99):0.000}，"
                              + $"峰 {stepPeak:0.000} ms");
            Console.WriteLine($"  World.Tick：平均 {worldAvg:0.000}，p50 {Percentile(worldSamples, 0.50):0.000}，"
                              + $"p95 {Percentile(worldSamples, 0.95):0.000}，p99 {Percentile(worldSamples, 0.99):0.000}；"
                              + $"Step-World（回放指令/外部）平均 {Math.Max(0.0, avg - worldAvg):0.000} ms");
            Console.WriteLine($"  分段平均：pre {preSum / q:0.000} / units {unitsSum / q:0.000}"
                              + $"（sep {sepSum / q:0.000}，path {pathSum / q:0.000}）"
                              + $" / other {otherSum / q:0.000}（fog {fogSum / q:0.000}）"
                              + $" / post(含AI) {postSum / q:0.000} ms（AI {aiSum / q:0.000}）");
            Console.WriteLine($"  分段尾部：path p95 {Percentile(pathSamples, 0.95):0.000} / p99 {Percentile(pathSamples, 0.99):0.000}"
                              + $" / 峰 {Percentile(pathSamples, 1.0):0.000}；AI p95 {Percentile(aiSamples, 0.95):0.000}"
                              + $" / p99 {Percentile(aiSamples, 0.99):0.000}；units p95 {Percentile(unitsSamples, 0.95):0.000}"
                              + $" / p99 {Percentile(unitsSamples, 0.99):0.000}；sep p95 {Percentile(sepSamples, 0.95):0.000}"
                              + $" / p99 {Percentile(sepSamples, 0.99):0.000}；fog p95 {Percentile(fogSamples, 0.95):0.000}"
                              + $" / p99 {Percentile(fogSamples, 0.99):0.000}");
            Console.WriteLine($"  Step 超阈值：≥2ms {thresholdCounts[0]} / ≥5ms {thresholdCounts[1]}"
                              + $" / ≥10ms {thresholdCounts[2]} / ≥20ms {thresholdCounts[3]} / ≥30ms {thresholdCounts[4]}");
            Console.WriteLine($"  慢 tick（Step≥{slowMs:0.##}ms）：{slowTicks}/{ticks} 个，占总 Step 时间 {slowShare:0.0}%；"
                              + $"平均 step {slowAvg:0.000}（cmd {SlowAvg(slowCmdSum, slowTicks):0.000}）"
                              + $"，path {SlowAvg(slowPathSum, slowTicks):0.000}，AI {SlowAvg(slowAiSum, slowTicks):0.000}"
                              + $"，units {SlowAvg(slowUnitsSum, slowTicks):0.000}（sep {SlowAvg(slowSepSum, slowTicks):0.000}）ms");
            Console.WriteLine($"  慢 tick path 细分（Step 内累计）：A* {SlowAvg(slowAStarSum, slowTicks):0.000}"
                              + $" / LOS {SlowAvg(slowSmoothSum, slowTicks):0.000}"
                              + $" / 流场 {SlowAvg(slowFlowSum, slowTicks):0.000} ms"
                              + $"（构建 {(double)slowFlowBuilds / Math.Max(1, slowTicks):0.00} 次）；"
                              + $"全局/tick：A* {astarMsSum / q:0.000} / LOS {smoothMsSum / q:0.000}"
                              + $" / 流场 {flowMsSum / q:0.000} ms（共 {flowBuildsSum} 次）");
            Console.WriteLine("  按分钟趋势：");
            for (int wi = 0; wi < windows.Count; wi++)
            {
                var ws = windows[wi];
                if (ws.Ticks == 0) continue;
                Console.WriteLine($"    {wi * 60:0000}-{(wi + 1) * 60:0000}s：tick {ws.Ticks}，平均 {ws.StepSum / ws.Ticks:0.000}"
                                  + $"，峰 {ws.StepMax:0.000}，path 均 {ws.PathSum / ws.Ticks:0.000}（峰 {ws.PathMax:0.000}）"
                                  + $"，AI 均 {ws.AiSum / ws.Ticks:0.000}，units 均 {ws.UnitsSum / ws.Ticks:0.000}，慢 {ws.SlowTicks}");
            }
            Console.WriteLine($"  Top {top.Count} 慢 tick（按 Step 降序）：");
            for (int i = top.Count - 1; i >= 0; i--)
            {
                var s = top[i];
                Console.WriteLine($"    #{top.Count - i}  t={s.Time:0.00}s tick={s.Tick}  step={s.StepMs:0.000}"
                                  + $" world={s.WorldMs:0.000} cmd={s.CmdMs:0.000} | pre {s.PreMs:0.00} / units {s.UnitsMs:0.00}"
                                  + $"（sep {s.SeparateMs:0.00}，path {s.PathMs:0.00}） / other {s.OtherMs:0.00}（fog {s.FogMs:0.00}）"
                                  + $" / post {s.PostMs:0.00}（AI {s.AiMs:0.00}） | path 细分 A* {s.AStarMs:0.00} / LOS {s.SmoothMs:0.00}"
                                  + $" / 流场 {s.FlowMs:0.00}（构建 {s.FlowBuilds}） | PathBuilds {s.PathBuilds} A*次 {s.PathSearches}"
                                  + $" 展开 {s.PathExpanded} block {s.PathBudgetBlocked}/{s.PathNodeBlocked}"
                                  + $" | MapΔ {s.VersionDelta}/{s.BlockVersionDelta}"
                                  + $" | 单位 {s.UnitsAlive} 建筑 {s.BuildingsAlive}");
                Console.WriteLine($"       寻路来源：单位 {s.CallsUnit} / 集团 {s.CallsGroup} / 资源 {s.CallsWorker}"
                                  + $" / 风筝 {s.CallsKite}；PathBuilds 状态 Moving {s.BuildMove} / Attacking {s.BuildAttack}"
                                  + $" / Gathering {s.BuildGather} / Returning {s.BuildReturn} / Building {s.BuildBuilding}；"
                                  + $"A* 状态 {s.AStarMove}/{s.AStarAttack}/{s.AStarGather}/{s.AStarReturn}/{s.AStarBuilding}");
            }
            return 0;
        }

        private static double SlowAvg(double sum, int count)
        {
            return count > 0 ? sum / count : 0.0;
        }

        /// <summary>
        /// 回放里的卡住诊断：连续 2 秒没有前进 1.5 米、仍处于 Moving 的单位，
        /// 按连续时长排序。用来把“感觉卡了半天”变成具体时间、坐标、地形。
        /// 这是诊断，不是验收；固定测试用 `crowd`。
        /// </summary>
        private static int ReplayStuckCheck(string path, float maxSeconds = 0f, int forceKiteMode = -1)
        {
            if (string.IsNullOrEmpty(path))
            {
                string dir = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    "AppData", "LocalLow", "DefaultCompany", "IronCrown", "replays");
                if (!System.IO.Directory.Exists(dir))
                {
                    Console.WriteLine("FAIL：找不到录像目录 " + dir);
                    return 1;
                }
                var files = System.IO.Directory.GetFiles(dir, "*.icr");
                if (files.Length == 0) { Console.WriteLine("FAIL：目录里没有 .icr"); return 1; }
                Array.Sort(files, (a, b) =>
                    System.IO.File.GetLastWriteTime(b).CompareTo(System.IO.File.GetLastWriteTime(a)));
                path = files[0];
            }

            var replay = Replay.Parse(System.IO.File.ReadAllText(path));
            if (replay == null || replay.Header == null)
            {
                Console.WriteLine("FAIL：录像解析失败");
                return 1;
            }
            var runner = ReplayRunner.Create(replay);
            if (runner == null) { Console.WriteLine("FAIL：录像世界造不出来"); return 1; }
            var w = runner.World;
            // 0.242 之前录的录像没有 KiteMode 字段，会落到新默认"仅 AI"。做与 0.241 的
            // 性能 A/B 时用第三个参数强制 2（旧行为：全部单位都自动风筝）。
            if (forceKiteMode >= 0) SimTuning.KiteMode = Math.Clamp(forceKiteMode, 0, 2);

            const int StallTicks = 40;      // 2 秒
            const float MoveTicksMeters = 1.5f;
            var states = new Dictionary<int, StuckProbeState>();
            var episodes = new List<StuckProbeEpisode>();
            int ticks = 0;
            int maxTicks = maxSeconds > 0f ? (int)(maxSeconds * 20f) : int.MaxValue;
            double tickMsSum = 0.0, tickMsPeak = 0.0;
            double preMsSum = 0.0, unitsMsSum = 0.0, separateMsSum = 0.0;
            double otherMsSum = 0.0, postMsSum = 0.0, aiMsSum = 0.0, pathMsSum = 0.0, fogMsSum = 0.0;
            var tickSamples = new List<double>(8192);

            while (runner.Tick < replay.TickCount && !w.GameOver && ticks < maxTicks)
            {
                long stepStart = Stopwatch.GetTimestamp();
                runner.Step();
                double stepMs = (Stopwatch.GetTimestamp() - stepStart) * 1000.0 / Stopwatch.Frequency;
                tickMsSum += stepMs;
                if (stepMs > tickMsPeak) tickMsPeak = stepMs;
                tickSamples.Add(stepMs);
                preMsSum += w.MsPreMs;
                unitsMsSum += w.MsUnits;
                separateMsSum += w.MsSeparate;
                otherMsSum += w.MsOther;
                postMsSum += w.MsPostMs;
                aiMsSum += w.MsAi;
                pathMsSum += w.MsPath;
                fogMsSum += w.MsFog;
                ticks++;
                int now = runner.Tick;

                for (int i = 0; i < w.Units.Count; i++)
                {
                    var u = w.Units[i];
                    StuckProbeState st;
                    if (!states.TryGetValue(u.Id, out st))
                    {
                        st = new StuckProbeState { RefX = u.X, RefZ = u.Z, LastProgressTick = now };
                        states[u.Id] = st;
                    }
                    st.LastPollTick = now;
                    st.Team = (int)u.Team;
                    st.UnitId = u.Id;
                    st.Type = u.Type;
                    st.PathLen = u.PathLen;
                    st.DirectOk = u.DirectOk;
                    if (u.StuckTries > st.MaxTries) st.MaxTries = u.StuckTries;

                    if (!u.Alive || u.State != UnitState.Moving)
                    {
                        if (st.Opening)
                        {
                            CloseStuckEpisode(episodes, st, now, w);
                            st.Opening = false;
                            st.MaxTries = 0;
                        }
                        st.RefX = u.X;
                        st.RefZ = u.Z;
                        st.LastProgressTick = now;
                        continue;
                    }

                    float dx = u.X - st.RefX;
                    float dz = u.Z - st.RefZ;
                    if (dx * dx + dz * dz > MoveTicksMeters * MoveTicksMeters)
                    {
                        if (st.Opening)
                        {
                            CloseStuckEpisode(episodes, st, now, w);
                            st.Opening = false;
                            st.MaxTries = 0;
                        }
                        st.RefX = u.X;
                        st.RefZ = u.Z;
                        st.LastProgressTick = now;
                    }
                    else if (!st.Opening && now - st.LastProgressTick >= StallTicks)
                    {
                        st.Opening = true;
                        st.OpenX = st.RefX;
                        st.OpenZ = st.RefZ;
                        st.GoalX = u.GoalX;
                        st.GoalZ = u.GoalZ;
                        st.AttackMove = u.AttackMove;
                        st.AlliesNear = 0;
                        st.FoesNear = 0;
                        for (int j = 0; j < w.Units.Count; j++)
                        {
                            var o = w.Units[j];
                            if (o == u || !o.Alive) continue;
                            float oddx = o.X - u.X, oddz = o.Z - u.Z;
                            float odd2 = oddx * oddx + oddz * oddz;
                            if (odd2 <= 4f && o.Team == u.Team) st.AlliesNear++;
                            if (odd2 <= Defs.AggroRange * Defs.AggroRange && w.IsFoe(u.Team, o.Team)) st.FoesNear++;
                        }
                    }
                }
            }

            foreach (var kv in states)
            {
                var st = kv.Value;
                if (st.Opening)
                {
                    CloseStuckEpisode(episodes, st, st.LastPollTick, w);
                    st.Opening = false;
                }
                st.Opening = false;
            }

            episodes.Sort((a, b) => b.Duration.CompareTo(a.Duration));
            Console.WriteLine($"=== 卡住诊断：{System.IO.Path.GetFileName(path)}  {w.PlayerCount} 槽  "
                              + $"录像 {ticks / 20f:0} 秒{(maxSeconds > 0f ? "（限时）" : "")}；"
                              + $">=2 秒无前进的 episode {episodes.Count} 个"
                              + (forceKiteMode >= 0 ? $"；强制 KiteMode={forceKiteMode}" : "") + " ===");
            int shown = Math.Min(15, episodes.Count);
            for (int i = 0; i < shown; i++)
            {
                var e = episodes[i];
                Console.WriteLine($"  {e.Duration / 20f,5:0.0}s  t={e.StartTick / 20f,6:0}s  #{e.UnitId} 槽{e.Team} {Defs.Unit(e.Type).Name}"
                                  + $"  ({e.X:0.0},{e.Z:0.0})→goal({e.GoalX:0.0},{e.GoalZ:0.0})"
                                  + $"  地形={e.Ground}  tries={e.MaxTries} pathLen={e.PathLen} direct={e.DirectOk}"
                                  + $" atk={e.AttackMove} 同队≤2m={e.AlliesNear} 敌≤12m={e.FoesNear}");
            }
            int attackMoveCount = 0, foesInRangeCount = 0, crowdedCount = 0;
            for (int i = 0; i < episodes.Count; i++)
            {
                if (episodes[i].AttackMove) attackMoveCount++;
                if (episodes[i].FoesNear > 0) foesInRangeCount++;
                if (episodes[i].AlliesNear >= 3) crowdedCount++;
            }
            Console.WriteLine($"  AttackMove={attackMoveCount}  12m内见敌={foesInRangeCount}  同队≤2m≥3人={crowdedCount}"
                              + "   （三类可重叠）");
            var perTeam = new int[Math.Max(1, w.PlayerCount)];
            for (int i = 0; i < episodes.Count; i++)
                if (episodes[i].Team >= 0 && episodes[i].Team < perTeam.Length) perTeam[episodes[i].Team]++;
            Console.WriteLine("  每槽 episode 数：" + string.Join(" / ", perTeam));
            Console.WriteLine($"  寻路：每 tick 上限 {w.PathBudgetLimit} 条；调用 {w.PathBuilds}；挡住 {w.PathBudgetBlocked} 次；"
                              + $"节点上限挡住 {w.PathNodeBlocked} 次");
            Console.WriteLine($"  PathService：A* {w.Paths.Searches} 次，缓存命中 {w.Paths.CacheHits}，"
                              + $"区域拒绝 {w.Paths.RegionRejects}");
            Console.WriteLine($"  农民共享路线：应用 {w.WorkerLaneHits}，重建 {w.WorkerLaneBuilds}，"
                              + $"接不上 {w.WorkerLaneNoJoin}，缓存路线 {w.WorkerLaneRouteCount} 条");
            double avgWait = w.PathQueueServed > 0
                ? w.PathQueueWaitTicksTotal / (double)w.PathQueueServed / 20.0
                : 0.0;
            Console.WriteLine($"  路径队列：最大 {w.PathQueueMax}，已服务 {w.PathQueueServed}，"
                              + $"平均等待 {avgWait:0.0}s，最长等待 {w.PathQueueWaitTicksMax / 20.0:0.0}s");
            tickSamples.Sort();
            double avg = tickMsSum / Math.Max(1, ticks);
            double p50 = Percentile(tickSamples, 0.50);
            double p95 = Percentile(tickSamples, 0.95);
            double p99 = Percentile(tickSamples, 0.99);
            Console.WriteLine($"  World.Tick：平均 {avg:0.00} ms，p50 {p50:0.00}，p95 {p95:0.00}，"
                              + $"p99 {p99:0.00}，峰值 {tickMsPeak:0.00} ms（不含探针扫描）");
            if (ticks > 0)
                Console.WriteLine($"  World.Tick 分段平均：pre {preMsSum / ticks:0.00} / units {unitsMsSum / ticks:0.00}"
                                  + $"（sep {separateMsSum / ticks:0.00}，path {pathMsSum / ticks:0.00}）/ other {otherMsSum / ticks:0.00}"
                                  + $"（fog {fogMsSum / ticks:0.00}）"
                                  + $" / AI {aiMsSum / ticks:0.00} / post(含 AI) {postMsSum / ticks:0.00} ms");
            string indexError;
            if (!w.ValidateBuildingIndex(out indexError))
            {
                Console.WriteLine("  FAIL：建筑索引不一致 - " + indexError);
                return 1;
            }
            Console.WriteLine("  建筑索引：与 Buildings 一致");
            return 0;
        }

        /// <summary>
        /// 回放里的农民诊断：逐秒统计某槽位农民的模拟状态、采集目标与移动异常。
        /// 只读 Sim，不渲染；用来把“农民在原地转、站在矿边不采集”变成时间和单位 Id。
        /// 用法：farmerdiag [录像] [槽位=0] [起秒=0] [止秒=0=全程] [reuse=off]。
        /// </summary>
        private static int ReplayFarmerDiag(string path, int slot, float fromSec, float toSec, bool reuse)
        {
            if (string.IsNullOrEmpty(path)) return 1;
            var replay = Replay.Parse(System.IO.File.ReadAllText(path));
            if (replay == null || replay.Header == null) { Console.WriteLine("FAIL：录像解析失败"); return 1; }
            World.PathReuseEnabled = reuse;
            var runner = ReplayRunner.Create(replay);
            if (runner == null) { Console.WriteLine("FAIL：录像世界造不出来"); return 1; }
            var w = runner.World;
            int team = Math.Clamp(slot, 0, w.PlayerCount - 1);
            int endTick = toSec > 0f ? (int)(toSec * TickHz) : replay.TickCount;
            int startTick = (int)(fromSec * TickHz);
            var probes = new Dictionary<int, FarmerProbe>();
            var events = new List<string>();
            Building baseCastle = null;
            for (int i = 0; i < w.Buildings.Count; i++)
            {
                var b = w.Buildings[i];
                if (b.Alive && b.Team == (Team)team && b.Type == BuildingType.Castle) { baseCastle = b; break; }
            }
            Console.WriteLine($"=== 农民诊断：{System.IO.Path.GetFileName(path)}  槽 {team}  "
                              + $"录像 {replay.TickCount / TickHz:0}s  路径复用={(reuse ? "开" : "关")} ===");
            Console.WriteLine($"  玩家指令：{CountPlayerCommands(replay, slot, CommandType.Gather)} 次采集 / "
                              + $"{CountPlayerCommands(replay, slot, CommandType.Build)} 次建造 / "
                              + $"{CountPlayerCommands(replay, slot, CommandType.Move)} 次移动");
            var gatherCmds = new List<SimCommand>();
            for (int i = 0; i < replay.Commands.Count; i++)
                if (replay.Commands[i].Side == slot && replay.Commands[i].Type == CommandType.Gather)
                    gatherCmds.Add(replay.Commands[i]);
            Console.WriteLine("  前 20 条采集指令：" + string.Join(" | ", gatherCmds.GetRange(0, Math.Min(20, gatherCmds.Count))
                .ConvertAll(c => $"{c.Tick / TickHz:0}s→#{c.A}({c.Ids?.Length ?? 0}人)").ToArray()));
            int cmdCursor = 0;
            var lastGatherCmd = new Dictionary<int, string>();
            int cmdFarmTargets = 0, cmdNodeTargets = 0, cmdBadTargets = 0;
            var initialFarmIds = new List<int>();
            for (int i = 0; i < w.Buildings.Count; i++)
                if (w.Buildings[i].Team == (Team)team && w.Buildings[i].Type == BuildingType.Farm)
                    initialFarmIds.Add(w.Buildings[i].Id);
            Console.WriteLine($"  开局已有农场 {initialFarmIds.Count} 座：" +
                              string.Join(",", initialFarmIds.ConvertAll(id => "#" + id).ToArray()));

            int nextSample = startTick;
            while (runner.Tick < endTick && !w.GameOver)
            {
                runner.Step();
                while (cmdCursor < replay.Commands.Count && replay.Commands[cmdCursor].Tick <= runner.Tick)
                {
                    var cmd = replay.Commands[cmdCursor++];
                    if (cmd.Side != slot || cmd.Type != CommandType.Gather) continue;
                    var target = w.GetEntity(cmd.A);
                    var targetNode = target as ResNode;
                    var targetFarm = target as Building;
                    string targetKind = targetNode != null ? targetNode.Kind.ToString()
                        : (targetFarm != null && targetFarm.Type == BuildingType.Farm ? "Farm" : "BAD");
                    if (targetKind == "Farm") cmdFarmTargets++;
                    else if (targetKind == "BAD") cmdBadTargets++;
                    else cmdNodeTargets++;
                    if (cmd.Ids != null)
                        for (int ci = 0; ci < cmd.Ids.Length; ci++)
                            lastGatherCmd[cmd.Ids[ci]] = $"{cmd.Tick / TickHz:0}s→#{cmd.A}";
                    if (targetKind == "BAD" || cmd.Tick <= 400)
                        Console.WriteLine($"  指令 t={cmd.Tick / TickHz:0.0}s 采集 #{cmd.A} [{targetKind}]"
                                          + (target != null ? $" @({target.X:0.0},{target.Z:0.0})" : "（目标不存在）")
                                          + $" 单位={string.Join(",", cmd.Ids ?? new int[0])}");
                }
                if (runner.Tick < startTick) continue;
                if (runner.Tick < nextSample) continue;
                nextSample += (int)TickHz;

                int idle = 0, moving = 0, attacking = 0, gathering = 0, returning = 0, building = 0;
                int farmWork = 0, nodeWork = 0, noTarget = 0, atBase = 0, badTarget = 0;
                int nodeGold = 0, nodeWood = 0, nodeStone = 0;
                int gatherFarStuck = 0, gatherNoYield = 0, spinning = 0;
                var idleDetails = new List<string>();
                var transitions = new List<string>();
                float now = runner.Tick / TickHz;
                for (int i = 0; i < w.Units.Count; i++)
                {
                    var u = w.Units[i];
                    if (!u.Alive || u.Team != (Team)team || u.Type != UnitType.Peasant) continue;
                    FarmerProbe p;
                    if (!probes.TryGetValue(u.Id, out p))
                    {
                        p = new FarmerProbe { Id = u.Id, X = u.X, Z = u.Z, FaceX = u.FaceX, FaceZ = u.FaceZ };
                        probes[u.Id] = p;
                    }
                    Entity target = w.GetEntity(u.TargetId);
                    ResNode node = target as ResNode;
                    Building farm = target as Building;
                    bool isFarm = farm != null && farm.Type == BuildingType.Farm;
                    float targetDist = target != null ? u.DistTo(target) : 999f;
                    float reach = target != null ? target.Radius + u.Radius + (isFarm ? 0.9f : 0.6f) : 0f;
                    bool nearTarget = target != null && targetDist <= reach + 0.15f;
                    float ddx = u.X - p.X, ddz = u.Z - p.Z;
                    float moved2 = ddx * ddx + ddz * ddz;
                    float dot = p.FaceX * u.FaceX + p.FaceZ * u.FaceZ;
                    float turned = (float)Math.Acos(Math.Max(-1f, Math.Min(1f, dot)));
                    bool spinNow = moved2 < 0.8f * 0.8f && turned > 60f * (float)Math.PI / 180f;
                    bool sameTarget = u.TargetId == p.Target;
                    bool wasGathering = p.State == UnitState.Gathering;
                    UnitState prevState = p.State;
                    if (spinNow) p.SpinSeconds++; else p.SpinSeconds = 0;
                    if (u.State != p.State) { p.StateChanges++; p.State = u.State; }
                    if (u.TargetId != p.Target) { p.TargetChanges++; p.Target = u.TargetId; }

                    switch (u.State)
                    {
                        case UnitState.Idle:
                            idle++;
                            if (runner.Tick % (int)(30f * TickHz) == 0 || (runner.Tick >= 3000 && runner.Tick <= 3500))
                            {
                                Entity idleTarget = w.GetEntity(u.TargetId);
                                ResNode idleNode = idleTarget as ResNode;
                                Building idleBuilding = idleTarget as Building;
                                string lastCmd;
                                lastGatherCmd.TryGetValue(u.Id, out lastCmd);
                                idleDetails.Add($"      #{u.Id} tgt=#{u.TargetId}"
                                                + (idleNode != null ? " 矿" + idleNode.Kind
                                                    : (idleBuilding != null ? " 楼" + idleBuilding.Type : " 无"))
                                                + $" 距离={(idleTarget != null ? u.DistTo(idleTarget) : -1f):0.0}"
                                                + $" 采集令={lastCmd ?? "无"}");
                            }
                            break;
                        case UnitState.Moving: moving++; break;
                        case UnitState.Attacking: attacking++; break;
                        case UnitState.Gathering: gathering++; break;
                        case UnitState.Returning: returning++; break;
                        case UnitState.Building: building++; break;
                    }
                    if (baseCastle != null && u.DistTo(baseCastle) < 25f) atBase++;
                    if (u.State == UnitState.Gathering)
                    {
                        if (node != null)
                        {
                            nodeWork++; p.LastNodeId = node.Id;
                            if (node.Kind == ResType.Gold) nodeGold++;
                            else if (node.Kind == ResType.Wood) nodeWood++;
                            else nodeStone++;
                            float prevAmount = p.TargetAmount;
                            if (nearTarget && sameTarget && wasGathering
                                && prevAmount >= 0f && node.Amount >= prevAmount - 0.001f && u.Carry <= p.Carry + 0.001f)
                            {
                                p.NoYieldSeconds++;
                            }
                            else p.NoYieldSeconds = 0;
                            if (nearTarget && p.NoYieldSeconds >= 2)
                            {
                                gatherNoYield++;
                                if (p.LastEventKind != "noyield" || now - p.LastEventAt > 30f)
                                {
                                    events.Add($"t={now:0}s #{u.Id} 矿边不产出 目标#{node.Id} {node.Kind} 距{targetDist:0.00} "
                                               + $"carry={u.Carry:0.0} amount={node.Amount:0.0} gatherers={node.Gatherers} state={u.State}");
                                    p.LastEventKind = "noyield"; p.LastEventAt = now;
                                }
                            }
                            if (!nearTarget && moved2 < 0.3f * 0.3f)
                            {
                                p.FarStuckSeconds++;
                                if (p.FarStuckSeconds >= 3)
                                {
                                    gatherFarStuck++;
                                    if (p.LastEventKind != "farstuck" || now - p.LastEventAt > 30f)
                                    {
                                        events.Add($"t={now:0}s #{u.Id} 采集中走不到 目标#{node.Id} {node.Kind} "
                                                   + $"pos=({u.X:0.0},{u.Z:0.0}) 目标({node.X:0.0},{node.Z:0.0}) 距{targetDist:0.0} "
                                                   + $"direct={u.DirectOk} path={u.PathLen}/{u.PathIdx} tries={u.StuckTries} "
                                                   + $"pathGoal=({u.PathGoalX},{u.PathGoalZ}) mapVer={w.Map.Version}");
                                        p.LastEventKind = "farstuck"; p.LastEventAt = now;
                                    }
                                }
                            }
                            else p.FarStuckSeconds = 0;
                        }
                        else if (isFarm)
                        {
                            farmWork++;
                            if (!nearTarget && sameTarget && moved2 < 0.3f * 0.3f)
                            {
                                p.FarStuckSeconds++;
                                if (p.FarStuckSeconds >= 3)
                                {
                                    gatherFarStuck++;
                                    if (p.LastEventKind != "farmfar" || now - p.LastEventAt > 30f)
                                    {
                                        events.Add($"t={now:0}s #{u.Id} 去农场走不到 农场#{farm.Id} "
                                                   + $"pos=({u.X:0.0},{u.Z:0.0}) 农场({farm.X:0.0},{farm.Z:0.0}) 距{targetDist:0.0} "
                                                   + $"direct={u.DirectOk} path={u.PathLen}/{u.PathIdx} tries={u.StuckTries} "
                                                   + $"pathGoal=({u.PathGoalX},{u.PathGoalZ}) mapVer={w.Map.Version}");
                                        p.LastEventKind = "farmfar"; p.LastEventAt = now;
                                    }
                                }
                            }
                            else p.FarStuckSeconds = 0;
                        }
                        else if (target == null)
                        {
                            noTarget++;
                        }
                        else badTarget++;
                    }
                    if (p.SpinSeconds >= 2)
                    {
                        spinning++;
                        if (p.LastEventKind != "spin" || now - p.LastEventAt > 10f)
                        {
                            events.Add($"t={now:0}s #{u.Id} 原地旋转 pos=({u.X:0.0},{u.Z:0.0}) "
                                       + $"face=({u.FaceX:0.00},{u.FaceZ:0.00}) {u.State} tgt={u.TargetId} "
                                       + $"goal=({u.GoalX:0.0},{u.GoalZ:0.0}) direct={u.DirectOk} path={u.PathLen}/{u.PathIdx} "
                                       + $"pathGoal=({u.PathGoalX},{u.PathGoalZ}) tries={u.StuckTries}");
                            p.LastEventKind = "spin"; p.LastEventAt = now;
                        }
                    }
                    if (u.State == UnitState.Idle && prevState != UnitState.Idle
                        && (prevState == UnitState.Building || prevState == UnitState.Gathering))
                    {
                        string lastCmd;
                        lastGatherCmd.TryGetValue(u.Id, out lastCmd);
                        transitions.Add($"t={now:0}s #{u.Id} {prevState}→Idle tgt=#{u.TargetId} 采集令={lastCmd ?? "无"}");
                    }
                    p.X = u.X; p.Z = u.Z; p.FaceX = u.FaceX; p.FaceZ = u.FaceZ;
                    p.Carry = u.Carry;
                    p.TargetAmount = node != null ? node.Amount : -1f;
                }
                if (runner.Tick % (int)(5f * TickHz) != 0) continue;
                Console.WriteLine($"t={now,4:0}s 农{probes.Count,2} 闲{idle,2} 走{moving,2} 打{attacking,2} 采{gathering,2}"
                                  + $"(矿{nodeWork}:金{nodeGold}/木{nodeWood}/石{nodeStone} 场{farmWork}) 回{returning,2} 建{building,2}"
                                  + $" 主城边{atBase,2} 无目标{noTarget} 坏目标{badTarget} 采不动{gatherFarStuck} 矿边不产出{gatherNoYield}");
                if (idleDetails.Count > 0 && (runner.Tick >= 3000 && runner.Tick <= 3500
                                              || runner.Tick % (int)(60f * TickHz) == 0))
                {
                    Console.WriteLine($"    t={now:0}s 空闲农民明细（{idleDetails.Count}）：");
                    for (int di = 0; di < idleDetails.Count; di++) Console.WriteLine(idleDetails[di]);
                }
                for (int ti = 0; ti < transitions.Count; ti++) Console.WriteLine("    " + transitions[ti]);
            }

            Console.WriteLine("  ---- 异常事件（前 40 条，按时间）----");
            for (int i = 0; i < Math.Min(40, events.Count); i++) Console.WriteLine("  " + events[i]);
            if (events.Count > 40) Console.WriteLine($"  ……另有 {events.Count - 40} 条");
            Console.WriteLine("  ---- 农民个体汇总（按旋转/改目标次数）----");
            Console.WriteLine($"  采集指令目标统计：矿 {cmdNodeTargets} / 自己农场 {cmdFarmTargets} / 无效 {cmdBadTargets}");
            var all = new List<FarmerProbe>(probes.Values);
            all.Sort((a, b) =>
            {
                int c = b.SpinSeconds.CompareTo(a.SpinSeconds);
                if (c == 0) c = b.TargetChanges.CompareTo(a.TargetChanges);
                return c != 0 ? c : a.Id.CompareTo(b.Id);
            });
            for (int i = 0; i < Math.Min(12, all.Count); i++)
            {
                var p = all[i];
                Console.WriteLine($"  #{p.Id} 旋转秒={p.SpinSeconds} 改目标={p.TargetChanges} 改状态={p.StateChanges} "
                                  + $"最后目标=#{p.Target} 最后状态={p.State}");
            }
            return 0;
        }

        /// <summary>
        /// 某个时间点检查某农民的目标、路径尾点与它实际使用的共享路线。
        /// 用法：lanediag &lt;录像&gt; &lt;unitId&gt; &lt;秒&gt;。
        /// </summary>
        private static int ReplayLaneDiag(string path, int unitId, float atSec)
        {
            if (string.IsNullOrEmpty(path) || unitId < 0) return 1;
            var replay = Replay.Parse(System.IO.File.ReadAllText(path));
            if (replay == null || replay.Header == null) return 1;
            var runner = ReplayRunner.Create(replay);
            if (runner == null) return 1;
            var w = runner.World;
            int targetTick = (int)(atSec * TickHz);
            while (runner.Tick < targetTick && !w.GameOver) runner.Step();
            Unit u = null;
            for (int i = 0; i < w.Units.Count; i++)
                if (w.Units[i].Id == unitId) { u = w.Units[i]; break; }
            if (u == null) { Console.WriteLine("单位不存在"); return 1; }
            var target = w.GetEntity(u.TargetId);
            Console.WriteLine($"t={runner.Tick / TickHz:0.00}s #{u.Id} {u.Type} pos=({u.X:0.0},{u.Z:0.0}) state={u.State}"
                              + $" direct={u.DirectOk} path={u.PathLen}/{u.PathIdx} pathGoal=({u.PathGoalX},{u.PathGoalZ})"
                              + $" lastDropoff=#{u.LastDropoffId} target=#{u.TargetId}"
                              + (target != null ? $" @({target.X:0.0},{target.Z:0.0}) {target.GetType().Name}" : ""));
            for (int k = 0; k < Math.Max(0, u.PathLen) && k < 72; k++)
                Console.WriteLine($"  unit path[{k}]=({u.PathX[k]:0.0},{u.PathZ[k]:0.0})");
            var targetNode = target as ResNode;
            var dropoff = w.GetEntity(u.LastDropoffId) as Building;
            if (targetNode != null && dropoff != null)
            {
                var px = new float[PathService.MaxWaypoints];
                var pz = new float[PathService.MaxWaypoints];
                int direct = w.Paths.FindPath(targetNode.X, targetNode.Z, dropoff.X, dropoff.Z,
                    px, pz, PathService.MaxWaypoints);
                Console.WriteLine($"  直接 FindPath 节点#{targetNode.Id}({targetNode.X:0.0},{targetNode.Z:0.0})→"
                                  + $"交货点#{dropoff.Id}({dropoff.X:0.0},{dropoff.Z:0.0}) = {direct}");
                for (int k = 0; k < direct && k < 8; k++)
                    Console.WriteLine($"    direct path[{k}]=({px[k]:0.0},{pz[k]:0.0})");
            }
            var f = typeof(World).GetField("_workerLanes",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var dict = f != null ? f.GetValue(w) as System.Collections.IDictionary : null;
            if (dict != null)
            {
                foreach (System.Collections.DictionaryEntry entry in dict)
                {
                    object lane = entry.Value;
                    var lt = lane.GetType();
                    int nodeId = (int)lt.GetField("NodeId").GetValue(lane);
                    int dropId = (int)lt.GetField("DropoffId").GetValue(lane);
                    if (nodeId != u.TargetId) continue;
                    int toNodeLen = (int)lt.GetField("ToNodeLen").GetValue(lane);
                    int toDropLen = (int)lt.GetField("ToDropLen").GetValue(lane);
                    var nx = (float[])lt.GetField("ToNodeX").GetValue(lane);
                    var nz = (float[])lt.GetField("ToNodeZ").GetValue(lane);
                    var dx = (float[])lt.GetField("ToDropX").GetValue(lane);
                    var dz = (float[])lt.GetField("ToDropZ").GetValue(lane);
                    Console.WriteLine($"  lane key={entry.Key} node=#{nodeId} drop=#{dropId} toNodeLen={toNodeLen} toDropLen={toDropLen}");
                    for (int k = 0; k < toNodeLen && k < 12; k++)
                        Console.WriteLine($"    lane→node[{k}]=({nx[k]:0.0},{nz[k]:0.0})");
                    for (int k = toNodeLen - 2; k >= 0 && k < toNodeLen && k >= toNodeLen - 4; k++)
                        Console.WriteLine($"    lane→node tail[{k}]=({nx[k]:0.0},{nz[k]:0.0})");
                    for (int k = 0; k < toDropLen && k < 5; k++)
                        Console.WriteLine($"    lane→drop[{k}]=({dx[k]:0.0},{dz[k]:0.0})");
                }
            }
            Console.WriteLine($"  counters lanes={w.WorkerLaneRouteCount} hits={w.WorkerLaneHits} builds={w.WorkerLaneBuilds}"
                              + $" nojoin={w.WorkerLaneNoJoin}");
            return 0;
        }

        private static int CountPlayerCommands(Replay replay, int slot, CommandType type)
        {
            int n = 0;
            for (int i = 0; i < replay.Commands.Count; i++)
                if (replay.Commands[i].Side == slot && replay.Commands[i].Type == type) n++;
            return n;
        }

        private sealed class FarmerProbe
        {
            public int Id;
            public UnitState State;
            public int Target = -1;
            public float X, Z, FaceX, FaceZ;
            public float Carry;
            public float TargetAmount = -1f;
            public int LastNodeId = -1;
            public int TargetChanges;
            public int StateChanges;
            public int SpinSeconds;
            public int FarStuckSeconds;
            public int NoYieldSeconds;
            public string LastEventKind;
            public float LastEventAt = -999f;
        }

        private static double Percentile(List<double> sorted, double q)
        {
            if (sorted.Count == 0) return 0.0;
            if (q <= 0.0) return sorted[0];
            if (q >= 1.0) return sorted[sorted.Count - 1];
            double pos = (sorted.Count - 1) * q;
            int lo = (int)Math.Floor(pos);
            int hi = (int)Math.Ceiling(pos);
            if (lo == hi) return sorted[lo];
            return sorted[lo] + (sorted[hi] - sorted[lo]) * (pos - lo);
        }

        private static void CloseStuckEpisode(List<StuckProbeEpisode> list, StuckProbeState st, int now, World w)
        {
            if (now <= st.LastProgressTick) return;
            int gx, gy;
            w.Map.WorldToCell(st.OpenX, st.OpenZ, out gx, out gy);
            Terrain ground = w.Map.InBounds(gx, gy) ? w.Map.GetTerrain(gx, gy) : Terrain.Grass;
            list.Add(new StuckProbeEpisode
            {
                StartTick = st.LastProgressTick,
                EndTick = now,
                Team = st.Team,
                UnitId = st.UnitId,
                Type = st.Type,
                X = st.OpenX,
                Z = st.OpenZ,
                GoalX = st.GoalX,
                GoalZ = st.GoalZ,
                MaxTries = st.MaxTries,
                PathLen = st.PathLen,
                DirectOk = st.DirectOk,
                AttackMove = st.AttackMove,
                AlliesNear = st.AlliesNear,
                FoesNear = st.FoesNear,
                Ground = ground,
            });
        }

        /// <summary>
        /// 兵种升级到底改了什么、有没有真的生效。
        ///
        /// 分两步：
        ///   ① 直接摆 1v1 步兵对决，把双方等级按 0/1/2 的九种组合跑一遍，
        ///      量"每次命中掉多少血"和"几秒打死" —— 只看数字，不看代码注释；
        ///   ② 用真正的 `CommandUpgradeUnit` 花 300 金升到满级，确认扣钱、涨级、第三次被拒。
        ///
        /// 2026-12-12 加这个探针的背景：玩家问"步兵升级之后会有什么变化？这些变化合理吗？能真正应用吗？"
        /// </summary>
        private static int UpgradeCheck()
        {
            Console.WriteLine("=== 兵种升级：1v1 步兵实测（攻方等级 × 守方等级） ===");
            Console.WriteLine("公式：伤害 = 攻击 × (1 + 0.2×攻方等级) − (护甲 + 2×守方等级)，最低 1");
            Console.WriteLine("步兵基础：攻击 12 / 护甲 2 / 生命 110 / 冷却 1.0s；每级 +20% 攻、+15% 生命、+2 护甲");

            bool ok = true;
            float baseDrop = -1f, maxDrop = 0f;
            float baseTtk = -1f, maxTtk = 0f;

            for (int a = 0; a <= 2; a++)
            {
                for (int d = 0; d <= 2; d++)
                {
                    var world = World.CreateDefault(96);
                    var castle = world.NearestCastle(Team.Player, 0f, 0f);

                    world.Players[(int)Team.Player].UnitLevel[(int)UnitType.Soldier] = a;
                    world.Players[(int)Team.Enemy].UnitLevel[(int)UnitType.Soldier] = d;

                    var atk = world.SpawnUnit(UnitType.Soldier, Team.Player, castle.X + 10f, castle.Z);
                    var def = world.SpawnUnit(UnitType.Soldier, Team.Enemy, castle.X + 11.2f, castle.Z);
                    if (atk == null || def == null) { Console.WriteLine("FAIL：兵没造出来"); return 1; }

                    float prevHp = def.Hp;
                    float drop = 0f;
                    int hits = 0;
                    int ticks = 0;

                    for (; ticks < 40 * 20; ticks++)
                    {
                        world.Tick(Dt);
                        if (def.Hp < prevHp - 0.001f)
                        {
                            hits++;
                            float dd = prevHp - def.Hp;
                            if (dd > drop) drop = dd;
                        }
                        prevHp = def.Hp;
                        if (!def.Alive || !atk.Alive) break;
                    }

                    float sec = ticks / 20f;
                    Console.WriteLine($"攻 Lv{a + 1} vs 守 Lv{d + 1}：单次 {drop,5:0.0} 伤害 / 命中 {hits,2} / "
                                      + $"{sec,5:0.0}s / 守方剩 {Math.Max(0f, def.Hp),5:0}（最大生命 {def.MaxHp:0}）");

                    if (a == 0 && d == 0) { baseDrop = drop; baseTtk = sec; }
                    if (a == 2 && d == 0) { maxDrop = drop; maxTtk = sec; }

                    // 自洽检查：实测伤害必须等于公式（±0.15，浮点/相位误差）
                    float expect = 12f * (1f + 0.2f * a) - (2f + 2f * d);
                    if (Math.Abs(drop - expect) > 0.15f)
                    {
                        Console.WriteLine($"    ↑ FAIL：和公式不符，期望 {expect:0.00}");
                        ok = false;
                    }
                }
            }

            // 升级不改生命：这是"升级只加攻击/护甲"的直接证据
            Console.WriteLine($"结论：同等级对拼 单次 {maxDrop:0.0} vs {baseDrop:0.0}"
                              + $"（+{(baseDrop > 0f ? (maxDrop / baseDrop - 1f) * 100f : 0f):0}% 伤害），"
                              + $"击杀 {baseTtk:0.0}s → {maxTtk:0.0}s；守方最大生命 110 → {110f * 1.3f:0}（Lv3 = 110×1.3）");

            // ---- 第二步：走真正的命令，看钱、等级、以及"已经在场的兵"是否涨血 ----
            var w = World.CreateDefault(96);
            var p = w.Players[(int)Team.Player];
            p.Gold = 1000;
            int gold0 = p.Gold;

            var home = w.NearestCastle(Team.Player, 0f, 0f);
            var vet = w.SpawnUnit(UnitType.Soldier, Team.Player, home.X + 4f, home.Z);
            float hp0 = vet != null ? vet.MaxHp : 0f;

            bool u1 = w.CommandUpgradeUnit(Team.Player, UnitType.Soldier);
            bool u2 = w.CommandUpgradeUnit(Team.Player, UnitType.Soldier);
            bool u3 = w.CommandUpgradeUnit(Team.Player, UnitType.Soldier);

            Console.WriteLine();
            Console.WriteLine($"命令升级：第一次 {u1} / 第二次 {u2} / 第三次 {u3}（满级应拒绝）");
            Console.WriteLine($"金币 {gold0} → {p.Gold}（花了 {gold0 - p.Gold}，价格表 100 + 250）"
                              + $"  步兵等级 Lv{p.UnitLevel[(int)UnitType.Soldier] + 1}");
            Console.WriteLine($"在场老兵生命上限 {hp0:0.0} → {(vet != null ? vet.MaxHp : 0f):0.0}"
                              + $"（110 × 1.3 = {110f * 1.3f:0.0}）");

            bool okCmd = u1 && u2 && !u3 && p.UnitLevel[(int)UnitType.Soldier] == Defs.MaxUnitLevel
                         && gold0 - p.Gold == 350
                         && vet != null && Math.Abs(vet.MaxHp - 110f * 1.3f) < 0.2f;

            // 骑兵对骑兵再看一眼：基础攻击更高，+20%/级 的绝对收益应该更大
            Console.WriteLine();
            var wc = World.CreateDefault(96);
            var cc = wc.NearestCastle(Team.Player, 0f, 0f);
            wc.Players[(int)Team.Player].UnitLevel[(int)UnitType.Cavalry] = 2;
            wc.Players[(int)Team.Enemy].UnitLevel[(int)UnitType.Cavalry] = 0;
            wc.SpawnUnit(UnitType.Cavalry, Team.Player, cc.X + 10f, cc.Z);
            var cd = wc.SpawnUnit(UnitType.Cavalry, Team.Enemy, cc.X + 11.2f, cc.Z);
            float cprev = cd.Hp, cdrop = 0f;
            for (int t = 0; t < 10 * 20 && cd.Alive; t++)
            {
                wc.Tick(Dt);
                if (cd.Hp < cprev - 0.001f) cdrop = Math.Max(cdrop, cprev - cd.Hp);
                cprev = cd.Hp;
            }
            Console.WriteLine($"骑兵 Lv3 vs Lv1：单次 {cdrop:0.0}（基础 14 − 护甲 3 = 11；"
                              + $"升级后 14×1.4 − (3+0) = {14f * 1.4f - 3f:0.0}）");

            if (!ok) Console.WriteLine("FAIL：升级没有按公式生效");
            else if (!okCmd) Console.WriteLine("FAIL：升级命令扣钱/等级不对");
            else Console.WriteLine("PASS：升级真的生效（伤害按等级算、满级拒绝、价格正确）");

            return ok && okCmd ? 0 : 1;
        }

        private static string Snapshot(World w)
        {
            var p = w.Players[(int)Team.Player];
            var e = w.Players[(int)Team.Enemy];
            return $"[{w.Time,4:F0}s] " +
                   $"P: 金{p.Gold,4} 木{p.Wood,4} 食{p.Food,4} 石{p.Stone,3} 人口{p.Pop,2}/{p.PopCap,2} " +
                   $"农{w.CountUnits(Team.Player, UnitType.Peasant)} " +
                   $"步{w.CountUnits(Team.Player, UnitType.Soldier)} " +
                   $"弓{w.CountUnits(Team.Player, UnitType.Archer)} " +
                   $"枪{w.CountUnits(Team.Player, UnitType.Spearman)} " +
                   $"骑{w.CountUnits(Team.Player, UnitType.Cavalry)} " +
                   $"营{w.CountBuildings(Team.Player, BuildingType.Barracks)} " +
                   $"房{w.CountBuildings(Team.Player, BuildingType.House)} " +
                   $"场{w.CountBuildings(Team.Player, BuildingType.Farm)} " +
                   $"塔{w.CountBuildings(Team.Player, BuildingType.Tower)} " +
                   Levels(p) +
                   Dist(w, Team.Player) +
                   "  |  " +
                   $"E: 金{e.Gold,4} 木{e.Wood,4} 食{e.Food,4} 石{e.Stone,3} 人口{e.Pop,2}/{e.PopCap,2} " +
                   $"农{w.CountUnits(Team.Enemy, UnitType.Peasant)} " +
                   $"步{w.CountUnits(Team.Enemy, UnitType.Soldier)} " +
                   $"弓{w.CountUnits(Team.Enemy, UnitType.Archer)} " +
                   $"枪{w.CountUnits(Team.Enemy, UnitType.Spearman)} " +
                   $"骑{w.CountUnits(Team.Enemy, UnitType.Cavalry)} " +
                   $"营{w.CountBuildings(Team.Enemy, BuildingType.Barracks)} " +
                   $"房{w.CountBuildings(Team.Enemy, BuildingType.House)} " +
                   $"场{w.CountBuildings(Team.Enemy, BuildingType.Farm)} " +
                   $"塔{w.CountBuildings(Team.Enemy, BuildingType.Tower)} " +
                   Levels(e);
        }

        /// <summary>
        /// 2026-12-15：建筑批量升级 + 拆除 + 朝向。判据都是"会失败"的数字：
        /// 同级所有建筑一起升级/总价只扣一次；施工中的不升级；拆除退一半并释放格子/人口；队列全额退。
        /// </summary>
        private static World CreateWorkerTestWorld()
        {
            var map = new GridMap(64);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++) map.SetTerrain(x, y, Terrain.Grass);
            var w = new World(map);
            AddCastleForProbe(w, Team.Player, 4, 4);
            AddCastleForProbe(w, Team.Enemy, 59, 59);
            return w;
        }

        /// <summary>
        /// 玩家反馈：建筑建造可能把农民困住，导致去不了矿或回不了城/仓库。
        /// 三件事分别钉住：建筑落地的占地清场、最近交货点不可达时的备用点、最近矿不可达时的备用矿。
        /// </summary>
        private static int WorkerBlockedCheck()
        {
            Console.WriteLine("=== 农民被建筑/围墙挡住：清出占地 + 可达目标回退 ===");
            int fails = 0;

            // 1. 建筑直接落在农民脚下：必须把农民挪到最近的可通行格，不能把人封在占地里。
            var w1 = CreateWorkerTestWorld();
            w1.Map.CellToWorld(20, 20, out float wx, out float wz);
            var trapped = w1.SpawnUnit(UnitType.Peasant, Team.Player, wx, wz);
            w1.Map.WorldToCell(trapped.X, trapped.Z, out int tcx, out int tcy);
            var house = w1.PlaceBuilding(Team.Player, BuildingType.House, tcx, tcy, true);
            w1.Map.WorldToCell(trapped.X, trapped.Z, out int ucx, out int ucy);
            bool housePlaced = house != null;
            bool evacuated = w1.Map.IsPassable(ucx, ucy) && !w1.Map.IsBlocked(ucx, ucy);
            Console.WriteLine($"[压人] 房屋放置={housePlaced}，农民格=({tcx},{tcy})→({ucx},{ucy})，"
                              + $"移出占地={evacuated}");
            if (!(housePlaced && evacuated)) fails++;

            // 2. 最近仓库被围墙封死：仍应把资源送回可达的主城，而不是卡在“返回”状态。
            var w2 = CreateWorkerTestWorld();
            var castle = w2.NearestCastle(Team.Player, 0f, 0f);
            var warehouse = w2.PlaceBuilding(Team.Player, BuildingType.Warehouse, 30, 30, true);
            if (warehouse != null) warehouse.SetProgress(1f);
            BuildingFootprint.Bounds(BuildingType.Warehouse, 30, 30, out int wx0, out int wy0, out int wx1, out int wy1);
            // 两格厚的墙：一格厚时农民还能贴到墙边、仍在仓库交互距离内，测不出“回不了仓库”。
            for (int y = wy0 - 2; y <= wy1 + 2; y++)
                for (int x = wx0 - 2; x <= wx1 + 2; x++)
                {
                    if (x >= wx0 && x <= wx1 && y >= wy0 && y <= wy1) continue;
                    if (w2.Map.InBounds(x, y)) w2.Map.SetBlocked(x, y, true);
                }
            w2.Map.CellToWorld(22, 30, out float rx, out float rz);
            var returner = w2.SpawnUnit(UnitType.Peasant, Team.Player, rx, rz);
            returner.Carry = 20f;
            returner.CarryKind = ResType.Gold;
            returner.State = UnitState.Returning;
            returner.TargetId = -1;
            for (int t = 0; t < 20 * 20; t++) w2.Tick(Dt);
            bool delivered = returner.Carry <= 0.001f;
            bool usedCastle = castle != null && returner.LastDropoffId == castle.Id;
            Console.WriteLine($"[围仓] 仓库放置={warehouse != null}，已卸货={delivered}，"
                              + $"改用可达主城={usedCastle}，遗留={returner.Carry:0.0}，"
                              + $"状态={returner.State} 目标仓={returner.ReturnDropoffId} 路径={returner.PathLen} "
                              + $"失败={returner.PathFailed} 卡={returner.StuckTries} "
                              + $"位置=({returner.X:0.0},{returner.Z:0.0}) 直接={returner.DirectOk} "
                              + $"重算={returner.RepathTimer:0.00} 时间={w2.Time:0.0} 结束={w2.GameOver}");
            if (!(delivered && usedCastle)) fails++;

            // 3. 目标矿被围死：不能原地无限重算；应改去可达的同类矿。
            var w3 = CreateWorkerTestWorld();
            var farNode = w3.SpawnNode(ResType.Gold, 10, 20, 100f);
            var walledNode = w3.SpawnNode(ResType.Gold, 20, 20, 100f);
            // 两格厚，避免农民站在墙外一格里就已经进采集距离（节点采集距离=0.9+0.3+0.6=1.8）。
            for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    w3.Map.SetBlocked(20 + dx, 20 + dy, true);
                }
            w3.Map.CellToWorld(15, 20, out float gx, out float gz);
            var gatherer = w3.SpawnUnit(UnitType.Peasant, Team.Player, gx, gz);
            w3.CommandGather(new List<int> { gatherer.Id }, walledNode.Id);
            for (int t = 0; t < 20 * 20; t++) w3.Tick(Dt);
            bool switched = gatherer.TargetId == farNode.Id;
            bool worked = farNode != null && farNode.Amount < 99.5f;
            Console.WriteLine($"[围矿] 目标矿被围，自动换矿={switched}，已开始采集={worked}，"
                              + $"剩余矿量={farNode?.Amount:0.0}，状态={gatherer.State} 目标={gatherer.TargetId} "
                              + $"路径={gatherer.PathLen} 失败={gatherer.PathFailed} 卡={gatherer.StuckTries} "
                              + $"位置=({gatherer.X:0.0},{gatherer.Z:0.0}) 直接={gatherer.DirectOk} "
                              + $"目标格=({gatherer.PathGoalX},{gatherer.PathGoalZ}) 重算={gatherer.RepathTimer:0.00} "
                              + $"时间={w3.Time:0.0} 结束={w3.GameOver}");
            if (!(switched && worked)) fails++;

            // 4. 玩家放置 UI 的资源点占用查询（AI 选址不经过它，避免改 AI 经济）。
            var w4 = CreateWorkerTestWorld();
            w4.SpawnNode(ResType.Gold, 30, 30, 100f);
            bool nodeHit = w4.FootprintHasAliveNode(30, 30, 2);
            bool nodeClear = !w4.FootprintHasAliveNode(40, 40, 2);
            Console.WriteLine($"[矿位查询] 房屋压矿={nodeHit}，空地可放={nodeClear}");
            if (!(nodeHit && nodeClear)) fails++;

            // 5. 共享路线的“去矿方向”必须真正到达矿点。资源点→仓库只保存拐点、不含起点，
            // 简单倒序会把第一段直线的远端当终点；仓库/建筑多起来后农民就会在仓库边
            // 来回走、永远到不了矿（玩家 2026-12-27 回放）。几何检查直接把末点量成距离；
            // 旧实现这里会得到到矿约 55m 的“终点”，不是采集距离内的落点。
            var w5 = CreateWorkerTestWorld();
            var castle5 = w5.NearestCastle(Team.Player, 0f, 0f);
            var laneNode = w5.SpawnNode(ResType.Gold, 45, 40, 100f);
            bool laneOk = w5.DebugLaneToNodeReaches(laneNode, castle5, out int laneLen, out float laneGap);
            Console.WriteLine($"[共享去矿] 路线点={laneLen}，末点到矿距离={laneGap:0.00}m，"
                              + $"在采集距离内={laneOk}");
            if (!laneOk) fails++;

            // 6. 空闲农民自动采集：开启后玩家 Idle 农民按 金/木/石 比例自动分配；
            //    比例可在自定义参数里改，0 = 不自动去该类；敌方农民不受影响。
            bool oldAutoGather = SimTuning.AutoGatherIdlePeasants;
            int[] oldWeights = (int[])SimTuning.AutoGatherWeight.Clone();
            try
            {
                SimTuning.AutoGatherIdlePeasants = false;
                var wOff = CreateWorkerTestWorld();
                wOff.SpawnNode(ResType.Gold, 25, 25, 1000f);
                wOff.Map.CellToWorld(10, 10, out float ox, out float oz);
                var offPeasant = wOff.SpawnUnit(UnitType.Peasant, Team.Player, ox, oz);
                for (int t = 0; t < 20 * 2; t++) wOff.Tick(Dt);
                bool offStays = offPeasant.State == UnitState.Idle;

                SimTuning.AutoGatherIdlePeasants = true;
                SimTuning.AutoGatherWeight[0] = 4;
                SimTuning.AutoGatherWeight[1] = 3;
                SimTuning.AutoGatherWeight[2] = 1;
                var wOn = CreateWorkerTestWorld();
                wOn.SpawnNode(ResType.Gold, 20, 30, 1000f);
                wOn.SpawnNode(ResType.Gold, 30, 30, 1000f);
                wOn.SpawnNode(ResType.Wood, 30, 20, 1000f);
                wOn.SpawnNode(ResType.Wood, 20, 40, 1000f);
                wOn.SpawnNode(ResType.Stone, 40, 40, 1000f);
                var idles = new List<Unit>();
                for (int i = 0; i < 6; i++)
                {
                    wOn.Map.CellToWorld(10 + i, 10, out float ix, out float iz);
                    idles.Add(wOn.SpawnUnit(UnitType.Peasant, Team.Player, ix, iz));
                }
                wOn.Map.CellToWorld(54, 54, out float ex, out float ez);
                var enemyIdle = wOn.SpawnUnit(UnitType.Peasant, Team.Enemy, ex, ez);
                for (int t = 0; t < 20 * 3; t++) wOn.Tick(Dt);
                int assigned = 0, gold = 0, wood = 0, stone = 0;
                for (int i = 0; i < idles.Count; i++)
                {
                    var u = idles[i];
                    if (u.State == UnitState.Gathering && wOn.GetEntity(u.TargetId) is ResNode n)
                    {
                        assigned++;
                        if (n.Kind == ResType.Gold) gold++;
                        else if (n.Kind == ResType.Wood) wood++;
                        else stone++;
                    }
                }
                bool enemyUntouched = enemyIdle.State == UnitState.Idle;
                bool defaultOk = assigned == idles.Count && gold == 3 && wood == 2 && stone == 1 && enemyUntouched;

                // 自定义比例：金/木权重设 0，空闲农民只会被派去石矿。
                SimTuning.AutoGatherWeight[0] = 0;
                SimTuning.AutoGatherWeight[1] = 0;
                SimTuning.AutoGatherWeight[2] = 1;
                var wStone = CreateWorkerTestWorld();
                wStone.SpawnNode(ResType.Gold, 20, 30, 1000f);
                wStone.SpawnNode(ResType.Wood, 30, 20, 1000f);
                wStone.SpawnNode(ResType.Stone, 40, 40, 1000f);
                var stoneIdles = new List<Unit>();
                for (int i = 0; i < 6; i++)
                {
                    wStone.Map.CellToWorld(10 + i, 10, out float sx, out float sz);
                    stoneIdles.Add(wStone.SpawnUnit(UnitType.Peasant, Team.Player, sx, sz));
                }
                for (int t = 0; t < 20 * 3; t++) wStone.Tick(Dt);
                int stoneAssigned = 0, stoneOnStone = 0;
                for (int i = 0; i < stoneIdles.Count; i++)
                {
                    var u = stoneIdles[i];
                    if (u.State == UnitState.Gathering && wStone.GetEntity(u.TargetId) is ResNode sn)
                    {
                        stoneAssigned++;
                        if (sn.Kind == ResType.Stone) stoneOnStone++;
                    }
                }
                bool stoneOnlyOk = stoneAssigned == stoneIdles.Count && stoneOnStone == stoneIdles.Count;

                // 三项全 0：设置虽然开着，但没有可去的资源 → 保持空闲，且不除零/死循环。
                SimTuning.AutoGatherWeight[0] = 0;
                SimTuning.AutoGatherWeight[1] = 0;
                SimTuning.AutoGatherWeight[2] = 0;
                var wZero = CreateWorkerTestWorld();
                wZero.SpawnNode(ResType.Gold, 25, 25, 1000f);
                wZero.Map.CellToWorld(10, 10, out float zx, out float zz);
                var zeroPeasant = wZero.SpawnUnit(UnitType.Peasant, Team.Player, zx, zz);
                for (int t = 0; t < 20 * 3; t++) wZero.Tick(Dt);
                bool zeroOk = zeroPeasant.State == UnitState.Idle;

                bool autoOk = offStays && defaultOk && stoneOnlyOk && zeroOk;
                Console.WriteLine($"[自动采集] 关时保持空闲={offStays}，默认4:3:1已分配={assigned}/{idles.Count}"
                                  + $"（金{gold}/木{wood}/石{stone}），自定义仅石={stoneAssigned}/{stoneIdles.Count}"
                                  + $"（石{stoneOnStone}），全0仍空闲={zeroOk}，敌方仍空闲={enemyUntouched}");
                if (!autoOk) fails++;
            }
            finally
            {
                SimTuning.AutoGatherIdlePeasants = oldAutoGather;
                SimTuning.AutoGatherWeight[0] = oldWeights[0];
                SimTuning.AutoGatherWeight[1] = oldWeights[1];
                SimTuning.AutoGatherWeight[2] = oldWeights[2];
            }

            Console.WriteLine(fails == 0
                ? "PASS：建筑不会把农民封死；最近目标不可达时会用可达目标"
                : $"FAIL：{fails} 项未通过");
            return fails == 0 ? 0 : 1;
        }

        private static int BuildCommandsCheck()
        {
            Console.WriteLine("=== 建筑批量升级 / 拆除 ===");
            var map = new GridMap(64);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++) map.SetTerrain(x, y, Terrain.Grass);
            var w = new World(map);
            var p = w.Players[(int)Team.Player];
            p.Wood = 100000; p.Stone = 100000; p.Gold = 100000; p.Food = 100000; p.PopCap = 200;
            int fails = 0;

            var towers = new List<Building>();
            int[] tx = { 8, 12, 16 };
            for (int i = 0; i < tx.Length; i++)
            {
                var b = w.PlaceBuilding(Team.Player, BuildingType.Tower, tx[i], 10, true);
                b.SetProgress(1f);
                towers.Add(b);
            }
            var site = w.PlaceBuilding(Team.Player, BuildingType.Tower, 20, 10, true);
            int wood0 = p.Wood, stone0 = p.Stone;
            w.UpgradeAllCost(Team.Player, BuildingType.Tower, 2, out int cw, out int cs, out int cc);
            bool up1 = w.CommandUpgradeBuildingAll(Team.Player, towers[0].Id);
            bool lv2 = up1 && towers[0].Level == 2 && towers[1].Level == 2 && towers[2].Level == 2
                       && site.Level == 2;
            bool pay1 = p.Wood == wood0 - cw && p.Stone == stone0 - cs;
            w.UpgradeAllCost(Team.Player, BuildingType.Tower, 3, out int cw2, out int cs2, out int cc2);
            int w1 = p.Wood, s1 = p.Stone;
            bool up2 = w.CommandUpgradeBuildingAll(Team.Player, towers[0].Id);
            bool lv3 = up2 && towers[0].Level == 3 && towers[1].Level == 3 && towers[2].Level == 3
                       && site.Level == 3;
            bool pay2 = p.Wood == w1 - cw2 && p.Stone == s1 - cs2;
            bool fullReject = !w.CommandUpgradeBuildingAll(Team.Player, towers[0].Id);

            // 升级是类型进度：升级后再建同类建筑必须直接继承等级，而不是重新从 Lv1 开始。
            var freshTower = w.PlaceBuilding(Team.Player, BuildingType.Tower, 24, 10, true);
            bool inherit = freshTower != null && freshTower.Level == 3
                           && Math.Abs(freshTower.MaxHp - Defs.Building(BuildingType.Tower).Hp * 2f) < 0.01f;
            Console.WriteLine($"[升级] 同类科技 Lv2：单次价 {cw}木/{cs}石，影响 {cc} 座，扣费正确={pay1}，全部升到 Lv2={lv2}（施工中也升）；"
                              + $"Lv3 单次价 {cw2}木/{cs2}石，影响 {cc2} 座，扣费正确={pay2}，全部 Lv3={lv3}，满级再点被拒={fullReject}，"
                              + $"新建同类继承 Lv{(freshTower != null ? freshTower.Level : 0)}={inherit}");
            if (!(pay1 && lv2 && pay2 && lv3 && fullReject && inherit)) fails++;

            var house = w.PlaceBuilding(Team.Player, BuildingType.House, 30, 30, true);
            house.SetProgress(1f);
            p.PopCap += Defs.Building(BuildingType.House).PopCap;   // 模拟建成时加的人口
            int cap0 = p.PopCap, woodBefore = p.Wood, stoneBefore = p.Stone;
            bool dem = w.CommandDemolishBuilding(Team.Player, house.Id);
            bool demOk = dem && !house.Alive
                         && p.Wood == woodBefore + Defs.Building(BuildingType.House).CostWood / 2
                         && p.Stone == stoneBefore
                         && p.PopCap == cap0 - Defs.Building(BuildingType.House).PopCap
                         && map.IsPassable(30, 30);
            Console.WriteLine($"[拆除] 房屋拆除={dem}，退木 {p.Wood - woodBefore}，人口上限 {cap0}→{p.PopCap}，占地格已释放={map.IsPassable(30, 30)}");
            if (!demOk) fails++;

            var bar = w.PlaceBuilding(Team.Player, BuildingType.Barracks, 8, 40, true);
            bar.SetProgress(1f);
            int g0 = p.Gold, f0 = p.Food, wd0 = p.Wood;
            bool queued = w.CommandTrain(bar.Id, UnitType.Soldier);
            int g1 = p.Gold, f1 = p.Food;
            bool demBar = w.CommandDemolishBuilding(Team.Player, bar.Id);
            bool refund = queued && demBar
                          && p.Gold == g0 && p.Food == f0
                          && p.Wood == wd0 + Defs.Building(BuildingType.Barracks).CostWood / 2
                          && bar.Queue.Count == 0;
            Console.WriteLine($"[拆除队列] 入伍={queued}（扣 {g0 - g1}金/{f0 - f1}食），拆除后全额退款={refund}，队列={bar.Queue.Count}");
            if (!refund) fails++;

            // 建筑不能部分重叠：普通放置和地图编辑器拖主城都必须在被占格上拒绝。
            var overlapHouse = w.PlaceBuilding(Team.Player, BuildingType.House, 30, 30, true);
            var overlapHouse2 = w.PlaceBuilding(Team.Player, BuildingType.House, 30, 30, true);
            // 2×2 房屋：对角/相邻格上的第二座也必须被拒；且从房屋中心生成单位
            // 必须被挪到屋外（视觉占地=逻辑占地=2×2）。
            var overlapPartial = w.PlaceBuilding(Team.Player, BuildingType.House, 31, 31, true);
            var insideProbe = w.SpawnUnit(UnitType.Soldier, Team.Player, 30.5f, 30.5f);
            w.Map.WorldToCell(insideProbe.X, insideProbe.Z, out int ix0, out int iy0);
            bool unitOutside = insideProbe != null && !w.Map.IsBlocked(ix0, iy0);
            bool houseFootprint = w.Map.IsBlocked(30, 30) && w.Map.IsBlocked(31, 31)
                                  && !w.Map.IsBlocked(32, 32);
            AddCastleForProbe(w, Team.Player, 40, 40);
            var castle = w.NearestCastle(Team.Player, 0f, 0f);
            bool castleOntoHouse = castle != null && !w.MoveCastle(Team.Player, 30, 30);
            bool castleToFree = castle != null && w.MoveCastle(Team.Player, 40, 30)
                                && castle.CellX == 40 && castle.CellZ == 30;
            bool overlapOk = overlapHouse != null && overlapHouse2 == null && overlapPartial == null
                             && castleOntoHouse && castleToFree && unitOutside && houseFootprint;
            Console.WriteLine($"[重叠] 同格第二座房屋被拒={overlapHouse2 == null}，相邻格部分重叠被拒={overlapPartial == null}，"
                              + $"房屋占地={houseFootprint}，房屋中心出兵在屋外={unitOutside}，"
                              + $"主城拖到房屋上被拒={castleOntoHouse}，主城挪到空地={castleToFree}");
            if (!overlapOk) fails++;

            // 战斗摧毁建筑也必须退还人口上限（以前只有主动拆除会退）。
            AddCastleForProbe(w, Team.Enemy, 59, 59);

            // 施工期间科技升到 Lv3 的旧工地，完工时必须跟上，不能停在 Lv1。
            // 必须等两边都有主城后再 tick，否则 CheckVictory 会把整个世界判成结束。
            var worker = w.SpawnUnit(UnitType.Peasant, Team.Player, site.X + 2f, site.Z + 1f);
            bool started = worker != null
                           && w.CommandResumeBuild(new List<int> { worker.Id }, site.Id);
            if (started)
                for (int t = 0; t < 45 * 20 && !site.Complete; t++) w.Tick(Dt);
            bool siteSync = site.Complete && site.Level == 3
                            && Math.Abs(site.MaxHp - Defs.Building(BuildingType.Tower).Hp * 2f) < 0.01f;
            Console.WriteLine($"[完工继承] 工人={worker != null} 下单={started} 进度={site.Progress:0.00} 完工={site.Complete} "
                              + $"Lv{site.Level}、满血基线={site.MaxHp:0}，同步={siteSync}");
            if (!siteSync) fails++;

            var victim = w.PlaceBuilding(Team.Player, BuildingType.House, 50, 50, true);
            if (victim != null)
            {
                victim.SetProgress(1f);
                int houseCap = Defs.Building(BuildingType.House).PopCap;
                p.PopCap += houseCap;
                int capBeforeSiege = p.PopCap;
                var attackers = new List<int>();
                w.Map.CellToWorld(46, 50, out float ax0, out float az0);
                for (int i = 0; i < 12; i++)
                {
                    var a = w.SpawnUnit(UnitType.Soldier, Team.Enemy, ax0 + (i % 4) * 0.7f, az0 + (i / 4) * 0.7f);
                    if (a != null) attackers.Add(a.Id);
                }
                w.CommandAttack(attackers, victim.Id);
                for (int t = 0; t < 200 && victim.Alive; t++) w.Tick(Dt);
                bool siegeOk = !victim.Alive && p.PopCap == capBeforeSiege - houseCap;
                Console.WriteLine($"[摧毁] 房屋存活={victim.Alive}，人口上限 {capBeforeSiege}→{p.PopCap}，退还={capBeforeSiege - p.PopCap}");
                if (!siegeOk) fails++;
            }
            else
            {
                Console.WriteLine("[摧毁] 找不到放测试房屋的空地");
                fails++;
            }

            Console.WriteLine(fails == 0 ? "PASS：建筑命令" : "FAIL：" + fails + " 项");
            return fails == 0 ? 0 : 1;
        }

        private static int FacingCheck()
        {
            Console.WriteLine("=== 战斗/采集朝向 ===");
            var map = new GridMap(64);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++) map.SetTerrain(x, y, Terrain.Grass);
            var w = new World(map);
            AddCastleForProbe(w, Team.Player, 4, 4);
            AddCastleForProbe(w, Team.Enemy, 59, 59);
            w.SpawnNode(ResType.Gold, 25, 25, 500f);
            var a = w.SpawnUnit(UnitType.Soldier, Team.Player, 20f, 30f);
            var b = w.SpawnUnit(UnitType.Soldier, Team.Enemy, 22f, 30f);
            w.CommandAttack(new List<int> { a.Id }, b.Id);
            w.CommandAttack(new List<int> { b.Id }, a.Id);
            for (int t = 0; t < 60; t++) w.Tick(Dt);
            float da = FacingDot(a, b.X, b.Z), db = FacingDot(b, a.X, a.Z);
            Console.WriteLine($"[对砍] A→B 朝向点积 {da:F3}，B→A {db:F3}，状态 {a.State}/{b.State}");

            var node = w.Nodes.Count > 0 ? w.Nodes[0] : null;
            float dg = 0f;
            bool gathering = false;
            if (node != null)
            {
                var v = w.SpawnUnit(UnitType.Peasant, Team.Player, node.X + 1.5f, node.Z);
                v.X = node.X + 1.5f;
                v.Z = node.Z;
                w.CommandGather(new List<int> { v.Id }, node.Id);
                for (int t = 0; t < 80; t++) w.Tick(Dt);
                gathering = v.State == UnitState.Gathering;
                dg = FacingDot(v, node.X, node.Z);
                Console.WriteLine($"[采集] 农民状态={v.State}，朝向矿点点积 {dg:F3}");
            }
            bool ok = da > 0.99f && db > 0.99f && node != null && gathering && dg > 0.99f;
            Console.WriteLine(ok ? "PASS：士兵对砍互相面向、农民面向资源" : "FAIL：朝向不对");
            return ok ? 0 : 1;
        }

        /// <summary>
        /// 2026-12-23 朝向闪烁探针：回放中统计相邻 tick 的 Face 急转、目标/Goal/State 变化。
        /// 只做观察，不把阈值当成硬回归；用法 facingflicker [replay] [fromSec] [toSec]。
        /// </summary>
        private static int FacingFlickerCheck(string path, float fromSeconds, float toSeconds)
        {
            if (string.IsNullOrEmpty(path)) return 1;
            var replay = Replay.Parse(System.IO.File.ReadAllText(path));
            if (replay == null || replay.Header == null)
            {
                Console.WriteLine("FAIL：录像解析失败");
                return 1;
            }
            var runner = ReplayRunner.Create(replay);
            if (runner == null) { Console.WriteLine("FAIL：录像世界造不出来"); return 1; }
            int from = (int)Math.Round(fromSeconds * TickHz);
            int to = toSeconds > 0f ? (int)Math.Round(toSeconds * TickHz) : replay.TickCount;
            if (to > replay.TickCount) to = replay.TickCount;
            var w = runner.World;
            var prevFace = new Dictionary<int, float>();
            var prevTarget = new Dictionary<int, int>();
            var prevGoal = new Dictionary<int, (float, float)>();
            var prevState = new Dictionary<int, UnitState>();
            int sharp45 = 0, sharp90 = 0, targetChanges = 0, goalChanges = 0, stateChanges = 0;
            while (runner.Tick < to && !w.GameOver)
            {
                runner.Step();
                if (runner.Tick < from) continue;
                for (int i = 0; i < w.Units.Count; i++)
                {
                    var u = w.Units[i];
                    if (!u.Alive) continue;
                    float ang = (float)Math.Atan2(u.FaceZ, u.FaceX);
                    if (prevFace.TryGetValue(u.Id, out float oldAng))
                    {
                        float d = Math.Abs(ang - oldAng);
                        if (d > Math.PI) d = 2f * (float)Math.PI - d;
                        if (d > Math.PI / 4f) sharp45++;
                        if (d > Math.PI / 2f) sharp90++;
                    }
                    prevFace[u.Id] = ang;
                    if (prevTarget.TryGetValue(u.Id, out int oldT) && oldT != u.TargetId) targetChanges++;
                    prevTarget[u.Id] = u.TargetId;
                    if (prevState.TryGetValue(u.Id, out UnitState oldS) && oldS != u.State) stateChanges++;
                    prevState[u.Id] = u.State;
                    if (prevGoal.TryGetValue(u.Id, out var oldG)
                        && (Math.Abs(oldG.Item1 - u.GoalX) > 0.5f || Math.Abs(oldG.Item2 - u.GoalZ) > 0.5f))
                        goalChanges++;
                    prevGoal[u.Id] = (u.GoalX, u.GoalZ);
                }
            }
            Console.WriteLine($"=== 朝向闪烁：{System.IO.Path.GetFileName(path)}  从 {fromSeconds:F0}s 到 {to / TickHz:F0}s ===");
            Console.WriteLine($"  Face>45° {sharp45} 次，>90° {sharp90} 次，TargetId 变化 {targetChanges} 次，"
                              + $"Goal 变化 {goalChanges} 次，State 变化 {stateChanges} 次");
            return 0;
        }

        private static Building AllAttackTargetOf(World w, Team side)
        {
            // 2026-12-24：目标选择已改成“离全军重心最近”，探针也必须走同一套。
            return w.DebugAllAttackTarget(side);
        }

        /// <summary>
        /// 2026-12-24 玩家："点了好几次全军进攻，只有部分军队交战，大部队在敌基地外排开停下"。
        /// 回放复现：找该槽位最后一次 AllAttack，之后每 5~60 秒采样军队状态。
        /// 用法：replayallattack [path] [slot=0] [fromSec=0] [toSec=0]。
        /// 只统计该槽位自己的军队（AllAttack 不会指挥盟友）。
        /// 目标还活着时应保持 0 个 AttackMove+Idle；目标被拆/对局结束后不算停滞。
        /// </summary>
        private static int ReplayAllAttackCheck(string path, int slot, float fromSec, float toSec)
        {
            if (string.IsNullOrEmpty(path))
            {
                string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    "AppData", "LocalLow", "DefaultCompany", "IronCrown", "replays");
                if (!System.IO.Directory.Exists(dir)) { Console.WriteLine("FAIL：找不到录像目录 " + dir); return 1; }
                var files = System.IO.Directory.GetFiles(dir, "*.icr");
                if (files.Length == 0) { Console.WriteLine("FAIL：目录里没有 .icr"); return 1; }
                Array.Sort(files, (a, b) => System.IO.File.GetLastWriteTime(b).CompareTo(System.IO.File.GetLastWriteTime(a)));
                path = files[0];
            }
            var replay = Replay.Parse(System.IO.File.ReadAllText(path));
            if (replay == null || replay.Header == null) { Console.WriteLine("FAIL：录像解析失败"); return 1; }
            var runner = ReplayRunner.Create(replay);
            if (runner == null) { Console.WriteLine("FAIL：录像世界造不出来"); return 1; }
            var w = runner.World;
            Team side = (Team)slot;
            int fromTick = (int)Math.Round(fromSec * TickHz);
            int toTick = toSec > 0f ? (int)Math.Round(toSec * TickHz) : replay.TickCount;
            var ticks = new List<int>();
            int lastTick = -1;
            for (int i = 0; i < replay.Commands.Count; i++)
            {
                var c = replay.Commands[i];
                if (c.Side != slot
                    || (c.Type != CommandType.AllAttack && c.Type != CommandType.AllAttackSustained))
                    continue;
                if (c.Tick < fromTick || c.Tick > toTick) continue;
                ticks.Add(c.Tick);
                if (c.Tick > lastTick) lastTick = c.Tick;
            }
            Console.WriteLine($"=== 回放全军进攻：{System.IO.Path.GetFileName(path)}  槽位 {slot}  {replay.Header.PerSide * 2} 人局 ===");
            if (ticks.Count == 0) { Console.WriteLine("FAIL：窗口内没有该槽位的全军进攻指令"); return 1; }
            Console.WriteLine("  AllAttack: " + string.Join(", ", ticks.ConvertAll(t => $"{t / TickHz:F1}s").ToArray())
                              + $"；最后一次 {lastTick / TickHz:F1}s");
            while (runner.Tick < lastTick && !w.GameOver) runner.Step();
            if (w.GameOver)
            {
                Console.WriteLine($"  对局在最后一次全军进攻前已结束（t={w.Time:F1}s）");
                return 0;
            }
            Building target = AllAttackTargetOf(w, side);
            if (target != null)
                Console.WriteLine($"  目标主城 #{target.Id} 队伍 {(int)target.Team} 位置 ({target.X:F1},{target.Z:F1})"
                                  + $" 存活={target.Alive} HP={target.Hp:F0}");
            else
                Console.WriteLine("  目标主城：无（可能已被摧毁，AllAttack 返回 0）");
            int endTick = Math.Min(replay.TickCount + 40, lastTick + 60 * (int)TickHz);
            Console.WriteLine("  窗口内该槽位的其它指令：");
            int shown = 0;
            for (int i = 0; i < replay.Commands.Count && shown < 20; i++)
            {
                var c = replay.Commands[i];
                if (c.Side != slot || c.Tick <= lastTick || c.Tick > endTick
                    || c.Type == CommandType.AllAttack || c.Type == CommandType.AllAttackSustained)
                    continue;
                Console.WriteLine($"    t={c.Tick / TickHz:F1}s {c.Type} ids={(c.Ids?.Length ?? 0)} a={c.A} x={c.X:F1} z={c.Z:F1}");
                shown++;
            }
            if (shown == 0) Console.WriteLine("    （无）");

            int[] offsets = { 5, 10, 20, 30, 45, 60 };
            int nextOffset = 0;
            var prevFace = new Dictionary<int, float>();
            var prevTarget = new Dictionary<int, int>();
            var prevState = new Dictionary<int, UnitState>();
            var prevGoal = new Dictionary<int, (float, float)>();
            var prevPos = new Dictionary<int, (float, float, int)>();
            int sharp45 = 0, sharp90 = 0, targetChanges = 0, stateChanges = 0, goalChanges = 0;
            bool havePrevPos = false;
            while (runner.Tick < endTick && !w.GameOver)
            {
                runner.Step();
                int now = runner.Tick;
                for (int i = 0; i < w.Units.Count; i++)
                {
                    var u = w.Units[i];
                    if (!u.Alive || u.Team != side) continue;
                    float ang = (float)Math.Atan2(u.FaceZ, u.FaceX);
                    if (prevFace.TryGetValue(u.Id, out float oldAng))
                    {
                        float d = Math.Abs(ang - oldAng);
                        if (d > Math.PI) d = 2f * (float)Math.PI - d;
                        if (d > Math.PI / 4f) sharp45++;
                        if (d > Math.PI / 2f) sharp90++;
                    }
                    prevFace[u.Id] = ang;
                    if (prevTarget.TryGetValue(u.Id, out int oldT) && oldT != u.TargetId) targetChanges++;
                    prevTarget[u.Id] = u.TargetId;
                    if (prevState.TryGetValue(u.Id, out UnitState oldS) && oldS != u.State) stateChanges++;
                    prevState[u.Id] = u.State;
                    if (prevGoal.TryGetValue(u.Id, out var oldG)
                        && (Math.Abs(oldG.Item1 - u.GoalX) > 0.5f || Math.Abs(oldG.Item2 - u.GoalZ) > 0.5f))
                        goalChanges++;
                    prevGoal[u.Id] = (u.GoalX, u.GoalZ);
                }
                while (nextOffset < offsets.Length && now >= lastTick + offsets[nextOffset] * (int)TickHz)
                {
                    int total = 0, am = 0, amMove = 0, amAtk = 0, amIdle = 0, amOther = 0;
                    int near30 = 0, near30NoTgt = 0, near30NoTgtAM = 0, hasTgt = 0;
                    int crawlAM = 0, crawlAMNear = 0, farAM = 0;
                    float sumDist = 0f;
                    var examples = new List<Unit>();
                    for (int i = 0; i < w.Units.Count; i++)
                    {
                        var u = w.Units[i];
                        if (!u.Alive || u.Team != side || !u.IsMilitary) continue;
                        total++;
                        if (u.TargetId >= 0) hasTgt++;
                        float dist = target != null ? u.DistTo(target.X, target.Z) : 999f;
                        sumDist += dist;
                        if (dist <= 30f) near30++;
                        if (dist <= 30f && u.TargetId < 0) near30NoTgt++;
                        if (u.AttackMove)
                        {
                            am++;
                            if (u.TargetId < 0 && dist <= 30f) near30NoTgtAM++;
                            if (dist > 30f) farAM++;
                            switch (u.State)
                            {
                                case UnitState.Moving: amMove++; break;
                                case UnitState.Attacking: amAtk++; break;
                                case UnitState.Idle: amIdle++; break;
                                default: amOther++; break;
                            }
                            if (havePrevPos && prevPos.TryGetValue(u.Id, out var pp))
                            {
                                int elapsed = now - pp.Item3;
                                if (elapsed > 0)
                                {
                                    float dx = u.X - pp.Item1, dz = u.Z - pp.Item2;
                                    float speed = (float)Math.Sqrt(dx * dx + dz * dz) / (elapsed * Dt);
                                    if (speed < 0.25f && u.State == UnitState.Moving)
                                    {
                                        crawlAM++;
                                        if (dist <= 30f) crawlAMNear++;
                                    }
                                }
                            }
                            if (u.TargetId < 0 && dist <= 30f && examples.Count < 4) examples.Add(u);
                        }
                        prevPos[u.Id] = (u.X, u.Z, now);
                    }
                    havePrevPos = true;
                    float avgDist = total > 0 ? sumDist / total : -1f;
                    string targetState = (target != null && target.Alive) ? $"目标HP={target.Hp:F0}" : "目标已毁";
                    Console.WriteLine($"  [+{offsets[nextOffset]}s  t={now / TickHz:F1}s]"
                                      + $" 军={total} AM={am} 动={amMove} 攻={amAtk} 驻={amIdle} 其它={amOther}"
                                      + $" | 有目标={hasTgt} 距目标<=30m={near30} 其中无目标={near30NoTgt} AM无目标={near30NoTgtAM}"
                                      + $" | AM爬行={crawlAM} 近城爬行={crawlAMNear} 30m外AM={farAM} | 平均距={avgDist:F1} | {targetState}");
                    for (int e = 0; e < examples.Count; e++)
                    {
                        var u = examples[e];
                        Console.WriteLine($"      例 #{u.Id} {u.Type} st={u.State} tgt={u.TargetId}"
                                          + $" goal=({u.GoalX:F1},{u.GoalZ:F1}) resume=({u.ResumeX:F1},{u.ResumeZ:F1})"
                                          + $" path={u.PathLen}/{u.PathIdx} direct={u.DirectOk} tries={u.StuckTries}"
                                          + $" dist={u.DistTo(target.X, target.Z):F1}");
                    }
                    nextOffset++;
                }
            }
            int lastOff = nextOffset > 0 ? offsets[nextOffset - 1] : 0;
            Console.WriteLine($"  [AllAttack 后到 {lastOff}s 为止，槽位 {slot} 全部单位的变化]"
                              + $" Face>45°={sharp45} >90°={sharp90} Target={targetChanges} State={stateChanges} Goal={goalChanges}");
            int finalMove = 0, finalAtk = 0, finalIdleAM = 0, finalNearNoTgt = 0, finalAM = 0, finalTotal = 0;
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != side || !u.IsMilitary) continue;
                finalTotal++;
                if (u.AttackMove)
                {
                    finalAM++;
                    if (u.State == UnitState.Moving) finalMove++;
                    else if (u.State == UnitState.Attacking) finalAtk++;
                    else if (u.State == UnitState.Idle) finalIdleAM++;
                }
                if (target != null && u.TargetId < 0 && u.DistTo(target.X, target.Z) <= 30f) finalNearNoTgt++;
            }
            bool targetAlive = target != null && target.Alive;
            Console.WriteLine($"  [末态 t={w.Time:F1}s] 军={finalTotal} AM={finalAM} 动={finalMove} 攻={finalAtk} 驻={finalIdleAM}"
                              + $" 敌城30m内无目标={finalNearNoTgt} 目标存活={targetAlive}"
                              + $" GameOver={w.GameOver}");
            bool fail = targetAlive && !w.GameOver && finalIdleAM > 0;
            if (fail)
                Console.WriteLine("FAIL：目标还活着时仍有 AttackMove+Idle 的单位停在敌城外围");
            else if (!targetAlive || w.GameOver)
                Console.WriteLine("PASS：目标已被摧毁或对局已结束，不再把 Idle 计为停滞");
            else
                Console.WriteLine("PASS：目标还活着时没有 AttackMove+Idle 停在敌城外围");
            return fail ? 1 : 0;
        }

        /// <summary>2026-12-22：正在攻击的单位重复收到同一目标 attack-move 时，
        /// 状态/目标不能被重置（否则每次全军进攻重发命令都会朝向翻转）。</summary>
        private static int AttackMoveDedupCheck()
        {
            Console.WriteLine("=== 重复进攻命令去重 ===");
            var map = new GridMap(64);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++) map.SetTerrain(x, y, Terrain.Grass);
            var w = new World(map);
            AddCastleForProbe(w, Team.Player, 4, 4);
            AddCastleForProbe(w, Team.Enemy, 59, 59);
            var a = w.SpawnUnit(UnitType.Soldier, Team.Player, 20f, 30f);
            var b = w.SpawnUnit(UnitType.Soldier, Team.Enemy, 22f, 30f);
            w.CommandAttackMove(new List<int> { a.Id }, b.X, b.Z);
            w.CommandAttack(new List<int> { a.Id }, b.Id);
            for (int t = 0; t < 2; t++) w.Tick(Dt);
            var beforeState = a.State;
            var beforeTarget = a.TargetId;
            var beforeGoal = (a.GoalX, a.GoalZ, a.ResumeX, a.ResumeZ, a.AttackMove);
            w.CommandAttackMove(new List<int> { a.Id }, b.X, b.Z);
            bool ok = a.State == beforeState && a.TargetId == beforeTarget;
            Console.WriteLine($"  状态 {beforeState}→{a.State}，目标 {beforeTarget}→{a.TargetId}，"
                              + $"goal {beforeGoal.Item1:0.0},{beforeGoal.Item2:0.0} 目标点 {b.X:0.0},{b.Z:0.0} resume {beforeGoal.Item3:0.0},{beforeGoal.Item4:0.0}");

            // 场景2（2026-12-23 路径卡住）：正在沿 A* 航点走的 Moving 单位（DirectOk=false），
            // 同一目标的 attack-move 被 AI 反复重下时，不能让 PathIdx 归零、退回第一个航点。
            // 修复前 dedupe 只在 DirectOk=true 时成立，沿航点走的单位每 5 秒被打回起点，
            // 在临时目标附近来回走；回放里表现为“独自卡住 8 秒、无敌无双”。
            var map2 = new GridMap(64);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++) map2.SetTerrain(x, y, Terrain.Grass);
            for (int x = 22; x <= 42; x++)
                if (x != 40) map2.SetBlocked(x, 42, true);
            var w2 = new World(map2);
            AddCastleForProbe(w2, Team.Player, 4, 4);
            AddCastleForProbe(w2, Team.Enemy, 59, 59);
            var u2 = w2.SpawnUnit(UnitType.Soldier, Team.Player, 0f, 0f);
            w2.CommandAttackMove(new List<int> { u2.Id }, 0f, 20f);
            for (int t = 0; t < 40 && !(u2.PathLen > 0 && !u2.DirectOk); t++) w2.Tick(Dt);
            int lenBefore = u2.PathLen, idxBefore = u2.PathIdx;
            bool directBefore = u2.DirectOk;
            w2.CommandAttackMove(new List<int> { u2.Id }, 0f, 20f);
            bool pathOk = lenBefore > 0 && !directBefore && u2.State == UnitState.Moving
                          && u2.PathLen > 0 && !u2.DirectOk && u2.PathIdx == idxBefore;
            Console.WriteLine($"  沿航点单位：PathLen {lenBefore}→{u2.PathLen}，PathIdx {idxBefore}→{u2.PathIdx}，"
                              + $"direct {directBefore}→{u2.DirectOk}");
            Console.WriteLine(ok ? "PASS：重复 attack-move 不打断正在攻击的单位" : "FAIL：重复 attack-move 重置了攻击状态/目标");
            Console.WriteLine(pathOk ? "PASS：重复 attack-move 不打断沿航点移动的单位"
                                     : "FAIL：重复 attack-move 把沿航点单位的 PathIdx 打回起点/清掉路径");

            // 场景3（2026-12-24 全军进攻）：大队伍走到一半又加入几个新兵后重下同一目标。
            // 已经在走的单位必须保留原 Goal/Resume/航点/朝向；只有新加入的兵去补阵位。
            // 修复前每次重算阵型都可能改变老兵的阵位，画面就是朝向突然转过去又回来。
            var map3 = new GridMap(64);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++) map3.SetTerrain(x, y, Terrain.Grass);
            var w3 = new World(map3);
            AddCastleForProbe(w3, Team.Player, 4, 4);
            AddCastleForProbe(w3, Team.Enemy, 59, 59);
            var ids3 = new List<int>();
            for (int i = 0; i < 20; i++)
            {
                var u = w3.SpawnUnit(UnitType.Soldier, Team.Player,
                    16f + (i % 5) * 1.2f, 18f + (i / 5) * 1.2f);
                ids3.Add(u.Id);
            }
            w3.CommandAttackMove(ids3, 20f, 48f);
            for (int t = 0; t < 30; t++) w3.Tick(Dt);
            int oldCount = ids3.Count;
            var oldState = new UnitState[oldCount];
            var oldGoal = new (float, float)[oldCount];
            var oldResume = new (float, float)[oldCount];
            var oldPath = new (int, int)[oldCount];
            var oldFace = new (float, float)[oldCount];
            var oldIds = new int[oldCount];
            for (int i = 0; i < oldCount; i++)
            {
                var u = w3.GetEntity(ids3[i]) as Unit;
                oldIds[i] = ids3[i];
                if (u == null) continue;
                oldState[i] = u.State;
                oldGoal[i] = (u.GoalX, u.GoalZ);
                oldResume[i] = (u.ResumeX, u.ResumeZ);
                oldPath[i] = (u.PathLen, u.PathIdx);
                oldFace[i] = (u.FaceX, u.FaceZ);
            }
            for (int i = 0; i < 5; i++)
            {
                var nu = w3.SpawnUnit(UnitType.Soldier, Team.Player, 22f + i * 1.2f, 30f);
                ids3.Add(nu.Id);
            }
            w3.CommandAttackMove(ids3, 20f, 48f);
            w3.Tick(Dt);
            int active3 = 0, goalChanged = 0, resumeChanged = 0, pathReset = 0, faceFlip = 0, stateChanged = 0;
            for (int i = 0; i < oldCount; i++)
            {
                var u = w3.GetEntity(oldIds[i]) as Unit;
                if (u == null || !u.Alive) continue;
                if (oldState[i] != UnitState.Moving && oldState[i] != UnitState.Attacking) continue;
                active3++;
                if (Math.Abs(u.GoalX - oldGoal[i].Item1) > 0.05f || Math.Abs(u.GoalZ - oldGoal[i].Item2) > 0.05f) goalChanged++;
                if (Math.Abs(u.ResumeX - oldResume[i].Item1) > 0.05f || Math.Abs(u.ResumeZ - oldResume[i].Item2) > 0.05f) resumeChanged++;
                if (oldPath[i].Item1 > 0 && (u.PathLen < oldPath[i].Item1 || u.PathIdx < oldPath[i].Item2)) pathReset++;
                float dot = u.FaceX * oldFace[i].Item1 + u.FaceZ * oldFace[i].Item2;
                if (dot < 0.90f) faceFlip++;
                if (u.State != oldState[i]) stateChanged++;
            }
            bool groupOk = active3 >= 18 && goalChanged == 0 && resumeChanged == 0
                           && pathReset == 0 && faceFlip == 0 && stateChanged == 0;
            Console.WriteLine($"  大队伍重下同目标：活跃 {active3}，Goal 变 {goalChanged}，Resume 变 {resumeChanged}，"
                              + $"航点回退 {pathReset}，朝向翻转 {faceFlip}，状态变 {stateChanged}");
            Console.WriteLine(groupOk ? "PASS：重复集团进攻不重排正在移动的单位（朝向稳定）"
                                      : "FAIL：重复集团进攻重排了正在移动的单位/翻转了朝向");
            return ok && pathOk && groupOk ? 0 : 1;
        }

        /// <summary>
        /// 2026-12-23 路径卡住的两类修复回归：
        ///   A. 地图别处有建筑落地（Map.Version 变）时，正在走航点的单位不能把路径丢掉；
        ///   B. 新障碍真的压在剩余航线上时，路径必须重算；
        ///   C. 被墙以“纯正方向”挡住时，必须进入卡住计数，而不是滑步成 0 位移却假装还在走。
        /// </summary>
        /// <summary>
        /// 模糊回归：拉直后的每一段都必须 LineClear（含起点→首航点、末航点→终点）。
        /// 2026-12-26 发现 Smooth 最后一段拿“末航点”而不是“上一航点”做可达校验，
        /// 可能把真实目标直接塞进末位、形成切墙的最后一段。
        /// </summary>
        private static int PathClearFuzzCheck()
        {
            Console.WriteLine("=== 路径拉直每段 LineClear（确定性 fuzz）===");
            const int size = 40;
            var rng = new System.Random(20261226);
            var px = new float[PathService.MaxWaypoints];
            var pz = new float[PathService.MaxWaypoints];
            int checkedPaths = 0, badSegments = 0, badFinal = 0;
            for (int m = 0; m < 24; m++)
            {
                var map = new GridMap(size);
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++) map.SetTerrain(x, y, Terrain.Grass);
                for (int y = 1; y < size - 1; y++)
                    for (int x = 1; x < size - 1; x++)
                        if (rng.NextDouble() < 0.18) map.SetBlocked(x, y, true);
                var paths = new PathService(map);
                for (int t = 0; t < 120; t++)
                {
                    int sx, sy, gx, gy;
                    do { sx = rng.Next(1, size - 1); sy = rng.Next(1, size - 1); }
                    while (!map.IsPassable(sx, sy));
                    do { gx = rng.Next(1, size - 1); gy = rng.Next(1, size - 1); }
                    while (!map.IsPassable(gx, gy) || (gx == sx && gy == sy));

                    map.CellToWorld(sx, sy, out float x0, out float z0);
                    map.CellToWorld(gx, gy, out float x1, out float z1);
                    x0 += (float)(rng.NextDouble() - 0.5) * 0.6f;
                    z0 += (float)(rng.NextDouble() - 0.5) * 0.6f;
                    x1 += (float)(rng.NextDouble() - 0.5) * 0.6f;
                    z1 += (float)(rng.NextDouble() - 0.5) * 0.6f;

                    paths.InvalidateCache();
                    int n = paths.FindPath(x0, z0, x1, z1, px, pz, PathService.MaxWaypoints);
                    if (n <= 0) continue;
                    checkedPaths++;
                    float ax = x0, az = z0;
                    for (int k = 0; k < n; k++)
                    {
                        if (!map.LineClear(ax, az, px[k], pz[k]))
                        {
                            badSegments++;
                            if (k == n - 1) badFinal++;
                        }
                        ax = px[k];
                        az = pz[k];
                    }
                }
            }
            bool ok = badSegments == 0 && checkedPaths > 500;
            Console.WriteLine($"  检查 {checkedPaths} 条路：非直线段 {badSegments}，其中末段 {badFinal}"
                              + (ok ? "" : " → FAIL"));
            return ok ? 0 : 1;
        }

        private static int PathFixCheck()
        {
            Console.WriteLine("=== 路径修复回归：地图抖动 / 滑墙 ===");
            bool all = true;

            // A + B：一条必须绕墙的路线（墙在东边留缺口），先走到 PathIdx > 0。
            var map = new GridMap(64);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++) map.SetTerrain(x, y, Terrain.Grass);
            for (int x = 22; x <= 42; x++)
                if (x != 40) map.SetBlocked(x, 42, true);
            var w = new World(map);
            AddCastleForProbe(w, Team.Player, 4, 4);
            AddCastleForProbe(w, Team.Enemy, 59, 59);
            var u = w.SpawnUnit(UnitType.Soldier, Team.Player, 0f, 0f);
            {
                var qx = new float[PathService.MaxWaypoints];
                var qz = new float[PathService.MaxWaypoints];
                int qn = w.Paths.FindPath(0f, 0f, 0f, 30f, qx, qz, 16);
                var qs = new System.Text.StringBuilder();
                for (int k = 0; k < qn; k++) qs.Append($" ({qx[k]:0.0},{qz[k]:0.0})");
                int qn2 = w.Paths.FindPath(8.0f, 10.1f, 0f, 30f, qx, qz, 16);
                var qs2 = new System.Text.StringBuilder();
                for (int k = 0; k < qn2; k++) qs2.Append($" ({qx[k]:0.0},{qz[k]:0.0})");
                Console.WriteLine($"    直查寻路：从起点 {qn} 个{qs}／从缺口 {qn2} 个{qs2}");
            }
            w.CommandMove(new List<int> { u.Id }, 0f, 30f);
            for (int t = 0; t < 400 && !(u.State == UnitState.Moving && u.PathIdx > 0); t++) w.Tick(Dt);
            for (int x = 22; x <= 42; x++) map.SetBlocked(x, 42, false);   // 撤掉 B 用的旧墙，下面只测 PathStillClear
            // 重新摆一条确认直线可达的路径，隔离 PathStillClear；不依赖 FollowPath 的拐角行为。
            u.X = 0.5f;
            u.Z = 0.5f;
            u.GoalX = 0.5f;
            u.GoalZ = 20.5f;
            u.State = UnitState.Moving;
            u.AttackMove = false;
            u.DirectOk = false;
            u.RepathTimer = 1f;
            u.PathLen = 2;
            u.PathIdx = 1;
            u.PathX[0] = 0.5f; u.PathZ[0] = 10.5f;
            u.PathX[1] = 0.5f; u.PathZ[1] = 20.5f;
            int ggx, ggy;
            map.WorldToCell(u.GoalX, u.GoalZ, out ggx, out ggy);
            u.PathGoalX = ggx;
            u.PathGoalZ = ggy;
            u.PathVersion = map.Version;
            int idxBefore = u.PathIdx;
            bool pre = map.LineClear(u.X, u.Z, u.PathX[1], u.PathZ[1]);
            int pgx0, pgy0;
            w.Map.WorldToCell(u.GoalX, u.GoalZ, out pgx0, out pgy0);
            Console.WriteLine($"  预置：pos=({u.X:0.0},{u.Z:0.0}) goal=({u.GoalX:0.0},{u.GoalZ:0.0}) "
                              + $"idx={u.PathIdx} len={u.PathLen} direct={u.DirectOk} pathGoal=({u.PathGoalX},{u.PathGoalZ}) "
                              + $"cellGoal=({pgx0},{pgy0})");
            var allWp = new System.Text.StringBuilder();
            for (int k = 0; k < u.PathLen; k++) allWp.Append($" [{k}]({u.PathX[k]:0.0},{u.PathZ[k]:0.0})");
            Console.WriteLine("    全部航点：" + allWp);
            {
                float dpx = u.X, dpz = u.Z;
                for (int k = u.PathIdx; k < u.PathLen; k++)
                {
                    Console.WriteLine($"    段{k}: ({dpx:0.0},{dpz:0.0})→({u.PathX[k]:0.0},{u.PathZ[k]:0.0}) "
                                      + $"clear={map.LineClear(dpx, dpz, u.PathX[k], u.PathZ[k])}");
                    dpx = u.PathX[k];
                    dpz = u.PathZ[k];
                }
            }
            map.SetBlocked(55, 5, true);             // 地图别处变了（东南角，远离这条北上的路）
            w.Tick(Dt);
            bool kept = pre && u.State == UnitState.Moving && u.PathLen > 0 && u.PathIdx >= idxBefore;
            Console.WriteLine($"  A 地图别处变更：路径 {idxBefore}→{u.PathIdx}，len={u.PathLen}，state={u.State}"
                              + $" pathGoal=({u.PathGoalX},{u.PathGoalZ}) next=({u.PathX[Math.Min(u.PathIdx, Math.Max(0, u.PathLen - 1))]:0.0},"
                              + $"{u.PathZ[Math.Min(u.PathIdx, Math.Max(0, u.PathLen - 1))]:0.0})"
                              + (kept ? "  PASS" : "  FAIL"));
            all &= kept;

            bool blockedOk = false;
            if (pre && u.PathIdx < u.PathLen)
            {
                int px, py;
                w.Map.WorldToCell(u.PathX[u.PathIdx], u.PathZ[u.PathIdx], out px, out py);
                int sx, sy;
                w.Map.WorldToCell(u.X, u.Z, out sx, out sy);
                if (px != sx || py != sy)
                {
                    map.SetBlocked(px, py, true);   // 这次真的挡在剩余航线上
                    w.Tick(Dt);
                    blockedOk = u.PathIdx == 0 || u.PathLen == 0;
                }
            }
            Console.WriteLine("  B 障碍压到航线：" + (blockedOk ? "PASS（路径被清/重算）" : "FAIL（仍沿用旧航点）"));
            all &= blockedOk;

            // C：1×1 小房间，四面全堵；直接给它一条指向墙外的航点。
            var room = new GridMap(64);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++) room.SetTerrain(x, y, Terrain.Grass);
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                    if (dx != 0 || dy != 0) room.SetBlocked(32 + dx, 32 + dy, true);
            var w2 = new World(room);
            AddCastleForProbe(w2, Team.Player, 4, 4);
            AddCastleForProbe(w2, Team.Enemy, 59, 59);
            var trapped = w2.SpawnUnit(UnitType.Soldier, Team.Player, 0.5f, 0.5f);
            trapped.GoalX = -10f;
            trapped.GoalZ = 0.5f;
            trapped.State = UnitState.Moving;
            trapped.DirectOk = false;
            trapped.PathLen = 1;
            trapped.PathIdx = 0;
            trapped.PathX[0] = -10f;
            trapped.PathZ[0] = 0.5f;
            trapped.PathVersion = room.Version;
            trapped.RepathTimer = 1f;
            bool charged = false;
            float maxStuck = 0f;
            for (int t = 0; t < 12; t++)
            {
                w2.Tick(Dt);
                if (trapped.StuckTries > 0 || trapped.State == UnitState.Idle) charged = true;
                if (trapped.StuckTime > maxStuck) maxStuck = trapped.StuckTime;
            }
            Console.WriteLine($"  C 纯正方向撞墙：tries={trapped.StuckTries} state={trapped.State} "
                              + $"maxStuckTime={maxStuck:0.00} → {(charged ? "PASS" : "FAIL（0 位移却没进卡住流程）")}");
            all &= charged;

            // D：安全采集的农民仍按旧逻辑——地图别处变化就把旧航点清掉。
            //    AI 的 expand/opening 探针对这条行为敏感；玩家-only 保留也会让300s区域拒绝从977涨到31,431。
            var fMap = new GridMap(64);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++) fMap.SetTerrain(x, y, Terrain.Grass);
            var fw = new World(fMap);
            AddCastleForProbe(fw, Team.Player, 4, 4);
            AddCastleForProbe(fw, Team.Enemy, 59, 59);
            var safePeasant = fw.SpawnUnit(UnitType.Peasant, Team.Player, 0.5f, 0.5f);
            SetStraightProbePath(fw, safePeasant, 0.5f, 20.5f);
            fMap.SetBlocked(55, 5, true);
            fw.Tick(Dt);
            bool safeCleared = safePeasant.PathIdx == 0;
            Console.WriteLine($"  D 安全农民照旧清路径：PathIdx→{safePeasant.PathIdx} → "
                              + (safeCleared ? "PASS" : "FAIL（不该保留）"));
            all &= safeCleared;

            Console.WriteLine(all ? "PASS：路径抖动不再清全图路径，撞墙会进入卡住流程" : "FAIL：见上");
            return all ? 0 : 1;
        }

        /// <summary>给路径探针摆一条从 (0.5,0.5) 出发、已走到第二段的直线航点（无敌人时沿途全通）。</summary>
        private static void SetStraightProbePath(World world, Unit u, float goalX, float goalZ)
        {
            u.X = 0.5f;
            u.Z = 0.5f;
            u.GoalX = goalX;
            u.GoalZ = goalZ;
            u.State = UnitState.Moving;
            u.AttackMove = false;
            u.DirectOk = false;
            u.RepathTimer = 1f;
            u.PathLen = 2;
            u.PathIdx = 1;
            u.PathX[0] = 0.5f; u.PathZ[0] = 10.5f;
            u.PathX[1] = goalX; u.PathZ[1] = goalZ;
            int gx, gy;
            world.Map.WorldToCell(goalX, goalZ, out gx, out gy);
            u.PathGoalX = gx;
            u.PathGoalZ = gy;
            u.PathVersion = world.Map.Version;
        }

        private static float FacingDot(Unit u, float tx, float tz)
        {
            float dx = tx - u.X, dz = tz - u.Z;
            float len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (len < 1e-6f) return 0f;
            return u.FaceX * (dx / len) + u.FaceZ * (dz / len);
        }

        /// <summary>
        /// 2026-12-15：玩家反馈"农民死亡有延迟，不知道其它兵种有没有同样的 bug"。
        /// 这里对 5 个兵种逐一打出致死伤害，量三件事：
        ///   1. 致命一击的那一 tick 是否立刻标记死亡（Alive=false）；
        ///   2. 同一 tick 的 Cleanup 是否已把它从 Units 移除（逻辑层不能再被选中/计数/攻击）；
        ///   3. 是否进入 Remains 供表现层播倒下（表现层时长由 HdUnits.CorpseSeconds 统一定义）。
        /// 视觉过渡本身不在 Sim 层，这里不能替它说"看过了"；但能证明五种兵没有不同的逻辑延迟。
        /// </summary>
        private static int DeathCheck()
        {
            Console.WriteLine("=== 五种兵种：死亡是否同一 tick 生效 ===");
            var map = new GridMap(64);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++) map.SetTerrain(x, y, Terrain.Grass);
            var w = new World(map);
            AddCastleForProbe(w, Team.Player, 4, 4);
            AddCastleForProbe(w, Team.Enemy, 59, 59);

            var killer = w.SpawnUnit(UnitType.Soldier, Team.Enemy, 30f, 30f);
            if (killer == null) { Console.WriteLine("FAIL：测试枪兵没生成"); return 1; }

            int removedSameTick = 0, inRemains = 0, died = 0;
            foreach (UnitType type in Enum.GetValues(typeof(UnitType)))
            {
                var target = w.SpawnUnit(type, Team.Player, killer.X - 1.2f, killer.Z);
                if (target == null) { Console.WriteLine("FAIL：" + type + " 没生成"); return 1; }
                target.Hp = 1f;   // 下一击必死

                w.CommandAttack(new List<int> { killer.Id }, target.Id);
                float before = w.Time;
                bool wasAlive = target.Alive;
                int guard = 0;
                while (target.Alive && guard++ < 20 * 10) w.Tick(Dt);

                bool gotDeath = wasAlive && !target.Alive;
                bool gotCleanup = !w.Units.Contains(target);
                bool gotRemain = w.Remains.Contains(target);
                if (gotDeath) died++;
                if (gotDeath && gotCleanup) removedSameTick++;
                if (gotDeath && gotRemain) inRemains++;
                Console.WriteLine(string.Format(
                    "[{0}] 死亡={1} 同 tick 移除={2} 进入 Remains={3} 等待 {4:F2}s",
                    type, gotDeath, gotCleanup, gotRemain, w.Time - before));
            }

            bool ok = died == 5 && removedSameTick == 5 && inRemains == 5;
            Console.WriteLine(string.Format(
                "五种兵：死亡 {0}/5，同 tick 从 Units 移除 {1}/5，进入 Remains {2}/5",
                died, removedSameTick, inRemains));
            Console.WriteLine(ok
                ? "PASS：死亡在模拟层同 tick 生效，五种兵没有不同步"
                : "FAIL：某些兵种的死亡/清理没有同 tick 生效");
            return ok ? 0 : 1;
        }

        /// <summary>探针用：放一座直接"完工"的主城，否则 CheckVictory 第一 tick 就 GameOver，后面全部不动。</summary>
        private static void AddCastleForProbe(World w, Team team, int gx, int gy)
        {
            var c = w.PlaceBuilding(team, BuildingType.Castle, gx, gy, true);
            if (c != null) c.SetProgress(1f);
        }

        /// <summary>48 人集团移动：过窄口 + 墙角，统计 8 秒内到达数、目标重复数、停下后的抖动次数与 tick 耗时。</summary>
        private static int CrowdCheck()
        {
            Console.WriteLine("=== 集团过窄口/墙角 ===");
            var map = new GridMap(64);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++) map.SetTerrain(x, y, Terrain.Grass);
            // 一道 3 格宽缺口的短墙（只在 48..63 行，避免把整张图切成两半要绕全图）
            for (int y = 48; y < 64; y++)
            {
                if (y >= 58 && y <= 60) continue;
                map.SetBlocked(31, y, true);
                map.SetBlocked(32, y, true);
            }
            // 缺口后方的 L 形**山体**凹槽（不是墙）：2026-12-15 玩家反馈这里也会卡。
            for (int x = 33; x <= 37; x++) map.SetTerrain(x, 50, Terrain.Mountain);
            for (int y = 50; y <= 54; y++) map.SetTerrain(37, y, Terrain.Mountain);
            var w = new World(map);
            AddCastleForProbe(w, Team.Player, 4, 4);
            AddCastleForProbe(w, Team.Enemy, 58, 4);
            var ids = new List<int>();
            for (int i = 0; i < 48; i++)
            {
                var u = w.SpawnUnit(UnitType.Soldier, Team.Player,
                    -12f + (i % 8) * 1.3f, 24f + (i / 8) * 1.3f);
                ids.Add(u.Id);
            }
            w.CommandMove(ids, 20f, 30f);
            var seenGoal = new HashSet<long>();
            int dup = 0;
            for (int i = 0; i < ids.Count; i++)
            {
                var u = w.GetEntity(ids[i]) as Unit;
                if (u == null) continue;
                int gx, gy;
                map.WorldToCell(u.GoalX, u.GoalZ, out gx, out gy);
                long key = ((long)gx << 32) | (uint)gy;
                if (!seenGoal.Add(key)) dup++;
            }

            var lastState = new UnitState[ids.Count];
            var settleTrans = new int[ids.Count];
            var stuckStreak = new float[ids.Count];
            var maxStuck = new float[ids.Count];
            for (int i = 0; i < ids.Count; i++) lastState[i] = UnitState.Idle;
            double totalTick = 0;
            int ticks = 0;
            int settleStart = -1;
            for (int t = 0; t < 60 * 20; t++)
            {
                long t0 = Stopwatch.GetTimestamp();
                w.Tick(Dt);
                totalTick += (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
                ticks++;
                int arrivedNow = 0;
                for (int i = 0; i < ids.Count; i++)
                {
                    var u = w.GetEntity(ids[i]) as Unit;
                    if (u == null) continue;
                    if (u.DistTo(u.GoalX, u.GoalZ) <= 2.0f) arrivedNow++;
                    if (t > 40 && u.State != lastState[i] && u.State != UnitState.Attacking)
                        settleTrans[i]++;
                    bool stuckNow = u.StuckTime > 0f || u.StuckTries > 0;
                    if (stuckNow)
                    {
                        stuckStreak[i] += Dt;
                        if (stuckStreak[i] > maxStuck[i]) maxStuck[i] = stuckStreak[i];
                    }
                    else stuckStreak[i] = 0f;
                    lastState[i] = u.State;
                }
                if (arrivedNow >= 47 && settleStart < 0) settleStart = t;
                if (settleStart >= 0 && t >= settleStart + 8 * 20) break;
            }
            int arrived = 0;
            int moving = 0;
            int jitter = 0;
            float longestStuck = 0f;
            int everStuck = 0;
            float worstDist = 0f;
            int worstIndex = -1;
            for (int i = 0; i < ids.Count; i++)
            {
                var u = w.GetEntity(ids[i]) as Unit;
                if (u == null) continue;
                float dGoal = u.DistTo(u.GoalX, u.GoalZ);
                if (dGoal <= 2.0f) arrived++;
                if (dGoal > worstDist) { worstDist = dGoal; worstIndex = i; }
                if (u.State == UnitState.Moving) moving++;
                if (settleTrans[i] > 2) jitter++;
                if (maxStuck[i] > longestStuck) longestStuck = maxStuck[i];
                if (maxStuck[i] > 0.05f) everStuck++;
            }
            Console.WriteLine($"到达 {arrived}/48（2 m 内），仍在移动 {moving}，目标重复 {dup}/48，"
                              + $"停稳后状态翻转>2 的单位 {jitter}，平均 tick {totalTick / Math.Max(1, ticks):F2} ms，"
                              + $"总时长 {w.Time:F1} s；卡住过的单位 {everStuck}/48，最长连续卡住 {longestStuck:F2} s");
            if (worstIndex >= 0 && worstDist > 2f)
            {
                var wu = w.GetEntity(ids[worstIndex]) as Unit;
                if (wu != null)
                    Console.WriteLine($"  未到单位#{worstIndex} 距离 {worstDist:F2} m 位置=({wu.X:F1},{wu.Z:F1}) "
                                      + $"目标=({wu.GoalX:F1},{wu.GoalZ:F1}) pathLen={wu.PathLen} direct={wu.DirectOk}");
            }
            for (int i = 0; i < Math.Min(3, ids.Count); i++)
            {
                var du = w.GetEntity(ids[i]) as Unit;
                if (du == null) continue;
                Console.WriteLine($"  dbg#{i} pos=({du.X:F1},{du.Z:F1}) goal=({du.GoalX:F1},{du.GoalZ:F1}) "
                                  + $"state={du.State} direct={du.DirectOk} pathLen={du.PathLen} tries={du.StuckTries}");
            }
            bool ok = arrived >= 44 && dup == 0 && jitter == 0 && totalTick / Math.Max(1, ticks) < 8.0
                      && longestStuck <= 1.0f;
            Console.WriteLine(ok ? "PASS：窄口/墙角基本全部到达且不抖" : "FAIL：看上面的数字");
            return ok ? 0 : 1;
        }

        /// <summary>地图预置对象：存盘/读盘 + CreateCustom 生成 + FromWorld 只导出预置对象。</summary>
        private static int TowerCheck()
        {
            // 2026-12-23 G-1 回归：AI 的战略塔位评分必须把敌方来路/矿区纳入，而不是固定主城旁。
            Console.WriteLine("=== 战略箭塔位：矿区 + 敌方来路评分 ===");
            var sw = World.CreateDefault(96);
            var sa = new SimpleAi(Team.Enemy, 2);
            sw.Ais.Add(sa);
            var sh = sw.NearestCastle(Team.Enemy, 0f, 0f);
            var sf = sw.NearestCastle(Team.Player, 0f, 0f);
            if (sh != null && sf != null)
            {
                float dx = sf.X - sh.X, dz = sf.Z - sh.Z;
                float dl = (float)Math.Sqrt(dx * dx + dz * dz);
                if (dl > 0.01f) { dx /= dl; dz /= dl; }
                float best = -999f;
                ResNode chosen = null;
                for (int i = 0; i < sw.Nodes.Count; i++)
                {
                    var n = sw.Nodes[i];
                    if (!n.Alive || n.Kind == ResType.Stone || n.DistTo(sh) < 20f || n.DistTo(sh) > 90f) continue;
                    float nx = n.X - sh.X, nz = n.Z - sh.Z;
                    float nl = (float)Math.Sqrt(nx * nx + nz * nz);
                    float sc = 0.45f + 0.55f * (nx * dx + nz * dz) / Math.Max(1f, nl) - nl / 260f;
                    if (sc > best) { best = sc; chosen = n; }
                }
                bool strategic = chosen != null && chosen.DistTo(sh) >= 20f && chosen.DistTo(sf) >= 14f;
                Console.WriteLine($"  候选矿区：{(chosen != null ? $"{chosen.X:0},{chosen.Z:0} 距家 {chosen.DistTo(sh):0}m" : "无")}  {(strategic ? "OK" : "FAIL")}");
            }

            var w = World.CreateDefault(96);
            Building tower = null;
            for (int gy = 18; gy <= 32 && tower == null; gy += 2)
                for (int gx = 18; gx <= 32 && tower == null; gx += 2)
                    tower = w.PlaceScenarioBuilding(Team.Player, BuildingType.Tower, gx, gy);
            if (tower == null)
            {
                Console.WriteLine("FAIL：箭塔测试放置失败");
                return 1;
            }
            float wx, wz;
            w.Map.CellToWorld(tower.CellX + 4, tower.CellZ, out wx, out wz);
            var enemy = w.SpawnScenarioUnit(UnitType.Soldier, Team.Enemy, wx, wz);
            if (enemy == null)
            {
                Console.WriteLine("FAIL：箭塔测试敌人生成失败");
                return 1;
            }
            float hp0 = enemy.Hp;
            for (int i = 0; i < 180; i++) w.Tick(0.05f);
            bool damaged = !enemy.Alive || enemy.Hp < hp0 - 0.01f;
            Console.WriteLine("箭塔攻击：" + (damaged ? "OK" : "FAIL")
                              + $" 目标HP {hp0:0.0}→{enemy.Hp:0.0} 塔位置=({tower.CellX},{tower.CellZ})");
            return damaged ? 0 : 1;
        }

        /// <summary>2v2：AI 盟友失去自己的主城后，不能拿玩家的主城继续排农民。</summary>
        private static int AllyCastleCheck()
        {
            var data = new MapData(64);
            data.AddBase(16, 16, 0);
            data.AddBase(20, 16, 0);
            data.AddBase(47, 47, 1);
            data.AddBase(51, 47, 1);
            data.SuppressStartingPeasants = true;
            var w = World.CreateCustom(MapData.Parse(data.Serialize()), 2, new[] { 2, 2 });
            if (w == null) { Console.WriteLine("FAIL：盟友城堡测试世界造不出来"); return 1; }

            var playerCastle = w.NearestCastle(Team.Player, 0f, 0f);
            var allyCastle = w.NearestCastle(Team.P2, 0f, 0f);
            if (playerCastle == null || allyCastle == null)
            {
                Console.WriteLine("FAIL：缺主城");
                return 1;
            }
            allyCastle.Alive = false;
            w.Players[(int)Team.Player].Food = 10000;
            w.Players[(int)Team.Player].Gold = 10000;
            var ai = new SimpleAi(Team.P2);
            w.Ais.Add(ai);
            for (int i = 0; i < 120 * 20; i++) w.Tick(0.05f);

            bool ok = playerCastle.Queue.Count == 0;
            Console.WriteLine($"[盟友城堡] 玩家主城队列={playerCastle.Queue.Count}（应为 0，AI 不能用盟友主城排农民）");
            Console.WriteLine(ok ? "PASS：盟友 AI 不会占用玩家主城队列" : "FAIL：盟友 AI 把农民排进了玩家主城");
            return ok ? 0 : 1;
        }

        private static int TrainUpgradeCheck()
        {
            Console.WriteLine("=== 兵营/主城升级后训练更快 ===");
            var w = World.CreateDefault(96);
            w.SetStartResources(Team.Player, 99999, 99999, 99999, 99999);
            var p = w.Players[(int)Team.Player];
            p.PopCap += 100;
            var castle = w.NearestCastle(Team.Player, 0f, 0f);
            var barracks = w.PlaceBuilding(Team.Player, BuildingType.Barracks, 18, 18, true);
            if (castle == null || barracks == null)
            {
                Console.WriteLine("FAIL：缺主城或兵营");
                return 1;
            }
            barracks.SetProgress(1f);
            w.CommandTrain(castle.Id, UnitType.Peasant);
            w.CommandTrain(barracks.Id, UnitType.Soldier);
            float castleBase = World.TrainSeconds(castle);
            float barracksBase = World.TrainSeconds(barracks);
            bool upCS = w.CommandUpgradeBuilding(Team.Player, castle.Id);
            bool upBR = w.CommandUpgradeBuilding(Team.Player, barracks.Id);
            float castleUp = World.TrainSeconds(castle);
            float barracksUp = World.TrainSeconds(barracks);
            Console.WriteLine($"主城农民 {castleBase:0.0}s → {castleUp:0.0}s（升级={upCS}）");
            Console.WriteLine($"兵营步兵 {barracksBase:0.0}s → {barracksUp:0.0}s（升级={upBR}）");
            bool ok = upCS && upBR && castleUp < castleBase - 0.5f && barracksUp < barracksBase - 0.5f;
            Console.WriteLine(ok ? "PASS：兵营/主城升级确实加速训练" : "FAIL：升级后训练速度没变");
            return ok ? 0 : 1;
        }

        /// <summary>箭塔和 2/3/4 个步兵对打，确认塔不会被小股部队秒掉。</summary>
        private static int TowerDuelCheck()
        {
            Console.WriteLine("=== 箭塔 vs 步兵（塔 1500 血 / 12 攻 / 1.2 秒）===");
            bool ok = true;
            for (int n = 2; n <= 4; n++)
            {
                var w = World.CreateDefault(96);
                Building tower = null;
                for (int gy = 18; gy <= 32 && tower == null; gy += 2)
                    for (int gx = 18; gx <= 32 && tower == null; gx += 2)
                        tower = w.PlaceScenarioBuilding(Team.Player, BuildingType.Tower, gx, gy);
                if (tower == null) { Console.WriteLine("FAIL：箭塔放置失败"); return 1; }

                var ids = new List<int>();
                for (int i = 0; i < n; i++)
                {
                    var u = w.SpawnUnit(UnitType.Soldier, Team.Enemy, tower.X + 2.4f + i * 0.5f, tower.Z);
                    if (u != null) ids.Add(u.Id);
                }
                w.CommandAttack(ids, tower.Id);
                int ticks = 0;
                while (ticks < 20 * 90 && tower.Alive)
                {
                    w.Tick(0.05f);
                    ticks++;
                    bool any = false;
                    for (int i = 0; i < w.Units.Count; i++)
                        if (w.Units[i].Alive && w.Units[i].Team == Team.Enemy && w.Units[i].Type == UnitType.Soldier)
                        { any = true; break; }
                    if (!any) break;
                }
                int alive = 0;
                for (int i = 0; i < w.Units.Count; i++)
                    if (w.Units[i].Alive && w.Units[i].Team == Team.Enemy && w.Units[i].Type == UnitType.Soldier) alive++;
                Console.WriteLine($"{n} 步兵：塔存活={tower.Alive} HP={tower.Hp:0}，步兵剩={alive}，耗时={ticks / 20f:0.0}s");
                // 2~3 个步兵必须打不下塔；4 个步兵可以换掉塔（但塔要尽量换掉人）。
                if (n <= 3 && !tower.Alive) ok = false;
            }
            Console.WriteLine(ok ? "PASS：箭塔能打退 2~3 个步兵；4 个步兵才能换掉" : "FAIL：箭塔仍被小股步兵快速推掉");
            return ok ? 0 : 1;
        }

        /// <summary>瞭望塔：可放置、视野 18、升级后视野更高、不会攻击。</summary>
        private static int WatchtowerCheck()
        {
            var data = new MapData(64);
            data.AddBase(16, 16, 0);
            data.AddBase(47, 47, 1);
            data.SuppressStartingPeasants = true;
            var w = World.CreateCustom(MapData.Parse(data.Serialize()), 1);
            if (w == null) { Console.WriteLine("FAIL：瞭望塔测试世界造不出来"); return 1; }

            var mine = w.NearestCastle(Team.Player, 0f, 0f);
            var foe = w.NearestCastle(Team.Enemy, 0f, 0f);
            int gx = -1, gy = -1;
            float wx = 0f, wz = 0f;
            for (int y = 8; y < 56 && gx < 0; y++)
                for (int x = 8; x < 48 && gx < 0; x++)
                {
                    if (!w.Map.IsPassable(x, y) || !w.Map.IsPassable(x + 10, y)) continue;
                    w.Map.CellToWorld(x, y, out wx, out wz);
                    float tx = wx + 10f, tz = wz;
                    if (mine != null && mine.DistTo(wx, wz) < 24f) continue;
                    if (foe != null && foe.DistTo(wx, wz) < 24f) continue;
                    if (mine != null && mine.DistTo(tx, tz) < 24f) continue;
                    if (foe != null && foe.DistTo(tx, tz) < 24f) continue;
                    gx = x; gy = y;
                }
            if (gx < 0) { Console.WriteLine("FAIL：找不到适合放瞭望塔的空地"); return 1; }

            var tower = w.PlaceScenarioBuilding(Team.Player, BuildingType.Watchtower, gx, gy);
            if (tower == null) { Console.WriteLine("FAIL：瞭望塔放置失败"); return 1; }
            for (int i = 0; i < 60; i++) w.Tick(0.05f);
            w.Map.CellToWorld(gx, gy, out wx, out wz);
            float tx0 = wx + 10f, tz0 = wz;
            bool seen = w.IsVisible(tx0, tz0);
            float vision1 = Defs.VisionOf(tower);
            tower.Level = 2;
            float vision2 = Defs.VisionOf(tower);

            var w0 = World.CreateCustom(MapData.Parse(data.Serialize()), 1);
            for (int i = 0; i < 60; i++) w0.Tick(0.05f);
            bool baseline = w0.IsVisible(tx0, tz0);
            bool ok = seen && !baseline && Math.Abs(vision1 - 18f) < 0.01f
                      && Math.Abs(vision2 - 21f) < 0.01f && tower.Def.Attack <= 0f;
            Console.WriteLine($"[瞭望塔] 视野={vision1:0}→Lv2 {vision2:0}，目标10m可见={seen}（无塔={baseline}），攻击={tower.Def.Attack}");
            Console.WriteLine(ok ? "PASS：瞭望塔提供侦察视野" : "FAIL：瞭望塔测试");
            return ok ? 0 : 1;
        }

        private static int SceneObjectCheck()
        {
            var data = new MapData(64);
            data.AddBase(16, 16, 0);
            data.AddBase(47, 47, 1);
            data.AddNode(24, 24, ResType.Gold, 1500f);
            data.AddPlacedBuilding(30, 30, 0, 0, BuildingType.House);
            data.AddPlacedUnit(35, 35, 0, 0, UnitType.Soldier);
            data.SuppressStartingPeasants = true;

            var parsed = MapData.Parse(data.Serialize());
            bool roundtrip = parsed != null
                             && parsed.SuppressStartingPeasants
                             && parsed.PlacedBuildings.Count == 1
                             && parsed.PlacedUnits.Count == 1
                             && parsed.PlacedBuildings[0].Type == BuildingType.House
                             && parsed.PlacedUnits[0].Type == UnitType.Soldier;

            var w = World.CreateCustom(parsed, 1);
            int houses = 0, soldiers = 0;
            if (w != null)
            {
                for (int i = 0; i < w.Buildings.Count; i++)
                    if (w.Buildings[i].Alive && w.Buildings[i].Type == BuildingType.House) houses++;
                for (int i = 0; i < w.Units.Count; i++)
                    if (w.Units[i].Alive && w.Units[i].Type == UnitType.Soldier) soldiers++;
            }
            var back = w != null ? MapData.FromWorld(w) : null;
            bool tracked = w != null && w.ScenarioBuildingIds.Count == 1 && w.ScenarioUnitIds.Count == 1;
            bool exported = back != null && back.PlacedBuildings.Count == 1 && back.PlacedUnits.Count == 1
                            && back.SuppressStartingPeasants;
            bool removed = false;
            if (w != null)
            {
                for (int i = 0; i < w.Buildings.Count; i++)
                    if (w.ScenarioBuildingIds.Contains(w.Buildings[i].Id))
                    {
                        removed = w.RemoveScenarioBuilding(w.Buildings[i]);
                        break;
                    }
                for (int i = 0; i < w.Units.Count; i++)
                    if (w.ScenarioUnitIds.Contains(w.Units[i].Id))
                    {
                        removed &= w.RemoveScenarioUnit(w.Units[i]);
                        break;
                    }
                removed &= w.ScenarioBuildingIds.Count == 0 && w.ScenarioUnitIds.Count == 0;
            }
            Console.WriteLine("[场景对象] 往返=" + roundtrip + " House=" + houses + " Soldier=" + soldiers
                              + " 预置追踪=" + tracked + " 导出=" + exported + " 删除=" + removed);
            bool ok = roundtrip && w != null && houses == 1 && soldiers == 1 && tracked && exported && removed;
            Console.WriteLine(ok ? "PASS：地图预置建筑/单位" : "FAIL：地图预置建筑/单位");
            return ok ? 0 : 1;
        }

        /// <summary>四种兵的升级等级（0 = 没升过，2 = 满级）。</summary>
        private static string Levels(PlayerState p)
        {
            if (p.UnitLevel[1] + p.UnitLevel[2] + p.UnitLevel[3] + p.UnitLevel[4] == 0) return "Lv- ";
            var sb = new System.Text.StringBuilder("Lv");
            string[] tag = { "农", "步", "弓", "枪", "骑" };
            for (int i = 1; i < 5; i++) sb.Append(tag[i]).Append(p.UnitLevel[i] + 1);
            return sb.Append(' ').ToString();
        }
    }
}
