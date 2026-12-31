#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Soulstake.VisualNovel;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Soulstake.Investigation.Tests
{
    /// <summary>Runs the real review scene with the public sample unless a test says otherwise.</summary>
    public abstract class InvestigationPlayModeFixture
    {
        protected const string ScenePath = "Assets/_Soulstake/Scenes/Investigation/InvestigationReview.unity";
        protected const string SamplePath = "Assets/_Soulstake/Data/Investigation/Sample/SampleInvestigation.asset";

        protected InvestigationReviewPanel _panel;
        protected InvestigationPlayer _player;
        protected Keyboard _keyboard;
        protected Mouse _mouse;
        private InputSettings.BackgroundBehavior _background;
        private InputSettings.EditorInputBehaviorInPlayMode _editorInput;

        private List<InputDevice> _real;

        private bool _novelFirst;

        protected VnRunner Runner => _player.Vn.Runner;
        protected BoardView Board => _player.Board;
        protected InvestigationState State => _player.Session.State;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            // Lets virtual devices work while the editor window is not focused.
            _background = InputSystem.settings.backgroundBehavior;
            _editorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            // A button that is really held down, on this computer, must not reach the game.
            _real = InputSystem.devices.Where(d => d.enabled && (d is Keyboard || d is Pointer)).ToList();
            foreach (var device in _real) InputSystem.DisableDevice(device);
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _mouse = InputSystem.AddDevice<Mouse>();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            _panel = Object.FindAnyObjectByType<InvestigationReviewPanel>();
            _player = Object.FindAnyObjectByType<InvestigationPlayer>();
            _panel.Open(AssetDatabase.LoadAssetAtPath<InvestigationContent>(SamplePath));
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            InputSystem.RemoveDevice(_keyboard);
            InputSystem.RemoveDevice(_mouse);
            foreach (var device in _real.Where(d => d.added)) InputSystem.EnableDevice(device);
            InputSystem.settings.backgroundBehavior = _background;
            InputSystem.settings.editorInputBehaviorInPlayMode = _editorInput;
            if (_player != null) Object.Destroy(_player.transform.root.gameObject);
            yield return null;
        }

        protected void Skip(float seconds)
        {
            // Unity does not promise which one updates first.
            for (var t = 0f; t < seconds; t += 0.05f)
            {
                _novelFirst = !_novelFirst;
                if (_novelFirst) _player.Vn.Step(0.05f);
                _player.Step(0.05f);
                if (!_novelFirst) _player.Vn.Step(0.05f);
            }
        }

        /// <summary>Plays the scenes that are running, line by line, and stops when the player leaves the scene phase.</summary>
        protected void PlayScene()
        {
            for (var i = 0; _player.Phase == InvestigationPhase.Scene; i++)
            {
                Assert.Less(i, 20000, "The scene never ends.");
                Runner.Advance();
                Skip(0.1f);
            }
        }

        /// <summary>The same, but stops in the very frame in which the novel hands over, before the investigation goes on.</summary>
        protected void PlaySceneUpToItsEnd()
        {
            for (var i = 0; _player.Phase == InvestigationPhase.Scene; i++)
            {
                Assert.Less(i, 20000, "The scene never ends.");
                Runner.Advance();
                _player.Step(0.05f);
                _player.Vn.Step(0.05f);
            }
        }

        protected void MoveAndFinish(string to)
        {
            Assert.IsTrue(_player.TryMove(to), to);
            Skip(1);
            PlayScene();
            Skip(1);
            Assert.AreEqual(InvestigationPhase.Free, _player.Phase);
        }

        protected IEnumerator Press(Key key)
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(key));
            yield return null;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
        }

        protected IEnumerator Mouse(Vector2 position, bool down)
        {
            var state = new MouseState { position = position };
            InputSystem.QueueStateEvent(_mouse, down ? state.WithButton(MouseButton.Left) : state);
            yield return null;
        }

        protected IEnumerator Click(Vector2 position)
        {
            yield return Mouse(position, false);
            yield return Mouse(position, true);
            yield return Mouse(position, false);
        }

        protected Vector2 At(string place) => Board.Places[place].Disc.position;

        protected static Vector2 Center(Component target)
        {
            var corners = new Vector3[4];
            ((RectTransform)target.transform).GetWorldCorners(corners);
            return (corners[0] + corners[2]) / 2;
        }

        protected IEnumerator Click(Component target)
        {
            Assert.IsNotNull(target);
            yield return Click(Center(target));
        }

        /// <summary>A review state at a place, with nothing else changed unless asked for.</summary>
        protected IEnumerator StartAt(string place, System.Action<InvestigationState> change = null)
        {
            _panel.StartWith(s =>
            {
                s.Detective = place;
                change?.Invoke(s);
            });
            yield return null;
            yield return null;
            Assert.IsTrue(_player.TakesInput);
        }

        protected IEnumerator Finish()
        {
            Assert.AreEqual(InvestigationPhase.Scene, _player.Phase);
            PlayScene();
            Skip(1);
            yield return null;
            yield return null;
            Assert.IsTrue(_player.TakesInput);
        }

        /// <summary>Presses and releases at once. The input module joins clicks of one frame, this does not.</summary>
        protected static void Tap(BoardClickArea area)
        {
            var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            area.OnPointerDown(pointer);
            area.OnPointerClick(pointer);
        }

        protected static void Tap(InvestigationButton button) => Tap(button.GetComponentInChildren<BoardClickArea>(true));

        protected void Choose(string memo)
        {
            var card = _player.Notebook.MemoCard(memo);
            if (card != null) Tap(card.Area);
        }

        public enum DisableOrder { InvestigationFirst, NovelFirst, WholeScreen }

        protected IEnumerator DisableAndEnable(DisableOrder order)
        {
            var screen = _player.transform.root.gameObject;
            if (order == DisableOrder.WholeScreen) screen.SetActive(false);
            else if (order == DisableOrder.InvestigationFirst)
            {
                _player.enabled = false;
                _player.Vn.enabled = false;
            }
            else
            {
                _player.Vn.enabled = false;
                _player.enabled = false;
            }
            yield return null;
            screen.SetActive(true);
            _player.Vn.enabled = _player.enabled = true;
            yield return null;
            yield return null;
        }
    }
}
#endif
