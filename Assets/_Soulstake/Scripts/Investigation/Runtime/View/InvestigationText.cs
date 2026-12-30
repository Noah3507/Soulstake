using System.Collections.Generic;

namespace Soulstake.Investigation
{
    /// <summary>Words of the interface. Those marked provisional are not in the planning document.</summary>
    public static class InvestigationText
    {
        public const string Search = "조사", Ask = "심문", Accuse = "확정 추리", Notebook = "수첩", NotReady = "개발 예정";
        /// <summary>Provisional.</summary>
        public const string NothingToSearch = "조사할 것이 없다";
        public const string NothingLeft = "더 들을 말이 없다";
        public const string Hiding = "아직 숨기는 게 있다";
        public const string NothingToRecall = "기억할 말이 없다";
        /// <summary>Provisional.</summary>
        public const string FullFavor = "충분히 가까워졌다";
        public const string Worked = "통했다", DidNotWork = "통하지 않았다";
        public const string NewMemo = "새 메모";
        public const string PeopleTab = "인물", OverviewTab = "사건 개요", Close = "수첩 덮기";
        /// <summary>Provisional: the contents have not been written yet.</summary>
        public const string OverviewEmpty = "자료 준비 중";
        public const string Leave = "판으로 돌아가기";

        public const string Contradict = "모순 짚기", Submit = "짚는다", GiveUp = "그만두기", Verdict = "간파";
        /// <summary>Provisional.</summary>
        public const string PickClaim = "의심스러운 주장이나 동기를 고른다", PickProof = "그 말과 어긋나는 메모를 고른다", ReadyToSubmit = "두 장을 맞대어 본다";
        /// <summary>Provisional.</summary>
        public const string Defeat = "향이 모두 탔습니다", Restart = "처음부터 다시 시작";

        private static readonly Dictionary<MemoKind, string> Kinds = new Dictionary<MemoKind, string>
        {
            [MemoKind.Claim] = "주장", [MemoKind.Testimony] = "증언", [MemoKind.Trace] = "흔적", [MemoKind.Motive] = "동기"
        };

        /// <param name="half">In half segments.</param>
        public static string Incense(int half) => half == 1 ? "반 마디" : $"{half / 2}마디{(half % 2 > 0 ? " 반" : "")}";
        public static string NeedsFavor(int favor) => $"더 말하려 하지 않는다\n(호감도 {favor} 필요)";
        public static string TalkLabel(bool full) => full ? "대화 · " + FullFavor : "대화";
        public static string MemoCount(int count) => $"메모 {count}장";
        public static string MemosTab(int count) => $"메모 {count}";
        public static string ScreenButton(string screen) => $"{screen} 보기";
        public static string Favor(int favor, int max) => "호감도 " + new string('●', favor) + new string('○', max - favor);

        /// <summary>Kind, speaker and place of a memo.</summary>
        public static string Describe(InvestigationData data, InvestigationMemo memo)
        {
            var speaker = memo.SpeakerId != null ? data.FindPerson(memo.SpeakerId).Name + " · " : "";
            return $"{Kinds[memo.Kind]} · {speaker}{data.FindPlace(memo.PlaceId).Name}";
        }

        /// <summary>Provisional: the testimonies left are shown as a number.</summary>
        public static string Describe(InvestigationData data, InvestigationState state, InvestigationPerson person)
        {
            var left = InvestigationRules.TestimoniesLeft(state, person);
            var testimonies = left > 0 ? $"남은 증언 {left}" : NothingLeft;
            return person.HasFavor ? $"호감도 {InvestigationRules.Favor(state, person.Id)}/{data.MaxFavor} · {testimonies}" : testimonies;
        }

        /// <summary>Null when the person tells the next testimony.</summary>
        public static string Reason(InvestigationData data, InvestigationState state, InvestigationPerson person)
        {
            switch (InvestigationRules.CanAsk(data, state, person))
            {
                case TestimonyBlock.NothingLeft: return NothingLeft;
                case TestimonyBlock.Favor: return NeedsFavor(InvestigationRules.NextTestimony(data, state, person).Favor);
                case TestimonyBlock.Hiding: return Hiding;
                default: return null;
            }
        }
    }
}
