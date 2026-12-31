using System;
using System.Collections.Generic;
using System.Globalization;

namespace Soulstake.VisualNovel
{
    public enum VnStatus { Idle, Running, Completed, Cancelled, Faulted }

    /// <summary>What the current step is waiting for. Effects may still be running in any phase.</summary>
    public enum VnPhase { None, HoldingDialogue, Typing, AwaitingInput, Choosing, ClosingText, Done }

    public enum VnAdvance { Ignored, CompletedText, Advanced }

    /// <summary>Who says a line and what. See <see cref="VnRunner.LineOverride"/>.</summary>
    public sealed class VnLine
    {
        public string Speaker;
        public string Text;
    }

    /// <summary>
    /// Plays a scenario. Time only moves through <see cref="Tick"/> and input only through
    /// <see cref="Advance"/> and <see cref="Choose"/>.
    /// </summary>
    public sealed class VnRunner
    {
        private const float Epsilon = 1e-4f;

        private readonly VnEngineConfig _config;
        private readonly List<string> _sounds = new List<string>();

        private VnScenario _scenario;
        private VnScene _scene;
        private int _index;
        private float _effects;
        private float _hold;
        private float _typed;
        private float _lineTimer;
        private int[] _units;
        private string _next;
        private bool _seeking;
        private string[] _sequence;
        private int _sequenceIndex;
        private Func<bool> _cue;

        public VnRunner(VnEngineConfig config) => _config = config;

        public VnState State { get; private set; } = new VnState();
        public VnStatus Status { get; private set; } = VnStatus.Idle;
        public VnPhase Phase { get; private set; }
        public VnGroup Group { get; private set; }
        public string Error { get; private set; }
        public VnScenario Scenario => _scenario;

        /// <summary>
        /// Length of the clip that really plays for a sound ID. Without it, or without a clip, a sound takes
        /// no time, so a missing file can never leave a step waiting.
        /// </summary>
        public Func<string, float> SoundSeconds { get; set; }

        /// <summary>
        /// Called when a step starts, for staging outside this engine such as a camera move. Returns null when
        /// there is nothing to wait for, or a check that is true once the staging has really finished. Until then
        /// the text box stays hidden and the line does not start. Never called for the steps a seek passes over.
        /// </summary>
        public Func<VnGroup, Func<bool>> StepCue { get; set; }

        /// <summary>
        /// Asked at the start of a line for another version of it, for lines that depend on something this engine does
        /// not know. Null keeps the line of the tables.
        /// </summary>
        public Func<VnCommand, VnLine> LineOverride { get; set; }

        /// <summary>Scenes played to their last step in this run, in order.</summary>
        public List<string> CompletedScenes { get; } = new List<string>();

        /// <summary>Changes on every start, stop and seek. Views drop transient sounds when it changes.</summary>
        public int RunId { get; private set; }

        /// <summary>Target scenes picked so far, in order.</summary>
        public List<string> ChoicesMade { get; } = new List<string>();

        public bool EffectsRunning => _effects > 0;

        /// <summary>The line is complete and the next input will be accepted.</summary>
        public bool ReadyForInput => Status == VnStatus.Running && Phase == VnPhase.AwaitingInput && !EffectsRunning;

        public void Start(VnScenario scenario)
        {
            Reset(scenario, VnStatus.Running);
            EnterScene(scenario.Scenes[0].Id);
            Process();
        }

        /// <summary>
        /// Plays exactly the listed scenes, one after another, as a single run. Background, cover and music carry
        /// over like at any scene change. Nothing changes when the list is not playable.
        /// </summary>
        public bool TryStart(VnScenario scenario, IReadOnlyList<string> scenes, out string error)
        {
            error = SequenceError(scenario, scenes);
            if (error != null) return false;
            var copy = new string[scenes.Count];
            for (var i = 0; i < copy.Length; i++) copy[i] = scenes[i];
            Reset(scenario, VnStatus.Running);
            _sequence = copy;
            EnterScene(copy[0]);
            Process();
            return true;
        }

