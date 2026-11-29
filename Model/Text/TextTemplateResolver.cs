using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace WarIsland.Model.Text
{
    /// <summary>
    /// 文案模板解析器（**唯一实现**）。
    ///
    /// 干什么：把 <c>Content/i18n/ui.csv</c> 里的中文/英文模板里的 <c>{变量}</c> 换成目标实体当前的数据值。
    /// 谁在用：运行时 HUD（卡面/建筑悬停/单位信息/敌人意图）与编辑器「说明文案」工作台的实时预览。
    /// 纪律：本类**零 Godot 引用**，只吃纯 .NET 字符串字典；Godot 侧经 ModelBridge 转发，编辑器侧直接 new。
    ///
    /// 语法（刻意做小，避免变成模板语言）：
    ///   <c>{name}</c>          普通变量；<c>{unit.hp}</c> 这种带点的跨字段引用走"精确键优先"；
    ///   <c>{{</c> / <c>}}</c>  转义成字面量 <c>{</c> / <c>}</c>（文案里真要写大括号时用）；
    ///   <c>{}</c>              空占位符：原样保留，不报错。
    ///
    /// 缺键策略（两档，调用方选）：
    ///   · <see cref="Resolve"/>      缺键**原样保留** <c>{name}</c>（运行时安全兜底，绝不吞字）；
    ///   · <see cref="ResolveDetailed"/> 缺键替换成 <c>[未找到变量: name]</c>（编辑器预览用来抓拼写错误）。
    /// </summary>
    public static class TextTemplateResolver
    {
        /// <summary>预览里标记缺键的前缀（编辑器用它把整段染红，运行时不用）。</summary>
        public const string UnknownPrefix = "[未找到变量: ";

        /// <summary>预览里标记缺键的后缀。</summary>
        public const string UnknownSuffix = "]";

        private const int MarkOpen = '{';
        private const int MarkClose = '}';

        /// <summary>
        /// 纯替换：认得的变量换成值，认不得的**原样留着**。
        /// 运行时 HUD 走这条；静态文案（零占位符）原样返回，零耦合。
        /// </summary>
        public static string Resolve(string template, IReadOnlyDictionary<string, string> vars)
        {
            return ResolveDetailed(template, vars, false).Text;
        }

        /// <summary>
        /// 详细替换：带缺键清单与命中清单，可选把缺键换成显眼的红字标记。
        /// </summary>
        public static TextResolveResult ResolveDetailed(
            string template,
            IReadOnlyDictionary<string, string> vars,
            bool markUnknown = false)
        {
            var result = new TextResolveResult();
            if (string.IsNullOrEmpty(template))
            {
                result.Text = "";
                return result;
            }

            var sb = new StringBuilder(template.Length + 16);
            int i = 0;
            int n = template.Length;
            while (i < n)
            {
                char c = template[i];
                if (c != MarkOpen)
                {
                    if (c == MarkClose && i + 1 < n && template[i + 1] == MarkClose)
                    {
                        sb.Append('}');
                        i += 2;
                        continue;
                    }
                    sb.Append(c);
                    i += 1;
                    continue;
                }

                // '{{' 转义
                if (i + 1 < n && template[i + 1] == MarkOpen)
                {
                    sb.Append('{');
                    i += 2;
                    continue;
                }

                int close = template.IndexOf('}', i + 1);
                if (close < 0)
                {
                    // 没有右括号：当作普通字符，不吞掉后面的文字
                    sb.Append(c);
                    i += 1;
                    continue;
                }

                string name = template.Substring(i + 1, close - i - 1).Trim();
                if (name.Length == 0 || !IsVariableName(name))
                {
                    // 空占位符 / 非法名字：原样保留
                    sb.Append(template, i, close - i + 1);
                    i = close + 1;
                    continue;
                }

                string value;
                if (vars != null && TryGet(vars, name, out value))
                {
                    sb.Append(value ?? "");
                    result.AddUsed(name);
                }
                else
                {
                    result.AddUnknown(name);
                    if (markUnknown)
                    {
                        sb.Append(UnknownPrefix).Append(name).Append(UnknownSuffix);
                    }
                    else
                    {
                        sb.Append('{').Append(name).Append('}');
                    }
                }
                i = close + 1;
            }

            result.Text = sb.ToString();
            return result;
        }

        /// <summary>把模板里出现的变量名按出现顺序去重列出来（chips / 校验用）。</summary>
        public static List<string> Variables(string template)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(template)) return list;
            int i = 0;
            while (i < template.Length)
            {
                if (template[i] != MarkOpen) { i++; continue; }
                if (i + 1 < template.Length && template[i + 1] == MarkOpen) { i += 2; continue; }
                int close = template.IndexOf('}', i + 1);
                if (close < 0) break;
                string name = template.Substring(i + 1, close - i - 1).Trim();
                if (name.Length > 0 && IsVariableName(name) && !list.Contains(name)) list.Add(name);
                i = close + 1;
            }
            return list;
        }

        /// <summary>变量名白名单：字母/数字/下划线/点（跨字段），首字符必须是字母或下划线。</summary>
        public static bool IsVariableName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            char first = name[0];
            if (!(char.IsLetter(first) || first == '_')) return false;
            for (int i = 1; i < name.Length; i++)
            {
                char ch = name[i];
                if (char.IsLetterOrDigit(ch) || ch == '_' || ch == '.') continue;
                return false;
            }
            return !name.EndsWith(".", StringComparison.Ordinal);
        }

        /// <summary>数值转文案：整数不留小数尾巴，小数最多两位（1.72 → "1.72"，4.0 → "4"）。</summary>
        public static string FormatNumber(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "0";
            double rounded = Math.Round(v, 2, MidpointRounding.AwayFromZero);
            if (Math.Abs(rounded - Math.Round(rounded)) < 1e-9) return ((long)Math.Round(rounded)).ToString(CultureInfo.InvariantCulture);
            return rounded.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private static bool TryGet(IReadOnlyDictionary<string, string> vars, string name, out string value)
        {
            if (vars.TryGetValue(name, out value)) return true;
            // 大小写不敏感兜底（策划手写 {HP} / {Hp} 都认）
            foreach (var kv in vars)
            {
                if (string.Equals(kv.Key, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = kv.Value;
                    return true;
                }
            }
            value = null;
            return false;
        }
    }

    /// <summary>一次模板解析的结果：成品文案 + 用到的变量 + 没找到的变量。</summary>
    public sealed class TextResolveResult
    {
        /// <summary>替换后的成品文案。</summary>
        public string Text = "";

        /// <summary>实际命中并替换掉的变量名（按出现顺序去重）。</summary>
        public readonly List<string> Used = new List<string>();

        /// <summary>模板里写了、但数据上下文里没有的变量名（按出现顺序去重）。</summary>
        public readonly List<string> Unknown = new List<string>();

        /// <summary>是否有拼错的变量（编辑器用它把预览染红）。</summary>
        public bool HasUnknown => Unknown.Count > 0;

        internal void AddUsed(string name)
        {
            if (!Used.Contains(name)) Used.Add(name);
        }

        internal void AddUnknown(string name)
        {
            if (!Unknown.Contains(name)) Unknown.Add(name);
        }
    }
}
