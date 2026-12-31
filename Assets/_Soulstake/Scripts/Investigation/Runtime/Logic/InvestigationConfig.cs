using System;
using UnityEngine;

namespace Soulstake.Investigation
{
    /// <summary>Rules and times. Values marked provisional wait for a planning decision.</summary>
    [Serializable]
    public sealed class InvestigationConfig
    {
        [Header("Times in seconds")]
        [Min(0.01f)] public float LookSeconds = 0.42f;
        [Min(0.01f)] public float WalkSeconds = 0.42f;
        [Min(0.01f)] public float HandSeconds = 1.4f;
        [Tooltip("When the hand puts the shadow down, counted from the start of the hand.")]
        [Min(0)] public float ShadowPlacedSeconds = 0.9f;

        [Tooltip("How long the incense takes to burn down or grow back to a new length.")]
        [Min(0.01f)] public float IncenseSeconds = 1.4f;
        [Tooltip("The cut-in of the first solved contradiction, and of those after it. Both contain the hold.")]
        [Min(0.01f)] public float FirstVerdictSeconds = 1.45f;
        [Min(0.01f)] public float VerdictSeconds = 1.05f;
        [Tooltip("How long the finished cut-in stands still at its end.")]
        [Min(0)] public float VerdictHoldSeconds = 0.45f;

        [Tooltip("The other cut-ins: the bet is on, the demon objects, and the last word.")]
        [Min(0.01f)] public float BetSeconds = 1.6f;
        [Min(0.01f)] public float RebuttalSeconds = 1.2f;
        [Min(0.01f)] public float VictorySeconds = 1.45f;

        [Header("Visits")]
        [Tooltip("The starting place is one of the visited places.")]
        public bool StartCountsAsVisited = true;

        [Header("What the demon says")]
        [Tooltip("Key of the line said once after the opening, or on the very first click when the opening was skipped. Empty = none.")]
        public string FirstLineKey = "first";
        [Tooltip("On a click, most urgent first. verdict = hit or miss, incense = low or half, near = the shadow is here or next door, place = current place ID, memos = few or many. Anything else is used as a key. Keys without a line are passed over.")]
        public string[] LinePriority = { "verdict", "incense", "near", "place", "memos", "any" };
        [Tooltip("In half segments: 'low' up to here.")]
        public int LowIncense = 2;
        [Tooltip("In half segments: 'half' up to here.")]
        public int HalfIncense = 5;
        [Tooltip("Owned memos: 'few' up to here.")]
        public int FewMemos = 7;
        [Tooltip("Owned memos: 'many' from here.")]
        public int ManyMemos = 18;
    }
}
