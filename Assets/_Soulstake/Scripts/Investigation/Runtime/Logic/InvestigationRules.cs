using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Soulstake.Investigation
{
    public enum ShadowMove
    {
        /// <summary>Both stood on the same place before the move.</summary>
        Rested,
        /// <summary>The detective walked onto the shadow.</summary>
        Met,
        Followed
    }

    public readonly struct MoveResult
    {
        public readonly string From, To, ShadowFrom, ShadowTo;
        public readonly ShadowMove Shadow;
        /// <summary>Scenes this move starts. Decided before the move changed anything else.</summary>
        public readonly IReadOnlyList<string> VisitScenes;
        /// <summary>The special talk of the demon, which plays after them.</summary>
        public readonly IReadOnlyList<string> TalkScenes;
        /// <summary>Both, in order.</summary>
        public IReadOnlyList<string> Scenes => VisitScenes.Concat(TalkScenes).ToList();

        public MoveResult(string from, string to, string shadowFrom, string shadowTo, ShadowMove shadow, IReadOnlyList<string> visitScenes, IReadOnlyList<string> talkScenes)
        {
            From = from;
            To = to;
            ShadowFrom = shadowFrom;
            ShadowTo = shadowTo;
            Shadow = shadow;
            VisitScenes = visitScenes;
            TalkScenes = talkScenes;
        }
    }

    /// <summary>Why a person tells nothing now. In the order in which it is checked.</summary>
    public enum TestimonyBlock { None, NothingLeft, Favor, Hiding }

    /// <summary>Why an approach cannot be used now.</summary>
    public enum ApproachBlock { None, FullFavor, NothingToRecall }

    /// <summary>Pure functions over data and state. Nothing here changes the state.</summary>
    public static class InvestigationRules
    {
        public static InvestigationState NewState(InvestigationData data, InvestigationConfig config)
        {
            var state = new InvestigationState
            {
                Chapter = data.Chapter, Detective = data.DetectiveStart, Shadow = data.ShadowStart, Incense = data.MaxIncense
            };
            state.Memos.AddRange(data.Memos.Where(m => m.OwnedAtStart).Select(m => m.Id));
            if (config.StartCountsAsVisited) state.Visited.Add(data.DetectiveStart);
            return state;
        }

        public static bool CanMove(InvestigationData data, InvestigationState state, string to) =>
            data.FindPlace(state.Detective).Neighbours.Contains(to);

        /// <summary>Roads between two places, or -1 when they are not connected.</summary>
        public static int Distance(InvestigationData data, string from, string to)
        {
            var distance = new Dictionary<string, int> { [from] = 0 };
            var queue = new Queue<string>();
            queue.Enqueue(from);
            while (queue.Count > 0)
            {
                var id = queue.Dequeue();
                if (id == to) return distance[id];
                foreach (var next in data.FindPlace(id)?.Neighbours ?? Array.Empty<string>())
                {
                    if (distance.ContainsKey(next)) continue;
                    distance[next] = distance[id] + 1;
                    queue.Enqueue(next);
                }
            }
            return -1;
        }

        /// <summary>Where the shadow goes when the detective walks from one place to another.</summary>
        public static ShadowMove MoveShadow(InvestigationData data, string from, string to, string shadow, out string shadowTo)
        {
            shadowTo = shadow;
            if (shadow == from) return ShadowMove.Rested;
            if (shadow == to) return ShadowMove.Met;
            var left = Distance(data, shadow, to);
            shadowTo = data.FindPlace(shadow).Neighbours.Where(n => Distance(data, n, to) == left - 1)
                .OrderBy(PlaceNumber).ThenBy(n => n, StringComparer.Ordinal).First();
            return ShadowMove.Followed;
        }

        /// <summary>The number in a place ID. IDs may skip numbers, and 10 comes after 2.</summary>
        private static int PlaceNumber(string id) =>
            int.TryParse(Regex.Match(id, @"\d+$").Value, out var number) ? number : int.MaxValue;

        public static bool Holds(CallCondition condition, InvestigationState state)
        {
            bool holds;
            switch (condition.Kind)
            {
                case CallConditionKind.HasMemo: holds = state.Memos.Contains(condition.Id); break;
                case CallConditionKind.PlayedScene: holds = state.PlayedScenes.Contains(condition.Id); break;
                case CallConditionKind.ExaminedSpot: holds = state.Examined.Contains(condition.Id); break;
                case CallConditionKind.VisitedPlaces: holds = state.Visited.Count >= condition.Count; break;
                default: throw new ArgumentOutOfRangeException(nameof(condition));
            }
            return holds != condition.Negated;
        }

        /// <summary>Scenes an action plays in this state. All conditions are evaluated together, before anything plays.</summary>
        public static List<string> Scenes(InvestigationData data, InvestigationState state, string action, string key) =>
            data.Calls.Where(c => c.Action == action && c.Key == key
                                  && c.All.All(x => Holds(x, state)) && (c.Any.Length == 0 || c.Any.Any(x => Holds(x, state))))
                .Select(c => c.Scene).ToList();

        /// <summary>Scenes that play only once. Those already finished, and those that cannot play, are left out.</summary>
        private static List<string> OnceOnly(InvestigationData data, InvestigationState state, string action, string key, ICollection<string> broken)
        {
            var scenes = Scenes(data, state, action, key);
            scenes.RemoveAll(s => state.PlayedScenes.Contains(s) || broken.Contains(s));
            return scenes;
        }

        /// <summary>The whole result of a legal move, computed from the state before it.</summary>
        /// <param name="broken">Scenes that failed before and must not hold anything else up.</param>
        public static MoveResult Move(InvestigationData data, InvestigationState state, string to, ICollection<string> broken)
        {
            if (!CanMove(data, state, to)) throw new InvalidOperationException("이어지지 않은 장소로는 이동할 수 없습니다.");
            var shadow = MoveShadow(data, state.Detective, to, state.Shadow, out var shadowTo);
            // Whether a place is new does not depend on it having scenes. A visit that broke off goes on first.
            var talk = state.Visited.Contains(to) ? OnceOnly(data, state, CallAction.Progress, CallAction.DemonTalk, broken) : new List<string>();
            return new MoveResult(state.Detective, to, state.Shadow, shadowTo, shadow, OnceOnly(data, state, CallAction.FirstVisit, to, broken), talk);
        }

        // ---- People and memos ----

        public static int Favor(InvestigationState state, string person) => state.Favor.Find(f => f.Person == person)?.Value ?? 0;

        /// <summary>The first testimony that is not in the notebook yet, or null.</summary>
        public static InvestigationMemo NextTestimony(InvestigationData data, InvestigationState state, InvestigationPerson person) =>
            data.FindMemo(Array.Find(person.Testimonies, m => !state.Memos.Contains(m)));

        public static int TestimoniesLeft(InvestigationState state, InvestigationPerson person) => person.Testimonies.Count(m => !state.Memos.Contains(m));

        public static TestimonyBlock CanAsk(InvestigationData data, InvestigationState state, InvestigationPerson person)
        {
            var next = NextTestimony(data, state, person);
            if (next == null) return TestimonyBlock.NothingLeft;
            if (Favor(state, person.Id) < next.Favor) return TestimonyBlock.Favor;
            return next.Needs.All(state.Memos.Contains) && next.NeedsSolved.All(state.Solved.Contains) ? TestimonyBlock.None : TestimonyBlock.Hiding;
        }

        public static ApproachBlock CanTalk(InvestigationData data, InvestigationState state, InvestigationPerson person, Approach approach)
        {
            if (Favor(state, person.Id) >= data.MaxFavor) return ApproachBlock.FullFavor;
            bool Recalled(InvestigationMemo memo) => memo.SpeakerId == person.Id || memo.About.Contains(person.Id);
            return approach != Approach.Recall || state.Memos.Exists(m => Recalled(data.FindMemo(m))) ? ApproachBlock.None : ApproachBlock.NothingToRecall;
        }

        public static string TriedKey(InvestigationPerson person, Approach approach) => $"{person.Id}:{CallAction.Key(approach)}";

        /// <summary>The words of the detective, then the answer. A fitting approach gets the answer of the next favor.</summary>
        /// <param name="broken">Scenes that must not play. Without an answer the result is empty: the words alone are no talk.</param>
        public static List<string> TalkScenes(InvestigationData data, InvestigationState state, InvestigationPerson person, Approach approach, ICollection<string> broken = null)
        {
            var scenes = Array.IndexOf(person.Likes, approach) >= 0
                ? Scenes(data, state, CallAction.Talk, CallAction.TalkKey(person.Id, Favor(state, person.Id) + 1))
                : Scenes(data, state, CallAction.Refusal, person.Id);
            var direct = scenes.Count > 0 && data.ScenesWithoutApproach.Contains(scenes[0]);
            if (broken != null) scenes.RemoveAll(broken.Contains);
            if (scenes.Count > 0 && !direct)
                scenes.InsertRange(0, Scenes(data, state, CallAction.Approach, CallAction.Key(approach)));
            return scenes;
        }

        // ---- Contradictions ----

        /// <summary>The incense has burned down. Nothing can be done any more.</summary>
        public static bool IsDefeated(InvestigationState state) => state.Incense <= 0;

        /// <summary>Only what somebody claims or wants can be shown to be false.</summary>
        public static bool IsClaim(InvestigationMemo memo) => memo.Kind == MemoKind.Claim || memo.Kind == MemoKind.Motive;

        /// <summary>Whether a memo can be accused. True as well for claims nothing contradicts: the screen must not tell.</summary>
        public static bool CanAccuse(InvestigationData data, InvestigationState state, string memo) =>
            state.Memos.Contains(memo) && IsClaim(data.FindMemo(memo)) && !state.Solved.Contains(memo);

        public static bool CanContradict(InvestigationData data, InvestigationState state, string claim, string proof) =>
            !IsDefeated(state) && claim != proof && state.Memos.Contains(proof) && CanAccuse(data, state, claim);

        /// <summary>
        /// Claims whose answer has not been played to its end, in the order they were solved. Derived, so nothing can
        /// get out of step: scenes shared by two answers, a scene that broke off, or any order of solving.
        /// </summary>
        /// <param name="here">Only those that can be answered where the detective stands.</param>
        public static List<string> WaitingAnswers(InvestigationData data, InvestigationState state, ICollection<string> broken, bool here)
        {
            bool Here(string place) => place == null || place == state.Detective;
            return state.Solved.Where(c => (!here || Here(data.FindContradiction(c)?.PlaceId)) && Answer(data, state, c, broken).Count > 0).ToList();
        }

        /// <summary>What is left of the answer to a solved claim. Ask right before playing it: another answer may have changed it.</summary>
        public static List<string> Answer(InvestigationData data, InvestigationState state, string claim, ICollection<string> broken) =>
            OnceOnly(data, state, CallAction.Contradiction, claim, broken);

        /// <summary>Owned memos, newest first.</summary>
        /// <param name="place">Null for all places.</param>
        public static List<InvestigationMemo> OwnedMemos(InvestigationData data, InvestigationState state, string place = null)
        {
            var memos = state.Memos.Select(data.FindMemo).Where(m => place == null || m.PlaceId == place).ToList();
            memos.Reverse();
            return memos;
        }

        /// <summary>The memo received last, or null while there are only those from the beginning.</summary>
        public static string NewestMemo(InvestigationData data, InvestigationState state)
        {
            var last = state.Memos.LastOrDefault();
            return last == null || data.FindMemo(last).OwnedAtStart ? null : last;
        }

        /// <summary>The version of a line for this state, or null for the one of the tables.</summary>
        public static LineVariant Variant(InvestigationData data, InvestigationState state, string text) =>
            data.LineVariants.Find(v => v.TextId == text && v.All.All(c => Holds(c, state)));

        /// <summary>Whether the scene that gives the demon a name has played to its end.</summary>
        public static bool NameRevealed(InvestigationData data, InvestigationState state) => data.RevealScene != null && state.PlayedScenes.Contains(data.RevealScene);

        /// <summary>
        /// Lines that fit the situation, in the order they are said: the first line of every fitting key from the
        /// most urgent one down, then the second lines, and so on.
        /// </summary>
        /// <param name="verdict">How the last contradiction went: hit, miss or null.</param>
        public static List<DemonLine> DemonLines(InvestigationData data, InvestigationState state, InvestigationConfig config, string verdict = null)
        {
            var groups = new List<List<DemonLine>>();
            foreach (var name in config.LinePriority)
            {
                var key = name;
                if (name == "verdict") key = verdict;
                else if (name == "incense") key = state.Incense <= config.LowIncense ? "low" : state.Incense <= config.HalfIncense ? "half" : null;
                else if (name == "near") key = Distance(data, state.Shadow, state.Detective) <= 1 ? name : null;
                else if (name == "place") key = state.Detective;
                else if (name == "memos") key = state.Memos.Count <= config.FewMemos ? "few" : state.Memos.Count >= config.ManyMemos ? "many" : null;
                groups.Add(key == null ? new List<DemonLine>() : data.DemonLines.FindAll(l => l.Key == key));
            }
            var lines = new List<DemonLine>();
            for (var i = 0; groups.Exists(g => g.Count > i); i++) lines.AddRange(groups.Where(g => g.Count > i).Select(g => g[i]));
            return lines;
        }
    }
}
