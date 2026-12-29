using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Soulstake.VisualNovel;

namespace Soulstake.Investigation
{
    /// <summary>
    /// Tables of one chapter to <see cref="InvestigationData"/>. Any error yields null. Tables of later steps are
    /// checked for structure and references only. Messages never carry private text.
    /// </summary>
    public static class InvestigationLoader
    {
        public const string Rules = "규칙", Places = "장소", People = "인물", Memos = "메모", Contradictions = "모순",
            Rebuttals = "반론", DemonLines = "악령 대사", Spots = "조사점", CallTable = "호출표", SceneTable = "장면표",
            Directions = "연출표";
        /// <summary>Made by hand from the planning documents, next to the originals.</summary>
        public const string Calls = "Calls", Cues = "Cues", Chapter = "Chapter";

        /// <summary>Planning tables besides Scenario, String and Character.</summary>
        public static readonly string[] SourceTables =
        {
            Rules, Places, People, Memos, Contradictions, Rebuttals, DemonLines, Spots, CallTable, SceneTable, Directions
        };

        private static readonly string[] MemoSources = { "시작", "조사", "심문", "반론" };
        /// <summary>Marks a direction that needs a view change before its line.</summary>
        private const string ViewDirection = "시점:";

        public static readonly string[] LocalTables = { Calls, Cues, Chapter };

        private static readonly Dictionary<string, string[]> Columns = new Dictionary<string, string[]>
        {
            [Rules] = new[] { "키", "값", "단위" },
            [Places] = new[] { "장소 ID", "장소", "가로 비율", "세로 비율", "실", "인접 칸", "첫 방문" },
            [People] = new[] { "인물 키", "표시 이름", "장소", "심문 순서", "용의자", "Character" },
            [Memos] = new[] { "ID", "유형", "화자", "장소", "내용", "호감", "필요 메모", "선행 모순", "반박 대상", "관련 인물", "증명", "배제", "동기 정답", "획득" },
            [Contradictions] = new[] { "주장", "반증", "장면 장소", "반박 후 장면" },
            [Rebuttals] = new[] { "반론 ID", "단계", "대상", "발언", "제출 메모", "방식", "지원", "승리 후 장면" },
            [DemonLines] = new[] { "발생 키", "이름 공개 전", "이름 공개 후" },
            [Spots] = new[] { "장소", "번호", "대상", "메모", "좌표 및 크기", "연결 장면" },
            [CallTable] = new[] { "행동", "키", "장면 순서 및 조건식" },
            [SceneTable] = new[] { "scene", "Scenario 행", "순번 수" },
            [Directions] = new[] { "scene", "다음 순번", "종류", "연출 지시" },
            [Calls] = new[] { "action", "key", "order", "scene", "all", "any", "source" },
            [Cues] = new[] { "text", "view", "source" },
            [Chapter] = new[] { "key", "value" }
        };

        public static InvestigationData Load(IReadOnlyDictionary<string, byte[]> files, VnScenario scenario, VnReport report)
        {
            var tables = new Dictionary<string, CsvTable>();
            foreach (var column in Columns)
            {
                files.TryGetValue(column.Key, out var bytes);
                tables[column.Key] = CsvTable.Parse(column.Key, bytes, column.Value, report);
            }
            if (report.HasErrors) return null;
            var reader = new Reader(tables, scenario, report);
            reader.Read();
            return report.HasErrors ? null : reader.Data;
        }

        private sealed class Reader
        {
            public readonly InvestigationData Data;
            private readonly Dictionary<string, CsvTable> _tables;
            private readonly VnScenario _scenario;
            private readonly VnReport _report;
            private readonly HashSet<string> _scenes;
            private readonly HashSet<string> _spots = new HashSet<string>();
            private readonly Dictionary<(string, string), CsvRow> _calls = new Dictionary<(string, string), CsvRow>();

