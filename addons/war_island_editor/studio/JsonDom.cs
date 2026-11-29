#if TOOLS
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace WarIsland.EditorStudio
{
    /// <summary>JSON 节点类型。</summary>
    public enum JKind
    {
        Null,
        Bool,
        Number,
        String,
        Array,
        Object,
    }

    /// <summary>对象成员（保持文件里的原始次序 —— 写回时顺序不变，diff 才读得懂）。</summary>
    public sealed class JMember
    {
        public string Key;
        public JNode Value;

        public JMember(string key, JNode value)
        {
            Key = key;
            Value = value;
        }
    }

    /// <summary>
    /// 极简**保序** JSON DOM。
    ///
    /// 为什么不用 System.Text.Json：数字要原样保留（<c>4.0</c> 不能被写成 <c>4</c>），
    /// 键序要原样保留，中文要原样输出（不转 \uXXXX）。这三件事 STJ 都保证不了，
    /// 而"无损改数值"正是这个工作台的第一验收项。
    /// </summary>
    public sealed class JNode
    {
        public JKind Kind;

        /// <summary>Bool 节点的值。</summary>
        public bool BoolValue;

        /// <summary>Number 节点是**原始文本**；String 节点是解转义后的值。</summary>
        public string Text = "";

        /// <summary>Array 的元素（Kind == Array 时非 null）。</summary>
        public List<JNode> Items;

        /// <summary>Object 的成员（Kind == Object 时非 null，保序）。</summary>
        public List<JMember> Members;

        public static JNode NewObject() => new JNode { Kind = JKind.Object, Members = new List<JMember>() };

        public static JNode NewArray() => new JNode { Kind = JKind.Array, Items = new List<JNode>() };

        public static JNode NewString(string v) => new JNode { Kind = JKind.String, Text = v ?? "" };

        public static JNode NewBool(bool v) => new JNode { Kind = JKind.Bool, BoolValue = v };

        public static JNode NewNull() => new JNode { Kind = JKind.Null };

        public static JNode NewNumber(string raw) => new JNode { Kind = JKind.Number, Text = raw ?? "0" };

        /// <summary>新建数字节点：整数不带小数点，小数最多 6 位（不产生 1.0000000001 这种鬼东西）。</summary>
        public static JNode NewNumber(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) v = 0.0;
            string raw = Math.Abs(v - Math.Round(v)) < 1e-9
                ? ((long)Math.Round(v)).ToString(CultureInfo.InvariantCulture)
                : v.ToString("0.######", CultureInfo.InvariantCulture);
            return NewNumber(raw);
        }

        public bool IsObject => Kind == JKind.Object;
        public bool IsArray => Kind == JKind.Array;
        public bool IsNumber => Kind == JKind.Number;

        public JNode Get(string key)
        {
            JNode v;
            return TryGet(key, out v) ? v : null;
        }

        public bool TryGet(string key, out JNode value)
        {
            value = null;
            if (Kind != JKind.Object || Members == null || key == null) return false;
            for (int i = 0; i < Members.Count; i++)
            {
                if (string.Equals(Members[i].Key, key, StringComparison.Ordinal))
                {
                    value = Members[i].Value;
                    return true;
                }
            }
            return false;
        }

        /// <summary>取对象成员；不存在就建一个（默认 Object），用于"补字段"。</summary>
        public JNode EnsureObject(string key)
        {
            JNode existing = Get(key);
            if (existing != null && existing.IsObject) return existing;
            var created = NewObject();
            Set(key, created);
            return created;
        }

        /// <summary>取数组成员；不存在就建一个空数组。</summary>
        public JNode EnsureArray(string key)
        {
            JNode existing = Get(key);
            if (existing != null && existing.IsArray) return existing;
            var created = NewArray();
            Set(key, created);
            return created;
        }

        /// <summary>写成员：已有同键就**原地替换**（键序不变），没有就追加到末尾。</summary>
        public void Set(string key, JNode value)
        {
            if (Kind != JKind.Object)
            {
                Kind = JKind.Object;
                Members = new List<JMember>();
            }
            if (Members == null) Members = new List<JMember>();
            for (int i = 0; i < Members.Count; i++)
            {
                if (string.Equals(Members[i].Key, key, StringComparison.Ordinal))
                {
                    Members[i].Value = value;
                    return;
                }
            }
            Members.Add(new JMember(key, value));
        }

        public bool Remove(string key)
        {
            if (Kind != JKind.Object || Members == null) return false;
            for (int i = 0; i < Members.Count; i++)
            {
                if (string.Equals(Members[i].Key, key, StringComparison.Ordinal))
                {
                    Members.RemoveAt(i);
                    return true;
                }
            }
            return false;
        }

        public string AsString(string fallback = "")
        {
            if (Kind == JKind.String) return Text ?? "";
            if (Kind == JKind.Number) return Text ?? fallback;
            if (Kind == JKind.Bool) return BoolValue ? "true" : "false";
            return fallback;
        }

        public double AsDouble(double fallback = 0.0)
        {
            if (Kind == JKind.Number)
            {
                double d;
                if (double.TryParse(Text, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
                return fallback;
            }
            if (Kind == JKind.Bool) return BoolValue ? 1.0 : 0.0;
            if (Kind == JKind.String)
            {
                double d;
                if (double.TryParse(Text, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
            }
            return fallback;
        }

        public int AsInt(int fallback = 0)
        {
            return (int)Math.Round(AsDouble(fallback));
        }

        public bool AsBool(bool fallback = false)
        {
            if (Kind == JKind.Bool) return BoolValue;
            if (Kind == JKind.Number) return Math.Abs(AsDouble(0.0)) > 1e-9;
            if (Kind == JKind.String) return Text == "true" || Text == "1";
            return fallback;
        }

        /// <summary>数字节点是否带小数点（编辑数值时沿用原样式，别把 2.0 写成 2）。</summary>
        public bool NumberHasDot => Kind == JKind.Number && Text != null && Text.IndexOf('.') >= 0;

        public JNode Clone()
        {
            var copy = new JNode { Kind = Kind, BoolValue = BoolValue, Text = Text };
            if (Items != null)
            {
                copy.Items = new List<JNode>(Items.Count);
                foreach (JNode item in Items) copy.Items.Add(item == null ? null : item.Clone());
            }
            if (Members != null)
            {
                copy.Members = new List<JMember>(Members.Count);
                foreach (JMember m in Members) copy.Members.Add(new JMember(m.Key, m.Value == null ? null : m.Value.Clone()));
            }
            return copy;
        }

        /// <summary>转成纯 .NET 值（喂给 <c>TextContexts</c> 用）。</summary>
        public object ToPlain()
        {
            switch (Kind)
            {
                case JKind.Object:
                {
                    var dict = new Dictionary<string, object>(StringComparer.Ordinal);
                    if (Members != null)
                    {
                        foreach (JMember m in Members) dict[m.Key] = m.Value == null ? null : m.Value.ToPlain();
                    }
                    return dict;
                }
                case JKind.Array:
                {
                    var list = new List<object>();
                    if (Items != null)
                    {
                        foreach (JNode item in Items) list.Add(item == null ? null : item.ToPlain());
                    }
                    return list;
                }
                case JKind.Number:
                {
                    double d;
                    if (double.TryParse(Text, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
                    return 0.0;
                }
                case JKind.Bool:
                    return BoolValue;
                case JKind.String:
                    return Text ?? "";
                default:
                    return null;
            }
        }
    }

    /// <summary>JSON 文本 ⇄ DOM。输出固定 2 空格缩进 / LF / UTF-8 原样中文。</summary>
    public static class JsonDom
    {
        /// <summary>解析失败返回 null 并给出 <paramref name="error"/>（带行列）。</summary>
        public static JNode Parse(string text, out string error)
        {
            error = "";
            if (text == null)
            {
                error = "empty";
                return null;
            }
            var p = new Parser(text);
            try
            {
                p.SkipWhitespace();
                JNode root = p.ParseValue();
                p.SkipWhitespace();
                if (!p.AtEnd)
                {
                    error = p.Where("trailing characters");
                    return null;
                }
                return root;
            }
            catch (FormatException ex)
            {
                error = ex.Message;
                return null;
            }
        }

        /// <summary>序列化：2 空格缩进，键序与原始一致，中文不转义。</summary>
        public static string Write(JNode root)
        {
            var sb = new StringBuilder(4096);
            WriteNode(sb, root, 0);
            return sb.ToString();
        }

        private static void WriteNode(StringBuilder sb, JNode node, int depth)
        {
            if (node == null)
            {
                sb.Append("null");
                return;
            }
            switch (node.Kind)
            {
                case JKind.Object:
                {
                    if (node.Members == null || node.Members.Count == 0)
                    {
                        sb.Append("{}");
                        return;
                    }
                    sb.Append("{\n");
                    for (int i = 0; i < node.Members.Count; i++)
                    {
                        JMember m = node.Members[i];
                        Indent(sb, depth + 1);
                        WriteString(sb, m.Key);
                        sb.Append(": ");
                        WriteNode(sb, m.Value, depth + 1);
                        if (i < node.Members.Count - 1) sb.Append(',');
                        sb.Append('\n');
                    }
                    Indent(sb, depth);
                    sb.Append('}');
                    return;
                }
                case JKind.Array:
                {
                    if (node.Items == null || node.Items.Count == 0)
                    {
                        sb.Append("[]");
                        return;
                    }
                    // 纯标量数组（坐标对之外的小数组）也逐行展开：与仓库现有 2 空格口径一致
                    sb.Append("[\n");
                    for (int i = 0; i < node.Items.Count; i++)
                    {
                        Indent(sb, depth + 1);
                        WriteNode(sb, node.Items[i], depth + 1);
                        if (i < node.Items.Count - 1) sb.Append(',');
                        sb.Append('\n');
                    }
                    Indent(sb, depth);
                    sb.Append(']');
                    return;
                }
                case JKind.Number:
                    sb.Append(string.IsNullOrEmpty(node.Text) ? "0" : node.Text);
                    return;
                case JKind.Bool:
                    sb.Append(node.BoolValue ? "true" : "false");
                    return;
                case JKind.String:
                    WriteString(sb, node.Text);
                    return;
                default:
                    sb.Append("null");
                    return;
            }
        }

        private static void Indent(StringBuilder sb, int depth)
        {
            for (int i = 0; i < depth; i++) sb.Append("  ");
        }

        private static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            if (!string.IsNullOrEmpty(s))
            {
                foreach (char c in s)
                {
                    switch (c)
                    {
                        case '"': sb.Append("\\\""); break;
                        case '\\': sb.Append("\\\\"); break;
                        case '\n': sb.Append("\\n"); break;
                        case '\r': sb.Append("\\r"); break;
                        case '\t': sb.Append("\\t"); break;
                        case '\b': sb.Append("\\b"); break;
                        case '\f': sb.Append("\\f"); break;
                        default:
                            if (c < 0x20)
                            {
                                sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                            }
                            else
                            {
                                sb.Append(c);
                            }
                            break;
                    }
                }
            }
            sb.Append('"');
        }

        private sealed class Parser
        {
            private readonly string _s;
            private int _i;

            public Parser(string s)
            {
                _s = s;
                if (s.Length > 0 && s[0] == '\uFEFF') _i = 1;
            }

            public bool AtEnd => _i >= _s.Length;

            public void SkipWhitespace()
            {
                while (_i < _s.Length)
                {
                    char c = _s[_i];
                    if (c == ' ' || c == '\t' || c == '\n' || c == '\r') _i++;
                    else break;
                }
            }

            public string Where(string what)
            {
                int line = 1;
                int col = 1;
                for (int k = 0; k < _i && k < _s.Length; k++)
                {
                    if (_s[k] == '\n')
                    {
                        line++;
                        col = 1;
                    }
                    else col++;
                }
                return what + " at line " + line + " col " + col;
            }

            public JNode ParseValue()
            {
                SkipWhitespace();
                if (AtEnd) throw new FormatException(Where("unexpected end"));
                char c = _s[_i];
                switch (c)
                {
                    case '{': return ParseObject();
                    case '[': return ParseArray();
                    case '"': return JNode.NewString(ParseString());
                    case 't': Expect("true"); return JNode.NewBool(true);
                    case 'f': Expect("false"); return JNode.NewBool(false);
                    case 'n': Expect("null"); return JNode.NewNull();
                    default: return ParseNumber();
                }
            }

            private void Expect(string word)
            {
                if (string.CompareOrdinal(_s, _i, word, 0, word.Length) != 0)
                    throw new FormatException(Where("expected " + word));
                _i += word.Length;
            }

            private JNode ParseObject()
            {
                var node = JNode.NewObject();
                _i++; // {
                SkipWhitespace();
                if (!AtEnd && _s[_i] == '}')
                {
                    _i++;
                    return node;
                }
                while (true)
                {
                    SkipWhitespace();
                    if (AtEnd || _s[_i] != '"') throw new FormatException(Where("expected key"));
                    string key = ParseString();
                    SkipWhitespace();
                    if (AtEnd || _s[_i] != ':') throw new FormatException(Where("expected colon"));
                    _i++;
                    JNode value = ParseValue();
                    node.Members.Add(new JMember(key, value));
                    SkipWhitespace();
                    if (AtEnd) throw new FormatException(Where("unterminated object"));
                    if (_s[_i] == ',')
                    {
                        _i++;
                        continue;
                    }
                    if (_s[_i] == '}')
                    {
                        _i++;
                        return node;
                    }
                    throw new FormatException(Where("expected , or }"));
                }
            }

            private JNode ParseArray()
            {
                var node = JNode.NewArray();
                _i++; // [
                SkipWhitespace();
                if (!AtEnd && _s[_i] == ']')
                {
                    _i++;
                    return node;
                }
                while (true)
                {
                    node.Items.Add(ParseValue());
                    SkipWhitespace();
                    if (AtEnd) throw new FormatException(Where("unterminated array"));
                    if (_s[_i] == ',')
                    {
                        _i++;
                        continue;
                    }
                    if (_s[_i] == ']')
                    {
                        _i++;
                        return node;
                    }
                    throw new FormatException(Where("expected , or ]"));
                }
            }

            private string ParseString()
            {
                _i++; // opening quote
                var sb = new StringBuilder();
                while (true)
                {
                    if (AtEnd) throw new FormatException(Where("unterminated string"));
                    char c = _s[_i++];
                    if (c == '"') return sb.ToString();
                    if (c != '\\')
                    {
                        sb.Append(c);
                        continue;
                    }
                    if (AtEnd) throw new FormatException(Where("bad escape"));
                    char e = _s[_i++];
                    switch (e)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                        {
                            if (_i + 4 > _s.Length) throw new FormatException(Where("bad \\u escape"));
                            string hex = _s.Substring(_i, 4);
                            _i += 4;
                            int code;
                            if (!int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                                throw new FormatException(Where("bad \\u escape"));
                            sb.Append((char)code);
                            break;
                        }
                        default:
                            throw new FormatException(Where("bad escape"));
                    }
                }
            }

            private JNode ParseNumber()
            {
                int start = _i;
                if (!AtEnd && (_s[_i] == '-' || _s[_i] == '+')) _i++;
                while (!AtEnd)
                {
                    char c = _s[_i];
                    if ((c >= '0' && c <= '9') || c == '.' || c == 'e' || c == 'E' || c == '+' || c == '-') _i++;
                    else break;
                }
                if (_i == start) throw new FormatException(Where("unexpected character '" + _s[start] + "'"));
                string raw = _s.Substring(start, _i - start);
                double probe;
                if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out probe))
                    throw new FormatException(Where("bad number " + raw));
                return JNode.NewNumber(raw);
            }
        }
    }
}
#endif
