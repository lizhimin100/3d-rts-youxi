using System;
using System.Collections.Generic;
using Vec2 = System.Numerics.Vector2;

namespace WarIsland.Model
{
    /// <summary>
    /// 阵型层级（CAMP_REFORGE_07，2026-12-20 起）：**由敌线到我方**依次为
    /// Guard（固守）→ Melee（近战进攻）→ Ranged（远程进攻）→ Siege（攻城/战略进攻）。
    ///
    /// 枚举值只表达层身份，**不是数组下标或持久化格式**；JSON 的旧标识
    /// `tower` 继续保留并由 <see cref="UnitTiers.Parse"/> 映射到 Guard。
    /// </summary>
    public enum UnitTier
    {
        Guard = 1,
        Melee = 2,
        Ranged = 3,
        Siege = 4,
    }

    /// <summary>
    /// 战斗单位大类（CAMP_REFORGE_07 唯一分类口径）：
    ///   · 进攻单位 = 正式基础人口 > 0；
    ///   · 固守单位 = 正式基础人口 = 0。
    /// 它只回答"站位大类"，不吞并 IsTower / Static / MoveSpeed / Projectile / 结算权重。
    /// </summary>
    public enum UnitCategory
    {
        Offense = 0,
        Guard = 1,
    }

    public static class UnitCategories
    {
        public static bool IsGuard(UnitDef def) => def != null && def.BasePopulation <= 1e-9;

        public static bool IsOffense(UnitDef def) => def != null && !IsGuard(def);

        public static UnitCategory Of(UnitDef def) => IsGuard(def) ? UnitCategory.Guard : UnitCategory.Offense;

        public static string NameOf(UnitCategory category) =>
            category == UnitCategory.Guard ? "guard" : "offense";

        public static string Describe(UnitDef def) =>
            def == null ? "unknown" : NameOf(Of(def));
    }

    /// <summary>
    /// `formation_tier` 旧数据标识 ↔ <see cref="UnitTier"/> 的唯一映射（别处不许再写 switch）。
    /// JSON 标识继续保留 tower / melee / ranged / siege；其中 tower 是固守前的历史字段名，
    /// 实际阵型层由 <see cref="FormationPlan.TierOf"/> 按基础人口统一裁决。
    /// </summary>
    public static class UnitTiers
    {
        public const int Count = 4;
        public const string Guard = "guard";
        public const string Melee = "melee";
        public const string Ranged = "ranged";
        public const string Siege = "siege";
        /// <summary>旧 JSON / 工作台标识；仅作为 Guard 层的数据兼容别名，不代表所有固守都必须是 IsTower。</summary>
        public const string Tower = "tower";

        /// <summary>当前正式前后顺序（校验/自检/文档都读这一份）。</summary>
        public static readonly string[] FrontToBack = { Guard, Melee, Ranged, Siege };

        /// <summary>允许出现在 units.json / 工作台中的原始字段值；保留旧 tower 标识，不强迫迁移。</summary>
        public static readonly string[] DataIdentifiers = { Tower, Melee, Ranged, Siege };

        public static bool IsValidDataIdentifier(string v)
        {
            for (int i = 0; i < DataIdentifiers.Length; i++)
                if (string.Equals(DataIdentifiers[i], v, StringComparison.Ordinal)) return true;
            return false;
        }

        public static bool IsValid(string v)
        {
            string s = (v ?? "").Trim();
            return s == Guard || IsValidDataIdentifier(s);
        }

        public static UnitTier Parse(string v)
        {
            switch ((v ?? "").Trim())
            {
                case Guard:
                case Tower: return UnitTier.Guard;
                case Ranged: return UnitTier.Ranged;
                case Siege: return UnitTier.Siege;
                default: return UnitTier.Melee;
            }
        }

        public static string NameOf(UnitTier tier)
        {
            switch (tier)
            {
                case UnitTier.Guard: return Guard;
                case UnitTier.Ranged: return Ranged;
                case UnitTier.Siege: return Siege;
                default: return Melee;
            }
        }

