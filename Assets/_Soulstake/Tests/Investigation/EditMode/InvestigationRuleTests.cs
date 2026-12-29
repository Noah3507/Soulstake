using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Soulstake.Investigation.Tests
{
    public class InvestigationRuleTests
    {
        private static InvestigationSession New(System.Action<InvestigationState> change = null, InvestigationConfig config = null) =>
            InvestigationTestData.Session(change, config);

        private static MoveResult Move(InvestigationSession session, string to)
        {
            Assert.IsTrue(session.TryMove(to, out var move), to);
            return move;
        }

        private static void Finish(InvestigationSession session, MoveResult move)
        {
            session.BeginScenes(move.Scenes, false);
            session.EndScenes(move.Scenes, false);
        }

        [Test]
        public void NewGame_StartsWithTheGivenState()
        {
            var state = New().State;
            Assert.AreEqual("sample", state.Chapter);
            Assert.AreEqual("room2", state.Detective);
            Assert.AreEqual("room10", state.Shadow);
            Assert.AreEqual(8, state.Incense);
            CollectionAssert.AreEqual(new[] { "note1", "note5" }, state.Memos);
            CollectionAssert.AreEqual(new[] { "room2" }, state.Visited);
            Assert.IsEmpty(state.PlayedScenes);
            Assert.IsEmpty(New(null, new InvestigationConfig { StartCountsAsVisited = false }).State.Visited);
        }

        [TestCase("room2")]
        [TestCase("room8")]
        [TestCase("room10")]
        [TestCase("nowhere")]
        [TestCase(null)]
        public void Move_ToAPlaceThatIsNotNext_ChangesNothing(string to)
        {
            var session = New();
            var before = JsonUtility.ToJson(session.State);
            Assert.IsFalse(session.TryMove(to, out _));
            Assert.AreEqual(before, JsonUtility.ToJson(session.State));
            Assert.IsNull(session.LastMove);
        }

        [Test]
        public void Move_CostsNoIncenseAndGivesNoMemo()
        {
            var session = New();
            Finish(session, Move(session, "room5"));
            Move(session, "room2");
            Assert.AreEqual(8, session.State.Incense);
            Assert.AreEqual(2, session.State.Memos.Count);
            CollectionAssert.AreEqual(new[] { "room2", "room5" }, session.State.Visited);
        }

        [TestCase("room2", "room5", "room2", "room2", ShadowMove.Rested)]
        [TestCase("room2", "room5", "room5", "room5", ShadowMove.Met)]
        [TestCase("room2", "room3", "room10", "room8", ShadowMove.Followed)]
        [TestCase("room5", "room2", "room3", "room2", ShadowMove.Followed)]
        // Two ways of the same length: 5 comes before 12, although "room12" sorts first as text.
        [TestCase("room10", "room8", "room2", "room5", ShadowMove.Followed)]
        [TestCase("room3", "room2", "room8", "room5", ShadowMove.Followed)]
        public void Shadow_FollowsItsRule(string from, string to, string shadow, string expected, ShadowMove rule)
        {
            var session = New(s => { s.Detective = from; s.Shadow = shadow; });
            var move = Move(session, to);
            Assert.AreEqual(rule, move.Shadow);
            Assert.AreEqual(expected, move.ShadowTo);
            Assert.AreEqual(expected, session.State.Shadow);
            Assert.AreEqual(expected == to, session.State.SamePlace);
        }

        [Test]
        public void Shadow_RulesHoldEverywhere() => CheckShadowEverywhere(InvestigationTestData.Load());

        internal static void CheckShadowEverywhere(InvestigationData data)
        {
            foreach (var from in data.Places)
                foreach (var to in from.Neighbours)
                    foreach (var shadow in data.Places.Select(p => p.Id))
                    {
                        var rule = InvestigationRules.MoveShadow(data, from.Id, to, shadow, out var next);
                        var name = $"{from.Id} > {to}, {shadow}";
                        if (shadow == from.Id || shadow == to)
                        {
                            Assert.AreEqual(shadow, next, name);
                            Assert.AreEqual(shadow == from.Id ? ShadowMove.Rested : ShadowMove.Met, rule, name);
                            continue;
                        }
                        CollectionAssert.Contains(data.FindPlace(shadow).Neighbours, next, name);
                        Assert.AreEqual(InvestigationRules.Distance(data, shadow, to) - 1, InvestigationRules.Distance(data, next, to), name);
                    }
        }

        [Test]
        public void FirstVisit_PlaysItsScenesInOrderAndOnlyOnce()
        {
            var session = New(s => s.Detective = "room5");
            var move = Move(session, "room8");
            CollectionAssert.AreEqual(new[] { "s_see_room8", "s_see_room8b" }, move.Scenes);
            Finish(session, move);
            Move(session, "room5");
            Finish(session, session.LastMove.Value);
            Assert.IsEmpty(Move(session, "room8").Scenes);
        }

        [Test]
        public void SpecialTalk_NeedsTheVisitsFromBeforeTheMove()
        {
            var session = New(s =>
            {
                s.Visited.Add("room5");
                s.Memos.Add("note4");
            });
            Assert.IsEmpty(Move(session, "room3").Scenes, "The third place is reached by this move, so it does not count yet.");
            CollectionAssert.AreEqual(new[] { "s_talk" }, Move(session, "room2").Scenes);
            Finish(session, session.LastMove.Value);
            Assert.IsEmpty(Move(session, "room3").Scenes, "Only once.");
        }

        [Test]
        public void SpecialTalk_ChecksEveryConditionGroup()
        {
            string At3(params string[] memos) => string.Join(" ", Move(New(s => { s.Visited.AddRange(new[] { "room5", "room8" }); s.Memos.AddRange(memos); }), "room3").Scenes);
            Assert.AreEqual("", At3());
            Assert.AreEqual("", At3("note2"));
            Assert.AreEqual("s_talk", At3("note4"));
            Assert.AreEqual("s_talk s_talk_after", At3("note4", "note2"));
            Assert.AreEqual("s_talk s_talk_after", At3("note4", "note3"));
        }

        [Test]
        public void SpecialTalk_WaitsForTheFirstVisitUnlessConfigured()
        {
            void Ready(InvestigationState s)
            {
                s.Memos.AddRange(new[] { "note4", "note2" });
                s.Visited.AddRange(new[] { "room3", "room12" });
            }
            var session = New(Ready);
            CollectionAssert.AreEqual(new[] { "s_see_room5" }, Move(session, "room5").Scenes);
            Finish(session, session.LastMove.Value);
            CollectionAssert.AreEqual(new[] { "s_talk", "s_talk_after" }, Move(session, "room2").Scenes);

            // A first visit that cannot play does not hold the talk up.
            var broken = New(Ready);
            broken.BeginScenes(Move(broken, "room5").Scenes, false);
            broken.EndScenes(new string[0], true);
            broken.State.PlayedScenes.Add("s_talk");
            Move(broken, "room2");
            broken.State.PlayedScenes.Remove("s_talk");
            CollectionAssert.AreEqual(new[] { "s_talk", "s_talk_after" }, Move(broken, "room5").Scenes);

            var both = New(Ready, new InvestigationConfig { TalkWaitsForFirstVisit = false });
            CollectionAssert.AreEqual(new[] { "s_see_room5", "s_talk", "s_talk_after" }, Move(both, "room5").Scenes);
        }

        [Test]
        public void Scenes_CancelledMayPlayAgain_BrokenMayNot()
        {
            var session = New(s => s.Detective = "room5");
            session.BeginScenes(Move(session, "room8").Scenes, false);
            Assert.IsFalse(session.TryMove("room5", out _), "No moves while scenes play.");
            session.EndScenes(new[] { "s_see_room8" }, false);
            Finish(session, Move(session, "room5"));
            var again = Move(session, "room8");
            CollectionAssert.AreEqual(new[] { "s_see_room8b" }, again.Scenes, "The finished part is not repeated.");
            session.BeginScenes(again.Scenes, false);
            session.EndScenes(new string[0], true);
            Move(session, "room5");
            Assert.IsEmpty(Move(session, "room8").Scenes);
            CollectionAssert.DoesNotContain(session.State.PlayedScenes, "s_see_room8b");
        }

        [Test]
        public void DemonLines_FirstThenByUrgencyThenAround()
        {
            var session = New(s => { s.Detective = "room8"; s.Incense = 5; });
            string Next() => session.NextDemonLine().Text;
            Assert.AreEqual("처음 묻는구나.", Next());
            var expected = new[] { "향이 반쯤 남았다.", "책 냄새가 난다.", "쪽지가 몇 장 없구나.", "발밑을 보아라.", "바람이 분다." };
            foreach (var line in expected.Concat(expected)) Assert.AreEqual(line, Next());
            session.State.Incense = 2;
            Assert.AreEqual("향이 거의 다 탔다.", Next(), "A new situation starts from the top.");
        }

        [TestCase(8, 7, "few")]
        [TestCase(8, 8, null)]
        [TestCase(8, 18, "many")]
        [TestCase(6, 8, null)]
        [TestCase(5, 8, "half")]
        [TestCase(3, 8, "half")]
        [TestCase(2, 8, "low")]
        public void DemonLines_Thresholds(int incense, int memos, string key)
        {
            var session = New(s =>
            {
                s.Incense = incense;
                s.Memos = Enumerable.Repeat("note1", memos).ToList();
            });
            var keys = InvestigationRules.DemonLines(session.Data, session.State, session.Config).Select(l => l.Key).Where(k => k != "any");
            CollectionAssert.AreEqual(key == null ? new string[0] : new[] { key }, keys);
        }

        [Test]
        public void State_SurvivesJson()
        {
            var session = New();
            session.BeginScenes(Move(session, "room5").Scenes, true);
            session.SetScenePosition(0, 2);
            var json = JsonUtility.ToJson(session.State);
            var copy = JsonUtility.FromJson<InvestigationState>(json);
            Assert.AreEqual(json, JsonUtility.ToJson(copy));
            Assert.AreEqual("s_see_room5", copy.Request.Scenes.Single());
            Assert.IsTrue(copy.Request.ReturnToDemonView);
            CollectionAssert.AreEqual(session.State.Visited, copy.Visited);
        }
    }
}
