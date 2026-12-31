using System;
using System.Collections.Generic;
using System.Text;

namespace WarIsland.Model.Text
{
    /// <summary>
    /// BATON_06PD 可见文案审计（纯 C#，零 Godot）。
    ///
    /// 目标：玩家真正能看到的**渲染结果**里
    ///   ① 绝不能残留 `{` / `}`（模板占位变量必须 100% 解析成具体值）；
    ///   ② 绝不能出现旧术语「力量」「敏捷」（统一改名「士气」「军备」，底层 id 不变）。
    ///
    /// 覆盖面：全部卡牌（含状态/诅咒牌、普通版 + 锻造版）、全部单位、全部建筑与蓝图栏模板、
    /// 全部状态 / 关键词 tooltip、全部敌人本体与意图（含动态意图的变量上下文）。
    /// 本类只读数据 + 复用 <see cref="TextContexts"/> / <see cref="TextTemplateResolver"/> 的同一份解析逻辑，
    /// 不另写第二套模板引擎。
    /// </summary>
    public sealed class VisibleTextAuditResult
    {
        public int Checked;
        public readonly List<string> Errors = new List<string>();
        public string StatusSlimeText = "";
        public bool Ok => Errors.Count == 0;
    }

    public static class VisibleTextAudit
    {
        private static IReadOnlyDictionary<string, object> RO(IDictionary<string, object> d)
            => d as IReadOnlyDictionary<string, object>;

        /// <summary>旧术语黑名单（仅中文展示层；稳定 id 如 strength / dexterity 不在其中）。</summary>
        public static readonly string[] LegacyTerms = { "力量", "敏捷" };