        /// <summary>Why a scene list cannot be played, or null. A list already decides the order, so jump and choice are refused.</summary>
        public static string SequenceError(VnScenario scenario, IReadOnlyList<string> scenes)
        {
            if (scenes == null || scenes.Count == 0) return "재생할 장면 목록이 비어 있습니다.";
            var seen = new HashSet<string>();
            foreach (var id in scenes)
            {
                var scene = scenario.FindScene(id);
                if (scene == null) return $"장면 {VnReport.Mask(id)}이(가) 없습니다.";
                if (!seen.Add(id)) return $"장면 {id}이(가) 목록에 두 번 있습니다.";
                if (scene.Groups.Exists(g => g.Jump != null || g.Choices.Count > 0))
                    return $"장면 {id}에 jump나 choice가 있어 장면 목록으로 재생할 수 없습니다.";
            }
            return null;
        }

        public void Cancel()
        {
            if (Status == VnStatus.Running) Reset(_scenario, VnStatus.Cancelled);
        }

        /// <summary>Returns to a blank stage whatever the current status is.</summary>
        public void Clear() => Reset(null, VnStatus.Idle);

        /// <summary>One-shot sounds requested since the last call.</summary>
        public List<string> TakeSounds()
        {
            var sounds = new List<string>(_sounds);
            _sounds.Clear();
            return sounds;
        }

        public void Tick(float dt)
        {
            if (!(dt > 0)) return;
            State.Tick(dt);
            if (Status != VnStatus.Running) return;

            _effects = Countdown(_effects, dt);
            if (Phase == VnPhase.HoldingDialogue)
            {
                _hold = Countdown(_hold, dt);
                TryBeginContent();
            }
            else if (Phase == VnPhase.Typing) TickTyping(dt);
            else if (Phase == VnPhase.ClosingText && State.Dialogue.Alpha.Done) CloseText();
            Process();
        }

        public VnAdvance Advance()
        {
            if (Status != VnStatus.Running) return VnAdvance.Ignored;
            if (Phase == VnPhase.Typing)
            {
                if (State.Dialogue.Style == VnTextStyle.Poem)
                {
                    if (EffectsRunning || _config.PoemMode == VnPoemMode.Auto) return VnAdvance.Ignored;
                    if (LastPoemLineShown) CompletePoem();
                    else RevealPoemLine();
                    return VnAdvance.CompletedText;
                }
                if (EffectsRunning && !_config.CompleteTypingDuringEffects) return VnAdvance.Ignored;
                CompleteText();
                return VnAdvance.CompletedText;
            }
            if (!ReadyForInput) return VnAdvance.Ignored;

            var dialogue = State.Dialogue;
            if (Group.Say != null && dialogue.Style == VnTextStyle.Poem && !dialogue.UsesBox && _config.PoemFadeOutSeconds > 0)
            {
                dialogue.Alpha.To(0, _config.PoemFadeOutSeconds);
                Phase = VnPhase.ClosingText;
            }
            else CloseText();
            Process();
            return VnAdvance.Advanced;
        }

        public bool Choose(int index)
        {
            if (Status != VnStatus.Running || Phase != VnPhase.Choosing || EffectsRunning) return false;
            var choices = Group.Choices;
            if (index < 0 || index >= choices.Count) return false;
            _next = choices[index].Target;
            ChoicesMade.Add(_next);
            Phase = VnPhase.Done;
            Process();
            return true;
        }

        /// <summary>
        /// Starts playback at a step. The stage before it is computed by replaying the earlier commands
        /// instantly and silently. Nothing changes when the route cannot be determined.
        /// </summary>
        public bool TrySeek(VnScenario scenario, VnGroup target, IReadOnlyList<string> path, out string error)
        {
            var route = FindRoute(scenario, target, path ?? Array.Empty<string>(), out error);
            if (route == null) return false;

            Reset(scenario, VnStatus.Running);
            _seeking = true;
            foreach (var group in route)
            {
                if (group.Scene.Groups[0] == group) LeaveScene();
                foreach (var command in group.Commands) Apply(command, group);
                if (group.Say == null && !_config.KeepDialogueDuringEffectSteps) State.Dialogue.Visible = false;
                if (group.Say != null)
                {
                    BeginLine(group.Say);
                    State.Dialogue.Complete = true;
                    if (!State.Dialogue.UsesBox) State.Dialogue.Visible = false;
                }
                State.Settle();
            }
            _seeking = false;
            ChoicesMade.AddRange(path ?? Array.Empty<string>());
            _scene = target.Scene;
            _index = _scene.Groups.IndexOf(target);
            if (_index == 0) LeaveScene();
            EnterGroup();
            Process();
            return true;
        }

