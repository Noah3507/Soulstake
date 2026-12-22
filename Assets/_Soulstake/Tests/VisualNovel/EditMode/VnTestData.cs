using System.Linq;
using System.Text;
using NUnit.Framework;

namespace Soulstake.VisualNovel.Tests
{
    /// <summary>Synthetic tables. Nothing here comes from the real scenario.</summary>
    internal static class VnTestData
    {
        public const string Header = "scene,step,cmd,target,arg1,arg2,speaker,text,wait,memo\n";
        public const string OverlayHeader = "anchor_text,anchor_scene,anchor_step,expect_cmd,op,cmd,target,arg1,arg2,wait,qa_ref,status\n";
        public const string Strings = "id,ko\nn_a,가\nn_b,나\nn_c,다\nt1,하나둘셋\nt2,넷다섯\nt3,여섯\nt4,일곱\nt5,여덟\npoem,\"첫 줄\n둘째 줄\"\n";
        public const string Characters = "id,name_string_id,default_slot\na,n_a,L\nb,n_b,R\nc,n_c,C\n";

        public static byte[] Utf8(string s) => s == null ? null : new UTF8Encoding(false).GetBytes(s);

        public static VnScenario TryLoad(string rows, out VnReport report, string overlay = null,
            VnStagingMode mode = VnStagingMode.Approved, string strings = Strings, string characters = Characters, string shortcuts = null)
        {
            report = new VnReport();
            return VnScenarioLoader.Load(new VnSourceFiles
            {
                Scenario = Utf8(Header + rows),
                Strings = Utf8(strings),
                Characters = Utf8(characters),
                Overlay = Utf8(overlay == null ? null : OverlayHeader + overlay),
                Shortcuts = Utf8(shortcuts)
            }, mode, report);
        }

        public static VnScenario Load(string rows, string overlay = null, VnStagingMode mode = VnStagingMode.Approved, string shortcuts = null)
        {
            var scenario = TryLoad(rows, out var report, overlay, mode, shortcuts: shortcuts);
            Assert.IsNotNull(scenario, string.Join("\n", report.Issues.Select(i => i.ToString())));
            return scenario;
        }

        /// <summary>Loads broken rows and returns the issue with the expected code.</summary>
        public static VnIssue Fails(string code, string rows, string overlay = null)
        {
            Assert.IsNull(TryLoad(rows, out var report, overlay), "로드가 중단되어야 합니다.");
            var issue = report.Issues.FirstOrDefault(i => i.Code == code && i.Severity == VnSeverity.Error);
            Assert.IsNotNull(issue, $"{code} 없음:\n" + string.Join("\n", report.Issues.Select(i => i.ToString())));
            return issue;
        }

        public static VnRunner Play(string rows, string overlay = null, VnEngineConfig config = null)
        {
            var runner = new VnRunner(config ?? new VnEngineConfig());
            runner.Start(Load(rows, overlay));
            return runner;
        }

        public static void Run(this VnRunner runner, float seconds, float step = 0.01f)
        {
            for (var i = 0; i < (int)System.Math.Round(seconds / step); i++) runner.Tick(step);
        }
    }
}
