using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Soulstake.VisualNovel;
using UnityEngine;

namespace Soulstake.Investigation.Tests
{
    /// <summary>The final accusation without a screen: choosing, the order of the rebuttals, memos, mistakes and the victory.</summary>
    public class InvestigationDeductionTests
    {
        /// <summary>Everything but the memo of the companion.</summary>
        private static readonly string[] Everything = { "note1", "note2", "note3", "note4", "note5", "note6", "note7", "note8", "note9", "note11", "note12" };
        private static readonly string[] RightPlaces = { "room10", "room12" };

        private static InvestigationSession At(string place, Action<InvestigationState> change = null) => InvestigationTestData.Session(s =>
        {
            s.Detective = place;
            s.Memos = Everything.ToList();
            change?.Invoke(s);
        });

        /// <summary>The bet is on with this choice, and what comes before the first question is over.</summary>
        private static InvestigationSession Bet(string person, string motive, string[] places, Action<InvestigationState> change = null)
        {
            var session = At(InvestigationTestData.Load().FindPerson(person).PlaceId, change);
            Assert.IsTrue(session.TryAccuse(person, out var scenes));
            Play(session, scenes);
            Assert.IsTrue(session.TryChooseMotive(motive));
            foreach (var place in places) Assert.IsTrue(session.TryTogglePlace(place), place);
            Assert.IsTrue(session.TryBet(out _));
            Rest(session);
            return session;
        }

        private static InvestigationSession RightBet(Action<InvestigationState> change = null) => Bet("cook", "note12", RightPlaces, change);

        private static void Play(InvestigationSession session, IReadOnlyList<string> scenes)
        {
            if (scenes.Count == 0) return;
            session.BeginScenes(scenes, false);
            session.EndScenes(scenes, false);
        }

        /// <summary>Plays what waits and names it.</summary>
        private static string Rest(InvestigationSession session)
        {
            var played = new List<string>();
            while (session.NextWaiting() is IReadOnlyList<string> scenes)
            {
                played.AddRange(scenes);
                Play(session, scenes);
            }
            return string.Join(" ", played);
        }

        private static string Asked(InvestigationSession session) => session.Asked?.Key;

        private static string Order(InvestigationSession session) => string.Join(" ", DeductionRules.Questions(session.Data, session.State).Select(q => q.Key));

        private static RebuttalOutcome Present(InvestigationSession session, string memo)
        {
            Assert.IsTrue(session.TryPresent(memo, out var result), memo);
            Play(session, result.Scenes);
            return result.Outcome;
        }

        private static void Solve(InvestigationSession session, params string[] memos)
        {
            foreach (var memo in memos)
            {
                Present(session, memo);
                Rest(session);
            }
        }

        /// <summary>Nothing about the final accusation works now, and trying changes nothing.</summary>
        private static void NothingAnswers(InvestigationSession session, bool choice = true)
        {
            var before = JsonUtility.ToJson(session.State);
            foreach (var memo in session.Data.Memos) Assert.IsFalse(session.TryPresent(memo.Id, out _), memo.Id);
            Assert.IsFalse(session.TryConcede(out _));
            Assert.IsFalse(session.TryRetreat(out _));
            if (choice)
            {
                foreach (var person in session.Data.People) Assert.IsFalse(session.TryAccuse(person.Id, out _), person.Id);
                foreach (var memo in session.Data.Memos) Assert.IsFalse(session.TryChooseMotive(memo.Id), memo.Id);
                foreach (var place in session.Data.Places) Assert.IsFalse(session.TryTogglePlace(place.Id), place.Id);
                Assert.IsFalse(session.TryBet(out _));
            }
            Assert.AreEqual(before, JsonUtility.ToJson(session.State));
        }

        // ---- Data ----

        [Test]
        public void Sample_ReadsEveryRebuttal()
        {
            var data = InvestigationTestData.Load();
            Assert.AreEqual("r1 Who cook All note4+note8, r2 Who cook Any note5+note11, r3 Why note12 Any note1, r4 Where room10 Any note4, r5 Where room12 Any note10, " +
                            "r6 Who gardener Wrong , r7 Why * Wrong , r8 Where * Wrong ",
                string.Join(", ", data.Rebuttals.Select(r => $"{r.Id} {r.Stage} {r.Target ?? "*"} {r.Kind} {string.Join("+", r.Proofs)}")));
            Assert.AreEqual(3, data.BetLose);
            Assert.AreEqual(2, DeductionRules.PlacesNeeded(data));
            Assert.AreEqual("s_named", data.RevealScene);
        }

        // ---- Choosing ----

        [Test]
        public void Accusing_NeedsASuspectWhoIsHere()
        {
            var session = At("room5");
            Assert.AreEqual(AccusationBlock.NobodyHere, DeductionRules.CanAccuse(session.State, null));
            Assert.AreEqual(AccusationBlock.NoSuspect, DeductionRules.CanAccuse(session.State, session.Data.FindPerson("postman")));
            Assert.IsFalse(session.TryAccuse("postman", out _), "No suspect.");
            Assert.IsFalse(session.TryAccuse("cook", out _), "Elsewhere.");
            Assert.IsFalse(session.TryAccuse("nobody", out _));
            Assert.AreEqual("", session.State.Deduction.Suspect);
            Assert.IsFalse(session.TryChooseMotive("note12"), "Nobody is accused.");
            Assert.IsFalse(session.TryTogglePlace("room10"));
            Assert.IsTrue(session.TryAccuse("gardener", out var scenes));
            Assert.IsEmpty(scenes);
        }

        [Test]
        public void Accusing_NeedsNoMemoAndCostsNothing()
        {
            var session = At("room12", s => s.Memos = new List<string> { "note1" });
            Assert.IsTrue(session.TryAccuse("cook", out var scenes));
            CollectionAssert.AreEqual(new[] { "s_accuse", "s_accuse2" }, scenes);
            Assert.AreEqual(8, session.State.Incense);
        }

