using System;
using System.Collections.Generic;
using Vec2 = System.Numerics.Vector2;

namespace WarIsland.Model
{
    /// <summary>
    /// 阵型层级（2026-12-03 BATON_03A）：**严格 4 层，由前到后**。
    ///   · Melee  —— 近战：顶在最前；
    ///   · Ranged —— 远程：站在近战之后；
    ///   · Tower  —— 防御塔：站在远程之后（`static=true`，不动）；
    ///   · Siege  —— 攻城/战略单位：最后一层（当前没有兵种使用，数学与校验已接通）。
    /// 数值 = 前后顺序（1..4），比较大小就是比较"谁更靠后"。
    /// </summary>
    public enum UnitTier
    {
        Melee = 1,
        Ranged = 2,
        Tower = 3,
        Siege = 4,
    }

    /// <summary>
    /// `formation_tier` 字符串 ↔ <see cref="UnitTier"/> 的唯一映射（别处不许再写 switch）。
    /// 唯一真源是 `units.json` 的同名字段；卡面不再用 attack/defense 区分兵与塔。
    /// </summary>
    public static class UnitTiers
    {
        public const string Melee = "melee";
        public const string Ranged = "ranged";
        public const string Tower = "tower";
        public const string Siege = "siege";

        /// <summary>由前到后的唯一顺序（校验/自检/文档都读这一份）。</summary>
        public static readonly string[] FrontToBack = { Melee, Ranged, Tower, Siege };

        public static bool IsValid(string v)
        {
            for (int i = 0; i < FrontToBack.Length; i++)
                if (string.Equals(FrontToBack[i], v, StringComparison.Ordinal)) return true;
            return false;
        }

        public static UnitTier Parse(string v)
        {
            switch ((v ?? "").Trim())
            {
                case Ranged: return UnitTier.Ranged;
                case Tower: return UnitTier.Tower;
                case Siege: return UnitTier.Siege;
                default: return UnitTier.Melee;
            }
        }

        public static string NameOf(UnitTier tier)
        {
            switch (tier)
            {
                case UnitTier.Ranged: return Ranged;
                case UnitTier.Tower: return Tower;
                case UnitTier.Siege: return Siege;
                default: return Melee;
            }
        }

        /// <summary>0..3（= 前后名次）。</summary>
        public static int IndexOf(UnitTier tier) => Math.Clamp((int)tier - 1, 0, 3);

        public static string List() => string.Join("/", FrontToBack);
    }

    /// <summary>
    /// 自动布阵 —— 纯数学、确定性、全游戏数值（1 = 1.5 cm）。
    ///
    /// 口径（2026-12-03 BATON_03A 取代 2026-11-24 的两排口径）：
    ///   · **4 层纵深，严格 melee → ranged → tower → siege**：每一层占整数个 rank，
    ///     哪怕该层没人也占 1 个 rank，所以后一层永远在前一层之后（不会因为空层塌在一起）；
    ///   · 近战→远程之间保留 `line_gap`（两排之间的视觉/射界缝），之后每层只按 rank 递进；
    ///   · **同一层内严格按激活顺序从上到下排**（第 1 张打出的牌占最上面的位置，第 2 张往下），
    ///     不再从中轴向外对称铺开；超过一排宽度（files）才在同一层内折到第二排；
    ///   · 每一排横向居中（整排的 Z 质心仍在 0），所以"从上到下"填满时整体依然居中；
    ///   · 敌方用**完全相同的 4 层纵深**，只是 dirX 相反（mirrored facing），横向同样从上到下。
    ///
    /// 这里不读任何 Godot API；Screens 只用 R1 把结果换成米。
    /// </summary>
    public static class FormationPlan
    {
        public const double FilePitchDefault = 96.0;   // 1.44 m
        public const double RankPitchDefault = 144.0;  // 2.16 m
        public const double LineGapDefault = 240.0;    // 3.60 m
        /// <summary>
        /// 防御塔专属横向间距（2026-12-04 BATON_1）：**三位数游戏数值**，经 R1=0.015 换米。
        /// 156 = 2.34 m：塔占地半径 34（0.51 m）时，两座塔底座边缘之间留 ≈1.32 m 呼吸缝，
        /// 绝不互相穿模。塔比兵宽得多，不能沿用 96 的步兵间距。
        /// </summary>
        public const double TowerFilePitchDefault = 156.0;
        /// <summary>塔单排最多几座：超了折到本层第二排（沿纵深展开），保持激活顺序从上到下。</summary>
        public const int TowerFilesDefault = 5;
        public const int MaxFilesDefault = 24;
        public const int TileFilesDefault = 4;
        /// <summary>2026-12-08 BATON_B：普通单位（近战/远程/攻城）单排硬上限。</summary>
        public const int MaxPerRowUnitDefault = 10;
        /// <summary>2026-12-08 BATON_B：防御塔单排硬上限（塔更宽，单独一档）。</summary>
        public const int MaxPerRowTowerDefault = 5;

