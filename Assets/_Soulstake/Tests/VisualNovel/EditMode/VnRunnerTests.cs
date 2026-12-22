using System.Linq;
using NUnit.Framework;
using static Soulstake.VisualNovel.Tests.VnTestData;

namespace Soulstake.VisualNovel.Tests
{
    public class VnRunnerTests
    {
        private static int StepOf(VnRunner r) => r.Group.Step;

        // ---- Groups and waiting ----

        [Test]
        public void Group_StartsEveryEffectTogether()
        {
            var r = Play("s,1,bg,x,fade,1,,,0,\ns,1,screen,,flash,0.5,,,0,\ns,1,show,a,,,,,0,\ns,1,say,,,,a,t1,0,");
            Assert.IsTrue(r.State.Background.InTransition);
            Assert.AreEqual(1, r.State.Flash.Value);
            Assert.AreEqual(1, r.State.Characters.Count);
            Assert.AreEqual(VnPhase.Typing, r.Phase);
        }

        [Test]
        public void Wait1_HoldsDialogueUntilThatEffectEnds()
        {
            var r = Play("s,1,bg,x,fade,0.5,,,1,\ns,1,screen,,flash,1,,,0,\ns,1,say,,,,nar,t1,0,");
            Assert.AreEqual(1, r.State.Flash.Value, "플래시는 바로 시작한다.");
            r.Run(0.45f);
            Assert.AreEqual(VnPhase.HoldingDialogue, r.Phase);
            Assert.IsFalse(r.State.Dialogue.Visible);
            Assert.AreEqual(VnAdvance.Ignored, r.Advance());
            r.Run(0.1f);
            Assert.AreEqual(VnPhase.Typing, r.Phase, "wait=0인 플래시는 기다리지 않는다.");
        }

        [Test]
        public void Group_NeedsBothInputAndEffectEnd()
        {
            var r = Play("s,1,bg,x,fade,1,,,0,\ns,1,say,,,,nar,t1,0,\ns,2,say,,,,nar,t2,0,");
            r.Run(0.2f);
            Assert.AreEqual(VnAdvance.Ignored, r.Advance(), "전환 중 진행 입력은 버린다.");
            r.Run(1f);
            Assert.AreEqual(1, StepOf(r), "버린 입력이 예약되면 안 된다.");
            Assert.AreEqual(VnAdvance.Advanced, r.Advance());
            Assert.AreEqual(2, StepOf(r));
        }

        [Test]
        public void EffectOnlyGroups_AdvanceByThemselves()
        {
            var r = Play("s,1,bg,x,cut,,,,0,\ns,2,screen,,fadein,0.5,,,0,\ns,3,wait,,0.8,,,,0,\ns,4,say,,,,nar,t1,0,");
            Assert.AreEqual(2, StepOf(r), "cut은 시간을 쓰지 않는다.");
            r.Run(0.52f);
            Assert.AreEqual(3, StepOf(r));
            Assert.AreEqual(VnAdvance.Ignored, r.Advance());
            r.Run(0.7f);
            Assert.AreEqual(3, StepOf(r));
            r.Run(0.12f);
            Assert.AreEqual(4, StepOf(r));
        }

        [Test]
        public void ClickWait_WaitsForInputOnly()
        {
            var r = Play("s,1,wait,,,,,,0,\ns,2,say,,,,nar,t1,0,");
            r.Run(5);
            Assert.AreEqual(1, StepOf(r));
            Assert.AreEqual(VnAdvance.Advanced, r.Advance());
            Assert.AreEqual(2, StepOf(r));
        }

        [Test]
        public void Audio_DoesNotBlockUnlessConfigured()
        {
            const string rows = "s,1,bgm,m,2,,,,0,\ns,2,wait,,,,,,0,";
            Assert.AreEqual(2, StepOf(Play(rows)));
            Assert.AreEqual(1, StepOf(Play(rows, config: new VnEngineConfig { BgmBlocksStep = true })));
        }