        /// <summary>写回 JSON 时沿用的数据标识：固守层继续写旧 tower，避免无谓 schema 迁移。</summary>
        public static string DataIdOf(UnitTier tier) =>
            tier == UnitTier.Guard ? Tower : NameOf(tier);

        /// <summary>0..3（= 当前 FrontToBack 名次）；显式映射，不依赖枚举整数值。</summary>
        public static int IndexOf(UnitTier tier)
        {
            switch (tier)
            {
                case UnitTier.Guard: return 0;
                case UnitTier.Melee: return 1;
                case UnitTier.Ranged: return 2;
                case UnitTier.Siege: return 3;
                default: return 1;
            }
        }

        public static UnitTier At(int index)
        {
            switch (index)
            {
                case 0: return UnitTier.Guard;
                case 2: return UnitTier.Ranged;
                case 3: return UnitTier.Siege;
                default: return UnitTier.Melee;
            }
        }

        public static string List() => string.Join("/", FrontToBack);
        public static string DataList() => string.Join("/", DataIdentifiers);
    }

    /// <summary>
    /// 自动布阵 —— 纯数学、确定性、全游戏数值（1 = 1.5 cm）。
    ///
    /// CAMP_REFORGE_07 口径：
    ///   · 正式前后顺序固定为 Guard → Melee → Ranged → Siege；
    ///   · 固守层用塔专属方形排距，固守后排（第二排起）才继续向自家纵深延伸；
    ///   · 无固守单位时，空固守层占 0 排，绝不把全体进攻单位向后平移；
    ///   · 进攻单位沿用既有内部关系：近战→远程保留 line_gap，远程→攻城按 rank_pitch；
    ///   · 同层内严格按激活/生成顺序填排，超过单排上限向自家后方折排；
    ///   · 敌我共用同一份计算，只用 dirX 镜像。
    /// 这里不读任何 Godot API；Screens 只用 R1 把结果换成米。
    /// </summary>
    public static class FormationPlan
    {
        public const double FilePitchDefault = 96.0;
        public const double RankPitchDefault = 144.0;
        public const double LineGapDefault = 240.0;
        public const double TowerFilePitchDefault = 156.0;
        public const int TowerFilesDefault = 5;
        public const int MaxFilesDefault = 24;
        public const int TileFilesDefault = 4;
        public const int MaxPerRowUnitDefault = 10;
        public const int MaxPerRowTowerDefault = 5;

        /// <summary>
        /// 阵位层级唯一判据：基础人口为 0 → 固守层；其余沿用它自己的进攻阵型字段。
        /// 不读取 IsTower，不按 ID / 名称 / 模型路径判断。
        /// </summary>
        public static UnitTier TierOf(UnitDef def)
        {
            if (def == null) return UnitTier.Melee;
            if (UnitCategories.IsGuard(def)) return UnitTier.Guard;
            return def.Tier;
        }

        public static int Ranks(int count, int files)
        {
            if (count <= 0) return 0;
            int f = Math.Max(files, 1);
            return (count + f - 1) / f;
        }

        /// <summary>棋盘格内的出生位（规划表现用，相对格中心，游戏数值）。</summary>
        public static Vec2 TileSlot(int slot, int files = TileFilesDefault,
            double filePitch = FilePitchDefault, double rankPitch = RankPitchDefault)
        {
            int f = Math.Max(files, 1);
            int rank = slot / f;
            int k = slot % f;
            int pair = k / 2;
            double sign = (k % 2 == 0) ? 1.0 : -1.0;
            double lateral = (pair + 0.5) * filePitch * sign;
            double x = 60.0 + rank * rankPitch;
            double z = 60.0 + lateral;
            return new Vec2((float)x, (float)z);
        }

