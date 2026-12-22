using System;
using UnityEngine;

namespace Soulstake.VisualNovel
{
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

        /// <summary>
        /// Set by the editor to supply git-ignored content, so tracked scenes never reference it.
        /// Stays null in player builds.
        /// </summary>
        public static Func<VnContent> LocalContentProvider;

        public VnScenario Load(VnStagingMode mode, VnReport report)
        {
            var scenario = VnScenarioLoader.Load(new VnSourceFiles
            {
                Scenario = Bytes(Scenario),
                Strings = Bytes(Strings),
                Characters = Bytes(Characters),
                Overlay = Bytes(Overlay),
                Shortcuts = Bytes(Shortcuts)
            }, mode, report);
            if (scenario != null) VnResourceCatalog.Check(scenario, Catalog, report);
            return scenario;
        }

        private static byte[] Bytes(TextAsset asset) => asset != null ? asset.bytes : null;
    }
}