        private static VnRunner PlayWithSound(string rows, VnEngineConfig config, System.Func<string, float> seconds)
        {
            var runner = new VnRunner(config) { SoundSeconds = seconds };
            runner.Start(Load(rows));
            return runner;
        }

        [Test]
        public void Audio_StepBlockingIsSeparateForMusicAndEffects()
        {
            const string rows = "s,1,bgm,m,1,,,,0,\ns,1,sfx,x,,,,,0,\ns,2,wait,,,,,,0,";
            float Leaves(VnEngineConfig config)
            {
                var r = PlayWithSound(rows, config, id => 2);
                var t = 0;
                for (; t < 500 && StepOf(r) == 1; t++) r.Tick(0.01f);
                return t / 100f;
            }
            Assert.AreEqual(0, Leaves(new VnEngineConfig()));
            Assert.AreEqual(1, Leaves(new VnEngineConfig { BgmBlocksStep = true }), 0.02f);
            Assert.AreEqual(2, Leaves(new VnEngineConfig { SfxBlocksStep = true }), 0.02f);
            Assert.AreEqual(0, Leaves(new VnEngineConfig { BgmHoldsDialogue = true, SfxHoldsDialogue = true }), "대사 지연 정책은 순번을 막지 않는다.");
        }

        [Test]
        public void Audio_DialogueDelayIsSeparateFromStepBlocking()
        {
            const string sfx = "s,1,sfx,x,,,,,1,\ns,1,say,,,,a,t1,0,";
            const string bgm = "s,1,bgm,m,1,,,,1,\ns,1,say,,,,a,t1,0,";
            VnPhase After(string rows, float time, VnEngineConfig config)
            {
                var r = PlayWithSound(rows, config, id => 0.5f);
                r.Run(time);
                return r.Phase;
            }
            var hold = new VnEngineConfig();
            var ignore = new VnEngineConfig { BgmHoldsDialogue = false, SfxHoldsDialogue = false };
            Assert.AreEqual(VnPhase.Typing, After(sfx, 0.01f, ignore));
            Assert.AreEqual(VnPhase.Typing, After(bgm, 0.01f, ignore));
            Assert.AreEqual(VnPhase.Typing, After(sfx, 0.01f, new VnEngineConfig { SfxBlocksStep = true, SfxHoldsDialogue = false }), "진행만 막고 대사는 바로 시작한다.");
            Assert.AreEqual(VnPhase.HoldingDialogue, After(sfx, 0.48f, hold));
            Assert.AreEqual(VnPhase.Typing, After(sfx, 0.52f, hold));
            Assert.AreEqual(VnPhase.HoldingDialogue, After(bgm, 0.98f, hold));
            Assert.AreEqual(VnPhase.Typing, After(bgm, 1.02f, hold));
            Assert.AreEqual(VnPhase.Typing, After(sfx.Replace(",1,\ns", ",0,\ns"), 0.01f, hold), "wait=0은 기다리지 않는다.");
        }

        [Test]
        public void Audio_UnknownLengthNeverLeavesAStepWaiting()
        {
            const string rows = "s,1,sfx,x,,,,,1,\ns,1,say,,,,a,t1,0,";
            var config = new VnEngineConfig { SfxBlocksStep = true, SfxHoldsDialogue = true };
            foreach (var seconds in new System.Func<string, float>[] { null, id => 0, id => -1, id => float.NaN, id => float.PositiveInfinity })
                Assert.AreEqual(VnPhase.Typing, PlayWithSound(rows, config, seconds).Phase);
        }

        [Test]
        public void Audio_SeekDoesNotWaitForEarlierSounds()
        {
            var scenario = Load("s,1,sfx,x,,,,,0,\ns,2,bgm,m,3,,,,0,\ns,3,say,,,,a,t1,0,");
            var r = new VnRunner(new VnEngineConfig { SfxBlocksStep = true, BgmBlocksStep = true }) { SoundSeconds = id => 9 };
            Assert.IsTrue(r.TrySeek(scenario, scenario.FindGroup("s", 3), null, out _));
            Assert.AreEqual(VnPhase.Typing, r.Phase);
            Assert.IsFalse(r.EffectsRunning);
            Assert.IsEmpty(r.TakeSounds());
        }