        public static int FilesForWidth(double widthUnits, double edgeUnits, double filePitch, int maxFiles)
        {
            double half = widthUnits * 0.5 - edgeUnits;
            if (half <= filePitch) return 2;
            int pairs = (int)Math.Floor(half / filePitch);
            if (pairs < 1) pairs = 1;
            int files = pairs * 2;
            int cap = Math.Max(maxFiles, 2);
            return Math.Min(files, cap);
        }

        /// <summary>
        /// 一方的 4 层阵位表：先把每层人数/排数算好，再按"层 + 层内序号"取坐标。
        /// 数组只通过 <see cref="UnitTiers.IndexOf"/> 访问；旧枚举数值不承担下标语义。
        /// </summary>
        public sealed class FormationLayout
        {
            public int Files = 2;
            public double FilePitch = FilePitchDefault;
            public double RankPitch = RankPitchDefault;
            public double LineGap = LineGapDefault;
            public double TowerFilePitch = TowerFilePitchDefault;
            public int TowerFilesMax = TowerFilesDefault;
            public int MaxPerRowUnit = MaxPerRowUnitDefault;
            public int MaxPerRowTower = MaxPerRowTowerDefault;
            public readonly int[] TierFiles = new int[UnitTiers.Count];
            public readonly int[] TierCounts = new int[UnitTiers.Count];
            public readonly int[] TierRanks = new int[UnitTiers.Count];

            public static FormationLayout Plan(
                int[] countsPerTier,
                int files,
                double filePitch = FilePitchDefault,
                double rankPitch = RankPitchDefault,
                double lineGap = LineGapDefault,
                double towerFilePitch = TowerFilePitchDefault,
                int towerFilesMax = TowerFilesDefault,
                int maxPerRowUnit = MaxPerRowUnitDefault,
                int maxPerRowTower = MaxPerRowTowerDefault)
            {
                var layout = new FormationLayout
                {
                    Files = Math.Max(files, 1),
                    FilePitch = filePitch > 0.0 ? filePitch : FilePitchDefault,
                    RankPitch = rankPitch > 0.0 ? rankPitch : RankPitchDefault,
                    LineGap = lineGap >= 0.0 ? lineGap : LineGapDefault,
                };
                layout.TowerFilePitch = towerFilePitch >= layout.FilePitch ? towerFilePitch : layout.FilePitch;
                layout.MaxPerRowUnit = Math.Clamp(maxPerRowUnit, 1, layout.Files);
                layout.MaxPerRowTower = Math.Clamp(maxPerRowTower, 1, layout.Files);
                layout.TowerFilesMax = Math.Clamp(Math.Min(towerFilesMax, layout.MaxPerRowTower), 1, layout.Files);
                for (int i = 0; i < UnitTiers.Count; i++)
                {
                    int n = countsPerTier != null && i < countsPerTier.Length ? Math.Max(countsPerTier[i], 0) : 0;
                    UnitTier tier = UnitTiers.At(i);
                    int perRow = tier == UnitTier.Guard ? layout.TowerFilesMax : layout.MaxPerRowUnit;
                    layout.TierFiles[i] = perRow;
                    layout.TierCounts[i] = n;
                    layout.TierRanks[i] = Ranks(n, perRow);
                }
                return layout;
            }

            /// <summary>某一层自身折排时使用的纵深间距；只有固守层使用塔专属方形排距。</summary>
            public double PitchOf(UnitTier tier) =>
                tier == UnitTier.Guard ? Math.Max(RankPitch, TowerFilePitch) : RankPitch;

            /// <summary>
            /// 该层为后续层贡献的排数：固守层为空时贡献 0（不得后移进攻单位）；
            /// 其他进攻层保留旧版"空层至少占 1 排"的兼容约定。
            /// </summary>
            public int ReservedRanksOf(UnitTier tier)
            {
                int ranks = TierRanks[UnitTiers.IndexOf(tier)];
                return tier == UnitTier.Guard ? ranks : Math.Max(ranks, 1);
            }

