#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Soulstake.VisualNovel;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace Soulstake.Investigation.Tests
{
    /// <summary>Search screen, action buttons and notebook in the real review scene.</summary>
    public class InvestigationActionPlayModeTests : InvestigationPlayModeFixture
    {
        private ActionBar Actions => _player.Actions;
        private SearchView Search => _player.Search;
        private NotebookView Notebook => _player.Notebook;

        // ---- Searching ----

        [UnityTest]
        public IEnumerator Search_OpensPlaysReturnsToItselfAndCloses()
        {
            yield return StartAt("room10");
            Assert.IsFalse(Search.Visible);
            yield return Click(Actions.SearchButton);
            Assert.AreEqual(InvestigationScreen.Search, _player.Screen);
            Assert.IsTrue(Search.Visible);
            Assert.AreEqual("종탑", Search.Title);
            CollectionAssert.AreEquivalent(new[] { "room10_1", "room10_2" }, Search.Spots);
            Assert.IsFalse(Search.Spot("room10_1").Selected);

            yield return Click(Search.Spot("room10_1"));
            Assert.AreEqual(InvestigationPhase.Scene, _player.Phase);
            CollectionAssert.AreEqual(new[] { "s_found" }, State.Request.Scenes);
            Assert.IsTrue(State.Request.ReturnToSearch);
            CollectionAssert.Contains(State.Memos, "note4");
            Skip(0.6f);
            Assert.IsTrue(Search.Visible, "Dimmed behind the dialogue.");
            Assert.Greater(Board.Dim.color.a, 0.5f);
            yield return Finish();
            Assert.AreEqual(InvestigationScreen.Search, _player.Screen);
            Assert.IsTrue(Search.Visible);
            Assert.IsTrue(Search.Spot("room10_1").Selected);
            CollectionAssert.Contains(State.PlayedScenes, "s_found");

            // Once more: the scene plays, the memo stays one.
            yield return Click(Search.Spot("room10_1"));
            yield return Finish();
            Assert.AreEqual(1, State.Memos.Count(m => m == "note4"));

            yield return Click(Search.LeaveButton);
            Assert.AreEqual(InvestigationScreen.Board, _player.Screen);
            Assert.IsFalse(Search.Visible);
            Assert.AreEqual("room10", State.Detective);
            Assert.AreEqual(1, Board.Places["room10"].MemoCount);
        }

        [UnityTest]
        public IEnumerator Search_BlocksTheBoardTheViewAndEscape()
        {
            yield return StartAt("room3");
            var shadow = State.Shadow;
            Assert.IsTrue(_player.TryOpenSearch());
            yield return null;
            Assert.IsFalse(_player.TryMove("room2"));
            Assert.IsFalse(_player.TryAsk());
            Assert.IsFalse(_player.TryOpenNotebook());
            yield return Press(Key.Space);
            Assert.IsFalse(_player.LookingUp);
            yield return Press(Key.Escape);
            Assert.AreEqual(InvestigationScreen.Search, _player.Screen);
            yield return Click(At("room2"));
            Assert.AreEqual("room3", State.Detective);
            Assert.AreEqual(shadow, State.Shadow);
        }

        [UnityTest]
        public IEnumerator Search_HasSeveralScreensInOnePlace()
        {
            yield return StartAt("room3");
            yield return Click(Actions.SearchButton);
            CollectionAssert.AreEqual(new[] { "room3_1" }, Search.Spots);
            StringAssert.Contains("입구", Search.Title);
            StringAssert.Contains("안쪽", Search.ScreenButton.Label);
            var shadow = State.Shadow;
            yield return Click(Search.ScreenButton);
            CollectionAssert.AreEqual(new[] { "room3_2" }, Search.Spots);
            StringAssert.Contains("안쪽", Search.Title);
            yield return Click(Search.Spot("room3_2"));
            yield return Finish();
            CollectionAssert.AreEqual(new[] { "room3_2" }, Search.Spots, "Still the same screen.");
            yield return Click(Search.ScreenButton);
            CollectionAssert.AreEqual(new[] { "room3_1" }, Search.Spots);
            Assert.AreEqual("room3", State.Detective);
            Assert.AreEqual(shadow, State.Shadow);

            yield return Click(Search.LeaveButton);
            yield return Click(Actions.SearchButton);
            CollectionAssert.AreEqual(new[] { "room3_1" }, Search.Spots, "Starts at the main screen.");
        }

        [UnityTest]
        public IEnumerator Search_WithNothingToFind_SaysSo()
        {
            Assert.AreEqual("room2", State.Detective);
            Skip(0.1f);
            Assert.IsFalse(Actions.SearchButton.Usable);
            Assert.AreEqual(InvestigationText.NothingToSearch, Actions.SearchButton.Note);
            yield return Click(Actions.SearchButton);
            Assert.AreEqual(InvestigationScreen.Board, _player.Screen);
            Assert.IsFalse(_player.TryOpenSearch());
        }

        [UnityTest]
        public IEnumerator DemonLineWhileSearching_ShowsHimAndComesBack()
        {
            yield return StartAt("room10");
            yield return Click(Actions.SearchButton);
            yield return Click(Search.Spot("room10_2"));
            for (var i = 0; Runner.Group == null || Runner.Group.Say?.TextId != "s_bell_002"; i++)
            {
                Assert.Less(i, 5000);
                Runner.Advance();
                Skip(0.05f);
            }
            Assert.IsTrue(_player.LookingUp);
            Assert.IsFalse(Search.Visible);
            Assert.IsFalse(Runner.State.Dialogue.Visible, "Held until he is in view.");
            Skip(1);
            Assert.AreEqual(1, _player.Look);
            Assert.IsTrue(Runner.State.Dialogue.Visible);
            PlayScene();
            Assert.IsFalse(Search.Visible, "Not before the head is down again.");
            Skip(1);
            yield return null;
            yield return null;
            Assert.IsTrue(Search.Visible);
            Assert.AreEqual(0, _player.Look);
            Assert.AreEqual(InvestigationScreen.Search, _player.Screen);
            Assert.IsTrue(_player.TakesInput);
        }

        // ---- People ----

        [UnityTest]
        public IEnumerator PlaceName_IsReallyVisible()
        {
            yield return StartAt("room5");
            Assert.AreEqual("온실", Actions.PlaceName.text);
            Assert.IsTrue(Actions.PlaceName.isActiveAndEnabled);
            var name = new Vector3[4];
            var tab = new Vector3[4];
            Actions.PlaceName.rectTransform.GetWorldCorners(name);
            Actions.PersonTabs[0].Rect.GetWorldCorners(tab);
            Assert.Less(name[0].x + Actions.PlaceName.preferredWidth * Actions.PlaceName.transform.lossyScale.x, tab[0].x, "The people stand right of it.");
            foreach (var rect in Board.GetComponentsInChildren<RectTransform>(true))
                Assert.AreNotEqual(0, rect.lossyScale.x, rect.name);
        }

        [UnityTest]
        public IEnumerator PersonTabs_ChangeEverythingAboutThePerson()
        {
            Assert.IsNull(Actions.Person, "Nobody lives at the start.");
            Assert.IsFalse(Actions.AskButton.gameObject.activeInHierarchy);
            Assert.IsFalse(Actions.TalkVisible);
            yield return StartAt("room5");
            Assert.AreEqual(2, Actions.PersonTabs.Count);
            Assert.AreEqual("gardener", Actions.Person.Id);
            Assert.AreEqual("호감도 ○○", Actions.Favor);
            Assert.IsTrue(Actions.TalkVisible);
            Assert.IsTrue(Actions.AskButton.Usable);

            yield return Click(Actions.PersonTabs[1]);
            Assert.AreEqual("postman", Actions.Person.Id);
            Assert.IsTrue(Actions.PersonTabs[1].Selected);
            Assert.AreEqual("", Actions.Favor);
            Assert.IsFalse(Actions.TalkVisible);
            Assert.IsFalse(Actions.AskButton.Usable);
            Assert.AreEqual(InvestigationText.Hiding, Actions.AskButton.Note);
            Assert.IsFalse(_player.TryTalk(Approach.Ask));

            MoveAndFinish("room2");
            Assert.IsNull(Actions.Person);
            yield return null;
            yield return null;
            MoveAndFinish("room12");
            Assert.AreEqual("cook", Actions.Person.Id);
        }

        [UnityTest]
        public IEnumerator Talking_ShowsWhetherItWorked()
        {
            yield return StartAt("room5");
            var listen = Actions.ApproachButton(Approach.Listen);
            var ask = Actions.ApproachButton(Approach.Ask);
            Assert.AreEqual("", listen.Note);
            StringAssert.DoesNotContain(InvestigationText.FullFavor, Actions.TalkLabel);
            yield return Click(listen);
            CollectionAssert.AreEqual(new[] { "s_way_listen", "s_gardener_no" }, State.Request.Scenes);
            yield return Finish();
            Assert.AreEqual(InvestigationText.DidNotWork, listen.Note);
            Assert.AreEqual("호감도 ○○", Actions.Favor);
            for (var i = 0; i < 2; i++)
            {
                yield return Click(ask);
                yield return Finish();
            }
            Assert.AreEqual("호감도 ●●", Actions.Favor);
            Assert.AreEqual(InvestigationText.Worked, ask.Note);
            Assert.AreEqual(InvestigationText.DidNotWork, listen.Note, "Results stay readable.");
            StringAssert.Contains(InvestigationText.FullFavor, Actions.TalkLabel);
            Assert.IsFalse(ask.Usable);
            yield return Click(ask);
            Assert.AreEqual(InvestigationPhase.Free, _player.Phase);
            Assert.AreEqual(2, InvestigationRules.Favor(State, "gardener"));
            CollectionAssert.IsSubsetOf(new[] { "s_gardener1", "s_gardener2", "s_gardener_no" }, State.PlayedScenes);
        }

        [UnityTest]
        public IEnumerator Recall_IsBlockedWithoutAMemo()
        {
            yield return StartAt("room12");
            var recall = Actions.ApproachButton(Approach.Recall);
            Assert.IsFalse(recall.Usable);
            Assert.AreEqual(InvestigationText.NothingToRecall, recall.Note);
            yield return Click(recall);
            Assert.AreEqual(InvestigationPhase.Free, _player.Phase);
            yield return StartAt("room12", s => s.Memos.Add("note11"));
            Assert.IsTrue(recall.Usable);
        }

        [UnityTest]
        public IEnumerator Asking_GivesTheMemoAndShowsTheNextReason()
        {
            yield return StartAt("room5");
            Assert.IsFalse(Actions.NewMemoVisible);
            StringAssert.Contains("2장", Actions.NotebookButton.Note);
            yield return Click(Actions.AskButton);
            CollectionAssert.AreEqual(new[] { "s_note2" }, State.Request.Scenes);
            Assert.IsFalse(State.Request.ReturnToSearch);
            yield return Finish();
            Assert.AreEqual(InvestigationScreen.Board, _player.Screen);
            CollectionAssert.AreEqual(new[] { "note1", "note5", "note2" }, State.Memos);
            StringAssert.Contains("3장", Actions.NotebookButton.Note);
            Assert.IsTrue(Actions.NewMemoVisible);
            Assert.AreEqual(1, Board.Places["room5"].MemoCount);
            Assert.IsFalse(Actions.AskButton.Usable);
            StringAssert.Contains("호감도 1 필요", Actions.AskButton.Note);
            yield return Click(Actions.AskButton);
            Assert.AreEqual(InvestigationPhase.Free, _player.Phase);
            Assert.AreEqual(3, State.Memos.Count);
        }

        [UnityTest]
        public IEnumerator TwoClicksInOneFrame_CountOnce()
        {
            yield return StartAt("room5");
            Assert.IsTrue(_player.TryTalk(Approach.Ask));
            Assert.IsFalse(_player.TryTalk(Approach.Ask));
            Assert.IsFalse(_player.TryAsk());
            Assert.IsFalse(_player.TryMove("room2"));
            Assert.IsFalse(_player.TryOpenNotebook());
            Assert.AreEqual(1, InvestigationRules.Favor(State, "gardener"));
            yield return Finish();
            Assert.IsTrue(_player.TryOpenSearch());
            Assert.IsTrue(_player.TryExamine("room5_1"));
            Assert.IsFalse(_player.TryExamine("room5_1"));
            yield return Finish();
            Assert.AreEqual(1, State.Examined.Count);
            yield return Click(Search.LeaveButton);

            // The same through the button. The input module joins clicks of one frame, so it is called directly.
            State.Favor.Clear();
            var area = Actions.ApproachButton(Approach.Ask).GetComponentInChildren<BoardClickArea>();
            var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            for (var i = 0; i < 2; i++)
            {
                area.OnPointerDown(pointer);
                area.OnPointerClick(pointer);
            }
            Assert.AreEqual(InvestigationPhase.Scene, _player.Phase);
            Assert.AreEqual(1, InvestigationRules.Favor(State, "gardener"));
            yield return Finish();
            Assert.AreEqual(1, InvestigationRules.Favor(State, "gardener"));
        }

        [UnityTest]
        public IEnumerator ButtonsNeedTheHeadDown()
        {
            yield return StartAt("room5");
            var ask = Center(Actions.AskButton);
            yield return Press(Key.Space);
            Assert.IsTrue(_player.LookingUp);
            Assert.IsFalse(_player.TryAsk());
            Assert.IsFalse(_player.TryTalk(Approach.Ask));
            Assert.IsFalse(_player.TryOpenSearch());
            Assert.IsFalse(_player.TryOpenNotebook());
            Assert.IsFalse(Board.ActionsVisible);
            Skip(1);
            yield return Click(ask);
            Assert.AreNotEqual(InvestigationPhase.Scene, _player.Phase);
        }

        // ---- Notebook ----

        [UnityTest]
        public IEnumerator Notebook_OpensAtAPlaceFiltersAndClosesInBothWays()
        {
            yield return StartAt("room5", s => s.Memos.AddRange(new[] { "note2", "note4" }));
            var shadow = State.Shadow;
            yield return Click(Board.Places["room10"].Badge.position);
            Assert.AreEqual(InvestigationScreen.Notebook, _player.Screen);
            Assert.AreEqual("room10", Notebook.Filter);
            Assert.AreEqual("새 밧줄", Notebook.Cards.Single().Body);
            Assert.IsTrue(Notebook.Cards.Single().Marked);
            Assert.AreEqual("메모 4", Notebook.TabButton(NotebookTab.Memos).Label, "Always all of them.");
            Assert.AreEqual("room5", State.Detective);
            Assert.AreEqual(shadow, State.Shadow);
            Assert.IsNull(Notebook.FilterButton("room8"), "No memo, no filter.");

            yield return Click(Notebook.FilterButton("room2"));
            CollectionAssert.AreEqual(new[] { "젖은 우산", "꺼진 등불" }, Notebook.Cards.Select(c => c.Body));
            Assert.IsFalse(Notebook.Cards.Any(c => c.Marked));
            yield return Click(Notebook.FilterButton("room2"));
            Assert.IsNull(Notebook.Filter);
            Assert.AreEqual(4, Notebook.Cards.Count);
            Assert.AreEqual(1, Notebook.Cards.Count(c => c.Marked), "Only the newest.");

            yield return Click(Notebook.FilterButton("room2"));
            yield return Press(Key.Escape);
            Assert.AreEqual(InvestigationScreen.Board, _player.Screen);
            Assert.IsFalse(Notebook.Visible);
            yield return Click(Actions.NotebookButton);
            Assert.IsNull(Notebook.Filter, "The button opens it at everything.");
            yield return Click(Notebook.CloseButton);
            Assert.AreEqual(InvestigationScreen.Board, _player.Screen);
            Assert.IsTrue(_player.TryMove("room2"));
        }

        [UnityTest]
        public IEnumerator Notebook_ShowsPeopleAndAnEmptyOverview()
        {
            yield return StartAt("room5", s => s.Favor.Add(new PersonFavor { Person = "gardener", Value = 1 }));
            yield return Click(Actions.NotebookButton);
            yield return Click(Notebook.TabButton(NotebookTab.People));
            Assert.AreEqual(3, Notebook.Cards.Count);
            StringAssert.Contains("정원사", Notebook.Cards[0].Head);
            StringAssert.Contains("온실", Notebook.Cards[0].Head);
            Assert.AreEqual("호감도 1/2 · 남은 증언 3", Notebook.Cards[0].Foot);
            Assert.AreEqual("남은 증언 1", Notebook.Cards[2].Foot, "No favor where there is none.");
            Assert.IsNull(Notebook.Overview);
            yield return Click(Notebook.TabButton(NotebookTab.Overview));
            Assert.IsEmpty(Notebook.Cards);
            Assert.AreEqual(InvestigationText.OverviewEmpty, Notebook.Overview);
        }

        [UnityTest]
        public IEnumerator Notebook_BlocksTheBoard()
        {
            yield return StartAt("room5");
            Assert.IsTrue(Board.HintVisible);
            Assert.IsTrue(_player.TryOpenNotebook());
            yield return null;
            Assert.IsFalse(Board.HintVisible, "Nothing to look up to now.");
            Assert.IsFalse(_player.TryMove("room2"));
            Assert.IsFalse(_player.TryAsk());
            Assert.IsFalse(_player.TryTalk(Approach.Ask));
            Assert.IsFalse(_player.TryOpenSearch());
            yield return Press(Key.Space);
            Assert.IsFalse(_player.LookingUp);
            yield return Click(new Vector2(Screen.width * 0.46f, Screen.height * 0.99f));
            Assert.IsFalse(_player.LookingUp, "The demon does not hear anything now.");
            yield return Click(At("room8"));
            Assert.AreEqual("room5", State.Detective);
            Assert.AreEqual(InvestigationScreen.Notebook, _player.Screen);
        }

        [UnityTest]
        public IEnumerator Notebook_LongMemosMakeTheirRowHigher_AndTheWheelScrolls()
        {
            yield return StartAt("room5", s => s.Memos.AddRange(new[] { "note2", "note3", "note4", "note6", "note7", "note8", "note9", "note10", "note11" }));
            Assert.IsTrue(_player.TryOpenNotebook());
            yield return null;
            var cards = Notebook.Cards;
            Assert.AreEqual(11, cards.Count);
            float Top(int i) => -cards[i].Rect.anchoredPosition.y;
            CollectionAssert.AreEqual(new[] { 48f, 509, 971, 1432 }, cards.Take(4).Select(c => c.Rect.anchoredPosition.x));
            Assert.IsTrue(cards.All(c => c.Rect.sizeDelta.x == 440 && c.Rect.sizeDelta.y >= 96));
            Assert.IsTrue(cards.Any(c => c.Rect.sizeDelta.y > 110), "note6 is long.");
            for (var row = 4; row < cards.Count; row += 4)
                Assert.AreEqual(Top(row - 4) + Enumerable.Range(row - 4, 4).Max(i => cards[i].Rect.sizeDelta.y) + 19, Top(row), 0.01f, "Below the highest one.");
            // The specification counts from the top left of the screen.
            var corners = new Vector3[4];
            cards[0].Rect.GetWorldCorners(corners);
            var frame = (RectTransform)Board.transform;
            var local = frame.InverseTransformPoint(corners[1]);
            Assert.AreEqual(48 - 960, local.x, 0.5f);
            Assert.AreEqual(540 - 623, local.y, 0.5f);

            // Three rows fit. A lower view needs the wheel.
            ((RectTransform)Notebook.Scroll.transform).sizeDelta = new Vector2(1920, 200);
            var before = Notebook.Scroll.content.anchoredPosition.y;
            var state = new MouseState { position = Center(cards[1]), scroll = new Vector2(0, -240) };
            InputSystem.QueueStateEvent(_mouse, state);
            yield return null;
            yield return null;
            Assert.Greater(Notebook.Scroll.content.anchoredPosition.y, before);
            Assert.AreEqual(InvestigationScreen.Notebook, _player.Screen);
        }

        [UnityTest]
        public IEnumerator Notebook_OpenedDuringAMove_ShowsBothWhereTheyBelong()
        {
            Assert.IsTrue(_player.TryMove("room3"));
            Assert.IsTrue(Board.HandMoving);
            Assert.IsTrue(_player.TryOpenNotebook());
            Assert.IsFalse(Board.HandMoving);
            Assert.IsFalse(Board.DetectiveWalking);
            Assert.AreEqual(State.Shadow, Board.ShadowAt);
            Assert.AreEqual("room3", Board.DetectiveAt);
            yield return null;
        }

        // ---- What may go wrong around a scene ----

        private enum Kind { Examine, Talk, Ask }

        private void Begin(Kind kind)
        {
            if (kind == Kind.Examine) Assert.IsTrue(_player.TryOpenSearch() && _player.TryExamine("room5_1"));
            else Assert.IsTrue(kind == Kind.Talk ? _player.TryTalk(Approach.Ask) : _player.TryAsk());
            Skip(0.2f);
            Assert.AreEqual(InvestigationPhase.Scene, _player.Phase);
        }

        /// <summary>The reward of the action, counted in every list it could be in.</summary>
        private int Gained() => State.Memos.Count - 2 + State.Examined.Count + InvestigationRules.Favor(State, "gardener");

        [UnityTest]
        public IEnumerator InputHeldAtTheEnd_TouchesNothingBehindTheDialogue([Values(0, 1, 2)] int kind)
        {
            yield return StartAt("room5");
            var target = kind == 0 ? Vector2.zero : Center(kind == 1 ? Actions.ApproachButton(Approach.Ask) : Actions.AskButton);
            Begin((Kind)kind);
            if (kind == 0) target = Center(Search.Spot("room5_1"));
            yield return Mouse(target, true);
            PlayScene();
            Skip(1);
            Assert.AreEqual(InvestigationPhase.Free, _player.Phase);
            Assert.IsFalse(_player.TakesInput, "Until it is let go.");
            yield return Mouse(target, false);
            yield return null;
            yield return null;
            Assert.AreEqual(InvestigationPhase.Free, _player.Phase);
            Assert.AreEqual(1, Gained());
            Assert.IsTrue(_player.TakesInput);

            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.Space));
            yield return null;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
            Assert.AreEqual(kind != 0, _player.LookingUp, "A new press counts, on the board only.");
        }

        [UnityTest]
        public IEnumerator KeyHeldAtTheEnd_DoesNotTurnTheView([Values(Key.Space, Key.Enter)] Key key)
        {
            yield return StartAt("room5");
            Begin(Kind.Ask);
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(key));
            yield return null;
            PlayScene();
            Skip(1);
            yield return null;
            Assert.AreEqual(InvestigationPhase.Free, _player.Phase);
            Assert.IsFalse(_player.TakesInput);
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
            yield return null;
            Assert.IsTrue(_player.TakesInput);
            Assert.IsFalse(_player.LookingUp);
            Assert.AreEqual(1, Gained());
        }

        [UnityTest]
        public IEnumerator Cancelled_KeepsTheResultButNotTheScene([Values(0, 1, 2)] int kind)
        {
            yield return StartAt("room5");
            Begin((Kind)kind);
            var scene = State.Request.Scenes[0];
            _player.Vn.Cancel();
            Skip(1);
            yield return null;
            Assert.IsTrue(_player.TakesInput);
            Assert.IsNotNull(_player.Message);
            Assert.AreEqual(kind == 0 ? InvestigationScreen.Search : InvestigationScreen.Board, _player.Screen);
            Assert.AreEqual(1, Gained());
            CollectionAssert.DoesNotContain(State.PlayedScenes, scene);
            if (kind != 0) yield break;
            Assert.IsTrue(_player.TryExamine("room5_1"));
            yield return Finish();
            Assert.AreEqual(1, Gained());
            CollectionAssert.Contains(State.PlayedScenes, scene);
        }

        [UnityTest]
        public IEnumerator Restarted_StartsCleanAtTheBoard([Values(0, 1, 2)] int kind)
        {
            yield return StartAt("room5");
            Begin((Kind)kind);
            _panel.StartAt(InvestigationStart.Board);
            yield return null;
            yield return null;
            Assert.AreEqual(InvestigationScreen.Board, _player.Screen);
            Assert.IsFalse(Search.Visible);
            Assert.AreEqual("room2", State.Detective);
            Assert.AreEqual(0, Gained());
            Assert.IsEmpty(State.Tried);
            Assert.IsTrue(_player.TakesInput);

            Assert.IsTrue(_player.TryOpenNotebook());
            _panel.StartAt(InvestigationStart.Board);
            Assert.IsFalse(Notebook.Visible);
            Assert.AreEqual(InvestigationScreen.Board, _player.Screen);
        }

        [UnityTest]
        public IEnumerator Disabled_KeepsTheResultInEveryOrder([Values(0, 1, 2)] int kind, [Values] DisableOrder order)
        {
            yield return StartAt("room5");
            Begin((Kind)kind);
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
            Assert.IsFalse(State.Request.Active);
            yield return null;
            screen.SetActive(true);
            _player.Vn.enabled = _player.enabled = true;
            yield return null;
            Skip(0.5f);
            yield return null;
            yield return null;
            Assert.AreEqual(InvestigationPhase.Free, _player.Phase);
            Assert.AreEqual(InvestigationScreen.Board, _player.Screen);
            Assert.IsFalse(Search.Visible);
            Assert.AreEqual(1, Gained());
            Assert.IsTrue(_player.TakesInput);
            Assert.IsTrue(_player.TryTalk(Approach.Share), "Still usable.");
            Assert.AreEqual(2, Gained(), "And only once per click.");
            yield return Finish();
        }

        [UnityTest]
        public IEnumerator SceneThatCannotPlay_GivesNothingAndSaysSo()
        {
            yield return StartAt("room5");
            _panel.Data.Calls.First(c => c.Key == "note2").Scene = "s_none";
            LogAssert.Expect(LogType.Error, new Regex("장면을 재생할 수 없습니다"));
            Assert.IsFalse(_player.TryAsk());
            Assert.AreEqual(0, Gained());
            Assert.IsNotNull(_player.Message);
            Assert.IsTrue(_player.TakesInput);
            Assert.IsTrue(_player.TryTalk(Approach.Ask));
            Assert.IsNull(_player.Message);
            yield return Finish();
        }

        [UnityTest]
        public IEnumerator SpecialTalk_FollowsAMemoReceivedInPlay()
        {
            yield return StartAt("room10", s =>
            {
                s.Shadow = "room2";
                s.Visited.AddRange(new[] { "room8", "room10" });
                s.PlayedScenes.AddRange(new[] { "s_see_room8", "s_see_room8b", "s_see_room10" });
            });
            MoveAndFinish("room8");
            CollectionAssert.DoesNotContain(State.PlayedScenes, "s_talk", "The memo is missing.");
            yield return null;
            yield return null;
            MoveAndFinish("room10");
            yield return null;
            yield return null;
            Assert.IsTrue(_player.TryOpenSearch() && _player.TryExamine("room10_1"));
            yield return Finish();
            yield return Click(Search.LeaveButton);
            MoveAndFinish("room8");
            CollectionAssert.Contains(State.PlayedScenes, "s_talk");
            CollectionAssert.DoesNotContain(State.PlayedScenes, "s_talk_after");
        }

        [UnityTest]
        public IEnumerator ReviewStates_OpenLockedTestimoniesAndAreMarked()
        {
            yield return StartAt("room5", s => s.Memos.AddRange(new[] { "note2", "note6" }));
            _panel.FillFavor();
            yield return null;
            yield return null;
            Assert.AreEqual(InvestigationText.Hiding, Actions.AskButton.Note);
            _panel.SolveClaims();
            yield return null;
            yield return null;
            Assert.IsNotNull(_panel.Notice);
            Assert.IsTrue(_player.TryAsk());
            CollectionAssert.AreEqual(new[] { "s_note7" }, State.Request.Scenes);
            yield return Finish();
            _panel.ExamineEverything();
            Assert.AreEqual(_panel.Data.Spots.Count, State.Examined.Count);
            CollectionAssert.DoesNotContain(State.Memos, "note4", "Records only.");
        }

        // ---- A direction that was entered as a line ----

        private const string HiddenLine = "s_bell_order_003", CueLine = "s_bell_order_002";

        /// <summary>The sample with one more scene, in which a line is really the direction for the one before it.</summary>
        private static InvestigationContent ContentWithHiddenDirection()
        {
            const string direction = "그늘지기가 보인 다음에 말한다";
            var content = Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<InvestigationContent>(SamplePath));
            var scenes = content.Scenes = Object.Instantiate(content.Scenes);
            scenes.Scenario = new TextAsset(scenes.Scenario.text
                + "s_bell_order,1,say,,,,bona,s_bell_order_001,0,\ns_bell_order,2,say,,,,keeper,s_bell_order_002,0,\n"
                + "s_bell_order,3,say,,,,nar,s_bell_order_003,0,\ns_bell_order,4,say,,,,aru,s_bell_order_004,0,속마음\n");
            scenes.Strings = new TextAsset(scenes.Strings.text
                + $"s_bell_order_001,줄은 제가 감았어요.\ns_bell_order_002,풀지 마라.\ns_bell_order_003,{direction}\ns_bell_order_004,매듭이 단단하다.\n");
            scenes.Overlay = new TextAsset(scenes.Overlay.text
                + HiddenLine + ",,,say,hide,,,,,,,approved\n");
            void Change(string table, System.Func<string, string> change)
            {
                var at = content.Tables.FindIndex(t => t.Name == table);
                var before = content.Tables[at].File.text;
                var after = change(before);
                Assert.AreNotEqual(before, after, "The sample changed: update the test.");
                content.Tables[at] = new InvestigationContent.Table { Name = table, File = new TextAsset(after) };
            }
            var row = scenes.Scenario.text.Split('\n').ToList().FindIndex(l => l.StartsWith("s_bell_order,1,")) + 1;
            Change(InvestigationLoader.SceneTable, t => t + $"s_bell_order,종 조사,{row},4\n");
            Change(InvestigationLoader.CallTable, t => t.Replace("room10_2,s_bell", "room10_2,s_bell_order"));
            Change(InvestigationLoader.Spots, t => t.Replace(",s_bell", ",s_bell_order"));
            Change(InvestigationLoader.Cues, t => t + $"{CueLine},demon,{direction}\n");
            return content;
        }

        /// <summary>
        /// Plays the running scene and notes every line that is really on screen, with the view it is shown in.
        /// Also checks that each input leads to a line at once or to a turn of the head, never to an empty box.
        /// </summary>
        private List<(string line, bool demon)> WatchScene(string stopAt = null)
        {
            var shown = new List<(string, bool)>();
            for (var i = 0; _player.Phase == InvestigationPhase.Scene; i++)
            {
                Assert.Less(i, 20000, "The scene never ends.");
                var dialogue = Runner.State.Dialogue;
                if (dialogue.Visible)
                {
                    Assert.IsFalse(_player.LookMoving, dialogue.TextId);
                    Assert.AreEqual(dialogue.TextId, Runner.Group.Say?.TextId, "A line stays on screen in a step without one.");
                    if (shown.Count == 0 || shown[shown.Count - 1].Item1 != dialogue.TextId) shown.Add((dialogue.TextId, _player.Look == 1));
                    Assert.AreEqual(shown[shown.Count - 1].Item2 ? 1 : 0, _player.Look, dialogue.TextId);
                    if (dialogue.TextId == stopAt) return shown;
                }
                else Assert.IsTrue(_player.LookMoving || Board.Dim.enabled || Runner.EffectsRunning, "Nothing to wait for, but no line.");
                Runner.Advance();
                // The view first, so a finished turn starts the line in the same step.
                _player.Step(0.02f);
                _player.Vn.Step(0.02f);
            }
            return shown;
        }

        [UnityTest]
        public IEnumerator HiddenDirection_TurnsToTheDemonBeforeItsLineAndIsNeverShown()
        {
            _panel.Open(ContentWithHiddenDirection());
            Assert.IsNotNull(_panel.Data, string.Join("\n", _panel.Report.Issues));
            yield return StartAt("room10");
            yield return Click(Actions.SearchButton);
            Assert.IsTrue(_player.TryExamine("room10_2"));
            CollectionAssert.AreEqual(new[] { ("s_bell_order_001", false), (CueLine, true), ("s_bell_order_004", true) }, WatchScene());
            CollectionAssert.Contains(State.PlayedScenes, "s_bell_order");
            Skip(1);
            Assert.AreEqual(0, _player.Look);
            Assert.AreEqual(InvestigationScreen.Search, _player.Screen);
            Assert.IsTrue(Search.Visible);
        }

        [UnityTest]
        public IEnumerator HiddenDirection_InterruptedAnywhere_StartsOverTheSameWay([Values(CueLine, "s_bell_order_004")] string at, [Values] DisableOrder order)
        {
            _panel.Open(ContentWithHiddenDirection());
            yield return StartAt("room10");
            Assert.IsTrue(_player.TryOpenSearch() && _player.TryExamine("room10_2"));
            WatchScene(at);
            Assert.IsTrue(_player.LookingUp);
            yield return DisableAndEnable(order);
            Skip(1);
            Assert.AreEqual(0, _player.Look);
            Assert.AreEqual(InvestigationPhase.Free, _player.Phase);
            CollectionAssert.DoesNotContain(State.PlayedScenes, "s_bell_order");
            yield return null;
            yield return null;
            if (!Search.Visible) Assert.IsTrue(_player.TryOpenSearch());
            yield return null;
            Assert.IsTrue(_player.TryExamine("room10_2"));
            Assert.AreEqual(3, WatchScene().Count);
            CollectionAssert.Contains(State.PlayedScenes, "s_bell_order");
        }

        // ---- Private data. Skipped where it does not exist. ----

        /// <summary>Every hidden direction in a testimony, line by line, against a list written by hand from the answer of the planner.</summary>
        [UnityTest]
        public IEnumerator LocalChapter_ShowsTheExpectedLinesAroundAHiddenDirection()
        {
            const string file = "_private/investigation/chapter01/expected_lines.csv";
            var content = InvestigationContent.LocalContentProvider?.Invoke();
            if (content == null || !File.Exists(file)) Assert.Ignore("비공개 챕터 데이터나 예상 대사 순서가 없어 검사하지 않았습니다.");
            _panel.Open(content);
            Assert.IsNotNull(_panel.Data, "로컬 챕터를 불러올 수 없습니다.");
            var expected = File.ReadAllLines(file).Skip(1).Select(l => l.Split(',')).Select(l => (l[0], l[1] == "demon")).ToList();
            var data = _panel.Data;
            // Only testimonies: the hidden directions of the deduction have their own tests.
            var testimonies = data.Calls.Where(c => c.Action == CallAction.Testimony).Select(c => c.Scene).ToList();
            var hidden = data.Scenario.AllGroups.Where(g => g.Commands.Exists(c => c.Suppressed) && testimonies.Contains(g.Scene.Id)).ToList();
            Assert.IsNotEmpty(hidden);
            var shown = new List<(string, bool)>();
            foreach (var scene in hidden.Select(g => g.Scene).Distinct())
            {
                var memo = data.FindMemo(data.Calls.Single(c => c.Action == CallAction.Testimony && c.Scene == scene.Id).Key);
                var person = data.FindPerson(memo.SpeakerId);
                yield return StartAt(person.PlaceId, s =>
                {
                    s.Shadow = data.ShadowStart;
                    s.Favor.Add(new PersonFavor { Person = person.Id, Value = data.MaxFavor });
                    s.Memos.AddRange(person.Testimonies.TakeWhile(m => m != memo.Id).Concat(memo.Needs).Where(m => !s.Memos.Contains(m)));
                    s.Solved.AddRange(memo.NeedsSolved);
                });
                Actions.Select(person);
                Assert.IsTrue(_player.TryAsk());
                CollectionAssert.AreEqual(new[] { scene.Id }, State.Request.Scenes);
                shown.AddRange(WatchScene());
                CollectionAssert.Contains(State.PlayedScenes, scene.Id);
                CollectionAssert.Contains(State.Memos, memo.Id);
                Skip(1);
                Assert.AreEqual(0, _player.Look);
                Assert.AreEqual(InvestigationScreen.Board, _player.Screen);
                Assert.AreEqual(InvestigationPhase.Free, _player.Phase);
                Assert.IsNull(_player.Message);
            }
            CollectionAssert.AreEqual(expected, shown);
        }

        [UnityTest]
        public IEnumerator LocalChapter_PlaysTheExpectedActionsOnScreen([Values("", "_remote", "_reversed", "_defeat")] string route)
        {
            var file = $"_private/investigation/chapter01/expected_actions{route}.csv";
            var content = InvestigationContent.LocalContentProvider?.Invoke();
            if (content == null || !File.Exists(file)) Assert.Ignore("비공개 챕터 데이터나 예상 행동이 없어 검사하지 않았습니다.");
            _panel.Open(content);
            Assert.IsNotNull(_panel.Data, "로컬 챕터를 불러올 수 없습니다.");
            _panel.StartAt(InvestigationStart.Board);
            yield return null;
            yield return null;
            var played = new List<string>();
            foreach (var line in File.ReadAllLines(file).Skip(1))
            {
                var row = line.Split(',');
                bool done;
                var claims = row[1].Split('+');
                if (row[0] == "contradict") done = Submit(claims[0], claims[1]);
                else if (row[0] == "move") done = _player.TryMove(row[1]);
                else if (row[0] == "examine")
                {
                    done = _player.TryOpenSearch();
                    yield return null;
                    while (done && !Search.Spots.Contains(row[1])) yield return Click(Search.ScreenButton);
                    done &= _player.TryExamine(row[1]);
                }
                else
                {
                    Actions.Select(_panel.Data.FindPerson(row[1]));
                    done = row[0] == "question" ? _player.TryAsk() : _player.TryTalk((Approach)System.Enum.Parse(typeof(Approach), row[0], true));
                }
                Assert.AreEqual(row[3] != "refused", done, line);
                if (done)
                {
                    // What plays may take several requests: a visit, a talk and the answers to claims.
                    var scenes = new List<string>();
                    SceneRequest seen = null;
                    for (var i = 0; _player.Phase != InvestigationPhase.Free && _player.Phase != InvestigationPhase.Defeated; i++)
                    {
                        Assert.Less(i, 100000, line);
                        if (State.Request.Active && State.Request != seen)
                        {
                            // Whole requests, so that a scene that plays twice is seen twice.
                            seen = State.Request;
                            scenes.AddRange(seen.Scenes);
                        }
                        if (_player.Phase == InvestigationPhase.Scene) Runner.Advance();
                        Skip(0.05f);
                    }
                    Assert.AreEqual(row[3], string.Join(" ", scenes), line);
                    played.AddRange(scenes);
                    Skip(2);
                    yield return null;
                    yield return null;
                }
                Assert.IsNull(_player.Message, line);
                Assert.AreEqual(row[4] != "0", _player.TakesInput, line);
                if (row[0] == "examine")
                {
                    Assert.AreNotEqual(_player.Defeat.Visible, Search.Visible, line);
                    if (Search.Visible) yield return Click(Search.LeaveButton);
                }
                Assert.IsFalse(Search.Visible, line);
                Assert.AreEqual((row[2], row[4], row[5]), (State.Memos.Count.ToString(), State.Incense.ToString(), State.Solved.Count.ToString()), line);
                Assert.AreEqual(State.Incense, Board.ShownIncense, line);
                if (_player.LookingUp && _player.TakesInput)
                {
                    yield return Press(Key.Space);
                    Skip(1);
                }
            }
            CollectionAssert.IsSubsetOf(played.Distinct(), State.PlayedScenes);
            Assert.AreEqual(route == "_defeat", _player.Defeat.Visible);
        }

        /// <summary>Through the notebook. Leaves everything closed when the pair is refused.</summary>
        private bool Submit(string claim, string proof)
        {
            if (!_player.TryOpenNotebook() || !_player.TryOpenContradiction()) return false;
            Choose(claim);
            Choose(proof);
            var done = _player.TryContradict();
            if (done) return true;
            Assert.IsTrue(_player.GiveUpContradiction());
            _player.TryCloseNotebook();
            Skip(1);
            return false;
        }
    }
}
#endif
