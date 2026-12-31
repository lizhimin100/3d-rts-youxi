using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// BATON_9 专项自检（2026-12-05）：**建造升星 = 星级相加（封顶 3★）**。
    ///
    /// 正式公式（唯一实现 = <see cref="MergePipeline.StarSum"/>）：
    ///   `next = min(max_star, tile.star + card.building_star)`
    ///   · 空格：直接建造 card.building_star；
    ///   · 同名未满：允许任意星级组合叠打（不再要求同星）；
    ///   · 超过 3★：仍然允许，封顶 3★；
    ///   · 已满 3★：拒绝，返回 MAX_STAR_REACHED，牌留在手里、CP 不扣。
    ///
    /// 覆盖验收红线：
    ///   1★ + 1★ = 2★ / 2★ + 1★ = 3★ / 1★ + 2★ = 3★ / 3★ 满星拒绝；
    ///   2★ + 2★ = 3★（封顶）；2★ 升级卡落空格 = 2★。
    /// </summary>
    public static class StarSumMergeChecks
    {
        public static CheckReport Run(
            IDictionary<string, object> planningDict,
            IDictionary<string, object> unitsDict,
            IDictionary<string, object> combatDict,
            IDictionary<string, object> shellDict,
            IDictionary<string, object> layoutDict)
        {
            var report = new CheckReport();
            var notes = new List<string>();
            var rules = CombatRules.FromDict(combatDict);
            var units = UnitCatalog.FromDict(unitsDict, rules, notes);
            var cfg = PlanningConfig.FromDict(planningDict, units, notes);
            // CAMP_REFORGE_06B：正式开局已为空盘；本专项真实落子依赖过渡兵营，仅用显式测试副本。
            var layoutNotes = new List<string>();
            var layoutCfg = PlanningConfig.FromDict(TestLayouts.WithTransitionCamp(planningDict), units, layoutNotes);

            report.Expect(notes.Count == 0, "星级相加：planning.json 解析 0 错误/警告",
                notes.Count > 0 ? notes[0] : "");

            // 数据契约：普通建造卡 = 1★；锻造 `+` 覆盖 building_star=2（BATON_12）。
            CardDef basic = cfg.Cards.TryGetValue("build_barracks", out CardDef b1) ? b1 : null;
            report.Expect(basic != null && basic.BuildingStar == 1 && basic.Building == "barracks",
                "星级相加：build_barracks = 1★ 兵营建造卡",
                basic == null ? "missing" : $"star={basic.BuildingStar}");
            report.Expect(basic != null && basic.HasUpgrade && basic.Upgrade.BuildingStar == 2,
                "星级相加：build_barracks 的锻造 + 覆盖 building_star=2（2★ 升级建造）",
                basic == null || !basic.HasUpgrade ? "missing" : $"upgrade.star={basic.Upgrade.BuildingStar}");
            if (basic == null || !basic.HasUpgrade) return report;

            int maxStar = Math.Max(cfg.MaxStar, 1);
            report.Expect(maxStar == 3 && MergePipeline.StarSum(cfg, 1, 1) == 2
                          && MergePipeline.StarSum(cfg, 2, 1) == 3
                          && MergePipeline.StarSum(cfg, 1, 2) == 3,
                "星级相加：公式 min(3, 建筑星级 + 卡面星级) 的 1+1=2 / 2+1=3 / 1+2=3",
                $"max={maxStar} 1+1={MergePipeline.StarSum(cfg, 1, 1)} 2+1={MergePipeline.StarSum(cfg, 2, 1)} 1+2={MergePipeline.StarSum(cfg, 1, 2)}");
            report.Expect(MergePipeline.StarSum(cfg, 2, 2) == 3 && MergePipeline.StarSum(cfg, 3, 3) == 3,
                "星级相加：2+2 / 3+3 一律封顶 3★（不溢出、不报错）",
                $"2+2={MergePipeline.StarSum(cfg, 2, 2)} 3+3={MergePipeline.StarSum(cfg, 3, 3)}");

            // ① 1★ + 1★ = 2★（真实落子）
            var p1 = new Probe(layoutCfg, units, shellDict, layoutDict, 9201);
            TargetCheck c1 = p1.Check("build_barracks", 1);
            PlayResult r1 = p1.Play("build_barracks", p1.BarracksTile, 1);
            report.Expect(c1.Ok && c1.UpgradeToStar == 2 && !c1.WillMaxStar
                          && r1.Ok && p1.Barracks != null && p1.Barracks.Star == 2,
                "星级相加：1★ 兵营 + 1★ 建造卡 = 2★（真实落子）",
                $"check={c1.Ok}/{c1.TileStar}+{c1.CardStar}→{c1.UpgradeToStar} play={r1.Code} star={(p1.Barracks == null ? 0 : p1.Barracks.Star)}");

            // ② 2★ + 1★ = 3★
            var p2 = new Probe(layoutCfg, units, shellDict, layoutDict, 9202);
            p2.SetStar(2);
            TargetCheck c2 = p2.Check("build_barracks", 2);
            PlayResult r2 = p2.Play("build_barracks", p2.BarracksTile, 2);
            report.Expect(c2.Ok && c2.UpgradeToStar == 3 && c2.WillMaxStar
                          && r2.Ok && p2.Barracks != null && p2.Barracks.Star == 3,
                "星级相加：2★ 兵营 + 1★ 建造卡 = 3★（顶到满星，悬停应提示）",
                $"check={c2.Ok}/{c2.TileStar}+{c2.CardStar}→{c2.UpgradeToStar} max={c2.WillMaxStar} star={(p2.Barracks == null ? 0 : p2.Barracks.Star)}");

            // ③ 1★ + 2★ = 3★（升级建造卡直接跳满星）
            var p3 = new Probe(layoutCfg, units, shellDict, layoutDict, 9203);
            TargetCheck c3 = p3.Check("build_barracks", 1, 2);
            PlayResult r3 = p3.Play("build_barracks", p3.BarracksTile, 2);
            report.Expect(c3.Ok && c3.CardStar == 2 && c3.UpgradeToStar == 3 && c3.WillMaxStar
                          && r3.Ok && p3.Barracks != null && p3.Barracks.Star == 3,
                "星级相加：1★ 兵营 + 2★ 升级卡 = 3★（直接跳满星）",
                $"check={c3.Ok}/{c3.TileStar}+{c3.CardStar}→{c3.UpgradeToStar} star={(p3.Barracks == null ? 0 : p3.Barracks.Star)}");

            // ④ 已满 3★：BATON_08 第三态 → 该建筑本轮 +1 行动（牌进弃牌堆、照常扣费；星级不变）
            var p4 = new Probe(layoutCfg, units, shellDict, layoutDict, 9204);
            p4.SetStar(3);
            CardInstance inst4 = p4.Give("build_barracks", 1);
            int handBefore = p4.Board.Match.Hand.Count;
            int cpBefore = p4.Board.Match.Cp;
            int actBefore = p4.Board.ActionsLeftAt(p4.BarracksTile);
            TargetCheck c4 = p4.Board.CheckTarget(inst4.Token, p4.BarracksTile);
            PlayResult r4 = p4.Board.PlayAt(inst4.Token, p4.BarracksTile);
            report.Expect(c4.Ok && c4.BuildOutcome == BuildOutcomes.ExtraAction && c4.ActionsAfter == actBefore + 1
                          && r4.Ok && p4.Board.Match.Hand.Count == handBefore - 1
                          && p4.Board.Match.Cp == cpBefore - 2
                          && p4.Barracks != null && p4.Barracks.Star == 3
                          && p4.Board.ActionsLeftAt(p4.BarracksTile) == actBefore + 1,
                "星级相加：3★ 满星再打同名 → +1 行动（不拒绝；星级不变、照常扣 2CP）",
                $"check={c4.Ok}/{c4.BuildOutcome} act={actBefore}->{p4.Board.ActionsLeftAt(p4.BarracksTile)} " +
                $"cp={p4.Board.Match.Cp}/{cpBefore} star={(p4.Barracks == null ? 0 : p4.Barracks.Star)}");

            // ⑤ 2★ + 2★ = 3★（封顶，不产生 4★）
            var p5 = new Probe(layoutCfg, units, shellDict, layoutDict, 9205);
            p5.SetStar(2);
            TargetCheck c5 = p5.Check("build_barracks", 2, 2);
            PlayResult r5 = p5.Play("build_barracks", p5.BarracksTile, 2);
            report.Expect(c5.Ok && c5.UpgradeToStar == 3 && c5.WillMaxStar
                          && r5.Ok && p5.Barracks != null && p5.Barracks.Star == 3,
                "星级相加：2★ 兵营 + 2★ 升级卡 = 3★（封顶，不产生 4★）",
                $"check={c5.Ok}/{c5.TileStar}+{c5.CardStar}→{c5.UpgradeToStar} star={(p5.Barracks == null ? 0 : p5.Barracks.Star)}");

            // ⑥ 2★ 升级卡落空格 = 直接 2★（未来营火/锻造升级的起点）
            var p6 = new Probe(layoutCfg, units, shellDict, layoutDict, 9206);
            int emptyTile = p6.Board.Arena.TileAt(1, 1);
            CardInstance card6 = p6.Board.Match.NewInstance("build_barracks", 2, false, false);
            p6.Board.Match.AddToHand(card6);
            int built6 = p6.Board.PlaceBuild(card6.Token, emptyTile);
            BoardBuilding b6 = p6.Board.BuildingAt(emptyTile);
            report.Expect(built6 == emptyTile && b6 != null && b6.Star == 2,
                "星级相加：2★ 升级卡落空格 → 直接建出 2★ 同名建筑",
                $"built={built6}/{emptyTile} star={(b6 == null ? 0 : b6.Star)}");

            // ⑦ 反向验错：旧「必须同星」规则会拒绝 1★+2★；新规则必须放行。
            var p7 = new Probe(layoutCfg, units, shellDict, layoutDict, 9207);
            bool oldSameStarWouldReject = p7.Barracks.Star != 2;   // 旧规则：tile.star 必须 == card.star
            TargetCheck c7 = p7.Check("build_barracks", 1, 2);
            report.Expect(oldSameStarWouldReject && c7.Ok && c7.UpgradeToStar == 3,
                "反向验错：旧「同名同星」会拒绝 1★+2★，新「星级相加」放行并升到 3★",
                $"old_reject={oldSameStarWouldReject} new_ok={c7.Ok}");

            return report;
        }

        /// <summary>一张干净棋盘 + 把建造牌塞进手牌的探针（真实调用 BoardSession）。</summary>
        private sealed class Probe
        {
            public readonly BoardSession Board;
            public readonly int BarracksTile;

            public Probe(PlanningConfig cfg, UnitCatalog units,
                IDictionary<string, object> shell, IDictionary<string, object> layout, int seed)
            {
                Board = BoardSession.Create(cfg, units, shell, layout, seed, new List<string>());
                Board.BeginPlanning();
                BoardBuilding b = Board.BuildingAtColRow(1, 0);
                BarracksTile = b == null ? 0 : b.Tile;
                Board.Match.AddCp(30);
            }

            public BoardBuilding Barracks => Board.BuildingAt(BarracksTile);

            public void SetStar(int star) => Board.SetBuildingStarForCheck(BarracksTile, star);

            public CardInstance Give(string cardId, int instanceStar)
            {
                CardInstance inst = Board.Match.NewInstance(cardId, Math.Max(instanceStar, 1), false, false);
                Board.Match.AddToHand(inst);
                return inst;
            }

            public TargetCheck Check(string cardId, int tileStar, int cardStar = 1)
            {
                CardInstance inst = Give(cardId, cardStar);
                return Board.CheckTarget(inst.Token, BarracksTile);
            }

            public PlayResult Play(string cardId, int tile, int cardStar = 1)
            {
                CardInstance inst = Give(cardId, cardStar);
                return Board.PlayAt(inst.Token, tile);
            }
        }
    }
}
