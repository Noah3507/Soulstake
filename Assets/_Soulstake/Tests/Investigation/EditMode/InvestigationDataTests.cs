using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Soulstake.Investigation.Editor;
using Soulstake.VisualNovel;
using UnityEditor;
using UnityEngine;

namespace Soulstake.Investigation.Tests
{
    public class InvestigationDataTests
    {
        [Test]
        public void Sample_LoadsWithoutErrorsOrWarnings()
        {
            var report = new VnReport();
            var data = InvestigationTestData.Load(report);
            Assert.IsNotNull(data);
            Assert.IsEmpty(report.Issues.Where(i => i.Severity != VnSeverity.Info).Select(i => i.ToString()));
            Assert.AreEqual(6, data.Places.Count);
            Assert.AreEqual(5, data.Memos.Count);
            Assert.AreEqual(8, data.MaxIncense);
            Assert.AreEqual(ThreadState.Tremble, data.FindPlace("room5").Thread);
            Assert.AreEqual(ThreadState.None, data.FindPlace("room3").Thread);
            CollectionAssert.AreEquivalent(new[] { "s_board_003", "s_talk_001" }, data.DemonViewLines);
            Assert.AreEqual(1, data.PendingDirections);
        }

        [TestCase(InvestigationLoader.Rules, "segments,4", "segments,0", "invest.rule")]
        [TestCase(InvestigationLoader.Rules, "segments,4", "segment,4", "invest.rule")]
        [TestCase(InvestigationLoader.Places, "room3,우산", "room2,우산", "invest.duplicate")]
        [TestCase(InvestigationLoader.Places, "0.5,0.86", "x,0.86", "invest.number")]
        [TestCase(InvestigationLoader.Places, "0.5,0.86", "0.5,1.2", "invest.number")]
        [TestCase(InvestigationLoader.Places, "white", "grey", "invest.thread")]
        [TestCase(InvestigationLoader.Places, "white", "1", "invest.thread")]
        [TestCase(InvestigationLoader.Places, "\"room3, room5, room12\"", "\"room3, room5\"", "invest.road")]
        [TestCase(InvestigationLoader.Places, "\"room3, room5, room12\"", "\"room3, room5, room12, room99\"", "invest.reference")]
        [TestCase(InvestigationLoader.Places, "s_see_room5", "s_see_room10", "invest.call")]
        [TestCase(InvestigationLoader.People, "room5", "room99", "invest.reference")]
        [TestCase(InvestigationLoader.People, "note2", "note3", "invest.testimony")]
        [TestCase(InvestigationLoader.People, "bona", "nobody", "invest.reference")]
        [TestCase(InvestigationLoader.Memos, "room10", "room99", "invest.reference")]
        [TestCase(InvestigationLoader.Memos, "note5", "note1", "invest.duplicate")]
        [TestCase(InvestigationLoader.Contradictions, "note4", "note99", "invest.reference")]
        [TestCase(InvestigationLoader.Rebuttals, "택일", "아무거나", "invest.rebuttal")]
        [TestCase(InvestigationLoader.Rebuttals, "note4,택일", ",택일", "invest.rebuttal")]
        [TestCase(InvestigationLoader.Rebuttals, "s_win", "s_found", "invest.call")]
        [TestCase(InvestigationLoader.Spots, "80, 60", "80", "invest.number")]
        [TestCase(InvestigationLoader.Spots, "s_found", "", "invest.call")]
        [TestCase(InvestigationLoader.DemonLines, "바람이 붑니다.", "", "invest.line")]
        [TestCase(InvestigationLoader.CallTable, "s_open", "s_missing", "invest.reference")]
        [TestCase(InvestigationLoader.CallTable, "has('note4')", "has('note99')", "invest.reference")]
        [TestCase(InvestigationLoader.CallTable, "told('s_talk')", "told('s_never')", "invest.reference")]
        [TestCase(InvestigationLoader.CallTable, "< 3", "< 4", "invest.source")]
        [TestCase(InvestigationLoader.CallTable, "첫방문,room5", "첫방문,room55", "invest.reference")]
        [TestCase(InvestigationLoader.CallTable, "조사,room10_1", "조사,room10_7", "invest.reference")]
        [TestCase(InvestigationLoader.Memos, "시작", "처음", "invest.memo")]
        [TestCase(InvestigationLoader.Memos, "note3,,,cook", "note3,,,nobody", "invest.reference")]
        [TestCase(InvestigationLoader.SceneTable, "시작,2,3", "시작,2,4", "invest.scene")]
        [TestCase(InvestigationLoader.SceneTable, "시작,2,3", "시작,3,3", "invest.scene")]
        [TestCase(InvestigationLoader.Directions, "s_board,3", "s_board,9", "invest.direction")]
        [TestCase(InvestigationLoader.Directions, "s_board,3", "s_board,2", "invest.source")]
        [TestCase(InvestigationLoader.Calls, "visited>=3", "visited>3", "invest.condition")]
        [TestCase(InvestigationLoader.Calls, "visited>=3", "visited>=40", "invest.condition")]
        [TestCase(InvestigationLoader.Calls, "has:note4", "has:note99", "invest.reference")]
        [TestCase(InvestigationLoader.Calls, "진행,intro,1,s_open", "진행,intro,1,s_win", "invest.calls")]
        [TestCase(InvestigationLoader.Calls, "진행,intro,1", "진행,intro,x", "invest.number")]
        [TestCase(InvestigationLoader.Cues, "s_talk_001", "s_talk_002", "invest.source")]
        [TestCase(InvestigationLoader.Cues, "demon", "map", "invest.cue")]
        [TestCase(InvestigationLoader.Chapter, "detective,room2", "detective,room99", "invest.reference")]
        [TestCase(InvestigationLoader.Chapter, "shadow,", "shade,", "invest.chapter")]
        public void BrokenTable_IsRefusedWithItsReason(string table, string find, string replace, string code)
        {
            var report = new VnReport();
            Assert.IsNull(InvestigationTestData.Load(report, table, find, replace));
            CollectionAssert.Contains(report.Issues.Where(i => i.Severity == VnSeverity.Error).Select(i => i.Code), code, string.Join("\n", report.Issues));
        }

