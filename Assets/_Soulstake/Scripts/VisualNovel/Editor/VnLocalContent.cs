using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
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
                Sync();
                VnCatalogBuilder.RebuildAll();
            };
        }

        [MenuItem("Soulstake/Visual Novel/Sync Local Scenario")]
        public static void SyncMenu()
        {
            var copied = Sync();
            var content = AssetDatabase.LoadAssetAtPath<VnContent>(ContentPath);
            if (content == null) Debug.Log($"{SourceFolder} 폴더가 없어 공개 샘플을 사용합니다.");
            else if (content.SourceProblems.Count == 0) Debug.Log($"로컬 시나리오 동기화: 변경된 표 {copied}개");
        }

        public static int Sync() => Sync(SourceFolder, Root);

        /// <summary>
        /// Copies changed tables and returns how many. Unavailable originals block the content instead of letting
        /// an earlier copy play. Neither the originals nor the earlier copies are ever deleted.
        /// </summary>
        public static int Sync(string sourceFolder, string root)
        {
            var contentPath = root + "/LocalContent.asset";
            var problems = new List<VnSourceProblem>();
            var copied = 0;
            if (!Directory.Exists(sourceFolder))
            {
                // A fresh clone has neither originals nor a copy, and simply uses the public sample.
                if (AssetDatabase.LoadAssetAtPath<VnContent>(contentPath) == null) return 0;
                problems.Add(Problem("source.folder", "", "원본 폴더가 없습니다. 이전 사본은 재생하지 않습니다."));
            }
            else copied = CopyTables(sourceFolder, root, Tables, problems);
            AssetDatabase.Refresh();

            var content = AssetDatabase.LoadAssetAtPath<VnContent>(contentPath);
            if (content == null)
            {
                content = ScriptableObject.CreateInstance<VnContent>();
                content.Label = "로컬 시나리오 (비공개)";
                content.EndLabel = "끝";
                AssetDatabase.CreateAsset(content, contentPath);
            }
            if (content.Catalog == null)
            {
                content.Catalog = ScriptableObject.CreateInstance<VnResourceCatalog>();
                AssetDatabase.CreateAsset(content.Catalog, root + "/Catalog.asset");
            }
            content.Scenario = Text(root, "Tables/Scenario");
            content.Strings = Text(root, "Tables/String");
            content.Characters = Text(root, "Tables/Character");
            content.Overlay = Text(root, "Overlay");
            content.Shortcuts = Text(root, "Shortcuts");
            content.SourceProblems = problems;
            EditorUtility.SetDirty(content);
            AssetDatabase.SaveAssetIfDirty(content);
            foreach (var p in problems) Debug.LogWarning($"로컬 시나리오를 재생하지 않습니다. {p.Table} {p.Message}");
            return copied;
        }

        /// <summary>Copies changed tables into root/Tables and returns how many. Tables without exactly one readable original become problems.</summary>
        public static int CopyTables(string sourceFolder, string root, IEnumerable<string> tables, List<VnSourceProblem> problems)
        {
            var copied = 0;
            Directory.CreateDirectory(root + "/Tables");
            foreach (var table in tables)
            {
                string[] found;
                try
                {
                    found = FindTables(sourceFolder, table);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    problems.Add(Problem("source.unreadable", table, "원본 폴더를 읽을 수 없습니다. 이전 사본은 재생하지 않습니다."));
                    continue;
                }
                if (found.Length == 0)
                    problems.Add(Problem("source.missing", table, "원본 표가 없습니다. 이전 사본은 재생하지 않습니다."));
                else if (found.Length > 1)
                    problems.Add(Problem("source.duplicate", table, $"원본 표가 {found.Length}개입니다. 하나만 남겨 주세요."));
                else if (!TryCopy(found[0], $"{root}/Tables/{table}.csv", ref copied))
                    problems.Add(Problem("source.unreadable", table, "원본 표를 읽거나 복사할 수 없습니다. 다른 프로그램에서 열려 있는지 확인하세요."));
            }
            return copied;
        }

        private static VnSourceProblem Problem(string code, string table, string message) =>
            new VnSourceProblem { Code = code, Table = table, Message = message };

        /// <summary>Every file that could be the table, including repeated downloads like "x - String (1)". Only exactly one is usable.</summary>
        public static string[] FindTables(string folder, string table) =>
            Directory.GetFiles(folder, "*.csv")
                .Where(f => Regex.IsMatch(Path.GetFileNameWithoutExtension(f).Normalize(), $@"(^|- ){table}( ?\(\d+\)| - [^-]+)?$")).ToArray();

        private static bool TryCopy(string source, string target, ref int copied)
        {
            try
            {
                var bytes = File.ReadAllBytes(source);
                if (File.Exists(target) && File.ReadAllBytes(target).SequenceEqual(bytes)) return true;
                File.WriteAllBytes(target, bytes);
                copied++;
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return false;
            }
        }

        private static TextAsset Text(string root, string name) => AssetDatabase.LoadAssetAtPath<TextAsset>($"{root}/{name}.csv");

        /// <summary>Writes every finding, with private IDs but no dialogue, to the ignored _private folder.</summary>
        [MenuItem("Soulstake/Visual Novel/Validate Local Scenario")]
        public static void ValidateMenu()
        {
            Sync();
            var content = AssetDatabase.LoadAssetAtPath<VnContent>(ContentPath);
            if (content == null)
            {
                Debug.Log($"{SourceFolder} 폴더가 없습니다.");
                return;
            }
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
