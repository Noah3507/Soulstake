using System;
using System.Collections.Generic;
using Soulstake.VisualNovel;

namespace Soulstake.Investigation
{
    /// <summary>What the thread test left at a place. Drawn as a mark on the board.</summary>
    public enum ThreadState { None, White, Tremble, Black }

    public sealed class InvestigationPlace
    {
        public string Id;
        public string Name;
        /// <summary>0..1 from the left and from the far edge of the board.</summary>
        public float X, Y;
        public ThreadState Thread;
        public string[] Neighbours = Array.Empty<string>();
    }

    public sealed class InvestigationPerson
    {
        public string Id;
        public string Name;
        public string PlaceId;
    }

    public sealed class InvestigationMemo
    {
        public string Id;
        public string PlaceId;
        /// <summary>In the notebook from the beginning.</summary>
        public bool OwnedAtStart;
    }

    /// <summary>One short line of the demon. The polite form is for after the name has been revealed.</summary>
    public sealed class DemonLine
    {
        public string Key;
        public string Text;
        public string RevealedText;
    }

    /// <summary>One scene that an action may play, with the conditions for it. See <see cref="CallCondition"/>.</summary>
    public sealed class SceneCall
    {
        public string Action;
        public string Key;
        public string Scene;
        /// <summary>Every one must hold. Empty: always true.</summary>
        public CallCondition[] All = Array.Empty<CallCondition>();
        /// <summary>At least one must hold. Empty: always true.</summary>
        public CallCondition[] Any = Array.Empty<CallCondition>();
    }

    public enum CallConditionKind { HasMemo, PlayedScene, VisitedPlaces }

    public sealed class CallCondition
    {
        public CallConditionKind Kind;
        public bool Negated;
        /// <summary>Memo or scene ID.</summary>
        public string Id;
        /// <summary>Smallest number of visited places.</summary>
        public int Count;
    }

    /// <summary>Names of the actions in the call table that this step runs. The other rows are only checked.</summary>
    public static class CallAction
    {
        public const string Progress = "진행";
        public const string Intro = "intro";
        public const string Board = "board";
        public const string DemonTalk = "road";
        /// <summary>The key is the place ID.</summary>
        public const string FirstVisit = "첫방문";
    }

    /// <summary>Validated, read-only data of one chapter. Built by <see cref="InvestigationLoader"/>.</summary>
    public sealed class InvestigationData
    {
        public string Chapter;
        public string DetectiveStart;
        public string ShadowStart;
        /// <summary>In half segments.</summary>
        public int MaxIncense;
        public VnScenario Scenario;
        public readonly List<InvestigationPlace> Places = new List<InvestigationPlace>();
        public readonly List<InvestigationPerson> People = new List<InvestigationPerson>();
        public readonly List<InvestigationMemo> Memos = new List<InvestigationMemo>();
        public readonly List<DemonLine> DemonLines = new List<DemonLine>();
        public readonly List<SceneCall> Calls = new List<SceneCall>();
        /// <summary>Text IDs of the lines that start only once the demon is in view.</summary>
        public readonly HashSet<string> DemonViewLines = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>Staging instructions that nothing plays yet.</summary>
        public int PendingDirections;

        public InvestigationPlace FindPlace(string id) => Places.Find(p => p.Id == id);
        public InvestigationMemo FindMemo(string id) => Memos.Find(m => m.Id == id);
    }
}
