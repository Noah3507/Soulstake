using System;
using System.Collections.Generic;
using UnityEngine;

namespace Soulstake.VisualNovel
{
    [Serializable]
    public sealed class VnSourceProblem
    {
        public string Code;
        public string Table;
        public string Message;
    }

    /// <summary>One playable set of tables plus its resource catalog.</summary>
    [CreateAssetMenu(menuName = "Soulstake/Visual Novel/Content")]
    public sealed class VnContent : ScriptableObject
    {
        public string Label;
        [Tooltip("Shown over the last picture when the scenario ends.")]
        public string EndLabel;
        public TextAsset Scenario;
        public TextAsset Strings;
        public TextAsset Characters;
        [Tooltip("Optional staging data.")]
        public TextAsset Overlay;
        [Tooltip("Optional review shortcuts.")]
        public TextAsset Shortcuts;
        public VnResourceCatalog Catalog;
        [Tooltip("The scenes are independent and picked by another system, such as the investigation.")]
        public bool SceneCollection;
        [Tooltip("Set by the editor when the original tables are unavailable. Blocks playback of the older copy.")]
        public List<VnSourceProblem> SourceProblems = new List<VnSourceProblem>();

        /// <summary>
        /// Set by the editor to supply git-ignored content, so tracked scenes never reference it.
        /// Stays null in player builds.
        /// </summary>
        public static Func<VnContent> LocalContentProvider;

        public VnScenario Load(VnStagingMode mode, VnReport report)
        {
            if (SourceProblems.Count > 0)
            {
                foreach (var p in SourceProblems) report.Add(VnSeverity.Error, p.Code, p.Table, 0, p.Message);
                return null;
            }
            var scenario = VnScenarioLoader.Load(new VnSourceFiles
            {
                Scenario = Bytes(Scenario),
                Strings = Bytes(Strings),
                Characters = Bytes(Characters),
                Overlay = Bytes(Overlay),
                Shortcuts = Bytes(Shortcuts),
                SceneCollection = SceneCollection
            }, mode, report);
            if (scenario != null) VnResourceCatalog.Check(scenario, Catalog, report);
            return scenario;
        }

        private static byte[] Bytes(TextAsset asset) => asset != null ? asset.bytes : null;
    }
}