        // ---- Typing and input ----

        [Test]
        public void Typing_RevealsAtConfiguredSpeedAndCompletesOnInput()
        {
            var r = Play("s,1,say,,,,a,t1,0,\ns,2,say,,,,nar,t2,0,");
            Assert.AreEqual("가", r.State.Dialogue.SpeakerName);
            r.Run(0.061f, 0.0305f);
            Assert.AreEqual(2, r.State.Dialogue.VisibleCharacters);
            Assert.AreEqual(VnAdvance.CompletedText, r.Advance());
            Assert.IsTrue(r.State.Dialogue.Complete);
            Assert.AreEqual(1, StepOf(r));
            Assert.AreEqual(VnAdvance.Advanced, r.Advance());
            Assert.IsNull(r.State.Dialogue.SpeakerName);
        }

        [Test]
        public void Typing_DuringEffect_CompletesTextButNeverAdvances()
        {
            const string rows = "s,1,screen,,flash,0.5,,,0,\ns,1,say,,,,nar,t1,0,\ns,2,say,,,,nar,t2,0,";
            var r = Play(rows);
            Assert.AreEqual(VnAdvance.CompletedText, r.Advance());
            Assert.AreEqual(VnAdvance.Ignored, r.Advance());
            r = Play(rows, config: new VnEngineConfig { CompleteTypingDuringEffects = false });
            Assert.AreEqual(VnAdvance.Ignored, r.Advance());
        }

        [Test]
        public void Typing_NeverSplitsSurrogatesOrCombiningMarks()
        {
            Assert.AreEqual(new[] { 1, 2, 4, 5 }, VnRunner.ElementEnds("가\U0001F56Fe\u0301!"));
        }

        [Test]
        public void Styles_ControlSpeed()
        {
            const string rows = "s,1,say,,,,nar,t1,0,";
            Assert.IsTrue(Play(rows, "t1,,,,style,,,sound,,,q,approved").State.Dialogue.Complete);
            Assert.IsTrue(Play(rows, "t1,,,,style,,,caption,,,q,approved").State.Dialogue.Complete);
            var news = Play(rows, "t1,,,,style,,,news,,,q,approved");
            news.Tick(0.0245f);
            Assert.AreEqual(1, news.State.Dialogue.VisibleCharacters);
        }

        [Test]
        public void Poem_AddsLinesByInputThenFadesOut()
        {
            var r = Play("s,1,say,,,,nar,poem,0,\ns,2,say,,,,nar,t1,0,", "poem,,,,style,,,poem,,,q,approved",
                new VnEngineConfig { PoemMode = VnPoemMode.Click, PoemLineFadeSeconds = 0, PoemInDialogueBox = false, PoemFadeOutSeconds = 0.5f });
            var d = r.State.Dialogue;
            Assert.AreEqual(4, d.VisibleCharacters, "첫 줄은 한 번에 나타난다.");
            r.Run(10);
            Assert.IsFalse(d.Complete);
            r.Advance();
            Assert.IsTrue(d.Complete);
            Assert.AreEqual(1, StepOf(r));
            r.Advance();
            r.Run(0.25f);
            Assert.AreEqual(0.5f, d.Alpha.Value, 0.05f);
            Assert.AreEqual(VnAdvance.Ignored, r.Advance());
            r.Run(0.3f);
            Assert.AreEqual(2, StepOf(r));
        }