        private static List<VnGroup> FindRoute(VnScenario scenario, VnGroup target, IReadOnlyList<string> path, out string error)
        {
            error = null;
            var route = new List<VnGroup>();
            var visited = new HashSet<VnGroup>();
            var scene = scenario.Scenes[0];
            var index = 0;
            var picks = 0;
            while (true)
            {
                var group = scene.Groups[index];
                if (group == target && picks == path.Count) return route;
                if (!visited.Add(group))
                {
                    error = "지정한 순번에 도달하지 못하고 같은 구간이 반복됩니다.";
                    return null;
                }
                route.Add(group);

                string next = null;
                var choices = group.Choices;
                if (choices.Count > 0)
                {
                    if (picks == path.Count)
                    {
                        error = $"장면 {scene.Id} 순번 {group.Step}에 선택지가 있어 경로를 지정해야 합니다.";
                        return null;
                    }
                    next = path[picks++];
                    if (!choices.Exists(c => c.Target == next))
                    {
                        error = $"경로의 장면 {next}은(는) 장면 {scene.Id} 순번 {group.Step}의 선택지에 없습니다.";
                        return null;
                    }
                    visited.Clear();
                }
                else if (group.Jump != null) next = group.Jump.Target;

                if (next != null)
                {
                    scene = scenario.FindScene(next);
                    index = 0;
                }
                else if (++index >= scene.Groups.Count)
                {
                    error = "첫 장면에서 지정한 순번까지 이어지는 경로가 없습니다.";
                    return null;
                }
            }
        }

        private void Reset(VnScenario scenario, VnStatus status)
        {
            RunId++;
            _scenario = scenario;
            State = new VnState();
            Status = status;
            Phase = VnPhase.None;
            Group = null;
            Error = null;
            _next = null;
            _effects = _hold = 0;
            _cue = null;
            _sequence = null;
            _sequenceIndex = 0;
            _sounds.Clear();
            ChoicesMade.Clear();
            CompletedScenes.Clear();
        }

        private void EnterScene(string id)
        {
            LeaveScene();
            _scene = _scenario.FindScene(id);
            _index = 0;
            EnterGroup();
        }

        /// <summary>Scene boundary: characters and text go, background, cover and music stay.</summary>
        private void LeaveScene()
        {
            foreach (var c in State.Characters)
            {
                c.Leaving = true;
                c.Alpha.To(0, _config.SceneChangeCharacterFadeSeconds);
            }
            State.Characters.RemoveAll(c => c.Alpha.Done);
            State.Dialogue.Visible = false;
            State.ShakeTarget = null;
            State.ShakeProgress.Finish();
            if (_config.ClearCgOnSceneChange && State.Cg.Id != null) State.Cg.Change(null, VnTransition.Cut, 0);
        }

        private void EnterGroup()
        {
            Group = _scene.Groups[_index];
            _next = null;
            _effects = _hold = 0;

            foreach (var command in Group.Commands)
            {
                var seconds = Apply(command, Group);
                if (BlocksStep(command.Type)) _effects = Math.Max(_effects, seconds);
                if (command.HoldsDialogue && HoldsDialogue(command.Type)) _hold = Math.Max(_hold, seconds);
            }
            if (Group.Say == null && !_config.KeepDialogueDuringEffectSteps) State.Dialogue.Visible = false;

            _cue = StepCue?.Invoke(Group);
            // The previous line belongs to the view that is about to go away.
            if (_cue != null) State.Dialogue.Visible = false;
            Phase = VnPhase.HoldingDialogue;
            TryBeginContent();
        }

        private void TryBeginContent()
        {
            if (_cue != null && _cue()) _cue = null;
            if (_hold <= 0 && _cue == null) BeginContent();
        }

        private bool BlocksStep(VnCmd type) =>
            type == VnCmd.Bgm ? _config.BgmBlocksStep : type != VnCmd.Sfx || _config.SfxBlocksStep;

        /// <summary>Only matters with a line in the step; otherwise audio would block the step through the back door.</summary>
        private bool HoldsDialogue(VnCmd type)
        {
            if (type != VnCmd.Bgm && type != VnCmd.Sfx) return true;
            return Group.Say != null && (type == VnCmd.Bgm ? _config.BgmHoldsDialogue : _config.SfxHoldsDialogue);
        }

