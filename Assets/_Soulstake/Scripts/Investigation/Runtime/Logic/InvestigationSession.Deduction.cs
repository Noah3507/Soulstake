using System;
using System.Collections.Generic;
using System.Linq;

namespace Soulstake.Investigation
{
    public enum RebuttalOutcome
    {
        /// <summary>Accepted, but more memos are needed.</summary>
        Partial,
        Solved,
        /// <summary>The wrong memo, or a wrong choice that was admitted.</summary>
        Wrong,
        /// <summary>The companion brought the missing memo instead. Nothing was judged.</summary>
        Support,
        /// <summary>Back to the board without any cost.</summary>
        Retreat
    }

    /// <summary>What came of an answer to the demon. Everything in it has already happened.</summary>
    public readonly struct RebuttalResult
    {
        public readonly RebuttalOutcome Outcome;
        public readonly Question Question;
        /// <summary>The first success of the game, contradictions included.</summary>
        public readonly bool First;
        public readonly int IncenseBefore, IncenseAfter;
        public readonly bool Defeated;
        /// <summary>
        /// What follows a mistake, or the defeat. Everything else that a rebuttal has to tell comes from
        /// <see cref="InvestigationSession.NextWaiting"/> instead, because it must survive a break.
        /// </summary>
        public readonly IReadOnlyList<string> Scenes;

        public RebuttalResult(RebuttalOutcome outcome, Question question, bool first, int before, int after, bool defeated, IReadOnlyList<string> scenes)
        {
            Outcome = outcome;
            Question = question;
            First = first;
            IncenseBefore = before;
            IncenseAfter = after;
            Defeated = defeated;
            Scenes = scenes;
        }
    }

    // The final accusation. Every step is settled at once and only once, and the screen tells it afterwards.
    public sealed partial class InvestigationSession
    {
        private const string Lose = "lose", Back = "back";

        private DeductionState Deduction => State.Deduction;

        public bool Won => DeductionRules.IsWon(Data, State);
        /// <summary>The bet is on, everything is chosen, and the accused person is here.</summary>
        public bool Dueling => !Closed && DeductionRules.BetRunning(Data, State) && PersonHere(Deduction.Suspect) != null;
        /// <summary>What the demon asks now, or null.</summary>
        public Question? Asked => DeductionRules.BetRunning(Data, State) ? DeductionRules.Current(Data, State) : null;
        /// <summary>For the review panel.</summary>
        public RebuttalResult? LastRebuttal { get; private set; }
        private bool IsFirstSuccess => State.Solved.Count + DeductionRules.SolvedCount(Data, State) == 1;

        /// <summary>Accuses a suspect of this place. Free, and earlier choices and proofs stay.</summary>
        /// <param name="scenes">Once for each person. Most have none.</param>
        public bool TryAccuse(string personId, out IReadOnlyList<string> scenes)
        {
            scenes = Array.Empty<string>();
            Problem = null;
            var person = PersonHere(personId);
            if (person == null || DeductionRules.CanAccuse(State, person) != AccusationBlock.None) return false;
            Deduction.Suspect = person.Id;
            scenes = DeductionRules.Rest(Data, State, CallAction.Accusation, person.Id);
            return true;
        }

        private bool Choosing => !Closed && Deduction.Suspect.Length > 0;

        /// <summary>Chooses an owned motive, or takes it back.</summary>
        public bool TryChooseMotive(string memo)
        {
            if (!Choosing || !State.Memos.Contains(memo) || Data.FindMemo(memo).Kind != MemoKind.Motive || DeductionRules.IsRuledOut(State, RebuttalStage.Why, memo)
                || DeductionRules.MotiveLocked(Data, State)) return false;
            Deduction.Motive = Deduction.Motive == memo ? "" : memo;
            return true;
        }

        /// <summary>Chooses any place of the board, visited or not, or takes it back. A proven one stays.</summary>
        public bool TryTogglePlace(string place)
        {
            if (!Choosing || Data.FindPlace(place) == null || DeductionRules.IsRuledOut(State, RebuttalStage.Where, place) || DeductionRules.PlaceProven(Data, State, place)) return false;
            if (Deduction.Places.Remove(place)) return true;
            if (Deduction.Places.Count >= DeductionRules.PlacesNeeded(Data)) return false;
            Deduction.Places.Add(place);
            return true;
        }

        /// <summary>Everything is chosen and the accused person is here.</summary>
        public bool CanBet => Choosing && DeductionRules.IsComplete(Data, State) && PersonHere(Deduction.Suspect) != null;

        /// <param name="first">The first bet with this person, which is announced.</param>
        public bool TryBet(out bool first)
        {
            first = false;
            if (!CanBet) return false;
            first = !Deduction.Bets.Contains(Deduction.Suspect);
            if (first) Deduction.Bets.Add(Deduction.Suspect);
            return true;
        }

