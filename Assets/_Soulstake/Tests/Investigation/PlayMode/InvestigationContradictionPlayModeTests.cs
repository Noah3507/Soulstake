#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Soulstake.VisualNovel;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace Soulstake.Investigation.Tests
{
    /// <summary>Choosing a claim and its proof, the verdict, its answer and the defeat in the real review scene.</summary>
    public class InvestigationContradictionPlayModeTests : InvestigationPlayModeFixture
    {
        private static readonly string[] Everything = { "note1", "note2", "note3", "note4", "note5", "note6", "note7", "note8", "note9" };

        private NotebookView Notebook => _player.Notebook;
        private VerdictView Cut => _player.Verdict;

        private IEnumerator OpenChoice(string place, System.Action<InvestigationState> change = null)
        {
            yield return StartAt(place, s =>
            {
                s.Memos = Everything.ToList();
                s.Incense = 6;
                s.DemonHasSpoken = true;
                s.Visited.AddRange(new[] { "room3", "room5" });
                s.PlayedScenes.AddRange(new[] { "s_see_room5", "s_talk" });
                change?.Invoke(s);
            });
            Assert.IsTrue(_player.TryOpenNotebook());
            yield return null;
            yield return Click(Notebook.ContradictButton);
            Assert.AreEqual(InvestigationScreen.Contradiction, _player.Screen);
            Skip(1);
        }

        private void Submit(string claim, string proof)
        {
            Choose(claim);
            Choose(proof);
            Tap(Notebook.SubmitButton);
        }

        private string Playing => string.Join(" ", State.Request.Scenes);

        // ---- Choosing ----

        [UnityTest]
        public IEnumerator Choosing_LooksAtTheDemonAndShowsEveryMemo()
        {
            yield return OpenChoice("room2");
            Assert.AreEqual(1, _player.Look);
            Assert.IsTrue(Notebook.Visible);
            Assert.AreEqual(9, Notebook.Cards.Count);
            Assert.IsNull(Notebook.Filter);
            Assert.AreEqual(InvestigationText.PickClaim, Notebook.Guide);
            Assert.AreEqual("남은 향 3마디", Notebook.IncenseText);
            foreach (var button in new[] { Notebook.CloseButton, Notebook.ContradictButton, Notebook.TabButton(NotebookTab.Memos), Notebook.TabButton(NotebookTab.People) })
                Assert.IsFalse(button.gameObject.activeInHierarchy);
            Assert.IsFalse(Notebook.SubmitButton.Usable);
            foreach (var memo in Everything) Assert.AreEqual(!new[] { "note3", "note6", "note7" }.Contains(memo), Notebook.MemoCard(memo).Dimmed, memo);

            // Neither key nor board nor demon answers here.
            yield return Press(Key.Escape);
            yield return Press(Key.Space);
            yield return Click(new Vector2(Screen.width / 2f, Screen.height * 0.8f));
            Skip(1);
            Assert.AreEqual(InvestigationScreen.Contradiction, _player.Screen);
            Assert.AreEqual(1, _player.Look);
            Assert.IsNull(Board.Bubble);
        }

        [UnityTest]
        public IEnumerator Filter_IsClearedForTheChoice()
        {
            yield return StartAt("room2", s => s.Memos = Everything.ToList());
            Assert.IsTrue(_player.TryOpenNotebook("room5"));
            yield return null;
            Assert.Less(Notebook.Cards.Count, 9);
            yield return Click(Notebook.ContradictButton);
            Assert.AreEqual(9, Notebook.Cards.Count);
            Assert.IsNull(Notebook.Filter);
        }

        [UnityTest]
        public IEnumerator Cards_AreChosenTakenBackAndReplacedByClicks()
        {
            yield return OpenChoice("room2");
            var claim = Notebook.MemoCard("note3");
            var lies = claim.Rect.anchoredPosition;
            Choose("note4");
            Assert.IsNull(Notebook.Claim, "A trace claims nothing.");
            yield return Click(claim);
            Assert.AreEqual("note3", Notebook.Claim);
            Assert.IsTrue(claim.Selected);
            Assert.AreEqual(lies + new Vector2(0, 8), claim.Rect.anchoredPosition);
            Assert.IsFalse(Notebook.Cards.Any(c => c.Dimmed), "Anything can be the proof.");
            Assert.AreEqual(InvestigationText.PickProof, Notebook.Guide);
            Assert.IsFalse(Notebook.SubmitButton.Usable);

            yield return Click(Notebook.MemoCard("note8"));
            Assert.AreEqual("note8", Notebook.Proof);
            Assert.IsTrue(Notebook.SubmitButton.Usable);
            Choose("note6");
            Assert.AreEqual(("note3", "note6"), (Notebook.Claim, Notebook.Proof));
            Assert.IsFalse(Notebook.MemoCard("note8").Selected);
            Choose("note6");
            Assert.AreEqual("note3", Notebook.Claim);
            Assert.IsNull(Notebook.Proof);
            Assert.IsFalse(Notebook.SubmitButton.Usable);
            Choose("note6");
            Choose("note3");
            Assert.IsNull(Notebook.Claim);
            Assert.IsNull(Notebook.Proof, "The proof goes with its claim.");
            Assert.AreEqual(lies, claim.Rect.anchoredPosition);
            Assert.IsFalse(Notebook.Cards.Any(c => c.Selected));
            Assert.AreEqual(6, State.Incense);
        }

        [UnityTest]
        public IEnumerator Choosing_KeepsTheScrollPosition()
        {
            yield return OpenChoice("room2");
            ((RectTransform)Notebook.Scroll.transform).sizeDelta = new Vector2(1920, 200);
            Notebook.Scroll.content.anchoredPosition = new Vector2(0, 120);
            yield return null;
            var at = Notebook.Scroll.content.anchoredPosition.y;
            Assert.Greater(at, 50);
            Choose("note3");
            Choose("note4");
            yield return null;
            Assert.AreEqual(at, Notebook.Scroll.content.anchoredPosition.y, 0.5f);
        }

        [UnityTest]
        public IEnumerator GivingUp_CostsNothingAndShowsTheNotebook()
        {
            yield return OpenChoice("room2");
            var before = JsonUtility.ToJson(State);
            Choose("note3");
            Choose("note8");
            yield return Click(Notebook.GiveUpButton);
            Assert.AreEqual(InvestigationScreen.Notebook, _player.Screen);
            Assert.AreEqual(NotebookTab.Memos, Notebook.Tab);
            Assert.IsTrue(Notebook.CloseButton.gameObject.activeInHierarchy);
            Assert.IsNull(Notebook.Guide);
            Assert.IsFalse(Notebook.Cards.Any(c => c.Selected || c.Dimmed));
            Choose("note3");
            Assert.IsNull(Notebook.Claim, "Cards do nothing in the plain notebook.");
            Skip(1);
            Assert.AreEqual(0, _player.Look);
            Assert.AreEqual(before, JsonUtility.ToJson(State));
            yield return Click(Notebook.CloseButton);
            Assert.AreEqual(InvestigationScreen.Board, _player.Screen);
        }

        // ---- Right ----

        [UnityTest]
        public IEnumerator Right_CutInThenAnswerThenIncense()
        {
            yield return OpenChoice("room2");
            Submit("note3", "note4");
            Assert.AreEqual(InvestigationPhase.Verdict, _player.Phase);
            Assert.IsTrue(Cut.Visible);
            Assert.IsFalse(Notebook.Visible);
            Assert.AreEqual(1.45f, Cut.Seconds, 0.001f);
            Assert.AreEqual(7, State.Incense);
            Assert.AreEqual(6, Board.ShownIncense);
            Assert.IsFalse(State.Request.Active);
            Skip(1.3f);
            Assert.IsTrue(Cut.Visible);
            Skip(0.25f);
            Assert.IsFalse(Cut.Visible);
            Assert.AreEqual(InvestigationPhase.Scene, _player.Phase);
            Assert.AreEqual("s_counter", Playing);
            Assert.AreEqual(0, _player.Look);
            PlaySceneUpToItsEnd();
            Assert.AreEqual(6, Board.ShownIncense, "Nobody could have seen it.");
            StringAssert.Contains("3마디", Board.IncenseText);
            yield return null;
            yield return null;
            Skip(0.7f);
            Assert.AreEqual(InvestigationPhase.Free, _player.Phase);
            Assert.That(Board.ShownIncense, Is.GreaterThan(6).And.LessThan(7));
            StringAssert.Contains("3마디 반", Board.IncenseText);
            Skip(1.4f);
            Assert.AreEqual(7, Board.ShownIncense);

            // The claim is struck out and stamped, its proof is not, and the next cut-in is shorter.
            Assert.IsTrue(_player.TryOpenNotebook());
            Assert.IsTrue(Notebook.MemoCard("note3").Solved);
            Assert.IsFalse(Notebook.MemoCard("note4").Solved);
            Assert.IsTrue(_player.TryOpenContradiction());
            Assert.IsTrue(Notebook.MemoCard("note3").Dimmed);
            Choose("note3");
            Assert.IsNull(Notebook.Claim);
            Choose("note6");
            Choose("note3");
            Assert.AreEqual("note3", Notebook.Proof, "Still a proof.");
            Choose("note8");
            Tap(Notebook.SubmitButton);
            Assert.AreEqual(1.05f, Cut.Seconds, 0.001f);
        }

        [UnityTest]
        public IEnumerator SkippingTheCutIn_NeitherTurnsALineNorJudgesAgain([Values(0, 1)] int input)
        {
            yield return OpenChoice("room2");
            Submit("note3", "note4");
            // Clicking on and on, as people do.
            Tap(Notebook.SubmitButton);
            Assert.IsFalse(_player.TryContradict());
            Assert.AreEqual(7, State.Incense);
            Assert.AreEqual(1, State.Solved.Count);
            yield return null;
            yield return null;
            Assert.AreEqual(InvestigationPhase.Verdict, _player.Phase);
            if (input == 0) yield return Press(Key.Space);
            else yield return Click(new Vector2(Screen.width / 2f, Screen.height / 2f));
            Assert.AreEqual(InvestigationPhase.Scene, _player.Phase);
            Assert.IsFalse(Cut.Visible);
            yield return null;
            yield return null;
            Assert.AreEqual(1, Runner.Group.Step, "Still the first line.");
            Assert.AreEqual(VnStatus.Running, Runner.Status);
            Assert.AreEqual(1, State.Solved.Count);
            yield return Finish();
            CollectionAssert.AreEqual(new[] { "s_counter" }, State.PlayedScenes.Where(s => s == "s_counter"));
        }

        [UnityTest]
        public IEnumerator RightElsewhere_IsAnsweredOnArrivalOneAfterTheOther()
        {
            yield return OpenChoice("room2");
            Submit("note7", "note9");
            Skip(1.6f);
            Assert.AreEqual("s_later", Playing);
            yield return Finish();
            Assert.IsTrue(_player.TryOpenNotebook());
            Assert.IsTrue(_player.TryOpenContradiction());
            Submit("note6", "note8");
            Skip(1.2f);
            Assert.AreEqual("s_later", Playing);
            yield return Finish();

            Assert.IsTrue(_player.TryMove("room5"));
            Assert.AreEqual(InvestigationPhase.Walking, _player.Phase);
            Skip(1);
            Assert.AreEqual("s_apology s_roof_lie", Playing);
            PlaySceneUpToItsEnd();
            // The shared scene is over by now, so only the rest of the other answer is left.
            CollectionAssert.IsSubsetOf(new[] { "s_apology", "s_roof_lie", "s_key_lie" }, State.PlayedScenes);
            Assert.AreEqual(1, State.PlayedScenes.Count(s => s == "s_apology"));
            Assert.IsEmpty(_player.Session.WaitingAnswers);
            Skip(2);
            Assert.AreEqual(InvestigationPhase.Free, _player.Phase);
            Assert.AreEqual(State.Shadow, Board.ShadowAt);
            yield return null;
            yield return null;
            Assert.IsTrue(_player.TryMove("room2"));
            Assert.AreEqual(InvestigationPhase.Free, _player.Phase, "Nothing is left to say.");
        }

        [UnityTest]
        public IEnumerator SpecialTalk_ComesBeforeTheAnswer()
        {
            yield return StartAt("room2", s =>
            {
                s.Memos = Everything.ToList();
                s.Visited.AddRange(new[] { "room3", "room5", "room8" });
                s.PlayedScenes.Add("s_see_room5");
                s.Solved.Add("note6");
            });
            Assert.IsTrue(_player.TryMove("room5"));
            Skip(1);
            Assert.AreEqual("s_talk s_talk_after", Playing);
            while (Playing.StartsWith("s_talk"))
            {
                Runner.Advance();
                Skip(0.05f);
            }
            Assert.AreEqual("s_key_lie s_apology", Playing);
            yield return Finish();
        }

        [UnityTest]
        public IEnumerator FullIncense_ShowsNoChange()
        {
            yield return OpenChoice("room2", s => s.Incense = 8);
            Submit("note3", "note4");
            Skip(1.6f);
            yield return Finish();
            Assert.AreEqual(8, State.Incense);
            Assert.AreEqual(8, Board.ShownIncense);
        }

        // ---- Wrong ----

        [UnityTest]
        public IEnumerator Wrong_TheDemonSpeaksAndTheIncenseBurnsDown()
        {
            yield return OpenChoice("room2");
            Submit("note3", "note8");
            Assert.AreEqual(4, State.Incense);
            Assert.IsFalse(Cut.Visible);
            Assert.IsFalse(Notebook.Visible);
            Assert.IsNull(Board.Bubble);
            yield return null;
            yield return null;
            Skip(0.1f);
            Assert.AreEqual(InvestigationPhase.Free, _player.Phase);
            Assert.AreEqual(1, _player.Look, "Still face to face.");
            CollectionAssert.Contains(_panel.Data.DemonLines.Where(l => l.Key == "miss").Select(l => l.Text), Board.Bubble);
            Skip(0.6f);
            Assert.That(Board.ShownIncense, Is.GreaterThan(4).And.LessThan(6));
            // Leaving the board on the way leaves no half burnt incense behind.
            _player.enabled = false;
            _player.enabled = true;
            Assert.AreEqual(4, Board.ShownIncense);
            Assert.AreEqual(9, State.Memos.Count);
            Assert.IsEmpty(State.Solved);
            yield return null;
            yield return null;
            Assert.IsTrue(_player.TakesInput);
        }

        [UnityTest]
        public IEnumerator SubmitTwiceInOneFrame_CostsOnce()
        {
            yield return OpenChoice("room2");
            Submit("note3", "note8");
            Tap(Notebook.SubmitButton);
            Assert.IsFalse(_player.TryContradict());
            Assert.AreEqual(4, State.Incense);
        }

        // ---- Interrupted ----

        [UnityTest]
        public IEnumerator Interrupted_KeepsTheVerdictAndAnswersLater([Values] DisableOrder order, [Values(false, true)] bool inTheScene)
        {
            yield return OpenChoice("room5");
            Submit("note6", "note8");
            if (inTheScene)
            {
                Skip(1.6f);
                Assert.AreEqual("s_key_lie s_apology", Playing);
                while (Runner.Group.Scene.Id == "s_key_lie")
                {
                    Runner.Advance();
                    Skip(0.05f);
                }
            }
            yield return DisableAndEnable(order);
            Assert.AreEqual(InvestigationPhase.Free, _player.Phase);
            Assert.AreEqual(InvestigationScreen.Board, _player.Screen);
            Assert.IsFalse(Cut.Visible);
            Assert.IsTrue(_player.TakesInput);
            CollectionAssert.AreEqual(new[] { "note6" }, State.Solved);
            Assert.AreEqual(7, State.Incense);
            Assert.AreEqual(7, Board.ShownIncense);
            CollectionAssert.AreEqual(new[] { "note6" }, _player.Session.WaitingAnswers);

            MoveAndFinish("room2");
            yield return null;
            yield return null;
            Assert.IsTrue(_player.TryMove("room5"));
            Skip(1);
            Assert.AreEqual(inTheScene ? "s_apology" : "s_key_lie s_apology", Playing);
            yield return Finish();
            Assert.IsEmpty(_player.Session.WaitingAnswers);
            Assert.AreEqual(7, State.Incense);
        }

        /// <summary>note6 and note7 wait in room5. The first one breaks off in its second scene.</summary>
        private IEnumerator WalkIntoTheSecondSceneOfAnAnswer()
        {
            yield return OpenChoice("room2", s => s.Solved.AddRange(new[] { "note6", "note7" }));
            Assert.IsTrue(_player.GiveUpContradiction());
            Assert.IsTrue(_player.TryCloseNotebook());
            Skip(1);
            Assert.IsTrue(_player.TryMove("room5"));
            Skip(1);
            Assert.AreEqual("s_key_lie s_apology", Playing);
            while (Runner.Group.Scene.Id == "s_key_lie")
            {
                Runner.Advance();
                Skip(0.05f);
            }
        }

        private IEnumerator AnswersGoOnAtTheNextArrival()
        {
            Assert.AreEqual(InvestigationPhase.Free, _player.Phase);
            Assert.IsTrue(_player.TakesInput);
            CollectionAssert.AreEqual(new[] { "note6", "note7" }, _player.Session.WaitingAnswers);
            MoveAndFinish("room2");
            yield return null;
            yield return null;
            Assert.IsTrue(_player.TryMove("room5"));
            Skip(1);
            Assert.AreEqual("s_apology", Playing);
            while (Playing == "s_apology")
            {
                Runner.Advance();
                Skip(0.05f);
            }
            Assert.AreEqual("s_roof_lie", Playing);
            yield return Finish();
            Assert.IsEmpty(_player.Session.WaitingAnswers);
        }

        [UnityTest]
        public IEnumerator InterruptedOnArrival_WaitsForTheNextArrival([Values] DisableOrder order)
        {
            yield return WalkIntoTheSecondSceneOfAnAnswer();
            yield return DisableAndEnable(order);
            yield return AnswersGoOnAtTheNextArrival();
        }

        [UnityTest]
        public IEnumerator CancelledOnArrival_DoesNotStartAgainAtOnce([Values(false, true)] bool byDisabling)
        {
            yield return WalkIntoTheSecondSceneOfAnAnswer();
            if (byDisabling) _player.Vn.enabled = false;
            else _player.Vn.Cancel();
            Assert.AreEqual(InvestigationPhase.Returning, _player.Phase);
            Assert.IsFalse(State.Request.Active);
            _player.Vn.enabled = true;
            Skip(1);
            yield return null;
            yield return null;
            yield return AnswersGoOnAtTheNextArrival();
        }

        [UnityTest]
        public IEnumerator AnswerThatCannotPlay_KeepsTheVerdictAndTheOthers()
        {
            yield return OpenChoice("room2", s =>
            {
                s.Solved.AddRange(new[] { "note6", "note7" });
            });
            Assert.IsTrue(_player.GiveUpContradiction());
            Assert.IsTrue(_player.TryCloseNotebook());
            Skip(1);
            _panel.Data.Calls.First(c => c.Key == "note6" && c.Scene == "s_apology").Scene = "s_none";
            LogAssert.Expect(LogType.Error, new Regex("장면을 재생할 수 없습니다"));
            Assert.IsTrue(_player.TryMove("room5"));
            Skip(1);
            Assert.AreEqual("s_key_lie", Playing, "Only the scene that is missing is left out.");
            while (Playing == "s_key_lie")
            {
                Runner.Advance();
                Skip(0.05f);
            }
            Assert.AreEqual("s_apology s_roof_lie", Playing);
            yield return Finish();
            CollectionAssert.AreEqual(new[] { "note6", "note7" }, State.Solved);
        }

        // ---- Defeat ----

        [UnityTest]
        public IEnumerator Defeat_PlaysItsSceneThenOnlyARestartIsLeft()
        {
            yield return OpenChoice("room2", s => s.Incense = 1);
            Submit("note3", "note8");
            Assert.AreEqual(0, State.Incense);
            Assert.AreEqual(InvestigationPhase.Scene, _player.Phase);
            Assert.AreEqual("s_defeat", Playing);
            Assert.IsNull(Board.Bubble);
            PlayScene();
            Assert.AreEqual(InvestigationPhase.Defeated, _player.Phase);
            Assert.IsTrue(_player.Defeat.Visible);
            Assert.AreEqual(InvestigationText.Defeat, _player.Defeat.Notice);
            Assert.IsNull(Board.Bubble, "The defeat takes the place of the line about a mistake.");
            yield return null;
            yield return null;
            yield return Press(Key.Space);
            yield return Press(Key.Escape);
            yield return Click(At("room5"));
            Assert.IsFalse(_player.TryMove("room5"));
            Assert.IsFalse(_player.TryOpenNotebook());
            Assert.IsFalse(_player.TryOpenSearch());
            Assert.AreEqual(InvestigationPhase.Defeated, _player.Phase);

            yield return Click(_player.Defeat.RestartButton);
            Assert.IsFalse(_player.Defeat.Visible);
            Assert.AreEqual(InvestigationPhase.Scene, _player.Phase);
            Assert.AreEqual("s_open", Playing);
            Assert.IsFalse(_player.Session.IsReviewState);
            Assert.AreEqual(8, State.Incense);
            Assert.AreEqual(8, Board.ShownIncense);
            Assert.AreEqual(2, State.Memos.Count);
            Assert.IsEmpty(State.Solved);
            Assert.IsEmpty(State.PlayedScenes);
            Assert.IsNull(_player.Session.LastVerdict);
        }

        [UnityTest]
        public IEnumerator Defeat_StaysWhenItsSceneBreaksOff([Values] DisableOrder order, [Values(false, true)] bool afterwards)
        {
            yield return OpenChoice("room2", s => s.Incense = 1);
            Submit("note3", "note8");
            if (afterwards) PlayScene();
            yield return DisableAndEnable(order);
            Assert.AreEqual(InvestigationPhase.Defeated, _player.Phase);
            Assert.IsTrue(_player.Defeat.Visible);
            Assert.AreEqual(0, Board.ShownIncense);
            yield return Click(_player.Defeat.RestartButton);
            Assert.AreEqual("s_open", Playing);
        }

        [UnityTest]
        public IEnumerator Defeat_FollowsEvenWithoutItsScene()
        {
            yield return OpenChoice("room2", s => s.Incense = 1);
            _panel.Data.Calls.First(c => c.Scene == "s_defeat").Scene = "s_none";
            LogAssert.Expect(LogType.Error, new Regex("장면을 재생할 수 없습니다"));
            Submit("note3", "note8");
            Assert.AreEqual(InvestigationPhase.Defeated, _player.Phase);
            Assert.IsTrue(_player.Defeat.Visible);
            yield return null;
        }

        // ---- Review tool ----

        [UnityTest]
        public IEnumerator ReviewStates_KeepOrSettleTheAnswers()
        {
            yield return StartAt("room2", s => s.Visited.Add("room5"));
            _panel.SolveClaims();
            CollectionAssert.AreEqual(new[] { "note3" }, State.Solved);
            Assert.IsEmpty(_player.Session.WaitingAnswers);
            _panel.SolveClaimsUnanswered();
            CollectionAssert.AreEqual(new[] { "note3" }, _player.Session.WaitingAnswers);
            _panel.NearlyDefeated();
            Assert.AreEqual(1, State.Incense);
            Assert.IsNotNull(_player.Session);
            yield return null;
            Assert.IsNotNull(_panel.Notice);
        }
    }
}
#endif
