using System;
using System.Collections.Generic;
using WarIsland.Model.Text;

namespace WarIsland.Model
{
    /// <summary>
    /// BATON_06PD 专项自检（纯 Model，已按 BATON_08 统一卡牌经济迁移）：
    ///   · 5 CP 基础（不跨轮结余）+ 城镇大厅指挥所叠加（建筑牌入手牌打出）；
    ///   · VisibleTextAudit：可见文案 0 残留占位符、0 旧术语（力量/敏捷）；
    ///   · 第一章 10 个敌人被动 + 17 场遭遇接线（由后续分段补齐）。
    /// </summary>
    public static class Baton06pdChecks
    {
        public static CheckReport Run(
            IDictionary<string, object> unitsDict,
            IDictionary<string, object> combatDict,
            IDictionary<string, object> planningDict,
            IDictionary<string, object> statusesDict,
            IDictionary<string, object> enemiesDict,
            IDictionary<string, object> levelsDict,
            IDictionary<string, object> shellDict,
            IDictionary<string, object> layoutDict,
            IDictionary<string, object> runConfigDict,
            IReadOnlyDictionary<string, string> uiTexts)
        {
            var report = new CheckReport();
            var notes = new List<string>();
            var rules = CombatRules.FromDict(combatDict);
            var units = UnitCatalog.FromDict(unitsDict, rules, notes);
            var statuses = StatusCatalog.FromDict(statusesDict, notes);
            var cfg = PlanningConfig.FromDict(planningDict, units, notes);
            var enemies = EnemyCatalog.FromDict(enemiesDict, notes);

            // ① 5 CP 基础（不跨轮结余）
            report.Expect(cfg.CpStart == 5 && cfg.CpPerPlanning == 5 && cfg.CpCap == 5,
                "5CP：基准配置 start/per_planning/cap = 5/5/5",
                $"start={cfg.CpStart} per={cfg.CpPerPlanning} cap={cfg.CpCap}");
            report.Expect(cfg.OpeningDraw == 5 && cfg.RoundDraw == 5,
                "5CP：BATON_08 抽牌 5/5（首轮与后续每轮均抽 5）",
                $"opening={cfg.OpeningDraw} round={cfg.RoundDraw}");

            BoardSession board = BoardSession.Create(cfg, units, shellDict, layoutDict, 2026122801, new List<string>());
            board.BeginPlanning();
            report.Expect(board.Match.PlanningIndex == 1 && board.Match.Cp == 5,
                "5CP：第 1 轮规划开局 5 CP",
                $"pi={board.Match.PlanningIndex} cp={board.Match.Cp}");

            // 建筑牌按卡面费用实扣（兵营 2CP），无首轮折扣 / 无蓝图次数。
            int a2 = Grid9Topology.TileOf("A2");
            CardInstance barCard = board.Match.NewInstance("build_barracks", 1, false, false);
            board.Match.AddToHand(barCard);
            TargetCheck chk = board.CheckTarget(barCard.Token, a2);
            int built = board.PlaceBuild(barCard.Token, a2);
            bool barOk = chk.Ok && chk.CostCp == 2 && built == a2 && board.Match.Cp == 3
                && board.BuildingAt(a2) != null && board.BuildingAt(a2).Star == 1;
            report.Expect(barOk,
                "5CP：兵营建筑牌按卡面 2CP 实扣（5→3），空格新建 1★",
                $"cp={board.Match.Cp} built={built} cost={chk.CostCp}");

            // 城镇大厅叠加：5 基础 + 指挥所 1★(+1 上限 & +1 CP) = 6 CP（基础值不是硬上限）
            BoardSession hallBoard = BoardSession.Create(cfg, units, shellDict, layoutDict, 2026122802, new List<string>());
            hallBoard.BeginPlanning();
            CardInstance hallCard = hallBoard.Match.NewInstance("build_town_hall", 1, false, false);
            hallBoard.Match.AddToHand(hallCard);
            hallBoard.Match.AddCp(10, true);
            int hallBuilt = hallBoard.PlaceBuild(hallCard.Token, a2);
            hallBoard.EndPlanning();
            hallBoard.BeginPlanning();
            bool hallStack = hallBuilt == a2 && hallBoard.Match.Cp == 6 && hallBoard.Match.EffectiveCpCap == 6;
            report.Expect(hallStack,
                "5CP：城镇大厅指挥所叠加在 5 基础之上（5 + 1 = 6 CP / 上限 6）",
                $"built={hallBuilt} cp={hallBoard.Match.Cp} cap={hallBoard.Match.EffectiveCpCap}");

            // ② VisibleTextAudit：可见文案 0 残留占位符 / 0 旧术语
            VisibleTextAuditResult audit = VisibleTextAudit.Run(
                planningDict, enemiesDict, unitsDict, statusesDict, uiTexts);
            var errText = new System.Text.StringBuilder();
            for (int i = 0; i < audit.Errors.Count && i < 6; i++)
            {
                if (i > 0) errText.Append(" | ");
                errText.Append(audit.Errors[i]);
            }
            if (audit.Errors.Count > 6) errText.Append(" | …共 " + audit.Errors.Count + " 条");
            report.Expect(audit.Ok,
                $"VisibleTextAudit：全量可见文案 {audit.Checked} 条，0 未解析占位符，0 旧术语（力量/敏捷）",
                audit.Ok ? "clean" : errText.ToString());
            Console.WriteLine($"[BATON_06PD] VisibleTextAudit checked={audit.Checked} errors={audit.Errors.Count}");

            string slime = audit.StatusSlimeText ?? "";
            bool slimeOk = slime.IndexOf("抽 1", StringComparison.Ordinal) >= 0
                && slime.IndexOf("消耗", StringComparison.Ordinal) >= 0;
            report.Expect(slimeOk,
                "status_slime 文案保留抽 1 张 + 消耗（不丢 Draw 1）",
                "text=" + slime);

            // ③ 第一章 10 个敌人被动 + 17 场遭遇接线
            LevelSet levels = LevelSet.FromDict(levelsDict, units, new List<string>());
            Baton06pdPassiveChecks.Run(report, units, rules, cfg, statuses, enemies, levels,
                levelsDict, shellDict, layoutDict);
            _ = runConfigDict;
            return report;
        }
    }
}
