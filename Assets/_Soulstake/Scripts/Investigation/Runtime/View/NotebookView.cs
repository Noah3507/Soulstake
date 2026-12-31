using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Soulstake.Investigation
{
    public enum NotebookTab { Memos, People, Overview }

    /// <summary>
    /// The open notebook, also where a claim and its proof are chosen and where the demon is answered. The tab, the place filter and the choice are
    /// only a matter of the screen and are not saved.
    /// </summary>
    public sealed class NotebookView : MonoBehaviour
    {
        private const int Columns = 4;

        [SerializeField] private InvestigationButton _memosTab;
        [SerializeField] private InvestigationButton _peopleTab;
        [SerializeField] private InvestigationButton _overviewTab;
        [SerializeField] private InvestigationButton _close;
        [SerializeField] private InvestigationButton _filterTemplate;
        [SerializeField] private InvestigationButton _contradict;
        [Tooltip("In place of the tabs while a claim and its proof are chosen.")]
        [SerializeField] private GameObject _choice;
        [SerializeField] private TMP_Text _guide;
        [SerializeField] private TMP_Text _incense;
        [SerializeField] private InvestigationButton _submit;
        [SerializeField] private InvestigationButton _giveUp;
        [SerializeField] private ScrollRect _scroll;
        [SerializeField] private NotebookCard _memoTemplate;
        [SerializeField] private NotebookCard _personTemplate;
        [SerializeField] private TMP_Text _overviewText;

        [Header("Layout, pixels at 1920x1080 from the top left of the notebook")]
        [SerializeField] private float[] _columnX = { 48, 509, 971, 1432 };
        [SerializeField] private float _cardWidth = 440;
        [SerializeField] private float _minHeight = 96;
        [SerializeField] private float _rowGap = 19;
        [Tooltip("Top of the first row, with and without the filters above it.")]
        [SerializeField] private float _memosTop = 169;
        [SerializeField] private float _peopleTop = 102;
        [SerializeField] private float _height = 626;
        [Tooltip("While the demon is answered: the first row, and how far the filters move down.")]
        [SerializeField] private float _answerTop = 219;
        [SerializeField] private float _answerFilterShift = 50;
        [Tooltip("A memo that was wrong in this rebuttal.")]
        [SerializeField, Range(0, 1)] private float _refusedAlpha = 0.38f;

        private readonly List<InvestigationButton> _filters = new List<InvestigationButton>();
        private readonly List<NotebookCard> _memos = new List<NotebookCard>();
        private readonly List<NotebookCard> _people = new List<NotebookCard>();
        private List<InvestigationPlace> _places = new List<InvestigationPlace>();
        private List<InvestigationMemo> _shown = new List<InvestigationMemo>();
        private InvestigationSession _session;
        private float? _filterY;
        /// <summary>The question whose filter and scroll position are kept.</summary>
        private string _question, _questionFilter;

        public event Action<string> MemoPresented;
        public event Action CloseClicked;
        public event Action ContradictClicked;
        public event Action SubmitClicked;
        public event Action GiveUpClicked;

        public Func<bool> InputOpen { get; set; }
        public bool Visible => gameObject.activeSelf;
        public NotebookTab Tab { get; private set; }
        /// <summary>A claim and its proof are being chosen.</summary>
        public bool Choosing { get; private set; }
        /// <summary>A rebuttal is being answered: a click on a memo presents it at once.</summary>
        public bool Answering { get; private set; }
        /// <summary>Memo ID, or null while none is chosen.</summary>
        public string Claim { get; private set; }
        /// <summary>Memo ID, or null while none is chosen. Never without a claim.</summary>
        public string Proof { get; private set; }
        public string Guide => _choice.activeInHierarchy ? _guide.text : null;
        public string IncenseText => _choice.activeInHierarchy ? _incense.text : null;
        public InvestigationButton ContradictButton => _contradict;
        public InvestigationButton SubmitButton => _submit;
        public InvestigationButton GiveUpButton => _giveUp;
        /// <summary>Null when the memo is not shown.</summary>
        public NotebookCard MemoCard(string memo)
        {
            var index = Tab == NotebookTab.Memos ? _shown.FindIndex(m => m.Id == memo) : -1;
            return index < 0 ? null : _memos[index];
        }

        /// <summary>Place ID, or null for all.</summary>
        public string Filter { get; private set; }
        public ScrollRect Scroll => _scroll;
        /// <summary>Cards of the open tab, in reading order.</summary>
        public IReadOnlyList<NotebookCard> Cards => (Tab == NotebookTab.People ? _people : _memos).FindAll(c => c.gameObject.activeInHierarchy);
        public string Overview => _overviewText.gameObject.activeInHierarchy ? _overviewText.text : null;
        public InvestigationButton TabButton(NotebookTab tab) => tab == NotebookTab.Memos ? _memosTab : tab == NotebookTab.People ? _peopleTab : _overviewTab;
        public InvestigationButton CloseButton => _close;
        /// <summary>Null when the place has no memo and so no filter.</summary>
        public InvestigationButton FilterButton(string place)
        {
            var index = _places.FindIndex(p => p.Id == place);
            return index < 0 ? null : _filters[index];
        }

        private bool Open() => InputOpen != null && InputOpen();

        private void Awake()
        {
            foreach (NotebookTab tab in Enum.GetValues(typeof(NotebookTab))) TabButton(tab).Bind(Open, () => Show(tab, null));
            _close.Bind(Open, () => CloseClicked?.Invoke());
            _contradict.Bind(Open, () => ContradictClicked?.Invoke());
            _submit.Bind(Open, () => SubmitClicked?.Invoke());
            _giveUp.Bind(Open, () => GiveUpClicked?.Invoke());
        }

        /// <param name="filter">Only the memos of this place. Null: all.</param>
        public void Open(InvestigationSession session, string filter)
        {
            _session = session;
            Choosing = Answering = false;
            gameObject.SetActive(true);
            Show(NotebookTab.Memos, filter);
        }

        /// <summary>Every owned memo, to choose a claim and its proof from.</summary>
        public void OpenChoice(InvestigationSession session)
        {
            _session = session;
            Choosing = true;
            Answering = false;
            gameObject.SetActive(true);
            Show(NotebookTab.Memos, null);
        }

        /// <summary>
        /// Every owned memo, to answer a rebuttal with. After a wrong one the same question comes back as it was left.
        /// </summary>
        public void OpenAnswer(InvestigationSession session, Question question)
        {
            var same = _session == session && _question == question.Key;
            var position = same ? _answerScroll : Vector2.zero;
            _session = session;
            Choosing = false;
            Answering = true;
            gameObject.SetActive(true);
            _question = question.Key;
            Show(NotebookTab.Memos, same ? _questionFilter : null);
            _answerScroll = _scroll.content.anchoredPosition = position;
        }

        private Vector2 _answerScroll;

        public void Close()
        {
            if (Answering && Visible) _answerScroll = _scroll.content.anchoredPosition;
            gameObject.SetActive(false);
        }

        private void Show(NotebookTab tab, string filter)
        {
            Tab = tab;
            Filter = filter;
            if (Answering) _questionFilter = filter;
            Claim = Proof = null;
            var data = _session.Data;
            var state = _session.State;
            // The count never follows the filter.
            _memosTab.Show(InvestigationText.MemosTab(state.Memos.Count), null, true, tab == NotebookTab.Memos);
            _peopleTab.Show(InvestigationText.PeopleTab, null, true, tab == NotebookTab.People);
            _overviewTab.Show(InvestigationText.OverviewTab, null, true, tab == NotebookTab.Overview);
            InvestigationButton.Row(new[] { _memosTab, _peopleTab, _overviewTab }, _columnX[0], 16, 8);
            _close.Show(InvestigationText.Close);
            foreach (var button in new[] { _memosTab, _peopleTab, _overviewTab, _close }) button.gameObject.SetActive(!Choosing && !Answering);
            _contradict.gameObject.SetActive(!Choosing && !Answering && tab == NotebookTab.Memos);
            _contradict.Show(InvestigationText.Contradict);
            _choice.SetActive(Choosing);
            _giveUp.Show(InvestigationText.GiveUp);
            ShowFilters();

            var memos = tab == NotebookTab.Memos ? InvestigationRules.OwnedMemos(data, state, filter) : new List<InvestigationMemo>();
            var newest = InvestigationRules.NewestMemo(data, state);
            InvestigationButton.Fill(_memos, _memoTemplate, memos.Count);
            _shown = memos;
            var bottom = Layout(_memos, memos.Count, (card, i) =>
            {
                var id = memos[i].Id;
                card.Bind(() => (Choosing || Answering && CanPresent(id)) && Open(), () => Click(id));
                card.ShowSolved(state.Solved.Contains(id));
                return card.Show(InvestigationText.Describe(data, memos[i]), memos[i].Text, null, id == newest, _cardWidth);
            });
            ShowChoice();

            var people = tab == NotebookTab.People ? data.People : new List<InvestigationPerson>();
            InvestigationButton.Fill(_people, _personTemplate, people.Count);
            bottom = Mathf.Max(bottom, Layout(_people, people.Count, (card, i) =>
                card.Show($"{people[i].Name}  {data.FindPlace(people[i].PlaceId).Name}", people[i].Temper, InvestigationText.Describe(data, state, people[i]), false, _cardWidth)));

            // Provisional. The contents will be titles and texts in three columns.
            _overviewText.gameObject.SetActive(tab == NotebookTab.Overview);
            _overviewText.text = InvestigationText.OverviewEmpty;

            var top = Answering ? _answerTop : tab == NotebookTab.Memos && !Choosing ? _memosTop : _peopleTop;
            var view = (RectTransform)_scroll.transform;
            // A little room above the first row, so nothing of it is cut off.
            view.anchoredPosition = new Vector2(0, -top + 8);
            view.sizeDelta = new Vector2(view.sizeDelta.x, _height - top + 8);
            _scroll.content.sizeDelta = new Vector2(_scroll.content.sizeDelta.x, bottom + _rowGap);
            _scroll.content.anchoredPosition = Vector2.zero;
            _scroll.velocity = Vector2.zero;
        }

        private void ShowFilters()
        {
            _places = Tab == NotebookTab.Memos && !Choosing ? _session.Data.Places.FindAll(p => InvestigationRules.OwnedMemos(_session.Data, _session.State, p.Id).Count > 0) : new List<InvestigationPlace>();
            InvestigationButton.Fill(_filters, _filterTemplate, _places.Count);
            _filterY ??= _filterTemplate.Rect.anchoredPosition.y;
            foreach (var filter in _filters) filter.Rect.anchoredPosition = new Vector2(0, _filterY.Value - (Answering ? _answerFilterShift : 0));
            for (var i = 0; i < _places.Count; i++)
            {
                var id = _places[i].Id;
                _filters[i].Bind(Open, () => Show(NotebookTab.Memos, Filter == id ? null : id));
                _filters[i].Show(_places[i].Name, null, true, id == Filter);
            }
            InvestigationButton.Row(_filters.Take(_places.Count), _columnX[0], 16, 8);
        }

        private bool CanPresent(string memo) => _session.Asked is Question question && DeductionRules.CanPresent(_session.State, question.Rebuttal, memo);

        private void Click(string memo)
        {
            if (Answering) MemoPresented?.Invoke(memo);
            else Choose(memo);
        }

        /// <summary>
        /// The first is a claim, the second anything else. A click on a chosen memo takes it back, the claim together
        /// with its proof, and a click on another one replaces the proof.
        /// </summary>
        private void Choose(string memo)
        {
            if (memo == Claim) Claim = Proof = null;
            else if (memo == Proof) Proof = null;
            else if (Claim != null) Proof = memo;
            else if (InvestigationRules.CanAccuse(_session.Data, _session.State, memo)) Claim = memo;
            ShowChoice();
        }

        /// <summary>Shows what is chosen without building the cards again, so the notebook stays where it was scrolled to.</summary>
        private void ShowChoice()
        {
            for (var i = 0; i < _shown.Count; i++)
            {
                var id = _shown[i].Id;
                if (Answering)
                {
                    var rebuttal = _session.Asked?.Rebuttal;
                    _memos[i].ShowChoice(rebuttal != null && _session.State.Deduction.Given.Contains(DeductionRules.GivenKey(rebuttal, id)),
                        rebuttal != null && DeductionRules.IsRefused(_session.State, rebuttal, id), _refusedAlpha);
                    continue;
                }
                _memos[i].ShowChoice(id == Claim || id == Proof, Choosing && Claim == null && !InvestigationRules.CanAccuse(_session.Data, _session.State, id));
            }
            _guide.text = Claim == null ? InvestigationText.PickClaim : Proof == null ? InvestigationText.PickProof : InvestigationText.ReadyToSubmit;
            _incense.text = "남은 향 " + InvestigationText.Incense(_session.State.Incense);
            _submit.Show(InvestigationText.Submit, null, Proof != null);
        }

        /// <summary>Rows of four, each as high as its highest card. Returns the lower edge of the last one.</summary>
        private float Layout(List<NotebookCard> cards, int count, Func<NotebookCard, int, float> show)
        {
            var y = 8f;
            for (var row = 0; row < count; row += Columns)
            {
                var height = _minHeight;
                for (var i = row; i < Mathf.Min(row + Columns, count); i++)
                {
                    var needed = Mathf.Max(_minHeight, show(cards[i], i));
                    cards[i].PutAt(new Vector2(_columnX[i - row], -y));
                    cards[i].Rect.sizeDelta = new Vector2(_cardWidth, needed);
                    height = Mathf.Max(height, needed);
                }
                y += height + _rowGap;
            }
            return count > 0 ? y - _rowGap : y;
        }
    }
}
