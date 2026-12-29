using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Soulstake.VisualNovel
{
    /// <summary>Raw bytes of the input tables. Overlay and Shortcuts are optional.</summary>
    public sealed class VnSourceFiles
    {
        public byte[] Scenario;
        public byte[] Strings;
        public byte[] Characters;
        public byte[] Overlay;
        public byte[] Shortcuts;
        /// <summary>
        /// The scenes are independent and another system picks which ones to play. A scene without an exit is
        /// then normal, while jump and choice cannot be played and are errors.
        /// </summary>
        public bool SceneCollection;
    }

    /// <summary>CSV to executable scenario. Any error yields null: playback never starts on broken data.</summary>
    public static class VnScenarioLoader
    {
        public const string ScenarioFile = "Scenario";
        public const string StringFile = "String";
        public const string CharacterFile = "Character";
        public const int MaxChoices = 4;

        private static readonly string[] ScenarioColumns =
            { "scene", "step", "cmd", "target", "arg1", "arg2", "speaker", "text", "wait", "memo" };

        public static VnScenario Load(VnSourceFiles files, VnStagingMode mode, VnReport report)
        {
            var strings = CsvTable.Parse(StringFile, files.Strings, new[] { "id", "ko" }, report);
            var characters = CsvTable.Parse(CharacterFile, files.Characters, new[] { "id", "name_string_id", "default_slot" }, report);
            var rows = CsvTable.Parse(ScenarioFile, files.Scenario, ScenarioColumns, report);
            if (strings == null || characters == null || rows == null) return null;

            var scenario = new VnScenario { Mode = mode };
            ReadStrings(strings, scenario, report);
            ReadCharacters(characters, scenario, report);
            ReadScenario(rows, scenario, report);

            if (files.Overlay != null && mode != VnStagingMode.SourceOnly)
                VnOverlay.Apply(files.Overlay, scenario, mode, report);

            foreach (var group in scenario.AllGroups) CheckGroup(group, report);
            // Rows of one step start together, so their order in the sheet must not matter.
            foreach (var group in scenario.AllGroups)
            {
                var ordered = group.Commands.OrderBy(ApplyOrder).ToList();
                group.Commands.Clear();
                group.Commands.AddRange(ordered);
            }
            foreach (var scene in scenario.Scenes) CheckCharacters(scene, report);
            CheckFlow(scenario, files.SceneCollection, report);

            if (files.Shortcuts != null) VnOverlay.ReadShortcuts(files.Shortcuts, scenario, report);
            return report.HasErrors ? null : scenario;
        }

        private static void ReadStrings(CsvTable table, VnScenario scenario, VnReport report)
        {
            foreach (var row in table.Rows)
            {
                var id = row["id"];
                if (!CheckId(id, table.Name, row.Number, report)) continue;
                if (scenario.Strings.ContainsKey(id))
                {
                    report.Add(VnSeverity.Error, "id.duplicate", table.Name, row.Number, "ID가 중복되었습니다.", id: id);
                    continue;
                }
                if (row["ko"].Length == 0)
                    report.Add(VnSeverity.Warning, "text.empty", table.Name, row.Number, "문장이 비어 있습니다.", id: id);
                scenario.Strings.Add(id, row["ko"]);
            }
        }

        private static void ReadCharacters(CsvTable table, VnScenario scenario, VnReport report)
        {
            foreach (var row in table.Rows)
            {
                var id = row["id"];
                if (!CheckId(id, table.Name, row.Number, report)) continue;
                if (id == VnScenario.Narrator)
                {
                    report.Add(VnSeverity.Error, "id.reserved", table.Name, row.Number, "나레이션 예약 ID는 인물로 등록할 수 없습니다.", id: id);
                    continue;
                }
                if (scenario.Characters.ContainsKey(id))
                {
                    report.Add(VnSeverity.Error, "id.duplicate", table.Name, row.Number, "ID가 중복되었습니다.", id: id);
                    continue;
                }
                var name = row["name_string_id"];
                if (!scenario.Strings.ContainsKey(name))
                    report.Add(VnSeverity.Error, "ref.text", table.Name, row.Number, "String에 없는 이름 ID입니다.", id: name);
                var slotText = row["default_slot"];
                var slot = VnSlot.C;
                if (slotText == "L") slot = VnSlot.L;
                else if (slotText == "R") slot = VnSlot.R;
                else if (slotText != "C")
                    report.Add(VnSeverity.Error, "arg.value", table.Name, row.Number, "default_slot은 L, C, R 중 하나여야 합니다.", id: id);
                scenario.Characters.Add(id, new VnCharacter { Id = id, NameTextId = name, DefaultSlot = slot });
            }
        }

        private static bool CheckId(string id, string file, int row, VnReport report)
        {
            if (VnCommandParser.IsCleanId(id)) return true;
            report.Add(VnSeverity.Error, "id.format", file, row, "ID가 비어 있거나 공백 또는 제어 문자가 있습니다.", id: id);
            return false;
        }

        private static void ReadScenario(CsvTable table, VnScenario scenario, VnReport report)
        {
            // Scenes first, so forward jumps resolve while parsing commands.
            foreach (var row in table.Rows)
            {
                var id = row["scene"];
                if (CheckId(id, table.Name, row.Number, report) && scenario.FindScene(id) == null)
                    scenario.Scenes.Add(new VnScene { Id = id });
            }
            if (scenario.Scenes.Count == 0)
                report.Add(VnSeverity.Error, "scenario.empty", table.Name, 0, "실행할 명령이 없습니다.");

            var parser = new VnCommandParser(table.Name, scenario, report);
            VnGroup previous = null;
            foreach (var row in table.Rows)
            {
                var scene = scenario.FindScene(row["scene"]);
                if (scene == null) continue;
                var stepText = row["step"];
                if (!int.TryParse(stepText, NumberStyles.None, CultureInfo.InvariantCulture, out var step) || step < 1)
                {
                    report.Add(VnSeverity.Error, "step.value", table.Name, row.Number, "step은 1 이상의 정수여야 합니다.", scene.Id, stepText);
                    continue;
                }

                if (previous == null || previous.Scene != scene || previous.Step != step)
                {
                    if (scene.Groups.Exists(g => g.Step == step))
                    {
                        report.Add(VnSeverity.Error, "step.split", table.Name, row.Number,
                            "같은 장면의 같은 순번이 떨어진 위치에서 다시 나옵니다.", scene.Id, stepText);
                        continue;
                    }
                    if (scene.Groups.Count > 0 && scene.Groups[scene.Groups.Count - 1].Step > step)
                        report.Add(VnSeverity.Warning, "step.order", table.Name, row.Number,
                            "행 순서와 순번이 다릅니다. 순번 숫자 순서로 재생합니다.", scene.Id, stepText);
                    previous = new VnGroup { Scene = scene, Step = step };
                    scene.Groups.Add(previous);
                }
                var command = parser.Parse(row, scene.Id, stepText);
                if (command != null) previous.Commands.Add(command);
                ReadThoughtMemo(row, command, scenario, table.Name, report);
            }
            foreach (var scene in scenario.Scenes) scene.Groups.Sort((a, b) => a.Step.CompareTo(b.Step));
        }

        /// <summary>
        /// The authoring guide marks inner thoughts with this word at the start of the memo. It is the only memo with
        /// a defined meaning; everything else in the column is a note for people and is never executed.
        /// </summary>
        private const string ThoughtMemo = "속마음";
        private static readonly Regex ThoughtMemoFormat = new Regex("^" + ThoughtMemo + @"\s*($|[.,\n])", RegexOptions.CultureInvariant);

        private static void ReadThoughtMemo(CsvRow row, VnCommand command, VnScenario scenario, string file, VnReport report)
        {
            var memo = row["memo"].Trim();
            if (command == null || !memo.Contains(ThoughtMemo)) return;
            void Warn(string code, string message) =>
                report.Add(VnSeverity.Warning, code, file, row.Number, message, row["scene"], row["step"], command.TextId);

            if (command.Type != VnCmd.Say || !ThoughtMemoFormat.IsMatch(memo))
            {
                Warn("memo.thought", "속마음 표시로 처리하지 않았습니다. 대사 행의 메모를 '속마음' 또는 '속마음. 추가 메모' 형식으로 적어 주세요.");
                return;
            }
            command.Style = VnTextStyle.Thought;
            if (scenario.Strings.TryGetValue(command.TextId, out var text) && text.StartsWith("(") && text.EndsWith(")"))
                Warn("text.thought", "속마음 문장은 괄호 없이 적습니다.");
        }

        /// <summary>Leaving a slot comes before taking it, and appearing comes before changing the look.</summary>
        private static int ApplyOrder(VnCommand c)
        {
            switch (c.Type)
            {
                case VnCmd.Move:
                case VnCmd.Hide: return 0;
                case VnCmd.Show: return 1;
                default: return 2;
            }
        }

        /// <summary>Commands sharing a key compete for the same thing at the same moment.</summary>
        internal static IEnumerable<string> ConflictKeys(VnCommand c)
        {
            switch (c.Type)
            {
                case VnCmd.Show:
                    yield return "visibility:" + c.Target;
                    yield return "expr:" + c.Target;
                    yield return "position:" + c.Target;
                    yield return "slot:" + c.Slot;
                    break;
                case VnCmd.Hide: yield return "visibility:" + c.Target; break;
                case VnCmd.Expr: yield return "expr:" + c.Target; break;
                case VnCmd.Move:
                    yield return "position:" + c.Target;
                    yield return "slot:" + c.Slot;
                    break;
                case VnCmd.Flip: yield return "flip:" + c.Target; break;
                case VnCmd.Dim: yield return "dim:" + c.Target; break;
                case VnCmd.Bg: yield return "bg"; break;
                case VnCmd.Cg:
                case VnCmd.CgOff: yield return "cg"; break;
                case VnCmd.Screen: yield return c.ScreenEffect == VnScreenEffect.Flash ? "flash" : "cover"; break;
                case VnCmd.Shake: yield return "shake"; break;
                case VnCmd.Bgm: yield return "bgm"; break;
                case VnCmd.Say: yield return "say"; break;
                case VnCmd.Jump: yield return "next"; break;
                case VnCmd.Wait: yield return "wait"; break;
            }
        }

        private static void CheckGroup(VnGroup group, VnReport report)
        {
            void Error(string code, VnCommand c, string message) =>
                report.Add(VnSeverity.Error, code, c.File, c.Row, message, group.Scene.Id, group.Step.ToString());

            var used = new HashSet<string>();
            foreach (var c in group.Commands)
                foreach (var key in ConflictKeys(c))
                    if (!used.Add(key)) Error("group.conflict", c, $"같은 순번에 충돌하는 명령이 있습니다. ({VnReport.Mask(key)})");

            var choices = group.Choices;
            if (choices.Count > MaxChoices) Error("choice.count", choices[MaxChoices], $"선택지는 같은 순번에 최대 {MaxChoices}개입니다.");
            if (choices.Count > 0 && group.Jump != null) Error("group.flow", group.Jump, "jump와 choice를 같은 순번에 함께 쓸 수 없습니다.");
            var click = group.Commands.Find(c => c.IsClickWait);
            if (click != null && (choices.Count > 0 || group.Say != null))
                Error("group.flow", click, "대사나 선택지와 클릭 대기를 같은 순번에 함께 쓸 수 없습니다.");
        }

        /// <summary>A scene always starts without characters, so its cast can be followed statically.</summary>
        private static void CheckCharacters(VnScene scene, VnReport report)
        {
            var cast = new Dictionary<string, VnSlot>();
            foreach (var group in scene.Groups)
            {
                foreach (var c in group.Commands)
                {
                    void Warn(string code, string message) =>
                        report.Add(VnSeverity.Warning, code, c.File, c.Row, message, scene.Id, group.Step.ToString(), c.Target);

                    switch (c.Type)
                    {
                        case VnCmd.Show:
                            foreach (var other in cast.Where(p => p.Value == c.Slot && p.Key != c.Target).Select(p => p.Key).ToList())
                                cast.Remove(other);
                            cast[c.Target] = c.Slot;
                            break;
                        case VnCmd.Hide:
                            if (!cast.Remove(c.Target)) Warn("cast.absent", "화면에 없는 인물입니다.");
                            break;
                        case VnCmd.Expr:
                        case VnCmd.Flip:
                        case VnCmd.Dim:
                            if (!cast.ContainsKey(c.Target)) Warn("cast.absent", "화면에 없는 인물입니다.");
                            break;
                        case VnCmd.Move:
                            if (!cast.ContainsKey(c.Target)) Warn("cast.absent", "화면에 없는 인물입니다.");
                            else cast[c.Target] = c.Slot;
                            break;
                    }
                }
                foreach (var c in group.Commands.Where(c => c.Type == VnCmd.Move))
                    if (cast.Any(p => p.Key != c.Target && p.Value == c.Slot))
                        report.Add(VnSeverity.Warning, "cast.overlap", c.File, c.Row,
                            "이동할 자리에 다른 인물이 있습니다. 처리 방식이 기획 미확정이라 겹쳐서 표시합니다.",
                            scene.Id, group.Step.ToString(), c.Target);
            }
        }

        private static bool TakesInput(VnGroup g) => g.Say != null || g.Choices.Count > 0 || g.Commands.Exists(c => c.IsClickWait);

        private static bool TakesTime(VnCommand c)
        {
            switch (c.Type)
            {
                case VnCmd.Show:
                case VnCmd.Hide:
                case VnCmd.Shake: return true;
                case VnCmd.Bg:
                case VnCmd.Cg:
                case VnCmd.CgOff: return c.Transition != VnTransition.Cut && c.Seconds != 0f;
                case VnCmd.Move:
                case VnCmd.Screen: return c.Seconds != 0f;
                case VnCmd.Wait: return c.Seconds > 0f;
                default: return false;
            }
        }

        private static void CheckFlow(VnScenario scenario, bool collection, VnReport report)
        {
            var next = new Dictionary<string, string>();
            var input = new HashSet<string>();
            var time = new HashSet<string>();
            var reached = new HashSet<string>();

            foreach (var scene in scenario.Scenes)
            {
                var exit = scene.Groups.FindIndex(g => g.Jump != null || g.Choices.Count > 0);
                if (exit >= 0 && exit < scene.Groups.Count - 1)
                {
                    var dead = scene.Groups[exit + 1];
                    report.Add(VnSeverity.Warning, "flow.dead", ScenarioFile, dead.Commands.Count > 0 ? dead.Commands[0].Row : 0,
                        "jump 또는 choice 뒤에 있어 재생되지 않는 순번입니다.", scene.Id, dead.Step.ToString());
                }
                if (collection && exit >= 0)
                    report.Add(VnSeverity.Error, "flow.collection", ScenarioFile,
                        scene.Groups[exit].Commands.Find(c => c.Type == VnCmd.Jump || c.Type == VnCmd.Choice).Row,
                        "장면 모음에서는 jump와 choice를 재생할 수 없습니다.", scene.Id, scene.Groups[exit].Step.ToString());
                if (!collection && exit < 0 && scene != scenario.Scenes[scenario.Scenes.Count - 1])
                    report.Add(VnSeverity.Warning, "flow.end", ScenarioFile, 0,
                        "마지막 장면이 아닌데 jump나 choice가 없습니다. 이 장면에서 시나리오가 끝납니다.", scene.Id);

                var played = exit < 0 ? scene.Groups : scene.Groups.GetRange(0, exit + 1);
                if (played.Exists(TakesInput)) input.Add(scene.Id);
                if (played.Exists(g => g.Commands.Exists(TakesTime))) time.Add(scene.Id);
                if (exit >= 0 && scene.Groups[exit].Jump != null) next[scene.Id] = scene.Groups[exit].Jump.Target;
            }

            var pending = new Stack<string>();
            if (scenario.Scenes.Count > 0) pending.Push(scenario.Scenes[0].Id);
            while (pending.Count > 0)
            {
                var id = pending.Pop();
                if (!reached.Add(id)) continue;
                if (next.TryGetValue(id, out var jump)) pending.Push(jump);
                foreach (var choice in scenario.FindScene(id).Groups.SelectMany(g => g.Choices)) pending.Push(choice.Target);
            }
            foreach (var scene in scenario.Scenes.Where(s => !collection && !reached.Contains(s.Id)))
                report.Add(VnSeverity.Warning, "flow.unreachable", ScenarioFile, 0, "첫 장면에서 도달할 수 없는 장면입니다.", scene.Id);

            // A cycle made only of jumps never gives control back unless it takes input.
            var reported = new HashSet<string>();
            foreach (var scene in scenario.Scenes)
            {
                var chain = new List<string>();
                var id = scene.Id;
                while (id != null && !input.Contains(id) && !chain.Contains(id))
                {
                    chain.Add(id);
                    next.TryGetValue(id, out id);
                }
                if (id == null || input.Contains(id)) continue;
                var cycle = chain.GetRange(chain.IndexOf(id), chain.Count - chain.IndexOf(id));
                if (cycle.Exists(reported.Contains)) continue;
                reported.UnionWith(cycle);
                if (cycle.Exists(time.Contains))
                    report.Add(VnSeverity.Warning, "flow.loop.timed", ScenarioFile, 0, "입력 없이 계속 반복되는 장면 순환입니다.", id);
                else
                    report.Add(VnSeverity.Error, "flow.loop", ScenarioFile, 0, "시간과 입력 없이 무한 반복되는 장면 순환입니다.", id);
            }
        }
    }
}
