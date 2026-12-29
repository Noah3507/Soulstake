#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Soulstake.VisualNovel.Tests
{
    /// <summary>Runs the real review scene. Uses the public sample unless a test says otherwise.</summary>
    public class VnPlayModeTests
    {
        private const string ScenePath = "Assets/_Soulstake/Scenes/VisualNovel/VnReview.unity";
        private const string SamplePath = "Assets/_Soulstake/Data/VisualNovel/Sample/SampleContent.asset";

        private VnReviewPanel _panel;
        private VnPlayer _player;
        private VnContent _sample;
        private Keyboard _keyboard;
        private Mouse _mouse;
        private InputSettings.BackgroundBehavior _background;
        private InputSettings.EditorInputBehaviorInPlayMode _editorInput;
        private readonly List<VnResult> _results = new List<VnResult>();

        private VnRunner Runner => _player.Runner;
        private VnStageView Stage => _player.Stage;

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

            yield return Open();
        }

        private IEnumerator Open()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            _panel = Object.FindAnyObjectByType<VnReviewPanel>();
            _player = Object.FindAnyObjectByType<VnPlayer>();
            _sample = AssetDatabase.LoadAssetAtPath<VnContent>(SamplePath);
            _panel.Open(_sample, VnStagingMode.Approved);
            _results.Clear();
            _player.Finished += _results.Add;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            InputSystem.RemoveDevice(_keyboard);
            InputSystem.RemoveDevice(_mouse);
            InputSystem.settings.backgroundBehavior = _background;
            InputSystem.settings.editorInputBehaviorInPlayMode = _editorInput;
            if (_player != null) Object.Destroy(_player.gameObject);
            yield return null;
        }

        private void Skip(float seconds)
        {
            for (var t = 0f; t < seconds; t += 0.05f) _player.Step(0.05f);
        }

        private void Advance()
        {
            Skip(2);
            if (!Runner.ReadyForInput) Runner.Advance();
            Runner.Advance();
            _player.Step(0.001f);
        }

        private void GoTo(string scene, int step, params string[] path) =>
            _panel.GoTo(_panel.Scenario.FindGroup(scene, step), path);

        private IEnumerator PressSpace()
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.Space));
            yield return null;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
        }

        private IEnumerator Click(Vector2 position)
        {
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = position });
            yield return null;
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = position }.WithButton(MouseButton.Left));
            yield return null;
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = position });
            yield return null;
        }

        [UnityTest]
        public IEnumerator SceneList_FinishesOnceAndReportsEachScene()
        {
            var scenario = Inline("s1,1,say,,,,a,t1,0,\ns2,1,say,,,,a,t2,0,");
            Assert.IsFalse(_player.TryPlay(scenario, _sample.Catalog, new[] { "none" }, out var error));
            Assert.IsNotEmpty(error);
            Assert.IsEmpty(_results, "재생할 수 없는 목록은 지금 재생을 끊지 않는다.");
            Assert.IsTrue(_player.TryPlay(scenario, _sample.Catalog, new[] { "s2", "s1" }, out _));
            Assert.AreEqual(VnStatus.Cancelled, _results[0].Status);
            _results.Clear();
            Advance();
            Assert.IsEmpty(_results);
            _player.Cancel();
            CollectionAssert.AreEqual(new[] { "s2" }, _results[0].CompletedScenes, "취소해도 끝난 장면은 알려 준다.");
            _results.Clear();
            Assert.IsTrue(_player.TryPlay(scenario, _sample.Catalog, new[] { "s2", "s1" }, out _));
            Advance();
            Advance();
            Assert.AreEqual(VnStatus.Completed, _results.Single().Status);
            CollectionAssert.AreEqual(new[] { "s2", "s1" }, _results[0].CompletedScenes);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Hidden_NeitherDrawsNorTakesInputNorCancels()
        {
            GoTo("room", 50);
            Skip(2);
            Assert.IsTrue(Runner.ReadyForInput);
            var step = Runner.Group.Step;
            _player.Shown = false;
            yield return PressSpace();
            yield return Click(new Vector2(Screen.width / 2f, Screen.height / 2f));
            Assert.AreEqual(step, Runner.Group.Step);
            Assert.AreEqual(VnStatus.Running, Runner.Status);
            Assert.IsEmpty(_results.Where(r => r.Status != VnStatus.Cancelled));
            var hits = new List<UnityEngine.EventSystems.RaycastResult>();
            var pointer = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current)
            {
                position = new Vector2(Screen.width / 2f, Screen.height / 2f)
            };
            UnityEngine.EventSystems.EventSystem.current.RaycastAll(pointer, hits);
            Assert.IsEmpty(hits.Where(h => h.gameObject.transform.IsChildOf(_player.transform)), "보이지 않는 화면이 클릭을 막으면 안 된다.");
            _player.Shown = true;
            yield return PressSpace();
            Assert.AreNotEqual(step, Runner.Group.Step);
        }

        [UnityTest]
        public IEnumerator Poem_Caption_And_Dialogue_UseTheirOwnSurfaces()
        {
            Skip(0.3f);
            Assert.AreEqual(VnTextStyle.Poem, Runner.State.Dialogue.Style);
            Assert.IsTrue(Stage.Text.BoxVisible, "포엠은 대사창 안에 표시한다.");
            Assert.IsFalse(Stage.Text.PoemVisible);
            Assert.AreEqual(1, Stage.Cover.color.a);
            Skip(4);
            Assert.IsTrue(Runner.ReadyForInput);
            Advance();
            Skip(2);
            Assert.AreEqual("room", Runner.Group.Scene.Id);
            Assert.IsTrue(Stage.Text.CaptionVisible);
            Assert.IsFalse(Stage.Text.BoxVisible);
            Assert.IsFalse(Stage.Cover.enabled);
            Assert.IsNotNull(Stage.Background.Front.Sprite);
            GoTo("room", 50);
            Skip(2);
            Assert.IsTrue(Stage.Text.BoxVisible);
            Assert.AreEqual(_panel.Scenario.Strings["name_aru"], Stage.Text.Name.text);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Poem_FadesInLineByLineInsideTheBox([Values] bool inBox)
        {
            var engine = _player.Settings.Engine;
            try
            {
                engine.PoemInDialogueBox = inBox;
                _panel.Restart();
                while (Runner.State.Dialogue.Style != VnTextStyle.Poem) _player.Step(0.01f);
                var text = inBox ? Stage.Text.Body : Stage.Text.Poem;
                byte AlphaAt(int index)
                {
                    var c = text.textInfo.characterInfo[index];
                    return text.textInfo.meshInfo[c.materialReferenceIndex].colors32[c.vertexIndex].a;
                }

                Assert.AreEqual(inBox, Stage.Text.BoxVisible);
                Assert.AreEqual(!inBox, Stage.Text.PoemVisible);
                var second = text.text.IndexOf('\n') + 1;
                for (var i = 0; i < 50; i++) _player.Step(0.01f);
                Assert.That(AlphaAt(0), Is.InRange(100, 155));
                for (var i = 0; i < 60; i++) _player.Step(0.01f);
                Assert.AreEqual(255, AlphaAt(0));
                Assert.IsFalse(text.textInfo.characterInfo[second].isVisible);
                for (var i = 0; i < 190; i++) _player.Step(0.01f);
                Assert.AreEqual(255, AlphaAt(0), "앞줄은 그대로 남는다.");
                Assert.That(AlphaAt(second), Is.InRange(80, 180));
                for (var i = 0; i < 60; i++) _player.Step(0.01f);
                Assert.AreEqual(255, AlphaAt(second));
                Assert.IsTrue(Runner.ReadyForInput);
            }
            finally { engine.PoemInDialogueBox = true; }
            yield return null;
        }

        [UnityTest]
        public IEnumerator Text_ShowsKoreanLiterallyAndWrapsWithoutReflow()
        {
            GoTo("room", 70);
            _player.Step(0.3f);
            _player.Step(0.1f);
            var body = Stage.Text.Body;
            body.ForceMeshUpdate();
            Assert.Less(body.maxVisibleCharacters, body.text.Length);
            StringAssert.Contains("<b>", body.GetParsedText(), "원문의 꺾쇠는 태그로 해석하지 않는다.");
            GoTo("room", 80);
            _player.Step(0.1f);
            body.ForceMeshUpdate();
            var lines = body.textInfo.lineCount;
            Assert.Greater(lines, 1);
            Skip(10);
            body.ForceMeshUpdate();
            Assert.AreEqual(lines, body.textInfo.lineCount);
            Assert.IsFalse(body.isTextOverflowing);
            foreach (var c in body.textInfo.characterInfo.Take(body.textInfo.characterCount))
                Assert.AreEqual(body.font, c.fontAsset, "모든 글자가 한글 폰트로 표시된다.");
            Assert.IsFalse(AssetDatabase.Contains(body.font), "글리프가 프로젝트 에셋에 저장되지 않는다.");
            yield return null;
        }

        [UnityTest]
        public IEnumerator Keyboard_FirstPressCompletesSecondAdvances()
        {
            GoTo("room", 50);
            yield return PressSpace();
            Skip(1);
            Assert.AreEqual(50, Runner.Group.Step);
            Assert.IsTrue(Runner.State.Dialogue.Complete);
            yield return PressSpace();
            Assert.AreEqual(60, Runner.Group.Step);
        }

        [UnityTest]
        public IEnumerator Mouse_AdvancesAnywhereButNotThroughThePanel()
        {
            GoTo("room", 100);
            Skip(5);
            _panel.SetOpen(true);
            yield return null;
            yield return Click(new Vector2(Screen.width * 0.95f, Screen.height * 0.02f));
            Assert.AreEqual(100, Runner.Group.Step, "패널 클릭은 진행하지 않는다.");
            yield return Click(new Vector2(Screen.width * 0.3f, Screen.height * 0.5f));
            Assert.AreEqual("menu", Runner.Group.Scene.Id);
            Assert.AreEqual(VnPhase.Typing, Runner.Phase, "한 번의 클릭은 한 번만 진행한다.");
        }

        [UnityTest]
        public IEnumerator SameFrameInput_CountsOnce()
        {
            GoTo("room", 50);
            for (var i = 0; i < 5; i++) _player.RequestAdvance();
            _player.Step(0.001f);
            Assert.AreEqual(50, Runner.Group.Step);
            Skip(1);
            for (var i = 0; i < 5; i++) _player.RequestAdvance();
            _player.Step(0.001f);
            Assert.AreEqual(60, Runner.Group.Step);
            Assert.AreEqual(VnPhase.Typing, Runner.Phase);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Choice_ClickBranchesAndCharactersFollowTheirCommands()
        {
            GoTo("menu", 10);
            Skip(3);
            Assert.IsTrue(_player.Choices.IsOpen);
            Assert.AreEqual(3, _player.Choices.Buttons.Count(b => b.gameObject.activeInHierarchy));
            yield return PressSpace();
            Assert.AreEqual("menu", Runner.Group.Scene.Id, "진행 키로 선택되지 않는다.");
            var button = (RectTransform)_player.Choices.Buttons[1].transform;
            yield return null;
            yield return Click(RectTransformUtility.WorldToScreenPoint(null, button.TransformPoint(button.rect.center)));
            Assert.AreEqual("people", Runner.Group.Scene.Id);
            Assert.IsFalse(_player.Choices.IsOpen);

            Skip(4);
            Assert.AreEqual(50, Runner.Group.Step);
            Assert.AreEqual(2, Stage.Characters.Count);
            Assert.AreEqual(1, Runner.State.Find("aru").X.Target + 1, "가운데로 이동했다.");
            Assert.AreEqual("TODO_smile", Stage.Characters.Single(c => c.name == "bona").Sprite.name);
            Advance();
            Skip(1);
            Assert.AreEqual("bona", Stage.Characters.Single().name, "같은 자리의 인물은 퇴장한다.");
        }

        [UnityTest]
        public IEnumerator Pictures_TransitionShakeAndMissingArt()
        {
            GoTo("picture", 10, "picture");
            _player.Step(0.1f);
            Assert.IsTrue(Stage.Background.Back.IsShown && Stage.Background.Front.IsShown, "전환 중에는 두 그림이 함께 보인다.");
            Skip(1.5f);
            Assert.AreEqual(30, Runner.Group.Step);
            Assert.AreEqual("TODO_cg_note", Stage.Cg.Front.Sprite.name);
            Runner.Advance();
            Skip(0.6f);
            Assert.IsNull(Stage.Cg.Front.Sprite);
            Assert.IsTrue(Stage.Cg.Front.IsShown, "없는 그림은 임시 표시로 대신한다.");
            var moved = false;
            for (var i = 0; i < 6; i++)
            {
                _player.Step(0.02f);
                moved |= Stage.Screen.anchoredPosition != Vector2.zero;
            }
            Assert.IsTrue(moved);
            Skip(3);
            Assert.AreEqual(Vector2.zero, Stage.Screen.anchoredPosition);
            Assert.IsFalse(Stage.Cg.Front.IsShown);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Flash_CanBeReducedWithoutChangingTiming()
        {
            GoTo("room", 40);
            _player.Step(0.01f);
            Assert.IsTrue(Stage.Flash.enabled);
            _player.ReduceMotion = true;
            GoTo("room", 40);
            _player.Step(0.01f);
            Assert.IsFalse(Stage.Flash.enabled);
            Assert.IsTrue(Runner.EffectsRunning);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Audio_PlaysStopsAndIsSilencedOnRestart()
        {
            GoTo("room", 10);
            Skip(2);
            Assert.IsTrue(_player.Audio.CurrentMusic.isPlaying);
            Assert.AreEqual("TODO_bgm_calm", _player.Audio.CurrentMusic.clip.name);
            Assert.AreEqual(_player.Settings.BgmVolume, _player.Audio.CurrentMusic.volume, 0.001f);
            var played = _player.Audio.EffectsPlayed;
            GoTo("room", 40);
            _player.Step(0.01f);
            Assert.AreEqual(played + 1, _player.Audio.EffectsPlayed);
            GoTo("ending", 10, "ending");
            _player.Step(0.01f);
            Assert.AreEqual(played + 1, _player.Audio.EffectsPlayed, "바로가기는 지난 효과음을 내지 않는다.");
            Skip(3);
            Assert.IsNull(_player.Audio.CurrentMusic);
            GoTo("room", 20);
            _player.Step(0.01f);
            _player.Clear();
            _player.Step(0.01f);
            Assert.IsFalse(_player.Audio.AnyPlaying);
            yield return null;
        }

        private VnScenario Inline(string rows)
        {
            byte[] Bytes(string s) => System.Text.Encoding.UTF8.GetBytes(s);
            return VnScenarioLoader.Load(new VnSourceFiles
            {
                Scenario = Bytes("scene,step,cmd,target,arg1,arg2,speaker,text,wait,memo\n" + rows),
                Strings = Bytes("id,ko\nn_a,가\nt1,하나\nt2,둘\nt3,셋\n"),
                Characters = Bytes("id,name_string_id,default_slot\na,n_a,L\n")
            }, VnStagingMode.Approved, new VnReport());
        }

        [UnityTest]
        public IEnumerator Music_StartedDuringAFadeOut_DoesNotCutTheOldTrack()
        {
            _player.Play(Inline("s,1,bgm,one,0,,,,0,\ns,1,say,,,,nar,t1,0,\ns,2,bgm,stop,2,,,,0,\ns,2,say,,,,nar,t2,0,\ns,3,bgm,two,2,,,,0,\ns,3,say,,,,nar,t3,0,"), _sample.Catalog);
            Skip(1);
            var old = _player.Audio.CurrentMusic;
            Runner.Advance();
            Skip(0.3f);
            Runner.Advance();
            _player.Step(0.05f);
            Assert.AreEqual(3, Runner.Group.Step);
            Assert.IsTrue(old.isPlaying && _player.Audio.CurrentMusic.isPlaying);
            Assert.AreNotEqual(old, _player.Audio.CurrentMusic);
            Skip(3);
            Assert.IsFalse(old.isPlaying);
            yield return null;
        }

        [UnityTest]
        public IEnumerator SoundEffect_CanHoldTheDialogueForItsRealLength()
        {
            Assert.IsTrue(_player.Settings.Engine.SfxHoldsDialogue && _player.Settings.Engine.BgmHoldsDialogue, "가이드의 wait=1 규칙이 기본이다.");
            foreach (var id in new[] { "sfx_click", "sfx_without_a_file" })
            {
                var seconds = VnAudioView.SfxSeconds(id, _sample.Catalog, _player.Settings);
                Assert.Greater(seconds, 0, "파일이 없으면 임시 음원의 길이를 쓴다.");
                _player.Play(Inline($"s,1,sfx,{id},,,,,1,\ns,1,say,,,,nar,t1,0,"), _sample.Catalog);
                Assert.AreEqual(VnPhase.HoldingDialogue, Runner.Phase);
                for (var t = 0f; t < seconds + 0.02f; t += 0.01f) _player.Step(0.01f);
                Assert.AreNotEqual(VnPhase.HoldingDialogue, Runner.Phase);
            }
            yield return null;
        }

        private VnContent Content(string rows, string overlay)
        {
            var content = ScriptableObject.CreateInstance<VnContent>();
            content.Scenario = new TextAsset("scene,step,cmd,target,arg1,arg2,speaker,text,wait,memo\n" + rows);
            content.Strings = new TextAsset("id,ko\nn_a,가\nt1,하나\nt2,둘\n");
            content.Characters = new TextAsset("id,name_string_id,default_slot\na,n_a,L\n");
            content.Overlay = new TextAsset("anchor_text,anchor_scene,anchor_step,expect_cmd,op,cmd,target,arg1,arg2,wait,qa_ref,status\n" + overlay);
            content.Catalog = _sample.Catalog;
            return content;
        }

        [UnityTest]
        public IEnumerator Notice_IsVisibleWithThePanelClosed()
        {
            _panel.SetOpen(false);
            Assert.IsNull(_panel.Notice, "기본 재생에는 표시하지 않는다.");

            var staged = Content("s,1,say,,,,a,t1,0,\ns,2,say,,,,a,t2,0,", "t1,,,,style,,,thought,,,q,proposed\n");
            _panel.Open(staged, VnStagingMode.Experimental);
            StringAssert.Contains("미승인 연출 1건", _panel.Notice);
            _panel.Restart();
            StringAssert.Contains("미승인 연출 1건", _panel.Notice);
            _panel.Open(staged, VnStagingMode.Approved);
            Assert.IsNull(_panel.Notice);
            _panel.Open(Content("s,1,say,,,,a,t1,0,속마음", ""), VnStagingMode.Experimental);
            StringAssert.Contains("미승인 연출 없음", _panel.Notice);
            _panel.Open(staged, VnStagingMode.Approved);
            Assert.AreEqual(VnTextStyle.Normal, Runner.State.Dialogue.Style);

            _panel.Open(Content("s,1,screen,,flash,,,,0,\ns,2,say,,,,a,t1,0,", "t1,,,,add,screen,,flash,,0,q,approved\n"), VnStagingMode.Approved);
            StringAssert.Contains("보류된 연출 1건", _panel.Notice);

            var blocked = Content("s,1,say,,,,a,t1,0,", "");
            blocked.SourceProblems.Add(new VnSourceProblem { Code = "source.folder", Table = "", Message = "없음" });
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("source.folder"));
            _panel.Open(blocked, VnStagingMode.Approved);
            Assert.AreEqual(VnStatus.Idle, Runner.Status);
            StringAssert.Contains("재생하지 않습니다", _panel.Notice);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Fault_IsLoggedWithItsRowAndReported()
        {
            var broken = Inline("s,1,hide,a,,,,,0,\ns,2,jump,s,,,,,0,");
            Assert.IsNotNull(broken);
            _player.Play(broken, _sample.Catalog);
            _results.Clear();
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Scenario 행 \\d+, 장면 s"));
            _player.Step(0.01f);
            Assert.AreEqual(VnStatus.Faulted, _results.Single().Status);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Finished_ReportsCompletionAndCancellationOnce()
        {
            GoTo("ending", 20, "ending");
            Assert.AreEqual(VnStatus.Cancelled, _results.Single().Status);
            _results.Clear();
            Advance();
            _player.Step(0.01f);
            Assert.AreEqual(VnStatus.Completed, _results.Single().Status);
            Assert.AreEqual("ending", _results.Single().LastScene);
            Assert.AreEqual(new[] { "ending" }, _results.Single().Choices.ToArray());
            yield return null;
            Assert.IsTrue(_panel.EndMarkVisible);
            _player.enabled = false;
            Assert.AreEqual(1, _results.Count);
        }

        [UnityTest]
        public IEnumerator Restart_And_Reentry_StartClean()
        {
            GoTo("people", 50, "people");
            Skip(1);
            _panel.Restart();
            _player.Step(0.01f);
            Assert.AreEqual("intro", Runner.Group.Scene.Id);
            Assert.IsEmpty(Stage.Characters);
            yield return Open();
            Assert.AreEqual("intro", Runner.Group.Scene.Id);
            GoTo("room", 50);
            yield return PressSpace();
            Skip(1);
            yield return PressSpace();
            Assert.AreEqual(60, Runner.Group.Step, "다시 열어도 입력이 두 번 처리되지 않는다.");
        }

        [UnityTest]
        public IEnumerator Sample_PlaysToTheEnd()
        {
            yield return PlayThrough(new[] { 0, 1, 2 });
        }

        /// <summary>Plays the git-ignored scenario when it exists. Failure output names steps only.</summary>
        [UnityTest]
        public IEnumerator LocalScenario_PlaysToTheEnd([Values] VnStagingMode mode)
        {
            var local = VnContent.LocalContentProvider?.Invoke();
            if (local == null || local.SourceProblems.Count > 0) Assert.Ignore("로컬 시나리오 원본을 쓸 수 없습니다.");
            _panel.Open(local, mode);
            Assert.IsNotNull(_panel.Scenario, "로컬 시나리오에 데이터 오류가 있습니다.");
            _results.Clear();
            yield return PlayThrough(new int[0]);
        }

        private IEnumerator PlayThrough(int[] picks)
        {
            var visited = new HashSet<VnGroup>();
            var pick = 0;
            for (var i = 0; i < 40000 && Runner.Status == VnStatus.Running; i++)
            {
                _player.Step(0.02f);
                visited.Add(Runner.Group);
                if (Runner.Phase == VnPhase.Choosing && !Runner.EffectsRunning) Runner.Choose(picks[pick++]);
                else if (Runner.ReadyForInput) Runner.Advance();
                if (i % 200 == 0) yield return null;
            }
            _player.Step(0.01f);
            Assert.AreEqual(VnStatus.Completed, Runner.Status);
            Assert.AreEqual(VnStatus.Completed, _results.Single().Status);
            // Steps without time or input pass within one frame, so only the others can be observed.
            var missed = _panel.Scenario.AllGroups.Where(g => !visited.Contains(g) && (g.Say != null || g.Choices.Count > 0)).Select(g => g.Scene.Id + ":" + g.Step);
            Assert.IsEmpty(missed);
        }
    }
}
#endif
