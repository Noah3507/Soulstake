using System;
using UnityEngine;

namespace Soulstake.VisualNovel
{
    public enum VnPoemMode
    {
        /// <summary>Each input adds one line.</summary>
        Click,
        /// <summary>Lines appear on their own; input can still bring the next one early.</summary>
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
        public VnPoemMode PoemMode = VnPoemMode.Click;
        [Min(0)] public float PoemLineFadeSeconds;
        [Min(0)] public float PoemAutoLineSeconds = 1.5f;
        [Min(0)] public float PoemFadeOutSeconds = 0.5f;

        [Header("Policies pending a planning decision")]
        [Tooltip("Input while an effect is running may finish the text, but never advances.")]
        public bool CompleteTypingDuringEffects = true;
        [Tooltip("The next step waits until the bgm fade ends.")]
        public bool BgmBlocksStep;
        [Tooltip("The next step waits until the sound effect has played to its end.")]
        public bool SfxBlocksStep;
        [Tooltip("wait=1 on a bgm row delays the dialogue of the same step until the fade ends.")]
        public bool BgmHoldsDialogue;
        [Tooltip("wait=1 on an sfx row delays the dialogue of the same step until the sound ends.")]
        public bool SfxHoldsDialogue;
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