        [Test]
        public void AccusationScenes_FollowTheConditionsAndPlayOnce()
        {
            var session = At("room12", s => s.Examined.Add("room8_1"));
            Assert.IsTrue(session.TryAccuse("cook", out var scenes));
            CollectionAssert.AreEqual(new[] { "s_review", "s_review_letter", "s_accuse", "s_accuse2" }, scenes);
            // Broken off after the second one.
            session.BeginScenes(scenes, false);
            session.EndScenes(scenes.Take(2).ToList(), false);
            Assert.IsTrue(session.TryAccuse("cook", out scenes));
            CollectionAssert.AreEqual(new[] { "s_accuse", "s_accuse2" }, scenes);
            Play(session, scenes);
            Assert.IsTrue(session.TryAccuse("cook", out scenes));
            Assert.IsEmpty(scenes);
        }

        [Test]
        public void AccusationScenes_StayOverWhenAConditionComesTrueLater()
        {
            var session = At("room12", s => s.Memos.Remove("note8"));
            Assert.IsTrue(session.TryAccuse("cook", out var scenes));
            Play(session, scenes);
            session.State.Memos.Add("note8");
            Assert.IsTrue(session.TryAccuse("cook", out scenes));
            Assert.IsEmpty(scenes);
        }

        [Test]
        public void Choosing_OneMotiveAndTheRightNumberOfPlaces()
        {
            var session = At("room12", s => s.Memos.Remove("note7"));
            session.TryAccuse("cook", out _);
            Assert.IsFalse(session.TryChooseMotive("note7"), "Not owned.");
            Assert.IsFalse(session.TryChooseMotive("note4"), "No motive.");
            Assert.IsFalse(session.CanBet);
            Assert.IsFalse(session.TryBet(out _));
            Assert.IsTrue(session.TryChooseMotive("note12"));
            Assert.IsTrue(session.TryChooseMotive("note12"), "Takes it back.");
            Assert.AreEqual("", session.State.Deduction.Motive);
            session.State.Memos.Add("note7");
            Assert.IsTrue(session.TryChooseMotive("note12"));
            Assert.IsTrue(session.TryChooseMotive("note7"), "Takes the place of the other.");
            Assert.AreEqual("note7", session.State.Deduction.Motive);
            Assert.IsFalse(session.TryTogglePlace("room99"));
            Assert.IsTrue(session.TryTogglePlace("room3"));
            Assert.IsFalse(session.CanBet);
            Assert.IsTrue(session.TryTogglePlace("room2"));
            Assert.IsTrue(session.CanBet);
            Assert.IsFalse(session.TryTogglePlace("room8"), "One too many.");
            Assert.IsTrue(session.TryTogglePlace("room3"), "Takes it back.");
            CollectionAssert.AreEqual(new[] { "room2" }, session.State.Deduction.Places);
            Assert.IsNull(session.Asked);
        }

        [Test]
        public void Bet_IsAnnouncedOncePerPerson_AndNeedsTheAccusedHere()
        {
            var session = At("room12");
            session.TryAccuse("cook", out var scenes);
            Play(session, scenes);
            session.TryChooseMotive("note12");
            foreach (var place in RightPlaces) session.TryTogglePlace(place);
            session.State.Detective = "room8";
            Assert.IsFalse(session.TryBet(out _));
            session.State.Detective = "room12";
            Assert.IsNull(session.Asked);
            Assert.IsTrue(session.TryBet(out var first));
            Assert.IsTrue(first);
            Assert.AreEqual("s_bet", Rest(session));
            Assert.IsTrue(session.TryBet(out first));
            Assert.IsFalse(first);
            Assert.AreEqual("", Rest(session));
        }

        [Test]
        public void ProofList_NeverTellsAnythingAboutTheAccused()
        {
            string List(InvestigationSession session) => string.Join(", ", DeductionRules.ProofList(session.Data, session.State)
                .Select(p => $"{p.Person.Id} {(p.Accused ? "accused" : p.RuledOut ? "wrong" : string.Join("+", p.Clearing.Select(m => m.Id)))}"));
            var guilty = At("room12");
            guilty.TryAccuse("cook", out _);
            Assert.AreEqual("gardener note9, cook accused", List(guilty));
            // The innocent looks the same while accused, although a memo clears him.
            var innocent = At("room5");
            innocent.TryAccuse("gardener", out _);
            Assert.AreEqual("gardener accused, cook ", List(innocent));
            innocent = Bet("gardener", "note12", RightPlaces);
            Assert.IsTrue(innocent.TryConcede(out _));
            Assert.AreEqual("gardener wrong, cook ", List(innocent));
            Assert.AreEqual("gardener , cook ", List(At("room2", s => s.Memos.Remove("note9"))));
        }

        // ---- Order ----

        [TestCase("cook", "note12", "room10,room12", "r1:cook r2:cook r3:note12 r4:room10 r5:room12")]
        [TestCase("cook", "note12", "room12,room10", "r1:cook r2:cook r3:note12 r4:room10 r5:room12", TestName = "Order_OfThePlacesDoesNotMatter")]
        [TestCase("cook", "note12", "room2,room12", "r1:cook r2:cook r3:note12 r5:room12 r8:room2", TestName = "Order_WrongPlacesComeLast")]
        [TestCase("cook", "note7", "room8,room3", "r1:cook r2:cook r7:note7 r8:room8 r8:room3", TestName = "Order_TwoWrongPlaces")]
        [TestCase("gardener", "note7", "room5,room10", "r6:gardener r7:note7 r4:room10 r8:room5", TestName = "Order_EverythingWrong")]
        public void Order(string person, string motive, string places, string expected) => Assert.AreEqual(expected, Order(Bet(person, motive, places.Split(','))));

