#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Soulstake.VisualNovel;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace Soulstake.Investigation.Tests
{
    /// <summary>The final accusation in the real review scene: choosing, cut-ins, rebuttals, breaks and the ending.</summary>
    public class InvestigationDeductionPlayModeTests : InvestigationPlayModeFixture
    {
        private static readonly string[] Everything = { "note1", "note2", "note3", "note4", "note5", "note6", "note7", "note8", "note9", "note11", "note12" };
        private static readonly string[] RightPlaces = { "room10", "room12" };
        private const string PlaceLineRoom10 = "첫 번째, 종탑.", PlaceLineRoom12 = "두 번째, 식당.";

        private NotebookView Notebook => _player.Notebook;
        private DeductionView Deduction => _player.Deduction;
        private RebuttalView Rebuttal => _player.Rebuttal;
        private VerdictView Cut => _player.Verdict;
        private string Playing => State.Request.Active ? string.Join(" ", State.Request.Scenes) : "";
        private static string Word(string word) => "[" + word + "]";

        /// <summary>
        /// Goes on until the player decides or the game is over, and names what is seen: cut-ins in brackets, and
        /// every line once with its text.
        /// </summary>
        private List<string> Watch(Func<bool> stop = null)
        {
            var seen = new List<string>();
            var cut = false;
            string line = null;
            for (var i = 0; _player.Phase != InvestigationPhase.Free && _player.Phase != InvestigationPhase.Ended && _player.Phase != InvestigationPhase.Defeated; i++)
            {
                Assert.Less(i, 20000, "It never ends.");
                if (Cut.Visible && !cut) seen.Add(Word(Cut.Word));
                cut = Cut.Visible;
                var dialogue = Runner.State.Dialogue;
                var text = _player.Phase == InvestigationPhase.Scene && dialogue.Visible ? dialogue.Text : null;
                if (text != null && text != line) seen.Add(text);
                line = text;
                if (stop != null && stop()) return seen;
                if (_player.Phase == InvestigationPhase.Scene) Runner.Advance();
                _player.Step(0.05f);
                _player.Vn.Step(0.05f);
            }
            return seen;
        }

        private IEnumerator Settle()
        {
            yield return null;
            yield return null;
            Skip(0.1f);
            Assert.IsTrue(_player.TakesInput);
        }

        private IEnumerator Accuse(string person)
        {
            _player.Actions.Select(_panel.Data.FindPerson(person));
            Skip(0.1f);
            Tap(_player.Actions.AccuseButton);
            Watch();
            yield return Settle();
            Assert.AreEqual(InvestigationScreen.Deduction, _player.Screen);
        }

        private IEnumerator OpenChoice(string person = "cook", Action<InvestigationState> change = null)
        {
            yield return StartAt(_panel.Data.FindPerson(person).PlaceId, s =>
            {
                s.Memos = Everything.ToList();
                s.DemonHasSpoken = true;
                change?.Invoke(s);
            });
            yield return Accuse(person);
        }

        private void ChooseAll(string motive, params string[] places)
        {
            Tap(Deduction.MotiveCard(motive).Area);
            foreach (var place in places) Assert.IsTrue(_player.TryTogglePlace(place), place);
        }

        /// <summary>Everything right is chosen, the bet is on, and the first rebuttal is open.</summary>
        private IEnumerator OpenRebuttal(Action<InvestigationState> change = null, params string[] places)
        {
            yield return OpenChoice("cook", change);
            ChooseAll("note12", places.Length > 0 ? places : RightPlaces);
            Tap(Deduction.BetButton);
            Watch();
            yield return Settle();
            Assert.AreEqual(InvestigationScreen.Rebuttal, _player.Screen);
        }

        private List<string> Present(string memo)
        {
            Tap(Notebook.MemoCard(memo).Area);
            Assert.AreNotEqual(InvestigationPhase.Free, _player.Phase, memo);
            return Watch();
        }

        private IEnumerator Solve(params string[] memos)
        {
            foreach (var memo in memos)
            {
                Present(memo);
                yield return Settle();
            }
        }

        private string Asked => _player.Session.Asked?.Key;

        // ---- Choosing ----

        [UnityTest]
        public IEnumerator Choosing_EveryPlaceCanBeClickedAndNobodyWalks()
        {
            yield return OpenChoice();
            Assert.IsTrue(Deduction.Visible);
            var detective = State.Detective;
            var shadow = State.Shadow;
            var window = new Vector3[4];
            ((RectTransform)Deduction.transform).GetWorldCorners(window);
            foreach (var place in _panel.Data.Places.Select(p => p.Id))
            {
                Assert.Less(At(place).x, window[0].x, place);
                Assert.AreEqual(ChoiceMark.None, Board.Places[place].Mark, place);
                yield return Click(At(place));
                CollectionAssert.AreEqual(new[] { place }, State.Deduction.Places, place);
                Skip(0.05f);
                Assert.AreEqual(ChoiceMark.Chosen, Board.Places[place].Mark, place);
                Assert.IsFalse(Board.Places[place].Open, "Nobody can walk there.");
                Assert.AreEqual(1, Deduction.PlaceButtons.Count);
                yield return Click(At(place));
                Assert.IsEmpty(State.Deduction.Places, place);
            }
            yield return Press(Key.Space);
            yield return Press(Key.Escape);
            Skip(1);
            Assert.AreEqual((detective, shadow, InvestigationScreen.Deduction, 0f), (State.Detective, State.Shadow, _player.Screen, _player.Look));
            Assert.IsFalse(_player.TryMove("room8"));
            Assert.IsFalse(_player.TryOpenNotebook());
        }

        [UnityTest]
        public IEnumerator Choosing_WithTheMouse_ThenGivingUpKeepsEverything()
        {
            yield return OpenChoice();
            Assert.IsFalse(Deduction.BetButton.Usable);
            CollectionAssert.AreEqual(new[] { "note7", "note12" }, Deduction.Motives);
            yield return Click(Deduction.MotiveCard("note12"));
            Assert.AreEqual("note12", State.Deduction.Motive);
            Assert.IsTrue(Deduction.MotiveCard("note12").Selected);
            yield return Click(At("room10"));
            yield return Click(At("room3"));
            Assert.IsTrue(Deduction.BetButton.Usable);
            yield return Click(At("room2"));
            CollectionAssert.AreEqual(new[] { "room10", "room3" }, State.Deduction.Places, "One too many.");
            yield return Click(Deduction.PlaceButtons[1]);
            CollectionAssert.AreEqual(new[] { "room10" }, State.Deduction.Places);
            Assert.AreEqual(InvestigationText.PlaceTitle(1, 2), Deduction.PlaceTitle);
            yield return Click(Deduction.GiveUpButton);
            Skip(1);
            Assert.AreEqual((InvestigationScreen.Board, InvestigationPhase.Free), (_player.Screen, _player.Phase));
            Assert.IsNull(Board.Places["room10"].Mark);
            Assert.AreEqual(8, State.Incense);
            yield return Settle();
            Tap(_player.Actions.AccuseButton);
            Assert.AreEqual("", Playing, "The scenes of an accusation play once.");
            Skip(1);
            Assert.AreEqual(InvestigationScreen.Deduction, _player.Screen);
            Assert.IsTrue(Deduction.MotiveCard("note12").Selected);
            Assert.AreEqual(1, Deduction.PlaceButtons.Count);
        }

        [UnityTest]
        public IEnumerator AccuseButton_SaysWhyItIsShut()
        {
            yield return StartAt("room5");
            _player.Actions.Select(_panel.Data.FindPerson("postman"));
            Skip(0.1f);
            Assert.IsFalse(_player.Actions.AccuseButton.Usable);
            Assert.AreEqual(InvestigationText.NoSuspect, _player.Actions.AccuseButton.Note);
            _player.Actions.Select(_panel.Data.FindPerson("gardener"));
            Skip(0.1f);
            Assert.IsTrue(_player.Actions.AccuseButton.Usable);
            yield return StartAt("room8");
            Assert.IsFalse(_player.Actions.AccuseButton.Usable);
            Assert.AreEqual(InvestigationText.NobodyToAccuse, _player.Actions.AccuseButton.Note);
        }

        [UnityTest]
        public IEnumerator Proofs_ShowTheAccusedTheSameWay_GuiltyOrNot()
        {
            yield return OpenChoice("gardener");
            var gardener = Deduction.Proofs.Split('\n').Single(l => l.Contains("정원사"));
            StringAssert.EndsWith(InvestigationText.Accused, gardener);
            yield return OpenChoice("cook", s => s.Deduction = new DeductionState());
            StringAssert.EndsWith(InvestigationText.Accused, Deduction.Proofs.Split('\n').Single(l => l.Contains("요리사")));
            StringAssert.Contains("밧줄은 어제 배달했다", Deduction.Proofs);
        }

        // ---- The bet and the first question ----

        [UnityTest]
        public IEnumerator Bet_CutInThenDeclarationThenCutInThenTheRebuttal()
        {
            yield return OpenChoice();
            ChooseAll("note12", RightPlaces);
            Tap(Deduction.BetButton);
            Tap(Deduction.BetButton);
            Assert.IsFalse(Deduction.Visible);
            Assert.AreEqual(1.6f, Cut.Seconds, 0.001f);
            CollectionAssert.AreEqual(new[] { Word(InvestigationText.BetStarts), "좋다. 향을 걸어라.", "걸게.", Word(InvestigationText.RebuttalStarts) }, Watch());
            Assert.AreEqual(1.2f, Cut.Seconds, 0.001f);
            yield return Settle();
            Assert.AreEqual((1f, InvestigationScreen.Rebuttal), (_player.Look, _player.Screen));
            Assert.AreEqual(_panel.Data.FindRebuttal("r1").Text, Rebuttal.Words);
            StringAssert.Contains("(0/2)", Rebuttal.Status);
            Assert.IsTrue(Notebook.Answering);
            Assert.AreEqual(Everything.Length, Notebook.Cards.Count);
            Assert.IsTrue(Rebuttal.RetreatButton.gameObject.activeInHierarchy);
            Assert.IsFalse(Rebuttal.ConcedeButton.gameObject.activeInHierarchy);
        }

        [UnityTest]
        public IEnumerator SkippingACutIn_DoesNotTurnTheFirstLineOrTheNextCutIn([Values(0, 1)] int input)
        {
            IEnumerator Input()
            {
                if (input == 0) yield return Press(Key.Space);
                else yield return Click(new Vector2(Screen.width / 2f, Screen.height / 2f));
            }
            yield return OpenChoice();
            ChooseAll("note12", RightPlaces);
            Tap(Deduction.BetButton);
            yield return null;
            yield return null;
            yield return Input();
            Assert.AreEqual(InvestigationPhase.Scene, _player.Phase);
            Assert.AreEqual("s_bet", Playing);
            yield return null;
            yield return null;
            Assert.AreEqual(1, Runner.Group.Step, "Still the first line.");
            Watch(() => Cut.Visible && Cut.Word == InvestigationText.RebuttalStarts);
            yield return null;
            yield return null;
            var given = State.Deduction.Given.Count;
            yield return Input();
            Assert.IsFalse(Cut.Visible);
            Skip(1);
            Assert.AreEqual((InvestigationPhase.Free, "r1:cook"), (_player.Phase, Asked));
            Assert.AreEqual(given, State.Deduction.Given.Count, "The click that ended the cut-in presented no memo.");
            Assert.IsEmpty(State.Deduction.Refused);
        }

        [UnityTest]
        public IEnumerator WhileTheDemonAsks_TheBoardIsShut()
        {
            yield return OpenRebuttal();
            var before = JsonUtility.ToJson(State);
            yield return Press(Key.Space);
            yield return Press(Key.Escape);
            yield return Click(new Vector2(Screen.width / 2f, Screen.height * 0.8f));
            Skip(1);
            Assert.AreEqual((InvestigationScreen.Rebuttal, 1f), (_player.Screen, _player.Look));
            Assert.IsNull(Board.Bubble);
            Assert.IsFalse(_player.TryMove("room8"));
            Assert.IsFalse(_player.TryAccuse());
            Assert.IsFalse(_player.TryContradict());
            Assert.IsFalse(_player.GiveUpDeduction());
            Assert.IsFalse(_player.TryConcede());
            Assert.AreEqual(before, JsonUtility.ToJson(State));
        }

        // ---- Memos ----

        [UnityTest]
        public IEnumerator WholeWay_InTheOrderOfTheTables()
        {
            yield return OpenRebuttal();
            CollectionAssert.AreEqual(new[] { "먼저 이 밧줄부터 봐." }, Present("note4"), "Neither solved nor asked anew.");
            yield return Settle();
            StringAssert.Contains("(1/2)", Rebuttal.Status);
            Assert.IsTrue(Notebook.MemoCard("note4").Selected, "Shown as given.");
            var solved = Present("note8");
            Assert.AreEqual(Word(InvestigationText.Verdict), solved[0]);
            Assert.AreEqual(Word(InvestigationText.RebuttalStarts), solved.Last());
            Assert.AreEqual(3, solved.Count);
            yield return Settle();
            yield return Solve("note11");
            CollectionAssert.AreEqual(new[] { Word(InvestigationText.Verdict), "편지에 값까지 적혀 있어요.", PlaceLineRoom10, Word(InvestigationText.RebuttalStarts) }, Present("note1"));
            yield return Settle();
            // The fixed line for the next place is hidden, and the made one takes its place.
            CollectionAssert.AreEqual(new[] { Word(InvestigationText.Verdict), "새 밧줄은 종탑에만 있었어.", PlaceLineRoom12, Word(InvestigationText.RebuttalStarts) }, Present("note4"));
            Assert.AreEqual(1.05f, _player.Settings.Rules.VerdictSeconds, 0.001f);
            yield return Settle();
            CollectionAssert.AreEqual(new[] { "잠깐만요. 이걸 보세요.", "보나가 접힌 별지도를 건넨다." }, Present("note2"));
            yield return Settle();
            Assert.AreEqual(8, State.Incense);
            Assert.IsFalse(Notebook.MemoCard("note2").Dimmed, "It was not judged.");
            CollectionAssert.AreEqual(new[]
            {
                "종소리는 식당에서 가장 잘 들려요.", "별지도는 식탁 아래에 있었어.", Word(InvestigationText.LastWord),
                "등불이 하나씩 다시 켜진다.", "별지도를 제자리에 걸자.", "구름이 걷혔어요.", "천문대 위로 새벽 별이 뜬다."
            }, Present("note10"));
            Assert.AreEqual(InvestigationPhase.Ended, _player.Phase);
            Assert.AreEqual("샘플 이야기 끝", _player.End.Notice);
            Assert.IsFalse(_player.End.ResumeButton.gameObject.activeInHierarchy);
            CollectionAssert.AllItemsAreUnique(State.PlayedScenes);
            Assert.IsFalse(State.PlayedScenes.Contains("-"), "The made lines belong to no scene.");
        }

        [UnityTest]
        public IEnumerator WrongMemo_IsDimmedAndShut_AndTheViewStaysWhereItWas()
        {
            yield return OpenRebuttal(s => s.PlayedScenes.Add("s_none"));
            ((RectTransform)Notebook.Scroll.transform).sizeDelta = new Vector2(1920, 200);
            Tap(Notebook.FilterButton("room2"));
            Assert.AreEqual("room2", Notebook.Filter);
            yield return null;
            Notebook.Scroll.content.anchoredPosition = new Vector2(0, 40);
            yield return null;
            var at = Notebook.Scroll.content.anchoredPosition.y;
            Tap(Notebook.MemoCard("note1").Area);
            Tap(Notebook.MemoCard("note1").Area);
            Assert.AreEqual(5, State.Incense, "Once.");
            Assert.AreEqual(8, Board.ShownIncense, "Still under the scene.");
            Assert.IsFalse(Notebook.Visible);
            CollectionAssert.AreEqual(new[] { "헛짚었다. 향이 더 탄다." }, Watch());
            yield return Settle();
            Assert.That(Board.ShownIncense, Is.LessThan(8).And.GreaterThan(5), "It burns down where it can be seen.");
            Skip(2);
            Assert.AreEqual(5, Board.ShownIncense);
            Assert.AreEqual("room2", Notebook.Filter);
            Assert.AreEqual(at, Notebook.Scroll.content.anchoredPosition.y, 0.5f);
            var card = Notebook.MemoCard("note1");
            Assert.IsTrue(card.Dimmed);
            Assert.AreEqual(0.38f, card.Alpha, 0.001f);
            yield return Click(card);
            Assert.AreEqual((InvestigationPhase.Free, 5), (_player.Phase, State.Incense));
            Tap(Notebook.FilterButton("room2"));
            yield return Solve("note4", "note8", "note5");
            Assert.AreEqual("r3:note12", Asked);
            Assert.IsFalse(Notebook.MemoCard("note1").Dimmed, "Right for this one.");
        }

        [UnityTest]
        public IEnumerator Retreat_AfterOneOfTwo_ComesBackToTheSamePointWithoutACutIn()
        {
            yield return OpenRebuttal();
            yield return Solve("note8");
            yield return Click(Rebuttal.RetreatButton);
            Skip(0.1f);
            Assert.AreEqual((InvestigationScreen.Board, 1f, 8), (_player.Screen, _player.Look, State.Incense));
            CollectionAssert.Contains(_panel.Data.DemonLines.Where(l => l.Key == "back").Select(l => l.Text), Board.Bubble);
            yield return Settle();
            yield return Press(Key.Space);
            Skip(1);
            MoveAndFinish("room8");
            yield return Settle();
            MoveAndFinish("room12");
            yield return Settle();
            yield return Accuse("cook");
            Assert.AreEqual(2, Deduction.PlaceButtons.Count);
            Tap(Deduction.BetButton);
            Assert.IsEmpty(Watch(), "Neither a cut-in nor a scene again.");
            yield return Settle();
            StringAssert.Contains("(1/2)", Rebuttal.Status);
            Assert.IsTrue(Notebook.MemoCard("note8").Selected);
            yield return Solve("note4");
            Assert.AreEqual("r2:cook", Asked);
        }

        // ---- Places ----

        [UnityTest]
        public IEnumerator Places_AreAnnouncedAsTheyAreAsked_AndAWrongOneKeepsTheNumber()
        {
            yield return OpenRebuttal(null, "room3", "room12");
            var seen = new List<string>();
            void Add(List<string> more) => seen.AddRange(more.Where(l => l.Contains("번째")));
            yield return Solve("note4", "note8", "note5");
            Add(Present("note1"));
            yield return Settle();
            Tap(Rebuttal.RetreatButton);
            Add(Watch());
            yield return Settle();
            Assert.AreEqual(InvestigationScreen.Rebuttal, _player.Screen, "The companion came instead.");
            Tap(Rebuttal.RetreatButton);
            Add(Watch());
            yield return Settle();
            yield return Press(Key.Space);
            Skip(1);
            yield return Accuse("cook");
            Tap(Deduction.BetButton);
            Add(Watch());
            yield return Settle();
            Add(Present("note1"));
            yield return Settle();
            var last = Present("note10");
            Add(last);
            Assert.AreEqual(Word(InvestigationText.RebuttalStarts), last.Last());
            CollectionAssert.DoesNotContain(last, Word(InvestigationText.LastWord));
            yield return Settle();
            Assert.AreEqual("r8:room3", Asked);
            Assert.IsTrue(Rebuttal.ConcedeButton.gameObject.activeInHierarchy);
            Assert.IsFalse(Rebuttal.RetreatButton.gameObject.activeInHierarchy);
            Assert.IsFalse(Notebook.Visible);
            Assert.AreEqual(5, State.Incense);
            yield return Click(Rebuttal.ConcedeButton);
            Watch();
            yield return Settle();
            Assert.AreEqual((2, InvestigationScreen.Deduction), (State.Incense, _player.Screen));
            Assert.AreEqual(((ChoiceMark?)ChoiceMark.RuledOut, (ChoiceMark?)ChoiceMark.Proven), (Board.Places["room3"].Mark, Board.Places["room12"].Mark));
            yield return Click(At("room3"));
            yield return Click(At("room12"));
            CollectionAssert.AreEqual(new[] { "room12" }, State.Deduction.Places);
            yield return Click(At("room10"));
            Tap(Deduction.BetButton);
            Add(Watch());
            yield return Settle();
            CollectionAssert.AreEqual(new[] { "첫 번째, 식당.", "두 번째, 우산 창고.", "두 번째, 종탑." }, seen);
            last = Present("note4");
            Assert.AreEqual(1, last.Count(l => l == Word(InvestigationText.LastWord)));
            Assert.AreEqual(InvestigationPhase.Ended, _player.Phase);
        }

        [UnityTest]
        public IEnumerator PlaceLine_Interrupted_IsSaidAgain([Values] DisableOrder order)
        {
            yield return OpenRebuttal();
            yield return Solve("note4", "note8", "note5");
            Tap(Notebook.MemoCard("note1").Area);
            Watch(() => Runner.State.Dialogue.Text == PlaceLineRoom10);
            Assert.AreEqual(PlaceLineRoom10, Runner.State.Dialogue.Text);
            yield return DisableAndEnable(order);
            Assert.AreEqual((InvestigationPhase.Free, InvestigationScreen.Board), (_player.Phase, _player.Screen));
            yield return Settle();
            yield return Accuse("cook");
            Tap(Deduction.BetButton);
            CollectionAssert.AreEqual(new[] { PlaceLineRoom10, Word(InvestigationText.RebuttalStarts) }, Watch());
        }

        // ---- Wrong choices ----

        [UnityTest]
        public IEnumerator WrongSuspect_CostsOnlyWhenAdmitted_AndHeHasTheLastWord()
        {
            yield return OpenChoice("gardener");
            ChooseAll("note12", RightPlaces);
            Tap(Deduction.BetButton);
            CollectionAssert.AreEqual(new[] { Word(InvestigationText.BetStarts), "꽃을 의심하다니 재미있구나.", Word(InvestigationText.RebuttalStarts) }, Watch());
            yield return Settle();
            Skip(5);
            Assert.AreEqual(8, State.Incense, "Time costs nothing.");
            Tap(Rebuttal.ConcedeButton);
            Tap(Rebuttal.ConcedeButton);
            CollectionAssert.AreEqual(new[] { "저는 꽃에 물을 주고 있었어요.", "꽃이 시드는구나." }, Watch());
            yield return Settle();
            Assert.AreEqual((InvestigationScreen.Board, 5), (_player.Screen, State.Incense));
            CollectionAssert.Contains(_panel.Data.DemonLines.Where(l => l.Key == "lose").Select(l => l.Text), Board.Bubble);
            yield return Press(Key.Space);
            Skip(1);
            _player.Actions.Select(_panel.Data.FindPerson("gardener"));
            Skip(0.1f);
            Assert.IsFalse(_player.Actions.AccuseButton.Usable);
            Assert.AreEqual(InvestigationText.WrongSuspect, _player.Actions.AccuseButton.Note);
            Assert.AreEqual("note12", State.Deduction.Motive);
        }

        [UnityTest]
        public IEnumerator MissAfterTheName_IsSpokenByWhoHeReallyIs([Values(false, true)] bool heard)
        {
            // The name counts only once its scene is over, not when its rebuttal is solved.
            yield return OpenChoice("gardener", s =>
            {
                if (heard) s.PlayedScenes.Add("s_named");
                else s.Deduction.Given.Add("r2:note5");
            });
            ChooseAll("note12", RightPlaces);
            Tap(Deduction.BetButton);
            Watch();
            yield return Settle();
            Tap(Rebuttal.ConcedeButton);
            Watch(() => Runner.State.Dialogue.Visible && Runner.State.Dialogue.TextId == "s_miss_002");
            var line = Runner.State.Dialogue;
            Assert.AreEqual((heard ? "bona" : "keeper", heard ? "꽃이 시들어요." : "꽃이 시드는구나."), (line.Speaker, line.Text));
            Assert.AreEqual(_panel.Data.Scenario.SpeakerName(line.Speaker), line.SpeakerName);
        }

        // ---- Caption ----

        [UnityTest]
        public IEnumerator Caption_ShowsThePlaceWithoutItsNote_AndGoesOnByItself()
        {
            yield return StartAt("room12", s => s.Memos = new List<string> { "note1" });
            Tap(_player.Actions.AccuseButton);
            var shown = new List<string>();
            var captions = 0f;
            for (var i = 0; i < 400 && Runner.State.Dialogue.TextId != "s_accuse2_001"; i++)
            {
                var line = Runner.State.Dialogue;
                if (line.Visible && !shown.Contains(line.Text)) shown.Add(line.Text);
                if (line.Visible && line.TextId != "s_accuse2_001")
                {
                    captions += 0.05f;
                    Assert.AreEqual((VnTextStyle.Caption, false), (line.Style, line.UsesBox));
                }
                Skip(0.05f);
            }
            CollectionAssert.AreEqual(new[] { "식당 앞, 늦은 밤" }, shown, "Nobody clicked.");
            Assert.That(captions, Is.InRange(1.5f, 3f));
            Assert.AreEqual("s_accuse2_001", Runner.State.Dialogue.TextId);
            CollectionAssert.Contains(Runner.CompletedScenes, "s_accuse");
            yield return Finish();
            CollectionAssert.Contains(State.PlayedScenes, "s_accuse");
        }

        // ---- Interrupted ----

        /// <summary>Breaks off at one moment and takes the whole way up again. Everything is told, nothing twice.</summary>
        [UnityTest]
        public IEnumerator Interrupted_ComesBackWithTheRest([Values("s_bet_002", "s_silence_001", "s_named", "s_help_end_001", "s_half_rope_001")] string at, [Values] DisableOrder order)
        {
            var way = new[] { "note4", "note8", "note5", "note1", "note4", "note2", "note10" };
            yield return OpenChoice();
            ChooseAll("note12", RightPlaces);
            Tap(Deduction.BetButton);
            var broken = false;
            bool Here() => !broken && State.Request.Active && Runner.Group != null && (Runner.Group.Scene.Id == at || Runner.State.Dialogue.Visible && Runner.State.Dialogue.TextId == at);
            var step = 0;
            for (var i = 0; _player.Phase != InvestigationPhase.Ended; i++)
            {
                Assert.Less(i, 60);
                Watch(Here);
                if (Here())
                {
                    broken = true;
                    var json = JsonUtility.ToJson(State.Deduction);
                    yield return DisableAndEnable(order);
                    Assert.AreEqual(json, JsonUtility.ToJson(State.Deduction), "What was settled stays settled.");
                    Assert.AreEqual((InvestigationPhase.Free, InvestigationScreen.Board, 8), (_player.Phase, _player.Screen, State.Incense));
                    yield return Settle();
                    yield return Accuse("cook");
                    Tap(Deduction.BetButton);
                    continue;
                }
                if (_player.Phase == InvestigationPhase.Ended) break;
                yield return Settle();
                Assert.IsTrue(_player.TryPresent(way[step++]), Asked);
            }
            Assert.IsTrue(broken);
            Assert.AreEqual(way.Length, step);
            foreach (var scene in new[] { "s_bet", "s_half_rope", "s_win", "s_silence", "s_named", "s_quiet", "s_price", "s_tower", "s_help", "s_help_end", "s_table_bell", "s_table", "s_burn", "s_dawn" })
                Assert.AreEqual(1, State.PlayedScenes.Count(s => s == scene), scene);
            Assert.AreEqual(1, State.Memos.Count(m => m == "note10"));
        }

        [UnityTest]
        public IEnumerator InterruptedInACutIn_KeepsTheProof([Values] DisableOrder order)
        {
            yield return OpenRebuttal();
            yield return Solve("note4");
            Tap(Notebook.MemoCard("note8").Area);
            Assert.IsTrue(Cut.Visible);
            yield return DisableAndEnable(order);
            Assert.IsFalse(Cut.Visible);
            yield return Settle();
            yield return Accuse("cook");
            Tap(Deduction.BetButton);
            var seen = Watch();
            Assert.AreEqual(2, seen.Count, "The scene of the proof and the next cut-in.");
            Assert.AreEqual(Word(InvestigationText.RebuttalStarts), seen[1]);
            Assert.AreEqual("r2:cook", Asked);
        }

        // ---- Defeat ----

        [UnityTest]
        public IEnumerator Defeat_TakesThePlaceOfEverythingElse([Values(false, true)] bool concede)
        {
            yield return OpenChoice(concede ? "gardener" : "cook", s => s.Incense = 2);
            ChooseAll("note12", RightPlaces);
            Tap(Deduction.BetButton);
            Watch();
            yield return Settle();
            if (concede) Tap(Rebuttal.ConcedeButton);
            else Tap(Notebook.MemoCard("note1").Area);
            Assert.AreEqual("s_defeat", Playing);
            Watch();
            Assert.AreEqual((InvestigationPhase.Defeated, 0), (_player.Phase, State.Incense));
            Assert.IsTrue(_player.Defeat.Visible);
            Assert.IsNull(Board.Bubble);
            Assert.IsFalse(Rebuttal.Visible);
            Assert.IsFalse(Notebook.Visible);
            yield return null;
            yield return null;
            yield return Click(_player.Defeat.RestartButton);
            Assert.AreEqual("s_open", Playing);
            Assert.AreEqual((8, "", 0), (State.Incense, State.Deduction.Suspect, State.Deduction.Bets.Count));
        }

        // ---- Ending ----

        private IEnumerator OpenLastRebuttal()
        {
            yield return StartAt("room2", s => s.Memos = Everything.ToList());
            _panel.SolveRebuttals(4);
            yield return Settle();
            yield return Accuse("cook");
            Tap(Deduction.BetButton);
            Watch();
            yield return Settle();
            Assert.AreEqual("r5:room12", Asked);
            yield return Solve("note1");
        }

        [UnityTest]
        public IEnumerator Ending_Interrupted_StaysWonAndGoesOnWhereItBroke([Values("cut", "s_table", "s_burn", "s_dawn")] string at, [Values] DisableOrder order)
        {
            yield return OpenLastRebuttal();
            Tap(Notebook.MemoCard("note10").Area);
            var before = Watch(() => at == "cut" ? Cut.Visible : State.Request.Active && Runner.Group != null && Runner.Group.Scene.Id == at);
            yield return DisableAndEnable(order);
            Assert.AreEqual(InvestigationPhase.Ended, _player.Phase);
            Assert.IsTrue(_player.End.Visible);
            Assert.AreEqual(InvestigationText.EndingLeft, _player.End.Notice);
            Assert.IsFalse(_player.TryMove("room8"));
            Assert.IsFalse(_player.TryAccuse());
            yield return null;
            yield return null;
            yield return Click(_player.End.ResumeButton);
            Assert.IsFalse(_player.End.Visible);
            var after = Watch();
            Assert.AreEqual(1, before.Concat(after).Count(l => l == Word(InvestigationText.LastWord)));
            Assert.AreEqual(InvestigationPhase.Ended, _player.Phase);
            Assert.AreEqual(_panel.Data.EndLabel, _player.End.Notice);
            Assert.IsFalse(_player.End.ResumeButton.gameObject.activeInHierarchy);
            foreach (var scene in new[] { "s_table_bell", "s_table", "s_burn", "s_dawn" }) Assert.AreEqual(1, State.PlayedScenes.Count(s => s == scene), scene);
        }

        [UnityTest]
        public IEnumerator Ended_NothingButANewGameIsLeft([Values] DisableOrder order)
        {
            yield return OpenLastRebuttal();
            Present("note10");
            yield return null;
            yield return null;
            yield return DisableAndEnable(order);
            Assert.AreEqual(InvestigationPhase.Ended, _player.Phase);
            Assert.AreEqual(_panel.Data.EndLabel, _player.End.Notice);
            var before = JsonUtility.ToJson(State);
            yield return Press(Key.Space);
            yield return Press(Key.Escape);
            yield return Click(At("room8"));
            foreach (var place in _panel.Data.Places) Assert.IsFalse(_player.TryMove(place.Id));
            Assert.IsFalse(_player.TryOpenNotebook());
            Assert.IsFalse(_player.TryOpenSearch());
            Assert.IsFalse(_player.TryAsk());
            Assert.IsFalse(_player.TryAccuse());
            Assert.AreEqual((InvestigationPhase.Ended, before), (_player.Phase, JsonUtility.ToJson(State)));
            yield return Click(_player.End.RestartButton);
            Assert.IsFalse(_player.End.Visible);
            Assert.AreEqual("s_open", Playing);
            Assert.AreEqual((2, 0), (State.Memos.Count, State.PlayedScenes.Count));
            Assert.IsFalse(_player.Session.Won);
        }

        [UnityTest]
        public IEnumerator BrokenEnding_IsNeverTakenForPlayed()
        {
            yield return OpenLastRebuttal();
            var ending = _panel.Data.Calls.Where(c => c.Scene == "s_dawn").ToList();
            foreach (var call in ending) call.Scene = "s_none";
            LogAssert.Expect(LogType.Error, new Regex("장면을 재생할 수 없습니다"));
            Present("note10");
            Assert.AreEqual(InvestigationPhase.Ended, _player.Phase);
            StringAssert.StartsWith(InvestigationText.EndingLeft, _player.End.Notice);
            foreach (var call in ending) call.Scene = "s_dawn";
            yield return null;
            yield return null;
            yield return Click(_player.End.ResumeButton);
            Watch();
            Assert.AreEqual(_panel.Data.EndLabel, _player.End.Notice);
            CollectionAssert.Contains(State.PlayedScenes, "s_dawn");
        }

        // ---- Faults ----

        /// <summary>Makes a scene unplayable: a list of scenes takes no jump.</summary>
        private VnCommand Break(string scene)
        {
            var jump = new VnCommand { Type = VnCmd.Jump };
            _panel.Data.Scenario.FindScene(scene).Groups[0].Commands.Add(jump);
            LogAssert.Expect(LogType.Error, new Regex("장면을 재생할 수 없습니다"));
            return jump;
        }

        private void Mend(string scene, VnCommand jump) => _panel.Data.Scenario.FindScene(scene).Groups[0].Commands.Remove(jump);

        /// <summary>The scene breaks at every place of the way. Nothing goes on without it, and it is told once it can be.</summary>
        [UnityTest]
        public IEnumerator Fault_OnTheWay_StopsThereAndCanBeTriedAgain([Values("s_accuse", "s_bet", "s_half_rope", "s_win", "s_named", "s_quiet", "s_price", "s_tower", "s_help_end", "s_table")] string scene)
        {
            var way = new[] { "note4", "note8", "note5", "note1", "note4", "note2", "note10" };
            yield return StartAt("room12", s =>
            {
                s.Memos = Everything.ToList();
                s.DemonHasSpoken = true;
            });
            var jump = Break(scene);
            var tries = 0;
            var step = 0;
            for (var i = 0; _player.Phase != InvestigationPhase.Ended || _player.End.Notice != _panel.Data.EndLabel; i++)
            {
                Assert.Less(i, 60);
                Watch();
                if (_player.Message != null)
                {
                    CollectionAssert.DoesNotContain(State.PlayedScenes, scene);
                    Assert.AreEqual(8, State.Incense);
                    if (_player.Phase == InvestigationPhase.Ended)
                    {
                        StringAssert.StartsWith(InvestigationText.EndingLeft, _player.End.Notice);
                        Assert.AreNotEqual(_panel.Data.EndLabel, _player.End.Notice);
                    }
                    else
                    {
                        Assert.AreEqual(InvestigationScreen.Board, _player.Screen, "Nothing goes on without the scene.");
                        StringAssert.EndsWith(InvestigationText.TryDeductionAgain, Board.Message);
                    }
                    // Once more with the same fault, then with the scene mended.
                    if (tries++ == 0) LogAssert.Expect(LogType.Error, new Regex("장면을 재생할 수 없습니다"));
                    else
                    {
                        Mend(scene, jump);
                        var before = JsonUtility.ToJson(State);
                        yield return DisableAndEnable(DisableOrder.WholeScreen);
                        Assert.AreEqual(before, JsonUtility.ToJson(State));
                        Assert.AreNotEqual(_panel.Data.EndLabel, _player.End.Notice);
                    }
                }
                yield return null;
                yield return null;
                Skip(0.1f);
                if (_player.Phase == InvestigationPhase.Ended)
                {
                    if (_player.End.Notice != _panel.Data.EndLabel) Tap(_player.End.ResumeButton);
                }
                else if (_player.Screen == InvestigationScreen.Board)
                {
                    _player.Actions.Select(_panel.Data.FindPerson("cook"));
                    Skip(0.1f);
                    Tap(_player.Actions.AccuseButton);
                }
                else if (_player.Screen == InvestigationScreen.Deduction)
                {
                    if (State.Deduction.Motive.Length == 0) ChooseAll("note12", RightPlaces);
                    Tap(Deduction.BetButton);
                }
                else Assert.IsTrue(_player.TryPresent(way[step++]), Asked);
            }
            Assert.AreEqual(2, tries);
            Assert.AreEqual((way.Length, 8), (step, State.Incense), "Nothing is presented or paid twice.");
            Assert.AreEqual(1, State.Memos.Count(m => m == "note10"));
            CollectionAssert.AllItemsAreUnique(State.PlayedScenes);
            foreach (var played in new[] { "s_accuse", "s_accuse2", "s_bet", "s_half_rope", "s_win", "s_silence", "s_named", "s_quiet", "s_price", "s_tower", "s_help", "s_help_end", "s_table_bell", "s_table", "s_burn", "s_dawn" })
                CollectionAssert.Contains(State.PlayedScenes, played);
        }

        // ---- Review tool ----

        [UnityTest]
        public IEnumerator ReviewStates_LeadToTheQuestionTheyName()
        {
            yield return StartAt("room2");
            string[] questions = { "r1:cook", "r2:cook", "r3:note12", "r4:room10", "r5:room12" };
            for (var i = 0; i < questions.Length; i++)
            {
                _panel.SolveRebuttals(i);
                yield return Settle();
                Assert.IsNotNull(_panel.Notice);
                Assert.AreEqual((questions[i], "room12"), (Asked, State.Detective));
                Assert.AreEqual(i > 1, InvestigationRules.NameRevealed(_panel.Data, State));
                yield return Accuse("cook");
                Tap(Deduction.BetButton);
                var seen = Watch();
                Assert.AreEqual(i < 3 ? 1 : 2, seen.Count, "Only the question itself is new.");
            }
            _panel.SolveHalfARebuttal();
            Assert.AreEqual("r1:cook", Asked);
            Assert.AreEqual(1, State.Deduction.Given.Count);
            _panel.BeforeSupport();
            Assert.AreEqual("r5:room12", Asked);
            CollectionAssert.DoesNotContain(State.Memos, "note10");
            _panel.GiveProofs();
            Assert.IsNull(Asked);
            CollectionAssert.IsSubsetOf(new[] { "note4", "note8", "note5", "note11", "note1", "note12" }, State.Memos);
            CollectionAssert.DoesNotContain(State.Memos, "note10");
            _panel.BeforeEnding();
            Assert.AreEqual((InvestigationPhase.Ended, true), (_player.Phase, _player.Session.Won));
            Assert.AreEqual(2, _player.Session.EndingLeft.Count);
            _panel.Defeated();
            Assert.AreEqual(InvestigationPhase.Defeated, _player.Phase);
            _panel.AtTheAccusation();
            Assert.AreEqual((InvestigationPhase.Free, 8), (_player.Phase, State.Incense));
        }

        // ---- Local chapter ----

        private void OpenLocalChapter(string file)
        {
            var content = InvestigationContent.LocalContentProvider?.Invoke();
            if (content == null || !File.Exists(file)) Assert.Ignore("비공개 챕터 데이터나 예상 진행이 없어 검사하지 않았습니다.");
            _panel.Open(content);
            Assert.IsNotNull(_panel.Data, "로컬 챕터를 불러올 수 없습니다.");
        }

        /// <summary>The first visit whose first line is really the name of the place.</summary>
        [UnityTest]
        public IEnumerator LocalChapter_CaptionOfAFirstVisitGoesOnByItself()
        {
            OpenLocalChapter("_private/investigation/chapter01/expected_deduction_win.csv");
            yield return null;
            var captions = _panel.Data.Scenario.AllGroups.Where(g => g.Commands.Exists(c => c.AutoAdvance)).ToList();
            Assert.AreEqual(1, captions.Count);
            var call = _panel.Data.Calls.Single(c => c.Scene == captions[0].Scene.Id);
            Assert.AreEqual(CallAction.FirstVisit, call.Action);
            var from = _panel.Data.FindPlace(call.Key).Neighbours[0];
            yield return StartAt(from, s =>
            {
                s.Visited.Remove(call.Key);
                s.PlayedScenes.RemoveAll(_panel.Data.Calls.Where(c => c.Key == call.Key).Select(c => c.Scene).Contains);
            });
            Assert.IsTrue(_player.TryMove(call.Key));
            Skip(1);
            var requested = State.Request.Scenes.ToList();
            Assert.AreEqual(call.Scene, requested[0]);
            Assert.Greater(requested.Count, 1);
            string caption = null;
            for (var i = 0; i < 400 && Runner.Group != null && Runner.Group.Scene.Id == call.Scene; i++)
            {
                if (Runner.State.Dialogue.Visible) caption = Runner.State.Dialogue.Text;
                Skip(0.05f);
            }
            Assert.IsNotEmpty(caption);
            StringAssert.DoesNotContain("(", caption);
            Assert.AreEqual(requested[1], Runner.Group.Scene.Id, "Nobody clicked.");
            yield return Finish();
            CollectionAssert.IsSubsetOf(requested, State.PlayedScenes);
        }

        /// <summary>Whole games on the real screen, with the lines that name the places.</summary>
        [UnityTest]
        public IEnumerator LocalChapter_PlaysTheExpectedGamesOnScreen([Values("win", "full", "mistakes", "miss", "defeat")] string route)
        {
            var file = $"_private/investigation/chapter01/expected_deduction_{route}.csv";
            OpenLocalChapter(file);
            _panel.StartAt(InvestigationStart.Board);
            yield return Settle();
            foreach (var line in File.ReadAllLines(file).Skip(1))
            {
                var row = line.Split(',');
                var target = row[1];
                // The rows that act on the board come from there, whatever is open.
                if (_player.TakesInput && _player.LookingUp && _player.Screen == InvestigationScreen.Board)
                {
                    yield return Press(Key.Space);
                    Skip(1);
                }
                var onBoard = !new[] { "motive", "place", "bet", "present", "concede", "retreat" }.Contains(row[0]);
                if (onBoard && _player.Screen == InvestigationScreen.Deduction)
                {
                    _player.GiveUpDeduction();
                    Skip(1);
                }
                bool done;
                switch (row[0])
                {
                    case "move": done = _player.TryMove(target); break;
                    case "contradict": done = Submit(target.Split('+')[0], target.Split('+')[1]); break;
                    case "examine":
                        done = _player.TryOpenSearch();
                        yield return null;
                        while (done && !_player.Search.Spots.Contains(target)) yield return Click(_player.Search.ScreenButton);
                        done &= _player.TryExamine(target);
                        break;
                    case "accuse":
                        _player.Actions.Select(_panel.Data.FindPerson(target));
                        Skip(0.05f);
                        done = _player.Actions.Person?.Id == target && _player.TryAccuse();
                        break;
                    case "motive": done = _player.TryChooseMotive(target); break;
                    case "place": done = _player.TryTogglePlace(target); break;
                    case "bet": done = _player.TryBet(); break;
                    case "present": done = _player.TryPresent(target); break;
                    case "concede": done = _player.TryConcede(); break;
                    case "retreat": done = _player.TryRetreat(); break;
                    default:
                        _player.Actions.Select(_panel.Data.FindPerson(target));
                        done = row[0] == "question" ? _player.TryAsk() : _player.TryTalk((Approach)Enum.Parse(typeof(Approach), row[0], true));
                        break;
                }
                Assert.AreEqual(row[3] != "refused", done, line);
                var scenes = new List<string>();
                var words = new List<string>();
                if (done)
                {
                    SceneRequest seen = null;
                    Watch(() =>
                    {
                        if (State.Request.Active && State.Request != seen) scenes.AddRange((seen = State.Request).Scenes);
                        var dialogue = Runner.State.Dialogue;
                        if (_player.Phase == InvestigationPhase.Scene && !State.Request.Active && dialogue.Visible && !words.Contains(dialogue.Text)) words.Add(dialogue.Text);
                        return false;
                    });
                    Assert.AreEqual(row[3], string.Join(" ", scenes), line);
                    yield return null;
                    yield return null;
                    Skip(2);
                }
                Assert.IsNull(_player.Message, line);
                if (row[0] == "examine" && _player.Search.Visible) yield return Click(_player.Search.LeaveButton);
                Assert.AreEqual((row[2], row[4], row[5]), (State.Memos.Count.ToString(), State.Incense.ToString(), State.Solved.Count.ToString()), line);
                // Out of sight while choosing: it burns down once the demon or the board is back.
                if (_player.Screen != InvestigationScreen.Deduction) Assert.AreEqual(State.Incense, Board.ShownIncense, line);
                if (row.Length < 8) continue;
                Assert.AreEqual(row[6], Asked ?? "", line);
                var place = row[7].Split(':');
                CollectionAssert.AreEqual(row[7] == "" ? new string[0] : new[] { InvestigationText.PlaceLine(int.Parse(place[0]), _panel.Data.FindPlace(place[1]).Name) }, words, line);
            }
            var won = route == "win" || route == "full" || route == "mistakes";
            Assert.AreEqual(won ? InvestigationPhase.Ended : route == "defeat" ? InvestigationPhase.Defeated : InvestigationPhase.Free, _player.Phase);
            if (won) Assert.AreEqual(_panel.Data.EndLabel, _player.End.Notice);
        }

        /// <summary>Through the notebook. Leaves everything closed when the pair is refused.</summary>
        private bool Submit(string claim, string proof)
        {
            if (!_player.TryOpenNotebook() || !_player.TryOpenContradiction()) return false;
            Choose(claim);
            Choose(proof);
            if (_player.TryContradict()) return true;
            Assert.IsTrue(_player.GiveUpContradiction());
            _player.TryCloseNotebook();
            Skip(1);
            return false;
        }
    }
}
#endif
