using System;
using System.Collections.Generic;
using System.Globalization;

namespace Soulstake.VisualNovel
{
    /// <summary>Turns one table row into a <see cref="VnCommand"/> following the command dictionary.</summary>
    internal sealed class VnCommandParser
    {
        private static readonly Dictionary<string, VnCmd> Names = new Dictionary<string, VnCmd>(StringComparer.Ordinal)
        {
            { "show", VnCmd.Show }, { "hide", VnCmd.Hide }, { "expr", VnCmd.Expr }, { "move", VnCmd.Move },
            { "flip", VnCmd.Flip }, { "dim", VnCmd.Dim }, { "bg", VnCmd.Bg }, { "cg", VnCmd.Cg },
            { "cg_off", VnCmd.CgOff }, { "screen", VnCmd.Screen }, { "shake", VnCmd.Shake }, { "bgm", VnCmd.Bgm },
            { "sfx", VnCmd.Sfx }, { "say", VnCmd.Say }, { "choice", VnCmd.Choice }, { "jump", VnCmd.Jump },
            { "wait", VnCmd.Wait }
        };

        public const string DefaultExpression = "normal";

        private readonly VnScenario _scenario;
        private readonly VnReport _report;
        private readonly string _file;

        private CsvRow _row;
        private string _scene;
        private string _step;
        private VnSeverity _severity;
        private bool _ok;

        public VnCommandParser(string file, VnScenario scenario, VnReport report)
        {
            _file = file;
            _scenario = scenario;
            _report = report;
        }

        public static bool IsCommand(string name) => Names.ContainsKey(name);
        public static VnCmd ToCommand(string name) => Names[name];

        /// <summary>IDs keep their exact spelling; whitespace and control characters are rejected, not trimmed.</summary>
        public static bool IsCleanId(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            foreach (var c in id)
                if (char.IsWhiteSpace(c) || char.IsControl(c)) return false;
            return true;
        }

        public static bool TryNumber(string s, out float value) =>
            float.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value) &&
            !float.IsInfinity(value) && !float.IsNaN(value);

        /// <summary>Returns null when the row has any problem of <paramref name="severity"/>.</summary>
        public VnCommand Parse(CsvRow row, string scene, string step, VnSeverity severity = VnSeverity.Error)
        {
            _row = row;
            _scene = scene;
            _step = step;
            _severity = severity;
            _ok = true;

            var name = row["cmd"];
            if (!Names.TryGetValue(name, out var type))
            {
                Fail("cmd.unknown", "명령사전에 없는 명령입니다.", name);
                return null;
            }

            var c = new VnCommand { Type = type, File = _file, Row = row.Number };
            c.HoldsDialogue = ParseWaitFlag();
            var a1 = row["arg1"];
            var a2 = row["arg2"];

            if (type != VnCmd.Say) Empty("speaker");
            if (type != VnCmd.Say && type != VnCmd.Choice) Empty("text");

            switch (type)
            {
                case VnCmd.Show:
                    c.Target = Character();
                    c.Slot = Slot(c.Target, a1);
                    c.Expression = Expression(a2);
                    break;
                case VnCmd.Hide:
                    c.Target = Character();
                    Empty("arg1", "arg2");
                    break;
                case VnCmd.Expr:
                    c.Target = Character();
                    c.Expression = Expression(a1);
                    Empty("arg2");
                    break;
                case VnCmd.Move:
                    c.Target = Character();
                    c.Slot = Slot(c.Target, a1);
                    c.Seconds = Seconds("arg2");
                    break;
                case VnCmd.Flip:
                    c.Target = Character();
                    c.On = Option("arg1", "0", "1") == 1;
                    Empty("arg2");
                    break;
                case VnCmd.Dim:
                    c.Target = Character();
                    c.On = Option("arg1", "off", "on") == 1;
                    Empty("arg2");
                    break;
                case VnCmd.Bg:
                    c.Target = Resource();
                    c.Transition = Transition(a1, 3);
                    c.Seconds = Seconds("arg2");
                    break;
                case VnCmd.Cg:
                    c.Target = Resource();
                    c.Transition = Transition(a1, 5);
                    c.Seconds = Seconds("arg2");
                    break;
                case VnCmd.CgOff:
                    Empty("target");
                    c.Transition = Transition(a1, 5);
                    c.Seconds = Seconds("arg2");
                    break;
                case VnCmd.Screen:
                    Empty("target");
                    c.ScreenEffect = (VnScreenEffect)Math.Max(0, Option("arg1", "fadein", "fadeout", "flash"));
                    c.Seconds = Seconds("arg2");
                    break;
                case VnCmd.Shake:
                    c.Target = row["target"];
                    Option("target", "screen", "bg");
                    if (!TryNumber(a1, out c.Strength) || c.Strength <= 0) Fail("arg.value", "세기는 0보다 큰 숫자여야 합니다.", a1);
                    if (!int.TryParse(a2, NumberStyles.None, CultureInfo.InvariantCulture, out c.Count) || c.Count < 1)
                        Fail("arg.value", "횟수는 1 이상의 정수여야 합니다.", a2);
                    break;
                case VnCmd.Bgm:
                    c.Target = Resource();
                    c.Seconds = Seconds("arg1");
                    Empty("arg2");
                    break;
                case VnCmd.Sfx:
                    c.Target = Resource();
                    Empty("arg1", "arg2");
                    break;
                case VnCmd.Say:
                    Empty("target", "arg1", "arg2");
                    c.Speaker = row["speaker"];
                    if (c.Speaker != VnScenario.Narrator && !_scenario.Characters.ContainsKey(c.Speaker))
                        Fail("ref.speaker", "Character에 없는 화자입니다.", c.Speaker);
                    c.TextId = TextId();
                    break;
                case VnCmd.Choice:
                    c.Target = SceneRef();
                    Empty("arg1", "arg2");
                    c.TextId = TextId();
                    break;
                case VnCmd.Jump:
                    c.Target = SceneRef();
                    Empty("arg1", "arg2");
                    break;
                case VnCmd.Wait:
                    Empty("target", "arg2");
                    c.Seconds = Seconds("arg1");
                    break;
            }

            if (c.HoldsDialogue && (type == VnCmd.Say || type == VnCmd.Choice || type == VnCmd.Jump || c.IsClickWait))
                Fail("wait.meaningless", "이 명령에는 wait=1을 쓸 수 없습니다. 효과 행에만 적용됩니다.");
            if (c.HoldsDialogue && (type == VnCmd.Bgm || type == VnCmd.Sfx))
                _report.Add(VnSeverity.Warning, "wait.audio", _file, row.Number,
                    "소리 명령의 wait=1 의미는 기획 미확정입니다. 엔진 정책 값에 따라 처리합니다.", scene, step);

            return _ok ? c : null;
        }