        [Test]
        public void WholeWay_EveryRebuttalInTurnAndTheEndingOnce()
        {
            var session = RightBet();
            void Step(string question, string memo, RebuttalOutcome outcome, string scenes)
            {
                Assert.AreEqual(question, Asked(session));
                Assert.IsFalse(session.Won, question);
                Assert.IsEmpty(session.EndingLeft);
                Assert.AreEqual(outcome, Present(session, memo));
                Assert.AreEqual(scenes, Rest(session));
            }
            Step("r1:cook", "note8", RebuttalOutcome.Partial, "s_half_umbrella");
            Step("r1:cook", "note4", RebuttalOutcome.Solved, "s_win");
            Step("r2:cook", "note11", RebuttalOutcome.Solved, "s_silence s_named s_quiet");
            Step("r3:note12", "note1", RebuttalOutcome.Solved, "s_price");
            Step("r4:room10", "note4", RebuttalOutcome.Solved, "s_tower");
            Step("r5:room12", "note2", RebuttalOutcome.Support, "s_help s_help_end");
            // The scenes of the ending stand in this rebuttal as well, and are left to the ending.
            Step("r5:room12", "note10", RebuttalOutcome.Solved, "s_table_bell s_table");
            Assert.IsNull(session.Asked);
            Assert.IsTrue(session.Won);
            Assert.AreEqual(5, DeductionRules.SolvedCount(session.Data, session.State));
            CollectionAssert.AreEqual(new[] { "s_burn", "s_dawn" }, session.EndingLeft);
            Play(session, new[] { "s_burn" });
            CollectionAssert.AreEqual(new[] { "s_dawn" }, session.EndingLeft);
            Play(session, session.EndingLeft);
            Assert.IsEmpty(session.EndingLeft);
            Assert.IsTrue(session.Won);
            Assert.AreEqual(8, session.State.Incense, "A right memo neither costs nor gives any.");
            CollectionAssert.AllItemsAreUnique(session.State.PlayedScenes);
        }

        [Test]
        public void AfterTheVictory_NothingCanBeDone()
        {
            var session = RightBet();
            Solve(session, "note4", "note8", "note5", "note1", "note4", "note2", "note10");
            Assert.IsTrue(session.Won);
            NothingAnswers(session);
            var before = JsonUtility.ToJson(session.State);
            foreach (var place in session.Data.Places) Assert.IsFalse(session.TryMove(place.Id, out _));
            foreach (var spot in session.Data.Spots) Assert.IsFalse(session.TryExamine(spot.Id, out _));
            foreach (var person in session.Data.People)
            {
                Assert.IsFalse(session.TryAsk(person.Id, out _));
                Assert.IsFalse(session.TryTalk(person.Id, Approach.Ask, out _));
            }
            Assert.IsFalse(session.TryContradict("note3", "note4", out _));
            Assert.AreEqual(before, JsonUtility.ToJson(session.State));
        }

        // ---- Memos ----

        [TestCase("note4", "note8", "s_half_rope")]
        [TestCase("note8", "note4", "s_half_umbrella")]
        public void TwoMemos_InEitherOrder_WithAMistakeAndARetreatBetween(string first, string second, string scene)
        {
            var session = RightBet();
            Assert.AreEqual(RebuttalOutcome.Partial, Present(session, first));
            Assert.AreEqual(scene, Rest(session));
            Assert.IsFalse(session.TryPresent(first, out _), "Already given.");
            Assert.AreEqual(RebuttalOutcome.Wrong, Present(session, "note1"));
            Assert.AreEqual(5, session.State.Incense);
            Assert.IsTrue(session.TryRetreat(out var back));
            Assert.AreEqual(RebuttalOutcome.Retreat, back.Outcome);
            Assert.AreEqual(5, session.State.Incense);
            Assert.AreEqual(1, DeductionRules.GivenCount(session.State, session.Asked.Value.Rebuttal));
            Assert.IsTrue(session.TryAccuse("cook", out var scenes));
            Assert.IsEmpty(scenes);
            Assert.IsTrue(session.TryBet(out var again));
            Assert.IsFalse(again);
            Assert.AreEqual("", Rest(session));
            Assert.AreEqual(RebuttalOutcome.Solved, Present(session, second));
            Assert.AreEqual("s_win", Rest(session), "The scene of the first memo is not told twice.");
            Assert.AreEqual("r2:cook", Asked(session));
        }

        [TestCase("note5")]
        [TestCase("note11")]
        public void OneOfSeveral_EitherIsEnough(string memo)
        {
            var session = RightBet();
            Solve(session, "note4", "note8", memo);
            Assert.AreEqual("r3:note12", Asked(session));
        }

        [Test]
        public void WrongMemo_CostsOnceAndIsWrongOnlyThere()
        {
            var session = RightBet();
            Assert.IsTrue(session.TryPresent("note1", out var result));
            Assert.AreEqual((RebuttalOutcome.Wrong, 8, 5, false), (result.Outcome, result.IncenseBefore, result.IncenseAfter, result.Defeated));
            CollectionAssert.AreEqual(new[] { "s_slip" }, result.Scenes);
            Play(session, result.Scenes);
            Assert.IsFalse(session.TryPresent("note1", out _));
            Assert.IsFalse(session.TryPresent("note10", out _), "Not owned.");
            Assert.IsFalse(session.TryPresent("note99", out _));
            Assert.AreEqual(5, session.State.Incense);
            Assert.AreEqual("r1:cook", Asked(session));
            Solve(session, "note4", "note8", "note5");
            Assert.AreEqual(RebuttalOutcome.Solved, Present(session, "note1"), "Right for another rebuttal.");
        }

        [Test]
        public void WhileScenesPlay_NothingIsJudged()
        {
            var session = RightBet();
            session.BeginScenes(new[] { "s_bell" }, false);
            NothingAnswers(session);
        }

        [Test]
        public void AwayFromTheAccused_NothingIsJudged()
        {
            var session = RightBet();
            session.State.Detective = "room8";
            Assert.IsFalse(session.Dueling);
            NothingAnswers(session, false);
        }

        // ---- Wrong choices ----

