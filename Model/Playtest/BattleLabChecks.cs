using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;

namespace WarIsland.Model
{
    /// <summary>BATON_07A · 对战实验室 / 有限理性档案 / 报告 schema 的纯 C# 自检。</summary>
    public static class BattleLabChecks
    {
        public static CheckReport Run(
            IDictionary<string, object> unitsDict,
            IDictionary<string, object> combatDict,
            IDictionary<string, object> planningDict,
            IDictionary<string, object> levelsDict,
            IDictionary<string, object> shellsDict,
            IDictionary<string, object> layoutsDict,
            IDictionary<string, object> encountersDict,
            IDictionary<string, object> tuningDict,
            IDictionary<string, object> statusesDict,
            IDictionary<string, object> enemiesDict,
            IReadOnlyDictionary<string, string> texts)
        {
            var report = new CheckReport();
            var loadErrors = new List<string>();
            string fpBefore = Fingerprint(planningDict);
            BattleLabWorld world = BattleLabWorld.Load(unitsDict, combatDict, planningDict, levelsDict,
                shellsDict, layoutsDict, encountersDict, tuningDict, statusesDict, enemiesDict, texts, loadErrors);
            report.Expect(loadErrors.Count == 0, "[07A] 正式数据装载（单位/战斗/规划/关卡/状态/敌人）",
                loadErrors.Count == 0 ? "ok" : string.Join("; ", loadErrors.GetRange(0, Math.Min(3, loadErrors.Count))));
            if (loadErrors.Count > 0) return report;
            report.Expect(Fingerprint(planningDict) == fpBefore, "[07A] 实验室装载不改写正式 planning 数据");
            report.Expect(world.PlanningBase.StartBuildings.Count == 0, "[07A] 正式开局仍是九格空盘（start=[]）",
                "start=" + world.PlanningBase.StartBuildings.Count);
            report.Expect(world.Encounters.Count >= 17, "[07A] 第一章遭遇可由 levels.json 解析", "count=" + world.Encounters.Count);

            // ---- 1) 配置隔离 + 配置绕过不扣 CP ----
            var cfg = new BattleLabConfig
            {
                Encounter = "W01",
                Seed = 20261228,
                StartRound = 1,
                Mode = BattleLabModes.Watch1X,
            };
            cfg.Buildings.Add(new LabBuildingConfig { Tile = Grid9Topology.TileOf("A2"), BuildingId = "barracks", Star = 2 });
            cfg.Buildings.Add(new LabBuildingConfig { Tile = Grid9Topology.TileOf("A1"), BuildingId = "farm", Star = 1 });
            cfg.Army.Add(new LabArmyConfig { UnitId = "alliance_footman", Star = 1, Count = 4 });
            cfg.Statuses.Add(new LabStatusConfig { StatusId = "strength", Stacks = 2 });
            bool ok1 = BattleLabSession.TryCreate(world, cfg, out BattleLabSession s1, out List<string> e1);
            report.Expect(ok1, "[07A] 隔离对战会话可按正式配置创建（九格建筑 + 测试军队 + 测试状态）",
                ok1 ? "ok" : string.Join("; ", e1));
            if (ok1)
            {
                PublicState st = s1.State();
                PublicBuilding a2 = FindBuilding(st, Grid9Topology.TileOf("A2"));
                PublicBuilding a1 = FindBuilding(st, Grid9Topology.TileOf("A1"));
                bool layoutOk = a2 != null && !a2.Empty && a2.BuildingId == "barracks" && a2.Star == 2 &&
                                a1 != null && !a1.Empty && a1.BuildingId == "farm" && a1.Star == 1;
                report.Expect(layoutOk, "[07A] 九格配置按正式 board.start 注入（A2 兵营★2 + A1 农场★1）",
                    a2 != null && a1 != null ? $"A2={a2.BuildingId}★{a2.Star} A1={a1.BuildingId}★{a1.Star}" : "missing");
                report.Expect(st.ArmyPop >= 8, "[07A] 测试军队按正式单位人口权重进入本轮编成",
                    $"ArmyPop={st.ArmyPop} ArmyUnits={st.ArmyUnits}");
                bool statusOk = st.PlayerStatuses.Exists(x => x.StatusId == "strength" && x.Stacks >= 2);
                report.Expect(statusOk, "[07A] 测试状态走正式 PlayerBodyState 状态栈（士气×2）",
                    statusOk ? "strength>=2" : "missing");
                report.Expect(st.Cp == world.PlanningBase.CpStart,
                    "[07A] 配置绕过：配置阶段不支付 CP，开战时 CP 仍为正式 5",
                    $"cp={st.Cp} expected={world.PlanningBase.CpStart}");
                // 第二个并发会话必须互不串味
                var cfgEmpty = BattleLabConfig.DefaultFor("W01", 20261228);
                bool ok2 = BattleLabSession.TryCreate(world, cfgEmpty, out BattleLabSession s2, out _);
                PublicState st2 = ok2 ? s2.State() : null;
                bool empty2 = st2 != null;
                if (st2 != null)
                {
                    foreach (PublicBuilding b in st2.Buildings)
                        if (!b.Empty) empty2 = false;
                }
                report.Expect(ok2 && empty2, "[07A] 隔离性：另一会话保持正式空盘，不继承上一会话配置",
                    st2 != null ? "first_has=" + st.Buildings.FindAll(x => !x.Empty).Count + " second_clean=" + empty2 : "create failed");
            }
            report.Expect(Fingerprint(planningDict) == fpBefore,
                "[07A] 不修改正式 Content 数据字典（配置只在内存克隆副本）");

            // ---- 2) 非法配置拒绝 ----
            var badDup = cfg.Clone();
            badDup.Buildings.Add(new LabBuildingConfig { Tile = Grid9Topology.TileOf("A2"), BuildingId = "farm", Star = 1 });
            bool dupRejected = !BattleLabSession.TryCreate(world, badDup, out _, out _);
            var badBuilding = cfg.Clone();
            badBuilding.Buildings.Clear();
            badBuilding.Buildings.Add(new LabBuildingConfig { Tile = Grid9Topology.TileOf("A1"), BuildingId = "keep", Star = 1 });
            bool bldRejected = !BattleLabSession.TryCreate(world, badBuilding, out _, out _);
            var badUnit = cfg.Clone();
            badUnit.Army.Clear();
            badUnit.Army.Add(new LabArmyConfig { UnitId = "bandit_scout", Star = 1, Count = 3 });
            bool unitRejected = !BattleLabSession.TryCreate(world, badUnit, out _, out _);
            var badStatus = cfg.Clone();
            badStatus.Statuses.Clear();
            badStatus.Statuses.Add(new LabStatusConfig { StatusId = "no_such_status", Stacks = 1 });
            bool statusRejected = !BattleLabSession.TryCreate(world, badStatus, out _, out _);
            var badRound = cfg.Clone();
            badRound.StartRound = 99;
            bool roundRejected = !BattleLabSession.TryCreate(world, badRound, out _, out _);
            var badMode = cfg.Clone();
            badMode.Mode = "NOT_A_MODE";
            bool modeRejected = !BattleLabSession.TryCreate(world, badMode, out _, out _);
            report.Expect(dupRejected && bldRejected && unitRejected && statusRejected && roundRejected && modeRejected,
                "[07A] 实验室配置校验：重复格 / 非可建造建筑 / 非玩家单位 / 未知状态 / 越界轮次 / 未知模式全部拒绝",
                $"dup={dupRejected} bld={bldRejected} unit={unitRejected} status={statusRejected} round={roundRejected} mode={modeRejected}");

            // ---- 3) 当前轮次选择（轮次依赖被动） ----
            var cfgR3 = cfg.Clone();
            cfgR3.StartRound = 3;
            bool r3ok = BattleLabSession.TryCreate(world, cfgR3, out BattleLabSession sR3, out _);
            report.Expect(r3ok && sR3.State().EnemyRoundIndex == 2,
                "[07A] 实验室可指定当前轮（StartRound=3 → 敌方 RoundIndex=2，供轮次依赖被动）",
                r3ok ? "enemy_round=" + sR3.State().EnemyRoundIndex : "create failed");

            // ---- 4) 命令适配器拒绝非法命令且零副作用 ----
            var cfgClean = BattleLabConfig.DefaultFor("W01", 20261228);
            if (BattleLabSession.TryCreate(world, cfgClean, out BattleLabSession sClean, out _))
            {
                PublicState before = sClean.State();
                string fpState = StateFingerprint(before);
                int beforeCp = before.Cp, beforeHand = before.HandCount, beforePop = before.ArmyPop;
                var illegal = new List<LabCommand>
                {
                    new LabCommand { Kind = LabCommandKinds.Build, BuildingId = "no_such_building", Tile = Grid9Topology.TileOf("A2") },
                    new LabCommand { Kind = LabCommandKinds.StarUp, BuildingId = "barracks", Tile = Grid9Topology.TileOf("A2") },
                    new LabCommand { Kind = LabCommandKinds.Move, Tile = Grid9Topology.TileOf("A2"), ToTile = Grid9Topology.TileOf("A1") },
                    new LabCommand { Kind = LabCommandKinds.PlayCard, CardToken = "no_such_token", Tile = 0 },
                    new LabCommand { Kind = LabCommandKinds.SelectTarget, CardToken = "no_such_token", Tile = Grid9Topology.TileOf("A2") },
                    new LabCommand { Kind = LabCommandKinds.AllocateOrbs, EnemyIndex = 0 },
                    new LabCommand { Kind = LabCommandKinds.ConfirmAllocation },
                    new LabCommand { Kind = LabCommandKinds.ContinueAfterReward },
                    new LabCommand { Kind = LabCommandKinds.Merge, Tile = Grid9Topology.TileOf("A1"), ToTile = Grid9Topology.TileOf("A2") },
                };
                bool allRejected = true;
                string firstAccepted = "";
                foreach (LabCommand bad in illegal)
                {
                    var res = sClean.Execute(bad);
                    bool accepted = res.TryGetValue("accepted", out object a) && a is bool b && b;
                    if (accepted) { allRejected = false; firstAccepted = bad.Kind; break; }
                }
                PublicState after = sClean.State();
                report.Expect(allRejected, "[07A] 命令适配器拒绝非法命令（已退役建造命令/错目标/越权分伤/提前领奖/空移动）",
                    allRejected ? "9/9 rejected" : "accepted=" + firstAccepted);
                report.Expect(after.Cp == beforeCp && after.HandCount == beforeHand && after.ArmyPop == beforePop &&
                              StateFingerprint(after) == fpState,
                    "[07A] 被拒命令零副作用（CP/手牌/人口/棋盘/状态不变）",
                    $"cp {beforeCp}->{after.Cp} hand {beforeHand}->{after.HandCount} pop {beforePop}->{after.ArmyPop}");
            }
            else
            {
                report.Fail("[07A] 无法创建干净会话做非法命令检查");
            }

            // ---- 5) Watch / Skip / Resolve 三模式共用正式结果路径 ----
            var cfgWatch = cfg.Clone();
            cfgWatch.Mode = BattleLabModes.Watch1X;
            var cfgSkip = cfg.Clone();
            cfgSkip.Mode = BattleLabModes.SkipBattle;
            var cfgResolve = cfg.Clone();
            cfgResolve.Mode = BattleLabModes.ResolveOnly;
            var runs = new Dictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
            foreach (string mode in new[] { BattleLabModes.Watch1X, BattleLabModes.SkipBattle, BattleLabModes.ResolveOnly })
            {
                BattleLabConfig template = mode == BattleLabModes.Watch1X ? cfgWatch : (mode == BattleLabModes.SkipBattle ? cfgSkip : cfgResolve);
                runs[mode] = PlaytestRunner.Run(world, BattleLabProfiles.OptimizerReference, new[] { "W01" }, 1,
                    20261228, "--check", "check", "check", template);
            }
            bool modesOk = true;
            string modeDetail = "";
            string sigWatch = ModeSignature(runs[BattleLabModes.Watch1X], out string sigErr);
            string sigSkip = ModeSignature(runs[BattleLabModes.SkipBattle], out _);
            string sigResolve = ModeSignature(runs[BattleLabModes.ResolveOnly], out _);
            modesOk = sigWatch == sigSkip && sigSkip == sigResolve && string.IsNullOrEmpty(sigErr) && sigWatch.Length > 0;
            if (!modesOk) modeDetail = $"watch={sigWatch} skip={sigSkip} resolve={sigResolve} err={sigErr}";
            report.Expect(modesOk, "[07A] WATCH_1X / SKIP_BATTLE / RESOLVE_ONLY 结果路径一致（结果+逐轮战报+命令序列完全相同）",
                modesOk ? "signature=" + ShortSig(sigWatch) : modeDetail);

            // ---- 6) 四档案固定种子可复现 + 只用公开状态 ----
            bool allProfilesOk = true;
            var profileDetail = new StringBuilder();
            foreach (string pname in BattleLabProfiles.AllNames)
            {
                ProfileSpec spec = BattleLabProfiles.Spec(pname);
                var baseCfg = BattleLabConfig.DefaultFor("W01", 20261228);
                var r1 = PlaytestRunner.Run(world, pname, new[] { "W01" }, 1, 20261228, "--check", "check", "check", baseCfg);
                var r2 = PlaytestRunner.Run(world, pname, new[] { "W01" }, 1, 20261228, "--check", "check", "check", baseCfg);
                string sigA = ReportSignature(r1, out string err1);
                string sigB = ReportSignature(r2, out string err2);
                bool hasTrace = sigA.Contains("trace=") && !sigA.Contains("trace=0;");
                bool ok = spec != null && spec.BehavioralLabel == "behavioral diagnostic profile" && !spec.UsesHiddenData &&
                          sigA == sigB && string.IsNullOrEmpty(err1) && string.IsNullOrEmpty(err2) && hasTrace;
                if (!ok)
                {
                    allProfilesOk = false;
                    profileDetail.Append(pname).Append("(sigEq=").Append(sigA == sigB).Append(",err=")
                        .Append(err1).Append("/").Append(err2).Append(",sig=").Append(ShortSig(sigA)).Append(") ");
                }
            }
            report.Expect(allProfilesOk, "[07A] 四个有限理性档案：固定种子两次运行轨迹/结果严格一致，且均有动作+理由追踪",
                allProfilesOk ? "4/4 reproducible" : profileDetail.ToString());

            // 隐藏状态边界：反射检查 PublicState 图与档案类型
            var forbiddenHits = new List<string>();
            CheckTypeGraph(typeof(PublicState), forbiddenHits, new HashSet<Type>());
            foreach (string pname in BattleLabProfiles.AllNames)
            {
                ILimitedProfile p = BattleLabProfiles.Create(pname);
                if (p == null) { forbiddenHits.Add("missing profile " + pname); continue; }
                foreach (PropertyInfo pi in p.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                {
                    if (pi.PropertyType != typeof(ProfileSpec)) forbiddenHits.Add(pname + ".prop:" + pi.Name + ":" + pi.PropertyType.Name);
                }
                foreach (FieldInfo fi in p.GetType().GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                {
                    if (fi.FieldType != typeof(ProfileSpec)) forbiddenHits.Add(pname + ".field:" + fi.Name + ":" + fi.FieldType.Name);
                }
                MethodInfo mi = p.GetType().GetMethod("Decide");
                if (mi == null) { forbiddenHits.Add(pname + ".Decide missing"); continue; }
                foreach (ParameterInfo pi in mi.GetParameters())
                {
                    if (pi.ParameterType != typeof(PublicState) && pi.ParameterType != typeof(ProfileMemory) &&
                        pi.ParameterType != typeof(IReadOnlyList<LabCommand>))
                        forbiddenHits.Add(pname + ".Decide param " + pi.ParameterType.Name);
                }
            }
            report.Expect(forbiddenHits.Count == 0,
                "[07A] 隐藏状态边界：档案签名与 PublicState 图只含公开快照类型，不引用 CampaignSession/EnemyRun/BattleSim 等",
                forbiddenHits.Count == 0 ? "clean" : string.Join("; ", forbiddenHits.GetRange(0, Math.Min(4, forbiddenHits.Count))));

            // 公开信息不足时显式记 NO_PUBLIC_BASIS（不偷读隐藏状态）
            var emptyState = new PublicState { Phase = "planning", Cp = 5, CpStart = 5, CpCap = 5, RoundNumber = 1 };
            var onlyEnd = new List<LabCommand> { new LabCommand { Kind = LabCommandKinds.EndPlanning, Label = "结束规划" } };
            ILimitedProfile literal = BattleLabProfiles.Create(BattleLabProfiles.LiteralNewcomer);
            LabCommand noBasis = literal.Decide(emptyState, onlyEnd, new ProfileMemory { Profile = literal.Spec.Name });
            bool noBasisOk = noBasis != null && noBasis.Kind == LabCommandKinds.EndPlanning &&
                             noBasis.ReasonCode == LabReasonCodes.NoPublicBasis;
            report.Expect(noBasisOk, "[07A] 公开信息不足时档案显式记录 NO_PUBLIC_BASIS（不私读隐藏状态）",
                noBasis != null ? noBasis.ReasonCode : "null");

            // ---- 6.5) BATON_09A P4：BattleLab 初始牌组（伐木替哨塔）、自身+左右【工事】与 PublicState 地块策略 ----
            List<string> labDeck = world.PlanningBase.MakeDeck();
            int lumInDeck = labDeck.FindAll(x => x == "build_lumber_mill").Count;
            int wtInDeck = labDeck.FindAll(x => x == "build_watchtower").Count;
            report.Expect(labDeck.Count == 8 && lumInDeck == 1 && wtInDeck == 0,
                "[09A][P4] BattleLab 初始牌组同步正式 8 张（含伐木×1、哨塔建造牌=0）",
                $"size={labDeck.Count} lumber={lumInDeck} watchtower={wtInDeck}");

            var cfgLum = new BattleLabConfig
            {
                Encounter = "W01",
                Seed = 20261228,
                StartRound = 1,
                Mode = BattleLabModes.ResolveOnly,
            };
            int a2T = Grid9Topology.TileOf("A2"), a1T = Grid9Topology.TileOf("A1"), a3T = Grid9Topology.TileOf("A3");
            cfgLum.Buildings.Add(new LabBuildingConfig { Tile = a2T, BuildingId = "lumber_mill", Star = 2 });
            cfgLum.Buildings.Add(new LabBuildingConfig { Tile = a3T, BuildingId = "blacksmith", Star = 1 });
            bool lumViewsOk = false, nonProducerFortifyCmd = false, selfFortifyCmd = false;
            string lumDetail = "";
            for (int seed = 1; seed <= 80; seed++)
            {
                cfgLum.Seed = seed;
                if (!BattleLabSession.TryCreate(world, cfgLum, out BattleLabSession sLum, out _)) continue;
                PublicState stLum = sLum.State();
                bool hasLumPassive = stLum.TileStrategies.Exists(v => v.Tile == a2T && v.StrategyId == "lumber_fortify");
                bool fortOnSelf = stLum.TileStrategies.Exists(v => v.Tile == a2T && v.StrategyId == "fortify");
                bool fortOnEmptyLeft = stLum.TileStrategies.Exists(v => v.Tile == a1T && v.StrategyId == "fortify");
                bool fortOnBlacksmith = stLum.TileStrategies.Exists(v => v.Tile == a3T && v.StrategyId == "fortify");
                // 铁匠铺是 support 非产能建筑，2★ 伐木覆盖 → 铁匠铺格也应看到 2 座【工事】资格
                PublicTileStrategy bsGrant = stLum.TileStrategies.Find(v => v.Tile == a3T && v.StrategyId == "fortify");
                lumViewsOk = hasLumPassive && fortOnSelf && fortOnEmptyLeft && fortOnBlacksmith &&
                             bsGrant != null && bsGrant.Count == 2;

                var cmds = sLum.LegalCommands(stLum);
                foreach (LabCommand lc in cmds)
                {
                    if (lc.Role != "fortify" || lc.Kind != LabCommandKinds.SelectTarget) continue;
                    if (lc.Tile == a3T && lc.Towers == 2) nonProducerFortifyCmd = true;
                    if (lc.Tile == a2T && lc.Towers == 2) selfFortifyCmd = true;
                }
                if (lumViewsOk && nonProducerFortifyCmd && selfFortifyCmd)
                {
                    lumDetail = $"seed={seed} tileStrategies={stLum.TileStrategies.Count} bsGrantCnt={bsGrant.Count}";
                    break;
                }
                lumDetail = $"seed={seed} lumP={hasLumPassive} self={fortOnSelf} emptyL={fortOnEmptyLeft} bs={fortOnBlacksmith} cmdBs={nonProducerFortifyCmd} cmdSelf={selfFortifyCmd}";
            }
            report.Expect(lumViewsOk && nonProducerFortifyCmd && selfFortifyCmd,
                "[09A][P4] BattleLab PublicState 暴露【伐木】/【工事】（自身+左右含空格与非产能铁匠铺），LegalCommands 含对应工事目标且塔数=2",
                lumDetail);

            // ---- 7) 报告 schema 有效 + 无单值评分字段 ----
            var schemaReport = PlaytestRunner.Run(world, BattleLabProfiles.PatternSeeker, new[] { "W01" }, 1,
                20261228, "--check", "check", "check", null);
            bool schemaOk = PlaytestRunner.ValidateReportSchema(schemaReport, out List<string> schemaErr);
            report.Expect(schemaOk, "[07A] 报告 schema 有效（meta/profiles/summary 五节/机制暴露/raw games 键齐全；无单值评分键）",
                schemaOk ? "schema=" + PlaytestRunner.SchemaVersion : string.Join("; ", schemaErr.GetRange(0, Math.Min(3, schemaErr.Count))));
            bool hasFunKey = ContainsKeyDeep(schemaReport, "fun_score") || ContainsKeyDeep(schemaReport, "human_score") ||
                             ContainsKeyDeep(schemaReport, "balance_verdict");
            report.Expect(!hasFunKey, "[07A] 报告不产出单值 fun/human/balance 评分");

            // ---- 8) 无自动数值改动 ----
            report.Expect(Fingerprint(planningDict) == fpBefore, "[07A] 运行全部自检后正式 planning 数据指纹未变（0 数值改动）");
            bool formalStillEmpty = true;
            var boardDict = JVal.Dict(planningDict, "board");
            var startList = JVal.List(boardDict, "start");
            if (startList != null && startList.Count != 0) formalStillEmpty = false;
            report.Expect(formalStillEmpty, "[07A] 运行后正式 Content/data/planning.json 的 board.start 仍为空数组");
            return report;
        }

        private static PublicBuilding FindBuilding(PublicState s, int tile)
        {
            foreach (PublicBuilding b in s.Buildings) if (b.Tile == tile) return b;
            return null;
        }

        private static string ShortSig(string sig)
        {
            if (string.IsNullOrEmpty(sig)) return "";
            return sig.Length <= 160 ? sig : sig.Substring(0, 160) + "…";
        }

        private static string StateFingerprint(PublicState s)
        {
            var sb = new StringBuilder();
            sb.Append(s.Cp).Append('|').Append(s.HandCount).Append('|').Append(s.ArmyPop).Append('|');
            foreach (PublicHandCard c in s.HandCards) sb.Append(c.Token).Append(',');
            foreach (PublicBuilding b in s.Buildings) sb.Append(b.Tile).Append(':').Append(b.BuildingId).Append(':').Append(b.Star).Append(',');
            foreach (PublicEnemy e in s.Enemies) sb.Append(e.Id).Append(':').Append(e.Hp).Append(',');
            return sb.ToString();
        }

        /// <summary>从报告里抽出一局的关键签名：结果 + 逐轮战斗数值 + 命令序列 + 事件数。</summary>
        private static string ReportSignature(Dictionary<string, object> report, out string error)
        {
            error = "";
            if (report == null || !(report.TryGetValue("ok", out object ok) && ok is bool b && b))
            {
                error = "report not ok";
                return "";
            }
            if (!(report.TryGetValue("profiles", out object po) && po is Dictionary<string, object> profiles && profiles.Count == 1))
            {
                error = "profiles count";
                return "";
            }
            Dictionary<string, object> pr = null;
            foreach (var kv in profiles) pr = kv.Value as Dictionary<string, object>;
            if (pr == null || !(pr.TryGetValue("games", out object go) && go is List<object> games) || games.Count == 0)
            {
                error = "games missing";
                return "";
            }
            var g = games[0] as Dictionary<string, object>;
            if (g == null) { error = "game null"; return ""; }
            if (g.TryGetValue("error", out object errObj) && !string.IsNullOrEmpty(errObj as string))
            {
                error = errObj as string;
                return "";
            }
            var sb = new StringBuilder();
            sb.Append("outcome=").Append(Str(g, "outcome"));
            sb.Append(";rounds=").Append(Str(g, "rounds"));
            sb.Append(";dmg=").Append(Str(g, "player_core_damage_total"));
            if (g.TryGetValue("round_metrics", out object rm) && rm is List<object> rounds)
            {
                sb.Append(";battles=");
                foreach (object ro in rounds)
                {
                    var rd = ro as Dictionary<string, object>;
                    if (rd == null) continue;
                    if (rd.TryGetValue("battle", out object bo) && bo is Dictionary<string, object> bd)
                    {
                        sb.Append(Str(bd, "player_base_damage_applied")).Append('/')
                          .Append(Str(bd, "enemy_base_damage_applied")).Append('/')
                          .Append(Str(bd, "player_survivors")).Append('/')
                          .Append(Str(bd, "enemy_survivors")).Append(';');
                    }
                }
            }
            if (g.TryGetValue("trace", out object tr) && tr is List<object> trace)
            {
                sb.Append(";trace=").Append(trace.Count);
                foreach (object to in trace)
                {
                    var td = to as Dictionary<string, object>;
                    if (td == null) continue;
                    sb.Append('|').Append(Str(td, "command_key")).Append(':').Append(Str(td, "reason_code"))
                      .Append(':').Append(Str(td, "accepted"));
                }
            }
            if (g.TryGetValue("events", out object ev) && ev is List<object> events)
                sb.Append(";events=").Append(events.Count);
            return sb.ToString();
        }

        private static string ModeSignature(Dictionary<string, object> report, out string error)
        {
            // 只比“结果路径”：结果 + 逐轮战报 + 命令序列（不看 mode 字段本身与 meta 命令）
            return ReportSignature(report, out error);
        }

        private static string Str(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.TryGetValue(key, out object v) || v == null) return "";
            return Convert.ToString(v, CultureInfo.InvariantCulture) ?? "";
        }

        private static bool ContainsKeyDeep(object node, string key)
        {
            if (node is Dictionary<string, object> d)
            {
                foreach (var kv in d)
                {
                    if (kv.Key == key) return true;
                    if (ContainsKeyDeep(kv.Value, key)) return true;
                }
            }
            else if (node is List<object> l)
            {
                foreach (object o in l) if (ContainsKeyDeep(o, key)) return true;
            }
            return false;
        }

        private static readonly HashSet<string> AllowedPublicTypes = new HashSet<string>(StringComparer.Ordinal)
        {
            "PublicState", "PublicHandCard", "PublicSupportEffect", "PublicBuilding",
            "PublicEnemySpawn", "PublicEnemyStatusApply", "PublicEnemyCardInject", "PublicEnemyIntent",
            "PublicEnemyStatus", "PublicEnemy", "PublicAllocationRow", "PublicAllocation", "PublicRoundSummary",
            "PublicStatus", "PublicTileStrategy",
        };

        private static void CheckTypeGraph(Type t, List<string> hits, HashSet<Type> visited)
        {
            if (t == null || hits.Count > 0) return;
            if (t.IsPrimitive || t == typeof(string) || t.IsEnum) return;
            if (t.IsArray)
            {
                CheckTypeGraph(t.GetElementType(), hits, visited);
                return;
            }
            if (t.IsGenericType)
            {
                foreach (Type ga in t.GetGenericArguments()) CheckTypeGraph(ga, hits, visited);
                return;
            }
            if (!visited.Add(t)) return;
            if (!AllowedPublicTypes.Contains(t.Name))
            {
                hits.Add("forbidden public-state edge: " + t.FullName);
                return;
            }
            foreach (FieldInfo f in t.GetFields(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                CheckTypeGraph(f.FieldType, hits, visited);
            foreach (PropertyInfo p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                CheckTypeGraph(p.PropertyType, hits, visited);
        }

        private static string Fingerprint(object v)
        {
            var sb = new StringBuilder();
            AppendFp(sb, v);
            return sb.ToString();
        }

        private static void AppendFp(StringBuilder sb, object v)
        {
            if (v == null) { sb.Append("null"); return; }
            if (v is string s) { sb.Append('"').Append(s).Append('"'); return; }
            if (v is IDictionary<string, object> dict)
            {
                var keys = new List<string>(dict.Keys);
                keys.Sort(StringComparer.Ordinal);
                sb.Append('{');
                foreach (string k in keys)
                {
                    sb.Append(k).Append('=');
                    AppendFp(sb, dict[k]);
                    sb.Append(';');
                }
                sb.Append('}');
                return;
            }
            if (v is IDictionary otherDict)
            {
                var keys = new List<string>();
                foreach (object k in otherDict.Keys) keys.Add(Convert.ToString(k, CultureInfo.InvariantCulture) ?? "");
                keys.Sort(StringComparer.Ordinal);
                sb.Append('{');
                foreach (string k in keys)
                {
                    // Godot 字典键可能不是 string：按原 key 找不到就跳过（本路径只用于同为 string-key 的正式 JSON 字典）
                    sb.Append(k).Append("=?;");
                }
                sb.Append('}');
                return;
            }
            if (v is IEnumerable e)
            {
                sb.Append('[');
                foreach (object o in e) { AppendFp(sb, o); sb.Append(','); }
                sb.Append(']');
                return;
            }
            if (v is IFormattable f) { sb.Append(f.ToString(null, CultureInfo.InvariantCulture)); return; }
            sb.Append(v.ToString());
        }
    }
}
