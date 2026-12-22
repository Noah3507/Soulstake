using System.Linq;
using System.Text;
using NUnit.Framework;
using static Soulstake.VisualNovel.Tests.VnTestData;

namespace Soulstake.VisualNovel.Tests
{
    public class VnDataTests
    {
        private static CsvTable Csv(string text, out VnReport report, params string[] required)
        {
            report = new VnReport();
            return CsvTable.Parse("T", Utf8(text), required, report);
        }

        [TestCase("\n")]
        [TestCase("\r\n")]
        public void Csv_ReadsQuotesMultilineAndRowNumbers(string eol)
        {
            var t = Csv($"id,ko{eol}a,\"x, \"\"y\"\"\nz\"{eol}{eol}b,{eol}", out var r, "id", "ko");
            Assert.IsFalse(r.HasErrors);
            Assert.AreEqual("x, \"y\"\nz", t.Rows[0]["ko"]);
            Assert.AreEqual(2, t.Rows[0].Number);
            // The blank row counts, the line break inside the cell does not.
            Assert.AreEqual(4, t.Rows[1].Number);
            Assert.AreEqual("", t.Rows[1]["ko"]);
        }

        [Test]
        public void Csv_StripsBomAndKeepsTextExactly()
        {
            const string text = " \u00A0… 가~!?  ";
            var bytes = new UTF8Encoding(true).GetPreamble().Concat(Utf8("ko,id\n" + text + ",007")).ToArray();
            var r = new VnReport();
            var t = CsvTable.Parse("T", bytes, new[] { "id", "ko" }, r);
            Assert.AreEqual(text, t.Rows[0]["ko"]);
            Assert.AreEqual("007", t.Rows[0]["id"]);
        }

        [TestCase("id\n\"a", "csv.quote")]
        [TestCase("id\n\"a\"b", "csv.quote")]
        [TestCase("id\na\"b", "csv.quote")]
        [TestCase("other\na", "csv.header.missing")]
        [TestCase("id,id\na,b", "csv.header.duplicate")]
        [TestCase("id\na,b", "csv.columns")]
        [TestCase("", "csv.empty")]
        public void Csv_RejectsMalformedFiles(string text, string code)
        {
            Assert.IsNull(Csv(text, out var r, "id"));
            Assert.IsTrue(r.Has(code));
        }

        [Test]
        public void Csv_RejectsInvalidUtf8()
        {
            var r = new VnReport();
            Assert.IsNull(CsvTable.Parse("T", new byte[] { 0x69, 0x64, 0x0A, 0xB0, 0xA1 }, new[] { "id" }, r));
            Assert.IsTrue(r.Has("csv.encoding"));
        }