        [Test]
        public void WrongSuspect_KeepsMotivePlacesAndProofs()
        {
            var session = RightBet();
            Solve(session, "note4", "note8", "note5", "note1", "note4");
            session.State.Detective = "room5";
            Assert.IsTrue(session.TryAccuse("gardener", out _));
            Assert.IsTrue(session.TryBet(out var first));
            Assert.IsTrue(first);
            Assert.AreEqual("s_bet_gardener", Rest(session));
            Assert.AreEqual("r6:gardener", Asked(session));
            Assert.IsFalse(session.TryRetreat(out _), "A wrong choice is not left, only admitted.");
            Assert.IsFalse(session.TryPresent("note4", out _));
            Assert.AreEqual(8, session.State.Incense, "Not before it is admitted.");
            Assert.IsTrue(session.TryConcede(out var result));
            CollectionAssert.AreEqual(new[] { "s_miss" }, result.Scenes);
            Play(session, result.Scenes);
            Assert.AreEqual(5, session.State.Incense);
            Assert.IsFalse(session.TryConcede(out _), "Once.");
            Assert.AreEqual("", session.State.Deduction.Suspect);
            Assert.AreEqual("note12", session.State.Deduction.Motive);
            CollectionAssert.AreEqual(RightPlaces, session.State.Deduction.Places);
            Assert.AreEqual(4, DeductionRules.SolvedCount(session.Data, session.State));
            Assert.IsFalse(session.TryAccuse("gardener", out _));
            Assert.AreEqual(AccusationBlock.RuledOut, DeductionRules.CanAccuse(session.State, session.Data.FindPerson("gardener")));
            session.State.Detective = "room12";
            Assert.IsTrue(session.TryAccuse("cook", out var scenes));
            Assert.IsEmpty(scenes);
            Assert.IsTrue(session.TryBet(out first));
            Assert.IsFalse(first);
            Assert.AreEqual("r5:room12", Asked(session));
        }

        [Test]
        public void WrongMotive_IsTheOnlyThingChosenAgain()
        {
            var session = Bet("cook", "note7", RightPlaces);
            Solve(session, "note4", "note8", "note5");
            Assert.AreEqual("r7:note7", Asked(session));
            Assert.IsTrue(session.TryConcede(out var result));
            CollectionAssert.AreEqual(new[] { "s_slip_polite" }, result.Scenes, "He has a name since the second rebuttal.");
            Play(session, result.Scenes);
            Assert.AreEqual(("cook", ""), (session.State.Deduction.Suspect, session.State.Deduction.Motive));
            CollectionAssert.AreEqual(RightPlaces, session.State.Deduction.Places);
            Assert.IsNull(session.Asked);
            Assert.IsNull(session.NextWaiting());
            Assert.IsFalse(session.TryChooseMotive("note7"));
            Assert.AreEqual(ChoiceMark.RuledOut, DeductionRules.MotiveMark(session.Data, session.State, "note7"));
            Assert.IsTrue(session.TryChooseMotive("note12"));
            Assert.IsTrue(session.TryBet(out var first));
            Assert.IsFalse(first);
            Assert.AreEqual("r3:note12", Asked(session));
            Assert.AreEqual(ChoiceMark.Chosen, DeductionRules.MotiveMark(session.Data, session.State, "note12"));
            Assert.IsTrue(session.TryChooseMotive("note12"), "Still open.");
            Assert.IsTrue(session.TryChooseMotive("note12"));
            Solve(session, "note1");
            Assert.AreEqual(ChoiceMark.Proven, DeductionRules.MotiveMark(session.Data, session.State, "note12"));
            Assert.IsFalse(session.TryChooseMotive("note12"), "Proven.");
        }

        [Test]
        public void WrongPlace_KeepsTheProvenOnesAndItsNumber()
        {
            var session = Bet("cook", "note12", new[] { "room3", "room12" });
            Solve(session, "note4", "note8", "note5", "note1");
            Assert.AreEqual("r5:room12", Asked(session));
            Assert.AreEqual(1, DeductionRules.PlaceNumber(session.Data, session.State));
            Solve(session, "note1", "note10");
            // The last row of the table is solved, and still nothing is won.
            Assert.IsFalse(session.Won);
            Assert.AreEqual(("r8:room3", 2), (Asked(session), DeductionRules.PlaceNumber(session.Data, session.State)));
            Assert.IsTrue(session.QuestionIsNew);
            session.AnnounceQuestion();
            Assert.IsFalse(session.QuestionIsNew);
            Assert.IsTrue(session.TryConcede(out var result));
            Play(session, result.Scenes);
            CollectionAssert.AreEqual(new[] { "room12" }, session.State.Deduction.Places);
            Assert.IsFalse(session.TryTogglePlace("room12"), "Proven.");
            Assert.IsFalse(session.TryTogglePlace("room3"), "Wrong.");
            Assert.AreEqual((ChoiceMark.Proven, ChoiceMark.RuledOut, ChoiceMark.None),
                (DeductionRules.PlaceMark(session.Data, session.State, "room12"), DeductionRules.PlaceMark(session.Data, session.State, "room3"), DeductionRules.PlaceMark(session.Data, session.State, "room2")));
            Assert.IsTrue(session.TryTogglePlace("room2"));
            Assert.IsTrue(session.TryBet(out _));
            Assert.AreEqual("r8:room2", Asked(session));
            Assert.IsTrue(session.QuestionIsNew, "Another place, although the rebuttal is the same.");
            Assert.AreEqual(2, DeductionRules.PlaceNumber(session.Data, session.State));
            Assert.IsTrue(session.TryConcede(out result));
            Play(session, result.Scenes);
            Assert.IsTrue(session.TryTogglePlace("room10"));
            Assert.IsTrue(session.TryBet(out _));
            Assert.AreEqual(("r4:room10", 2), (Asked(session), DeductionRules.PlaceNumber(session.Data, session.State)));
            Assert.AreEqual(RebuttalOutcome.Solved, Present(session, "note4"));
            Assert.AreEqual("s_tower", Rest(session));
            Assert.IsTrue(session.Won, "Another rebuttal is the last one this time.");
            CollectionAssert.AreEqual(new[] { "s_burn", "s_dawn" }, session.EndingLeft);
        }