        private void Fail(string code, string message, string id = null)
        {
            _ok = false;
            _report.Add(_severity, code, _file, _row.Number, message, _scene, _step, id);
        }

        private void Empty(params string[] columns)
        {
            foreach (var column in columns)
                if (_row[column].Length > 0) Fail("arg.unexpected", $"이 명령은 {column} 값을 쓰지 않습니다.", _row[column]);
        }

        private bool ParseWaitFlag()
        {
            var w = _row["wait"];
            if (w.Length == 0 || w == "0") return false;
            if (w == "1") return true;
            Fail("wait.value", "wait는 0 또는 1이어야 합니다.", w);
            return false;
        }

        private string Character()
        {
            var id = _row["target"];
            if (!_scenario.Characters.ContainsKey(id)) Fail("ref.character", "Character에 없는 인물입니다.", id);
            return id;
        }

        private VnSlot Slot(string character, string value)
        {
            switch (value)
            {
                case "L": return VnSlot.L;
                case "C": return VnSlot.C;
                case "R": return VnSlot.R;
                case "": return _scenario.Characters.TryGetValue(character, out var c) ? c.DefaultSlot : VnSlot.C;
                default:
                    Fail("arg.value", "위치는 L, C, R 중 하나여야 합니다.", value);
                    return VnSlot.C;
            }
        }

        private string Expression(string value)
        {
            if (value.Length == 0) return DefaultExpression;
            if (!IsCleanId(value)) Fail("id.format", "표정 이름에 공백이나 제어 문자가 있습니다.", value);
            return value;
        }

        private string Resource()
        {
            var id = _row["target"];
            if (!IsCleanId(id)) Fail("id.format", "파일명이 비어 있거나 공백이 있습니다.", id);
            else if (id.IndexOf('.') >= 0 || id.IndexOf('/') >= 0 || id.IndexOf('\\') >= 0)
                Fail("id.format", "파일명은 확장자와 경로를 제외하고 적습니다.", id);
            return id;
        }

        private string SceneRef()
        {
            var id = _row["target"];
            if (_scenario.FindScene(id) == null) Fail("ref.scene", "존재하지 않는 장면입니다.", id);
            return id;
        }

        private string TextId()
        {
            var id = _row["text"];
            if (!_scenario.Strings.ContainsKey(id)) Fail("ref.text", "String에 없는 ID입니다.", id);
            return id;
        }

        private float? Seconds(string column)
        {
            var value = _row[column];
            if (value.Length == 0) return null;
            if (TryNumber(value, out var seconds)) return seconds;
            Fail("arg.value", "시간은 0 이상의 초 단위 숫자여야 합니다.", value);
            return null;
        }

        private int Option(string column, params string[] allowed)
        {
            var index = Array.IndexOf(allowed, _row[column]);
            if (index < 0) Fail("arg.value", $"{column} 값은 {string.Join(" / ", allowed)} 중 하나여야 합니다.", _row[column]);
            return index;
        }

        private static readonly string[] TransitionNames = { "cut", "fade", "wipe", "noise", "shutter" };

        private VnTransition Transition(string value, int allowedCount)
        {
            if (value.Length == 0) return VnTransition.Cut;
            var index = Array.IndexOf(TransitionNames, value, 0, allowedCount);
            if (index >= 0) return (VnTransition)index;
            Fail("arg.value", $"전환은 {string.Join(" / ", TransitionNames, 0, allowedCount)} 중 하나여야 합니다.", value);
            return VnTransition.Cut;
        }
    }
}
