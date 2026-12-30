using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Soulstake.Investigation.Tests
{
    /// <summary>Searching, talking, questioning and the notebook, without a screen.</summary>
    public class InvestigationActionTests
    {
        private static InvestigationSession At(string place, Action<InvestigationState> change = null) =>
            InvestigationTestData.Session(s => { s.Detective = place; change?.Invoke(s); });

        private static string Examine(InvestigationSession session, string spot) => session.TryExamine(spot, out var scenes) ? string.Join(" ", scenes) : null;
        private static string Ask(InvestigationSession session, string person) => session.TryAsk(person, out var scenes) ? string.Join(" ", scenes) : null;
        private static string Talk(InvestigationSession session, string person, Approach approach) =>
            session.TryTalk(person, approach, out var scenes) ? string.Join(" ", scenes) : null;
        private static string Reason(InvestigationSession session, string person) =>
            InvestigationText.Reason(session.Data, session.State, session.Data.FindPerson(person));
        private static ApproachBlock Block(InvestigationSession session, string person, Approach approach) =>
            InvestigationRules.CanTalk(session.Data, session.State, session.Data.FindPerson(person), approach);
        private static int Favor(InvestigationSession session, string person) => InvestigationRules.Favor(session.State, person);

        /// <summary>Runs something that must be refused and checks that it left no trace.</summary>
        private static void Refused(InvestigationSession session, Func<InvestigationSession, string> action)
        {
            var before = JsonUtility.ToJson(session.State);
            Assert.IsNull(action(session));
            Assert.AreEqual(before, JsonUtility.ToJson(session.State));
        }

        // ---- Searching ----

        [Test]
        public void Examine_GivesItsMemoOnce_AndPlaysEveryTime()
        {
            var session = At("room10");
            Assert.AreEqual("s_found", Examine(session, "room10_1"));
            CollectionAssert.AreEqual(new[] { "note1", "note5", "note4" }, session.State.Memos);
            Assert.AreEqual("s_found", Examine(session, "room10_1"));
            CollectionAssert.AreEqual(new[] { "note1", "note5", "note4" }, session.State.Memos);
            Assert.AreEqual("s_bell", Examine(session, "room10_2"));
            Assert.AreEqual(3, session.State.Memos.Count, "This one holds nothing.");
            CollectionAssert.AreEqual(new[] { "room10_1", "room10_2" }, session.State.Examined);
        }

        [Test]
        public void Examine_AgainAfterMoreIsKnown_PlaysMore()
        {
            var session = At("room3");
            Assert.AreEqual("s_shelf", Examine(session, "room3_2"));
            session.State.Memos.Add("note2");
            Assert.AreEqual("s_shelf s_shelf_more", Examine(session, "room3_2"));
            session.State.Examined.Add("room5_1");
            Assert.AreEqual("s_shelf_soil s_shelf_more", Examine(session, "room3_2"));
        }

        [TestCase("room5_1")]
        [TestCase("room10_9")]
        [TestCase("")]
        [TestCase(null)]
        public void Examine_AnythingThatIsNotHere_ChangesNothing(string spot) => Refused(At("room10"), s => Examine(s, spot));

        [Test]
        public void Actions_AreRefusedWhileScenesPlay()
        {
            var session = At("room5", s => s.Examined.Add("room5_1"));
            session.BeginScenes(new[] { "s_pot" }, false, true);
            Assert.IsTrue(session.State.Request.ReturnToSearch);
            Refused(session, s => Examine(s, "room5_1"));
            Refused(session, s => Talk(s, "gardener", Approach.Ask));
            Refused(session, s => Ask(s, "gardener"));
            session.EndScenes(new[] { "s_pot" }, false);
            Assert.IsNotNull(Ask(session, "gardener"));
        }

        // ---- Talking ----

        [Test]
        public void FittingApproach_RaisesFavorUpToTheLimit_EvenTheSameOne()
        {
            var session = At("room5");
            Assert.AreEqual("s_way_ask s_gardener1", Talk(session, "gardener", Approach.Ask));
            Assert.AreEqual(1, Favor(session, "gardener"));
            Assert.AreEqual("s_way_ask s_gardener2", Talk(session, "gardener", Approach.Ask));
            Assert.AreEqual(2, Favor(session, "gardener"));
            foreach (Approach approach in Enum.GetValues(typeof(Approach)))
            {
                Assert.AreEqual(ApproachBlock.FullFavor, Block(session, "gardener", approach));
                Refused(session, s => Talk(s, "gardener", approach));
            }
            Assert.AreEqual(0, Favor(session, "cook"));
            CollectionAssert.AreEqual(new[] { "gardener:ask" }, session.State.Tried);
        }

        [Test]
        public void OtherApproach_ChangesNoFavor_AndMayBeRepeated()
        {
            var session = At("room5");
            for (var i = 0; i < 2; i++) Assert.AreEqual("s_way_listen s_gardener_no", Talk(session, "gardener", Approach.Listen));
            Assert.AreEqual(0, Favor(session, "gardener"));
            Assert.IsEmpty(session.State.Favor);
            CollectionAssert.AreEqual(new[] { "gardener:listen" }, session.State.Tried);
        }

        [Test]
        public void AnswerWithoutApproachLine_StartsAtOnce()
        {
            var session = At("room12");
            Assert.AreEqual("s_cook1", Talk(session, "cook", Approach.Listen));
            Assert.AreEqual("s_way_listen s_cook2 s_cook2_salt", Talk(session, "cook", Approach.Listen));
        }

        [Test]
        public void Recall_NeedsAMemoFromOrAboutThePerson()
        {
            var session = At("room12");
            Assert.AreEqual(ApproachBlock.NothingToRecall, Block(session, "cook", Approach.Recall));
            Refused(session, s => Talk(s, "cook", Approach.Recall));
            Assert.AreEqual(ApproachBlock.None, Block(session, "gardener", Approach.Recall), "A memo from the beginning is about him.");
            session.State.Memos.Add("note11");
            Assert.AreEqual(ApproachBlock.None, Block(session, "cook", Approach.Recall), "About the cook.");
            session.State.Memos.Remove("note11");
            session.State.Memos.Add("note8");
            Assert.AreEqual(ApproachBlock.None, Block(session, "cook", Approach.Recall), "Said by the cook.");
            session.State.Memos.Remove("note8");
            session.State.Memos.Add("note4");
            Assert.AreEqual(ApproachBlock.NothingToRecall, Block(session, "cook", Approach.Recall));
        }

        [TestCase("postman")]
        [TestCase("cook")]
        [TestCase("nobody")]
        [TestCase(null)]
        public void Talk_WithSomeoneWithoutFavorOrSomewhereElse_ChangesNothing(string person) => Refused(At("room5"), s => Talk(s, person, Approach.Listen));

        // ---- Questioning ----

        [Test]
        public void Testimonies_ComeInOrder_AndTheReasonsInTheirs()
        {
            var session = At("room5");
            Assert.IsNull(Reason(session, "gardener"));
            Assert.AreEqual("s_note2", Ask(session, "gardener"));
            StringAssert.Contains("호감도 1 필요", Reason(session, "gardener"));
            Refused(session, s => Ask(s, "gardener"));
            Talk(session, "gardener", Approach.Share);
            Assert.AreEqual("s_note6", Ask(session, "gardener"));
            // The last one needs both. Favor is asked first.
            StringAssert.Contains("호감도 2 필요", Reason(session, "gardener"));
            session.State.Solved.Add("note3");
            StringAssert.Contains("호감도 2 필요", Reason(session, "gardener"));
            session.State.Solved.Clear();
            Talk(session, "gardener", Approach.Share);
            Assert.AreEqual(InvestigationText.Hiding, Reason(session, "gardener"));
            Refused(session, s => Ask(s, "gardener"));
            session.State.Solved.Add("note3");
            Assert.AreEqual("s_note7", Ask(session, "gardener"));
            Assert.AreEqual(InvestigationText.NothingLeft, Reason(session, "gardener"));
            Refused(session, s => Ask(s, "gardener"));
            CollectionAssert.AreEqual(new[] { "note1", "note5", "note2", "note6", "note7" }, session.State.Memos);
        }

        [Test]
        public void Testimony_NeedsEveryMemo()
        {
            var session = At("room12", s => s.Favor.Add(new PersonFavor { Person = "cook", Value = 1 }));
            Assert.AreEqual("s_note3", Ask(session, "cook"));
            Assert.AreEqual(InvestigationText.Hiding, Reason(session, "cook"));
            session.State.Memos.Add("note2");
            Assert.AreEqual(InvestigationText.Hiding, Reason(session, "cook"));
            session.State.Memos.Add("note6");
            Assert.AreEqual("s_note8", Ask(session, "cook"));
        }

        [Test]
        public void Testimony_AlreadyOwned_IsNeitherRepeatedNorBlocksTheOthers()
        {
            var session = At("room5", s => s.Memos.Add("note6"));
            Assert.AreEqual(2, InvestigationRules.TestimoniesLeft(session.State, session.Data.FindPerson("gardener")));
            Assert.AreEqual("s_note2", Ask(session, "gardener"));
            Assert.AreEqual("note7", InvestigationRules.NextTestimony(session.Data, session.State, session.Data.FindPerson("gardener")).Id);
            Assert.AreEqual(1, session.State.Memos.Count(m => m == "note6"));
        }

        [TestCase("cook")]
        [TestCase("nobody")]
        [TestCase(null)]
        public void Ask_SomeoneWhoIsNotHere_ChangesNothing(string person) => Refused(At("room5"), s => Ask(s, person));

        // ---- Scenes that cannot play ----

        [Test]
        public void MissingOrEmptyScenes_GiveNothing()
        {
            foreach (var remove in new[] { false, true })
            {
                var session = At("room10");
                if (remove) session.Data.Calls.RemoveAll(c => c.Key == "room10_1");
                else session.Data.Calls.First(c => c.Key == "room10_1").Scene = "s_none";
                Refused(session, s => Examine(s, "room10_1"));
                Assert.IsNotNull(session.Problem);
                Assert.IsNotNull(Examine(session, "room10_2"));
                Assert.IsNull(session.Problem);
            }
            var talk = At("room5");
            talk.Data.Calls.RemoveAll(c => c.Action == CallAction.Refusal);
            Refused(talk, s => Talk(s, "gardener", Approach.Listen));
            Assert.IsNotNull(talk.Problem, "The approach line alone is no answer.");
            var ask = At("room5");
            ask.Data.Calls.First(c => c.Key == "note2").Scene = "s_none";
            Refused(ask, s => Ask(s, "gardener"));
        }

        [Test]
        public void SceneThatBroke_IsLeftOutNextTime()
        {
            var session = At("room3", s => s.Memos.Add("note2"));
            Assert.IsTrue(session.TryExamine("room3_2", out var scenes));
            session.BeginScenes(scenes, false, true);
            session.EndScenes(new string[0], true);
            Assert.AreEqual("s_shelf_more", Examine(session, "room3_2"));
        }

        [Test]
        public void BrokenAnswer_IsNotReplacedByTheApproachLineAlone()
        {
            foreach (var approach in new[] { Approach.Listen, Approach.Ask })
            {
                var session = At("room5");
                Assert.IsTrue(session.TryTalk("gardener", approach, out var scenes));
                session.BeginScenes(scenes, false);
                session.EndScenes(scenes.Take(1).ToList(), true);
                // The same answer again.
                session.State.Favor.Clear();
                Refused(session, s => Talk(s, "gardener", approach));
                Assert.IsNotNull(session.Problem);
            }
        }

        // ---- Conditions ----

        [Test]
        public void ConvertedCalls_MatchTheOriginalExpressionsInEveryState()
        {
            // The expressions of the sample call table, written out once more by hand.
            var data = InvestigationTestData.Load();
            for (var bits = 0; bits < 32; bits++)
            {
                bool note2 = (bits & 1) > 0, note3 = (bits & 2) > 0, pot = (bits & 4) > 0, shelf = (bits & 8) > 0, bell = (bits & 16) > 0;
                var state = new InvestigationState();
                if (note2) state.Memos.Add("note2");
                if (note3) state.Memos.Add("note3");
                if (pot) state.Examined.Add("room5_1");
                if (shelf) state.Examined.Add("room3_2");
                if (bell) state.PlayedScenes.Add("s_gardener1_bell");
                void Same(string action, string key, params string[] expected) =>
                    CollectionAssert.AreEqual(expected.Where(s => s != null), InvestigationRules.Scenes(data, state, action, key), $"{key} {bits}");
                Same(CallAction.Examine, "room3_2", pot ? "s_shelf_soil" : "s_shelf", note2 ? "s_shelf_more" : null);
                Same(CallAction.Testimony, "note6", "s_note6", shelf ? "s_note6_shelf" : null);
                Same(CallAction.Talk, "gardener +1", note3 && !bell ? "s_gardener1_bell" : "s_gardener1");
            }
        }

        [Test]
        public void EveryAction_AlwaysHasSomethingToPlay() => CheckNothingIsEverEmpty(InvestigationTestData.Load());

        /// <summary>Tries every combination of the conditions of each call.</summary>
        internal static void CheckNothingIsEverEmpty(InvestigationData data)
        {
            var actions = new[] { CallAction.Examine, CallAction.Testimony, CallAction.Talk, CallAction.Refusal, CallAction.Approach };
            foreach (var call in data.Calls.Where(c => actions.Contains(c.Action)).GroupBy(c => (c.Action, c.Key)))
            {
                var conditions = call.SelectMany(c => c.All.Concat(c.Any)).GroupBy(c => (c.Kind, c.Id)).Select(g => g.Key).ToList();
                for (var bits = 0; bits < 1 << conditions.Count; bits++)
                {
                    var state = new InvestigationState();
                    for (var i = 0; i < conditions.Count; i++)
                        if ((bits >> i & 1) > 0)
                            (conditions[i].Kind == CallConditionKind.HasMemo ? state.Memos : conditions[i].Kind == CallConditionKind.ExaminedSpot ? state.Examined : state.PlayedScenes).Add(conditions[i].Id);
                    Assert.IsNotEmpty(InvestigationRules.Scenes(data, state, call.Key.Action, call.Key.Key), call.Key.ToString());
                }
            }
        }

        [Test]
        public void NormalPlay_ReachesEverythingButTheLockedMemos() => CheckReachableMemos(InvestigationTestData.Load());

        /// <summary>Does everything everywhere until nothing new comes, and expects all memos but those of later steps.</summary>
        internal static void CheckReachableMemos(InvestigationData data)
        {
            var session = new InvestigationSession(data, new InvestigationConfig());
            bool Played(bool done, IReadOnlyList<string> scenes)
            {
                if (!done) return false;
                session.BeginScenes(scenes, false);
                session.EndScenes(scenes, false);
                return true;
            }
            for (var before = -1; before != session.State.Memos.Count + session.State.Favor.Sum(f => f.Value);)
            {
                before = session.State.Memos.Count + session.State.Favor.Sum(f => f.Value);
                foreach (var place in data.Places)
                {
                    session.State.Detective = place.Id;
                    foreach (var spot in data.Spots.Where(s => s.PlaceId == place.Id)) Assert.IsTrue(Played(session.TryExamine(spot.Id, out var scenes), scenes), spot.Id);
                    foreach (var person in data.People.Where(p => p.PlaceId == place.Id))
                    {
                        while (Played(session.TryAsk(person.Id, out var scenes), scenes)) { }
                        foreach (var approach in person.Likes) Played(session.TryTalk(person.Id, approach, out var scenes), scenes);
                    }
                }
            }
            // A locked testimony also holds back those after it.
            // Then every contradiction as well, and nothing but the memo of a rebuttal is left.
            var locked = data.Memos.Where(m => m.Source == MemoSource.Rebuttal).Select(m => m.Id)
                .Concat(data.People.SelectMany(p => p.Testimonies.SkipWhile(t => data.FindMemo(t).NeedsSolved.Length == 0))).ToList();
            Assert.IsNotEmpty(locked);
            CollectionAssert.AreEquivalent(data.Memos.Select(m => m.Id).Except(locked), session.State.Memos);
            Assert.IsEmpty(session.State.Solved);
            Assert.IsTrue(data.People.Where(p => p.HasFavor).All(p => InvestigationRules.Favor(session.State, p.Id) == data.MaxFavor));
            for (var before = -1; before != session.State.Memos.Count + session.State.Solved.Count;)
            {
                before = session.State.Memos.Count + session.State.Solved.Count;
                foreach (var c in data.Contradictions)
                    if (session.TryContradict(c.Claim, c.Proof, out var verdict))
                    {
                        Assert.IsTrue(verdict.Correct);
                        if (verdict.Scenes.Count > 0) Assert.IsTrue(Played(true, verdict.Scenes));
                    }
                foreach (var person in data.People)
                {
                    session.State.Detective = person.PlaceId;
                    while (Played(session.TryAsk(person.Id, out var scenes), scenes)) { }
                    while (session.NextAnswer() is IReadOnlyList<string> answer) Assert.IsTrue(Played(true, answer));
                }
            }
            CollectionAssert.AreEquivalent(data.Memos.Where(m => m.Source != MemoSource.Rebuttal).Select(m => m.Id), session.State.Memos);
            CollectionAssert.AreEquivalent(data.Contradictions.Select(c => c.Claim), session.State.Solved);
            Assert.IsEmpty(session.WaitingAnswers);
            Assert.AreEqual(data.MaxIncense, session.State.Incense);
        }

        // ---- State and notebook ----

        [Test]
        public void State_WithEveryNewField_SurvivesJson()
        {
            var session = At("room5", s => s.Solved.Add("note3"));
            Talk(session, "gardener", Approach.Ask);
            Talk(session, "gardener", Approach.Listen);
            Assert.IsTrue(session.TryExamine("room5_1", out var scenes));
            session.BeginScenes(scenes, false, true);
            var json = JsonUtility.ToJson(session.State);
            var copy = JsonUtility.FromJson<InvestigationState>(json);
            Assert.AreEqual(json, JsonUtility.ToJson(copy));
            Assert.AreEqual(2, copy.Version);
            Assert.AreEqual(1, InvestigationRules.Favor(copy, "gardener"));
            CollectionAssert.AreEqual(new[] { "room5_1" }, copy.Examined);
            CollectionAssert.AreEqual(new[] { "gardener:ask", "gardener:listen" }, copy.Tried);
            CollectionAssert.AreEqual(new[] { "note3" }, copy.Solved);
            Assert.IsTrue(copy.Request.ReturnToSearch);
        }

        [Test]
        public void Notebook_NewestFirst_FilteredByPlace_AndOnlyReceivedOnesAreNew()
        {
            var session = At("room5");
            string Memos(string place = null) => string.Join(" ", InvestigationRules.OwnedMemos(session.Data, session.State, place).Select(m => m.Id));
            Assert.AreEqual("note5 note1", Memos());
            Assert.IsNull(InvestigationRules.NewestMemo(session.Data, session.State));
            Ask(session, "gardener");
            session.State.Detective = "room10";
            Examine(session, "room10_1");
            Assert.AreEqual("note4 note2 note5 note1", Memos());
            Assert.AreEqual("note2", Memos("room5"));
            Assert.AreEqual("", Memos("room8"));
            Assert.AreEqual("note4", InvestigationRules.NewestMemo(session.Data, session.State));
            Examine(session, "room10_1");
            Assert.AreEqual("note4 note2 note5 note1", Memos());
        }

        [Test]
        public void Notebook_DescribesMemosAndPeople()
        {
            var session = At("room5");
            var data = session.Data;
            Assert.AreEqual("증언 · 정원사 · 온실", InvestigationText.Describe(data, data.FindMemo("note2")));
            Assert.AreEqual("흔적 · 현관", InvestigationText.Describe(data, data.FindMemo("note1")));
            Assert.AreEqual("호감도 0/2 · 남은 증언 3", InvestigationText.Describe(data, session.State, data.FindPerson("gardener")));
            Assert.AreEqual("남은 증언 1", InvestigationText.Describe(data, session.State, data.FindPerson("postman")));
            Assert.AreEqual("호감도 ●○", InvestigationText.Favor(1, 2));
        }
    }
}
