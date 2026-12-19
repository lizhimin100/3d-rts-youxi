using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// CAMP_REFORGE_06B 专项检查专用：显式构造测试初态的 planning 字典副本。
    ///
    /// 为什么存在：正式数据 `planning.json › board.start` 已是正式九格空盘（`[]`）。
    /// 原先依赖「05B 过渡三建筑」的专项检查（蓝图底层 / 06A 手牌 / 05A 生产 / 05B 支援 /
    /// 04 建筑行动等）必须迁移为**显式构造测试初态**——在测试里克隆一份配置并写入测试布局，
    /// 绝不改写正式数据，也不作为任何生产代码的默认值。
    /// </summary>
    public static class TestLayouts
    {
        /// <summary>过渡三建筑：A2 兵营 + B1 农场 + A4 哨塔（仅测试初态，用于迁移旧检查）。</summary>
        public static readonly string[][] TransitionCamp =
        {
            new[] { "barracks", "1", "0" },
            new[] { "farm", "0", "1" },
            new[] { "watchtower", "3", "0" },
        };

        /// <summary>克隆 planning 字典并把 board.start 显式写成过渡三建筑（A2 兵营 + B1 农场 + A4 哨塔）。</summary>
        public static IDictionary<string, object> WithTransitionCamp(IDictionary<string, object> planningDict)
        {
            return WithStart(planningDict, TransitionCamp);
        }

        /// <summary>克隆 planning 字典并按 [building, col, row] 三元组显式写 board.start（★1）。</summary>
        public static IDictionary<string, object> WithStart(IDictionary<string, object> planningDict,
            string[][] rows)
        {
            IDictionary<string, object> copy = CloneDict(planningDict);
            IDictionary<string, object> board = JVal.Dict(copy, "board");
            if (board == null)
            {
                board = new Dictionary<string, object>(StringComparer.Ordinal);
                copy["board"] = board;
            }
            var start = new List<object>();
            if (rows != null)
            {
                for (int i = 0; i < rows.Length; i++)
                {
                    string[] r = rows[i];
                    if (r == null || r.Length < 3) continue;
                    start.Add(new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        { "building", r[0] },
                        { "col", int.Parse(r[1]) },
                        { "row", int.Parse(r[2]) },
                        { "star", 1 },
                    });
                }
            }
            board["start"] = start;
            return copy;
        }

        public static IDictionary<string, object> CloneDict(IDictionary<string, object> src)
        {
            var copy = new Dictionary<string, object>(StringComparer.Ordinal);
            if (src == null) return copy;
            foreach (var kv in src) copy[kv.Key] = CloneValue(kv.Value);
            return copy;
        }

        private static object CloneValue(object v)
        {
            if (v is IDictionary<string, object> d)
            {
                var copy = new Dictionary<string, object>(StringComparer.Ordinal);
                foreach (var kv in d) copy[kv.Key] = CloneValue(kv.Value);
                return copy;
            }
            if (v is List<object> list)
            {
                var copy = new List<object>(list.Count);
                foreach (object o in list) copy.Add(CloneValue(o));
                return copy;
            }
            return v;
        }
    }
}
