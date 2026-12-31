using System;
using System.Collections.Generic;
using Soulstake.VisualNovel;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Soulstake.Investigation
{
    public enum InvestigationPhase
    {
        /// <summary>No game.</summary>
        Closed,
        /// <summary>The player decides. Looking up or down and the hand may still be moving.</summary>
        Free,
        /// <summary>The detective walks to a place where scenes will start.</summary>
        Walking,
        /// <summary>The visual novel is in charge, including the camera moves it asks for.</summary>
        Scene,
        /// <summary>Back to the view from before the scene.</summary>
        Returning,
        /// <summary>A cut-in, of a solved contradiction or in the final accusation.</summary>
        Verdict,
        /// <summary>The incense has burned down. Only a new game is left.</summary>
        Defeated,
        /// <summary>The case is solved. Only the rest of the ending, if it broke off, and a new game are left.</summary>
        Ended
    }

    /// <summary>
    /// What lies open. Independent of the phase: the search screen stays open while its scenes play, so there is
    /// nothing to restore afterwards.
    /// </summary>
    public enum InvestigationScreen
    {
        Board, Search, Notebook, Contradiction,
        /// <summary>Motive and places are chosen for the final accusation.</summary>
        Deduction,
        /// <summary>Face to face with the demon.</summary>
        Rebuttal
    }

    public enum InvestigationStart
    {
        /// <summary>Opening scenes, then the introduction of the board.</summary>
        Intro,
        /// <summary>Straight to the board. A shortcut for reviews.</summary>
        Board
    }

    /// <summary>
    /// Runs the investigation screen: input, the order of moves, scenes and camera, and the visual novel calls.
    /// Rules live in <see cref="InvestigationRules"/> and progress in <see cref="InvestigationSession"/>.
    /// </summary>
    public sealed class InvestigationPlayer : MonoBehaviour
    {
        private const float MaxFrameSeconds = 0.1f;
        private const string OpeningStopped = "시작 장면이 끝까지 재생되지 않아 멈췄습니다. 다시 시작해 주세요.";

        [SerializeField] private InvestigationSettings _settings;
        [SerializeField] private VnPlayer _vn;
        [SerializeField] private BoardView _board;
        [SerializeField] private ActionBar _actions;
        [SerializeField] private SearchView _search;
        [SerializeField] private NotebookView _notebook;
        [SerializeField] private VerdictView _verdict;
        [SerializeField] private DefeatView _defeat;
        [SerializeField] private DeductionView _deduction;
        [SerializeField] private RebuttalView _rebuttal;
        [Tooltip("After the victory.")]
        [SerializeField] private DefeatView _end;
        [SerializeField] private InputAction _lookAction;
        [Tooltip("Closes the notebook, and nothing else.")]
        [SerializeField] private InputAction _closeAction;

        private VnSceneCaller _caller;
        private VnResourceCatalog _catalog;
        private MoveResult? _pendingShadow;
        private float _look;
        private bool _lookUp;
        private float _dim;
        /// <summary>0 the board to walk on, 1 the one to choose places on.</summary>
        private float _choosing;
        private bool _dimmed;
        private bool _waitForRelease;
        /// <summary>The game has started, but the board has not been handed over yet.</summary>
        private bool _opening;
        /// <summary>What the demon says by himself as soon as the player can see it: his first line, or one about a mistake.</summary>
        private Func<string> _says;
        /// <summary>What follows the cut-in.</summary>
        private Action _afterCut;
        /// <summary>The picture of the place stands behind the scenes of a first visit.</summary>
        private bool _scenery;

        public InvestigationSettings Settings => _settings;
        public BoardView Board => _board;
        public ActionBar Actions => _actions;
        public SearchView Search => _search;
        public NotebookView Notebook => _notebook;
        public VerdictView Verdict => _verdict;
        public DefeatView Defeat => _defeat;
        public DeductionView Deduction => _deduction;
        public RebuttalView Rebuttal => _rebuttal;
        public DefeatView End => _end;
        public VnPlayer Vn => _vn;
        /// <summary>Null before the first game.</summary>
        public InvestigationSession Session { get; private set; }
        public InvestigationPhase Phase { get; private set; }
        public InvestigationScreen Screen { get; private set; }
        /// <summary>0 head down, 1 head up.</summary>
        public float Look => _look;
        public bool LookingUp => _lookUp;
        public bool LookMoving => _look != (_lookUp ? 1 : 0);
        private bool BoardMoving => _choosing != (Screen == InvestigationScreen.Deduction ? 1 : 0);
        /// <summary>The player decides, on whatever screen is open.</summary>
        public bool TakesInput => Phase == InvestigationPhase.Free && !_waitForRelease;
        private bool BoardTakesInput => TakesInput && Screen == InvestigationScreen.Board;
        /// <summary>The buttons below the board work only with the head down.</summary>
        private bool ActionsTakeInput => BoardTakesInput && !LookMoving && !_lookUp;
        /// <summary>Last problem or hint for the player. Null when there is none.</summary>
        public string Message { get; private set; }

        private VnSceneCaller Caller => _caller ??= new VnSceneCaller(_vn);

        private void OnEnable()
        {
            Caller.Attach();
            _vn.Runner.StepCue = CueFor;
            _vn.Runner.LineOverride = LineFor;
            // Before Start, because a game may be opened from the Start of another component.
            _board.UseFont = _vn.UseFont;
            _board.InputOpen = () => BoardTakesInput;
            _board.PlacesOpen = () => BoardTakesInput || TakesInput && Screen == InvestigationScreen.Deduction;
            _actions.InputOpen = () => ActionsTakeInput;
            _search.InputOpen = () => TakesInput && Screen == InvestigationScreen.Search;
            _notebook.InputOpen = () => TakesInput && (Screen == InvestigationScreen.Notebook || Screen == InvestigationScreen.Contradiction || Screen == InvestigationScreen.Rebuttal);
            _deduction.InputOpen = () => TakesInput && Screen == InvestigationScreen.Deduction;
            _rebuttal.InputOpen = () => TakesInput && Screen == InvestigationScreen.Rebuttal;
            _end.InputOpen = () => Phase == InvestigationPhase.Ended && !_waitForRelease;
            _verdict.InputOpen = () => Phase == InvestigationPhase.Verdict && !_waitForRelease;
            _defeat.InputOpen = () => Phase == InvestigationPhase.Defeated && !_waitForRelease;
            _board.PlaceClicked += OnPlace;
            _board.MemosClicked += OnMemos;
            _board.BoardClicked += OnBoard;
            _board.BeyondClicked += OnBeyond;
            _board.DemonClicked += OnDemon;
            _actions.SearchClicked += OnSearch;
            _actions.AskClicked += OnAsk;
            _actions.ApproachClicked += OnApproach;
            _actions.NotebookClicked += OnNotebook;
            _search.SpotClicked += OnSpot;
            _search.LeaveClicked += OnLeave;
            _notebook.CloseClicked += OnClose;
            _notebook.ContradictClicked += OnContradict;
            _notebook.SubmitClicked += OnSubmit;
            _notebook.GiveUpClicked += OnGiveUp;
            _verdict.Clicked += EndCut;
            _actions.AccuseClicked += OnAccuse;
            _deduction.MotiveClicked += OnMotive;
            _deduction.PlaceClicked += OnChosenPlace;
            _deduction.BetClicked += OnBet;
            _deduction.GiveUpClicked += OnGiveUpDeduction;
            _notebook.MemoPresented += OnPresent;
            _rebuttal.RetreatClicked += OnRetreat;
            _rebuttal.ConcedeClicked += OnConcede;
            _end.RestartClicked += OnRestart;
            _end.ResumeClicked += OnResume;
            _defeat.RestartClicked += OnRestart;
            _lookAction.performed += OnLook;
            _lookAction.Enable();
            _closeAction.performed += OnCloseKey;
            _closeAction.Enable();
            if (Session == null) _vn.Shown = false;
        }

        private void Start() => _board.ApplyFont();

        /// <summary>Settles everything. A scene that was playing does not count as played, and the game stays usable.</summary>
        private void OnDisable()
        {
            _lookAction.performed -= OnLook;
            _lookAction.Disable();
            _closeAction.performed -= OnCloseKey;
            _closeAction.Disable();
            _actions.SearchClicked -= OnSearch;
            _actions.AskClicked -= OnAsk;
            _actions.ApproachClicked -= OnApproach;
            _actions.NotebookClicked -= OnNotebook;
            _search.SpotClicked -= OnSpot;
            _search.LeaveClicked -= OnLeave;
            _notebook.CloseClicked -= OnClose;
            _notebook.ContradictClicked -= OnContradict;
            _notebook.SubmitClicked -= OnSubmit;
            _notebook.GiveUpClicked -= OnGiveUp;
            _verdict.Clicked -= EndCut;
            _actions.AccuseClicked -= OnAccuse;
            _deduction.MotiveClicked -= OnMotive;
            _deduction.PlaceClicked -= OnChosenPlace;
            _deduction.BetClicked -= OnBet;
            _deduction.GiveUpClicked -= OnGiveUpDeduction;
            _notebook.MemoPresented -= OnPresent;
            _rebuttal.RetreatClicked -= OnRetreat;
            _rebuttal.ConcedeClicked -= OnConcede;
            _end.RestartClicked -= OnRestart;
            _end.ResumeClicked -= OnResume;
            _defeat.RestartClicked -= OnRestart;
            _verdict.InputOpen = _defeat.InputOpen = _end.InputOpen = _deduction.InputOpen = _rebuttal.InputOpen = null;
            _actions.InputOpen = _search.InputOpen = _notebook.InputOpen = null;
            _board.PlaceClicked -= OnPlace;
            _board.MemosClicked -= OnMemos;
            _board.BoardClicked -= OnBoard;
            _board.BeyondClicked -= OnBeyond;
            _board.DemonClicked -= OnDemon;
            _board.InputOpen = _board.PlacesOpen = null;
            // Detaching empties this list, and the position in the request may be one frame old.
            var completed = _vn.Runner.CompletedScenes.ToArray();
            Caller.Detach();
            _vn.Runner.StepCue = null;
            _vn.Runner.LineOverride = null;
            if (Session == null || Phase == InvestigationPhase.Closed) return;
            if (Session.State.Request.Active) EndRequest(completed, false);
            var opening = _opening;
            ResetScreen();
            if (opening) Stop(OpeningStopped);
        }

        // ---- Starting ----

        /// <summary>Starts a new game. Whatever was running before is dropped without a trace.</summary>
        public void StartGame(InvestigationData data, VnResourceCatalog catalog, InvestigationStart start)
        {
            if (start == InvestigationStart.Intro)
            {
                Open(new InvestigationSession(data, _settings.Rules), catalog);
                _opening = true;
                PlayOpening();
                return;
            }
            // Skipping the opening is a review shortcut, so the result is marked as one.
            var state = InvestigationRules.NewState(data, _settings.Rules);
            foreach (var key in new[] { CallAction.Intro, CallAction.Board })
                state.PlayedScenes.AddRange(InvestigationRules.Scenes(data, state, CallAction.Progress, key));
            StartReview(data, catalog, state);
        }

        /// <summary>Plays a linear scenario first and goes on to the opening of the chapter when it ends normally.</summary>
        public void StartGameAfter(VnScenario prologue, VnResourceCatalog prologueCatalog, InvestigationData data, VnResourceCatalog catalog)
        {
            Open(new InvestigationSession(data, _settings.Rules), catalog);
            _opening = true;
            Phase = InvestigationPhase.Scene;
            Caller.Play(prologue, prologueCatalog, result =>
            {
                if (result.Status == VnStatus.Completed) PlayOpening();
                else Stop(OpeningStopped);
            });
        }

        /// <summary>Starts at the board with a hand-made state. For review tools only.</summary>
        public void StartReview(InvestigationData data, VnResourceCatalog catalog, InvestigationState state) =>
            Open(new InvestigationSession(data, _settings.Rules, state), catalog);

        private void Open(InvestigationSession session, VnResourceCatalog catalog)
        {
            // The old request goes first, so its result cannot reach the new game.
            Caller.Cancel();
            Session = session;
            _catalog = catalog;
            Message = null;
            _board.Open(session);
            _actions.Open(session);
            ResetScreen();
        }

        private void ResetScreen()
        {
            Phase = InvestigationPhase.Free;
            _pendingShadow = null;
            _opening = false;
            _says = null;
            _afterCut = null;
            ShowBoard();
            _lookUp = false;
            _look = 0;
            _choosing = 0;
            _dimmed = false;
            _dim = 0;
            _waitForRelease = true;
            _board.Settle();
            _board.HideBubble();
            // However it was interrupted, a game that is over stays over.
            if (Session.Defeated) ShowDefeat();
            else if (Session.Won) ShowEnd();
            Render(0);
        }

        private void ShowDefeat()
        {
            Phase = InvestigationPhase.Defeated;
            ShowBoard();
            _dimmed = false;
            _waitForRelease = true;
            _board.Settle();
            _board.HideBubble();
            _defeat.Open(InvestigationText.Defeat);
        }

        /// <summary>The end of the chapter, or what is still missing of it.</summary>
        private void ShowEnd()
        {
            Phase = InvestigationPhase.Ended;
            ShowBoard();
            _dimmed = false;
            _lookUp = false;
            _waitForRelease = true;
            _board.Settle();
            _board.HideBubble();
            var unfinished = Session.NextWaiting() != null || Session.EndingLeft.Count > 0;
            _end.Open(!unfinished ? Session.Data.EndLabel : Message == null ? InvestigationText.EndingLeft : InvestigationText.EndingLeft + "\n" + Message, unfinished);
        }

        /// <summary>Ends the game and leaves only a message, for example when the data is broken.</summary>
        public void Stop(string message)
        {
            Caller.Cancel();
            Phase = InvestigationPhase.Closed;
            Message = message;
            _opening = false;
            _says = null;
            ShowBoard();
            // Before the first game nothing else draws it.
            _board.ShowMessage(message);
        }

        /// <summary>Closes everything that lies over the board.</summary>
        private void ShowBoard()
        {
            Screen = InvestigationScreen.Board;
            _scenery = false;
            _search.SetVisible(false);
            _notebook.Close();
            _verdict.Close();
            _defeat.Close();
            _deduction.Close();
            _rebuttal.Close();
            _end.Close();
        }

        private void PlayOpening()
        {
            PlayScenes(InvestigationRules.Scenes(Session.Data, Session.State, CallAction.Progress, CallAction.Intro), true, false, opened =>
            {
                // PlayScenes has just written down why. Without it a restart that fails again explains nothing.
                if (opened != VnStatus.Completed) Stop(OpeningStopped + "\n" + Message);
                else PlayScenes(InvestigationRules.Scenes(Session.Data, Session.State, CallAction.Progress, CallAction.Board), false, false, shown =>
                {
                    if (shown != VnStatus.Completed)
                    {
                        Stop(OpeningStopped + "\n" + Message);
                        return;
                    }
                    // He speaks first, so the board waits below until the player lowers the head.
                    _lookUp = Session.FirstLineWaits;
                    if (_lookUp) _says = Session.SayFirstLine;
                    Return();
                });
            });
        }

        // ---- Scenes ----

        /// <summary>One request, whatever its outcome, always ends in <paramref name="next"/>, which learns how it ended.</summary>
        private void PlayScenes(IReadOnlyList<string> scenes, bool backdrop, bool dimmed, Action<VnStatus> next)
        {
            if (scenes.Count == 0)
            {
                next(VnStatus.Completed);
                return;
            }
            Phase = InvestigationPhase.Scene;
            _dimmed = dimmed;
            _board.HideBubble();
            Session.BeginScenes(scenes, _lookUp, Screen == InvestigationScreen.Search);
            if (Caller.TryPlay(Session.Data.Scenario, _catalog, scenes, backdrop, result =>
                {
                    if (result.Status != VnStatus.Completed) Message = "장면이 끝까지 재생되지 않았습니다. " + result.Error;
                    EndRequest(result.CompletedScenes, result.Status == VnStatus.Faulted);
                    next(result.Status);
                }, out var error)) return;
            Message = "장면을 재생할 수 없습니다. " + error;
            Debug.LogError(Message, this);
            EndRequest(Array.Empty<string>(), true);
            next(VnStatus.Faulted);
        }

        private void EndRequest(IReadOnlyList<string> completed, bool broken)
        {
            _lookUp = Session.State.Request.ReturnToDemonView;
            Session.EndScenes(completed, broken);
        }

        /// <summary>
        /// The scenes of a move: the first visit in front of its place, then the special talk over the board, then the
        /// answers to claims that were solved elsewhere.
        /// </summary>
        private void PlayArrival(MoveResult move)
        {
            _scenery = move.VisitScenes.Count > 0;
            if (_scenery) _search.OpenScenery(Session, _catalog);
            PlayScenes(move.VisitScenes, false, true, visit =>
            {
                _scenery = false;
                if (visit == VnStatus.Completed) PlayScenes(move.TalkScenes, false, true, talk =>
                {
                    if (talk == VnStatus.Completed) PlayAnswers();
                    else Return();
                });
                else Return();
            });
        }

        /// <summary>
        /// One claim after the other, each looked up only when its turn comes. A broken one is left out from then on,
        /// so it cannot keep the others waiting. A cancelled one would be the next again, so everything waits for the
        /// next arrival.
        /// </summary>
        private void PlayAnswers()
        {
            var scenes = Session.NextAnswer();
            if (scenes == null) Return();
            else PlayScenes(scenes, false, true, answer =>
            {
                if (answer == VnStatus.Cancelled) Return();
                else PlayAnswers();
            });
        }

        private void Return()
        {
            _opening = false;
            Phase = InvestigationPhase.Returning;
            _dimmed = false;
            // The key or button that closed the last line must be let go before it can mean anything here.
            _waitForRelease = true;
        }

        /// <summary>Holds a line of the demon back until the demon is in view.</summary>
        private Func<bool> CueFor(VnGroup group)
        {
            if (Phase != InvestigationPhase.Scene || group.Say == null || !Session.State.Request.Active
                || !Session.Data.DemonViewLines.Contains(group.Say.TextId)) return null;
            _lookUp = true;
            _dimmed = false;
            if (!LookMoving && _dim <= 0) return null;
            return () => !LookMoving && _dim <= 0;
        }

        /// <summary>Lines that depend on the progress, such as the words of the demon once he has a name.</summary>
        private VnLine LineFor(VnCommand say)
        {
            var variant = Session == null || !Session.State.Request.Active ? null : InvestigationRules.Variant(Session.Data, Session.State, say.TextId);
            return variant == null ? null : new VnLine { Speaker = variant.Speaker, Text = variant.Text };
        }

        // ---- Input ----

        private void OnLook(InputAction.CallbackContext context)
        {
            if (BoardTakesInput) TurnLook();
            else if (Phase == InvestigationPhase.Verdict && !_waitForRelease) EndCut();
        }

        private void OnCloseKey(InputAction.CallbackContext context)
        {
            TryCloseNotebook();
        }

        private void OnSearch() => TryOpenSearch();
        private void OnAsk() => TryAsk();
        private void OnApproach(Approach approach) => TryTalk(approach);
        private void OnNotebook() => TryOpenNotebook();
        private void OnSpot(string id) => TryExamine(id);
        private void OnLeave() => ShowBoard();
        private void OnClose() => TryCloseNotebook();
        private void OnContradict() => TryOpenContradiction();
        private void OnSubmit() => TryContradict();
        private void OnGiveUp() => GiveUpContradiction();
        private void OnAccuse() => TryAccuse();
        private void OnMotive(string memo) => TryChooseMotive(memo);
        private void OnChosenPlace(string place) => TryTogglePlace(place);
        private void OnBet() => TryBet();
        private void OnGiveUpDeduction() => GiveUpDeduction();
        private void OnPresent(string memo) => TryPresent(memo);
        private void OnRetreat() => TryRetreat();
        private void OnConcede() => TryConcede();
        private void OnResume()
        {
            Message = null;
            _end.Close();
            Proceed();
        }
        private void OnRestart() => StartGame(Session.Data, _catalog, InvestigationStart.Intro);

        /// <summary>Also during the turn itself, which then goes back from where it is.</summary>
        private void TurnLook()
        {
            _board.SettleHand();
            _board.HideBubble();
            _lookUp = !_lookUp;
            Message = null;
        }

        private void OnPlace(string id)
        {
            if (Screen == InvestigationScreen.Deduction) TryTogglePlace(id);
            else if (LookMoving || _lookUp) TurnLook();
            else TryMove(id);
        }

        private void OnMemos(string id)
        {
            if (LookMoving || _lookUp) TurnLook();
            else TryOpenNotebook(id);
        }

        private void OnBoard()
        {
            if (LookMoving || _lookUp) TurnLook();
        }

        private void OnBeyond()
        {
            if (LookMoving || !_lookUp) TurnLook();
        }

        private void OnDemon()
        {
            if (LookMoving || !_lookUp)
            {
                TurnLook();
                return;
            }
            var line = Session.NextDemonLine();
            if (line != null) _board.ShowBubble(line);
        }

        /// <summary>Walks to a neighbouring place. Does nothing for other places or while input is closed.</summary>
        public bool TryMove(string to)
        {
            if (!ActionsTakeInput || !Session.TryMove(to, out var move)) return false;
            Message = null;
            // The last move may still be on its way. Its results are already settled, so show them first.
            _board.SettleHand();
            _board.WalkDetective(move);
            if (move.Scenes.Count == 0 && Session.NextAnswer() == null) _board.CarryShadow(move);
            else
            {
                Phase = InvestigationPhase.Walking;
                _pendingShadow = move;
            }
            return true;
        }

        /// <summary>Opens the notebook at the memos of one place, or at all of them.</summary>
        public bool TryOpenNotebook(string place = null)
        {
            if (!ActionsTakeInput) return false;
            LeaveBoard(InvestigationScreen.Notebook);
            _notebook.Open(Session, place);
            return true;
        }

        public bool TryCloseNotebook()
        {
            if (!TakesInput || Screen != InvestigationScreen.Notebook) return false;
            ShowBoard();
            return true;
        }

        /// <summary>From the memos of the notebook. The player looks the demon in the face while choosing.</summary>
        public bool TryOpenContradiction()
        {
            if (!TakesInput || Screen != InvestigationScreen.Notebook || _notebook.Tab != NotebookTab.Memos) return false;
            Screen = InvestigationScreen.Contradiction;
            _lookUp = true;
            _notebook.OpenChoice(Session);
            return true;
        }

        /// <summary>Back to the notebook. Costs nothing.</summary>
        public bool GiveUpContradiction()
        {
            if (!TakesInput || Screen != InvestigationScreen.Contradiction) return false;
            Screen = InvestigationScreen.Notebook;
            _lookUp = false;
            _notebook.Open(Session, null);
            return true;
        }

        /// <summary>
        /// Submits the chosen pair. The verdict is final before anything of it is shown, so nothing that happens to
        /// the cut-in or the scenes can change it.
        /// </summary>
        public bool TryContradict()
        {
            if (!TakesInput || Screen != InvestigationScreen.Contradiction || !Session.TryContradict(_notebook.Claim, _notebook.Proof, out var result)) return false;
            Message = null;
            ShowBoard();
            _waitForRelease = true;
            if (result.Correct)
            {
                _lookUp = false;
                CutIn(InvestigationText.Verdict, SuccessSeconds(result.First), () => PlayScenes(result.Scenes, false, true, _ => Return()));
            }
            else if (result.Defeated) PlayScenes(result.Scenes, false, true, _ => ShowDefeat());
            else
            {
                _says = Session.SayMissLine;
                Return();
            }
            // What was open must not stay for another frame.
            Render(0);
            return true;
        }

        // ---- Cut-ins ----

        private float SuccessSeconds(bool first) => first ? _settings.Rules.FirstVerdictSeconds : _settings.Rules.VerdictSeconds;

        private void CutIn(string word, float seconds, Action next)
        {
            Phase = InvestigationPhase.Verdict;
            _afterCut = next;
            _board.HideBubble();
            // What ended a scene or an earlier cut-in must be let go before it can end this one.
            _waitForRelease = true;
            _verdict.Play(word, seconds, _settings.Rules.VerdictHoldSeconds);
        }

        /// <summary>At the end of the cut-in, or earlier when the player clicks it away.</summary>
        private void EndCut()
        {
            _verdict.Close();
            // The input that ended the cut-in must not turn the first line as well.
            _vn.BlockAdvanceThisFrame();
            var next = _afterCut;
            _afterCut = null;
            next();
        }

        // ---- Final accusation ----

        /// <summary>Accuses the selected person. Free: what is chosen and proven stays.</summary>
        public bool TryAccuse()
        {
            if (!ActionsTakeInput || _actions.Person == null || !Session.TryAccuse(_actions.Person.Id, out var scenes)) return false;
            Message = null;
            _board.Settle();
            PlayScenes(scenes, false, true, status =>
            {
                if (status == VnStatus.Completed) OpenDeduction();
                else StopDeduction(status);
            });
            return true;
        }

        private void OpenDeduction()
        {
            Screen = InvestigationScreen.Deduction;
            _lookUp = false;
            Return();
        }

        public bool TryChooseMotive(string memo) => Choose(() => Session.TryChooseMotive(memo));

        public bool TryTogglePlace(string place) => Choose(() => Session.TryTogglePlace(place));

        private bool Choose(Func<bool> choice)
        {
            if (!TakesInput || Screen != InvestigationScreen.Deduction || !choice()) return false;
            _deduction.Refresh();
            return true;
        }

        /// <summary>Back to the board. Costs nothing and forgets nothing.</summary>
        public bool GiveUpDeduction()
        {
            if (!TakesInput || Screen != InvestigationScreen.Deduction) return false;
            ShowBoard();
            Return();
            return true;
        }

        /// <summary>The bet is announced once for each person. Later it goes on where it stopped.</summary>
        public bool TryBet()
        {
            if (!TakesInput || Screen != InvestigationScreen.Deduction || !Session.TryBet(out var first)) return false;
            Message = null;
            FaceDemon();
            if (first) CutIn(InvestigationText.BetStarts, _settings.Rules.BetSeconds, Proceed);
            else Proceed();
            Render(0);
            return true;
        }

        private void FaceDemon()
        {
            ShowBoard();
            Screen = InvestigationScreen.Rebuttal;
            _lookUp = true;
        }

        /// <summary>
        /// The next thing in the final accusation, whatever happened before: scenes that wait, then the victory or the
        /// next question. Only a new question is announced. Called again after each of them.
        /// </summary>
        private void Proceed()
        {
            FaceDemon();
            var waiting = Session.NextWaiting();
            if (waiting != null) PlayScenes(waiting, false, true, Next);
            else if (Session.Won) PlayEnding();
            else if (!(Session.Asked is Question question)) OpenDeduction();
            else if (Session.QuestionIsNew) AnnouncePlace(question, () =>
            {
                Session.AnnounceQuestion();
                _dimmed = false;
                CutIn(InvestigationText.RebuttalStarts, _settings.Rules.RebuttalSeconds, Return);
            });
            else Return();
        }

        /// <summary>Only a scene that was told to its end leads on. After any other everything waits for the next try.</summary>
        private void Next(VnStatus status)
        {
            if (status == VnStatus.Completed) Proceed();
            else if (Session.Won) EndingStopped(status);
            else StopDeduction(status);
        }

        /// <summary>To the board. The next accusation and bet take it up again with the scene that is missing.</summary>
        private void StopDeduction(VnStatus status)
        {
            if (status == VnStatus.Faulted) Message += "\n" + InvestigationText.TryDeductionAgain;
            ShowBoard();
            _lookUp = false;
            Return();
        }

        /// <summary>
        /// A line made for the place that is really asked about. It belongs to no scene of the tables, so nothing is
        /// written down as played. The question stays new until it has been said, so it comes back after a fault.
        /// </summary>
        private void AnnouncePlace(Question question, Action next)
        {
            var data = Session.Data;
            if (question.Rebuttal.Stage != RebuttalStage.Where || data.PlaceSpeaker == null)
            {
                next();
                return;
            }
            var text = InvestigationText.PlaceLine(DeductionRules.PlaceNumber(data, Session.State), data.FindPlace(question.Target).Name);
            Phase = InvestigationPhase.Scene;
            _dimmed = true;
            _board.HideBubble();
            var scenario = VnScenario.SingleLine(data.Scenario, data.PlaceSpeaker, text);
            if (Caller.TryPlay(scenario, _catalog, new[] { scenario.Scenes[0].Id }, false, result =>
                {
                    if (result.Status == VnStatus.Faulted) Message = "장면이 끝까지 재생되지 않았습니다. " + result.Error;
                    if (result.Status == VnStatus.Completed) next();
                    else Next(result.Status);
                }, out var error)) return;
            Message = "장면을 재생할 수 없습니다. " + error;
            Debug.LogError(Message, this);
            Next(VnStatus.Faulted);
        }

        private void PlayEnding()
        {
            if (!Session.State.Deduction.VictoryAnnounced)
            {
                Session.AnnounceVictory();
                _dimmed = false;
                CutIn(InvestigationText.LastWord, _settings.Rules.VictorySeconds, PlayEnding);
                return;
            }
            PlayScenes(Session.EndingLeft, true, false, EndingStopped);
        }

        /// <summary>The screen itself says that something is left. Only a fault has more to tell.</summary>
        private void EndingStopped(VnStatus status)
        {
            if (status == VnStatus.Cancelled) Message = null;
            ShowEnd();
        }

        /// <summary>Presents a memo to the demon. Final before anything of it is shown, like a contradiction.</summary>
        public bool TryPresent(string memo) => CanAnswer && Settled(Session.TryPresent(memo, out var result), result);

        /// <summary>Admits a wrong choice.</summary>
        public bool TryConcede() => CanAnswer && Settled(Session.TryConcede(out var result), result);

        /// <summary>Back to the board without any cost.</summary>
        public bool TryRetreat() => CanAnswer && Settled(Session.TryRetreat(out var result), result);

        private bool CanAnswer => TakesInput && Screen == InvestigationScreen.Rebuttal;

        private bool Settled(bool done, RebuttalResult result)
        {
            if (!done) return false;
            Message = null;
            FaceDemon();
            _waitForRelease = true;
            if (result.Defeated) PlayScenes(result.Scenes, false, true, _ => ShowDefeat());
            // The last one is followed by a cut-in of its own.
            else if (result.Outcome == RebuttalOutcome.Solved && !Session.Won) CutIn(InvestigationText.Verdict, SuccessSeconds(result.First), Proceed);
            else if (result.Outcome == RebuttalOutcome.Wrong) PlayScenes(result.Scenes, false, true, _ => AfterMistake(result.Question.Rebuttal));
            else if (result.Outcome == RebuttalOutcome.Retreat) LeaveDemon(Session.SayBackLine);
            else Proceed();
            Render(0);
            return true;
        }

        /// <summary>A wrong memo changes nothing else. After a wrong choice only that one is made again.</summary>
        private void AfterMistake(InvestigationRebuttal rebuttal)
        {
            if (rebuttal.Normal) Proceed();
            else if (rebuttal.Stage == RebuttalStage.Who) LeaveDemon(Session.SayLoseLine);
            else OpenDeduction();
        }

        /// <summary>To the board, but he has the last word, so the head is still up.</summary>
        private void LeaveDemon(Func<string> says)
        {
            ShowBoard();
            _says = says;
            Return();
        }

        public bool TryOpenSearch()
        {
            if (!ActionsTakeInput || !Session.Data.Spots.Exists(s => s.PlaceId == Session.State.Detective)) return false;
            LeaveBoard(InvestigationScreen.Search);
            _search.Open(Session, _catalog);
            return true;
        }

        /// <summary>The pieces go where they belong first, because the board stands still from here on.</summary>
        private void LeaveBoard(InvestigationScreen screen)
        {
            Screen = screen;
            Message = null;
            _board.Settle();
            _board.HideBubble();
        }

        public bool TryExamine(string spot)
        {
            if (!TakesInput || Screen != InvestigationScreen.Search) return false;
            return PlayAction(Session.TryExamine(spot, out var scenes), scenes);
        }

        /// <summary>Tries an approach on the selected person.</summary>
        public bool TryTalk(Approach approach)
        {
            if (!ActionsTakeInput || _actions.Person == null) return false;
            return PlayAction(Session.TryTalk(_actions.Person.Id, approach, out var scenes), scenes);
        }

        /// <summary>Asks the selected person for the next testimony.</summary>
        public bool TryAsk()
        {
            if (!ActionsTakeInput || _actions.Person == null) return false;
            return PlayAction(Session.TryAsk(_actions.Person.Id, out var scenes), scenes);
        }

        /// <summary>What the action changed is settled already. The scenes only tell it.</summary>
        private bool PlayAction(bool done, IReadOnlyList<string> scenes)
        {
            if (!done)
            {
                if (Session.Problem == null) return false;
                Message = "장면을 재생할 수 없습니다. " + Session.Problem;
                Debug.LogError(Message, this);
                return false;
            }
            Message = null;
            _board.Settle();
            PlayScenes(scenes, false, true, _ => Return());
            return true;
        }

        // ---- Time ----

        private void Update() => Step(Mathf.Min(Time.unscaledDeltaTime, MaxFrameSeconds));

        /// <summary>One frame. Public so tests can drive time themselves.</summary>
        public void Step(float dt)
        {
            if (_waitForRelease && !AnyAdvanceInputHeld()) _waitForRelease = false;
            if (Session == null) return;

            _look = Mathf.MoveTowards(_look, _lookUp ? 1 : 0, dt / _settings.Rules.LookSeconds);
            _dim = Mathf.MoveTowards(_dim, _dimmed ? 1 : 0, dt / _settings.Rules.LookSeconds);
            _choosing = Mathf.MoveTowards(_choosing, Screen == InvestigationScreen.Deduction ? 1 : 0, dt / _settings.Rules.LookSeconds);
            Render(dt);

            var before = Phase;
            if (Phase == InvestigationPhase.Verdict) _verdict.Step(dt);
            if (Phase == InvestigationPhase.Walking && !_board.DetectiveWalking) PlayArrival(_pendingShadow.Value);
            else if (Phase == InvestigationPhase.Scene && Session.State.Request.Active) TrackScene();
            else if (Phase == InvestigationPhase.Verdict && _verdict.Done) EndCut();
            else if (Phase == InvestigationPhase.Returning && !LookMoving && !BoardMoving && _dim <= 0)
            {
                Phase = InvestigationPhase.Free;
                // Only now, so the player sees it.
                if (_pendingShadow.HasValue) _board.CarryShadow(_pendingShadow.Value);
                _pendingShadow = null;
                var line = _says?.Invoke();
                if (line != null) _board.ShowBubble(line);
                _says = null;
                ShowAccusation();
            }
            // Panels of the old phase must not stay for another frame.
            if (Phase != before) Render(0);
        }

        /// <summary>Only when the player may use it, so nothing of it lies under a scene.</summary>
        private void ShowAccusation()
        {
            if (Screen == InvestigationScreen.Deduction) _deduction.Open(Session);
            else if (Screen == InvestigationScreen.Rebuttal && Session.Asked is Question question)
            {
                _rebuttal.Open(Session, question);
                if (question.Rebuttal.Normal) _notebook.OpenAnswer(Session, question);
            }
        }

        private void TrackScene()
        {
            var group = _vn.Runner.Group;
            if (group != null) Session.SetScenePosition(Session.State.Request.Scenes.IndexOf(group.Scene.Id), group.Step);
        }

        private void Render(float dt)
        {
            _board.ShowMessage(Message);
            _board.Render(dt, _look, _dim, _choosing, (Phase == InvestigationPhase.Free || Phase == InvestigationPhase.Walking) && Screen != InvestigationScreen.Deduction,
                Phase == InvestigationPhase.Free && Screen == InvestigationScreen.Board && !_lookUp && !LookMoving,
                Screen == InvestigationScreen.Board, Phase == InvestigationPhase.Free && (Screen == InvestigationScreen.Board || Screen == InvestigationScreen.Rebuttal));
            _actions.Refresh();
            // Out of the way while the demon is in view.
            _search.SetVisible((Screen == InvestigationScreen.Search || _scenery) && !_lookUp && _look <= 0);
        }

        private static bool AnyAdvanceInputHeld()
        {
            foreach (var device in InputSystem.devices)
            {
                if (device is Keyboard keys && (keys.spaceKey.isPressed || keys.enterKey.isPressed || keys.numpadEnterKey.isPressed)) return true;
                if (device is Pointer pointer && pointer.press.isPressed) return true;
            }
            return false;
        }
    }
}
