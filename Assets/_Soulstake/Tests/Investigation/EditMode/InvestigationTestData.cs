using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Soulstake.VisualNovel;
using UnityEditor;

namespace Soulstake.Investigation.Tests
{
    /// <summary>The public synthetic sample, optionally with one part of a table replaced.</summary>
    internal static class InvestigationTestData
    {
        public const string Folder = "Assets/_Soulstake/Data/Investigation/Sample/";

        public static InvestigationContent Content => AssetDatabase.LoadAssetAtPath<InvestigationContent>(Folder + "SampleInvestigation.asset");

        public static InvestigationData Load(VnReport report, string table = null, string find = null, string replace = null)
        {
            var content = Content;
            var scenario = content.Scenes.Load(VnStagingMode.Approved, report);
            Assert.IsNotNull(scenario);
            var files = content.Tables.ToDictionary(t => t.Name, t => t.File.bytes);
            if (table != null)
            {
                var text = Encoding.UTF8.GetString(files[table]);
                StringAssert.Contains(find, text, "The sample changed: update the test.");
                var at = text.IndexOf(find, StringComparison.Ordinal);
                files[table] = Encoding.UTF8.GetBytes(text.Substring(0, at) + replace + text.Substring(at + find.Length));
            }
            return InvestigationLoader.Load(files, scenario, report);
        }

        public static InvestigationData Load()
        {
            var report = new VnReport();
            var data = Load(report);
            Assert.IsNotNull(data, string.Join("\n", report.Issues));
            return data;
        }

        public static InvestigationSession Session(Action<InvestigationState> change = null, InvestigationConfig config = null)
        {
            var data = Load();
            config = config ?? new InvestigationConfig();
            if (change == null) return new InvestigationSession(data, config);
            var state = InvestigationRules.NewState(data, config);
            change(state);
            return new InvestigationSession(data, config, state);
        }
    }
}
