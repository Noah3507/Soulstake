using System;
using System.Collections.Generic;

namespace Soulstake.Investigation
{
    /// <summary>Scenes that are being played for the investigation. Empty when none are.</summary>
    [Serializable]
    public sealed class SceneRequest
    {
        public List<string> Scenes = new List<string>();
        /// <summary>Position inside <see cref="Scenes"/>, and the step there.</summary>
        public int Index;
        public int Step;
        /// <summary>The view to return to afterwards.</summary>
        public bool ReturnToDemonView;

        public bool Active => Scenes.Count > 0;
    }

    /// <summary>
    /// Everything about the progress that a save file will need, and nothing about animation. Each fact is kept
    /// once: owning the same place, a first visit being over and the special talk being over are all derived.
    /// Lists instead of sets, because JsonUtility cannot store sets and the order matters.
    /// </summary>
    [Serializable]
    public sealed class InvestigationState
    {
        public const int CurrentVersion = 1;

        public int Version = CurrentVersion;
        public string Chapter;
        public string Detective;
        public string Shadow;
        /// <summary>In the order of the first visit.</summary>
        public List<string> Visited = new List<string>();
        /// <summary>In the order they were received.</summary>
        public List<string> Memos = new List<string>();
        /// <summary>In half segments.</summary>
        public int Incense;
        /// <summary>Scenes played to their end.</summary>
        public List<string> PlayedScenes = new List<string>();
        public bool DemonHasSpoken;
        public SceneRequest Request = new SceneRequest();

        public bool SamePlace => Detective == Shadow;
    }
}
