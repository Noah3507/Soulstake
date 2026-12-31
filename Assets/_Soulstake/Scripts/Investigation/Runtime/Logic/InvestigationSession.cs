using System;
using System.Collections.Generic;
using System.Linq;
using Soulstake.VisualNovel;

namespace Soulstake.Investigation
{
    /// <summary>What came of a contradiction. Everything in it has already happened.</summary>
    public readonly struct VerdictResult
    {
        public readonly string Claim;
        public readonly bool Correct;
        /// <summary>The first one of the game.</summary>
        public readonly bool First;
        public readonly int IncenseBefore, IncenseAfter;
        public readonly bool Defeated;
        /// <summary>The answer, a word that it has to wait, or the defeat. May be empty.</summary>
        public readonly IReadOnlyList<string> Scenes;

        public VerdictResult(string claim, bool correct, bool first, int before, int after, bool defeated, IReadOnlyList<string> scenes)
        {
            Claim = claim;
            Correct = correct;
            First = first;
            IncenseBefore = before;
            IncenseAfter = after;
            Defeated = defeated;
            Scenes = scenes;
        }
    }

    /// <summary>One playthrough. The only place that changes <see cref="InvestigationState"/>.</summary>
    public sealed partial class InvestigationSession
    {
        private const string Hit = "hit", Miss = "miss";

        /// <summary>Scenes that broke off with an error. Broken data would fail every time, so they are not started again.
        /// Not for the way through the final accusation, see <see cref="NextWaiting"/>.</summary>
        private readonly HashSet<string> _broken = new HashSet<string>();
        private List<DemonLine> _lines = new List<DemonLine>();
        private int _nextLine;
        /// <summary>How often each kind of remark has been made, so its lines take turns.</summary>
        private readonly Dictionary<string, int> _remarks = new Dictionary<string, int>();
        private DemonLine _lastLine;
        private string _verdict;

        public InvestigationData Data { get; }
        public InvestigationConfig Config { get; }
        public InvestigationState State { get; }
        /// <summary>Started from a hand-made state for a review. Must never be saved as real progress.</summary>
        public bool IsReviewState { get; }
        public MoveResult? LastMove { get; private set; }
        /// <summary>The last contradiction, for the review panel.</summary>
        public VerdictResult? LastVerdict { get; private set; }
        public bool Defeated => InvestigationRules.IsDefeated(State);
        /// <summary>Neither while scenes play nor after the end, good or bad, can anything be done.</summary>
        private bool Closed => State.Request.Active || Defeated || Won;
        /// <summary>Why the last action that was allowed could not start. Null when it did, or when it was not allowed.</summary>
        public string Problem { get; private set; }

        /// <summary>A new game.</summary>
        public InvestigationSession(InvestigationData data, InvestigationConfig config)
        {
            Data = data;
            Config = config;
            State = InvestigationRules.NewState(data, config);
        }

        /// <summary>For review tools and tests.</summary>
        public InvestigationSession(InvestigationData data, InvestigationConfig config, InvestigationState reviewState)
        {
            Data = data;
            Config = config;
            State = reviewState;
            IsReviewState = true;
        }

        /// <summary>
        /// Settles both positions, the visit and the scenes to play in one go. The screen follows later.
        /// Refused while scenes are playing and for places that are not next to the detective.
        /// </summary>
        public bool TryMove(string to, out MoveResult move)
        {
            move = default;
            if (Closed || !InvestigationRules.CanMove(Data, State, to)) return false;
            move = InvestigationRules.Move(Data, State, to, _broken);
            State.Detective = move.To;
            State.Shadow = move.ShadowTo;
            if (!State.Visited.Contains(move.To)) State.Visited.Add(move.To);
            LastMove = move;
            _verdict = null;
            return true;
        }

        // The three actions below work like a move: everything is decided from the state before, then settled in one
        // go, and the scenes only tell it. Nothing that happens to the scenes gives anything a second time.