        /// <summary>阵位层级：唯一判据是 units.json 的 `formation_tier`（不在代码里看射程/投射物）。</summary>
        public static UnitTier TierOf(UnitDef def)
        {
            return def != null ? def.Tier : UnitTier.Melee;
        }

        /// <summary>n 个人按每排 files 个排，需要几排（0 人 = 0 排）。</summary>
        public static int Ranks(int count, int files)
        {
            if (count <= 0) return 0;
            int f = Math.Max(files, 1);
            return (count + f - 1) / f;
        }

        /// <summary>
        /// 棋盘格内的出生位（相对格中心，游戏数值）。
        /// 从格子右下象限起步（+60,+60），排向 +X 延伸，4 列 × N 排；
        /// 左上建筑占地（x&lt;-0.3 且 z&lt;-0.3 格宽）在构造上不会被踩到。
        /// </summary>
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

        /// <summary>
        /// 按战场宽度算每排人数（至少 2；maxFiles 是数据兜底上限）。
        /// width/edge 都是游戏数值。
        /// </summary>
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
        /// 一次性规划，之后每次取位都是 O(1)，不会因为遍历顺序变化而漂。
        /// </summary>
        public sealed class FormationLayout
        {
            public int Files = 2;
            public double FilePitch = FilePitchDefault;
            public double RankPitch = RankPitchDefault;
            public double LineGap = LineGapDefault;
            /// <summary>塔层的横向间距（≥ FilePitch；数据来自 battle.json 的 formation.tower_file_pitch）。</summary>
            public double TowerFilePitch = TowerFilePitchDefault;
            /// <summary>塔层单排上限（超了折第二排）。</summary>
            public int TowerFilesMax = TowerFilesDefault;
            /// <summary>2026-12-08 BATON_B：普通单位单排上限（近战/远程/攻城共用）。</summary>
            public int MaxPerRowUnit = MaxPerRowUnitDefault;
            /// <summary>2026-12-08 BATON_B：防御塔单排上限。</summary>
            public int MaxPerRowTower = MaxPerRowTowerDefault;
            /// <summary>每层实际每排人数（下标 = <see cref="UnitTiers.IndexOf"/>；塔层被 TowerFilesMax 夹过）。</summary>
            public readonly int[] TierFiles = new int[4];
            /// <summary>每层人数（下标 = <see cref="UnitTiers.IndexOf"/>）。</summary>
            public readonly int[] TierCounts = new int[4];
            /// <summary>每层排数（0 = 该层没人；布阵时按 max(ranks,1) 占位）。</summary>
            public readonly int[] TierRanks = new int[4];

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
                // 塔间距不许比普通排间距更窄（否则数据填错时会把塔挤回穿模）。
                layout.TowerFilePitch = towerFilePitch >= layout.FilePitch ? towerFilePitch : layout.FilePitch;
                // BATON_B：单排硬上限 = min(战场宽度算出的 files, 数据上限, 塔专属上限)。
                layout.MaxPerRowUnit = Math.Clamp(maxPerRowUnit, 1, layout.Files);
                layout.MaxPerRowTower = Math.Clamp(maxPerRowTower, 1, layout.Files);
                layout.TowerFilesMax = Math.Clamp(Math.Min(towerFilesMax, layout.MaxPerRowTower), 1, layout.Files);
                for (int i = 0; i < 4; i++)
                {
                    int n = countsPerTier != null && i < countsPerTier.Length ? Math.Max(countsPerTier[i], 0) : 0;
                    // 下标 2 = UnitTier.Tower（melee=1 / ranged=2 / tower=3 / siege=4）。
                    int perRow = i == UnitTiers.IndexOf(UnitTier.Tower)
                        ? layout.TowerFilesMax
                        : layout.MaxPerRowUnit;
                    layout.TierFiles[i] = perRow;
                    layout.TierCounts[i] = n;
                    layout.TierRanks[i] = Ranks(n, perRow);
                }
                return layout;
            }

            /// <summary>
            /// 这一层离部署线有多深（游戏数值，恒 ≥ 0）。
            /// 每层至少占 1 个 rank；只有"近战 → 远程"之间额外加 `line_gap`。
            /// </summary>
            public double DepthOf(UnitTier tier)
            {
                int ti = UnitTiers.IndexOf(tier);
                double depth = 0.0;
                for (int t = 0; t < ti; t++)
                {
                    // 2026-12-08 BATON_B：塔层折排用的是塔专属间距（≥ TowerFilePitch），
                    // 计算"下一层从哪开始"时也必须按同一间距累计，否则第二排塔会顶进下一层。
                    double pitch = t == UnitTiers.IndexOf(UnitTier.Tower)
                        ? Math.Max(RankPitch, TowerFilePitch)
                        : RankPitch;
                    depth += Math.Max(TierRanks[t], 1) * pitch;
                    if (t == 0) depth += LineGap;
                }
                return depth;
            }

