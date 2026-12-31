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
            Assert.AreEqual(12, data.Memos.Count);
            Assert.AreEqual(6, data.Spots.Count);
            Assert.AreEqual(3, data.People.Count);
            Assert.AreEqual(2, data.MaxFavor);
            Assert.AreEqual(8, data.MaxIncense);
            Assert.AreEqual((1, 2), (data.ContradictionWin, data.ContradictionLose));
            Assert.AreEqual("note3 note4 -, note6 note8 room5, note7 note9 room5",
                string.Join(", ", data.Contradictions.Select(c => $"{c.Claim} {c.Proof} {c.PlaceId ?? "-"}")));
            Assert.AreEqual(ThreadState.Tremble, data.FindPlace("room5").Thread);
            Assert.AreEqual(ThreadState.None, data.FindPlace("room3").Thread);
            CollectionAssert.AreEquivalent(new[] { "s_board_003", "s_talk_001", "s_bell_002", "s_accuse2_002" }, data.DemonViewLines);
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
        [TestCase(InvestigationLoader.Contradictions, "note3,note4", "note9,note4", "invest.contradiction")]
        [TestCase(InvestigationLoader.Contradictions, "note3,note4", "note3,note3", "invest.contradiction")]
        [TestCase(InvestigationLoader.Contradictions, "note3,note4", "note3,note8", "invest.contradiction")]
        [TestCase(InvestigationLoader.Contradictions, "note3,note4", "note33,note4", "invest.reference")]
        [TestCase(InvestigationLoader.Contradictions, "note7,note9", "note6,note9", "invest.duplicate")]
        [TestCase(InvestigationLoader.Contradictions, "note8,room5", "note8,room55", "invest.reference")]
        [TestCase(InvestigationLoader.Contradictions, "note8,room5", "note8,", "invest.reference")]
        [TestCase(InvestigationLoader.Contradictions, "즉시,s_counter", "즉시,s_later", "invest.call")]
        [TestCase(InvestigationLoader.Memos, ",note6,gardener", ",,gardener", "invest.contradiction")]
        [TestCase(InvestigationLoader.Memos, ",note6,gardener", ",note7,gardener", "invest.contradiction")]
        [TestCase(InvestigationLoader.Memos, "note4,trace,,room10,새 밧줄,,,,note3", "note4,trace,,room10,새 밧줄,,,,\"note3, note7\"", "invest.contradiction")]
        [TestCase(InvestigationLoader.Memos, "note3,claim", "note3,testimony", "invest.contradiction")]
        [TestCase(InvestigationLoader.Rules, "contraWin,1,반 마디\n", "", "invest.rule")]
        [TestCase(InvestigationLoader.Rules, "contraWin,1", "contraWin,0", "invest.rule")]
        [TestCase(InvestigationLoader.Rules, "contraWin,1", "contraWin,9", "invest.rule")]
        [TestCase(InvestigationLoader.Rules, "contraLose,2", "contraLose,0.5", "invest.rule")]
        [TestCase(InvestigationLoader.Rules, "contraLose,2", "contraLose,-2", "invest.rule")]
        [TestCase(InvestigationLoader.CallTable, "모순,note6,", "모순,note8,", "invest.reference")]
        [TestCase(InvestigationLoader.CallTable, "진행,later,s_later\n", "", "invest.calls")]
        [TestCase(InvestigationLoader.CallTable, "진행,bad,s_defeat", "진행,bad,s_defeats", "invest.reference")]
        [TestCase(InvestigationLoader.Calls, "모순,note7,1,s_apology,has:note2", "모순,note7,1,s_apology,", "invest.conditions")]
        [TestCase(InvestigationLoader.Rebuttals, "택일", "아무거나", "invest.rebuttal")]
        [TestCase(InvestigationLoader.Rebuttals, "note4,택일", ",택일", "invest.rebuttal")]
        [TestCase(InvestigationLoader.Rebuttals, "r1,who", "r1,whom", "invest.rebuttal")]
        [TestCase(InvestigationLoader.Rebuttals, "r2,who", "r1,who", "invest.duplicate")]
        [TestCase(InvestigationLoader.Rebuttals, "r1,who,cook", "r1,who,room8", "invest.reference")]
        [TestCase(InvestigationLoader.Rebuttals, "r1,who,cook", "r1,who,postman", "invest.reference")]
        [TestCase(InvestigationLoader.Rebuttals, "r3,why,note12", "r3,why,note4", "invest.reference")]
        [TestCase(InvestigationLoader.Rebuttals, "r3,why,note12", "r3,why,note7", "invest.rebuttal")]
        [TestCase(InvestigationLoader.Rebuttals, "r3,why,note12", "r3,why,*", "invest.rebuttal")]
        [TestCase(InvestigationLoader.Rebuttals, "r4,where,room10", "r4,where,room12", "invest.rebuttal")]
        [TestCase(InvestigationLoader.Rebuttals, "\"note4, note8\",전부", "note4,전부", "invest.rebuttal")]
        [TestCase(InvestigationLoader.Rebuttals, "\"note4, note8\"", "\"note4, note4\"", "invest.rebuttal")]
        [TestCase(InvestigationLoader.Rebuttals, "\"note4, note8\"", "\"note4, note88\"", "invest.reference")]
        [TestCase(InvestigationLoader.Rebuttals, "note10,택일,note10", "note10,택일,note1", "invest.rebuttal")]
        [TestCase(InvestigationLoader.Rebuttals, "note10,택일,note10", "note10,택일,", "invest.source_count")]
        [TestCase(InvestigationLoader.Rebuttals, "r6,who,gardener,꽃밖에 모르는 사람이다.,,오지목,,\n", "", "invest.rebuttal")]
        [TestCase(InvestigationLoader.Rebuttals, "r8,where,*", "r8,where,room8", "invest.rebuttal")]
        [TestCase(InvestigationLoader.Rebuttals, "꽃밖에 모르는 사람이다.,,오지목", "꽃밖에 모르는 사람이다.,note1,오지목", "invest.rebuttal")]
        [TestCase(InvestigationLoader.Rebuttals, "꽃밖에 모르는 사람이다.", "", "invest.rebuttal")]
        [TestCase(InvestigationLoader.Rules, "betLose,3", "betLose,0", "invest.rule")]
        [TestCase(InvestigationLoader.Rules, "betLose,3,반 마디\n", "", "invest.rule")]
        [TestCase(InvestigationLoader.Memos, "편지,,,,,cook,,,O", "편지,,,,,cook,,,", "invest.rebuttal")]
        [TestCase(InvestigationLoader.CallTable, "반론승리,r3,s_price\n", "", "invest.calls")]
        [TestCase(InvestigationLoader.CallTable, "진행,note4첫제출,s_half_rope\n", "", "invest.calls")]
        [TestCase(InvestigationLoader.CallTable, "진행,note4첫제출", "진행,note5첫제출", "invest.reference")]
        [TestCase(InvestigationLoader.CallTable, "진행,win,s_burn → s_dawn\n", "", "invest.calls")]
        [TestCase(InvestigationLoader.CallTable, "진행,miss,s_miss\n", "", "invest.calls")]
        [TestCase(InvestigationLoader.CallTable, "선언,gardener", "선언,postman", "invest.reference")]
        [TestCase(InvestigationLoader.CallTable, "s_named()", "s_nothing()", "invest.reference")]
        [TestCase(InvestigationLoader.CallTable, "['note4', 'note8'].every(has)", "['note4', 'note88'].every(has)", "invest.reference")]
        [TestCase(InvestigationLoader.CallTable, "['note4', 'note8'].every(has)", "['note4', 'note5'].every(has)", "invest.conditions")]
        [TestCase(InvestigationLoader.CallTable, "['note4', 'note8'].every(has)", "['note4', 'note8'].some(has)", "invest.source")]
        [TestCase(InvestigationLoader.Calls, "지목,cook,4,s_accuse2,", "지목,cook,4,s_accuse2,has:note4", "invest.calls")]
        [TestCase(InvestigationLoader.Chapter, "miss_person,gardener", "miss_person,postman", "invest.reference")]
        [TestCase(InvestigationLoader.Chapter, "miss_person,gardener", "miss_person,cook", "invest.chapter")]
        [TestCase(InvestigationLoader.Chapter, "miss_person,gardener\n", "", "invest.calls")]
        [TestCase(InvestigationLoader.Chapter, "end_label,샘플 이야기 끝", "end_label,", "invest.chapter")]
        [TestCase(InvestigationLoader.Chapter, "end_label,샘플 이야기 끝\n", "", "invest.chapter")]
        [TestCase(InvestigationLoader.CallTable, "선언,gardener,s_bet_gardener", "선언,gardener,s_bet", "invest.calls")]
        [TestCase(InvestigationLoader.Cues, "s_tower_002,place", "s_tower_001,place", "invest.cue")]
        [TestCase(InvestigationLoader.Cues, "이제 식당 차례야.", "이제 종탑 차례야.", "invest.source")]
        [TestCase(InvestigationLoader.Cues, "caption,\"식당 앞", "caption,\"식당 뒤", "invest.source")]
        [TestCase(InvestigationLoader.Lines, "s_miss_002", "s_miss_009", "invest.line")]
        [TestCase(InvestigationLoader.Lines, "played:s_named", "", "invest.line")]
        [TestCase(InvestigationLoader.Lines, "bona", "nobody", "invest.reference")]
        [TestCase(InvestigationLoader.Lines, "꽃이 시드는구나.", "꽃이 시들었구나.", "invest.source")]
        [TestCase(InvestigationLoader.Lines, ",keeper,", ",aru,", "invest.source")]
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
        [TestCase(InvestigationLoader.Memos, "note3,,cook", "note3,,nobody", "invest.reference")]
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
        [TestCase(InvestigationLoader.Rules, "favorMax,2", "favorMax,0", "invest.rule")]
        [TestCase(InvestigationLoader.Rules, "favorMax,2", "favorMax,1.5", "invest.rule")]
        [TestCase(InvestigationLoader.Rules, "favorMax,2", "favor,2", "invest.rule")]
        [TestCase(InvestigationLoader.People, "부탁하기", "부탁", "invest.approach")]
        [TestCase(InvestigationLoader.People, "부탁하기 / 내 이야기 하기", "부탁하기 / 부탁하기", "invest.approach")]
        [TestCase(InvestigationLoader.People, ",O,bona", ",X,bona", "invest.person")]
        [TestCase(InvestigationLoader.People, "note2 → note6 → note7", "note2 → note6", "invest.source_count")]
        [TestCase(InvestigationLoader.People, "note2 → note6 → note7", "note2 → note6 → note7 → note2", "invest.source_count")]
        [TestCase(InvestigationLoader.People, "note2 → note6 → note7", "note2 → note6 → note77", "invest.reference")]
        [TestCase(InvestigationLoader.Memos, "note2,testimony", "note2,rumour", "invest.memo")]
        [TestCase(InvestigationLoader.Memos, "note2,testimony", "note2,1", "invest.memo")]
        [TestCase(InvestigationLoader.Memos, "꺼진 등불", "", "invest.memo")]
        [TestCase(InvestigationLoader.Memos, "온실은 잠겨 있었다,0", "온실은 잠겨 있었다,", "invest.favor")]
        [TestCase(InvestigationLoader.Memos, "밧줄은 어제 배달했다,0", "밧줄은 어제 배달했다,1", "invest.favor")]
        [TestCase(InvestigationLoader.Memos, "온실은 잠겨 있었다,0", "온실은 잠겨 있었다,3", "invest.favor")]
        [TestCase(InvestigationLoader.Memos, "온실은 잠겨 있었다,0", "온실은 잠겨 있었다,-1", "invest.favor")]
        [TestCase(InvestigationLoader.Memos, "\"note2, note6\"", "\"note2, note66\"", "invest.reference")]
        [TestCase(InvestigationLoader.Memos, "필요하다,2,,note3", "필요하다,2,,note33", "invest.reference")]
        [TestCase(InvestigationLoader.Memos, "필요하다,2,,note3", "필요하다,2,,note2", "invest.reference")]
        [TestCase(InvestigationLoader.Memos, "cook,,,조사", "cook,,,시작", "invest.source_count")]
        [TestCase(InvestigationLoader.Spots, "밧줄,note4", "밧줄,", "invest.source_count")]
        [TestCase(InvestigationLoader.Spots, "화분,", "화분,note4", "invest.source_count")]
        [TestCase(InvestigationLoader.Spots, "밧줄,note4", "밧줄,note44", "invest.reference")]
        [TestCase(InvestigationLoader.Spots, "room10,2", "room10,1", "invest.duplicate")]
        [TestCase(InvestigationLoader.Spots, "화분", "", "invest.name")]
        [TestCase(InvestigationLoader.Spots, "80, 60", "0, 60", "invest.number")]
        [TestCase(InvestigationLoader.Spots, "80, 60", "80, -60", "invest.number")]
        [TestCase(InvestigationLoader.CallTable, "대화,gardener +2,s_gardener2\n", "", "invest.calls")]
        [TestCase(InvestigationLoader.CallTable, "대화,gardener +2", "대화,gardener +3", "invest.reference")]
        [TestCase(InvestigationLoader.CallTable, "대화,cook +1", "대화,postman +1", "invest.reference")]
        [TestCase(InvestigationLoader.CallTable, "실패,cook,s_cook_no\n", "", "invest.calls")]
        [TestCase(InvestigationLoader.CallTable, "실패,cook", "실패,postman", "invest.reference")]
        [TestCase(InvestigationLoader.CallTable, "접근,share,s_way_share\n", "", "invest.calls")]
        [TestCase(InvestigationLoader.CallTable, "접근,share", "접근,shout", "invest.reference")]
        [TestCase(InvestigationLoader.CallTable, "심문,note8,s_note8\n", "", "invest.calls")]
        [TestCase(InvestigationLoader.CallTable, "심문,note8", "심문,note4", "invest.reference")]
        [TestCase(InvestigationLoader.CallTable, "s_cook2 → s_cook2_salt", "s_cook2 그리고 s_cook2_salt", "invest.calls")]
        [TestCase(InvestigationLoader.CallTable, "s_cook2 → s_cook2_salt", "s_cook2 → s_cook2", "invest.calls")]
        [TestCase(InvestigationLoader.CallTable, "s_cook2 → s_cook2_salt", "s_cook2 → s_cook2_salt.", "invest.calls")]
        [TestCase(InvestigationLoader.CallTable, "s_cook2 → s_cook2_salt", "s_cook2 → s_nothing", "invest.reference")]
        [TestCase(InvestigationLoader.Calls, "seen:room5_1", "seen:room5_9", "invest.reference")]
        [TestCase(InvestigationLoader.Calls, "has:note2,,", "has:note9,,", "invest.conditions")]
        [TestCase(InvestigationLoader.Calls, "진행,intro,1,s_open,", "진행,intro,1,s_open,has:note1", "invest.conditions")]
        [TestCase(InvestigationLoader.Calls, "진행,board,1", "모순,note3,1", "invest.calls")]
        [TestCase(InvestigationLoader.Chapter, "no_approach,s_cook1", "no_approach,s_open", "invest.reference")]
        [TestCase(InvestigationLoader.Chapter, "screen.room3_2", "screen.room3_9", "invest.reference")]
        [TestCase(InvestigationLoader.Chapter, "안쪽", "", "invest.chapter")]
        [TestCase(InvestigationLoader.Chapter, "no_approach", "no_aproach", "invest.chapter")]
        [TestCase(InvestigationLoader.Chapter, "demon_named,s_named", "demon_named,s_nobody", "invest.reference")]
        [TestCase(InvestigationLoader.Chapter, "demon_named,s_named", "demon_named,", "invest.reference")]
        public void BrokenTable_IsRefusedWithItsReason(string table, string find, string replace, string code)
        {
            var report = new VnReport();
            Assert.IsNull(InvestigationTestData.Load(report, table, find, replace));
            CollectionAssert.Contains(report.Issues.Where(i => i.Severity == VnSeverity.Error).Select(i => i.Code), code, string.Join("\n", report.Issues));
        }

        [Test]
        public void NewColumns_AreRead()
        {
            var data = InvestigationTestData.Load();
            var gardener = data.FindPerson("gardener");
            CollectionAssert.AreEqual(new[] { Approach.Ask, Approach.Share }, gardener.Likes);
            CollectionAssert.AreEqual(new[] { "note2", "note6", "note7" }, gardener.Testimonies);
            Assert.AreEqual("꽃 이야기만 나오면 말이 길어진다", gardener.Temper);
            Assert.IsTrue(gardener.Suspect);
            Assert.IsFalse(data.FindPerson("postman").Suspect);
            Assert.IsFalse(data.FindPerson("postman").HasFavor);

            var memo = data.FindMemo("note8");
            Assert.AreEqual((MemoKind.Testimony, "cook", "room12", 1, MemoSource.Testimony), (memo.Kind, memo.SpeakerId, memo.PlaceId, memo.Favor, memo.Source));
            CollectionAssert.AreEqual(new[] { "note2", "note6" }, memo.Needs);
            CollectionAssert.AreEqual(new[] { "gardener" }, memo.About);
            CollectionAssert.AreEqual(new[] { "note3" }, data.FindMemo("note7").NeedsSolved);
            Assert.IsNull(data.FindMemo("note1").SpeakerId);
            Assert.AreEqual(MemoSource.Rebuttal, data.FindMemo("note10").Source);

            var spot = data.FindSpot("room3_2");
            Assert.IsNull(spot.MemoId);
            Assert.AreEqual(("높은 선반", "room3", "안쪽", 240, 380, 500, 140), (spot.Name, spot.PlaceId, spot.Screen, spot.X, spot.Y, spot.Width, spot.Height));
            Assert.AreEqual("note11", data.FindSpot("room3_1").MemoId);
            Assert.IsNull(data.FindSpot("room3_1").Screen);
            Assert.AreEqual("입구", data.MainScreens["room3"]);
            CollectionAssert.AreEquivalent(new[] { "s_cook1" }, data.ScenesWithoutApproach);
        }

        [Test]
        public void PlainCells_AreReadDirectly_AndUnknownCallsNeverAre()
        {
            var data = InvestigationTestData.Load();
            string Scenes(string action, string key) => string.Join(" ", data.Calls.Where(c => c.Action == action && c.Key == key).Select(c => c.Scene));
            Assert.AreEqual("s_cook2 s_cook2_salt", Scenes(CallAction.Talk, "cook +2"), "In the written order.");
            Assert.AreEqual("s_found", Scenes(CallAction.Examine, "room10_1"));
            Assert.AreEqual("s_way_share", Scenes(CallAction.Approach, "share"));
            Assert.AreEqual("s_see_room8 s_see_room8b", Scenes(CallAction.FirstVisit, "room8"), "Converted by hand as well, but only once.");
            Assert.IsTrue(data.Calls.All(c => CallAction.IsActive(c.Action, c.Key)));
            Assert.AreEqual("s_counter", Scenes(CallAction.Contradiction, "note3"));
            Assert.AreEqual("s_key_lie s_apology", Scenes(CallAction.Contradiction, "note6"));
            Assert.AreEqual("s_later s_defeat", Scenes(CallAction.Progress, CallAction.Later) + " " + Scenes(CallAction.Progress, CallAction.Defeat));
            Assert.AreEqual("s_silence s_named s_quiet", Scenes(CallAction.Rebuttal, "r2"));
            Assert.AreEqual("s_burn s_dawn", Scenes(CallAction.Progress, CallAction.Victory));
            Assert.AreEqual("s_half_rope", Scenes(CallAction.Progress, CallAction.FirstProofKey("note4")));
            Assert.AreEqual("s_bet_gardener", Scenes(CallAction.Declaration, "gardener"));
            // A row of the table that belongs to no rule of the game.
            Assert.AreEqual("", Scenes(CallAction.Progress, "reveal"));
            Assert.IsFalse(CallAction.IsActive(CallAction.Progress, "reveal"));
        }

        [TestCase("심문,note6,2,s_note6_shelf,seen:room3_2", "심문,note6,2,s_note6_shelf,has:note6", "seen('room3', 2)", "has('note6')")]
        [TestCase("조사,room3_2,3,s_shelf_more,has:note2", "조사,room3_2,3,s_shelf_more,seen:room3_2", "has('note2') && 's_shelf_more'", "seen('room3', 2) && 's_shelf_more'")]
        public void ConditionOnWhatTheActionGives_IsRefused(string row, string changedRow, string cell, string changedCell)
        {
            var report = new VnReport();
            var content = InvestigationTestData.Content;
            var files = content.Tables.ToDictionary(t => t.Name, t => t.File.text);
            StringAssert.Contains(row, files[InvestigationLoader.Calls]);
            foreach (var table in new[] { InvestigationLoader.Calls, InvestigationLoader.CallTable, InvestigationLoader.Spots })
                files[table] = files[table].Replace(row, changedRow).Replace(cell, changedCell);
            var data = InvestigationLoader.Load(files.ToDictionary(f => f.Key, f => System.Text.Encoding.UTF8.GetBytes(f.Value)), content.Scenes.Load(VnStagingMode.Approved, report), report);
            Assert.IsNull(data);
            CollectionAssert.AreEqual(new[] { "invest.unsupported" }, report.Issues.Where(i => i.Severity == VnSeverity.Error).Select(i => i.Code), string.Join("\n", report.Issues));
        }

        [Test]
        public void ForgottenCue_IsAnErrorEvenWhenAllAreForgotten()
        {
            const string rest = ",demon,[시점: 그늘지기 쪽으로 전환 후 대사 시작]\n";
            foreach (var lines in new[] { "s_talk_001" + rest, "s_bell_002" + rest, "s_board_003" + rest + "s_talk_001" + rest + "s_bell_002" + rest })
            {
                var report = new VnReport();
                Assert.IsNull(InvestigationTestData.Load(report, InvestigationLoader.Cues, lines, ""));
                Assert.IsTrue(report.Issues.Where(i => i.Severity == VnSeverity.Error).All(i => i.Code == "invest.cue"));
            }
        }

        // A direction that was entered as a line: only the approved, hidden line right beside the cue is its source.
        [TestCase("s_talk_001", "s_talk_002", "approved", true)]
        [TestCase("s_talk_003", "s_talk_002", "approved", true)]
        [TestCase("s_talk_001", "s_talk_003", "approved", false)]
        [TestCase("s_talk_001", "s_talk_002", "proposed", false)]
        [TestCase("s_talk_001", "s_talk_after_001", "approved", false)]
        public void CueFromAHiddenLine_NeedsThatLineBesideIt(string line, string hidden, string status, bool valid)
        {
            var report = new VnReport();
            var content = InvestigationTestData.Content;
            var files = content.Tables.ToDictionary(t => t.Name, t => t.File.text);
            var strings = WithDirection(content.Scenes.Strings.text, hidden, out var direction);
            const string cue = "s_talk_001,demon,[시점: 그늘지기 쪽으로 전환 후 대사 시작]";
            const string order = "s_talk,1,stage,[시점: 그늘지기 쪽으로 전환 후 대사 시작]";
            StringAssert.Contains(cue, files[InvestigationLoader.Cues]);
            StringAssert.Contains(order, files[InvestigationLoader.Directions]);
            files[InvestigationLoader.Cues] = files[InvestigationLoader.Cues].Replace(cue, $"{line},demon,{direction}");
            files[InvestigationLoader.Directions] = files[InvestigationLoader.Directions].Replace(order, "s_talk,1,stage,[효과음: 톱니바퀴가 맞물린다]");
            var bytes = new System.Func<string, byte[]>(System.Text.Encoding.UTF8.GetBytes);
            var scenario = VnScenarioLoader.Load(new VnSourceFiles
            {
                Scenario = content.Scenes.Scenario.bytes,
                Strings = bytes(strings),
                Characters = content.Scenes.Characters.bytes,
                Overlay = bytes(content.Scenes.Overlay.text + $"{hidden},,,say,hide,,,,,,,{status}\n"),
                SceneCollection = true
            }, VnStagingMode.Approved, report);
            Assert.IsNotNull(scenario, string.Join("\n", report.Issues));
            var data = InvestigationLoader.Load(files.ToDictionary(f => f.Key, f => bytes(f.Value)), scenario, report);
            Assert.AreEqual(valid, data != null, string.Join("\n", report.Issues));
            if (valid) CollectionAssert.Contains(data.DemonViewLines, line);
            else CollectionAssert.AreEqual(new[] { "invest.source" }, report.Issues.Where(i => i.Severity == VnSeverity.Error).Select(i => i.Code));
            var hides = status == "approved";
            Assert.AreEqual(hides && !valid ? 1 : 0, report.Issues.Count(i => i.Code == "invest.hidden"), "A hidden line without a cue may be a real one.");
            StringAssert.DoesNotContain(direction, string.Join("\n", report.Issues));
        }

        [Test]
        public void HiddenLineWithOtherWords_IsNoSourceAndIsReported([Values] bool directionInTheTable)
        {
            // As after a renumbered source: the row still hides something beside the cue, but it is a real line now.
            var report = new VnReport();
            var content = InvestigationTestData.Content;
            var files = content.Tables.ToDictionary(t => t.Name, t => t.File.bytes);
            var scenario = content.Scenes.Load(VnStagingMode.Approved, report);
            scenario.FindGroup("s_talk", 2).Say.Suppressed = true;
            if (!directionInTheTable)
                files[InvestigationLoader.Directions] = System.Text.Encoding.UTF8.GetBytes(System.Text.Encoding.UTF8.GetString(files[InvestigationLoader.Directions])
                    .Replace("s_talk,1,stage,[시점: 그늘지기 쪽으로 전환 후 대사 시작]", "s_talk,1,stage,[효과음: 톱니바퀴가 맞물린다]"));
            Assert.AreEqual(directionInTheTable, InvestigationLoader.Load(files, scenario, report) != null, string.Join("\n", report.Issues));
            Assert.AreEqual("s_talk_002", report.Issues.Single(i => i.Code == "invest.hidden").Id);
            Assert.AreEqual(directionInTheTable ? 0 : 1, report.Issues.Count(i => i.Code == "invest.source"));
        }

        /// <summary>Replaces one text with a direction.</summary>
        private static string WithDirection(string strings, string id, out string direction)
        {
            direction = "그늘지기가 보인 다음에 말한다";
            var lines = strings.Split('\n');
            var at = System.Array.FindIndex(lines, l => l.StartsWith(id + ","));
            Assert.GreaterOrEqual(at, 0);
            lines[at] = $"{id},{direction}";
            return string.Join("\n", lines);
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

        /// <summary>
        /// Whole routes: every memo that can be had, solved near and far and in both orders, and a defeat. The expected
        /// scenes, memos and incense come from the original tables, not from this code.
        /// </summary>
        [Test]
        public void LocalChapter_FollowsTheExpectedActions([Values("", "_remote", "_reversed", "_defeat")] string route)
        {
            var file = $"_private/investigation/chapter01/expected_actions{route}.csv";
            var data = LocalChapter();
            if (!File.Exists(file)) Assert.Ignore("비공개 예상 행동이 없어 검사하지 않았습니다.");
            var session = new InvestigationSession(data, new InvestigationConfig());
            foreach (var line in File.ReadAllLines(file).Skip(1))
            {
                var row = line.Split(',');
                IReadOnlyList<string> scenes = null;
                var pair = row[1].Split('+');
                var done = row[0] == "move" ? session.TryMove(row[1], out var move) && (scenes = move.Scenes) != null
                    : row[0] == "contradict" ? session.TryContradict(pair[0], pair[1], out var verdict) && (scenes = verdict.Scenes) != null
                    : row[0] == "examine" ? session.TryExamine(row[1], out scenes)
                    : row[0] == "question" ? session.TryAsk(row[1], out scenes)
                    : session.TryTalk(row[1], (Approach)System.Enum.Parse(typeof(Approach), row[0], true), out scenes);
                Assert.AreEqual(row[3] != "refused", done, line);
                if (done)
                {
                    var played = new List<string>();
                    do
                    {
                        played.AddRange(scenes);
                        if (scenes.Count == 0) continue;
                        session.BeginScenes(scenes, false);
                        session.EndScenes(scenes, false);
                    } while (row[0] == "move" && (scenes = session.NextAnswer()) != null);
                    Assert.AreEqual(row[3], string.Join(" ", played), line);
                }
                Assert.AreEqual((row[2], row[4], row[5]), (session.State.Memos.Count.ToString(), session.State.Incense.ToString(), session.State.Solved.Count.ToString()), line);
            }
        }

        /// <summary>The expected scenes come from running the original expressions in every combination of their conditions.</summary>
        [Test]
        public void LocalChapter_ConvertedCallsMatchTheOriginalsInEveryState()
        {
            const string file = "_private/investigation/chapter01/expected_calls.csv";
            var data = LocalChapter();
            if (!File.Exists(file)) Assert.Ignore("비공개 예상 호출이 없어 검사하지 않았습니다.");
            var tested = new HashSet<string>();
            foreach (var line in File.ReadAllLines(file).Skip(1))
            {
                var row = line.Split(',');
                var state = new InvestigationState { Visited = data.Places.Take(int.Parse(row[2])).Select(p => p.Id).ToList() };
                foreach (var condition in row[3].Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries))
                {
                    var parts = condition.Split(':');
                    (parts[0] == "has" ? state.Memos : parts[0] == "seen" ? state.Examined : state.PlayedScenes).Add(parts[1]);
                }
                Assert.AreEqual(row[4], string.Join(" ", InvestigationRules.Scenes(data, state, row[0], row[1])), line);
                tested.Add(row[0] + "/" + row[1]);
            }
            CollectionAssert.IsSubsetOf(data.Calls.Where(c => c.All.Length + c.Any.Length > 0).Select(c => c.Action + "/" + c.Key).Distinct(), tested, "Every conditional call.");
        }

        [Test]
        public void LocalChapter_ReachesEverythingButTheLockedMemos() => InvestigationActionTests.CheckReachableMemos(LocalChapter());

        [Test]
        public void LocalChapter_EveryActionHasSomethingToPlay() => InvestigationActionTests.CheckNothingIsEverEmpty(LocalChapter());

        [Test]
        public void LocalChapter_SpotsFitTheirPictureAndDoNotOverlap()
        {
            var size = AssetDatabase.LoadAssetAtPath<InvestigationSettings>("Assets/_Soulstake/Data/Investigation/InvestigationSettings.asset").SearchSize;
            var spots = LocalChapter().Spots;
            RectInt Area(InvestigationSpot s) => new RectInt(s.X, s.Y, s.Width, s.Height);
            foreach (var spot in spots)
            {
                Assert.IsTrue(spot.X + spot.Width <= size.x && spot.Y + spot.Height <= size.y, spot.Id);
                foreach (var other in spots.Where(o => o != spot && o.PlaceId == spot.PlaceId && o.Screen == spot.Screen))
                    Assert.IsFalse(Area(spot).Overlaps(Area(other)) && !(Contains(Area(spot), Area(other)) || Contains(Area(other), Area(spot))), $"{spot.Id} {other.Id}");
            }
        }

        private static bool Contains(RectInt a, RectInt b) => a.xMin <= b.xMin && a.yMin <= b.yMin && a.xMax >= b.xMax && a.yMax >= b.yMax;

        [Test]
        public void LocalChapter_ShadowRulesHoldEverywhere() => InvestigationRuleTests.CheckShadowEverywhere(LocalChapter());
    }
}