        public static VisibleTextAuditResult Run(
            IDictionary<string, object> planningDoc,
            IDictionary<string, object> enemiesDoc,
            IDictionary<string, object> unitsDoc,
            IDictionary<string, object> statusesDoc,
            IReadOnlyDictionary<string, string> texts)
        {
            var r = new VisibleTextAuditResult();
            if (texts == null || texts.Count == 0)
            {
                r.Errors.Add("VisibleTextAudit：ui.csv 文案表为空");
                return r;
            }

            var unitsById = new Dictionary<string, IReadOnlyDictionary<string, object>>(StringComparer.Ordinal);
            List<object> unitRows = unitsDoc != null ? JVal.List(unitsDoc, "units") : null;
            if (unitRows != null)
            {
                foreach (object o in unitRows)
                {
                    var d = JVal.AsDict(o);
                    string id = JVal.Str(d, "id", "");
                    if (d != null && id.Length > 0) unitsById[id] = RO(d);
                }
            }
            var buildingsById = new Dictionary<string, IReadOnlyDictionary<string, object>>(StringComparer.Ordinal);
            List<object> buildingRows = planningDoc != null ? JVal.List(planningDoc, "buildings") : null;
            if (buildingRows != null)
            {
                foreach (object o in buildingRows)
                {
                    var d = JVal.AsDict(o);
                    string id = JVal.Str(d, "id", "");
                    if (d != null && id.Length > 0) buildingsById[id] = RO(d);
                }
            }

            // ① 单位
            if (unitRows != null)
            {
                foreach (object o in unitRows)
                {
                    var d = JVal.AsDict(o);
                    string id = JVal.Str(d, "id", "");
                    if (string.IsNullOrEmpty(id)) continue;
                    var ctx = TextContexts.For("unit", RO(d), null);
                    Check(r, texts, "unit." + id, ctx, "unit " + id);
                    Check(r, texts, "unit." + id + ".desc", ctx, "unit " + id);
                }
            }

            // ② 建筑（名称 / 悬停 / 说明，存在才审）
            if (buildingRows != null)
            {
                foreach (object o in buildingRows)
                {
                    var d = JVal.AsDict(o);
                    string id = JVal.Str(d, "id", "");
                    if (string.IsNullOrEmpty(id)) continue;
                    var ctx = TextContexts.For("building", RO(d), null);
                    Check(r, texts, "building." + id, ctx, "building " + id);
                    CheckIfPresent(r, texts, "building." + id + ".tip", ctx, "building " + id);
                    CheckIfPresent(r, texts, "building." + id + ".desc", ctx, "building " + id);
                }
            }

            // ③ 卡牌（普通 + 锻造版 / 动作标签 / 关键词）
            List<object> cardRows = planningDoc != null ? JVal.List(planningDoc, "cards") : null;
            if (cardRows != null)
            {
                foreach (object o in cardRows)
                {
                    var d = JVal.AsDict(o);
                    string id = JVal.Str(d, "id", "");
                    if (string.IsNullOrEmpty(id)) continue;
                    var related = CardRelated(d, unitsById, buildingsById);
                    var ctx = TextContexts.For("card", RO(d), related);
                    string nameKey = JVal.Str(d, "name_key", "");
                    if (string.IsNullOrEmpty(nameKey)) nameKey = "card." + id;
                    string descKey = JVal.Str(d, "desc_key", "");
                    if (string.IsNullOrEmpty(descKey)) descKey = "card." + id + ".desc";
                    Check(r, texts, nameKey, ctx, "card " + id);
                    Check(r, texts, descKey, ctx, "card " + id);
                    CheckIfPresent(r, texts, nameKey + ".tip", ctx, "card " + id);

                    string ctype = JVal.Str(d, "card_type", "");
                    string req = JVal.Str(d, "required_tile_strategy", "");
                    bool unplayable = JVal.Bool(d, "unplayable", false);
                    string tag = CardSemantics.ActionTagOf(ctype, req, unplayable);
                    if (!string.IsNullOrEmpty(tag))
                    {
                        CheckIfPresent(r, texts, "strategy." + tag, ctx, "card " + id + " tag");
                        CheckIfPresent(r, texts, "kw_" + tag, ctx, "card " + id + " kw");
                    }

                    object upRaw;
                    if (d.TryGetValue("upgrade", out upRaw) && upRaw is IDictionary<string, object> up)
                    {
                        var plusRow = TextContexts.WithUpgrade(RO(d));
                        var plusCtx = TextContexts.For("card", plusRow, related);
                        string pn = JVal.Str(up, "name_key", "");
                        string pd = JVal.Str(up, "desc_key", "");
                        if (!string.IsNullOrEmpty(pn)) Check(r, texts, pn, plusCtx, "card " + id + "+");
                        if (!string.IsNullOrEmpty(pd)) Check(r, texts, pd, plusCtx, "card " + id + "+");
                        if (!string.IsNullOrEmpty(pn)) CheckIfPresent(r, texts, pn + ".tip", plusCtx, "card " + id + "+");

                        string mode = "";
                        var prod = JVal.Dict(plusRow, "production");
                        if (prod != null) mode = JVal.Str(prod, "mode", "");
                        string mod = CardSemantics.ModifierOf(ctype, req, unplayable, mode);
                        if (!string.IsNullOrEmpty(mod))
                        {
                            CheckIfPresent(r, texts, "kw_" + mod, plusCtx, "card " + id + "+ kw");
                            CheckIfPresent(r, texts, "kw_" + mod + "_name", plusCtx, "card " + id + "+ kw");
                        }
                    }

                    if (string.Equals(id, "status_slime", StringComparison.Ordinal))
                        r.StatusSlimeText = ResolveOrError(r, texts, descKey, ctx, "card " + id);
                }
            }

            // ④ 状态 + 关键词工具提示
            List<object> statusRows = statusesDoc != null ? JVal.List(statusesDoc, "statuses") : null;
            if (statusRows != null)
            {
                foreach (object o in statusRows)
                {
                    var d = JVal.AsDict(o);
                    string id = JVal.Str(d, "id", "");
                    if (string.IsNullOrEmpty(id)) continue;
                    string key = JVal.Str(d, "i18n_name", "status." + id + ".name");
                    Check(r, texts, key, null, "status " + id);
                    Check(r, texts, "status." + id + ".desc", null, "status " + id);
                }
            }
            foreach (string kw in new[] { "kw_recruit", "kw_fortify", "kw_convert", "kw_replace", "kw_append", "kw_echo",
                "kw_convert_name", "kw_replace_name", "kw_append_name", "kw_echo_name" })
                CheckIfPresent(r, texts, kw, null, "keyword tooltip");
            // BATON_08 关键词卡面徽章与说明（消耗 / 常驻 / 虚无 / 保留）+ 建筑牌三态预览标签
            foreach (string kw in new[] { "card.badge.exhaust", "card.badge.exhaust.desc",
                "card.badge.power", "card.badge.power.desc", "card.badge.free", "card.badge.free.desc",
                "card.badge.ethereal", "card.badge.ethereal.desc", "card.badge.retain", "card.badge.retain.desc",
                "card.type.build", "card.type.strategy", "card.type.general",
                "battle.build.outcome.build", "battle.build.outcome.upgrade", "battle.build.outcome.extra_action" })
                CheckIfPresent(r, texts, kw, null, "keyword/category label");

            // ⑤ 敌人本体 + 全部意图（含动态意图上下文）
            List<object> enemyRows = enemiesDoc != null ? JVal.List(enemiesDoc, "enemies") : null;
            if (enemyRows != null)
            {
                foreach (object o in enemyRows)
                {
                    var e = JVal.AsDict(o);
                    string eid = JVal.Str(e, "id", "");
                    if (string.IsNullOrEmpty(eid)) continue;
                    var ectx = TextContexts.For("enemy", RO(e), null);
                    Check(r, texts, JVal.Str(e, "name_key", ""), ectx, "enemy " + eid);
                    Check(r, texts, JVal.Str(e, "desc_key", ""), ectx, "enemy " + eid);
                    Check(r, texts, JVal.Str(e, "defeat_bubble_key", ""), ectx, "enemy " + eid);
                    List<object> pool = JVal.List(e, "intent_pool");
                    if (pool == null) pool = JVal.List(e, "intents");
                    if (pool == null) continue;
                    foreach (object io in pool)
                    {
                        var it = JVal.AsDict(io);
                        if (it == null) continue;
                        string iid = JVal.Str(it, "intent_id", JVal.Str(it, "id", ""));
                        var ictx = IntentContext(it, e, texts, unitsById);
                        Check(r, texts, JVal.Str(it, "intent_name_key", ""), ictx, "intent " + eid + "." + iid);
                        Check(r, texts, JVal.Str(it, "bubble_text_key", ""), ictx, "intent " + eid + "." + iid);
                        Check(r, texts, JVal.Str(it, "action_desc_key", ""), ictx, "intent " + eid + "." + iid);
                        string textKey = JVal.Str(it, "text_key", "");
                        if (!string.IsNullOrEmpty(textKey))
                        {
                            var tctx = new Dictionary<string, string>(ictx, StringComparer.Ordinal);
                            if (!tctx.ContainsKey("scope")) tctx["scope"] = "本轮";
                            if (!tctx.ContainsKey("status") && ictx.ContainsKey("status_name"))
                                tctx["status"] = ictx["status_name"];
                            Check(r, texts, textKey, tctx, "intent " + eid + "." + iid);
                        }
                    }
                }
            }
            foreach (string c in new[] { "attack", "defense", "buff", "debuff" })
                CheckIfPresent(r, texts, "intent.category." + c, null, "intent category");
            foreach (string t in new[] { "attack", "defend", "buff", "debuff", "attack_buff", "attack_defend" })
            {
                CheckIfPresent(r, texts, "intent.type." + t, null, "intent type");
                CheckIfPresent(r, texts, IntentTypes.DefaultTextKey(t), SampleVars(), "intent type text");
            }

            // ⑤B 全表旧术语扫描（BATON_08 D7）：任何 ui.csv 文案值都不许再出现「力量」「敏捷」。
            foreach (var kv in texts)
            {
                if (string.IsNullOrEmpty(kv.Value)) continue;
                for (int i = 0; i < LegacyTerms.Length; i++)
                {
                    if (kv.Value.IndexOf(LegacyTerms[i], StringComparison.Ordinal) >= 0)
                        r.Errors.Add("ui.csv " + kv.Key + " 仍含旧术语「" + LegacyTerms[i] + "」：" + kv.Value);
                }
            }

            // ⑥ 蓝图栏 / 通用 tooltip 模板（用真实结构变量试算一遍，确保模板自身不留花括号）
            var bpVars = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "base", "1" }, { "cost", "1" }, { "discount", "0" }, { "left", "1" }, { "max", "1" },
                { "name", "兵营" }, { "star", "1" }, { "n", "1" }, { "cell", "A1" },
                { "building", "兵营" }, { "effect", "给养 步兵 +2" },
                { "unit", "步兵" }, { "status", "士气" }, { "scope", "本轮" },
                { "hp", "10" }, { "threat", "1" }, { "cap", "5" },
                { "enemy.name", "敌人" }, { "tower_name", "哨塔" }, { "unit_name", "步兵" },
                { "status_name", "士气" },
            };
            foreach (string k in new[] { "battle.blueprint.tip_cost", "battle.blueprint.tip_cost_discount",
                "battle.blueprint.tip_uses", "battle.blueprint.ghost_cost", "battle.blueprint.hint_build",
                "battle.blueprint.hint_upgrade", "tooltip.building.star", "tooltip.building.strategy",
                "tooltip.building.aura", "tooltip.building.passive", "tooltip.status.stacks",
                "tooltip.status.name", "support.effect.external_add", "support.effect.status",
                "support.effect.capability", "battle.building.support_out", "battle.building.merge",
                "tooltip.enemy.subtitle", "tooltip.enemy.block_desc", "intent.tip.squad",
                "intent.tip.towers", "intent.tip.block", "intent.tip.buff", "intent.tip.debuff" })
            {
                if (texts.ContainsKey(k)) Check(r, texts, k, bpVars, "template");
            }

