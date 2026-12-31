using System;
using TMPro;
using UnityEngine;

namespace Soulstake.Investigation
{
    /// <summary>
    /// What the demon objects and where the final accusation stands. The memos to answer with lie below it in the
    /// notebook. A wrong choice shows a button to admit it instead.
    /// </summary>
    public sealed class RebuttalView : MonoBehaviour
    {
        [Tooltip("Stands in for the notebook while there is no memo to choose.")]
        [SerializeField] private GameObject _back;
        [SerializeField] private TMP_Text _words;
        [Tooltip("As high as the words beside it.")]
        [SerializeField] private RectTransform _bar;
        [SerializeField] private TMP_Text _title;
        [SerializeField] private TMP_Text _status;
        [SerializeField] private TMP_Text _guide;
        [SerializeField] private InvestigationButton _retreat;
        [SerializeField] private InvestigationButton _concede;
        [SerializeField] private float _statusGap = 30;

        public Func<bool> InputOpen { get; set; }
        public event Action RetreatClicked;
        public event Action ConcedeClicked;

        public bool Visible => gameObject.activeSelf;
        public string Words => _words.text;
        public string Status => _status.text;
        public string Guide => _guide.text;
        public InvestigationButton RetreatButton => _retreat;
        public InvestigationButton ConcedeButton => _concede;

        public void Open(InvestigationSession session, Question question)
        {
            bool Input() => InputOpen != null && InputOpen();
            gameObject.SetActive(true);
            _words.text = question.Rebuttal.Text;
            var width = _words.rectTransform.sizeDelta.x;
            _bar.sizeDelta = new Vector2(_bar.sizeDelta.x, _words.GetPreferredValues(_words.text, width, 0).y);
            _title.text = InvestigationText.Rebuttal;
            _status.text = InvestigationText.Status(session.Data, session.State, question);
            _status.rectTransform.anchoredPosition = new Vector2(_title.rectTransform.anchoredPosition.x + _title.GetPreferredValues(_title.text).x + _statusGap, _status.rectTransform.anchoredPosition.y);
            var normal = question.Rebuttal.Normal;
            _guide.text = normal ? InvestigationText.PresentGuide : InvestigationText.ConcedeGuide;
            _back.SetActive(!normal);
            _retreat.gameObject.SetActive(normal);
            _retreat.Bind(Input, () => RetreatClicked?.Invoke());
            _retreat.Show(InvestigationText.Retreat);
            _concede.gameObject.SetActive(!normal);
            _concede.Bind(Input, () => ConcedeClicked?.Invoke());
            _concede.Show(InvestigationText.Concede);
        }

        public void Close() => gameObject.SetActive(false);
    }
}
