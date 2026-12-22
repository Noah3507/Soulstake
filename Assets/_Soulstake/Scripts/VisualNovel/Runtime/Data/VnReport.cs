using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Soulstake.VisualNovel
{
    public enum VnSeverity { Info, Warning, Error }

    /// <summary>One validation finding. Never carries dialogue text, only IDs and sheet positions.</summary>
    public sealed class VnIssue
    {
        public VnSeverity Severity;
        public string Code;
        public string File;
        /// <summary>1-based sheet row (the header is row 1). 0 when the issue is not tied to a row.</summary>
        public int Row;
        public string Scene;
        public string Step;
        public string Id;
        public string Message;

        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.Append('[').Append(Severity).Append("] ").Append(Code).Append(" | ").Append(File);
            if (Row > 0) sb.Append(" 행 ").Append(Row);
            if (!string.IsNullOrEmpty(Scene)) sb.Append(" | scene ").Append(Scene);
            if (!string.IsNullOrEmpty(Step)) sb.Append(" step ").Append(Step);
            if (!string.IsNullOrEmpty(Id)) sb.Append(" | ID ").Append(Id);
            return sb.Append(" | ").Append(Message).ToString();
        }
    }

    public sealed class VnReport
    {
        private readonly List<VnIssue> _issues = new List<VnIssue>();

        public IReadOnlyList<VnIssue> Issues => _issues;
        public bool HasErrors => _issues.Any(i => i.Severity == VnSeverity.Error);

        public int Count(VnSeverity severity) => _issues.Count(i => i.Severity == severity);
        public bool Has(string code) => _issues.Any(i => i.Code == code);

        public void Add(VnSeverity severity, string code, string file, int row, string message,
            string scene = null, string step = null, string id = null)
        {
            _issues.Add(new VnIssue
            {
                Severity = severity, Code = code, File = file, Row = row,
                Message = message, Scene = Mask(scene), Step = Mask(step), Id = Mask(id)
            });
        }

        /// <summary>A sentence typed into an ID column must not reach the log, so only ID-shaped values are kept.</summary>
        public static string Mask(string value)
        {
            if (string.IsNullOrEmpty(value)) return value;
            var plain = value.Length <= 64 && value.All(c => c < 128 && (char.IsLetterOrDigit(c) || "_-./:".IndexOf(c) >= 0));
            return plain ? value : $"(ID 형식이 아닌 값, {value.Length}자)";
        }
    }
}