            return r;
        }

        private static Dictionary<string, IReadOnlyDictionary<string, object>> CardRelated(
            IDictionary<string, object> card,
            Dictionary<string, IReadOnlyDictionary<string, object>> unitsById,
            Dictionary<string, IReadOnlyDictionary<string, object>> buildingsById)
        {
            var related = new Dictionary<string, IReadOnlyDictionary<string, object>>(StringComparer.Ordinal);
            string unitId = "";
            var prod = JVal.Dict(card, "production");
            if (prod != null)
            {
                var entries = JVal.List(prod, "entries");
                if (entries != null && entries.Count > 0)
                {
                    var e0 = JVal.AsDict(entries[0]);
                    if (e0 != null) unitId = JVal.Str(e0, "unit_id", "");
                }
            }
            if (string.IsNullOrEmpty(unitId))
            {
                unitId = JVal.Str(card, "unit", "");
                if (string.IsNullOrEmpty(unitId))
                {
                    var se = JVal.List(card, "spawn_entries");
                    if (se != null && se.Count > 0)
                    {
                        var e0 = JVal.AsDict(se[0]);
                        if (e0 != null) unitId = JVal.Str(e0, "unit_id", "");
                    }
                }
            }
            if (unitId.Length > 0 && unitsById.TryGetValue(unitId, out var urow)) related["unit"] = urow;
            string bid = JVal.Str(card, "building", "");
            if (bid.Length > 0 && buildingsById.TryGetValue(bid, out var brow)) related["building"] = brow;
            return related;
        }

        private static Dictionary<string, string> IntentContext(
            IDictionary<string, object> intent,
            IDictionary<string, object> enemy,
            IReadOnlyDictionary<string, string> texts,
            Dictionary<string, IReadOnlyDictionary<string, object>> unitsById)
        {
            var related = new Dictionary<string, IReadOnlyDictionary<string, object>>(StringComparer.Ordinal)
            {
                { "enemy", RO(enemy) },
            };
            var ctx = TextContexts.For("intent", RO(intent), related);

            // 镜像运行期 EnemyStageCell._action_text 的附加变量（unit_name / tower_name / status_name / ...）。
            var units = JVal.List(intent, "spawn_units");
            if (units != null && units.Count > 0)
            {
                var first = JVal.AsDict(units[0]);
                if (first != null)
                {
                    string uid = JVal.Str(first, "unit_id", "");
                    ctx["unit_name"] = UnitName(uid, texts, unitsById);
                    int total = 0;
                    var names = new List<string>();
                    foreach (object uo in units)
                    {
                        var u = JVal.AsDict(uo);
                        if (u == null) continue;
                        int c = Math.Max(JVal.Int(u, "count", 1), 1);
                        total += c;
                        names.Add(UnitName(JVal.Str(u, "unit_id", ""), texts, unitsById) + " ×" + c);
                    }
                    ctx["n"] = total.ToString();
                    ctx["units"] = string.Join("、", names);
                }
            }
            var towers = JVal.List(intent, "spawn_towers");
            if (towers != null && towers.Count > 0)
            {
                var first = JVal.AsDict(towers[0]);
                int total = 0;
                foreach (object to in towers)
                {
                    var t = JVal.AsDict(to);
                    if (t != null) total += Math.Max(JVal.Int(t, "count", 1), 1);
                }
                if (first != null)
                {
                    ctx["tower_name"] = UnitName(JVal.Str(first, "unit_id", ""), texts, unitsById);
                    ctx["tower_count"] = total.ToString();
                    ctx["towers"] = total.ToString();
                }
            }
            var statuses = JVal.List(intent, "apply_statuses");
            if (statuses != null && statuses.Count > 0)
            {
                var first = JVal.AsDict(statuses[0]);
                if (first != null)
                {
                    string sid = JVal.Str(first, "status_id", "");
                    string skey = "status." + sid + ".name";
                    string sname;
                    if (!texts.TryGetValue(skey, out sname)) sname = sid;
                    ctx["status_name"] = sname;
                    ctx["status"] = sname;
                    ctx["stacks"] = Math.Max(JVal.Int(first, "stacks", 1), 1).ToString();
                }
            }
            var injects = JVal.List(intent, "add_cards_to_discard");
            if (injects != null && injects.Count > 0)
            {
                var first = JVal.AsDict(injects[0]);
                if (first != null)
                {
                    string cid = JVal.Str(first, "card_id", "");
                    string cname = texts.TryGetValue("card." + cid, out var cn) ? cn : cid;
                    if (!ctx.ContainsKey("card_name")) ctx["card_name"] = cname;
                }
            }
            return ctx;
        }

        private static string UnitName(string uid, IReadOnlyDictionary<string, string> texts,
            Dictionary<string, IReadOnlyDictionary<string, object>> unitsById)
        {
            string key = "unit." + uid;
            if (texts.TryGetValue(key, out string name)) return name;
            if (unitsById.TryGetValue(uid, out var row)) return JVal.Str(row as IDictionary<string, object>, "display_name", uid);
            return uid;
        }

        private static Dictionary<string, string> SampleVars()
        {
            return new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "n", "1" }, { "units", "步兵 ×1" }, { "block", "0" }, { "towers", "1" },
                { "status", "士气" }, { "stacks", "1" }, { "scope", "本轮" }, { "intent_type", "attack" },
                { "value", "1" }, { "count", "1" }, { "enemy.max_hp", "60" }, { "enemy.name", "敌人" },
                { "weight", "1" }, { "tower_count", "1" }, { "buff_stacks", "1" }, { "debuff_stacks", "1" },
                { "capital", "1" }, { "level", "1" }, { "squad", "步兵" }, { "node", "战斗" },
            };
        }

        private static void CheckIfPresent(VisibleTextAuditResult r, IReadOnlyDictionary<string, string> texts,
            string key, Dictionary<string, string> vars, string owner)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (!texts.ContainsKey(key)) return;
            Check(r, texts, key, vars, owner);
        }

        private static void Check(VisibleTextAuditResult r, IReadOnlyDictionary<string, string> texts,
            string key, Dictionary<string, string> vars, string owner)
        {
            if (string.IsNullOrEmpty(key))
            {
                r.Errors.Add(owner + "：文案 key 为空");
                return;
            }
            if (!texts.ContainsKey(key))
            {
                r.Errors.Add(owner + "：ui.csv 缺少 key=" + key);
                return;
            }
            ResolveOrError(r, texts, key, vars, owner);
        }

        private static string ResolveOrError(VisibleTextAuditResult r, IReadOnlyDictionary<string, string> texts,
            string key, Dictionary<string, string> vars, string owner)
        {
            string tmpl;
            if (!texts.TryGetValue(key, out tmpl))
            {
                r.Errors.Add(owner + "：ui.csv 缺少 key=" + key);
                return "";
            }
            r.Checked += 1;
            TextResolveResult res = TextTemplateResolver.ResolveDetailed(tmpl, vars, false);
            string txt = res.Text ?? "";
            if (txt.IndexOf('{') >= 0 || txt.IndexOf('}') >= 0)
                r.Errors.Add(owner + " → " + key + " 仍含未解析占位符：" + txt);
            for (int i = 0; i < LegacyTerms.Length; i++)
            {
                if (txt.IndexOf(LegacyTerms[i], StringComparison.Ordinal) >= 0)
                    r.Errors.Add(owner + " → " + key + " 仍含旧术语「" + LegacyTerms[i] + "」：" + txt);
            }
            return txt;
        }
    }
}