        [TestCase("s,1,fly,,,,,,0,", "cmd.unknown")]
        [TestCase("s,1,Say,,,,nar,t1,0,", "cmd.unknown")]
        [TestCase("s,1,say,,,,ghost,t1,0,", "ref.speaker")]
        [TestCase("s,1,say,,,,nar,t9,0,", "ref.text")]
        [TestCase("s,1,say,,,,nar,,0,", "ref.text")]
        [TestCase("s,1,say,,x,,nar,t1,0,", "arg.unexpected")]
        [TestCase("s,1,show,ghost,,,,,0,", "ref.character")]
        [TestCase("s,1,show,,,,,,0,", "ref.character")]
        [TestCase("s,1,show,a,M,,,,0,", "arg.value")]
        [TestCase("s,1,hide,a,L,,,,0,", "arg.unexpected")]
        [TestCase("s,1,flip,a,2,,,,0,", "arg.value")]
        [TestCase("s,1,dim,a,,,,,0,", "arg.value")]
        [TestCase("s,1,bg,pic,noise,1,,,0,", "arg.value")]
        [TestCase("s,1,bg,pic.png,cut,,,,0,", "id.format")]
        [TestCase("s,1,bg,,cut,,,,0,", "id.format")]
        [TestCase("s,1,bg,pic,fade,-1,,,0,", "arg.value")]
        [TestCase("s,1,bg,pic,fade,\"0,5\",,,0,", "arg.value")]
        [TestCase("s,1,cg_off,pic,fade,1,,,0,", "arg.unexpected")]
        [TestCase("s,1,screen,,blink,1,,,0,", "arg.value")]
        [TestCase("s,1,shake,a,1,1,,,0,", "arg.value")]
        [TestCase("s,1,shake,bg,1,1.5,,,0,", "arg.value")]
        [TestCase("s,1,sfx,x,1,,,,0,", "arg.unexpected")]
        [TestCase("s,1,jump,nowhere,,,,,0,", "ref.scene")]
        [TestCase("s,1,choice,nowhere,,,,t1,0,", "ref.scene")]
        [TestCase("s,1,wait,,soon,,,,0,", "arg.value")]
        [TestCase("s,1,screen,,flash,1,,,2,", "wait.value")]
        [TestCase("s,1,say,,,,nar,t1,1,", "wait.meaningless")]
        [TestCase("s,0,wait,,1,,,,0,", "step.value")]
        [TestCase("s,1.5,wait,,1,,,,0,", "step.value")]
        [TestCase(" s,1,wait,,1,,,,0,", "id.format")]
        public void Load_RejectsInvalidRows(string row, string code)
        {
            Assert.AreEqual(2, Fails(code, row).Row);
        }

        [TestCase("s,1,say,,,,nar,t1,0,\ns,1,say,,,,nar,t2,0,", "group.conflict")]
        [TestCase("s,1,show,a,,,,,0,\ns,1,hide,a,,,,,0,", "group.conflict")]
        [TestCase("s,1,show,a,C,,,,0,\ns,1,show,b,C,,,,0,", "group.conflict")]
        [TestCase("s,1,screen,,fadein,1,,,0,\ns,1,screen,,fadeout,1,,,0,", "group.conflict")]
        [TestCase("s,1,jump,s,,,,,0,\ns,1,choice,s,,,,t1,0,", "group.flow")]
        [TestCase("s,1,say,,,,nar,t1,0,\ns,1,wait,,,,,,0,", "group.flow")]
        [TestCase("s,1,choice,s,,,,t1,0,\ns,1,choice,s,,,,t2,0,\ns,1,choice,s,,,,t3,0,\ns,1,choice,s,,,,t4,0,\ns,1,choice,s,,,,t5,0,", "choice.count")]
        [TestCase("s,1,say,,,,nar,t1,0,\ns,2,say,,,,nar,t2,0,\ns,1,say,,,,nar,t3,0,", "step.split")]
        public void Load_RejectsAmbiguousGroups(string rows, string code) => Fails(code, rows);

        [Test]
        public void Load_RejectsDuplicateAndReservedIds()
        {
            TryLoad("s,1,wait,,1,,,,0,", out var r, strings: Strings + "t1,중복\n");
            Assert.IsTrue(r.Has("id.duplicate"));
            TryLoad("s,1,wait,,1,,,,0,", out r, characters: Characters + "nar,n_a,C\n");
            Assert.IsTrue(r.Has("id.reserved"));
            TryLoad("s,1,wait,,1,,,,0,", out r, characters: Characters + "d,missing,C\n");
            Assert.IsTrue(r.Has("ref.text"));
        }

        [Test]
        public void Load_FindsLoopsWithoutTimeOrInputOnly()
        {
            Fails("flow.loop", "s,1,jump,u,,,,,0,\nu,1,expr,a,x,,,,0,\nu,2,jump,s,,,,,0,");
            TryLoad("s,1,wait,,1,,,,0,\ns,2,jump,s,,,,,0,", out var timed);
            Assert.IsFalse(timed.HasErrors);
            Assert.IsTrue(timed.Has("flow.loop.timed"));
            // A player's own choice to go back is not a defect.
            TryLoad("s,1,choice,s,,,,t1,0,", out var chosen);
            Assert.IsFalse(chosen.Has("flow.loop") || chosen.Has("flow.loop.timed"));
        }

