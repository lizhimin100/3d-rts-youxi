using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 出牌目标模式的**唯一枚举表**（《杀戮尖塔》式双轨拖拽的规则侧）。
    ///
    /// 口径（数据在 Content/data/planning.json 的 cards[].target_mode）：
    ///   · `none_global`          —— 不需要指定格子，全局生效（通用/能力牌）；
    ///   · `strategy_tile`        —— 必须指向己方带 `required_tile_strategy` 的格子
    ///                               （attack 卡找兵营/射场格、defense 卡找哨塔格 —— 2026-12-02 第 8 棒）；
    ///   · `friendly_recruit_tile`—— 旧口径（按 grants 标签），保留枚举只为老数据能报错，新卡不许用；
    ///   · `empty_build_tile`     —— 建造牌落点（2026-12-04 BATON_3）：
    ///                               任意已解锁空格 = 新建；同名同星未满建筑格 = 叠打合星；
    ///   · `any_building_tile`    —— 必须指向己方已有建筑的格子（单体建筑效果）。
    ///
    /// 界面**不许**自己 switch 卡牌 id 决定能不能放到哪一格：一律问 <see cref="BoardSession.CheckTarget"/>。
    /// </summary>
    public static class CardTargetModes
    {
        public const string NoneGlobal = "none_global";
        public const string StrategyTile = "strategy_tile";
        public const string FriendlyRecruitTile = "friendly_recruit_tile";
        public const string EmptyBuildTile = "empty_build_tile";
        public const string AnyBuildingTile = "any_building_tile";

        public static readonly string[] All =
        {
            NoneGlobal,
            StrategyTile,
            FriendlyRecruitTile,
            EmptyBuildTile,
            AnyBuildingTile,
        };

        public static bool IsValid(string mode)
        {
            if (string.IsNullOrEmpty(mode)) return false;
            for (int i = 0; i < All.Length; i++)
            {
                if (string.Equals(All[i], mode, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        /// <summary>这张牌要不要"指着格子拖"（false = 轨道 A，拖出判定线就生效）。</summary>
        public static bool NeedsTile(string mode) =>
            !string.Equals(mode, NoneGlobal, StringComparison.Ordinal);

        public static string List() => string.Join(" / ", All);
    }

    /// <summary>拒绝原因码（界面直接拼成 I18n 的 battle.reason.&lt;reason&gt;，模型不写文案）。</summary>
    public static class TargetReasons
    {
        public const string Ok = "ok";
        public const string NotInHand = "not_in_hand";
        public const string NoCp = "no_cp";
        /// <summary>指向的格子没有「征召训练」标签（空位/农场/敌方格）。</summary>
        public const string NotRecruitTile = "not_recruit_tile";
        /// <summary>指向的格子不提供这张牌需要的地块策略（兵营 ≠ 哨塔 ≠ 射场）。</summary>
        public const string NotStrategyTile = "not_strategy_tile";
        /// <summary>指向的格子不是"已解锁空格"（已有建筑 / 未激活）。</summary>
        public const string NotEmptyTile = "not_empty_tile";
        /// <summary>指向的格子没有可叠打/可施法的建筑。</summary>
        public const string NotBuildingTile = "not_building_tile";
        /// <summary>同名同星建筑已经满星（3★），不再接受叠打升星。</summary>
        public const string MaxStarReached = "max_star";
        /// <summary>
        /// 目标建筑本轮行动已耗尽（CAMP_REFORGE_04）：正式征募 / 工事 / 特色策略都不许再发动。
        /// 被动支援与被动策略不受影响。
        /// </summary>
        public const string NoAction = "no_action";
        /// <summary>这张牌必须指格子，但松手时没有落在任何格子上。</summary>
        public const string NoTarget = "no_target";
        /// <summary>规则允许，但落地时被 Model 拒（棋盘满 / 叠打已满星等兜底）。</summary>
        public const string Blocked = "blocked";
        /// <summary>不可打出的牌（BATON_F 诅咒 / 状态牌）：占手牌但永远打不出去。</summary>
        public const string Unplayable = "unplayable";
    }

    /// <summary>
    /// 面向玩家的**五个拒绝码**（2026-12-05 BATON_4）—— 界面只按这五个码选文案/做 CP 闪红，
    /// 不再把十来个细分 reason 直接甩给玩家。
    ///
    /// 口径：细分 reason 仍然是规则层的真值（`TargetReasons`），这里只做"翻译"：
    ///   · insufficient_cp      —— 行动点不够（顶栏 CP 闪红轻震）；
    ///   · invalid_build_tile   —— 建造牌只能落到空格或同名同星未满建筑上；
    ///   · max_star_reached     —— 该建筑已经满星；
    ///   · invalid_strategy_tile—— 策略牌必须落到对应策略格（兵营/哨塔/射场）；
    ///   · card_unplayable      —— 这张牌当前根本打不出去（不在手牌 / 没有可用格）。
    /// </summary>
    public static class RejectCodes
    {
        public const string Ok = "ok";
        public const string InsufficientCp = "insufficient_cp";
        public const string InvalidBuildTile = "invalid_build_tile";
        public const string MaxStarReached = "max_star_reached";
        public const string InvalidStrategyTile = "invalid_strategy_tile";
        public const string CardUnplayable = "card_unplayable";

        public static readonly string[] All =
        {
            Ok, InsufficientCp, InvalidBuildTile, MaxStarReached, InvalidStrategyTile, CardUnplayable,
        };

        /// <summary>细分 reason + 卡类型 → 面向玩家的拒绝码。规则只有这一份映射。</summary>
        public static string Of(string reason, bool buildCard, bool strategyCard)
        {
            switch (reason ?? "")
            {
                case TargetReasons.Ok:
                    return Ok;
                case TargetReasons.NoCp:
                    return InsufficientCp;
                case TargetReasons.MaxStarReached:
                    return MaxStarReached;
                case TargetReasons.NotStrategyTile:
                case TargetReasons.NotRecruitTile:
                    return InvalidStrategyTile;
                case TargetReasons.NotInHand:
                case TargetReasons.NoTarget:
                case TargetReasons.Unplayable:
                    return CardUnplayable;
                case TargetReasons.NotEmptyTile:
                case TargetReasons.NotBuildingTile:
                case TargetReasons.Blocked:
                    return buildCard ? InvalidBuildTile
                        : (strategyCard ? InvalidStrategyTile : CardUnplayable);
                case TargetReasons.NoAction:
                    // 建筑行动耗尽 = 这张牌此刻真的打不出去；不新增第六个面向玩家码，保持五码契约。
                    return CardUnplayable;
                default:
                    return CardUnplayable;
            }
        }

        /// <summary>i18n key（Content/i18n/ui.csv 的 battle.reject.&lt;code&gt;）。</summary>
        public static string I18nKey(string code) =>
            "battle.reject." + (string.IsNullOrEmpty(code) ? CardUnplayable : code);
    }

    /// <summary>
    /// BATON_08 建造牌三态落点结果（与 <see cref="TargetCheck.BuildOutcome"/> 对应）。
    /// </summary>
    public static class BuildOutcomes
    {
        /// <summary>空格 → 新建 1★ 建筑。</summary>
        public const string Build = "build";
        /// <summary>同名 1★/2★ → 星级相加升星（剩余行动数不变）。</summary>
        public const string Upgrade = "upgrade";
        /// <summary>同名 3★ → 本轮该建筑 +1 行动（可叠加）。</summary>
        public const string ExtraAction = "extra_action";
    }

    /// <summary>
    /// 一次"这张牌能不能打在这一格"的判定结果（纯数据，可序列化给桥）。
    /// `Tile = 0` 表示"不指定格子"（轨道 A 的自动顺位）。
    /// </summary>
    public sealed class TargetCheck
    {
        public bool Ok;
        public string Token = "";
        public string CardId = "";
        public string Kind = "";
        /// <summary>实际生效的目标模式（已按 free_this_turn 走过 when_free 覆盖）。</summary>
        public string Mode = CardTargetModes.NoneGlobal;
        public string Reason = TargetReasons.Ok;
        /// <summary>面向玩家的拒绝码（<see cref="RejectCodes"/>）；ok 时 == "ok"。</summary>
        public string Code = RejectCodes.Ok;
        public int Tile;
        public int CostCp;
        /// <summary>true = 这张牌带特许落子权（本轮免费的高星建造牌）。</summary>
        public bool Privileged;
        /// <summary>建造牌专用：落点已有建筑星级（空格 = 0）。</summary>
        public int TileStar;
        /// <summary>建造牌专用：这张牌自带的 building_star（含实例星级取大）。</summary>
        public int CardStar = 1;
        /// <summary>建造牌专用：打下去之后这一格会变成几星（0 = 不适用）。</summary>
        public int UpgradeToStar;
        /// <summary>建造牌专用：这次升星会顶到 max_star（悬停提示"将升至满星"）。</summary>
        public bool WillMaxStar;
        /// <summary>建造牌专用：这一格已经是满星（BATON_08：3★ 同名格 = 合法的 +1 行动目标）。</summary>
        public bool AtMaxStar;
        /// <summary>BATON_08 建造牌三态：build / upgrade / extra_action（非建造牌或拒绝时为空）。</summary>
        public string BuildOutcome = "";
        /// <summary>建造牌专用：落点建筑当前剩余行动数（空格 = 0）。</summary>
        public int TileActions;
        /// <summary>建造牌专用：打下去之后该格建筑的剩余行动数（build=1 / upgrade=不变 / extra_action=+1）。</summary>
        public int ActionsAfter;

        public string Line() =>
            $"{(Ok ? "OK" : "NO")} {Token}<{Mode}>@{Tile} reason={Reason} code={Code} cost={CostCp}" +
            (Privileged ? " free=1" : "") +
            (!string.IsNullOrEmpty(BuildOutcome) ? $" outcome={BuildOutcome}" : "") +
            (UpgradeToStar > 0 ? $" star={TileStar}+{CardStar}→{UpgradeToStar}" +
                (WillMaxStar ? " max=1" : "") : "") +
            (!string.IsNullOrEmpty(BuildOutcome) ? $" act={TileActions}->{ActionsAfter}" : "");
    }

    /// <summary>一次出牌的结果（成功与否 + 实际落点 + 产出人数 + 原因）。</summary>
    public sealed class PlayResult
    {
        public bool Ok;
        public string Token = "";
        /// <summary>recruit / build / strategy（桥与界面用它决定后续表现）。</summary>
        public string Kind = "";
        public string Mode = CardTargetModes.NoneGlobal;
        public string Reason = TargetReasons.Ok;
        /// <summary>面向玩家的拒绝码（<see cref="RejectCodes"/>）；界面据此选文案 / CP 闪红。</summary>
        public string Code = RejectCodes.Ok;
        /// <summary>建筑落位 / 被叠打的格子；0 = 没落成。</summary>
        public int Tile;
        /// <summary>attack/defense 产出的人数 + 塔座数（其它牌为 0）。</summary>
        public int Produced;
        /// <summary>defense 卡立起来的塔座数（HUD 用来打"立 x 座"）。</summary>
        public int Towers;
        public int CostCp;

        public string Line() =>
            $"{(Ok ? "OK" : "NO")} {Token}<{Mode}>@{Tile} reason={Reason} code={Code} " +
            $"produced={Produced} towers={Towers} cost={CostCp}";
    }
}
