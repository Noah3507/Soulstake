using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Soulstake.Investigation
{
    /// <summary>
    /// The window of the final accusation: the motive, the chosen places and the list of proofs. The places themselves
    /// are clicked on the board. What is chosen lives in the session, because it outlasts this window.
    /// </summary>
    public sealed class DeductionView : MonoBehaviour
    {
        [SerializeField] private TMP_Text _title;
        [SerializeField] private TMP_Text _incense;
        [SerializeField] private TMP_Text _motiveTitle;
        [SerializeField] private ScrollRect _scroll;
        [SerializeField] private NotebookCard _motiveTemplate;
        [SerializeField] private TMP_Text _noMotive;
        [SerializeField] private TMP_Text _placeTitle;
        [Tooltip("A click takes the place back.")]
        [SerializeField] private InvestigationButton _placeTemplate;
        [SerializeField] private TMP_Text _proofTitle;
        [SerializeField] private TMP_Text _proofs;
        [SerializeField] private TMP_Text _guide;
        [SerializeField] private InvestigationButton _bet;
        [SerializeField] private InvestigationButton _giveUp;

        [Header("Layout")]
        [SerializeField] private float _cardWidth = 610;
        [SerializeField] private float _cardGap = 14;
        [SerializeField] private float _placesX = 40;
        [SerializeField, Range(0, 1)] private float _ruledOutAlpha = 0.38f;

        private readonly List<NotebookCard> _motives = new List<NotebookCard>();
        private readonly List<InvestigationButton> _places = new List<InvestigationButton>();
        private List<InvestigationMemo> _shown = new List<InvestigationMemo>();
        private InvestigationSession _session;

        public event Action<string> MotiveClicked;
        public event Action<string> PlaceClicked;
        public event Action BetClicked;
        public event Action GiveUpClicked;

        public Func<bool> InputOpen { get; set; }
        public bool Visible => gameObject.activeSelf;
        public string Title => _title.text;
        public string IncenseText => _incense.text;
        public string PlaceTitle => _placeTitle.text;
        public string Proofs => _proofs.text;
        public string Guide => _guide.text;
        public InvestigationButton BetButton => _bet;
        public InvestigationButton GiveUpButton => _giveUp;
        public IReadOnlyList<InvestigationButton> PlaceButtons => _places.FindAll(p => p.gameObject.activeSelf);
        public IReadOnlyList<string> Motives => _shown.ConvertAll(m => m.Id);

        /// <summary>Null when the memo is not offered.</summary>
        public NotebookCard MotiveCard(string memo)
        {
            var index = _shown.FindIndex(m => m.Id == memo);
            return index < 0 ? null : _motives[index];
        }

        private bool Open() => InputOpen != null && InputOpen();

        public void Open(InvestigationSession session)
        {
            _session = session;
            gameObject.SetActive(true);
            _bet.Bind(Open, () => BetClicked?.Invoke());
            _giveUp.Bind(Open, () => GiveUpClicked?.Invoke());
            _shown = session.State.Memos.Select(session.Data.FindMemo).Where(m => m.Kind == MemoKind.Motive).ToList();
            InvestigationButton.Fill(_motives, _motiveTemplate, _shown.Count);
            var y = 8f;
            for (var i = 0; i < _shown.Count; i++)
            {
                var id = _shown[i].Id;
                var card = _motives[i];
                card.Bind(Open, () => MotiveClicked?.Invoke(id));
                card.ShowSolved(false);
                var height = card.Show(InvestigationText.Describe(session.Data, _shown[i]), _shown[i].Text, null, false, _cardWidth);
                card.PutAt(new Vector2(0, -y));
                card.Rect.sizeDelta = new Vector2(_cardWidth, height);
                y += height + _cardGap;
            }
            _scroll.content.sizeDelta = new Vector2(_scroll.content.sizeDelta.x, y);
            _scroll.content.anchoredPosition = Vector2.zero;
            _noMotive.gameObject.SetActive(_shown.Count == 0);
            _noMotive.text = InvestigationText.NoMotive;
            _proofTitle.text = InvestigationText.ProofTitle;
            _giveUp.Show(InvestigationText.GiveUp);
            Refresh();
        }

        public void Close() => gameObject.SetActive(false);

        /// <summary>Shows what is chosen without building the cards again.</summary>
        public void Refresh()
        {
            var data = _session.Data;
            var state = _session.State;
            var chosen = state.Deduction;
            _title.text = InvestigationText.AccuseTitle(data.FindPerson(chosen.Suspect).Name);
            _incense.text = "남은 향 " + InvestigationText.Incense(state.Incense);
            _motiveTitle.text = InvestigationText.MotiveTitle(chosen.Motive.Length > 0);
            for (var i = 0; i < _shown.Count; i++)
            {
                var mark = DeductionRules.MotiveMark(data, state, _shown[i].Id);
                // A locked choice shuts the others as well.
                _motives[i].ShowChoice(mark == ChoiceMark.Chosen || mark == ChoiceMark.Proven, mark == ChoiceMark.RuledOut || mark == ChoiceMark.None && DeductionRules.MotiveLocked(data, state), _ruledOutAlpha);
            }
            _placeTitle.text = InvestigationText.PlaceTitle(chosen.Places.Count, DeductionRules.PlacesNeeded(data));
            InvestigationButton.Fill(_places, _placeTemplate, chosen.Places.Count);
            for (var i = 0; i < chosen.Places.Count; i++)
            {
                var id = chosen.Places[i];
                var mark = DeductionRules.PlaceMark(data, state, id);
                _places[i].Bind(Open, () => PlaceClicked?.Invoke(id));
                _places[i].Show(data.FindPlace(id).Name + (mark == ChoiceMark.Proven ? " · " + InvestigationText.Mark(mark) : ""), null, mark == ChoiceMark.Chosen);
            }
            InvestigationButton.Row(_places.Take(chosen.Places.Count), _placesX, 16, 8);
            _proofs.text = string.Join("\n", DeductionRules.ProofList(data, state).Select(Line));
            _guide.text = _session.CanBet ? InvestigationText.ReadyToBet : InvestigationText.ChooseMore;
            _bet.Show(InvestigationText.Bet, null, _session.CanBet);
        }

        private static string Line(ProofEntry entry) => $"<b>{entry.Person.Name}</b>  " + (
            entry.Accused ? InvestigationText.Accused : entry.RuledOut ? InvestigationText.WrongSuspect
                : entry.Clearing.Count == 0 ? InvestigationText.NothingClears : string.Join(" / ", entry.Clearing.Select(InvestigationText.Clears)));
    }
}
