using System;
using System.Collections.Generic;
using Soulstake.VisualNovel;

namespace Soulstake.Investigation
{
    /// <summary>What the thread test left at a place. Drawn as a mark on the board.</summary>
    public enum ThreadState { None, White, Tremble, Black }

    /// <summary>Ways to talk to a person. The lower case names are the keys of the call table.</summary>
    public enum Approach { Listen, Recall, Ask, Share }

    public enum MemoKind { Claim, Testimony, Trace, Motive }

    /// <summary>How a memo gets into the notebook.</summary>
    public enum MemoSource { Start, Search, Testimony, Rebuttal }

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
        public string Temper;
        /// <summary>Approaches that work. Empty: this person cannot be talked to and has no favor.</summary>
        public Approach[] Likes = Array.Empty<Approach>();
        /// <summary>Memos of the testimonies, in the order they are told.</summary>
        public string[] Testimonies = Array.Empty<string>();
        public bool Suspect;

        public bool HasFavor => Likes.Length > 0;
    }

    public sealed class InvestigationMemo
    {
        public string Id;
        public MemoKind Kind;
        public string PlaceId;
        /// <summary>Null when nobody said it.</summary>
        public string SpeakerId;
        public string Text;
        public MemoSource Source;
        /// <summary>What a testimony needs: favor, owned memos and claims that have been contradicted.</summary>
        public int Favor;
        public string[] Needs = Array.Empty<string>();
        public string[] NeedsSolved = Array.Empty<string>();
        /// <summary>People the memo is about.</summary>
        public string[] About = Array.Empty<string>();
        /// <summary>People it speaks for. Shown in the list of proofs, never used to judge anything.</summary>
        public string[] Clears = Array.Empty<string>();

        /// <summary>In the notebook from the beginning.</summary>
        public bool OwnedAtStart => Source == MemoSource.Start;
    }

    /// <summary>Something to look at in a place.</summary>
    public sealed class InvestigationSpot
    {
        /// <summary>place_number</summary>
        public string Id;
        public string PlaceId;
        public string Name;
        /// <summary>Null when it holds none.</summary>
        public string MemoId;
        /// <summary>From the top left, in pixels of the search picture. See <see cref="InvestigationSettings.SearchSize"/>.</summary>
        public int X, Y, Width, Height;
        /// <summary>Name of the screen it is on. Null: the main one of the place.</summary>
        public string Screen;
    }

    /// <summary>A claim and the memo that shows it to be false.</summary>
    public sealed class InvestigationContradiction
    {
        public string Claim;
        public string Proof;
        /// <summary>Where the claim is answered. Not the place of its memo. Null: at once, wherever the detective is.</summary>
        public string PlaceId;
    }

    /// <summary>What a rebuttal asks about: the culprit, the motive or the places. In the order they are asked.</summary>
    public enum RebuttalStage { Who, Why, Where }

    public enum RebuttalKind
    {
        /// <summary>One of the memos settles it.</summary>
        Any,
        /// <summary>It takes all of the memos, in any order.</summary>
        All,
        /// <summary>The choice was wrong. No memo settles it.</summary>
        Wrong
    }

    /// <summary>One objection of the demon to the final accusation. Their order in the table is the order they are asked.</summary>
    public sealed class InvestigationRebuttal
    {
        public string Id;
        public RebuttalStage Stage;
        /// <summary>Person, motive memo or place. Null: any that has no row of its own.</summary>
        public string Target;
        public string Text;
        public string[] Proofs = Array.Empty<string>();
        public RebuttalKind Kind;
        /// <summary>A memo the companion hands over during this rebuttal, or null.</summary>
        public string Support;

        public bool Normal => Kind != RebuttalKind.Wrong;
    }

    /// <summary>Another version of a line, for when its conditions hold.</summary>
    public sealed class LineVariant
    {
        public string TextId;
        public string Speaker;
        public string Text;
        public CallCondition[] All = Array.Empty<CallCondition>();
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

    public enum CallConditionKind { HasMemo, PlayedScene, VisitedPlaces, ExaminedSpot }

    public sealed class CallCondition
    {
        public CallConditionKind Kind;
        public bool Negated;
        /// <summary>Memo, scene or spot ID.</summary>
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
        /// <summary>A claim was solved away from the place where it is answered.</summary>
        public const string Later = "later";
        /// <summary>The incense has burned down.</summary>
        public const string Defeat = "bad";
        /// <summary>The key is the place ID.</summary>
        public const string FirstVisit = "첫방문";
        /// <summary>The key is the spot ID.</summary>
        public const string Examine = "조사";
        /// <summary>The key is the memo of the testimony.</summary>
        public const string Testimony = "심문";
        /// <summary>What the detective says. The key is the approach.</summary>
        public const string Approach = "접근";
        /// <summary>The answer to a fitting approach. See <see cref="TalkKey"/>.</summary>
        public const string Talk = "대화";
        /// <summary>The answer to any other approach. The key is the person ID.</summary>
        public const string Refusal = "실패";

        /// <summary>The answer to a solved claim. The key is the claim.</summary>
        public const string Contradiction = "모순";
        /// <summary>The detective accuses somebody. The key is the person ID. Most suspects have none.</summary>
        public const string Accusation = "지목";
        /// <summary>The bet is on. The key is the person ID. Most suspects have none.</summary>
        public const string Declaration = "선언";
        /// <summary>A rebuttal is solved. The key is the rebuttal ID.</summary>
        public const string Rebuttal = "반론승리";
        /// <summary>Every rebuttal is solved: the ending of the chapter.</summary>
        public const string Victory = "win";
        /// <summary>A wrong memo or choice in the final accusation, and the one for <see cref="InvestigationData.MissPerson"/>.</summary>
        public const string Fail = "fail", Miss = "miss";
        /// <summary>The companion hands over the memo that is missing.</summary>
        public const string Rescue = "rescue";
        private const string FirstProof = "첫제출";

        /// <summary>The first of several memos has been accepted.</summary>
        public static string FirstProofKey(string memo) => memo + FirstProof;
        /// <summary>The memo of such a key, or null.</summary>
        public static string FirstProofMemo(string key) => key.EndsWith(FirstProof, StringComparison.Ordinal) ? key.Substring(0, key.Length - FirstProof.Length) : null;

        public static string Key(Approach approach) => approach.ToString().ToLowerInvariant();
        public static string TalkKey(string person, int favor) => $"{person} +{favor}";

        /// <summary>Whether this step runs the call. Later steps only have their references checked.</summary>
        public static bool IsActive(string action, string key) =>
            action == Progress
                ? key == Intro || key == Board || key == DemonTalk || key == Later || key == Defeat || key == Victory || key == Fail || key == Miss || key == Rescue
                  || FirstProofMemo(key) != null
                : action == FirstVisit || action == Examine || action == Testimony || action == Approach || action == Talk || action == Refusal
                  || action == Contradiction || action == Accusation || action == Declaration || action == Rebuttal;
    }

    /// <summary>Validated, read-only data of one chapter. Built by <see cref="InvestigationLoader"/>.</summary>
    public sealed class InvestigationData
    {
        public string Chapter;
        public string DetectiveStart;
        public string ShadowStart;
        /// <summary>In half segments.</summary>
        public int MaxIncense;
        public int MaxFavor;
        /// <summary>What a right and a wrong contradiction change, in half segments.</summary>
        public int ContradictionWin, ContradictionLose;
        /// <summary>What every mistake in the final accusation costs, in half segments.</summary>
        public int BetLose;
        /// <summary>The suspect whose wrong accusation has a scene of its own. Null: none has.</summary>
        public string MissPerson;
        /// <summary>Shown when the chapter is over. Provisional, like the screen itself.</summary>
        public string EndLabel = "";
        /// <summary>Who announces the place a rebuttal asks about. Null: nobody does.</summary>
        public string PlaceSpeaker;
        public VnScenario Scenario;
        public readonly List<InvestigationPlace> Places = new List<InvestigationPlace>();
        public readonly List<InvestigationPerson> People = new List<InvestigationPerson>();
        public readonly List<InvestigationMemo> Memos = new List<InvestigationMemo>();
        public readonly List<InvestigationSpot> Spots = new List<InvestigationSpot>();
        public readonly List<InvestigationContradiction> Contradictions = new List<InvestigationContradiction>();
        public readonly List<InvestigationRebuttal> Rebuttals = new List<InvestigationRebuttal>();
        public readonly List<LineVariant> LineVariants = new List<LineVariant>();
        public readonly List<DemonLine> DemonLines = new List<DemonLine>();
        public readonly List<SceneCall> Calls = new List<SceneCall>();
        /// <summary>Text IDs of the lines that start only once the demon is in view.</summary>
        public readonly HashSet<string> DemonViewLines = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>Answers that already contain the words of the detective, so no approach line comes before them.</summary>
        public readonly HashSet<string> ScenesWithoutApproach = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>Names of the main search screens, for places that have more than one. By place ID.</summary>
        public readonly Dictionary<string, string> MainScreens = new Dictionary<string, string>(StringComparer.Ordinal);
        /// <summary>The scene that gives the demon a name. Null: he keeps none, and stays casual.</summary>
        public string RevealScene;
        /// <summary>Staging instructions that nothing plays yet.</summary>
        public int PendingDirections;

        public InvestigationPlace FindPlace(string id) => Places.Find(p => p.Id == id);
        public InvestigationMemo FindMemo(string id) => Memos.Find(m => m.Id == id);
        public InvestigationPerson FindPerson(string id) => People.Find(p => p.Id == id);
        public InvestigationRebuttal FindRebuttal(string id) => Rebuttals.Find(r => r.Id == id);
        public InvestigationSpot FindSpot(string id) => Spots.Find(s => s.Id == id);
        /// <summary>Null for a claim that nothing contradicts.</summary>
        public InvestigationContradiction FindContradiction(string claim) => Contradictions.Find(c => c.Claim == claim);
    }
}