        /// <summary>Looks at a spot of this place. Its memo comes with the first time.</summary>
        public bool TryExamine(string spotId, out IReadOnlyList<string> scenes)
        {
            scenes = Array.Empty<string>();
            Problem = null;
            var spot = Data.FindSpot(spotId);
            if (Closed || spot == null || spot.PlaceId != State.Detective) return false;
            if (!Playable(InvestigationRules.Scenes(Data, State, CallAction.Examine, spot.Id), out scenes)) return false;
            if (!State.Examined.Contains(spot.Id)) State.Examined.Add(spot.Id);
            Receive(spot.MemoId);
            return true;
        }

        /// <summary>Tries an approach on a person of this place. A fitting one raises the favor by one.</summary>
        public bool TryTalk(string personId, Approach approach, out IReadOnlyList<string> scenes)
        {
            scenes = Array.Empty<string>();
            Problem = null;
            var person = PersonHere(personId);
            if (person == null || !person.HasFavor || InvestigationRules.CanTalk(Data, State, person, approach) != ApproachBlock.None) return false;
            if (!Playable(InvestigationRules.TalkScenes(Data, State, person, approach, _broken), out scenes)) return false;
            var tried = InvestigationRules.TriedKey(person, approach);
            if (!State.Tried.Contains(tried)) State.Tried.Add(tried);
            if (Array.IndexOf(person.Likes, approach) < 0) return true;
            var favor = State.Favor.Find(f => f.Person == personId);
            if (favor == null) State.Favor.Add(favor = new PersonFavor { Person = personId });
            favor.Value++;
            return true;
        }

        /// <summary>Hears the next testimony of a person of this place and receives its memo.</summary>
        public bool TryAsk(string personId, out IReadOnlyList<string> scenes)
        {
            scenes = Array.Empty<string>();
            Problem = null;
            var person = PersonHere(personId);
            if (person == null || InvestigationRules.CanAsk(Data, State, person) != TestimonyBlock.None) return false;
            var memo = InvestigationRules.NextTestimony(Data, State, person).Id;
            if (!Playable(InvestigationRules.Scenes(Data, State, CallAction.Testimony, memo), out scenes)) return false;
            Receive(memo);
            return true;
        }

        /// <summary>
        /// Holds a memo against a claim. Settled at once and only once, like every other action. A pair that cannot be
        /// chosen changes nothing. Unlike there, broken scenes never take the result away: the case must go on.
        /// </summary>
        public bool TryContradict(string claim, string proof, out VerdictResult verdict)
        {
            verdict = default;
            Problem = null;
            if (Closed || !InvestigationRules.CanContradict(Data, State, claim, proof)) return false;
            var answer = Data.FindContradiction(claim);
            var correct = answer != null && answer.Proof == proof;
            var before = State.Incense;
            State.Incense = correct ? Math.Min(before + Data.ContradictionWin, Data.MaxIncense) : Math.Max(before - Data.ContradictionLose, 0);
            if (correct) State.Solved.Add(claim);
            _verdict = correct ? Hit : Miss;
            var scenes = !correct ? Defeated ? InvestigationRules.Scenes(Data, State, CallAction.Progress, CallAction.Defeat) : new List<string>()
                : answer.PlaceId == null || answer.PlaceId == State.Detective ? InvestigationRules.Answer(Data, State, claim, _broken)
                : InvestigationRules.Scenes(Data, State, CallAction.Progress, CallAction.Later);
            scenes.RemoveAll(_broken.Contains);
            LastVerdict = verdict = new VerdictResult(claim, correct, correct && IsFirstSuccess, before, State.Incense, Defeated, scenes);
            return true;
        }

        /// <summary>The next answer that can be given where the detective stands, or null. One claim at a time.</summary>
        public IReadOnlyList<string> NextAnswer()
        {
            var claim = InvestigationRules.WaitingAnswers(Data, State, _broken, true).FirstOrDefault();
            return claim == null ? null : InvestigationRules.Answer(Data, State, claim, _broken);
        }

        /// <summary>Solved claims that are still to be answered, anywhere.</summary>
        public IReadOnlyList<string> WaitingAnswers => InvestigationRules.WaitingAnswers(Data, State, _broken, false);

