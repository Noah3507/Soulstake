using System;
using System.Collections.Generic;

namespace Soulstake.VisualNovel
{
    /// <summary>A linear value over time. Zero duration jumps to the end.</summary>
    public struct VnTween
    {
        private float _from;
        private float _to;
        private float _duration;
        private float _elapsed;

        public float Target => _to;
        public bool Done => _elapsed >= _duration;
        public float Value => Done ? _to : _from + (_to - _from) * (_elapsed / _duration);

        public void Set(float value) => Start(value, value, 0);
        public void To(float target, float seconds) => Start(Value, target, seconds);

        public void Start(float from, float to, float seconds)
        {
            _from = from;
            _to = to;
            _duration = seconds;
            _elapsed = 0;
        }

        public void Tick(float dt) => _elapsed = Math.Min(_duration, _elapsed + dt);
        public void Finish() => _elapsed = _duration;
    }

    /// <summary>Background or CG: the current picture and the one it is replacing.</summary>
    public sealed class VnPictureState
    {
        public string Id { get; private set; }
        public string PreviousId { get; private set; }
        public VnTransition Transition { get; private set; }
        public VnTween Progress;

        public bool InTransition => !Progress.Done;

        public void Change(string id, VnTransition transition, float seconds)
        {
            PreviousId = Id;
            Id = id;
            Transition = transition;
            Progress.Start(0, 1, seconds);
            if (Progress.Done) PreviousId = null;
        }

        public void Tick(float dt)
        {
            Progress.Tick(dt);
            if (Progress.Done) PreviousId = null;
        }
    }

    public sealed class VnCharacterState
    {
        public readonly int InstanceId;
        public readonly string Id;
        public VnSlot Slot;
        public string Expression;
        public bool Flipped;
        /// <summary>Null = follow the speaker automatically.</summary>
        public bool? Darkened;
        public bool Leaving;
        /// <summary>-1 left, 0 center, 1 right.</summary>
        public VnTween X;
        public VnTween Alpha;
        public VnTween Brightness;

        public VnCharacterState(int instanceId, string id)
        {
            InstanceId = instanceId;
            Id = id;
        }
    }

    public sealed class VnDialogueState
    {
        public bool Visible;
        public string TextId;
        public string Speaker;
        /// <summary>Null for narration.</summary>
        public string SpeakerName;
        public string Text = string.Empty;
        public VnTextStyle Style;
        /// <summary>True once the whole line (or poem) is on screen.</summary>
        public bool Complete;
        /// <summary>Unicode code points to show while typing.</summary>
        public int VisibleCharacters;
        /// <summary>First code point of the newest poem line, faded by <see cref="LineAlpha"/>.</summary>
        public int NewestLineStart;
        public VnTween LineAlpha;
        public VnTween Alpha;

        public bool UsesBox => Style != VnTextStyle.Poem && Style != VnTextStyle.Caption;
    }

    /// <summary>
    /// Everything the screen should show right now. Views only read this, so cancelling or restarting
    /// can never be affected by a late animation callback.
    /// </summary>
    public sealed class VnState
    {
        private int _nextInstance;

        public readonly VnPictureState Background = new VnPictureState();
        public readonly VnPictureState Cg = new VnPictureState();
        public readonly List<VnCharacterState> Characters = new List<VnCharacterState>();
        public readonly VnDialogueState Dialogue = new VnDialogueState();

        /// <summary>Blackout cover opacity. Independent from the flash.</summary>
        public VnTween Cover;
        public VnTween Flash;

        public string ShakeTarget;
        public float ShakeStrength;
        public int ShakeCount;
        public VnTween ShakeProgress;

        public string BgmId;
        public float BgmFadeSeconds;

        public VnCharacterState Find(string id) => Characters.Find(c => c.Id == id && !c.Leaving);

        public VnCharacterState AddCharacter(string id)
        {
            var c = new VnCharacterState(++_nextInstance, id);
            c.Brightness.Set(1);
            Characters.Add(c);
            return c;
        }

        public void Tick(float dt)
        {
            Background.Tick(dt);
            Cg.Tick(dt);
            Cover.Tick(dt);
            Flash.Tick(dt);
            ShakeProgress.Tick(dt);
            if (ShakeProgress.Done) ShakeTarget = null;
            Dialogue.LineAlpha.Tick(dt);
            Dialogue.Alpha.Tick(dt);
            foreach (var c in Characters)
            {
                c.X.Tick(dt);
                c.Alpha.Tick(dt);
                c.Brightness.Tick(dt);
            }
            Characters.RemoveAll(c => c.Leaving && c.Alpha.Done);
        }

        /// <summary>Moves every running effect to its end.</summary>
        public void Settle() => Tick(float.MaxValue);
    }
}
