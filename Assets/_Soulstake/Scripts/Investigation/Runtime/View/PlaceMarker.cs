using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Soulstake.Investigation
{
    /// <summary>One place on the board: disc, thread mark, names and the number of owned memos.</summary>
    public sealed class PlaceMarker : MonoBehaviour
    {
        [SerializeField] private Image _disc;
        [SerializeField] private Image _thread;
        [SerializeField] private GameObject _glow;
        [SerializeField] private CanvasGroup _labels;
        [SerializeField] private TMP_Text _name;
        [SerializeField] private TMP_Text _people;
        [SerializeField] private BoardClickArea _area;
        [SerializeField] private RectTransform _badge;
        [SerializeField] private TMP_Text _count;
        [SerializeField] private BoardClickArea _badgeArea;

        public InvestigationPlace Place { get; private set; }
        /// <summary>The detective can walk here now.</summary>
        public bool Open => _glow.activeSelf;
        public int MemoCount { get; private set; }
        public RectTransform Disc => (RectTransform)_disc.transform;
        public RectTransform Badge => _badge;

        public void Bind(InvestigationPlace place, string people, InvestigationSettings settings, Func<bool> inputOpen, Action clicked, Action memosClicked)
        {
            Place = place;
            name = place.Id;
            _name.text = place.Name;
            _people.text = people;
            var look = settings.LookFor(place.Thread);
            _thread.gameObject.SetActive(look != null);
            if (look != null) _thread.color = look.Color;
            _area.Bind(inputOpen, clicked);
            _badgeArea.Bind(inputOpen, memosClicked);
        }

        public void Show(bool current, bool open, int memos, InvestigationSettings settings)
        {
            _disc.color = current ? settings.CurrentPlace : open ? settings.OpenPlace : settings.Place;
            _glow.SetActive(open);
            MemoCount = memos;
            _badge.gameObject.SetActive(memos > 0);
            _count.text = memos.ToString();
        }

        /// <param name="look">0 head down, 1 head up. Names would be unreadable on the flat board.</param>
        public void Place3D(Vector2 position, float width, float flatness, float look)
        {
            ((RectTransform)transform).anchoredPosition = position;
            var disc = Disc;
            disc.sizeDelta = new Vector2(width, width);
            disc.localScale = new Vector3(1, flatness, 1);
            _badge.anchoredPosition = new Vector2(width * 0.5f + 26, 0);
            var labels = (RectTransform)_labels.transform;
            labels.anchoredPosition = new Vector2(0, -width * 0.5f * flatness - 6);
            _labels.alpha = 1 - look;
        }
    }
}
