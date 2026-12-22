using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Soulstake.VisualNovel.Editor
{
    /// <summary>
    /// Bridges the private tables in _private/scenario into the git-ignored Assets/_LocalOnly/VN folder.
    /// The originals are only ever read. Without them everything falls back to the public sample.
    /// </summary>
    [InitializeOnLoad]
    public static class VnLocalContent
    {
        public const string Root = "Assets/_LocalOnly/VN";
        public const string ContentPath = Root + "/LocalContent.asset";
        private const string SourceFolder = "_private/scenario";
        private const string ReportPath = "_private/reports/visual-novel-validation.txt";
        private static readonly string[] Tables = { "Scenario", "String", "Character" };

        static VnLocalContent()
        {
            VnContent.LocalContentProvider = () => AssetDatabase.LoadAssetAtPath<VnContent>(ContentPath);
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.ExitingEditMode) return;
                if (Directory.Exists(SourceFolder)) Sync();
                VnCatalogBuilder.RebuildAll();
            };
        }

        [MenuItem("Soulstake/Visual Novel/Sync Local Scenario")]
        public static void SyncMenu() =>
            Debug.Log(Directory.Exists(SourceFolder)
                ? $"로컬 시나리오 동기화: 변경된 표 {Sync()}개"
                : $"{SourceFolder} 폴더가 없어 공개 샘플을 사용합니다.");

        /// <summary>Copies changed tables and makes sure the local content asset exists. Returns the number copied.</summary>
        public static int Sync()
        {
            Directory.CreateDirectory(Root + "/Tables");
            var copied = 0;
            var missing = new System.Collections.Generic.HashSet<string>();
            foreach (var table in Tables)
            {
                var source = FindTable(SourceFolder, table);
                if (source == null)
                {
                    Debug.LogError($"{SourceFolder}에서 {table} 표를 하나로 특정할 수 없어 재생을 막습니다.");
                    missing.Add(table);
                    continue;
                }
                var target = $"{Root}/Tables/{table}.csv";
                var bytes = File.ReadAllBytes(source);
                if (File.Exists(target) && File.ReadAllBytes(target).SequenceEqual(bytes)) continue;
                File.WriteAllBytes(target, bytes);
                copied++;
            }
            AssetDatabase.Refresh();

            var content = AssetDatabase.LoadAssetAtPath<VnContent>(ContentPath);
            if (content == null)
            {
                content = ScriptableObject.CreateInstance<VnContent>();
                content.Label = "로컬 시나리오 (비공개)";
                content.EndLabel = "끝";
                AssetDatabase.CreateAsset(content, ContentPath);
            }
            if (content.Catalog == null)
            {
                content.Catalog = ScriptableObject.CreateInstance<VnResourceCatalog>();
                AssetDatabase.CreateAsset(content.Catalog, Root + "/Catalog.asset");
            }
            // An earlier copy must not play in place of a table that is gone or ambiguous.
            TextAsset Table(string name) => missing.Contains(name) ? null : Text("Tables/" + name);
            content.Scenario = Table("Scenario");
            content.Strings = Table("String");
            content.Characters = Table("Character");
            content.Overlay = Text("Overlay");
            content.Shortcuts = Text("Shortcuts");
            EditorUtility.SetDirty(content);
            AssetDatabase.SaveAssetIfDirty(content);
            return copied;
        }

        /// <summary>The single file for a table, or null when there is none or more than one.</summary>
        public static string FindTable(string folder, string table)
        {
            var found = Directory.GetFiles(folder, "*.csv")
                .Where(f => Path.GetFileNameWithoutExtension(f) is var n && (n == table || n.EndsWith("- " + table))).ToArray();
            return found.Length == 1 ? found[0] : null;
        }

        private static TextAsset Text(string name) => AssetDatabase.LoadAssetAtPath<TextAsset>($"{Root}/{name}.csv");

        /// <summary>Writes every finding, with private IDs but no dialogue, to the ignored _private folder.</summary>
        [MenuItem("Soulstake/Visual Novel/Validate Local Scenario")]
        public static void ValidateMenu()
        {
            if (!Directory.Exists(SourceFolder))
            {
                Debug.Log($"{SourceFolder} 폴더가 없습니다.");
                return;
            }
            Sync();
            var content = AssetDatabase.LoadAssetAtPath<VnContent>(ContentPath);
            var text = new StringBuilder();
            foreach (var mode in new[] { VnStagingMode.SourceOnly, VnStagingMode.Approved, VnStagingMode.Experimental })
            {
                var report = new VnReport();
                var scenario = content.Load(mode, report);
                text.AppendLine($"== {mode}: {(scenario != null ? "재생 가능" : "재생 불가")}, 오류 {report.Count(VnSeverity.Error)}, 경고 {report.Count(VnSeverity.Warning)}, 참고 {report.Count(VnSeverity.Info)}");
                if (scenario != null)
                    text.AppendLine($"장면 {scenario.Scenes.Count}, 순번 그룹 {scenario.AllGroups.Count()}, 명령 {scenario.AllGroups.Sum(g => g.Commands.Count)}, 문자열 {scenario.Strings.Count}, 인물 {scenario.Characters.Count}");
                foreach (var issue in report.Issues) text.AppendLine(issue.ToString());
                text.AppendLine();
            }
            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
            File.WriteAllText(ReportPath, text.ToString());
            Debug.Log("검증 보고서를 저장했습니다: " + ReportPath);
        }
    }
}
