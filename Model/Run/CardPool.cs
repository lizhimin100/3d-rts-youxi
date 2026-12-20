using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 正式卡池分类与候选资格（CAMP_REFORGE_06B）—— 奖励 / 精英奖励 / 商店 / 事件随机 / 转化 / 发现的唯一判定。
    ///
    /// 口径（POOL.02）：
    ///   · 复用正式数据分类 `card_type`（`CardKind.Build` = 普通建造牌）与既有状态/诅咒/不可打出字段；
    ///   · 禁止在多个模块各写一份 ID 黑名单，也禁止按 id 前缀判断资格；
    ///   · 普通建造牌（`card_type=build`）CAMP_REFORGE_06B 起退出正式获取渠道（定义保留，仅历史兼容与显式测试授予）；
    ///   · 普通训练/防守/策略牌、通用牌等原有合法渠道不被误伤；状态牌 / 诅咒牌仍只走各自的显式来源。
    /// </summary>
    public static class CardPool
    {
        public const string CategoryReward = "reward_pool";
        public const string CategoryInitial = "initial_deck";
        public const string CategoryBuildRetired = "build_retired";
        public const string CategoryStatus = "status";
        public const string CategoryCurse = "curse";
        public const string CategorySpecial = "other_special";
        public const string CategoryInvalid = "invalid";

        /// <summary>普通建造牌（正式分类 card_type=build）：已退出正式获取渠道，仅保留定义与显式测试授予。</summary>
        public static bool IsRetiredBuildCard(CardDef card)
        {
            return card != null && card.Kind == CardKind.Build;
        }

        /// <summary>
        /// 正式非初始牌获取渠道（战斗/精英三选一、商店货架、事件随机卡、转化、发现、额外战斗稀有牌）的唯一候选资格。
        /// 排除：普通建造牌（已退役）、状态牌、诅咒牌、不可打出牌、已进初始牌组（count != 0）的牌。
        /// </summary>
        public static bool IsFormalRewardEligible(CardDef card)
        {
            if (card == null) return false;
            if (!CardKinds.TryParse(card.CardType, out CardKind parsed) || parsed != card.Kind) return false;
            if (IsRetiredBuildCard(card)) return false;
            if (card.Kind != CardKind.Strategy && card.Kind != CardKind.General) return false;
            if (card.StatusCard || card.Curse || card.Unplayable) return false;
            if (card.Count != 0) return false;
            return true;
        }

        /// <summary>按 id 稳定排序的正式奖励候选（RunState.RewardPool 的唯一实现）。</summary>
        public static List<CardDef> RewardCandidates(IEnumerable<CardDef> cards)
        {
            var pool = new List<CardDef>();
            if (cards == null) return pool;
            foreach (CardDef card in cards)
            {
                if (IsFormalRewardEligible(card)) pool.Add(card);
            }
            pool.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            return pool;
        }

        /// <summary>单张卡在正式牌池口径下的分类（盘点报告与校验读它）。</summary>
        public static string CategoryOf(CardDef card)
        {
            if (card == null) return CategorySpecial;
            if (!CardKinds.TryParse(card.CardType, out CardKind parsed) || parsed != card.Kind) return CategoryInvalid;
            if (IsRetiredBuildCard(card)) return CategoryBuildRetired;
            if (card.Curse) return CategoryCurse;
            if (card.StatusCard) return CategoryStatus;
            if (card.Count > 0) return CategoryInitial;
            if (card.Unplayable) return CategorySpecial;
            return CategoryReward;
        }

        /// <summary>
        /// POOL.04 正式牌池审计清单：全部由真实数据运行时读取，统计口径写在各字段注释里。
        /// </summary>
        public static CardPoolCensus Census(PlanningConfig planning, List<string> notes = null)
        {
            var census = new CardPoolCensus();
            if (notes != null)
            {
                for (int i = 0; i < notes.Count; i++)
                {
                    if (!string.IsNullOrEmpty(notes[i])) census.Problems.Add(notes[i]);
                }
            }
            if (planning == null)
            {
                census.Problems.Add("planning 配置为空");
                return census;
            }

            census.JsonCardsTotal = planning.Cards.Count;
            List<string> deck = planning.MakeDeck();
            census.InitialDeckInstances = deck.Count;
            var distinct = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string id in deck) distinct.Add(id);
            census.InitialDeckIds.AddRange(distinct);

            var ids = new List<string>(planning.Cards.Keys);
            ids.Sort(StringComparer.Ordinal);
            foreach (string id in ids)
            {
                CardDef card = planning.Cards[id];
                if (card == null) continue;
                if (string.IsNullOrEmpty(card.Id)) census.Problems.Add($"卡 {id} 缺 id");
                if (string.IsNullOrWhiteSpace(card.DisplayName)) census.Problems.Add($"卡 {id} 缺 display_name");
                if (string.IsNullOrWhiteSpace(card.NameKey)) census.Problems.Add($"卡 {id} 缺 name_key");
                if (string.IsNullOrWhiteSpace(card.DescKey)) census.Problems.Add($"卡 {id} 缺 desc_key");
                if ((int)card.Kind < 0) census.Problems.Add($"卡 {id} 的 card_type 非法：{card.CardType}");
                if (card.Count < 0) census.Problems.Add($"卡 {id} 的 count={card.Count} < 0");
                if (IsRetiredBuildCard(card))
                {
                    if (card.Count > 0)
                        census.Problems.Add($"普通建造牌 {id} 不得进入正式初始牌组（count={card.Count}）");
                    if (!string.IsNullOrEmpty(card.Building) && !planning.Buildings.ContainsKey(card.Building))
                        census.Problems.Add($"普通建造牌 {id} 指向未定义建筑 {card.Building}");
                    census.BuildCardIds.Add(id);
                    if (IsFormalRewardEligible(card)) census.BuildCardsFormallyObtainable += 1;
                    continue;
                }
                switch (CategoryOf(card))
                {
                    case CategoryStatus:
                        census.StatusIds.Add(id);
                        break;
                    case CategoryCurse:
                        census.CurseIds.Add(id);
                        break;
                    case CategoryInitial:
                        break;
                    case CategoryReward:
                        census.RewardIds.Add(id);
                        break;
                    default:
                        census.OtherSpecialIds.Add(id);
                        break;
                }
            }
            // 奖励与商店共用同一份正式候选池（RunState.BuildShop 直接读 RewardPool）；
            // 两个清单分开返回只为报告口径清晰，渠道数量不得相加当作卡牌总数。
            census.ShopIds.AddRange(census.RewardIds);
            return census;
        }
    }

    /// <summary>正式牌池盘点结果（POOL.04；所有计数均由真实数据运行时读取）。</summary>
    public sealed class CardPoolCensus
    {
        /// <summary>JSON 卡牌定义总数（planning.json › cards 条数）。</summary>
        public int JsonCardsTotal;
        /// <summary>正式初始牌组实例数（cards[].count 之和 = MakeDeck().Count）。</summary>
        public int InitialDeckInstances;
        /// <summary>正式初始牌组不同卡种数（distinct card id）。</summary>
        public int InitialDeckDistinct => InitialDeckIds.Count;
        /// <summary>正式初始牌组卡种 id（升序）。</summary>
        public readonly List<string> InitialDeckIds = new List<string>();
        /// <summary>正式奖励候选（CardPool.IsFormalRewardEligible 为真的卡）。</summary>
        public readonly List<string> RewardIds = new List<string>();
        /// <summary>正式商店候选（与奖励候选同一口径/同一份来源；不与奖励数相加）。</summary>
        public readonly List<string> ShopIds = new List<string>();
        /// <summary>普通建造牌定义清单（card_type=build）。</summary>
        public readonly List<string> BuildCardIds = new List<string>();
        /// <summary>普通建造牌仍可通过正式获取渠道流入的数量（要求恒为 0）。</summary>
        public int BuildCardsFormallyObtainable;
        public readonly List<string> StatusIds = new List<string>();
        public readonly List<string> CurseIds = new List<string>();
        public readonly List<string> OtherSpecialIds = new List<string>();
        /// <summary>无效引用 / 重复 ID / 缺失字段 / 异常分类等数据问题。</summary>
        public readonly List<string> Problems = new List<string>();

        public int RewardCandidateCount => RewardIds.Count;
        public int ShopCandidateCount => ShopIds.Count;
        public int BuildCardCount => BuildCardIds.Count;
        public int StatusCardCount => StatusIds.Count;
        public int CurseCardCount => CurseIds.Count;
        public int OtherSpecialCount => OtherSpecialIds.Count;
    }
}
