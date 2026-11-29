#if TOOLS
using System;
using System.Collections.Generic;
using System.Text;

namespace WarIsland.EditorStudio
{
    /// <summary>
    /// CSV 的一行。<see cref="Raw"/> 是**磁盘上的原始文本**（不含行尾），
    /// 没改过的行写回时原样吐出 —— 这是"绝不重写 780 行里没动过的 779 行"的保证。
    /// </summary>
    public sealed class CsvRecord
    {
        public List<string> Cells = new List<string>();
        public string Raw = "";
        public string Eol = "\n";
        public bool Changed;

        public string Get(int i) => i >= 0 && i < Cells.Count ? Cells[i] : "";

        public void Set(int i, string value)
        {
            while (Cells.Count <= i) Cells.Add("");
            string v = value ?? "";
            if (Cells[i] == v) return;
            Cells[i] = v;
            Changed = true;
        }

        /// <summary>RFC-4180：含逗号/引号/换行的字段要加引号，引号翻倍。</summary>
        public static string Quote(string cell)
        {
            if (string.IsNullOrEmpty(cell)) return "";
            bool need = false;
            foreach (char c in cell)
            {
                if (c == ',' || c == '"' || c == '\n' || c == '\r') { need = true; break; }
            }
            if (!need) return cell;
            return "\"" + cell.Replace("\"", "\"\"") + "\"";
        }

        public string SerializeCells()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < Cells.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(Quote(Cells[i]));
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// 保真 CSV：表头/列序/行序/行尾/LF 风格/BOM 全部保留；
    /// 只有被编辑过的行会重新序列化（顺带把历史遗留的未转义逗号修成合法 RFC-4180）。
    /// </summary>
    public sealed class CsvDoc
    {
        public List<string> Header = new List<string>();
        public List<CsvRecord> Records = new List<CsvRecord>();
        public string Eol = "\n";
        public bool TrailingEol = true;
        public bool HaveBom;
        public string ParseError = "";

        public int ColumnCount => Header.Count;

        public int FindKey(string key)
        {
            for (int i = 0; i < Records.Count; i++)
            {
                if (i < Header.Count) { /* header is separate */ }
                if (Records[i].Cells.Count > 0 && Records[i].Cells[0] == key) return i;
            }
            return -1;
        }

        public CsvRecord Find(string key)
        {
            int i = FindKey(key);
            return i < 0 ? null : Records[i];
        }

        public string GetCell(string key, int col)
        {
            CsvRecord r = Find(key);
            return r == null ? null : r.Get(col);
        }

        public static CsvDoc Parse(string text)
        {
            var doc = new CsvDoc();
            if (text == null) text = "";
            int i = 0;
            if (text.Length > 0 && text[0] == '\uFEFF')
            {
                doc.HaveBom = true;
                i = 1;
            }
            int start = i;
            var records = new List<CsvRecord>();
            var cells = new List<string>();
            var cell = new StringBuilder();
            var eolFound = "";
            doc.Eol = DetectEol(text, i);

            while (i < text.Length)
            {
                char c = text[i];
                if (c == '"')
                {
                    // 带引号字段
                    i++;
                    while (i < text.Length)
                    {
                        char q = text[i];
                        if (q == '"')
                        {
                            if (i + 1 < text.Length && text[i + 1] == '"')
                            {
                                cell.Append('"');
                                i += 2;
                                continue;
                            }
                            i++;
                            break;
                        }
                        cell.Append(q);
                        i++;
                    }
                    continue;
                }
                if (c == ',')
                {
                    cells.Add(cell.ToString());
                    cell.Length = 0;
                    i++;
                    continue;
                }
                if (c == '\r' || c == '\n')
                {
                    string eol = c == '\r' && i + 1 < text.Length && text[i + 1] == '\n' ? "\r\n" : (c == '\r' ? "\r" : "\n");
                    eolFound = eol;
                    int rawEnd = i;
                    cells.Add(cell.ToString());
                    cell.Length = 0;
                    var rec = new CsvRecord
                    {
                        Cells = new List<string>(cells),
                        Raw = text.Substring(start, rawEnd - start),
                        Eol = eol,
                    };
                    records.Add(rec);
                    cells.Clear();
                    i += eol.Length;
                    start = i;
                    continue;
                }
                cell.Append(c);
                i++;
            }

            // 文件末尾没有换行时，最后一个记录在这里收尾
            if (start < text.Length || cell.Length > 0 || cells.Count > 0)
            {
                cells.Add(cell.ToString());
                var rec = new CsvRecord
                {
                    Cells = new List<string>(cells),
                    Raw = text.Substring(start, text.Length - start),
                    Eol = doc.Eol,
                };
                records.Add(rec);
                doc.TrailingEol = false;
            }
            else
            {
                doc.TrailingEol = text.Length > 0 && (text[text.Length - 1] == '\n' || text[text.Length - 1] == '\r');
            }

            // 尾部空行（例如仅剩换行）：丢掉，但记住文件以换行结尾
            while (records.Count > 0)
            {
                CsvRecord last = records[records.Count - 1];
                bool empty = last.Cells.Count <= 1 && (last.Cells.Count == 0 || last.Cells[0].Length == 0);
                if (!empty) break;
                records.RemoveAt(records.Count - 1);
                doc.TrailingEol = true;
            }

            if (records.Count == 0)
            {
                doc.ParseError = "empty csv";
                return doc;
            }
            doc.Header = new List<string>(records[0].Cells);
            records.RemoveAt(0);
            doc.Records = records;
            return doc;
        }

        private static string DetectEol(string text, int from)
        {
            for (int i = from; i < text.Length; i++)
            {
                if (text[i] == '\r') return i + 1 < text.Length && text[i + 1] == '\n' ? "\r\n" : "\r";
                if (text[i] == '\n') return "\n";
            }
            return "\n";
        }

        public string Serialize()
        {
            var sb = new StringBuilder(1 << 20);
            if (HaveBom) sb.Append('\uFEFF');
            var head = new CsvRecord { Cells = Header, Raw = "", Eol = Eol };
            sb.Append(head.SerializeCells()).Append(Eol);
            for (int i = 0; i < Records.Count; i++)
            {
                CsvRecord r = Records[i];
                sb.Append(r.Changed ? r.SerializeCells() : r.Raw);
                bool last = i == Records.Count - 1;
                if (!last || TrailingEol) sb.Append(last ? Eol : r.Eol);
            }
            if (Records.Count == 0 && !TrailingEol) { /* 只有表头 */ }
            return sb.ToString();
        }

        /// <summary>按 ui.csv 的表头查列下标（key/zh/en/note）。</summary>
        public int Column(string name)
        {
            for (int i = 0; i < Header.Count; i++)
            {
                if (string.Equals(Header[i].Trim(), name, StringComparison.OrdinalIgnoreCase)) return i;
            }
            return -1;
        }

        /// <summary>取一行；不存在就按表头宽补一行空记录（打上 Changed，保存时才落盘）。</summary>
        public CsvRecord Ensure(string key)
        {
            CsvRecord existing = Find(key);
            if (existing != null) return existing;
            var rec = new CsvRecord { Eol = Eol, Changed = true };
            rec.Cells.Add(key);
            for (int i = 1; i < Math.Max(ColumnCount, 4); i++) rec.Cells.Add("");
            Records.Add(rec);
            return rec;
        }
    }
}
#endif