        /// <summary>Whether the current question is a new one. A question that was left and taken up again is not.</summary>
        public bool QuestionIsNew => Asked is Question question && !Deduction.Announced.Contains(question.Key);

        /// <summary>Call it when the cut-in of the current question starts.</summary>
        public void AnnounceQuestion()
        {
            if (QuestionIsNew) Deduction.Announced.Add(Asked.Value.Key);
        }

        /// <summary>Call it when the cut-in before the ending starts.</summary>
        public void AnnounceVictory() => Deduction.VictoryAnnounced = true;

        /// <summary>
        /// Presents one memo. A memo that was already accepted or refused here changes nothing. While the support is
        /// missing, any memo only brings it, and is not judged.
        /// </summary>
        public bool TryPresent(string memo, out RebuttalResult result)
        {
            result = default;
            if (!Dueling || !(Asked is Question question) || !DeductionRules.CanPresent(State, question.Rebuttal, memo)) return false;
            var rebuttal = question.Rebuttal;
            if (TrySupport(question, out result)) return true;
            var key = DeductionRules.GivenKey(rebuttal, memo);
            if (Array.IndexOf(rebuttal.Proofs, memo) < 0)
            {
                Deduction.Refused.Add(key);
                result = Lost(question, CallAction.Fail);
                return true;
            }
            Deduction.Given.Add(key);
            result = Settle(DeductionRules.IsSolved(State, rebuttal) ? RebuttalOutcome.Solved : RebuttalOutcome.Partial, question, new List<string>());
            return true;
        }

        /// <summary>Admits a wrong choice. Only now it costs anything, and only what was wrong has to be chosen again.</summary>
        public bool TryConcede(out RebuttalResult result)
        {
            result = default;
            if (!Dueling || !(Asked is Question question) || question.Rebuttal.Normal) return false;
            Deduction.RuledOut.Add(DeductionRules.RuledOutKey(question.Rebuttal.Stage, question.Target));
            if (question.Rebuttal.Stage == RebuttalStage.Who) Deduction.Suspect = "";
            else if (question.Rebuttal.Stage == RebuttalStage.Why) Deduction.Motive = "";
            else Deduction.Places.Remove(question.Target);
            result = Lost(question, question.Rebuttal.Stage == RebuttalStage.Who && question.Target == Data.MissPerson ? CallAction.Miss : CallAction.Fail);
            return true;
        }

        /// <summary>Back to the board, for nothing. While the support is missing it only brings that. A wrong choice must be admitted instead.</summary>
        public bool TryRetreat(out RebuttalResult result)
        {
            result = default;
            if (!Dueling || !(Asked is Question question) || !question.Rebuttal.Normal) return false;
            if (!TrySupport(question, out result)) result = Settle(RebuttalOutcome.Retreat, question, new List<string>());
            return true;
        }

        private bool TrySupport(Question question, out RebuttalResult result)
        {
            result = default;
            if (!DeductionRules.SupportWaits(State, question.Rebuttal)) return false;
            Receive(question.Rebuttal.Support);
            result = Settle(RebuttalOutcome.Support, question, new List<string>());
            return true;
        }

        /// <summary>The defeat takes the place of everything else that would follow a mistake.</summary>
        private RebuttalResult Lost(Question question, string call)
        {
            var before = State.Incense;
            State.Incense = Math.Max(before - Data.BetLose, 0);
            return Settle(RebuttalOutcome.Wrong, question, InvestigationRules.Scenes(Data, State, CallAction.Progress, Defeated ? CallAction.Defeat : call), before);
        }

        private RebuttalResult Settle(RebuttalOutcome outcome, Question question, List<string> scenes, int? before = null)
        {
            scenes.RemoveAll(_broken.Contains);
            var result = new RebuttalResult(outcome, question, outcome == RebuttalOutcome.Solved && IsFirstSuccess, before ?? State.Incense, State.Incense, Defeated, scenes);
            LastRebuttal = result;
            return result;
        }

        /// <summary>
        /// Scenes that must be over before the demon goes on, one call at a time, or null. Also what a break left over
        /// from an earlier visit. Scenes that failed stay in: they tell what the rest of the accusation builds on.
        /// </summary>
        public IReadOnlyList<string> NextWaiting()
        {
            var scenes = DeductionRules.Waiting(Data, State);
            return scenes.Count > 0 ? scenes : null;
        }

        /// <summary>
        /// What is left of the ending. Scenes that failed stay in: an ending that cannot be shown must not pass for one
        /// that was.
        /// </summary>
        public IReadOnlyList<string> EndingLeft => Won ? DeductionRules.Ending(Data, State) : new List<string>();

        /// <summary>After a wrong suspect, and after a retreat.</summary>
        public string SayLoseLine() => SayRemark(Lose);
        public string SayBackLine() => SayRemark(Back);
    }
}
