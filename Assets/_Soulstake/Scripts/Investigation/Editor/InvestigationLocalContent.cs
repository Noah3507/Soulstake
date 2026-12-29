using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Soulstake.VisualNovel;
using Soulstake.VisualNovel.Editor;
using UnityEditor;
using UnityEngine;

namespace Soulstake.Investigation.Editor
{
    /// <summary>
    /// Bridges the private tables of chapter 1 into the git-ignored Assets/_LocalOnly folder. The originals are
    /// only ever read. One unusable table blocks the whole chapter, because all of them belong to one export.
    /// The hand-made tables (Calls, Cues, Chapter) live in the local folder and are never written here.
    /// </summary>
    [InitializeOnLoad]
    public static class InvestigationLocalContent
    {
        public const string Root = "Assets/_LocalOnly/Investigation/Chapter01";
        private const string SourceFolder = "_private/investigation/chapter01/CSV";
        private const string ReportPath = "_private/reports/investigation-validation.txt";
        private static readonly string[] SceneTables = { "Scenario", "String", "Character" };

        static InvestigationLocalContent()
        {
            InvestigationContent.LocalContentProvider = () => AssetDatabase.LoadAssetAtPath<InvestigationContent>(ContentPath(Root));
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.ExitingEditMode) return;
                Sync(SourceFolder, Root);
                VnCatalogBuilder.RebuildAll();
            };
        }

        public static string ContentPath(string root) => root + "/LocalInvestigation.asset";

        [MenuItem("Soulstake/Investigation/Sync Local Chapter")]
        public static void SyncMenu()
        {
            var copied = Sync(SourceFolder, Root);
            var content = AssetDatabase.LoadAssetAtPath<InvestigationContent>(ContentPath(Root));
            if (content == null) Debug.Log($"{SourceFolder} 폴더가 없어 공개 샘플을 사용합니다.");
            else if (content.SourceProblems.Count == 0) Debug.Log($"로컬 챕터 동기화: 변경된 표 {copied}개");
        }

        /// <summary>Copies changed tables and returns how many. Neither originals nor earlier copies are ever deleted.</summary>
        public static int Sync(string sourceFolder, string root)
        {
            var contentPath = ContentPath(root);
            var problems = new List<VnSourceProblem>();
            var names = SceneTables.Concat(InvestigationLoader.SourceTables).ToArray();
            var copied = 0;
            if (!Directory.Exists(sourceFolder))
            {
                // A fresh clone has neither originals nor a copy, and simply uses the public sample.
                if (AssetDatabase.LoadAssetAtPath<InvestigationContent>(contentPath) == null) return 0;
                problems.Add(new VnSourceProblem { Code = "source.folder", Table = "", Message = "원본 폴더가 없습니다. 이전 사본은 재생하지 않습니다." });
            }
            else copied = VnLocalContent.CopyTables(sourceFolder, root, names, problems);
            AssetDatabase.Refresh();

            // Creating an asset may reload the ones before it and drop their unsaved values. So all are created
            // first, and each is loaded again right before it is filled and saved.
            Create<VnResourceCatalog>(root + "/Catalog.asset");
            Create<VnContent>(root + "/LocalScenes.asset");
            Create<InvestigationContent>(contentPath);

            var scenes = AssetDatabase.LoadAssetAtPath<VnContent>(root + "/LocalScenes.asset");
            scenes.Label = "로컬 챕터 장면 (비공개)";
            scenes.SceneCollection = true;
            if (scenes.Catalog == null) scenes.Catalog = AssetDatabase.LoadAssetAtPath<VnResourceCatalog>(root + "/Catalog.asset");
            scenes.Scenario = Text(root + "/Tables/Scenario");
            scenes.Strings = Text(root + "/Tables/String");
            scenes.Characters = Text(root + "/Tables/Character");
            scenes.Overlay = Text(root + "/Overlay");
            scenes.SourceProblems = problems;
            Save(scenes);

            var content = AssetDatabase.LoadAssetAtPath<InvestigationContent>(contentPath);
            content.Label = "로컬 챕터 (비공개)";
            content.Scenes = AssetDatabase.LoadAssetAtPath<VnContent>(root + "/LocalScenes.asset");
            content.Tables = InvestigationLoader.SourceTables.Select(t => new InvestigationContent.Table { Name = t, File = Text($"{root}/Tables/{t}") })
                .Concat(InvestigationLoader.LocalTables.Select(t => new InvestigationContent.Table { Name = t, File = Text($"{root}/{t}") })).ToList();
            content.SourceProblems = problems;
            Save(content);
            foreach (var p in problems) Debug.LogWarning($"로컬 챕터를 재생하지 않습니다. {p.Table} {p.Message}");
            return copied;
        }

        private static void Save(Object asset)
        {
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
        }

        private static void Create<T>(string path) where T : ScriptableObject
        {
            if (AssetDatabase.LoadAssetAtPath<T>(path) == null) AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<T>(), path);
        }

        private static TextAsset Text(string path) => AssetDatabase.LoadAssetAtPath<TextAsset>(path + ".csv");

        /// <summary>Writes every finding, with private IDs but no private text, to the ignored _private folder.</summary>
        [MenuItem("Soulstake/Investigation/Validate Local Chapter")]
        public static void ValidateMenu()
        {
            Sync(SourceFolder, Root);
            var content = AssetDatabase.LoadAssetAtPath<InvestigationContent>(ContentPath(Root));
            if (content == null)
            {
                Debug.Log($"{SourceFolder} 폴더가 없습니다.");
                return;
            }
            var report = new VnReport();
            var data = content.Load(report);
            var text = new StringBuilder();
            text.AppendLine($"{(data != null ? "재생 가능" : "재생 불가")}, 오류 {report.Count(VnSeverity.Error)}, 경고 {report.Count(VnSeverity.Warning)}, 참고 {report.Count(VnSeverity.Info)}");
            if (data != null)
                text.AppendLine($"장면 {data.Scenario.Scenes.Count}, 명령 {data.Scenario.AllGroups.Sum(g => g.Commands.Count)}, 문자열 {data.Scenario.Strings.Count}, 인물 {data.Scenario.Characters.Count}, "
                                + $"장소 {data.Places.Count}, 인물 묶음 {data.People.Count}, 메모 {data.Memos.Count}, 악령 대사 {data.DemonLines.Count}, "
                                + $"실행하는 호출 {data.Calls.Count}, 시점 전환 {data.DemonViewLines.Count}, 미적용 연출 {data.PendingDirections}");
            foreach (var issue in report.Issues) text.AppendLine(issue.ToString());
            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
            File.WriteAllText(ReportPath, text.ToString());
            Debug.Log("검증 보고서를 저장했습니다: " + ReportPath);
        }
    }
}
