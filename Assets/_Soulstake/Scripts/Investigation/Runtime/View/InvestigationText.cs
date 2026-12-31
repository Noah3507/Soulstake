using System.Collections.Generic;

namespace Soulstake.Investigation
{
    /// <summary>Words of the interface. Those marked provisional are not in the planning document.</summary>
    public static class InvestigationText
    {
        public const string Search = "조사", Ask = "심문", Accuse = "확정 추리", Notebook = "수첩";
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
        public const string BetStarts = "확정 추리 시작!", RebuttalStarts = "제 령 개 시", LastWord = "외 통 수";
        public const string Bet = "내기를 건다", Retreat = "물러난다", Rebuttal = "악령의 반론";
        public const string Concede = "…할 말이 없다";
        /// <summary>Provisional.</summary>
        public const string NobodyToAccuse = "지목할 사람이 없다", NoSuspect = "용의자가 아니다", WrongSuspect = "이미 틀린 지목이다";
        /// <summary>Provisional.</summary>
        public const string NoMotive = "가진 동기 메모가 없다", Accused = "지금 지목한 사람", NothingClears = "아직 모른다";
        /// <summary>Provisional.</summary>
        public const string ChooseMore = "왼쪽 판에서 장소를 고르고, 동기 메모를 한 장 고른다", ReadyToBet = "모두 골랐다";
        /// <summary>Provisional.</summary>
        public const string PresentGuide = "맞설 메모를 누르면 바로 내민다. 틀린 메모는 향을 태운다", ConcedeGuide = "이 말에 맞설 메모가 없다";
        /// <summary>Provisional.</summary>
        public const string Resume = "이어 보기", EndingLeft = "이야기가 아직 끝나지 않았습니다";
        /// <summary>Provisional.</summary>
        public const string TryDeductionAgain = "확정 추리를 다시 하면 이어집니다";
        /// <summary>Provisional.</summary>
        public const string Defeat = "향이 모두 탔습니다", Restart = "처음부터 다시 시작";

        private static readonly Dictionary<MemoKind, string> Kinds = new Dictionary<MemoKind, string>
        {
            [MemoKind.Claim] = "주장", [MemoKind.Testimony] = "증언", [MemoKind.Trace] = "흔적", [MemoKind.Motive] = "동기"
        };

        private static readonly Dictionary<RebuttalStage, string> Stages = new Dictionary<RebuttalStage, string>
        {
            [RebuttalStage.Who] = "누가", [RebuttalStage.Why] = "왜", [RebuttalStage.Where] = "어디를"
        };

        private static readonly string[] Ordinals = { "첫", "두", "세", "네", "다섯", "여섯", "일곱", "여덟", "아홉", "열" };

        /// <summary>What is said before the demon asks about a place.</summary>
        /// <param name="number">From 1.</param>
        public static string PlaceLine(int number, string place) => $"{(number <= Ordinals.Length ? Ordinals[number - 1] : number.ToString())} 번째, {place}.";

        /// <summary>Null when the final accusation can start.</summary>
        public static string Reason(AccusationBlock block) =>
            block == AccusationBlock.NobodyHere ? NobodyToAccuse : block == AccusationBlock.NoSuspect ? NoSuspect : block == AccusationBlock.RuledOut ? WrongSuspect : null;

        public static string AccuseTitle(string person) => $"{Accuse} · {person}";
        public static string MotiveTitle(bool chosen) => $"왜 · 동기 메모 {(chosen ? 1 : 0)}/1";
        public static string PlaceTitle(int chosen, int needed) => $"어디를 · 장소 {chosen}/{needed}";
        public const string ProofTitle = "증명 목록";
        public static string Clears(InvestigationMemo memo) => "아니다: " + memo.Text;
        public static string Mark(ChoiceMark mark) => mark == ChoiceMark.Chosen ? "고름" : mark == ChoiceMark.Proven ? "증명함" : mark == ChoiceMark.RuledOut ? "틀림" : "";

        /// <summary>Where the final accusation stands.</summary>
        public static string Status(InvestigationData data, InvestigationState state, Question question)
        {
            var rebuttal = question.Rebuttal;
            var target = rebuttal.Stage == RebuttalStage.Who ? data.FindPerson(question.Target).Name
                : rebuttal.Stage == RebuttalStage.Where ? data.FindPlace(question.Target).Name : Describe(data, data.FindMemo(question.Target));
            var text = $"{Stages[rebuttal.Stage]} · {target} · 꺾은 반론 {DeductionRules.SolvedCount(data, state)}개 · <color=#FFA35C>남은 향 {Incense(state.Incense)}</color>";
            return rebuttal.Kind == RebuttalKind.All ? $"{text} · 메모 {rebuttal.Proofs.Length}장 필요 ({DeductionRules.GivenCount(state, rebuttal)}/{rebuttal.Proofs.Length})" : text;
        }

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
