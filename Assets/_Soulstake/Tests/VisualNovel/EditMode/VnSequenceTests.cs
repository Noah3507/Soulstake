using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using static Soulstake.VisualNovel.Tests.VnTestData;

namespace Soulstake.VisualNovel.Tests
{
    /// <summary>What other systems use to play picked scenes: scene lists, step cues and scene collections.</summary>
    public class VnSequenceTests
    {
        private const string ThreeScenes =
            "s1,1,bg,x,cut,,,,0,\ns1,1,bgm,song,,,,,0,\ns1,1,say,,,,a,t1,0,\n" +
            "s2,1,say,,,,b,t2,0,\ns2,2,say,,,,b,t3,0,\ns3,1,say,,,,c,t4,0,";

        private static VnRunner PlayList(string rows, params string[] scenes)
        {
            var runner = new VnRunner(new VnEngineConfig());
            Assert.IsTrue(runner.TryStart(Load(rows), scenes, out var error), error);
            return runner;
        }

        private static void NextLine(VnRunner r)
        {
            r.Run(1.5f);
            Assert.AreEqual(VnAdvance.Advanced, r.Advance());
        }

        [Test]
        public void List_PlaysOnlyTheListedScenesInTheirOrder()
        {
            var scenes = new[] { "s3", "s1" };
            var r = PlayList(ThreeScenes, scenes);
            // The caller may reuse its list.
            scenes[1] = "s2";
            Assert.AreEqual("s3", r.Group.Scene.Id);
            NextLine(r);
            Assert.AreEqual("s1", r.Group.Scene.Id);
            CollectionAssert.AreEqual(new[] { "s3" }, r.CompletedScenes);
            NextLine(r);
            Assert.AreEqual(VnStatus.Completed, r.Status);
            CollectionAssert.AreEqual(new[] { "s3", "s1" }, r.CompletedScenes);
        }

        [Test]
        public void List_KeepsBackgroundMusicAndCoverBetweenScenes()
        {
            var r = PlayList(ThreeScenes.Replace("s1,1,say", "s1,1,screen,,fadeout,0.1,,,0,\ns1,1,say"), "s1", "s2");
            NextLine(r);
            Assert.AreEqual("s2", r.Group.Scene.Id);
            Assert.AreEqual("x", r.State.Background.Id);
            Assert.AreEqual("song", r.State.BgmId);
            Assert.AreEqual(1, r.State.Cover.Value);
        }

        [Test]
        public void List_SeparatesFinishedAndUnfinishedScenesWhenStopped()
        {
            var r = PlayList(ThreeScenes, "s1", "s2", "s3");
            var scenario = r.Scenario;
            NextLine(r);
            NextLine(r);
            Assert.AreEqual(2, r.Group.Step);
            CollectionAssert.AreEqual(new[] { "s1" }, r.CompletedScenes, "재생 중인 장면은 완료가 아니다.");
            r.Cancel();
            Assert.AreEqual(VnStatus.Cancelled, r.Status);
            r.Run(1);
            Assert.IsNull(r.Group);
            Assert.IsTrue(r.TryStart(scenario, new[] { "s2" }, out _));
            Assert.IsEmpty(r.CompletedScenes);
            NextLine(r);
            NextLine(r);
            Assert.AreEqual(VnStatus.Completed, r.Status, "이전 목록이 이어지면 안 된다.");
        }

        [TestCase("")]
        [TestCase("s1,none")]
        [TestCase("s1,s1")]
        public void List_ThatCannotPlay_ChangesNothing(string scenes)
        {
            var r = PlayList(ThreeScenes, "s2");
            var run = r.RunId;
            Assert.IsFalse(r.TryStart(r.Scenario, scenes.Split(',').Where(x => x != "").ToArray(), out var error));
            Assert.IsNotEmpty(error);
            Assert.AreEqual(run, r.RunId);
            Assert.AreEqual("s2", r.Group.Scene.Id);
        }

        [Test]
        public void List_RefusesJumpAndChoice()
        {
            var scenario = Load("s1,1,say,,,,a,t1,0,\ns1,2,jump,s3,,,,,0,\ns2,1,choice,s3,,,,t2,0,\ns3,1,say,,,,c,t4,0,");
            foreach (var scene in new[] { "s1", "s2" })
                StringAssert.Contains("jump", VnRunner.SequenceError(scenario, new[] { "s3", scene }));
        }