            public Reader(Dictionary<string, CsvTable> tables, VnScenario scenario, VnReport report)
            {
                _tables = tables;
                _scenario = scenario;
                _report = report;
                _scenes = new HashSet<string>(scenario.Scenes.Select(s => s.Id));
                Data = new InvestigationData { Scenario = scenario };
            }

            public void Read()
            {
                ReadRules();
                ReadPlaces();
                ReadMemos();
                ReadPeople();
                ReadDemonLines();
                ReadSpots();
                ReadCallTable();
                CheckMemoReferences();
                CheckLinkedScenes();
                CheckSceneTable();
                ReadChapter();
                ReadCalls();
                ReadCues();
            }

            // ---- Helpers ----

            private void Error(string code, string table, CsvRow row, string message, string id = null) =>
                _report.Add(VnSeverity.Error, code, table, row?.Number ?? 0, message, id: id);

            private static string[] List(string cell, params string[] separators) =>
                cell.Split(separators.Length > 0 ? separators : new[] { ",", "/", "→" }, StringSplitOptions.None)
                    .Select(s => s.Trim()).Where(s => s.Length > 0).ToArray();

            private bool Unique(HashSet<string> seen, string table, CsvRow row, string id)
            {
                if (string.IsNullOrWhiteSpace(id)) Error("invest.id", table, row, "ID가 비어 있습니다.");
                else if (!seen.Add(id)) Error("invest.duplicate", table, row, "ID가 중복됩니다.", id);
                else return true;
                return false;
            }

            private void Reference(bool exists, string table, CsvRow row, string column, string id)
            {
                if (!exists) Error("invest.reference", table, row, $"'{column}' 열이 없는 ID를 가리킵니다.", id);
            }

            private bool Number(string table, CsvRow row, string column, out float value)
            {
                if (float.TryParse(row[column], NumberStyles.Float, CultureInfo.InvariantCulture, out value) && !float.IsNaN(value) && !float.IsInfinity(value))
                    return true;
                Error("invest.number", table, row, $"'{column}' 열이 숫자가 아닙니다.");
                return false;
            }

            private bool IsPlace(string id) => Data.FindPlace(id) != null;
            private bool IsMemo(string id) => Data.FindMemo(id) != null;
            private bool IsPerson(string id) => Data.People.Exists(p => p.Id == id);

            // ---- Tables used now ----

            private void ReadRules()
            {
                var keys = new HashSet<string>();
                foreach (var row in _tables[Rules].Rows)
                {
                    if (!Unique(keys, Rules, row, row["키"]) || row["키"] != "segments") continue;
                    if (Number(Rules, row, "값", out var segments) && segments >= 1 && segments == (int)segments) Data.MaxIncense = (int)segments * 2;
                    else Error("invest.rule", Rules, row, "향의 마디 수는 1 이상의 정수여야 합니다.", "segments");
                }
                if (!keys.Contains("segments")) Error("invest.rule", Rules, null, "향의 마디 수가 없습니다.", "segments");
            }

