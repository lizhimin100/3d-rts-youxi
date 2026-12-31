using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// BATON_07A · 对战实验室（纯 C# 诊断层，零 Godot）。
    ///
    /// 位置：`Model/Playtest/` 只做"隔离会话 + 合法命令适配 + 公开状态快照 + 行为诊断档案"。
    /// 纪律：
    ///   · 不实现第二份战斗公式：所有结算都转发给正式 <see cref="CampaignSession"/> /
    ///     <see cref="BoardSession"/> / <see cref="EnemyRun"/> / <see cref="BattleSim"/> / <see cref="RoundResolver"/>；
    ///   · 本层不读取/不写入任何磁盘文件，不保存全局战役状态；
    ///   · 测试配置只存在于内存里；正式 `Content/data/*.json` 不被改写。
    /// </summary>
    public static class BattleLabModes
    {
        public const string Watch1X = "WATCH_1X";
        public const string SkipBattle = "SKIP_BATTLE";
        public const string ResolveOnly = "RESOLVE_ONLY";

        public static readonly string[] All = { Watch1X, SkipBattle, ResolveOnly };

        public static bool IsValid(string mode)
        {
            return mode == Watch1X || mode == SkipBattle || mode == ResolveOnly;
        }
    }

    /// <summary>形式化命令种类（MODULE_02）。</summary>
    public static class LabCommandKinds
    {
        public const string Build = "build";
        public const string StarUp = "star_up";
        public const string Move = "move";
        public const string Swap = "swap";
        public const string Merge = "merge";
        public const string PlayCard = "play_card";
        public const string SelectTarget = "select_target";
        public const string EndPlanning = "end_planning";
        public const string AllocateOrbs = "allocate_orbs";
        public const string ConfirmAllocation = "confirm_allocation";
        public const string ContinueAfterReward = "continue_after_reward";
    }

    /// <summary>诊断失败归因 / 理由码（只用于追踪与报告，不参与任何规则判定）。</summary>
    public static class LabReasonCodes
    {
        public const string Ok = "ok";
        public const string NoPublicBasis = "NO_PUBLIC_BASIS";
        public const string NoUnderstandableAction = "UNUSED_CP_NO_UNDERSTANDABLE_ACTION";
        public const string RetainedCard = "RETAIN_USEFUL_CARD";
        public const string NoAffordableAction = "NO_AFFORDABLE_ACTION";
        public const string AllUsefulActionsDone = "ALL_USEFUL_ACTIONS_DONE";
        public const string Rejected = "RULE_REJECTED_COMMAND";
        public const string NoLegalTarget = "NO_LEGAL_TARGET";
        public const string PlanExhausted = "PLAN_EXHAUSTED";
    }

    public sealed class LabBuildingConfig
    {
        public int Tile;
        public string BuildingId = "";
        public int Star = 1;

        public LabBuildingConfig Clone() => new LabBuildingConfig { Tile = Tile, BuildingId = BuildingId, Star = Star };
    }

    public sealed class LabArmyConfig
    {
        public string UnitId = "";
        public int Star = 1;
        public int Count = 1;

        public LabArmyConfig Clone() => new LabArmyConfig { UnitId = UnitId, Star = Star, Count = Count };
    }

    public sealed class LabStatusConfig
    {
        public string StatusId = "";
        public int Stacks = 1;

        public LabStatusConfig Clone() => new LabStatusConfig { StatusId = StatusId, Stacks = Stacks };
    }

    /// <summary>隔离对战实验室的一次性测试配置（内存态，不进正式数据）。</summary>
    public sealed class BattleLabConfig
    {
        /// <summary>遭遇编码（W01/W02/S02/E03…）或正式关卡 id。</summary>
        public string Encounter = "";
        /// <summary>敌方轮次依赖被动的起始轮（1..12，默认 1；只影响诊断初始轮）。</summary>
        public int StartRound = 1;
        public int Seed = 1;
        public string Mode = BattleLabModes.Watch1X;
        public string Profile = "";
        public readonly List<LabBuildingConfig> Buildings = new List<LabBuildingConfig>();
        public readonly List<LabArmyConfig> Army = new List<LabArmyConfig>();
        public readonly List<LabStatusConfig> Statuses = new List<LabStatusConfig>();

        public BattleLabConfig Clone()
        {
            var copy = new BattleLabConfig
            {
                Encounter = Encounter,
                StartRound = StartRound,
                Seed = Seed,
                Mode = Mode,
                Profile = Profile,
            };
            foreach (LabBuildingConfig b in Buildings) copy.Buildings.Add(b.Clone());
            foreach (LabArmyConfig a in Army) copy.Army.Add(a.Clone());
            foreach (LabStatusConfig s in Statuses) copy.Statuses.Add(s.Clone());
            return copy;
        }

        /// <summary>正式空盘开局 + 正式初始牌组（CLI 诊断默认配置，不是正式操控规则）。</summary>
        public static BattleLabConfig DefaultFor(string encounter, int seed)
        {
            return new BattleLabConfig
            {
                Encounter = encounter ?? "",
                Seed = seed,
                StartRound = 1,
                Mode = BattleLabModes.ResolveOnly,
            };
        }
    }

    public sealed class LabCommand
    {
        public string Kind = "";
        public string CardToken = "";
        public string CardId = "";
        public string BuildingId = "";
        public string CellId = "";
        public int Tile;
        public int ToTile;
        public int FromId;
        public int ToId;
        public int Star;
        public int CostCp;
        public int EnemyIndex = -1;
        public int Amount;
        /// <summary>公开的合法命令描述（不是隐藏值）；由适配器按公开预览填充。</summary>
        public string Label = "";
        public string PreviewText = "";
        /// <summary>档案决策理由（诊断追踪，不参与规则）。</summary>
        public string ReasonCode = "";
        public string ReasonText = "";
        public string Profile = "";
        public string CardType = "";
        public string ActionTag = "";
        /// <summary>策略牌落点策略（recruit / fortify …）。</summary>
        public string Role = "";
        public string BuildingKind = "";
        /// <summary>BATON_08 建筑牌三态结果：build / upgrade / extra_action（非建筑牌为空）。</summary>
        public string BuildOutcome = "";
        public int Units;
        public int Towers;
        public readonly List<string> Alternatives = new List<string>();
        public bool SupportAfter;
        public int SupportCountAfter;
        public bool LosesStar;

        public string Key()
        {
            switch (Kind)
            {
                case LabCommandKinds.Build:
                case LabCommandKinds.StarUp:
                    return Kind + ":" + BuildingId + "@" + Tile;
                case LabCommandKinds.PlayCard:
                    return Kind + ":" + CardToken + "@" + Tile;
                case LabCommandKinds.SelectTarget:
                    return Kind + ":" + CardToken + "@" + Tile;
                case LabCommandKinds.Move:
                case LabCommandKinds.Swap:
                case LabCommandKinds.Merge:
                    return Kind + ":" + Tile + ">" + ToTile;
                case LabCommandKinds.AllocateOrbs:
                    return Kind + ":" + EnemyIndex + "=" + Amount;
                case LabCommandKinds.ConfirmAllocation:
                case LabCommandKinds.EndPlanning:
                case LabCommandKinds.ContinueAfterReward:
                    return Kind;
                default:
                    return Kind;
            }
        }

        public LabCommand Clone() => (LabCommand)MemberwiseClone();
    }

    // =====================================================================
    // 公开状态快照（MODULE_02：只暴露玩家可见信息；不持有任何活对象引用）
    // =====================================================================

    public sealed class PublicHandCard
    {
        public string Token = "";
        public string CardId = "";
        public string DisplayName = "";
        public string NameKey = "";
        public string DescKey = "";
        /// <summary>按 ui.csv + TextContexts 解析后的卡面文本（已消除占位符）。</summary>
        public string ResolvedText = "";
        public string CardType = "";
        public string Lifecycle = "";
        public string Rarity = "";
        public int CostCp;
        public int Star = 1;
        public bool FreeThisTurn;
        public bool Available;
        public string Reason = "ok";
        public string Code = "ok";
        public int Units;
        public int Towers;
        public string BuildingId = "";
        public string TargetMode = "";
        public string RequiredTileStrategy = "";
        public int StackTile;
        public string ActionTag = "";
        public readonly List<string> Keywords = new List<string>();
        public string EnchantmentId = "";
        public bool HasUnderstandableText => !string.IsNullOrEmpty(ResolvedText) && !ResolvedText.Contains("{");
    }

    public sealed class PublicSupportEffect
    {
        public string Direction = "out";
        public int OtherTile;
        public string OtherCellId = "";
        public string OtherDef = "";
        public int OtherStar = 1;
        public string StrategyId = "";
        public string Capability = "";
        public string Op = "";
        public string UnitId = "";
        public int Count;
        public string StatusId = "";
        public int Stacks;
        public string Layer = "";
    }

    public sealed class PublicBuilding
    {
        public int Tile;
        public string CellId = "";
        public int Col = -1;
        public int Row = -1;
        public bool Active;
        public bool Empty = true;
        public bool Placeable;
        public int BuildingInstance;
        public string BuildingId = "";
        public string DisplayName = "";
        public int Star;
        public int Stack;
        public int ActionsLeft;
        public int ActionsMax;
        public bool SupportCapable;
        public readonly List<PublicSupportEffect> SupportLinks = new List<PublicSupportEffect>();
        public int GarrisonUnits;
    }

    public sealed class PublicEnemySpawn
    {
        public string UnitId = "";
        public int Count;
        public int Star = 1;
    }

    public sealed class PublicEnemyStatusApply
    {
        public string StatusId = "";
        public int Stacks;
        public string Target = "";
        public string Scope = "this_round";
    }

    public sealed class PublicEnemyCardInject
    {
        public string CardId = "";
        public int Count;
    }

    public sealed class PublicEnemyIntent
    {
        public string IntentId = "";
        public string IntentNameKey = "";
        public string ResolvedTitle = "";
        public string Type = "";
        public readonly List<string> Categories = new List<string>();
        public int AttackCount;
        public int TowerCount;
        public string Value = "";
        public string Summary = "";
        public readonly List<PublicEnemySpawn> SpawnUnits = new List<PublicEnemySpawn>();
        public readonly List<PublicEnemySpawn> SpawnTowers = new List<PublicEnemySpawn>();
        public readonly List<PublicEnemyStatusApply> ApplyStatuses = new List<PublicEnemyStatusApply>();
        public readonly List<PublicEnemyCardInject> InjectCards = new List<PublicEnemyCardInject>();
        public string BuffStatus = "";
        public int BuffStacks;
        public string BuffScope = "this_round";
        public string DebuffStatus = "";
        public int DebuffStacks;
    }

    public sealed class PublicEnemyStatus
    {
        public string StatusId = "";
        public int Stacks;
    }

    public sealed class PublicEnemy
    {
        public int Index;
        public string Id = "";
        public string NameKey = "";
        public string DisplayName = "";
        public int Hp;
        public int MaxHp;
        public int Block;
        public int Threat;
        public bool Alive = true;
        public PublicEnemyIntent Intent;
        public readonly List<PublicEnemyStatus> Statuses = new List<PublicEnemyStatus>();
    }

    public sealed class PublicAllocationRow
    {
        public int Index;
        public string Id = "";
        public string DisplayName = "";
        public int Amount;
        public int Cap;
        public int Hp;
        public int MaxHp;
        public int Block;
        public bool Alive = true;
        public int EffectiveAmount;
        public int PreviewHp;
        public bool AlertActive;
    }

    public sealed class PublicAllocation
    {
        public bool Pending;
        public int Pool;
        public int Allocated;
        public int Remaining;
        public bool CanConfirm;
        public string Reason = "ok";
        public readonly List<PublicAllocationRow> Rows = new List<PublicAllocationRow>();
    }

    public sealed class PublicRoundSummary
    {
        public int RoundNumber;
        public string Outcome = "";
        public int PlayerSurvivors;
        public int EnemySurvivors;
        public double PlayerBaseDamage;
        public double EnemyBaseDamage;
        public double PlayerBaseDamageApplied;
        public double EnemyBaseDamageApplied;
        public bool Draw;
        public bool BerserkTriggered;
        public bool TieDiffUsed;
        public double Seconds;
        public int PlayerUnitsLost;
        public int EnemyUnitsLost;
        public int PlayerUnitsSpawned;
        public int EnemyUnitsSpawned;
        public readonly List<string> Notes = new List<string>();
    }

    public sealed class PublicStatus
    {
        public string StatusId = "";
        public int Stacks;
    }

    /// <summary>BATON_09A D2/D5：BattleLab 公开快照中的格子策略条目（建筑绑定 + 地块绑定合并视图；全部为基础公开类型）。</summary>
    public sealed class PublicTileStrategy
    {
        public int Tile;
        public string StrategyId = "";
        public string Label = "";
        public string Kind = "";
        public string SourceKind = "building";
        public int SourceTile;
        public int InstanceId;
        public int Star = 1;
        public int Count;
        public bool IsActive;
        public bool Ready = true;
        public bool FirstPerRound;
        /// <summary>-1 = 本场常驻；&gt;=1 = 剩余轮数。</summary>
        public int TurnsRemaining = -1;
        /// <summary>-1 = 不限次数；&gt;=1 = 剩余次数。</summary>
        public int UsesRemaining = -1;
    }

    /// <summary>纯快照：只含正式 UI 可见字段；不含 CampaignSession / EnemyRun / 卡表 / 隐藏计划。</summary>
    public sealed class PublicState
    {
        public string Mode = "";
        public string Profile = "";
        public string EncounterCode = "";
        public string LevelId = "";
        public string DisplayName = "";
        public int Seed;
        public int StartRound = 1;
        public int RoundNumber = 1;
        public int PlanningIndex;
        public int EnemyRoundIndex;
        public string Phase = "planning";
        public string Outcome = "";
        public bool Finished;
        public bool RewardPending;
        public string DefeatRecord = "";
        public int Cp;
        public int CpStart;
        public int CpCap;
        public int CpCapBonus;
        public int ArmyPop;
        public int ArmyUnits;
        public int LiveArmyPop;
        public int PlannedTowers;
        public int HandCount;
        public int DrawPile;
        public int DiscardPile;
        public int HandMax;
        public int OpeningDraw;
        public int RoundDraw;
        public double PlayerBaseHp;
        public double PlayerBaseHpMax;
        public int EnemyTotalHp;
        public int EnemyTotalMaxHp;
        public readonly List<PublicStatus> PlayerStatuses = new List<PublicStatus>();
        public readonly List<PublicHandCard> HandCards = new List<PublicHandCard>();
        public readonly List<PublicBuilding> Buildings = new List<PublicBuilding>();
        public readonly List<PublicTileStrategy> TileStrategies = new List<PublicTileStrategy>();
        public int FormalRecruitsThisRound;
        public int FormalFortifiesThisRound;
        public readonly List<PublicEnemy> Enemies = new List<PublicEnemy>();
        public PublicAllocation Allocation = new PublicAllocation();
        public PublicRoundSummary LastRound;
        public readonly List<string> PublicLog = new List<string>();
    }

    /// <summary>一次运行的追踪记录（只含动作 / 理由 / 公开数据，machine-readable）。</summary>
    public sealed class LabTraceEntry
    {
        public int Seq;
        public int RoundNumber;
        public string Phase = "";
        public string Profile = "";
        public string CommandKind = "";
        public string CommandKey = "";
        public string CommandLabel = "";
        public string ReasonCode = "";
        public string ReasonText = "";
        public bool Accepted;
        public string RejectReason = "";
        public int CpBefore;
        public int CpAfter;
        public int ActionCount;
        /// <summary>档案自报的考虑过的候选（optimizer 必须输出；其它档案可选）。</summary>
        public readonly List<string> Alternatives = new List<string>();
    }

    /// <summary>纯工具：把公开状态 / 配置转成 JSON-ready 字典（供桥与报告使用）。</summary>
    public static class BattleLabJson
    {
        public static Dictionary<string, object> ConfigToDict(BattleLabConfig c)
        {
            var d = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "encounter", c.Encounter ?? "" },
                { "start_round", c.StartRound },
                { "seed", c.Seed },
                { "mode", c.Mode ?? "" },
                { "profile", c.Profile ?? "" },
            };
            var bs = new List<object>();
            foreach (LabBuildingConfig b in c.Buildings)
            {
                bs.Add(new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "tile", b.Tile },
                    { "cell", Grid9Topology.IdOf(b.Tile) },
                    { "building", b.BuildingId ?? "" },
                    { "star", b.Star },
                });
            }
            d["buildings"] = bs;
            var ar = new List<object>();
            foreach (LabArmyConfig a in c.Army)
            {
                ar.Add(new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "unit", a.UnitId ?? "" },
                    { "star", a.Star },
                    { "count", a.Count },
                });
            }
            d["army"] = ar;
            var st = new List<object>();
            foreach (LabStatusConfig s in c.Statuses)
            {
                st.Add(new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "status", s.StatusId ?? "" },
                    { "stacks", s.Stacks },
                });
            }
            d["statuses"] = st;
            return d;
        }

        public static Dictionary<string, object> StateToDict(PublicState s)
        {
            if (s == null) return new Dictionary<string, object>(StringComparer.Ordinal);
            var d = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "mode", s.Mode },
                { "profile", s.Profile },
                { "encounter_code", s.EncounterCode },
                { "level_id", s.LevelId },
                { "display_name", s.DisplayName },
                { "seed", s.Seed },
                { "start_round", s.StartRound },
                { "round_number", s.RoundNumber },
                { "planning_index", s.PlanningIndex },
                { "enemy_round_index", s.EnemyRoundIndex },
                { "phase", s.Phase },
                { "outcome", s.Outcome },
                { "finished", s.Finished },
                { "reward_pending", s.RewardPending },
                { "defeat_record", s.DefeatRecord },
                { "cp", s.Cp },
                { "cp_start", s.CpStart },
                { "cp_cap", s.CpCap },
                { "cp_cap_bonus", s.CpCapBonus },
                { "army_pop", s.ArmyPop },
                { "army_units", s.ArmyUnits },
                { "live_army_pop", s.LiveArmyPop },
                { "planned_towers", s.PlannedTowers },
                { "hand_count", s.HandCount },
                { "draw_pile", s.DrawPile },
                { "discard_pile", s.DiscardPile },
                { "hand_max", s.HandMax },
                { "opening_draw", s.OpeningDraw },
                { "round_draw", s.RoundDraw },
                { "player_base_hp", s.PlayerBaseHp },
                { "player_base_hp_max", s.PlayerBaseHpMax },
                { "enemy_total_hp", s.EnemyTotalHp },
                { "enemy_total_max_hp", s.EnemyTotalMaxHp },
                { "formal_recruits_this_round", s.FormalRecruitsThisRound },
                { "formal_fortifies_this_round", s.FormalFortifiesThisRound },
            };
            var ts = new List<object>();
            foreach (PublicTileStrategy v in s.TileStrategies)
            {
                ts.Add(new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "tile", v.Tile }, { "strategy_id", v.StrategyId }, { "label", v.Label },
                    { "kind", v.Kind }, { "source_kind", v.SourceKind }, { "source_tile", v.SourceTile },
                    { "instance_id", v.InstanceId }, { "star", v.Star }, { "count", v.Count },
                    { "is_active", v.IsActive }, { "ready", v.Ready }, { "first_per_round", v.FirstPerRound },
                    { "turns_remaining", v.TurnsRemaining }, { "uses_remaining", v.UsesRemaining },
                });
            }
            d["tile_strategies"] = ts;
            var ps = new List<object>();
            foreach (PublicStatus st in s.PlayerStatuses)
                ps.Add(new Dictionary<string, object> { { "status", st.StatusId }, { "stacks", st.Stacks } });
            d["player_statuses"] = ps;

            var hand = new List<object>();
            foreach (PublicHandCard c in s.HandCards)
            {
                var kws = new List<object>();
                foreach (string k in c.Keywords) kws.Add(k);
                hand.Add(new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "token", c.Token }, { "card_id", c.CardId }, { "display_name", c.DisplayName },
                    { "name_key", c.NameKey }, { "desc_key", c.DescKey }, { "resolved_text", c.ResolvedText },
                    { "card_type", c.CardType }, { "lifecycle", c.Lifecycle }, { "rarity", c.Rarity },
                    { "cost_cp", c.CostCp }, { "star", c.Star }, { "free_this_turn", c.FreeThisTurn },
                    { "available", c.Available }, { "reason", c.Reason }, { "code", c.Code },
                    { "units", c.Units }, { "towers", c.Towers }, { "building_id", c.BuildingId },
                    { "target_mode", c.TargetMode }, { "required_tile_strategy", c.RequiredTileStrategy },
                    { "stack_tile", c.StackTile }, { "action_tag", c.ActionTag }, { "keywords", kws },
                    { "enchantment_id", c.EnchantmentId },
                });
            }
            d["hand_cards"] = hand;

            var bl = new List<object>();
            foreach (PublicBuilding b in s.Buildings)
            {
                var links = new List<object>();
                foreach (PublicSupportEffect e in b.SupportLinks)
                {
                    links.Add(new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        { "direction", e.Direction }, { "other_tile", e.OtherTile }, { "other_cell", e.OtherCellId },
                        { "other_def", e.OtherDef }, { "other_star", e.OtherStar },
                        { "strategy_id", e.StrategyId }, { "capability", e.Capability }, { "op", e.Op },
                        { "unit_id", e.UnitId }, { "count", e.Count }, { "status_id", e.StatusId },
                        { "stacks", e.Stacks }, { "layer", e.Layer },
                    });
                }
                bl.Add(new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "tile", b.Tile }, { "cell", b.CellId }, { "col", b.Col }, { "row", b.Row },
                    { "active", b.Active }, { "empty", b.Empty }, { "placeable", b.Placeable },
                    { "building_instance", b.BuildingInstance }, { "building_id", b.BuildingId },
                    { "display_name", b.DisplayName }, { "star", b.Star }, { "stack", b.Stack },
                    { "actions_left", b.ActionsLeft }, { "actions_max", b.ActionsMax },
                    { "support_capable", b.SupportCapable }, { "support_links", links },
                    { "garrison_units", b.GarrisonUnits },
                });
            }
            d["buildings"] = bl;

            var en = new List<object>();
            foreach (PublicEnemy e in s.Enemies)
            {
                var ed = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "index", e.Index }, { "id", e.Id }, { "name_key", e.NameKey }, { "display_name", e.DisplayName },
                    { "hp", e.Hp }, { "max_hp", e.MaxHp }, { "block", e.Block }, { "threat", e.Threat },
                    { "alive", e.Alive },
                };
                if (e.Intent != null)
                {
                    var cats = new List<object>();
                    foreach (string c in e.Intent.Categories) cats.Add(c);
                    var su = new List<object>();
                    foreach (PublicEnemySpawn sp in e.Intent.SpawnUnits)
                        su.Add(new Dictionary<string, object> { { "unit", sp.UnitId }, { "count", sp.Count }, { "star", sp.Star } });
                    var tw = new List<object>();
                    foreach (PublicEnemySpawn sp in e.Intent.SpawnTowers)
                        tw.Add(new Dictionary<string, object> { { "unit", sp.UnitId }, { "count", sp.Count }, { "star", sp.Star } });
                    var sa = new List<object>();
                    foreach (PublicEnemyStatusApply sp in e.Intent.ApplyStatuses)
                        sa.Add(new Dictionary<string, object> { { "status", sp.StatusId }, { "stacks", sp.Stacks }, { "target", sp.Target }, { "scope", sp.Scope } });
                    var ic = new List<object>();
                    foreach (PublicEnemyCardInject sp in e.Intent.InjectCards)
                        ic.Add(new Dictionary<string, object> { { "card", sp.CardId }, { "count", sp.Count } });
                    ed["intent"] = new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        { "intent_id", e.Intent.IntentId }, { "intent_name_key", e.Intent.IntentNameKey },
                        { "resolved_title", e.Intent.ResolvedTitle }, { "type", e.Intent.Type },
                        { "categories", cats }, { "attack_count", e.Intent.AttackCount },
                        { "tower_count", e.Intent.TowerCount }, { "value", e.Intent.Value },
                        { "summary", e.Intent.Summary }, { "spawn_units", su }, { "spawn_towers", tw },
                        { "apply_statuses", sa }, { "inject_cards", ic },
                        { "buff_status", e.Intent.BuffStatus }, { "buff_stacks", e.Intent.BuffStacks },
                        { "buff_scope", e.Intent.BuffScope }, { "debuff_status", e.Intent.DebuffStatus },
                        { "debuff_stacks", e.Intent.DebuffStacks },
                    };
                }
                var est = new List<object>();
                foreach (PublicEnemyStatus st in e.Statuses)
                    est.Add(new Dictionary<string, object> { { "status", st.StatusId }, { "stacks", st.Stacks } });
                ed["statuses"] = est;
                en.Add(ed);
            }
            d["enemies"] = en;

            var al = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "pending", s.Allocation.Pending }, { "pool", s.Allocation.Pool },
                { "allocated", s.Allocation.Allocated }, { "remaining", s.Allocation.Remaining },
                { "can_confirm", s.Allocation.CanConfirm }, { "reason", s.Allocation.Reason },
            };
            var rows = new List<object>();
            foreach (PublicAllocationRow r in s.Allocation.Rows)
            {
                rows.Add(new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "index", r.Index }, { "id", r.Id }, { "display_name", r.DisplayName },
                    { "amount", r.Amount }, { "cap", r.Cap }, { "hp", r.Hp }, { "max_hp", r.MaxHp },
                    { "block", r.Block }, { "alive", r.Alive }, { "effective_amount", r.EffectiveAmount },
                    { "preview_hp", r.PreviewHp }, { "alert_active", r.AlertActive },
                });
            }
            al["rows"] = rows;
            d["allocation"] = al;

            if (s.LastRound != null)
            {
                var lr = s.LastRound;
                var notes = new List<object>();
                foreach (string n in lr.Notes) notes.Add(n);
                d["last_round"] = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "round_number", lr.RoundNumber }, { "outcome", lr.Outcome },
                    { "player_survivors", lr.PlayerSurvivors }, { "enemy_survivors", lr.EnemySurvivors },
                    { "player_base_damage", lr.PlayerBaseDamage }, { "enemy_base_damage", lr.EnemyBaseDamage },
                    { "player_base_damage_applied", lr.PlayerBaseDamageApplied },
                    { "enemy_base_damage_applied", lr.EnemyBaseDamageApplied },
                    { "draw", lr.Draw }, { "berserk_triggered", lr.BerserkTriggered },
                    { "tie_diff_used", lr.TieDiffUsed }, { "seconds", lr.Seconds },
                    { "player_units_lost", lr.PlayerUnitsLost }, { "enemy_units_lost", lr.EnemyUnitsLost },
                    { "player_units_spawned", lr.PlayerUnitsSpawned }, { "enemy_units_spawned", lr.EnemyUnitsSpawned },
                    { "notes", notes },
                };
            }
            var log = new List<object>();
            foreach (string l in s.PublicLog) log.Add(l);
            d["public_log"] = log;
            return d;
        }

        public static Dictionary<string, object> CommandToDict(LabCommand c)
        {
            if (c == null) return new Dictionary<string, object>(StringComparer.Ordinal);
            return new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "kind", c.Kind }, { "key", c.Key() }, { "label", c.Label ?? "" },
                { "card_token", c.CardToken ?? "" },
                { "building_id", c.BuildingId ?? "" }, { "build_outcome", c.BuildOutcome ?? "" },
                { "cell", c.CellId ?? "" },
                { "tile", c.Tile }, { "to_tile", c.ToTile }, { "star", c.Star },
                { "cost_cp", c.CostCp }, { "enemy_index", c.EnemyIndex }, { "amount", c.Amount },
                { "support_after", c.SupportAfter }, { "support_count_after", c.SupportCountAfter },
            };
        }
    }
}
