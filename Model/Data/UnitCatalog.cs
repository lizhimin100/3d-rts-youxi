using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>阵营（联盟 / 豺狼人 / 鱼人）。</summary>
    public sealed class FactionDef
    {
        public string Id = "";
        public string DisplayName = "";
        public bool UsePlaceholderMesh;
        public string Note = "";
    }

    /// <summary>一个兵种（卡面数值，不是场上实例）。</summary>
    public sealed class UnitDef
    {
        /// <summary>前排近战的上界（≤120）：站位/隔排统计都读这一处。</summary>
        public const double FrontMeleeMaxRange = 120.0;

        /// <summary>近战/远程分界（&lt;300 近战，≥300 远程）。</summary>
        public const double MeleeMaxRange = 300.0;

        public string Id = "";
        public string DisplayName = "";
        public string Faction = "";
        public bool Enabled = true;

        // 2026-11-22：squad_size / formation / squad_radius 三个编制字段**已删除**。
        // 一个卡面 = 一名单兵；产出数量由**卡牌**的 units 决定（同一兵种可以被不同卡复用）。

        public double Hp;
        public double AttackDamage;
        public double AttackCooldown = 1.0;
        public double AttackRange;
        public int AttackType;
        public double Armor;
        public int ArmorType;

        public double Hit = CombatRules.SpecHitBase;
        public double Dodge;
        public double Crit;

        public double ArmorPenFlat;
        public double ArmorPenPct;

        /// <summary>移动速度（米/秒；落到横道时由 R1 换成游戏数值/秒）。</summary>
        public double MoveSpeed;

        /// <summary>单模型体积半径（米）。</summary>
        public double BodyRadius = 0.45;

        /// <summary>
        /// **战斗占地半径（游戏数值，三位数）**：目前只对 `is_tower=true` 生效。
        ///
        /// 它和 <see cref="BodyRadius"/> 是两个口径，别混：
        ///   · body_radius 是"一个兵有多宽"（米），决定碰撞与导航；
        ///   · footprint_radius 是"这座塔在战场上占多大一块地"（游戏数值），
        ///     决定近战接敌的停火线（必须停在塔基外圈）与塔和塔之间的最小间距。
        /// 0 = 未配置；塔必须配（Validate 卡死），非塔忽略。
        /// </summary>
        public double FootprintRadius;

        public bool Projectile;
        public double ProjectileSpeed;

        public string PassiveTrait = "";
        /// <summary>
        /// BATON_06PD 史莱姆分裂链（数据驱动）：本兵种阵亡时在战场原位裂成 `SplitCount` 名 `SplitUnitId`。
        /// 仅持有 `slime_split` 被动的敌人本体所产出的单位才会启用（由敌人组装层把开关写进单位），
        /// 分裂只发生在战场实体层，绝不生成新的敌人本体头像。
        /// </summary>
        public string SplitUnitId = "";
        public int SplitCount;
        public bool CanSplit => SplitCount > 0 && !string.IsNullOrEmpty(SplitUnitId);
        public bool UsePlaceholderMesh;
        public string Note = "";

        /// <summary>
        /// **单一权重字段（2026-11-27 冻结）**：1/2/3 星数组。
        ///
        /// 它同时承担两件事，所以只有一份数据、没有第二张表：
        ///   · 战场人口实时计数（ArmyPlan / HUD 的"兵力"）；
        ///   · 幸存时对敌方基地的扣血权重（唯一消费点 <see cref="RoundResolver"/>）。
        ///
        /// 口径：长度 3、非负；<see cref="Static"/> 单位必须全 0（塔不贡献基地伤害、也不占人口）。
        /// </summary>
        public double[] PopWeight = { 1.0, 2.0, 4.0 };

        /// <summary>
        /// 正式基础人口（CAMP_REFORGE_07）：取 1★ 人口档，是"进攻 / 固守"分类的唯一数值入口。
        /// POPULATION_01 保证现役兵种各星级固定；未来若逐星不同，仍以基础（1★）档分类。
        /// 这是从 `pop_weight` 派生的只读值，不新增第二份可手填的数据源。
        /// </summary>
        public double BasePopulation => PopWeightOf(1);

        /// <summary>
        /// 静止单位（哨塔/箭塔/障碍）：不参与布阵、不移动、invMass=0。
        /// 2026-11-24 冻结：战场上的塔是**实体**，不是棋盘建筑；被拆不影响棋盘，也不贡献基地伤害。
        /// </summary>
        public bool Static;

        /// <summary>
        /// **防御塔实体**（2026-11-28 第 6 棒）：`static=true` 的一个特化 —— 它不只是"站着不动"，
        /// 而是《杀戮尖塔》`defend` 意图的**物理化身**：双方都能在战场上真的把塔立起来、
        /// 真的被打掉、真的从棋盘建筑每轮重生。
        ///
        /// 与 <see cref="Static"/> 的区别（所以必须是两个字段，不能合并）：
        ///   · `Static` 表达"物理上不动"，将来可以有"不动的障碍/图腾"而不是塔；
        ///   · `IsTower` 表达"这是格挡的实体形态"，结算/光点池/UI 都按它排除
        ///     （塔既不算人口，也不当光点，更不参与分伤上限）。
        ///
        /// 不变式：`IsTower =&gt; Static && move_speed == 0 && pop_weight 全 0`（Validate 逐条卡）。
        /// </summary>
        public bool IsTower;

        public bool IsMelee => AttackRange < MeleeMaxRange;

        /// <summary>
        /// **战斗职能（四维标签的第 4 维）**：`tower` / `melee` / `ranged`。
        /// 由 `is_tower` + 射程推导，不单独存数据 —— 塔永远是 tower，近战/远程按射程分。
        /// </summary>
        public string Role => IsTower ? CombatRoles.Tower : (IsMelee ? CombatRoles.Melee : CombatRoles.Ranged);

        // =================================================================
        // BATON_E（2026-12-11）：统一四维标签 + 魔法底子
        // =================================================================
        /// <summary>
        /// **性质（第 1 维，多选）**：biological / summon / mechanical / structure / ward。
        /// 数据里由 `tags[]` 直接给；没写时按规则派生（塔 → structure，其余 → biological）。
        /// 召唤物在基性质之外**额外**叠 `summon`（例如 `["biological","summon"]`）。
        /// </summary>
        public readonly List<string> Tags = new List<string>();

        /// <summary>**自身占据的战斗面（第 3 维）**：默认 `ground`，可配 `air` / `ethereal`。</summary>
        public readonly List<string> Planes = new List<string>();

        /// <summary>
        /// **这具实体能打到哪几个面**：近战只打 `ground`；远程 / 塔打 `ground|air`；
        /// `attack_plane_override` 一旦写了就按它写死（例：联盟攻城车只打 ground）。
        /// </summary>
        public readonly List<string> AttackPlanes = new List<string>();

        /// <summary>
        /// **魔法上限**（BATON_E）：0 = 无魔法池；&gt; 0 = 有魔法池（`HasMana`）。
        /// 目前只作为「破法者」的 `HasMana` 判定与情报卡读数，魔法消耗留到技能接线时启用。
        /// </summary>
        public int MaxMana;

        /// <summary>是否有魔法池（破法者「窃魔法刃」的判定条件之一）。</summary>
        public bool HasMana => MaxMana > 0;

        /// <summary>
        /// **六段技能原子**（BATON_E）：`units.json › skills[]`。
        /// 被动（always）出生即折算成修正；主动（on_first_hit / active_auto）由
        /// `SkillRuntime` 按冷却与打出时机驱动。`Model/` 不认识任何单位 id。
        /// </summary>
        public readonly List<SkillAtom> Skills = new List<SkillAtom>();

        public SkillAtom SkillById(string id)
        {
            for (int i = 0; i < Skills.Count; i++)
            {
                if (string.Equals(Skills[i].Id, id, StringComparison.Ordinal)) return Skills[i];
            }
            return null;
        }

        /// <summary>是不是召唤物（性质里带 summon）。</summary>
        public bool IsSummon => HasNature(UnitNatures.Summon);

        /// <summary>有没有某个性质（唯一查法）。</summary>
        public bool HasNature(string nature)
        {
            for (int i = 0; i < Tags.Count; i++)
            {
                if (string.Equals(Tags[i], nature, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        /// <summary>占不占某个战斗面。</summary>
        public bool HasPlane(string plane)
        {
            for (int i = 0; i < Planes.Count; i++)
            {
                if (string.Equals(Planes[i], plane, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        /// <summary>能不能打到某个战斗面（`attack_plane_override` / 默认规则的落点）。</summary>
        public bool CanHitPlane(string plane)
        {
            for (int i = 0; i < AttackPlanes.Count; i++)
            {
                if (string.Equals(AttackPlanes[i], plane, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        /// <summary>
        /// 按角色填默认攻击面（**唯一实现**）：
        ///   · melee → ground；
        ///   · ranged / tower → ground + air。
        /// `attack_plane_override` 存在时不再调用它（由数据写死）。
        /// </summary>
        public static void FillDefaultAttackPlanes(UnitDef u)
        {
            u.AttackPlanes.Clear();
            if (string.Equals(u.Role, CombatRoles.Melee, StringComparison.Ordinal))
            {
                u.AttackPlanes.Add(CombatPlanes.Ground);
                return;
            }
            u.AttackPlanes.Add(CombatPlanes.Ground);
            u.AttackPlanes.Add(CombatPlanes.Air);
        }

        /// <summary>
        /// **声明阵型字段（CAMP_REFORGE_07 修订）**：`units.json` 的 `formation_tier` 驱动。
        /// 数据标识仍是 `melee` / `ranged` / `tower` / `siege`；其中 `tower` 兼容映射到固守层。
        /// 真正站位由 <see cref="FormationPlan.TierOf"/> 裁决：基础人口 0 = 固守，否则用这里的进攻层。
        /// </summary>
        public string FormationTierName = UnitTiers.Melee;

        /// <summary>解析后的阵型层级（<see cref="FormationTierName"/> 的唯一消费口径）。</summary>
        public UnitTier Tier = UnitTier.Melee;

        /// <summary>按星级取 pop_weight（人口计数 + 基地伤害权重，唯一的取值入口）。</summary>
        public double PopWeightOf(int star)
        {
            if (PopWeight == null || PopWeight.Length == 0) return 0.0;
            int i = star - 1;
            if (i < 0) i = 0;
            if (i >= PopWeight.Length) i = PopWeight.Length - 1;
            return PopWeight[i] > 0.0 ? PopWeight[i] : 0.0;
        }

        /// <summary>人口计数用整数口径（四舍五入，负数按 0）。</summary>
        public int PopCountOf(int star) => (int)Math.Round(PopWeightOf(star));

        /// <summary>导航半径（游戏数值）—— 单兵只有身位，没有小队半径。</summary>
        public double NavRadius => UnitBody.NavRadius(this);
    }

    /// <summary>
    /// 兵种自带被动（`units.json › passive_trait`，BATON_12 唯一词表）。
    /// 目前只有「掠夺」：带它的单位每击杀 1 名**非塔**敌人，给敌方积累 1 层掠夺。
    /// </summary>
    public static class UnitPassives
    {
        public const string Plunder = "plunder";

        public static bool IsValid(string v)
        {
            return string.IsNullOrEmpty(v) || v == Plunder;
        }
    }

    /// <summary>
    /// units.json 的装载与校验。
    ///
    /// 这里只做“卡面数据对不对”，不做战斗结算；结算在 CombatCalculator。
    /// 距离字段一律是游戏数值（95 / 155 / 650 / 850），只有 move_speed / body_radius
    /// 用米（它们不是“射程类”数值，落到横道时统一乘 R1 换成游戏数值）。
    /// </summary>
    public sealed class UnitCatalog
    {
        private readonly Dictionary<string, UnitDef> _units = new Dictionary<string, UnitDef>(StringComparer.Ordinal);
        private readonly Dictionary<string, FactionDef> _factions = new Dictionary<string, FactionDef>(StringComparer.Ordinal);
        private readonly List<UnitDef> _all = new List<UnitDef>();

        public IReadOnlyList<UnitDef> All => _all;
        public IReadOnlyDictionary<string, UnitDef> Units => _units;
        public IReadOnlyDictionary<string, FactionDef> Factions => _factions;

        public UnitDef Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            _units.TryGetValue(id, out UnitDef def);
            return def;
        }

        public FactionDef GetFaction(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            _factions.TryGetValue(id, out FactionDef def);
            return def;
        }

        public List<UnitDef> OfFaction(string faction, bool includeDisabled = false)
        {
            var list = new List<UnitDef>();
            foreach (var u in _all)
            {
                if (u.Faction == faction && (includeDisabled || u.Enabled)) list.Add(u);
            }
            return list;
        }

        public List<string> Validate()
        {
            var errors = new List<string>();

            foreach (var kv in _factions)
            {
                if (string.IsNullOrWhiteSpace(kv.Value.DisplayName))
                    errors.Add($"阵营 {kv.Key} 缺 display_name");
            }

            if (_all.Count == 0)
            {
                errors.Add("units 为空");
                return errors;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var u in _all)
            {
                string tag = string.IsNullOrEmpty(u.Id) ? "(空 id)" : u.Id;
                if (string.IsNullOrEmpty(u.Id))
                    errors.Add("存在没有 id 的兵种");
                else if (!IsAscii(u.Id))
                    errors.Add($"{tag}：id 必须是 ASCII（跨语言 key）");
                if (!seen.Add(u.Id))
                    errors.Add($"{tag}：id 重复");

                if (string.IsNullOrWhiteSpace(u.DisplayName))
                    errors.Add($"{tag}：display_name 为空");

                FactionDef faction = GetFaction(u.Faction);
                if (faction == null)
                {
                    errors.Add($"{tag}：faction={u.Faction} 未定义");
                }
                else if (faction.UsePlaceholderMesh && !u.UsePlaceholderMesh)
                {
                    errors.Add($"{tag}：阵营 {faction.DisplayName} 要求占位网格（use_placeholder_mesh=true）");
                }

                if (u.Hp <= 0.0)
                    errors.Add($"{tag}：hp={u.Hp} 必须 > 0");
                if (u.AttackDamage < 0.0)
                    errors.Add($"{tag}：attack_damage={u.AttackDamage} 为负");
                if (u.AttackCooldown <= 0.0)
                    errors.Add($"{tag}：attack_cooldown={u.AttackCooldown} 必须 > 0");

                // 距离：游戏数值；至少 10，最多 30 米（2000 游戏数值）
                if (u.AttackRange < 10.0 || RtsUnits.ToMeters(u.AttackRange) > 30.0)
                    errors.Add($"{tag}：attack_range={u.AttackRange} 不是合法游戏数值（10..2000）");
                if (Math.Abs(u.AttackRange - Math.Round(u.AttackRange)) > 1e-9)
                    errors.Add($"{tag}：attack_range={u.AttackRange} 必须是整数游戏数值");

                if (!CombatTypes.IsValidAttack(u.AttackType))
                    errors.Add($"{tag}：attack_type 非法（只允许 普通/穿刺/魔法/攻城）");
                if (!CombatTypes.IsValidArmor(u.ArmorType))
                    errors.Add($"{tag}：armor_type 非法（只允许 无甲/轻甲/中甲/重甲）");

                if (u.PopWeight == null || u.PopWeight.Length != 3)
                {
                    errors.Add($"{tag}：pop_weight 必须是 3 项（1/2/3 星）");
                }
                else
                {
                    for (int i = 0; i < u.PopWeight.Length; i++)
                    {
                        if (double.IsNaN(u.PopWeight[i]) || u.PopWeight[i] < 0.0)
                            errors.Add($"{tag}：pop_weight[{i}]={u.PopWeight[i]} 必须 >= 0");
                        if (u.PopWeight[i] > 24.0)
                            errors.Add($"{tag}：pop_weight[{i}]={u.PopWeight[i]} 越界（0..24）");
                    }
                }

                if (u.Static)
                {
                    if (u.MoveSpeed > 1e-9)
                        errors.Add($"{tag}：static=true 的单位 move_speed 必须为 0（现在是 {u.MoveSpeed}）");
                    if (u.PopWeight != null)
                    {
                        for (int i = 0; i < u.PopWeight.Length; i++)
                        {
                            if (u.PopWeight[i] > 1e-9)
                                errors.Add($"{tag}：static=true 的单位 pop_weight 必须全 0（塔不占人口、不贡献基地伤害）");
                        }
                    }
                    if (!u.Projectile)
                        errors.Add($"{tag}：static=true 的哨塔必须是投射物单位（projectile=true）");
                }

                // 2026-11-28 第 6 棒：防御塔实体 = static 的特化，三条不变式逐条卡死。
                if (u.IsTower)
                {
                    if (!u.Static)
                        errors.Add($"{tag}：is_tower=true 必须同时 static=true（塔不移动）");
                    if (u.MoveSpeed > 1e-9)
                        errors.Add($"{tag}：is_tower=true 的 move_speed 必须为 0（现在是 {u.MoveSpeed}）");
                    if (u.PopWeight != null)
                    {
                        for (int i = 0; i < u.PopWeight.Length; i++)
                        {
                            if (u.PopWeight[i] > 1e-9)
                                errors.Add($"{tag}：is_tower=true 的 pop_weight 必须全 0（塔不进光点池）");
                        }
                    }
                    // 2026-12-04 BATON_1：塔必须声明占地半径，否则近战会按塔心停火 → 钻进模型中心。
                    if (u.FootprintRadius <= 0.0)
                        errors.Add($"{tag}：is_tower=true 必须配置 footprint_radius > 0（占地半径，游戏数值）");
                    else if (u.FootprintRadius < 20.0 || u.FootprintRadius > 200.0)
                        errors.Add($"{tag}：footprint_radius={u.FootprintRadius} 越界（20..200 游戏数值 = 0.3..3.0 米）");
                }
                else if (u.FootprintRadius > 0.0 && (u.FootprintRadius < 20.0 || u.FootprintRadius > 200.0))
                {
                    errors.Add($"{tag}：footprint_radius={u.FootprintRadius} 越界（20..200 游戏数值；非塔可留 0）");
                }

                if (u.Armor < 0.0 || u.Armor > 100.0)
                    errors.Add($"{tag}：armor={u.Armor} 越界（0..100）");
                if (u.Hit < 0.0 || u.Hit > 200.0)
                    errors.Add($"{tag}：hit={u.Hit} 越界（0..200）");
                if (u.Dodge < 0.0 || u.Dodge > 100.0)
                    errors.Add($"{tag}：dodge={u.Dodge} 越界（0..100）");
                if (u.Crit < 0.0 || u.Crit > 1.0)
                    errors.Add($"{tag}：crit={u.Crit} 越界（0..1）");

                if (u.ArmorPenFlat < 0.0)
                    errors.Add($"{tag}：armor_pen_flat={u.ArmorPenFlat} 为负");
                if (u.ArmorPenPct < 0.0 || u.ArmorPenPct > 1.0)
                    errors.Add($"{tag}：armor_pen_pct={u.ArmorPenPct} 越界（0..1）");

                if (u.Static)
                {
                    if (u.MoveSpeed < 0.0 || u.MoveSpeed > 10.0)
                        errors.Add($"{tag}：move_speed={u.MoveSpeed} 越界（0..10 米/秒）");
                }
                else if (u.MoveSpeed <= 0.0 || u.MoveSpeed > 10.0)
                {
                    errors.Add($"{tag}：move_speed={u.MoveSpeed} 越界（0..10 米/秒；只有 static=true 允许 0）");
                }
                if (u.BodyRadius <= 0.0 || u.BodyRadius > 2.0)
                    errors.Add($"{tag}：body_radius={u.BodyRadius} 越界（0..2 米）");

                // 单兵身位闭环（小队编制已取消：没有任何槽位/阵型校验了）
                errors.AddRange(UnitBody.Validate(u));

                // 2026-11-24：阵位分类只认 projectile（无投射物 = 近战前排；有 = 远程后排）。
                // CAMP_REFORGE_07：数据标识保持 tower/melee/ranged/siege；Parse 把旧 tower 映射成 Guard。
                // 正式站位另由 FormationPlan.TierOf 按基础人口裁决，IsTower 不参与分类。
                if (!UnitTiers.IsValidDataIdentifier(u.FormationTierName))
                    errors.Add($"{tag}：formation_tier={u.FormationTierName} 非法（{UnitTiers.DataList()}）");
                else
                {
                    u.Tier = UnitTiers.Parse(u.FormationTierName);
                    if (u.Static && u.Tier != UnitTier.Guard)
                        errors.Add($"{tag}：static=true 的单位必须 formation_tier=tower（现在是 {u.FormationTierName}）");
                    if (!u.Static && u.Tier == UnitTier.Guard)
                        errors.Add($"{tag}：formation_tier=tower 的单位必须 static=true");
                    if (u.Tier == UnitTier.Melee && u.Projectile)
                        errors.Add($"{tag}：formation_tier=melee 不许有投射物（远程单位请写 ranged）");
                    if (u.Tier == UnitTier.Ranged && !u.Projectile)
                        errors.Add($"{tag}：formation_tier=ranged 必须是投射物单位");
                }
                if (u.Projectile && u.ProjectileSpeed <= 0.0)
                    errors.Add($"{tag}：远程投射物速度必须 > 0");

                // ---- BATON_E 四维标签：性质 / 战斗面 / 攻击面 / 魔法 ----
                if (u.Tags.Count == 0)
                    errors.Add($"{tag}：tags 为空（塔必须是 structure，其余至少 biological）");
                for (int i = 0; i < u.Tags.Count; i++)
                {
                    if (!UnitNatures.IsValid(u.Tags[i]))
                        errors.Add($"{tag}：tags[{i}]='{u.Tags[i]}' 非法（{UnitNatures.List()}）");
                }
                if (u.IsTower)
                {
                    if (!u.HasNature(UnitNatures.Structure))
                        errors.Add($"{tag}：防御塔必须带 structure（现在 tags=[{string.Join(",", u.Tags)}]）");
                    if (u.HasNature(UnitNatures.Ward))
                        errors.Add($"{tag}：防御塔不许带 ward（塔是工事，不是守卫）");
                }
                if (u.Planes.Count != 1)
                    errors.Add($"{tag}：combat_plane 必须恰好一个（现在是 {u.Planes.Count} 个）");
                for (int i = 0; i < u.Planes.Count; i++)
                {
                    if (!CombatPlanes.IsValid(u.Planes[i]))
                        errors.Add($"{tag}：combat_plane='{u.Planes[i]}' 非法（{CombatPlanes.List()}）");
                }
                if (u.AttackPlanes.Count == 0)
                    errors.Add($"{tag}：攻击面为空（近战 ground / 远程与塔 ground+air）");
                for (int i = 0; i < u.AttackPlanes.Count; i++)
                {
                    if (!CombatPlanes.IsValid(u.AttackPlanes[i]))
                        errors.Add($"{tag}：attack_plane_override[{i}]='{u.AttackPlanes[i]}' 非法（{CombatPlanes.List()}）");
                }
                if (u.MaxMana < 0 || u.MaxMana > 999)
                    errors.Add($"{tag}：max_mana={u.MaxMana} 越界（0..999）");

                // ---- BATON_E 六段技能原子 ----
                var skillIds = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < u.Skills.Count; i++)
                {
                    SkillAtom a = u.Skills[i];
                    if (!a.Validate(out string serr))
                    {
                        errors.Add($"{tag}：skills[{i}]（{a.Id}）{serr}");
                        continue;
                    }
                    if (!skillIds.Add(a.Id))
                        errors.Add($"{tag}：技能 id 重复（{a.Id}）");
                    if (a.ManaCost > 0 && !u.HasMana)
                        errors.Add($"{tag}：技能 {a.Id} 有 mana_cost 但单位没有魔法池（max_mana=0）");
                }

                // 2026-11-27：人口上限拦截已取消 —— 征召牌只吃 CP；pop_weight 只做战场计数与扣血权重。
                // 2026-12-06 BATON_12：唯一允许的被动是「掠夺」（击杀计数），其余一律报错。
                if (!UnitPassives.IsValid(u.PassiveTrait))
                    errors.Add($"{tag}：passive_trait={u.PassiveTrait} 未实现（只支持 plunder 或空）");
            }
            return errors;
        }

        public CombatAttacker MakeAttacker(UnitDef u, double starAttackMult = 1.0, double attackMult = 1.0,
            double critAdd = 0.0, double hitAdd = 0.0)
        {
            return new CombatAttacker
            {
                Damage = u.AttackDamage * (starAttackMult > 0.0 ? starAttackMult : 1.0),
                Cooldown = u.AttackCooldown,
                AttackType = u.AttackType,
                Hit = u.Hit + hitAdd,
                CritChance = u.Crit + critAdd,
                CritMultiplier = 0.0,
                ArmorPenFlat = u.ArmorPenFlat,
                ArmorPenPct = u.ArmorPenPct,
                AttackMult = attackMult,
            };
        }

        public CombatDefender MakeDefender(UnitDef u, double armorMult = 1.0, double damageTakenMult = 1.0)
        {
            return new CombatDefender
            {
                Armor = u.Armor,
                ArmorType = u.ArmorType,
                Dodge = u.Dodge,
                ArmorMult = armorMult,
                DamageTakenMult = damageTakenMult,
            };
        }

        /// <summary>卡面期望 DPS（同星级、无策略加成）。</summary>
        public double ExpectedDps(string attackerId, string defenderId, CombatRules rules, double starAttackMult = 1.0)
        {
            UnitDef a = Get(attackerId);
            UnitDef d = Get(defenderId);
            if (a == null || d == null || rules == null) return 0.0;
            var atk = MakeAttacker(a, starAttackMult);
            var def = MakeDefender(d);
            return CombatCalculator.ExpectedDps(atk, def, rules);
        }

        public double ExpectedDpsVsArmor(string attackerId, double armor, int armorType, CombatRules rules,
            double starAttackMult = 1.0)
        {
            UnitDef a = Get(attackerId);
            if (a == null || rules == null) return 0.0;
            var atk = MakeAttacker(a, starAttackMult);
            var def = new CombatDefender
            {
                Armor = armor,
                ArmorType = armorType,
                Dodge = 0.0,
                ArmorMult = 1.0,
                DamageTakenMult = 1.0,
            };
            return CombatCalculator.ExpectedDps(atk, def, rules);
        }

        public static UnitCatalog FromDict(IDictionary<string, object> d, CombatRules rules, List<string> notes)
        {
            var cat = new UnitCatalog();
            if (d == null)
            {
                notes.Add("units 配置为空");
                return cat;
            }

            var factions = JVal.Dict(d, "factions");
            if (factions == null)
            {
                notes.Add("缺少 factions");
            }
            else
            {
                foreach (var kv in factions)
                {
                    var fd = JVal.AsDict(kv.Value);
                    if (fd == null)
                    {
                        notes.Add($"factions.{kv.Key} 不是对象");
                        continue;
                    }
                    cat._factions[kv.Key] = new FactionDef
                    {
                        Id = kv.Key,
                        DisplayName = JVal.Str(fd, "display_name", kv.Key),
                        UsePlaceholderMesh = JVal.Bool(fd, "use_placeholder_mesh", false),
                        Note = JVal.Str(fd, "note", ""),
                    };
                }
            }

            var units = JVal.List(d, "units");
            if (units == null)
            {
                notes.Add("缺少 units 数组");
                return cat;
            }

            foreach (var item in units)
            {
                var ud = JVal.AsDict(item);
                if (ud == null)
                {
                    notes.Add("units 里有非对象项");
                    continue;
                }
                var u = new UnitDef
                {
                    Id = JVal.Str(ud, "id", ""),
                    DisplayName = JVal.Str(ud, "display_name", ""),
                    Faction = JVal.Str(ud, "faction", ""),
                    Enabled = JVal.Bool(ud, "enabled", true),
                    Hp = JVal.Double(ud, "hp", 0.0),
                    AttackDamage = JVal.Double(ud, "attack_damage", 0.0),
                    AttackCooldown = JVal.Double(ud, "attack_cooldown", 1.0),
                    AttackRange = JVal.Double(ud, "attack_range", 0.0),
                    Armor = JVal.Double(ud, "armor", 0.0),
                    Hit = JVal.Double(ud, "hit", rules != null ? rules.HitBase : CombatRules.SpecHitBase),
                    Dodge = JVal.Double(ud, "dodge", 0.0),
                    Crit = JVal.Double(ud, "crit", 0.0),
                    ArmorPenFlat = JVal.Double(ud, "armor_pen_flat", 0.0),
                    ArmorPenPct = JVal.Double(ud, "armor_pen_pct", 0.0),
                    MoveSpeed = JVal.Double(ud, "move_speed", 0.0),
                    BodyRadius = JVal.Double(ud, "body_radius", 0.45),
                    FootprintRadius = JVal.Double(ud, "footprint_radius", 0.0),
                    Projectile = JVal.Bool(ud, "projectile", false),
                    ProjectileSpeed = JVal.Double(ud, "projectile_speed", 0.0),
                    PassiveTrait = JVal.Str(ud, "passive_trait", ""),
                    Static = JVal.Bool(ud, "static", false),
                    IsTower = JVal.Bool(ud, "is_tower", false),
                    FormationTierName = JVal.Str(ud, "formation_tier", UnitTiers.Melee),
                    Note = JVal.Str(ud, "note", ""),
                };
                double[] popWeight = JVal.DoubleArray(ud, "pop_weight", 3);
                if (popWeight != null) u.PopWeight = popWeight;
                var splitDef = JVal.Dict(ud, "split");
                if (splitDef != null)
                {
                    u.SplitUnitId = JVal.Str(splitDef, "unit_id", "");
                    u.SplitCount = Math.Max(JVal.Int(splitDef, "count", 0), 0);
                }

                if (UnitTiers.IsValid(u.FormationTierName)) u.Tier = UnitTiers.Parse(u.FormationTierName);

                string attackName = JVal.Str(ud, "attack_type", "");
                u.AttackType = CombatTypes.TryParseAttack(attackName, out int at) ? at : -1;

                string armorName = JVal.Str(ud, "armor_type", "");
                u.ArmorType = CombatTypes.TryParseArmor(armorName, out int ar) ? ar : -1;

                FactionDef faction = cat.GetFaction(u.Faction);
                u.UsePlaceholderMesh = JVal.Bool(ud, "use_placeholder_mesh",
                    faction != null && faction.UsePlaceholderMesh);

                // ---- BATON_E 四维标签：性质 / 战斗面 / 攻击面 / 魔法 ----
                string[] tags = JVal.StringArray(ud, "tags");
                if (tags != null)
                {
                    for (int i = 0; i < tags.Length; i++)
                    {
                        string t = (tags[i] ?? "").Trim();
                        if (t.Length > 0) u.Tags.Add(t);
                    }
                }
                if (u.Tags.Count == 0)
                {
                    // 派生：塔是 structure（绝不能是空、也不能是 ward），其余是 biological。
                    u.Tags.Add(u.IsTower ? UnitNatures.Structure : UnitNatures.Biological);
                }

                string plane = JVal.Str(ud, "combat_plane", CombatPlanes.Ground);
                if (string.IsNullOrWhiteSpace(plane)) plane = CombatPlanes.Ground;
                u.Planes.Add(plane.Trim());

                string[] overridePlanes = JVal.StringArray(ud, "attack_plane_override");
                if (overridePlanes != null && overridePlanes.Length > 0)
                {
                    for (int i = 0; i < overridePlanes.Length; i++)
                    {
                        string p = (overridePlanes[i] ?? "").Trim();
                        if (p.Length > 0) u.AttackPlanes.Add(p);
                    }
                }
                if (u.AttackPlanes.Count == 0) UnitDef.FillDefaultAttackPlanes(u);

                u.MaxMana = JVal.Int(ud, "max_mana", 0);

                var skills = JVal.List(ud, "skills");
                if (skills != null)
                {
                    foreach (object so in skills)
                    {
                        var sd = JVal.AsDict(so);
                        if (sd == null) continue;
                        SkillAtom atom = SkillAtomParser.Parse(sd);
                        if (atom != null) u.Skills.Add(atom);
                    }
                }

                cat._units[u.Id] = u;
                cat._all.Add(u);
            }

            // 规则对象只用来提供 hit_base 这类全局默认值；克制表仍是 CombatRules 唯一一份。
            _ = rules;
            return cat;
        }

        private static bool IsAscii(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] > 127) return false;
            }
            return true;
        }
    }
}