        /// <summary>Whatever places are chosen, the way leads to one victory, and no place is named that was not chosen.</summary>
        internal static void CheckEveryChoiceOfPlaces(InvestigationData data, int choices)
        {
            var normal = data.Rebuttals.Where(r => r.Normal).ToList();
            var person = normal.First(r => r.Stage == RebuttalStage.Who).Target;
            var motive = normal.First(r => r.Stage == RebuttalStage.Why).Target;
            var right = normal.Where(r => r.Stage == RebuttalStage.Where).Select(r => r.Target).Distinct().ToList();
            var ids = data.Places.Select(p => p.Id).ToList();
            var tried = 0;
            foreach (var choice in Combinations(ids, right.Count))
            {
                tried++;
                var state = InvestigationRules.NewState(data, new InvestigationConfig());
                state.Detective = data.FindPerson(person).PlaceId;
                state.Memos = data.Memos.Where(m => normal.All(r => r.Support != m.Id)).Select(m => m.Id).ToList();
                var session = new InvestigationSession(data, new InvestigationConfig(), state);
                Assert.IsTrue(session.TryAccuse(person, out var scenes));
                Play(session, scenes);
                Assert.IsTrue(session.TryChooseMotive(motive));
                foreach (var place in choice) Assert.IsTrue(session.TryTogglePlace(place));
                Assert.IsTrue(session.TryBet(out _));
                var name = string.Join(" ", choice);
                var order = new List<string>();
                for (var i = 0; !session.Won; i++)
                {
                    Assert.Less(i, 100, name);
                    Rest(session);
                    Assert.IsEmpty(session.EndingLeft, name);
                    var question = session.Asked.Value;
                    if (question.Rebuttal.Stage == RebuttalStage.Where)
                    {
                        CollectionAssert.Contains(state.Deduction.Places, question.Target);
                        if (session.QuestionIsNew) order.Add(DeductionRules.PlaceNumber(data, state) + question.Target);
                    }
                    session.AnnounceQuestion();
                    if (question.Rebuttal.Normal)
                    {
                        Assert.IsTrue(session.TryPresent(question.Rebuttal.Proofs.Where(state.Memos.Contains).FirstOrDefault(m => DeductionRules.CanPresent(state, question.Rebuttal, m)) ?? state.Memos[0], out var result), name);
                        Assert.AreNotEqual(RebuttalOutcome.Wrong, result.Outcome);
                        continue;
                    }
                    Assert.IsTrue(session.TryConcede(out var lost), name);
                    Play(session, lost.Scenes);
                    Assert.IsTrue(session.TryTogglePlace(right.First(p => !state.Deduction.Places.Contains(p))), name);
                    Assert.IsTrue(session.TryBet(out _));
                }
                var firstRight = right.Where(choice.Contains).ToList();
                var wrong = choice.Where(p => !right.Contains(p)).ToList();
                var missing = right.Where(p => !choice.Contains(p)).ToList();
                var expected = firstRight.Select((p, i) => i + 1 + p).ToList();
                // Each wrong one is admitted and replaced. The replacement is asked before the wrong ones that are left, under the same number.
                for (var i = 0; i < wrong.Count; i++)
                {
                    expected.Add(firstRight.Count + 1 + i + wrong[i]);
                    expected.Add(firstRight.Count + 1 + i + missing[i]);
                }
                CollectionAssert.AreEqual(expected, order, name);
                Assert.AreEqual(normal.Count, DeductionRules.SolvedCount(data, state), name);
                Assert.AreEqual(data.MaxIncense - wrong.Count * data.BetLose, state.Incense, name);
                Rest(session);
                Play(session, session.EndingLeft);
                Assert.IsEmpty(session.EndingLeft);
                CollectionAssert.AllItemsAreUnique(state.PlayedScenes.Where(s => InvestigationRules.Scenes(data, state, CallAction.Progress, CallAction.Fail).All(f => f != s)), name);
            }
            Assert.AreEqual(choices, tried);
        }

        private static IEnumerable<List<string>> Combinations(List<string> from, int count) =>
            count == 0 ? new[] { new List<string>() } : from.SelectMany((first, i) => Combinations(from.Skip(i + 1).ToList(), count - 1).Select(rest => rest.Prepend(first).ToList()));

        [Test]
        public void EveryChoiceOfPlaces_LeadsToOneVictory() => CheckEveryChoiceOfPlaces(InvestigationTestData.Load(), 15);

        // ---- Retreat and support ----

        [Test]
        public void Retreat_IsFreeAndTheSameQuestionIsNotNew()
        {
            var session = RightBet();
            Assert.IsTrue(session.QuestionIsNew);
            session.AnnounceQuestion();
            for (var i = 0; i < 3; i++)
            {
                Assert.IsTrue(session.TryRetreat(out var result));
                Assert.AreEqual((RebuttalOutcome.Retreat, 8, 8), (result.Outcome, result.IncenseBefore, result.IncenseAfter));
                Assert.IsEmpty(result.Scenes);
                Assert.AreEqual("r1:cook", Asked(session));
                Assert.IsFalse(session.QuestionIsNew);
            }
            Assert.IsNotNull(session.SayBackLine());
        }

