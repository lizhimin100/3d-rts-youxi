using System;
using System.Collections.Generic;
using Vec2 = System.Numerics.Vector2;

namespace WarIsland.Model
{
    /// <summary>
    /// 战术格内的**安全阵列区**与自适应紧凑方阵（规划期陈列的唯一排布实现）。
    ///
    /// 为什么需要它：一张征召牌可能在一格里叠出十几个人。老做法是"从格子右下角往
    /// 后排队"（FormationPlan.TileSlot），人数一多就冲出格子、还会穿进左上的建筑底座。
    ///
    /// 冻结口径（2026-11-27）：
    ///   · 单格四边留 ≥ `paddingRatio`（默认 10%）安全内边距，单位永远不探出格子；
    ///   · 左上角是建筑底座（`footprint` 38%~44%，中心按 anchor_u/v 偏移），阵列区**整块避开**它；
    ///   · 人数 K 动态算行列（1~4 人 2×2、5~9 人 3×3、10~16 人 4×4 …），全员真实落位；
    ///   · 只输出**格子本地米坐标**（X 向右、Z 向下 = 世界 +Z），世界换算由调用方做。
    ///
    /// 这里不读 Godot、不读配置对象：参数全部显式传入，方便自检反着验。
    /// </summary>
    public static class TileFormation
    {
        /// <summary>安全内边距（占格边长的比例）。规格下限 10%。</summary>
        public const double DefaultPadding = 0.10;
        /// <summary>阵列区与建筑底座之间再留的缝（占格边长的比例）。</summary>
        public const double BuildingGap = 0.03;
        /// <summary>单位中心之间允许的最小间距（米）—— 再挤就换更多行列。</summary>
        public const double MinPitch = 0.34;

        /// <summary>规划期微缩沙盘的展示比例：少人时 0.62，挤到 16 人时压到 0.38。</summary>
        public static double DisplayScale(int count)
        {
            double t = Clamp01((count - 4) / 12.0);
            return 0.62 - 0.24 * t;
        }

        /// <summary>
        /// 算 K 个人在一格里的本地坐标（相对格中心，米）。
        /// 顺序 = 行优先（从靠近建筑的上排往里排），保证老单位占前面的槽位、新单位落到后面。
        /// </summary>
        public static List<Vec2> Slots(
            int count,
            double tileW,
            double tileD,
            double footprintRatio = 0.41,
            double anchorU = -0.26,
            double anchorV = -0.26,
            double paddingRatio = DefaultPadding)
        {
            var list = new List<Vec2>();
            if (count <= 0) return list;

            double w = Math.Max(tileW, 0.2);
            double d = Math.Max(tileD, 0.2);
            double pad = Math.Clamp(paddingRatio, 0.0, 0.30);
            double fp = Math.Clamp(footprintRatio, 0.0, 0.6);

            double safeX0 = -0.5 * w + pad * w;
            double safeX1 = 0.5 * w - pad * w;
            double safeZ0 = -0.5 * d + pad * d;
            double safeZ1 = 0.5 * d - pad * d;

            // 建筑底座 AABB（本地米）
            double bx1 = (anchorU + fp * 0.5) * w;
            double bz1 = (anchorV + fp * 0.5) * d;
            double bx0 = (anchorU - fp * 0.5) * w;
            double bz0 = (anchorV - fp * 0.5) * d;

            // 阵列区 = 安全区里**整块避开建筑底座**的那一边。
            // 默认走"右侧竖条"（建筑在左上，右侧永远是最宽的一块空地）；
            // 只有竖条窄到放不下时才退回"建筑下方横条"。
            double rightX0 = Math.Max(safeX0, bx1 + BuildingGap * w);
            double availWRight = safeX1 - rightX0;
            double availZFull = safeZ1 - safeZ0;

            double belowZ0 = Math.Max(safeZ0, bz1 + BuildingGap * d);
            double availWFull = safeX1 - safeX0;
            double availZBelow = safeZ1 - belowZ0;

            bool useRight = availWRight > MinPitch * 1.2 && availZFull > MinPitch * 1.2;
            double regionX0 = useRight ? rightX0 : safeX0;
            double regionZ0 = useRight ? safeZ0 : belowZ0;
            double regionW = useRight ? availWRight : availWFull;
            double regionD = useRight ? availZFull : availZBelow;

            // 退化兜底：连横条也放不下（极端小格）→ 用整块安全区，仍然不出格。
            if (regionW < MinPitch || regionD < MinPitch)
            {
                regionX0 = safeX0;
                regionZ0 = safeZ0;
                regionW = safeX1 - safeX0;
                regionD = safeZ1 - safeZ0;
            }

            int bestCols = 1;
            int bestRows = count;
            double bestPitch = -1.0;
            for (int cols = 1; cols <= count; cols++)
            {
                int rows = (count + cols - 1) / cols;
                double px = regionW / cols;
                double pz = regionD / rows;
                double pitch = Math.Min(px, pz);
                if (pitch > bestPitch + 1e-9)
                {
                    bestPitch = pitch;
                    bestCols = cols;
                    bestRows = rows;
                }
            }

            double cellW = regionW / bestCols;
            double cellD = regionD / bestRows;
            double startX = regionX0 + cellW * 0.5;
            double startZ = regionZ0 + cellD * 0.5;

            for (int i = 0; i < count; i++)
            {
                int row = i / bestCols;
                int col = i % bestCols;
                // 最后一行不满时仍从中轴对齐（整体看起来是整齐的方阵，不是左歪的）。
                int inRow = Math.Min(bestCols, count - row * bestCols);
                double rowOffset = (bestCols - inRow) * 0.5;
                double x = startX + (col + rowOffset) * cellW;
                double z = startZ + row * cellD;
                list.Add(new Vec2((float)x, (float)z));
            }
            return list;
        }

