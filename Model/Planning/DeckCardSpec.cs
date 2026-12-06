namespace WarIsland.Model
{
    /// <summary>
    /// 外部宿主（长局 RunState / 桥）交给战斗内核的**牌组副本规格**。
    ///
    /// 只有 card_id 与是否已锻造：战斗内核拿它生成自己的 CardInstance，
    /// 塞入的临时牌（黏液）与废除效果都只活在这份副本里，绝不回写持久牌组。
    /// </summary>
    public sealed class DeckCardSpec
    {
        public string CardId = "";
        public bool Upgraded;
    }
}
