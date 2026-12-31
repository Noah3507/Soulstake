namespace Soulstake.VisualNovel
{
    /// <summary>The 17 commands of the official command dictionary.</summary>
    public enum VnCmd
    {
        Show, Hide, Expr, Move, Flip, Dim,
        Bg, Cg, CgOff, Screen, Shake,
        Bgm, Sfx,
        Say, Choice, Jump, Wait
    }

    public enum VnSlot { L, C, R }
    public enum VnTransition { Cut, Fade, Wipe, Noise, Shutter }
    public enum VnScreenEffect { FadeIn, FadeOut, Flash }

    /// <summary>How a line is presented. Thought comes from the memo marker of the authoring guide, the rest from staging data.</summary>
    public enum VnTextStyle { Normal, Thought, News, Sound, Poem, Caption }

    /// <summary>A validated command. Only the fields relevant to <see cref="Type"/> are filled.</summary>
    public sealed class VnCommand
    {
        public VnCmd Type;
        public string Target;
        public VnSlot Slot;
        public string Expression;
        public VnTransition Transition;
        public VnScreenEffect ScreenEffect;
        /// <summary>Null means "not written": engine defaults apply, or wait-for-click for <see cref="VnCmd.Wait"/>.</summary>
        public float? Seconds;
        public float Strength;
        public int Count;
        public bool On;
        public string Speaker;
        public string TextId;
        /// <summary>Column "wait": the dialogue of the same group starts after this effect ends.</summary>
        public bool HoldsDialogue;

        public VnTextStyle Style;
        /// <summary>Words that stand in no string table, such as a caption or a line made while playing. Null: see <see cref="TextId"/>.</summary>
        public string Text;
        /// <summary>The line goes away by itself after a while and takes no input.</summary>
        public bool AutoAdvance;
        /// <summary>Set by approved staging data only; the group then plays as if it had no dialogue.</summary>
        public bool Suppressed;

        public string File;
        public int Row;

        public bool IsClickWait => Type == VnCmd.Wait && !Seconds.HasValue;

        /// <summary>True when both commands ask for exactly the same staging.</summary>
        public bool SameStagingAs(VnCommand o) =>
            Type == o.Type && Target == o.Target && Slot == o.Slot && Expression == o.Expression &&
            Transition == o.Transition && ScreenEffect == o.ScreenEffect && Seconds == o.Seconds &&
            Strength == o.Strength && Count == o.Count && On == o.On;

        /// <summary>Same action on the same target, possibly with a different transition, time or strength.</summary>
        public bool SameActionAs(VnCommand o) =>
            Type == o.Type && Type != VnCmd.Wait && Target == o.Target && Slot == o.Slot && Expression == o.Expression &&
            ScreenEffect == o.ScreenEffect && On == o.On;
    }
}
