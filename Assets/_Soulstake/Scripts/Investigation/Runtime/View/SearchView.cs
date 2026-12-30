using System;
using System.Collections.Generic;
using System.Linq;
using Soulstake.VisualNovel;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Soulstake.Investigation
{
    /// <summary>
    /// The picture of a place with the things to look at. Picture and click areas share one frame, so they stay
    /// together on every screen shape. Without a picture the names stand on a plain ground.
    /// </summary>
    public sealed class SearchView : MonoBehaviour
    {
        [SerializeField] private InvestigationSettings _settings;
        [SerializeField] private RectTransform _area;
        [SerializeField] private Image _picture;
        [SerializeField] private TMP_Text _title;
        [SerializeField] private InvestigationButton _spotTemplate;
        [SerializeField] private InvestigationButton _screenButton;
        [SerializeField] private InvestigationButton _leaveButton;

        private readonly List<InvestigationButton> _spots = new List<InvestigationButton>();
        private List<InvestigationSpot> _shown = new List<InvestigationSpot>();
        /// <summary>Names of the screens of the place. Null is the main one and comes first.</summary>
        private List<string> _screens = new List<string>();
        private int _screen;
        private InvestigationSession _session;
        private VnResourceCatalog _catalog;
        private InvestigationPlace _place;
        private bool _scenery;

        public event Action<string> SpotClicked;
        public event Action LeaveClicked;

        public Func<bool> InputOpen { get; set; }
        public bool Visible => gameObject.activeSelf;
        /// <summary>IDs of the spots on this screen.</summary>
        public IEnumerable<string> Spots => _shown.Select(s => s.Id);
        /// <summary>Null when hidden.</summary>
        public string Title => _title.gameObject.activeSelf ? _title.text : null;
        public bool HasPicture => _picture.sprite != null;
        public InvestigationButton ScreenButton => _screenButton;
        public InvestigationButton LeaveButton => _leaveButton;
        public InvestigationButton Spot(string id) => _spots[_shown.FindIndex(s => s.Id == id)];

        private bool Open() => InputOpen != null && InputOpen();

        private void Awake()
        {
            _leaveButton.Bind(Open, () => LeaveClicked?.Invoke());
            _screenButton.Bind(Open, NextScreen);
            _leaveButton.Show(InvestigationText.Leave);
        }

        /// <summary>Starts at the main screen of the place the detective stands on.</summary>
        public void Open(InvestigationSession session, VnResourceCatalog catalog) => Open(session, catalog, false);

        /// <summary>Only the picture of the place, behind the scenes of a first visit. Works where there is nothing to look at.</summary>
        public void OpenScenery(InvestigationSession session, VnResourceCatalog catalog) => Open(session, catalog, true);

        private void Open(InvestigationSession session, VnResourceCatalog catalog, bool scenery)
        {
            _scenery = scenery;
            _session = session;
            _catalog = catalog;
            _place = session.Data.FindPlace(session.State.Detective);
            _screens = session.Data.Spots.Where(s => s.PlaceId == _place.Id).Select(s => s.Screen).Distinct().OrderBy(s => s != null).ToList();
            if (_screens.Count == 0) _screens.Add(null);
            _screen = 0;
            Rebuild();
        }

        public void NextScreen()
        {
            _screen = (_screen + 1) % _screens.Count;
            Rebuild();
        }

        public void SetVisible(bool visible)
        {
            if (gameObject.activeSelf != visible) gameObject.SetActive(visible);
            if (visible) Refresh();
        }

        private string NameOf(string screen) =>
            screen ?? (_session.Data.MainScreens.TryGetValue(_place.Id, out var name) ? name : _place.Name);

        private void Rebuild()
        {
            var several = _screens.Count > 1 && !_scenery;
            _leaveButton.gameObject.SetActive(!_scenery);
            _title.text = several ? $"{_place.Name} · {NameOf(_screens[_screen])}" : _place.Name;
            _screenButton.gameObject.SetActive(several);
            if (several) _screenButton.Show(InvestigationText.ScreenButton(NameOf(_screens[(_screen + 1) % _screens.Count])));

            // search_<place>, and search_<place>_2 for the second screen.
            var id = "search_" + _place.Id + (_screen > 0 ? "_" + (_screen + 1) : "");
            _picture.sprite = _catalog != null ? _catalog.Find(VnResourceKind.Background, id)?.Sprite : null;
            _picture.enabled = HasPicture;
            // Without a picture the name is all that tells the place.
            _title.gameObject.SetActive(!_scenery || !HasPicture);

            // Small ones last, so a large one never covers them.
            _shown = _session.Data.Spots.Where(s => !_scenery && s.PlaceId == _place.Id && s.Screen == _screens[_screen]).OrderByDescending(s => s.Width * s.Height).ToList();
            InvestigationButton.Fill(_spots, _spotTemplate, _shown.Count);
            var scale = _area.rect.size / _settings.SearchSize;
            for (var i = 0; i < _shown.Count; i++)
            {
                var spot = _shown[i];
                _spots[i].Bind(Open, () => SpotClicked?.Invoke(spot.Id));
                _spots[i].Rect.anchoredPosition = new Vector2(spot.X, -spot.Y) * scale;
                _spots[i].Rect.sizeDelta = new Vector2(spot.Width, spot.Height) * scale;
            }
            Refresh();
        }

        /// <summary>What has been looked at gets an outline and stays usable.</summary>
        private void Refresh()
        {
            for (var i = 0; i < _shown.Count; i++) _spots[i].Show(_shown[i].Name, null, true, _session.State.Examined.Contains(_shown[i].Id));
        }
    }
}