        /// <summary>
        /// 层内某一排的纵深偏移（第 0 排在该层最前）。
        ///
        /// 2026-12-05 BATON_4：**塔层折行时用塔专属间距**（≥ 横向 TowerFilePitch）。
        /// 塔底座放大到 ≈1.93 m 后，按普通 2.16 m 的 rank_pitch 折第二排会让"前排塔 + 后排塔"
        /// 的斜向中心距缩到 144（2.16 m）→ 底座外缘只剩 12（0.18 m），等于穿模。
        /// 塔层改成方形格（纵横都 ≥ TowerFilePitch）后，任意两塔中心距恒 ≥ 3.0 m。
        /// </summary>
        public double RankOffsetOf(UnitTier tier, int indexInTier)
        {
            int ti = UnitTiers.IndexOf(tier);
            int perRow = Math.Max(TierFiles[ti], 1);
            int rank = Math.Max(indexInTier, 0) / perRow;
            double pitch = tier == UnitTier.Tower ? Math.Max(RankPitch, TowerFilePitch) : RankPitch;
            return rank * pitch;
        }

            /// <summary>
            /// 层内横向坐标：**第 0 个在最上（Z 最小）**，同排居中，超宽在同一层内折行。
            /// 塔层用 <see cref="TowerFilePitch"/>（更宽）且单排上限更小 —— 保证底座之间有缝、不穿模。
            /// </summary>
            public double LateralOf(UnitTier tier, int indexInTier)
            {
                int ti = UnitTiers.IndexOf(tier);
                int count = TierCounts[ti];
                int idx = Math.Max(indexInTier, 0);
                int perRow = Math.Max(TierFiles[ti], 1);
                int rank = idx / perRow;
                int k = idx % perRow;
                int rowCount = Math.Min(perRow, Math.Max(count - rank * perRow, 1));
                double pitch = tier == UnitTier.Tower ? TowerFilePitch : FilePitch;
                return (k - (rowCount - 1) * 0.5) * pitch;
            }

            /// <summary>
            /// 战场阵位（lane 坐标 / 游戏数值）。
            /// <paramref name="frontX"/> / <paramref name="frontZ"/> 是己方部署线中点；
            /// <paramref name="dirX"/> = 排向自家延伸的方向：玩家 -1，敌方 +1。
            /// </summary>
            public Vec2 Slot(double frontX, double frontZ, int dirX, UnitTier tier, int indexInTier)
            {
                double depth = DepthOf(tier) + RankOffsetOf(tier, indexInTier);
                double lateral = LateralOf(tier, indexInTier);
                return new Vec2((float)(frontX + dirX * depth), (float)(frontZ + lateral));
            }

            public string Describe()
            {
                return $"files={Files} unit_row={MaxPerRowUnit} tower_row={TowerFilesMax} tower_pitch={TowerFilePitch:0} " +
                       $"ranks=[{TierRanks[0]},{TierRanks[1]},{TierRanks[2]},{TierRanks[3]}] " +
                       $"counts=[{TierCounts[0]},{TierCounts[1]},{TierCounts[2]},{TierCounts[3]}] " +
                       $"depth=[{DepthOf(UnitTier.Melee):0},{DepthOf(UnitTier.Ranged):0}," +
                       $"{DepthOf(UnitTier.Tower):0},{DepthOf(UnitTier.Siege):0}]";
            }
        }

        /// <summary>
        /// 便捷建表：把"每条产出（兵种 + 人数）"按 formation_tier 求和。
        /// 调用方只需要给出有序的 (unit, count) 列表 —— 顺序就是激活顺序。
        /// </summary>
        public static FormationLayout PlanFor(List<UnitDef> unitOrder, List<int> counts, int files,
            double filePitch = FilePitchDefault, double rankPitch = RankPitchDefault,
            double lineGap = LineGapDefault, double towerFilePitch = TowerFilePitchDefault,
            int towerFilesMax = TowerFilesDefault,
            int maxPerRowUnit = MaxPerRowUnitDefault, int maxPerRowTower = MaxPerRowTowerDefault)
        {
            var perTier = new int[4];
            int n = unitOrder != null ? unitOrder.Count : 0;
            for (int i = 0; i < n; i++)
            {
                UnitDef def = unitOrder[i];
                if (def == null) continue;
                int count = counts != null && i < counts.Count ? Math.Max(counts[i], 1) : 1;
                perTier[UnitTiers.IndexOf(def.Tier)] += count;
            }
            return FormationLayout.Plan(perTier, files, filePitch, rankPitch, lineGap,
                towerFilePitch, towerFilesMax, maxPerRowUnit, maxPerRowTower);
        }
    }
}
