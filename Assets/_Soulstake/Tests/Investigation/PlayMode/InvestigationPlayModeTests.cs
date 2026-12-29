#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using Soulstake.VisualNovel;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Soulstake.Investigation.Tests
{
    /// <summary>Runs the real review scene with the public sample unless a test says otherwise.</summary>
    public class InvestigationPlayModeTests
    {
        private const string ScenePath = "Assets/_Soulstake/Scenes/Investigation/InvestigationReview.unity";
        private const string SamplePath = "Assets/_Soulstake/Data/Investigation/Sample/SampleInvestigation.asset";

        private InvestigationReviewPanel _panel;
        private InvestigationPlayer _player;
        private Keyboard _keyboard;
        private Mouse _mouse;
        private InputSettings.BackgroundBehavior _background;
        private InputSettings.EditorInputBehaviorInPlayMode _editorInput;

        private bool _novelFirst;

        private VnRunner Runner => _player.Vn.Runner;
        private BoardView Board => _player.Board;
        private InvestigationState State => _player.Session.State;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            // Lets virtual devices work while the editor window is not focused.
            _background = InputSystem.settings.backgroundBehavior;
            _editorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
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
            InputSystem.settings.backgroundBehavior = _background;
            InputSystem.settings.editorInputBehaviorInPlayMode = _editorInput;
            if (_player != null) Object.Destroy(_player.transform.root.gameObject);
            yield return null;
        }

        private void Skip(float seconds)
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
        private void PlayScene()
        {
            for (var i = 0; _player.Phase == InvestigationPhase.Scene; i++)
            {
                Assert.Less(i, 20000, "The scene never ends.");
                Runner.Advance();
                Skip(0.1f);
            }
        }

        private void MoveAndFinish(string to)
        {
            Assert.IsTrue(_player.TryMove(to), to);
            Skip(1);
            PlayScene();
            Skip(1);
            Assert.AreEqual(InvestigationPhase.Free, _player.Phase);
        }

        private IEnumerator Press(Key key)
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(key));
            yield return null;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
        }

        private IEnumerator Mouse(Vector2 position, bool down)
        {
            var state = new MouseState { position = position };
            InputSystem.QueueStateEvent(_mouse, down ? state.WithButton(MouseButton.Left) : state);
            yield return null;
        }

        private IEnumerator Click(Vector2 position)
        {
            yield return Mouse(position, false);
            yield return Mouse(position, true);
            yield return Mouse(position, false);
        }

        private Vector2 At(string place) => Board.Places[place].Disc.position;

        [UnityTest]
        public IEnumerator Opening_PlaysThenHandsTheBoardOver()
        {
            _panel.StartAt(InvestigationStart.Intro);
            Assert.AreEqual(InvestigationPhase.Scene, _player.Phase);
            Assert.IsTrue(_player.Vn.Shown);
            Assert.IsTrue(_player.Vn.Backdrop);
            Assert.IsFalse(_player.Session.IsReviewState);
            Assert.IsFalse(_player.TryMove("room3"));
            while (State.Request.Scenes.SequenceEqual(new[] { "s_open" }))
            {
                Runner.Advance();
                Skip(0.1f);
            }
            CollectionAssert.AreEqual(new[] { "s_board" }, State.Request.Scenes);
            Assert.IsFalse(_player.Vn.Backdrop, "The board shows behind its own introduction.");
            PlayScene();
            Assert.AreEqual(InvestigationPhase.Returning, _player.Phase);
            Assert.IsFalse(_player.Vn.Shown);
            Skip(1);
            yield return null;
            Assert.IsTrue(_player.TakesInput);
            Assert.AreEqual(0, _player.Look, "Back to the view from before the scene.");
            CollectionAssert.AreEqual(new[] { "s_open", "s_board" }, State.PlayedScenes);
            Assert.IsTrue(Board.HudVisible);
            Assert.IsNull(_panel.Notice);
        }

        [UnityTest]
        public IEnumerator DemonLine_WaitsUntilTheDemonIsInView()
        {
            _panel.StartAt(InvestigationStart.Intro);
            while (Runner.Group == null || Runner.Group.Say?.TextId != "s_board_003")
            {
                Runner.Advance();
                Skip(0.05f);
            }
            Assert.IsTrue(_player.LookingUp);
            Assert.Less(_player.Look, 1);
            Runner.Advance();
            Runner.Advance();
            Assert.AreEqual("s_board_003", Runner.Group.Say.TextId, "Input cannot skip the held line.");
            Assert.IsFalse(Runner.ReadyForInput);
            Assert.IsFalse(Runner.State.Dialogue.Visible, "Neither the old line nor the new one.");
            Skip(0.6f);
            Assert.AreEqual(1, _player.Look);
            PlayScene();
            yield return null;
        }

        [UnityTest]
        public IEnumerator PlainMove_SettlesAtOnceAndAnimatesAfterwards()
        {
            Assert.IsTrue(_player.TryMove("room3"));
            Assert.AreEqual("room3", State.Detective);
            Assert.AreEqual("room8", State.Shadow);
            Assert.AreEqual(InvestigationPhase.Free, _player.Phase);
            Assert.IsTrue(Board.DetectiveWalking);
            Assert.IsTrue(Board.HandMoving);

            // The next move does not wait, and the shadow is never left behind.
            Assert.IsTrue(_player.TryMove("room2"));
            Assert.AreEqual("room5", State.Shadow);
            Assert.AreEqual("room5", Board.ShadowAt);
            Skip(2);
            Assert.IsFalse(Board.HandMoving);
            Assert.AreEqual("room2", Board.DetectiveAt);
            Assert.Less(Vector2.Distance(Board.Shadow.position, At("room5")), Board.Places["room5"].Disc.rect.width * Board.Shadow.lossyScale.x);
            yield return null;
        }

        [UnityTest]
        public IEnumerator FirstVisit_WalkSceneReturnShadow_InThatOrder()
        {
            Assert.IsTrue(_player.TryMove("room5"));
            Assert.AreEqual(InvestigationPhase.Walking, _player.Phase);
            Assert.IsFalse(Board.HandMoving);
            Assert.AreEqual("room10", Board.ShadowAt, "Shown later.");
            Assert.AreEqual("room8", State.Shadow, "But already decided.");
            Assert.IsFalse(_player.TryMove("room2"));
            Skip(0.45f);
            Assert.AreEqual(InvestigationPhase.Scene, _player.Phase);
            Assert.IsFalse(Board.HudVisible);
            Skip(0.6f);
            Assert.Greater(Board.Dim.color.a, 0.5f);
            Assert.IsEmpty(State.PlayedScenes.Where(s => s == "s_see_room5"));
            PlayScene();
            Assert.AreEqual(InvestigationPhase.Returning, _player.Phase);
            CollectionAssert.Contains(State.PlayedScenes, "s_see_room5");
            Assert.IsFalse(Board.HandMoving);
            Skip(0.5f);
            Assert.AreEqual(InvestigationPhase.Free, _player.Phase);
            Assert.AreEqual("room8", Board.ShadowAt);
            Assert.IsTrue(Board.HandMoving);
            Assert.IsFalse(Board.Dim.enabled);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Look_TurnsReversesAndSettlesTheHand()
        {
            Assert.IsTrue(_player.TryMove("room3"));
            yield return Press(Key.Space);
            Assert.IsTrue(_player.LookingUp);
            Assert.IsFalse(Board.HandMoving, "The shadow stands at its place before the view moves.");
            Assert.AreEqual("room8", Board.ShadowAt);
            Assert.IsFalse(_player.TryMove("room2"), "No moves while the view changes.");
            var look = _player.Look;
            Assert.Less(look, 1);
            yield return Press(Key.Space);
            Assert.IsFalse(_player.LookingUp);
            Skip(1);
            Assert.AreEqual(0, _player.Look);

            yield return Press(Key.Space);
            Skip(1);
            Assert.AreEqual(1, _player.Look);
            Assert.IsFalse(_player.TryMove("room2"));
            Assert.IsFalse(Board.ActionsVisible);
            yield return Click(At("room2"));
            Assert.IsFalse(_player.LookingUp, "The board leads back down.");
            Assert.AreEqual("room3", State.Detective);
        }

        [UnityTest]
        public IEnumerator Mouse_MovesOnlyToNeighboursAndNeedsAFullClick()
        {
            yield return Click(At("room8"));
            Assert.AreEqual("room2", State.Detective);
            Assert.IsFalse(_player.LookingUp);

            yield return Mouse(At("room3"), true);
            yield return Mouse(At("room8"), false);
            Assert.AreEqual("room2", State.Detective, "Released somewhere else.");

            Assert.AreEqual(2, Board.Places["room2"].MemoCount);
            yield return Click(Board.Places["room2"].Badge.position);
            StringAssert.Contains("2장", _player.Message);
            Assert.AreEqual("room2", State.Detective);

            Assert.IsTrue(Board.Places["room3"].Open);
            Assert.IsFalse(Board.Places["room8"].Open);
            yield return Click(At("room3"));
            Assert.AreEqual("room3", State.Detective);
        }

        [UnityTest]
        public IEnumerator Mouse_DemonSpeaksOnlyInHisView()
        {
            Skip(0.1f);
            yield return Click(new Vector2(Screen.width * 0.46f, Screen.height * 0.99f));
            Assert.IsTrue(_player.LookingUp);
            Skip(1);
            Assert.IsNull(Board.Bubble);
            yield return Click(Board.Demon.position);
            Assert.AreEqual("처음 묻는구나.", Board.Bubble);
            yield return Click(Board.Demon.position);
            Assert.AreEqual("쪽지가 몇 장 없구나.", Board.Bubble);
            yield return Press(Key.Space);
            Assert.IsNull(Board.Bubble);
            Assert.IsTrue(State.DemonHasSpoken);
        }

        [UnityTest]
        public IEnumerator EnterOrMouseHeldAtTheEndOfAScene_DoesNothingOnTheBoard()
        {
            foreach (var mouse in new[] { false, true })
            {
                _panel.StartAt(InvestigationStart.Board);
                yield return null;
                Assert.IsTrue(_player.TryMove("room5"));
                Skip(1);
                Assert.AreEqual(InvestigationPhase.Scene, _player.Phase);
                if (mouse) yield return Mouse(At("room2"), true);
                else
                {
                    InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.Enter));
                    yield return null;
                }
                PlayScene();
                Skip(1);
                var place = State.Detective;
                if (!mouse)
                {
                    Assert.IsFalse(_player.TakesInput);
                    InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
                }
                else yield return Mouse(At("room2"), false);
                yield return null;
                yield return null;
                Assert.AreEqual(place, State.Detective);
                Assert.IsFalse(_player.LookingUp);
                Assert.IsTrue(_player.TakesInput);
            }
        }

        [UnityTest]
        public IEnumerator InputHeldAtTheEndOfAScene_DoesNothingOnTheBoard()
        {
            Assert.IsTrue(_player.TryMove("room5"));
            Skip(1);
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.Space));
            yield return null;
            PlayScene();
            Skip(1);
            Assert.AreEqual(InvestigationPhase.Free, _player.Phase);
            Assert.IsFalse(_player.TakesInput);
            Assert.IsFalse(_player.LookingUp);
            Assert.IsFalse(_player.TryMove("room2"));
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
            yield return null;
            Assert.IsTrue(_player.TakesInput);
            Assert.IsFalse(_player.LookingUp);
            yield return Press(Key.Space);
            Assert.IsTrue(_player.LookingUp);
        }

        [UnityTest]
        public IEnumerator Cancel_KeepsTheMoveButNotTheScene()
        {
            Assert.IsTrue(_player.TryMove("room5"));
            Skip(1);
            _player.Vn.Cancel();
            Assert.AreEqual(InvestigationPhase.Returning, _player.Phase);
            Skip(1);
            Assert.AreEqual("room5", State.Detective);
            Assert.IsFalse(State.Request.Active);
            CollectionAssert.DoesNotContain(State.PlayedScenes, "s_see_room5");
            Assert.IsNotNull(_player.Message);
            yield return null;
            MoveAndFinish("room2");
            yield return null;
            MoveAndFinish("room5");
            CollectionAssert.Contains(State.PlayedScenes, "s_see_room5");
        }

        [UnityTest]
        public IEnumerator SceneThatCannotPlay_LeavesAUsableBoard()
        {
            var call = _panel.Data.Calls.First(c => c.Scene == "s_see_room5");
            call.Scene = "s_none";
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("장면을 재생할 수 없습니다"));
            Assert.IsTrue(_player.TryMove("room5"));
            Skip(1.5f);
            Assert.AreEqual(InvestigationPhase.Free, _player.Phase);
            Assert.IsNotNull(_player.Message);
            Assert.AreEqual("room5", State.Detective);
            Assert.AreEqual("room8", Board.ShadowAt);
            yield return null;
            Assert.IsTrue(_player.TryMove("room2"));
            yield return null;
            Assert.IsTrue(_player.TryMove("room5"));
            Skip(1);
            Assert.AreEqual(InvestigationPhase.Free, _player.Phase, "Not tried again.");
        }

        [UnityTest]
        public IEnumerator DisabledOpening_AsksForARestart()
        {
            _panel.StartAt(InvestigationStart.Intro);
            _player.gameObject.SetActive(false);
            yield return null;
            _player.gameObject.SetActive(true);
            yield return null;
            Assert.AreEqual(InvestigationPhase.Closed, _player.Phase);
            Assert.IsNotNull(_player.Message);
            _panel.StartAtPrologue();
            _player.gameObject.SetActive(false);
            _player.gameObject.SetActive(true);
            yield return null;
            Assert.AreEqual(InvestigationPhase.Closed, _player.Phase);
            _panel.Restart();
            Assert.AreEqual(InvestigationPhase.Scene, _player.Phase);
        }

        [UnityTest]
        public IEnumerator Stop_ShowsTheReasonOnceWithoutOlderMessages()
        {
            _player.Stop("a");
            _player.Stop("a");
            Assert.AreEqual("a", _player.Message);
            Assert.AreEqual("a", Board.Message);

            // A scene of the opening that cannot play still tells why.
            _panel.Data.Calls.First(c => c.Scene == "s_open").Scene = "s_none";
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("장면을 재생할 수 없습니다"));
            _panel.StartAt(InvestigationStart.Intro);
            Assert.AreEqual(InvestigationPhase.Closed, _player.Phase);
            StringAssert.Contains("다시 시작해 주세요", _player.Message);
            StringAssert.Contains("장면을 재생할 수 없습니다", _player.Message);
            Assert.AreEqual(_player.Message, Board.Message);
            yield return null;
        }

        [UnityTest]
        public IEnumerator BrokenData_IsExplainedOnScreenFromTheFirstFrame()
        {
            var provider = InvestigationContent.LocalContentProvider;
            var broken = Object.Instantiate(_panel.Content);
            broken.SourceProblems.Add(new VnSourceProblem { Code = "source.missing", Table = "x", Message = "없음" });
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("source.missing"));
            try
            {
                InvestigationContent.LocalContentProvider = () => broken;
                yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
                yield return null;
                yield return null;
                _player = Object.FindAnyObjectByType<InvestigationPlayer>();
                Assert.IsNull(_player.Session);
                Assert.AreEqual(InvestigationPhase.Closed, _player.Phase);
                StringAssert.Contains("데이터 오류", Board.Message);
            }
            finally
            {
                InvestigationContent.LocalContentProvider = provider;
            }
        }

        [UnityTest]
        public IEnumerator Restart_DropsTheOldSceneSilently()
        {
            Assert.IsTrue(_player.TryMove("room5"));
            Skip(1);
            var old = _player.Session;
            _panel.StartAt(InvestigationStart.Board);
            Assert.AreNotSame(old, _player.Session);
            Assert.AreEqual(InvestigationPhase.Free, _player.Phase);
            Assert.IsFalse(_player.Vn.Shown);
            Assert.AreEqual("room2", State.Detective);
            Assert.AreEqual("room2", Board.DetectiveAt);
            CollectionAssert.AreEquivalent(new[] { "s_open", "s_board" }, State.PlayedScenes);
            yield return null;
            Assert.IsTrue(_player.TakesInput);
        }

        [UnityTest]
        public IEnumerator Disable_SettlesAndTheGameGoesOn()
        {
            Assert.IsTrue(_player.TryMove("room5"));
            Skip(1);
            Assert.AreEqual(InvestigationPhase.Scene, _player.Phase);
            _player.gameObject.SetActive(false);
            yield return null;
            _player.gameObject.SetActive(true);
            yield return null;
            Skip(0.1f);
            Assert.AreEqual(InvestigationPhase.Free, _player.Phase);
            Assert.AreEqual("room5", State.Detective);
            Assert.AreEqual("room8", Board.ShadowAt);
            Assert.IsFalse(_player.Vn.Shown);
            CollectionAssert.DoesNotContain(State.PlayedScenes, "s_see_room5");
            yield return null;
            MoveAndFinish("room2");
            yield return null;
            MoveAndFinish("room5");
            Assert.AreEqual(1, State.PlayedScenes.Count(s => s == "s_see_room5"), "Subscribed once.");
        }

        /// <summary>Unity does not promise which component is disabled first.</summary>
        public enum DisableOrder { InvestigationFirst, NovelFirst, WholeScreen }

        private void SetEnabled(DisableOrder order, bool value)
        {
            if (order == DisableOrder.WholeScreen)
            {
                _player.transform.root.gameObject.SetActive(value);
                return;
            }
            if (order == DisableOrder.InvestigationFirst) _player.enabled = value;
            _player.Vn.enabled = value;
            if (order == DisableOrder.NovelFirst) _player.enabled = value;
        }

        [UnityTest]
        public IEnumerator Disable_RightAfterASceneEnded_KeepsThatScene([Values] DisableOrder order)
        {
            MoveAndFinish("room12");
            yield return null;
            Assert.IsTrue(_player.TryMove("room8"));
            Skip(1);
            CollectionAssert.AreEqual(new[] { "s_see_room8", "s_see_room8b" }, State.Request.Scenes);

            // Only the novel gets its frames, so the investigation has not seen the second scene yet.
            for (var i = 0; Runner.CompletedScenes.Count == 0; i++)
            {
                Assert.Less(i, 5000, "The first scene never ends.");
                Runner.Advance();
                _player.Vn.Step(0.05f);
            }
            Assert.AreEqual("s_see_room8b", Runner.Group.Scene.Id);
            Assert.AreEqual(0, State.Request.Index, "The recorded position is one frame old.");

            SetEnabled(order, false);
            Assert.IsFalse(State.Request.Active);
            Assert.AreEqual(1, State.PlayedScenes.Count(s => s == "s_see_room8"));
            CollectionAssert.DoesNotContain(State.PlayedScenes, "s_see_room8b", "It had only begun.");
            yield return null;
            SetEnabled(order, true);
            yield return null;
            Skip(1);
            yield return null;
            Assert.AreEqual(InvestigationPhase.Free, _player.Phase);
            Assert.AreEqual("room8", State.Detective);

            MoveAndFinish("room12");
            yield return null;
            Assert.IsTrue(_player.TryMove("room8"));
            Skip(1);
            CollectionAssert.AreEqual(new[] { "s_see_room8b" }, State.Request.Scenes, "Only the unfinished scene is left.");
            PlayScene();
            Assert.AreEqual(1, State.PlayedScenes.Count(s => s == "s_see_room8b"));
        }

        [UnityTest]
        public IEnumerator Disable_InTheOpening_ClosesInEveryOrder([Values] DisableOrder order)
        {
            _panel.StartAt(InvestigationStart.Intro);
            Skip(0.2f);
            SetEnabled(order, false);
            Assert.AreEqual(InvestigationPhase.Closed, _player.Phase);
            Assert.IsFalse(State.Request.Active);
            CollectionAssert.IsEmpty(State.PlayedScenes);
            yield return null;
            SetEnabled(order, true);
            yield return null;
            Assert.AreEqual(InvestigationPhase.Closed, _player.Phase);
            Assert.IsNotNull(_player.Message);
            _panel.StartAt(InvestigationStart.Intro);
            PlayScene();
            CollectionAssert.AreEqual(new[] { "s_open", "s_board" }, State.PlayedScenes);
        }

        [UnityTest]
        public IEnumerator ReviewStates_AreMarkedAndUseTheRealRules()
        {
            _panel.GiveTalkMemos();
            CollectionAssert.Contains(State.Memos, "note4");
            _panel.VisitPlaces(1);
            yield return null;
            Assert.IsNotNull(_panel.Notice);
            Assert.AreEqual(2, State.Visited.Count);
            _panel.VisitPlaces(0);
            Assert.AreEqual(3, State.Visited.Count);
            yield return null;
            MoveAndFinish("room3");
            CollectionAssert.Contains(State.PlayedScenes, "s_talk");
            _panel.VisitPlaces(1);
            Assert.AreEqual(2, State.Visited.Count, "Works backwards too.");
            yield return null;
            MoveAndFinish("room2");
            yield return null;
            MoveAndFinish("room5");
            _panel.VisitPlaces(1);
            CollectionAssert.Contains(State.PlayedScenes, "s_see_room5", "The place he stands on has been visited.");
            CollectionAssert.DoesNotContain(State.PlayedScenes, "s_talk");

            _panel.ShadowOnDetective();
            Skip(0.1f);
            Assert.IsTrue(Board.SamePlaceMarkVisible);
            _panel.ChangeIncense();
            Assert.AreEqual(5, State.Incense);
        }

        [UnityTest]
        public IEnumerator Prologue_LeadsIntoTheOpening()
        {
            _panel.StartAtPrologue();
            Assert.AreEqual(InvestigationPhase.Scene, _player.Phase);
            Assert.IsFalse(State.Request.Active);
            for (var i = 0; !State.Request.Active; i++)
            {
                Assert.Less(i, 5000, "The prologue never ends.");
                if (Runner.Phase == VnPhase.Choosing) Runner.Choose(Runner.Group.Choices.Count - 1);
                Runner.Advance();
                Skip(0.2f);
            }
            CollectionAssert.AreEqual(new[] { "s_open" }, State.Request.Scenes);
            Assert.IsFalse(_player.Session.IsReviewState);
            yield return null;
        }

        [UnityTest]
        public IEnumerator LocalChapter_PlaysItsOpeningAndEveryFirstVisit()
        {
            var content = InvestigationContent.LocalContentProvider?.Invoke();
            if (content == null) Assert.Ignore("비공개 챕터 데이터가 없어 검사하지 않았습니다.");
            _panel.Open(content);
            Assert.IsNotNull(_panel.Data, "로컬 챕터를 불러올 수 없습니다.");
            _panel.StartAt(InvestigationStart.Intro);
            PlayScene();
            Skip(1);
            yield return null;
            while (State.Visited.Count < _panel.Data.Places.Count)
            {
                var target = _panel.Data.Places.Where(p => !State.Visited.Contains(p.Id))
                    .OrderBy(p => InvestigationRules.Distance(_panel.Data, State.Detective, p.Id)).First().Id;
                var next = _panel.Data.FindPlace(State.Detective).Neighbours.OrderBy(n => InvestigationRules.Distance(_panel.Data, n, target)).First();
                MoveAndFinish(next);
                yield return null;
            }
            // The special talk needs no more than all places, so it plays on the next move at the latest.
            MoveAndFinish(_panel.Data.FindPlace(State.Detective).Neighbours[0]);
            Assert.IsNull(_player.Message);
            var expected = _panel.Data.Calls.Where(c => c.All.All(x => InvestigationRules.Holds(x, State) || x.Kind == CallConditionKind.PlayedScene)).Select(c => c.Scene);
            CollectionAssert.IsSubsetOf(expected, State.PlayedScenes);
        }
    }
}
#endif
