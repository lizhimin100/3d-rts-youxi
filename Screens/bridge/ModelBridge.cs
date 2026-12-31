using Godot;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using WarIsland.Model;
using WarIsland.Model.Text;
using Vec2 = System.Numerics.Vector2;

namespace WarIsland.Bridge
{
    /// <summary>
    /// Model ⇄ GDScript 的**唯一桥**（由 Game/adapters/桥.gd 懒建，不用自动加载）。
    ///
    /// 规矩：
    ///   · 这里是唯一允许 `using Godot` 的 Model 调用面；`Model/` 本身零 Godot 引用；
    ///   · 只做三件事：把 Variant 拆成纯 .NET 值、调 Model、把结果装回 Variant；
    ///   · 不写第二份公式 —— 任何"算一下"都必须落到 WarIsland.Model。
    ///
    /// GDScript 侧统一通过 `Game/adapters/*.gd` 调用，不直接摸 Mdl。
    /// </summary>
    [GlobalClass]
    public partial class ModelBridge : RefCounted
    {
        // =================================================================
        // 距离铁律
        // =================================================================
        public double R1() => RtsUnits.R1;

        public double ToMeters(double units) => RtsUnits.ToMeters(units);

        public double ToUnits(double meters) => RtsUnits.ToUnits(meters);

        // =================================================================
        // 数据 / 公式探针（--check 用；调用真实内核，不在检查里重推公式）
        // =================================================================
        /// <summary>四张数据表的校验（units / combat / planning / levels）。</summary>
        public Godot.Collections.Dictionary DataValidate(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary enemyDict = null,
            Godot.Collections.Dictionary statusDict = null)
        {
            var notes = new List<string>();
            var rules = CombatRules.FromDict(ToPlainDict(combatDict));
            var units = UnitCatalog.FromDict(ToPlainDict(unitsDict), rules, notes);
            var planning = PlanningConfig.FromDict(ToPlainDict(planningDict), units, notes);
            var levels = LevelSet.FromDict(ToPlainDict(levelsDict), units, notes);
            var enemies = EnemyCatalog.FromDict(ToPlainDict(enemyDict), notes);
            var statuses = StatusCatalog.FromDict(ToPlainDict(statusDict), notes);
            var errors = new List<string>();
            errors.AddRange(notes);
            errors.AddRange(rules.Validate());
            errors.AddRange(units.Validate());
            errors.AddRange(planning.Validate(units));
            errors.AddRange(enemies.Validate(units, statuses));
            errors.AddRange(levels.Validate(units, enemies));
            var ids = new Godot.Collections.Array();
            foreach (LevelDef lv in levels.Levels) ids.Add(lv.Id);
            int withEnemies = 0;
            foreach (LevelDef lv in levels.Levels) if (lv.HasEnemies) withEnemies += 1;
            return new Godot.Collections.Dictionary
            {
                { "ok", errors.Count == 0 },
                { "errors", ToGodotArray(errors) },
                { "levels", ids },
                { "units", units.All.Count },
                { "cards", planning.Cards.Count },
                { "round_seconds", LevelDef.RoundSecondsSpec },
                { "enemy_bodies", enemies.Count },
                { "levels_with_enemies", withEnemies },
            };
        }

        /// <summary>
        /// 三权分立探针（--check 专用）：真实跑 PlayActivate / CheckTarget / BattleSession，
        /// 返回星级继承、策略对撞、塔光点、牌堆与开局读数。检查侧只读结果，不重推规则。
        /// </summary>
        public Godot.Collections.Dictionary ThreeWayProbeRun(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary shellsDict,
            Godot.Collections.Dictionary layoutsDict,
            Godot.Collections.Dictionary encountersDict,
            Godot.Collections.Dictionary tuningDict,
            string levelId)
        {
            var notes = new List<string>();
            var rules = CombatRules.FromDict(ToPlainDict(combatDict));
            var units = UnitCatalog.FromDict(ToPlainDict(unitsDict), rules, notes);
            // CAMP_REFORGE_06B：正式开局已改为九格空盘；三权分立探针是规则探针，显式使用过渡三建筑测试初态。
            var planning = PlanningConfig.FromDict(TestLayouts.WithTransitionCamp(ToPlainDict(planningDict)), units, notes);
            var levels = LevelSet.FromDict(ToPlainDict(levelsDict), units, notes);
            LevelDef level = levels.Get(levelId);
            if (level == null) return Err("找不到关卡：" + levelId);

            var lvDict = FindRow(ToPlainDict(levelsDict), "levels", levelId);
            var asm = JValDict(lvDict, "assembly");
            string shellId = asm != null ? StrOf(asm, "shell") : "";
            string layoutId = asm != null ? StrOf(asm, "player_layout") : "";
            string encounterId = asm != null ? StrOf(asm, "enemy_encounter") : "";
            var shell = FindRow(ToPlainDict(shellsDict), "shells", shellId);
            var layout = FindRow(ToPlainDict(layoutsDict), "layouts", layoutId);
            var encounter = FindRow(ToPlainDict(encountersDict), "encounters", encounterId);
            if (shell == null || layout == null) return Err("缺底壳或布局卡");

            var arena = BattleArena.FromDict(lvDict, shell, layout, encounter, units, ToPlainDict(tuningDict));
            var tuning = BattleTuning.FromDict(ToPlainDict(tuningDict));
            ThreeWayProbe probe = ThreeWayProbe.Run(planning, units, rules, arena, shell, layout, level, tuning);

            var starRows = new Godot.Collections.Array();
            foreach (StarTierProbeRow r in probe.StarRows)
            {
                starRows.Add(new Godot.Collections.Dictionary
                {
                    { "building_star", r.BuildingStar },
                    { "unit_star", r.UnitStar },
                    { "units", r.Units },
                    { "hp", r.Hp },
                    { "attack", r.Attack },
                    { "armor", r.Armor },
                    { "ok", r.Ok },
                    { "detail", r.Detail },
                });
            }
            var stratRows = new Godot.Collections.Array();
            foreach (StrategyProbeRow r in probe.StrategyRows)
            {
                stratRows.Add(new Godot.Collections.Dictionary
                {
                    { "card_id", r.CardId },
                    { "card_type", r.CardType },
                    { "tile_building", r.TileBuilding },
                    { "strategy", r.Strategy },
                    { "ok", r.Ok },
                    { "reason", r.Reason },
                });
            }
            var powerRows = new Godot.Collections.Array();
            foreach (PowerProbeRow r in probe.PowerRows)
            {
                powerRows.Add(new Godot.Collections.Dictionary
                {
                    { "card_id", r.CardId },
                    { "lifecycle", r.Lifecycle },
                    { "pile_before", r.PileBefore },
                    { "pile_before_normal", r.PileBeforeNormal },
                    { "pile_after_normal", r.PileAfterNormal },
                    { "pile_before_power", r.PileBeforePower },
                    { "pile_after_play", r.PileAfterPlay },
                    { "pile_after_next_round", r.PileAfterNextRound },
                    { "train_mult_round1", r.TrainMultRound1 },
                    { "train_mult_round2", r.TrainMultRound2 },
                    { "power_zone", r.PowerZone },
                    { "ok", r.Ok },
                    { "detail", r.Detail },
                });
            }
            var formationRows = new Godot.Collections.Array();
            foreach (FormationProbeRow r in probe.FormationRows)
            {
                formationRows.Add(new Godot.Collections.Dictionary
                {
                    { "unit_id", r.UnitId },
                    { "tier", r.Tier },
                    { "x", r.X },
                    { "z", r.Z },
                });
            }
            return new Godot.Collections.Dictionary
            {
                { "ok", probe.Ok },
                { "errors", ToGodotArray(probe.Errors) },
                { "card_types", ToGodotArray(CardKinds.All) },
                { "star_rows", starRows },
                { "strategy_rows", stratRows },
                { "power_rows", powerRows },
                { "formation_rows", formationRows },
                { "tier_order_ok", probe.TierOrderOk },
                { "top_to_bottom_ok", probe.TopToBottomOk },
                { "formation_detail", probe.FormationDetail },
                { "tower_orbs", probe.TowerOrbs },
                { "tower_survivors", probe.TowerSurvivors },
                { "tower_ok", probe.TowerProbeOk },
                { "tower_detail", probe.TowerDetail },
                { "deck_size", probe.DeckSize },
                { "deck_attack_infantry", probe.DeckAttackInfantry },
                { "deck_defense_watchtower", probe.DeckDefenseWatchtower },
                { "deck_general_war_cry", probe.DeckGeneralWarCry },
                { "deck_build", probe.DeckBuild },
                { "starter_barracks", probe.StarterBarracks },
                { "starter_farm", probe.StarterFarm },
                { "starter_watchtower", probe.StarterWatchtower },
                { "starter_keep", probe.StarterKeep },
                { "reward_sample_cards", probe.RewardSampleCards },
            };
        }

        /// <summary>
        /// 靶子模拟器（数据工作台「单位」页用）：给一组攻/防参数，返回期望伤害 / DPS / 各步中间量。
        /// 中间量全部由 <see cref="CombatCalculator"/> 提供，桥不重算公式。
        /// </summary>
        public Godot.Collections.Dictionary CombatExpect(
            Godot.Collections.Dictionary attacker,
            Godot.Collections.Dictionary defender,
            Godot.Collections.Dictionary rulesDict)
        {
            var rules = CombatRules.FromDict(ToPlainDict(rulesDict));
            CombatAttacker a = ParseAttacker(attacker);
            CombatDefender d = ParseDefender(defender);
            double effArmor = CombatCalculator.EffectiveArmor(
                d.Armor * (d.ArmorMult > 0.0 ? d.ArmorMult : 1.0), a.ArmorPenPct, a.ArmorPenFlat);
            return new Godot.Collections.Dictionary
            {
                { "damage", CombatCalculator.ExpectedDamage(a, d, rules) },
                { "dps", CombatCalculator.ExpectedDps(a, d, rules) },
                { "hit_chance", CombatCalculator.HitChance(a.Hit, d.Dodge) },
                { "effective_armor", effArmor },
                { "armor_taken", CombatCalculator.ArmorDamageTaken(effArmor, rules) },
                { "counter", CombatCalculator.CounterMultiplier(rules, a.AttackType, d.ArmorType) },
                { "counter_bonus", CombatCalculator.CounterBonus(rules, a.AttackType, d.ArmorType) },
                { "damage_model", rules.DamageModel },
                { "min_damage", rules.MinDamage },
            };
        }


