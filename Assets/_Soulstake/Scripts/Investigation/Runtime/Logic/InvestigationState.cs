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
        /// <summary>Started from the search screen, which is shown again afterwards.</summary>
        public bool ReturnToSearch;

        public bool Active => Scenes.Count > 0;
    }

    [Serializable]
    public sealed class PersonFavor
    {
        public string Person;
        public int Value;
    }

    /// <summary>
    /// Everything about the progress that a save file will need, and nothing about animation. Each fact is kept
    /// once: standing on the same place, a first visit being over, the special talk being over, the next testimony
    /// of a person, the newest memo, the claims still to be answered, the name of the demon and the defeat are all derived.
    /// Lists instead of sets, because JsonUtility cannot store sets and the order matters.
    /// </summary>
    [Serializable]
    public sealed class InvestigationState
    {
        /// <summary>Goes up whenever a field changes its meaning or fields are added.</summary>
        public const int CurrentVersion = 2;

        public int Version = CurrentVersion;
        public string Chapter;
        public string Detective;
        public string Shadow;
        /// <summary>In the order of the first visit.</summary>
        public List<string> Visited = new List<string>();
        /// <summary>In the order they were received.</summary>
        public List<string> Memos = new List<string>();
        /// <summary>People without an entry have none.</summary>
        public List<PersonFavor> Favor = new List<PersonFavor>();
        /// <summary>Spots looked at so far. They can be looked at again.</summary>
        public List<string> Examined = new List<string>();
        /// <summary>person:approach. Whether it worked follows from the data.</summary>
        public List<string> Tried = new List<string>();
        /// <summary>Claims that have been contradicted, in the order they were solved. Those whose scenes have not played
        /// to their end are still to be answered.</summary>
        public List<string> Solved = new List<string>();
        /// <summary>In half segments.</summary>
        public int Incense;
        /// <summary>Scenes played to their end.</summary>
        public List<string> PlayedScenes = new List<string>();
        public bool DemonHasSpoken;
        public SceneRequest Request = new SceneRequest();

        public bool SamePlace => Detective == Shadow;
    }
}
