using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Soulstake.Investigation.Tests
{
    /// <summary>Judging contradictions, the answers to them and the defeat, without a screen.</summary>
    public class InvestigationContradictionTests
    {
        private static readonly string[] Everything = { "note1", "note2", "note3", "note4", "note5", "note6", "note7", "note8", "note9" };

        private static InvestigationSession At(string place, Action<InvestigationState> change = null) => InvestigationTestData.Session(s =>
        {
            s.Detective = place;
            s.Memos = Everything.ToList();
            s.Incense = 5;
            change?.Invoke(s);
        });

        private static string Submit(InvestigationSession session, string claim, string proof) =>
            session.TryContradict(claim, proof, out var verdict) ? string.Join(" ", verdict.Scenes) : null;

        private static void Play(InvestigationSession session, IReadOnlyList<string> scenes)
        {
            session.BeginScenes(scenes, false);
            session.EndScenes(scenes, false);
        }

        private static List<string> Arrive(InvestigationSession session)
        {
            var played = new List<string>();
            while (session.NextAnswer() is IReadOnlyList<string> scenes)
            {
                CollectionAssert.AllItemsAreUnique(scenes);
                played.AddRange(scenes);
                Play(session, scenes);
            }
            return played;
        }

        // ---- Judging ----

        [TestCase("note3", "note3", TestName = "Refused_Same")]
        [TestCase("note4", "note3", TestName = "Refused_TraceAsClaim")]
        [TestCase("note8", "note6", TestName = "Refused_TestimonyAsClaim")]
        [TestCase("note3", "note11", TestName = "Refused_ProofNotOwned")]
        [TestCase("note33", "note4", TestName = "Refused_Unknown")]
        [TestCase(null, "note4", TestName = "Refused_NoClaim")]
        [TestCase("note3", null, TestName = "Refused_NoProof")]
        public void PairThatCannotBeChosen_ChangesNothing(string claim, string proof) => Refused(At("room2"), claim, proof);

        private static void Refused(InvestigationSession session, string claim, string proof)
        {
            var before = JsonUtility.ToJson(session.State);
            Assert.IsNull(Submit(session, claim, proof));
            Assert.AreEqual(before, JsonUtility.ToJson(session.State));
            Assert.IsNull(session.Problem);
        }

        [Test]
        public void ClaimNotOwned_OrSolved_OrWhileScenesPlay_ChangesNothing()
        {
            Refused(At("room2", s => s.Memos.Remove("note3")), "note3", "note4");
            Refused(At("room2", s => s.Solved.Add("note3")), "note3", "note4");
            Refused(At("room2", s => s.Solved.Add("note3")), "note3", "note8");
            var session = At("room2");
            session.BeginScenes(new[] { "s_bell" }, false);
            Refused(session, "note3", "note4");
        }

        [Test]
        public void RightPair_IsSolvedOnceAndRewardedOnce()
        {
            var session = At("room2");
            Assert.AreEqual("s_counter", Submit(session, "note3", "note4"));
            CollectionAssert.AreEqual(new[] { "note3" }, session.State.Solved);
            Assert.AreEqual(6, session.State.Incense);
            CollectionAssert.AreEqual(Everything, session.State.Memos);
            var verdict = session.LastVerdict.Value;
            Assert.AreEqual((true, true, 5, 6, false), (verdict.Correct, verdict.First, verdict.IncenseBefore, verdict.IncenseAfter, verdict.Defeated));
            Refused(session, "note3", "note4");

            Assert.IsTrue(session.TryContradict("note6", "note8", out verdict));
            Assert.IsFalse(verdict.First);
            CollectionAssert.AreEqual(new[] { "note3", "note6" }, session.State.Solved);
        }

        [Test]
        public void SolvedClaim_OpensTheTestimonyAtOnce()
        {
            var session = At("room5", s =>
            {
                s.Memos.Remove("note7");
                s.Favor = new List<PersonFavor> { new PersonFavor { Person = "gardener", Value = 2 } };
            });
            var gardener = session.Data.FindPerson("gardener");
            Assert.AreEqual(TestimonyBlock.Hiding, InvestigationRules.CanAsk(session.Data, session.State, gardener));
            Assert.IsNotNull(Submit(session, "note3", "note4"));
            Assert.AreEqual(TestimonyBlock.None, InvestigationRules.CanAsk(session.Data, session.State, gardener), "Before any scene has played.");
            Assert.IsTrue(session.TryAsk("gardener", out _));
        }

        [Test]
        public void WrongPair_CostsIncenseEveryTime_AndNoMemo()
        {
            var session = At("room2");
            Assert.AreEqual("", Submit(session, "note3", "note8"));
            Assert.AreEqual(3, session.State.Incense);
            Assert.AreEqual("", Submit(session, "note3", "note8"));
            Assert.AreEqual(1, session.State.Incense);
            Assert.IsEmpty(session.State.Solved);
            CollectionAssert.AreEqual(Everything, session.State.Memos);
            Assert.AreEqual((false, false, 3, 1), (session.LastVerdict.Value.Correct, session.LastVerdict.Value.First, session.LastVerdict.Value.IncenseBefore, session.LastVerdict.Value.IncenseAfter));
        }

        [Test]
        public void ClaimNothingContradicts_CanBeAccusedLikeAnyOther()
        {
            var session = At("room2");
            session.Data.Contradictions.RemoveAll(c => c.Claim == "note7");
            Assert.IsTrue(InvestigationRules.CanAccuse(session.Data, session.State, "note7"));
            Assert.AreEqual("", Submit(session, "note7", "note9"));
            Assert.AreEqual(3, session.State.Incense);
        }

        [Test]
        public void SolvedClaim_IsStillAProof()
        {
            var session = At("room2", s => s.Solved.Add("note3"));
            Assert.AreEqual("", Submit(session, "note6", "note3"));
            Assert.AreEqual(3, session.State.Incense);
        }

        [TestCase(8, 8)]
        [TestCase(7, 8)]
        public void Incense_NeverExceedsTheMaximum(int before, int after)
        {
            var session = At("room2", s => s.Incense = before);
            Assert.IsNotNull(Submit(session, "note3", "note4"));
            Assert.AreEqual(after, session.State.Incense);
        }

        // ---- Defeat ----

        [TestCase(2)]
        [TestCase(1)]
        public void NoIncenseLeft_LosesTheGameAndEndsEverything(int incense)
        {
            var session = At("room5", s => s.Incense = incense);
            Assert.IsTrue(session.TryContradict("note3", "note8", out var verdict));
            Assert.AreEqual(0, session.State.Incense);
            Assert.IsTrue(verdict.Defeated);
            CollectionAssert.AreEqual(new[] { "s_defeat" }, verdict.Scenes);
            Assert.IsTrue(session.Defeated);

            Refused(session, "note3", "note4");
            var before = JsonUtility.ToJson(session.State);
            Assert.IsFalse(session.TryMove("room2", out _));
            Assert.IsFalse(session.TryExamine("room5_1", out _));
            Assert.IsFalse(session.TryAsk("gardener", out _));
            Assert.IsFalse(session.TryTalk("gardener", Approach.Ask, out _));
            Assert.AreEqual(before, JsonUtility.ToJson(session.State));
        }

        // ---- Answers ----

        [Test]
        public void SolvedElsewhere_IsPutOffEveryTime_AndAnsweredThere()
        {
            var session = At("room2");
            Assert.AreEqual("s_later", Submit(session, "note6", "note8"));
            Play(session, new[] { "s_later" });
            Assert.AreEqual("s_later", Submit(session, "note7", "note9"), "Not only the first time.");
            Play(session, new[] { "s_later" });
            CollectionAssert.AreEqual(new[] { "note6", "note7" }, session.WaitingAnswers);
            Assert.IsNull(session.NextAnswer(), "Not here.");
            session.State.Detective = "room5";
            CollectionAssert.AreEqual(new[] { "s_key_lie", "s_apology", "s_roof_lie" }, Arrive(session));
            Assert.IsEmpty(session.WaitingAnswers);
        }

        [Test]
        public void SolvedAtThePlace_IsAnsweredAtOnce()
        {
            Assert.AreEqual("s_key_lie s_apology", Submit(At("room5"), "note6", "note8"));
            Assert.AreEqual("s_apology s_roof_lie", Submit(At("room5"), "note7", "note9"));
            Assert.AreEqual("s_roof_lie", Submit(At("room5", s => s.PlayedScenes.Add("s_apology")), "note7", "note9"), "A shared scene plays once.");
        }

        /// <summary>Every order of solving, near or far, broken off after any scene: each scene once, none lost.</summary>
        [Test]
        public void Answers_AreNeverLostOrRepeated([Values] bool swapped, [Values] bool firstFar, [Values] bool secondFar, [Values(0, 1, 2, 3)] int stopAfter)
        {
            var pairs = new[] { ("note6", "note8"), ("note7", "note9") };
            if (swapped) Array.Reverse(pairs);
            var session = At("room2");
            var played = new List<string>();
            var left = stopAfter;
            void PlaySome(IReadOnlyList<string> scenes)
            {
                CollectionAssert.AllItemsAreUnique(scenes);
                var done = scenes.Take(left).ToList();
                left = done.Count == scenes.Count ? left - done.Count : 100;
                session.BeginScenes(scenes, false);
                session.EndScenes(done, false);
                played.AddRange(done);
            }
            for (var i = 0; i < 2; i++)
            {
                session.State.Detective = (i == 0 ? firstFar : secondFar) ? "room2" : "room5";
                Assert.IsTrue(session.TryContradict(pairs[i].Item1, pairs[i].Item2, out var verdict));
                if (session.State.Detective == "room5") PlaySome(verdict.Scenes);
            }
            session.State.Detective = "room5";
            for (var i = 0; i < 5; i++)
                while (session.NextAnswer() is IReadOnlyList<string> scenes) PlaySome(scenes);
            CollectionAssert.AreEquivalent(new[] { "s_key_lie", "s_apology", "s_roof_lie" }, played);
            Assert.IsEmpty(session.WaitingAnswers);
        }

        [Test]
        public void ImmediateAnswerBrokenOff_FollowsAtTheNextPlace()
        {
            var session = At("room2");
            Assert.AreEqual("s_counter", Submit(session, "note3", "note4"));
            session.BeginScenes(new[] { "s_counter" }, false);
            session.EndScenes(Array.Empty<string>(), false);
            session.State.Detective = "room10";
            CollectionAssert.AreEqual(new[] { "s_counter" }, session.NextAnswer());
        }

        [Test]
        public void BrokenAnswer_KeepsTheResult_AndDoesNotBlockTheOthers()
        {
            var session = At("room5");
            Submit(session, "note6", "note8");
            session.BeginScenes(new[] { "s_key_lie", "s_apology" }, false);
            session.EndScenes(Array.Empty<string>(), true);
            CollectionAssert.Contains(session.State.Solved, "note6");
            CollectionAssert.AreEqual(new[] { "s_apology" }, session.NextAnswer());
            CollectionAssert.AreEqual(new[] { "s_apology" }, Arrive(session));
            Assert.AreEqual("s_roof_lie", Submit(session, "note7", "note9"));
        }

        [Test]
        public void Answers_SurviveACopyOfTheState()
        {
            var session = At("room2");
            Submit(session, "note6", "note8");
            var copy = JsonUtility.FromJson<InvestigationState>(JsonUtility.ToJson(session.State));
            copy.Detective = "room5";
            Assert.AreEqual(InvestigationState.CurrentVersion, copy.Version);
            CollectionAssert.AreEqual(new[] { "s_key_lie", "s_apology" }, new InvestigationSession(session.Data, session.Config, copy).NextAnswer());
        }

        // ---- The demon ----

        private static string[] Lines(InvestigationSession session, string key) => session.Data.DemonLines.Where(l => l.Key == key).Select(l => l.Text).ToArray();

        [Test]
        public void MissLines_TakeTurns_AndAreNotRepeatedByAClick()
        {
            var session = At("room2", s => s.DemonHasSpoken = true);
            var miss = Lines(session, "miss");
            Submit(session, "note3", "note8");
            Assert.AreEqual(miss[0], session.SayMissLine());
            Assert.AreNotEqual(miss[0], session.NextDemonLine(), "Not the one just said.");
            session.State.Incense = 8;
            Submit(session, "note3", "note8");
            Assert.AreEqual(miss[1], session.SayMissLine());
            Assert.AreEqual(miss[0], session.SayMissLine());
        }

        [Test]
        public void LinesAboutTheVerdict_ComeFirst_UntilTheNextMove()
        {
            var session = At("room2", s => s.DemonHasSpoken = true);
            Submit(session, "note3", "note4");
            var hit = Lines(session, "hit");
            var count = InvestigationRules.DemonLines(session.Data, session.State, session.Config, "hit").Count;
            var said = Enumerable.Range(0, count).Select(_ => session.NextDemonLine()).ToList();
            Assert.AreEqual(hit[0], said[0], "The most urgent one.");
            CollectionAssert.IsSubsetOf(hit, said);
            Assert.IsTrue(session.TryMove("room3", out _));
            for (var i = 0; i < 12; i++) CollectionAssert.DoesNotContain(hit, session.NextDemonLine());
        }
    }
}
