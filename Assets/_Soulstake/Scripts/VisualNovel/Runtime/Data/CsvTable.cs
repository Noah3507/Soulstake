using System;
using System.Collections.Generic;
using System.Text;

namespace Soulstake.VisualNovel
{
    public sealed class CsvRow
    {
        private readonly Dictionary<string, int> _columns;
        private readonly List<string> _cells;

        /// <summary>1-based logical sheet row. A multi-line cell still counts as a single row.</summary>
        public int Number { get; }

        internal CsvRow(int number, List<string> cells, Dictionary<string, int> columns)
        {
            Number = number;
            _cells = cells;
            _columns = columns;
        }

        /// <summary>Raw cell value, or an empty string when the (optional) column does not exist.</summary>
        public string this[string column] => _columns.TryGetValue(column, out var i) ? _cells[i] : string.Empty;
    }

    /// <summary>RFC 4180 CSV with header mapping. Cell contents are never trimmed or normalized.</summary>
    public sealed class CsvTable
    {
        public string Name { get; private set; }
        public IReadOnlyList<CsvRow> Rows { get; private set; }

        /// <summary>Returns null and reports errors when the file cannot be read safely.</summary>
        public static CsvTable Parse(string name, byte[] bytes, string[] requiredColumns, VnReport report)
        {
            if (bytes == null)
            {
                report.Add(VnSeverity.Error, "csv.missing", name, 0, "파일이 없습니다.");
                return null;
            }

            string text;
            try
            {
                text = new UTF8Encoding(false, true).GetString(bytes);
            }
            catch (ArgumentException)
            {
                report.Add(VnSeverity.Error, "csv.encoding", name, 0, "UTF-8로 읽을 수 없습니다.");
                return null;
            }
            if (text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);

            var raw = Split(name, text, report);
            if (raw == null) return null;
            if (raw.Count == 0)
            {
                report.Add(VnSeverity.Error, "csv.empty", name, 0, "헤더가 없습니다.");
                return null;
            }

            var ok = true;
            var header = raw[0];
            var columns = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var i = 0; i < header.Count; i++)
            {
                if (header[i].Length == 0) continue;
                if (columns.ContainsKey(header[i]))
                {
                    report.Add(VnSeverity.Error, "csv.header.duplicate", name, 1, "컬럼 이름이 중복되었습니다.", id: header[i]);
                    ok = false;
                }
                else columns.Add(header[i], i);
            }
            foreach (var required in requiredColumns)
            {
                if (columns.ContainsKey(required)) continue;
                report.Add(VnSeverity.Error, "csv.header.missing", name, 1, "필수 컬럼이 없습니다.", id: required);
                ok = false;
            }

            var rows = new List<CsvRow>();
            for (var i = 1; i < raw.Count; i++)
            {
                if (raw[i].TrueForAll(c => c.Length == 0)) continue;
                if (raw[i].Count != header.Count)
                {
                    report.Add(VnSeverity.Error, "csv.columns", name, i + 1,
                        $"셀 수가 헤더와 다릅니다. (헤더 {header.Count}, 행 {raw[i].Count})");
                    ok = false;
                    continue;
                }
                rows.Add(new CsvRow(i + 1, raw[i], columns));
            }
            return ok ? new CsvTable { Name = name, Rows = rows } : null;
        }

        private static List<List<string>> Split(string name, string s, VnReport report)
        {
            var rows = new List<List<string>>();
            var row = new List<string>();
            var cell = new StringBuilder();
            var i = 0;
            while (i < s.Length)
            {
                // Start of a cell.
                if (s[i] == '"')
                {
                    i++;
                    var closed = false;
                    while (i < s.Length)
                    {
                        if (s[i] != '"') { cell.Append(s[i++]); continue; }
                        if (i + 1 < s.Length && s[i + 1] == '"') { cell.Append('"'); i += 2; continue; }
                        i++;
                        closed = true;
                        break;
                    }
                    if (!closed || (i < s.Length && s[i] != ',' && s[i] != '\n' && s[i] != '\r'))
                    {
                        report.Add(VnSeverity.Error, "csv.quote", name, rows.Count + 1,
                            closed ? "닫는 인용부호 뒤에 다른 문자가 있습니다." : "인용부호가 닫히지 않았습니다.");
                        return null;
                    }
                }
                else
                {
                    while (i < s.Length && s[i] != ',' && s[i] != '\n' && s[i] != '\r')
                    {
                        if (s[i] == '"')
                        {
                            report.Add(VnSeverity.Error, "csv.quote", name, rows.Count + 1,
                                "인용부호로 감싸지 않은 셀에 인용부호가 있습니다.");
                            return null;
                        }
                        cell.Append(s[i++]);
                    }
                }

                row.Add(cell.ToString());
                cell.Clear();
                if (i >= s.Length) break;

                if (s[i] == ',')
                {
                    i++;
                    if (i == s.Length) row.Add(string.Empty);
                    continue;
                }
                if (s[i] == '\r' && i + 1 < s.Length && s[i + 1] == '\n') i++;
                i++;
                rows.Add(row);
                row = new List<string>();
            }
            if (row.Count > 0) rows.Add(row);
            return rows;
        }
    }
}