        [Test]
        public void Poem_AutoModeRevealsByTime()
        {
            var config = new VnEngineConfig();
            Assert.AreEqual(VnPoemMode.Auto, config.PoemMode);
            Assert.AreEqual(1, config.PoemLineFadeSeconds);
            Assert.AreEqual(1.5f, config.PoemLineHoldSeconds);
            var r = Play("s,1,say,,,,nar,poem,0,\ns,2,say,,,,nar,t1,0,", "poem,,,,style,,,poem,,,,approved", config);
            var d = r.State.Dialogue;
            Assert.IsTrue(d.UsesBox, "원본 메모에 따라 대사창을 유지한다.");
            Assert.AreEqual(0, d.LineAlpha.Value);
            r.Run(0.5f);
            Assert.AreEqual(0.5f, d.LineAlpha.Value, 0.02f);
            Assert.AreEqual(VnAdvance.Ignored, r.Advance());
            r.Run(1.9f);
            Assert.AreEqual(4, d.VisibleCharacters, "페이드인이 끝난 뒤부터 유지 시간을 센다.");
            Assert.AreEqual(VnAdvance.Ignored, r.Advance());
            r.Run(0.6f);
            Assert.AreEqual(8, d.VisibleCharacters);
            Assert.AreEqual(4, d.NewestLineStart, "첫 줄은 그대로 남고 둘째 줄만 나타난다.");
            Assert.AreEqual(0.5f, d.LineAlpha.Value, 0.05f);
            Assert.IsFalse(d.Complete);
            Assert.AreEqual(VnAdvance.Ignored, r.Advance(), "마지막 줄이 다 보이기 전에는 넘어가지 않는다.");
            r.Run(0.6f);
            Assert.IsTrue(d.Complete);
            r.Run(10);
            Assert.AreEqual(1, StepOf(r), "저절로 넘어가지 않는다.");
            Assert.AreEqual(VnAdvance.Advanced, r.Advance());
            Assert.AreEqual(2, StepOf(r), "한 번의 입력으로 바로 진행한다.");
        }

        [Test]
        public void HiddenLine_NeverShowsAndNeedsNoInput()
        {
            const string rows = "s,1,say,,,,a,t1,0,\ns,2,say,,,,a,t2,0,\ns,3,say,,,,a,t3,0,";
            const string hide = "t2,,,say,hide,,,,,,,approved";
            var r = Play(rows, hide);
            r.Run(1);
            r.Advance();
            Assert.AreEqual(3, StepOf(r));
            Assert.AreEqual("t3", r.State.Dialogue.TextId);

            r = Play("s,1,say,,,,a,t1,0,\ns,2,say,,,,a,t2,0,", hide);
            r.Run(1);
            r.Advance();
            Assert.AreEqual(VnStatus.Completed, r.Status, "마지막 순번이 숨겨져도 끝난다.");
            Assert.AreEqual("t1", r.State.Dialogue.TextId);
        }

        // ---- Characters ----

        [Test]
        public void Show_ReplacesWhoeverHoldsTheSlot()
        {
            var r = Play("s,1,show,a,C,,,,0,\ns,2,show,b,C,smile,,,0,\ns,3,wait,,,,,,0,");
            r.Run(0.3f);
            Assert.IsTrue(r.State.Characters.Single(c => c.Id == "a").Leaving);
            r.Run(0.3f);
            Assert.AreEqual("b", r.State.Characters.Single().Id);
            Assert.AreEqual("smile", r.State.Characters.Single().Expression);
            Assert.AreEqual(3, StepOf(r));
        }

        [Test]
        public void Hide_FadesOutThenRemoves()
        {
            var r = Play("s,1,show,a,,,,,0,\ns,2,hide,a,,,,,0,\ns,3,wait,,,,,,0,");
            r.Run(0.25f);
            r.Run(0.12f);
            Assert.AreEqual(0.5f, r.State.Characters.Single().Alpha.Value, 0.1f);
            r.Run(0.15f);
            Assert.IsEmpty(r.State.Characters);
        }

        [Test]
        public void MoveFlipExprDim_ChangeOnlyTheirOwnState()
        {
            var r = Play("s,1,show,a,L,,,,0,\ns,2,move,a,R,1,,,0,\ns,2,flip,a,1,,,,0,\ns,2,expr,a,angry,,,,0,\ns,2,dim,a,on,,,,0,\ns,3,flip,a,0,,,,0,\ns,3,dim,a,off,,,,0,\ns,4,wait,,,,,,0,");
            r.Run(0.24f);
            var a = r.State.Characters.Single();
            r.Run(0.5f);
            Assert.AreEqual(0, a.X.Value, 0.05f);
            Assert.IsTrue(a.Flipped);
            Assert.AreEqual("angry", a.Expression);
            Assert.AreEqual(0.72f, a.Brightness.Value, 0.001f);
            r.Run(0.7f);
            Assert.AreEqual(1, a.X.Value);
            Assert.AreEqual(VnSlot.R, a.Slot);
            Assert.IsFalse(a.Flipped);
            Assert.AreEqual(1, a.Brightness.Value, 0.001f);
        }