        [TestCase("note1")]
        [TestCase("note4")]
        [TestCase(null)]
        public void Support_ComesOnceForAnyMemoOrARetreat_AndNothingIsJudged(string memo)
        {
            var session = RightBet(s => s.Examined.Add("room10_1"));
            Solve(session, "note4", "note8", "note5", "note1", "note4");
            Assert.AreEqual("r5:room12", Asked(session));
            Assert.IsTrue(memo == null ? session.TryRetreat(out var result) : session.TryPresent(memo, out result));
            Assert.AreEqual(RebuttalOutcome.Support, result.Outcome);
            Assert.AreEqual("s_help s_help_tower s_help_end", Rest(session));
            Assert.AreEqual(8, session.State.Incense);
            Assert.IsFalse(session.State.Deduction.Refused.Any(r => r.StartsWith("r5")));
            Assert.AreEqual("note10", InvestigationRules.NewestMemo(session.Data, session.State));
            Assert.AreEqual("r5:room12", Asked(session));
            Assert.IsTrue(session.TryRetreat(out result));
            Assert.AreEqual(RebuttalOutcome.Retreat, result.Outcome, "The second time it is a retreat.");
            Assert.AreEqual(RebuttalOutcome.Wrong, Present(session, "note2"));
            Assert.AreEqual(1, session.State.Memos.Count(m => m == "note10"));
            Solve(session, "note10");
            Assert.IsTrue(session.Won);
        }

        // ---- Interrupted ----

        /// <summary>Every scene of the way breaks off once, at every point, and nothing is lost or told twice.</summary>
        [Test]
        public void Interrupted_AnywhereOnTheWay_EverythingIsToldOnceInOrder([Values(false, true)] bool throughJson)
        {
            List<string> Way(int breakAt)
            {
                var session = At("room12", s => s.Examined.Add("room10_1"));
                var told = new List<string>();
                var count = 0;
                void Tell(IReadOnlyList<string> scenes)
                {
                    foreach (var scene in scenes)
                        if (count++ == breakAt)
                        {
                            session.BeginScenes(scenes, false);
                            session.EndScenes(scenes.TakeWhile(s => s != scene).ToList(), false);
                            if (throughJson) session = new InvestigationSession(session.Data, new InvestigationConfig(), JsonUtility.FromJson<InvestigationState>(JsonUtility.ToJson(session.State)));
                            return;
                        }
                        else told.Add(scene);
                    Play(session, scenes);
                }
                void All()
                {
                    while (session.NextWaiting() is IReadOnlyList<string> scenes) Tell(scenes);
                }
                IReadOnlyList<string> accusation;
                while (session.TryAccuse("cook", out accusation) && accusation.Count > 0) Tell(accusation);
                session.TryChooseMotive("note12");
                foreach (var place in RightPlaces) session.TryTogglePlace(place);
                session.TryBet(out _);
                All();
                foreach (var memo in new[] { "note4", "note8", "note5", "note1", "note4", "note2", "note10" })
                {
                    Assert.IsTrue(session.TryPresent(memo, out _), memo);
                    // A condition that comes true meanwhile must not bring back what is over.
                    if (memo == "note5" && !session.State.Examined.Contains("room8_1")) session.State.Examined.Add("room8_1");
                    All();
                }
                Assert.IsTrue(session.Won);
                while (session.EndingLeft.Count > 0) Tell(session.EndingLeft);
                Assert.IsTrue(InvestigationRules.NameRevealed(session.Data, session.State));
                return told;
            }
            var whole = Way(-1);
            Assert.AreEqual(18, whole.Count, string.Join(" ", whole));
            CollectionAssert.AllItemsAreUnique(whole);
            for (var i = 0; i < whole.Count; i++) CollectionAssert.AreEqual(whole, Way(i), whole[i]);
        }

        /// <summary>Scenes that failed wait like cancelled ones, for as long as it takes.</summary>
        [Test]
        public void BrokenScene_KeepsWaiting_AndNeverPassesForPlayed()
        {
            var session = RightBet();
            Solve(session, "note4", "note8");
            Assert.IsTrue(session.TryPresent("note5", out _));
            var scenes = session.NextWaiting();
            session.BeginScenes(scenes, false);
            session.EndScenes(new[] { "s_silence" }, true);
            CollectionAssert.DoesNotContain(session.State.PlayedScenes, "s_named");
            Assert.IsFalse(InvestigationRules.NameRevealed(session.Data, session.State), "The name was not heard.");
            for (var i = 0; i < 2; i++)
            {
                CollectionAssert.AreEqual(new[] { "s_named", "s_quiet" }, session.NextWaiting());
                session.BeginScenes(session.NextWaiting(), false);
                session.EndScenes(Array.Empty<string>(), true);
            }
            Assert.AreEqual("s_named s_quiet", Rest(session));
            Assert.IsTrue(InvestigationRules.NameRevealed(session.Data, session.State));
            Assert.AreEqual("r3:note12", Asked(session));
            Solve(session, "note1", "note4", "note2", "note10");
            session.BeginScenes(session.EndingLeft, false);
            session.EndScenes(Array.Empty<string>(), true);
            Assert.IsNotEmpty(session.EndingLeft, "A broken ending is not over.");
            session.State.PlayedScenes.Remove("s_tower");
            session.State.PlayedScenes.AddRange(session.EndingLeft);
            CollectionAssert.AreEqual(new[] { "s_tower" }, session.NextWaiting(), "Won, but a proof was never told.");
        }

        /// <summary>A place that was swapped in is asked about first by the table, but not before what is settled was told.</summary>
        [TestCase("note1", "s_help s_help_end")]
        [TestCase("note10", "s_table_bell s_table")]
        public void SwappedPlace_IsNotAskedAboutBeforeTheScenesThatWait(string last, string expected)
        {
            var session = Bet("cook", "note12", new[] { "room12", "room3" });
            Solve(session, "note4", "note8", "note5", "note1");
            Assert.AreEqual("r5:room12", Asked(session));
            Assert.IsTrue(session.TryPresent("note1", out _));
            if (last == "note10")
            {
                Rest(session);
                Assert.IsTrue(session.TryPresent(last, out _));
            }
            session.BeginScenes(session.NextWaiting(), false);
            session.EndScenes(Array.Empty<string>(), true);
            Assert.IsTrue(session.TryTogglePlace("room3"));
            Assert.IsTrue(session.TryTogglePlace("room10"));
            Assert.IsTrue(session.TryBet(out _));
            Assert.AreEqual("r4:room10", Asked(session));
            Assert.AreEqual(expected, Rest(session));
        }

