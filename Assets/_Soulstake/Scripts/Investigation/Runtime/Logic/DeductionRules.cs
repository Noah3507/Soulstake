using System;
using System.Collections.Generic;
using System.Linq;

namespace Soulstake.Investigation
{
    /// <summary>Why the final accusation cannot start now. In the order in which it is checked.</summary>
    public enum AccusationBlock { None, NobodyHere, NoSuspect, RuledOut }

    /// <summary>A rebuttal together with what it really asks about. Wrong choices may share one rebuttal.</summary>
    public readonly struct Question
    {
        public readonly InvestigationRebuttal Rebuttal;
        /// <summary>The chosen person, motive or place.</summary>
        public readonly string Target;

        public Question(InvestigationRebuttal rebuttal, string target)
        {
            Rebuttal = rebuttal;
            Target = target;
        }

        /// <summary>Tells two wrong places apart although they share a rebuttal.</summary>
        public string Key => Rebuttal.Id + ":" + Target;
    }

    /// <summary>How a place or a motive stands in the choice.</summary>
    public enum ChoiceMark { None, Chosen, Proven, RuledOut }

    /// <summary>One suspect in the list of proofs.</summary>
    public readonly struct ProofEntry
    {
        public readonly InvestigationPerson Person;
        /// <summary>Accused now. Nothing else is told about this one, guilty or not.</summary>
        public readonly bool Accused;
        public readonly bool RuledOut;
        /// <summary>Owned memos that speak for the person.</summary>
        public readonly IReadOnlyList<InvestigationMemo> Clearing;

        public ProofEntry(InvestigationPerson person, bool accused, bool ruledOut, IReadOnlyList<InvestigationMemo> clearing)
        {
            Person = person;
            Accused = accused;
            RuledOut = ruledOut;
            Clearing = clearing;
        }
    }

    /// <summary>The final accusation. Pure functions over data and state, like <see cref="InvestigationRules"/>.</summary>
    public static class DeductionRules
    {
        // ---- Choosing ----

        /// <param name="person">The selected person. Null: nobody is here.</param>
        public static AccusationBlock CanAccuse(InvestigationState state, InvestigationPerson person) =>
            person == null ? AccusationBlock.NobodyHere : !person.Suspect ? AccusationBlock.NoSuspect
                : IsRuledOut(state, RebuttalStage.Who, person.Id) ? AccusationBlock.RuledOut : AccusationBlock.None;

        public static string RuledOutKey(RebuttalStage stage, string id) => $"{stage.ToString().ToLowerInvariant()}:{id}";

        public static bool IsRuledOut(InvestigationState state, RebuttalStage stage, string id) => state.Deduction.RuledOut.Contains(RuledOutKey(stage, id));

        /// <summary>Different places the case has. As many must be chosen.</summary>
        public static int PlacesNeeded(InvestigationData data) =>
            data.Rebuttals.Where(r => r.Normal && r.Stage == RebuttalStage.Where).Select(r => r.Target).Distinct().Count();

        /// <summary>Everything is chosen. Says nothing about whether it is right.</summary>
        public static bool IsComplete(InvestigationData data, InvestigationState state) =>
            state.Deduction.Suspect.Length > 0 && state.Deduction.Motive.Length > 0 && state.Deduction.Places.Count == PlacesNeeded(data);

        /// <summary>One of its rebuttals is solved, so changing it could only cost incense.</summary>
        public static bool MotiveLocked(InvestigationData data, InvestigationState state) =>
            state.Deduction.Motive.Length > 0 && data.Rebuttals.Exists(r => r.Stage == RebuttalStage.Why && r.Target == state.Deduction.Motive && IsSolved(state, r));

        public static bool PlaceProven(InvestigationData data, InvestigationState state, string place) =>
            data.Rebuttals.Exists(r => r.Stage == RebuttalStage.Where && r.Target == place && IsSolved(state, r));

        public static ChoiceMark PlaceMark(InvestigationData data, InvestigationState state, string place) =>
            IsRuledOut(state, RebuttalStage.Where, place) ? ChoiceMark.RuledOut : !state.Deduction.Places.Contains(place) ? ChoiceMark.None
                : PlaceProven(data, state, place) ? ChoiceMark.Proven : ChoiceMark.Chosen;

