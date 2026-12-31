using System;
using System.Collections.Generic;
using WarIsland.Model.Text;

namespace WarIsland.Model
{
    public sealed class BattleLabEncounterInfo
    {
        public string Code = "";
        public string LevelId = "";
        public string DisplayName = "";
        public string Tier = "";
        public readonly List<string> EnemyIds = new List<string>();
        public bool HasAssembly;
        public bool ReachableInBattleScene => HasAssembly;
        public string AssemblyNote = "";
    }

    public sealed class BattleLabBuildingOption
    {
        public string Id = "";
        public string DisplayName = "";
        public string Kind = "";
        public int CostCp;
        public int CapCp;
    }

    public sealed class BattleLabUnitOption
    {
        public string Id = "";
        public string DisplayName = "";
        public double[] PopWeight = { 1.0, 1.0, 1.0 };
    }

    public sealed class BattleLabStatusOption
    {
        public string Id = "";
        public string DisplayName = "";
    }

    /// <summary>
    /// 对战实验室的**只读数据门面**：加载正式数据字典 + 解析正式关卡/竞技场 + 只读文案。
    /// 不缓存任何可写的活动会话状态；不把任何改动写回输入字典。
    /// </summary>
    public sealed class BattleLabWorld
    {
        public IDictionary<string, object> UnitsDict;
        public IDictionary<string, object> CombatDict;
        public IDictionary<string, object> PlanningDict;
        public IDictionary<string, object> LevelsDict;
        public IDictionary<string, object> ShellsDict;
        public IDictionary<string, object> LayoutsDict;
        public IDictionary<string, object> EncountersDict;
        public IDictionary<string, object> TuningDict;
        public IDictionary<string, object> StatusesDict;
        public IDictionary<string, object> EnemiesDict;
        public IReadOnlyDictionary<string, string> Texts;

        public CombatRules Rules;
        public UnitCatalog Units;
        public PlanningConfig PlanningBase;
        public LevelSet Levels;
        public StatusCatalog Statuses;
        public EnemyCatalog Enemies;
        public BattleTuning Tuning;
        public readonly List<string> LoadErrors = new List<string>();

        public readonly List<BattleLabEncounterInfo> Encounters = new List<BattleLabEncounterInfo>();
        public readonly List<BattleLabBuildingOption> BuildableBuildings = new List<BattleLabBuildingOption>();
        public readonly List<BattleLabUnitOption> PlayerUnits = new List<BattleLabUnitOption>();
        public readonly List<BattleLabStatusOption> StatusOptions = new List<BattleLabStatusOption>();

        private readonly Dictionary<string, IDictionary<string, object>> _cardRows =
            new Dictionary<string, IDictionary<string, object>>(StringComparer.Ordinal);
        private readonly Dictionary<string, IDictionary<string, object>> _unitRows =
            new Dictionary<string, IDictionary<string, object>>(StringComparer.Ordinal);
        private readonly Dictionary<string, IDictionary<string, object>> _buildingRows =
            new Dictionary<string, IDictionary<string, object>>(StringComparer.Ordinal);
        private readonly Dictionary<string, IDictionary<string, object>> _enemyRows =
            new Dictionary<string, IDictionary<string, object>>(StringComparer.Ordinal);
        private readonly Dictionary<string, Dictionary<string, string>> _cardCtx =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        private readonly Dictionary<string, Dictionary<string, string>> _cardPlusCtx =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);