        [Test]
        public void Load_SortsStepsAndWarns()
        {
            var s = TryLoad("s,20,say,,,,nar,t2,0,\ns,10,say,,,,nar,t1,0,", out var r);
            Assert.AreEqual(new[] { 10, 20 }, s.Scenes[0].Groups.Select(g => g.Step).ToArray());
            Assert.IsTrue(r.Has("step.order"));
        }

        [Test]
        public void Load_AppliesDictionaryDefaults()
        {
            var c = Load("s,1,show,b,,,,,,\ns,2,wait,,,,,,,").Scenes[0].Groups;
            Assert.AreEqual(VnSlot.R, c[0].Commands[0].Slot);
            Assert.AreEqual("normal", c[0].Commands[0].Expression);
            Assert.IsFalse(c[0].Commands[0].HoldsDialogue);
            Assert.IsTrue(c[1].Commands[0].IsClickWait);
        }

        [Test]
        public void Load_ReportsMissingCastAndOccupiedSlot()
        {
            TryLoad("s,1,hide,a,,,,,0,\ns,2,show,a,L,,,,0,\ns,3,show,b,R,,,,0,\ns,4,move,a,R,1,,,0,", out var r);
            Assert.AreEqual(2, r.Issues.Single(i => i.Code == "cast.absent").Row);
            Assert.AreEqual("4", r.Issues.Single(i => i.Code == "cast.overlap").Step);
        }

        [Test]
        public void Issue_NeverContainsDialogue()
        {
            TryLoad("s,1,say,,,,nar,t1,1,\ns,2,say,,x,,ghost,t2,0,", out var r);
            foreach (var issue in r.Issues) StringAssert.DoesNotContain("하나둘셋", issue.ToString());
            // Sentences typed into ID columns.
            TryLoad("s,1,say,,,,nar,비밀문장,0,\ns,2,show,비밀문장,,,,,0,\ns,2,show,비밀문장,,,,,0,\ns,3,jump,비밀 문장,,,,,0,\n비밀문장,비밀문장,say,,,,nar,t1,0,",
                out r, strings: Strings + "비밀 문장,x\n");
            Assert.IsTrue(r.HasErrors);
            foreach (var issue in r.Issues) StringAssert.DoesNotContain("비밀", issue.ToString());
        }

        [TestCase("속마음", true)]
        [TestCase(" 속마음 ", true)]
        [TestCase("속마음. 한 줄씩 표시", true)]
        [TestCase("속마음이 아님", false)]
        [TestCase("이 줄은 속마음", false)]
        [TestCase("화면을 살짝 확대", false)]
        [TestCase("", false)]
        public void ThoughtMemo_IsTheOnlyMemoWithAMeaning(string memo, bool thought)
        {
            var rows = $"s,1,say,,,,a,t1,0,{memo}\ns,2,say,,,,a,t2,0,";
            foreach (VnStagingMode mode in System.Enum.GetValues(typeof(VnStagingMode)))
            {
                var x = TryLoad(rows, out var r, mode: mode);
                Assert.AreEqual(thought ? VnTextStyle.Thought : VnTextStyle.Normal, x.FindGroup("s", 1).Say.Style);
                Assert.AreEqual(VnTextStyle.Normal, x.FindGroup("s", 2).Say.Style);
                Assert.AreEqual(!thought && memo.Contains("속마음"), r.Has("memo.thought"), "비슷하지만 형식이 다르면 알려 준다.");
                Assert.AreEqual(1, x.FindGroup("s", 1).Commands.Count, "메모로 명령을 만들지 않는다.");
            }
        }

