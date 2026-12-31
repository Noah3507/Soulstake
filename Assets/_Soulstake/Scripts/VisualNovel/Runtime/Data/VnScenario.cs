using System;
using System.Collections.Generic;
using System.Linq;

namespace Soulstake.VisualNovel
{
    /// <summary>Which staging rows are merged into the source scenario.</summary>
    public enum VnStagingMode
    {
        /// <summary>Scenario/String/Character only.</summary>
        SourceOnly,
        /// <summary>Source plus staging rows whose status is "approved". The default for playback.</summary>
        Approved,
        /// <summary>Also includes "proposed" rows. For experiments only, never a review baseline.</summary>
        Experimental
    }

    public sealed class VnCharacter
    {
        public string Id;
        public string NameTextId;
        public VnSlot DefaultSlot;
    }

    /// <summary>All commands that share one scene and step. They start together.</summary>
    public sealed class VnGroup
    {
        public VnScene Scene;
        public int Step;
        public readonly List<VnCommand> Commands = new List<VnCommand>();

        /// <summary>The visible dialogue line, or null.</summary>
        public VnCommand Say => Commands.Find(c => c.Type == VnCmd.Say && !c.Suppressed);
        public VnCommand Jump => Commands.Find(c => c.Type == VnCmd.Jump);
        public List<VnCommand> Choices => Commands.FindAll(c => c.Type == VnCmd.Choice);
    }

    public sealed class VnScene
    {
        public string Id;
        public readonly List<VnGroup> Groups = new List<VnGroup>();
    }

    public sealed class VnShortcut
    {
        public string Label;
        public VnGroup Group;
        /// <summary>Scene IDs to pick at choices on the way to the target.</summary>
        public string[] Path = Array.Empty<string>();
    }

    /// <summary>Validated, executable scenario. Built by <see cref="VnScenarioLoader"/>.</summary>
    public sealed class VnScenario
    {
        /// <summary>Reserved speaker ID for narration.</summary>
        public const string Narrator = "nar";

        public readonly List<VnScene> Scenes = new List<VnScene>();
        public readonly Dictionary<string, string> Strings = new Dictionary<string, string>(StringComparer.Ordinal);
        public readonly Dictionary<string, VnCharacter> Characters = new Dictionary<string, VnCharacter>(StringComparer.Ordinal);
        public readonly List<VnShortcut> Shortcuts = new List<VnShortcut>();
        public VnStagingMode Mode;
        /// <summary>Unapproved staging rows merged in. Only ever above 0 in experimental mode.</summary>
        public int ProposedCount;
        /// <summary>Active staging rows left out because the source may already contain them.</summary>
        public int HeldCount;
        /// <summary>Active staging rows that play next to a source command differing only in time, transition or strength.</summary>
        public int SimilarCount;

        /// <summary>One line made while playing, with the people of another scenario. It is in no table.</summary>
        public static VnScenario SingleLine(VnScenario source, string speaker, string text)
        {
            var scenario = new VnScenario { Mode = source.Mode };
            foreach (var pair in source.Characters)
            {
                scenario.Characters.Add(pair.Key, pair.Value);
                if (source.Strings.TryGetValue(pair.Value.NameTextId, out var name)) scenario.Strings[pair.Value.NameTextId] = name;
            }
            var scene = new VnScene { Id = "-" };
            var group = new VnGroup { Scene = scene, Step = 1 };
            group.Commands.Add(new VnCommand { Type = VnCmd.Say, Speaker = speaker, TextId = "", Text = text });
            scene.Groups.Add(group);
            scenario.Scenes.Add(scene);
            return scenario;
        }

        public VnScene FindScene(string id) => Scenes.Find(s => s.Id == id);

        public VnGroup FindGroup(string scene, int step) => FindScene(scene)?.Groups.Find(g => g.Step == step);

        public IEnumerable<VnGroup> AllGroups => Scenes.SelectMany(s => s.Groups);

        /// <summary>Display name, or null for narration.</summary>
        public string SpeakerName(string speaker) =>
            speaker == Narrator ? null : Strings[Characters[speaker].NameTextId];
    }
}