        [Test]
        public void AnotherSuspect_IsNotToldWhatWaitsForTheFirst()
        {
            var session = RightBet();
            Solve(session, "note4", "note8", "note5");
            Assert.IsTrue(session.TryPresent("note1", out _));
            CollectionAssert.AreEqual(new[] { "s_price" }, session.NextWaiting());
            session.State.Detective = "room5";
            Assert.IsTrue(session.TryAccuse("gardener", out var scenes));
            Play(session, scenes);
            Assert.IsTrue(session.TryBet(out _));
            Assert.AreEqual("s_bet_gardener", Rest(session));
            Assert.IsTrue(session.TryConcede(out _));
            session.State.Detective = "room12";
            Assert.IsTrue(session.TryAccuse("cook", out _));
            Assert.AreEqual("s_price", Rest(session));
        }

        // ---- Name ----

        [Test]
        public void Fail_SpeaksAsTheDemonIsCalled_OnlyOnceTheNameWasReallyHeard()
        {
            var session = RightBet();
            Solve(session, "note4", "note8");
            Assert.IsTrue(session.TryPresent("note5", out _));
            var scenes = session.NextWaiting();
            CollectionAssert.AreEqual(new[] { "s_silence", "s_named", "s_quiet" }, scenes);
            session.BeginScenes(scenes, false);
            session.EndScenes(new[] { "s_silence" }, false);
            Assert.IsNull(InvestigationRules.Variant(session.Data, session.State, "s_miss_002"));
            CollectionAssert.AreEqual(new[] { "s_slip" }, InvestigationRules.Scenes(session.Data, session.State, CallAction.Progress, CallAction.Fail));
            Assert.AreEqual("s_named s_quiet", Rest(session));
            CollectionAssert.AreEqual(new[] { "s_slip_polite" }, InvestigationRules.Scenes(session.Data, session.State, CallAction.Progress, CallAction.Fail));
            var line = InvestigationRules.Variant(session.Data, session.State, "s_miss_002");
            Assert.AreEqual(("bona", "꽃이 시들어요."), (line.Speaker, line.Text));
            Assert.IsNull(InvestigationRules.Variant(session.Data, session.State, "s_miss_001"));
        }

        // ---- Incense ----

        [TestCase(8, 5, false)]
        [TestCase(4, 1, false)]
        [TestCase(3, 0, true)]
        [TestCase(2, 0, true)]
        [TestCase(1, 0, true)]
        public void WrongMemo_BurnsDownToNothingAndTheDefeatComesFirst(int before, int after, bool defeated)
        {
            foreach (var concede in new[] { false, true })
            {
                var session = concede ? Bet("gardener", "note12", RightPlaces, s => s.Incense = before) : RightBet(s => s.Incense = before);
                Assert.IsTrue(concede ? session.TryConcede(out var result) : session.TryPresent("note1", out result));
                Assert.AreEqual((after, defeated), (session.State.Incense, result.Defeated));
                CollectionAssert.AreEqual(new[] { defeated ? "s_defeat" : concede ? "s_miss" : "s_slip" }, result.Scenes);
                Play(session, result.Scenes);
                Assert.IsFalse(session.Won);
                if (defeated) NothingAnswers(session);
            }
        }

        [Test]
        public void FirstSuccess_CountsContradictionsToo()
        {
            var session = RightBet();
            Present(session, "note4");
            Assert.IsFalse(session.LastRebuttal.Value.First, "Not solved yet.");
            Rest(session);
            Present(session, "note8");
            Assert.IsTrue(session.LastRebuttal.Value.First);
            session = RightBet(s => s.Solved.Add("note3"));
            Solve(session, "note4", "note8");
            Assert.IsFalse(session.LastRebuttal.Value.First);
        }

        // ---- State ----

        [Test]
        public void State_SurvivesJsonInTheMiddleOfARebuttal()
        {
            var session = Bet("cook", "note12", new[] { "room3", "room12" });
            session.AnnounceQuestion();
            Solve(session, "note1", "note8");
            var json = JsonUtility.ToJson(session.State);
            var copy = JsonUtility.FromJson<InvestigationState>(json);
            Assert.AreEqual(json, JsonUtility.ToJson(copy));
            Assert.AreEqual(3, copy.Version);
            var again = new InvestigationSession(session.Data, new InvestigationConfig(), copy);
            Assert.AreEqual("r1:cook", Asked(again));
            Assert.IsFalse(again.QuestionIsNew);
            Assert.IsFalse(again.TryPresent("note1", out _));
            Assert.IsFalse(again.TryPresent("note8", out _));
            Assert.AreEqual("", Rest(again));
            Assert.AreEqual(RebuttalOutcome.Solved, Present(again, "note4"));

            // Nothing chosen at all is not a choice of nothing.
            copy = JsonUtility.FromJson<InvestigationState>(JsonUtility.ToJson(At("room2").State));
            again = new InvestigationSession(session.Data, new InvestigationConfig(), copy);
            Assert.IsNull(again.Asked);
            Assert.IsNull(again.NextWaiting());
            Assert.IsFalse(again.Won);
            Assert.IsFalse(DeductionRules.IsComplete(again.Data, copy));
        }

        // ---- Local chapter ----

        private static InvestigationData LocalChapter()
        {
            var content = InvestigationContent.LocalContentProvider?.Invoke();
            if (content == null) Assert.Ignore("비공개 챕터 데이터가 없어 검사하지 않았습니다.");
            var report = new VnReport();
            var data = content.Load(report);
            Assert.IsNotNull(data, "로컬 챕터를 불러올 수 없습니다.");
            return data;
        }

        [Test]
        public void LocalChapter_HasTheAgreedNumbers()
        {
            var data = LocalChapter();
            int[] counts =
            {
                data.Rebuttals.Count(r => r.Normal), data.Rebuttals.Count(r => !r.Normal), data.Places.Count, data.Memos.Count, data.Contradictions.Count,
                data.MaxIncense, data.BetLose, data.People.Count(p => p.Suspect), DeductionRules.PlacesNeeded(data)
            };
            CollectionAssert.AreEqual(ExpectedNumbers().Take(counts.Length), counts);
        }