        /// <summary>Null while scenes play, too.</summary>
        private InvestigationPerson PersonHere(string id)
        {
            var person = Closed ? null : Data.FindPerson(id);
            return person != null && person.PlaceId == State.Detective ? person : null;
        }

        private void Receive(string memo)
        {
            if (memo != null && !State.Memos.Contains(memo)) State.Memos.Add(memo);
        }

        /// <summary>Leaves out scenes that failed before. An action with nothing to play must not give anything.</summary>
        private bool Playable(List<string> found, out IReadOnlyList<string> scenes)
        {
            found.RemoveAll(_broken.Contains);
            scenes = found;
            var missing = found.Find(s => Data.Scenario.FindScene(s) == null);
            Problem = missing != null ? "없는 장면입니다: " + missing : found.Count == 0 ? "재생할 장면이 없습니다." : null;
            return Problem == null;
        }

        public void BeginScenes(IReadOnlyList<string> scenes, bool returnToDemonView, bool returnToSearch = false)
        {
            if (State.Request.Active) throw new InvalidOperationException("이미 장면을 재생하고 있습니다.");
            State.Request = new SceneRequest { Scenes = scenes.ToList(), ReturnToDemonView = returnToDemonView, ReturnToSearch = returnToSearch };
        }

        public void SetScenePosition(int index, int step)
        {
            State.Request.Index = index;
            State.Request.Step = step;
        }

        /// <summary>
        /// Only scenes that played to their end count as played. The move or action that started them stays.
        /// </summary>
        /// <param name="broken">The scene after the completed ones failed, instead of being cancelled.</param>
        public void EndScenes(IReadOnlyList<string> completed, bool broken)
        {
            foreach (var scene in completed)
                if (!State.PlayedScenes.Contains(scene)) State.PlayedScenes.Add(scene);
            if (broken)
            {
                // A list is refused as a whole, so look for those to blame. Otherwise it broke off in the first one left.
                var left = State.Request.Scenes.Except(completed).ToList();
                var unplayable = left.FindAll(s => VnRunner.SequenceError(Data.Scenario, new[] { s }) != null);
                _broken.UnionWith(unplayable.Count > 0 ? unplayable : left.Take(1));
            }
            State.Request = new SceneRequest();
        }

        private DemonLine FirstLine => Data.DemonLines.Find(l => l.Key == Config.FirstLineKey);

        /// <summary>The demon has not spoken yet and has a line for that.</summary>
        public bool FirstLineWaits => !State.DemonHasSpoken && FirstLine != null;

        /// <summary>The very first line. Call it only when the line is shown, because it counts as said from then on.</summary>
        public string SayFirstLine()
        {
            State.DemonHasSpoken = true;
            return Words(FirstLine);
        }

        /// <summary>What the demon says about a wrong contradiction, or null when the table has nothing.</summary>
        public string SayMissLine() => SayRemark(Miss);

        /// <summary>Only the lines of this key, in turn: the order for clicks would lead on to something else.</summary>
        private string SayRemark(string key)
        {
            var lines = Data.DemonLines.FindAll(l => l.Key == key);
            if (lines.Count == 0) return null;
            State.DemonHasSpoken = true;
            _remarks.TryGetValue(key, out var said);
            _remarks[key] = said + 1;
            return Words(lines[said % lines.Count]);
        }

        /// <summary>Casual before the name is revealed, polite afterwards.</summary>
        private string Words(DemonLine line)
        {
            _lastLine = line;
            return InvestigationRules.NameRevealed(Data, State) ? line.RevealedText : line.Text;
        }

        /// <summary>The next line for a click on the demon, or null when the table has none that fits.</summary>
        public string NextDemonLine()
        {
            if (FirstLineWaits) return SayFirstLine();
            State.DemonHasSpoken = true;
            var lines = InvestigationRules.DemonLines(Data, State, Config, _verdict);
            if (!lines.SequenceEqual(_lines))
            {
                _lines = lines;
                _nextLine = 0;
            }
            // Not what he has just said without being asked.
            if (lines.Count > 1 && lines[_nextLine % lines.Count] == _lastLine) _nextLine++;
            return lines.Count == 0 ? null : Words(lines[_nextLine++ % lines.Count]);
        }
    }
}