        private void BeginContent()
        {
            if (Group.Say != null)
            {
                BeginLine(Group.Say);
                if (State.Dialogue.Complete) AfterText();
                else Phase = VnPhase.Typing;
            }
            else AfterText();
        }

        private void AfterText()
        {
            if (Group.Choices.Count > 0) Phase = VnPhase.Choosing;
            else if (Group.Say != null && Group.Say.AutoAdvance)
            {
                _effects = Math.Max(_effects, _config.AutoCaptionSeconds);
                Phase = VnPhase.Done;
            }
            else if (Group.Say != null || Group.Commands.Exists(c => c.IsClickWait)) Phase = VnPhase.AwaitingInput;
            else Phase = VnPhase.Done;
        }

        private void CloseText()
        {
            if (Group.Say != null && !State.Dialogue.UsesBox) State.Dialogue.Visible = false;
            Phase = VnPhase.Done;
        }

        /// <summary>Moves on while steps are finished. Each step can run at most once per call.</summary>
        private void Process()
        {
            var budget = 1;
            foreach (var scene in _scenario.Scenes) budget += scene.Groups.Count;

            while (Status == VnStatus.Running && Phase == VnPhase.Done && !EffectsRunning)
            {
                if (budget-- == 0)
                {
                    var at = Group.Commands.Count > 0 ? $"{Group.Commands[0].File} 행 {Group.Commands[0].Row}, " : "";
                    Error = $"{at}장면 {Group.Scene.Id} 순번 {Group.Step}에서 시간과 입력 없이 반복되어 중단했습니다.";
                    Status = VnStatus.Faulted;
                    return;
                }
                if (Group.Say != null && Group.Say.AutoAdvance) State.Dialogue.Visible = false;
                var next = _next ?? Group.Jump?.Target;
                var ended = next != null || _index + 1 >= _scene.Groups.Count;
                if (ended) CompletedScenes.Add(_scene.Id);
                if (ended && _sequence != null && ++_sequenceIndex < _sequence.Length) next = _sequence[_sequenceIndex];
                if (next != null) EnterScene(next);
                else if (_index + 1 < _scene.Groups.Count)
                {
                    _index++;
                    EnterGroup();
                }
                else
                {
                    // The last picture stays; the owner decides when to clear it.
                    Status = VnStatus.Completed;
                    Phase = VnPhase.None;
                }
            }
        }

        /// <summary>Starts one effect and returns how long it runs.</summary>
        private float Apply(VnCommand c, VnGroup group)
        {
            float seconds;
            switch (c.Type)
            {
                case VnCmd.Show: return Show(c);
                case VnCmd.Hide:
                    var leaving = State.Find(c.Target);
                    return leaving == null ? 0 : Hide(leaving);
                case VnCmd.Expr:
                    if (State.Find(c.Target) is { } face) face.Expression = c.Expression;
                    return 0;
                case VnCmd.Move:
                    if (!(State.Find(c.Target) is { } mover)) return 0;
                    seconds = c.Seconds ?? _config.MoveSeconds;
                    mover.Slot = c.Slot;
                    mover.X.To(SlotX(c.Slot), seconds);
                    return seconds;
                case VnCmd.Flip:
                    if (State.Find(c.Target) is { } flipped) flipped.Flipped = c.On;
                    return 0;
                case VnCmd.Dim:
                    if (!(State.Find(c.Target) is { } dimmed)) return 0;
                    // off hands the character back to the automatic speaker highlight.
                    dimmed.Darkened = c.On ? _config.DimOnMeansDarkened : (bool?)null;
                    var brightness = dimmed.Darkened.HasValue
                        ? dimmed.Darkened.Value ? _config.DimmedBrightness : 1
                        : AutomaticBrightness(dimmed, group);
                    // Nothing visible changes, so there is nothing to wait for.
                    if (Math.Abs(dimmed.Brightness.Value - brightness) < Epsilon)
                    {
                        dimmed.Brightness.Set(brightness);
                        return 0;
                    }
                    dimmed.Brightness.To(brightness, _config.HighlightSeconds);
                    return _config.HighlightSeconds;
                case VnCmd.Bg: return ChangePicture(State.Background, c.Target, c);
                case VnCmd.Cg: return ChangePicture(State.Cg, c.Target, c);
                case VnCmd.CgOff: return State.Cg.Id == null ? 0 : ChangePicture(State.Cg, null, c);
                case VnCmd.Screen:
                    if (c.ScreenEffect == VnScreenEffect.Flash)
                    {
                        seconds = c.Seconds ?? _config.FlashSeconds;
                        State.Flash.Start(1, 0, seconds);
                        return seconds;
                    }
                    seconds = c.Seconds ?? _config.ScreenFadeSeconds;
                    var target = c.ScreenEffect == VnScreenEffect.FadeOut ? 1f : 0f;
                    // fadein always reveals from black, fadeout continues from whatever is covered.
                    State.Cover.Start(target > 0 ? State.Cover.Value : 1, target, seconds);
                    return seconds;
                case VnCmd.Shake:
                    seconds = c.Count * _config.SecondsPerShake;
                    State.ShakeTarget = c.Target;
                    State.ShakeStrength = c.Strength;
                    State.ShakeCount = c.Count;
                    State.ShakeProgress.Start(0, 1, seconds);
                    return seconds;
                case VnCmd.Bgm:
                    seconds = c.Seconds ?? _config.BgmFadeSeconds;
                    var id = c.Target == "stop" ? null : c.Target;
                    if (id == State.BgmId) return 0;
                    State.BgmId = id;
                    State.BgmFadeSeconds = _seeking ? 0 : seconds;
                    return seconds;
                case VnCmd.Sfx:
                    if (_seeking) return 0;
                    _sounds.Add(c.Target);
                    seconds = SoundSeconds?.Invoke(c.Target) ?? 0;
                    return seconds > 0 && !float.IsInfinity(seconds) ? seconds : 0;
                case VnCmd.Wait: return c.Seconds ?? 0;
                default: return 0;
            }
        }

