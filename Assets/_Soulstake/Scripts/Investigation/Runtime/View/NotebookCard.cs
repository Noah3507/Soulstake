using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Soulstake.Investigation
{
    /// <summary>One memo or one person in the notebook. As high as its text needs.</summary>
    public sealed class NotebookCard : MonoBehaviour
    {
        [SerializeField] private TMP_Text _head;
        [SerializeField] private TMP_Text _body;
        [SerializeField] private TMP_Text _foot;
        [SerializeField] private RectTransform _mark;
        [Header("Memos only")]
        [SerializeField] private Image _back;
        [SerializeField] private BoardClickArea _area;
        [SerializeField] private CanvasGroup _group;
        [Tooltip("On a claim that has been contradicted.")]
        [SerializeField] private GameObject _stamp;
        [SerializeField] private Color _selectedColor = new Color32(0xFF, 0xD4, 0x8A, 0xFF);
        [SerializeField] private float _selectedLift = 8;
        [SerializeField, Range(0, 1)] private float _dimmedAlpha = 0.4f;

        [Header("Layout")]
        [SerializeField] private float _padding = 20;
        [SerializeField] private float _gap = 6;

        public string Head => _head.text;
        public string Body => _body.text;
        public string Foot => _foot.text;
        public bool Marked => _mark.gameObject.activeSelf;
        /// <summary>Struck through and stamped.</summary>
        public bool Solved => _stamp != null && _stamp.activeSelf;
        public bool Selected { get; private set; }
        public bool Dimmed { get; private set; }
        public float Alpha => _group.alpha;
        public BoardClickArea Area => _area;
        public RectTransform Rect => (RectTransform)transform;

        private Color? _plainColor;
        private Vector2 _position;

        public void Bind(Func<bool> open, Action clicked) => _area.Bind(open, clicked);

        public void ShowSolved(bool solved)
        {
            _body.fontStyle = solved ? FontStyles.Strikethrough : FontStyles.Normal;
            _stamp.SetActive(solved);
        }

        /// <summary>Only the look, so choosing a memo never moves the others.</summary>
        public void ShowChoice(bool selected, bool dimmed, float? dimmedAlpha = null)
        {
            Selected = selected;
            Dimmed = dimmed;
            _plainColor ??= _back.color;
            _back.color = selected ? _selectedColor : _plainColor.Value;
            _group.alpha = dimmed ? dimmedAlpha ?? _dimmedAlpha : 1;
            Rect.anchoredPosition = _position + new Vector2(0, selected ? _selectedLift : 0);
        }

        public void PutAt(Vector2 position) => Rect.anchoredPosition = _position = position;

        /// <summary>Fills the card and returns the height it needs at this width.</summary>
        public float Show(string head, string body, string foot, bool marked, float width)
        {
            var inner = width - _padding * 2;
            var y = _padding;
            _head.text = head;
            _mark.gameObject.SetActive(marked);
            // The mark stands right behind the head, which keeps enough room for it.
            var mark = marked ? _mark.sizeDelta.x + 8 : 0;
            y = Place(_head, inner - mark, y);
            if (marked) _mark.anchoredPosition = new Vector2(_padding + Mathf.Min(_head.GetPreferredValues(head, inner - mark, 0).x, inner - mark) + 8, -_padding + 2);
            _body.text = body;
            y = Place(_body, inner, y + _gap);
            _foot.text = foot ?? "";
            _foot.gameObject.SetActive(!string.IsNullOrEmpty(foot));
            if (_foot.gameObject.activeSelf) y = Place(_foot, inner, y + _gap);
            return y + _padding;
        }

        private float Place(TMP_Text text, float width, float y)
        {
            var height = Mathf.Ceil(text.GetPreferredValues(text.text, width, 0).y);
            text.rectTransform.anchoredPosition = new Vector2(_padding, -y);
            text.rectTransform.sizeDelta = new Vector2(width, height);
            return y + height;
        }
    }
}
