using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 出牌目标模式的**唯一枚举表**（《杀戮尖塔》式双轨拖拽的规则侧）。
    ///
    /// 口径（数据在 Content/data/planning.json 的 cards[].target_mode）：
    ///   · `none_global`          —— 不需要指定格子，全局/自动顺位生效（普通建造牌、加 CP、全局破规策略）；
    ///   · `friendly_recruit_tile`—— 必须指向己方带「征召训练」标签的格子（征召牌只在兵营格产兵）；
    ///   · `empty_build_tile`     —— 必须指向任意已解锁空格（三合一返还的高星牌，特许落子权）；
    ///   · `any_building_tile`    —— 必须指向己方已有建筑的格子（叠打升星 / 单体建筑策略）。
    ///
    /// 界面**不许**自己 switch 卡牌 id 决定能不能放到哪一格：一律问 <see cref="BoardSession.CheckTarget"/>。
    /// </summary>
    public static class CardTargetModes
    {
        public const string NoneGlobal = "none_global";
        public const string FriendlyRecruitTile = "friendly_recruit_tile";
        public const string EmptyBuildTile = "empty_build_tile";
        public const string AnyBuildingTile = "any_building_tile";

        public static readonly string[] All =
        {
            NoneGlobal,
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
        /// <summary>指向的格子不是"已解锁空格"（已有建筑 / 未激活）。</summary>
        public const string NotEmptyTile = "not_empty_tile";
        /// <summary>指向的格子没有可叠打/可施法的建筑。</summary>
        public const string NotBuildingTile = "not_building_tile";
        /// <summary>这张牌必须指格子，但松手时没有落在任何格子上。</summary>
        public const string NoTarget = "no_target";
        /// <summary>规则允许，但落地时被 Model 拒（棋盘满 / 叠打已满星等兜底）。</summary>
        public const string Blocked = "blocked";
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
        public int Tile;
        public int CostCp;
        /// <summary>true = 这张牌带特许落子权（本轮免费的高星建造牌）。</summary>
        public bool Privileged;

        public string Line() =>
            $"{(Ok ? "OK" : "NO")} {Token}<{Mode}>@{Tile} reason={Reason} cost={CostCp}" +
            (Privileged ? " free=1" : "");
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
        /// <summary>建筑落位 / 被叠打的格子；0 = 没落成。</summary>
        public int Tile;
        /// <summary>征召产出的人数（其它牌为 0）。</summary>
        public int Produced;
        public int CostCp;

        public string Line() =>
            $"{(Ok ? "OK" : "NO")} {Token}<{Mode}>@{Tile} reason={Reason} produced={Produced} cost={CostCp}";    }
}
