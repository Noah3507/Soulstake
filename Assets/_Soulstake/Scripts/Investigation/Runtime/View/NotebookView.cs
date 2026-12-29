using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Soulstake.Investigation
{
    public enum NotebookTab { Memos, People, Overview }

    /// <summary>The open notebook. The tab and the place filter are only a matter of the screen and are not saved.</summary>
    public sealed class NotebookView : MonoBehaviour
    {
        private const int Columns = 4;

        [SerializeField] private InvestigationButton _memosTab;
        [SerializeField] private InvestigationButton _peopleTab;
        [SerializeField] private InvestigationButton _overviewTab;
        [SerializeField] private InvestigationButton _close;
        [SerializeField] private InvestigationButton _filterTemplate;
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

        private readonly List<InvestigationButton> _filters = new List<InvestigationButton>();
        private readonly List<NotebookCard> _memos = new List<NotebookCard>();
        private readonly List<NotebookCard> _people = new List<NotebookCard>();
        private List<InvestigationPlace> _places = new List<InvestigationPlace>();
        private InvestigationSession _session;

        public event Action CloseClicked;

        public Func<bool> InputOpen { get; set; }
        public bool Visible => gameObject.activeSelf;
        public NotebookTab Tab { get; private set; }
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
        }

        /// <param name="filter">Only the memos of this place. Null: all.</param>
        public void Open(InvestigationSession session, string filter)
        {
            _session = session;
            gameObject.SetActive(true);
            Show(NotebookTab.Memos, filter);
        }

        public void Close() => gameObject.SetActive(false);

        private void Show(NotebookTab tab, string filter)
        {
            Tab = tab;
            Filter = filter;
            var data = _session.Data;
            var state = _session.State;
            // The count never follows the filter.
            _memosTab.Show(InvestigationText.MemosTab(state.Memos.Count), null, true, tab == NotebookTab.Memos);
            _peopleTab.Show(InvestigationText.PeopleTab, null, true, tab == NotebookTab.People);
            _overviewTab.Show(InvestigationText.OverviewTab, null, true, tab == NotebookTab.Overview);
            InvestigationButton.Row(new[] { _memosTab, _peopleTab, _overviewTab }, _columnX[0], 16, 8);
            _close.Show(InvestigationText.Close);
            ShowFilters();

            var memos = tab == NotebookTab.Memos ? InvestigationRules.OwnedMemos(data, state, filter) : new List<InvestigationMemo>();
            var newest = InvestigationRules.NewestMemo(data, state);
            InvestigationButton.Fill(_memos, _memoTemplate, memos.Count);
            var bottom = Layout(_memos, memos.Count, (card, i) => card.Show(InvestigationText.Describe(data, memos[i]), memos[i].Text, null, memos[i].Id == newest, _cardWidth));

            var people = tab == NotebookTab.People ? data.People : new List<InvestigationPerson>();
            InvestigationButton.Fill(_people, _personTemplate, people.Count);
            bottom = Mathf.Max(bottom, Layout(_people, people.Count, (card, i) =>
                card.Show($"{people[i].Name}  {data.FindPlace(people[i].PlaceId).Name}", people[i].Temper, InvestigationText.Describe(data, state, people[i]), false, _cardWidth)));

            // Provisional. The contents will be titles and texts in three columns.
            _overviewText.gameObject.SetActive(tab == NotebookTab.Overview);
            _overviewText.text = InvestigationText.OverviewEmpty;

            var top = tab == NotebookTab.Memos ? _memosTop : _peopleTop;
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
            _places = Tab == NotebookTab.Memos ? _session.Data.Places.FindAll(p => InvestigationRules.OwnedMemos(_session.Data, _session.State, p.Id).Count > 0) : new List<InvestigationPlace>();
            InvestigationButton.Fill(_filters, _filterTemplate, _places.Count);
            for (var i = 0; i < _places.Count; i++)
            {
                var id = _places[i].Id;
                _filters[i].Bind(Open, () => Show(NotebookTab.Memos, Filter == id ? null : id));
                _filters[i].Show(_places[i].Name, null, true, id == Filter);
            }
            InvestigationButton.Row(_filters.Take(_places.Count), _columnX[0], 16, 8);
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
                    cards[i].Rect.anchoredPosition = new Vector2(_columnX[i - row], -y);
                    cards[i].Rect.sizeDelta = new Vector2(_cardWidth, needed);
                    height = Mathf.Max(height, needed);
                }
                y += height + _rowGap;
            }
            return count > 0 ? y - _rowGap : y;
        }
    }
}
