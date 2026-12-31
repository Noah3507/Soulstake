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
        public const string Calls = "Calls", Cues = "Cues", Chapter = "Chapter", Lines = "Lines";

        /// <summary>Planning tables besides Scenario, String and Character.</summary>
        public static readonly string[] SourceTables =
        {
            Rules, Places, People, Memos, Contradictions, Rebuttals, DemonLines, Spots, CallTable, SceneTable, Directions
        };

        private static readonly Dictionary<string, MemoSource> MemoSources = new Dictionary<string, MemoSource>
        {
            ["시작"] = MemoSource.Start, ["조사"] = MemoSource.Search, ["심문"] = MemoSource.Testimony, ["반론"] = MemoSource.Rebuttal
        };
        /// <summary>Marks a direction that needs a view change before its line.</summary>
        private const string ViewDirection = "시점:";
        /// <summary>Rows of the call table about the view instead of a call.</summary>
        private const string ViewCall = "시점";
        /// <summary>Instead of a place: a contradiction answered wherever the detective is.</summary>
        private const string Immediately = "즉시";

        public static readonly string[] LocalTables = { Calls, Cues, Chapter, Lines };

        private static readonly Dictionary<string, string[]> Columns = new Dictionary<string, string[]>
        {
            [Rules] = new[] { "키", "값", "단위" },
            [Places] = new[] { "장소 ID", "장소", "가로 비율", "세로 비율", "실", "인접 칸", "첫 방문" },
            [People] = new[] { "인물 키", "표시 이름", "장소", "성격", "접근법", "심문 순서", "용의자", "Character" },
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
            [Chapter] = new[] { "key", "value" },
            [Lines] = new[] { "text", "all", "speaker", "ko", "source_speaker", "source" }
        };

        /// <summary>Names of the approaches in the table of people. Also shown on the buttons.</summary>
        public static readonly IReadOnlyDictionary<Approach, string> ApproachNames = new Dictionary<Approach, string>
        {
            [Approach.Listen] = "경청하기", [Approach.Recall] = "기억해 주기", [Approach.Ask] = "부탁하기", [Approach.Share] = "내 이야기 하기"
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
                ReadContradictions();
                ReadRebuttals();
                CheckMemoSources();
                CheckLinkedScenes();
                CheckSceneTable();
                ReadChapter();
                ReadCalls();
                CheckDeductionCalls();
                ReadCues();
                ReadLines();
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
            private bool IsPerson(string id) => Data.FindPerson(id) != null;
            private bool IsSpot(string id) => Data.FindSpot(id) != null;

            /// <summary>One name of an enum value. Enum.TryParse alone would also accept numbers and lists.</summary>
            private static bool Named<T>(string cell, out T value) where T : struct =>
                Enum.TryParse(cell, true, out value) && string.Equals(value.ToString(), cell, StringComparison.OrdinalIgnoreCase);

            // ---- Tables used now ----

            private void ReadRules()
            {
                var keys = new HashSet<string>();
                foreach (var row in _tables[Rules].Rows)
                {
                    if (!Unique(keys, Rules, row, row["키"])) continue;
                    if (row["키"] == "favorMax" && !(int.TryParse(row["값"], NumberStyles.None, CultureInfo.InvariantCulture, out Data.MaxFavor) && Data.MaxFavor >= 1))
                        Error("invest.rule", Rules, row, "최대 호감도는 1 이상의 정수여야 합니다.", "favorMax");
                    if (row["키"] != "segments") continue;
                    if (Number(Rules, row, "값", out var segments) && segments >= 1 && segments == (int)segments) Data.MaxIncense = (int)segments * 2;
                    else Error("invest.rule", Rules, row, "향의 마디 수는 1 이상의 정수여야 합니다.", "segments");
                }
                Data.ContradictionWin = Change("contraWin");
                Data.ContradictionLose = Change("contraLose");
                Data.BetLose = Change("betLose");
                if (!keys.Contains("segments")) Error("invest.rule", Rules, null, "향의 마디 수가 없습니다.", "segments");
                if (!keys.Contains("favorMax")) Error("invest.rule", Rules, null, "최대 호감도가 없습니다.", "favorMax");
            }

            /// <summary>An amount of incense in half segments.</summary>
            private int Change(string key)
            {
                var row = _tables[Rules].Rows.FirstOrDefault(r => r["키"] == key);
                if (row != null && int.TryParse(row["값"], NumberStyles.None, CultureInfo.InvariantCulture, out var amount) && amount >= 1 && amount <= Data.MaxIncense) return amount;
                Error("invest.rule", Rules, row, "판정의 향 증감은 1 이상, 향 전체 이하의 정수여야 합니다. 단위는 반 마디입니다.", key);
                return 0;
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
                    if (row["실"].Length > 0 && !Named(row["실"], out place.Thread))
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
                    var memo = new InvestigationMemo
                    {
                        Id = row["ID"], PlaceId = row["장소"], SpeakerId = row["화자"].Length > 0 ? row["화자"] : null, Text = row["내용"],
                        Needs = List(row["필요 메모"]), NeedsSolved = List(row["선행 모순"]), About = List(row["관련 인물"]), Clears = List(row["배제"])
                    };
                    Data.Memos.Add(memo);
                    if (!MemoSources.TryGetValue(row["획득"], out memo.Source)) Error("invest.memo", Memos, row, "알 수 없는 획득 방법입니다.", row["ID"]);
                    if (!Named(row["유형"], out memo.Kind)) Error("invest.memo", Memos, row, "알 수 없는 메모 유형입니다.", row["ID"]);
                    if (string.IsNullOrWhiteSpace(memo.Text)) Error("invest.memo", Memos, row, "내용이 비어 있습니다.", row["ID"]);
                    if (row["호감"].Length == 0 && memo.Source != MemoSource.Testimony) continue;
                    if (!int.TryParse(row["호감"], NumberStyles.None, CultureInfo.InvariantCulture, out memo.Favor) || memo.Favor > Data.MaxFavor)
                        Error("invest.favor", Memos, row, "호감은 0부터 최대 호감도까지의 정수여야 합니다.", row["ID"]);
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
                    foreach (var id in List(row["심문 순서"], "→"))
                    {
                        Reference(IsMemo(id), People, row, "심문 순서", id);
                        var memo = _tables[Memos].Rows.FirstOrDefault(r => r["ID"] == id);
                        if (memo != null && memo["화자"] != row["인물 키"])
                            Error("invest.testimony", People, row, "다른 인물의 증언이 심문 순서에 있습니다.", id);
                    }
                    var person = new InvestigationPerson
                    {
                        Id = row["인물 키"], Name = row["표시 이름"], PlaceId = row["장소"], Temper = row["성격"], Testimonies = List(row["심문 순서"], "→"), Suspect = row["용의자"] == "O"
                    };
                    Data.People.Add(person);
                    if (row["용의자"].Length > 0 && !person.Suspect) Error("invest.person", People, row, "용의자 열은 O이거나 비어 있어야 합니다.", person.Id);
                    var likes = List(row["접근법"], "/");
                    if (likes.Any(l => !ApproachNames.Values.Contains(l)) || likes.Distinct().Count() != likes.Length)
                        Error("invest.approach", People, row, "알 수 없거나 겹치는 접근법입니다.", person.Id);
                    else person.Likes = likes.Select(l => ApproachNames.First(n => n.Value == l).Key).ToArray();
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
                {
                    if (!Unique(new HashSet<string>(values.Keys), Chapter, row, row["key"])) continue;
                    values[row["key"]] = row;
                    ReadChapterOption(row);
                }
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

            /// <summary>Optional rows for what the original tables leave out.</summary>
            private void ReadChapterOption(CsvRow row)
            {
                const string screen = "screen.";
                var key = row["key"];
                var value = row["value"];
                if (key == "no_approach")
                {
                    // Answers that start without the line of the approach.
                    foreach (var id in List(value, ";"))
                    {
                        Reference(_calls.Any(c => c.Key.Item1 == CallAction.Talk && SceneIds(c.Value["장면 순서 및 조건식"]).Contains(id)), Chapter, row, "value", id);
                        Data.ScenesWithoutApproach.Add(id);
                    }
                }
                else if (key.StartsWith(screen))
                {
                    // screen.<spot> puts a spot on another screen of its place, screen.<place> names the main one.
                    key = key.Substring(screen.Length);
                    if (value.Length == 0) Error("invest.chapter", Chapter, row, "화면 이름이 비어 있습니다.", key);
                    else if (IsSpot(key)) Data.FindSpot(key).Screen = value;
                    else if (IsPlace(key)) Data.MainScreens[key] = value;
                    else Reference(false, Chapter, row, "key", key);
                }
                else if (key == "demon_named")
                {
                    Reference(_scenes.Contains(value), Chapter, row, "value", value);
                    Data.RevealScene = value;
                }
                else if (key == "end_label") Data.EndLabel = value;
                else if (key == "miss_person")
                {
                    Reference(Data.People.Exists(p => p.Id == value && p.Suspect), Chapter, row, "value", value);
                    Data.MissPerson = value;
                }
                else if (key != "chapter" && key != "detective" && key != "shadow") Error("invest.chapter", Chapter, row, "알 수 없는 챕터 설정입니다.", key);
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
                        Reference(IsSpot(m.Groups[1].Value + "_" + m.Groups[2].Value), CallTable, row, "seen", m.Groups[1].Value + "_" + m.Groups[2].Value);
                    foreach (Match m in Regex.Matches(cell, @"told\('([^']*)'\)")) Reference(_scenes.Contains(m.Groups[1].Value), CallTable, row, "told", m.Groups[1].Value);
                    foreach (Match m in Regex.Matches(cell, SceneFunction)) Reference(_scenes.Contains(m.Groups[1].Value), CallTable, row, "장면 함수", m.Groups[1].Value);
                    foreach (var id in EveryMemo(cell)) Reference(IsMemo(id), CallTable, row, "every", id);
                    foreach (var id in SceneIds(cell))
                    {
                        Reference(_scenes.Contains(id), CallTable, row, "장면 순서 및 조건식", id);
                        called.Add(id);
                    }
                    // An expression that is neither known nor a scene must not pass unnoticed.
                    foreach (Match m in Regex.Matches(Regex.Replace(Regex.Replace(cell, SceneFunction, ""), MemoList, ""), @"(\w+)\("))
                        if (m.Groups[1].Value != "has" && m.Groups[1].Value != "seen" && m.Groups[1].Value != "told")
                            _report.Add(VnSeverity.Warning, "invest.expression", CallTable, row.Number, "뜻이 확인되지 않은 조건식입니다.", id: m.Groups[1].Value);
                }
                foreach (var id in _scenes.Where(s => !called.Contains(s)))
                    _report.Add(VnSeverity.Warning, "invest.uncalled", CallTable, 0, "호출표에서 부르지 않는 장면입니다.", id);
            }

            /// <summary>A scene ID written like a function: that scene has been played.</summary>
            private const string SceneFunction = @"(?<![\w'.])(\w+_\w+)\(\)";
            /// <summary>Every memo of a list is in the notebook. No other use of a list is known.</summary>
            private const string MemoList = @"\[((?: *'[^']*' *,?)+)\]\.every\(has\)";

            private static IEnumerable<string> EveryMemo(string cell) =>
                Regex.Matches(cell, MemoList).Cast<Match>().SelectMany(m => Regex.Matches(m.Groups[1].Value, "'([^']*)'").Cast<Match>()).Select(m => m.Groups[1].Value);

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
                var ids = new HashSet<string>();
                foreach (var row in _tables[Spots].Rows)
                {
                    var id = row["장소"] + "_" + row["번호"];
                    Unique(ids, Spots, row, id);
                    Reference(IsPlace(row["장소"]), Spots, row, "장소", row["장소"]);
                    if (row["메모"].Length > 0) Reference(IsMemo(row["메모"]), Spots, row, "메모", row["메모"]);
                    if (string.IsNullOrWhiteSpace(row["대상"])) Error("invest.name", Spots, row, "조사 대상의 이름이 비어 있습니다.", id);
                    var rect = List(row["좌표 및 크기"], ",").Select(v => int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : -1).ToArray();
                    if (rect.Length != 4 || rect.Any(n => n < 0) || rect[2] == 0 || rect[3] == 0)
                    {
                        Error("invest.number", Spots, row, "좌표 및 크기는 0 이상의 정수 4개여야 하고 크기는 0일 수 없습니다.", id);
                        continue;
                    }
                    Data.Spots.Add(new InvestigationSpot
                    {
                        Id = id, PlaceId = row["장소"], Name = row["대상"], MemoId = row["메모"].Length > 0 ? row["메모"] : null, X = rect[0], Y = rect[1], Width = rect[2], Height = rect[3]
                    });
                }
            }

            private void CheckLinkedScenes()
            {
                // And back: a call for something that does not exist would never run, and nobody would notice.
                foreach (var ((action, key), row) in _calls.Select(c => (c.Key, c.Value)))
                {
                    bool exists;
                    if (action == CallAction.FirstVisit) exists = IsPlace(key);
                    else if (action == CallAction.Examine) exists = IsSpot(key);
                    else if (action == CallAction.Testimony) exists = Data.People.Exists(p => p.Testimonies.Contains(key));
                    else if (action == CallAction.Approach) exists = ApproachNames.Keys.Any(a => CallAction.Key(a) == key);
                    else if (action == CallAction.Refusal) exists = Data.People.Exists(p => p.HasFavor && p.Id == key);
                    else if (action == CallAction.Talk) exists = TalkKeys().Contains(key);
                    else if (action == CallAction.Contradiction) exists = _tables[Contradictions].Rows.Any(r => r["주장"] == key);
                    else if (action == CallAction.Accusation || action == CallAction.Declaration) exists = Data.People.Exists(p => p.Id == key && p.Suspect);
                    else if (action == CallAction.Progress && CallAction.FirstProofMemo(key) != null)
                        exists = Data.Rebuttals.Exists(r => r.Kind == RebuttalKind.All && r.Proofs.Contains(CallAction.FirstProofMemo(key)));
                    else if (action == CallAction.Rebuttal) exists = _tables[Rebuttals].Rows.Any(r => r["반론 ID"] == key);
                    else continue;
                    Reference(exists, CallTable, row, "키", key);
                }
                foreach (var row in _tables[Places].Rows) SameCall(Places, row, "첫 방문", CallAction.FirstVisit, row["장소 ID"]);
                foreach (var row in _tables[Spots].Rows) SameCall(Spots, row, "연결 장면", CallAction.Examine, row["장소"] + "_" + row["번호"]);
                foreach (var row in _tables[Contradictions].Rows) SameCall(Contradictions, row, "반박 후 장면", CallAction.Contradiction, row["주장"]);
                foreach (var row in _tables[Rebuttals].Rows) SameCall(Rebuttals, row, "승리 후 장면", CallAction.Rebuttal, row["반론 ID"]);
            }

            private IEnumerable<string> TalkKeys() =>
                Data.People.Where(p => p.HasFavor).SelectMany(p => Enumerable.Range(1, Data.MaxFavor).Select(n => CallAction.TalkKey(p.Id, n)));

            /// <summary>Every memo to be found lies at exactly one spot, and every testimony is told exactly once.</summary>
            private void CheckMemoSources()
            {
                void Check(string table, MemoSource source, List<string> given)
                {
                    foreach (var memo in Data.Memos)
                    {
                        var count = given.Count(id => id == memo.Id);
                        if (count != (memo.Source == source ? 1 : 0)) Error("invest.source_count", table, null, "메모의 획득 방법과 이 표가 일대일로 맞지 않습니다.", memo.Id);
                    }
                }
                Check(Spots, MemoSource.Search, Data.Spots.Where(s => s.MemoId != null).Select(s => s.MemoId).ToList());
                Check(People, MemoSource.Testimony, Data.People.SelectMany(p => p.Testimonies).ToList());
                foreach (var memo in Data.People.Where(p => !p.HasFavor).SelectMany(p => p.Testimonies).Select(Data.FindMemo).Where(m => m != null && m.Favor > 0))
                    Error("invest.favor", Memos, null, "접근법이 없는 인물의 증언은 호감을 요구할 수 없습니다.", memo.Id);
            }

            private void CheckMemoReferences()
            {
                foreach (var row in _tables[Memos].Rows)
                {
                    foreach (var column in new[] { "필요 메모", "선행 모순", "반박 대상" })
                        foreach (var id in List(row[column])) Reference(IsMemo(id), Memos, row, column, id);
                    foreach (var column in new[] { "화자", "관련 인물", "증명", "배제" })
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
                    if (row["장면 장소"] != Immediately) Reference(IsPlace(row["장면 장소"]), Contradictions, row, "장면 장소", row["장면 장소"]);
                }
            }

            /// <summary>The table of memos names the same pairs from the side of the proof, and both must agree.</summary>
            private void ReadContradictions()
            {
                foreach (var row in _tables[Contradictions].Rows)
                {
                    var claim = Data.FindMemo(row["주장"]);
                    var proof = Data.FindMemo(row["반증"]);
                    if (claim == null || proof == null) continue;
                    if (!InvestigationRules.IsClaim(claim)) Error("invest.contradiction", Contradictions, row, "주장이나 동기가 아닌 메모는 짚을 수 없습니다.", claim.Id);
                    if (claim == proof) Error("invest.contradiction", Contradictions, row, "주장이 자기 자신을 뒤집을 수 없습니다.", claim.Id);
                    if (!Refuted(proof.Id).Contains(claim.Id)) Error("invest.contradiction", Contradictions, row, "메모 표의 '반박 대상'에 없는 쌍입니다.", claim.Id);
                    Data.Contradictions.Add(new InvestigationContradiction { Claim = claim.Id, Proof = proof.Id, PlaceId = row["장면 장소"] == Immediately ? null : row["장면 장소"] });
                }
                foreach (var row in _tables[Memos].Rows)
                    foreach (var claim in Refuted(row["ID"]).Where(c => IsMemo(c) && !Data.Contradictions.Exists(x => x.Claim == c && x.Proof == row["ID"])))
                        Error("invest.contradiction", Memos, row, "'반박 대상' 열의 쌍이 모순 표에 없습니다.", claim);
            }

            private string[] Refuted(string proof) => List(_tables[Memos].Rows.First(r => r["ID"] == proof)["반박 대상"]);

            private void ReadRebuttals()
            {
                const string code = "invest.rebuttal";
                var ids = new HashSet<string>();
                var targets = new HashSet<(RebuttalStage, string)>();
                foreach (var row in _tables[Rebuttals].Rows)
                {
                    void Wrong(string message) => Error(code, Rebuttals, row, message, row["반론 ID"]);
                    if (!Unique(ids, Rebuttals, row, row["반론 ID"])) continue;
                    var rebuttal = new InvestigationRebuttal { Id = row["반론 ID"], Text = row["발언"], Proofs = List(row["제출 메모"]), Target = row["대상"] == "*" ? null : row["대상"] };
                    foreach (var column in new[] { "제출 메모", "지원" })
                        foreach (var id in List(row[column])) Reference(IsMemo(id), Rebuttals, row, column, id);
                    if (!Named(row["단계"], out rebuttal.Stage))
                    {
                        Wrong("알 수 없는 반론 단계입니다.");
                        continue;
                    }
                    if (row["방식"] == "택일") rebuttal.Kind = RebuttalKind.Any;
                    else if (row["방식"] == "전부") rebuttal.Kind = RebuttalKind.All;
                    else if (row["방식"] == "오지목") rebuttal.Kind = RebuttalKind.Wrong;
                    else Wrong("알 수 없는 제출 방식입니다.");
                    var proofs = rebuttal.Proofs.Length;
                    if (proofs != rebuttal.Proofs.Distinct().Count()) Wrong("제출 메모가 겹칩니다.");
                    if (rebuttal.Kind == RebuttalKind.Wrong ? proofs > 0 : proofs < (rebuttal.Kind == RebuttalKind.All ? 2 : 1)) Wrong("제출 방식과 제출 메모가 맞지 않습니다.");
                    if (string.IsNullOrWhiteSpace(rebuttal.Text)) Wrong("발언이 비어 있습니다.");
                    if (rebuttal.Target == null && rebuttal.Normal) Wrong("메모로 푸는 반론에는 정해진 대상이 있어야 합니다.");
                    if (rebuttal.Target != null) Reference(Targets(rebuttal.Stage).Contains(rebuttal.Target), Rebuttals, row, "대상", rebuttal.Target);
                    // Several rebuttals may ask about the same person or motive. A place is announced once, so it has one.
                    var again = !targets.Add((rebuttal.Stage, rebuttal.Target));
                    if (again && (!rebuttal.Normal || rebuttal.Stage == RebuttalStage.Where || !Data.Rebuttals.Find(r => r.Stage == rebuttal.Stage && r.Target == rebuttal.Target).Normal))
                        Wrong("같은 대상의 반론이 겹칩니다.");
                    var support = List(row["지원"]);
                    if (support.Length > 0)
                    {
                        rebuttal.Support = support[0];
                        if (support.Length > 1 || !rebuttal.Proofs.Contains(support[0]) || Data.FindMemo(support[0])?.Source != MemoSource.Rebuttal)
                            Wrong("지원 메모는 이 반론에 제출하는 메모 한 장이고 획득 방법이 '반론'이어야 합니다.");
                    }
                    Data.Rebuttals.Add(rebuttal);
                }
                CheckSolution(code);
            }

            private IEnumerable<string> Targets(RebuttalStage stage) =>
                stage == RebuttalStage.Who ? Data.People.Where(p => p.Suspect).Select(p => p.Id)
                    : stage == RebuttalStage.Why ? Data.Memos.Where(m => m.Kind == MemoKind.Motive).Select(m => m.Id) : Data.Places.Select(p => p.Id);

            /// <summary>
            /// There is one culprit and one motive, the table of memos names the same ones, and whatever the player may
            /// choose is answered. The answer itself is not kept: nothing that draws the screen may read it.
            /// </summary>
            private void CheckSolution(string code)
            {
                var normal = Data.Rebuttals.FindAll(r => r.Normal);
                if (!normal.Select(r => r.Stage).SequenceEqual(normal.Select(r => r.Stage).OrderBy(s => s))) Error(code, Rebuttals, null, "반론은 범인, 동기, 장소 순서여야 합니다.");
                foreach (RebuttalStage stage in Enum.GetValues(typeof(RebuttalStage)))
                {
                    var asked = normal.Where(r => r.Stage == stage && r.Target != null).Select(r => r.Target).Distinct().ToList();
                    if (stage == RebuttalStage.Where ? asked.Count == 0 : asked.Count != 1) Error(code, Rebuttals, null, "사건의 답이 한 사람, 한 동기, 하나 이상의 장소가 아닙니다.", stage.ToString());
                    var named = stage == RebuttalStage.Who ? _tables[Memos].Rows.SelectMany(r => List(r["증명"]))
                        : stage == RebuttalStage.Why ? _tables[Memos].Rows.Where(r => r["동기 정답"].Length > 0).Select(r => r["ID"]) : asked;
                    if (!new HashSet<string>(named).SetEquals(asked)) Error(code, Memos, null, "메모 표와 반론 표의 답이 다릅니다.", stage.ToString());
                    foreach (var target in Targets(stage))
                        if (!Data.Rebuttals.Exists(r => r.Stage == stage && (r.Target == target || r.Target == null))) Error(code, Rebuttals, null, "고를 수 있는 대상에 반론이 없습니다.", target);
                }
                var supported = Data.Rebuttals.Where(r => r.Support != null).ToList();
                if (supported.Count > 1) Error(code, Rebuttals, null, "지원 장면이 하나이므로 지원 반론도 하나여야 합니다.");
                foreach (var memo in Data.Memos.Where(m => m.Source == MemoSource.Rebuttal && !supported.Exists(r => r.Support == m.Id)))
                    Error("invest.source_count", Rebuttals, null, "반론에서 얻는 메모를 주는 반론이 없습니다.", memo.Id);
                foreach (var rebuttal in supported)
                    if (normal.TakeWhile(r => r != rebuttal).Any(r => r.Proofs.Contains(rebuttal.Support) && (r.Kind == RebuttalKind.All || r.Proofs.Length == 1)))
                        Error(code, Rebuttals, null, "지원 메모를 받기 전의 반론이 그 메모를 요구합니다.", rebuttal.Id);
            }

            /// <summary>
            /// A call counts as over once its last scene has played, whatever else has become true by then. So the last
            /// scene must always play and belong to this call alone. The ending, which belongs to no rebuttal, is not counted.
            /// </summary>
            private void CheckDeductionCalls()
            {
                foreach (var key in _calls.Keys.Where(k => k.Item1 == CallAction.Accusation || k.Item1 == CallAction.Declaration || k.Item1 == CallAction.Rebuttal
                                                          || k == (CallAction.Progress, CallAction.Rescue) || CallAction.FirstProofMemo(k.Item2) != null))
                {
                    var last = DeductionRules.LastScene(Data, key.Item1, key.Item2);
                    if (last == null || last.All.Length + last.Any.Length > 0) Error("invest.calls", CallTable, _calls[key], "조건 없이 재생하는 장면으로 끝나야 하는 호출입니다.", key.Item2);
                    if (last != null && Data.Calls.Exists(c => c.Scene == last.Scene && (c.Action, c.Key) != key))
                        Error("invest.calls", CallTable, _calls[key], "마지막 장면을 다른 호출과 함께 쓸 수 없는 호출입니다.", key.Item2);
                }
                var first = Data.Rebuttals.Where(r => r.Kind == RebuttalKind.All).SelectMany(r => r.Proofs).ToList();
                if (first.Count != first.Distinct().Count()) Error("invest.calls", Rebuttals, null, "첫 제출의 장면은 메모마다 하나이므로 '전부' 반론끼리 메모를 함께 쓸 수 없습니다.");
                if (string.IsNullOrWhiteSpace(Data.EndLabel)) Error("invest.chapter", Chapter, null, "끝 화면의 제목이 없습니다.", "end_label");
                if (Data.Calls.Exists(c => c.Action == CallAction.Progress && c.Key == CallAction.Victory && c.All.Length + c.Any.Length > 0))
                    Error("invest.calls", CallTable, null, "결말은 조건 없이 재생해야 합니다.", CallAction.Victory);
                if ((Data.MissPerson != null) != _calls.ContainsKey((CallAction.Progress, CallAction.Miss)))
                    Error("invest.calls", Chapter, null, "전용 오지목 장면과 그 인물이 함께 있어야 합니다.", "miss_person");
                if (Data.MissPerson != null && Data.Rebuttals.Exists(r => r.Normal && r.Target == Data.MissPerson))
                    Error("invest.chapter", Chapter, null, "전용 오지목 장면의 인물에게 메모로 푸는 반론이 있습니다.", "miss_person");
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
                    if (!CallAction.IsActive(call.Action, call.Key)) Error("invest.calls", Calls, row, "이번 단계에서 실행하지 않는 호출입니다.", call.Key);
                    if (!int.TryParse(row["order"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var order) || order < 1)
                        Error("invest.number", Calls, row, "order는 1 이상의 정수여야 합니다.");
                    Unique(orders, Calls, row, $"{call.Action}/{call.Key}/{row["order"]}");
                    Reference(_scenes.Contains(call.Scene), Calls, row, "scene", call.Scene);
                    if (!_calls.TryGetValue((call.Action, call.Key), out var source) || source["장면 순서 및 조건식"] != row["source"])
                        Error("invest.source", Calls, row, "원본 호출표의 문구가 바뀌었습니다. 이 행을 다시 확인하세요.", call.Scene);
                    call.All = Conditions(Calls, row, "all");
                    call.Any = Conditions(Calls, row, "any");
                    rows.Add((call, order, row));
                }
                Data.Calls.AddRange(rows.OrderBy(r => r.order).Select(r => r.call));

                var needed = new[] { CallAction.Intro, CallAction.Board, CallAction.DemonTalk, CallAction.Later, CallAction.Defeat, CallAction.Victory, CallAction.Fail }.Select(k => (CallAction.Progress, k))
                    .Concat(Data.Rebuttals.Where(r => r.Normal).Select(r => (CallAction.Rebuttal, r.Id)))
                    .Concat(Data.Rebuttals.Where(r => r.Kind == RebuttalKind.All).SelectMany(r => r.Proofs).Select(m => (CallAction.Progress, CallAction.FirstProofKey(m))))
                    .Concat(Data.Rebuttals.Where(r => r.Support != null).Select(r => (CallAction.Progress, CallAction.Rescue)))
                    .Concat(Data.Spots.Select(s => (CallAction.Examine, s.Id)))
                    .Concat(Data.People.SelectMany(p => p.Testimonies).Select(m => (CallAction.Testimony, m)))
                    .Concat(ApproachNames.Keys.Select(a => (CallAction.Approach, CallAction.Key(a))))
                    .Concat(Data.Contradictions.Select(c => (CallAction.Contradiction, c.Claim)))
                    .Concat(TalkKeys().Select(k => (CallAction.Talk, k)))
                    .Concat(Data.People.Where(p => p.HasFavor).Select(p => (CallAction.Refusal, p.Id)));
                foreach (var key in needed.Where(k => !_calls.ContainsKey(k))) Error("invest.calls", CallTable, null, "이번 단계에 필요한 호출이 없습니다.", key.Item2);
                foreach (var pair in _calls.Where(c => CallAction.IsActive(c.Key.Item1, c.Key.Item2))) CompleteCall(pair.Key, pair.Value);
                var pending = _calls.Keys.Count(k => !Data.Calls.Exists(c => (c.Action, c.Key) == k));
                _report.Add(VnSeverity.Info, "invest.pending", CallTable, 0, $"참조만 검증하고 실행하지 않는 호출 {pending}건");
            }

            /// <summary>
            /// A cell with nothing but scenes is read as it is. Anything else must have been converted by hand, and the
            /// conversion must name the same scenes and the same conditions.
            /// </summary>
            private void CompleteCall((string, string) key, CsvRow row)
            {
                var cell = row["장면 순서 및 조건식"];
                var plain = cell.Split('→').Select(s => s.Trim()).ToList();
                var isPlain = plain.All(_scenes.Contains) && plain.Distinct().Count() == plain.Count;
                var converted = Data.Calls.Where(c => (c.Action, c.Key) == key).ToList();
                if (converted.Count == 0)
                {
                    if (isPlain) Data.Calls.AddRange(plain.Select(s => new SceneCall { Action = key.Item1, Key = key.Item2, Scene = s }));
                    else Error("invest.calls", CallTable, row, "조건이 있는 호출이 변환표에 없습니다.", key.Item2);
                    return;
                }
                if (!converted.Select(c => c.Scene).SequenceEqual(isPlain ? plain : SceneIds(cell)))
                    Error("invest.calls", Calls, null, "호출표에 적힌 장면이나 순서와 다릅니다.", key.Item2);
                var conditions = converted.SelectMany(c => c.All.Concat(c.Any)).ToList();
                if (!new HashSet<string>(conditions.Select(Name)).SetEquals(SourceConditions(cell)))
                    Error("invest.conditions", Calls, null, "호출표에 적힌 조건과 다릅니다.", key.Item2);
                // Scenes are decided before the action changes anything. The prototype did it the other way around, so
                // a condition on what the action itself gives would silently mean something else here.
                var gives = key.Item1 == CallAction.Testimony ? new[] { "has:" + key.Item2 }
                    : key.Item1 == CallAction.Examine ? new[] { "seen:" + key.Item2, "has:" + Data.FindSpot(key.Item2)?.MemoId } : Array.Empty<string>();
                if (conditions.Exists(c => gives.Contains(Name(c))))
                    Error("invest.unsupported", Calls, null, "이 행동이 직접 바꾸는 상태를 조건으로 쓰는 호출은 지원하지 않습니다.", key.Item2);
            }

            /// <summary>The condition without its negation, as it is written in the table.</summary>
            private static string Name(CallCondition c) =>
                c.Kind == CallConditionKind.HasMemo ? "has:" + c.Id : c.Kind == CallConditionKind.PlayedScene ? "played:" + c.Id
                    : c.Kind == CallConditionKind.ExaminedSpot ? "seen:" + c.Id : "visited>=" + c.Count;

            private static IEnumerable<string> SourceConditions(string cell) =>
                Regex.Matches(cell, @"(has|told)\('([^']*)'\)").Cast<Match>().Select(m => (m.Groups[1].Value == "has" ? "has:" : "played:") + m.Groups[2].Value)
                    .Concat(Regex.Matches(cell, SceneFunction).Cast<Match>().Select(m => "played:" + m.Groups[1].Value))
                    .Concat(EveryMemo(cell).Select(id => "has:" + id))
                    .Concat(Regex.Matches(cell, @"seen\('([^']*)', *(\d+)\)").Cast<Match>().Select(m => $"seen:{m.Groups[1].Value}_{m.Groups[2].Value}"))
                    .Concat(Regex.Matches(cell, @"visited\.length *(?:<|>=) *(\d+)").Cast<Match>().Select(m => "visited>=" + m.Groups[1].Value));

            private CallCondition[] Conditions(string table, CsvRow row, string column)
            {
                var result = new List<CallCondition>();
                foreach (var part in List(row[column], ";"))
                {
                    var m = Regex.Match(part, @"^(!?)(?:(has|played|seen):(\w+)|visited>=(\d+))$");
                    if (!m.Success)
                    {
                        Error("invest.condition", table, row, $"'{column}' 열의 조건을 읽을 수 없습니다.");
                        continue;
                    }
                    var condition = new CallCondition { Negated = m.Groups[1].Length > 0, Id = m.Groups[3].Value };
                    if (m.Groups[4].Success)
                    {
                        condition.Kind = CallConditionKind.VisitedPlaces;
                        if (!int.TryParse(m.Groups[4].Value, out condition.Count) || condition.Count > Data.Places.Count)
                            Error("invest.condition", table, row, "장소 수보다 많은 방문을 요구합니다.");
                    }
                    else if (m.Groups[2].Value == "has")
                    {
                        condition.Kind = CallConditionKind.HasMemo;
                        Reference(IsMemo(condition.Id), table, row, column, condition.Id);
                    }
                    else if (m.Groups[2].Value == "seen")
                    {
                        condition.Kind = CallConditionKind.ExaminedSpot;
                        Reference(IsSpot(condition.Id), table, row, column, condition.Id);
                    }
                    else
                    {
                        condition.Kind = CallConditionKind.PlayedScene;
                        Reference(_scenes.Contains(condition.Id), table, row, column, condition.Id);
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
                var explained = new HashSet<VnCommand>();
                foreach (var row in _tables[Cues].Rows)
                {
                    if (!Unique(texts, Cues, row, row["text"])) continue;
                    if (row["view"] == "caption" || row["view"] == "place")
                    {
                        ReadHiddenCue(row, directions, explained, applied);
                        continue;
                    }
                    if (row["view"] != "demon") Error("invest.cue", Cues, row, "알 수 없는 시점입니다.", row["view"]);
                    var lines = _scenario.AllGroups.Where(g => g.Say?.TextId == row["text"]).ToList();
                    if (lines.Count != 1)
                    {
                        Error("invest.cue", Cues, row, "이 대사를 쓰는 순번이 하나가 아닙니다.", row["text"]);
                        continue;
                    }
                    var match = directions.Where(d => d.group == lines[0] && d.row["연출 지시"] == row["source"]).ToList();
                    var beside = HiddenBeside(lines[0]).Where(c => _scenario.Strings[c.TextId] == row["source"]).ToList();
                    // The call table states the same rule once for every line the demon says during the investigation.
                    var general = _calls.Any(c => c.Key.Item1 == ViewCall && c.Value["장면 순서 및 조건식"] == row["source"]);
                    if (match.Count == 0 && beside.Count == 0 && !general)
                        Error("invest.source", Cues, row, "원본 연출표, 호출표의 시점 규칙, 옆 순번의 숨긴 대사에 같은 문구가 없습니다. 원본이 바뀌었는지 이 행을 다시 확인하세요.", row["text"]);
                    explained.UnionWith(beside);
                    applied.UnionWith(match.Select(m => m.row));
                    Data.DemonViewLines.Add(row["text"]);
                }
                // No view change in a scene that is played now may be forgotten.
                foreach (var (row, group) in directions)
                    if (!applied.Contains(row) && row["연출 지시"].Contains(ViewDirection) && Data.Calls.Exists(c => c.Scene == row["scene"])
                        && !(group?.Say != null && texts.Contains(group.Say.TextId)))
                        Error("invest.cue", Directions, row, "시점 전환 지시가 변환표에 없습니다.", row["scene"]);
                // After the source is renumbered, an old staging row could hide a real line without anyone noticing.
                foreach (var hidden in _scenario.AllGroups.SelectMany(g => g.Commands).Where(c => c.Suppressed && !explained.Contains(c)))
                    _report.Add(VnSeverity.Warning, "invest.hidden", hidden.File, hidden.Row, "숨긴 대사가 연출 변환표의 근거로 쓰이지 않습니다. 실제 대사를 숨기지 않았는지 확인하세요.", id: hidden.TextId);
                Data.PendingDirections = directions.Count - applied.Count;
                _report.Add(VnSeverity.Info, "invest.directions", Directions, 0, $"아직 적용하지 않은 연출 {Data.PendingDirections}건 (전체 {directions.Count}건)");
            }

            /// <summary>
            /// Cues about a line that approved staging data hides. caption: it was the caption of the place, which the
            /// directions already have, and that one is shown instead without waiting for input. place: it announced the
            /// place of a rebuttal in a fixed order, which the game now does itself with the same speaker.
            /// </summary>
            private void ReadHiddenCue(CsvRow row, List<(CsvRow row, VnGroup group)> directions, HashSet<VnCommand> explained, HashSet<CsvRow> applied)
            {
                var hidden = _scenario.AllGroups.SelectMany(g => g.Commands.Select(c => (g, c))).Where(x => x.c.Type == VnCmd.Say && x.c.TextId == row["text"]).ToList();
                if (hidden.Count != 1 || !hidden[0].c.Suppressed || hidden[0].g.Say != null)
                {
                    Error("invest.cue", Cues, row, "승인된 비표시 대사 하나를 가리켜야 합니다.", row["text"]);
                    return;
                }
                var (group, line) = hidden[0];
                explained.Add(line);
                if (row["view"] == "place")
                {
                    if (_scenario.Strings[line.TextId] != row["source"]) Error("invest.source", Cues, row, "숨긴 대사의 문구가 바뀌었습니다. 이 행을 다시 확인하세요.", row["text"]);
                    if (Data.PlaceSpeaker != null && Data.PlaceSpeaker != line.Speaker) Error("invest.cue", Cues, row, "장소 안내의 화자가 서로 다릅니다.", row["text"]);
                    Data.PlaceSpeaker = line.Speaker;
                    return;
                }
                var match = directions.Where(d => d.group == group && d.row["종류"] == "place" && d.row["연출 지시"] == row["source"]).ToList();
                if (match.Count != 1)
                {
                    Error("invest.source", Cues, row, "원본 연출표의 같은 순번에 이 장소 자막이 없습니다. 이 행을 다시 확인하세요.", row["text"]);
                    return;
                }
                applied.Add(match[0].row);
                // What stands in brackets at the end describes the picture.
                group.Commands.Add(new VnCommand
                {
                    Type = VnCmd.Say, Speaker = VnScenario.Narrator, TextId = line.TextId, Style = VnTextStyle.Caption, AutoAdvance = true,
                    Text = Regex.Replace(row["source"], @"\s*\([^()]*\)$", ""), File = Cues, Row = row.Number
                });
            }

            /// <summary>Approved versions of single lines. Both the line and its speaker must still be the ones that were approved.</summary>
            private void ReadLines()
            {
                foreach (var row in _tables[Lines].Rows)
                {
                    var says = _scenario.AllGroups.Where(g => g.Say?.TextId == row["text"]).Select(g => g.Say).ToList();
                    if (says.Count != 1)
                    {
                        Error("invest.line", Lines, row, "이 대사를 쓰는 순번이 하나가 아닙니다.", row["text"]);
                        continue;
                    }
                    if (says[0].Speaker != row["source_speaker"] || _scenario.Strings[row["text"]] != row["source"])
                        Error("invest.source", Lines, row, "원본 대사나 화자가 바뀌었습니다. 이 행을 다시 확인하세요.", row["text"]);
                    Reference(row["speaker"] == VnScenario.Narrator || _scenario.Characters.ContainsKey(row["speaker"]), Lines, row, "speaker", row["speaker"]);
                    var conditions = Conditions(Lines, row, "all");
                    if (conditions.Length == 0 || string.IsNullOrWhiteSpace(row["ko"])) Error("invest.line", Lines, row, "조건이나 대사가 비어 있습니다.", row["text"]);
                    if (Data.LineVariants.Exists(v => v.TextId == row["text"])) Error("invest.duplicate", Lines, row, "같은 대사의 다른 표현이 겹칩니다.", row["text"]);
                    Data.LineVariants.Add(new LineVariant { TextId = row["text"], Speaker = row["speaker"], Text = row["ko"], All = conditions });
                }
            }

            /// <summary>
            /// Lines right before and after that approved staging data hides. A direction may have been entered as a line
            /// of its own next to the one it is about, and then that line is the source of the cue.
            /// </summary>
            private static IEnumerable<VnCommand> HiddenBeside(VnGroup group)
            {
                var groups = group.Scene.Groups;
                var at = groups.IndexOf(group);
                return new[] { at - 1, at + 1 }.Where(i => i >= 0 && i < groups.Count).SelectMany(i => groups[i].Commands)
                    .Where(c => c.Suppressed);
            }
        }
    }
}