        [Test]
        public void ThoughtMemo_ReportsWrongRowAndBrackets()
        {
            TryLoad("s,1,wait,,1,,,,0,속마음", out var r);
            Assert.IsTrue(r.Has("memo.thought"));
            TryLoad("s,1,say,,,,a,x,0,속마음", out r, strings: Strings + "x,(괄호 문장)\n");
            Assert.IsTrue(r.Has("text.thought"));
        }

        [Test]
        public void RowOrderInsideAStep_DoesNotMatter()
        {
            foreach (var rows in new[] { "s,2,show,b,L,,,,0,\ns,2,move,a,C,1,,,0,", "s,2,move,a,C,1,,,0,\ns,2,show,b,L,,,,0," })
            {
                var runner = Play("s,1,show,a,L,,,,0,\n" + rows + "\ns,3,wait,,,,,,0,");
                runner.Run(3);
                Assert.AreEqual(VnSlot.C, runner.State.Find("a").Slot);
                Assert.AreEqual(VnSlot.L, runner.State.Find("b").Slot);
            }
            var flipped = Play("s,1,flip,a,1,,,,0,\ns,1,show,a,L,,,,0,\ns,2,wait,,,,,,0,");
            flipped.Run(1);
            Assert.IsTrue(flipped.State.Find("a").Flipped);
        }

        // ---- Overlay ----

        [Test]
        public void Overlay_HiddenLineCanBecomeAClickWait_AndWaitDifferenceIsReported()
        {
            var g = Load("s,1,say,,,,a,t1,0,", "t1,,,,hide,,,,,0,q,approved\nt1,,,,add,wait,,,,0,q,approved\n").Scenes[0].Groups[0];
            Assert.IsNull(g.Say);
            Assert.IsNotNull(TryLoad("s,1,show,a,L,,,,0,\ns,1,say,,,,a,t1,0,", out var r, "t1,,,,add,show,a,L,,1,q,approved\n"));
            Assert.IsTrue(r.Has("overlay.wait"));
        }

