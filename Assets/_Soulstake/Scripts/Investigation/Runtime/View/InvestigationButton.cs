using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Soulstake.Investigation
{
    /// <summary>A button of the investigation. A blocked one stays visible and ignores clicks.</summary>
    public sealed class InvestigationButton : MonoBehaviour
    {
        [SerializeField] private Image _back;
        [SerializeField] private TMP_Text _label;
        [Tooltip("Why it is blocked, or a result. Optional.")]
        [SerializeField] private TMP_Text _note;
        [Tooltip("Shown while it is selected. Optional.")]
        [SerializeField] private GameObject _selection;
        [SerializeField] private BoardClickArea _area;
        [SerializeField, Range(0, 1)] private float _blockedAlpha = 0.45f;

        private float _alpha = -1;

        public bool Usable { get; private set; }
        public bool Selected { get; private set; }
        public string Label => _label.text;
        /// <summary>Empty when there is nothing to say.</summary>
        public string Note => _note != null ? _note.text : "";
        public RectTransform Rect => (RectTransform)transform;
        public float LabelWidth => _label.GetPreferredValues(_label.text).x;

        public void Bind(Func<bool> open, Action clicked) => _area.Bind(() => Usable && open != null && open(), clicked);

        public void Show(string label, string note = null, bool usable = true, bool selected = false)
        {
            Usable = usable;
            Selected = selected;
            if (_label.text != label) _label.text = label;
            if (_note != null && _note.text != (note ?? "")) _note.text = note ?? "";
            if (_selection != null) _selection.SetActive(selected);
            if (_alpha < 0) _alpha = _back.color.a;
            var color = _back.color;
            color.a = usable ? _alpha : _alpha * _blockedAlpha;
            _back.color = color;
            _label.alpha = usable ? 1 : _blockedAlpha;
        }

        /// <summary>Copies of a template that are kept and used again. Those above the count are hidden.</summary>
        public static void Fill<T>(List<T> items, T template, int count) where T : Component
        {
            while (items.Count < count) items.Add(Instantiate(template, template.transform.parent));
            for (var i = 0; i < items.Count; i++) items[i].gameObject.SetActive(i < count);
        }

        /// <summary>Puts buttons next to each other, each as wide as its label.</summary>
        public static float Row(IEnumerable<InvestigationButton> buttons, float x, float padding, float gap)
        {
            foreach (var button in buttons)
            {
                if (!button.gameObject.activeSelf) continue;
                button.Rect.anchoredPosition = new Vector2(x, button.Rect.anchoredPosition.y);
                button.Rect.sizeDelta = new Vector2(button.LabelWidth + padding * 2, button.Rect.sizeDelta.y);
                x += button.Rect.sizeDelta.x + gap;
            }
            return x;
        }
    }
}
