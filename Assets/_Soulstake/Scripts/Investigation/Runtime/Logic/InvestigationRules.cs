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
        /// <summary>Scenes this move starts, in order. Decided before the move changed anything else.</summary>
        public readonly IReadOnlyList<string> Scenes;

        public MoveResult(string from, string to, string shadowFrom, string shadowTo, ShadowMove shadow, IReadOnlyList<string> scenes)
        {
            From = from;
            To = to;
            ShadowFrom = shadowFrom;
            ShadowTo = shadowTo;
            Shadow = shadow;
            Scenes = scenes;
        }
    }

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
        public static MoveResult Move(InvestigationData data, InvestigationState state, InvestigationConfig config, string to, ICollection<string> broken)
        {
            if (!CanMove(data, state, to)) throw new InvalidOperationException("이어지지 않은 장소로는 이동할 수 없습니다.");
            var shadow = MoveShadow(data, state.Detective, to, state.Shadow, out var shadowTo);
            var scenes = OnceOnly(data, state, CallAction.FirstVisit, to, broken);
            if (scenes.Count == 0 || !config.TalkWaitsForFirstVisit)
                scenes.AddRange(OnceOnly(data, state, CallAction.Progress, CallAction.DemonTalk, broken));
            return new MoveResult(state.Detective, to, state.Shadow, shadowTo, shadow, scenes);
        }

        /// <summary>
        /// Lines that fit the situation, in the order they are said: the first line of every fitting key from the
        /// most urgent one down, then the second lines, and so on.
        /// </summary>
        public static List<DemonLine> DemonLines(InvestigationData data, InvestigationState state, InvestigationConfig config)
        {
            var groups = new List<List<DemonLine>>();
            foreach (var name in config.LinePriority)
            {
                var key = name;
                if (name == "incense") key = state.Incense <= config.LowIncense ? "low" : state.Incense <= config.HalfIncense ? "half" : null;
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