        private float Show(VnCommand c)
        {
            var seconds = _config.CharacterShowSeconds;
            // Copy: Hide does not remove entries, but the list must not change while iterating.
            foreach (var other in State.Characters.ToArray())
                if (!other.Leaving && other.Id != c.Target && other.Slot == c.Slot)
                    seconds = Math.Max(seconds, Hide(other));

            var character = State.Find(c.Target);
            if (character == null)
            {
                character = State.AddCharacter(c.Target);
                character.Alpha.Start(0, 1, _config.CharacterShowSeconds);
            }
            character.Slot = c.Slot;
            character.X.Set(SlotX(c.Slot));
            character.Expression = c.Expression;
            return seconds;
        }

        private float Hide(VnCharacterState character)
        {
            character.Leaving = true;
            character.Alpha.To(0, _config.CharacterHideSeconds);
            return _config.CharacterHideSeconds;
        }

        private float ChangePicture(VnPictureState picture, string id, VnCommand c)
        {
            var seconds = c.Transition == VnTransition.Cut ? 0 : c.Seconds ?? _config.TransitionSeconds;
            picture.Change(id, c.Transition, seconds);
            return seconds;
        }

        private static float SlotX(VnSlot slot) => slot == VnSlot.L ? -1 : slot == VnSlot.R ? 1 : 0;

        private void BeginLine(VnCommand say)
        {
            var d = State.Dialogue;
            var line = LineOverride?.Invoke(say);
            d.Visible = true;
            d.TextId = say.TextId;
            d.Speaker = line?.Speaker ?? say.Speaker;
            d.SpeakerName = _scenario.SpeakerName(d.Speaker);
            d.Text = line?.Text ?? say.Text ?? _scenario.Strings[say.TextId];
            d.Style = say.Style;
            d.UsesBox = say.Style == VnTextStyle.Poem ? _config.PoemInDialogueBox : say.Style != VnTextStyle.Caption;
            d.NewestLineStart = 0;
            d.Alpha.Set(1);
            d.LineAlpha.Set(1);
            Highlight(d.Speaker);

            _typed = 0;
            _lineTimer = 0;
            _units = say.Style == VnTextStyle.Poem ? LineEnds(d.Text) : ElementEnds(d.Text);
            d.VisibleCharacters = 0;
            d.Complete = _units.Length == 0;
            if (say.Style == VnTextStyle.Poem) RevealPoemLine();
            else if (say.Style == VnTextStyle.Sound || say.Style == VnTextStyle.Caption || SecondsPerUnit(d.Style) <= 0) ShowAll();
        }

