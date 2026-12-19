using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 卡牌稀有度（`planning.json › cards[].rarity`，2026-12-06 BATON_12）。
    /// 只影响奖励池权重与卡面角标，**不参与任何战斗数值**。
    /// </summary>
    public static class CardRarities
    {
        public const string Common = "common";
        public const string Uncommon = "uncommon";
        public const string Rare = "rare";

        public static readonly string[] All = { Common, Uncommon, Rare };

        public static bool IsValid(string v)
        {
            return v == Common || v == Uncommon || v == Rare;
        }

        /// <summary>越界一律按 common（旧数据没有 rarity 字段）。</summary>
        public static string Normalize(string v)
        {
            return IsValid(v) ? v : Common;
        }

        public static string Label(string v)
        {
            switch (Normalize(v))
            {
                case Uncommon: return "罕见";
                case Rare: return "稀有";
                default: return "普通";
            }
        }
    }

    /// <summary>
    /// 卡牌原子效果（BATON_12 唯一词表）。
    ///
    /// 设计口径：**通用牌不再需要为每张牌写一段代码**。所有单轮/常驻效果都是这几个原子操作的组合：
    ///   · self_status      —— 给玩家本体挂一条 status_effects.json 的状态（力量/铁壁/重振…）；
    ///   · enemy_status     —— 给全部存活敌人本体挂一条状态（震慑 → 虚弱）；
    ///   · lose_hp          —— 玩家基地失去 X 点生命（奉献）；
    ///   · gain_cp          —— 立刻回 X 点 CP（奉献）；
    ///   · draw_cards       —— 立刻抽 X 张（号角长鸣 / 黏液）；
    ///   · permanent_militia—— 常驻：之后每次训练额外产 X 名民兵（全面动员）；
    ///   · train_count_mult —— 常驻：训练人数倍率（战鼓）。
    ///
    /// 数值全部在 JSON 里；新增一张通用牌 = 加一行数据，不改 C#。
    /// </summary>
    public static class CardEffectOps
    {
        public const string SelfStatus = "self_status";
        public const string EnemyStatus = "enemy_status";
        public const string LoseHp = "lose_hp";
        public const string GainCp = "gain_cp";
        public const string DrawCards = "draw_cards";
        public const string PermanentMilitia = "permanent_militia";
        public const string TrainCountMult = "train_count_mult";

        public static readonly string[] All =
        {
            SelfStatus, EnemyStatus, LoseHp, GainCp, DrawCards, PermanentMilitia, TrainCountMult,
        };

        public static bool IsValid(string op)
        {
            for (int i = 0; i < All.Length; i++)
                if (string.Equals(All[i], op, StringComparison.Ordinal)) return true;
            return false;
        }
    }

    /// <summary>一条卡牌原子效果（`cards[].ops[]` / `cards[].upgrade.ops[]` 的一行）。</summary>
    public sealed class CardEffectOp
    {
        public string Op = "";
        /// <summary>self_status / enemy_status 的状态 id。</summary>
        public string StatusId = "";
        /// <summary>层数（状态类）或数值（回血/回 CP/抽牌/民兵数）。</summary>
        public double Value;
        public int Stacks = 1;
        /// <summary>enemy_status 的目标：只支持 enemy_army（全部存活本体）。</summary>
        public string Target = "enemy_army";

        /// <summary>数值型 op 的取值：写了 value 就用 value，否则退回 stacks（状态类）。</summary>
        public int StacksOrValue => Value > 0.0
            ? (int)Math.Round(Value, MidpointRounding.AwayFromZero)
            : Math.Max(Stacks, 0);

        public bool IsValid(out string error)
        {
            error = "";
            if (!CardEffectOps.IsValid(Op)) { error = $"op={Op} 非法"; return false; }
            switch (Op)
            {
                case CardEffectOps.SelfStatus:
                case CardEffectOps.EnemyStatus:
                    if (string.IsNullOrEmpty(StatusId)) { error = $"{Op} 缺 status_id"; return false; }
                    if (Stacks < 1) { error = $"{Op} 的 stacks 必须 ≥ 1"; return false; }
                    if (Op == CardEffectOps.EnemyStatus && Target != "enemy_army")
                    {
                        error = $"enemy_status 的 target={Target} 非法（只支持 enemy_army）";
                        return false;
                    }
                    break;
                case CardEffectOps.LoseHp:
                case CardEffectOps.GainCp:
                case CardEffectOps.DrawCards:
                case CardEffectOps.PermanentMilitia:
                    if (Value <= 0.0) { error = $"{Op} 的 value 必须 > 0"; return false; }
                    break;
                case CardEffectOps.TrainCountMult:
                    if (Value < 1.0 || Value > 3.0) { error = $"{Op} 的 value 越界（1.0..3.0）"; return false; }
                    break;
            }
            return true;
        }
    }

    /// <summary>
    /// 锻造升级（`cards[].upgrade`，BATON_12 只录数据，第 13 棒营火锻造消费）。
    ///
    /// 口径：**只覆盖写了的字段**；没写的沿用基础卡。
    ///   · cost_cp ≥ 0 才覆盖（城镇大厅 + 是 1 CP）；
    ///   · spawn_entries 非空才覆盖（训练 3→5、防守 2→3…）；
    ///   · ops 非空**整体替换**基础 ops（铁壁 2→3、战吼 1→2）；
    ///   · building_star ≥ 1 才覆盖（兵营/农场/哨塔 + 变成 2★ 建造牌）；
    ///   · abolish 非空才覆盖（坚毅 + 从随机废除变指定废除）。
    /// </summary>
    public sealed class CardUpgradeDef
    {
        public bool Present;
        public string NameKey = "";
        public string DescKey = "";
        public int CostCp = -1;
        public int BuildingStar = -1;
        public string Abolish = "";
        public string Rarity = "";
        public readonly List<SpawnEntry> SpawnEntries = new List<SpawnEntry>();
        public readonly List<CardEffectOp> Ops = new List<CardEffectOp>();
        /// <summary>
        /// CAMP_REFORGE_05A：锻造 `+` 的生产命令覆盖（`upgrade.production`）。
        /// null / 不 Present = 沿用基础卡的 `production`；写了就整份替换（口径与 spawn_entries 一致）。
        /// </summary>
        public CardProductionDef Production;
    }
}
