namespace WarIsland.Model
{
    /// <summary>
    /// 外部宿主（长局 RunState / 桥）交给战斗内核的**牌组副本规格**。
    ///
    /// 只有 card_id、是否已锻造与**附魔快照**：战斗内核拿它生成自己的 CardInstance，
    /// 塞入的临时牌（黏液）与废除效果都只活在这份副本里，绝不回写持久牌组。
    ///
    /// 附魔为什么带数值：战斗层不许回头查第二份表（Model 分层 + 快照口径），
    /// 所以 RunState 在拉平牌组时把 enchantments.json 的取值一并抄进来；
    /// 卡实例上的 `Enchant*` 字段就是这份快照。
    /// </summary>
    public sealed class DeckCardSpec
    {
        public string CardId = "";
        public bool Upgraded;

        public string EnchantmentId = "";
        public string EnchantEffect = "";
        public int EnchantValue;
        public int EnchantMin;
        public int EnchantMax = 2;
        public string EnchantNameKey = "";
        public string EnchantDescKey = "";
        public string EnchantIcon = "";
    }
}