            private void ReadPlaces()
            {
                var ids = new HashSet<string>();
                foreach (var row in _tables[Places].Rows)
                {
                    if (!Unique(ids, Places, row, row["장소 ID"])) continue;
                    var place = new InvestigationPlace { Id = row["장소 ID"], Name = row["장소"], Neighbours = List(row["인접 칸"]) };
                    if (Number(Places, row, "가로 비율", out place.X) & Number(Places, row, "세로 비율", out place.Y)
                        && (place.X < 0 || place.X > 1 || place.Y < 0 || place.Y > 1))
                        Error("invest.number", Places, row, "좌표 비율은 0과 1 사이여야 합니다.", place.Id);
                    if (string.IsNullOrWhiteSpace(place.Name)) Error("invest.name", Places, row, "장소 이름이 비어 있습니다.", place.Id);
                    if (row["실"].Length > 0 && (!Enum.TryParse(row["실"], true, out place.Thread) || int.TryParse(row["실"], out _)))
                        Error("invest.thread", Places, row, "알 수 없는 명주실 상태입니다.", place.Id);
                    Data.Places.Add(place);
                }
                if (Data.Places.Count == 0)
                {
                    Error("invest.empty", Places, null, "장소가 없습니다.");
                    return;
                }
                foreach (var (place, row) in Data.Places.Select(p => (p, _tables[Places].Rows.First(r => r["장소 ID"] == p.Id))))
                    foreach (var id in place.Neighbours)
                    {
                        var other = Data.FindPlace(id);
                        Reference(other != null && other != place, Places, row, "인접 칸", id);
                        if (other != null && !other.Neighbours.Contains(place.Id))
                            Error("invest.road", Places, row, "한쪽에서만 이어진 길입니다.", id);
                    }
                foreach (var place in Data.Places)
                    if (InvestigationRules.Distance(Data, Data.Places[0].Id, place.Id) < 0)
                        Error("invest.road", Places, null, "다른 장소와 이어지지 않은 장소입니다.", place.Id);
            }

            private void ReadMemos()
            {
                var ids = new HashSet<string>();
                foreach (var row in _tables[Memos].Rows)
                {
                    if (!Unique(ids, Memos, row, row["ID"])) continue;
                    Reference(IsPlace(row["장소"]), Memos, row, "장소", row["장소"]);
                    Data.Memos.Add(new InvestigationMemo { Id = row["ID"], PlaceId = row["장소"], OwnedAtStart = row["획득"] == "시작" });
                    if (!Array.Exists(MemoSources, s => s == row["획득"])) Error("invest.memo", Memos, row, "알 수 없는 획득 방법입니다.", row["ID"]);
                }
            }

            private void ReadPeople()
            {
                var ids = new HashSet<string>();
                foreach (var row in _tables[People].Rows)
                {
                    if (!Unique(ids, People, row, row["인물 키"])) continue;
                    if (string.IsNullOrWhiteSpace(row["표시 이름"])) Error("invest.name", People, row, "표시 이름이 비어 있습니다.", row["인물 키"]);
                    Reference(IsPlace(row["장소"]), People, row, "장소", row["장소"]);
                    foreach (var id in List(row["Character"])) Reference(_scenario.Characters.ContainsKey(id), People, row, "Character", id);
                    foreach (var id in List(row["심문 순서"]))
                    {
                        Reference(IsMemo(id), People, row, "심문 순서", id);
                        var memo = _tables[Memos].Rows.FirstOrDefault(r => r["ID"] == id);
                        if (memo != null && memo["화자"] != row["인물 키"])
                            Error("invest.testimony", People, row, "다른 인물의 증언이 심문 순서에 있습니다.", id);
                    }
                    Data.People.Add(new InvestigationPerson { Id = row["인물 키"], Name = row["표시 이름"], PlaceId = row["장소"] });
                }
            }

            private void ReadDemonLines()
            {
                foreach (var row in _tables[DemonLines].Rows)
                {
                    if (new[] { "발생 키", "이름 공개 전", "이름 공개 후" }.Any(c => string.IsNullOrWhiteSpace(row[c])))
                        Error("invest.line", DemonLines, row, "발생 키나 대사가 비어 있습니다.");
                    Data.DemonLines.Add(new DemonLine { Key = row["발생 키"], Text = row["이름 공개 전"], RevealedText = row["이름 공개 후"] });
                }
            }

