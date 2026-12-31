using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Soulstake.VisualNovel;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Soulstake.Investigation
{
    /// <summary>
    /// Review tool: where to start, which content, and hand-made states for conditions that are slow or impossible
    /// to reach by playing. Every hand-made state is marked on screen for as long as it lasts.
    /// </summary>
    public sealed class InvestigationReviewPanel : MonoBehaviour
    {
        [SerializeField] private InvestigationPlayer _player;
        [SerializeField] private InvestigationContent _sample;
        [Tooltip("Played before the chapter when the public sample is open.")]
        [SerializeField] private VnContent _samplePrologue;
        [SerializeField] private GameObject _panel;
        [SerializeField] private Button _openButton;
        [SerializeField] private RectTransform _list;
        [SerializeField] private Button _buttonTemplate;
        [SerializeField] private TMP_Text _infoTemplate;
        [SerializeField] private GameObject _notice;
        [SerializeField] private TMP_Text _noticeText;
        [SerializeField] private InputAction _toggleAction;

        private readonly List<GameObject> _items = new List<GameObject>();
        private VnReport _report = new VnReport();
        private Action _again;
        private TMP_Text _status;

        public InvestigationContent Content { get; private set; }
        /// <summary>Null when the content is broken.</summary>
        public InvestigationData Data { get; private set; }
        public VnReport Report => _report;
        /// <summary>Null when hidden.</summary>
        public string Notice => _notice.activeSelf ? _noticeText.text : null;

        private void OnEnable()
        {
            _toggleAction.performed += Toggle;
            _toggleAction.Enable();
        }

        private void OnDisable()
        {
            _toggleAction.performed -= Toggle;
            _toggleAction.Disable();
        }

        private void Start()
        {
            _openButton.onClick.AddListener(() =>
            {
                _player.Vn.BlockAdvanceThisFrame();
                Deselect();
                SetOpen(true);
            });
            foreach (var text in GetComponentsInChildren<TMP_Text>(true)) _player.Vn.UseFont(text);
            SetOpen(false);
            var local = InvestigationContent.LocalContentProvider?.Invoke();
            Open(local != null ? local : _sample);
        }

        private void Toggle(InputAction.CallbackContext context) => SetOpen(!_panel.activeSelf);

        public void SetOpen(bool open)
        {
            _panel.SetActive(open);
            _openButton.gameObject.SetActive(!open);
        }

        /// <summary>Loads and checks the content, then starts at the board. Broken data stops here with its report.</summary>
        public void Open(InvestigationContent content)
        {
            Content = content;
            _report = new VnReport();
            Data = content.Load(_report);
            foreach (var issue in _report.Issues)
            {
                if (issue.Severity == VnSeverity.Error) Debug.LogError(issue.ToString(), this);
                else if (issue.Severity == VnSeverity.Warning) Debug.LogWarning(issue.ToString(), this);
            }
            if (Data == null) _player.Stop("데이터 오류로 시작하지 않습니다. F1에서 원인을 확인하세요.");
            else StartAt(InvestigationStart.Board);
            Rebuild();
        }

        public void StartAt(InvestigationStart start) => Run(() => _player.StartGame(Data, Content.Scenes.Catalog, start));

        /// <summary>Chapter 0, or the visual novel sample, and then the opening.</summary>
        public void StartAtPrologue()
        {
            var content = Content == _sample ? _samplePrologue : VnContent.LocalContentProvider?.Invoke();
            var report = new VnReport();
            var prologue = content != null ? content.Load(VnStagingMode.Approved, report) : null;
            foreach (var issue in report.Issues.Where(i => i.Severity == VnSeverity.Error)) Debug.LogError(issue.ToString(), this);
            if (prologue == null) _player.Stop("앞 이야기의 데이터를 불러올 수 없습니다.");
            else Run(() => _player.StartGameAfter(prologue, content.Catalog, Data, Content.Scenes.Catalog));
        }

        public void Restart() => _again?.Invoke();

        private void Run(Action start)
        {
            _again = start;
            start();
        }

        // ---- Hand-made states ----

        /// <summary>Restarts at the board with a changed copy of the current state.</summary>
        public void StartWith(Action<InvestigationState> change)
        {
            var source = _player.Session != null && _player.Session.Data == Data ? _player.Session.State : InvestigationRules.NewState(Data, _player.Settings.Rules);
            var json = JsonUtility.ToJson(source);
            Run(() =>
            {
                var state = JsonUtility.FromJson<InvestigationState>(json);
                state.Request = new SceneRequest();
                change(state);
                _player.StartReview(Data, Content.Scenes.Catalog, state);
            });
        }

        public void ShadowOnDetective() => StartWith(s => s.Shadow = s.Detective);

        public void ShadowNextToDetective() => StartWith(s => s.Shadow = Data.FindPlace(s.Detective).Neighbours[0]);

        /// <summary>
        /// Forgets the visits and the special talk, then marks places as visited, first visits included, until the
        /// special talk needs this many more.
        /// </summary>
        public void VisitPlaces(int missing) => StartWith(s =>
        {
            var needed = TalkConditions().Where(c => c.Kind == CallConditionKind.VisitedPlaces).Select(c => c.Count).DefaultIfEmpty(0).Max() - missing;
            var replayed = Data.Calls.Where(c => c.Action == CallAction.FirstVisit || c.Key == CallAction.DemonTalk).Select(c => c.Scene).ToList();
            s.PlayedScenes.RemoveAll(replayed.Contains);
            s.Visited.Clear();
            s.Visited.Add(s.Detective);
            s.PlayedScenes.AddRange(InvestigationRules.Scenes(Data, s, CallAction.FirstVisit, s.Detective));
            foreach (var place in Data.Places.Select(p => p.Id).Where(p => !s.Visited.Contains(p)).ToList())
            {
                if (s.Visited.Count >= needed) break;
                s.Visited.Add(place);
                s.PlayedScenes.AddRange(InvestigationRules.Scenes(Data, s, CallAction.FirstVisit, place));
            }
        });

        /// <summary>Gives the memos the special talk asks for.</summary>
        public void GiveTalkMemos() => StartWith(s =>
            s.Memos.AddRange(TalkConditions().Where(c => c.Kind == CallConditionKind.HasMemo && !c.Negated).Select(c => c.Id).Distinct().Where(m => !s.Memos.Contains(m))));

        /// <summary>Everyone at full favor. Testimonies still have their other conditions.</summary>
        public void FillFavor() => StartWith(s =>
            s.Favor = Data.People.Where(p => p.HasFavor).Select(p => new PersonFavor { Person = p.Id, Value = Data.MaxFavor }).ToList());

        /// <summary>As if every contradiction a testimony waits for had been solved and answered. Gives no memo.</summary>
        public void SolveClaims() => StartWith(s =>
        {
            Solve(s);
            foreach (var claim in s.Solved)
                s.PlayedScenes.AddRange(InvestigationRules.Answer(Data, s, claim, Array.Empty<string>()));
        });

        /// <summary>The same, but the answers still wait at their places.</summary>
        public void SolveClaimsUnanswered() => StartWith(s =>
        {
            Solve(s);
            var answers = Data.Calls.Where(c => c.Action == CallAction.Contradiction).Select(c => c.Scene).ToList();
            s.PlayedScenes.RemoveAll(answers.Contains);
        });

        private void Solve(InvestigationState state) => state.Solved = Data.Memos.SelectMany(m => m.NeedsSolved).Distinct().ToList();

        /// <summary>One more mistake and the game is lost.</summary>
        public void NearlyDefeated() => StartWith(s => s.Incense = 1);

        /// <summary>As if every spot had been looked at, for scenes that depend on it. Gives no memo.</summary>
        public void ExamineEverything() => StartWith(s => s.Examined = Data.Spots.Select(p => p.Id).ToList());

        /// <summary>Full, half, low and full again, for the lines of the demon.</summary>
        public void ChangeIncense() => StartWith(s =>
        {
            var rules = _player.Settings.Rules;
            s.Incense = s.Incense > rules.HalfIncense ? rules.HalfIncense : s.Incense > rules.LowIncense ? rules.LowIncense : Data.MaxIncense;
        });

        /// <summary>As if the demon had been given a name, or not yet, for the way he speaks.</summary>
        public void ToggleNameReveal() => StartWith(s =>
        {
            if (!s.PlayedScenes.Remove(Data.RevealScene)) s.PlayedScenes.Add(Data.RevealScene);
        });

        // The final accusation. Every answer is read from the table of rebuttals.

        private List<InvestigationRebuttal> Normal => Data.Rebuttals.FindAll(r => r.Normal);

        /// <summary>Stands before the right person with nothing accused yet. Gives no memo.</summary>
        public void AtTheAccusation() => StartWith(ForgetDeduction);

        /// <summary>The same, with every memo the rebuttals ask for except the one the companion brings.</summary>
        public void GiveProofs() => StartWith(s =>
        {
            ForgetDeduction(s);
            AddProofs(s);
        });

        /// <summary>Everything right is chosen and the bet is on, and this many rebuttals are solved. The next bet goes on from there.</summary>
        public void SolveRebuttals(int count) => StartWith(s => Solve(s, count));

        /// <summary>One of several memos is given, and the others are owned.</summary>
        public void SolveHalfARebuttal() => StartWith(s =>
        {
            Solve(s, 0);
            var questions = DeductionRules.Questions(Data, s);
            var at = questions.FindIndex(q => q.Rebuttal.Kind == RebuttalKind.All);
            Solve(s, at);
            Give(s, questions[at], 1);
        });

        /// <summary>The demon's next question brings the companion first.</summary>
        public void BeforeSupport() => StartWith(s =>
        {
            Solve(s, 0);
            Solve(s, DeductionRules.Questions(Data, s).FindIndex(q => q.Rebuttal.Support != null));
        });

        /// <summary>Everything is proven and only the ending is left.</summary>
        public void BeforeEnding() => SolveRebuttals(Normal.Count);

        public void Defeated() => StartWith(s => s.Incense = 0);

        private void ForgetDeduction(InvestigationState state)
        {
            var actions = new[] { CallAction.Accusation, CallAction.Declaration, CallAction.Rebuttal };
            var steps = new[] { CallAction.Victory, CallAction.Rescue };
            var scenes = Data.Calls.Where(c => actions.Contains(c.Action) || c.Action == CallAction.Progress && (steps.Contains(c.Key) || CallAction.FirstProofMemo(c.Key) != null))
                .Select(c => c.Scene).ToList();
            state.PlayedScenes.RemoveAll(scenes.Contains);
            state.Deduction = new DeductionState();
            state.Memos.RemoveAll(m => Normal.Exists(r => r.Support == m));
            if (state.Incense == 0) state.Incense = Data.MaxIncense;
            state.Detective = Data.FindPerson(Normal.Find(r => r.Stage == RebuttalStage.Who).Target).PlaceId;
        }

        private void AddProofs(InvestigationState state) => state.Memos.AddRange(Normal.SelectMany(r => r.Proofs)
            .Concat(Normal.Where(r => r.Stage == RebuttalStage.Why).Select(r => r.Target)).Distinct()
            .Where(m => !state.Memos.Contains(m) && !Normal.Exists(r => r.Support == m)).ToList());

        private void Solve(InvestigationState state, int count)
        {
            ForgetDeduction(state);
            AddProofs(state);
            string[] Right(RebuttalStage stage) => Normal.Where(r => r.Stage == stage).Select(r => r.Target).Distinct().ToArray();
            var chosen = state.Deduction;
            chosen.Suspect = Right(RebuttalStage.Who)[0];
            chosen.Motive = Right(RebuttalStage.Why)[0];
            chosen.Places.AddRange(Right(RebuttalStage.Where));
            chosen.Bets.Add(chosen.Suspect);
            Play(state, CallAction.Accusation, chosen.Suspect);
            Play(state, CallAction.Declaration, chosen.Suspect);
            foreach (var question in DeductionRules.Questions(Data, state).Take(count))
            {
                Give(state, question, question.Rebuttal.Kind == RebuttalKind.All ? question.Rebuttal.Proofs.Length : 1);
                Play(state, CallAction.Rebuttal, question.Rebuttal.Id);
            }
        }

        private void Give(InvestigationState state, Question question, int count)
        {
            var rebuttal = question.Rebuttal;
            state.Deduction.Announced.Add(question.Key);
            if (rebuttal.Support != null)
            {
                state.Memos.Add(rebuttal.Support);
                Play(state, CallAction.Progress, CallAction.Rescue);
            }
            var proofs = rebuttal.Proofs.Where(state.Memos.Contains).Take(count).ToList();
            state.Deduction.Given.AddRange(proofs.Select(m => DeductionRules.GivenKey(rebuttal, m)));
            if (rebuttal.Kind == RebuttalKind.All) Play(state, CallAction.Progress, CallAction.FirstProofKey(proofs[0]));
        }

        private void Play(InvestigationState state, string action, string key) =>
            state.PlayedScenes.AddRange(DeductionRules.Rest(Data, state, action, key, Array.Empty<string>()));

        private IEnumerable<CallCondition> TalkConditions() =>
            Data.Calls.Where(c => c.Action == CallAction.Progress && c.Key == CallAction.DemonTalk).SelectMany(c => c.All.Concat(c.Any));

        // ---- Panel ----

        private void Rebuild()
        {
            foreach (var item in _items) Destroy(item);
            _items.Clear();
            AddButton("검수 패널 닫기 (F1)", () => SetOpen(false));
            _status = AddInfo("");
            var local = InvestigationContent.LocalContentProvider?.Invoke();
            if (Content != _sample) AddButton("공개 샘플 열기", () => Open(_sample));
            else if (local != null) AddButton("로컬 챕터 열기", () => Open(local));

            if (Data != null)
            {
                AddInfo("일반 플레이");
                AddButton("앞 이야기부터 이어서 시작", StartAtPrologue);
                AddButton("인트로부터 시작", () => StartAt(InvestigationStart.Intro));
                AddInfo("검수용 바로가기");
                AddButton("판 초기 상태에서 시작", () => StartAt(InvestigationStart.Board));
                AddButton("마지막 방법으로 다시 시작", Restart);
                AddInfo("개발용 상태 만들기\n지금 상태를 복사해 바꾼 뒤 판에서 다시 시작합니다.");
                AddButton("그림자를 탐정과 같은 칸에", ShadowOnDetective);
                AddButton("그림자를 탐정 옆 칸에", ShadowNextToDetective);
                AddButton("특별 대화의 방문 수: 1곳 모자라게", () => VisitPlaces(1));
                AddButton("특별 대화의 방문 수: 채우기", () => VisitPlaces(0));
                AddButton("특별 대화의 메모: 받기", GiveTalkMemos);
                AddButton("호감도 가득 채우기", FillFavor);
                AddButton("선행 모순 모두 해결한 상태로", SolveClaims);
                AddButton("선행 모순 해결, 예약 대화는 남긴 상태로", SolveClaimsUnanswered);
                AddButton("조사 기록 모두 채우기 (메모 제외)", ExamineEverything);
                AddButton("향 바꾸기 (가득, 절반, 부족)", ChangeIncense);
                AddButton("향을 반 마디만 남기기", NearlyDefeated);
                AddButton("향이 다 탄 상태로 (패배 화면)", Defeated);
                if (Data.RevealScene != null) AddButton("악령의 이름 공개 전/후 바꾸기", ToggleNameReveal);
                AddInfo("확정 추리\n옳은 상대 앞에서 시작합니다. 확정 추리를 누르고 내기를 걸면 이어집니다.");
                AddButton("확정 추리 직전 (메모는 지금 그대로)", AtTheAccusation);
                AddButton("확정 추리 직전 (필요한 메모 모두 보유)", GiveProofs);
                for (var i = 0; i < Normal.Count; i++)
                {
                    var solved = i;
                    AddButton($"반론 {i + 1} 직전", () => SolveRebuttals(solved));
                }
                if (Normal.Exists(r => r.Kind == RebuttalKind.All)) AddButton("여러 장 반론에서 한 장만 낸 상태", SolveHalfARebuttal);
                if (Normal.Exists(r => r.Support != null)) AddButton("지원 메모를 받기 직전", BeforeSupport);
                AddButton("결말 직전", BeforeEnding);
            }

            var text = new StringBuilder();
            text.Append($"데이터 검증: 오류 {_report.Count(VnSeverity.Error)}, 경고 {_report.Count(VnSeverity.Warning)}, 참고 {_report.Count(VnSeverity.Info)}\n");
            foreach (var issue in _report.Issues.OrderByDescending(i => i.Severity).Take(20)) text.Append("\n• ").Append(issue).Append('\n');
            if (_report.Issues.Count > 20) text.Append("\n이하 생략. 전체는 Console 또는 검증 보고서에서 확인하세요.");
            AddInfo(text.ToString());
        }

        private void AddButton(string label, Action action)
        {
            var button = Instantiate(_buttonTemplate, _list);
            button.gameObject.SetActive(true);
            button.GetComponentInChildren<TMP_Text>(true).text = label;
            button.onClick.AddListener(() =>
            {
                _player.Vn.BlockAdvanceThisFrame();
                Deselect();
                action();
            });
            _items.Add(button.gameObject);
        }

        /// <summary>Otherwise the next Space or Enter would press the last button again.</summary>
        private static void Deselect()
        {
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        }

        private TMP_Text AddInfo(string text)
        {
            var info = Instantiate(_infoTemplate, _list);
            info.gameObject.SetActive(true);
            info.text = text;
            _items.Add(info.gameObject);
            return info;
        }

        private void LateUpdate()
        {
            var session = _player.Session;
            var review = session != null && session.IsReviewState && _player.Phase != InvestigationPhase.Closed;
            _notice.SetActive(review);
            if (review) _noticeText.text = "검수용 상태: 일반 플레이 기록이 아닙니다";
            if (!_panel.activeSelf || _status == null) return;
            var text = Content.Label;
            if (session != null && Data != null)
            {
                var state = session.State;
                var move = session.LastMove;
                text += $"\n탐정 {state.Detective} / 그림자 {state.Shadow}{(state.SamePlace ? " (같은 칸)" : "")}" +
                        $"\n마지막 그림자 규칙: {(move == null ? "-" : RuleName(move.Value.Shadow))}" +
                        $"\n방문 {state.Visited.Count}곳: {string.Join(", ", state.Visited)}" +
                        $"\n메모 {state.Memos.Count}장, 향 {state.Incense}/{Data.MaxIncense} (반 마디)" +
                        $"\n조사 {state.Examined.Count}/{Data.Spots.Count}곳, 해결한 모순 {state.Solved.Count}개, 남은 예약 대화 {session.WaitingAnswers.Count}건" +
                        $"\n마지막 모순 판정: {VerdictName(session.LastVerdict)}" +
                        $"\n증명한 반론 {DeductionRules.SolvedCount(Data, state)}/{Normal.Count}, 지금 반론 {session.Asked?.Rebuttal.Id ?? "-"}, 마지막 응수 {session.LastRebuttal?.Outcome.ToString() ?? "-"}" +
                        $"\n호감도 {string.Join(", ", state.Favor.Select(f => f.Person + " " + f.Value))}" +
                        $"\n끝난 장면 {state.PlayedScenes.Count}개, 악령의 이름 {(InvestigationRules.NameRevealed(Data, state) ? "공개 후" : "공개 전")}" +
                        $"\n진행 {_player.Phase}, 화면 {_player.Screen}, 시점 {(_player.LookMoving ? "전환 중" : _player.LookingUp ? "악령" : "판")}, 입력 {(_player.TakesInput ? "받음" : "막음")}";
                var group = _player.Vn.Runner.Group;
                if (_player.Phase == InvestigationPhase.Scene && group != null) text += $"\n장면 {group.Scene.Id} / 순번 {group.Step}";
            }
            if (_status.text != text) _status.text = text;
        }

        private static string VerdictName(VerdictResult? verdict) =>
            verdict == null ? "-" : $"{verdict.Value.Claim} {(verdict.Value.Correct ? "간파" : "오답")}, 향 {verdict.Value.IncenseBefore} → {verdict.Value.IncenseAfter}";

        private static string RuleName(ShadowMove move) =>
            move == ShadowMove.Rested ? "같은 칸이었으므로 쉼" : move == ShadowMove.Met ? "탐정이 그림자 칸으로 들어옴" : "최단 경로로 한 칸";
    }
}