        /// <summary>
        /// 六步伤害的唯一实现探针（命中 → 暴击 → 穿透 → 承伤 → 克制 → 取整）。
        /// 检查只喂输入、读输出，绝不在这里重算一遍。
        /// </summary>
        public Godot.Collections.Dictionary CombatProbe(
            double damage, int attackType, double armor, int armorType,
            Godot.Collections.Dictionary rulesDict, double rollHit, double rollCrit,
            double dodge = 0.0)
        {
            var rules = CombatRules.FromDict(ToPlainDict(rulesDict));
            var atk = new CombatAttacker
            {
                Damage = damage,
                Cooldown = 1.0,
                AttackType = attackType,
                Hit = 100.0,
                // 探针用 100% 暴击率：默认 crit_enabled=false 时等于没暴击，
                // 显式打开开关后才验证"必暴击"这一条（不需要再传随机数以外的东西）。
                CritChance = 1.0,
                CritMultiplier = 0.0,
            };
            var def = new CombatDefender
            {
                Armor = armor,
                ArmorType = armorType,
                Dodge = dodge,
                ArmorMult = 1.0,
                DamageTakenMult = 1.0,
            };
            DamageBreakdown r = CombatCalculator.Compute(atk, def, rules, rollHit, rollCrit);
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "hit", r.Hit },
                { "crit", r.Crit },
                { "damage", r.Damage },
                { "effective_armor", r.EffectiveArmor },
                { "counter_bonus", r.CounterBonus },
                { "feedback", r.FeedbackKey },
                { "model", rules.DamageModel },
            };
        }

        // =================================================================
        // 2026-11-25 Phase 3：战役会话（规划 → 单场死斗 → 结算 → 下一轮规划）
        //
        // 命名口径：Model 侧已全部去 Squad 化（CampaignSession / BattleSim / UnitView），
        // 桥这边同步改成 Campaign* / Battle*，GDScript 按名字调用，没有第二份映射表。
        // =================================================================
        private readonly Dictionary<int, CampaignSession> _sessions = new Dictionary<int, CampaignSession>();
        private int _nextHandle = 1;
        /// <summary>BATON_13 长局会话（与单场 handle 分开编号，绝不互相串门）。</summary>
        private readonly Dictionary<int, RunState> _runs = new Dictionary<int, RunState>();
        private int _nextRunHandle = 900000;

        /// <summary>建一局战役会话；返回 { ok, handle, errors, arena }。</summary>
        public Godot.Collections.Dictionary CampaignNew(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelDict,
            Godot.Collections.Dictionary shellDict,
            Godot.Collections.Dictionary layoutDict,
            Godot.Collections.Dictionary encounterDict,
            Godot.Collections.Dictionary tuningDict,
            Godot.Collections.Dictionary statusDict,
            int seed,
            bool instantTrain,
            Godot.Collections.Dictionary talentDict = null,
            Godot.Collections.Dictionary enemyDict = null)
        {
            var notes = new List<string>();
            var rules = CombatRules.FromDict(ToPlainDict(combatDict));
            var units = UnitCatalog.FromDict(ToPlainDict(unitsDict), rules, notes);
            var planning = PlanningConfig.FromDict(ToPlainDict(planningDict), units, notes);
            var statuses = StatusCatalog.FromDict(ToPlainDict(statusDict), notes);
            var talents = TalentCatalog.FromDict(ToPlainDict(talentDict), notes);
            var enemyCatalog = EnemyCatalog.FromDict(ToPlainDict(enemyDict), notes);
            var arena = BattleArena.FromDict(
                ToPlainDict(levelDict), ToPlainDict(shellDict), ToPlainDict(layoutDict),
                ToPlainDict(encounterDict), units, ToPlainDict(tuningDict));

            var errors = new List<string>();
            errors.AddRange(notes);
            errors.AddRange(rules.Validate());
            errors.AddRange(units.Validate());
            errors.AddRange(planning.Validate(units));
            errors.AddRange(arena.Validate(units));
            errors.AddRange(BattleTuning.FromDict(ToPlainDict(tuningDict)).Validate(units));
            errors.AddRange(statuses.Validate());
            errors.AddRange(talents.Validate());
            errors.AddRange(enemyCatalog.Validate(units, statuses));
            if (arena.Level != null) errors.AddRange(arena.Level.Validate(units, enemyCatalog));
            if (errors.Count > 0)
            {
                return new Godot.Collections.Dictionary
                {
                    { "ok", false },
                    { "handle", 0 },
                    { "errors", ToGodotArray(errors) },
                };
            }

            // CAMP_REFORGE_06A：首轮起手与后续抽牌走同一条 DrawCards 真随机路径（无固定起手脚本）；
            // 未打出的普通手牌跨规划回合保留，结束规划不再统一弃手。
            var session = new CampaignSession(units, rules, planning, arena, seed, instantTrain,
                -1.0, -1.0, ToPlainDict(tuningDict), statuses, talents, enemyCatalog, null, -1.0);
            int handle = _nextHandle++;
            _sessions[handle] = session;
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "handle", handle },
                { "errors", new Godot.Collections.Array() },
                { "arena", ArenaInfoDict(arena) },
                { "instant_train", instantTrain },
                { "has_enemies", session.HasEnemies },
                { "enemy_bodies", session.HasEnemies ? session.Enemies.Bodies.Count : 0 },
            };
        }

        public void CampaignFree(int handle)
        {
            _sessions.Remove(handle);
        }

        /// <summary>
        /// BATON_13：长局开局装填（牌组副本 + 本体血量 / 上限）。
        /// 必须在 <see cref="CampaignBeginPlanning"/> 之前调用；不复用 CampaignNew 的签名，
        /// 避免 Godot C# 方法参数过多导致导出失败。
        /// </summary>
        public Godot.Collections.Dictionary CampaignApplyRunLoadout(
            int handle,
            Godot.Collections.Array deckRows,
            int playerHp,
            int playerHpMax)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            PlanningConfig planning = session.Board.Cfg;
            List<DeckCardSpec> deck = ParseDeckRows(deckRows, planning);
            session.ApplyRunLoadout(deck, playerHp, playerHpMax);
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "deck", session.Match.DrawPile.Count },
                { "hp", playerHp },
                { "hp_max", playerHpMax },
            };
        }

        /// <summary>
        /// CAMP_REFORGE_02：把本局远征的蓝图拥有/装配绑定到本场遭遇（必须在首次 BeginPlanning 之前）。
        /// 正式入口：RunRoot 把远征 handle 随 set_run_context 传入战役场景，战役场景在建会话后、
        /// 首次 BeginPlanning 前调用这里；失败不改变会话状态，由调用方判定致命。
        /// </summary>
        public Godot.Collections.Dictionary CampaignApplyRunBlueprints(int handle, int runHandle)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            RunState run = Run(runHandle);
            if (run == null) return Err("远征已失效");
            // BATON_08：独立蓝图系统已退役 —— 兼容入口不绑定任何蓝图状态。
            _ = run;
            _ = session;
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "slots", 0 },
            };
        }

        // =================================================================
        // CAMP_REFORGE_06B：常驻建筑蓝图（规划期 HUD / 真实输入 / 探针）
        // 规则全部在 Model（BoardSession / CampaignSession）；桥只装箱，不重算费用/次数/合法性。
        // =================================================================
        /// <summary>
        /// 常驻蓝图栏只读快照：`{ ok, count, slots[], owned[], planning, phase, planning_index,
        /// first_round, cp, cp_cap, cp_cap_bonus, max_star }`。每个槽 = 槽位/装配/当前真实费用（含首轮优惠）/
        /// 本轮剩余次数/可用性/原因。
        /// </summary>
        public Godot.Collections.Dictionary CampaignBlueprintState(int handle)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            List<BlueprintSlotInfo> slots = session.BlueprintSlots();
            var arr = new Godot.Collections.Array();
            foreach (BlueprintSlotInfo s in slots)
            {
                arr.Add(new Godot.Collections.Dictionary
                {
                    { "slot_index", s.Slot }, { "is_empty", s.Empty },
                    { "base_cost", s.BaseCostCp }, { "effective_cost", s.CostCp },
                    { "is_discounted", s.IsDiscounted }, { "discount_amount", s.DiscountAmount },
                    { "uses_left", s.UsesRemaining }, { "can_afford", s.CanAfford },
                    { "usable_now", s.CanUse }, { "disabled_reason", s.Reason },
                    { "slot", s.Slot },
                    { "blueprint_id", s.BlueprintId },
                    { "empty", s.Empty },
                    { "owned", s.Owned },
                    { "equipped", s.Equipped },
                    { "base_cost_cp", s.BaseCostCp },
                    { "discount", s.Discount },
                    { "cost_cp", s.CostCp },
                    { "uses_max", s.UsesMax },
                    { "uses_remaining", s.UsesRemaining },
                    { "first_round", s.FirstRound },
                    { "planning", s.Planning },
                    { "can_use", s.CanUse },
                    { "reason", s.Reason },
                });
            }
            var owned = new Godot.Collections.Array();
            // BATON_08：独立蓝图库已退役，恒空。
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "count", slots.Count },
                { "slots", arr },
                { "owned", owned },
                { "planning", session.Board.PlanningActive && !session.Executing },
                { "phase", session.PhaseName },
                { "planning_index", session.Match.PlanningIndex },
                { "first_round", session.Match.PlanningIndex == 1 },
                { "cp", session.Match.Cp },
                { "cp_cap", session.Board.Cfg.CpCap },
                { "cp_cap_bonus", session.Match.CpCapBonus },
                { "max_star", session.Board.Cfg.MaxStar },
            };
        }

        /// <summary>蓝图拖拽的合法目标（空格新建 / 同名未满星直接升星）：`{ ok, blueprint_id, building, empty[], upgrade[] }`。</summary>
        public Godot.Collections.Dictionary CampaignBlueprintTargets(int handle, string blueprintId)
        {
            var empty = new Godot.Collections.Array();
            var upgrade = new Godot.Collections.Array();
            var session = Session(handle);
            if (session == null)
            {
                return new Godot.Collections.Dictionary
                {
                    { "ok", false }, { "error", "会话已失效" }, { "blueprint_id", blueprintId ?? "" },
                    { "building", "" }, { "empty", empty }, { "upgrade", upgrade },
                };
            }
            BlueprintTargets t = session.BlueprintTargetsFor(blueprintId);
            foreach (int tile in t.Empty) empty.Add(tile);
            foreach (int tile in t.Upgrade) upgrade.Add(tile);
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "blueprint_id", blueprintId ?? "" },
                { "building", blueprintId ?? "" },
                { "empty", empty },
                { "upgrade", upgrade },
            };
        }

        /// <summary>蓝图预览（只读；不改 CP / 次数 / 棋盘 / 手牌）：字段与 Model.BlueprintPreview 一一对应。</summary>
        public bool StartCardDrag(int handle) => Session(handle)?.CanStartCardDrag == true;

        public Godot.Collections.Array PreviewBlueprintTargets(int handle, string blueprintId)
        {
            var rows = new Godot.Collections.Array();
            var session = Session(handle);
            if (session == null) return rows;
            foreach (var tile in session.Board.Arena.Tiles)
            {
                var p = session.PreviewBlueprint(blueprintId, tile.Index);
                rows.Add(new Godot.Collections.Dictionary {
                    { "tile_id", tile.Index }, { "op_kind", p.OpKind },
                    { "from_star", p.CurrentStar }, { "to_star", p.ResultStar }, { "reason", p.Reason }
                });
            }
            return rows;
        }

        public Godot.Collections.Dictionary CampaignBlueprintPreview(int handle, string blueprintId, int tile)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            BlueprintPreview p = session.PreviewBlueprint(blueprintId, tile);
            return new Godot.Collections.Dictionary
            {
                { "ok", p.Valid },
                { "valid", p.Valid },
                { "reason", p.Reason },
                { "blueprint_id", p.BlueprintId },
                { "slot", p.Slot },
                { "tile", p.Tile },
                { "action", p.Action },
                { "current_star", p.CurrentStar },
                { "result_star", p.ResultStar },
                { "base_cost_cp", p.BaseCostCp },
                { "discount", p.Discount },
                { "cost_cp", p.CostCp },
                { "cp_now", p.CpNow },
                { "cp_after", p.CpAfter },
                { "uses_remaining", p.UsesRemaining },
                { "uses_remaining_after", p.UsesRemainingAfter },
                { "first_round", p.FirstRound },
            };
        }

        /// <summary>
        /// 蓝图正式执行唯一入口（松手时调）：内部重新核实当前权威状态（不信任拖动开始时的旧预览）。
        /// 失败零扣费 / 零扣次 / 零棋盘变化；成功返回整份 InfoDict 并附 `blueprint = {...}`。
        /// </summary>
        public Godot.Collections.Dictionary CampaignBlueprintExecute(int handle, string blueprintId, int tile)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            BlueprintResult r = session.ExecuteBlueprintAt(blueprintId, tile);
            var d = InfoDict(session);
            d["blueprint"] = new Godot.Collections.Dictionary
            {
                { "ok", r.Ok },
                { "reason", r.Reason },
                { "blueprint_id", r.BlueprintId },
                { "tile", r.Tile },
                { "action", r.Action },
                { "current_star", r.CurrentStar },
                { "result_star", r.ResultStar },
                { "base_cost_cp", r.BaseCostCp },
                { "cost_cp", r.CostCp },
                { "uses_remaining", r.UsesRemaining },
                { "cp_after", r.CpAfter },
            };
            return d;
        }

        /// <summary>
        /// CAMP_REFORGE_06B 正式牌池审计清单（POOL.04）：全部由真实数据运行时读取，统一走 Model <see cref="CardPool"/>。
        /// </summary>
        public Godot.Collections.Dictionary CardPoolCensus(Godot.Collections.Dictionary planningDict)
        {
            var notes = new List<string>();
            PlanningConfig planning = PlanningConfig.FromDict(ToPlainDict(planningDict), null, notes);
            CardPoolCensus c = CardPool.Census(planning, notes);
            return new Godot.Collections.Dictionary
            {
                { "ok", c.Problems.Count == 0 },
                { "json_cards_total", c.JsonCardsTotal },
                { "initial_deck_instances", c.InitialDeckInstances },
                { "initial_deck_distinct", c.InitialDeckDistinct },
                { "initial_deck_ids", ToGodotArray(c.InitialDeckIds) },
                { "reward_candidates", c.RewardCandidateCount },
                { "shop_candidates", c.ShopCandidateCount },
                { "reward_ids", ToGodotArray(c.RewardIds) },
                { "shop_ids", ToGodotArray(c.ShopIds) },
                { "build_cards_defined", c.BuildCardCount },
                { "build_ids", ToGodotArray(c.BuildCardIds) },
                { "chest_candidates", ToGodotArray(c.ChestCandidateIds) },
                { "camp_retired_ids", ToGodotArray(c.CampRetiredCardIds) },
                { "build_cards_formally_obtainable", c.BuildCardsFormallyObtainable },
                { "status_cards", c.StatusCardCount },
                { "status_ids", ToGodotArray(c.StatusIds) },
                { "curse_cards", c.CurseCardCount },
                { "curse_ids", ToGodotArray(c.CurseIds) },
                { "other_special_cards", c.OtherSpecialCount },
                { "other_special_ids", ToGodotArray(c.OtherSpecialIds) },
                { "problems", ToGodotArray(c.Problems) },
            };
        }

        /// <summary>长局正式奖励候选全集（只读探针：RunState.RewardPool 的 id 清单）。</summary>
        public Godot.Collections.Dictionary RunRewardCandidates(int handle)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            var ids = new Godot.Collections.Array();
            foreach (CardDef card in run.RewardPool()) ids.Add(card.Id);
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "count", ids.Count },
                { "ids", ids },
            };
        }

        /// <summary>
        /// CAMP_REFORGE_06B 探针：长局正式奖励候选全集 + 当前商店货架 + 普通建造牌混入数。
        /// 混入数由 Model <see cref="CardPool.IsRetiredBuildCard"/> 权威分类统计（探针不按 ID 前缀猜）。
        /// </summary>
        public Godot.Collections.Dictionary RunPoolProbe(int handle)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            List<CardDef> pool = run.RewardPool();
            var candIds = new Godot.Collections.Array();
            int buildInPool = 0;
            foreach (CardDef c in pool)
            {
                candIds.Add(c.Id);
                if (CardPool.IsRetiredBuildCard(c)) buildInPool += 1;
            }
            var shopIds = new Godot.Collections.Array();
            int buildInShop = 0;
            if (run.Shop != null)
            {
                foreach (RunShopCard sc in run.Shop.Cards)
                {
                    shopIds.Add(sc.CardId);
                    if (CardPool.IsRetiredBuildCard(run.CardDefFor(sc.CardId))) buildInShop += 1;
                }
            }
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "candidates", candIds.Count },
                { "candidate_ids", candIds },
                { "shop", shopIds.Count },
                { "shop_ids", shopIds },
                { "build_in_candidates", buildInPool },
                { "build_in_shop", buildInShop },
            };
        }

        private CampaignSession Session(int handle)
        {
            _sessions.TryGetValue(handle, out CampaignSession session);
            return session;
        }

        public Godot.Collections.Dictionary CampaignBeginPlanning(int handle)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            session.BeginPlanning();
            return InfoDict(session);
        }

        public Godot.Collections.Dictionary CampaignTrain(int handle, string cardId)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            int n = session.PlayActivateCard(cardId);
            var d = InfoDict(session);
            d["produced"] = n;
            return d;
        }

        /// <summary>
        /// 拖拽出牌的**只读判定**（拖动时每帧问一次，不改任何状态）：
        /// `{ ok, mode, reason, needs_tile, tile, cost_cp, privileged }`。
        /// 目标模式来自 planning.json 的 cards[].target_mode（+ when_free 覆盖），界面不许自己 switch 卡牌 id。
        /// </summary>
        public Godot.Collections.Dictionary CampaignTargetCheck(int handle, string token, int tile)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            TargetCheck check = session.TargetOf(token, tile);
            var rows = new Godot.Collections.Array();
            int actionOk = check.Kind == CardKinds.Strategy && tile > 0 ? 1 : 0;
            int actionsLeft = 0;
            int actionsMax = 0;
            int sourceId = 0;
            string previewReason = "ok";
            if (check.Kind == CardKinds.Strategy && tile > 0)
            {
                // 预览只读（CAMP_REFORGE_04）：行动耗尽时这里也会明确给出原因。
                ProductionPreview preview = session.Board.PreviewProduction(token, tile);
                actionOk = preview.ActionOk ? 1 : 0;
                actionsLeft = preview.ActionsLeft;
                actionsMax = preview.ActionsMax;
                sourceId = preview.SourceBuildingId;
                previewReason = preview.Reason;
                if (check.Ok)
                {
                    foreach (ProductionRow row in preview.Rows)
                    {
                        var statuses = new Godot.Collections.Array();
                        foreach (ActiveStatus st in row.Squad.Statuses)
                            statuses.Add(new Godot.Collections.Dictionary
                            {
                                { "status_id", st.StatusId },
                                { "stacks", st.Stacks },
                            });
                        rows.Add(new Godot.Collections.Dictionary
                        {
                            { "unit", row.Squad.UnitId }, { "count", row.Squad.Units },
                            { "star", row.Squad.Star }, { "source", row.Source }, { "pass", row.Pass },
                            // CAMP_REFORGE_05A：主体 / 替换 / 命令追加 / 外部追加必须能分开读。
                            { "origin", row.Squad.Origin },
                            { "origin_building", row.Squad.OriginBuilding },
                            { "origin_building_id", row.Squad.OriginBuildingId },
                            { "origin_tile", row.Squad.OriginTile },
                            { "vigor", row.Vigor },
                            // CAMP_REFORGE_05B：本次征募锁定的局部装备（铁匠铺）随预览一起给界面/探针。
                            { "statuses", statuses },
                        });
                    }
                }
            }
            return new Godot.Collections.Dictionary
            {
                { "ok", check.Ok },
                { "production", rows },
                { "action_ok", actionOk == 1 },
                { "actions_left", actionsLeft },
                { "actions_max", actionsMax },
                { "source_building_id", sourceId },
                { "preview_reason", previewReason },
                { "token", check.Token },
                { "card_id", check.CardId },
                { "kind", check.Kind },
                { "mode", check.Mode },
                { "reason", check.Reason },
                { "code", check.Code },
                { "tile", check.Tile },
                { "cost_cp", check.CostCp },
                { "privileged", check.Privileged },
                { "tile_star", check.TileStar },
                { "card_star", check.CardStar },
                { "upgrade_to_star", check.UpgradeToStar },
                { "will_max_star", check.WillMaxStar },
                { "at_max_star", check.AtMaxStar },
                { "build_outcome", check.BuildOutcome },
                { "tile_actions", check.TileActions },
                { "actions_after", check.ActionsAfter },
                { "needs_tile", CardTargetModes.NeedsTile(check.Mode) },
                { "line", check.Line() },
            };
        }

        /// <summary>
        /// 拖拽出牌的**唯一执行口**：松手时调它。失败不改状态（不扣 CP、不丢牌）。
        /// 返回整份 InfoDict，并附 `play = { ok, reason, tile, produced, mode, kind }`。
        /// </summary>
        public Godot.Collections.Dictionary CampaignPlayAt(int handle, string token, int tile)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            if (!session.CanStartCardDrag) return Err("not_planning");
            PlayResult r = session.PlayCardAt(token, tile);
            var d = InfoDict(session);
            d["play"] = new Godot.Collections.Dictionary
            {
                { "ok", r.Ok },
                { "reason", r.Reason },
                { "code", r.Code },
                { "tile", r.Tile },
                { "produced", r.Produced },
                { "towers", r.Towers },
                { "mode", r.Mode },
                { "kind", r.Kind },
                { "cost_cp", r.CostCp },
            };
            return d;
        }

        /// <summary>
        /// CAMP_REFORGE_04 建筑拖动**只读预览**：拖到空格 = move / 异名 = swap / 同名 = merge。
        /// 拖动期间每帧问一次，绝不改棋盘、CP、手牌、行动、支援、部队、事件或随机。
        /// `from_id` / `to_id` 是上一次预览给出的实例身份（0 = 不做身份核实）；正式执行回传它们防过期。
        /// </summary>
        public Godot.Collections.Dictionary CampaignBuildingOpPreview(
            int handle, int fromTile, int toTile, int fromId, int toId)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            BuildingOpPreview p = session.PreviewBuildingOp(fromTile, toTile, fromId, toId);
            var support = new Godot.Collections.Array();
            foreach (SupportLink link in p.SupportOut)
            {
                var effects = new Godot.Collections.Array();
                foreach (StrategyEffect e in link.Effects)
                {
                    effects.Add(new Godot.Collections.Dictionary
                    {
                        { "op", e.Op },
                        { "unit_id", e.UnitId },
                        { "count", e.Count },
                        { "status_id", e.StatusId },
                        { "stacks", e.Stacks },
                        { "capability", e.Capability },
                    });
                }
                support.Add(new Godot.Collections.Dictionary
                {
                    { "from_tile", link.FromTile },
                    { "from_def", link.FromDef },
                    { "from_star", link.FromStar },
                    { "to_tile", link.ToTile },
                    { "to_cell_id", Grid9Topology.IdOf(link.ToTile) },
                    { "to_def", link.ToDef },
                    { "to_star", link.ToStar },
                    { "strategy_id", link.StrategyId },
                    { "capability", link.TargetCapability },
                    { "effects", effects },
                });
            }
            return new Godot.Collections.Dictionary
            {
                { "ok", p.Valid },
                { "op", p.Op },
                { "reason", p.Reason },
                { "from_tile", p.FromTile },
                { "to_tile", p.ToTile },
                { "from_id", p.FromId },
                { "to_id", p.ToId },
                { "from_def", p.FromDefId },
                { "to_def", p.ToDefId },
                { "from_star", p.FromStar },
                { "to_star", p.ToStar },
                { "to_star_after", p.ToStarAfter },
                { "from_actions", p.FromActions },
                { "to_actions", p.ToActions },
                { "from_actions_after", p.FromActionsAfter },
                { "to_actions_after", p.ToActionsAfter },
                { "loses_star", p.LosesStar },
                { "support_capable", p.SupportCapable },
                { "support_out", support },
                { "line", p.Line() },
            };
        }

        /// <summary>
        /// CAMP_REFORGE_04 建筑操作**正式执行**：松手时调它。内部重新核实当前状态（含实例身份），
        /// 失败不改任何状态；成功后返回整份 InfoDict 并附 `op = { ok, op, reason, ... }`。
        /// </summary>
        public Godot.Collections.Dictionary CampaignBuildingOp(
            int handle, int fromTile, int toTile, int fromId, int toId)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            BuildingOpResult r = session.ExecuteBuildingOp(fromTile, toTile, fromId, toId);
            var d = InfoDict(session);
            d["op"] = new Godot.Collections.Dictionary
            {
                { "ok", r.Ok },
                { "op", r.Op },
                { "reason", r.Reason },
                { "from_tile", r.FromTile },
                { "to_tile", r.ToTile },
                { "from_id", r.FromId },
                { "to_id", r.ToId },
                { "star", r.Star },
                { "actions_left", r.ActionsLeft },
                { "line", r.Line() },
            };
            return d;
        }

        // =====================================================================
        // BATON_09A：地块策略容器 / 主动建筑行动 / 统一选择目标（只装箱，规则全在 Model）
        // =====================================================================
        public Godot.Collections.Array CampaignActiveTargets(int handle, int fromTile)
        {
            var arr = new Godot.Collections.Array();
            var session = Session(handle);
            if (session == null) return arr;
            foreach (int t in session.GetValidActiveTargets(fromTile)) arr.Add(t);
            return arr;
        }

        public Godot.Collections.Dictionary CampaignActiveExecute(
            int handle, int fromTile, int toTile, string actionId)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            BuildingActiveResult r = session.ExecuteBuildingActive(fromTile, toTile, actionId ?? "");
            var d = InfoDict(session);
            d["active"] = new Godot.Collections.Dictionary
            {
                { "ok", r.Ok },
                { "reason", r.Reason },
                { "from_tile", r.FromTile },
                { "to_tile", r.ToTile },
                { "action_id", r.ActionId },
                { "strategy_id", r.StrategyId },
                { "granted_instance_id", r.GrantedInstanceId },
                { "actions_left", r.ActionsLeft },
                { "line", r.Line() },
            };
            return d;
        }

        public Godot.Collections.Dictionary CampaignSelectionTargets(int handle, int fromTile)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            BuildingSelectionTargets s = session.GetSelectionTargets(fromTile);
            var moves = new Godot.Collections.Array();
            foreach (int t in s.Moves) moves.Add(t);
            var swaps = new Godot.Collections.Array();
            foreach (int t in s.Swaps) swaps.Add(t);
            var merges = new Godot.Collections.Array();
            foreach (BuildingMergeTarget mt in s.Merges)
            {
                merges.Add(new Godot.Collections.Dictionary
                {
                    { "tile", mt.Tile }, { "star_after", mt.StarAfter }, { "loses_star", mt.LosesStar },
                });
            }
            var active = new Godot.Collections.Array();
            foreach (int t in s.Active) active.Add(t);
            var overlap = new Godot.Collections.Array();
            foreach (int t in s.Overlap) overlap.Add(t);
            return new Godot.Collections.Dictionary
            {
                { "ok", s.Valid },
                { "has_action", s.HasAction },
                { "from_tile", s.FromTile },
                { "actions_left", s.ActionsLeft },
                { "star", s.Star },
                { "def_id", s.DefId },
                { "moves", moves },
                { "swaps", swaps },
                { "merges", merges },
                { "active", active },
                { "overlap", overlap },
            };
        }

        private static Godot.Collections.Array StrategyViewsToGodot(IEnumerable<TileStrategyView> views)
        {
            var arr = new Godot.Collections.Array();
            foreach (TileStrategyView v in views)
            {
                arr.Add(new Godot.Collections.Dictionary
                {
                    { "strategy_id", v.StrategyId },
                    { "label", v.Label },
                    { "kind", v.Kind },
                    { "source_kind", v.SourceKind },
                    { "tile", v.Tile },
                    { "source_tile", v.SourceTile },
                    { "source_building", v.SourceBuilding },
                    { "source_building_id", v.SourceBuildingId },
                    { "instance_id", v.InstanceId },
                    { "count", v.Count },
                    { "star", v.Star },
                    { "is_active", v.IsActive },
                    { "first_per_round", v.FirstPerRound },
                    { "ready", v.Ready },
                    { "turns_remaining", v.TurnsRemaining.HasValue ? v.TurnsRemaining.Value : -1 },
                    { "uses_remaining", v.UsesRemaining.HasValue ? v.UsesRemaining.Value : -1 },
                    { "has_turns", v.TurnsRemaining.HasValue },
                    { "has_uses", v.UsesRemaining.HasValue },
                    { "target_tile", v.TargetTile },
                    { "icon_unit_id", v.IconUnitId },
                });
            }
            return arr;
        }

        private static Godot.Collections.Array ProductionRowsToGodot(IEnumerable<TileProductionSummaryRow> rows)
        {
            var arr = new Godot.Collections.Array();
            foreach (TileProductionSummaryRow r in rows)
            {
                arr.Add(new Godot.Collections.Dictionary
                {
                    { "command", r.Command },
                    { "unit_id", r.UnitId },
                    { "display_name", r.DisplayName },
                    { "star", r.Star },
                    { "units", r.Units },
                    { "is_tower", r.IsTower },
                });
            }
            return arr;
        }

        /// <summary>全部激活格的合并策略视图与生产预览（图标墙一次拉齐 9 格；含空格上的地块策略）。</summary>
        public Godot.Collections.Array CampaignAllTileStrategies(int handle)
        {
            var arr = new Godot.Collections.Array();
            var session = Session(handle);
            if (session == null) return arr;
            BoardSession board = session.Board;
            foreach (Grid9Cell cell in Grid9Topology.Cells)
            {
                if (!board.Arena.IsActive(cell.Tile)) continue;
                BoardBuilding bb = board.BuildingAt(cell.Tile);
                List<TileStrategyView> views = board.TileStrategyViews(cell.Tile);
                var prodRows = new List<TileProductionSummaryRow>();
                foreach (string cmd in new[] { TileStrategies.Recruit, TileStrategies.Fortify })
                {
                    foreach (PlannedSquad sq in board.PreviewCommandRows(cell.Tile, cmd))
                    {
                        TileProductionSummaryRow hit = prodRows.Find(x =>
                            x.Command == cmd && x.UnitId == sq.UnitId && x.Star == sq.Star);
                        if (hit == null)
                        {
                            UnitDef ud = board.Units.Get(sq.UnitId);
                            prodRows.Add(new TileProductionSummaryRow
                            {
                                Command = cmd,
                                UnitId = sq.UnitId,
                                DisplayName = ud != null ? ud.DisplayName : sq.UnitId,
                                Star = Math.Max(sq.Star, 1),
                                Units = sq.Units,
                                IsTower = sq.IsTower,
                            });
                        }
                        else hit.Units += sq.Units;
                    }
                }
                bool firstReady = false;
                foreach (TileStrategyView v in views)
                    if (v.FirstPerRound && v.Ready) firstReady = true;
                arr.Add(new Godot.Collections.Dictionary
                {
                    { "tile", cell.Tile },
                    { "cell_id", cell.Id },
                    { "empty", bb == null },
                    { "star", bb != null ? bb.Star : 0 },
                    { "actions_left", bb != null ? bb.ActionsLeft : 0 },
                    { "building", bb != null ? bb.DefId : "" },
                    { "strategy_views", StrategyViewsToGodot(views) },
                    { "production_rows", ProductionRowsToGodot(prodRows) },
                    { "tile_bound_count", board.TileStrategiesAt(cell.Tile).Count },
                    { "formal_recruits_this_round", board.FormalRecruitsThisRound },
                    { "formal_fortifies_this_round", board.FormalFortifiesThisRound },
                    { "first_recruit_ready", firstReady },
                });
            }
            return arr;
        }

        // 自检 / 截图内部夹具钩子（不写正式 JSON；与 CampaignDebugGrantCard 同级隔离）
        public Godot.Collections.Dictionary CampaignDebugAddTileStrategy(
            int handle, int tile, string strategyId, int star, int turnsRemaining, int usesRemaining, string labelOverride)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            int? turns = turnsRemaining > 0 ? (int?)turnsRemaining : null;
            int? uses = usesRemaining > 0 ? (int?)usesRemaining : null;
            TileStrategyInstance inst = session.Board.AddTileStrategy(
                tile, strategyId, star, turns, uses, source: "fixture", labelOverride: labelOverride ?? "");
            if (inst == null) return Err("添加地块策略实例失败（格子或策略 id 非法 / 轮数次数必须 >=1 或 <=0 表不限）");
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "instance_id", inst.InstanceId },
                { "tile", inst.Tile },
                { "count_at_tile", session.Board.TileStrategiesAt(inst.Tile).Count },
                { "total", session.Board.TileStrategyStore.Count },
            };
        }

        public Godot.Collections.Dictionary CampaignDebugRemoveTileStrategy(int handle, int instanceId)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            bool ok = session.Board.RemoveTileStrategy(instanceId);
            return new Godot.Collections.Dictionary { { "ok", ok } };
        }

        public Godot.Collections.Dictionary CampaignDebugRegisterTestStrategy(
            int handle, Godot.Collections.Dictionary entry)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            string id = Str(entry, "id", "");
            if (string.IsNullOrEmpty(id)) return Err("测试策略缺 id");
            var sdef = new TileStrategyDef
            {
                Id = id,
                Label = Str(entry, "label", id),
                TriggerMode = Str(entry, "trigger_mode", "passive"),
                TargetScope = Str(entry, "target_scope", "self"),
                TargetCapability = Str(entry, "target_capability", ""),
                TriggerEvent = Str(entry, "trigger_event", "on_recruit"),
                DisplayUnit = Str(entry, "display_unit", ""),
                TargetUnits = Str(entry, "target_units", "all"),
                FirstPerRound = Bool(entry, "first_per_round", false),
            };
            if (entry.TryGetValue("unit_ids", out Variant uiv) && uiv.VariantType == Variant.Type.Array)
            {
                var uia = uiv.AsGodotArray();
                for (int i = 0; i < uia.Count; i++) sdef.UnitIds.Add(uia[i].ToString());
            }
            if (entry.TryGetValue("effects", out Variant efv) && efv.VariantType == Variant.Type.Array)
            {
                var efa = efv.AsGodotArray();
                for (int i = 0; i < efa.Count; i++)
                {
                    if (efa[i].VariantType != Variant.Type.Dictionary) continue;
                    var ed = efa[i].AsGodotDictionary();
                    var eff = new StrategyEffect
                    {
                        Op = Str(ed, "op", ""),
                        UnitId = Str(ed, "unit_id", ""),
                        Count = Int(ed, "count", 0),
                        StatusId = Str(ed, "status_id", ""),
                        Stacks = Int(ed, "stacks", 1),
                        Capability = Str(ed, "capability", ""),
                        Layer = Str(ed, "layer", ""),
                        RangeAdd = ed.TryGetValue("range_add", out Variant rv) ? rv.AsDouble() : 0.0,
                    };
                    if (ed.TryGetValue("star_values", out Variant svv) && svv.VariantType == Variant.Type.Array)
                    {
                        var sva = svv.AsGodotArray();
                        if (sva.Count == 3)
                        {
                            eff.StarValues = new double[3];
                            for (int k = 0; k < 3; k++) eff.StarValues[k] = sva[k].AsDouble();
                        }
                    }
                    sdef.Effects.Add(eff);
                }
            }
            session.Board.Cfg.TileStrategyTable[sdef.Id] = sdef;
            return new Godot.Collections.Dictionary { { "ok", true }, { "id", sdef.Id } };
        }

        public Godot.Collections.Dictionary CampaignDebugAddActiveAction(
            int handle, string buildingDefId, Godot.Collections.Dictionary actionDict)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            if (!session.Board.Cfg.Buildings.TryGetValue(buildingDefId ?? "", out BuildingDef bd))
                return Err("未知建筑定义：" + buildingDefId);
            var aa = new BuildingActiveActionDef
            {
                Id = Str(actionDict, "id", "act"),
                StrategyId = Str(actionDict, "strategy_id", ""),
                TargetScope = Str(actionDict, "target_scope", "targeted_tile"),
                TargetCapability = Str(actionDict, "target_capability", ""),
                GrantStar = Int(actionDict, "grant_star", 0),
                GrantTurns = Int(actionDict, "grant_turns", 0),
                GrantUses = Int(actionDict, "grant_uses", 0),
                Label = Str(actionDict, "label", ""),
            };
            bd.ActiveActions.Add(aa);
            return new Godot.Collections.Dictionary { { "ok", true }, { "id", aa.Id }, { "count", bd.ActiveActions.Count } };
        }

        /// <summary>打建造牌并落到指定战术格子（tile=0 = 自动挑下一个顺次填充位）。</summary>
        public Godot.Collections.Dictionary CampaignBuild(int handle, string cardId, int tile)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            bool ok = session.PlayBuildCardAt(cardId, tile);
            var d = InfoDict(session);
            d["built"] = ok;
            d["tile"] = tile;
            return d;
        }

        /// <summary>规划期还能放建筑的玩家格子（严格模式下只有 1 个：下一个顺次填充位）。</summary>
        public Godot.Collections.Array CampaignFreeTiles(int handle)
        {
            var arr = new Godot.Collections.Array();
            var session = Session(handle);
            if (session == null) return arr;
            foreach (int t in session.FreePlayerTiles()) arr.Add(t);
            return arr;
        }

        /// <summary>
        /// 可落子格（规划期高亮用）：2026-12-04 BATON_3 起 = 全部已解锁空格。
        /// `privileged` 仅为旧调用保留（特许落子权已并入"任意空格"）。
        /// </summary>
        public Godot.Collections.Array CampaignPlaceableTiles(int handle, bool privileged)
        {
            var arr = new Godot.Collections.Array();
            var session = Session(handle);
            if (session == null) return arr;
            foreach (int t in session.Board.PlaceableTiles(privileged)) arr.Add(t);
            return arr;
        }

        /// <summary>
        /// **建造牌的两类合法落点**（界面双色高亮的唯一数据源）：
        /// `empty` = 可新建的空格；`stack` = 可叠打的同名同星未满建筑格。
        /// 规则只在 Model 里算一次（<see cref="BoardSession.GetValidBuildTargets(CardInstance)"/>），
        /// GDScript 不许自己判断"这格能不能建"。
        /// </summary>
        public Godot.Collections.Dictionary CampaignBuildTargets(int handle, string token)
        {
            var d = new Godot.Collections.Dictionary
            {
                { "ok", false },
                { "empty", new Godot.Collections.Array() },
                { "stack", new Godot.Collections.Array() },
                { "empower", new Godot.Collections.Array() },
            };
            var session = Session(handle);
            if (session == null) return d;
            CardInstance inst = session.Match.InstanceOf(token);
            BuildTargets targets = inst != null
                ? session.Board.GetValidBuildTargets(inst)
                : session.Board.GetValidBuildTargetsForCard(token);
            var empty = new Godot.Collections.Array();
            foreach (int t in targets.Empty) empty.Add(t);
            var stack = new Godot.Collections.Array();
            foreach (int t in targets.Stack) stack.Add(t);
            var empower = new Godot.Collections.Array();
            foreach (int t in targets.Empower) empower.Add(t);
            string building = "";
            string cardId = inst != null ? inst.DefId : (token ?? "");
            if (session.Board.Cfg.Cards.TryGetValue(cardId, out CardDef cdef)) building = cdef.Building ?? "";
            d["ok"] = true;
            d["empty"] = empty;
            d["stack"] = stack;
            d["empower"] = empower;
            // CAMP_REFORGE_05B：建造牌要落的建筑定义 → 悬停空格时按"假设新建筑"推演同排支援预览。
            d["building"] = building;
            return d;
        }

        /// <summary>
        /// 悬停某一格时的「邻格光环预览」：返回四邻里**真的给了这一格加成**的建筑，
        /// 以及这格当前能吃到的加成总量（粮食 +人）。纯 Model 求值，界面只画。
        ///
        /// 2026-12-05 BATON_4：旧实现把"四邻里有建筑"的格子全点亮 —— 农场只作用上下格，
        /// 悬停左右格时农场也会亮，玩家会误读成"这里有加成"。现在改走
        /// <see cref="BoardSession.NeighborContributions"/>：谁真的记了账才点亮谁。
        /// </summary>
        public Godot.Collections.Dictionary CampaignNeighborPreview(int handle, int tile, string buildingDef = "")
        {
            var d = new Godot.Collections.Dictionary
            {
                { "ok", false },
                { "tiles", new Godot.Collections.Array() },
                { "units_add", 0 },
                { "range_add", 0.0 },
            };
            var session = Session(handle);
            if (session == null || tile <= 0) return d;
            BoardSession board = session.Board;
            if (board.BuildingAt(tile) != null) return d;      // 只有空格需要"建在这里能吃到什么"

            var tiles = new Godot.Collections.Array();
            // CAMP_REFORGE_05B：建造牌悬停空格 → 把"假设新建的建筑"放进只读推演（同排紧邻靠目标能力筛，
            // 不能只按现有建筑求值，否则农场旁预览兵营永远不亮）。空串 = 不假设建筑（纯空格情报）。
            List<NeighborContribution> list = string.IsNullOrEmpty(buildingDef)
                ? board.NeighborContributions(tile)
                : board.NeighborContributionsForBuilding(tile, buildingDef);
            int totalUnits = 0;
            double totalRange = 0.0;
            for (int i = 0; i < list.Count; i++)
            {
                NeighborContribution c = list[i];
                totalUnits += c.UnitsAdd;
                totalRange += c.RangeAdd;
                tiles.Add(new Godot.Collections.Dictionary
                {
                    { "tile", c.FromTile },
                    { "col", board.Arena.ColumnOf(c.FromTile) },
                    { "row", board.Arena.RowOf(c.FromTile) },
                    { "id", c.DefId },
                    { "grant", c.Grant },
                    { "units_add", c.UnitsAdd },
                    { "range_add", c.RangeAdd },
                });
            }
            d["ok"] = true;
            d["tiles"] = tiles;
            if (string.IsNullOrEmpty(buildingDef))
            {
                CellBuff buff = board.BuffAt(tile);
                d["units_add"] = buff.UnitsAdd;
                d["range_add"] = buff.RangeAdd;
            }
            else
            {
                d["units_add"] = totalUnits;
                d["range_add"] = totalRange;
            }
            return d;
        }

        /// <summary>当前棋盘（(col,row) + 星级 + 叠打进度）：HUD/自检读这一份。</summary>
        public Godot.Collections.Array CampaignBoard(int handle)
        {
            var arr = new Godot.Collections.Array();
            var session = Session(handle);
            if (session == null) return arr;
            var list = new List<BoardBuilding>(session.Board.Buildings);
            list.Sort((a, b) => session.Board.Arena.OrderOf(a.Tile).CompareTo(session.Board.Arena.OrderOf(b.Tile)));
            foreach (BoardBuilding b in list)
            {
                CellBuff buff = session.Board.BuffAt(b.Tile);
                arr.Add(new Godot.Collections.Dictionary
                {
                    { "tile", b.Tile },
                    { "col", session.Board.Arena.ColumnOf(b.Tile) },
                    { "row", session.Board.Arena.RowOf(b.Tile) },
                    { "id", b.DefId },
                    { "building_id", b.Id },
                    { "star", b.Star },
                    { "stack", b.Stack },
                    { "source", b.Source },
                    { "actions_left", b.ActionsLeft },
                    { "actions_max", b.ActionsMax },
                    { "layers", buff.Describe() },
                    { "units_add", buff.UnitsAdd },
                    { "range_add", buff.RangeAdd },
                });
            }
            return arr;
        }

        /// <summary>
        /// 格子详情（规划期点击浮窗的唯一数据源）：坐标 / 建筑 / 星级 / 叠打 /
        /// 实时空间加成（layers / units_add / range_add / tags）/ 待命单位。
        /// 全部由 Model 求值，界面**不许**自己重算粮食/视野规则。
        /// </summary>
        public Godot.Collections.Dictionary CampaignTileInfo(int handle, int tile)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            TileInfo info = session.TileDetails(tile);
            var layers = new Godot.Collections.Dictionary();
            foreach (var kv in info.Layers) layers[kv.Key] = kv.Value;
            var tags = new Godot.Collections.Array();
            foreach (string t in info.Tags) tags.Add(t);
            var garrison = new Godot.Collections.Array();
            foreach (TileGarrison g in info.Garrison)
            {
                garrison.Add(new Godot.Collections.Dictionary
                {
                    { "unit_id", g.UnitId },
                    { "display_name", g.DisplayName },
                    { "count", g.Count },
                    { "star", g.Star },
                });
            }
            // CAMP_REFORGE_05B：正式支援关系（我支援谁 / 谁支援我，含解析后的真实效果）。
            var support = new Godot.Collections.Array();
            foreach (TileSupportLinkInfo link in info.SupportLinks)
            {
                var effects = new Godot.Collections.Array();
                foreach (TileSupportEffectInfo e in link.Effects)
                {
                    effects.Add(new Godot.Collections.Dictionary
                    {
                        { "op", e.Op },
                        { "unit_id", e.UnitId },
                        { "count", e.Count },
                        { "status_id", e.StatusId },
                        { "stacks", e.Stacks },
                        { "capability", e.Capability },
                        { "layer", e.Layer },
                    });
                }
                support.Add(new Godot.Collections.Dictionary
                {
                    { "direction", link.Direction },
                    { "other_tile", link.OtherTile },
                    { "other_cell_id", link.OtherCellId },
                    { "other_def", link.OtherDef },
                    { "other_star", link.OtherStar },
                    { "strategy_id", link.StrategyId },
                    { "capability", link.Capability },
                    { "effects", effects },
                });
            }
            var tileStrategiesDicts = StrategyViewsToGodot(info.StrategyViews);
            var prodSummary = new Godot.Collections.Array();
            foreach (TileProductionSummaryRow pr in info.ProductionRows)
            {
                prodSummary.Add(new Godot.Collections.Dictionary
                {
                    { "command", pr.Command },
                    { "unit_id", pr.UnitId },
                    { "display_name", pr.DisplayName },
                    { "star", pr.Star },
                    { "units", pr.Units },
                    { "is_tower", pr.IsTower },
                });
            }
            bool tileFirstReady = false;
            foreach (TileStrategyView v in info.StrategyViews)
                if (v.FirstPerRound && v.Ready) tileFirstReady = true;
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "strategy_views", tileStrategiesDicts },
                { "production_rows", prodSummary },
                { "tile_bound_count", info.TileBoundCount },
                { "formal_recruits_this_round", info.FormalRecruitsThisRound },
                { "formal_fortifies_this_round", info.FormalFortifiesThisRound },
                { "first_recruit_ready", tileFirstReady },
                { "tile", info.Tile },
                { "cell_id", info.CellId },
                { "col", info.Col },
                { "row", info.Row },
                { "active", info.Active },
                { "empty", info.Empty },
                { "placeable", info.Placeable },
                { "next_fill", info.NextFill },
                { "building", info.BuildingId },
                { "building_instance", info.BuildingInstance },
                { "actions_left", info.ActionsLeft },
                { "actions_max", info.ActionsMax },
                { "building_name", info.BuildingName },
                { "building_kind", info.BuildingKind },
                { "tile_strategy", info.TileStrategy },
                { "star", info.Star },
                { "stack", info.Stack },
                { "units_add", info.UnitsAdd },
                { "range_add", info.RangeAdd },
                { "layers", layers },
                { "tags", tags },
                { "garrison", garrison },
                { "garrison_total", info.GarrisonUnits },
                { "support_links", support },
                { "support_capable", info.SupportCapable },
            };
        }

        /// <summary>
        /// 格子内方阵探针（世界尺寸是真量的，不是读配置）：
        /// `tile / inside / overlap / n / pitch / scale`。
        /// </summary>
        public Godot.Collections.Dictionary CampaignTileProbe(int handle, int tile)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            string report = session.Battle.TileFormationReport(tile);
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "tile", tile },
                { "report", report },
            };
        }

        /// <summary>三段状态机的当前段与倒计时（HUD 只读这个，不自己数秒）。</summary>
        public Godot.Collections.Dictionary BattleFormationInfo(int handle)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            BattleSim b = session.Battle;
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "phase", b.Phase },
                { "countdown_left", Math.Round(b.CountdownLeft * 100.0) / 100.0 },
                { "countdown_total", b.CountdownTotal },
                { "countdown_step", b.CountdownStep },
                { "frozen", b.Frozen },
                { "planning_mode", b.PlanningMode },
            };
        }

        /// <summary>打一张战术牌（只影响本轮）。</summary>
        public Godot.Collections.Dictionary CampaignStrategy(int handle, string cardId)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            bool ok = session.Board.PlayTactic(cardId);
            var d = InfoDict(session);
            d["played"] = ok;
            return d;
        }

        public Godot.Collections.Dictionary CampaignEndPlanning(int handle)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            session.EndPlanning();
            return InfoDict(session);
        }

        /// <summary>开打本轮（每轮只有一场；下一轮必须先回规划）。</summary>
        public Godot.Collections.Dictionary CampaignBeginRound(int handle)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            session.BeginRound();
            return InfoDict(session);
        }

        /// <summary>结算本轮：幸存 base_damage 扣基地 → 清场 → 给出胜负。</summary>
        public Godot.Collections.Dictionary CampaignSettleRound(int handle)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            session.SettleRound();
            return InfoDict(session);
        }

        public Godot.Collections.Dictionary CampaignInfo(int handle)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            return InfoDict(session);
        }

        // =================================================================
        // 牌堆检视（**只读**）：抽牌堆 / 弃牌堆 / 消耗堆 / 常驻区的内容快照。
        //
        // 纪律：
        //   · 界面只读这一份，不许自己遍历 Model，也不许在这里改任何牌堆状态；
        //   · **防剧透**：抽牌堆按稳定展示序（类型 → CP → id → 星级）排序后返回，
        //     绝不暴露真实抽牌栈顶顺序；弃牌堆 / 消耗堆按「最近进入」倒序。
        // =================================================================
        public Godot.Collections.Dictionary CampaignPiles(int handle)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            PlanningMatch match = session.Match;
            var draw = new List<CardInstance>(match.DrawPile);
            draw.Sort((a, b) => CompareForDisplay(session, a, b));
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "draw", PileRows(session, draw, false) },
                { "discard", PileRows(session, new List<CardInstance>(match.Discard), true) },
                { "exhaust", PileRows(session, new List<CardInstance>(match.Exhaust), true) },
                { "power", PileRows(session, new List<CardInstance>(match.PowerZone), true) },
                { "draw_count", match.DrawPile.Count },
                { "discard_count", match.Discard.Count },
                { "exhaust_count", match.Exhaust.Count },
                { "power_count", match.PowerZone.Count },
                // 抽牌堆的展示序 ≠ 真实抽牌序：界面据此打「顺序已打乱」副标
                { "draw_shuffled", true },
            };
        }

        /// <summary>牌堆行的稳定展示序：三类卡（策略 → 建造 → 通用）→ CP → id → 星级。</summary>
        private static int CompareForDisplay(CampaignSession session, CardInstance a, CardInstance b)
        {
            CardDef ca = session.Board.Cfg.Cards.TryGetValue(a.DefId, out CardDef x) ? x : null;
            CardDef cb = session.Board.Cfg.Cards.TryGetValue(b.DefId, out CardDef y) ? y : null;
            int ta = TypeOrder(ca != null ? ca.CardType : "");
            int tb = TypeOrder(cb != null ? cb.CardType : "");
            if (ta != tb) return ta.CompareTo(tb);
            int costA = ca != null ? ca.CostCp : 0;
            int costB = cb != null ? cb.CostCp : 0;
            if (costA != costB) return costA.CompareTo(costB);
            int byId = string.CompareOrdinal(a.DefId, b.DefId);
            if (byId != 0) return byId;
            return a.Star.CompareTo(b.Star);
        }

        private static int TypeOrder(string cardType)
        {
            if (cardType == "strategy") return 0;
            if (cardType == "build") return 1;
            if (cardType == "general") return 2;
            return 3;
        }

        private static Godot.Collections.Array PileRows(CampaignSession session,
            List<CardInstance> list, bool newestFirst)
        {
            var arr = new Godot.Collections.Array();
            if (newestFirst) list.Reverse();
            foreach (CardInstance inst in list)
            {
                if (!session.Board.Cfg.Cards.TryGetValue(inst.DefId, out CardDef card)) continue;
                var keywords = CardSemantics.KeywordsOf(card, inst.Upgraded, inst.EnchantEffect);
                arr.Add(new Godot.Collections.Dictionary
                {
                    { "token", inst.Token },
                    { "card_id", card.Id },
                    { "display_name", card.DisplayName },
                    { "name_key", card.NameKeyOf(inst.Upgraded) },
                    { "desc_key", card.DescKeyOf(inst.Upgraded) },
                    { "rarity", card.RarityOf(inst.Upgraded) },
                    { "upgraded", inst.Upgraded },
                    { "card_type", card.CardType },
                    { "lifecycle", card.Lifecycle },
                    { "ethereal", card.Ethereal },
                    { "star", inst.Star },
                    { "free_this_turn", inst.FreeThisTurn },
                    { "cost_cp", session.Match.CostOf(inst) },
                    { "building_id", card.Building },
                    { "unit_id", card.PrimaryUnitIdOf(inst.Upgraded) },
                    { "target_mode", card.TargetMode },
                    // BATON_05B：牌堆预览也走同一份语义（动作标签 + 去重关键词）+ 附魔快照。
                    { "action_tag", CardSemantics.ActionTagOf(card, inst.Upgraded) },
                    { "keywords", ToGodotArray(keywords) },
                    { "enchantment_id", inst.EnchantId },
                    { "enchantment_name_key", inst.EnchantNameKey },
                    { "enchantment_desc_key", inst.EnchantDescKey },
                    { "enchantment_effect", inst.EnchantEffect },
                    { "enchantment_icon", inst.EnchantIcon },
                });
            }
            return arr;
        }

        /// <summary>
        /// **截图/自检专用**：往手牌里发一张指定定义的牌（奖励池里的 general / power 样例也能进手牌）。
        /// 正式玩法永远不会调它 —— 发牌只走奖励流程。
        /// </summary>
        public Godot.Collections.Dictionary CampaignDebugGrantCard(int handle, string cardId)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            if (!session.Board.Cfg.Cards.TryGetValue(cardId ?? "", out CardDef card))
                return Err("没有这张牌：" + cardId);
            var inst = session.Match.NewInstance(card.Id, 1, false, false);
            session.Match.AddToHand(inst);
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "token", inst.Token },
                { "hand", session.Match.Hand.Count },
            };
        }

        /// <summary>
        /// **截图/自检专用**：往手牌里发一张**已锻造 +** 的牌（坚毅+ 的指定废除浮层要用）。
        /// 正式玩法永远不会调它 —— 升级态由第 13 棒营火锻造写入。
        /// </summary>
        /// <summary>
        /// **截图/自检专用**：发一张带附魔的牌（回响 echo / 活力 vigor / 充能 refund…）。
        /// 只改这张**手牌实例**的附魔快照，不写数据；正式玩法的附魔只来自营火锻造 / 事件 / 奖励。
        /// </summary>
        public Godot.Collections.Dictionary CampaignDebugGrantEnchantedCard(int handle, string cardId,
            string enchantEffect, int value)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            if (!session.Board.Cfg.Cards.TryGetValue(cardId ?? "", out CardDef def))
                return Err("没有这张牌：" + cardId);
            if (!EnchantmentEffects.IsValid(enchantEffect))
                return Err("没有这种附魔：" + enchantEffect);
            var inst = session.Match.NewInstance(def.Id, 1, false, false);
            inst.EnchantId = "ench_" + enchantEffect;
            inst.EnchantEffect = enchantEffect;
            inst.EnchantValue = Math.Max(value, 1);
            session.Match.AddToHand(inst);
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "token", inst.Token },
                { "hand", session.Match.Hand.Count },
            };
        }

        /// <summary>
        /// **截图/自检专用（隔离场景）**：按正式数据结构临时造一张"生产命令牌"塞进手牌。
        /// 用途：拍"人数不足替换 / 指定追加"这类正式卡池还没有的演示；`count=0`，
        /// 只进这一场的内存 `Cards` 表 —— 永不出现在牌堆、不写磁盘、不进奖励池。
        /// </summary>
        public Godot.Collections.Dictionary CampaignDebugGrantProductionCard(int handle, string mode,
            string unitId, int count)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            if (!ProductionModes.IsValid(mode)) return Err("没有这种生产方式：" + mode);
            if (!ProductionModes.NeedsEntries(mode) && count > 0)
                return Err("mode=base 不许指定人数（人数由建筑给）");
            UnitDef unit = session.Board.Units.Get(unitId ?? "");
            if (ProductionModes.NeedsEntries(mode) && (unit == null || !unit.Enabled))
                return Err("没有这个兵种：" + unitId);
            var def = new CardDef
            {
                Id = "debug_production",
                DisplayName = "自检生产",
                Rarity = CardRarities.Common,
                Kind = CardKind.Strategy,
                CardType = CardKinds.Strategy,
                Lifecycle = CardLifecycles.Normal,
                RequiredTileStrategy = TileStrategies.Recruit,
                TargetMode = CardTargetModes.StrategyTile,
                CostCp = 1,
                Count = 0,
                Production = new CardProductionDef { Present = true, Mode = mode },
            };
            if (ProductionModes.NeedsEntries(mode))
                def.Production.Entries.Add(new ProductionEntry { UnitId = unit.Id, Count = Math.Max(count, 1) });
            session.Board.Cfg.Cards[def.Id] = def;
            var inst = session.Match.NewInstance(def.Id, 1, false, false);
            session.Match.AddToHand(inst);
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "token", inst.Token },
                { "card_id", def.Id },
                { "hand", session.Match.Hand.Count },
            };
        }

        /// <summary>**截图/自检专用**：给规划期加 CP（只给静帧验收凑牌，正式玩法没有这个入口）。</summary>
        public Godot.Collections.Dictionary CampaignDebugAddCp(int handle, int amount)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            session.Match.AddCp(Math.Max(amount, 0), true);
            return InfoDict(session);
        }

        /// <summary>
        /// **截图/自检专用**：花掉规划期 CP（CAMP_REFORGE_06B：隔离构造"CP 不足"的真实拒绝情形；
        /// 只调用 Model 正式 SpendCp，正式玩法没有这个入口）。
        /// </summary>
        public Godot.Collections.Dictionary CampaignDebugSpendCp(int handle, int amount)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            int spend = Math.Clamp(amount, 0, session.Match.Cp);
            if (spend > 0) session.Match.SpendCp(spend);
            return InfoDict(session);
        }

        /// <summary>
        /// **截图/自检专用**：直接把一座棋盘建筑设成指定星级（1~3），并同步到 Arena。
        /// 正式玩法只通过三合一 / 建造牌升星；这个钩子只给"星徽 / 升星白闪"验收拍静帧用。
        /// </summary>
        public Godot.Collections.Dictionary CampaignDebugSetBuildingStar(int handle, int tile, int star)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            if (tile <= 0) return Err("tile 必须 > 0");
            session.Board.SetBuildingStarForCheck(tile, Math.Clamp(star, 1, 3));
            session.SyncArenaForCheck();
            return InfoDict(session);
        }

        /// <summary>
        /// BATON_B：策略三档探针 —— 解析 planning.json 后直接读 `EffectsOf(1/2/3)`，
        /// 返回每颗星解析出来的效果（op/count/stacks/range_add/unit_id/status_id）。
        /// 检查侧只读，不重推"星级该怎么算"。
        /// </summary>
        public Godot.Collections.Dictionary StrategyStarProbe(
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            string strategyId)
        {
            var notes = new List<string>();
            var rules = CombatRules.FromDict(ToPlainDict(combatDict));
            var units = UnitCatalog.FromDict(ToPlainDict(unitsDict), rules, notes);
            var cfg = PlanningConfig.FromDict(ToPlainDict(planningDict), units, notes);
            if (cfg == null || !cfg.TileStrategyTable.TryGetValue(strategyId ?? "", out TileStrategyDef def))
                return Err("找不到策略：" + strategyId);
            var stars = new Godot.Collections.Array();
            for (int star = 1; star <= 3; star++)
            {
                var row = new Godot.Collections.Array();
                foreach (StrategyEffect e in def.EffectsOf(star))
                {
                    row.Add(new Godot.Collections.Dictionary
                    {
                        { "op", e.Op },
                        { "count", e.Count },
                        { "stacks", e.Stacks },
                        { "range_add", e.RangeAdd },
                        { "unit_id", e.UnitId },
                        { "status_id", e.StatusId },
                    });
                }
                stars.Add(row);
            }
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "strategy", strategyId },
                { "stars", stars },
                { "errors", ToGodotArray(notes) },
            };
        }

        public Godot.Collections.Dictionary CampaignDebugGrantCardPlus(int handle, string cardId)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            if (!session.Board.Cfg.Cards.TryGetValue(cardId ?? "", out CardDef card))
                return Err("没有这张牌：" + cardId);
            var inst = session.Match.NewInstance(card.Id, 1, false, false, true);
            session.Match.AddToHand(inst);
            var dict = InfoDict(session);
            dict["ok"] = true;
            dict["token"] = inst.Token;
            dict["hand_count"] = session.Match.Hand.Count;
            dict["upgraded"] = true;
            return dict;
        }

        /// <summary>
        /// **截图/自检专用**：给玩家本体或敌人本体挂一条 StS 状态（力量/敏捷/虚弱/力竭/脆弱/易伤…），
        /// 并立刻把本体快照拍给战场上的同阵营实体，让头顶图标与数值同时可见。
        /// 正式玩法永远不会调它 —— 状态只由意图/卡牌/遗物赋予。
        /// </summary>
        public Godot.Collections.Dictionary CampaignDebugStatus(int handle, string owner,
            string statusId, int stacks)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            if (!session.Statuses.IsValidId(statusId)) return Err("未注册状态：" + statusId);
            int n = Math.Max(stacks, 1);
            int applied = 0;
            if (owner == "player")
            {
                if (session.Player.Statuses.Apply(statusId, n)) applied += 1;
                if (session.Battle != null)
                    applied += session.Battle.StampBodyStatuses(0, session.Player.Snapshot());
            }
            else if (owner == "enemy")
            {
                if (!session.HasEnemies || session.Enemies.Bodies.Count == 0)
                    return Err("本关没有敌人本体");
                EnemyBodyState body = session.Enemies.Bodies[0];
                if (body.Statuses != null && body.Statuses.Apply(statusId, n)) applied += 1;
                if (session.Battle != null)
                    applied += session.Battle.StampBodyStatuses(1, session.Enemies.AggregateStatuses());
            }
            else
            {
                return Err("owner 只能是 player / enemy");
            }
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "applied", applied },
                { "summary", session.Player.Statuses.Describe() },
            };
        }

        // =================================================================
        // 2026-11-28 第 5 棒：战后「光点拖拽 / 点选 + 数字分配」双轨分伤
        //
        // 两条输入路径（拖光点 = ±1；图标下 [−] n [+] [满] = 精确值）都落到
        // DamageAllocation 这**一份**草稿上；所有拒绝理由由 Model 给，界面只翻文案。
        // =================================================================
        /// <summary>精确设置某个敌人本体的分配（[+] / [−] 也走它）。</summary>
        public Godot.Collections.Dictionary CampaignAllocate(int handle, int index, int amount)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            bool ok = session.AllocateSet(index, amount);
            return AllocationDictWith(session, ok, index, amount);
        }

        /// <summary>± 一颗光点（拖拽一次 = -1/+1）。</summary>
        public Godot.Collections.Dictionary CampaignAllocateAdd(int handle, int index, int delta)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            bool ok = session.AllocateAdd(index, delta);
            return AllocationDictWith(session, ok, index, delta);
        }

        /// <summary>[满]：把这个敌人喂到本轮上限（池子不够就喂到池子空）。</summary>
        public Godot.Collections.Dictionary CampaignAllocateFill(int handle, int index)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            bool ok = session.AllocateFill(index);
            return AllocationDictWith(session, ok, index, 0);
        }

        /// <summary>
        /// BATON_H1：「全部分配」—— 只要目标存活，就把剩余全部点数无条件堆给它（允许任意溢出）。
        /// 界面只调这一个入口，绝不自己算 `min(remaining, hp)`。
        /// </summary>
        public Godot.Collections.Dictionary CampaignAllocateDump(int handle, int index)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            bool ok = session.AllocateDump(index);
            return AllocationDictWith(session, ok, index, 0);
        }

        /// <summary>「整团」：把剩下的点数据灌满所有存活敌人（拖整团光点走这条）。</summary>
        public Godot.Collections.Dictionary CampaignAllocateAll(int handle)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            session.AllocateFillAll();
            return AllocationDictWith(session, true, -1, 0);
        }

        public Godot.Collections.Dictionary CampaignAllocateClear(int handle)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            session.AllocateClear();
            return AllocationDictWith(session, true, -1, 0);
        }

        /// <summary>
        /// 确认结算：先扣格挡再扣血 → 阵亡标记 → 全灭即整场胜利。
        /// 返回 `{ ok, reason, applied:[{index,id,requested,block_absorbed,hp_lost,hp_after,alive,killed}] }`
        /// 并附整份 InfoDict（`info`），失败时状态**一点不改**。
        /// </summary>
        public Godot.Collections.Dictionary CampaignConfirmAllocation(int handle)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            AllocationResult res = session.ConfirmAllocation();
            return AllocationResultDict(session, res);
        }

        /// <summary>
        /// BATON_14：分批点杀 —— 只发射某一名敌人已锁定的那 N 颗（不要求池子分完）。
        /// 返回结构与整轮确认一致；剩余点数/其他敌人的草稿原样保留。
        /// </summary>
        public Godot.Collections.Dictionary CampaignConfirmAllocationBatch(int handle, int index)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            AllocationResult res = session.ConfirmAllocationBatch(index);
            return AllocationResultDict(session, res);
        }

        /// <summary>
        /// **截图/自检专用**：直接进入分伤草稿态（不跑战斗），给右侧三格分配器一个真实草稿。
        /// 正式玩法只从「战斗收场」进入分伤；这里只是省掉一轮战斗的等待。
        /// </summary>
        public Godot.Collections.Dictionary CampaignDebugAllocation(int handle, int pool)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            if (!session.DebugEnterAllocation(pool))
                return Err("无法进入分伤：没有存活敌人或草稿创建失败");
            return InfoDict(session);
        }

        /// <summary>
        /// 指定废除（坚毅+）：浮层里点一张手牌 → 移入废牌堆。token 不在待选清单里 → 拒绝。
        /// </summary>
        public Godot.Collections.Dictionary CampaignAbolishChoose(int handle, string token)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            bool ok = session.ChooseAbolish(token);
            var dict = InfoDict(session);
            dict["ok"] = ok;
            dict["chosen"] = token ?? "";
            return dict;
        }

        /// <summary>
        /// 无头/自动：确定性 AI 瞬时分完（优先集火残血 + 高威胁）。</summary>
        public Godot.Collections.Dictionary CampaignAllocateAuto(int handle)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            AllocationResult res = session.AutoConfirmAllocation();
            return AllocationResultDict(session, res);
        }

        /// <summary>
        /// **截图/自检专用**：往当前这场战斗的敌方阵线立 `count` 座防御塔
        /// （走的是生产路径 <see cref="BattleSession.SpawnEnemyTowers"/>，只是绕开意图抽取）。
        /// 正式玩法永远不会调它 —— defend 意图自己就会立塔。
        /// </summary>
        public Godot.Collections.Dictionary CampaignSpawnEnemyTowers(int handle, int count)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            if (session.Battle == null) return Err("当前没有战斗");
            int n = Math.Clamp(count, 1, 6);
            var plan = new EnemyWavePlan();
            plan.Towers.Add(new EnemyTowerSpawn
            {
                Unit = "enemy_defense_tower",
                Count = n,
                Star = 1,
                OwnerId = "debug",
            });
            plan.TowerCount = n;
            LevelDef level = session.Arena != null ? session.Arena.Level : null;
            int made = BattleSession.SpawnEnemyTowers(session.Battle, plan, level, session.Tuning, session.Arena);
            return new Godot.Collections.Dictionary
            {
                { "ok", made > 0 },
                { "made", made },
                { "snapshot", BattleSnapshot(handle) },
            };
        }

        /// <summary>
        /// 敌人意图的一次性演出事件（战斗开场那一下的盾/强化/负面图标）：
        /// 队列在 Model 侧排空，表现层每帧取一次。
        /// </summary>
        public Godot.Collections.Dictionary CampaignDrainIntentFx(int handle)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            var arr = new Godot.Collections.Array();
            if (session.Enemies != null)
            {
                foreach (EnemyIntentEvent e in session.Enemies.DrainEvents())
                {
                    arr.Add(new Godot.Collections.Dictionary
                    {
                        { "kind", e.Kind },
                        { "enemy_id", e.EnemyId },
                        { "name_key", e.NameKey },
                        { "intent_id", e.IntentId },
                        { "text_key", e.TextKey },
                        { "icon", e.IconPath },
                        { "color", e.Color },
                        { "value", e.Value },
                        { "round", e.Round },
                    });
                }
            }
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "events", arr },
            };
        }

        private Godot.Collections.Dictionary AllocationDictWith(CampaignSession session, bool ok, int index, int amount)
        {
            CampaignInfo st = session.State();
            return new Godot.Collections.Dictionary
            {
                { "ok", ok },
                { "index", index },
                { "amount", amount },
                { "reason", st.Allocation != null ? st.Allocation.Reason : "no_draft" },
                { "pool", st.Allocation != null ? st.Allocation.Pool : 0 },
                { "allocated", st.Allocation != null ? st.Allocation.Allocated : 0 },
                { "remaining", st.Allocation != null ? st.Allocation.Remaining : 0 },
                { "pending", st.Allocation != null && st.Allocation.Pending },
                { "allocation", AllocationDict(st.Allocation) },
                { "enemies", EnemiesArray(st.Enemies) },
            };
        }

        private Godot.Collections.Dictionary AllocationResultDict(CampaignSession session, AllocationResult res)
        {
            var applied = new Godot.Collections.Array();
            if (res != null && res.Hits != null)
            {
                foreach (AllocationHit h in res.Hits)
                {
                    applied.Add(new Godot.Collections.Dictionary
                    {
                        { "index", h.Index },
                        { "id", h.EnemyId },
                        { "requested", h.Requested },
                        { "block_absorbed", h.BlockAbsorbed },
                        { "hp_lost", h.HpLost },
                        { "hp_before", h.HpBefore },
                        { "hp_after", h.HpAfter },
                        { "block_before", h.BlockBefore },
                        { "block_after", h.BlockAfter },
                        { "killed", h.Killed },
                    });
                }
            }
            CampaignInfo st = session.State();
            return new Godot.Collections.Dictionary
            {
                { "ok", res != null && res.Ok },
                { "reason", res != null ? res.Reason : "null" },
                { "applied", applied },
                { "total_applied", res != null ? res.TotalApplied : 0 },
                { "killed", res != null ? res.KilledCount : 0 },
                { "all_dead", session.AllEnemiesDead },
                { "outcome", st.Outcome },
                { "allocation_summary", session.AllocationSummary },
                { "info", InfoDict(session) },
            };
        }

        /// <summary>
        /// 建筑事件队列（天降落子 / 升星金光的唯一来源）：
        /// `kind` = placed / upgraded，`col/row` 是 5×4 棋盘逻辑坐标，`id` = 建筑 id，`star` = 星级。
        /// </summary>
        public Godot.Collections.Dictionary CampaignBoardEvents(int handle)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            var events = new Godot.Collections.Array();
            foreach (BoardEvent e in session.Board.DrainEvents())
            {
                events.Add(new Godot.Collections.Dictionary
                {
                    { "kind", e.Kind },
                    { "tile", e.Tile },
                    { "col", e.Col },
                    { "row", e.Row },
                    { "id", e.DefId },
                    { "star", e.Star },
                    { "planning", e.PlanningIndex },
                });
            }
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "events", events },
            };
        }

        private static Godot.Collections.Dictionary Err(string msg)
        {
            return new Godot.Collections.Dictionary
            {
                { "ok", false },
                { "error", msg },
            };
        }

        private static Godot.Collections.Dictionary InfoDict(CampaignSession session)
        {
            CampaignInfo st = session.State();
            var cards = new Godot.Collections.Array();
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "phase", st.Phase },
                { "round_kind", st.RoundKind },
                { "round_index", st.RoundIndex },
                { "rounds_played", st.RoundsPlayed },
                { "planning_index", st.PlanningIndex },
                { "cp", st.Cp },
                { "cp_start", st.CpStart },
                { "cp_cap", st.CpCap },
                { "cp_cap_bonus", st.CpCapBonus },
                { "cp_cap_effective", st.CpCap + st.CpCapBonus },
                // BATON_06PD：抢劫金币账本 / 退赃 / 强盗 CP 惩罚（下一轮预览用）
                { "player_gold", session.PlayerGold },
                { "robbery_refund_ready", session.RobberyRefundReady },
                { "robbery_refund_claimed", session.RobberyRefundClaimed },
                { "enemy_next_cp_penalty", session.Enemies != null ? session.Enemies.NextRoundCpPenalty : 0 },
                { "cp_next_preview", Math.Max(0, st.CpStart + st.CpCapBonus -
                    (session.Enemies != null ? session.Enemies.NextRoundCpPenalty : 0)) },
                { "extra_draw", st.ExtraDraw },
                { "army_pop", st.ArmyPop },
                { "live_army_pop", st.LiveArmyPop },
                { "merge_cards", st.MergeCards },
                { "army_units", st.ArmyUnits },
                { "planned_towers", st.PlannedTowers },
                { "planned_tower_marks", TowerMarksArray(st.PlannedTowerMarks) },
                { "next_fill_tile", st.NextFillTile },
                { "next_fill_col", st.NextFillCol },
                { "next_fill_row", st.NextFillRow },
                { "train_count_mult", st.TrainCountMult },
                { "draw_pile", st.DrawPile },
                { "discard_pile", st.DiscardPile },
                { "exhaust_pile", session.Match.Exhaust.Count },
                { "power_zone", session.Match.PowerZone.Count },
                { "hand_count", st.HandCount },
                { "opening_draw", st.OpeningDraw },
                { "round_draw", st.RoundDraw },
                { "hand_max", st.HandMax },
                { "retain_unused_normal_cards", st.RetainUnusedNormalCards },
                { "manual_discard", st.ManualDiscard },
                { "hand", ToGodotArray(st.Hand) },
                { "hand_cards", HandCardsArray(st.HandCards) },
                // CAMP_REFORGE_06A：手牌来源与 hand 一一对应（draw / reshuffle）；保留牌沿用原来源
                { "hand_sources", ToGodotArray(st.HandSources) },
                { "reshuffle_count", st.ReshuffleThisRound },
                { "enemy_comp", ToGodotArray(st.EnemyComp) },
                { "train_cards", cards },
                { "log", ToGodotArray(st.Log) },
                { "outcome", st.Outcome },
                { "player_base_hp", st.PlayerBaseHp },
                { "enemy_base_hp", st.EnemyBaseHp },
                { "defeat_record", st.DefeatRecord },
                // ---- 2026-11-28 第 5 棒：多敌人本体 / 意图 / 分伤 ----
                { "enemies", EnemiesArray(st.Enemies) },
                { "allocation", AllocationDict(st.Allocation) },
                { "allocation_summary", session.AllocationSummary },
                // ---- 2026-12-05 BATON_9：玩家本体 Buff/Debuff（规划/战斗期都可查看）----
                { "player_statuses", StatusArray(st.PlayerStatuses) },
                { "player_status_summary", StatusCatalog.Describe(st.PlayerStatuses) },
                // ---- 2026-12-06 BATON_12：永久牌 / 指定废除 / 下回合负面 ----
                { "permanent_cards", ToGodotArray(st.PermanentCards) },
                { "permanent_count", st.PermanentCards.Count },
                { "abolish_choice", AbolishChoiceDict(st.AbolishChoice) },
                { "pending_debuffs", session.Enemies != null ? session.Enemies.PendingDebuffCount : 0 },
                { "plunder_pending", session.Enemies != null ? session.Enemies.PendingPlunder : 0 },
            };
        }

        /// <summary>
        /// 规划期迷你防御塔摆位（世界米）：表现层照着立模型 —— 位置与 `×N` 角标全部由
        /// <see cref="PlanningTowerPreview"/> 算好，GDScript 不自己推格子几何。
        /// </summary>
        private static Godot.Collections.Array TowerMarksArray(List<TowerPreviewMark> marks)
        {
            var arr = new Godot.Collections.Array();
            if (marks == null) return arr;
            for (int i = 0; i < marks.Count; i++)
            {
                TowerPreviewMark m = marks[i];
                arr.Add(new Godot.Collections.Dictionary
                {
                    { "tile", m.Tile },
                    { "index", m.Index },
                    { "unit_id", m.UnitId },
                    { "star", m.Star },
                    { "x", m.X },
                    { "z", m.Z },
                    { "badge", m.Badge },
                });
            }
            return arr;
        }

        /// <summary>
        /// 敌人本体栏的唯一数据源：名字给 i18n key（`name_key`），头像给 SVG 路径，
        /// 意图给六型 + 图标 + 颜色 + 标题模板 key + 占位参数 —— 界面不推任何规则。
        /// </summary>
        /// <summary>指定废除浮层（null = 没有浮层；界面据此显隐 HandCardPicker）。</summary>
        private static Godot.Collections.Dictionary AbolishChoiceDict(AbolishChoiceInfo info)
        {
            var dict = new Godot.Collections.Dictionary();
            if (info == null) return dict;
            dict["pending"] = true;
            dict["source_card_id"] = info.SourceCardId;
            dict["tokens"] = ToGodotArray(info.Tokens);
            dict["card_ids"] = ToGodotArray(info.CardIds);
            return dict;
        }

        private static Godot.Collections.Array EnemiesArray(List<EnemyBodyInfo> list)        {
            var arr = new Godot.Collections.Array();
            if (list == null) return arr;
            for (int i = 0; i < list.Count; i++)
            {
                EnemyBodyInfo e = list[i];
                var row = new Godot.Collections.Dictionary
                {
                    { "index", e.Index },
                    { "id", e.Id },
                    { "name_key", e.NameKey },
                    { "portrait", e.Portrait },
                    { "faction", e.Faction },
                    { "desc_key", e.DescKey },
                    { "defeat_bubble_key", e.DefeatBubbleKey },
                    { "hp", e.Hp },
                    { "max_hp", e.MaxHp },
                    { "block", e.Block },
                    { "block_cap", e.BlockCap },
                    { "threat", e.Threat },
                    { "alive", e.Alive },
                    { "statuses", StatusArray(e.Statuses) },
                };
                if (e.Intent != null)
                {
                    var squads = new Godot.Collections.Array();
                    for (int k = 0; k < e.Intent.Squads.Count; k++)
                    {
                        WaveSquad sq = e.Intent.Squads[k];
                        squads.Add(new Godot.Collections.Dictionary
                        {
                            { "unit", sq.Unit },
                            { "count", sq.Count },
                            { "star", sq.Star },
                        });
                    }
                    // 2026-12-05 BATON_5：结构化载荷 + 定性枚举 + 两套文案 key。
                    var categories = new Godot.Collections.Array();
                    for (int k = 0; k < e.Intent.Categories.Count; k++)
                        categories.Add(e.Intent.Categories[k]);
                    var spawnUnits = new Godot.Collections.Array();
                    for (int k = 0; k < e.Intent.SpawnUnits.Count; k++)
                    {
                        EnemyIntentSpawn sp = e.Intent.SpawnUnits[k];
                        spawnUnits.Add(new Godot.Collections.Dictionary
                        {
                            { "unit_id", sp.UnitId },
                            { "count", sp.Count },
                            { "star", sp.Star },
                        });
                    }
                    var spawnTowers = new Godot.Collections.Array();
                    for (int k = 0; k < e.Intent.SpawnTowers.Count; k++)
                    {
                        EnemyIntentSpawn sp = e.Intent.SpawnTowers[k];
                        spawnTowers.Add(new Godot.Collections.Dictionary
                        {
                            { "unit_id", sp.UnitId },
                            { "count", sp.Count },
                            { "star", sp.Star },
                        });
                    }
                    var statuses = new Godot.Collections.Array();
                    for (int k = 0; k < e.Intent.ApplyStatuses.Count; k++)
                    {
                        EnemyIntentStatus st = e.Intent.ApplyStatuses[k];
                        statuses.Add(new Godot.Collections.Dictionary
                        {
                            { "status_id", st.StatusId },
                            { "stacks", st.Stacks },
                            { "target", st.Target },
                            { "scope", st.Scope },
                        });
                    }
                    row["intent"] = new Godot.Collections.Dictionary
                    {
                        { "id", e.Intent.IntentId },
                        { "intent_name_key", e.Intent.IntentNameKey },
                        { "type", e.Intent.Type },
                        { "icon", e.Intent.IconPath },
                        { "color", e.Intent.Color },
                        { "text_key", e.Intent.TextKey },
                        { "desc_key", e.Intent.DescKey },
                        { "bubble_text_key", e.Intent.BubbleTextKey },
                        { "action_desc_key", e.Intent.ActionDescKey },
                        { "categories", categories },
                        { "spawn_units", spawnUnits },
                        { "spawn_towers", spawnTowers },
                        { "apply_statuses", statuses },
                        { "value", e.Intent.Value },
                        { "magic_ranged", e.MagicRanged },
                        { "attack_population", e.AttackPopulation },
                        { "fortification_count", e.FortificationCount },
                        { "attack_count", e.Intent.AttackCount },
                        { "block", e.Intent.Block },
                        { "towers", e.Intent.TowerCount },
                        { "tower_unit", e.Intent.TowerUnit },
                        { "buff_status", e.Intent.BuffStatus },
                        { "buff_stacks", e.Intent.BuffStacks },
                        { "buff_scope", e.Intent.BuffScope },
                        { "debuff_status", e.Intent.DebuffStatus },
                        { "debuff_stacks", e.Intent.DebuffStacks },
                        { "params", PlainToGodotDict(e.Intent.Params) },
                        { "squads", squads },
                        { "summary", e.Intent.Summary },
                    };
                }
                else
                {
                    row["intent"] = new Godot.Collections.Dictionary();
                }
                arr.Add(row);
            }
            return arr;
        }

        /// <summary>分伤面板的唯一数据源（null = 不在分伤态）。</summary>
        private static Godot.Collections.Dictionary AllocationDict(AllocationInfo info)
        {
            if (info == null) return new Godot.Collections.Dictionary();
            var rows = new Godot.Collections.Array();
            for (int i = 0; i < info.Rows.Count; i++)
            {
                AllocationRowInfo r = info.Rows[i];
                rows.Add(new Godot.Collections.Dictionary
                {
                    { "index", r.Index },
                    { "id", r.Id },
                    { "name_key", r.NameKey },
                    { "amount", r.Amount },
                    { "cap", r.Cap },
                    { "hp", r.Hp },
                    { "max_hp", r.MaxHp },
                    { "block", r.Block },
                    { "alive", r.Alive },
                    // BATON_06PD：alert 减伤后的精确预览（分配器实时显示用）
                    { "effective_amount", r.EffectiveAmount },
                    { "preview_hp", r.PreviewHp },
                    { "alert_active", r.AlertActive },
                });
            }
            return new Godot.Collections.Dictionary
            {
                { "pending", info.Pending },
                { "pool", info.Pool },
                { "allocated", info.Allocated },
                { "remaining", info.Remaining },
                { "can_confirm", info.CanConfirm },
                { "reason", info.Reason },
                { "rows", rows },
            };
        }

        private static Godot.Collections.Dictionary PlainToGodotDict(Dictionary<string, object> src)
        {
            var d = new Godot.Collections.Dictionary();
            if (src == null) return d;
            foreach (var kv in src)
            {
                object v = kv.Value;
                if (v is int n) d[kv.Key] = n;
                else if (v is double db) d[kv.Key] = db;
                else d[kv.Key] = v != null ? v.ToString() : "";
            }
            return d;
        }

        /// <summary>
        /// 推进一场战斗。**返回值里带这一帧的伤害跳字事件**（队列在 Model 侧排空）：
        /// `events[]` = { target_id, amount, feedback, x, z, lethal, t }，
        /// feedback 只有四个值：crit_or_counter（红）/ resisted（白）/ normal / miss。
        /// </summary>
        public Godot.Collections.Dictionary BattleStep(int handle, double dt)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            session.Battle.Step(dt);
            var events = new Godot.Collections.Array();
            foreach (HitEvent e in session.Battle.DrainHits())
            {
                events.Add(new Godot.Collections.Dictionary
                {
                    { "source_id", e.SourceId },
                    { "source_unit_id", e.SourceUnitId },
                    { "source_is_tower", e.SourceIsTower },
                    { "target_id", e.TargetId },
                    { "amount", e.Amount },
                    { "feedback", e.Feedback },
                    { "x", e.X },
                    { "z", e.Z },
                    { "lethal", e.Lethal },
                    { "t", e.T },
                });
            }
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "time", Math.Round(session.Battle.Time * 100.0) / 100.0 },
                { "finished", session.Battle.Finished },
                { "outcome", session.Battle.Outcome },
                { "events", events },
                { "events_dropped", session.Battle.HitsDropped },
            };
        }

        /// <summary>
        /// 战斗快照（世界坐标，米）。一名单兵一条：
        /// `state` = march / fight / hold / dead，`state_age` = 该状态已持续秒数，
        /// `moving` = 本 tick 是否真的位移。表现层**只按这三个字段切动画**。
        /// </summary>
        public Godot.Collections.Dictionary BattleSnapshot(int handle)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            return PackBattle(session.Battle.View());
        }

        public Godot.Collections.Dictionary FastForwardBattle(int handle)
        {
            var final = Session(handle)?.FastForwardCurrentBattleToSettlement();
            return final == null ? Err("not_executing") : PackBattle(final);
        }

        private Godot.Collections.Dictionary PackBattle(BattleView view)
        {
            var units = new Godot.Collections.Array();
            foreach (UnitView u in view.Units)
            {
                units.Add(new Godot.Collections.Dictionary
                {
                    { "id", u.Id },
                    { "side", u.Side },
                    { "unit_id", u.UnitId },
                    { "display_name", u.DisplayName },
                    { "star", u.Star },
                    { "x", u.X },
                    { "z", u.Z },
                    { "heading", u.Heading },
                    { "hp", u.Hp },
                    { "max_hp", u.MaxHp },
                    { "alive", u.Alive },
                    { "order", u.Order },
                    { "target_id", u.TargetUnit },
                    { "radius", u.Radius },
                    { "move_speed", u.MoveSpeed },
                    { "kills", u.Kills },
                    { "damage_dealt", u.DamageDealt },
                    { "spawn_tile", u.SpawnTile },
                    { "source_building", u.SourceBuilding },
                    { "state", u.State },
                    { "state_age", u.StateAge },
                    { "moving", u.Moving },
                    { "age", u.Age },
                    { "is_guard", u.IsGuard },
                    { "tier", u.Tier },
                    { "is_tower", u.IsTower },
                    { "tower_owner", u.TowerOwner },
                    { "body_radius", u.BodyRadius },
                    { "attack_remaining", u.AttackRemaining },
                    { "attack_sequence", u.AttackSequence },
                    { "active_vfx", u.ActiveVfx },
                    { "charging", u.Charging },
                    { "attack_cooldown", u.AttackCooldown },
                    { "attack_speed", StatusMath.AttacksPerSecond(u.AttackCooldown) },
                    { "base_attack_speed", StatusMath.AttacksPerSecond(u.BaseAttackCooldown) },
                    { "attack_value", u.AttackValue },
                    { "armor_value", u.ArmorValue },
                    { "base_attack_value", u.BaseAttackValue },
                    { "base_armor_value", u.BaseArmorValue },
                    { "base_attack_cooldown", u.BaseAttackCooldown },
                    { "attack_range_m", u.AttackRange },
                    { "projectile", u.Projectile },
                    { "attack_type_name", u.AttackTypeName },
                    { "armor_type_name", u.ArmorTypeName },
                    { "statuses", StatusArray(u.Statuses) },
                    { "status_text", u.StatusText },
                    { "talents", TalentArray(u.Talents) },
                    { "talent_text", u.TalentText },
                    // BATON_E：控制矩阵（情报卡第二段 / 截图断言读这些）
                    { "control_statuses", CcArray(u.ControlStatuses) },
                    { "status_immune", u.StatusImmune },
                    { "control_text", u.ControlText },
                    { "move_speed_mult", u.MoveSpeedMult },
                    { "attack_speed_mult", u.AttackSpeedMult },
                });
            }
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "time", view.Time },
                { "finished", view.Finished },
                { "outcome", view.Outcome },
                { "phase", view.Phase },
                { "countdown_left", view.CountdownLeft },
                { "countdown_step", view.CountdownStep },
                { "player_hp", view.PlayerBaseHp },
                { "player_hp_max", view.PlayerBaseHpMax },
                { "enemy_hp", view.EnemyBaseHp },
                { "enemy_hp_max", view.EnemyBaseHpMax },
                { "units", units },
                { "stats", StatsDict(view.Stats) },
            };
        }

        /// <summary>
        /// 状态表自检（`Content/data/status_effects.json`）：字段完整性 + 非法 status_id 拦截。
        /// `illegal_blocked = true` 表示"未注册的 id 一定被拒"这条闸真的在。
        /// </summary>
        public Godot.Collections.Dictionary StatusValidate(Godot.Collections.Dictionary statusDict)
        {
            var notes = new List<string>();
            var cat = StatusCatalog.FromDict(ToPlainDict(statusDict), notes);
            var errors = new List<string>(notes);
            errors.AddRange(cat.Validate());
            var rows = new Godot.Collections.Array();
            foreach (StatusDef d in cat.All)
            {
                var costs = new Godot.Collections.Array();
                rows.Add(new Godot.Collections.Dictionary
                {
                    { "id", d.Id },
                    { "i18n_name", d.I18nName },
                    { "icon_path", d.IconPath },
                    { "badge_color", d.BadgeColor },
                    { "border_color", d.BorderColor },
                    { "is_debuff", d.IsDebuff },
                    { "show_stacks", d.ShowStacks },
                    { "enabled", d.Enabled },
                    { "trigger", d.Trigger },
                    { "field", d.Field },
                    { "sides", d.Sides },
                    { "stacks", d.Stacks },
                    { "kind", d.Kind },
                    { "combat_slot", d.CombatSlot },
                    { "polarity", d.Polarity },
                    { "attack_add", d.AttackAdd },
                    { "armor_add", d.ArmorAdd },
                });
            }
            string first = cat.All.Count > 0 ? cat.All[0].Id : "";
            bool knownOk = first.Length == 0 || cat.IsValidId(first);
            bool unknownRejected = !cat.IsValidId("no_such_status__probe");
            return new Godot.Collections.Dictionary
            {
                { "ok", errors.Count == 0 && knownOk && unknownRejected },
                { "count", cat.Count },
                { "errors", ToGodotArray(errors) },
                { "rows", rows },
                { "illegal_blocked", unknownRejected && knownOk },
            };
        }

        /// <summary>
        /// 天赋表自检（`Content/data/talents.json`）：字段完整性 + 非法 talent_id 拦截。
        /// `illegal_blocked=true` = "未注册/禁用 id 一定被拒"这条闸真的在。
        /// </summary>
        public Godot.Collections.Dictionary TalentValidate(Godot.Collections.Dictionary talentDict)
        {
            var notes = new List<string>();
            var cat = TalentCatalog.FromDict(ToPlainDict(talentDict), notes);
            var errors = new List<string>(notes);
            errors.AddRange(cat.Validate());
            var rows = new Godot.Collections.Array();
            foreach (TalentDef d in cat.All)
            {
                rows.Add(new Godot.Collections.Dictionary
                {
                    { "id", d.Id },
                    { "i18n_name", d.I18nName },
                    { "icon_path", d.IconPath },
                    { "badge_color", d.BadgeColor },
                    { "border_color", d.BorderColor },
                    { "is_debuff", d.IsDebuff },
                    { "enabled", d.Enabled },
                });
            }
            string first = cat.All.Count > 0 ? cat.All[0].Id : "";
            bool knownOk = first.Length == 0 || cat.IsValidId(first) || !cat.Get(first).Enabled;
            bool unknownRejected = !cat.IsValidId("no_such_talent__probe");
            return new Godot.Collections.Dictionary
            {
                { "ok", errors.Count == 0 && unknownRejected },
                { "count", cat.Count },
                { "errors", ToGodotArray(errors) },
                { "rows", rows },
                { "illegal_blocked", unknownRejected },
                { "known_ok", knownOk },
            };
        }

        /// <summary>
        /// 费用探针（3 CP 经济自检的唯一读数口）：给 planning.json（可带一份 star_cost_mult 覆盖），
        /// 返回每张牌 1/2/3 星的真实费用 —— 计算全部走 <see cref="PlanningConfig.CostForStar"/>，桥不重算。
        /// `starMultOverride` 传空数组 = 用表里的值；传 [1,9,9] 就是反向验错（看封顶有没有生效）。
        /// </summary>
        public Godot.Collections.Dictionary PlanningCostProbe(
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Array starMultOverride)
        {
            var notes = new List<string>();
            var cfg = PlanningConfig.FromDict(ToPlainDict(planningDict), null, notes);
            if (starMultOverride != null && starMultOverride.Count > 0)
            {
                var mult = new double[starMultOverride.Count];
                for (int i = 0; i < starMultOverride.Count; i++)
                    mult[i] = starMultOverride[i].AsDouble();
                cfg.StarCostMult = mult;
            }
            var rows = new Godot.Collections.Array();
            int maxRestored = 0;
            foreach (var kv in cfg.Cards)
            {
                CardDef c = kv.Value;
                var costs = new Godot.Collections.Array();
                int maxCost = 0;
                for (int star = 1; star <= Math.Max(cfg.MaxStar, 1); star++)
                {
                    int v = cfg.CostForStar(c.CostCp, star);
                    costs.Add(v);
                    if (v > maxCost) maxCost = v;
                    if (c.Kind == CardKind.Build && v > maxRestored) maxRestored = v;
                }
                rows.Add(new Godot.Collections.Dictionary
                {
                    { "id", c.Id },
                    { "type", c.CardType },
                    { "base_cost", c.CostCp },
                    { "costs", costs },
                    { "max_cost", maxCost },
                });
            }
            return new Godot.Collections.Dictionary
            {
                { "ok", notes.Count == 0 },
                { "errors", ToGodotArray(notes) },
                { "cp_start", cfg.CpStart },
                { "cp_per_planning", cfg.CpPerPlanning },
                { "cp_cap", cfg.CpCap },
                { "max_restored_build_cost", maxRestored },
                { "rows", rows },
            };
        }

        private static Godot.Collections.Array StatusArray(List<ActiveStatus> list)
        {
            var arr = new Godot.Collections.Array();
            if (list == null) return arr;
            foreach (ActiveStatus st in list)
            {
                arr.Add(new Godot.Collections.Dictionary
                {
                    { "id", st.StatusId },
                    { "stacks", st.Stacks },
                });
            }
            return arr;
        }

        /// <summary>天赋数组（id + 层数）：血条正下方的天赋栏只读这一份。</summary>
        private static Godot.Collections.Array TalentArray(List<ActiveTalent> list)
        {
            var arr = new Godot.Collections.Array();
            if (list == null) return arr;
            foreach (ActiveTalent t in list)
            {
                arr.Add(new Godot.Collections.Dictionary
                {
                    { "id", t.TalentId },
                    { "stacks", t.Stacks },
                });
            }
            return arr;
        }

        /// <summary>
        /// BATON_E 控制/皮相状态数组：情报卡「单位专属」那一段只读这一份。
        /// key 优先用皮相（雷霆一击），否则用控制类型（stun/slow/...）。
        /// </summary>
        private static Godot.Collections.Array CcArray(List<UnitCcView> list)
        {
            var arr = new Godot.Collections.Array();
            if (list == null) return arr;
            foreach (UnitCcView c in list)
            {
                arr.Add(new Godot.Collections.Dictionary
                {
                    { "key", c.Key },
                    { "cc_type", c.CcType },
                    { "icon_key", c.IconKey },
                    { "remaining", c.Remaining },
                    { "is_skin", c.IsSkin },
                    { "factor", c.Factor },
                });
            }
            return arr;
        }

        /// <summary>手牌实例数组（token + 卡面数据）：UI 用它画卡，token 用来回调 Model。</summary>
        private static Godot.Collections.Array HandCardsArray(List<HandCardEntry> cards)
        {
            var arr = new Godot.Collections.Array();
            foreach (HandCardEntry c in cards)
            {
                arr.Add(new Godot.Collections.Dictionary
                {
                    { "token", c.Token },
                    { "card_id", c.CardId },
                    { "display_name", c.DisplayName },
                    { "name_key", c.NameKey },
                    { "desc_key", c.DescKey },
                    { "rarity", c.Rarity },
                    { "permanent", c.Permanent },
                    { "upgraded", c.Upgraded },
                    { "abolish", c.Abolish },
                    { "card_type", c.CardType },
                    { "lifecycle", c.Lifecycle },
                    { "ethereal", c.Ethereal },
                    { "unit_id", c.UnitId },
                    { "unit_name", c.UnitName },
                    { "required_tile_strategy", c.RequiredTileStrategy },
                    { "towers", c.Towers },
                    { "building_id", c.BuildingId },
                    { "target_tag", c.TargetTag },
                    { "target_mode", c.TargetMode },
                    { "star", c.Star },
                    { "cost_cp", c.CostCp },
                    { "units", c.Units },
                    { "cells", c.Cells },
                    { "in_hand", c.InHand },
                    { "available", c.Available },
                    { "free_this_turn", c.FreeThisTurn },
                    { "reason", c.Reason },
                    { "reject_code", c.Code },
                    { "stack_tile", c.StackTile },
                    { "enchantment_id", c.EnchantmentId },
                    { "enchantment_name_key", c.EnchantNameKey },
                    { "enchantment_desc_key", c.EnchantDescKey },
                    { "enchantment_icon", c.EnchantIcon },
                    { "enchantment_effect", c.EnchantEffect },
                    // BATON_05B：卡面独立动作标签 + 语义关键词（全部来自 Model/Planning/CardSemantics.cs）
                    { "action_tag", c.ActionTag },
                    { "keywords", ToGodotArray(c.Keywords) },
                });
            }
            return arr;
        }

        private static Godot.Collections.Dictionary StatsDict(BattleStats st)
        {
            if (st == null) return new Godot.Collections.Dictionary();
            return new Godot.Collections.Dictionary
            {
                { "player_damage", st.PlayerDamage },
                { "enemy_damage", st.EnemyDamage },
                { "player_kills", st.PlayerKills },
                { "enemy_kills", st.EnemyKills },
                { "player_units_lost", st.PlayerUnitsLost },
                { "enemy_units_lost", st.EnemyUnitsLost },
                { "player_units_spawned", st.PlayerUnitsSpawned },
                { "enemy_units_spawned", st.EnemyUnitsSpawned },
                { "stuck_events", st.StuckEvents },
                { "repaths", st.Repaths },
                { "path_length", st.AvgPathLength },
                { "first_contact", st.FirstContactSecond },
                { "feedback_crit_or_counter", st.FeedbackCritOrCounter },
                { "feedback_resisted", st.FeedbackResisted },
                { "feedback_normal", st.FeedbackNormal },
                { "feedback_miss", st.FeedbackMiss },
                { "player_by_unit", UnitStatsDict(st.PlayerByUnit) },
                { "enemy_by_unit", UnitStatsDict(st.EnemyByUnit) },
            };
        }

        private static Godot.Collections.Dictionary UnitStatsDict(Dictionary<string, UnitStat> map)
        {
            var d = new Godot.Collections.Dictionary();
            foreach (var kv in map)
            {
                d[kv.Key] = new Godot.Collections.Dictionary
                {
                    { "units", kv.Value.Units },
                    { "kills", kv.Value.Kills },
                    { "losses", kv.Value.Losses },
                    { "damage", kv.Value.Damage },
                    { "dps_unit", kv.Value.DpsPerUnit },
                };
            }
            return d;
        }

        /// <summary>点选一名单兵（世界米）。side -1 = 不限；返回 unit id，-1 = 没点到。</summary>
        public int BattlePickWorld(int handle, double worldX, double worldZ, int side, double slack)
        {
            var session = Session(handle);
            if (session == null) return -1;
            return session.Battle.PickUnit(worldX, worldZ, side, slack);
        }

        /// <summary>
        /// 给某名单兵挂一条状态（**测试/遗物钩子**；界面没有这个入口）。
        /// 未注册 id 返回 false 且不改状态 —— 表现层不许自己编状态。
        /// </summary>
        /// <summary>
        /// **施加上一条控制**（BATON_E，调试/截图/自检用）：走战斗内核唯一入口
        /// <see cref="BattleSim.ApplyControl"/>，返回结论字典（是否生效 / 被免疫 / 叠加 / 刷新）。
        /// </summary>
        public Godot.Collections.Dictionary BattleApplyControl(int handle, int unitId,
            string ccType, string sourceSkillId, double seconds, double factor,
            string channel = "dual_speed", string skinId = "")
        {
            CampaignSession session = Session(handle);
            if (session == null) return Err("会话已失效");
            var inst = new ControlInstance
            {
                CcType = ccType ?? "",
                SourceSkillId = sourceSkillId ?? "",
                SourceUnitId = unitId,
                Duration = Math.Max(seconds, 0.0),
                Remaining = Math.Max(seconds, 0.0),
                Factor = factor > 0.0 ? factor : 1.0,
                Channel = string.IsNullOrEmpty(channel) ? SlowChannels.DualSpeed : channel,
            };
            inst.Skin.SkinId = skinId ?? "";
            ControlApplyResult r = session.Battle.ApplyControl(unitId, inst);
            return new Godot.Collections.Dictionary
            {
                { "ok", r.Applied },
                { "applied", r.Applied },
                { "blocked_by_immunity", r.BlockedByImmunity },
                { "duration_added", r.DurationAdded },
                { "refreshed", r.Refreshed },
                { "interrupt_actives", r.InterruptActives },
                { "probe", session.Battle.ControlProbe(unitId) },
            };
        }

        public bool BattleApplyStatus(int handle, int unitId, string statusId, int stacks = 1)
        {
            var session = Session(handle);
            if (session == null) return false;
            return session.Battle.ApplyStatus(unitId, statusId, stacks);
        }

        /// <summary>给某名单兵授予一条天赋（**测试/遗物钩子**）；未注册 id 返回 false。</summary>
        public bool BattleApplyTalent(int handle, int unitId, string talentId, int stacks = 1)
        {
            var session = Session(handle);
            if (session == null) return false;
            return session.Battle.ApplyTalent(unitId, talentId, stacks);
        }

        /// <summary>
        /// 玩家侧指令是否被白名单接受 —— **恒 false**（单兵自动接战，玩家只观察）。
        /// 保留这个入口是为了让自检能证明"通道确实关着"，不是给界面留后门。
        /// </summary>
        public bool BattlePlayerOrderAllowed(string order) => BattleSim.IsPlayerMicroOrder(order);

        /// <summary>时间倍率（1x / 2x）：只改推进速率，不改任何数值。</summary>
        public double BattleSetTimeScale(int handle, double scale)
        {
            var session = Session(handle);
            if (session == null) return 0.0;
            session.Battle.TimeScale = scale;
            return session.Battle.TimeScale;
        }

        public double BattleTimeScale(int handle)
        {
            var session = Session(handle);
            return session == null ? 0.0 : session.Battle.TimeScale;
        }

        /// <summary>直接生成一名单兵（试玩初始阵容 / 自检用）；世界米。</summary>
        public int BattleSpawn(int handle, int side, string unitId, int star, double worldX, double worldZ)
        {
            var session = Session(handle);
            if (session == null) return -1;
            return session.Battle.AddUnit(side, unitId, star, worldX, worldZ);
        }

        /// <summary>
        /// **全图自动索敌探针**（2026-12-04 BATON_04，--check 专用）：
        /// 只摆 1 名我方近战 + 1 座远处敌塔（`is_tower`），开战后按真实 `BattleSim.Step` 推进。
        ///
        /// 断言口径（检查侧只读结果，不重推规则）：
        ///   · `tower_killed` —— 塔被真的打掉（旧 bug 下恒为 false：部队停在路点不动）；
        ///   · `closing_units` —— 单位到塔的距离是否真的缩短过（证明"追过去"而不是"原地待命"）；
        ///   · `idle_seconds` —— 塔还活着时，单位速度≈0 且不在开火线的累计秒数（越接近 0 越好）。
        /// 塔用 `watchtower_bolt`（1★ 攻 1，永不为 0）保证"低攻高血"的实战口径。
        /// </summary>
        public Godot.Collections.Dictionary BattleAutoAcquireProbe(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelDict,
            Godot.Collections.Dictionary shellDict,
            Godot.Collections.Dictionary layoutDict,
            Godot.Collections.Dictionary encounterDict,
            Godot.Collections.Dictionary tuningDict,
            Godot.Collections.Dictionary statusDict,
            string unitId,
            string towerId,
            double seconds)
        {
            var notes = new List<string>();
            var rules = CombatRules.FromDict(ToPlainDict(combatDict));
            var units = UnitCatalog.FromDict(ToPlainDict(unitsDict), rules, notes);
            var planning = PlanningConfig.FromDict(ToPlainDict(planningDict), units, notes);
            var statuses = StatusCatalog.FromDict(ToPlainDict(statusDict), notes);
            var tuning = BattleTuning.FromDict(ToPlainDict(tuningDict));
            var arena = BattleArena.FromDict(
                ToPlainDict(levelDict), ToPlainDict(shellDict), ToPlainDict(layoutDict),
                ToPlainDict(encounterDict), units, ToPlainDict(tuningDict));

            var errors = new List<string>();
            errors.AddRange(notes);
            errors.AddRange(units.Validate());
            errors.AddRange(planning.Validate(units));
            errors.AddRange(arena.Validate(units));
            if (errors.Count > 0)
            {
                return new Godot.Collections.Dictionary
                {
                    { "ok", false },
                    { "errors", ToGodotArray(errors) },
                };
            }

            var sim = new BattleSim(units, rules, arena, planning, 20261204, tuning, statuses);
            sim.CollectHits = false;
            Battlefield bf = arena.Level != null ? arena.Level.Battlefield : new Battlefield();

            Vec2 unitWorld = arena.LaneToWorld(bf.DeployPlayer, 0.0);
            Vec2 towerWorld = arena.LaneToWorld(arena.EnemyBaseX, 0.0);
            int unit = sim.AddUnit(0, unitId, 1, unitWorld.X, unitWorld.Y);
            int tower = sim.AddUnit(1, towerId, 1, towerWorld.X, towerWorld.Y);
            if (unit <= 0 || tower <= 0)
            {
                return new Godot.Collections.Dictionary
                {
                    { "ok", false },
                    { "errors", ToGodotArray(new List<string> { "探针单位生成失败：" + unitId + " / " + towerId }) },
                };
            }

            // 开战：与实战同一条路 —— StartCombat 给全军下"沿自己 Z 平推"的行军令。
            sim.StartCombat();

            double startDist = 0.0;
            double minDist = double.MaxValue;
            double maxStall = 0.0;
            double stall = 0.0;
            double towerHp = -1.0;
            double movedTotal = 0.0;
            double lastX = 0.0;
            double lastZ = 0.0;
            double dt = 0.05;
            int steps = 0;
            bool sampled = false;
            bool towerSeen = false;
            bool unitSeen = false;
            bool towerKilled = false;
            bool unitAlive = true;
            double towerHpLeft = 0.0;

            while (steps * dt < seconds)
            {
                sim.Step(dt);
                steps += 1;
                BattleView view = sim.View();
                UnitView u = null;
                UnitView t = null;
                foreach (UnitView it in view.Units)
                {
                    if (it.Id == unit) u = it;
                    else if (it.Id == tower) t = it;
                }
                // 阵亡实体在快照里会被剔除（KillUnit 把 WasAlive 置 false）——
                // "上一帧还在、这一帧没了"就是被真的打掉了。
                if (t == null && towerSeen)
                {
                    towerKilled = true;
                    towerHpLeft = 0.0;
                    break;
                }
                if (u == null && unitSeen)
                {
                    unitAlive = false;
                    break;
                }
                if (u == null || t == null) continue;
                unitSeen = true;
                towerSeen = true;
                towerHpLeft = t.Hp;
                if (!sampled)
                {
                    startDist = Dist(u.X, u.Z, t.X, t.Z);
                    lastX = u.X;
                    lastZ = u.Z;
                    sampled = true;
                }
                double d = Dist(u.X, u.Z, t.X, t.Z);
                if (d < minDist) minDist = d;
                movedTotal += Dist(u.X, u.Z, lastX, lastZ);
                // "发呆" = 模型说这一 tick 没动 **且** 塔血一点没掉（站着开火不算发呆）。
                bool stalled = !u.Moving && Math.Abs(t.Hp - towerHp) < 1e-9;
                stall = stalled ? stall + dt : 0.0;
                if (stall > maxStall) maxStall = stall;
                towerHp = t.Hp;
                lastX = u.X;
                lastZ = u.Z;
                if (sim.Finished) break;
            }

            if (minDist == double.MaxValue) minDist = startDist;
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "errors", new Godot.Collections.Array() },
                { "unit_id", unitId },
                { "tower_id", towerId },
                { "seconds", Math.Round(steps * dt * 100.0) / 100.0 },
                { "sim_time", Math.Round(sim.Time * 100.0) / 100.0 },
                { "finished", sim.Finished },
                { "outcome", sim.Outcome },
                { "arena_max_x", Math.Round(arena.MaxX * 10.0) / 10.0 },
                { "enemy_base_x", Math.Round(arena.EnemyBaseX * 10.0) / 10.0 },
                { "deploy_enemy", Math.Round(bf.DeployEnemy * 10.0) / 10.0 },
                { "unit_alive", unitAlive },
                { "tower_alive", !towerKilled },
                { "tower_killed", towerKilled },
                { "tower_hp", Math.Round(Math.Max(towerHpLeft, 0.0) * 100.0) / 100.0 },
                { "start_distance_m", Math.Round(startDist * 100.0) / 100.0 },
                { "min_distance_m", Math.Round(minDist * 100.0) / 100.0 },
                { "closing_m", Math.Round((startDist - minDist) * 100.0) / 100.0 },
                { "unit_moved_m", Math.Round(movedTotal * 100.0) / 100.0 },
                { "max_stall_seconds", Math.Round(maxStall * 100.0) / 100.0 },
            };
        }

        /// <summary>lane 平面两点距离（探针内部用；与 Model 的 Dist 同口径）。</summary>
        private static double Dist(double ax, double az, double bx, double bz)
        {
            double dx = ax - bx;
            double dz = az - bz;
            return Math.Sqrt(dx * dx + dz * dz);
        }

        public Godot.Collections.Dictionary BattleDebugPath(int handle, int unitId)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            var points = new Godot.Collections.Array();
            foreach (System.Numerics.Vector2 p in session.Battle.DebugPath(unitId))
            {
                var w = session.Battle.Arena.LaneToWorld(p.X, p.Y);
                points.Add(new Godot.Collections.Dictionary { { "x", w.X }, { "z", w.Y } });
            }
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "length", session.Battle.DebugPathLength(unitId) },
                { "length_m", session.Battle.DebugPathLength(unitId) * RtsUnits.R1 },
                { "points", points },
            };
        }

        /// <summary>战场几何（格子锚点 / 脊线 / 势力区），世界米。</summary>
        public Godot.Collections.Dictionary BattleArenaInfo(int handle)
        {
            var session = Session(handle);
            if (session == null) return Err("会话已失效");
            return ArenaInfoDict(session.Arena);
        }

        private static Godot.Collections.Dictionary ArenaInfoDict(BattleArena arena)
        {
            var ridge = new Godot.Collections.Array();
            foreach (System.Numerics.Vector2 p in arena.Route.Ridge)
            {
                var w = arena.LaneToWorld(p.X, p.Y);
                ridge.Add(new Godot.Collections.Dictionary { { "x", w.X }, { "z", w.Y } });
            }
            var tiles = new Godot.Collections.Array();
            foreach (TacticalTile t in arena.Tiles)
            {
                var spawn = t.SquadSpawnAnchorWorld();
                var build = t.BuildingAnchorWorld();
                tiles.Add(new Godot.Collections.Dictionary
                {
                    { "index", t.Index },
                    { "side", t.Side },
                    { "role", t.Role },
                    { "x", t.X },
                    { "z", t.Z },
                    { "w", t.Width },
                    { "d", t.Depth },
                    { "yaw", t.YawDeg },
                    { "terrain_y", t.TerrainY },
                    { "spawn_x", spawn.X },
                    { "spawn_z", spawn.Y },
                    { "building_x", build.X },
                    { "building_z", build.Y },
                });
            }
            var playerBuildings = new Godot.Collections.Array();
            foreach (ArenaBuilding b in arena.PlayerBuildings)
            {
                playerBuildings.Add(new Godot.Collections.Dictionary
                {
                    { "tile", b.Tile },
                    { "building", b.DefId },
                    { "star", b.Star },
                    // CAMP_REFORGE_04：实例身份 + 本轮行动（表现层画微型行动标记，不做规则判断）。
                    { "building_id", b.Id },
                    { "actions_left", b.ActionsLeft },
                    { "actions_max", b.ActionsMax },
                });
            }
            var enemyBuildings = new Godot.Collections.Array();
            foreach (ArenaBuilding b in arena.EnemyBuildings)
            {
                enemyBuildings.Add(new Godot.Collections.Dictionary
                {
                    { "tile", b.Tile },
                    { "building", b.DefId },
                    { "star", b.Star },
                });
            }
            var playerBase = arena.LaneToWorld(arena.PlayerBaseX, 0.0);
            var enemyBase = arena.LaneToWorld(arena.EnemyBaseX, 0.0);
            var pZone = arena.LaneToWorld(arena.PlayerZoneEnd, 0.0);
            var eZone = arena.LaneToWorld(arena.EnemyZoneStart, 0.0);
            var min = arena.LaneToWorld(arena.MinX, arena.MinY);
            var max = arena.LaneToWorld(arena.MaxX, arena.MaxY);
            return new Godot.Collections.Dictionary
            {
                { "id", arena.Id },
                { "display_name", arena.DisplayName },
                { "player_faction", arena.PlayerFaction },
                { "enemy_faction", arena.EnemyFaction },
                { "round_seconds", arena.RoundSeconds },
                { "rounds", RoundsDict(arena) },
                { "min_x", min.X },
                { "min_z", min.Y },
                { "max_x", max.X },
                { "max_z", max.Y },
                { "player_base_x", playerBase.X },
                { "player_base_z", playerBase.Y },
                { "enemy_base_x", enemyBase.X },
                { "enemy_base_z", enemyBase.Y },
                { "player_zone_x", pZone.X },
                { "enemy_zone_x", eZone.X },
                { "player_base_tile", arena.PlayerBaseTile },
                { "enemy_base_tile", arena.EnemyBaseTile },
                { "ridge", ridge },
                { "tiles", tiles },
                { "player_buildings", playerBuildings },
                { "enemy_buildings", enemyBuildings },
            };
        }

        private static Godot.Collections.Array RoundsDict(BattleArena arena)
        {
            var arr = new Godot.Collections.Array();
            foreach (LevelRound r in arena.Rounds)
            {
                var waves = new Godot.Collections.Array();
                foreach (Wave w in r.Waves)
                {
                    int count = 0;
                    foreach (WaveSquad sq in w.Squads) count += Math.Max(sq.Count, 1);
                    waves.Add(new Godot.Collections.Dictionary { { "t", w.T }, { "count", count } });
                }
                arr.Add(new Godot.Collections.Dictionary
                {
                    { "kind", r.Kind },
                    { "label", r.Label },
                    { "waves", waves },
                });
            }
            return arr;
        }

        /// <summary>只校验小队战场（--check 的入口）。</summary>
        public Godot.Collections.Dictionary BattleArenaValidate(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary levelDict,
            Godot.Collections.Dictionary shellDict,
            Godot.Collections.Dictionary layoutDict,
            Godot.Collections.Dictionary encounterDict,
            Godot.Collections.Dictionary tuningDict)
        {
            var rules = CombatRules.FromDict(ToPlainDict(combatDict));
            var units = UnitCatalog.FromDict(ToPlainDict(unitsDict), rules, new List<string>());
            var arena = BattleArena.FromDict(
                ToPlainDict(levelDict), ToPlainDict(shellDict), ToPlainDict(layoutDict),
                ToPlainDict(encounterDict), units, ToPlainDict(tuningDict));
            var errors = new List<string>();
            errors.AddRange(rules.Validate());
            errors.AddRange(units.Validate());
            errors.AddRange(arena.Validate(units));
            return new Godot.Collections.Dictionary
            {
                { "ok", errors.Count == 0 },
                { "errors", ToGodotArray(errors) },
                { "ridge_points", arena.Route != null ? arena.Route.Ridge.Count : 0 },
                { "tiles", arena.Tiles.Count },
                { "player_buildings", arena.PlayerBuildings.Count },
                { "enemy_buildings", arena.EnemyBuildings.Count },
                { "deploy_player", arena.Battlefield.DeployPlayer },
                { "deploy_enemy", arena.Battlefield.DeployEnemy },
                { "battlefield_width", arena.Battlefield.Width },
                { "rounds", arena.Rounds.Count },
                { "size_x", arena.SizeX },
                { "size_z", arena.SizeZ },
            };
        }

        /// <summary>
        /// 逐兵种**单兵身位**探针（原「阵型探针」）。
        /// 小队编制已取消，所以这里不再报槽位，只报身位/导航半径与落点环是否避开左上角建筑位。
        /// </summary>
        public Godot.Collections.Dictionary UnitBodyProbe(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict)
        {
            var rules = CombatRules.FromDict(ToPlainDict(combatDict));
            var units = UnitCatalog.FromDict(ToPlainDict(unitsDict), rules, new List<string>());
            var rows = new Godot.Collections.Array();
            var errors = new List<string>();
            foreach (UnitDef u in units.All)
            {
                errors.AddRange(UnitBody.Validate(u));
                double body = UnitBody.BodyMeters(u);
                double nav = u.NavRadius;
                if (nav <= 0.0) errors.Add($"{u.Id}：导航半径必须 > 0");
                // 落点环：9 人时不许有人落在左上象限（建筑位）
                var ring = UnitBody.SpawnRing(9);
                int inBuilding = 0;
                foreach (System.Numerics.Vector2 p in ring)
                {
                    if (p.X < -0.30f && p.Y < -0.30f) inBuilding += 1;
                }
                if (inBuilding > 0) errors.Add($"{u.Id}：落点环有 {inBuilding} 个点落在左上建筑位");
                rows.Add(new Godot.Collections.Dictionary
                {
                    { "id", u.Id },
                    { "body_radius_m", body },
                    { "nav_radius_units", nav },
                    { "single_unit", true },
                    { "ring_points", ring.Count },
                    { "ring_in_building", inBuilding },
                });
            }
            return new Godot.Collections.Dictionary
            {
                { "ok", errors.Count == 0 },
                { "errors", ToGodotArray(errors) },
                { "rows", rows },
            };
        }

        /// <summary>
        /// 自动布阵探针：给 count 个人算棋盘出生位，返回两两最小中心距（游戏数值 / 米）。
        /// `bodyUnits` 是参考身位和（步兵 = 60）；判定用 MinDistance ≥ bodyUnits × hard_core。
        /// </summary>
        public Godot.Collections.Dictionary FormationProbe(
            int count,
            double bodyUnits,
            Godot.Collections.Dictionary squadDict)
        {
            var tuning = BattleTuning.FromDict(ToPlainDict(squadDict));
            int n = Math.Clamp(count, 2, 64);
            var pts = new List<System.Numerics.Vector2>(n);
            for (int i = 0; i < n; i++)
                pts.Add(FormationPlan.TileSlot(i, tuning.TileFiles, tuning.FilePitch, tuning.RankPitch));
            double min = double.MaxValue;
            for (int i = 0; i < n; i++)
            {
                for (int j = i + 1; j < n; j++)
                {
                    double dx = pts[i].X - pts[j].X;
                    double dy = pts[i].Y - pts[j].Y;
                    double d = Math.Sqrt(dx * dx + dy * dy);
                    if (d < min) min = d;
                }
            }
            double need = Math.Max(bodyUnits, 1.0) * tuning.HardCoreFactor;
            return new Godot.Collections.Dictionary
            {
                { "ok", min + 1e-6 >= need },
                { "points", n },
                { "min_distance_units", min },
                { "min_distance_m", min * RtsUnits.R1 },
                { "need_units", need },
                { "file_pitch", tuning.FilePitch },
                { "rank_pitch", tuning.RankPitch },
            };
        }

        /// <summary>
        /// 防御塔布阵探针（2026-12-04 BATON_1）：只排 tower 层，返回真实阵位与"底座边缘最小缝"。
        ///
        /// 判据不许在 GDScript 里重推：这里直接调 <see cref="FormationPlan.FormationLayout"/>，
        /// 用 battle.json 的 tower_file_pitch / tower_files_max 和 units.json 的 footprint_radius，
        /// 返回 min_edge_gap_units（= 最近两塔中心距 − 2×占地半径）。≥0 = 底座不重叠。
        /// </summary>
        public Godot.Collections.Dictionary FormationTowerProbe(
            int towerCount,
            double footprintUnits,
            Godot.Collections.Dictionary tuningDict)
        {
            var tuning = BattleTuning.FromDict(ToPlainDict(tuningDict));
            int n = Math.Clamp(towerCount, 1, 24);
            var counts = new int[UnitTiers.Count];
            counts[UnitTiers.IndexOf(UnitTier.Guard)] = n;
            int files = Math.Max(tuning.MaxFiles, UnitTiers.FrontToBack.Length * 2);
            FormationPlan.FormationLayout layout = FormationPlan.FormationLayout.Plan(
                counts, files, tuning.FilePitch, tuning.RankPitch, tuning.LineGap,
                tuning.TowerFilePitch, tuning.TowerFilesMax,
                tuning.MaxPerRowUnit, tuning.MaxPerRowTower);

            var pts = new List<System.Numerics.Vector2>(n);
            for (int i = 0; i < n; i++)
                pts.Add(layout.Slot(0.0, 0.0, -1, UnitTier.Guard, i));

            double min = double.MaxValue;
            for (int i = 0; i < n; i++)
            {
                for (int j = i + 1; j < n; j++)
                {
                    double dx = pts[i].X - pts[j].X;
                    double dz = pts[i].Y - pts[j].Y;
                    double d = Math.Sqrt(dx * dx + dz * dz);
                    if (d < min) min = d;
                }
            }
            if (n == 1) min = double.MaxValue;
            double fp = Math.Max(footprintUnits, 1.0);
            double gap = min == double.MaxValue ? double.MaxValue : min - 2.0 * fp;
            var positions = new Godot.Collections.Array();
            foreach (System.Numerics.Vector2 p in pts)
                positions.Add(new Godot.Collections.Dictionary { { "x", p.X }, { "z", p.Y } });
            return new Godot.Collections.Dictionary
            {
                { "ok", n == 1 || gap >= 0.0 },
                { "towers", n },
                { "per_row", layout.TowerFilesMax },
                { "max_per_row_unit", layout.MaxPerRowUnit },
                { "max_per_row_tower", layout.MaxPerRowTower },
                { "ranks", layout.TierRanks[UnitTiers.IndexOf(UnitTier.Guard)] },
                { "tower_file_pitch", layout.TowerFilePitch },
                { "footprint_units", fp },
                { "min_center_units", n == 1 ? 0.0 : min },
                { "min_edge_gap_units", n == 1 ? 0.0 : gap },
                { "min_edge_gap_m", n == 1 ? 0.0 : gap * RtsUnits.R1 },
                { "positions", positions },
            };
        }

        /// <summary>100 局纯 Model 小队攻防推演（胜率 + DPS + 阵型/寻路指标）。</summary>
        /// <summary>
        /// 2026-12-08 BATON_B：折排探针 —— 直接调 <see cref="FormationPlan.FormationLayout"/>，
        /// 返回每层单排上限、排数、每排人数、层前/层后纵深，以及相邻层最小净距（游戏数值）。
        /// 检查侧只读这些数，不重推坐标。
        /// </summary>
        public Godot.Collections.Dictionary FormationWrapProbe(
            int melee, int ranged, int tower, int siege,
            Godot.Collections.Dictionary tuningDict)
        {
            var tuning = BattleTuning.FromDict(ToPlainDict(tuningDict));
            var counts = new int[UnitTiers.Count];
            counts[UnitTiers.IndexOf(UnitTier.Guard)] = Math.Max(tower, 0);
            counts[UnitTiers.IndexOf(UnitTier.Melee)] = Math.Max(melee, 0);
            counts[UnitTiers.IndexOf(UnitTier.Ranged)] = Math.Max(ranged, 0);
            counts[UnitTiers.IndexOf(UnitTier.Siege)] = Math.Max(siege, 0);
            int files = Math.Max(tuning.MaxFiles, UnitTiers.FrontToBack.Length * 2);
            FormationPlan.FormationLayout layout = FormationPlan.FormationLayout.Plan(
                counts, files, tuning.FilePitch, tuning.RankPitch, tuning.LineGap,
                tuning.TowerFilePitch, tuning.TowerFilesMax,
                tuning.MaxPerRowUnit, tuning.MaxPerRowTower);

            var ranks = new Godot.Collections.Array();
            var perRow = new Godot.Collections.Array();
            var rows = new Godot.Collections.Array();
            var front = new Godot.Collections.Array();
            var back = new Godot.Collections.Array();
            var order = new Godot.Collections.Array();
            double minGap = double.MaxValue;
            double prevBack = 0.0;
            bool hasPrev = false;
            for (int t = 0; t < UnitTiers.Count; t++)
            {
                UnitTier tier = UnitTiers.At(t);
                order.Add(UnitTiers.NameOf(tier));
                int n = counts[t];
                int pr = Math.Max(layout.TierFiles[t], 1);
                int rk = layout.TierRanks[t];
                ranks.Add(rk);
                perRow.Add(pr);
                var rowCounts = new Godot.Collections.Array();
                int left = n;
                while (left > 0)
                {
                    int take = Math.Min(pr, left);
                    rowCounts.Add(take);
                    left -= take;
                }
                rows.Add(rowCounts);
                double f = layout.DepthOf(tier);
                double b = f + Math.Max(rk - 1, 0) * layout.PitchOf(tier);
                front.Add(f);
                back.Add(b);
                if (hasPrev && n > 0) minGap = Math.Min(minGap, f - prevBack);
                if (n > 0)
                {
                    prevBack = b;
                    hasPrev = true;
                }
            }
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "unit_per_row", layout.MaxPerRowUnit },
                { "tower_per_row", layout.TowerFilesMax },
                { "order", order },
                { "ranks", ranks },
                { "per_row", perRow },
                { "rows", rows },
                { "front", front },
                { "back", back },
                { "min_tier_gap_units", minGap == double.MaxValue ? 0.0 : minGap },
                { "min_tier_gap_m", minGap == double.MaxValue ? 0.0 : minGap * RtsUnits.R1 },
            };
        }

        /// <summary>100 局纯 Model 小队攻防推演（胜率 + DPS + 阵型/寻路指标）。</summary>
        /// <summary>
        /// 多敌人本体 / 意图 / 分伤自检（2026-11-28 第 5 棒）：
        /// 数据合法性 + 意图轮换纪律 + 汇总一致 + 5 项反向验错（超分配/已阵亡/负数/超上限/没分完）
        /// + 格挡优先抵消 + 全灭即胜利 + 端到端 1 血编组。
        /// GDScript 只读 ok/checks/errors，不重写任何规则。
        /// </summary>
        public Godot.Collections.Dictionary EnemySelfCheck(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary shellsDict,
            Godot.Collections.Dictionary layoutsDict,
            Godot.Collections.Dictionary encountersDict,
            Godot.Collections.Dictionary enemyDict,
            Godot.Collections.Dictionary statusDict,
            Godot.Collections.Dictionary tuningDict,
            string levelId)
        {
            // 关卡 assembly → 底壳行 / 布局行 / 遭遇行：自检要拿到**行**而不是整份文档，
            // 否则 BoardSession 认不出格子，玩家 0 兵上场（曾经踩过）。
            IDictionary<string, object> asm = AssemblyOf(levelsDict, levelId);
            CheckReport report = EnemyChecks.Run(
                ToPlainDict(unitsDict), ToPlainDict(combatDict), ToPlainDict(planningDict),
                ToPlainDict(levelsDict),
                asm != null ? FindRow(ToPlainDict(shellsDict), "shells", StrOf(asm, "shell")) : null,
                asm != null ? FindRow(ToPlainDict(layoutsDict), "layouts", StrOf(asm, "player_layout")) : null,
                asm != null ? FindRow(ToPlainDict(encountersDict), "encounters", StrOf(asm, "enemy_encounter")) : null,
                ToPlainDict(enemyDict), ToPlainDict(statusDict),
                ToPlainDict(tuningDict), levelId);
            var lines = new Godot.Collections.Array();
            foreach (string line in report.Lines) lines.Add(line);
            return new Godot.Collections.Dictionary
            {
                { "ok", report.Ok },
                { "checks", report.Checks },
                { "errors", ToGodotArray(report.Errors) },
                { "lines", lines },
            };
        }

        /// <summary>
        /// RESULT_01 专项自检：有效战果池 = 真实幸存人口全量（取消 48 点固定截断）。
        /// 覆盖 R01~R12/R14（真实 RoundResolver / DamageAllocation / EnemyRun / CampaignSession），
        /// GDScript 只读 ok/checks/errors，不重写任何规则。
        /// </summary>
        public Godot.Collections.Dictionary Result01SelfCheck(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary shellsDict,
            Godot.Collections.Dictionary layoutsDict,
            Godot.Collections.Dictionary encountersDict,
            Godot.Collections.Dictionary enemyDict,
            Godot.Collections.Dictionary statusDict,
            Godot.Collections.Dictionary tuningDict,
            string levelId)
        {
            IDictionary<string, object> asm = AssemblyOf(levelsDict, levelId);
            CheckReport report = Result01Checks.Run(
                ToPlainDict(unitsDict), ToPlainDict(combatDict), ToPlainDict(planningDict),
                ToPlainDict(levelsDict),
                asm != null ? FindRow(ToPlainDict(shellsDict), "shells", StrOf(asm, "shell")) : null,
                asm != null ? FindRow(ToPlainDict(layoutsDict), "layouts", StrOf(asm, "player_layout")) : null,
                asm != null ? FindRow(ToPlainDict(encountersDict), "encounters", StrOf(asm, "enemy_encounter")) : null,
                ToPlainDict(enemyDict), ToPlainDict(statusDict),
                ToPlainDict(tuningDict), levelId);
            var lines = new Godot.Collections.Array();
            foreach (string line in report.Lines) lines.Add(line);
            return new Godot.Collections.Dictionary
            {
                { "ok", report.Ok },
                { "checks", report.Checks },
                { "errors", ToGodotArray(report.Errors) },
                { "lines", lines },
            };
        }

        /// <summary>
        /// CAMP_REFORGE_02 蓝图底层自检（BP01~BP20）：五槽装配 / 初始蓝图 / 每轮次数 /
        /// 共享规划 CP / 首轮减费 / 新建 / 直接升星 / 预览与执行 / 跨轮与跨遭遇生命周期。
        /// 规则全在 Model，GDScript 只喂数据、读 ok/checks/errors，不重写任何费用或次数公式。
        /// </summary>
        public Godot.Collections.Dictionary BlueprintSelfCheck(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary shellsDict,
            Godot.Collections.Dictionary layoutsDict,
            Godot.Collections.Dictionary encountersDict,
            Godot.Collections.Dictionary enemyDict,
            Godot.Collections.Dictionary statusDict,
            Godot.Collections.Dictionary tuningDict,
            Godot.Collections.Dictionary runConfigDict,
            Godot.Collections.Dictionary scrollsDict,
            Godot.Collections.Dictionary eventsDict,
            string levelId)
        {
            IDictionary<string, object> asm = AssemblyOf(levelsDict, levelId);
            CheckReport report = BlueprintChecks.Run(
                ToPlainDict(unitsDict), ToPlainDict(combatDict), ToPlainDict(planningDict),
                ToPlainDict(levelsDict),
                asm != null ? FindRow(ToPlainDict(shellsDict), "shells", StrOf(asm, "shell")) : null,
                asm != null ? FindRow(ToPlainDict(layoutsDict), "layouts", StrOf(asm, "player_layout")) : null,
                asm != null ? FindRow(ToPlainDict(encountersDict), "encounters", StrOf(asm, "enemy_encounter")) : null,
                ToPlainDict(enemyDict), ToPlainDict(statusDict), ToPlainDict(tuningDict),
                ToPlainDict(runConfigDict), ToPlainDict(scrollsDict), ToPlainDict(eventsDict), levelId);
            var lines = new Godot.Collections.Array();
            foreach (string line in report.Lines) lines.Add(line);
            return new Godot.Collections.Dictionary
            {
                { "ok", report.Ok },
                { "checks", report.Checks },
                { "errors", ToGodotArray(report.Errors) },
                { "lines", lines },
            };
        }

        /// <summary>BATON_09A 地块策略容器 / 伐木场 / 作用域 / 次数与轮数 / 主动建筑 / 逆向保护自检。</summary>
        public Godot.Collections.Dictionary Baton09aSelfCheck(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary shellsDict,
            Godot.Collections.Dictionary layoutsDict,
            Godot.Collections.Dictionary statusDict,
            Godot.Collections.Dictionary tuningDict,
            Godot.Collections.Dictionary runConfigDict,
            Godot.Collections.Dictionary scrollsDict,
            Godot.Collections.Dictionary eventsDict,
            string levelId)
        {
            IDictionary<string, object> asm = AssemblyOf(levelsDict, levelId);
            CheckReport report = Baton09aChecks.Run(
                ToPlainDict(unitsDict), ToPlainDict(combatDict), ToPlainDict(planningDict),
                ToPlainDict(levelsDict),
                asm != null ? FindRow(ToPlainDict(shellsDict), "shells", StrOf(asm, "shell")) : null,
                asm != null ? FindRow(ToPlainDict(layoutsDict), "layouts", StrOf(asm, "player_layout")) : null,
                null,
                ToPlainDict(statusDict), ToPlainDict(tuningDict),
                ToPlainDict(runConfigDict), ToPlainDict(scrollsDict), ToPlainDict(eventsDict));
            var lines = new Godot.Collections.Array();
            foreach (string line in report.Lines) lines.Add(line);
            return new Godot.Collections.Dictionary
            {
                { "ok", report.Ok },
                { "checks", report.Checks },
                { "errors", ToGodotArray(report.Errors) },
                { "lines", lines },
            };
        }

        /// <summary>
        /// CAMP_REFORGE_03 正式九格验收（G01~G17）：拓扑/几何/邻接/合法格/
        /// 占用拒绝/九格铺满/开局/蓝图/生产预览/取消/目标/陈列/新遭遇/模拟落点。
        /// 规则全在 Model（Grid9Topology + BoardArena + BoardSession），GDScript 只读结果。
        /// </summary>
        public Godot.Collections.Dictionary Grid9SelfCheck(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary shellsDict,
            Godot.Collections.Dictionary layoutsDict,
            Godot.Collections.Dictionary encountersDict,
            Godot.Collections.Dictionary enemyDict,
            Godot.Collections.Dictionary statusDict,
            Godot.Collections.Dictionary tuningDict,
            Godot.Collections.Dictionary runConfigDict,
            Godot.Collections.Dictionary scrollsDict,
            Godot.Collections.Dictionary eventsDict,
            string levelId)
        {
            IDictionary<string, object> asm = AssemblyOf(levelsDict, levelId);
            CheckReport report = Grid9Checks.Run(
                ToPlainDict(unitsDict), ToPlainDict(combatDict), ToPlainDict(planningDict),
                ToPlainDict(levelsDict),
                asm != null ? FindRow(ToPlainDict(shellsDict), "shells", StrOf(asm, "shell")) : null,
                asm != null ? FindRow(ToPlainDict(layoutsDict), "layouts", StrOf(asm, "player_layout")) : null,
                asm != null ? FindRow(ToPlainDict(encountersDict), "encounters", StrOf(asm, "enemy_encounter")) : null,
                ToPlainDict(enemyDict), ToPlainDict(statusDict), ToPlainDict(tuningDict),
                ToPlainDict(runConfigDict), ToPlainDict(scrollsDict), ToPlainDict(eventsDict), levelId);
            var lines = new Godot.Collections.Array();
            foreach (string line in report.Lines) lines.Add(line);
            return new Godot.Collections.Dictionary
            {
                { "ok", report.Ok },
                { "checks", report.Checks },
                { "errors", ToGodotArray(report.Errors) },
                { "lines", lines },
            };
        }

        /// <summary>
        /// KNIGHT_01 骑士统一验收（K01~K15）：身份 / 星级档位 / 人口 / 生产入口 / 旧 ID 兼容 /
        /// 铁之骑士独立 / 铁骑蓄势（1.5s · 兑现消耗 · 重新积累）/ 冲锋（正式公式 +2 · 8s CD · 2s 晕）。
        /// 规则全在 Model（UnitCatalog + PlanningConfig + SkillRuntime + BattleSim），GDScript 只读结果。
        /// </summary>
        public Godot.Collections.Dictionary KnightSelfCheck(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary shellsDict,
            Godot.Collections.Dictionary layoutsDict,
            Godot.Collections.Dictionary statusDict,
            Godot.Collections.Dictionary tuningDict,
            string levelId)
        {
            IDictionary<string, object> asm = AssemblyOf(levelsDict, levelId);
            CheckReport report = Knight01Checks.Run(
                ToPlainDict(unitsDict), ToPlainDict(combatDict), ToPlainDict(planningDict),
                ToPlainDict(levelsDict),
                asm != null ? FindRow(ToPlainDict(shellsDict), "shells", StrOf(asm, "shell")) : null,
                asm != null ? FindRow(ToPlainDict(layoutsDict), "layouts", StrOf(asm, "player_layout")) : null,
                ToPlainDict(statusDict), ToPlainDict(tuningDict), levelId);
            var lines = new Godot.Collections.Array();
            foreach (string line in report.Lines) lines.Add(line);
            return new Godot.Collections.Dictionary
            {
                { "ok", report.Ok },
                { "checks", report.Checks },
                { "errors", ToGodotArray(report.Errors) },
                { "lines", lines },
            };
        }

        /// <summary>
        /// CAMP_REFORGE_05A 建筑驱动生产验收（P01~P24）：三档基础产量 / 转换·替换·追加 / 外部追加 /
        /// 回响 / 预览事务 / 生产快照 / 旧牌兼容 / 数据校验 / 战场实体数。
        /// 规则全在 Model（BoardSession + PlanningConfig + TriggerBus），GDScript 只读结果。
        /// </summary>
        public Godot.Collections.Dictionary CampReforge05SelfCheck(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary shellsDict,
            Godot.Collections.Dictionary layoutsDict,
            Godot.Collections.Dictionary encountersDict,
            Godot.Collections.Dictionary statusDict,
            Godot.Collections.Dictionary tuningDict,
            string levelId)
        {
            IDictionary<string, object> asm = AssemblyOf(levelsDict, levelId);
            CheckReport report = CampReforge05Checks.Run(
                ToPlainDict(unitsDict), ToPlainDict(combatDict), ToPlainDict(planningDict),
                ToPlainDict(levelsDict),
                asm != null ? FindRow(ToPlainDict(shellsDict), "shells", StrOf(asm, "shell")) : null,
                asm != null ? FindRow(ToPlainDict(layoutsDict), "layouts", StrOf(asm, "player_layout")) : null,
                asm != null ? FindRow(ToPlainDict(encountersDict), "encounters", StrOf(asm, "enemy_encounter")) : null,
                ToPlainDict(statusDict), ToPlainDict(tuningDict), levelId);
            var lines = new Godot.Collections.Array();
            foreach (string line in report.Lines) lines.Add(line);
            return new Godot.Collections.Dictionary
            {
                { "ok", report.Ok },
                { "checks", report.Checks },
                { "errors", ToGodotArray(report.Errors) },
                { "lines", lines },
            };
        }

        /// <summary>
        /// CAMP_REFORGE_05B 有序空间支援验收（Q01~Q20 / CASE_01~CASE_10 + 反向验证）：
        /// 同排紧邻左优先单格 / 农场给养 / 铁匠铺局部装备 / 伐木场临时工事 / 快照锁定 / 数据校验。
        /// 规则全在 Model（BoardSession + TriggerBus + CampaignSession），GDScript 只读结果。
        /// </summary>
        public Godot.Collections.Dictionary CampReforge05bSelfCheck(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary shellsDict,
            Godot.Collections.Dictionary layoutsDict,
            Godot.Collections.Dictionary encountersDict,
            Godot.Collections.Dictionary statusDict,
            Godot.Collections.Dictionary tuningDict,
            string levelId)
        {
            IDictionary<string, object> asm = AssemblyOf(levelsDict, levelId);
            CheckReport report = CampReforge05bChecks.Run(
                ToPlainDict(unitsDict), ToPlainDict(combatDict), ToPlainDict(planningDict),
                ToPlainDict(levelsDict),
                asm != null ? FindRow(ToPlainDict(shellsDict), "shells", StrOf(asm, "shell")) : null,
                asm != null ? FindRow(ToPlainDict(layoutsDict), "layouts", StrOf(asm, "player_layout")) : null,
                asm != null ? FindRow(ToPlainDict(encountersDict), "encounters", StrOf(asm, "enemy_encounter")) : null,
                ToPlainDict(statusDict), ToPlainDict(tuningDict), levelId);
            var lines = new Godot.Collections.Array();
            foreach (string line in report.Lines) lines.Add(line);
            return new Godot.Collections.Dictionary
            {
                { "ok", report.Ok },
                { "checks", report.Checks },
                { "errors", ToGodotArray(report.Errors) },
                { "lines", lines },
            };
        }

        /// <summary>
        /// CAMP_REFORGE_06A 正式初始牌组与牌堆循环验收（N01~N11）：
        /// 初始 5 张 / 跨轮保留 / 临时费用清理 / 抽牌与洗回 / 满手边界 / 诅咒与废除 / 入口一致 / 05B 回归 / 数据反验。
        /// 规则全在 Model（PlanningMatch + BoardSession + CampaignSession + PlanningConfig），GDScript 只读结果。
        /// </summary>
        public Godot.Collections.Dictionary CampReforge06SelfCheck(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary shellsDict,
            Godot.Collections.Dictionary layoutsDict,
            Godot.Collections.Dictionary encountersDict,
            Godot.Collections.Dictionary statusDict,
            Godot.Collections.Dictionary tuningDict,
            string levelId)
        {
            IDictionary<string, object> asm = AssemblyOf(levelsDict, levelId);
            CheckReport report = CampReforge06Checks.Run(
                ToPlainDict(unitsDict), ToPlainDict(combatDict), ToPlainDict(planningDict),
                ToPlainDict(levelsDict),
                asm != null ? FindRow(ToPlainDict(shellsDict), "shells", StrOf(asm, "shell")) : null,
                asm != null ? FindRow(ToPlainDict(layoutsDict), "layouts", StrOf(asm, "player_layout")) : null,
                asm != null ? FindRow(ToPlainDict(encountersDict), "encounters", StrOf(asm, "enemy_encounter")) : null,
                ToPlainDict(statusDict), ToPlainDict(tuningDict), levelId);
            var lines = new Godot.Collections.Array();
            foreach (string line in report.Lines) lines.Add(line);
            return new Godot.Collections.Dictionary
            {
                { "ok", report.Ok },
                { "checks", report.Checks },
                { "errors", ToGodotArray(report.Errors) },
                { "lines", lines },
            };
        }

        /// <summary>
        /// CAMP_REFORGE_06B 正式空盘开局 + 常驻建筑蓝图 + 普通建造牌退出正式获取渠道（B601~B631）：
        /// 九格空盘 / 5 槽蓝图 / 首轮 0 费 / 每轮 1 次不累积 / 同类直接升星 / 非法与过期预览拒绝 /
        /// 训练征募链路 / 同排给养 / 账本不被建筑操作重置 / 生产快照 / 新遭遇 / 牌堆隔离 / 正式卡池与各渠道。
        /// 规则全在 Model（BoardSession + CampaignSession + RunState + CardPool），GDScript 只读结果。
        /// </summary>
        public Godot.Collections.Dictionary CampReforge06bSelfCheck(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary shellsDict,
            Godot.Collections.Dictionary layoutsDict,
            Godot.Collections.Dictionary encountersDict,
            Godot.Collections.Dictionary statusDict,
            Godot.Collections.Dictionary tuningDict,
            Godot.Collections.Dictionary runConfigDict,
            Godot.Collections.Dictionary scrollsDict,
            Godot.Collections.Dictionary eventsDict,
            string levelId)
        {
            IDictionary<string, object> asm = AssemblyOf(levelsDict, levelId);
            CheckReport report = CampReforge06bChecks.Run(
                ToPlainDict(unitsDict), ToPlainDict(combatDict), ToPlainDict(planningDict),
                ToPlainDict(levelsDict),
                asm != null ? FindRow(ToPlainDict(shellsDict), "shells", StrOf(asm, "shell")) : null,
                asm != null ? FindRow(ToPlainDict(layoutsDict), "layouts", StrOf(asm, "player_layout")) : null,
                asm != null ? FindRow(ToPlainDict(encountersDict), "encounters", StrOf(asm, "enemy_encounter")) : null,
                ToPlainDict(statusDict), ToPlainDict(tuningDict),
                ToPlainDict(runConfigDict), ToPlainDict(scrollsDict), ToPlainDict(eventsDict), levelId);
            var lines = new Godot.Collections.Array();
            foreach (string line in report.Lines) lines.Add(line);
            return new Godot.Collections.Dictionary
            {
                { "ok", report.Ok },
                { "checks", report.Checks },
                { "errors", ToGodotArray(report.Errors) },
                { "lines", lines },
            };
        }

        /// <summary>
        /// BATON_06PD 专项自检（纯 Model）：5CP 改革 + VisibleTextAudit + 第一章 10 敌人被动 + 17 遭遇接线。
        /// </summary>
        public Godot.Collections.Dictionary Baton06pdSelfCheck(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary statusesDict,
            Godot.Collections.Dictionary enemiesDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary shellDict,
            Godot.Collections.Dictionary layoutDict,
            Godot.Collections.Dictionary runConfigDict,
            Godot.Collections.Dictionary textsDict)
        {
            var texts = new Dictionary<string, string>(StringComparer.Ordinal);
            if (textsDict != null)
            {
                foreach (var key in textsDict.Keys)
                    texts[key.ToString()] = PlainText(textsDict[key]);
            }
            if (!TryResolveShellLayout(levelsDict, shellDict, layoutDict, "level_t1_01_gnoll_sentry",
                    out IDictionary<string, object> shellRow, out IDictionary<string, object> layoutRow,
                    out string layoutError))
                return ErrorReport(layoutError);
            CheckReport report = Baton06pdChecks.Run(
                ToPlainDict(unitsDict), ToPlainDict(combatDict), ToPlainDict(planningDict),
                ToPlainDict(statusesDict), ToPlainDict(enemiesDict), ToPlainDict(levelsDict),
                shellRow, layoutRow, ToPlainDict(runConfigDict), texts);
            var lines = new Godot.Collections.Array();
            foreach (string line in report.Lines) lines.Add(line);
            return new Godot.Collections.Dictionary
            {
                { "ok", report.Ok },
                { "checks", report.Checks },
                { "errors", ToGodotArray(report.Errors) },
                { "lines", lines },
            };
        }

        /// <summary>
        /// BATON_07A 专项自检（纯 Model）：隔离对战实验室 / 合法命令适配 / 四有限理性档案 / 报告 schema。
        /// </summary>
        public Godot.Collections.Dictionary BattleLabSelfCheck(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary shellsDict,
            Godot.Collections.Dictionary layoutsDict,
            Godot.Collections.Dictionary encountersDict,
            Godot.Collections.Dictionary tuningDict,
            Godot.Collections.Dictionary statusesDict,
            Godot.Collections.Dictionary enemiesDict,
            Godot.Collections.Dictionary textsDict)
        {
            var texts = new Dictionary<string, string>(StringComparer.Ordinal);
            if (textsDict != null)
            {
                foreach (var key in textsDict.Keys)
                    texts[key.ToString()] = PlainText(textsDict[key]);
            }
            CheckReport report = BattleLabChecks.Run(
                ToPlainDict(unitsDict), ToPlainDict(combatDict), ToPlainDict(planningDict),
                ToPlainDict(levelsDict), ToPlainDict(shellsDict), ToPlainDict(layoutsDict),
                ToPlainDict(encountersDict), ToPlainDict(tuningDict), ToPlainDict(statusesDict),
                ToPlainDict(enemiesDict), texts);
            var lines = new Godot.Collections.Array();
            foreach (string line in report.Lines) lines.Add(line);
            return new Godot.Collections.Dictionary
            {
                { "ok", report.Ok },
                { "checks", report.Checks },
                { "errors", ToGodotArray(report.Errors) },
                { "lines", lines },
            };
        }

        /// <summary>
        /// BATON_07A 有限理性诊断运行（纯 Model）：返回 JSON-ready 报告字典（含 raw traces / summary / comparison）。
        /// </summary>
        public Godot.Collections.Dictionary PlaytestRun(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary shellsDict,
            Godot.Collections.Dictionary layoutsDict,
            Godot.Collections.Dictionary encountersDict,
            Godot.Collections.Dictionary tuningDict,
            Godot.Collections.Dictionary statusesDict,
            Godot.Collections.Dictionary enemiesDict,
            Godot.Collections.Dictionary textsDict,
            string profile,
            string encountersCsv,
            int games,
            int seedBase,
            string officialCommand,
            string codeRevision,
            string dataRevision,
            Godot.Collections.Dictionary configDict = null)
        {
            var texts = new Dictionary<string, string>(StringComparer.Ordinal);
            if (textsDict != null)
            {
                foreach (var key in textsDict.Keys)
                    texts[key.ToString()] = PlainText(textsDict[key]);
            }
            var loadErrors = new List<string>();
            BattleLabWorld world = BattleLabWorld.Load(
                ToPlainDict(unitsDict), ToPlainDict(combatDict), ToPlainDict(planningDict),
                ToPlainDict(levelsDict), ToPlainDict(shellsDict), ToPlainDict(layoutsDict),
                ToPlainDict(encountersDict), ToPlainDict(tuningDict), ToPlainDict(statusesDict),
                ToPlainDict(enemiesDict), texts, loadErrors);
            if (loadErrors.Count > 0)
            {
                return new Godot.Collections.Dictionary
                {
                    { "schema_version", PlaytestRunner.SchemaVersion },
                    { "ok", false },
                    { "errors", ToGodotArray(loadErrors) },
                };
            }
            var encounters = new List<string>();
            if (!string.IsNullOrEmpty(encountersCsv))
            {
                foreach (string part in encountersCsv.Split(new[] { ',', ' ', '|' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string t = part.Trim();
                    if (t.Length > 0) encounters.Add(t);
                }
            }
            BattleLabConfig cfg = ParseLabConfig(configDict);
            Dictionary<string, object> report = PlaytestRunner.Run(world, profile, encounters, games, seedBase,
                officialCommand, codeRevision, dataRevision, cfg);
            return ToGodotValue(report).AsGodotDictionary();
        }

        private static BattleLabConfig ParseLabConfig(Godot.Collections.Dictionary d)
        {
            if (d == null) return null;
            var cfg = new BattleLabConfig
            {
                Encounter = Str(d, "encounter", ""),
                StartRound = Int(d, "start_round", 1),
                Seed = Int(d, "seed", 1),
                Mode = Str(d, "mode", BattleLabModes.ResolveOnly),
                Profile = Str(d, "profile", ""),
            };
            if (d.TryGetValue("buildings", out Variant bv) && bv.VariantType == Variant.Type.Array)
            {
                foreach (Variant item in bv.AsGodotArray())
                {
                    if (item.VariantType != Variant.Type.Dictionary) continue;
                    var row = item.AsGodotDictionary();
                    int tile = Int(row, "tile", 0);
                    if (tile <= 0) tile = Grid9Topology.TileOf(Str(row, "cell", ""));
                    cfg.Buildings.Add(new LabBuildingConfig
                    {
                        Tile = tile,
                        BuildingId = Str(row, "building", ""),
                        Star = Int(row, "star", 1),
                    });
                }
            }
            if (d.TryGetValue("army", out Variant av) && av.VariantType == Variant.Type.Array)
            {
                foreach (Variant item in av.AsGodotArray())
                {
                    if (item.VariantType != Variant.Type.Dictionary) continue;
                    var row = item.AsGodotDictionary();
                    cfg.Army.Add(new LabArmyConfig
                    {
                        UnitId = Str(row, "unit", Str(row, "unit_id", "")),
                        Star = Int(row, "star", 1),
                        Count = Int(row, "count", 1),
                    });
                }
            }
            if (d.TryGetValue("statuses", out Variant sv) && sv.VariantType == Variant.Type.Array)
            {
                foreach (Variant item in sv.AsGodotArray())
                {
                    if (item.VariantType != Variant.Type.Dictionary) continue;
                    var row = item.AsGodotDictionary();
                    cfg.Statuses.Add(new LabStatusConfig
                    {
                        StatusId = Str(row, "status", Str(row, "status_id", "")),
                        Stacks = Int(row, "stacks", 1),
                    });
                }
            }
            return cfg;
        }

        private static Variant ToGodotValue(object v)
        {
            if (v == null) return Variant.From((string)null);
            if (v is string s) return Variant.From(s);
            if (v is bool b) return Variant.From(b);
            if (v is int i) return Variant.From(i);
            if (v is long l) return Variant.From(l);
            if (v is double d) return Variant.From(d);
            if (v is float f) return Variant.From((double)f);
            if (v is IDictionary dict)
            {
                var gd = new Godot.Collections.Dictionary();
                foreach (DictionaryEntry kv in dict) gd[kv.Key.ToString()] = ToGodotValue(kv.Value);
                return Variant.From(gd);
            }
            if (v is IEnumerable list)
            {
                var ga = new Godot.Collections.Array();
                foreach (object o in list) ga.Add(ToGodotValue(o));
                return Variant.From(ga);
            }
            return Variant.From(v.ToString());
        }

        /// <summary>
        /// BATON_06B 专项自检（纯 Model）：营火/事件去锻造 + 宝箱房里程碑蓝图三选一 + 免费工程整备与免费科研。
        /// 规则全在 Model（RunState / RunConfig / MapGenerator / EventCatalog / RunNavigator）。
        /// </summary>
        public Godot.Collections.Dictionary Baton06bSelfCheck(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary runConfigDict,
            Godot.Collections.Dictionary scrollsDict,
            Godot.Collections.Dictionary eventsDict,
            Godot.Collections.Dictionary techsDict)
        {
            var notes = new List<string>();
            var rules = CombatRules.FromDict(ToPlainDict(combatDict));
            var units = UnitCatalog.FromDict(ToPlainDict(unitsDict), rules, notes);
            var planning = PlanningConfig.FromDict(ToPlainDict(planningDict), units, notes);
            var levels = LevelSet.FromDict(ToPlainDict(levelsDict), units, notes);
            var cfg = RunConfig.FromDict(ToPlainDict(runConfigDict), notes);
            var scrolls = ScrollCatalog.FromDict(ToPlainDict(scrollsDict), notes);
            var events = EventCatalog.FromDict(ToPlainDict(eventsDict), notes);
            var techs = TechCatalog.FromDict(ToPlainDict(techsDict), notes);
            CheckReport report = Baton06bChecks.Run(cfg, planning, levels, scrolls, events, techs,
                ToPlainDict(runConfigDict), ToPlainDict(eventsDict));
            var lines = new Godot.Collections.Array();
            foreach (string line in report.Lines) lines.Add(line);
            return new Godot.Collections.Dictionary
            {
                { "ok", report.Ok },
                { "checks", report.Checks },
                { "errors", ToGodotArray(report.Errors) },
                { "lines", lines },
            };
        }

        /// <summary>
        /// CAMP_REFORGE_07 固守分类 / 双方前置布阵 / 真实防御 / 战斗回归专项自检。
        /// 所有规则都调用生产代码（UnitCategories / FormationPlan / BattleSession / BattleSim / RoundResolver），本方法只收数据与转结果。
        /// </summary>
        public Godot.Collections.Dictionary CampReforge07SelfCheck(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary shellsDict,
            Godot.Collections.Dictionary layoutsDict,
            Godot.Collections.Dictionary encountersDict,
            Godot.Collections.Dictionary statusDict,
            Godot.Collections.Dictionary tuningDict,
            Godot.Collections.Dictionary enemiesDict,
            Godot.Collections.Dictionary runConfigDict,
            string levelId)
        {
            IDictionary<string, object> asm = AssemblyOf(levelsDict, levelId);
            CheckReport report = CampReforge07Checks.Run(
                ToPlainDict(unitsDict), ToPlainDict(combatDict), ToPlainDict(planningDict),
                ToPlainDict(levelsDict),
                asm != null ? FindRow(ToPlainDict(shellsDict), "shells", StrOf(asm, "shell")) : null,
                asm != null ? FindRow(ToPlainDict(layoutsDict), "layouts", StrOf(asm, "player_layout")) : null,
                asm != null ? FindRow(ToPlainDict(encountersDict), "encounters", StrOf(asm, "enemy_encounter")) : null,
                ToPlainDict(statusDict), ToPlainDict(tuningDict), ToPlainDict(enemiesDict),
                ToPlainDict(runConfigDict), levelId);
            var lines = new Godot.Collections.Array();
            foreach (string line in report.Lines) lines.Add(line);
            return new Godot.Collections.Dictionary
            {
                { "ok", report.Ok },
                { "checks", report.Checks },
                { "errors", ToGodotArray(report.Errors) },
                { "lines", lines },
            };
        }

        /// <summary>
        /// CAMP_REFORGE_04 建筑行动验收（A01~A26 / CASE_1~CASE_5）：行动生命周期 / 征募工事竞争 /
        /// 移动·交换·同名合并 / 预览事务 / 过期身份 / 生产快照与来源保护。
        /// 规则全在 Model（BoardSession + CampaignSession + ArmyPlan），GDScript 只读结果。
        /// </summary>
        public Godot.Collections.Dictionary CampActionSelfCheck(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary shellsDict,
            Godot.Collections.Dictionary layoutsDict,
            Godot.Collections.Dictionary encountersDict,
            Godot.Collections.Dictionary enemyDict,
            Godot.Collections.Dictionary statusDict,
            Godot.Collections.Dictionary tuningDict,
            Godot.Collections.Dictionary runConfigDict,
            Godot.Collections.Dictionary scrollsDict,
            Godot.Collections.Dictionary eventsDict,
            string levelId)
        {
            IDictionary<string, object> asm = AssemblyOf(levelsDict, levelId);
            CheckReport report = CampActionChecks.Run(
                ToPlainDict(unitsDict), ToPlainDict(combatDict), ToPlainDict(planningDict),
                ToPlainDict(levelsDict),
                asm != null ? FindRow(ToPlainDict(shellsDict), "shells", StrOf(asm, "shell")) : null,
                asm != null ? FindRow(ToPlainDict(layoutsDict), "layouts", StrOf(asm, "player_layout")) : null,
                asm != null ? FindRow(ToPlainDict(encountersDict), "encounters", StrOf(asm, "enemy_encounter")) : null,
                ToPlainDict(enemyDict), ToPlainDict(statusDict), ToPlainDict(tuningDict),
                ToPlainDict(runConfigDict), ToPlainDict(scrollsDict), ToPlainDict(eventsDict), levelId);
            var lines = new Godot.Collections.Array();
            foreach (string line in report.Lines) lines.Add(line);
            return new Godot.Collections.Dictionary
            {
                { "ok", report.Ok },
                { "checks", report.Checks },
                { "errors", ToGodotArray(report.Errors) },
                { "lines", lines },
            };
        }

        /// <summary>
        /// Phase 2 规则自检（4×4 / base_damage / 竖列棋盘 / 单轮波次 / 狂暴 / 结算 / 跳字）+ 3 项反向验错。
        /// GDScript 侧只读 ok/checks/errors，不重写任何规则。
        /// </summary>
        public Godot.Collections.Dictionary Phase2SelfCheck(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary shellsDict,
            Godot.Collections.Dictionary layoutsDict,
            Godot.Collections.Dictionary encountersDict,
            Godot.Collections.Dictionary tuningDict,
            string levelId)
        {
            var plainLevels = ToPlainDict(levelsDict);
            var levelRow = FindRow(plainLevels, "levels", levelId);
            if (levelRow == null)
            {
                return new Godot.Collections.Dictionary
                {
                    { "ok", false },
                    { "checks", 0 },
                    { "errors", ToGodotArray(new List<string> { "找不到关卡：" + levelId }) },
                    { "lines", new Godot.Collections.Array() },
                };
            }
            var asm = JValDict(levelRow, "assembly");
            var shell = asm != null ? FindRow(ToPlainDict(shellsDict), "shells", StrOf(asm, "shell")) : null;
            var layout = asm != null ? FindRow(ToPlainDict(layoutsDict), "layouts", StrOf(asm, "player_layout")) : null;
            if (shell == null || layout == null)
            {
                return new Godot.Collections.Dictionary
                {
                    { "ok", false },
                    { "checks", 0 },
                    { "errors", ToGodotArray(new List<string> { "关卡 assembly 缺底壳或布局卡" }) },
                    { "lines", new Godot.Collections.Array() },
                };
            }

            CheckReport report = Phase2Checks.Run(
                ToPlainDict(unitsDict), ToPlainDict(combatDict), ToPlainDict(planningDict),
                shell, layout, plainLevels, ToPlainDict(tuningDict), levelId, true);

            var lines = new Godot.Collections.Array();
            foreach (string line in report.Lines) lines.Add(line);
            return new Godot.Collections.Dictionary
            {
                { "ok", report.Ok },
                { "checks", report.Checks },
                { "errors", ToGodotArray(report.Errors) },
                { "lines", lines },
            };
        }

        /// <summary>
        /// Phase 3 契约自检（纯 Model）：状态机 / 跳字队列 / 建筑事件 / 平衡带 + 4 项反向验错。
        /// 参数与 <see cref="Phase2SelfCheck"/> 相同（少一个 encounter）。
        /// </summary>
        public Godot.Collections.Dictionary Phase3SelfCheck(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary shellsDict,
            Godot.Collections.Dictionary layoutsDict,
            Godot.Collections.Dictionary tuningDict,
            string levelId)
        {
            var plainLevels = ToPlainDict(levelsDict);
            var levelRow = FindRow(plainLevels, "levels", levelId);
            if (levelRow == null)
            {
                return new Godot.Collections.Dictionary
                {
                    { "ok", false },
                    { "checks", 0 },
                    { "errors", ToGodotArray(new List<string> { "找不到关卡：" + levelId }) },
                    { "lines", new Godot.Collections.Array() },
                };
            }
            var asm = JValDict(levelRow, "assembly");
            var shell = asm != null ? FindRow(ToPlainDict(shellsDict), "shells", StrOf(asm, "shell")) : null;
            var layout = asm != null ? FindRow(ToPlainDict(layoutsDict), "layouts", StrOf(asm, "player_layout")) : null;
            if (shell == null || layout == null)
            {
                return new Godot.Collections.Dictionary
                {
                    { "ok", false },
                    { "checks", 0 },
                    { "errors", ToGodotArray(new List<string> { "关卡 assembly 缺底壳或布局卡" }) },
                    { "lines", new Godot.Collections.Array() },
                };
            }

            CheckReport report = Phase3Checks.Run(
                ToPlainDict(unitsDict), ToPlainDict(combatDict), ToPlainDict(planningDict),
                shell, layout, plainLevels, ToPlainDict(tuningDict), levelId);

            var lines = new Godot.Collections.Array();
            foreach (string line in report.Lines) lines.Add(line);
            return new Godot.Collections.Dictionary
            {
                { "ok", report.Ok },
                { "checks", report.Checks },
                { "errors", ToGodotArray(report.Errors) },
                { "lines", lines },
            };
        }

        /// <summary>
        /// Phase 4 契约自检（纯 Model）：target_mode 枚举 / 指向牌落到非法格被拒 / CP 不足被拒且不消耗卡牌 /
        /// 特许落子权 / any_building_tile 叠打通道。参数与 <see cref="Phase3SelfCheck"/> 相同。
        /// </summary>
        public Godot.Collections.Dictionary Phase4SelfCheck(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary shellsDict,
            Godot.Collections.Dictionary layoutsDict,
            string levelId)
        {
            var plainLevels = ToPlainDict(levelsDict);
            var levelRow = FindRow(plainLevels, "levels", levelId);
            if (levelRow == null)
            {
                return new Godot.Collections.Dictionary
                {
                    { "ok", false },
                    { "checks", 0 },
                    { "errors", ToGodotArray(new List<string> { "找不到关卡：" + levelId }) },
                    { "lines", new Godot.Collections.Array() },
                };
            }
            var asm = JValDict(levelRow, "assembly");
            var shell = asm != null ? FindRow(ToPlainDict(shellsDict), "shells", StrOf(asm, "shell")) : null;
            var layout = asm != null ? FindRow(ToPlainDict(layoutsDict), "layouts", StrOf(asm, "player_layout")) : null;
            if (shell == null || layout == null)
            {
                return new Godot.Collections.Dictionary
                {
                    { "ok", false },
                    { "checks", 0 },
                    { "errors", ToGodotArray(new List<string> { "关卡 assembly 缺底壳或布局卡" }) },
                    { "lines", new Godot.Collections.Array() },
                };
            }

            CheckReport report = Phase4Checks.Run(
                ToPlainDict(unitsDict), ToPlainDict(combatDict), ToPlainDict(planningDict),
                shell, layout, levelId);

            var lines = new Godot.Collections.Array();
            foreach (string line in report.Lines) lines.Add(line);
            return new Godot.Collections.Dictionary
            {
                { "ok", report.Ok },
                { "checks", report.Checks },
                { "errors", ToGodotArray(report.Errors) },
                { "lines", lines },
            };
        }

        /// <summary>
        /// 防御塔专项标定自检（纯 Model）：塔数据闸门 + 「6 步兵 vs 2 哨塔 / 2 壁垒塔」微模拟
        /// + 2 项反向验错。参数与 <see cref="Phase4SelfCheck"/> 相同，另加状态表与战斗调参。
        /// </summary>
        public Godot.Collections.Dictionary BalanceSelfCheck(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary shellsDict,
            Godot.Collections.Dictionary layoutsDict,
            Godot.Collections.Dictionary tuningDict,
            Godot.Collections.Dictionary statusesDict,
            string levelId)
        {
            var plainLevels = ToPlainDict(levelsDict);
            var levelRow = FindRow(plainLevels, "levels", levelId);
            if (levelRow == null)
            {
                return new Godot.Collections.Dictionary
                {
                    { "ok", false },
                    { "checks", 0 },
                    { "errors", ToGodotArray(new List<string> { "找不到关卡：" + levelId }) },
                    { "lines", new Godot.Collections.Array() },
                };
            }
            var asm = JValDict(levelRow, "assembly");
            var shell = asm != null ? FindRow(ToPlainDict(shellsDict), "shells", StrOf(asm, "shell")) : null;
            var layout = asm != null ? FindRow(ToPlainDict(layoutsDict), "layouts", StrOf(asm, "player_layout")) : null;
            if (shell == null || layout == null)
            {
                return new Godot.Collections.Dictionary
                {
                    { "ok", false },
                    { "checks", 0 },
                    { "errors", ToGodotArray(new List<string> { "关卡 assembly 缺底壳或布局卡" }) },
                    { "lines", new Godot.Collections.Array() },
                };
            }

            CheckReport report = BalanceChecks.Run(
                ToPlainDict(unitsDict), ToPlainDict(combatDict), ToPlainDict(planningDict),
                plainLevels, shell, layout, ToPlainDict(tuningDict), ToPlainDict(statusesDict), levelId);

            var lines = new Godot.Collections.Array();
            foreach (string line in report.Lines) lines.Add(line);
            return new Godot.Collections.Dictionary
            {
                { "ok", report.Ok },
                { "checks", report.Checks },
                { "errors", ToGodotArray(report.Errors) },
                { "lines", lines },
            };
        }

        /// <summary>
        /// BATON_4 专项自检（纯 Model）：塔群据守判定 / 农场仅上下光环 / 哨塔无光环 /
        /// 2 合 1 之外的放大塔间距与迷你塔摆位。参数与 <see cref="BalanceSelfCheck"/> 相同。
        /// </summary>
        public Godot.Collections.Dictionary Baton4SelfCheck(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary shellsDict,
            Godot.Collections.Dictionary layoutsDict,
            Godot.Collections.Dictionary tuningDict,
            Godot.Collections.Dictionary statusesDict,
            string levelId)
        {
            var plainLevels = ToPlainDict(levelsDict);
            var levelRow = FindRow(plainLevels, "levels", levelId);
            if (levelRow == null)
            {
                return new Godot.Collections.Dictionary
                {
                    { "ok", false },
                    { "checks", 0 },
                    { "errors", ToGodotArray(new List<string> { "找不到关卡：" + levelId }) },
                    { "lines", new Godot.Collections.Array() },
                };
            }
            var asm = JValDict(levelRow, "assembly");
            var shell = asm != null ? FindRow(ToPlainDict(shellsDict), "shells", StrOf(asm, "shell")) : null;
            var layout = asm != null ? FindRow(ToPlainDict(layoutsDict), "layouts", StrOf(asm, "player_layout")) : null;
            if (shell == null || layout == null)
            {
                return new Godot.Collections.Dictionary
                {
                    { "ok", false },
                    { "checks", 0 },
                    { "errors", ToGodotArray(new List<string> { "关卡 assembly 缺底壳或布局卡" }) },
                    { "lines", new Godot.Collections.Array() },
                };
            }

            CheckReport report = Baton4Checks.Run(
                ToPlainDict(unitsDict), ToPlainDict(combatDict), ToPlainDict(planningDict),
                plainLevels, shell, layout, ToPlainDict(tuningDict), ToPlainDict(statusesDict), levelId);

            var lines = new Godot.Collections.Array();
            foreach (string line in report.Lines) lines.Add(line);
            return new Godot.Collections.Dictionary
            {
                { "ok", report.Ok },
                { "checks", report.Checks },
                { "errors", ToGodotArray(report.Errors) },
                { "lines", lines },
            };
        }

        /// <summary>
        /// BATON_8 专项自检（纯 Model）：真实牌堆循环（抽/弃/洗，绝不提前并回）/
        /// 废除牌永不回流 / 单多敌统一的双模分伤草稿。
        /// </summary>
        public Godot.Collections.Dictionary Baton8SelfCheck(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict)
        {
            CheckReport report = Baton8Checks.Run(
                ToPlainDict(unitsDict), ToPlainDict(combatDict), ToPlainDict(planningDict));
            var lines = new Godot.Collections.Array();
            foreach (string line in report.Lines) lines.Add(line);
            return new Godot.Collections.Dictionary
            {
                { "ok", report.Ok },
                { "checks", report.Checks },
                { "errors", ToGodotArray(report.Errors) },
                { "lines", lines },
            };
        }

        /// <summary>
        /// BATON_A 专项自检（纯 Model）：牌堆**真随机**——换种子换牌序、同场重洗不重复、
        /// 常量重新播种的旧路径会被抓红。数值规则一概不碰。
        /// </summary>
        public Godot.Collections.Dictionary DeckRandomnessSelfCheck(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict)
        {
            CheckReport report = DeckRandomnessChecks.Run(
                ToPlainDict(unitsDict), ToPlainDict(combatDict), ToPlainDict(planningDict));
            var lines = new Godot.Collections.Array();
            foreach (string line in report.Lines) lines.Add(line);
            return new Godot.Collections.Dictionary
            {
                { "ok", report.Ok },
                { "checks", report.Checks },
                { "errors", ToGodotArray(report.Errors) },
                { "lines", lines },
            };
        }

        /// <summary>
        /// BATON_D 专项自检（纯 Model）：六对称状态 / 取整律 / 0 底子守卫 /
        /// 1 攻+胆怯 = 0 伤 / 1 攻+愤怒 = 2 攻 / 狂怒 ×1.6 / 虚弱 ×0.5。
        /// </summary>
        public Godot.Collections.Dictionary Baton9StatusSelfCheck(
            Godot.Collections.Dictionary statusesDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary unitsDict = null)
        {
            CheckReport report = StatusFormulaChecks.Run(
                ToPlainDict(statusesDict), ToPlainDict(combatDict),
                unitsDict == null ? null : ToPlainDict(unitsDict));
            return ReportToDict(report);
        }

        /// <summary>
        /// BATON_9 专项自检（纯 Model）：统一策略总线（通用征募 / 被动邻格 / 专属触发 / 星级继承 / 泛化效果）。
        /// </summary>
        public Godot.Collections.Dictionary Baton9StrategySelfCheck(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary shellsDict,
            Godot.Collections.Dictionary layoutsDict,
            string levelId)
        {
            if (!TryResolveShellLayout(levelsDict, shellsDict, layoutsDict, levelId,
                    out IDictionary<string, object> shell, out IDictionary<string, object> layout, out string error))
                return ErrorReport(error);
            CheckReport report = UnifiedStrategyChecks.Run(
                ToPlainDict(planningDict), ToPlainDict(unitsDict), ToPlainDict(combatDict), shell, layout);
            return ReportToDict(report);
        }

        /// <summary>
        /// BATON_9 专项自检（纯 Model）：建造升星 = 星级相加（1+1=2 / 2+1=3 / 1+2=3 / 3★满拒绝）。
        /// </summary>
        public Godot.Collections.Dictionary Baton9StarSelfCheck(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary shellsDict,
            Godot.Collections.Dictionary layoutsDict,
            string levelId)
        {
            if (!TryResolveShellLayout(levelsDict, shellsDict, layoutsDict, levelId,
                    out IDictionary<string, object> shell, out IDictionary<string, object> layout, out string error))
                return ErrorReport(error);
            CheckReport report = StarSumMergeChecks.Run(
                ToPlainDict(planningDict), ToPlainDict(unitsDict), ToPlainDict(combatDict), shell, layout);
            return ReportToDict(report);
        }

        /// <summary>
        /// **BATON_E 专项自检**（纯 Model）：60 秒平局 / 四维标签 / 三阶控制矩阵 /
        /// 六段技能原子 / 付费科技双入口（商店 2 位 + 营火付费研究）/ 冲锋 AI。
        /// </summary>
        public Godot.Collections.Dictionary BatonESelfCheck(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary shellsDict,
            Godot.Collections.Dictionary layoutsDict,
            Godot.Collections.Dictionary tuningDict,
            Godot.Collections.Dictionary statusesDict,
            Godot.Collections.Dictionary techsDict,
            Godot.Collections.Dictionary runConfigDict,
            Godot.Collections.Dictionary scrollsDict,
            Godot.Collections.Dictionary eventsDict,
            string levelId)
        {
            CheckReport report = BatonEChecks.Run(
                ToPlainDict(unitsDict), ToPlainDict(combatDict), ToPlainDict(planningDict),
                ToPlainDict(levelsDict), ToPlainDict(shellsDict), ToPlainDict(layoutsDict),
                ToPlainDict(tuningDict), ToPlainDict(statusesDict), ToPlainDict(techsDict),
                ToPlainDict(runConfigDict), ToPlainDict(scrollsDict), ToPlainDict(eventsDict),
                levelId);
            return ReportToDict(report);
        }

        /// <summary>
        /// BATON_12 专项自检（纯 Model）：8 项新机制 + 18+ 卡牌 + 5 场第一层遭遇战。
        /// </summary>
        public Godot.Collections.Dictionary Baton12SelfCheck(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary statusesDict,
            Godot.Collections.Dictionary enemiesDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary shellsDict,
            Godot.Collections.Dictionary layoutsDict)
        {
            if (!TryResolveShellLayout(levelsDict, shellsDict, layoutsDict, "level_t1_01_gnoll_sentry",
                    out IDictionary<string, object> shellDict, out IDictionary<string, object> layoutDict,
                    out string error))
            {
                return ErrorReport(error);
            }
            CheckReport report = Baton12Checks.Run(
                ToPlainDict(unitsDict), ToPlainDict(combatDict), ToPlainDict(planningDict),
                ToPlainDict(statusesDict), ToPlainDict(enemiesDict), ToPlainDict(levelsDict),
                shellDict, layoutDict);
            return ReportToDict(report);
        }

        // =================================================================
        // BATON_13：长局（7 层微缩肉鸽）—— 会话生命周期 / 状态查询 / 玩家选择
        // =================================================================
        public Godot.Collections.Dictionary RunNew(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary runConfigDict,
            Godot.Collections.Dictionary scrollsDict,
            Godot.Collections.Dictionary eventsDict,
            int seed)
        {
            var notes = new List<string>();
            var rules = CombatRules.FromDict(ToPlainDict(combatDict));
            var units = UnitCatalog.FromDict(ToPlainDict(unitsDict), rules, notes);
            var planning = PlanningConfig.FromDict(ToPlainDict(planningDict), units, notes);
            var levels = LevelSet.FromDict(ToPlainDict(levelsDict), units, notes);
            var cfg = RunConfig.FromDict(ToPlainDict(runConfigDict), notes);
            var scrolls = ScrollCatalog.FromDict(ToPlainDict(scrollsDict), notes);
            var events = EventCatalog.FromDict(ToPlainDict(eventsDict), notes);

            var errors = new List<string>();
            errors.AddRange(notes);
            errors.AddRange(cfg.Validate());
            errors.AddRange(cfg.ValidateLevels(levels));
            errors.AddRange(scrolls.Validate());
            errors.AddRange(events.Validate(scrolls));
            foreach (string id in cfg.ScrollPool)
                if (scrolls.Get(id) == null) errors.Add($"run_config：卷轴池引用不存在的卷轴 {id}");
            if (errors.Count > 0)
            {
                return new Godot.Collections.Dictionary
                {
                    { "ok", false },
                    { "handle", 0 },
                    { "errors", ToGodotArray(errors) },
                };
            }

            RunState run = RunState.Create(cfg, planning, levels, scrolls, events, seed);
            int handle = _nextRunHandle++;
            _runs[handle] = run;
            var d = RunInfoDict(run);
            d["ok"] = true;
            d["handle"] = handle;
            d["errors"] = new Godot.Collections.Array();
            return d;
        }

        public void RunFree(int handle)
        {
            _runs.Remove(handle);
        }

        private RunState Run(int handle)
        {
            _runs.TryGetValue(handle, out RunState run);
            return run;
        }

        /// <summary>
        /// **给长局挂上科技表**（BATON_E）：必须在进入商店/营火节点之前调用，
        /// 否则商店的 2 个科技位会是空的。返回挂载后的长局快照。
        /// </summary>
        public Godot.Collections.Dictionary RunAttachTechs(int handle, Godot.Collections.Dictionary techDict)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            var notes = new List<string>();
            var catalog = TechCatalog.FromDict(ToPlainDict(techDict), notes);
            var errors = catalog.Validate();
            if (errors.Count > 0)
            {
                return new Godot.Collections.Dictionary
                {
                    { "ok", false },
                    { "errors", ToGodotArray(errors) },
                    { "notes", ToGodotArray(notes) },
                };
            }
            run.Techs = catalog;
            var d = RunInfoDict(run);
            d["ok"] = true;
            d["tech_count"] = catalog.Count;
            d["notes"] = ToGodotArray(notes);
            return d;
        }

        /// <summary>
        /// **把长局已研究的科技绑定到战役会话**（BATON_E）：每次进战斗前调一次。
        /// 加成只作用于己方单位（`side == 0`）。
        /// </summary>
        public Godot.Collections.Dictionary CampaignBindTechs(int handle,
            Godot.Collections.Dictionary techDict, Godot.Collections.Array researched)
        {
            CampaignSession session = Session(handle);
            if (session == null) return Err("会话已失效");
            var notes = new List<string>();
            var catalog = TechCatalog.FromDict(ToPlainDict(techDict), notes);
            var ids = new List<string>();
            if (researched != null)
            {
                foreach (Variant v in researched)
                {
                    string id = v.AsString();
                    if (!string.IsNullOrEmpty(id)) ids.Add(id);
                }
            }
            session.SetTechs(catalog, ids);
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "researched", ToGodotArray(ids) },
                { "tech_count", catalog.Count },
            };
        }

        public Godot.Collections.Dictionary RunInfo(int handle)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            var d = RunInfoDict(run);
            d["ok"] = true;
            return d;
        }

        public Godot.Collections.Dictionary RunDeck(int handle)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "deck", RunDeckArray(run.DeckRows()) },
                { "count", run.Deck.Count },
            };
        }

        public Godot.Collections.Dictionary RunEnterNode(int handle, int nodeId)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            RunEnterResult res = run.EnterNode(nodeId);
            var d = RunInfoDict(run);
            d["ok"] = res.Ok;
            d["reason"] = res.Reason;
            d["enter"] = new Godot.Collections.Dictionary
            {
                { "ok", res.Ok },
                { "reason", res.Reason },
                { "kind", res.Kind },
                { "node_id", res.NodeId },
                { "node_type", res.NodeType },
                { "level_id", res.LevelId },
            };
            return d;
        }

        public Godot.Collections.Dictionary RunBattleFinished(int handle, string outcome, int playerHp)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            RunActionResult res = run.BattleFinished(outcome, playerHp);
            var d = RunInfoDict(run);
            d["ok"] = res.Ok;
            d["reason"] = res.Reason;
            d["battle"] = new Godot.Collections.Dictionary
            {
                { "ok", res.Ok },
                { "reason", res.Reason },
                { "victory", run.Victory },
                { "run_over", run.Finished },
                { "reward_pending", run.PendingReward != null },
                { "hp", run.Hp },
            };
            return d;
        }

        public Godot.Collections.Dictionary RunRewardClaimGold(int handle)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            int gained = run.ClaimRewardGold();
            var d = RunInfoDict(run);
            d["ok"] = gained > 0;
            d["gained"] = gained;
            return d;
        }

        /// <summary>BATON_14：领取本场卷轴入袋（数据槽；效果留第 15 棒）。</summary>
        public Godot.Collections.Dictionary RunRewardClaimScroll(int handle)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            string gained = run.ClaimRewardScroll();
            var d = RunInfoDict(run);
            d["ok"] = !string.IsNullOrEmpty(gained);
            d["scroll_id"] = gained ?? "";
            return d;
        }

        public Godot.Collections.Dictionary RunRewardChoose(int handle, int index)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            RunActionResult res = run.ChooseRewardCard(index);
            var d = RunInfoDict(run);
            d["ok"] = res.Ok;
            d["reason"] = res.Reason;
            d["card_id"] = res.CardId;
            return d;
        }

        public Godot.Collections.Dictionary RunRewardSkip(int handle)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            RunActionResult res = run.SkipRewardCards();
            var d = RunInfoDict(run);
            d["ok"] = res.Ok;
            d["reason"] = res.Reason;
            return d;
        }

        public Godot.Collections.Dictionary RunRewardLeave(int handle)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            run.LeaveReward();
            var d = RunInfoDict(run);
            d["ok"] = true;
            return d;
        }

        public Godot.Collections.Dictionary RunShopBuy(int handle, int slot)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            RunActionResult res = run.BuyShopCard(slot);
            var d = RunInfoDict(run);
            d["ok"] = res.Ok;
            d["reason"] = res.Reason;
            d["action"] = new Godot.Collections.Dictionary
            {
                { "ok", res.Ok },
                { "reason", res.Reason },
                { "card_id", res.CardId },
                { "price", res.Price },
            };
            return d;
        }

        /// <summary>买一格科技（BATON_E）：槽号对应商店的 2 个固定科技位。</summary>
        public Godot.Collections.Dictionary RunShopBuyTech(int handle, int slot)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            RunActionResult res = run.BuyShopTech(slot);
            var d = RunInfoDict(run);
            d["ok"] = res.Ok;
            d["reason"] = res.Reason;
            d["action"] = new Godot.Collections.Dictionary
            {
                { "ok", res.Ok },
                { "reason", res.Reason },
                { "tech_id", res.CardId },
                { "price", res.Price },
            };
            return d;
        }

        public Godot.Collections.Dictionary RunShopRemove(int handle, int deckIndex)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            RunActionResult res = run.RemoveShopCard(deckIndex);
            var d = RunInfoDict(run);
            d["ok"] = res.Ok;
            d["reason"] = res.Reason;
            d["action"] = new Godot.Collections.Dictionary
            {
                { "ok", res.Ok },
                { "reason", res.Reason },
                { "card_id", res.CardId },
                { "price", res.Price },
            };
            return d;
        }

        public Godot.Collections.Dictionary RunShopLeave(int handle)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            run.LeaveShop();
            var d = RunInfoDict(run);
            d["ok"] = true;
            return d;
        }

        public Godot.Collections.Dictionary RunCampfireRest(int handle)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            RunActionResult res = run.RestAtCampfire();
            var d = RunInfoDict(run);
            d["ok"] = res.Ok;
            d["reason"] = res.Reason;
            d["healed"] = res.Amount;
            return d;
        }

        /// <summary>营火主行动之二：免费科研（BATON_06B；费用读 run_config.campfire.research_cost，正式 = 0）。</summary>
        public Godot.Collections.Dictionary RunCampfireResearch(int handle, string techId)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            RunActionResult res = run.ResearchAtCampfire(techId);
            var d = RunInfoDict(run);
            d["ok"] = res.Ok;
            d["reason"] = res.Reason;
            d["tech_id"] = res.CardId;
            d["price"] = res.Price;
            return d;
        }

        public Godot.Collections.Dictionary RunCampfireLeave(int handle)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            run.LeaveCampfire();
            var d = RunInfoDict(run);
            d["ok"] = true;
            return d;
        }

        // =================================================================
        // BATON_08：宝箱房（金币 + 建筑牌三选一 → 直接入牌组 / 可跳过）
        // =================================================================
        public Godot.Collections.Dictionary RunChestChoose(int handle, int index)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            RunActionResult res = run.ChooseChestCard(index);
            var d = RunInfoDict(run);
            d["ok"] = res.Ok;
            d["reason"] = res.Reason;
            d["card_id"] = res.CardId;
            d["index"] = res.Amount;
            return d;
        }

        public Godot.Collections.Dictionary RunChestSkip(int handle)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            RunActionResult res = run.SkipChestCards();
            var d = RunInfoDict(run);
            d["ok"] = res.Ok;
            d["reason"] = res.Reason;
            return d;
        }

        public Godot.Collections.Dictionary RunChestLeave(int handle)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            run.LeaveChest();
            var d = RunInfoDict(run);
            d["ok"] = true;
            return d;
        }

        // =================================================================
        // BATON_15：卷轴使用 / 丢弃 / 商店货架 / 随机事件
        // =================================================================
        /// <summary>规划期使用一张卷轴（runHandle + 当前战斗 campaignHandle）。</summary>
        public Godot.Collections.Dictionary RunUseScroll(int runHandle, int campaignHandle, int slot)
        {
            RunState run = Run(runHandle);
            CampaignSession session = Session(campaignHandle);
            if (run == null) return Err("长局会话已失效");
            if (session == null) return Err("战斗会话已失效");
            bool planning = session.PhaseName == "planning";
            RunActionResult res = run.UseScroll(slot, session.Match, session.Player,
                session.Enemies, planning);
            var d = RunInfoDict(run);
            d["ok"] = res.Ok;
            d["reason"] = res.Reason;
            d["action"] = new Godot.Collections.Dictionary
            {
                { "ok", res.Ok },
                { "reason", res.Reason },
                { "scroll_id", res.CardId },
                { "amount", res.Amount },
            };
            return d;
        }

        public Godot.Collections.Dictionary RunDiscardScroll(int handle, int slot)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            string id = run.DiscardScroll(slot);
            var d = RunInfoDict(run);
            d["ok"] = !string.IsNullOrEmpty(id);
            d["reason"] = string.IsNullOrEmpty(id) ? "scroll_slot" : "ok";
            d["scroll_id"] = id;
            return d;
        }

        public Godot.Collections.Dictionary RunShopBuyScroll(int handle, int slot)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            RunActionResult res = run.BuyShopScroll(slot);
            var d = RunInfoDict(run);
            d["ok"] = res.Ok;
            d["reason"] = res.Reason;
            d["action"] = new Godot.Collections.Dictionary
            {
                { "ok", res.Ok },
                { "reason", res.Reason },
                { "scroll_id", res.CardId },
                { "price", res.Price },
            };
            return d;
        }

        public Godot.Collections.Dictionary RunEventChoose(int handle, int option, int deckIndex)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            RunActionResult res = run.ChooseEventOption(option, deckIndex);
            var d = RunInfoDict(run);
            d["ok"] = res.Ok;
            d["reason"] = res.Reason;
            d["action"] = new Godot.Collections.Dictionary
            {
                { "ok", res.Ok },
                { "reason", res.Reason },
                { "card_id", res.CardId },
                { "amount", res.Amount },
            };
            return d;
        }

        public Godot.Collections.Dictionary RunEventLeave(int handle)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            run.LeaveEvent();
            var d = RunInfoDict(run);
            d["ok"] = true;
            return d;
        }

        /// <summary>
        /// BATON_F：多选版事件结算（变换 2 张 / 连删多张）。牌组下标按点选顺序传，
        /// 规则层校验数量 / 越界 / 去重，界面不自己挑。
        /// </summary>
        public Godot.Collections.Dictionary RunEventChooseMany(int handle, int option,
            Godot.Collections.Array deckIndexes)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            var picks = new List<int>();
            if (deckIndexes != null)
            {
                foreach (Variant v in deckIndexes)
                {
                    if (v.VariantType == Variant.Type.Int) picks.Add(v.AsInt32());
                }
            }
            RunActionResult res = run.ChooseEventOption(option, picks);
            var d = RunInfoDict(run);
            d["ok"] = res.Ok;
            d["reason"] = res.Reason;
            d["action"] = new Godot.Collections.Dictionary
            {
                { "ok", res.Ok },
                { "reason", res.Reason },
                { "card_id", res.CardId },
                { "amount", res.Amount },
            };
            return d;
        }

        /// <summary>
        /// BATON_F：给长局挂上附魔 / 遗物注册表（必须在第一次进事件 / 商店之前调用）。
        /// 顺带用带目录的校验把 events.json 的跨表引用（附魔 / 遗物 / 诅咒）复核一遍。
        /// </summary>
        public Godot.Collections.Dictionary RunAttachCollections(int handle,
            Godot.Collections.Dictionary enchantDict, Godot.Collections.Dictionary relicDict)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            var notes = new List<string>();
            EnchantmentCatalog enchants = EnchantmentCatalog.FromDict(ToPlainDict(enchantDict), notes);
            RelicCatalog relics = RelicCatalog.FromDict(ToPlainDict(relicDict), notes);
            var errors = new List<string>(notes);
            errors.AddRange(enchants.Validate());
            errors.AddRange(relics.Validate());
            errors.AddRange(run.EventDefs.Validate(run.ScrollDefs, enchants, relics, run.Planning));
            if (errors.Count > 0)
            {
                return new Godot.Collections.Dictionary
                {
                    { "ok", false },
                    { "errors", ToGodotArray(errors) },
                    { "notes", ToGodotArray(notes) },
                };
            }
            run.Enchantments = enchants;
            run.RelicDefs = relics;
            var d = RunInfoDict(run);
            d["ok"] = true;
            d["enchant_count"] = enchants.Count;
            d["relic_count"] = relics.Count;
            return d;
        }

        /// <summary>截图 / 自检专用：直接拾取一件遗物（仍走生产 GrantRelic，含 pickup_ops）。</summary>
        public Godot.Collections.Dictionary RunDebugGrantRelic(int handle, string relicId)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            RunActionResult res = run.GrantRelic(relicId);
            var d = RunInfoDict(run);
            d["ok"] = res.Ok;
            d["reason"] = res.Reason;
            return d;
        }

        /// <summary>截图 / 自检专用：把一张卷轴直接塞进背包（仍走生产 GrantScroll）。</summary>
        public Godot.Collections.Dictionary RunDebugGrantScroll(int handle, string scrollId)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            bool ok = run.GrantScroll(scrollId);
            var d = RunInfoDict(run);
            d["ok"] = ok;
            d["reason"] = ok ? "ok" : "scroll_slots_full";
            return d;
        }

        /// <summary>
        /// 截图专用导航：沿真实出边走到指定类型（可选事件 id）的节点并进入它。
        /// 中间节点按生产规则自动结算（战斗胜 / 商店离场 / 营火离场 / 事件选安全项）。
        /// </summary>
        public Godot.Collections.Dictionary RunDebugNavigateTo(int handle, string nodeType, string eventId)
        {
            RunState run = Run(handle);
            if (run == null) return Err("长局会话已失效");
            RunNode node = RunNavigator.NavigateTo(run,
                n => n.Type == nodeType &&
                     (string.IsNullOrEmpty(eventId) || n.EventId == eventId));
            var d = RunInfoDict(run);
            d["ok"] = node != null;
            d["reason"] = node != null ? "ok" : "unreachable";
            d["enter"] = new Godot.Collections.Dictionary
            {
                { "ok", node != null },
                { "node_id", node != null ? node.Id : -1 },
                { "node_type", node != null ? node.Type : "" },
                { "level_id", node != null ? run.ResolveNodeLevel(node) : "" },
                { "event_id", node != null ? node.EventId : "" },
            };
            return d;
        }

        /// <summary>BATON_15：地图拓扑 50 seed 自检（纯 Model）。</summary>
        public Godot.Collections.Dictionary MapTopologySelfCheck(
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary runConfigDict,
            Godot.Collections.Dictionary eventsDict)
        {
            var notes = new List<string>();
            var cfg = RunConfig.FromDict(ToPlainDict(runConfigDict), notes);
            var events = EventCatalog.FromDict(ToPlainDict(eventsDict), notes);
            CheckReport report = MapTopologyChecks.Run(cfg, events.Ids());
            return ReportToDict(report);
        }

        /// <summary>BATON_15：5 种卷轴 / 3 槽 / 商店买卖自检（纯 Model）。</summary>
        public Godot.Collections.Dictionary ScrollSelfCheck(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary statusesDict,
            Godot.Collections.Dictionary runConfigDict,
            Godot.Collections.Dictionary scrollsDict,
            Godot.Collections.Dictionary eventsDict,
            Godot.Collections.Dictionary shellsDict,
            Godot.Collections.Dictionary layoutsDict,
            Godot.Collections.Dictionary enemiesDict)
        {
            var notes = new List<string>();
            var rules = CombatRules.FromDict(ToPlainDict(combatDict));
            var units = UnitCatalog.FromDict(ToPlainDict(unitsDict), rules, notes);
            var statuses = StatusCatalog.FromDict(ToPlainDict(statusesDict), notes);
            var planning = PlanningConfig.FromDict(ToPlainDict(planningDict), units, notes);
            var levels = LevelSet.FromDict(ToPlainDict(levelsDict), units, notes);
            var cfg = RunConfig.FromDict(ToPlainDict(runConfigDict), notes);
            var scrolls = ScrollCatalog.FromDict(ToPlainDict(scrollsDict), notes);
            var events = EventCatalog.FromDict(ToPlainDict(eventsDict), notes);
            var enemies = EnemyCatalog.FromDict(ToPlainDict(enemiesDict), notes);
            if (!TryResolveShellLayout(levelsDict, shellsDict, layoutsDict,
                    "level_t1_01_gnoll_sentry", out IDictionary<string, object> shell,
                    out IDictionary<string, object> layout, out string error))
            {
                return ErrorReport(error);
            }
            CheckReport report = ScrollChecks.Run(cfg, planning, units, statuses, levels,
                scrolls, events, shell, layout, enemies);
            return ReportToDict(report);
        }

        /// <summary>BATON_15：5 个随机事件 × 全部选项分支自检（纯 Model）。</summary>
        public Godot.Collections.Dictionary EventSelfCheck(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary statusesDict,
            Godot.Collections.Dictionary runConfigDict,
            Godot.Collections.Dictionary scrollsDict,
            Godot.Collections.Dictionary eventsDict)
        {
            var notes = new List<string>();
            var rules = CombatRules.FromDict(ToPlainDict(combatDict));
            var units = UnitCatalog.FromDict(ToPlainDict(unitsDict), rules, notes);
            var planning = PlanningConfig.FromDict(ToPlainDict(planningDict), units, notes);
            var levels = LevelSet.FromDict(ToPlainDict(levelsDict), units, notes);
            var cfg = RunConfig.FromDict(ToPlainDict(runConfigDict), notes);
            var scrolls = ScrollCatalog.FromDict(ToPlainDict(scrollsDict), notes);
            var events = EventCatalog.FromDict(ToPlainDict(eventsDict), notes);
            CheckReport report = EventChecks.Run(cfg, planning, levels, scrolls, events);
            return ReportToDict(report);
        }

        /// <summary>
        /// **BATON_F 专项自检**（纯 Model）：统一附魔 / 遗物同源 / 六条事件原子效果 /
        /// 6 个第一层联盟事件 × 全部选项。附魔与遗物数据走 `enchantments.json` / `relics.json`。
        /// </summary>
        public Godot.Collections.Dictionary BatonFSelfCheck(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary statusesDict,
            Godot.Collections.Dictionary runConfigDict,
            Godot.Collections.Dictionary scrollsDict,
            Godot.Collections.Dictionary eventsDict,
            Godot.Collections.Dictionary enchantmentsDict,
            Godot.Collections.Dictionary relicsDict,
            Godot.Collections.Dictionary techsDict,
            Godot.Collections.Dictionary shellsDict,
            Godot.Collections.Dictionary layoutsDict)
        {
            var notes = new List<string>();
            var rules = CombatRules.FromDict(ToPlainDict(combatDict));
            var units = UnitCatalog.FromDict(ToPlainDict(unitsDict), rules, notes);
            // CAMP_REFORGE_06B：正式开局已改为九格空盘；附魔探针以显式过渡营地测试初态跑真实出牌。
            var planning = PlanningConfig.FromDict(TestLayouts.WithTransitionCamp(ToPlainDict(planningDict)), units, notes);
            var levels = LevelSet.FromDict(ToPlainDict(levelsDict), units, notes);
            var cfg = RunConfig.FromDict(ToPlainDict(runConfigDict), notes);
            var scrolls = ScrollCatalog.FromDict(ToPlainDict(scrollsDict), notes);
            var events = EventCatalog.FromDict(ToPlainDict(eventsDict), notes);
            var enchants = EnchantmentCatalog.FromDict(ToPlainDict(enchantmentsDict), notes);
            var relics = RelicCatalog.FromDict(ToPlainDict(relicsDict), notes);
            var techs = TechCatalog.FromDict(ToPlainDict(techsDict), notes);
            if (!TryResolveShellLayout(levelsDict, shellsDict, layoutsDict,
                    "level_t1_01_gnoll_sentry", out IDictionary<string, object> shell,
                    out IDictionary<string, object> layout, out string error))
            {
                return ErrorReport(error);
            }
            CheckReport report = BatonFChecks.Run(cfg, planning, levels, scrolls, events,
                enchants, relics, units, techs, shell, layout);
            return ReportToDict(report);
        }

        /// <summary>BATON_13 长局全流程自检（纯 Model）。</summary>
        public Godot.Collections.Dictionary RunLoopSelfCheck(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary statusesDict,
            Godot.Collections.Dictionary runConfigDict,
            Godot.Collections.Dictionary scrollsDict,
            Godot.Collections.Dictionary eventsDict,
            Godot.Collections.Dictionary shellsDict,
            Godot.Collections.Dictionary layoutsDict)
        {
            if (!TryResolveShellLayout(levelsDict, shellsDict, layoutsDict, "level_t1_01_gnoll_sentry",
                    out IDictionary<string, object> shellDict, out IDictionary<string, object> layoutDict,
                    out string error))
            {
                return ErrorReport(error);
            }
            CheckReport report = RunLoopChecks.Run(
                ToPlainDict(unitsDict), ToPlainDict(combatDict), ToPlainDict(planningDict),
                ToPlainDict(levelsDict), ToPlainDict(statusesDict), ToPlainDict(runConfigDict),
                ToPlainDict(scrollsDict), ToPlainDict(eventsDict), shellDict, layoutDict);
            return ReportToDict(report);
        }

        private static Godot.Collections.Dictionary RunInfoDict(RunState run)
        {
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "seed", run.Seed },
                { "hp", run.Hp },
                { "max_hp", run.MaxHp },
                { "gold", run.Gold },
                { "layer", run.CurrentLayer },
                { "layers", run.LayerCount },
                { "layer_reached", run.LayerReached },
                { "finished", run.Finished },
                { "victory", run.Victory },
                { "removed", run.RemovedCards },
                { "enemies_defeated", run.EnemiesDefeated },
                { "gold_earned", run.GoldEarned },
                { "scrolls", ScrollArray(run.Scrolls) },
                { "scroll_slots", run.ScrollSlots },
                { "scroll_miss_streak", run.ScrollMissStreak },
                { "active_node", run.ActiveNodeId },
                { "deck_count", run.Deck.Count },
                { "deck", RunDeckArray(run.DeckRows()) },
                { "nodes", RunNodesArray(run) },
                { "available", RunIdArray(run.AvailableNodes()) },
                { "pending_reward", RunRewardDict(run.PendingReward) },
                { "shop", RunShopDict(run) },
                { "campfire", RunCampfireDict(run) },
                { "chest", RunChestDict(run) },
                { "researched_techs", ScrollArray(run.ResearchedTechs) },
                { "relics", RunRelicArray(run) },
                { "queued_battle", RunQueuedBattleDict(run) },
                { "event", RunEventDict(run) },
            };
        }

        /// <summary>本局遗物（顶栏 / 事件结果 / 自检读它）。</summary>
        private static Godot.Collections.Array RunRelicArray(RunState run)
        {
            var arr = new Godot.Collections.Array();
            foreach (string id in run.Relics)
            {
                RelicDef def = run.RelicDefs.Get(id);
                arr.Add(new Godot.Collections.Dictionary
                {
                    { "id", id },
                    { "name_key", def != null ? def.NameKey : "" },
                    { "desc_key", def != null ? def.DescKey : "" },
                    { "icon", def != null ? def.Icon : "" },
                    { "rarity", def != null ? def.Rarity : CardRarities.Common },
                });
            }
            return arr;
        }

        /// <summary>事件排出来的额外战斗（RunRoot 读它决定是否立刻开打）。</summary>
        private static Godot.Collections.Dictionary RunQueuedBattleDict(RunState run)
        {
            RunQueuedBattle battle = run.QueuedBattle;
            if (battle == null) return null;
            return new Godot.Collections.Dictionary
            {
                { "level_id", battle.LevelId },
                { "elite", battle.Elite },
                { "gold", battle.GoldReward },
                { "rare_card", battle.RareCard },
                { "source_event_id", battle.SourceEventId },
            };
        }

        private static Godot.Collections.Array ScrollArray(List<string> ids)
        {
            var arr = new Godot.Collections.Array();
            if (ids == null) return arr;
            foreach (string id in ids) arr.Add(id ?? "");
            return arr;
        }

        private static Godot.Collections.Array RunDeckArray(List<RunDeckRow> rows)
        {
            var arr = new Godot.Collections.Array();
            foreach (RunDeckRow row in rows)
            {
                arr.Add(new Godot.Collections.Dictionary
                {
                    { "index", row.Index },
                    { "card_id", row.CardId },
                    { "upgraded", row.Upgraded },
                    { "can_upgrade", row.CanUpgrade },
                    { "rarity", row.Rarity },
                    { "card_type", row.CardType },
                    { "lifecycle", row.Lifecycle },
                    { "ethereal", row.Ethereal },
                    { "cost_cp", row.CostCp },
                    { "building_star", row.BuildingStar },
                    { "name_key", row.NameKey },
                    { "desc_key", row.DescKey },
                    { "display_name", row.DisplayName },
                    { "unit_id", row.UnitId },
                    { "building_id", row.BuildingId },
                    { "effect", row.Effect },
                    { "permanent", row.Permanent },
                    { "target_mode", row.TargetMode },
                    { "star", 1 },
                    { "free_this_turn", false },
                    { "enchantment_id", row.EnchantmentId },
                    { "enchantment_name_key", row.EnchantmentNameKey },
                    { "enchantment_desc_key", row.EnchantmentDescKey },
                    { "enchantment_icon", row.EnchantmentIcon },
                    { "enchantment_effect", row.EnchantmentEffect },
                    { "enchantment_value", row.EnchantmentValue },
                    { "enchantment_min", row.EnchantmentMin },
                    { "enchantment_max", row.EnchantmentMax },
                    { "unplayable", row.Unplayable },
                    { "curse", row.Curse },
                });
            }
            return arr;
        }

        private static Godot.Collections.Array RunNodesArray(RunState run)
        {
            var arr = new Godot.Collections.Array();
            foreach (RunNode node in run.Nodes)
            {
                var next = new Godot.Collections.Array();
                foreach (int id in node.Next) next.Add(id);
                arr.Add(new Godot.Collections.Dictionary
                {
                    { "id", node.Id },
                    { "layer", node.Layer },
                    { "index", node.Index },
                    { "type", node.Type },
                    { "level_id", run.ResolveNodeLevel(node) },
                    { "event_id", node.EventId ?? "" },
                    { "state", run.NodeState(node) },
                    { "completed", node.Completed },
                    { "next", next },
                });
            }
            return arr;
        }

        private static Godot.Collections.Array RunIdArray(List<RunNode> nodes)
        {
            var arr = new Godot.Collections.Array();
            foreach (RunNode node in nodes) arr.Add(node.Id);
            return arr;
        }

        private static Godot.Collections.Dictionary RunRewardDict(RunRewardPending pending)
        {
            if (pending == null) return null;
            var choices = new Godot.Collections.Array();
            foreach (string id in pending.CardChoices) choices.Add(id);
            return new Godot.Collections.Dictionary
            {
                { "node_id", pending.NodeId },
                { "node_type", pending.NodeType },
                { "gold", pending.Gold },
                { "gold_claimed", pending.GoldClaimed },
                { "resolved", pending.Resolved },
                { "skipped", pending.Skipped },
                { "chosen_card_id", pending.ChosenCardId },
                { "scroll_id", pending.ScrollId ?? "" },
                { "scroll_claimed", pending.ScrollClaimed },
                { "choices", choices },
            };
        }

        private static Godot.Collections.Dictionary RunShopDict(RunState run)
        {
            if (run.Shop == null) return null;
            var cards = new Godot.Collections.Array();
            for (int i = 0; i < run.Shop.Cards.Count; i++)
            {
                RunShopCard card = run.Shop.Cards[i];
                cards.Add(new Godot.Collections.Dictionary
                {
                    { "slot", i },
                    { "card_id", card.CardId },
                    { "rarity", card.Rarity },
                    { "price", card.Price },
                    { "sold", card.Sold },
                });
            }
            var scrolls = new Godot.Collections.Array();
            for (int i = 0; i < run.Shop.Scrolls.Count; i++)
            {
                RunShopScroll scroll = run.Shop.Scrolls[i];
                scrolls.Add(new Godot.Collections.Dictionary
                {
                    { "slot", i },
                    { "scroll_id", scroll.ScrollId },
                    { "price", scroll.Price },
                    { "sold", scroll.Sold },
                });
            }
            return new Godot.Collections.Dictionary
            {
                { "node_id", run.Shop.NodeId },
                { "cards", cards },
                { "scrolls", scrolls },
                { "techs", ShopTechArray(run.Shop) },
                { "remove_price", run.ShopRemovePrice },
                { "removals_left", run.ShopRemovalsLeft },
                { "removals_used", run.Shop.RemovalsUsed },
            };
        }

        /// <summary>当前随机事件节点的只读快照（EventScreen 的唯一数据源）。</summary>
        private static Godot.Collections.Dictionary RunEventDict(RunState run)
        {
            if (run.Event == null) return null;
            EventDef def = run.ActiveEventDef;
            var options = new Godot.Collections.Array();
            if (def != null)
            {
                for (int i = 0; i < def.Options.Count; i++)
                {
                    EventOptionDef opt = def.Options[i];
                    options.Add(new Godot.Collections.Dictionary
                    {
                        { "index", i },
                        { "id", opt.Id },
                        { "label_key", opt.LabelKey },
                        { "result_key", opt.ResultKey },
                        { "need_card", opt.NeedsCardPick },
                        { "pick_mode", opt.PickMode },
                        { "pick_count", opt.PickCount },
                        { "pick_card_type", opt.PickCardType },
                        { "pick_enchant_id", opt.PickEnchantId },
                        { "cost_hp", opt.CostHp },
                        { "cost_gold", opt.CostGold },
                    });
                }
            }
            var numbers = new Godot.Collections.Dictionary();
            foreach (var pair in run.Event.Numbers) numbers[pair.Key] = pair.Value;
            return new Godot.Collections.Dictionary
            {
                { "node_id", run.Event.NodeId },
                { "event_id", run.Event.EventId },
                { "title_key", def != null ? def.TitleKey : "" },
                { "desc_key", def != null ? def.DescKey : "" },
                { "art", def != null ? def.Art : "" },
                { "resolved", run.Event.Resolved },
                { "chosen_option", run.Event.ChosenOption },
                { "result_key", run.Event.ResultKey },
                { "result_card_id", run.Event.ResultCardId },
                { "result_scroll_id", run.Event.ResultScrollId },
                { "result_enchant_id", run.Event.ResultEnchantId },
                { "result_relic_id", run.Event.ResultRelicId },
                { "result_tech_id", run.Event.ResultTechId },
                { "result_curse_id", run.Event.ResultCurseId },
                { "result_amount", run.Event.ResultAmount },
                { "pending_battle", run.Event.PendingBattle },
                { "numbers", numbers },
                { "options", options },
            };
        }

        private static Godot.Collections.Dictionary RunCampfireDict(RunState run)
        {
            if (run.Campfire == null) return null;
            return new Godot.Collections.Dictionary
            {
                { "node_id", run.Campfire.NodeId },
                { "heal_amount", run.CampfireHealAmount },
                { "rested", run.Campfire.Rested },
                { "healed", run.Campfire.Healed },
                // BATON_06B legacy：锻造已退出正式玩法；字段保留供旧快照读取方兼容，恒 false / ""。
                { "forged", false },
                { "forged_card_id", "" },
                { "can_forge", false },
                { "researched", run.Campfire.Researched },
                { "researched_tech_id", run.Campfire.ResearchedTechId },
                { "acted", run.CampfireActed },
                { "prep_actions", run.Campfire.PrepActions },
                { "tech_options", TechOptionsArray(run) },
            };
        }

        /// <summary>BATON_08：宝箱房只读快照（ChestScreen 的唯一数据源）。</summary>
        private static Godot.Collections.Dictionary RunChestDict(RunState run)
        {
            if (run.Chest == null) return null;
            RunChestState c = run.Chest;
            var choices = new Godot.Collections.Array();
            foreach (string id in c.CardChoices) choices.Add(id);
            return new Godot.Collections.Dictionary
            {
                { "node_id", c.NodeId },
                { "gold", c.Gold },
                { "gold_claimed", c.GoldClaimed },
                { "choices", choices },
                { "picked_card_id", c.PickedCardId ?? "" },
                { "picked_index", c.PickedIndex },
                { "resolved", c.Resolved },
                { "skipped", c.Skipped },
            };
        }

        /// <summary>商店 2 个科技位（槽 1 通用 / 槽 2 单位）的只读快照。</summary>
        private static Godot.Collections.Array ShopTechArray(RunShopState shop)
        {
            var arr = new Godot.Collections.Array();
            if (shop == null) return arr;
            for (int i = 0; i < shop.Techs.Count; i++)
            {
                RunShopTech row = shop.Techs[i];
                arr.Add(new Godot.Collections.Dictionary
                {
                    { "slot", i },
                    { "tech_id", row.TechId },
                    { "rarity", row.Rarity },
                    { "price", row.Price },
                    { "sold", row.Sold },
                });
            }
            return arr;
        }

        /// <summary>营火科研候选表（BATON_06B：免费科研，price = 实际费用 0；原科技标价保留在 shop_cost）。</summary>
        private static Godot.Collections.Array TechOptionsArray(RunState run)
        {
            var arr = new Godot.Collections.Array();
            if (run == null) return arr;
            List<TechDef> list = run.EligibleTechs();
            for (int i = 0; i < list.Count; i++)
            {
                TechDef d = list[i];
                arr.Add(new Godot.Collections.Dictionary
                {
                    { "tech_id", d.Id },
                    { "name_key", d.NameKey },
                    { "desc_key", d.DescKey },
                    { "rarity", d.Rarity },
                    { "category", d.Category },
                    { "price", 0 },
                    { "shop_cost", d.Cost },
                    { "prereq", d.Prereq },
                });
            }
            return arr;
        }

        private static List<DeckCardSpec> ParseDeckRows(
            Godot.Collections.Array rows, PlanningConfig planning)
        {
            if (rows == null) return null;
            var list = new List<DeckCardSpec>();
            foreach (Variant v in rows)
            {
                if (v.VariantType != Variant.Type.Dictionary) continue;
                Godot.Collections.Dictionary d = v.AsGodotDictionary();
                string cardId = d.ContainsKey("card_id") ? d["card_id"].AsString() : "";
                if (string.IsNullOrEmpty(cardId)) continue;
                if (planning != null && !planning.Cards.ContainsKey(cardId)) continue;
                bool upgraded = d.ContainsKey("upgraded") && d["upgraded"].AsBool();
                list.Add(new DeckCardSpec
                {
                    CardId = cardId,
                    Upgraded = upgraded,
                    EnchantmentId = d.ContainsKey("enchantment_id") ? d["enchantment_id"].AsString() : "",
                    EnchantEffect = d.ContainsKey("enchantment_effect") ? d["enchantment_effect"].AsString() : "",
                    EnchantValue = d.ContainsKey("enchantment_value") ? d["enchantment_value"].AsInt32() : 0,
                    EnchantMin = d.ContainsKey("enchantment_min") ? d["enchantment_min"].AsInt32() : 0,
                    EnchantMax = d.ContainsKey("enchantment_max") ? d["enchantment_max"].AsInt32() : 2,
                    EnchantNameKey = d.ContainsKey("enchantment_name_key") ? d["enchantment_name_key"].AsString() : "",
                    EnchantDescKey = d.ContainsKey("enchantment_desc_key") ? d["enchantment_desc_key"].AsString() : "",
                    EnchantIcon = d.ContainsKey("enchantment_icon") ? d["enchantment_icon"].AsString() : "",
                });
            }
            return list;
        }

        private bool TryResolveShellLayout(
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary shellsDict,
            Godot.Collections.Dictionary layoutsDict,
            string levelId,
            out IDictionary<string, object> shell,
            out IDictionary<string, object> layout,
            out string error)
        {
            shell = null;
            layout = null;
            error = "";
            var levelRow = FindRow(ToPlainDict(levelsDict), "levels", levelId);
            if (levelRow == null) { error = "找不到关卡：" + levelId; return false; }
            var asm = JValDict(levelRow, "assembly");
            if (asm == null) { error = $"关卡 {levelId} 缺 assembly"; return false; }
            shell = FindRow(ToPlainDict(shellsDict), "shells", StrOf(asm, "shell"));
            layout = FindRow(ToPlainDict(layoutsDict), "layouts", StrOf(asm, "player_layout"));
            if (shell == null || layout == null) { error = "关卡 assembly 缺底壳或布局卡"; return false; }
            return true;
        }

        private static Godot.Collections.Dictionary ReportToDict(CheckReport report)
        {
            var lines = new Godot.Collections.Array();
            foreach (string line in report.Lines) lines.Add(line);
            return new Godot.Collections.Dictionary
            {
                { "ok", report.Ok },
                { "checks", report.Checks },
                { "errors", ToGodotArray(report.Errors) },
                { "lines", lines },
            };
        }

        private static Godot.Collections.Dictionary ErrorReport(string error)
        {
            return new Godot.Collections.Dictionary
            {
                { "ok", false },
                { "checks", 0 },
                { "errors", ToGodotArray(new List<string> { error }) },
                { "lines", new Godot.Collections.Array() },
            };
        }

        public Godot.Collections.Dictionary BattleSimulate(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary levelsDict,
            Godot.Collections.Dictionary shellsDict,
            Godot.Collections.Dictionary layoutsDict,
            Godot.Collections.Dictionary encountersDict,
            Godot.Collections.Dictionary tuningDict,
            string levelId,
            int games,
            int seedBase,
            Godot.Collections.Dictionary statusDict,
            Godot.Collections.Dictionary enemyDict = null)
        {
            var rules = CombatRules.FromDict(ToPlainDict(combatDict));
            var notes = new List<string>();
            var units = UnitCatalog.FromDict(ToPlainDict(unitsDict), rules, notes);
            var planning = PlanningConfig.FromDict(ToPlainDict(planningDict), units, notes);
            var levels = LevelSet.FromDict(ToPlainDict(levelsDict), units, notes);

            var errors = new List<string>();
            errors.AddRange(notes);
            errors.AddRange(rules.Validate());
            errors.AddRange(units.Validate());
            errors.AddRange(planning.Validate(units));
            errors.AddRange(levels.Validate(units));

            LevelDef level = levels.Get(levelId);
            if (level == null)
            {
                errors.Add("找不到关卡：" + levelId);
            }
            string shellId = "";
            string layoutId = "";
            string encounterId = "";
            if (level != null)
            {
                var lvDict = FindRow(ToPlainDict(levelsDict), "levels", levelId);
                var asm = JValDict(lvDict, "assembly");
                if (asm == null)
                {
                    errors.Add($"关卡 {levelId} 缺 assembly（底壳 / 布局卡 / 遭遇卡）");
                }
                else
                {
                    shellId = StrOf(asm, "shell");
                    layoutId = StrOf(asm, "player_layout");
                    encounterId = StrOf(asm, "enemy_encounter");
                }
            }
            var shell = FindRow(ToPlainDict(shellsDict), "shells", shellId);
            var layout = FindRow(ToPlainDict(layoutsDict), "layouts", layoutId);
            var encounter = FindRow(ToPlainDict(encountersDict), "encounters", encounterId);
            if (shell == null) errors.Add("找不到底壳：" + shellId);
            if (layout == null) errors.Add("找不到玩家布局卡：" + layoutId);
            if (encounter == null) errors.Add("找不到敌人遭遇卡：" + encounterId);

            if (errors.Count > 0)
            {
                return new Godot.Collections.Dictionary
                {
                    { "ok", false },
                    { "errors", ToGodotArray(errors) },
                };
            }

            var arena = BattleArena.FromDict(
                FindRow(ToPlainDict(levelsDict), "levels", levelId),
                shell, layout, encounter, units, ToPlainDict(tuningDict));
            errors.AddRange(arena.Validate(units));
            if (errors.Count > 0)
            {
                return new Godot.Collections.Dictionary
                {
                    { "ok", false },
                    { "errors", ToGodotArray(errors) },
                };
            }

            var statuses = StatusCatalog.FromDict(ToPlainDict(statusDict), notes);
            errors.AddRange(statuses.Validate());
            if (errors.Count > 0)
            {
                return new Godot.Collections.Dictionary
                {
                    { "ok", false },
                    { "errors", ToGodotArray(errors) },
                };
            }
            var sim = BattleSimulator.Run(units, rules, planning, arena, games, seedBase,
                ToPlainDict(tuningDict), statuses,
                EnemyCatalog.FromDict(ToPlainDict(enemyDict), notes));
            var outDict = new Godot.Collections.Dictionary
            {
                { "ok", sim.Ok },
                { "errors", ToGodotArray(sim.Errors) },
                { "mode", sim.Mode },
                { "enemy_bodies", sim.EnemyBodiesTotal },
                { "avg_enemy_bodies_killed", sim.AvgEnemyBodiesKilled },
                { "avg_allocation_rounds", sim.AvgAllocationRounds },
                { "avg_allocated", sim.AvgAllocated },
                { "avg_block_absorbed", sim.AvgBlockAbsorbed },
                { "towers_spawned", sim.TotalTowersSpawned },
                { "tower_rounds", sim.TowerRounds },
                { "tower_round_rate", sim.TowerRoundRate },
                { "towers_killed", sim.TotalTowersKilled },
                { "player_towers", sim.TotalPlayerTowers },
                { "avg_towers_per_game", sim.AvgTowersPerGame },
                { "avg_towers_killed", sim.AvgTowersKilled },
                { "pool_p50", sim.PoolP50 },
                { "intent_counts", ToGodotDict(sim.IntentCounts) },
                { "arena", sim.ArenaId },
                { "arena_name", sim.ArenaName },
                { "level", level.Id },
                { "games", sim.Games },
                { "seed_base", sim.SeedBase },
                { "wins", sim.Wins },
                { "losses", sim.Losses },
                { "draws", sim.Draws },
                { "win_rate", sim.WinRate },
                { "avg_player_hp", sim.AvgPlayerHp },
                { "avg_enemy_hp", sim.AvgEnemyHp },
                { "avg_player_hp_pct", sim.AvgPlayerHpPct },
                { "avg_seconds", sim.AvgSeconds },
                { "avg_player_units", sim.AvgPlayerUnits },
                { "avg_enemy_units", sim.AvgEnemyUnits },
                { "avg_player_units_lost", sim.AvgPlayerUnitsLost },
                { "avg_enemy_units_lost", sim.AvgEnemyUnitsLost },
                { "avg_player_damage", sim.AvgPlayerDamage },
                { "avg_player_dps", sim.AvgPlayerDps },
                { "avg_player_dps_per_unit", sim.AvgPlayerDpsPerMember },
                { "avg_path_length", sim.AvgPathLength },
                { "avg_path_ratio", sim.AvgPathStraightRatio },
                { "avg_stuck_events", sim.AvgStuckEvents },
                { "avg_overlap_pairs_max", sim.AvgOverlapPairsMax },
                { "avg_overlap_depth_max_m", sim.AvgOverlapDepthMaxMeters },
                { "avg_overlap_pairs_after_max", sim.AvgOverlapPairsAfterMax },
                { "avg_overlap_depth_after_max_m", sim.AvgOverlapDepthAfterMaxMeters },
                { "avg_overlap_after_ticks", sim.AvgOverlapAfterTicks },
                { "avg_unfired_engaged_seconds", sim.AvgUnfiredEngagedSeconds },
                { "avg_heading_flips_per_sec", sim.AvgHeadingFlipsPerSec },
                // 2026-11-24：单轮死斗读数
                { "avg_rounds", sim.AvgRounds },
                { "total_rounds", sim.TotalRounds },
                { "avg_round_base_damage", sim.AvgRoundBaseDamage },
                { "avg_round_enemy_base_damage", sim.AvgRoundEnemyBaseDamage },
                { "avg_enemy_base_damage_dealt", sim.AvgEnemyBaseDamageDealt },
                { "round_seconds_p50", sim.RoundSecondsP50 },
                { "round_seconds_all", ToGodotArray(sim.RoundSeconds) },
                { "round_seconds_in_band_rate", sim.RoundSecondsInBandRate },
                { "avg_player_base_damage_dealt", sim.AvgPlayerBaseDamageDealt },
                { "build_cards_drawn", sim.BuildCardsDrawn },
                { "build_cards_stuck", sim.BuildCardsStuck },
                { "build_card_stuck_rate", sim.BuildCardStuckRate },
                { "early_cards_seen", sim.EarlyCardsSeen },
                { "early_bricks", sim.EarlyBricks },
                { "early_brick_rate", sim.EarlyBrickRate },
                { "merge_upgrades", sim.TotalMergeUpgrades },
                { "max_building_star", sim.MaxBuildingStar },
                { "max_concurrent_player", sim.MaxConcurrentPlayer },
                { "max_concurrent_enemy", sim.MaxConcurrentEnemy },
                { "berserk_rounds", sim.TotalBerserkRounds },
                { "berserk_round_rate", sim.BerserkRoundRate },
                { "tie_diff_rounds", sim.TotalTieDiffRounds },
                { "tie_diff_round_rate", sim.TieDiffRoundRate },
                { "round_histogram", RoundHistogramDict(sim.RoundHistogram) },
                { "total_player_kills", sim.TotalPlayerKills },
                { "total_enemy_kills", sim.TotalEnemyKills },
                { "review_counts", ToGodotDict(sim.ReviewCounts) },
                { "player_dps_rows", UnitStatsRows(sim.PlayerByUnit) },
                { "enemy_dps_rows", UnitStatsRows(sim.EnemyByUnit) },
            };

            var rows = new Godot.Collections.Array();
            foreach (SimRow r in sim.Rows)
            {
                rows.Add(new Godot.Collections.Dictionary
                {
                    { "index", r.Index },
                    { "seed", r.Seed },
                    { "outcome", r.Outcome },
                    { "outcome_text", r.OutcomeText },
                    { "player_hp", r.PlayerHp },
                    { "enemy_hp", r.EnemyHp },
                    { "player_hp_pct", r.PlayerHpPct },
                    { "player_units", r.PlayerUnits },
                    { "enemy_units", r.EnemyUnits },
                    { "player_units_lost", r.PlayerUnitsLost },
                    { "enemy_units_lost", r.EnemyUnitsLost },
                    { "player_damage", r.PlayerDamage },
                    { "enemy_damage", r.EnemyDamage },
                    { "dps_member", r.DpsPerMember },
                    { "seconds", r.Seconds },
                    { "stuck_events", r.StuckEvents },
                    { "overlap_pairs_max", r.OverlapPairsMax },
                    { "overlap_depth_max", r.OverlapDepthMax },
                    { "overlap_pairs_after_max", r.OverlapPairsAfterMax },
                    { "overlap_depth_after_max", r.OverlapDepthAfterMax },
                    { "overlap_after_ticks", r.OverlapAfterTicks },
                    { "unfired_engaged_seconds", r.UnfiredEngagedSeconds },
                    { "heading_flips_per_sec", r.HeadingFlipsPerSec },
                    { "rounds", r.Rounds },
                    { "base_damage_dealt", r.BaseDamageDealt },
                    { "berserk_rounds", r.BerserkRounds },
                    { "tie_diff_rounds", r.TieDiffRounds },
                    { "max_concurrent_player", r.MaxConcurrentPlayer },
                    { "max_concurrent_enemy", r.MaxConcurrentEnemy },
                    { "cp_left", r.CpLeft },
                    { "top_reason", r.TopReason },
                });
            }
            outDict["rows"] = rows;

            var samples = new Godot.Collections.Array();
            foreach (MatchResult s in sim.Samples)
            {
                samples.Add(new Godot.Collections.Dictionary
                {
                    { "seed", s.Seed },
                    { "outcome", s.Outcome },
                    { "outcome_text", s.OutcomeText },
                    { "player_hp", Math.Round(s.PlayerBaseHp) },
                    { "enemy_hp", Math.Round(s.EnemyBaseHp) },
                    { "player_damage", Math.Round(s.PlayerDamage) },
                    { "rounds", s.RoundsPlayed },
                    { "base_damage_dealt", Math.Round(s.PlayerBaseDamageDealt) },
                    { "berserk_rounds", s.BerserkRounds },
                    { "tie_diff_rounds", s.TieDiffRounds },
                    { "defeat_record", "" },
                    { "army", s.PlayerUnitsProduced },
                    { "reviews", ToGodotArray(s.Reviews) },
                    { "review_codes", ToGodotArray(s.ReviewCodes) },
                    { "dps_rows", UnitStatsRows(s.PlayerByUnit) },
                });
            }
            outDict["samples"] = samples;
            return outDict;
        }

        /// <summary>回合数分布（轮数 → 局数）；键用字符串，GDScript 侧直接读。</summary>
        private static Godot.Collections.Dictionary RoundHistogramDict(Dictionary<int, int> hist)
        {
            var d = new Godot.Collections.Dictionary();
            var keys = new List<int>(hist.Keys);
            keys.Sort();
            foreach (int k in keys) d[k.ToString()] = hist[k];
            return d;
        }

        private static Godot.Collections.Array UnitStatsRows(Dictionary<string, UnitStat> map)        {
            var list = new List<UnitStat>(map.Values);
            list.Sort((a, b) =>
            {
                int c = b.Damage.CompareTo(a.Damage);
                if (c != 0) return c;
                return string.CompareOrdinal(a.UnitId, b.UnitId);
            });
            var rows = new Godot.Collections.Array();
            foreach (UnitStat s in list)
            {
                rows.Add(new Godot.Collections.Dictionary
                {
                    { "unit_id", s.UnitId },
                    { "units", s.Units },
                    { "kills", s.Kills },
                    { "losses", s.Losses },
                    { "damage", s.Damage },
                    { "dps_unit", s.DpsPerUnit },
                });
            }
            return rows;
        }

        private static IDictionary<string, object> FindRow(IDictionary<string, object> doc, string key, string id)
        {
            var list = JValList(doc, key);
            if (list == null) return null;
            foreach (object o in list)
            {
                var d = o as IDictionary<string, object>;
                if (d == null) continue;
                if (StrOf(d, "id") == id) return d;
            }
            return null;
        }

        private static IDictionary<string, object> JValDict(IDictionary<string, object> d, string key)
        {
            if (d == null || !d.TryGetValue(key, out object v)) return null;
            return v as IDictionary<string, object>;
        }

        /// <summary>关卡 row → assembly（底壳 / 布局卡 / 遭遇卡三个 id）。</summary>
        private static IDictionary<string, object> AssemblyOf(Godot.Collections.Dictionary levelsDict, string levelId)
        {
            IDictionary<string, object> row = FindRow(ToPlainDict(levelsDict), "levels", levelId);
            return row != null ? JValDict(row, "assembly") : null;
        }

        private static List<object> JValList(IDictionary<string, object> d, string key)
        {
            if (d == null || !d.TryGetValue(key, out object v)) return null;
            return v as List<object>;
        }

        private static string StrOf(IDictionary<string, object> d, string key)
        {
            if (d == null || !d.TryGetValue(key, out object v) || v == null) return "";
            return v.ToString();
        }

        // =================================================================
        // 2026-11-21 地图底壳：势力区域多边形 / 战术格子
        // =================================================================
        /// <summary>新建底壳的默认三块矩形（player / neutral / enemy，沿长轴切三条）。</summary>
        public Godot.Collections.Dictionary RegionDefaults(double sizeX, double sizeZ)
        {
            var set = RegionSet.Defaults(sizeX, sizeZ);
            var outDict = new Godot.Collections.Dictionary();
            foreach (RegionKind kind in new[] { RegionKind.Player, RegionKind.Neutral, RegionKind.Enemy })
                outDict[RegionKinds.Name(kind)] = PointsToGodot(set.Of(kind).Points);
            return outDict;
        }

        /// <summary>区域校验（顶点不足 3 个 → 返回非空数组，这就是反向验错的靶子）。</summary>
        public Godot.Collections.Array RegionValidate(string kind, Godot.Collections.Array points)
        {
            var poly = new RegionPolygon(RegionKinds.Parse(kind), ToPoints(points));
            return ToGodotArray(poly.Validate());
        }

        public bool RegionContains(Godot.Collections.Array points, double x, double z)
        {
            var poly = new RegionPolygon(RegionKind.Neutral, ToPoints(points));
            return poly.Contains(x, z);
        }

        public double RegionArea(Godot.Collections.Array points)
        {
            var poly = new RegionPolygon(RegionKind.Neutral, ToPoints(points));
            return poly.Area;
        }

        /// <summary>格子校验：唯一索引 / 每边最多一个主堡 / 格间留缝 / 不出图。</summary>
        public Godot.Collections.Array TileValidate(Godot.Collections.Array tiles, double sizeX, double sizeZ, double minGap)
        {
            return ToGodotArray(TacticalTileSet.Validate(ToTiles(tiles), sizeX, sizeZ, minGap));
        }

        /// <summary>单个格子的两个标准锚点（世界坐标，左上角建筑位 / 正中心出兵位）。</summary>
        public Godot.Collections.Dictionary TileAnchors(Godot.Collections.Dictionary tile)
        {
            var t = ToTile(tile);
            var b = t.BuildingAnchorWorld();
            var s = t.SquadSpawnAnchorWorld();
            return new Godot.Collections.Dictionary
            {
                { "index", t.Index },
                { "building_x", b.X },
                { "building_z", b.Y },
                { "spawn_x", s.X },
                { "spawn_z", s.Y },
                { "local_building_x", t.BuildingAnchorLocal.X },
                { "local_building_z", t.BuildingAnchorLocal.Y },
                { "corners", PointsToGodot(new List<Vec2>(t.Corners())) },
            };
        }

        /// <summary>新建底壳的默认格子（两边主堡 + 建造位）。</summary>
        public Godot.Collections.Array TileDefaults(double sizeX, double sizeZ)
        {
            var arr = new Godot.Collections.Array();
            foreach (var t in TacticalTileSet.Defaults(sizeX, sizeZ)) arr.Add(TileToGodot(t));
            return arr;
        }

        // =================================================================
        // 2026-11-21 地图底板：立体厚度 / 画布冗余 / 格子统一倍率
        // =================================================================
        /// <summary>底板参数校验（厚度 / 倒角 / 冗余 / 格子倍率 / 地图尺寸）。</summary>
        public Godot.Collections.Array MapBoardValidate(double sizeX, double sizeZ, double depth,
            double bevel, double margin, double tileScale)
        {
            return ToGodotArray(MapBoard.Validate(sizeX, sizeZ, depth, bevel, margin, tileScale));
        }

        /// <summary>画布尺寸（= 地图尺寸 × (1 + 2 × 冗余)），返回 [w, h]。</summary>
        public Godot.Collections.Array MapCanvasSize(double sizeX, double sizeZ, double margin)
        {
            return new Godot.Collections.Array
            {
                MapBoard.CanvasSizeX(sizeX, margin),
                MapBoard.CanvasSizeZ(sizeZ, margin),
            };
        }

        /// <summary>某个原尺寸格子允许的最大统一倍率（不是写死的 2.0）。</summary>
        public double MapMaxTileScale(double width, double depth) => MapBoard.MaxScaleFor(width, depth);

        /// <summary>
        /// 地图扩容时一个格子怎么走：位置按 X/Z 比例缩放 + 宽深按倍率缩放。
        /// 失败（新尺寸放不下）返回 ok=false + error，调用方必须原地不动。
        /// </summary>
        public Godot.Collections.Dictionary MapResizeTile(double x, double z, double width, double depth,
            double oldSizeX, double oldSizeZ, double newSizeX, double newSizeZ, double tileScale)
        {
            bool ok = MapBoard.TryResizeTile(x, z, width, depth, oldSizeX, oldSizeZ,
                newSizeX, newSizeZ, tileScale, out double nx, out double nz, out double nw,
                out double nd, out string error);
            return new Godot.Collections.Dictionary
            {
                { "ok", ok },
                { "error", error },
                { "x", nx },
                { "z", nz },
                { "w", nw },
                { "d", nd },
            };
        }

        /// <summary>点是否还在画布冗余范围内（编辑器相机/装饰边界用）。</summary>
        public bool MapInsideCanvas(double x, double z, double sizeX, double sizeZ, double margin)
        {
            return MapBoard.InsideCanvas(x, z, sizeX, sizeZ, margin);
        }

        /// <summary>编辑器相机最大距离（随画布放大，扩容后仍能拉远看全图）。</summary>
        public double MapCameraDistMax(double canvasX, double canvasZ) =>
            MapBoard.CameraDistMax(canvasX, canvasZ);

        private static Godot.Collections.Array PointsToGodot(IEnumerable<Vec2> points)
        {
            var arr = new Godot.Collections.Array();
            foreach (var p in points) arr.Add(new Vector2(p.X, p.Y));
            return arr;
        }

        private static List<Vec2> ToPoints(Godot.Collections.Array arr)
        {
            var list = new List<Vec2>();
            if (arr == null) return list;
            foreach (Variant v in arr)
            {
                switch (v.VariantType)
                {
                    case Variant.Type.Vector2:
                        list.Add(new Vec2(v.AsVector2().X, v.AsVector2().Y));
                        break;
                    case Variant.Type.Dictionary:
                    {
                        var d = v.AsGodotDictionary();
                        double x = d.TryGetValue("x", out Variant vx) ? vx.AsDouble() : 0.0;
                        double z = d.TryGetValue("z", out Variant vz) ? vz.AsDouble() : 0.0;
                        list.Add(new Vec2((float)x, (float)z));
                        break;
                    }
                }
            }
            return list;
        }

        private static TacticalTile ToTile(Godot.Collections.Dictionary d)
        {
            var t = new TacticalTile();
            if (d == null) return t;
            t.Index = Int(d, "index", 0);
            t.Side = Str(d, "side", RegionKinds.Player);
            t.Role = Str(d, "role", "build");
            t.X = d.TryGetValue("x", out Variant vx) ? vx.AsDouble() : 0.0;
            t.Z = d.TryGetValue("z", out Variant vz) ? vz.AsDouble() : 0.0;
            t.Width = d.TryGetValue("w", out Variant vw) ? vw.AsDouble() : 6.0;
            t.Depth = d.TryGetValue("d", out Variant vd) ? vd.AsDouble() : 6.0;
            t.YawDeg = d.TryGetValue("yaw", out Variant vy) ? vy.AsDouble() : 0.0;
            t.TerrainY = d.TryGetValue("terrain_y", out Variant vt) ? vt.AsDouble() : 0.0;
            return t;
        }

        private static List<TacticalTile> ToTiles(Godot.Collections.Array arr)
        {
            var list = new List<TacticalTile>();
            if (arr == null) return list;
            foreach (Variant v in arr)
            {
                if (v.VariantType == Variant.Type.Dictionary)
                    list.Add(ToTile(v.AsGodotDictionary()));
            }
            return list;
        }

        private static Godot.Collections.Dictionary TileToGodot(TacticalTile t)
        {
            var b = t.BuildingAnchorWorld();
            var s = t.SquadSpawnAnchorWorld();
            return new Godot.Collections.Dictionary
            {
                { "index", t.Index },
                { "side", t.Side },
                { "role", t.Role },
                { "x", t.X },
                { "z", t.Z },
                { "w", t.Width },
                { "d", t.Depth },
                { "yaw", t.YawDeg },
                { "terrain_y", t.TerrainY },
                { "building_x", b.X },
                { "building_z", b.Y },
                { "spawn_x", s.X },
                { "spawn_z", s.Y },
            };
        }

        private static int CountEnabled(UnitCatalog units)
        {
            int n = 0;
            foreach (var u in units.All)
            {
                if (u.Enabled) n++;
            }
            return n;
        }

        private static CombatAttacker ParseAttacker(Godot.Collections.Dictionary d)
        {
            return new CombatAttacker
            {
                Damage = d.TryGetValue("damage", out Variant dmg) ? dmg.AsDouble() : 0.0,
                Cooldown = d.TryGetValue("cooldown", out Variant cd) ? cd.AsDouble() : 1.0,
                AttackType = d.TryGetValue("attack_type", out Variant at) ? at.AsInt32() : 0,
                Hit = d.TryGetValue("hit", out Variant hit) ? hit.AsDouble() : 100.0,
                CritChance = d.TryGetValue("crit", out Variant cr) ? cr.AsDouble() : 0.0,
                CritMultiplier = d.TryGetValue("crit_multiplier", out Variant cm) ? cm.AsDouble() : 0.0,
                ArmorPenFlat = d.TryGetValue("pen_flat", out Variant pf) ? pf.AsDouble() : 0.0,
                ArmorPenPct = d.TryGetValue("pen_pct", out Variant pp) ? pp.AsDouble() : 0.0,
                AttackMult = d.TryGetValue("attack_mult", out Variant am) ? am.AsDouble() : 1.0,
            };
        }

        private static CombatDefender ParseDefender(Godot.Collections.Dictionary d)
        {
            return new CombatDefender
            {
                Armor = d.TryGetValue("armor", out Variant ar) ? ar.AsDouble() : 0.0,
                ArmorType = d.TryGetValue("armor_type", out Variant at) ? at.AsInt32() : 0,
                Dodge = d.TryGetValue("dodge", out Variant dg) ? dg.AsDouble() : 0.0,
                ArmorMult = d.TryGetValue("armor_mult", out Variant am) ? am.AsDouble() : 1.0,
                DamageTakenMult = d.TryGetValue("taken_mult", out Variant tm) ? tm.AsDouble() : 1.0,
            };
        }

        // =================================================================
        // 文案模板（Model/Text 的**唯一**运行时入口）
        // -----------------------------------------------------------------
        // 运行时 HUD 与编辑器「说明文案」工作台必须走同一个解析器：
        // 编辑器的实时预览是 C# 直接调 TextTemplateResolver，这里让 GDScript 走同一条路。
        // =================================================================

        /// <summary>
        /// 单兵种数值探针：**解析走真正的 UnitCatalog**（不是这里另写一份读取），
        /// 给 --check 的"数据工作台往返测试"验"改完存盘 → 运行时加载器读到的就是新值"。
        /// </summary>
        public Godot.Collections.Dictionary UnitProbe(
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary combatDict,
            string unitId)
        {
            var notes = new List<string>();
            var rules = CombatRules.FromDict(ToPlainDict(combatDict));
            var catalog = UnitCatalog.FromDict(ToPlainDict(unitsDict), rules, notes);
            UnitDef def = catalog.Get(unitId);
            if (def == null)
            {
                return new Godot.Collections.Dictionary { { "ok", false }, { "error", "unit not found: " + unitId } };
            }
            var pop = new Godot.Collections.Array();
            for (int i = 0; i < def.PopWeight.Length; i++) pop.Add(def.PopWeight[i]);
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "id", def.Id },
                { "hp", def.Hp },
                { "attack_damage", def.AttackDamage },
                { "armor", def.Armor },
                { "pop_weight", pop },
                { "is_tower", def.IsTower },
                { "static", def.Static },
                { "display_name", def.DisplayName },
                { "errors", ToGodotArray(notes.ToArray()) },
            };
        }

        /// <summary>
        /// BATON_06PD：可见文案审计（不残留 {占位符} / 不残留旧术语 力量·敏捷）。
        /// 纯逻辑在 Model/Text/VisibleTextAudit.cs；这里只把 Godot 字典转成纯 .NET 值。
        /// </summary>
        public Godot.Collections.Dictionary VisibleTextAuditRun(
            Godot.Collections.Dictionary planningDict,
            Godot.Collections.Dictionary enemiesDict,
            Godot.Collections.Dictionary unitsDict,
            Godot.Collections.Dictionary statusesDict,
            Godot.Collections.Dictionary textsDict)
        {
            var texts = new Dictionary<string, string>(StringComparer.Ordinal);
            if (textsDict != null)
            {
                foreach (var key in textsDict.Keys)
                    texts[key.ToString()] = PlainText(textsDict[key]);
            }
            VisibleTextAuditResult res = VisibleTextAudit.Run(
                ToPlainDict(planningDict), ToPlainDict(enemiesDict),
                ToPlainDict(unitsDict), ToPlainDict(statusesDict), texts);
            var errors = new Godot.Collections.Array();
            foreach (string e in res.Errors) errors.Add(e);
            return new Godot.Collections.Dictionary
            {
                { "ok", res.Ok },
                { "checked", res.Checked },
                { "errors", errors },
                { "status_slime_text", res.StatusSlimeText },
            };
        }

        /// <summary>把 {变量} 换成 vars 里的值；markUnknown=true 时缺键写成 [未找到变量: x]（编辑器预览用）。</summary>
        public Godot.Collections.Dictionary ResolveText(string template, Godot.Collections.Dictionary vars, bool markUnknown = false)
        {
            var plain = new Dictionary<string, string>(StringComparer.Ordinal);
            if (vars != null)
            {
                foreach (var key in vars.Keys) plain[key.ToString()] = PlainText(vars[key]);
            }
            TextResolveResult r = TextTemplateResolver.ResolveDetailed(template ?? "", plain, markUnknown);
            var unknown = new Godot.Collections.Array();
            foreach (var name in r.Unknown) unknown.Add(name);
            var used = new Godot.Collections.Array();
            foreach (var name in r.Used) used.Add(name);
            return new Godot.Collections.Dictionary
            {
                { "text", r.Text },
                { "unknown", unknown },
                { "used", used },
            };
        }

        /// <summary>
        /// 实体的变量上下文（卡牌自动带上它产出的单位/建筑，意图自动带上所属敌人）。
        /// GDScript 侧只在加载数据时算一次，之后缓存着用。
        /// </summary>
        public Godot.Collections.Dictionary TextContext(string kind, Godot.Collections.Dictionary row, Godot.Collections.Dictionary related = null)
        {
            var ctx = TextContexts.For(kind ?? "", ToPlainDict(row), ToRelated(related));
            var d = new Godot.Collections.Dictionary();
            foreach (var kv in ctx) d[kv.Key] = kv.Value;
            return d;
        }

        /// <summary>
        /// BATON_05B：锻造（+）版本的文案变量上下文 —— 把 `upgrade{}` 覆盖字段叠到卡牌行上
        /// 再走同一个 TextContexts.For，因此 `{count}`（如突击+ 5 名）与普通版同一份解析。
        /// </summary>
        public Godot.Collections.Dictionary TextContextVariant(string kind, Godot.Collections.Dictionary row, bool upgraded,
            Godot.Collections.Dictionary related = null)
        {
            var plain = ToPlainDict(row);
            if (upgraded) plain = TextContexts.WithUpgrade(plain);
            var ctx = TextContexts.For(kind ?? "", plain, ToRelated(related));
            var d = new Godot.Collections.Dictionary();
            foreach (var kv in ctx) d[kv.Key] = kv.Value;
            return d;
        }

        /// <summary>该实体可引用的变量芯片（名字 + 中文说明 + 当前值）。</summary>
        public Godot.Collections.Array TextChips(string kind, Godot.Collections.Dictionary row, Godot.Collections.Dictionary related = null)
        {
            var arr = new Godot.Collections.Array();
            foreach (TextContexts.VarChip chip in TextContexts.Chips(kind ?? "", ToPlainDict(row), ToRelated(related)))
            {
                arr.Add(new Godot.Collections.Dictionary
                {
                    { "name", chip.Name },
                    { "label", chip.Label },
                    { "value", chip.Value },
                });
            }
            return arr;
        }

        private static Dictionary<string, IReadOnlyDictionary<string, object>> ToRelated(Godot.Collections.Dictionary related)
        {
            var map = new Dictionary<string, IReadOnlyDictionary<string, object>>(StringComparer.Ordinal);
            if (related == null) return map;
            foreach (var key in related.Keys)
            {
                Variant v = related[key];
                if (v.VariantType != Variant.Type.Dictionary) continue;
                map[key.ToString()] = ToPlainDict(v.AsGodotDictionary());
            }
            return map;
        }

        private static string PlainText(Variant v)
        {
            switch (v.VariantType)
            {
                case Variant.Type.Int: return v.AsInt64().ToString(CultureInfo.InvariantCulture);
                case Variant.Type.Float: return TextTemplateResolver.FormatNumber(v.AsDouble());
                case Variant.Type.Bool: return v.AsBool() ? "1" : "0";
                case Variant.Type.Nil: return "";
                case Variant.Type.String: return v.AsString();
                default: return v.ToString();
            }
        }

        private static Godot.Collections.Array ToGodotArray(string[] arr)
        {
            var outArr = new Godot.Collections.Array();
            if (arr == null) return outArr;
            foreach (var s in arr) outArr.Add(s);
            return outArr;
        }

        private static Godot.Collections.Array ToGodotArray(double[] arr)
        {
            var outArr = new Godot.Collections.Array();
            if (arr == null) return outArr;
            foreach (var v in arr) outArr.Add(v);
            return outArr;
        }

        private static Godot.Collections.Array ToGodotArray(List<string> list)
        {
            var outArr = new Godot.Collections.Array();
            if (list == null) return outArr;
            foreach (var s in list) outArr.Add(s);
            return outArr;
        }

        private static Godot.Collections.Array ToGodotArray(List<double> list)
        {
            var outArr = new Godot.Collections.Array();
            if (list == null) return outArr;
            foreach (double v in list) outArr.Add(v);
            return outArr;
        }

        /// <summary>递归拆成纯 .NET 类型：Dictionary→Dictionary&lt;string,object&gt;、Array→List&lt;object&gt;。</summary>
        private static Dictionary<string, object> ToPlainDict(Godot.Collections.Dictionary d)
        {
            var outDict = new Dictionary<string, object>();
            if (d == null) return outDict;
            foreach (var key in d.Keys)
            {
                outDict[key.ToString()] = ToPlain(d[key]);
            }
            return outDict;
        }

        private static object ToPlain(Variant v)
        {
            switch (v.VariantType)
            {
                case Variant.Type.Dictionary:
                    return ToPlainDict(v.AsGodotDictionary());
                case Variant.Type.Array:
                {
                    var src = v.AsGodotArray();
                    var list = new List<object>(src.Count);
                    for (int i = 0; i < src.Count; i++) list.Add(ToPlain(src[i]));
                    return list;
                }
                case Variant.Type.String:
                case Variant.Type.StringName:
                case Variant.Type.NodePath:
                    return v.ToString();
                case Variant.Type.Int:
                    return v.AsInt64();
                case Variant.Type.Float:
                    return v.AsDouble();
                case Variant.Type.Bool:
                    return v.AsBool();
                case Variant.Type.Nil:
                    return null;
                default:
                    return v.ToString();
            }
        }

        private static Godot.Collections.Dictionary ToGodotDict(Dictionary<string, int> d)
        {
            var outDict = new Godot.Collections.Dictionary();
            foreach (var kv in d) outDict[kv.Key] = kv.Value;
            return outDict;
        }

        // =================================================================
        // 小工具
        // =================================================================
        private static bool Bool(Godot.Collections.Dictionary d, string key, bool fallback)
        {
            return d != null && d.TryGetValue(key, out Variant v) ? v.AsBool() : fallback;
        }

        private static int Int(Godot.Collections.Dictionary d, string key, int fallback)
        {
            return d != null && d.TryGetValue(key, out Variant v) ? v.AsInt32() : fallback;
        }

        private static string Str(Godot.Collections.Dictionary d, string key, string fallback)
        {
            return d != null && d.TryGetValue(key, out Variant v) ? v.ToString() : fallback;
        }

    }
}