        public static BattleLabWorld Load(
            IDictionary<string, object> unitsDict,
            IDictionary<string, object> combatDict,
            IDictionary<string, object> planningDict,
            IDictionary<string, object> levelsDict,
            IDictionary<string, object> shellsDict,
            IDictionary<string, object> layoutsDict,
            IDictionary<string, object> encountersDict,
            IDictionary<string, object> tuningDict,
            IDictionary<string, object> statusesDict,
            IDictionary<string, object> enemiesDict,
            IReadOnlyDictionary<string, string> texts,
            List<string> errors)
        {
            var w = new BattleLabWorld
            {
                UnitsDict = unitsDict,
                CombatDict = combatDict,
                PlanningDict = planningDict,
                LevelsDict = levelsDict,
                ShellsDict = shellsDict,
                LayoutsDict = layoutsDict,
                EncountersDict = encountersDict,
                TuningDict = tuningDict,
                StatusesDict = statusesDict,
                EnemiesDict = enemiesDict,
                Texts = texts ?? new Dictionary<string, string>(StringComparer.Ordinal),
            };
            var notes = new List<string>();
            w.Rules = CombatRules.FromDict(combatDict);
            w.Units = UnitCatalog.FromDict(unitsDict, w.Rules, notes);
            w.PlanningBase = PlanningConfig.FromDict(planningDict, w.Units, notes);
            w.Statuses = StatusCatalog.FromDict(statusesDict, notes);
            w.Enemies = EnemyCatalog.FromDict(enemiesDict, notes);
            w.Levels = LevelSet.FromDict(levelsDict, w.Units, notes);
            w.Tuning = BattleTuning.FromDict(tuningDict);

            errors.AddRange(notes);
            errors.AddRange(w.Rules.Validate());
            errors.AddRange(w.Units.Validate());
            errors.AddRange(w.PlanningBase.Validate(w.Units));
            errors.AddRange(w.Statuses.Validate());
            errors.AddRange(w.Enemies.Validate(w.Units, w.Statuses));
            errors.AddRange(w.Levels.Validate(w.Units, w.Enemies));
            w.LoadErrors.AddRange(errors);

            w.IndexRows();
            w.BuildEncounters();
            w.BuildOptions();
            return w;
        }

        private void IndexRows()
        {
            List<object> cards = JVal.List(PlanningDict, "cards");
            if (cards != null)
            {
                foreach (object o in cards)
                {
                    var d = JVal.AsDict(o);
                    string id = JVal.Str(d, "id", "");
                    if (d != null && id.Length > 0) _cardRows[id] = d;
                }
            }
            List<object> units = JVal.List(UnitsDict, "units");
            if (units != null)
            {
                foreach (object o in units)
                {
                    var d = JVal.AsDict(o);
                    string id = JVal.Str(d, "id", "");
                    if (d != null && id.Length > 0) _unitRows[id] = d;
                }
            }
            List<object> buildings = JVal.List(PlanningDict, "buildings");
            if (buildings != null)
            {
                foreach (object o in buildings)
                {
                    var d = JVal.AsDict(o);
                    string id = JVal.Str(d, "id", "");
                    if (d != null && id.Length > 0) _buildingRows[id] = d;
                }
            }
            List<object> enemies = JVal.List(EnemiesDict, "enemies");
            if (enemies != null)
            {
                foreach (object o in enemies)
                {
                    var d = JVal.AsDict(o);
                    string id = JVal.Str(d, "id", "");
                    if (d != null && id.Length > 0) _enemyRows[id] = d;
                }
            }
        }

        private void BuildEncounters()
        {
            Encounters.Clear();
            List<object> rows = JVal.List(LevelsDict, "levels");
            if (rows == null) return;
            foreach (object o in rows)
            {
                var d = JVal.AsDict(o);
                if (d == null) continue;
                string code = JVal.Str(d, "encounter_code", "");
                if (string.IsNullOrEmpty(code)) continue;
                var info = new BattleLabEncounterInfo
                {
                    Code = code,
                    LevelId = JVal.Str(d, "id", ""),
                    DisplayName = JVal.Str(d, "display_name", code),
                    Tier = JVal.Str(d, "encounter_tier", ""),
                };
                List<object> ens = JVal.List(d, "enemies");
                if (ens != null)
                {
                    foreach (object eo in ens)
                    {
                        var ed = JVal.AsDict(eo);
                        string id = JVal.Str(ed, "id", "");
                        if (!string.IsNullOrEmpty(id)) info.EnemyIds.Add(id);
                    }
                }
                info.HasAssembly = JVal.Dict(d, "assembly") != null;
                info.AssemblyNote = info.HasAssembly
                    ? "正式配置含底壳/布局/遭遇卡"
                    : "关卡行缺 assembly（正式战斗场景会回退默认关卡；实验室以正式默认底壳/布局行作诊断载体）";
                Encounters.Add(info);
            }
            Encounters.Sort((a, b) =>
            {
                int c = string.CompareOrdinal(a.Code, b.Code);
                return c != 0 ? c : string.CompareOrdinal(a.LevelId, b.LevelId);
            });
        }

