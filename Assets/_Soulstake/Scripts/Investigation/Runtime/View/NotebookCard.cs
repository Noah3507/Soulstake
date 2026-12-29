using TMPro;
using UnityEngine;

namespace Soulstake.Investigation
{
    /// <summary>One memo or one person in the notebook. As high as its text needs.</summary>
    public sealed class NotebookCard : MonoBehaviour
    {
        [SerializeField] private TMP_Text _head;
        [SerializeField] private TMP_Text _body;
        [SerializeField] private TMP_Text _foot;
        [SerializeField] private RectTransform _mark;
        [SerializeField] private float _padding = 20;
        [SerializeField] private float _gap = 6;

        public string Head => _head.text;
        public string Body => _body.text;
        public string Foot => _foot.text;
        public bool Marked => _mark.gameObject.activeSelf;
        public RectTransform Rect => (RectTransform)transform;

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