            private void ReadChapter()
            {
                var values = new Dictionary<string, CsvRow>();
                foreach (var row in _tables[Chapter].Rows)
                    if (Unique(new HashSet<string>(values.Keys), Chapter, row, row["key"])) values[row["key"]] = row;
                string Value(string key)
                {
                    if (values.TryGetValue(key, out var row) && !string.IsNullOrWhiteSpace(row["value"])) return row["value"];
                    Error("invest.chapter", Chapter, null, "챕터 설정 값이 없습니다.", key);
                    return null;
                }
                Data.Chapter = Value("chapter");
                Data.DetectiveStart = Value("detective");
                Data.ShadowStart = Value("shadow");
                foreach (var (key, id) in new[] { ("detective", Data.DetectiveStart), ("shadow", Data.ShadowStart) })
                    if (id != null) Reference(IsPlace(id), Chapter, values[key], "value", id);
            }

            // ---- The call table and what refers to it ----

            private void ReadCallTable()
            {
                var called = new HashSet<string>();
                foreach (var row in _tables[CallTable].Rows)
                {
                    var call = (row["행동"], row["키"]);
                    if (_calls.ContainsKey(call)) Error("invest.duplicate", CallTable, row, "행동과 키가 중복됩니다.");
                    else _calls.Add(call, row);
                    var cell = row["장면 순서 및 조건식"];
                    foreach (Match m in Regex.Matches(cell, @"has\('([^']*)'\)")) Reference(IsMemo(m.Groups[1].Value), CallTable, row, "has", m.Groups[1].Value);
                    foreach (Match m in Regex.Matches(cell, @"seen\('([^']*)', *(\d+)\)"))
                        Reference(_spots.Contains(m.Groups[1].Value + "_" + m.Groups[2].Value), CallTable, row, "seen", m.Groups[1].Value + "_" + m.Groups[2].Value);
                    foreach (Match m in Regex.Matches(cell, @"told\('([^']*)'\)")) Reference(_scenes.Contains(m.Groups[1].Value), CallTable, row, "told", m.Groups[1].Value);
                    foreach (var id in SceneIds(cell))
                    {
                        Reference(_scenes.Contains(id), CallTable, row, "장면 순서 및 조건식", id);
                        called.Add(id);
                    }
                    // An expression that is neither known nor a scene must not pass unnoticed.
                    foreach (Match m in Regex.Matches(cell, @"(?<![\w.])(\w+)\("))
                        if (m.Groups[1].Value != "has" && m.Groups[1].Value != "seen" && m.Groups[1].Value != "told")
                            _report.Add(VnSeverity.Warning, "invest.expression", CallTable, row.Number, "뜻이 확인되지 않은 조건식입니다.", id: m.Groups[1].Value);
                }
                foreach (var id in _scenes.Where(s => !called.Contains(s)))
                    _report.Add(VnSeverity.Warning, "invest.uncalled", CallTable, 0, "호출표에서 부르지 않는 장면입니다.", id);
            }

            /// <summary>Scene IDs of a call cell in the order they are written. Scene IDs contain an underscore, unlike the other names there.</summary>
            private static List<string> SceneIds(string cell) =>
                Regex.Matches(Regex.Replace(cell, @"told\('[^']*'\)", ""), @"[A-Za-z0-9_]+(?![A-Za-z0-9_(])").Cast<Match>()
                    .Select(m => m.Value).Where(v => v.Contains('_')).Distinct().ToList();

            /// <summary>The same call is written in several tables. The call table decides; the others must agree.</summary>
            private void SameCall(string table, CsvRow row, string column, string action, string key)
            {
                var cell = row[column];
                var known = _calls.TryGetValue((action, key), out var call);
                if (cell.Length == 0 && !known) return;
                if (!known || call["장면 순서 및 조건식"] != cell)
                    Error("invest.call", table, row, $"'{column}' 열이 호출표와 다릅니다.", key);
            }

            private void ReadSpots()
            {
                foreach (var row in _tables[Spots].Rows)
                {
                    var id = row["장소"] + "_" + row["번호"];
                    Unique(_spots, Spots, row, id);
                    Reference(IsPlace(row["장소"]), Spots, row, "장소", row["장소"]);
                    if (row["메모"].Length > 0) Reference(IsMemo(row["메모"]), Spots, row, "메모", row["메모"]);
                    var rect = List(row["좌표 및 크기"]);
                    if (rect.Length != 4 || rect.Any(v => !int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)))
                        Error("invest.number", Spots, row, "좌표 및 크기는 정수 4개여야 합니다.", id);
                }
            }