        [Test]
        public void ForgottenCue_IsAnErrorEvenWhenAllAreForgotten()
        {
            const string rest = ",demon,[시점: 그늘지기 쪽으로 전환 후 대사 시작]\n";
            foreach (var lines in new[] { "s_talk_001" + rest, "s_board_003" + rest + "s_talk_001" + rest })
            {
                var report = new VnReport();
                Assert.IsNull(InvestigationTestData.Load(report, InvestigationLoader.Cues, lines, ""));
                Assert.IsTrue(report.Issues.Where(i => i.Severity == VnSeverity.Error).All(i => i.Code == "invest.cue"));
            }
        }

        [Test]
        public void MissingTable_IsAnError()
        {
            var report = new VnReport();
            var scenario = InvestigationTestData.Content.Scenes.Load(VnStagingMode.Approved, report);
            Assert.IsNull(InvestigationLoader.Load(new Dictionary<string, byte[]>(), scenario, report));
            Assert.IsTrue(report.HasErrors);
        }

        [Test]
        public void Reports_NeverCarryDialogueOrMemoText()
        {
            var report = new VnReport();
            InvestigationTestData.Load(report, InvestigationLoader.Memos, "room10", "room99");
            var text = string.Join("\n", report.Issues);
            foreach (var memo in new[] { "꺼진 등불", "새 밧줄", "젖은 우산" }) StringAssert.DoesNotContain(memo, text);
        }

