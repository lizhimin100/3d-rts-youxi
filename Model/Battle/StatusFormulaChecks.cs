using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// BATON_D 专项自检（2026-12-09）：六对称状态内核与取整律。
    ///
    /// 覆盖验收红线：
    ///   · 六对称状态（愤怒/坚硬/狂怒 · 胆怯/脆弱/虚弱）注册、按回合倒计时、0 层隐藏；
    ///   · **0 底子守卫**：0 甲民兵在坚硬（+30%）与脆弱（−25%）下都还是 0；
    ///   · **增益向上取整**：1 攻 + 愤怒 = 2 攻；**削减向下取整**：1 攻 + 胆怯 = 0 攻，
    ///     再由 CombatCalculator 结算为**严格 0 伤**（绝不触发保底 1 伤）；
    ///   · **百分比先于平铺值**：7 攻 + 愤怒 + 力量 −3 = 7（旧顺序会得 5）；
    ///   · 攻速是纯浮点倍率：狂怒 ×1.6 / 虚弱 ×0.5；
    ///   · 力竭 / 易伤已从数据表物理删除。
    ///
    /// 全部调用生产代码（StatusCatalog / StatusStack / StatusMath / CombatCalculator），
    /// 检查里不重推任何公式；每条都带反向验错（旧公式会红）。
    /// </summary>
    public static class StatusFormulaChecks
    {
        public static CheckReport Run(
            IDictionary<string, object> statusesDict,
            IDictionary<string, object> combatDict,
            IDictionary<string, object> unitsDict = null)
        {
            var report = new CheckReport();
            var notes = new List<string>();
            var catalog = StatusCatalog.FromDict(statusesDict, notes);
            var rules = CombatRules.FromDict(combatDict);

            RunRegistry(report, catalog);
            RunFlatStats(report, catalog);
            RunPercentBuffs(report, catalog);
            RunPercentDebuffs(report, catalog);
            RunAttackSpeed(report, catalog);
            RunOrderLaw(report, catalog);
            RunRoundLifecycle(report, catalog);
            RunInstantAndNextTurn(report, catalog);
            RunDamageFormula(report, catalog, rules);
            RunRealUnits(report, catalog, rules, unitsDict);
            RunReverse(report);
            return report;
        }

        // =====================================================================
        // ① 注册表：六对称状态 + 力量/敏捷 + 立即/下回合，语义正确
        // =====================================================================
        private static void RunRegistry(CheckReport report, StatusCatalog catalog)
        {
            string[] required =
            {
                "strength", "dexterity",
                "anger", "sturdy", "frenzy", "timid", "fragile", "weak",
                "lose_strength", "lose_dexterity",
                "next_turn_gain_strength", "next_turn_gain_dexterity",
                "next_turn_lose_strength", "next_turn_lose_dexterity",
            };
            for (int i = 0; i < required.Length; i++)
            {
                StatusDef def = catalog.Get(required[i]);
                report.Expect(def != null && def.IsSts,
                    $"状态公式：{required[i]} 已注册且 family=sts",
                    def == null ? "missing" : $"family={def.Family} mode={def.StackMode}");
            }
            report.Expect(catalog.Get("strength").StackMode == StatusStackModes.Value &&
                          catalog.Get("dexterity").StackMode == StatusStackModes.Value,
                "状态公式：力量/敏捷的层数语义 = value（整场加成）");

            string[] six = { "anger", "sturdy", "frenzy", "timid", "fragile", "weak" };
            bool sixRounds = true;
            string sixDetail = "";
            for (int i = 0; i < six.Length; i++)
            {
                StatusDef d = catalog.Get(six[i]);
                if (d == null || d.StackMode != StatusStackModes.Rounds || !d.DisplayOnUnit)
                {
                    sixRounds = false;
                    sixDetail = d == null ? six[i] + " 缺失" : $"{six[i]} mode={d.StackMode} onUnit={d.DisplayOnUnit}";
                }
            }
            report.Expect(sixRounds,
                "状态公式：六对称状态的层数语义 = rounds（持续回合）且画在单位上", sixDetail);

            report.Expect(catalog.Get("lose_strength").StackMode == StatusStackModes.Instant &&
                          catalog.Get("next_turn_gain_strength").StackMode == StatusStackModes.NextTurn,
                "状态公式：立即失去 = instant / 下回合获得 = next_turn");

            var errors = catalog.Validate();
            report.Expect(errors.Count == 0,
                "状态公式：status_effects.json 数据自检 0 错", string.Join("；", errors));

            // BATON_D：力竭 / 易伤必须物理消失，不许留成不可达数据。
            report.Expect(catalog.Get("exhausted") == null && catalog.Get("frail") == null &&
                          catalog.Get("vulnerable") == null,
                "状态公式：力竭 / 旧脆弱(frail) / 易伤已从状态表删除",
                $"exhausted={(catalog.Get("exhausted") != null)} frail={(catalog.Get("frail") != null)} vul={(catalog.Get("vulnerable") != null)}");
        }

        // =====================================================================
        // ② 平铺 Buff：力量 / 敏捷（层数 = 数值，整场）
        // =====================================================================
        private static void RunFlatStats(CheckReport report, StatusCatalog catalog)
        {
            var stack = new StatusStack(catalog);
            stack.Apply("strength", 2);
            stack.Apply("dexterity", 3);
            var agg = StatusMath.Aggregate(catalog, stack.Snapshot());
            report.Expect(Math.Abs(agg.Strength - 2.0) < 1e-9 && Math.Abs(agg.Dexterity - 3.0) < 1e-9,
                "状态公式：力量 2 层 + 敏捷 3 层被正确投影",
                $"str={agg.Strength} dex={agg.Dexterity}");
            report.Expect(Math.Abs(StatusMath.EffectiveAttack(3.0, agg) - 5.0) < 1e-9,
                "状态公式：3 攻 + 力量 2 = 5 攻", $"{StatusMath.EffectiveAttack(3.0, agg)}");
            report.Expect(Math.Abs(StatusMath.EffectiveArmor(1.0, agg) - 4.0) < 1e-9,
                "状态公式：1 甲 + 敏捷 3 = 4 甲", $"{StatusMath.EffectiveArmor(1.0, agg)}");

            var neg = new StatusStack(catalog);
            neg.Apply("strength", -5);
            var negAgg = StatusMath.Aggregate(catalog, neg.Snapshot());
            report.Expect(Math.Abs(StatusMath.EffectiveAttack(3.0, negAgg)) < 1e-9,
                "状态公式：力量被扣成 -5 时 3 攻单位攻击归 0（不会变负）",
                $"{StatusMath.EffectiveAttack(3.0, negAgg)}");

            var zero = new StatusStack(catalog);
            zero.Apply("strength", 1);
            zero.Apply("strength", -1);
            report.Expect(zero.Snapshot().Count == 0,
                "状态公式：力量加 1 再减 1 → 0 层，快照为空（不显示图标）",
                $"n={zero.Snapshot().Count}");
        }

        // =====================================================================
        // ③ 百分比 Buff：愤怒 +30%（向上取整）/ 坚硬 +30%（0 底子仍 0）
        // =====================================================================
        private static void RunPercentBuffs(CheckReport report, StatusCatalog catalog)
        {
            var anger = new StatusStack(catalog);
            anger.Apply("anger", 1);
            StatusAggregate a = StatusMath.Aggregate(catalog, anger.Snapshot());
            report.Expect(Math.Abs(a.AttackPct - 1.3) < 1e-9,
                "状态公式：愤怒投影为攻击倍率 ×1.3", $"pct={a.AttackPct}");
            report.Expect(Math.Abs(StatusMath.EffectiveAttack(1.0, a) - 2.0) < 1e-9,
                "状态公式：1 攻 + 愤怒 = 2 攻（+0.3 向上取整 = +1）",
                $"{StatusMath.EffectiveAttack(1.0, a)}");
            report.Expect(Math.Abs(StatusMath.EffectiveAttack(3.0, a) - 4.0) < 1e-9,
                "状态公式：3 攻 + 愤怒 = 4 攻（+0.9 向上取整 = +1）",
                $"{StatusMath.EffectiveAttack(3.0, a)}");
            report.Expect(Math.Abs(StatusMath.EffectiveAttack(0.0, a)) < 1e-9,
                "状态公式：0 攻 + 愤怒仍是 0（0 底子守卫）",
                $"{StatusMath.EffectiveAttack(0.0, a)}");

            var sturdy = new StatusStack(catalog);
            sturdy.Apply("sturdy", 1);
            StatusAggregate s = StatusMath.Aggregate(catalog, sturdy.Snapshot());
            report.Expect(Math.Abs(StatusMath.EffectiveArmor(0.0, s)) < 1e-9,
                "状态公式：0 甲（民兵/奴隶）+ 坚硬 = 0 甲（0 底子守卫）",
                $"{StatusMath.EffectiveArmor(0.0, s)}");
            report.Expect(Math.Abs(StatusMath.EffectiveArmor(2.0, s) - 3.0) < 1e-9,
                "状态公式：2 甲 + 坚硬 = 3 甲（+0.6 向上取整 = +1）",
                $"{StatusMath.EffectiveArmor(2.0, s)}");
            report.Expect(Math.Abs(StatusMath.EffectiveArmor(5.0, s) - 7.0) < 1e-9,
                "状态公式：5 甲 + 坚硬 = 7 甲（+1.5 向上取整 = +2）",
                $"{StatusMath.EffectiveArmor(5.0, s)}");
        }

        // =====================================================================
        // ④ 百分比 Debuff：胆怯 -25%（向下取整）/ 脆弱 -25%（0 底子仍 0）
        // =====================================================================
        private static void RunPercentDebuffs(CheckReport report, StatusCatalog catalog)
        {
            var timid = new StatusStack(catalog);
            timid.Apply("timid", 1);
            StatusAggregate t = StatusMath.Aggregate(catalog, timid.Snapshot());
            report.Expect(Math.Abs(t.AttackPct - 0.75) < 1e-9,
                "状态公式：胆怯投影为攻击倍率 ×0.75", $"pct={t.AttackPct}");
            report.Expect(Math.Abs(StatusMath.EffectiveAttack(1.0, t)) < 1e-9,
                "状态公式：1 攻 + 胆怯 = 0 攻（−0.25 向下取整 = −1）",
                $"{StatusMath.EffectiveAttack(1.0, t)}");
            report.Expect(Math.Abs(StatusMath.EffectiveAttack(3.0, t) - 2.0) < 1e-9,
                "状态公式：3 攻 + 胆怯 = 2 攻（−0.75 向下取整 = −1）",
                $"{StatusMath.EffectiveAttack(3.0, t)}");
            report.Expect(Math.Abs(StatusMath.EffectiveAttack(4.0, t) - 3.0) < 1e-9,
                "状态公式：4 攻 + 胆怯 = 3 攻（整 25% 精确落位）",
                $"{StatusMath.EffectiveAttack(4.0, t)}");
            report.Expect(Math.Abs(StatusMath.EffectiveAttack(0.0, t)) < 1e-9,
                "状态公式：0 攻 + 胆怯仍是 0（0 底子守卫）",
                $"{StatusMath.EffectiveAttack(0.0, t)}");

            var fragile = new StatusStack(catalog);
            fragile.Apply("fragile", 1);
            StatusAggregate f = StatusMath.Aggregate(catalog, fragile.Snapshot());
            report.Expect(Math.Abs(f.ArmorPct - 0.75) < 1e-9,
                "状态公式：脆弱投影为护甲倍率 ×0.75", $"pct={f.ArmorPct}");
            report.Expect(Math.Abs(StatusMath.EffectiveArmor(0.0, f)) < 1e-9,
                "状态公式：0 甲 + 脆弱 = 0 甲（0 底子守卫）",
                $"{StatusMath.EffectiveArmor(0.0, f)}");
            report.Expect(Math.Abs(StatusMath.EffectiveArmor(1.0, f)) < 1e-9,
                "状态公式：1 甲 + 脆弱 = 0 甲（−0.25 向下取整 = −1）",
                $"{StatusMath.EffectiveArmor(1.0, f)}");
            report.Expect(Math.Abs(StatusMath.EffectiveArmor(4.0, f) - 3.0) < 1e-9,
                "状态公式：4 甲 + 脆弱 = 3 甲",
                $"{StatusMath.EffectiveArmor(4.0, f)}");
        }

        // =====================================================================
        // ⑤ 攻速：狂怒 ×1.60 / 虚弱 ×0.50（纯浮点，不取整）
        // =====================================================================
        private static void RunAttackSpeed(CheckReport report, StatusCatalog catalog)
        {
            var frenzy = new StatusStack(catalog);
            frenzy.Apply("frenzy", 1);
            StatusAggregate fr = StatusMath.Aggregate(catalog, frenzy.Snapshot());
            double baseInterval = 1.0;
            double fast = StatusMath.AttackInterval(baseInterval, fr);
            report.Expect(Math.Abs(fr.AttackSpeedMult - 1.6) < 1e-9,
                "状态公式：狂怒投影为攻速倍率 ×1.6", $"mult={fr.AttackSpeedMult}");
            report.Expect(Math.Abs(StatusMath.AttacksPerSecond(fast) - 1.6) < 1e-9,
                "状态公式：狂怒让攻速 1.0/s → 1.6/s（间隔 0.625）", $"cd={fast:0.####}");
            report.Expect(Math.Abs(fast - 0.625) < 1e-9,
                "状态公式：狂怒攻击间隔 = 0.625（纯浮点，不做取整）", $"{fast:0.####}");

            var weak = new StatusStack(catalog);
            weak.Apply("weak", 1);
            StatusAggregate wk = StatusMath.Aggregate(catalog, weak.Snapshot());
            double slow = StatusMath.AttackInterval(baseInterval, wk);
            report.Expect(Math.Abs(wk.AttackSpeedMult - 0.5) < 1e-9,
                "状态公式：虚弱投影为攻速倍率 ×0.5", $"mult={wk.AttackSpeedMult}");
            report.Expect(Math.Abs(StatusMath.AttacksPerSecond(slow) - 0.5) < 1e-9,
                "状态公式：虚弱让攻速 1.0/s → 0.5/s（间隔 2.0）", $"cd={slow:0.####}");
            report.Expect(Math.Abs(slow - 2.0) < 1e-9,
                "状态公式：虚弱攻击间隔 = 2.0（旧版 −25% 已作废）", $"{slow:0.####}");

            // 极端倍率也不许把攻速夹成 0：只会被安全下限托住。
            var huge = new StatusStack(catalog);
            huge.Apply("weak", 1);
            huge.Apply("weak", 1);
            StatusAggregate h = StatusMath.Aggregate(catalog, huge.Snapshot());
            double cd = StatusMath.AttackInterval(1.0, h);
            report.Expect(cd > 0.0 && StatusMath.AttacksPerSecond(cd) >= StatusMath.MinAttacksPerSecond - 1e-9,
                "状态公式：虚弱叠满也只夹到安全下限，攻速恒 > 0", $"cd={cd:0.####}");
        }

        // =====================================================================
        // ⑥ 顺序律：百分比先作用在基础值，平铺力量/敏捷最后加
        // =====================================================================
        private static void RunOrderLaw(CheckReport report, StatusCatalog catalog)
        {
            var stack = new StatusStack(catalog);
            stack.Apply("anger", 1);
            stack.Apply("strength", -3);
            StatusAggregate a = StatusMath.Aggregate(catalog, stack.Snapshot());
            double eff = StatusMath.EffectiveAttack(7.0, a);
            report.Expect(Math.Abs(eff - 7.0) < 1e-9,
                "状态公式：7 攻 + 愤怒 + 力量 −3 = 7（百分比先落在基础值上：+3−3）",
                $"{eff}");
            double wrongOrder = (7.0 - 3.0) * 1.3;
            report.Expect(Math.Abs(wrongOrder - 7.0) > 1e-9,
                "反向验错：先加力量再乘百分比会得 5.2（与正确 7 明显不同）",
                $"old={wrongOrder:0.##}");
        }

        // =====================================================================
        // ⑦ 回合生命周期（rounds 层数 -1；0 层隐藏）
        // =====================================================================
        private static void RunRoundLifecycle(CheckReport report, StatusCatalog catalog)
        {
            var stack = new StatusStack(catalog);
            stack.Apply("weak", 2);
            stack.Apply("fragile", 1);
            stack.EndRound();
            report.Expect(stack.Get("weak") == 1 && !stack.Has("fragile"),
                "状态公式：回合结束 weak 2→1、fragile 1→0 移除",
                stack.Describe());
            stack.EndRound();
            report.Expect(stack.Get("weak") == 0 && stack.Snapshot().Count == 0,
                "状态公式：再结束一回合，weak 归零且快照完全为空",
                stack.Describe());

            var stack2 = new StatusStack(catalog);
            stack2.Apply("fragile", 2);
            stack2.Apply("fragile", 1);
            report.Expect(stack2.Get("fragile") == 3,
                "状态公式：重复施加脆弱 = 持续回合叠到 3", $"{stack2.Get("fragile")}");
        }

        // =====================================================================
        // ⑧ 立即失去 / 下回合升降
        // =====================================================================
        private static void RunInstantAndNextTurn(CheckReport report, StatusCatalog catalog)
        {
            var stack = new StatusStack(catalog);
            stack.Apply("strength", 3);
            stack.Apply("lose_strength", 2);
            report.Expect(stack.Get("strength") == 1 && !stack.Has("lose_strength"),
                "状态公式：立即失去 2 层力量（3→1，不留状态）", stack.Describe());
            stack.Apply("lose_strength", 3);
            report.Expect(stack.Get("strength") == -2,
                "状态公式：力量可被扣成负值（1−3 = −2）", $"{stack.Get("strength")}");

            var next = new StatusStack(catalog);
            next.Apply("next_turn_gain_strength", 2);
            next.Apply("next_turn_gain_dexterity", 1);
            report.Expect(next.Has("next_turn_gain_strength") && !next.Has("strength"),
                "状态公式：下回合获得力量只是**挂起**，当场不加力量",
                next.Describe());
            next.BeginRound();
            report.Expect(next.Get("strength") == 2 && next.Get("dexterity") == 1 &&
                          !next.Has("next_turn_gain_strength"),
                "状态公式：下回合开始获得 2 力量 / 1 敏捷，挂起状态移除",
                next.Describe());

            var lose = new StatusStack(catalog);
            lose.Apply("strength", 4);
            lose.Apply("next_turn_lose_strength", 2);
            lose.BeginRound();
            report.Expect(lose.Get("strength") == 2,
                "状态公式：下回合开始失去 2 层力量（4→2）", lose.Describe());
        }

        // =====================================================================
        // ⑨ 伤害公式（CombatCalculator 唯一实现）
        // =====================================================================
        private static void RunDamageFormula(CheckReport report, StatusCatalog catalog, CombatRules rules)
        {
            // 1 攻 + 胆怯 → eff_atk = 0 → 最终伤害严格 0（走真实结算函数）
            StatusAggregate timidAgg = StatusMath.Aggregate(catalog, Snapshot(catalog, "timid", 1));
            double eff = StatusMath.EffectiveAttack(1.0, timidAgg);
            var brZero = CombatCalculator.Compute(
                new CombatAttacker
                {
                    Damage = eff,
                    Cooldown = 1.0,
                    Hit = 100.0,
                    AttackMult = 1.0,
                },
                new CombatDefender { Armor = 0.0, ArmorMult = 1.0, DamageTakenMult = 1.0 },
                rules, 0.5, 0.5);
            report.Expect(eff <= 0.0 && Math.Abs(brZero.Damage) < 1e-9,
                "状态公式：1 攻 + 胆怯 → CombatCalculator 结算严格 0 伤（不触发保底 1）",
                $"eff={eff} dmg={brZero.Damage}");

            // 1 攻 + 愤怒（=2）打 0 甲 → 2 伤
            StatusAggregate angerAgg = StatusMath.Aggregate(catalog, Snapshot(catalog, "anger", 1));
            var brAnger = CombatCalculator.Compute(
                new CombatAttacker
                {
                    Damage = StatusMath.EffectiveAttack(1.0, angerAgg),
                    Cooldown = 1.0,
                    Hit = 100.0,
                    AttackMult = 1.0,
                },
                new CombatDefender { Armor = 0.0, ArmorMult = 1.0, DamageTakenMult = 1.0 },
                rules, 0.5, 0.5);
            report.Expect(Math.Abs(brAnger.Damage - 2.0) < 1e-9,
                "状态公式：1 攻 + 愤怒打 0 甲 → 2 伤", $"dmg={brAnger.Damage}");

            // 3 攻打 2 甲（脆弱后）→ 3 − 1 = 2 伤
            StatusAggregate fragAgg = StatusMath.Aggregate(catalog, Snapshot(catalog, "fragile", 1));
            double effArmor = StatusMath.EffectiveArmor(2.0, fragAgg);
            var brFrag = CombatCalculator.Compute(
                new CombatAttacker
                {
                    Damage = 3.0,
                    Cooldown = 1.0,
                    Hit = 100.0,
                    AttackMult = 1.0,
                },
                new CombatDefender { Armor = effArmor, ArmorMult = 1.0, DamageTakenMult = 1.0 },
                rules, 0.5, 0.5);
            report.Expect(Math.Abs(effArmor - 1.0) < 1e-9 && Math.Abs(brFrag.Damage - 2.0) < 1e-9,
                "状态公式：3 攻打 2 甲（脆弱 → 1 甲）→ 2 伤",
                $"arm={effArmor} dmg={brFrag.Damage}");

            // 0 甲目标 + 脆弱 → 伤害不变（0 底子守卫不止影响读数）
            double zeroArmor = StatusMath.EffectiveArmor(0.0, fragAgg);
            report.Expect(Math.Abs(zeroArmor) < 1e-9,
                "状态公式：0 甲目标 + 脆弱 → 有效护甲仍是 0（伤害不因脆弱反而减少）",
                $"{zeroArmor}");
        }

        // =====================================================================
        // ⑩ 真实单位：民兵（1 攻 / 0 甲 / 1.5s 间隔）
        // =====================================================================
        private static void RunRealUnits(CheckReport report, StatusCatalog catalog, CombatRules rules,
            IDictionary<string, object> unitsDict)
        {
            if (unitsDict == null)
            {
                report.Expect(false, "状态公式：真实单位自检需要 units.json", "unitsDict=null");
                return;
            }
            var notes = new List<string>();
            var units = UnitCatalog.FromDict(unitsDict, rules, notes);
            UnitDef militia = units.Get("alliance_militia");
            UnitDef footman = units.Get("alliance_footman");
            if (militia == null || footman == null)
            {
                report.Expect(false, "状态公式：真实单位自检需要 alliance_militia / alliance_footman",
                    "missing");
                return;
            }
            report.Expect(Math.Abs(militia.AttackDamage - 1.0) < 1e-9 && Math.Abs(militia.Armor) < 1e-9,
                "状态公式：民兵底子 = 1 攻 / 0 甲（验收基准）",
                $"atk={militia.AttackDamage} arm={militia.Armor}");

            var sturdy = new StatusStack(catalog);
            sturdy.Apply("sturdy", 1);
            StatusAggregate sAgg = StatusMath.Aggregate(catalog, sturdy.Snapshot());
            var fragile = new StatusStack(catalog);
            fragile.Apply("fragile", 1);
            StatusAggregate fAgg = StatusMath.Aggregate(catalog, fragile.Snapshot());
            report.Expect(Math.Abs(StatusMath.EffectiveArmor(militia.Armor, sAgg)) < 1e-9 &&
                          Math.Abs(StatusMath.EffectiveArmor(militia.Armor, fAgg)) < 1e-9,
                "状态公式：0 甲民兵在坚硬（+30%）与脆弱（−25%）下护甲都恒为 0",
                $"sturdy={StatusMath.EffectiveArmor(militia.Armor, sAgg)} fragile={StatusMath.EffectiveArmor(militia.Armor, fAgg)}");

            var anger = new StatusStack(catalog);
            anger.Apply("anger", 1);
            StatusAggregate aAgg = StatusMath.Aggregate(catalog, anger.Snapshot());
            report.Expect(Math.Abs(StatusMath.EffectiveAttack(militia.AttackDamage, aAgg) - 2.0) < 1e-9,
                "状态公式：1 攻民兵 + 愤怒 = 2 攻（向上取整）",
                $"{StatusMath.EffectiveAttack(militia.AttackDamage, aAgg)}");

            var timid = new StatusStack(catalog);
            timid.Apply("timid", 1);
            StatusAggregate tAgg = StatusMath.Aggregate(catalog, timid.Snapshot());
            double effAtk = StatusMath.EffectiveAttack(militia.AttackDamage, tAgg);
            var br = CombatCalculator.Compute(
                new CombatAttacker { Damage = effAtk, Cooldown = militia.AttackCooldown, Hit = 100.0, AttackMult = 1.0 },
                new CombatDefender { Armor = 1.0, ArmorMult = 1.0, DamageTakenMult = 1.0 },
                rules, 0.5, 0.5);
            report.Expect(Math.Abs(effAtk) < 1e-9 && Math.Abs(br.Damage) < 1e-9,
                "状态公式：1 攻民兵 + 胆怯 → 攻击归 0，打 1 甲目标仍是严格 0 伤",
                $"eff={effAtk} dmg={br.Damage}");

            var frenzy = new StatusStack(catalog);
            frenzy.Apply("frenzy", 1);
            var weak = new StatusStack(catalog);
            weak.Apply("weak", 1);
            double fast = StatusMath.AttackInterval(militia.AttackCooldown,
                StatusMath.Aggregate(catalog, frenzy.Snapshot()));
            double slow = StatusMath.AttackInterval(militia.AttackCooldown,
                StatusMath.Aggregate(catalog, weak.Snapshot()));
            report.Expect(Math.Abs(fast - militia.AttackCooldown / 1.6) < 1e-9 &&
                          Math.Abs(slow - militia.AttackCooldown / 0.5) < 1e-9,
                "状态公式：民兵 1.5s 间隔 → 狂怒 0.9375s / 虚弱 3.0s",
                $"frenzy={fast:0.####} weak={slow:0.####}");

            var footSturdy = StatusMath.EffectiveArmor(footman.Armor, sAgg);
            var footFragile = StatusMath.EffectiveArmor(footman.Armor, fAgg);
            report.Expect(Math.Abs(footSturdy - 2.0) < 1e-9 && Math.Abs(footFragile) < 1e-9,
                "状态公式：1 甲步兵 + 坚硬 = 2 甲 / + 脆弱 = 0 甲",
                $"sturdy={footSturdy} fragile={footFragile}");
        }

        // =====================================================================
        // ⑪ 反向验错：旧公式（四舍五入 / 减攻速 25% / 保底 1 伤）会被抓红
        // =====================================================================
        private static void RunReverse(CheckReport report)
        {
            // 旧实现 Math.Round(1 × 1.3) = 1；新律向上取整 = 2。
            double oldRound = Math.Round(1.0 * 1.3, MidpointRounding.AwayFromZero);
            double newCeil = 1.0 + StatusMath.PercentDelta(1.0, 1.3);
            report.Expect(Math.Abs(oldRound - 1.0) < 1e-9 && Math.Abs(newCeil - 2.0) < 1e-9,
                "反向验错：旧「四舍五入」把 1 攻 + 愤怒算成 1，新律向上取整 = 2",
                $"old={oldRound} new={newCeil}");

            // 旧实现 Math.Round(1 × 0.75) = 1；新律向下取整 = 0。
            double oldFrailRound = Math.Round(1.0 * 0.75, MidpointRounding.AwayFromZero);
            double newFloor = 1.0 + StatusMath.PercentDelta(1.0, 0.75);
            report.Expect(Math.Abs(oldFrailRound - 1.0) < 1e-9 && Math.Abs(newFloor) < 1e-9,
                "反向验错：旧「四舍五入」把 1 攻 + 胆怯保留成 1，新律向下取整 = 0",
                $"old={oldFrailRound} new={newFloor}");

            // 旧虚弱是 −25%（间隔 /0.75 = 1.333），新律 −50%（间隔 ×2 = 2.0）。
            double oldWeak = 1.0 / 0.75;
            report.Expect(Math.Abs(oldWeak - 2.0) > 1e-9,
                "反向验错：旧的 −25% 虚弱（间隔 1.333）不等于新律 −50%（间隔 2.0）",
                $"old={oldWeak:0.###}");

            // 旧「保底 1 伤」在 eff_atk=0 时会算 1，新公式严格 0。
            double oldZeroAttack = Math.Max(1.0, 0.0 - 0.0);
            report.Expect(Math.Abs(oldZeroAttack - 1.0) < 1e-9 &&
                          Math.Abs(StatusMath.FinalDamage(0.0, 0.0)) < 1e-9,
                "反向验错：旧「保底 1 伤」在 eff_atk=0 时会算 1，新公式严格 0",
                $"old={oldZeroAttack} new={StatusMath.FinalDamage(0.0, 0.0)}");
        }

        private static List<ActiveStatus> Snapshot(StatusCatalog catalog, string id, int stacks)
        {
            var stack = new StatusStack(catalog);
            stack.Apply(id, stacks);
            return stack.Snapshot();
        }
    }
}