            private void CheckLinkedScenes()
            {
                // And back: a call for something that does not exist would never run, and nobody would notice.
                foreach (var ((action, key), row) in _calls.Select(c => (c.Key, c.Value)))
                {
                    bool exists;
                    if (action == CallAction.FirstVisit) exists = IsPlace(key);
                    else if (action == "조사") exists = _spots.Contains(key);
                    else if (action == "심문") exists = IsMemo(key);
                    else if (action == "모순") exists = _tables[Contradictions].Rows.Any(r => r["주장"] == key);
                    else if (action == "반론승리") exists = _tables[Rebuttals].Rows.Any(r => r["반론 ID"] == key);
                    else continue;
                    Reference(exists, CallTable, row, "키", key);
                }
                foreach (var row in _tables[Places].Rows) SameCall(Places, row, "첫 방문", CallAction.FirstVisit, row["장소 ID"]);
                foreach (var row in _tables[Spots].Rows) SameCall(Spots, row, "연결 장면", "조사", row["장소"] + "_" + row["번호"]);
                foreach (var row in _tables[Contradictions].Rows) SameCall(Contradictions, row, "반박 후 장면", "모순", row["주장"]);
                foreach (var row in _tables[Rebuttals].Rows) SameCall(Rebuttals, row, "승리 후 장면", "반론승리", row["반론 ID"]);
            }

            private void CheckMemoReferences()
            {
                foreach (var row in _tables[Memos].Rows)
                {
                    foreach (var column in new[] { "필요 메모", "선행 모순", "반박 대상" })
                        foreach (var id in List(row[column])) Reference(IsMemo(id), Memos, row, column, id);
                    foreach (var column in new[] { "화자", "관련 인물", "배제" })
                        foreach (var id in List(row[column])) Reference(IsPerson(id), Memos, row, column, id);
                }
                foreach (var row in _tables[Memos].Rows)
                    foreach (var id in List(row["선행 모순"]))
                        if (_tables[Contradictions].Rows.All(r => r["주장"] != id)) Error("invest.reference", Memos, row, "'선행 모순' 열이 모순 표에 없는 주장을 가리킵니다.", id);
                var claims = new HashSet<string>();
                foreach (var row in _tables[Contradictions].Rows)
                {
                    Unique(claims, Contradictions, row, row["주장"]);
                    Reference(IsMemo(row["주장"]), Contradictions, row, "주장", row["주장"]);
                    Reference(IsMemo(row["반증"]), Contradictions, row, "반증", row["반증"]);
                    if (row["장면 장소"] != "즉시") Reference(IsPlace(row["장면 장소"]), Contradictions, row, "장면 장소", row["장면 장소"]);
                }
                var rebuttals = new HashSet<string>();
                foreach (var row in _tables[Rebuttals].Rows)
                {
                    Unique(rebuttals, Rebuttals, row, row["반론 ID"]);
                    foreach (var column in new[] { "제출 메모", "지원" })
                        foreach (var id in List(row[column])) Reference(IsMemo(id), Rebuttals, row, column, id);
                    if (row["대상"] != "*") Reference(IsPerson(row["대상"]) || IsMemo(row["대상"]) || IsPlace(row["대상"]), Rebuttals, row, "대상", row["대상"]);
                    var normal = row["방식"] == "택일" || row["방식"] == "전부";
                    if (!normal && row["방식"] != "오지목") Error("invest.rebuttal", Rebuttals, row, "알 수 없는 제출 방식입니다.", row["반론 ID"]);
                    else if (normal != (row["제출 메모"].Length > 0)) Error("invest.rebuttal", Rebuttals, row, "제출 방식과 제출 메모가 맞지 않습니다.", row["반론 ID"]);
                }
            }

