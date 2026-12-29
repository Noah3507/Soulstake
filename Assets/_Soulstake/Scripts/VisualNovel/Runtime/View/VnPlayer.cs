using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

namespace Soulstake.VisualNovel
{
    public sealed class VnResult
    {
        /// <summary>Completed, Cancelled or Faulted.</summary>
        public VnStatus Status;
        public string LastScene;
        public IReadOnlyList<string> Choices;
        /// <summary>Scenes played to their end, also when a later one was cancelled or failed.</summary>
        public IReadOnlyList<string> CompletedScenes;
        public string Error;
    }

    /// <summary>
    /// Entry point for other systems: call <see cref="Play"/>, listen to <see cref="Finished"/>,
    /// and call <see cref="Clear"/> when the last picture should go away.
    /// </summary>
    public sealed class VnPlayer : MonoBehaviour
    {
        /// <summary>Longest time one frame may add, so returning focus never skips effects.</summary>
        private const float MaxFrameSeconds = 0.1f;

        [SerializeField] private VnSettings _settings;
        [SerializeField] private VnStageView _stage;
        [SerializeField] private VnAudioView _audio;
        [SerializeField] private VnChoiceView _choices;
        [SerializeField] private VnAdvanceArea _advanceArea;
        [SerializeField] private Image _backdrop;
        [SerializeField] private InputAction _advanceAction;

        private VnRunner _runner;
        private VnResourceCatalog _catalog;
        private TMP_FontAsset _font;
        private Canvas _canvas;
        private GraphicRaycaster _raycaster;
        private bool _advanceRequested;
        private int _blockedFrame = -1;
        private bool _running;

        public event Action<VnResult> Finished;

        public VnRunner Runner => _runner ??= new VnRunner(_settings.Engine)
        {
            SoundSeconds = id => VnAudioView.SfxSeconds(id, _catalog, _settings)
        };
        public VnStageView Stage => _stage;
        public VnAudioView Audio => _audio;
        public VnChoiceView Choices => _choices;
        public VnSettings Settings => _settings;

        /// <summary>
        /// Draws and takes input. Turn off to let another screen show and be clicked. Playback itself is not
        /// touched, unlike deactivating the object, which cancels it.
        /// </summary>
        public bool Shown
        {
            get => Canvas.enabled;
            set
            {
                Canvas.enabled = value;
                (_raycaster != null ? _raycaster : _raycaster = GetComponent<GraphicRaycaster>()).enabled = value;
                if (!value) _advanceRequested = false;
            }
        }

        /// <summary>Black behind every picture. Turn off to play over another screen.</summary>
        public bool Backdrop
        {
            get => _backdrop.enabled;
            set => _backdrop.enabled = value;
        }

        private Canvas Canvas => _canvas != null ? _canvas : _canvas = GetComponent<Canvas>();

        /// <summary>Skips flash and shake visuals. Timing stays the same.</summary>
        public bool ReduceMotion { get; set; }

        private void Awake()
        {
            // Built in memory: a font asset on disk would collect the glyphs of whatever scenario is played.
            if (_settings.Font != null)
            {
                _font = TMP_FontAsset.CreateFontAsset(_settings.Font, 64, 6, GlyphRenderMode.SDFAA, 2048, 2048);
                _font.name = _settings.Font.name + " (runtime)";
                foreach (var text in GetComponentsInChildren<TMP_Text>(true)) UseFont(text);
            }
        }

        public void UseFont(TMP_Text text)
        {
            if (_font != null) text.font = _font;
        }

        private void OnEnable()
        {
            _advanceArea.Pressed += RequestAdvance;
            _choices.Chosen += OnChosen;
            _advanceAction.performed += OnAdvanceAction;
            _advanceAction.Enable();
            Render(0);
        }

        private void OnDisable()
        {
            _advanceArea.Pressed -= RequestAdvance;
            _choices.Chosen -= OnChosen;
            _advanceAction.performed -= OnAdvanceAction;
            _advanceAction.Disable();
            _advanceRequested = false;
            Cancel();
            _audio.Silence();
        }

