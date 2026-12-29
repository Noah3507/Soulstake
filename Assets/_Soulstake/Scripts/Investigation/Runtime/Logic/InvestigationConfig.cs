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

        [Header("Provisional: visits and the demon's special talk")]
        [Tooltip("The starting place is one of the visited places.")]
        public bool StartCountsAsVisited = true;
        [Tooltip("On a move that also starts a first visit, the special talk waits for the next move. Off = both play, visit first.")]
        public bool TalkWaitsForFirstVisit = true;

        [Header("Provisional: which line the demon says when clicked")]
        [Tooltip("Key of the line for the very first click. Empty = none.")]
        public string FirstLineKey = "first";
        [Tooltip("Most urgent first. incense = low or half, place = current place ID, memos = few or many. Anything else is used as a key.")]
        public string[] LinePriority = { "incense", "place", "memos", "any" };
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