        /// <summary>
        /// 自检/探针：把一组本地坐标换算成"是否还在格内、是否压到建筑"的读数。
        /// 返回 `inside=1 overlap=0 n=K pitch=0.71` 这样的稳定串（ASCII 便于截图断言）。
        /// </summary>
        public static string Report(
            IReadOnlyList<Vec2> slots,
            double tileW,
            double tileD,
            double footprintRatio = 0.41,
            double anchorU = -0.26,
            double anchorV = -0.26,
            double paddingRatio = DefaultPadding)
        {
            if (slots == null || slots.Count == 0) return "inside=1 overlap=0 n=0 pitch=0.00";
            double w = Math.Max(tileW, 0.2);
            double d = Math.Max(tileD, 0.2);
            double pad = Math.Clamp(paddingRatio, 0.0, 0.30);
            double fp = Math.Clamp(footprintRatio, 0.0, 0.6);
            double safeX0 = -0.5 * w + pad * w;
            double safeX1 = 0.5 * w - pad * w;
            double safeZ0 = -0.5 * d + pad * d;
            double safeZ1 = 0.5 * d - pad * d;
            double bx0 = (anchorU - fp * 0.5) * w;
            double bx1 = (anchorU + fp * 0.5) * w;
            double bz0 = (anchorV - fp * 0.5) * d;
            double bz1 = (anchorV + fp * 0.5) * d;

            int outside = 0;
            int overlap = 0;
            double minPitch = double.MaxValue;
            for (int i = 0; i < slots.Count; i++)
            {
                Vec2 p = slots[i];
                if (p.X < safeX0 - 1e-6 || p.X > safeX1 + 1e-6 || p.Y < safeZ0 - 1e-6 || p.Y > safeZ1 + 1e-6)
                    outside += 1;
                if (p.X >= bx0 - 1e-6 && p.X <= bx1 + 1e-6 && p.Y >= bz0 - 1e-6 && p.Y <= bz1 + 1e-6)
                    overlap += 1;
                for (int j = i + 1; j < slots.Count; j++)
                {
                    double dx = slots[j].X - p.X;
                    double dz = slots[j].Y - p.Y;
                    double dist = Math.Sqrt(dx * dx + dz * dz);
                    if (dist < minPitch) minPitch = dist;
                }
            }
            if (minPitch > 1e6) minPitch = 0.0;
            return $"inside={1 - Math.Min(outside, 1)} overlap={overlap} n={slots.Count} pitch={minPitch:0.00}";
        }

        private static double Clamp01(double v)
        {
            if (double.IsNaN(v) || v <= 0.0) return 0.0;
            return v >= 1.0 ? 1.0 : v;
        }
    }
}
