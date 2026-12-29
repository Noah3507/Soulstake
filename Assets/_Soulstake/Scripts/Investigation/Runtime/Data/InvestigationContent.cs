using System;
using System.Collections.Generic;
using Soulstake.VisualNovel;
using UnityEngine;

namespace Soulstake.Investigation
{
    /// <summary>One playable chapter: its tables and the visual novel content its scenes come from.</summary>
    [CreateAssetMenu(menuName = "Soulstake/Investigation/Content")]
    public sealed class InvestigationContent : ScriptableObject
    {
        [Serializable]
        public sealed class Table
        {
            public string Name;
            public TextAsset File;
        }

        public string Label;
        [Tooltip("Scenes of the chapter. Its Scene Collection option must be on.")]
        public VnContent Scenes;
        public List<Table> Tables = new List<Table>();
        [Tooltip("Set by the editor when the original tables are unavailable. Blocks playback of the older copy.")]
        public List<VnSourceProblem> SourceProblems = new List<VnSourceProblem>();

        /// <summary>
        /// Set by the editor to supply git-ignored content, so tracked scenes never reference it.
        /// Stays null in player builds.
        /// </summary>
        public static Func<InvestigationContent> LocalContentProvider;

        /// <summary>Returns null and reports errors when anything is missing or inconsistent.</summary>
        public InvestigationData Load(VnReport report)
        {
            if (SourceProblems.Count > 0)
            {
                foreach (var p in SourceProblems) report.Add(VnSeverity.Error, p.Code, p.Table, 0, p.Message);
                return null;
            }
            if (Scenes == null || !Scenes.SceneCollection)
            {
                report.Add(VnSeverity.Error, "scenes.missing", "Scenario", 0, "장면 모음으로 설정한 VN 콘텐츠가 필요합니다.");
                return null;
            }
            var scenario = Scenes.Load(VnStagingMode.Approved, report);
            if (scenario == null) return null;
            var files = new Dictionary<string, byte[]>();
            foreach (var table in Tables)
                if (table.File != null) files[table.Name] = table.File.bytes;
            return InvestigationLoader.Load(files, scenario, report);
        }
    }
}
