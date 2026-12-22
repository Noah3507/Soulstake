using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Soulstake.VisualNovel.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Soulstake.VisualNovel.Tests
{
    public class VnProjectTests
    {
        private const string Sample = "Assets/_Soulstake/Data/VisualNovel/Sample/SampleContent.asset";
        private const string Temp = "Assets/_Soulstake/Tests/VisualNovel/EditMode/_CatalogTest";

        [Test]
        public void Sample_IsValidAndUsesEveryCommand()
        {
            var report = new VnReport();
            var scenario = AssetDatabase.LoadAssetAtPath<VnContent>(Sample).Load(VnStagingMode.Approved, report);
            Assert.IsNotNull(scenario, string.Join("\n", report.Issues));
            var used = scenario.AllGroups.SelectMany(g => g.Commands).Select(c => c.Type).Distinct();
            Assert.IsEmpty(Enum.GetValues(typeof(VnCmd)).Cast<VnCmd>().Except(used));
            Assert.AreEqual(5, scenario.Shortcuts.Count);
            foreach (var shortcut in scenario.Shortcuts)
                Assert.IsTrue(new VnRunner(new VnEngineConfig()).TrySeek(scenario, shortcut.Group, shortcut.Path, out var error), shortcut.Label + error);
            // The one resource left out on purpose.
            Assert.AreEqual("Cg/cg_missing", report.Issues.Single(i => i.Code == "resource.missing").Id);
        }

        [Test]
        public void TrackedAssets_NeverReferenceLocalOnlyContent()
        {
            if (!Directory.Exists("Assets/_LocalOnly")) Assert.Ignore("로컬 전용 폴더가 없습니다.");
            var guid = new Regex("guid: ([0-9a-f]{32})");
            var local = new HashSet<string>(Directory.GetFiles("Assets/_LocalOnly", "*.meta", SearchOption.AllDirectories)
                .Select(f => guid.Match(File.ReadAllText(f)).Groups[1].Value));
            var extensions = new[] { ".unity", ".prefab", ".asset", ".mat" };
            var files = Directory.GetFiles("Assets", "*", SearchOption.AllDirectories).Where(f => !f.Replace('\\', '/').StartsWith("Assets/_LocalOnly"))
                .Concat(Directory.GetFiles("ProjectSettings", "*.asset")).Where(f => extensions.Contains(Path.GetExtension(f)));
            foreach (var file in files)
                foreach (Match match in guid.Matches(File.ReadAllText(file)))
                    Assert.IsFalse(local.Contains(match.Groups[1].Value), file);
        }

        [Test]
        public void Catalog_FinalArtReplacesTemporaryWithoutTouchingIds()
        {
            AssetDatabase.CreateFolder(Path.GetDirectoryName(Temp), Path.GetFileName(Temp));
            try
            {
                Directory.CreateDirectory(Temp + "/Background");
                Directory.CreateDirectory(Temp + "/Character/a");
                WriteImage("Background/TODO_room.png", 4, 4);
                WriteImage("Character/a/TODO_normal.png", 4, 8);
                AssetDatabase.Refresh();
                var catalog = ScriptableObject.CreateInstance<VnResourceCatalog>();
                AssetDatabase.CreateAsset(catalog, Temp + "/Catalog.asset");
                catalog.Placements.Add(new VnCharacterPlacement { Id = "a", Scale = 1.2f });

                Assert.IsEmpty(VnCatalogBuilder.Rebuild(catalog));
                Assert.IsTrue(catalog.Find(VnResourceKind.Background, "room").IsTemporary);
                Assert.AreEqual(8, catalog.Find(VnResourceKind.Character, "a", "normal").Sprite.rect.height);

                WriteImage("Background/room.png", 16, 9);
                AssetDatabase.Refresh();
                Assert.AreEqual(1, VnCatalogBuilder.Rebuild(catalog).Count, "대체된 TODO_ 파일을 알려 준다.");
                var final = catalog.Find(VnResourceKind.Background, "room");
                Assert.IsFalse(final.IsTemporary);
                Assert.AreEqual(16, final.Sprite.rect.width);
                Assert.AreEqual(1.2f, catalog.FindPlacement("a").Scale, "배치 값은 갱신해도 남는다.");
                Assert.IsEmpty(catalog.FindAmbiguous());

                // Same ID twice: neither file is chosen.
                Directory.CreateDirectory(Temp + "/Background/more");
                WriteImage("Background/more/room.png", 2, 2);
                AssetDatabase.Refresh();
                VnCatalogBuilder.Rebuild(catalog);
                Assert.AreEqual("Background/room", catalog.FindAmbiguous().Single());
                Assert.IsNull(catalog.Find(VnResourceKind.Background, "room"));
            }
            finally
            {
                AssetDatabase.DeleteAsset(Temp);
            }
        }

        [Test]
        public void LocalSync_NeverPlaysAnOldCopyWhenOriginalsAreUnavailable()
        {
            var source = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            var moved = source + "_moved";
            var content = Temp + "/LocalContent.asset";
            AssetDatabase.CreateFolder(Path.GetDirectoryName(Temp), Path.GetFileName(Temp));
            VnContent Synced(int copied)
            {
                Assert.AreEqual(copied, VnLocalContent.Sync(source, Temp));
                return AssetDatabase.LoadAssetAtPath<VnContent>(content);
            }
            void Blocked(string code)
            {
                var report = new VnReport();
                Assert.IsNull(Synced(0).Load(VnStagingMode.Approved, report));
                Assert.AreEqual(code, report.Issues.Single().Code);
                Assert.IsTrue(File.Exists(Temp + "/Tables/String.csv"), "이전 사본은 지우지 않는다.");
            }
            void Write(string name, string text) => File.WriteAllText(Path.Combine(source, name), text);
            try
            {
                // A fresh clone: no originals and no copy.
                Assert.IsNull(Synced(0));

                Directory.CreateDirectory(source);
                Write("x - Scenario.csv", VnTestData.Header + "s,1,say,,,,a,t1,0,");
                Write("x - String.csv", VnTestData.Strings);
                Write("x - Character.csv", VnTestData.Characters);
                Assert.IsNotNull(Synced(3).Load(VnStagingMode.Approved, new VnReport()));
                Assert.IsNotNull(Synced(0).Load(VnStagingMode.Approved, new VnReport()));

                LogAssert.ignoreFailingMessages = true;
                Directory.Move(source, moved);
                Blocked("source.folder");
                Directory.Move(moved, source);
                Assert.IsNotNull(Synced(0).Load(VnStagingMode.Approved, new VnReport()), "원본이 돌아오면 다시 재생한다.");

                File.Move(Path.Combine(source, "x - String.csv"), Path.Combine(source, "kept.txt"));
                Blocked("source.missing");
                File.Move(Path.Combine(source, "kept.txt"), Path.Combine(source, "x - String.csv"));

                foreach (var copy in new[] { "String.csv", "x - String (1).csv", "x - String - 복사본.csv", "x - String - Copy.csv" })
                {
                    Write(copy, VnTestData.Strings);
                    Blocked("source.duplicate");
                    File.Delete(Path.Combine(source, copy));
                }

                using (new FileStream(Path.Combine(source, "x - String.csv"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    Blocked("source.unreadable");

                Write("x - String.csv", VnTestData.Strings.Replace("하나둘셋", "바뀐 문장"));
                Assert.AreEqual("바뀐 문장", Synced(1).Load(VnStagingMode.Approved, new VnReport()).Strings["t1"]);
            }
            finally
            {
                AssetDatabase.DeleteAsset(Temp);
                if (Directory.Exists(source)) Directory.Delete(source, true);
                if (Directory.Exists(moved)) Directory.Delete(moved, true);
            }
        }

        private static void WriteImage(string path, int width, int height)
        {
            var texture = new Texture2D(width, height);
            File.WriteAllBytes(Temp + "/" + path, texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
        }
    }
}