            /// <summary>
            /// 这一层离部署线有多深（游戏数值，恒 ≥ 0）。
            /// line_gap 始终绑定 Melee → Ranged 的正式语义，不随枚举/数组下标移动。
            /// </summary>
            public double DepthOf(UnitTier tier)
            {
                int target = UnitTiers.IndexOf(tier);
                double depth = 0.0;
                for (int i = 0; i < target; i++)
                {
                    UnitTier prev = UnitTiers.At(i);
                    depth += ReservedRanksOf(prev) * PitchOf(prev);
                    if (prev == UnitTier.Melee) depth += LineGap;
                }
                return depth;
            }

            public double RankOffsetOf(UnitTier tier, int indexInTier)
            {
                int ti = UnitTiers.IndexOf(tier);
                int perRow = Math.Max(TierFiles[ti], 1);
                int rank = Math.Max(indexInTier, 0) / perRow;
                return rank * PitchOf(tier);
            }

            public double LateralOf(UnitTier tier, int indexInTier)
            {
                int ti = UnitTiers.IndexOf(tier);
                int count = TierCounts[ti];
                int idx = Math.Max(indexInTier, 0);
                int perRow = Math.Max(TierFiles[ti], 1);
                int rank = idx / perRow;
                int k = idx % perRow;
                int rowCount = Math.Min(perRow, Math.Max(count - rank * perRow, 1));
                double pitch = tier == UnitTier.Guard ? TowerFilePitch : FilePitch;
                return (k - (rowCount - 1) * 0.5) * pitch;
            }

            public Vec2 Slot(double frontX, double frontZ, int dirX, UnitTier tier, int indexInTier)
            {
                double depth = DepthOf(tier) + RankOffsetOf(tier, indexInTier);
                double lateral = LateralOf(tier, indexInTier);
                return new Vec2((float)(frontX + dirX * depth), (float)(frontZ + lateral));
            }

            public string Describe()
            {
                return $"files={Files} unit_row={MaxPerRowUnit} guard_row={TowerFilesMax} guard_pitch={TowerFilePitch:0} " +
                       $"ranks=[{TierRanks[0]},{TierRanks[1]},{TierRanks[2]},{TierRanks[3]}] " +
                       $"counts=[{TierCounts[0]},{TierCounts[1]},{TierCounts[2]},{TierCounts[3]}] " +
                       $"depth=[{DepthOf(UnitTier.Guard):0},{DepthOf(UnitTier.Melee):0}," +
                       $"{DepthOf(UnitTier.Ranged):0},{DepthOf(UnitTier.Siege):0}]";
            }
        }

        /// <summary>
        /// 便捷建表：把"每条产出（兵种 + 人数）"按唯一分类/层级入口求和。
        /// 调用方只需要给出有序的 (unit, count) 列表 —— 顺序就是激活顺序。
        /// </summary>
        public static FormationLayout PlanFor(List<UnitDef> unitOrder, List<int> counts, int files,
            double filePitch = FilePitchDefault, double rankPitch = RankPitchDefault,
            double lineGap = LineGapDefault, double towerFilePitch = TowerFilePitchDefault,
            int towerFilesMax = TowerFilesDefault,
            int maxPerRowUnit = MaxPerRowUnitDefault, int maxPerRowTower = MaxPerRowTowerDefault)
        {
            var perTier = new int[UnitTiers.Count];
            int n = unitOrder != null ? unitOrder.Count : 0;
            for (int i = 0; i < n; i++)
            {
                UnitDef def = unitOrder[i];
                if (def == null) continue;
                int count = counts != null && i < counts.Count ? Math.Max(counts[i], 1) : 1;
                perTier[UnitTiers.IndexOf(TierOf(def))] += count;
            }
            return FormationLayout.Plan(perTier, files, filePitch, rankPitch, lineGap,
                towerFilePitch, towerFilesMax, maxPerRowUnit, maxPerRowTower);
        }
    }
}