            private void CheckSceneTable()
            {
                var listed = new HashSet<string>();
                foreach (var row in _tables[SceneTable].Rows)
                {
                    if (!Unique(listed, SceneTable, row, row["scene"])) continue;
                    var scene = _scenario.FindScene(row["scene"]);
                    Reference(scene != null, SceneTable, row, "scene", row["scene"]);
                    if (scene == null) continue;
                    var first = scene.Groups.SelectMany(g => g.Commands).Where(c => c.File == VnScenarioLoader.ScenarioFile).Min(c => c.Row);
                    if (row["Scenario 행"] != first.ToString() || row["순번 수"] != scene.Groups.Count.ToString())
                        Error("invest.scene", SceneTable, row, "시작 행이나 순번 수가 Scenario와 다릅니다.", scene.Id);
                }
                foreach (var id in _scenes.Where(s => !listed.Contains(s))) Error("invest.scene", SceneTable, null, "장면표에 없는 장면입니다.", id);
            }

            // ---- Hand-made tables ----

            private void ReadCalls()
            {
                var orders = new HashSet<string>();
                var rows = new List<(SceneCall call, int order, CsvRow row)>();
                foreach (var row in _tables[Calls].Rows)
                {
                    var call = new SceneCall { Action = row["action"], Key = row["key"], Scene = row["scene"] };
                    if (!int.TryParse(row["order"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var order) || order < 1)
                        Error("invest.number", Calls, row, "order는 1 이상의 정수여야 합니다.");
                    Unique(orders, Calls, row, $"{call.Action}/{call.Key}/{row["order"]}");
                    Reference(_scenes.Contains(call.Scene), Calls, row, "scene", call.Scene);
                    if (!_calls.TryGetValue((call.Action, call.Key), out var source) || source["장면 순서 및 조건식"] != row["source"])
                        Error("invest.source", Calls, row, "원본 호출표의 문구가 바뀌었습니다. 이 행을 다시 확인하세요.", call.Scene);
                    call.All = Conditions(row, "all");
                    call.Any = Conditions(row, "any");
                    rows.Add((call, order, row));
                }
                Data.Calls.AddRange(rows.OrderBy(r => r.order).Select(r => r.call));

                var needed = new[] { CallAction.Intro, CallAction.Board, CallAction.DemonTalk }.Select(k => (CallAction.Progress, k))
                    .Concat(Data.Places.Select(p => (CallAction.FirstVisit, p.Id)).Where(_calls.ContainsKey));
                foreach (var key in needed)
                {
                    var converted = Data.Calls.Where(c => (c.Action, c.Key) == key).Select(c => c.Scene).ToList();
                    if (converted.Count == 0) Error("invest.calls", Calls, null, "이번 단계에 필요한 호출이 없습니다.", key.Item2);
                    else if (_calls.TryGetValue(key, out var source) && !converted.SequenceEqual(SceneIds(source["장면 순서 및 조건식"])))
                        Error("invest.calls", Calls, null, "호출표에 적힌 장면이나 순서와 다릅니다.", key.Item2);
                }
                var pending = _calls.Keys.Count(k => !Data.Calls.Exists(c => (c.Action, c.Key) == k));
                _report.Add(VnSeverity.Info, "invest.pending", CallTable, 0, $"참조만 검증하고 실행하지 않는 호출 {pending}건");
            }

            private CallCondition[] Conditions(CsvRow row, string column)
            {
                var result = new List<CallCondition>();
                foreach (var part in List(row[column], ";"))
                {
                    var m = Regex.Match(part, @"^(!?)(?:(has|played):(\w+)|visited>=(\d+))$");
                    if (!m.Success)
                    {
                        Error("invest.condition", Calls, row, $"'{column}' 열의 조건을 읽을 수 없습니다.");
                        continue;
                    }
                    var condition = new CallCondition { Negated = m.Groups[1].Length > 0, Id = m.Groups[3].Value };
                    if (m.Groups[4].Success)
                    {
                        condition.Kind = CallConditionKind.VisitedPlaces;
                        if (!int.TryParse(m.Groups[4].Value, out condition.Count) || condition.Count > Data.Places.Count)
                            Error("invest.condition", Calls, row, "장소 수보다 많은 방문을 요구합니다.");
                    }
                    else if (m.Groups[2].Value == "has")
                    {
                        condition.Kind = CallConditionKind.HasMemo;
                        Reference(IsMemo(condition.Id), Calls, row, column, condition.Id);
                    }
                    else
                    {
                        condition.Kind = CallConditionKind.PlayedScene;
                        Reference(_scenes.Contains(condition.Id), Calls, row, column, condition.Id);
                    }
                    result.Add(condition);
                }
                return result.ToArray();
            }

            private void ReadCues()
            {
                // Directions by the step they belong to. One step past the end means "after the last line".
                var directions = new List<(CsvRow row, VnGroup group)>();
                foreach (var row in _tables[Directions].Rows)
                {
                    var scene = _scenario.FindScene(row["scene"]);
                    if (scene == null)
                    {
                        // Rows about the whole chapter name a screen in Korean instead of a scene.
                        if (row["scene"].Length == 0 || Regex.IsMatch(row["scene"], @"^[\x00-\x7F]+$")) Reference(false, Directions, row, "scene", row["scene"]);
                        directions.Add((row, null));
                        continue;
                    }
                    var last = scene.Groups[scene.Groups.Count - 1].Step;
                    if (!int.TryParse(row["다음 순번"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var step)
                        || step != last + 1 && !scene.Groups.Exists(g => g.Step == step))
                        Error("invest.direction", Directions, row, "장면에 없는 순번입니다.", scene.Id);
                    directions.Add((row, scene.Groups.Find(g => g.Step == step)));
                }

                var applied = new HashSet<CsvRow>();
                var texts = new HashSet<string>();
                foreach (var row in _tables[Cues].Rows)
                {
                    if (!Unique(texts, Cues, row, row["text"])) continue;
                    if (row["view"] != "demon") Error("invest.cue", Cues, row, "알 수 없는 시점입니다.", row["view"]);
                    var lines = _scenario.AllGroups.Where(g => g.Say?.TextId == row["text"]).ToList();
                    if (lines.Count != 1)
                    {
                        Error("invest.cue", Cues, row, "이 대사를 쓰는 순번이 하나가 아닙니다.", row["text"]);
                        continue;
                    }
                    var match = directions.Where(d => d.group == lines[0] && d.row["연출 지시"] == row["source"]).ToList();
                    if (match.Count == 0) Error("invest.source", Cues, row, "원본 연출표의 문구나 순번이 바뀌었습니다. 이 행을 다시 확인하세요.", row["text"]);
                    applied.UnionWith(match.Select(m => m.row));
                    Data.DemonViewLines.Add(row["text"]);
                }
                // No view change in a scene that is played now may be forgotten.
                foreach (var (row, group) in directions)
                    if (!applied.Contains(row) && row["연출 지시"].Contains(ViewDirection) && Data.Calls.Exists(c => c.Scene == row["scene"])
                        && !(group?.Say != null && texts.Contains(group.Say.TextId)))
                        Error("invest.cue", Directions, row, "시점 전환 지시가 변환표에 없습니다.", row["scene"]);
                Data.PendingDirections = directions.Count - applied.Count;
                _report.Add(VnSeverity.Info, "invest.directions", Directions, 0, $"아직 적용하지 않은 연출 {Data.PendingDirections}건 (전체 {directions.Count}건)");
            }
        }
    }
}