        [Test]
        public void Speaker_IsHighlighted_NarrationIsEven_ManualDimWins()
        {
            var r = Play("s,1,show,a,L,,,,0,\ns,1,show,b,R,,,,0,\ns,1,say,,,,a,t1,0,\ns,2,say,,,,nar,t2,0,\ns,3,dim,a,on,,,,0,\ns,3,say,,,,a,t3,0,");
            float Light(string id) => r.State.Find(id).Brightness.Value;
            r.Run(1);
            Assert.AreEqual(1, Light("a"));
            Assert.AreEqual(0.72f, Light("b"));
            r.Advance();
            r.Run(1);
            Assert.AreEqual(1, Light("b"));
            r.Advance();
            r.Run(1);
            Assert.AreEqual(0.72f, Light("a"));
        }

        [Test]
        public void Dim_TakesTheHighlightTime()
        {
            const string cast = "s,1,show,a,L,,,,0,\ns,1,show,b,R,,,,0,\n";
            VnRunner At2(string rows)
            {
                var r = Play(cast + rows);
                while (StepOf(r) == 1) r.Tick(0.01f);
                return r;
            }
            // wait=0: the line starts at once, but the step still belongs to the running effect.
            var together = At2("s,2,dim,b,on,,,,0,\ns,2,say,,,,a,t1,0,");
            Assert.AreEqual(VnPhase.Typing, together.Phase);
            Assert.IsTrue(together.EffectsRunning);
            // wait=1: the line starts when the change is complete.
            var held = At2("s,2,dim,b,on,,,,1,\ns,2,say,,,,a,t1,0,");
            Assert.AreEqual(VnPhase.HoldingDialogue, held.Phase);
            held.Run(0.1f);
            Assert.AreEqual(VnPhase.HoldingDialogue, held.Phase);
            held.Run(0.03f);
            Assert.AreEqual(VnPhase.Typing, held.Phase);
            Assert.AreEqual(0.72f, held.State.Find("b").Brightness.Value, 0.001f);
            // On its own it plays out before the next step.
            var alone = At2("s,2,dim,b,on,,,,0,\ns,3,wait,,,,,,0,");
            alone.Run(0.1f);
            Assert.AreEqual(2, StepOf(alone));
            alone.Run(0.03f);
            Assert.AreEqual(3, StepOf(alone));
            // Nothing to change, nothing to wait for.
            Assert.AreEqual(4, StepOf(At3("s,2,dim,b,on,,,,0,\ns,3,dim,b,on,,,,1,\ns,4,wait,,,,,,0,")));

            VnRunner At3(string rows)
            {
                var r = At2(rows);
                r.Run(0.13f);
                return r;
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void Seek_GivesTheSameBrightnessAsPlayback(bool keepDialogue)
        {
            var scenario = Load("s,1,show,a,L,,,,0,\ns,1,show,b,R,,,,0,\ns,1,dim,b,on,,,,0,\ns,1,say,,,,a,t1,0,\ns,2,bg,x,cut,,,,0,\ns,3,dim,b,off,,,,0,\ns,4,wait,,,,,,0,");
            var config = new VnEngineConfig { KeepDialogueDuringEffectSteps = keepDialogue };
            var played = new VnRunner(config);
            played.Start(scenario);
            for (var i = 0; i < 10 && StepOf(played) < 4; i++)
            {
                played.Run(0.5f);
                played.Advance();
            }
            played.Run(1);
            var sought = new VnRunner(config);
            Assert.IsTrue(sought.TrySeek(scenario, scenario.FindGroup("s", 4), null, out _));
            Assert.AreEqual(4, StepOf(played));
            Assert.AreEqual(keepDialogue ? 0.72f : 1, played.State.Find("b").Brightness.Value, 0.001f);
            Assert.AreEqual(played.State.Find("b").Brightness.Value, sought.State.Find("b").Brightness.Value, 0.001f);
        }

        [Test]
        public void DimOff_GoesStraightToTheAutomaticHighlight()
        {
            const string start = "s,1,show,a,L,,,,0,\ns,1,show,b,R,,,,0,\ns,1,dim,b,on,,,,0,\ns,1,say,,,,a,t1,0,\n";
            // The speaker is already someone else: b must not light up in between.
            foreach (var wait in new[] { "0", "1" })
            {
                var r = Play(start + $"s,2,dim,b,off,,,,{wait},\ns,2,say,,,,a,t2,0,\ns,3,say,,,,b,t3,0,");
                r.Run(1);
                r.Advance();
                for (var i = 0; i < 50; i++)
                {
                    r.Tick(0.01f);
                    Assert.AreEqual(0.72f, r.State.Find("b").Brightness.Value, 0.001f);
                }
                r.Run(1);
                r.Advance();
                r.Run(0.2f);
                Assert.AreEqual(1, r.State.Find("b").Brightness.Value, "해제 뒤에는 화자를 따라 밝아진다.");
            }
            // Released on the released character's own line, wait=1 holds until it is bright.
            var own = Play(start + "s,2,dim,b,off,,,,1,\ns,2,say,,,,b,t2,0,");
            own.Run(1);
            own.Advance();
            Assert.AreEqual(VnPhase.HoldingDialogue, own.Phase);
            own.Run(0.13f);
            Assert.AreEqual(VnPhase.Typing, own.Phase);
            Assert.AreEqual(1, own.State.Find("b").Brightness.Value, 0.001f);
        }

        [Test]
        public void DimOff_ReturnsToTheSpeakerHighlight()
        {
            var r = Play("s,1,show,a,L,,,,0,\ns,1,show,b,R,,,,0,\ns,1,dim,b,on,,,,0,\ns,2,dim,b,off,,,,0,\ns,2,wait,,1,,,,0,\ns,3,say,,,,a,t1,0,");
            r.Run(1);
            Assert.AreEqual(1, r.State.Find("b").Brightness.Value);
            r.Run(1);
            Assert.AreEqual(3, r.Group.Step);
            Assert.AreEqual(0.72f, r.State.Find("b").Brightness.Value);
        }

        // ---- Screen ----

        [Test]
        public void Pictures_KeepTheOldOneUntilTheTransitionEnds()
        {
            var r = Play("s,1,bg,x,cut,,,,0,\ns,2,bg,y,wipe,1,,,0,\ns,3,cg,p,noise,1,,,0,\ns,4,cg_off,,shutter,1,,,0,\ns,5,wait,,,,,,0,");
            Assert.AreEqual("x", r.State.Background.PreviousId);
            Assert.AreEqual("y", r.State.Background.Id);
            r.Run(1.05f);
            Assert.IsNull(r.State.Background.PreviousId);
            Assert.AreEqual(VnTransition.Noise, r.State.Cg.Transition);
            r.Run(1.05f);
            Assert.IsNull(r.State.Cg.Id);
            Assert.AreEqual("p", r.State.Cg.PreviousId);
            r.Run(1.05f);
            Assert.IsNull(r.State.Cg.PreviousId);
            Assert.AreEqual("y", r.State.Background.Id, "CG가 끝나면 배경이 남아 있다.");
        }

        [Test]
        public void CoverAndFlash_AreIndependent()
        {
            var r = Play("s,1,screen,,fadeout,0,,,0,\ns,2,screen,,flash,0.2,,,0,\ns,3,wait,,,,,,0,");
            Assert.AreEqual(1, r.State.Cover.Value);
            Assert.AreEqual(1, r.State.Flash.Value);
            r.Run(0.3f);
            Assert.AreEqual(1, r.State.Cover.Value);
            Assert.AreEqual(0, r.State.Flash.Value);
        }

        [Test]
        public void Shake_RunsForItsCountThenStops()
        {
            var r = Play("s,1,shake,bg,3,5,,,0,\ns,2,wait,,,,,,0,");
            Assert.AreEqual("bg", r.State.ShakeTarget);
            r.Run(0.35f);
            Assert.AreEqual(1, StepOf(r));
            r.Run(0.1f);
            Assert.IsNull(r.State.ShakeTarget);
            Assert.AreEqual(2, StepOf(r));
        }

        // ---- Scenes and flow ----

        [Test]
        public void SceneChange_KeepsBlackoutBackgroundAndMusic_ClearsCast()
        {
            var r = Play("s,1,bg,x,cut,,,,0,\ns,1,cg,p,cut,,,,0,\ns,1,bgm,m,0,,,,0,\ns,1,show,a,,,,,0,\ns,2,screen,,fadeout,0.2,,,0,\ns,3,jump,u,,,,,0,\nu,1,wait,,,,,,0,");
            r.Run(0.5f);
            Assert.AreEqual("u", r.Group.Scene.Id);
            Assert.AreEqual(1, r.State.Cover.Value);
            Assert.AreEqual("x", r.State.Background.Id);
            Assert.AreEqual("m", r.State.BgmId);
            Assert.IsNull(r.State.Cg.Id);
            Assert.IsEmpty(r.State.Characters);
            Assert.IsFalse(r.State.Dialogue.Visible);
        }

        [Test]
        public void Jump_RestartsTheTargetFromItsFirstStep()
        {
            var r = Play("s,1,wait,,,,,,0,\ns,2,choice,s,,,,t1,0,\ns,2,choice,u,,,,t2,0,\nu,1,wait,,,,,,0,");
            r.Advance();
            Assert.IsFalse(r.Choose(5));
            Assert.IsTrue(r.Choose(0));
            Assert.AreEqual(1, StepOf(r));
            r.Advance();
            Assert.AreEqual(VnAdvance.Ignored, r.Advance(), "선택지는 진행 입력으로 넘어가지 않는다.");
            Assert.IsTrue(r.Choose(1));
            Assert.AreEqual("u", r.Group.Scene.Id);
            Assert.AreEqual(new[] { "s", "u" }, r.ChoicesMade.ToArray());
        }

        [Test]
        public void Choice_OpensAfterItsPromptIsTyped()
        {
            var r = Play("s,1,say,,,,nar,t1,0,\ns,1,choice,s,,,,t2,0,");
            Assert.IsFalse(r.Choose(0));
            r.Advance();
            Assert.AreEqual(VnPhase.Choosing, r.Phase);
            Assert.IsTrue(r.Choose(0));
        }

        [Test]
        public void End_CompletesAndKeepsTheLastPicture()
        {
            var r = Play("s,1,bg,x,cut,,,,0,\ns,2,say,,,,nar,t1,0,");
            r.Advance();
            r.Advance();
            Assert.AreEqual(VnStatus.Completed, r.Status);
            Assert.AreEqual("x", r.State.Background.Id);
            Assert.IsTrue(r.State.Dialogue.Visible);
            Assert.AreEqual(VnAdvance.Ignored, r.Advance());
            r.Tick(1);
            Assert.AreEqual(VnStatus.Completed, r.Status);
        }

        [Test]
        public void Runtime_StopsAnInstantLoopTheTableCheckCannotSee()
        {
            // Zero-length fades configured in the settings, not in the table.
            var r = Play("s,1,screen,,fadein,,,,0,\ns,2,jump,s,,,,,0,", config: new VnEngineConfig { ScreenFadeSeconds = 0 });
            Assert.AreEqual(VnStatus.Faulted, r.Status);
            Assert.IsNotNull(r.Error);
        }

        [Test]
        public void CancelAndRestart_LeaveNothingBehind()
        {
            const string rows = "s,1,screen,,fadeout,0,,,0,\ns,2,bgm,m,,,,,0,\ns,2,sfx,x,,,,,0,\ns,2,show,a,,,,,0,\ns,3,say,,,,a,t1,0,";
            var r = Play(rows);
            r.Run(0.1f);
            r.Cancel();
            Assert.AreEqual(VnStatus.Cancelled, r.Status);
            Assert.IsNull(r.State.BgmId);
            Assert.IsEmpty(r.State.Characters);
            Assert.AreEqual(0, r.State.Cover.Value);
            Assert.IsEmpty(r.TakeSounds());
            r.Tick(1);
            Assert.AreEqual(VnStatus.Cancelled, r.Status);

            var run = r.RunId;
            r.Start(Load(rows));
            Assert.Greater(r.RunId, run);
            Assert.AreEqual(2, StepOf(r));
            Assert.AreEqual(new[] { "x" }, r.TakeSounds().ToArray());
        }

        // ---- Seeking ----

        private const string Route = "s,1,bg,x,fade,1,,,0,\ns,1,bgm,m,2,,,,0,\ns,2,screen,,fadeout,1,,,0,\ns,3,sfx,boom,,,,,0,\ns,4,choice,u,,,,t1,0,\ns,4,choice,v,,,,t2,0,\n" +
                                     "u,1,show,a,L,,,,0,\nu,2,say,,,,a,t3,0,\nu,3,say,,,,a,t4,0,\nv,1,wait,,,,,,0,";

        [Test]
        public void Seek_ComputesTheStageSilently()
        {
            var scenario = Load(Route);
            var r = new VnRunner(new VnEngineConfig());
            Assert.IsTrue(r.TrySeek(scenario, scenario.FindGroup("u", 3), new[] { "u" }, out _));
            Assert.AreEqual(3, StepOf(r));
            Assert.AreEqual("x", r.State.Background.Id);
            Assert.AreEqual("m", r.State.BgmId);
            Assert.AreEqual(1, r.State.Cover.Value);
            Assert.AreEqual(1, r.State.Find("a").Alpha.Value);
            Assert.AreEqual("t4", r.State.Dialogue.TextId);
            Assert.IsFalse(r.State.Dialogue.Complete);
            Assert.IsEmpty(r.TakeSounds());
        }

        [Test]
        public void Seek_NeedsAPathThroughChoices()
        {
            var scenario = Load(Route);
            var r = new VnRunner(new VnEngineConfig());
            r.Start(scenario);
            Assert.IsFalse(r.TrySeek(scenario, scenario.FindGroup("u", 3), null, out var error));
            StringAssert.Contains("경로", error);
            Assert.IsFalse(r.TrySeek(scenario, scenario.FindGroup("u", 3), new[] { "v" }, out _));
            Assert.IsFalse(r.TrySeek(scenario, scenario.FindGroup("u", 3), new[] { "zzz" }, out _));
            Assert.AreEqual(1, StepOf(r), "실패한 바로가기는 재생을 건드리지 않는다.");
        }

        [Test]
        public void Seek_MatchesNormalPlayback()
        {
            var scenario = Load(Route);
            var played = new VnRunner(new VnEngineConfig());
            played.Start(scenario);
            for (var i = 0; i < 100 && !(played.Group.Scene.Id == "u" && played.Group.Step == 3); i++)
            {
                played.Run(0.5f);
                if (!played.Choose(0)) played.Advance();
            }
            var sought = new VnRunner(new VnEngineConfig());
            sought.TrySeek(scenario, scenario.FindGroup("u", 3), new[] { "u" }, out _);
            string Describe(VnRunner r) => $"{r.Group.Scene.Id}{r.Group.Step} {r.State.Background.Id} {r.State.Cg.Id} {r.State.Cover.Value} {r.State.BgmId} " +
                                           string.Join(",", r.State.Characters.Select(c => c.Id + c.Slot + c.Expression + c.Alpha.Value + c.X.Value + c.Flipped + c.Darkened + c.Brightness.Target)) + r.State.Dialogue.TextId + r.State.Dialogue.Visible;
            Assert.AreEqual(Describe(played), Describe(sought));
        }
    }
}
