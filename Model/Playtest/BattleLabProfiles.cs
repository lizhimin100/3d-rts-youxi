using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>单个档案在一局内的记忆（每局重建，保证同种子可复现）。</summary>
    public sealed class ProfileMemory
    {
        public string Profile = "";
        public int RoundNumber = 1;
        public readonly HashSet<string> SeenCardIds = new HashSet<string>(StringComparer.Ordinal);
        public readonly HashSet<string> SeenBuildingIds = new HashSet<string>(StringComparer.Ordinal);
        public readonly HashSet<string> ObservedPatterns = new HashSet<string>(StringComparer.Ordinal);
        public readonly Dictionary<string, int> UseCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        public readonly List<string> LastRoundSequence = new List<string>();
        public readonly List<string> CurrentRoundSequence = new List<string>();
        public readonly List<string> AllSequences = new List<string>();
        public bool HasRecruitedThisRound;
        public bool HasDefendedThisRound;
        public int DefenseActionsThisRound;
        public int RoundsWithSupportMove;
        public int RoundsWithMerge;

        public bool FirstUseCard(string cardId) => !string.IsNullOrEmpty(cardId) && !SeenCardIds.Contains(cardId);
        public bool FirstUseBuilding(string buildingId) => !string.IsNullOrEmpty(buildingId) && !SeenBuildingIds.Contains(buildingId);

        public int UseCount(string key)
        {
            if (string.IsNullOrEmpty(key)) return 0;
            return UseCounts.TryGetValue(key, out int n) ? n : 0;
        }

        public void Observe(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return;
            ObservedPatterns.Add(tag);
        }

        public void BeginRound(int round)
        {
            RoundNumber = round;
            CurrentRoundSequence.Clear();
            HasRecruitedThisRound = false;
            HasDefendedThisRound = false;
            DefenseActionsThisRound = 0;
        }

        public void NoteAccepted(LabCommand cmd, bool hadSupportMove, bool hadMerge)
        {
            if (cmd == null) return;
            switch (cmd.Kind)
            {
                case LabCommandKinds.Build:
                case LabCommandKinds.StarUp:
                    if (cmd.BuildingId.Length > 0) SeenBuildingIds.Add(cmd.BuildingId);
                    if (cmd.Kind == LabCommandKinds.Build && cmd.BuildingKind == "defense") DefenseActionsThisRound++;
                    break;
                case LabCommandKinds.SelectTarget:
                case LabCommandKinds.PlayCard:
                    if (cmd.CardId.Length > 0) SeenCardIds.Add(cmd.CardId);
                    if (ProfileKit.IsDefenseCommand(cmd)) DefenseActionsThisRound++;
                    if (ProfileKit.IsRecruitCommand(cmd)) HasRecruitedThisRound = true;
                    break;
            }
            if (cmd.Kind == LabCommandKinds.Build || cmd.Kind == LabCommandKinds.StarUp ||
                cmd.Kind == LabCommandKinds.PlayCard || cmd.Kind == LabCommandKinds.SelectTarget ||
                cmd.Kind == LabCommandKinds.Move || cmd.Kind == LabCommandKinds.Swap || cmd.Kind == LabCommandKinds.Merge)
            {
                string key = cmd.Key();
                UseCounts[key] = UseCount(key) + 1;
                CurrentRoundSequence.Add(key);
                if (cmd.Kind == LabCommandKinds.Move && hadSupportMove) RoundsWithSupportMove++;
                if (cmd.Kind == LabCommandKinds.Merge && hadMerge) RoundsWithMerge++;
            }
        }

        public void EndRound()
        {
            if (CurrentRoundSequence.Count > 0)
            {
                LastRoundSequence.Clear();
                LastRoundSequence.AddRange(CurrentRoundSequence);
                AllSequences.Add(string.Join("|", CurrentRoundSequence));
            }
            else
            {
                LastRoundSequence.Clear();
            }
        }
    }

    public sealed class ProfileSpec
    {
        public string Name = "";
        public string DisplayName = "";
        public string BehavioralLabel = "behavioral diagnostic profile";
        public int SearchDepth = 0;
        public int CandidateLimit = 0;
        public bool UsesHiddenData = false;
        public string Summary = "";
    }

    public interface ILimitedProfile
    {
        ProfileSpec Spec { get; }
        /// <summary>只依据 public state + legal commands + 本局记忆选一条命令；必须返回 legal 列表中的命令。</summary>
        LabCommand Decide(PublicState state, IReadOnlyList<LabCommand> legal, ProfileMemory memory);
    }

    public static class ProfileKit
    {
        public static bool VisibleThreat(PublicState s)
        {
            if (s == null) return false;
            foreach (PublicEnemy e in s.Enemies)
            {
                if (!e.Alive || e.Intent == null) continue;
                if (IntentTypes.HasAttack(e.Intent.Type) || e.Intent.AttackCount > 0) return true;
                foreach (string c in e.Intent.Categories)
                    if (c == IntentTypes.CategoryAttack) return true;
            }
            return false;
        }

        public static int VisibleAttackUnits(PublicState s)
        {
            int n = 0;
            if (s == null) return 0;
            foreach (PublicEnemy e in s.Enemies)
            {
                if (!e.Alive || e.Intent == null) continue;
                n += Math.Max(e.Intent.AttackCount, 0);
                n += Math.Max(e.Intent.TowerCount, 0);
            }
            return n;
        }

        public static bool StrongVisibleThreat(PublicState s) => VisibleAttackUnits(s) >= 4;

        public static bool IsDefenseCommand(LabCommand c)
        {
            if (c == null) return false;
            if ((c.Kind == LabCommandKinds.Build || c.Kind == LabCommandKinds.StarUp) && c.BuildingKind == "defense") return true;
            if ((c.Kind == LabCommandKinds.SelectTarget || c.Kind == LabCommandKinds.PlayCard))
            {
                if (c.Role == "fortify") return true;
                if (c.Towers > 0) return true;
            }
            return false;
        }

        public static bool IsRecruitCommand(LabCommand c)
        {
            if (c == null) return false;
            if (c.Kind != LabCommandKinds.SelectTarget && c.Kind != LabCommandKinds.PlayCard) return false;
            if (c.Role == "recruit") return true;
            return c.CardType == "strategy" && c.Units > 0 && c.Towers == 0;
        }

        public static bool IsCardCommand(LabCommand c) =>
            c != null && (c.Kind == LabCommandKinds.SelectTarget || c.Kind == LabCommandKinds.PlayCard);

        public static PublicHandCard FindHand(PublicState s, string token)
        {
            if (s == null || string.IsNullOrEmpty(token)) return null;
            foreach (PublicHandCard c in s.HandCards)
                if (string.Equals(c.Token, token, StringComparison.Ordinal)) return c;
            return null;
        }

        public static int CountBuildings(PublicState s, string kind)
        {
            int n = 0;
            foreach (PublicBuilding b in s.Buildings)
            {
                if (b.Empty || string.IsNullOrEmpty(b.BuildingId)) continue;
                if (kind == "defense" && b.BuildingId == "watchtower") n++;
                else if (kind == "farm" && b.BuildingId == "farm") n++;
                else if (kind == "producer" && (b.BuildingId == "barracks" || b.BuildingId == "archery_range")) n++;
                else if (kind == "town_hall" && b.BuildingId == "town_hall") n++;
                else if (kind == "support" && (b.BuildingId == "blacksmith" || b.BuildingId == "lumber_mill")) n++;
            }
            return n;
        }

        public static int CountAllBuildings(PublicState s, string buildingId)
        {
            int n = 0;
            foreach (PublicBuilding b in s.Buildings)
                if (!b.Empty && b.BuildingId == buildingId) n++;
            return n;
        }

        public static int SupportLinksIn(PublicState s, int tile)
        {
            foreach (PublicBuilding b in s.Buildings)
            {
                if (b.Tile != tile) continue;
                int n = 0;
                foreach (PublicSupportEffect e in b.SupportLinks)
                    if (e.Direction == "in") n++;
                return n;
            }
            return 0;
        }

        public static LabCommand Pick(LabCommand chosen, string reasonCode, string reasonText, string profile)
        {
            if (chosen == null) return null;
            LabCommand c = chosen.Clone();
            c.ReasonCode = reasonCode ?? "";
            c.ReasonText = reasonText ?? "";
            c.Profile = profile ?? "";
            return c;
        }

        public static LabCommand PickEnd(IReadOnlyList<LabCommand> legal, string reasonCode, string reasonText,
            string profile, ProfileMemory memory, List<string> alternatives = null)
        {
            foreach (LabCommand c in legal)
            {
                if (c.Kind == LabCommandKinds.EndPlanning)
                {
                    LabCommand copy = Pick(c, reasonCode, reasonText, profile);
                    if (alternatives != null) copy.Alternatives.AddRange(alternatives);
                    return copy;
                }
            }
            return null;
        }

        public static LabCommand PickContinue(IReadOnlyList<LabCommand> legal, string profile, ProfileMemory memory)
        {
            foreach (LabCommand c in legal)
            {
                if (c.Kind == LabCommandKinds.ContinueAfterReward)
                    return Pick(c, "REWARD_CONTINUED", "确认隔离战果并结束本局", profile);
            }
            return null;
        }

        /// <summary>分伤阶段通用选择：优先确认（不再有剩余点数时），否则按回调选目标。</summary>
        public static LabCommand PickAllocation(PublicState s, IReadOnlyList<LabCommand> legal, string profile,
            Func<PublicAllocation, PublicAllocationRow> chooser, string reasonCode, string reasonText)
        {
            if (s.Allocation != null && s.Allocation.Remaining <= 0 && s.Allocation.CanConfirm)
            {
                foreach (LabCommand c in legal)
                    if (c.Kind == LabCommandKinds.ConfirmAllocation)
                        return Pick(c, "CONFIRM_ALLOCATION", "确认分伤", profile);
            }
            PublicAllocationRow row = chooser != null && s.Allocation != null ? chooser(s.Allocation) : null;
            foreach (LabCommand c in legal)
            {
                if (c.Kind == LabCommandKinds.AllocateOrbs && row != null && c.EnemyIndex == row.Index)
                    return Pick(c, reasonCode, reasonText, profile);
            }
            foreach (LabCommand c in legal)
            {
                if (c.Kind == LabCommandKinds.ConfirmAllocation)
                    return Pick(c, "CONFIRM_ALLOCATION", "确认分伤", profile);
            }
            foreach (LabCommand c in legal)
                if (c.Kind == LabCommandKinds.AllocateOrbs) return Pick(c, reasonCode, reasonText, profile);
            return null;
        }
    }

    // =====================================================================
    // Profile A · literal_newcomer
    // =====================================================================
    public sealed class LiteralNewcomerProfile : ILimitedProfile
    {
        public ProfileSpec Spec { get; } = new ProfileSpec
        {
            Name = BattleLabProfiles.LiteralNewcomer,
            DisplayName = "字面新手",
            SearchDepth = 1,
            CandidateLimit = 0,
            UsesHiddenData = false,
            Summary = "只按眼前可见文字选直接动作；不做多轮预演；偏好首次见到的牌/建筑；威胁明显时选防御；可能留下未花 CP。",
        };

        public LabCommand Decide(PublicState s, IReadOnlyList<LabCommand> legal, ProfileMemory mem)
        {
            string p = Spec.Name;
            if (s.Phase == "reward") return ProfileKit.PickContinue(legal, p, mem);
            if (s.Phase == "allocation")
            {
                return ProfileKit.PickAllocation(s, legal, p, a =>
                {
                    // 先找可以当场打死的（公开血量 ≤ 剩余点），否则挑最上方最显眼的活敌人。
                    PublicAllocationRow kill = null;
                    PublicAllocationRow first = null;
                    foreach (PublicAllocationRow r in a.Rows)
                    {
                        if (!r.Alive) continue;
                        if (first == null) first = r;
                        if (r.Hp <= Math.Max(0, a.Remaining - r.Block) && (kill == null || r.Index < kill.Index))
                            kill = r;
                    }
                    return kill ?? first;
                }, "VISIBLE_TARGET", "挑最显眼或快被打死的敌人分伤");
            }
            if (s.Phase != "planning") return null;

            bool threat = ProfileKit.VisibleThreat(s);
            bool strong = ProfileKit.StrongVisibleThreat(s);
            double bestScore = double.NegativeInfinity;
            LabCommand best = null;
            string bestReason = "";
            string bestText = "";
            bool anyUnderstandable = false;
            foreach (LabCommand c in legal)
            {
                if (c.Kind == LabCommandKinds.EndPlanning) continue;
                double score;
                string reason;
                string text;
                switch (c.Kind)
                {
                    case LabCommandKinds.Build:
                    case LabCommandKinds.StarUp:
                    {
                        if (c.BuildingKind == "producer") score = 105;
                        else if (c.BuildingKind == "defense") score = threat ? 88 : 52;
                        else if (c.BuildingKind == "economy") score = 55;
                        else if (c.BuildingKind == "support") score = 46;
                        else score = 42;
                        if (c.Kind == LabCommandKinds.StarUp) score -= 28;
                        score -= c.CostCp * 4;
                        if (mem.FirstUseBuilding(c.BuildingId)) { score += 12; reason = "NOVEL_VISIBLE_BUILDING"; text = "第一次见到这个建筑，试试看"; }
                        else { score -= 3 * mem.UseCount(c.Key()); reason = "DIRECT_VISIBLE_BUILDING"; text = "直接建一个看见的建筑"; }
                        if (ProfileKit.IsDefenseCommand(c) && strong) { score += 22; reason = "DEFENSE_FOR_VISIBLE_THREAT"; text = "敌人攻势看起来很强，先补防御"; }
                        break;
                    }
                    case LabCommandKinds.SelectTarget:
                    case LabCommandKinds.PlayCard:
                    {
                        PublicHandCard card = ProfileKit.FindHand(s, c.CardToken);
                        bool understandable = card == null || card.HasUnderstandableText;
                        if (understandable) anyUnderstandable = true;
                        if (!understandable) { score = 8; reason = "TEXT_NOT_UNDERSTOOD"; text = "卡面文字看不懂，不优先"; break; }
                        if (ProfileKit.IsDefenseCommand(c))
                        {
                            score = (threat ? 86 : 34) - c.CostCp * 4;
                            reason = threat ? "DEFENSE_FOR_VISIBLE_THREAT" : "DIRECT_VISIBLE_CARD";
                            text = threat ? "敌人要打过来了，先防一下" : "顺手打出一张防御牌";
                            if (strong) { score += 18; reason = "DEFENSE_FOR_VISIBLE_THREAT"; text = "敌人攻势看起来很强，先防一下"; }
                        }
                        else if (ProfileKit.IsRecruitCommand(c))
                        {
                            score = (s.ArmyUnits == 0 ? 92 : 76) - c.CostCp * 4;
                            reason = "DIRECT_VISIBLE_RECRUIT";
                            text = "先把自己看得懂的兵招出来";
                        }
                        else if (c.CardType == "general")
                        {
                            score = (s.ArmyUnits > 0 ? 48 : 26) - c.CostCp * 4;
                            reason = "DIRECT_VISIBLE_CARD";
                            text = "直接打出看得懂的牌";
                        }
                        else
                        {
                            score = 55 - c.CostCp * 4;
                            reason = "DIRECT_VISIBLE_CARD";
                            text = "直接打出看得懂的牌";
                        }
                        if (mem.FirstUseCard(c.CardId)) { score += 12; reason = "NOVEL_VISIBLE_CARD"; text = "这张牌第一次见，按卡面文字试试"; }
                        else score -= 3 * mem.UseCount(c.Key());
                        break;
                    }
                    case LabCommandKinds.Move:
                    case LabCommandKinds.Swap:
                    case LabCommandKinds.Merge:
                    {
                        // 字面新手不会主动做高级搬位/合并：只在“完全没别的动作”时才可能出现；
                        // 这里给低于阈值的分值，让它宁可留下 CP 也不装懂。
                        score = c.Kind == LabCommandKinds.Merge ? 20 : (c.Kind == LabCommandKinds.Swap ? 8 : 12);
                        score -= 4 * mem.UseCount(c.Key());
                        if (mem.FirstUseBuilding(c.BuildingId)) score += 4;
                        reason = "BUILDING_OP_NOT_UNDERSTOOD";
                        text = "看不懂为什么要把建筑挪走/合并，先不动";
                        break;
                    }
                    default:
                        continue;
                }
                // 小新奇偏好：上一轮开头一样就轻微降权；重复同样动作降权。
                if (mem.CurrentRoundSequence.Count < mem.LastRoundSequence.Count &&
                    mem.LastRoundSequence[mem.CurrentRoundSequence.Count] == c.Key())
                    score -= 4;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                    bestReason = reason;
                    bestText = text;
                }
            }
            if (best != null && bestScore >= 30)
                return ProfileKit.Pick(best, bestReason, bestText, p);
            if (s.Cp > 0)
            {
                string rc = anyUnderstandable ? LabReasonCodes.NoUnderstandableAction : LabReasonCodes.NoPublicBasis;
                string rt = anyUnderstandable ? "没有看得懂且当下合适的动作，保留 CP" : "只看公开信息没有可理解的动作，留下 CP";
                return ProfileKit.PickEnd(legal, rc, rt, p, mem);
            }
            return ProfileKit.PickEnd(legal, LabReasonCodes.PlanExhausted, "动作已做完", p, mem);
        }
    }

    // =====================================================================
    // Profile B · cautious_newcomer
    // =====================================================================
    public sealed class CautiousNewcomerProfile : ILimitedProfile
    {
        public ProfileSpec Spec { get; } = new ProfileSpec
        {
            Name = BattleLabProfiles.CautiousNewcomer,
            DisplayName = "谨慎新手",
            SearchDepth = 1,
            CandidateLimit = 0,
            UsesHiddenData = false,
            Summary = "偏保守：看到进攻意图优先防御/保兵；回避高费与合并；不是自动哨塔刷。",
        };

        public LabCommand Decide(PublicState s, IReadOnlyList<LabCommand> legal, ProfileMemory mem)
        {
            string p = Spec.Name;
            if (s.Phase == "reward") return ProfileKit.PickContinue(legal, p, mem);
            if (s.Phase == "allocation")
            {
                return ProfileKit.PickAllocation(s, legal, p, a =>
                {
                    PublicAllocationRow pick = null;
                    foreach (PublicAllocationRow r in a.Rows)
                    {
                        if (!r.Alive) continue;
                        if (pick == null || r.Hp < pick.Hp) pick = r;
                    }
                    return pick;
                }, "CAUTIOUS_FINISH_WEAKEST", "优先打残血目标，减少后患");
            }
            if (s.Phase != "planning") return null;

            bool threat = ProfileKit.VisibleThreat(s);
            int producers = ProfileKit.CountAllBuildings(s, "barracks") + ProfileKit.CountAllBuildings(s, "archery_range");
            int towers = ProfileKit.CountAllBuildings(s, "watchtower");
            double bestScore = double.NegativeInfinity;
            LabCommand best = null;
            string bestReason = "";
            string bestText = "";
            foreach (LabCommand c in legal)
            {
                if (c.Kind == LabCommandKinds.EndPlanning) continue;
                double score;
                string reason;
                string text;
                switch (c.Kind)
                {
                    case LabCommandKinds.Merge:
                        continue; // 回避有风险的合并
                    case LabCommandKinds.Swap:
                        continue; // 不做看不懂的交换
                    case LabCommandKinds.Move:
                    {
                        score = c.SupportAfter ? 32 : 12;
                        score -= 4 * mem.UseCount(c.Key());
                        reason = c.SupportAfter ? "CAUTIOUS_VISIBLE_SUPPORT_MOVE" : "CAUTIOUS_AVOID_SPECULATIVE_MOVE";
                        text = c.SupportAfter ? "只挪到看得见有支援的位置" : "看不清楚收益，先不挪";
                        break;
                    }
                    case LabCommandKinds.Build:
                    case LabCommandKinds.StarUp:
                    {
                        bool defense = c.BuildingKind == "defense";
                        if (c.BuildingKind == "producer") score = producers == 0 ? 112 : 52;
                        else if (defense) score = threat && mem.DefenseActionsThisRound == 0 && towers <= 1 ? 102 : 18;
                        else if (c.BuildingKind == "economy") score = 46;
                        else if (c.BuildingKind == "support") score = 40;
                        else score = 34;
                        if (c.Kind == LabCommandKinds.StarUp) score -= 22;
                        if (c.CostCp >= 2 && !(defense && threat)) score -= 28;
                        score -= c.CostCp * 5;
                        if (defense && threat && mem.DefenseActionsThisRound == 0)
                        {
                            reason = "CAUTIOUS_DEFENSE";
                            text = "看到进攻意图，先补一座防御";
                        }
                        else if (c.BuildingKind == "producer" && producers == 0)
                        {
                            reason = "CAUTIOUS_FIRST_PRODUCER";
                            text = "先能产兵才稳";
                        }
                        else
                        {
                            reason = "CAUTIOUS_FOUNDATION";
                            text = "有把握的基础建设";
                        }
                        break;
                    }
                    case LabCommandKinds.SelectTarget:
                    case LabCommandKinds.PlayCard:
                    {
                        PublicHandCard card = ProfileKit.FindHand(s, c.CardToken);
                        if (card != null && !card.HasUnderstandableText) continue;
                        bool defense = ProfileKit.IsDefenseCommand(c);
                        if (defense)
                        {
                            score = (threat ? 100 : 30) - c.CostCp * 5;
                            if (mem.DefenseActionsThisRound >= 1) score -= 28; // 不自动刷塔/防御
                            if (towers >= 3) score -= 15;
                            reason = threat ? "CAUTIOUS_DEFENSE" : "CAUTIOUS_LIGHT_DEFENSE";
                            text = threat ? "先保命：打防御牌" : "没有威胁，不急着防御";
                        }
                        else if (ProfileKit.IsRecruitCommand(c))
                        {
                            score = (s.ArmyUnits > 0 ? 94 : 84) - c.CostCp * 5;
                            if (c.CostCp >= 2) score -= 20;
                            reason = "PRESERVE_TROOPS";
                            text = "留住并补充现有部队";
                        }
                        else if (c.CardType == "general")
                        {
                            score = (s.ArmyUnits > 0 ? 38 : 22) - c.CostCp * 5;
                            reason = "CAUTIOUS_GENERAL_CARD";
                            text = "只在不冒险时用通用牌";
                        }
                        else
                        {
                            score = 42 - c.CostCp * 5;
                            reason = "CAUTIOUS_CARD";
                            text = "保守出一张牌";
                        }
                        if (score <= 0) continue;
                        break;
                    }
                    default:
                        continue;
                }
                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                    bestReason = reason;
                    bestText = text;
                }
            }
            if (best != null && bestScore >= 30)
                return ProfileKit.Pick(best, bestReason, bestText, p);
            if (s.Cp > 0)
            {
                string rc = best == null ? LabReasonCodes.NoPublicBasis : LabReasonCodes.NoUnderstandableAction;
                return ProfileKit.PickEnd(legal, rc, "没有觉得安全或看得懂的动作，宁可留下 CP", p, mem);
            }
            return ProfileKit.PickEnd(legal, LabReasonCodes.PlanExhausted, "动作已做完", p, mem);
        }
    }

    // =====================================================================
    // Profile C · pattern_seeker
    // =====================================================================
    public sealed class PatternSeekerProfile : ILimitedProfile
    {
        public ProfileSpec Spec { get; } = new ProfileSpec
        {
            Name = BattleLabProfiles.PatternSeeker,
            DisplayName = "模式探索者",
            SearchDepth = 1,
            CandidateLimit = 6,
            UsesHiddenData = false,
            Summary = "几轮后开始认模式：看得到左右支援/合并/鼓手/警觉/史莱姆；最多比较 6 个候选；会留牌到下一轮。",
        };

        public LabCommand Decide(PublicState s, IReadOnlyList<LabCommand> legal, ProfileMemory mem)
        {
            string p = Spec.Name;
            if (s.Phase == "reward") return ProfileKit.PickContinue(legal, p, mem);
            if (s.Phase == "allocation")
            {
                bool alertSeen = false;
                if (s.Allocation != null)
                {
                    foreach (PublicAllocationRow r in s.Allocation.Rows)
                        if (r.Alive && r.AlertActive) { alertSeen = true; break; }
                }
                if (alertSeen) mem.Observe("alert");
                return ProfileKit.PickAllocation(s, legal, p, a =>
                {
                    PublicAllocationRow pick = null;
                    // 警觉目标：若能看到减伤标记，先挑最有把握打死的；否则打最残的。
                    foreach (PublicAllocationRow r in a.Rows)
                    {
                        if (!r.Alive) continue;
                        if (pick == null) { pick = r; continue; }
                        bool pickAlert = pick.AlertActive;
                        if (r.AlertActive && !pickAlert) { pick = r; continue; }
                        if (r.AlertActive == pickAlert && r.Hp < pick.Hp) pick = r;
                    }
                    return pick;
                }, alertSeen ? "VISIBLE_ALERT_PATTERN" : "FINISH_WEAKEST_TARGET",
                   alertSeen ? "看到了警觉标记，调整分伤目标" : "优先收掉残血敌人");
            }
            if (s.Phase != "planning") return null;

            bool threat = ProfileKit.VisibleThreat(s);
            int producers = ProfileKit.CountAllBuildings(s, "barracks") + ProfileKit.CountAllBuildings(s, "archery_range");
            int farms = ProfileKit.CountAllBuildings(s, "farm");
            int towers = ProfileKit.CountAllBuildings(s, "watchtower");
            bool sawDrummer = mem.ObservedPatterns.Contains("war_drum") || mem.ObservedPatterns.Contains("drummer_order");
            bool sawSlime = mem.ObservedPatterns.Contains("slime_split");
            bool sawAlert = mem.ObservedPatterns.Contains("alert");

            var scored = new List<KeyValuePair<double, LabCommand>>();
            var reasons = new Dictionary<string, string>(StringComparer.Ordinal);
            var texts = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (LabCommand c in legal)
            {
                if (c.Kind == LabCommandKinds.EndPlanning) continue;
                double score;
                string reason;
                string text;
                switch (c.Kind)
                {
                    case LabCommandKinds.Merge:
                    {
                        score = 142; // 认 1+1 同名合并
                        reason = "VISIBLE_MERGE_1P1";
                        text = "看见两座同名建筑可以合并，先合";
                        break;
                    }
                    case LabCommandKinds.Move:
                    {
                        if (c.SupportAfter && c.SupportCountAfter > 0)
                        {
                            score = 148;
                            reason = "VISIBLE_SUPPORT_MOVE";
                            text = "把支援建筑挪到看得见有支援关系的格子";
                        }
                        else
                        {
                            score = 32;
                            reason = "MOVE_NO_VISIBLE_SUPPORT";
                            text = "没有看到明确支援变化";
                        }
                        break;
                    }
                    case LabCommandKinds.Swap:
                    {
                        score = 24;
                        reason = "SWAP_NO_VISIBLE_GAIN";
                        text = "看不出交换的好处";
                        break;
                    }
                    case LabCommandKinds.Build:
                    case LabCommandKinds.StarUp:
                    {
                        bool defense = c.BuildingKind == "defense";
                        if (c.BuildingKind == "producer") score = producers == 0 ? 132 : 72;
                        else if (c.BuildingKind == "economy") score = (c.BuildingId == "farm" && producers > 0 && farms < 2) ? 108 : 58;
                        else if (defense) score = (threat || sawDrummer || sawSlime) ? 104 : 55;
                        else if (c.BuildingKind == "support") score = producers > 0 ? 88 : 45;
                        else score = 45;
                        if (c.Kind == LabCommandKinds.StarUp) score = 74;
                        score -= c.CostCp * 3;
                        reason = defense && (sawDrummer || sawSlime) ? "VISIBLE_PATTERN_DEFENSE" : "PATTERN_BUILD";
                        text = defense && sawDrummer ? "见过战鼓手排序，先补防御"
                            : defense && sawSlime ? "见过史莱姆分裂，先补防御" : "按看得见的营地结构补建筑";
                        break;
                    }
                    case LabCommandKinds.SelectTarget:
                    case LabCommandKinds.PlayCard:
                    {
                        PublicHandCard card = ProfileKit.FindHand(s, c.CardToken);
                        bool defense = ProfileKit.IsDefenseCommand(c);
                        if (defense)
                        {
                            score = (threat ? 104 : 38) - c.CostCp * 3;
                            if (sawDrummer || sawSlime) score += 14;
                            reason = (sawDrummer || sawSlime) && threat ? "VISIBLE_PATTERN_DEFENSE" : "PATTERN_DEFENSE_CARD";
                            text = sawDrummer && threat ? "记得鼓手会让上面那队更疼，先防"
                                : sawSlime && threat ? "记得史莱姆会分裂，先防" : "看到进攻意图就防一手";
                        }
                        else if (ProfileKit.IsRecruitCommand(c))
                        {
                            score = (s.ArmyUnits == 0 ? 122 : 114) - c.CostCp * 3;
                            if (c.Tile > 0)
                            {
                                int links = ProfileKit.SupportLinksIn(s, c.Tile);
                                if (links > 0) score += 8;
                            }
                            reason = "PATTERN_RECRUIT";
                            text = "先招兵，再看能不能利用可见支援位";
                        }
                        else if (c.CardType == "general")
                        {
                            score = (s.ArmyUnits > 0 ? 50 : 28) - c.CostCp * 3;
                            reason = "PATTERN_GENERAL";
                            text = "打出看得懂的通用牌";
                        }
                        else
                        {
                            score = 58 - c.CostCp * 3;
                            reason = "PATTERN_CARD";
                            text = "按可见牌面出牌";
                        }
                        if (card != null && !card.HasUnderstandableText) score -= 40;
                        break;
                    }
                    default:
                        continue;
                }
                scored.Add(new KeyValuePair<double, LabCommand>(score, c));
                reasons[c.Key()] = reason;
                texts[c.Key()] = text;
            }
            scored.Sort((a, b) =>
            {
                int cmp = b.Key.CompareTo(a.Key);
                if (cmp != 0) return cmp;
                return string.CompareOrdinal(a.Value.Key(), b.Value.Key());
            });
            int limit = Math.Min(6, scored.Count);
            if (limit == 0)
                return ProfileKit.PickEnd(legal, s.Cp > 0 ? LabReasonCodes.NoPublicBasis : LabReasonCodes.PlanExhausted,
                    "没有可比较的候选动作", p, mem);

            LabCommand best = scored[0].Value;
            double bestScore = scored[0].Key;
            string br = reasons[best.Key()];
            string bt = texts[best.Key()];

            // 留有用牌到下一轮：已经招过兵、没有看得见的支援/合并、只剩低价值通用牌/非安全动作。
            bool onlyLowValue = true;
            foreach (var kv in scored)
            {
                if (kv.Key >= 90) { onlyLowValue = false; break; }
            }
            if (mem.HasRecruitedThisRound && onlyLowValue && s.Cp > 0 &&
                !(sawAlert && s.Allocation != null && s.Allocation.Pending))
            {
                return ProfileKit.PickEnd(legal, LabReasonCodes.RetainedCard,
                    "把有用的牌留到下一轮，不急着花光 CP", p, mem);
            }
            var alts = new List<string>();
            for (int i = 1; i < limit; i++)
                alts.Add(scored[i].Value.Key() + "=" + Math.Round(scored[i].Key, 1));
            LabCommand chosen = ProfileKit.Pick(best, br, bt, p);
            chosen.Alternatives.AddRange(alts);
            return chosen;
        }
    }

    // =====================================================================
    // Profile D · optimizer_reference
    // =====================================================================
    public sealed class OptimizerReferenceProfile : ILimitedProfile
    {
        public ProfileSpec Spec { get; } = new ProfileSpec
        {
            Name = BattleLabProfiles.OptimizerReference,
            DisplayName = "参考优化者",
            SearchDepth = 1,
            CandidateLimit = 8,
            UsesHiddenData = false,
            Summary = "有界比较：最多 8 个候选、1 步公开预览评估；使用正式公开状态，不读隐藏数值；输出备选清单。",
        };

        public LabCommand Decide(PublicState s, IReadOnlyList<LabCommand> legal, ProfileMemory mem)
        {
            string p = Spec.Name;
            if (s.Phase == "reward") return ProfileKit.PickContinue(legal, p, mem);
            if (s.Phase == "allocation")
            {
                return ProfileKit.PickAllocation(s, legal, p, a =>
                {
                    PublicAllocationRow pick = null;
                    int bestCap = int.MaxValue;
                    foreach (PublicAllocationRow r in a.Rows)
                    {
                        if (!r.Alive) continue;
                        int cap = r.Hp + r.Block;
                        if (pick == null || cap < bestCap)
                        {
                            bestCap = cap;
                            pick = r;
                        }
                    }
                    return pick;
                }, "ORBS_MAX_KILL_EFFICIENCY", "参考评估：把光点砸向最容易击杀的目标");
            }
            if (s.Phase != "planning") return null;

            bool threat = ProfileKit.VisibleThreat(s);
            int producers = ProfileKit.CountAllBuildings(s, "barracks") + ProfileKit.CountAllBuildings(s, "archery_range");
            int farms = ProfileKit.CountAllBuildings(s, "farm");
            int towers = ProfileKit.CountAllBuildings(s, "watchtower");
            int supports = ProfileKit.CountAllBuildings(s, "blacksmith") + ProfileKit.CountAllBuildings(s, "lumber_mill");
            int halls = ProfileKit.CountAllBuildings(s, "town_hall");
            var scored = new List<KeyValuePair<double, LabCommand>>();
            foreach (LabCommand c in legal)
            {
                if (c.Kind == LabCommandKinds.EndPlanning) continue;
                double score;
                switch (c.Kind)
                {
                    case LabCommandKinds.Merge:
                        score = 140 - c.CostCp * 8;
                        break;
                    case LabCommandKinds.Move:
                        score = (c.SupportAfter && c.SupportCountAfter > 0 ? 128 : 24) - c.CostCp * 8;
                        break;
                    case LabCommandKinds.Swap:
                        score = 22 - c.CostCp * 8;
                        break;
                    case LabCommandKinds.Build:
                    case LabCommandKinds.StarUp:
                    {
                        if (c.BuildingKind == "producer") score = producers < 2 ? 160 : 74;
                        else if (c.BuildingId == "farm") score = (producers > 0 && farms < 2) ? 136 : 58;
                        else if (c.BuildingId == "town_hall") score = halls < 1 ? 128 : 44;
                        else if (c.BuildingKind == "defense") score = threat && towers < 2 ? 112 : (towers < 1 ? 80 : 48);
                        else if (c.BuildingKind == "support") score = producers > 0 && supports < 2 ? 104 : 42;
                        else score = 60;
                        if (c.Kind == LabCommandKinds.StarUp) score -= 18;
                        score -= c.CostCp * 8;
                        break;
                    }
                    case LabCommandKinds.SelectTarget:
                    case LabCommandKinds.PlayCard:
                    {
                        PublicHandCard card = ProfileKit.FindHand(s, c.CardToken);
                        if (ProfileKit.IsDefenseCommand(c))
                        {
                            score = (threat ? 122 : 56) + c.Towers * 10 - c.CostCp * 7;
                        }
                        else if (ProfileKit.IsRecruitCommand(c))
                        {
                            score = 132 + Math.Max(c.Units, 0) * 2 - c.CostCp * 7;
                            if (c.Tile > 0) score += ProfileKit.SupportLinksIn(s, c.Tile) * 6;
                        }
                        else if (c.CardType == "general")
                        {
                            bool power = card != null && card.Lifecycle == "power";
                            score = (power ? 108 : 76) - c.CostCp * 7;
                            if (s.ArmyUnits == 0) score -= 22;
                        }
                        else
                        {
                            score = 96 - c.CostCp * 7;
                        }
                        if (card != null && !card.HasUnderstandableText) score -= 60;
                        break;
                    }
                    default:
                        continue;
                }
                if (c.Kind == LabCommandKinds.Build || c.Kind == LabCommandKinds.StarUp ||
                    ((c.Kind == LabCommandKinds.SelectTarget || c.Kind == LabCommandKinds.PlayCard) && !ProfileKit.IsDefenseCommand(c) &&
                     !ProfileKit.IsRecruitCommand(c)))
                    score += 2 * Math.Min(mem.UseCount(c.Key()), 3); // 一次未用不重罚，避免完全僵化
                scored.Add(new KeyValuePair<double, LabCommand>(score, c));
            }
            scored.Sort((a, b) =>
            {
                int cmp = b.Key.CompareTo(a.Key);
                if (cmp != 0) return cmp;
                return string.CompareOrdinal(a.Value.Key(), b.Value.Key());
            });
            int limit = Math.Min(Spec.CandidateLimit, scored.Count);
            if (limit == 0)
                return ProfileKit.PickEnd(legal, LabReasonCodes.PlanExhausted, "没有可评估的候选动作", p, mem);
            LabCommand best = scored[0].Value;
            double bestScore = scored[0].Key;
            var alts = new List<string>();
            for (int i = 1; i < limit; i++)
                alts.Add(scored[i].Value.Kind + " " + scored[i].Value.Label + "=" + Math.Round(scored[i].Key, 1));
            LabCommand chosen = ProfileKit.Pick(best, "SEARCH_BEST_VALUE",
                "深度=" + Spec.SearchDepth + " 候选上限=" + Spec.CandidateLimit + " 最佳分=" + Math.Round(bestScore, 1), p);
            chosen.Alternatives.AddRange(alts);
            return chosen;
        }
    }

    public static class BattleLabProfiles
    {
        public const string LiteralNewcomer = "literal_newcomer";
        public const string CautiousNewcomer = "cautious_newcomer";
        public const string PatternSeeker = "pattern_seeker";
        public const string OptimizerReference = "optimizer_reference";

        public static readonly string[] AllNames =
        {
            LiteralNewcomer, CautiousNewcomer, PatternSeeker, OptimizerReference,
        };

        public static bool IsValid(string name)
        {
            foreach (string n in AllNames) if (n == name) return true;
            return false;
        }

        public static ILimitedProfile Create(string name)
        {
            switch (name)
            {
                case LiteralNewcomer: return new LiteralNewcomerProfile();
                case CautiousNewcomer: return new CautiousNewcomerProfile();
                case PatternSeeker: return new PatternSeekerProfile();
                case OptimizerReference: return new OptimizerReferenceProfile();
                default: return null;
            }
        }

        public static ProfileSpec Spec(string name)
        {
            ILimitedProfile p = Create(name);
            return p != null ? p.Spec : null;
        }

        public static string DisplayName(string name)
        {
            ProfileSpec s = Spec(name);
            return s != null ? s.DisplayName : name;
        }
    }
}