        [Test]
        public void LocalSync_BlocksTheChapterWhenAnyOriginalIsMissing()
        {
            const string temp = "Assets/_Soulstake/Tests/Investigation/TempSync";
            var source = Path.Combine(Path.GetTempPath(), System.Guid.NewGuid().ToString("N"));
            AssetDatabase.CreateFolder(Path.GetDirectoryName(temp).Replace('\\', '/'), Path.GetFileName(temp));
            try
            {
                Directory.CreateDirectory(source);
                Assert.AreEqual(0, InvestigationLocalContent.Sync(source + "_none", temp), "A fresh clone stays untouched.");
                Assert.IsNull(AssetDatabase.LoadAssetAtPath<InvestigationContent>(InvestigationLocalContent.ContentPath(temp)));

                var names = new[] { "Scenario", "String", "Character" }.Concat(InvestigationLoader.SourceTables).ToArray();
                foreach (var name in names) File.WriteAllText($"{source}/{name}.csv", "x\n");
                Assert.AreEqual(names.Length, InvestigationLocalContent.Sync(source, temp));
                var content = AssetDatabase.LoadAssetAtPath<InvestigationContent>(InvestigationLocalContent.ContentPath(temp));
                Assert.IsEmpty(content.SourceProblems);
                Assert.IsTrue(content.Scenes.SceneCollection);

                File.Delete($"{source}/{InvestigationLoader.Spots}.csv");
                UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("원본 표가 없습니다"));
                Assert.AreEqual(0, InvestigationLocalContent.Sync(source, temp));
                var report = new VnReport();
                Assert.IsNull(content.Load(report));
                Assert.AreEqual("source.missing", report.Issues.Single().Code);
                Assert.IsNotEmpty(content.Scenes.SourceProblems, "The scenes of the same export are blocked too.");
            }
            finally
            {
                AssetDatabase.DeleteAsset(temp);
                if (Directory.Exists(source)) Directory.Delete(source, true);
            }
        }

        [Test]
        public void TrackedAssets_NeverReferenceLocalOnlyAssets()
        {
            foreach (var root in new[] { "Assets/_Soulstake/Scenes/Investigation/InvestigationReview.unity", "Assets/_Soulstake/Prefabs/Investigation/InvestigationReview.prefab", InvestigationTestData.Folder + "SampleInvestigation.asset" })
                Assert.IsEmpty(AssetDatabase.GetDependencies(root, true).Where(p => p.Contains("_LocalOnly")), root);
            Assert.IsFalse(EditorBuildSettings.scenes.Any(s => s.path.Contains("InvestigationReview")));
        }

        // ---- Private data. Skipped where it does not exist. ----

        private static InvestigationData LocalChapter()
        {
            var content = InvestigationContent.LocalContentProvider?.Invoke();
            if (content == null) Assert.Ignore("비공개 챕터 데이터가 없어 검사하지 않았습니다.");
            var report = new VnReport();
            var data = content.Load(report);
            Assert.IsNotNull(data, string.Join("\n", report.Issues.Where(i => i.Severity == VnSeverity.Error)));
            return data;
        }

        [Test]
        public void LocalChapter_FollowsTheExpectedRoute()
        {
            const string file = "_private/investigation/chapter01/expected_route.csv";
            var data = LocalChapter();
            if (!File.Exists(file)) Assert.Ignore("비공개 예상 경로가 없어 검사하지 않았습니다.");
            var session = new InvestigationSession(data, new InvestigationConfig());
            foreach (var row in File.ReadAllLines(file).Skip(1).Select(l => l.Split(',')))
            {
                Assert.IsTrue(session.TryMove(row[0], out var move), row[0]);
                Assert.AreEqual(row[1], session.State.Shadow, "Shadow after " + row[0]);
                Assert.AreEqual(row[2], string.Join(" ", move.Scenes), "Scenes at " + row[0]);
                if (move.Scenes.Count == 0) continue;
                session.BeginScenes(move.Scenes, false);
                session.EndScenes(move.Scenes, false);
            }
        }

        [Test]
        public void LocalChapter_ShadowRulesHoldEverywhere() => InvestigationRuleTests.CheckShadowEverywhere(LocalChapter());
    }
}
