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
            move = InvestigationRules.Move(Data, State, Config, to, _broken);
            State.Detective = move.To;
            State.Shadow = move.ShadowTo;
            if (!State.Visited.Contains(move.To)) State.Visited.Add(move.To);
            LastMove = move;
            return true;
        }

        public void BeginScenes(IReadOnlyList<string> scenes, bool returnToDemonView)
        {
            if (State.Request.Active) throw new InvalidOperationException("이미 장면을 재생하고 있습니다.");
            State.Request = new SceneRequest { Scenes = scenes.ToList(), ReturnToDemonView = returnToDemonView };
        }

        public void SetScenePosition(int index, int step)
        {
            State.Request.Index = index;
            State.Request.Step = step;
        }

        /// <summary>
        /// Only scenes that played to their end count as played. The move that started them stays.
        /// </summary>
        /// <param name="broken">The scene after the completed ones failed, instead of being cancelled.</param>
        public void EndScenes(IReadOnlyList<string> completed, bool broken)
        {
            foreach (var scene in completed)
                if (!State.PlayedScenes.Contains(scene)) State.PlayedScenes.Add(scene);
            if (broken) _broken.UnionWith(State.Request.Scenes.Except(completed).Take(1));
            State.Request = new SceneRequest();
        }

        /// <summary>The next line for a click on the demon, or null when the table has none that fits.</summary>
        public DemonLine NextDemonLine()
        {
            if (!State.DemonHasSpoken)
            {
                State.DemonHasSpoken = true;
                var first = Data.DemonLines.Find(l => l.Key == Config.FirstLineKey);
                if (first != null) return first;
            }
            var lines = InvestigationRules.DemonLines(Data, State, Config);
            if (!lines.SequenceEqual(_lines))
            {
                _lines = lines;
                _nextLine = 0;
            }
            return lines.Count == 0 ? null : lines[_nextLine++ % lines.Count];
        }
    }
}