        /// <summary>The numbers the planners gave, then the number of ways to choose the places. They stay out of the public files.</summary>
        private static List<int> ExpectedNumbers()
        {
            const string file = "_private/investigation/chapter01/expected_deduction_numbers.txt";
            if (!File.Exists(file)) Assert.Ignore("비공개 예상 값이 없어 검사하지 않았습니다.");
            return File.ReadAllText(file).Split(',').Select(int.Parse).ToList();
        }

        [Test]
        public void LocalChapter_EveryChoiceOfPlacesLeadsToOneVictory() => CheckEveryChoiceOfPlaces(LocalChapter(), ExpectedNumbers().Last());

        /// <summary>Whole games. The expected results were worked out from the original tables by another program.</summary>
        [Test]
        public void LocalChapter_FollowsTheExpectedGames([Values("win", "full", "mistakes", "miss", "defeat")] string route)
        {
            var file = $"_private/investigation/chapter01/expected_deduction_{route}.csv";
            var data = LocalChapter();
            if (!File.Exists(file)) Assert.Ignore("비공개 예상 진행이 없어 검사하지 않았습니다.");
            var session = new InvestigationSession(data, new InvestigationConfig());
            foreach (var line in File.ReadAllLines(file).Skip(1))
            {
                var row = line.Split(',');
                var scenes = Act(session, row[0], row[1]);
                Assert.AreEqual(row[3], scenes == null ? "refused" : string.Join(" ", scenes), line);
                Assert.AreEqual((row[2], row[4], row[5]), (session.State.Memos.Count.ToString(), session.State.Incense.ToString(), session.State.Solved.Count.ToString()), line);
                if (row.Length < 8) continue;
                Assert.AreEqual(row[6], Asked(session) ?? "", line);
                // Announced where the screen does it: when the demon is faced again.
                var faced = scenes != null && row[0] != "retreat" && row[0] != "accuse" && row[0] != "motive" && row[0] != "place" && session.Dueling;
                Assert.AreEqual(row[7], faced && session.QuestionIsNew && session.Asked.Value.Rebuttal.Stage == RebuttalStage.Where
                    ? DeductionRules.PlaceNumber(data, session.State) + ":" + session.Asked.Value.Target : "", line);
                if (faced) session.AnnounceQuestion();
            }
            Assert.AreEqual((route == "win" || route == "full" || route == "mistakes", route == "defeat"), (session.Won, session.Defeated));
        }

        /// <summary>One row of an expected game with everything that is told after it, or null when it is refused.</summary>
        private static List<string> Act(InvestigationSession session, string action, string target)
        {
            IReadOnlyList<string> scenes = Array.Empty<string>();
            var pair = target.Split('+');
            RebuttalResult result = default;
            bool done;
            switch (action)
            {
                case "move": done = session.TryMove(target, out var move) && (scenes = move.Scenes) != null; break;
                case "contradict": done = session.TryContradict(pair[0], pair[1], out var verdict) && (scenes = verdict.Scenes) != null; break;
                case "examine": done = session.TryExamine(target, out scenes); break;
                case "question": done = session.TryAsk(target, out scenes); break;
                case "accuse": done = session.TryAccuse(target, out scenes); break;
                case "motive": done = session.TryChooseMotive(target); break;
                case "place": done = session.TryTogglePlace(target); break;
                case "bet": done = session.TryBet(out _); break;
                case "present": done = session.TryPresent(target, out result) && (scenes = result.Scenes) != null; break;
                case "concede": done = session.TryConcede(out result) && (scenes = result.Scenes) != null; break;
                case "retreat": done = session.TryRetreat(out result) && (scenes = result.Scenes) != null; break;
                default: done = session.TryTalk(target, (Approach)Enum.Parse(typeof(Approach), action, true), out scenes); break;
            }
            if (!done) return null;
            var played = new List<string>();
            void Tell(IReadOnlyList<string> what)
            {
                played.AddRange(what);
                Play(session, what);
            }
            Tell(scenes);
            if (action == "move")
                while (session.NextAnswer() is IReadOnlyList<string> answer) Tell(answer);
            if (action == "bet" || action == "present" || action == "retreat")
            {
                while (session.NextWaiting() is IReadOnlyList<string> waiting) Tell(waiting);
                Tell(session.EndingLeft);
            }
            return played;
        }

        [Test]
        public void LocalChapter_TheMissSpeaksPolitelyOnlyAfterTheName()
        {
            var data = LocalChapter();
            var state = InvestigationRules.NewState(data, new InvestigationConfig());
            Assert.IsNotEmpty(data.LineVariants);
            foreach (var line in data.LineVariants) Assert.IsNull(InvestigationRules.Variant(data, state, line.TextId));
            state.PlayedScenes.Add(data.RevealScene);
            foreach (var line in data.LineVariants)
            {
                var variant = InvestigationRules.Variant(data, state, line.TextId);
                Assert.AreSame(line, variant);
                Assert.AreNotEqual(data.PlaceSpeaker, variant.Speaker);
            }
            // Exactly the lines the demon says in that one scene.
            var miss = data.Calls.Single(c => c.Action == CallAction.Progress && c.Key == CallAction.Miss).Scene;
            var said = data.Scenario.AllGroups.Where(g => g.Scene.Id == miss && g.Say != null).Select(g => g.Say).ToList();
            var speakers = said.Where(s => data.LineVariants.Any(v => v.TextId == s.TextId)).Select(s => s.Speaker).Distinct().ToList();
            Assert.AreEqual(1, speakers.Count);
            CollectionAssert.AreEquivalent(said.Where(s => s.Speaker == speakers[0]).Select(s => s.TextId), data.LineVariants.Select(v => v.TextId));
        }
    }
}