        public static ChoiceMark MotiveMark(InvestigationData data, InvestigationState state, string memo) =>
            IsRuledOut(state, RebuttalStage.Why, memo) ? ChoiceMark.RuledOut : state.Deduction.Motive != memo ? ChoiceMark.None
                : MotiveLocked(data, state) ? ChoiceMark.Proven : ChoiceMark.Chosen;

        /// <summary>Counted from 1: the place the demon asks about now, whether it is right or wrong.</summary>
        public static int PlaceNumber(InvestigationData data, InvestigationState state) => 1 + data.Places.Count(p => PlaceProven(data, state, p.Id));

        /// <summary>
        /// The accused person always looks the same. Accusing is free, so anything else would give the culprit away to
        /// whoever accuses everybody once.
        /// </summary>
        public static List<ProofEntry> ProofList(InvestigationData data, InvestigationState state) =>
            data.People.Where(p => p.Suspect).Select(p => p.Id == state.Deduction.Suspect
                ? new ProofEntry(p, true, false, Array.Empty<InvestigationMemo>())
                : new ProofEntry(p, false, IsRuledOut(state, RebuttalStage.Who, p.Id), state.Memos.Select(data.FindMemo).Where(m => m.Clears.Contains(p.Id)).ToList())).ToList();

        // ---- Rebuttals ----

        /// <summary>
        /// What the demon asks about this choice, in order: the rows of the table for the person, for the motive, for the
        /// right places, and at last the wrong places. The order in which the places were chosen tells nothing.
        /// </summary>
        public static List<Question> Questions(InvestigationData data, InvestigationState state)
        {
            var result = new List<Question>();
            var chosen = state.Deduction;
            void About(RebuttalStage stage, string target)
            {
                if (target.Length == 0) return;
                var own = data.Rebuttals.Where(r => r.Stage == stage && r.Target == target).ToList();
                result.AddRange((own.Count > 0 ? own : data.Rebuttals.Where(r => r.Stage == stage && r.Target == null)).Select(r => new Question(r, target)));
            }
            About(RebuttalStage.Who, chosen.Suspect);
            About(RebuttalStage.Why, chosen.Motive);
            var right = data.Rebuttals.Where(r => r.Normal && r.Stage == RebuttalStage.Where && chosen.Places.Contains(r.Target)).ToList();
            result.AddRange(right.Select(r => new Question(r, r.Target)));
            foreach (var place in chosen.Places.Where(p => !right.Exists(r => r.Target == p))) About(RebuttalStage.Where, place);
            return result;
        }

        public static string GivenKey(InvestigationRebuttal rebuttal, string memo) => rebuttal.Id + ":" + memo;

        /// <summary>Accepted memos of a rebuttal.</summary>
        public static int GivenCount(InvestigationState state, InvestigationRebuttal rebuttal) => rebuttal.Proofs.Count(m => state.Deduction.Given.Contains(GivenKey(rebuttal, m)));

        public static bool IsSolved(InvestigationState state, InvestigationRebuttal rebuttal) =>
            rebuttal.Normal && GivenCount(state, rebuttal) >= (rebuttal.Kind == RebuttalKind.All ? rebuttal.Proofs.Length : 1);

        public static int SolvedCount(InvestigationData data, InvestigationState state) => data.Rebuttals.Count(r => IsSolved(state, r));

        /// <summary>The first unsolved one, or null. Null alone does not mean victory: see <see cref="IsWon"/>.</summary>
        public static Question? Current(InvestigationData data, InvestigationState state)
        {
            foreach (var question in Questions(data, state))
                if (!IsSolved(state, question.Rebuttal)) return question;
            return null;
        }

        /// <summary>The bet with this person is on and nothing has to be chosen again.</summary>
        public static bool BetRunning(InvestigationData data, InvestigationState state) =>
            state.Deduction.Bets.Contains(state.Deduction.Suspect) && IsComplete(data, state);

        /// <summary>
        /// A complete bet with nothing left to ask. Not tied to any rebuttal: after a wrong place any of them can be the
        /// last one.
        /// </summary>
        public static bool IsWon(InvestigationData data, InvestigationState state) =>
            !InvestigationRules.IsDefeated(state) && BetRunning(data, state) && Current(data, state) == null;

