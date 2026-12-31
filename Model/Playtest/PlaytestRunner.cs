using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>BATON_07A · 有限理性行为诊断档案运行器 + 报告（MODULE_03/04）。</summary>
    public static class PlaytestRunner
    {
        public const string SchemaVersion = "07a-1";
        public const string AllProfiles = "all";

        private sealed class RoundRec
        {
            public int Round;
            public int CpStart;
            public int CpSpent;
            public int CpUnused;
            public string UnusedReason = "";
            public int UnusedBuildingActions;
            public readonly List<string> Actions = new List<string>();
            public int NovelActions;
            public bool HadNovelAction;
            public bool SupportUsed;
            public bool MergeUsed;
            public bool MoveUsed;
            public bool RepeatedSequence;
            public int Rejected;
            public PublicRoundSummary Battle;
            public bool SupportOption;
            public bool UsedSupportOption;

            public Dictionary<string, object> ToDict()
            {
                var d = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "round", Round },
                    { "cp_start", CpStart },
                    { "cp_spent", CpSpent },
                    { "cp_unused", CpUnused },
                    { "unused_cp_reason", UnusedReason ?? "" },
                    { "unused_building_actions", UnusedBuildingActions },
                    { "novel_actions", NovelActions },
                    { "had_novel_action", HadNovelAction },
                    { "support_used", SupportUsed },
                    { "merge_used", MergeUsed },
                    { "move_used", MoveUsed },
                    { "repeated_sequence", RepeatedSequence },
                    { "rejected_commands", Rejected },
                };
                var acts = new List<object>();
                foreach (string a in Actions) acts.Add(a);
                d["actions"] = acts;
                if (Battle != null)
                {
                    var b = new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        { "player_survivors", Battle.PlayerSurvivors },
                        { "enemy_survivors", Battle.EnemySurvivors },
                        { "player_base_damage", Battle.PlayerBaseDamage },
                        { "enemy_base_damage", Battle.EnemyBaseDamage },
                        { "player_base_damage_applied", Battle.PlayerBaseDamageApplied },
                        { "enemy_base_damage_applied", Battle.EnemyBaseDamageApplied },
                        { "draw", Battle.Draw },
                        { "berserk_triggered", Battle.BerserkTriggered },
                        { "seconds", Battle.Seconds },
                        { "player_units_lost", Battle.PlayerUnitsLost },
                        { "enemy_units_lost", Battle.EnemyUnitsLost },
                    };
                    d["battle"] = b;
                }
                return d;
            }
        }

        private sealed class GameRec
        {
            public int Index;
            public string Encounter = "";
            public string LevelId = "";
            public string Profile = "";
            public string Mode = "";
            public int Seed;
            public string AssemblySource = "";
            public bool AssemblyFallback;
            public string Error = "";
            public string Outcome = "";
            public readonly List<RoundRec> Rounds = new List<RoundRec>();
            public readonly List<string> Mechanics = new List<string>();
            public readonly List<string> FailureCategories = new List<string>();
            public string PrimaryFailure = "";
            public int PlayerCoreDamageTotal;
            public double PlayerBaseHpEnd;
            public double EnemyHpEnd;
            public int InitialEnemyHp;
            public int EnemyCoreDamageDealt;
            public int FinalPlayerSurvivors;
            public int FinalLivePop;
            public int PlayerUnitsLostTotal;
            public int EnemyUnitsLostTotal;
            public int RejectedCommands;
            public bool RewardPending;
            public int CardPlays;
            public int FirstUseCardPlays;
            public int BuildingUses;
            public int FirstUseBuildingUses;
            public int MoveUses;
            public int SwapUses;
            public int MergeUses;
            public int SupportUses;
            public int TotalUnusedCp;
            public int TotalUnusedBuildingActions;
            public readonly Dictionary<string, int> UnusedReasonCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            public readonly List<object> Trace = new List<object>();
            public readonly List<object> Events = new List<object>();
            public Dictionary<string, object> RawConfig = new Dictionary<string, object>(StringComparer.Ordinal);

            public bool IsError => !string.IsNullOrEmpty(Error);

            public Dictionary<string, object> ToDict(bool includeRaw)
            {
                var d = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "index", Index },
                    { "encounter", Encounter },
                    { "level_id", LevelId },
                    { "profile", Profile },
                    { "mode", Mode },
                    { "seed", Seed },
                    { "assembly_source", AssemblySource },
                    { "assembly_fallback", AssemblyFallback },
                    { "outcome", Outcome },
                    { "error", Error ?? "" },
                    { "rounds", Rounds.Count },
                    { "player_core_damage_total", PlayerCoreDamageTotal },
                    { "player_base_hp_end", PlayerBaseHpEnd },
                    { "enemy_hp_end", EnemyHpEnd },
                    { "enemy_core_damage_dealt", EnemyCoreDamageDealt },
                    { "final_player_survivors", FinalPlayerSurvivors },
                    { "final_live_pop", FinalLivePop },
                    { "player_units_lost_total", PlayerUnitsLostTotal },
                    { "enemy_units_lost_total", EnemyUnitsLostTotal },
                    { "rejected_commands", RejectedCommands },
                    { "reward_pending", RewardPending },
                    { "failure_categories", ToObjList(FailureCategories) },
                    { "primary_failure", PrimaryFailure ?? "" },
                    { "mechanics_observed", ToObjList(Mechanics) },
                };
                var rounds = new List<object>();
                foreach (RoundRec r in Rounds) rounds.Add(r.ToDict());
                d["round_metrics"] = rounds;
                if (includeRaw)
                {
                    d["config"] = RawConfig;
                    d["trace"] = Trace;
                    d["events"] = Events;
                }
                return d;
            }
        }

        private static List<object> ToObjList(IEnumerable<string> src)
        {
            var l = new List<object>();
            if (src != null) foreach (string s in src) l.Add(s);
            return l;
        }

        private static double Avg(double sum, int n) => n > 0 ? sum / n : 0.0;
        private static double R2(double v) => Math.Round(v * 100.0) / 100.0;
        private static double R4(double v) => Math.Round(v * 10000.0) / 10000.0;

        // =================================================================
        // 对外入口
        // =================================================================
        public static Dictionary<string, object> Run(
            BattleLabWorld world,
            string profileSelection,
            IReadOnlyList<string> encounters,
            int games,
            int seedBase,
            string officialCommand,
            string codeRevision,
            string dataRevision,
            BattleLabConfig baseConfig = null)
        {
            var report = new Dictionary<string, object>(StringComparer.Ordinal);
            var errors = new List<string>();
            var profileNames = new List<string>();
            if (string.IsNullOrEmpty(profileSelection) || profileSelection == AllProfiles)
            {
                profileNames.AddRange(BattleLabProfiles.AllNames);
            }
            else if (BattleLabProfiles.IsValid(profileSelection))
            {
                profileNames.Add(profileSelection);
            }
            else
            {
                errors.Add("未知档案：" + profileSelection);
            }
            if (encounters == null || encounters.Count == 0) errors.Add("缺少遭遇列表");
            if (games < 1) errors.Add("games 必须 >= 1");
            if (errors.Count > 0)
            {
                report["schema_version"] = SchemaVersion;
                report["ok"] = false;
                report["errors"] = ToObjList(errors);
                return report;
            }

            var profileReports = new Dictionary<string, object>(StringComparer.Ordinal);
            var gamesByProfile = new Dictionary<string, List<GameRec>>(StringComparer.Ordinal);
            var seqByProfile = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);

            foreach (string pname in profileNames)
            {
                var list = new List<GameRec>();
                var seqs = new Dictionary<string, string>(StringComparer.Ordinal);
                int gIndex = 0;
                foreach (string encRef in encounters)
                {
                    for (int i = 0; i < games; i++, gIndex++)
                    {
                        int seed = seedBase + i;
                        BattleLabConfig cfg = baseConfig != null ? baseConfig.Clone() : BattleLabConfig.DefaultFor(encRef, seed);
                        cfg.Encounter = encRef;
                        cfg.Seed = seed;
                        if (!BattleLabModes.IsValid(cfg.Mode)) cfg.Mode = BattleLabModes.ResolveOnly;
                        if (baseConfig == null) cfg.Mode = BattleLabModes.ResolveOnly;
                        cfg.Profile = pname;
                        GameRec rec = RunGame(world, pname, cfg, i, seqs);
                        list.Add(rec);
                    }
                }
                gamesByProfile[pname] = list;
                seqByProfile[pname] = seqs;
                Dictionary<string, object> summary = BuildProfileSummary(list);
                Dictionary<string, object> pr = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "spec", SpecToDict(BattleLabProfiles.Spec(pname)) },
                    { "summary", summary },
                };
                var rawGames = new List<object>();
                foreach (GameRec g in list) rawGames.Add(g.ToDict(true));
                pr["games"] = rawGames;
                profileReports[pname] = pr;
            }

            report["schema_version"] = SchemaVersion;
            report["ok"] = true;
            report["meta"] = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "profiles", ToObjList(profileNames) },
                { "profile_selection", profileSelection ?? AllProfiles },
                { "encounters", ToObjList(encounters) },
                { "games", games },
                { "seed", seedBase },
                { "official_command", officialCommand ?? "" },
                { "code_revision", codeRevision ?? "" },
                { "data_revision", dataRevision ?? "" },
                { "report_schema", SchemaVersion },
                { "seed_policy", "每个游戏序号 i 使用 seed+i；同遭遇/同序号/同档案/同配置严格可复现" },
                { "profile_note", "所有档案均为 behavioral diagnostic profile，不是真人样本" },
            };
            report["profiles"] = profileReports;
            if (profileNames.Count > 1)
                report["comparison"] = BuildComparison(profileNames, gamesByProfile, seqByProfile);
            else
                report["comparison"] = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "note", "单档案运行；传 --profile=all 生成四档案对照" },
                };
            return report;
        }

        private static Dictionary<string, object> SpecToDict(ProfileSpec s)
        {
            if (s == null) return new Dictionary<string, object>(StringComparer.Ordinal);
            return new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "name", s.Name },
                { "display_name", s.DisplayName },
                { "behavioral_label", s.BehavioralLabel },
                { "search_depth", s.SearchDepth },
                { "candidate_limit", s.CandidateLimit },
                { "uses_hidden_data", s.UsesHiddenData },
                { "summary", s.Summary },
            };
        }

        // =================================================================
        // 单局
        // =================================================================
        private static GameRec RunGame(BattleLabWorld world, string profileName, BattleLabConfig cfg, int gameIndex,
            Dictionary<string, string> seqIndex)
        {
            var gr = new GameRec
            {
                Index = gameIndex,
                Encounter = cfg.Encounter ?? "",
                LevelId = "",
                Profile = profileName,
                Mode = cfg.Mode,
                Seed = cfg.Seed,
                RawConfig = BattleLabJson.ConfigToDict(cfg),
            };
            if (!BattleLabSession.TryCreate(world, cfg, out BattleLabSession session, out List<string> errors))
            {
                gr.Error = string.Join("; ", errors);
                gr.Outcome = "error";
                gr.PrimaryFailure = "UNKNOWN";
                gr.FailureCategories.Add("UNKNOWN");
                return gr;
            }
            gr.LevelId = session.Encounter.LevelId;
            gr.AssemblySource = session.AssemblySource;
            gr.AssemblyFallback = session.AssemblyFallback;
            ILimitedProfile profile = BattleLabProfiles.Create(profileName);
            var memory = new ProfileMemory { Profile = profileName };
            var gameCardsSeen = new HashSet<string>(StringComparer.Ordinal);
            var gameBuildingsSeen = new HashSet<string>(StringComparer.Ordinal);
            var seenSeq = new HashSet<string>(StringComparer.Ordinal);
            var roundSeenSeq = new HashSet<string>(StringComparer.Ordinal);
            bool missedSupport = false;
            PublicState first = session.State();
            gr.InitialEnemyHp = first.EnemyTotalHp;
            memory.BeginRound(1);
            RoundRec cur = null;
            bool roundOpen = false;
            int actionsThisRound = 0;
            int rejectedInRow = 0;
            int guard = 0;
            const int HardGuard = 4000;

            while (guard++ < HardGuard)
            {
                PublicState s = session.State();
                SyncObservations(session, memory);
                List<LabCommand> legal = session.LegalCommands(s);
                if (legal.Count == 0) break;
                if (session.IsTerminal) break;

                if (s.Phase == "planning" && !roundOpen && gr.Rounds.Count >= CampaignRun.MaxRounds)
                    break;
                if (s.Phase == "planning" && !roundOpen)
                {
                    roundOpen = true;
                    actionsThisRound = 0;
                    cur = new RoundRec
                    {
                        Round = Math.Max(s.RoundNumber, 1),
                        CpStart = s.Cp,
                    };
                    memory.BeginRound(cur.Round);
                }
                LabCommand cmd = null;
                if (s.Phase == "planning" && actionsThisRound >= BattleLabSession.MaxCommandsPerRound)
                {
                    cmd = FindKind(legal, LabCommandKinds.EndPlanning);
                    if (cmd != null)
                    {
                        cmd = cmd.Clone();
                        cmd.ReasonCode = LabReasonCodes.PlanExhausted;
                        cmd.ReasonText = "单轮命令上限，强制结束规划";
                        cmd.Profile = profileName;
                    }
                }
                if (cmd == null) cmd = profile.Decide(s, legal, memory);
                if (cmd == null) cmd = legal[0];

                bool supportOption = false;
                if (s.Phase == "planning")
                {
                    foreach (LabCommand c in legal)
                    {
                        if ((c.Kind == LabCommandKinds.Move && c.SupportAfter && c.SupportCountAfter > 0) ||
                            c.Kind == LabCommandKinds.Merge)
                        {
                            supportOption = true;
                            break;
                        }
                    }
                    if (cur != null && supportOption) cur.SupportOption = true;
                }

                int eventsBefore = session.Events.Count;
                int traceBefore = session.Trace.Count;
                Dictionary<string, object> res = session.Execute(cmd);
                bool accepted = res.TryGetValue("accepted", out object accObj) && accObj is bool b && b;
                string reject = res.TryGetValue("reason", out object rj) ? (rj ?? "").ToString() : "";
                for (int ei = eventsBefore; ei < session.Events.Count; ei++)
                    ObserveEvent(session.Events[ei], memory);
                SyncObservations(session, memory);
                // Trace 仅保留本局
                if (accepted) rejectedInRow = 0; else rejectedInRow++;
                if (session.Trace.Count > traceBefore)
                {
                    for (int ti = traceBefore; ti < session.Trace.Count; ti++)
                        gr.Trace.Add(session.Trace[ti]);
                }

                if (accepted && cmd.Kind == LabCommandKinds.EndPlanning)
                {
                    PublicState before = s;
                    PublicState after = session.State();
                    if (cur != null)
                    {
                        cur.CpUnused = before.Cp;
                        cur.CpSpent = Math.Max(cur.CpStart - before.Cp, 0);
                        cur.UnusedReason = cmd.ReasonCode ?? "";
                        cur.UnusedBuildingActions = CountUnusedBuildingActions(before);
                        cur.Battle = after.LastRound;
                        string seq = string.Join("|", cur.Actions);
                        cur.RepeatedSequence = seq.Length > 0 && seenSeq.Contains(seq);
                        if (seq.Length > 0)
                        {
                            seenSeq.Add(seq);
                            roundSeenSeq.Add(seq);
                        }
                        gr.Rounds.Add(cur);
                        gr.TotalUnusedCp += cur.CpUnused;
                        gr.TotalUnusedBuildingActions += cur.UnusedBuildingActions;
                        if (!string.IsNullOrEmpty(cur.UnusedReason))
                        {
                            gr.UnusedReasonCounts.TryGetValue(cur.UnusedReason, out int n);
                            gr.UnusedReasonCounts[cur.UnusedReason] = n + 1;
                        }
                        if (cur.SupportOption && !cur.UsedSupportOption && cur.CpUnused > 0) missedSupport = true;
                        if (cur.Battle != null)
                        {
                            gr.PlayerCoreDamageTotal += (int)Math.Round(cur.Battle.EnemyBaseDamageApplied);
                            gr.PlayerUnitsLostTotal += cur.Battle.PlayerUnitsLost;
                            gr.EnemyUnitsLostTotal += cur.Battle.EnemyUnitsLost;
                        }
                    }
                    memory.EndRound();
                    roundOpen = false;
                    cur = null;
                    actionsThisRound = 0;
                }
                else if (accepted)
                {
                    bool planningCmd = IsPlanningCommand(cmd.Kind);
                    if (planningCmd)
                    {
                        if (cur != null) cur.Actions.Add(cmd.Key());
                        actionsThisRound++;
                        bool novel = false;
                        if ((cmd.Kind == LabCommandKinds.Build || cmd.Kind == LabCommandKinds.StarUp) &&
                            cmd.BuildingId.Length > 0)
                        {
                            gr.BuildingUses++;
                            if (gameBuildingsSeen.Add(cmd.BuildingId))
                            {
                                gr.FirstUseBuildingUses++;
                                novel = true;
                            }
                        }
                        if ((cmd.Kind == LabCommandKinds.SelectTarget || cmd.Kind == LabCommandKinds.PlayCard) &&
                            cmd.CardId.Length > 0)
                        {
                            gr.CardPlays++;
                            if (gameCardsSeen.Add(cmd.CardId))
                            {
                                gr.FirstUseCardPlays++;
                                novel = true;
                            }
                        }
                        if (cmd.Kind == LabCommandKinds.Move)
                        {
                            gr.MoveUses++;
                            if (cur != null) cur.MoveUsed = true;
                            if (cmd.SupportAfter && cmd.SupportCountAfter > 0)
                            {
                                gr.SupportUses++;
                                if (cur != null)
                                {
                                    cur.SupportUsed = true;
                                    cur.UsedSupportOption = true;
                                }
                            }
                        }
                        if (cmd.Kind == LabCommandKinds.Merge)
                        {
                            gr.MergeUses++;
                            if (cur != null)
                            {
                                cur.MergeUsed = true;
                                cur.UsedSupportOption = true;
                            }
                        }
                        if (cmd.Kind == LabCommandKinds.Swap) gr.SwapUses++;
                        if (novel && cur != null)
                        {
                            cur.HadNovelAction = true;
                            cur.NovelActions++;
                        }
                    }
                    memory.NoteAccepted(cmd, cmd.Kind == LabCommandKinds.Move && cmd.SupportAfter, cmd.Kind == LabCommandKinds.Merge);
                }
                else
                {
                    gr.RejectedCommands++;
                    if (cur != null) cur.Rejected++;
                }

                if (session.IsTerminal) break;
                if (rejectedInRow >= 12) break;
            }

            // 收尾：若还停在规划态（防御性结束），强制结束一次以留下可诊断记录。
            PublicState final = session.State();
            if (!session.IsTerminal && final.Phase == "planning" && !roundOpen)
            {
                var legal = session.LegalCommands(final);
                LabCommand end = FindKind(legal, LabCommandKinds.EndPlanning);
                if (end != null)
                {
                    int ev = session.Events.Count;
                    var res = session.Execute(end.Clone());
                    for (int ei = ev; ei < session.Events.Count; ei++) ObserveEvent(session.Events[ei], memory);
                    final = session.State();
                }
            }
            if (roundOpen && cur != null)
            {
                gr.Rounds.Add(cur);
            }
            gr.Outcome = final.Outcome ?? "";
            if (string.IsNullOrEmpty(gr.Outcome))
                gr.Outcome = gr.Rounds.Count >= CampaignRun.MaxRounds ? "time_limit" : "incomplete";
            gr.PlayerBaseHpEnd = final.PlayerBaseHp;
            gr.EnemyHpEnd = final.EnemyTotalHp;
            gr.EnemyCoreDamageDealt = Math.Max(gr.InitialEnemyHp - final.EnemyTotalHp, 0);
            gr.RewardPending = final.RewardPending;
            gr.FinalLivePop = final.LiveArmyPop;
            gr.FinalPlayerSurvivors = 0;
            for (int i = gr.Rounds.Count - 1; i >= 0; i--)
            {
                if (gr.Rounds[i].Battle != null)
                {
                    gr.FinalPlayerSurvivors = gr.Rounds[i].Battle.PlayerSurvivors;
                    break;
                }
            }
            gr.Mechanics.Clear();
            var mechKeys = new List<string>(session.MechanicsObserved.Keys);
            mechKeys.Sort(StringComparer.Ordinal);
            foreach (string k in mechKeys)
                if (session.MechanicsObserved[k]) gr.Mechanics.Add(k);
            ClassifyFailure(gr, missedSupport);
            // 记录序列索引（key = encounter|gameIndex|round）
            foreach (RoundRec rr in gr.Rounds)
            {
                string key = gr.Encounter + "|" + gr.Index + "|" + rr.Round;
                seqIndex[key] = string.Join("|", rr.Actions);
            }
            foreach (Dictionary<string, object> ev in session.Events) gr.Events.Add(ev);
            return gr;
        }

        private static bool IsPlanningCommand(string kind)
        {
            return kind == LabCommandKinds.Build || kind == LabCommandKinds.StarUp ||
                   kind == LabCommandKinds.Move || kind == LabCommandKinds.Swap || kind == LabCommandKinds.Merge ||
                   kind == LabCommandKinds.PlayCard || kind == LabCommandKinds.SelectTarget;
        }

        private static LabCommand FindKind(List<LabCommand> legal, string kind)
        {
            foreach (LabCommand c in legal) if (c.Kind == kind) return c;
            return null;
        }

        private static int CountUnusedBuildingActions(PublicState s)
        {
            int n = 0;
            foreach (PublicBuilding b in s.Buildings)
            {
                if (b.Empty || string.IsNullOrEmpty(b.BuildingId)) continue;
                if (b.ActionsLeft > 0) n++;
            }
            return n;
        }

        private static void SyncObservations(BattleLabSession session, ProfileMemory memory)
        {
            if (session == null || memory == null) return;
            if (session.MechanicsObserved.TryGetValue("drummer_order", out bool dr) && dr) memory.Observe("war_drum");
            if (session.MechanicsObserved.TryGetValue("slime_split", out bool sl) && sl) memory.Observe("slime_split");
            if (session.MechanicsObserved.TryGetValue("alert", out bool al) && al) memory.Observe("alert");
            if (session.MechanicsObserved.TryGetValue("bloodlust", out bool bl) && bl) memory.Observe("bloodlust");
            if (session.MechanicsObserved.TryGetValue("summon", out bool su) && su) memory.Observe("summon_minions");
            if (session.MechanicsObserved.TryGetValue("reckless_cp_penalty", out bool rc) && rc) memory.Observe("reckless");
            if (session.MechanicsObserved.TryGetValue("farm_support", out bool fs) && fs) memory.Observe("farm_support");
            if (session.MechanicsObserved.TryGetValue("blacksmith_support", out bool bs) && bs) memory.Observe("blacksmith_support");
            if (session.MechanicsObserved.TryGetValue("lumbermill_support", out bool ls) && ls) memory.Observe("lumbermill_support");
            if (session.MechanicsObserved.TryGetValue("fortification", out bool fo) && fo) memory.Observe("fortification");
        }

        private static void ObserveEvent(Dictionary<string, object> ev, ProfileMemory memory)
        {
            if (ev == null || memory == null) return;
            string kind = ev.TryGetValue("kind", out object k) ? (k ?? "").ToString() : "";
            if (kind == "enemy_passive_trigger")
            {
                string passive = ev.TryGetValue("passive", out object p) ? (p ?? "").ToString() : "";
                if (!string.IsNullOrEmpty(passive)) memory.Observe(passive);
            }
            else if (kind == "support_trigger")
            {
                string support = ev.TryGetValue("support", out object sp) ? (sp ?? "").ToString() : "";
                if (!string.IsNullOrEmpty(support)) memory.Observe(support + "_support");
            }
        }

        private static void ClassifyFailure(GameRec g, bool missedSupport)
        {
            var cats = new List<string>();
            bool failed = g.Outcome != "win";
            if (failed)
            {
                if (g.Outcome == "draw" || g.Outcome == "incomplete" || g.Outcome == "time_limit")
                    cats.Add("TIME_OR_ROUND_LIMIT");
                if (g.FinalPlayerSurvivors == 0) cats.Add("PLAYER_ARMY_WIPED");
                if (g.PlayerBaseHpEnd <= 0.0) cats.Add("PLAYER_CORE_DESTROYED");
                if (g.EnemyCoreDamageDealt <= 0) cats.Add("UNABLE_TO_DAMAGE_ENEMY");
                bool unusedNoUnderstand = false;
                foreach (var kv in g.UnusedReasonCounts)
                {
                    if (kv.Value > 0 && (kv.Key == LabReasonCodes.NoPublicBasis || kv.Key == LabReasonCodes.NoUnderstandableAction))
                        unusedNoUnderstand = true;
                }
                if (unusedNoUnderstand) cats.Add("UNUSED_CP_NO_UNDERSTANDABLE_ACTION");
                if (missedSupport) cats.Add("MISSED_VISIBLE_SUPPORT");
            }
            if (g.RejectedCommands > 0) cats.Add("RULE_REJECTED_COMMAND");
            if (failed && cats.Count == 0) cats.Add("UNKNOWN");
            // 去重 + 稳定排序
            var uniq = new List<string>();
            foreach (string c in cats) if (!uniq.Contains(c)) uniq.Add(c);
            g.FailureCategories.AddRange(uniq);
            string[] priority =
            {
                "TIME_OR_ROUND_LIMIT", "PLAYER_ARMY_WIPED", "PLAYER_CORE_DESTROYED", "UNABLE_TO_DAMAGE_ENEMY",
                "UNUSED_CP_NO_UNDERSTANDABLE_ACTION", "MISSED_VISIBLE_SUPPORT", "RULE_REJECTED_COMMAND", "UNKNOWN",
            };
            g.PrimaryFailure = "";
            if (failed)
            {
                foreach (string p in priority)
                {
                    if (uniq.Contains(p)) { g.PrimaryFailure = p; break; }
                }
            }
        }

        // =================================================================
        // 汇总
        // =================================================================
        private static Dictionary<string, object> BuildProfileSummary(List<GameRec> games)
        {
            int n = games.Count;
            int wins = 0, losses = 0, draws = 0, errors = 0, timeLimit = 0;
            double playerCoreDamage = 0, playerHpEnd = 0, rounds = 0, finalPop = 0, finalLivePop = 0;
            int totalRounds = 0, totalUnusedCp = 0, totalUnusedActions = 0, totalRejected = 0;
            int cardPlays = 0, firstCard = 0, buildingUses = 0, firstBuilding = 0;
            int moveUses = 0, swapUses = 0, mergeUses = 0, supportUses = 0;
            int repeatedRounds = 0, novelRounds = 0, baselineRounds = 0;
            double novelDamageTaken = 0, baseDamageTaken = 0, novelPopLost = 0, basePopLost = 0;
            int novelGames = 0; double novelGameRounds = 0, baseGameRounds = 0; int baseGames = 0;
            var reasonCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            var distinctSeq = new HashSet<string>(StringComparer.Ordinal);
            var distinctCards = new HashSet<string>(StringComparer.Ordinal);
            var distinctBuildings = new HashSet<string>(StringComparer.Ordinal);
            var mechanicGameCount = new Dictionary<string, int>(StringComparer.Ordinal);
            string[] mechKeys =
            {
                "farm_support", "blacksmith_support", "lumbermill_fortification", "merge", "alert",
                "drummer_ordering", "slime_split", "reckless_cp_penalty", "summon", "bloodlust",
            };
            foreach (string k in mechKeys) mechanicGameCount[k] = 0;
            var primaryCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            var secondaryCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            int gamesWithCategories = 0;

            foreach (GameRec g in games)
            {
                if (g.IsError) { errors++; continue; }
                if (g.Outcome == "win") wins++;
                else if (g.Outcome == "lose") losses++;
                else if (g.Outcome == "draw" || g.Outcome == "time_limit") draws++;
                else draws++;
                if (g.Outcome == "time_limit") timeLimit++;
                playerCoreDamage += g.PlayerCoreDamageTotal;
                playerHpEnd += g.PlayerBaseHpEnd;
                rounds += g.Rounds.Count;
                totalRounds += g.Rounds.Count;
                finalPop += g.FinalPlayerSurvivors;
                finalLivePop += g.FinalLivePop;
                totalUnusedCp += g.TotalUnusedCp;
                totalUnusedActions += g.TotalUnusedBuildingActions;
                totalRejected += g.RejectedCommands;
                cardPlays += g.CardPlays;
                firstCard += g.FirstUseCardPlays;
                buildingUses += g.BuildingUses;
                firstBuilding += g.FirstUseBuildingUses;
                moveUses += g.MoveUses;
                swapUses += g.SwapUses;
                mergeUses += g.MergeUses;
                supportUses += g.SupportUses;
                foreach (var kv in g.UnusedReasonCounts)
                {
                    reasonCounts.TryGetValue(kv.Key, out int c);
                    reasonCounts[kv.Key] = c + kv.Value;
                }
                bool gameHasNovel = false;
                foreach (RoundRec r in g.Rounds)
                {
                    if (r.RepeatedSequence) repeatedRounds++;
                    string seq = string.Join("|", r.Actions);
                    if (seq.Length > 0) distinctSeq.Add(seq);
                    if (r.HadNovelAction)
                    {
                        novelRounds++;
                        gameHasNovel = true;
                        if (r.Battle != null)
                        {
                            novelDamageTaken += r.Battle.EnemyBaseDamageApplied;
                            novelPopLost += r.Battle.PlayerUnitsLost;
                        }
                    }
                    else
                    {
                        baselineRounds++;
                        if (r.Battle != null)
                        {
                            baseDamageTaken += r.Battle.EnemyBaseDamageApplied;
                            basePopLost += r.Battle.PlayerUnitsLost;
                        }
                    }
                }
                if (gameHasNovel) { novelGames++; novelGameRounds += g.Rounds.Count; }
                else { baseGames++; baseGameRounds += g.Rounds.Count; }
                foreach (string mech in g.Mechanics)
                {
                    string mapped = mech == "lumbermill_support" ? "lumbermill_fortification"
                        : (mech == "fortification" ? "lumbermill_fortification"
                        : (mech == "drummer_order" ? "drummer_ordering" : mech));
                    if (mechanicGameCount.ContainsKey(mapped))
                        mechanicGameCount[mapped] = mechanicGameCount[mapped] + 1;
                }
                if (g.FailureCategories.Count > 0) gamesWithCategories++;
                if (!string.IsNullOrEmpty(g.PrimaryFailure))
                {
                    primaryCounts.TryGetValue(g.PrimaryFailure, out int pc);
                    primaryCounts[g.PrimaryFailure] = pc + 1;
                }
                foreach (string c in g.FailureCategories)
                {
                    secondaryCounts.TryGetValue(c, out int sc);
                    secondaryCounts[c] = sc + 1;
                }
            }

            var outcome = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "games", n },
                { "errors", errors },
                { "wins", wins },
                { "losses", losses },
                { "draws", draws },
                { "win_rate", n > 0 ? R4((double)wins / n) : 0.0 },
                { "time_limit", timeLimit },
                { "draws_note", "draws 含 12 轮上限的 time_limit；两者都在失败归因里归 TIME_OR_ROUND_LIMIT" },
                { "player_core_damage_total_avg", R2(Avg(playerCoreDamage, n)) },
                { "player_core_hp_end_avg", R2(Avg(playerHpEnd, n)) },
                { "remaining_player_population_avg", R2(Avg(finalPop, n)) },
                { "remaining_live_pop_avg", R2(Avg(finalLivePop, n)) },
                { "rounds_total", totalRounds },
                { "rounds_avg", R2(Avg(rounds, n)) },
                { "cp_unused_total", totalUnusedCp },
                { "cp_unused_per_round_avg", R2(Avg(totalUnusedCp, totalRounds)) },
                { "cp_unused_by_reason", StrIntDict(reasonCounts) },
            };

            var actionBehavior = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "action_sequences_distinct", distinctSeq.Count },
                { "action_sequence_counts", SequenceCounts(games) },
                { "unused_cp_total", totalUnusedCp },
                { "unused_cp_reason_counts", StrIntDict(reasonCounts) },
                { "unused_cp_per_round_avg", R2(Avg(totalUnusedCp, totalRounds)) },
                { "unused_building_actions_total", totalUnusedActions },
                { "unused_building_actions_per_round_avg", R2(Avg(totalUnusedActions, totalRounds)) },
                { "card_plays_total", cardPlays },
                { "card_first_use_total", firstCard },
                { "card_novelty_rate", cardPlays > 0 ? R4((double)firstCard / cardPlays) : 0.0 },
                { "card_distinct_ids", DistinctCardCount(games) },
                { "building_uses_total", buildingUses },
                { "building_first_use_total", firstBuilding },
                { "building_novelty_rate", buildingUses > 0 ? R4((double)firstBuilding / buildingUses) : 0.0 },
                { "building_distinct_ids", DistinctBuildingCount(games) },
                { "repeated_rounds", repeatedRounds },
                { "repeated_round_total", totalRounds },
                { "repeated_sequence_ratio", totalRounds > 0 ? R4((double)repeatedRounds / totalRounds) : 0.0 },
                { "move_uses", moveUses },
                { "swap_uses", swapUses },
                { "merge_uses", mergeUses },
                { "support_uses", supportUses },
                { "rejected_commands", totalRejected },
            };

            var exposure = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (string k in mechKeys)
            {
                int c = mechanicGameCount[k];
                exposure[k] = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "games_observed", c },
                    { "games", n },
                    { "rate", n > 0 ? R4((double)c / n) : 0.0 },
                };
            }

            var failure = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "primary_counts", StrIntDict(primaryCounts) },
                { "category_counts", StrIntDict(secondaryCounts) },
                { "games_with_categories", gamesWithCategories },
                { "allowed_categories", ToObjList(new[]
                    {
                        "PLAYER_CORE_DESTROYED", "PLAYER_ARMY_WIPED", "UNABLE_TO_DAMAGE_ENEMY",
                        "UNUSED_CP_NO_UNDERSTANDABLE_ACTION", "MISSED_VISIBLE_SUPPORT",
                        "RULE_REJECTED_COMMAND", "TIME_OR_ROUND_LIMIT", "UNKNOWN",
                    }) },
                { "note", "失败归因是规则化标签，不由单一标签推断‘无聊’或‘好玩’" },
            };

            double novelDmgAvg = Avg(novelDamageTaken, novelRounds);
            double baseDmgAvg = Avg(baseDamageTaken, baselineRounds);
            double novelPopAvg = Avg(novelPopLost, novelRounds);
            double basePopAvg = Avg(basePopLost, baselineRounds);
            double novelGameRoundsAvg = Avg(novelGameRounds, novelGames);
            double baseGameRoundsAvg = Avg(baseGameRounds, baseGames);
            var exploration = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "novel_rounds", novelRounds },
                { "baseline_rounds", baselineRounds },
                { "novel_round_avg_damage_taken", R2(novelDmgAvg) },
                { "baseline_round_avg_damage_taken", R2(baseDmgAvg) },
                { "additional_damage", R2(novelDmgAvg - baseDmgAvg) },
                { "novel_round_avg_population_lost", R2(novelPopAvg) },
                { "baseline_round_avg_population_lost", R2(basePopAvg) },
                { "lost_population", R2(novelPopAvg - basePopAvg) },
                { "novel_games_avg_rounds", novelGames > 0 ? R2(novelGameRoundsAvg) : 0.0 },
                { "baseline_games_avg_rounds", baseGames > 0 ? R2(baseGameRoundsAvg) : 0.0 },
                { "extra_rounds", (novelGames > 0 && baseGames > 0) ? R2(novelGameRoundsAvg - baseGameRoundsAvg) : 0.0 },
                { "extra_rounds_baseline_available", novelGames > 0 && baseGames > 0 },
                { "note", "首次使用/新奇动作轮次 vs 同档案常规轮次；只读观测，不自动改任何数值" },
            };

            return new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "outcome", outcome },
                { "action_behavior", actionBehavior },
                { "mechanic_exposure", exposure },
                { "failure_attribution", failure },
                { "exploration_cost", exploration },
            };
        }

        private static int DistinctCardCount(List<GameRec> games)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            foreach (GameRec g in games)
            {
                foreach (object o in g.Trace)
                {
                    var d = o as Dictionary<string, object>;
                    if (d == null) continue;
                    string kind = d.TryGetValue("command_kind", out object k) ? (k ?? "").ToString() : "";
                    if (kind != LabCommandKinds.SelectTarget && kind != LabCommandKinds.PlayCard) continue;
                    if (d.TryGetValue("command_key", out object ck))
                    {
                        string s = (ck ?? "").ToString();
                        int a = s.IndexOf(':');
                        int b = s.IndexOf('@');
                        if (a >= 0 && b > a) set.Add(s.Substring(a + 1, b - a - 1));
                    }
                }
            }
            return set.Count;
        }

        private static int DistinctBuildingCount(List<GameRec> games)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            foreach (GameRec g in games)
            {
                foreach (RoundRec r in g.Rounds)
                {
                    foreach (string a in r.Actions)
                    {
                        if (a.StartsWith("build:", StringComparison.Ordinal) || a.StartsWith("star_up:", StringComparison.Ordinal))
                        {
                            int a0 = a.IndexOf(':');
                            int b0 = a.IndexOf('@');
                            if (a0 >= 0 && b0 > a0) set.Add(a.Substring(a0 + 1, b0 - a0 - 1));
                        }
                    }
                }
            }
            return set.Count;
        }

        private static Dictionary<string, object> SequenceCounts(List<GameRec> games)
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (GameRec g in games)
            {
                foreach (RoundRec r in g.Rounds)
                {
                    string seq = string.Join("|", r.Actions);
                    counts.TryGetValue(seq, out int c);
                    counts[seq] = c + 1;
                }
            }
            var list = new List<KeyValuePair<string, int>>(counts);
            list.Sort((a, b) =>
            {
                int c = b.Value.CompareTo(a.Value);
                return c != 0 ? c : string.CompareOrdinal(a.Key, b.Key);
            });
            var outList = new List<object>();
            int take = Math.Min(list.Count, 20);
            for (int i = 0; i < take; i++)
            {
                outList.Add(new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "sequence", list[i].Key },
                    { "count", list[i].Value },
                });
            }
            return new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "distinct", list.Count },
                { "top", outList },
            };
        }

        private static Dictionary<string, int> StrIntDict(Dictionary<string, int> src)
        {
            var d = new Dictionary<string, int>(StringComparer.Ordinal);
            if (src == null) return d;
            foreach (var kv in src) d[kv.Key] = kv.Value;
            return d;
        }

        private static Dictionary<string, object> BuildComparison(
            List<string> profileNames,
            Dictionary<string, List<GameRec>> gamesByProfile,
            Dictionary<string, Dictionary<string, string>> seqByProfile)
        {
            var rows = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (string p in profileNames)
            {
                var gs = gamesByProfile[p];
                int n = gs.Count;
                int wins = 0; double dmg = 0, rounds = 0, pop = 0, unused = 0, repeat = 0; int support = 0, merge = 0;
                int totalRounds = 0;
                foreach (GameRec g in gs)
                {
                    if (g.Outcome == "win") wins++;
                    dmg += g.PlayerCoreDamageTotal;
                    rounds += g.Rounds.Count;
                    pop += g.FinalPlayerSurvivors;
                    totalRounds += g.Rounds.Count;
                    unused += g.TotalUnusedCp;
                    support += g.SupportUses;
                    merge += g.MergeUses;
                    foreach (RoundRec r in g.Rounds) if (r.RepeatedSequence) repeat++;
                }
                rows[p] = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "win_rate", n > 0 ? R4((double)wins / n) : 0.0 },
                    { "avg_player_core_damage_taken", R2(Avg(dmg, n)) },
                    { "avg_remaining_player_population", R2(Avg(pop, n)) },
                    { "avg_rounds", R2(Avg(rounds, n)) },
                    { "avg_unused_cp_per_round", totalRounds > 0 ? R2(Avg(unused, totalRounds)) : 0.0 },
                    { "repeated_sequence_ratio", totalRounds > 0 ? R4((double)repeat / totalRounds) : 0.0 },
                    { "support_uses_per_game", R2(Avg(support, n)) },
                    { "merge_uses_per_game", R2(Avg(merge, n)) },
                };
            }
            var deltas = new Dictionary<string, object>(StringComparer.Ordinal);
            if (rows.ContainsKey(BattleLabProfiles.LiteralNewcomer))
            {
                var baseline = rows[BattleLabProfiles.LiteralNewcomer] as Dictionary<string, object>;
                foreach (string p in profileNames)
                {
                    if (p == BattleLabProfiles.LiteralNewcomer) continue;
                    var cur = rows[p] as Dictionary<string, object>;
                    if (baseline == null || cur == null) continue;
                    var d = new Dictionary<string, object>(StringComparer.Ordinal);
                    foreach (string metric in baseline.Keys)
                    {
                        double bv = Convert.ToDouble(baseline[metric]);
                        double cv = Convert.ToDouble(cur[metric]);
                        d[metric] = R4(cv - bv);
                    }
                    deltas[p] = d;
                }
            }
            // 动作重叠 / 收敛
            var overlap = new List<object>();
            double identicalCellsAll = 0; int totalCellsAny = 0;
            var allKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (string p in profileNames)
                foreach (string key in seqByProfile[p].Keys) allKeys.Add(key);
            foreach (string key in allKeys)
            {
                int present = 0, sameAsFirst = 0;
                string firstVal = null;
                bool allSame = true;
                foreach (string p in profileNames)
                {
                    if (!seqByProfile[p].TryGetValue(key, out string v)) { allSame = false; continue; }
                    present++;
                    if (firstVal == null) firstVal = v;
                    else if (firstVal != v) allSame = false;
                }
                if (present >= 2)
                {
                    totalCellsAny++;
                    if (allSame) { identicalCellsAll++; }
                }
                _ = sameAsFirst;
            }
            for (int i = 0; i < profileNames.Count; i++)
            {
                for (int j = i + 1; j < profileNames.Count; j++)
                {
                    string a = profileNames[i], b = profileNames[j];
                    var sa = seqByProfile[a];
                    var sb = seqByProfile[b];
                    int commonKeys = 0, identical = 0;
                    foreach (string key in sa.Keys)
                    {
                        if (!sb.TryGetValue(key, out string vb)) continue;
                        commonKeys++;
                        if (sa[key] == vb) identical++;
                    }
                    var setA = new HashSet<string>(sa.Values);
                    var setB = new HashSet<string>(sb.Values);
                    int inter = 0;
                    foreach (string v in setA) if (setB.Contains(v)) inter++;
                    int uni = setA.Count + setB.Count - inter;
                    overlap.Add(new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        { "pair", a + "|" + b },
                        { "identical_round_sequence_rate", commonKeys > 0 ? R4((double)identical / commonKeys) : 0.0 },
                        { "distinct_sequence_jaccard", uni > 0 ? R4((double)inter / uni) : 0.0 },
                        { "common_rounds", commonKeys },
                    });
                }
            }
            bool allConverged = profileNames.Count > 1 && totalCellsAny > 0 && identicalCellsAll >= totalCellsAny;
            var comparison = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "profiles", rows },
                { "deltas_vs_literal_newcomer", deltas },
                { "pairwise_sequence_overlap", overlap },
                { "all_profiles_converged", allConverged },
                { "all_profiles_converged_rate", totalCellsAny > 0 ? R4(identicalCellsAll / totalCellsAny) : 0.0 },
                { "compared_round_cells", totalCellsAny },
                { "note", "收敛标志 = 每个(遭遇,局号,轮次)的动作序列在全部档案间完全相同；false 表示仍有行为分歧" },
            };
            return comparison;
        }

        // =================================================================
        // 报告 schema 校验（供 --check 断言）
        // =================================================================
        public static bool ValidateReportSchema(Dictionary<string, object> report, out List<string> errors)
        {
            errors = new List<string>();
            if (report == null) { errors.Add("report=null"); return false; }
            Require(report, "schema_version", errors);
            Require(report, "ok", errors);
            Require(report, "meta", errors);
            Require(report, "profiles", errors);
            Require(report, "comparison", errors);
            if (report.TryGetValue("meta", out object mObj) && mObj is Dictionary<string, object> meta)
            {
                foreach (string k in new[] { "profiles", "encounters", "games", "seed", "official_command", "report_schema" })
                    Require(meta, k, errors);
            }
            if (report.TryGetValue("profiles", out object pObj) && pObj is Dictionary<string, object> profiles)
            {
                foreach (var kv in profiles)
                {
                    if (!(kv.Value is Dictionary<string, object> pr))
                    {
                        errors.Add("profiles." + kv.Key + " not dict");
                        continue;
                    }
                    Require(pr, "spec", errors);
                    Require(pr, "summary", errors);
                    Require(pr, "games", errors);
                    if (pr.TryGetValue("summary", out object sObj) && sObj is Dictionary<string, object> sum)
                    {
                        foreach (string sec in new[] { "outcome", "action_behavior", "mechanic_exposure", "failure_attribution", "exploration_cost" })
                            Require(sum, sec, errors);
                        if (sum.TryGetValue("mechanic_exposure", out object meObj) && meObj is Dictionary<string, object> me)
                        {
                            foreach (string k in new[] { "farm_support", "blacksmith_support", "lumbermill_fortification", "merge", "alert",
                                "drummer_ordering", "slime_split", "reckless_cp_penalty", "summon", "bloodlust" })
                                Require(me, k, errors);
                        }
                    }
                    if (pr.TryGetValue("games", out object gObj) && gObj is List<object> gl)
                    {
                        foreach (object go in gl)
                        {
                            if (!(go is Dictionary<string, object> gd)) { errors.Add("game not dict"); continue; }
                            foreach (string k in new[] { "index", "encounter", "seed", "outcome", "trace", "events", "round_metrics", "failure_categories" })
                                Require(gd, k, errors);
                        }
                    }
                }
            }
            var banned = new List<string>();
            FindBannedKeys(report, banned, true);
            if (banned.Count > 0) errors.Add("banned single-score keys: " + string.Join(",", banned));
            return errors.Count == 0;
        }

        private static void Require(Dictionary<string, object> d, string key, List<string> errors)
        {
            if (d == null || !d.ContainsKey(key)) errors.Add("missing key: " + key);
        }

        private static void FindBannedKeys(object node, List<string> banned, bool top)
        {
            if (node is Dictionary<string, object> d)
            {
                foreach (var kv in d)
                {
                    string k = kv.Key.ToLowerInvariant();
                    if (k == "fun_score" || k == "human_score" || k == "balance_verdict") banned.Add(kv.Key);
                    FindBannedKeys(kv.Value, banned, false);
                }
            }
            else if (node is List<object> l)
            {
                foreach (object o in l) FindBannedKeys(o, banned, false);
            }
            _ = top;
        }
    }
}