        [Test]
        public void LocalTable_MustBeUnambiguous()
        {
            var folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(folder);
            try
            {
                Assert.AreEqual(0, Soulstake.VisualNovel.Editor.VnLocalContent.FindTables(folder, "String").Length);
                System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "x - String.csv"), "");
                Assert.AreEqual(1, Soulstake.VisualNovel.Editor.VnLocalContent.FindTables(folder, "String").Length);
                System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "String.csv"), "");
                Assert.AreEqual(2, Soulstake.VisualNovel.Editor.VnLocalContent.FindTables(folder, "String").Length);
            }
            finally { System.IO.Directory.Delete(folder, true); }
        }

        private const string TwoLines = "s,1,say,,,,a,t1,0,\ns,2,say,,,,nar,t2,0,\ns,3,wait,,1,,,,0,";

        [Test]
        public void Overlay_FollowsTheLineWhenStepsChange()
        {
            const string row = "t2,s,2,say,add,show,a,L,,0,q,approved\n";
            var moved = TryLoad("s,1,say,,,,a,t1,0,\ns,2,say,,,,a,t3,0,\ns,7,say,,,,nar,t2,0,", out var r, row);
            Assert.AreEqual(7, moved.AllGroups.Single(g => g.Commands.Exists(c => c.Type == VnCmd.Show)).Step);
            Assert.IsTrue(r.Has("anchor.moved"));
        }

        [Test]
        public void Overlay_OnlyApprovedRowsPlayByDefault()
        {
            const string rows = "t1,,,,style,,,thought,,,q,approved\nt2,,,,style,,,news,,,q,proposed\n,s,3,wait,add,sfx,x,,,0,q,rejected\n";
            VnTextStyle StyleOf(VnScenario s, int step) => s.FindGroup("s", step).Say.Style;

            var approved = Load(TwoLines, rows);
            Assert.AreEqual(VnTextStyle.Thought, StyleOf(approved, 1));
            Assert.AreEqual(VnTextStyle.Normal, StyleOf(approved, 2));

            var source = Load(TwoLines, rows, VnStagingMode.SourceOnly);
            Assert.AreEqual(VnTextStyle.Normal, StyleOf(source, 1));

            var experimental = Load(TwoLines, rows, VnStagingMode.Experimental);
            Assert.AreEqual(VnTextStyle.News, StyleOf(experimental, 2));
            Assert.AreEqual(1, experimental.FindGroup("s", 3).Commands.Count);
        }

        [TestCase("zz,,,,style,,,news,,,q,approved", "anchor.missing")]
        [TestCase(",s,3,,add,sfx,x,,,0,q,approved", "anchor.incomplete")]
        [TestCase(",s,3,bg,add,sfx,x,,,0,q,approved", "anchor.expect")]
        [TestCase(",s,9,wait,add,sfx,x,,,0,q,approved", "anchor.missing")]
        [TestCase("t1,,,,style,,,shout,,,q,approved", "overlay.style")]
        [TestCase(",s,3,wait,style,,,news,,,q,approved", "overlay.style")]
        [TestCase("t1,,,,cut,,,,,,q,approved", "overlay.op")]
        [TestCase("t1,,,,add,jump,s,,,0,q,approved", "overlay.flow")]
        [TestCase("t1,,,,add,show,ghost,,,0,q,approved", "ref.character")]
        [TestCase("t1,,,,style,,,news,,,q,done", "overlay.status")]
        [TestCase("t1,,,,add,sfx,x,,,0,q,approved\nt1,,,,add,sfx,x,,,0,q,approved", "overlay.duplicate")]
        [TestCase("t1,,,,add,show,a,L,,0,q,approved\nt1,,,,add,show,b,L,,0,q,approved", "group.conflict")]
        public void Overlay_RejectsInvalidRows(string overlay, string code) => Fails(code, TwoLines, overlay);

        [Test]
        public void Overlay_BrokenProposalDoesNotBlockPlayback()
        {
            Assert.IsNotNull(TryLoad(TwoLines, out var r, "zz,,,,style,,,news,,,q,proposed"));
            Assert.AreEqual(VnSeverity.Warning, r.Issues.Single(i => i.Code == "anchor.missing").Severity);
        }

        [Test]
        public void Overlay_ReusedLineNeedsANarrowerAnchor()
        {
            const string rows = "s,1,say,,,,a,t1,0,\ns,2,say,,,,a,t1,0,\ns,3,jump,u,,,,,0,\nu,1,say,,,,a,t1,0,";
            Fails("anchor.ambiguous", rows, "t1,,,,style,,,news,,,q,approved");
            Fails("anchor.ambiguous", rows, "t1,s,,,style,,,news,,,q,approved");
            Assert.AreEqual(VnTextStyle.News, Load(rows, "t1,s,2,,style,,,news,,,q,approved").FindGroup("s", 2).Say.Style);
            Assert.AreEqual(VnTextStyle.News, Load(rows, "t1,u,,,style,,,news,,,q,approved").FindGroup("u", 1).Say.Style);
        }

        [Test]
        public void Overlay_DetectsStagingMovedIntoTheSource()
        {
            const string overlay = "t1,,,,add,show,a,L,,0,q,approved";
            var same = TryLoad("s,1,show,a,L,,,,0,\ns,1,say,,,,a,t1,0,", out var r, overlay);
            Assert.AreEqual(1, same.Scenes[0].Groups[0].Commands.Count(c => c.Type == VnCmd.Show));
            Assert.IsTrue(r.Has("overlay.migrated"));

            Fails("overlay.conflict", "s,1,show,a,C,,,,0,\ns,1,say,,,,a,t1,0,", overlay);

            TryLoad("s,1,show,a,L,,,,0,\ns,2,say,,,,a,t1,0,", out r, overlay);
            Assert.IsTrue(r.Has("overlay.nearby"));
        }

        private const string FlashBeside = "s,1,screen,,flash,0.2,,,0,\ns,2,say,,,,a,t1,0,\ns,3,say,,,,a,t2,0,\ns,4,screen,,flash,0.2,,,0,";

        [TestCase("t1")]
        [TestCase("t2")]
        public void Overlay_PossiblyMigratedStaging_IsHeldUntilResolved(string anchor)
        {
            int Flashes(VnScenario x) => x.AllGroups.SelectMany(g => g.Commands).Count(c => c.Type == VnCmd.Screen);
            var held = TryLoad(FlashBeside, out var r, anchor + ",,,,add,screen,,flash,0.2,0,q,approved");
            Assert.AreEqual(2, Flashes(held), "원본만 한 번씩 실행한다.");
            Assert.AreEqual(1, held.HeldCount);
            Assert.AreEqual(VnSeverity.Warning, r.Issues.Single(i => i.Code == "overlay.nearby").Severity);

            var repeated = TryLoad(FlashBeside, out r, anchor + ",,,,repeat,screen,,flash,0.2,0,q,approved");
            Assert.AreEqual(3, Flashes(repeated), "반복이라고 적으면 실행한다.");
            Assert.AreEqual(0, repeated.HeldCount);
            Assert.IsFalse(r.Has("overlay.nearby"));

            var migrated = TryLoad(FlashBeside, out r, anchor + ",,,,add,screen,,flash,0.2,0,q,rejected");
            Assert.AreEqual(2, Flashes(migrated));
            Assert.AreEqual(0, migrated.HeldCount);
            Assert.IsEmpty(r.Issues.Where(i => i.Code.StartsWith("overlay.")));
        }

        [Test]
        public void Overlay_NearlyTheSameStagingNextDoor_IsReportedButPlays()
        {
            var x = TryLoad(FlashBeside, out var r, "t1,,,,add,screen,,flash,0.5,0,q,approved");
            Assert.IsTrue(r.Has("overlay.similar"));
            Assert.AreEqual(0, x.HeldCount);
            Assert.AreEqual(1, x.SimilarCount);
            Assert.IsTrue(x.FindGroup("s", 2).Commands.Exists(c => c.Type == VnCmd.Screen));
            // A different action next door is ordinary staging.
            TryLoad("s,1,show,a,L,,,,0,\ns,2,say,,,,a,t1,0,", out r, "t1,,,,add,show,b,R,,0,q,approved\nt1,,,,add,expr,a,angry,,0,q,approved");
            Assert.IsFalse(r.Has("overlay.similar") || r.Has("overlay.nearby"));
        }

        [Test]
        public void Overlay_CountsUnapprovedRowsOnlyInExperimentalMode()
        {
            const string rows = "t1,,,,style,,,thought,,,q,proposed\nt1,,,,add,show,a,L,,0,q,proposed\nt2,,,,hide,,,,,,q,proposed\nt2,,,,add,show,b,R,,0,q,approved\n";
            Assert.AreEqual(3, Load(TwoLines, rows, VnStagingMode.Experimental).ProposedCount);
            Assert.AreEqual(0, Load(TwoLines, rows).ProposedCount);
            Assert.AreEqual(0, Load(TwoLines, rows, VnStagingMode.SourceOnly).ProposedCount);
            TryLoad("s,1,show,a,L,,,,0,\ns,2,say,,,,a,t1,0,", out var r, "t1,,,,add,show,a,L,,0,q,proposed");
            Assert.IsTrue(r.Has("overlay.nearby"), "미승인 행도 미리 알려 준다.");
        }

        [Test]
        public void Overlay_HidesALineOnlyWhenApproved()
        {
            Assert.IsNull(Load(TwoLines, "t1,,,,hide,,,,,,q,approved").FindGroup("s", 1).Say);
            Assert.IsNotNull(Load(TwoLines, "t1,,,,hide,,,,,,q,proposed").FindGroup("s", 1).Say);
        }
    }
}
