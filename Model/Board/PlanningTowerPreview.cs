using System;
using System.Collections.Generic;
using Vec2 = System.Numerics.Vector2;

namespace WarIsland.Model
{
    /// <summary>一座「规划期迷你防御塔」的摆位（世界米；表现层直接照着立模型）。</summary>
    public sealed class TowerPreviewMark
    {
        public int Tile;
        /// <summary>本格内第几座（0 起，从右下往左、再往上排）。</summary>
        public int Index;
        public string UnitId = "";
        public int Star = 1;
        /// <summary>世界坐标（米）。</summary>
        public double X;
        public double Z;
        /// <summary>非 0 = 这一座要挂 `×N` 数量角标（N = 含自己在内的剩余总座数）。</summary>
        public int Badge;

        public string Line() =>
            $"tile={Tile} i={Index} {UnitId}★{Star} @({X:0.00},{Z:0.00})" + (Badge > 0 ? $" ×{Badge}" : "");
    }

    /// <summary>一条「邻格光环」贡献（规划期悬停预览：谁给了我什么）。</summary>
    public sealed class NeighborContribution
    {
        public int FromTile;
        public string DefId = "";
        /// <summary>层名（food / …；空 = 只有原子数值）。</summary>
        public string Grant = "";
        public int UnitsAdd;
        public double RangeAdd;
    }

    /// <summary>
    /// 规划期迷你防御塔的**排布唯一实现**（2026-12-05 BATON_4）。
    ///
    /// 为什么需要它：塔在规划期不是"棋盘建筑"（建筑层只画左上角的哨塔本身），
    /// 却必须在玩家打出「哨塔策略」的瞬间**在格子里真的立起来一座小塔**，
    /// 否则玩家读不出"这一格已经构筑了几座塔、开战会立几座"。
    ///
    /// 几何口径（与 <see cref="TileFormation"/> 同一套安全区参数）：
    ///   · 四边留 ≥10% 内边距；
    ///   · **整块避开左上角建筑底座**（footprint_ratio × anchor_u/v）；
    ///   · 从**右下角**起排、向左铺满一行再往上折行 —— 视觉上和"左上建筑 + 右下兵/塔"的沙盘读法一致；
    ///   · 间距 = 单格边长的固定比例（`PitchRatio`），保证相邻迷你塔底座不叠；
    ///   · 超出上限的座数由调用方折算成 `×N` 角标（本文件只负责"能摆几座、摆在哪"）。
    ///
    /// 不读 Godot、不读配置对象：全部参数显式传入，自检可以反着验。
    /// </summary>
    public static class PlanningTowerPreview
    {
        /// <summary>相邻两座迷你塔的中心距（占格边长比例）。</summary>
        public const double PitchRatio = 0.155;
        /// <summary>四边安全内边距（与 TileFormation 同口径）。</summary>
        public const double Padding = 0.10;
        /// <summary>单格最多摆几座（多出来的用 ×N 角标兜住）。</summary>
        public const int MaxSlots = 9;

        /// <summary>
        /// 算 N 座迷你塔在格子里的本地坐标（相对格中心，米）。
        /// 顺序 = 行优先：右下角第一座，向左铺满，再往上折一行。
        /// </summary>
        public static List<Vec2> Slots(
            int count,
            double tileW,
            double tileD,
            double footprintRatio = 0.41,
            double anchorU = -0.26,
            double anchorV = -0.26,
            double pitchRatio = PitchRatio,
            int maxSlots = 3)
        {
            var list = new List<Vec2>();
            if (count <= 0) return list;

            double w = Math.Max(tileW, 0.2);
            double d = Math.Max(tileD, 0.2);
            double fp = Math.Clamp(footprintRatio, 0.0, 0.6);
            double pad = Padding;

            double safeX0 = -0.5 * w + pad * w;
            double safeX1 = 0.5 * w - pad * w;
            double safeZ0 = -0.5 * d + pad * d;
            double safeZ1 = 0.5 * d - pad * d;

            // 建筑底座 AABB（本地米）：迷你塔永远不踏进它。
            double bx1 = (anchorU + fp * 0.5) * w;
            double bz1 = (anchorV + fp * 0.5) * d;

            // 可摆区 = 安全区里"建筑底板以下"的那一块（中下方）。
            double z0 = Math.Max(safeZ0, bz1 + 0.02 * d);
            double z1 = safeZ1;
            double x0 = safeX0;
            double x1 = safeX1;
            if (z1 - z0 < 0.02 * d) { z0 = safeZ0; }   // 兜底：极端数据下退回全格

            double pitch = Math.Max(pitchRatio * w, 0.05);
            int cols = Math.Max((int)Math.Floor((x1 - x0) / pitch + 1e-9) + 1, 1);
            int rows = Math.Max((int)Math.Floor((z1 - z0) / pitch + 1e-9) + 1, 1);
            int cap = Math.Min(Math.Max(cols * rows, 1), Math.Clamp(maxSlots, 1, MaxSlots));

            int n = Math.Min(count, cap);
            for (int i = 0; i < n; i++)
            {
                int row = i / cols;
                int col = i % cols;
                // 从右下角起排：col 0 最靠右，row 0 最靠下（格子本地 +Z 是"下"）。
                double x = x1 - pitch * 0.5 - col * pitch;
                double z = z1 - pitch * 0.5 - row * pitch;
                list.Add(new Vec2((float)x, (float)z));
            }
            return list;
        }

        /// <summary>自检探针：一行里能摆几座 / 一共几排 / 超出上限几座。</summary>
        public static string Report(
            int count, double tileW, double tileD,
            double footprintRatio = 0.41, double anchorU = -0.26, double anchorV = -0.26,
            int maxSlots = 3)
        {
            List<Vec2> slots = Slots(count, tileW, tileD, footprintRatio, anchorU, anchorV, PitchRatio, maxSlots);
            int shown = Math.Min(count, slots.Count);
            double minX = 9.0, maxX = -9.0, minZ = 9.0, maxZ = -9.0;
            for (int i = 0; i < shown; i++)
            {
                minX = Math.Min(minX, slots[i].X);
                maxX = Math.Max(maxX, slots[i].X);
                minZ = Math.Min(minZ, slots[i].Y);
                maxZ = Math.Max(maxZ, slots[i].Y);
            }
            return $"n={count} shown={shown} overflow={Math.Max(count - shown, 0)} " +
                   $"x=[{minX:0.00},{maxX:0.00}] z=[{minZ:0.00},{maxZ:0.00}]";
        }
    }
}
