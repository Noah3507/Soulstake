using System;
using UnityEngine;

namespace Soulstake.VisualNovel
{
    public enum VnPoemMode
    {
        /// <summary>Each input adds one line.</summary>
        Click,
        /// <summary>Lines appear on their own. Input counts only after the last one is fully visible.</summary>
        Auto
    }

    /// <summary>Timing defaults and the policies that planning has not finalized yet.</summary>
    [Serializable]
    public sealed class VnEngineConfig
    {
        [Header("Typing")]
        [Min(0)] public float SecondsPerCharacter = 0.03f;
        [Min(0)] public float NewsSecondsPerCharacter = 0.024f;

        [Header("Effect durations used when the table leaves the time blank")]
        [Min(0)] public float TransitionSeconds = 0.5f;
        [Min(0)] public float ScreenFadeSeconds = 0.5f;
        [Min(0)] public float FlashSeconds = 0.12f;
        [Min(0)] public float MoveSeconds = 0.3f;
        [Min(0)] public float BgmFadeSeconds = 1f;

        [Header("Effect durations the table cannot express")]
        [Min(0)] public float CharacterShowSeconds = 0.24f;
        [Min(0)] public float CharacterHideSeconds = 0.24f;
        [Min(0)] public float SecondsPerShake = 0.08f;
        [Min(0)] public float HighlightSeconds = 0.12f;
        [Range(0, 1)] public float DimmedBrightness = 0.72f;

        [Header("Poem")]
        public VnPoemMode PoemMode = VnPoemMode.Auto;
        [Tooltip("How long each line takes to appear.")]
        [Min(0)] public float PoemLineFadeSeconds = 1f;
        [Tooltip("Auto mode: pause after a line has fully appeared, before the next one starts.")]
        [Min(0)] public float PoemLineHoldSeconds = 1.5f;
        [Tooltip("Show the poem in the dialogue box. Off = centered without the box.")]
        public bool PoemInDialogueBox = true;
        [Tooltip("Fade of the centered poem after the closing input.")]
        [Min(0)] public float PoemFadeOutSeconds;

        [Tooltip("How long a place caption that takes no input stays.")]
        [Min(0)] public float AutoCaptionSeconds = 2.2f;

        [Header("wait=1 on audio rows. The guide makes no exception for sound")]
        [Tooltip("The dialogue of the same step starts after the bgm fade.")]
        public bool BgmHoldsDialogue = true;
        [Tooltip("The dialogue of the same step starts after the sound has ended.")]
        public bool SfxHoldsDialogue = true;

        [Header("Behaviour the source documents do not define")]
        [Tooltip("Input while an effect is running may finish the text, but never advances.")]
        public bool CompleteTypingDuringEffects = true;
        [Tooltip("The next step waits until the bgm fade ends.")]
        public bool BgmBlocksStep;
        [Tooltip("The next step waits until the sound effect has played to its end.")]
        public bool SfxBlocksStep;
        [Tooltip("dim on = darkened. Turn off if planning defines on as highlighted.")]
        public bool DimOnMeansDarkened = true;
        public bool ClearCgOnSceneChange = true;
        [Min(0)] public float SceneChangeCharacterFadeSeconds;
        [Tooltip("Keep the last line on screen during steps that only play effects.")]
        public bool KeepDialogueDuringEffectSteps = true;
        [Tooltip("Hide the normal dialogue box while the screen is fully black.")]
        public bool HideDialogueOnBlackout;
    }
}
