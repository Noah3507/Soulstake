using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Soulstake.VisualNovel
{
    /// <summary>
    /// Staging data kept apart from the source tables. Rows attach to a dialogue ID first, so inserting
    /// or renumbering steps in the source does not detach them.
    /// </summary>
    public static class VnOverlay
    {
        public const string File = "Overlay";
        public const string ShortcutFile = "Shortcuts";

        private static readonly string[] Columns =
        {
            "anchor_text", "anchor_scene", "anchor_step", "expect_cmd", "op", "cmd",
            "target", "arg1", "arg2", "wait", "qa_ref", "status"
        };

        internal static void Apply(byte[] bytes, VnScenario scenario, VnStagingMode mode, VnReport report)
        {
            var table = CsvTable.Parse(File, bytes, Columns, report);
            if (table == null) return;

            var parser = new VnCommandParser(File, scenario, report);
            var seen = new HashSet<string>();
            // Compared against source rows only, so overlay rows never look like "already migrated" ones.
            var source = scenario.AllGroups.ToDictionary(g => g, g => g.Commands.ToList());

            foreach (var row in table.Rows)
            {
                var status = row["status"];
                if (status != "proposed" && status != "approved" && status != "rejected")
                {
                    report.Add(VnSeverity.Error, "overlay.status", File, row.Number, "status는 proposed, approved, rejected 중 하나여야 합니다.", id: status);
                    continue;
                }
                if (status == "rejected") continue;

                // Inactive rows are still checked, but cannot block playback.
                var active = status == "approved" || mode == VnStagingMode.Experimental;
                var severity = active ? VnSeverity.Error : VnSeverity.Warning;

                var group = FindAnchor(row, File, scenario, severity, report);
                if (group == null) continue;
                var step = group.Step.ToString();
                void Issue(VnSeverity s, string code, string message, string id = null) =>
                    report.Add(s, code, File, row.Number, message, group.Scene.Id, step, id);

                var op = row["op"];
                var adds = op == "add" || op == "repeat";
                var key = string.Join("\u001f", group.Scene.Id, step, adds ? "add" : op, adds ? row["cmd"] : "", adds ? row["target"] : "",
                    adds && row["cmd"] == "screen" ? row["arg1"] : "");
                if (active && !seen.Add(key))
                {
                    Issue(severity, "overlay.duplicate", "같은 기준점에 같은 연출이 중복되었습니다.", row["cmd"]);
                    continue;
                }

                var applied = false;
                switch (op)
                {
                    case "add":
                    case "repeat":
                        applied = AddCommand(row, group, scenario, source, parser, severity, active, op == "repeat", Issue);
                        break;
                    case "style":
                        var say = group.Say;
                        if (say == null) Issue(severity, "overlay.style", "대사가 없는 순번에는 표현 유형을 지정할 수 없습니다.");
                        else if (!TryStyle(row["arg1"], out var style)) Issue(severity, "overlay.style", "알 수 없는 대사 표현 유형입니다.", row["arg1"]);
                        else if (active)
                        {
                            say.Style = style;
                            applied = true;
                        }
                        break;
                    case "hide":
                        var line = group.Say;
                        if (line == null) Issue(severity, "overlay.hide", "비표시할 대사가 없습니다.");
                        else if (active)
                        {
                            line.Suppressed = true;
                            applied = true;
                        }
                        break;
                    default:
                        Issue(severity, "overlay.op", "op는 add, repeat, style, hide 중 하나여야 합니다.", op);
                        break;
                }
                if (applied && status == "proposed") scenario.ProposedCount++;
            }
        }

        /// <summary>Returns true when the command was merged into the step.</summary>
        private static bool AddCommand(CsvRow row, VnGroup group, VnScenario scenario, Dictionary<VnGroup, List<VnCommand>> source,
            VnCommandParser parser, VnSeverity severity, bool active, bool repeat, Action<VnSeverity, string, string, string> issue)
        {
            var name = row["cmd"];
            if (name == "say" || name == "choice" || name == "jump")
            {
                issue(severity, "overlay.flow", "대사와 진행 명령은 연출 데이터로 추가할 수 없습니다. 원본 Scenario에서 수정합니다.", name);
                return false;
            }
            var command = parser.Parse(row, group.Scene.Id, group.Step.ToString(), severity);
            if (command == null) return false;

            var same = source[group].Find(c => c.SameStagingAs(command));
            if (same != null)
            {
                if (same.HoldsDialogue != command.HoldsDialogue)
                {
                    issue(VnSeverity.Warning, "overlay.wait", "원본에 같은 연출이 있지만 wait 값이 다릅니다. 원본 값으로 재생합니다.", name);
                    return false;
                }
                issue(VnSeverity.Info, "overlay.migrated", "원본에 같은 연출이 있어 적용하지 않습니다. 연출 데이터에서 정리할 수 있습니다.", name);
                return false;
            }
            var keys = new HashSet<string>(VnScenarioLoader.ConflictKeys(command));
            if (source[group].Exists(c => VnScenarioLoader.ConflictKeys(c).Any(keys.Contains)))
            {
                issue(severity, "overlay.conflict", "원본의 같은 순번 명령과 충돌합니다.", name);
                return false;
            }
            // The planner may have moved the staging to a step of its own right next to the line. The data cannot
            // tell that from an intended repetition, so the source plays once until a reviewer writes down which it is.
            var groups = group.Scene.Groups;
            var index = groups.IndexOf(group);
            var around = new[] { index - 1, index + 1 }.Where(i => i >= 0 && i < groups.Count).SelectMany(i => source[groups[i]]).ToList();
            if (!repeat && around.Exists(c => c.SameStagingAs(command)))
            {
                issue(VnSeverity.Warning, "overlay.nearby",
                    "바로 옆 순번의 원본에 같은 연출이 있어 두 번 실행하지 않도록 보류했습니다. 이관된 연출이면 status를 rejected로, 의도한 반복이면 op를 repeat로 바꾸세요.", name);
                if (active) scenario.HeldCount++;
                return false;
            }
            if (!repeat && around.Exists(c => c.SameActionAs(command)))
            {
                issue(VnSeverity.Warning, "overlay.similar",
                    "바로 옆 순번의 원본에 시간이나 전환만 다른 같은 연출이 있습니다. 둘 다 실행되므로 이관 여부를 확인하세요.", name);
                if (active) scenario.SimilarCount++;
            }

            if (active) group.Commands.Add(command);
            return active;
        }

        private static bool TryStyle(string name, out VnTextStyle style)
        {
            style = VnTextStyle.Normal;
            foreach (VnTextStyle value in Enum.GetValues(typeof(VnTextStyle)))
            {
                if (value.ToString().ToLowerInvariant() != name) continue;
                style = value;
                return true;
            }
            return false;
        }

        private static VnGroup FindAnchor(CsvRow row, string file, VnScenario scenario, VnSeverity severity, VnReport report)
        {
            var text = row["anchor_text"];
            var scene = row["anchor_scene"];
            var stepText = row["anchor_step"];
            VnGroup Fail(string code, string message)
            {
                report.Add(severity, code, file, row.Number, message, scene, stepText, text);
                return null;
            }

            var step = 0;
            if (stepText.Length > 0 && !int.TryParse(stepText, NumberStyles.None, CultureInfo.InvariantCulture, out step))
                return Fail("anchor.step", "anchor_step은 정수여야 합니다.");

            VnGroup group;
            if (text.Length > 0)
            {
                var found = scenario.AllGroups
                    .Where(g => scene.Length == 0 || g.Scene.Id == scene)
                    .Where(g => g.Commands.Exists(c => c.Type == VnCmd.Say && c.TextId == text)).ToList();
                if (found.Count > 1 && step > 0) found = found.Where(g => g.Step == step).ToList();
                if (found.Count == 0) return Fail("anchor.missing", "기준 대사를 찾을 수 없습니다.");
                if (found.Count > 1) return Fail("anchor.ambiguous", "기준 대사가 여러 곳에 있습니다. anchor_scene과 anchor_step으로 좁혀야 합니다.");
                group = found[0];
                if (step > 0 && group.Step != step)
                    report.Add(VnSeverity.Info, "anchor.moved", file, row.Number, "기준 대사의 순번이 바뀌었지만 대사 ID로 연결했습니다.",
                        group.Scene.Id, group.Step.ToString(), text);
            }
            else
            {
                if (scene.Length == 0 || step < 1 || row["expect_cmd"].Length == 0)
                    return Fail("anchor.incomplete", "대사가 없는 기준점은 anchor_scene, anchor_step, expect_cmd가 모두 필요합니다.");
                group = scenario.FindGroup(scene, step);
                if (group == null) return Fail("anchor.missing", "기준 순번을 찾을 수 없습니다.");
            }

            return Matches(group, row["expect_cmd"])
                ? group
                : Fail("anchor.expect", "기준 순번의 명령이 expect_cmd와 다릅니다. 원본 순번이 바뀌었는지 확인하세요.");
        }

        /// <summary>expect_cmd is "cmd" or "cmd:target".</summary>
        private static bool Matches(VnGroup group, string expected)
        {
            if (expected.Length == 0) return true;
            var parts = expected.Split(new[] { ':' }, 2);
            if (!VnCommandParser.IsCommand(parts[0])) return false;
            var type = VnCommandParser.ToCommand(parts[0]);
            return group.Commands.Exists(c => c.Type == type && (parts.Length == 1 || (c.Target ?? "") == parts[1]));
        }

        /// <summary>Review shortcuts: label, anchor and, when choices lie on the way, the scenes to pick ("a>b").</summary>
        internal static void ReadShortcuts(byte[] bytes, VnScenario scenario, VnReport report)
        {
            var table = CsvTable.Parse(ShortcutFile, bytes,
                new[] { "label", "anchor_text", "anchor_scene", "anchor_step", "expect_cmd", "path" }, report);
            if (table == null) return;
            foreach (var row in table.Rows)
            {
                // A broken shortcut only loses its button.
                var group = FindAnchor(row, ShortcutFile, scenario, VnSeverity.Warning, report);
                if (group == null) continue;
                scenario.Shortcuts.Add(new VnShortcut
                {
                    Label = row["label"],
                    Group = group,
                    Path = row["path"].Split(new[] { '>' }, StringSplitOptions.RemoveEmptyEntries)
                });
            }
        }
    }
}
