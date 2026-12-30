using System;
using System.Collections.Generic;
using System.Linq;

namespace Soulstake.Investigation
{
    /// <summary>One playthrough. The only place that changes <see cref="InvestigationState"/>.</summary>
    public sealed class InvestigationSession
    {
        /// <summary>Scenes that broke off with an error. Broken data would fail every time, so they are not started again.</summary>
        private readonly HashSet<string> _broken = new HashSet<string>();
        private List<DemonLine> _lines = new List<DemonLine>();
        private int _nextLine;

        public InvestigationData Data { get; }
        public InvestigationConfig Config { get; }
        public InvestigationState State { get; }
        /// <summary>Started from a hand-made state for a review. Must never be saved as real progress.</summary>
        public bool IsReviewState { get; }
        public MoveResult? LastMove { get; private set; }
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
            if (State.Request.Active || !InvestigationRules.CanMove(Data, State, to)) return false;
            move = InvestigationRules.Move(Data, State, to, _broken);
            State.Detective = move.To;
            State.Shadow = move.ShadowTo;
            if (!State.Visited.Contains(move.To)) State.Visited.Add(move.To);
            LastMove = move;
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
            if (State.Request.Active || spot == null || spot.PlaceId != State.Detective) return false;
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

        /// <summary>Null while scenes play, too.</summary>
        private InvestigationPerson PersonHere(string id)
        {
            var person = State.Request.Active ? null : Data.FindPerson(id);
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
            if (broken) _broken.UnionWith(State.Request.Scenes.Except(completed).Take(1));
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

        /// <summary>Casual before the name is revealed, polite afterwards.</summary>
        private string Words(DemonLine line) => InvestigationRules.NameRevealed(Data, State) ? line.RevealedText : line.Text;

        /// <summary>The next line for a click on the demon, or null when the table has none that fits.</summary>
        public string NextDemonLine()
        {
            if (FirstLineWaits) return SayFirstLine();
            State.DemonHasSpoken = true;
            var lines = InvestigationRules.DemonLines(Data, State, Config);
            if (!lines.SequenceEqual(_lines))
            {
                _lines = lines;
                _nextLine = 0;
            }
            return lines.Count == 0 ? null : Words(lines[_nextLine++ % lines.Count]);
        }
    }
}
