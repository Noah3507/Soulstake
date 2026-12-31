using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

namespace Soulstake.Investigation
{
    /// <summary>
    /// The lower edge of the board: the people of the place, what can be done with the selected one, and the closed
    /// notebook. The selection is only a matter of the screen and is not saved.
    /// </summary>
    public sealed class ActionBar : MonoBehaviour
    {
        private static readonly Approach[] Approaches = (Approach[])Enum.GetValues(typeof(Approach));

        [SerializeField] private TMP_Text _placeName;
        [SerializeField] private InvestigationButton _personTemplate;
        [SerializeField] private TMP_Text _favor;
        [SerializeField] private InvestigationButton _search;
        [SerializeField] private InvestigationButton _ask;
        [SerializeField] private InvestigationButton _accuse;
        [SerializeField] private GameObject _talk;
        [SerializeField] private TMP_Text _talkLabel;
        [Tooltip("In the order of the enum.")]
        [SerializeField] private InvestigationButton[] _approaches;
        [SerializeField] private InvestigationButton _notebook;
        [SerializeField] private GameObject _newMemo;

        private readonly List<InvestigationButton> _tabs = new List<InvestigationButton>();
        private List<InvestigationPerson> _people = new List<InvestigationPerson>();
        private InvestigationSession _session;
        private string _place;

        public event Action SearchClicked;
        public event Action AskClicked;
        public event Action<Approach> ApproachClicked;
        public event Action NotebookClicked;
        public event Action AccuseClicked;

        /// <summary>Asked before a press and again before a click counts.</summary>
        public Func<bool> InputOpen { get; set; }
        /// <summary>Null where nobody is.</summary>
        public InvestigationPerson Person { get; private set; }
        public IReadOnlyList<InvestigationButton> PersonTabs => _tabs.FindAll(t => t.gameObject.activeSelf);
        public string Favor => _favor.text;
        public TMP_Text PlaceName => _placeName;
        public string TalkLabel => _talkLabel.text;
        public InvestigationButton SearchButton => _search;
        public InvestigationButton AskButton => _ask;
        public InvestigationButton AccuseButton => _accuse;
        /// <summary>People without favor cannot be talked to.</summary>
        public bool TalkVisible => _talk.activeInHierarchy;
        public InvestigationButton ApproachButton(Approach approach) => _approaches[(int)approach];
        public InvestigationButton NotebookButton => _notebook;
        public bool NewMemoVisible => _newMemo.activeInHierarchy;

        private void Awake()
        {
            bool Open() => InputOpen != null && InputOpen();
            _search.Bind(Open, () => SearchClicked?.Invoke());
            _ask.Bind(Open, () => AskClicked?.Invoke());
            _accuse.Bind(Open, () => AccuseClicked?.Invoke());
            _notebook.Bind(Open, () => NotebookClicked?.Invoke());
            foreach (var approach in Approaches) ApproachButton(approach).Bind(Open, () => ApproachClicked?.Invoke(approach));
        }

        public void Open(InvestigationSession session)
        {
            _session = session;
            _place = null;
            Refresh();
        }

        public void Select(InvestigationPerson person)
        {
            if (!_people.Contains(person)) return;
            Person = person;
            Refresh();
        }

        /// <summary>Shows the current state. Cheap enough for every frame.</summary>
        public void Refresh()
        {
            var data = _session.Data;
            var state = _session.State;
            if (_place != state.Detective)
            {
                _place = state.Detective;
                _people = data.People.FindAll(p => p.PlaceId == _place);
                Person = _people.FirstOrDefault();
            }
            var place = data.FindPlace(_place).Name;
            if (_placeName.text != place) _placeName.text = place;
            ShowPeople();

            var searchable = data.Spots.Exists(s => s.PlaceId == _place);
            _search.Show(InvestigationText.Search, searchable ? "" : InvestigationText.NothingToSearch, searchable);
            var accusation = InvestigationText.Reason(DeductionRules.CanAccuse(state, Person));
            _accuse.Show(InvestigationText.Accuse, accusation, accusation == null);
            _ask.gameObject.SetActive(Person != null);
            _talk.SetActive(Person != null && Person.HasFavor);
            if (Person != null)
            {
                var reason = InvestigationText.Reason(data, state, Person);
                _ask.Show(InvestigationText.Ask, reason, reason == null);
                if (Person.HasFavor) ShowApproaches();
            }
            _notebook.Show(InvestigationText.Notebook, InvestigationText.MemoCount(state.Memos.Count));
            _newMemo.SetActive(InvestigationRules.NewestMemo(data, state) != null);
        }

        private void ShowPeople()
        {
            for (var i = _tabs.Count; i < _people.Count; i++)
            {
                InvestigationButton.Fill(_tabs, _personTemplate, i + 1);
                var index = i;
                _tabs[i].Bind(() => InputOpen != null && InputOpen(), () => Select(_people[index]));
            }
            for (var i = 0; i < _tabs.Count; i++)
            {
                _tabs[i].gameObject.SetActive(i < _people.Count);
                if (i < _people.Count) _tabs[i].Show(_people[i].Name, null, true, _people[i] == Person);
            }
            var x = InvestigationButton.Row(_tabs, _placeName.rectTransform.anchoredPosition.x + _placeName.GetPreferredValues(_placeName.text).x + 24, 16, 12);
            _favor.rectTransform.anchoredPosition = new Vector2(x + 4, _favor.rectTransform.anchoredPosition.y);
            var favor = Person != null && Person.HasFavor ? InvestigationText.Favor(InvestigationRules.Favor(_session.State, Person.Id), _session.Data.MaxFavor) : "";
            if (_favor.text != favor) _favor.text = favor;
        }

        private void ShowApproaches()
        {
            // Here, so the results below the buttons stay readable.
            var label = InvestigationText.TalkLabel(InvestigationRules.Favor(_session.State, Person.Id) >= _session.Data.MaxFavor);
            if (_talkLabel.text != label) _talkLabel.text = label;
            foreach (var approach in Approaches)
            {
                var block = InvestigationRules.CanTalk(_session.Data, _session.State, Person, approach);
                var note = block == ApproachBlock.NothingToRecall ? InvestigationText.NothingToRecall
                    : !_session.State.Tried.Contains(InvestigationRules.TriedKey(Person, approach)) ? ""
                    : Array.IndexOf(Person.Likes, approach) >= 0 ? InvestigationText.Worked : InvestigationText.DidNotWork;
                ApproachButton(approach).Show(InvestigationLoader.ApproachNames[approach], note, block == ApproachBlock.None);
            }
        }
    }
}