        private float SecondsPerUnit(VnTextStyle style) =>
            style == VnTextStyle.News ? _config.NewsSecondsPerCharacter : _config.SecondsPerCharacter;

        private void ShowAll()
        {
            State.Dialogue.VisibleCharacters = _units.Length == 0 ? 0 : _units[_units.Length - 1];
            State.Dialogue.Complete = true;
        }

        private void CompleteText()
        {
            ShowAll();
            AfterText();
        }

        private void TickTyping(float dt)
        {
            var d = State.Dialogue;
            if (d.Style == VnTextStyle.Poem)
            {
                _lineTimer += dt;
                if (LastPoemLineShown)
                {
                    if (d.LineAlpha.Done) CompletePoem();
                }
                else if (_config.PoemMode == VnPoemMode.Auto
                         && _lineTimer >= _config.PoemLineFadeSeconds + _config.PoemLineHoldSeconds - Epsilon) RevealPoemLine();
                return;
            }
            _typed += dt;
            var shown = (int)Math.Min(_units.Length, _typed / SecondsPerUnit(d.Style) + Epsilon);
            d.VisibleCharacters = shown == 0 ? 0 : _units[shown - 1];
            if (shown == _units.Length) CompleteText();
        }

        private void RevealPoemLine()
        {
            var d = State.Dialogue;
            _lineTimer = 0;
            d.NewestLineStart = d.VisibleCharacters;
            foreach (var end in _units)
            {
                if (end <= d.VisibleCharacters) continue;
                d.VisibleCharacters = end;
                break;
            }
            d.LineAlpha.Start(0, 1, _config.PoemLineFadeSeconds);
            if (LastPoemLineShown && d.LineAlpha.Done) CompletePoem();
        }

        private bool LastPoemLineShown => _units.Length == 0 || State.Dialogue.VisibleCharacters >= _units[_units.Length - 1];

        private void CompletePoem()
        {
            State.Dialogue.LineAlpha.Finish();
            State.Dialogue.Complete = true;
            if (Phase == VnPhase.Typing) AfterText();
        }

        /// <summary>Brightness for whoever speaks in this step, or for the line still on screen.</summary>
        private float AutomaticBrightness(VnCharacterState character, VnGroup group)
        {
            var speaker = (group.Say == null ? null : LineOverride?.Invoke(group.Say)?.Speaker ?? group.Say.Speaker) ?? (State.Dialogue.Visible ? State.Dialogue.Speaker : VnScenario.Narrator);
            return speaker == VnScenario.Narrator || character.Id == speaker ? 1 : _config.DimmedBrightness;
        }

        /// <summary>The speaker keeps full brightness, others are dimmed. Narration treats everyone equally.</summary>
        private void Highlight(string speaker)
        {
            foreach (var c in State.Characters)
            {
                if (c.Leaving || c.Darkened.HasValue) continue;
                var full = speaker == VnScenario.Narrator || c.Id == speaker;
                c.Brightness.To(full ? 1 : _config.DimmedBrightness, _config.HighlightSeconds);
            }
        }

        /// <summary>End of each grapheme in code points, so surrogate pairs and combining marks never split.</summary>
        internal static int[] ElementEnds(string text)
        {
            var ends = new List<int>();
            var total = 0;
            var elements = StringInfo.GetTextElementEnumerator(text);
            while (elements.MoveNext())
            {
                total += CodePoints(elements.GetTextElement());
                ends.Add(total);
            }
            return ends.ToArray();
        }

        /// <summary>End of each line in code points, line break included.</summary>
        internal static int[] LineEnds(string text)
        {
            var ends = new List<int>();
            var start = 0;
            var total = 0;
            while (start < text.Length)
            {
                var end = text.IndexOf('\n', start);
                end = end < 0 ? text.Length : end + 1;
                total += CodePoints(text.Substring(start, end - start));
                ends.Add(total);
                start = end;
            }
            return ends.ToArray();
        }

        private static int CodePoints(string s)
        {
            var count = 0;
            for (var i = 0; i < s.Length; i++)
                if (!(char.IsLowSurrogate(s[i]) && i > 0 && char.IsHighSurrogate(s[i - 1]))) count++;
            return count;
        }

        private static float Countdown(float value, float dt) => value - dt <= Epsilon ? 0 : value - dt;
    }
}