        [Test]
        public void Start_WithoutAList_StillEndsWithItsOwnScene()
        {
            var r = Play(ThreeScenes);
            NextLine(r);
            Assert.AreEqual(VnStatus.Completed, r.Status);
            CollectionAssert.AreEqual(new[] { "s1" }, r.CompletedScenes);
        }

        [Test]
        public void Cue_HoldsTheLineUntilTheStagingHasReallyFinished()
        {
            var ready = false;
            var calls = 0;
            var r = new VnRunner(new VnEngineConfig())
            {
                StepCue = g =>
                {
                    if (g.Step != 2) return null;
                    calls++;
                    return () => ready;
                }
            };
            Assert.IsTrue(r.TryStart(Load(ThreeScenes), new[] { "s2" }, out _));
            Assert.AreEqual("t2", r.State.Dialogue.TextId);
            NextLine(r);
            Assert.AreEqual(VnPhase.HoldingDialogue, r.Phase);
            Assert.IsFalse(r.State.Dialogue.Visible, "이전 대사도 새 대사도 보이지 않는다.");
            r.Run(30);
            Assert.AreEqual(VnAdvance.Ignored, r.Advance(), "시간이 지나도 전환이 끝나지 않으면 시작하지 않는다.");
            Assert.AreEqual(VnPhase.HoldingDialogue, r.Phase);
            ready = true;
            r.Run(0.01f);
            Assert.AreEqual("t3", r.State.Dialogue.TextId);
            Assert.IsTrue(r.State.Dialogue.Visible);
            Assert.AreEqual(1, calls);
        }

        [Test]
        public void Cue_AddsToTheHoldOfTheStepItself()
        {
            var r = new VnRunner(new VnEngineConfig()) { StepCue = _ => () => true };
            r.Start(Load("s,1,bg,x,fade,0.5,,,1,\ns,1,say,,,,nar,t1,0,"));
            r.Run(0.3f);
            Assert.AreEqual(VnPhase.HoldingDialogue, r.Phase);
            r.Run(0.3f);
            Assert.AreEqual(VnPhase.Typing, r.Phase);
        }

        [Test]
        public void Cue_IsForgottenOnCancelAndSkippedWhileSeeking()
        {
            var steps = new List<int>();
            var r = new VnRunner(new VnEngineConfig()) { StepCue = g => { steps.Add(g.Step); return () => false; } };
            var scenario = Load("s,1,say,,,,a,t1,0,\ns,2,say,,,,a,t2,0,\ns,3,say,,,,a,t3,0,");
            Assert.IsTrue(r.TrySeek(scenario, scenario.FindGroup("s", 3), null, out _));
            CollectionAssert.AreEqual(new[] { 3 }, steps, "지나친 순번의 연출은 실행하지 않는다.");
            r.Cancel();
            r.StepCue = null;
            r.Start(scenario);
            Assert.AreEqual(VnPhase.Typing, r.Phase, "취소한 재생의 대기가 남으면 안 된다.");
        }

        [Test]
        public void Collection_DropsOnlyTheFlowWarningsOfIndependentScenes()
        {
            VnScenario LoadAs(bool collection, string rows, out VnReport report) => VnScenarioLoader.Load(new VnSourceFiles
            {
                Scenario = Utf8(Header + rows), Strings = Utf8(Strings), Characters = Utf8(Characters), SceneCollection = collection
            }, VnStagingMode.Approved, report = new VnReport());

            Assert.IsNotNull(LoadAs(false, ThreeScenes, out var linear));
            Assert.AreEqual(2, linear.Issues.Count(i => i.Code == "flow.end"));
            Assert.AreEqual(2, linear.Issues.Count(i => i.Code == "flow.unreachable"));
            Assert.IsNotNull(LoadAs(true, ThreeScenes + "\ns3,2,expr,a,smile,,,,0,", out var collected));
            Assert.AreEqual("cast.absent", collected.Issues.Single().Code, "다른 경고는 그대로 남는다.");
            Assert.IsNull(LoadAs(true, ThreeScenes + "\ns3,2,say,,,,a,none,0,", out _));
            Assert.IsNull(LoadAs(true, ThreeScenes + "\ns3,2,jump,s1,,,,,0,", out var jump));
            Assert.IsTrue(jump.Has("flow.collection"));
        }
    }
}