        /// <summary>Neither accepted nor refused in this rebuttal before.</summary>
        public static bool CanPresent(InvestigationState state, InvestigationRebuttal rebuttal, string memo) =>
            rebuttal.Normal && state.Memos.Contains(memo) && !state.Deduction.Given.Contains(GivenKey(rebuttal, memo)) && !IsRefused(state, rebuttal, memo);

        public static bool IsRefused(InvestigationState state, InvestigationRebuttal rebuttal, string memo) => state.Deduction.Refused.Contains(GivenKey(rebuttal, memo));

        /// <summary>The next memo or retreat brings the companion with the missing memo.</summary>
        public static bool SupportWaits(InvestigationState state, InvestigationRebuttal rebuttal) => rebuttal.Support != null && !state.Memos.Contains(rebuttal.Support);

        // ---- Scenes ----

        private static bool IsEnding(InvestigationData data, SceneCall call) =>
            call.Action == CallAction.Rebuttal && data.Calls.Exists(c => c.Action == CallAction.Progress && c.Key == CallAction.Victory && c.Scene == call.Scene);

        /// <summary>The scene whose end means that the call is over. The ending is no part of any rebuttal.</summary>
        public static SceneCall LastScene(InvestigationData data, string action, string key) =>
            data.Calls.LastOrDefault(c => c.Action == action && c.Key == key && !IsEnding(data, c));

        /// <summary>
        /// Scenes of a call that plays once and was perhaps broken off. Once it is over it stays over, even when a
        /// condition of one of its scenes becomes true later. A scene that failed is not over: nothing goes on without it.
        /// </summary>
        public static List<string> Rest(InvestigationData data, InvestigationState state, string action, string key)
        {
            var last = LastScene(data, action, key);
            if (last == null || state.PlayedScenes.Contains(last.Scene)) return new List<string>();
            var ending = data.Calls.Where(c => IsEnding(data, c)).Select(c => c.Scene).ToList();
            var scenes = InvestigationRules.Scenes(data, state, action, key);
            scenes.RemoveAll(s => ending.Contains(s) || state.PlayedScenes.Contains(s));
            return scenes;
        }

        /// <summary>
        /// What must still be played before the demon goes on, one call at a time: the declaration, the solved rebuttals
        /// of the choice, the help of the companion, and the first of several memos. Derived, so whatever broke off comes back by itself.
        /// Rebuttals after the current one count too: a place that was swapped in can be asked about before them.
        /// </summary>
        public static List<string> Waiting(InvestigationData data, InvestigationState state)
        {
            if (!BetRunning(data, state)) return new List<string>();
            var scenes = Rest(data, state, CallAction.Declaration, state.Deduction.Suspect);
            foreach (var question in Questions(data, state))
            {
                if (scenes.Count > 0) return scenes;
                var solved = IsSolved(state, question.Rebuttal);
                if (question.Rebuttal.Support != null && state.Memos.Contains(question.Rebuttal.Support))
                    scenes = Rest(data, state, CallAction.Progress, CallAction.Rescue);
                if (scenes.Count == 0 && solved) scenes = Rest(data, state, CallAction.Rebuttal, question.Rebuttal.Id);
                else if (scenes.Count == 0 && question.Rebuttal.Kind == RebuttalKind.All)
                {
                    // The scene depends on which memo was the first one.
                    var first = question.Rebuttal.Proofs.Where(m => state.Deduction.Given.Contains(GivenKey(question.Rebuttal, m)))
                        .OrderBy(m => state.Deduction.Given.IndexOf(GivenKey(question.Rebuttal, m))).FirstOrDefault();
                    if (first != null) scenes = Rest(data, state, CallAction.Progress, CallAction.FirstProofKey(first));
                }
                // Until the person is settled, the rest would be told to the wrong one.
                if (!solved && question.Rebuttal.Stage == RebuttalStage.Who) break;
            }
            return scenes;
        }

        /// <summary>Scenes of the ending that have not been played to their end.</summary>
        public static List<string> Ending(InvestigationData data, InvestigationState state)
        {
            var scenes = InvestigationRules.Scenes(data, state, CallAction.Progress, CallAction.Victory);
            scenes.RemoveAll(state.PlayedScenes.Contains);
            return scenes;
        }
    }
}