        private void OnDestroy()
        {
            if (_font == null) return;
            foreach (var texture in _font.atlasTextures) Destroy(texture);
            Destroy(_font.material);
            Destroy(_font);
        }

        /// <summary>Starts from the first scene. Ends a running scenario as cancelled first.</summary>
        public void Play(VnScenario scenario, VnResourceCatalog catalog)
        {
            Cancel();
            _catalog = catalog;
            _advanceRequested = false;
            _running = true;
            Runner.Start(scenario);
            // The last picture of an earlier playback must not stay for another frame.
            Render(0);
        }

        /// <summary>
        /// Plays the listed scenes in order as one request with one <see cref="Finished"/>. A list that cannot be
        /// played changes nothing and leaves the current playback alone.
        /// </summary>
        public bool TryPlay(VnScenario scenario, VnResourceCatalog catalog, IReadOnlyList<string> scenes, out string error)
        {
            error = VnRunner.SequenceError(scenario, scenes);
            if (error != null) return false;
            Cancel();
            _catalog = catalog;
            _advanceRequested = false;
            _running = true;
            var started = Runner.TryStart(scenario, scenes, out error);
            Render(0);
            return started;
        }

        /// <summary>Starts at a step with the stage computed from the commands before it.</summary>
        public bool PlayFrom(VnScenario scenario, VnResourceCatalog catalog, VnGroup group, IReadOnlyList<string> path, out string error)
        {
            // Try on a spare runner first, so a failed jump leaves the current playback alone.
            if (!new VnRunner(_settings.Engine).TrySeek(scenario, group, path, out error)) return false;
            Cancel();
            _catalog = catalog;
            _advanceRequested = false;
            _running = true;
            return Runner.TrySeek(scenario, group, path, out error);
        }

        public void Cancel()
        {
            if (!_running) return;
            var result = Result(VnStatus.Cancelled);
            Runner.Cancel();
            Finish(result);
        }

        /// <summary>Cancels if needed and empties the screen.</summary>
        public void Clear()
        {
            Cancel();
            Runner.Clear();
        }

        /// <summary>Several requests in one frame count as one.</summary>
        public void RequestAdvance() => _advanceRequested = true;

        /// <summary>Ignores advance input for this frame. Used by buttons that share a key with it.</summary>
        public void BlockAdvanceThisFrame() => _blockedFrame = Time.frameCount;

        private void OnAdvanceAction(InputAction.CallbackContext context)
        {
            if (Shown) RequestAdvance();
        }

        private void OnChosen(int index)
        {
            BlockAdvanceThisFrame();
            Runner.Choose(index);
        }

        private void Update() => Step(Mathf.Min(Time.unscaledDeltaTime, MaxFrameSeconds));

        /// <summary>One frame of playback. Public so tests can drive time themselves.</summary>
        public void Step(float dt)
        {
            if (_advanceRequested && _blockedFrame != Time.frameCount) Runner.Advance();
            // Unused input is dropped, never queued for the next line.
            _advanceRequested = false;
            Runner.Tick(dt);
            Render(dt);

            if (!_running || Runner.Status == VnStatus.Running) return;
            if (Runner.Status == VnStatus.Faulted) Debug.LogError("비주얼노벨 재생 중단: " + Runner.Error, this);
            Finish(Result(Runner.Status));
        }

        private void Render(float dt)
        {
            _stage.Render(Runner, _catalog, _settings, ReduceMotion);
            _choices.Render(Runner);
            _audio.Render(Runner, _catalog, _settings, dt);
        }

        private VnResult Result(VnStatus status) => new VnResult
        {
            Status = status,
            LastScene = Runner.Group?.Scene.Id,
            Choices = Runner.ChoicesMade.ToArray(),
            CompletedScenes = Runner.CompletedScenes.ToArray(),
            Error = Runner.Error
        };

        private void Finish(VnResult result)
        {
            _running = false;
            Finished?.Invoke(result);
        }
    }
}
