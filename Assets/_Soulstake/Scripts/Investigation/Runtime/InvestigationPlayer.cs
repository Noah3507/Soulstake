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
        Returning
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
        [SerializeField] private InputAction _lookAction;

        private VnSceneCaller _caller;
        private VnResourceCatalog _catalog;
        private MoveResult? _pendingShadow;
        private float _look;
        private bool _lookUp;
        private float _dim;
        private bool _dimmed;
        private bool _waitForRelease;
        /// <summary>The game has started, but the board has not been handed over yet.</summary>
        private bool _opening;

        public InvestigationSettings Settings => _settings;
        public BoardView Board => _board;
        public VnPlayer Vn => _vn;
        /// <summary>Null before the first game.</summary>
        public InvestigationSession Session { get; private set; }
        public InvestigationPhase Phase { get; private set; }
        /// <summary>0 head down, 1 head up.</summary>
        public float Look => _look;
        public bool LookingUp => _lookUp;
        public bool LookMoving => _look != (_lookUp ? 1 : 0);
        public bool TakesInput => Phase == InvestigationPhase.Free && !_waitForRelease;
        /// <summary>Last problem or hint for the player. Null when there is none.</summary>
        public string Message { get; private set; }

        private VnSceneCaller Caller => _caller ??= new VnSceneCaller(_vn);

        private void OnEnable()
        {
            Caller.Attach();
            _vn.Runner.StepCue = CueFor;
            _board.InputOpen = () => TakesInput;
            _board.PlaceClicked += OnPlace;
            _board.MemosClicked += OnMemos;
            _board.BoardClicked += OnBoard;
            _board.BeyondClicked += OnBeyond;
            _board.DemonClicked += OnDemon;
            _lookAction.performed += OnLook;
            _lookAction.Enable();
            if (Session == null) _vn.Shown = false;
        }

        private void Start()
        {
            _board.UseFont = _vn.UseFont;
            _board.ApplyFont();
        }

        /// <summary>Settles everything. A scene that was playing does not count as played, and the game stays usable.</summary>
        private void OnDisable()
        {
            _lookAction.performed -= OnLook;
            _lookAction.Disable();
            _board.PlaceClicked -= OnPlace;
            _board.MemosClicked -= OnMemos;
            _board.BoardClicked -= OnBoard;
            _board.BeyondClicked -= OnBeyond;
            _board.DemonClicked -= OnDemon;
            _board.InputOpen = null;
            // Detaching empties this list, and the position in the request may be one frame old.
            var completed = _vn.Runner.CompletedScenes.ToArray();
            Caller.Detach();
            _vn.Runner.StepCue = null;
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
        public void StartReview(InvestigationData data, VnResourceCatalog catalog, InvestigationState state)
        {
            Open(new InvestigationSession(data, _settings.Rules, state), catalog);
            Phase = InvestigationPhase.Free;
        }

        private void Open(InvestigationSession session, VnResourceCatalog catalog)
        {
            // The old request goes first, so its result cannot reach the new game.
            Caller.Cancel();
            Session = session;
            _catalog = catalog;
            Message = null;
            _board.Open(session);
            ResetScreen();
        }

        private void ResetScreen()
        {
            Phase = InvestigationPhase.Free;
            _pendingShadow = null;
            _opening = false;
            _lookUp = false;
            _look = 0;
            _dimmed = false;
            _dim = 0;
            _waitForRelease = true;
            _board.Settle();
            _board.HideBubble();
            Render(0);
        }

        /// <summary>Ends the game and leaves only a message, for example when the data is broken.</summary>
        public void Stop(string message)
        {
            Caller.Cancel();
            Phase = InvestigationPhase.Closed;
            Message = message;
            _opening = false;
            // Before the first game nothing else draws it.
            _board.ShowMessage(message);
        }

        private void PlayOpening()
        {
            PlayScenes(InvestigationRules.Scenes(Session.Data, Session.State, CallAction.Progress, CallAction.Intro), true, false, completed =>
            {
                // PlayScenes has just written down why. Without it a restart that fails again explains nothing.
                if (!completed) Stop(OpeningStopped + "\n" + Message);
                else PlayScenes(InvestigationRules.Scenes(Session.Data, Session.State, CallAction.Progress, CallAction.Board), false, false, all =>
                {
                    if (all) Return();
                    else Stop(OpeningStopped + "\n" + Message);
                });
            });
        }

        // ---- Scenes ----

        /// <summary>One request, whatever its outcome, always ends in <paramref name="next"/>, which learns whether every scene played.</summary>
        private void PlayScenes(IReadOnlyList<string> scenes, bool backdrop, bool dimmed, Action<bool> next)
        {
            if (scenes.Count == 0)
            {
                next(true);
                return;
            }
            Phase = InvestigationPhase.Scene;
            _dimmed = dimmed;
            _board.HideBubble();
            Session.BeginScenes(scenes, _lookUp);
            if (Caller.TryPlay(Session.Data.Scenario, _catalog, scenes, backdrop, result =>
                {
                    if (result.Status != VnStatus.Completed) Message = "장면이 끝까지 재생되지 않았습니다. " + result.Error;
                    EndRequest(result.CompletedScenes, result.Status == VnStatus.Faulted);
                    next(result.Status == VnStatus.Completed);
                }, out var error)) return;
            Message = "장면을 재생할 수 없습니다. " + error;
            Debug.LogError(Message, this);
            EndRequest(Array.Empty<string>(), true);
            next(false);
        }

        private void EndRequest(IReadOnlyList<string> completed, bool broken)
        {
            _lookUp = Session.State.Request.ReturnToDemonView;
            Session.EndScenes(completed, broken);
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

        // ---- Input ----

        private void OnLook(InputAction.CallbackContext context)
        {
            if (TakesInput) TurnLook();
        }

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
            if (LookMoving || _lookUp) TurnLook();
            else TryMove(id);
        }

        private void OnMemos(string id)
        {
            if (LookMoving || _lookUp) TurnLook();
            else Message = $"이 장소의 메모 {_board.Places[id].MemoCount}장. 수첩은 개발 예정입니다.";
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
            if (line != null) _board.ShowBubble(line.Text);
        }

        /// <summary>Walks to a neighbouring place. Does nothing for other places or while input is closed.</summary>
        public bool TryMove(string to)
        {
            if (!TakesInput || LookMoving || _lookUp || !Session.TryMove(to, out var move)) return false;
            Message = null;
            // The last move may still be on its way. Its results are already settled, so show them first.
            _board.SettleHand();
            _board.WalkDetective(move);
            if (move.Scenes.Count == 0) _board.CarryShadow(move);
            else
            {
                Phase = InvestigationPhase.Walking;
                _pendingShadow = move;
            }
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
            Render(dt);

            var before = Phase;
            if (Phase == InvestigationPhase.Walking && !_board.DetectiveWalking) PlayScenes(_pendingShadow.Value.Scenes, false, true, _ => Return());
            else if (Phase == InvestigationPhase.Scene && Session.State.Request.Active) TrackScene();
            else if (Phase == InvestigationPhase.Returning && !LookMoving && _dim <= 0)
            {
                Phase = InvestigationPhase.Free;
                // Only now, so the player sees it.
                if (_pendingShadow.HasValue) _board.CarryShadow(_pendingShadow.Value);
                _pendingShadow = null;
            }
            // Panels of the old phase must not stay for another frame.
            if (Phase != before) Render(0);
        }

        private void TrackScene()
        {
            var group = _vn.Runner.Group;
            if (group != null) Session.SetScenePosition(Session.State.Request.Scenes.IndexOf(group.Scene.Id), group.Step);
        }

        private void Render(float dt)
        {
            _board.ShowMessage(Message);
            _board.Render(dt, _look, _dim, Phase == InvestigationPhase.Free || Phase == InvestigationPhase.Walking,
                Phase == InvestigationPhase.Free && !_lookUp && !LookMoving);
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
