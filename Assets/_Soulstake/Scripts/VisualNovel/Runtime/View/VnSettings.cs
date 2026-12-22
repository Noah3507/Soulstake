using System;
using TMPro;
using UnityEngine;

namespace Soulstake.VisualNovel
{
    [Serializable]
    public sealed class VnTextLook
    {
        public VnTextStyle Style;
        public Color Color = Color.white;
        [Min(1)] public float FontSize = 40;
        public TextAlignmentOptions Alignment = TextAlignmentOptions.TopLeft;
    }

    /// <summary>Tunable presentation values. Never written at runtime.</summary>
    [CreateAssetMenu(menuName = "Soulstake/Visual Novel/Settings")]
    public sealed class VnSettings : ScriptableObject
    {
        public VnEngineConfig Engine = new VnEngineConfig();

        [Header("Text")]
        public Font Font;
        public VnTextLook[] Looks = Array.Empty<VnTextLook>();

        [Header("Stage, pixels at 1920x1080")]
        [Min(0)] public float SlotDistance = 560;
        [Min(1)] public float CharacterHeight = 900;
        [Min(0)] public float PixelsPerShakeStrength = 4;
        [Range(0, 1)] public float FlashOpacity = 0.9f;

        [Header("Temporary resources")]
        public Sprite Silhouette;
        public AudioClip TemporaryBgm;
        public AudioClip TemporarySfx;

        [Header("Audio")]
        [Range(0, 1)] public float BgmVolume = 0.6f;
        [Range(0, 1)] public float SfxVolume = 0.8f;

        public VnTextLook LookFor(VnTextStyle style) =>
            Array.Find(Looks, l => l.Style == style) ?? Array.Find(Looks, l => l.Style == VnTextStyle.Normal) ?? new VnTextLook();
    }
}