        private void BuildOptions()
        {
            BuildableBuildings.Clear();
            if (PlanningBase.Buildings != null)
            {
                foreach (var kv in PlanningBase.Buildings)
                {
                    BuildingDef def = kv.Value;
                    if (def == null || !def.Buildable) continue;
                    int cost = 0;
                    // BATON_08：建筑牌费用唯一来源 = 手牌建造牌 definitions（不再读退役蓝图表）。
                    foreach (CardDef c in PlanningBase.Cards.Values)
                    {
                        if (c != null && c.Kind == CardKind.Build &&
                            string.Equals(c.Building, def.Id, StringComparison.Ordinal))
                        {
                            cost = c.CostCp;
                            break;
                        }
                    }
                    BuildableBuildings.Add(new BattleLabBuildingOption
                    {
                        Id = def.Id,
                        DisplayName = def.DisplayName,
                        Kind = def.Kind,
                        CostCp = cost,
                        CapCp = PlanningBase.CpCap,
                    });
                }
                BuildableBuildings.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            }

            PlayerUnits.Clear();
            foreach (UnitDef u in Units.All)
            {
                if (u == null || !u.Enabled || u.Static || u.IsTower) continue;
                if (!string.Equals(u.Faction, "alliance", StringComparison.Ordinal)) continue;
                PlayerUnits.Add(new BattleLabUnitOption
                {
                    Id = u.Id,
                    DisplayName = u.DisplayName,
                    PopWeight = (double[])u.PopWeight.Clone(),
                });
            }
            PlayerUnits.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));

            StatusOptions.Clear();
            if (Statuses != null)
            {
                foreach (StatusDef def in Statuses.All)
                {
                    if (def == null || !def.Enabled) continue;
                    string nameKey = string.IsNullOrEmpty(def.I18nName) ? "status." + def.Id + ".name" : def.I18nName;
                    string label = TextOf(nameKey);
                    if (string.IsNullOrEmpty(label)) label = def.Id;
                    StatusOptions.Add(new BattleLabStatusOption { Id = def.Id, DisplayName = label });
                }
                StatusOptions.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            }
        }

        public string TextOf(string key)
        {
            if (string.IsNullOrEmpty(key) || Texts == null) return "";
            return Texts.TryGetValue(key, out string v) ? (v ?? "") : "";
        }

        public string ResolveKey(string key, Dictionary<string, string> ctx)
        {
            string tpl = TextOf(key);
            if (string.IsNullOrEmpty(tpl)) return "";
            return ctx != null ? TextTemplateResolver.Resolve(tpl, ctx) : tpl;
        }

        private Dictionary<string, string> CardContext(string cardId, bool upgraded)
        {
            var cache = upgraded ? _cardPlusCtx : _cardCtx;
            if (cache.TryGetValue(cardId, out Dictionary<string, string> hit)) return hit;
            if (!_cardRows.TryGetValue(cardId, out IDictionary<string, object> row))
            {
                cache[cardId] = new Dictionary<string, string>(StringComparer.Ordinal);
                return cache[cardId];
            }
            IReadOnlyDictionary<string, object> src = row as IReadOnlyDictionary<string, object>;
            if (src == null)
            {
                var copied = new Dictionary<string, object>(StringComparer.Ordinal);
                foreach (var kv in row) copied[kv.Key] = kv.Value;
                src = copied;
            }
            if (upgraded) src = TextContexts.WithUpgrade(src);
            var related = BuildCardRelated(row);
            var ctx = TextContexts.For("card", src, related);
            cache[cardId] = ctx;
            return ctx;
        }

        private Dictionary<string, IReadOnlyDictionary<string, object>> BuildCardRelated(IDictionary<string, object> card)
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
            if (!string.IsNullOrEmpty(unitId) && _unitRows.TryGetValue(unitId, out var urow))
            {
                related["unit"] = urow as IReadOnlyDictionary<string, object> ?? ToReadOnly(urow);
            }
            string buildingId = JVal.Str(card, "building", "");
            if (!string.IsNullOrEmpty(buildingId) && _buildingRows.TryGetValue(buildingId, out var brow))
            {
                related["building"] = brow as IReadOnlyDictionary<string, object> ?? ToReadOnly(brow);
            }
            return related;
        }

        private static IReadOnlyDictionary<string, object> ToReadOnly(IDictionary<string, object> d)
        {
            var copy = new Dictionary<string, object>(StringComparer.Ordinal);
            if (d != null) foreach (var kv in d) copy[kv.Key] = kv.Value;
            return copy;
        }

        public string ResolveCardDesc(string cardId, bool upgraded, out string name, out string nameKey, out string descKey)
        {
            name = "";
            nameKey = "";
            descKey = "";
            if (string.IsNullOrEmpty(cardId) || !_cardRows.TryGetValue(cardId, out IDictionary<string, object> row))
                return "";
            nameKey = JVal.Str(row, "name_key", "");
            descKey = JVal.Str(row, "desc_key", "");
            if (upgraded)
            {
                var up = JVal.Dict(row, "upgrade");
                if (up != null)
                {
                    string pn = JVal.Str(up, "name_key", "");
                    string pd = JVal.Str(up, "desc_key", "");
                    if (!string.IsNullOrEmpty(pn)) nameKey = pn;
                    if (!string.IsNullOrEmpty(pd)) descKey = pd;
                }
            }
            if (string.IsNullOrEmpty(nameKey)) nameKey = "card." + cardId;
            if (string.IsNullOrEmpty(descKey)) descKey = "card." + cardId + ".desc";
            Dictionary<string, string> ctx = CardContext(cardId, upgraded);
            name = ResolveKey(nameKey, ctx);
            string desc = ResolveKey(descKey, ctx);
            return desc;
        }

        public string ResolveEnemyName(string enemyId, string fallbackKey)
        {
            string key = fallbackKey;
            if (string.IsNullOrEmpty(key) && _enemyRows.TryGetValue(enemyId ?? "", out var row))
                key = JVal.Str(row, "name_key", JVal.Str(row, "i18n_name", ""));
            string t = TextOf(key);
            if (!string.IsNullOrEmpty(t)) return t;
            if (_enemyRows.TryGetValue(enemyId ?? "", out var er))
            {
                string dn = JVal.Str(er, "display_name", "");
                if (!string.IsNullOrEmpty(dn)) return dn;
            }
            return enemyId ?? "";
        }

        public string ResolveEnemyDesc(string enemyId)
        {
            if (!_enemyRows.TryGetValue(enemyId ?? "", out var row)) return "";
            string key = JVal.Str(row, "desc_key", "");
            if (string.IsNullOrEmpty(key)) return "";
            var ro = ToReadOnly(row);
            var ctx = TextContexts.For("enemy", ro, null);
            return ResolveKey(key, ctx);
        }

        public string ResolveStatusName(string statusId)
        {
            string key = "status." + (statusId ?? "") + ".name";
            string t = TextOf(key);
            return string.IsNullOrEmpty(t) ? (statusId ?? "") : t;
        }

        public bool TryResolveLevel(string reference, out BattleLabEncounterInfo info, out string error)
        {
            info = null;
            error = "";
            string want = (reference ?? "").Trim();
            if (want.Length == 0)
            {
                error = "未指定遭遇编码或关卡 id";
                return false;
            }
            foreach (BattleLabEncounterInfo e in Encounters)
            {
                if (string.Equals(e.Code, want, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(e.LevelId, want, StringComparison.OrdinalIgnoreCase))
                {
                    info = e;
                    return true;
                }
            }
            // 允许非第一章/无 encounter_code 的正式关卡 id（例如 level_asm_*）。
            IDictionary<string, object> row = FindRow(LevelsDict, "levels", want);
            if (row == null)
            {
                error = "找不到遭遇/关卡：" + want;
                return false;
            }
            info = new BattleLabEncounterInfo
            {
                Code = JVal.Str(row, "encounter_code", JVal.Str(row, "id", want)),
                LevelId = JVal.Str(row, "id", want),
                DisplayName = JVal.Str(row, "display_name", want),
                Tier = JVal.Str(row, "encounter_tier", ""),
                HasAssembly = JVal.Dict(row, "assembly") != null,
            };
            List<object> ens = JVal.List(row, "enemies");
            if (ens != null)
            {
                foreach (object eo in ens)
                {
                    var ed = JVal.AsDict(eo);
                    string id = JVal.Str(ed, "id", "");
                    if (!string.IsNullOrEmpty(id)) info.EnemyIds.Add(id);
                }
            }
            info.AssemblyNote = info.HasAssembly ? "正式配置含底壳/布局/遭遇卡" : "关卡行缺 assembly";
            return true;
        }

        public static IDictionary<string, object> FindRow(IDictionary<string, object> doc, string key, string id)
        {
            if (doc == null) return null;
            List<object> list = JVal.List(doc, key);
            if (list == null) return null;
            foreach (object o in list)
            {
                var d = JVal.AsDict(o);
                if (d == null) continue;
                if (string.Equals(JVal.Str(d, "id", ""), id ?? "", StringComparison.Ordinal)) return d;
            }
            return null;
        }

        public LevelDef GetLevelDef(string levelId)
        {
            return Levels != null ? Levels.Get(levelId) : null;
        }

        /// <summary>
        /// 按正式战役的 assembly 规则构造竞技场；若关卡行没有 assembly（例如 S02/E03），
        /// 仅作**诊断载体**借用正式默认关卡的底壳/布局行，并在报告里显式标记 fallback。
        /// 只读数据，不改任何正式 JSON。
        /// </summary>
        public bool TryBuildArena(BattleLabEncounterInfo info, out BattleArena arena, out string assemblySource,
            out bool fallback, out List<string> errors)
        {
            arena = null;
            assemblySource = "";
            fallback = false;
            errors = new List<string>();
            if (info == null)
            {
                errors.Add("遭遇信息为空");
                return false;
            }
            IDictionary<string, object> levelRow = FindRow(LevelsDict, "levels", info.LevelId);
            if (levelRow == null)
            {
                errors.Add("找不到关卡行：" + info.LevelId);
                return false;
            }
            IDictionary<string, object> asm = JVal.Dict(levelRow, "assembly");
            IDictionary<string, object> shell = null;
            IDictionary<string, object> layout = null;
            IDictionary<string, object> encounter = null;
            if (asm != null)
            {
                string shellId = JVal.Str(asm, "shell", "");
                string layoutId = JVal.Str(asm, "player_layout", "");
                string encounterId = JVal.Str(asm, "enemy_encounter", "");
                shell = FindRow(ShellsDict, "shells", shellId);
                layout = FindRow(LayoutsDict, "layouts", layoutId);
                encounter = string.IsNullOrEmpty(encounterId) ? null : FindRow(EncountersDict, "encounters", encounterId);
                if (shell != null && layout != null)
                {
                    assemblySource = $"formal:{shellId}/{layoutId}/{encounterId}";
                }
                else
                {
                    errors.Add($"关卡 {info.LevelId} 的 assembly 指向缺行（shell={shellId} layout={layoutId} encounter={encounterId}）");
                    return false;
                }
            }
            else
            {
                // 诊断兜底：找正式数据里第一个带 assembly 的关卡作为标准底壳/布局载体。
                string carrierId = "level_asm_even_four__gnoll_press";
                IDictionary<string, object> carrier = FindRow(LevelsDict, "levels", carrierId);
                if (carrier == null || JVal.Dict(carrier, "assembly") == null)
                {
                    carrier = null;
                    List<object> rows = JVal.List(LevelsDict, "levels");
                    if (rows != null)
                    {
                        foreach (object o in rows)
                        {
                            var d = JVal.AsDict(o);
                            if (d != null && JVal.Dict(d, "assembly") != null) { carrier = d; break; }
                        }
                    }
                }
                if (carrier == null)
                {
                    errors.Add("数据里没有任何带 assembly 的正式关卡，无法构造底壳/布局");
                    return false;
                }
                IDictionary<string, object> carrierAsm = JVal.Dict(carrier, "assembly");
                string shellId = JVal.Str(carrierAsm, "shell", "");
                string layoutId = JVal.Str(carrierAsm, "player_layout", "");
                shell = FindRow(ShellsDict, "shells", shellId);
                layout = FindRow(LayoutsDict, "layouts", layoutId);
                if (shell == null || layout == null)
                {
                    errors.Add("诊断兜底的正式底壳/布局行缺失");
                    return false;
                }
                // encounter 传 null：敌方阵营直接取 level.enemy_faction；不借用别的遭遇卡内容。
                encounter = null;
                fallback = true;
                assemblySource = $"fallback_carrier:{JVal.Str(carrier, "id", carrierId)}/{shellId}/{layoutId}";
            }

            arena = BattleArena.FromDict(levelRow, shell, layout, encounter, Units, TuningDict);
            errors.AddRange(arena.Validate(Units));
            if (arena.Level != null)
                errors.AddRange(arena.Level.Validate(Units, Enemies));
            return errors.Count == 0;
        }

        /// <summary>从原始 planning 字典克隆一份并写入实验室配置的 board.start（只改内存副本）。</summary>
        public IDictionary<string, object> ClonePlanningWithStart(IReadOnlyList<LabBuildingConfig> buildings)
        {
            IDictionary<string, object> copy = TestLayouts.CloneDict(PlanningDict);
            IDictionary<string, object> board = JVal.Dict(copy, "board");
            if (board == null)
            {
                board = new Dictionary<string, object>(StringComparer.Ordinal);
                copy["board"] = board;
            }
            var start = new List<object>();
            if (buildings != null)
            {
                foreach (LabBuildingConfig b in buildings)
                {
                    if (b == null) continue;
                    Grid9Cell cell = Grid9Topology.CellOfTile(b.Tile);
                    if (cell == null) continue;
                    start.Add(new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        { "building", b.BuildingId ?? "" },
                        { "col", cell.Col },
                        { "row", cell.Row },
                        { "star", Math.Clamp(b.Star, 1, 3) },
                    });
                }
            }
            board["start"] = start;
            return copy;
        }

        public bool TryGetBuildingName(string buildingId, out string displayName)
        {
            displayName = buildingId ?? "";
            if (PlanningBase != null && PlanningBase.Buildings.TryGetValue(buildingId ?? "", out BuildingDef def))
            {
                displayName = string.IsNullOrEmpty(def.DisplayName) ? def.Id : def.DisplayName;
                return true;
            }
            return false;
        }
    }
}
