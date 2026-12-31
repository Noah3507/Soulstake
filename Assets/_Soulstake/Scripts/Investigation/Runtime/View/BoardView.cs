using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Soulstake.Investigation
{
    /// <summary>
    /// Draws the investigation. Positions are decided elsewhere; this only moves the pictures there, so stopping
    /// an animation at any time never changes the progress.
    /// </summary>
    public sealed class BoardView : MonoBehaviour
    {
        /// <summary>When the hand reaches the shadow, as part of the time until it puts it down.</summary>
        private const float GrabPart = 0.4f;
        private const float DrumSeconds = 0.6f;
        /// <summary>Top of the screen with the head down, bottom with the head up.</summary>
        private const float HintHeight = 505;

        [SerializeField] private InvestigationSettings _settings;

        [Header("Board")]
        [SerializeField] private RectTransform _table;
        [SerializeField] private BoardSurface _surface;
        [SerializeField] private RectTransform _roads;
        [SerializeField] private Image _roadTemplate;
        [SerializeField] private RectTransform _markers;
        [SerializeField] private PlaceMarker _markerTemplate;
        [SerializeField] private RectTransform _detective;
        [SerializeField] private RectTransform _shadow;
        [SerializeField] private RectTransform _demon;
        [SerializeField] private RectTransform _leftHand;
        [SerializeField] private RectTransform _rightHand;
        [SerializeField] private Image _dim;
        [SerializeField] private Image _incense;
        [SerializeField] private RectTransform _ember;
        [SerializeField] private TMP_Text _incenseText;
        [Tooltip("Placeholder for the distortion while both stand on the same place.")]
        [SerializeField] private GameObject _samePlaceMark;

        [Header("Panels")]
        [SerializeField] private GameObject _hud;
        [SerializeField] private GameObject _actions;
        [SerializeField] private TMP_Text _hint;
        [SerializeField] private GameObject _bubble;
        [SerializeField] private TMP_Text _bubbleText;
        [SerializeField] private GameObject _message;
        [SerializeField] private TMP_Text _messageText;

        [Header("Click areas")]
        [SerializeField] private BoardClickArea _beyondArea;
        [SerializeField] private BoardClickArea _tableArea;
        [SerializeField] private BoardClickArea _boardArea;
        [SerializeField] private BoardClickArea _demonArea;

        private readonly Dictionary<string, PlaceMarker> _places = new Dictionary<string, PlaceMarker>();
        private readonly List<(Image image, InvestigationPlace a, InvestigationPlace b)> _lines = new List<(Image, InvestigationPlace, InvestigationPlace)>();
        private InvestigationSession _session;
        private float _incenseLength;
        private float _incenseTop;
        /// <summary>The incense on screen, which follows the state only while the player can watch it.</summary>
        private float _shownIncense, _incenseFrom;
        private int _incenseTo;
        private float _burned;

        private InvestigationPlace _detectiveFrom, _detectiveTo;
        private float _walked;
        private InvestigationPlace _shadowFrom, _shadowTo;
        private float _carried;
        private float _drummed = DrumSeconds;

        /// <summary>Asked before a press and again before a click counts.</summary>
        public Func<bool> InputOpen { get; set; }
        /// <summary>The same for the places, which are also chosen in the final accusation.</summary>
        public Func<bool> PlacesOpen { get; set; }
        /// <summary>Applied to every text, also those created later.</summary>
        public Action<TMP_Text> UseFont { get; set; }

        public event Action<string> PlaceClicked;
        public event Action<string> MemosClicked;
        public event Action BoardClicked;
        public event Action BeyondClicked;
        public event Action DemonClicked;

        public IReadOnlyDictionary<string, PlaceMarker> Places => _places;
        public RectTransform Detective => _detective;
        public RectTransform Shadow => _shadow;
        public RectTransform Demon => _demon;
        public RectTransform RightHand => _rightHand;
        public RectTransform LeftHand => _leftHand;
        public Image Dim => _dim;
        public bool HudVisible => _hud.activeSelf;
        /// <summary>How to look up or down.</summary>
        public bool HintVisible => _hint.gameObject.activeInHierarchy;
        public bool ActionsVisible => _hud.activeSelf && _actions.activeSelf;
        public bool SamePlaceMarkVisible => _samePlaceMark.activeSelf;
        /// <summary>Null when no line is shown.</summary>
        public string Bubble => _bubble.activeSelf ? _bubbleText.text : null;

        /// <summary>Null when hidden.</summary>
        public string Message => _message.activeInHierarchy ? _messageText.text : null;

        /// <summary>The place each piece is drawn at, or walking to.</summary>
        public string DetectiveAt => _detectiveTo?.Id;
        public string ShadowAt => _shadowTo?.Id;
        public bool DetectiveWalking => _walked < _settings.Rules.WalkSeconds;
        /// <summary>In half segments.</summary>
        public float ShownIncense => _shownIncense;
        public string IncenseText => _incenseText.text;
        public bool HandMoving => _carried < _settings.Rules.HandSeconds;

        private void Awake()
        {
            bool Open() => InputOpen != null && InputOpen();
            _beyondArea.Bind(Open, () => BeyondClicked?.Invoke());
            _tableArea.Bind(Open, () => BeyondClicked?.Invoke());
            _boardArea.Bind(Open, () => BoardClicked?.Invoke());
            _demonArea.Bind(Open, () => DemonClicked?.Invoke());
            _incenseLength = _incense.rectTransform.sizeDelta.y;
            _incenseTop = _incense.rectTransform.anchoredPosition.y;
        }

        /// <summary>Rebuilds the board for a session and puts everything in place without animation.</summary>
        public void Open(InvestigationSession session)
        {
            _session = session;
            foreach (var marker in _places.Values) Destroy(marker.gameObject);
            foreach (var line in _lines) Destroy(line.image.gameObject);
            _places.Clear();
            _lines.Clear();

            foreach (var place in session.Data.Places)
            {
                foreach (var id in place.Neighbours)
                {
                    if (string.CompareOrdinal(place.Id, id) > 0) continue;
                    var line = Instantiate(_roadTemplate, _roads);
                    line.gameObject.SetActive(true);
                    _lines.Add((line, place, session.Data.FindPlace(id)));
                }
            }
            // Near places are drawn over far ones.
            foreach (var place in session.Data.Places.OrderBy(p => p.Y))
            {
                var marker = Instantiate(_markerTemplate, _markers);
                marker.gameObject.SetActive(true);
                var id = place.Id;
                marker.Bind(place, PeopleAt(id), _settings, () => PlacesOpen != null && PlacesOpen(), () => PlaceClicked?.Invoke(id), () => MemosClicked?.Invoke(id));
                _places.Add(id, marker);
            }
            ApplyFont();
            Settle();
            HideBubble();
        }

        public void ApplyFont()
        {
            if (UseFont == null) return;
            foreach (var text in GetComponentsInChildren<TMP_Text>(true)) UseFont(text);
        }

        /// <summary>Drops every animation and shows the positions of the session.</summary>
        public void Settle()
        {
            _detectiveFrom = _detectiveTo = _session.Data.FindPlace(_session.State.Detective);
            _shadowFrom = _shadowTo = _session.Data.FindPlace(_session.State.Shadow);
            _walked = _settings.Rules.WalkSeconds;
            _carried = _settings.Rules.HandSeconds;
            _drummed = DrumSeconds;
            _shownIncense = _incenseFrom = _incenseTo = _session.State.Incense;
            _burned = _settings.Rules.IncenseSeconds;
        }

        /// <summary>Puts the shadow down where the running hand is taking it.</summary>
        public void SettleHand() => _carried = _settings.Rules.HandSeconds;

        public void WalkDetective(MoveResult move)
        {
            _detectiveFrom = _session.Data.FindPlace(move.From);
            _detectiveTo = _session.Data.FindPlace(move.To);
            _walked = 0;
        }

        /// <summary>The hand carries the shadow. Nothing to see when it stays where it is.</summary>
        public void CarryShadow(MoveResult move)
        {
            if (move.ShadowFrom == move.ShadowTo) return;
            _shadowFrom = _session.Data.FindPlace(move.ShadowFrom);
            _shadowTo = _session.Data.FindPlace(move.ShadowTo);
            _carried = 0;
        }

        public void ShowBubble(string text)
        {
            _bubble.SetActive(true);
            _bubbleText.text = text;
            _drummed = 0;
        }

        public void ShowMessage(string text)
        {
            _message.SetActive(!string.IsNullOrEmpty(text));
            if (_message.activeSelf) SetText(_messageText, text);
        }

        public void HideBubble() => _bubble.SetActive(false);

        /// <param name="look">0 head down, 1 head up.</param>
        /// <param name="dim">0..1, how much of the darkening for a dialogue applies.</param>
        /// <param name="moveAllowed">Neighbouring places are offered.</param>
        /// <param name="choosing">0 the board to walk on, 1 the one to choose places on.</param>
        /// <param name="incenseMoves">Nothing covers the incense, so it may burn down or grow back.</param>
        public void Render(float dt, float look, float dim, float choosing, bool hud, bool moveAllowed, bool turnAllowed, bool incenseMoves)
        {
            if (_session == null) return;
            var rules = _settings.Rules;
            _walked = Mathf.Min(_walked + dt, rules.WalkSeconds);
            _carried = Mathf.Min(_carried + dt, rules.HandSeconds);
            _drummed = Mathf.Min(_drummed + dt, DrumSeconds);

            var ease = Mathf.SmoothStep(0, 1, look);
            var board = BoardProjection.Lerp(_settings.HeadDown, _settings.HeadUp, ease);
            var side = Mathf.SmoothStep(0, 1, choosing);
            board = BoardProjection.Lerp(board, _settings.Choosing, side);
            _surface.Show(board);
            _table.anchoredPosition = new Vector2(0, 540 - board.FarY);
            var demon = Vector2.Lerp(_settings.DemonHeadDown, _settings.DemonHeadUp, ease);
            _demon.anchoredPosition = new Vector2(demon.x - 960, 540 - demon.y);

            RenderPlaces(board, ease, side, moveAllowed);
            RenderPieces(board);
            // Nothing walks while places are chosen, and the pieces would cover them.
            foreach (var piece in new[] { _detective, _shadow, _leftHand, _rightHand }) piece.gameObject.SetActive(choosing <= 0);
            SetAlpha(_dim, dim * _settings.DimOpacity);
            if (incenseMoves) MoveIncense(dt);
            RenderPanels(look, hud, turnAllowed);
        }

        private void RenderPlaces(BoardProjection board, float look, float side, bool moveAllowed)
        {
            var state = _session.State;
            var here = _session.Data.FindPlace(state.Detective);
            foreach (var marker in _places.Values)
            {
                var id = marker.Place.Id;
                var memos = 0;
                foreach (var memo in state.Memos)
                    if (_session.Data.FindMemo(memo).PlaceId == id) memos++;
                var choosing = side > 0;
                marker.Show(!choosing && id == state.Detective, moveAllowed && Array.IndexOf(here.Neighbours, id) >= 0, choosing ? 0 : memos, _settings);
                marker.ShowMark(choosing ? DeductionRules.PlaceMark(_session.Data, state, id) : (ChoiceMark?)null, _settings);
                var position = Position(board, marker.Place, out var scale);
                marker.Place3D(position, Mathf.Lerp(_settings.MarkerWidth, _settings.ChoosingMarkerWidth, side) * scale, board.Flatness, look);
            }
            foreach (var (image, a, b) in _lines)
            {
                var from = Position(board, a, out _);
                var to = Position(board, b, out _);
                var line = image.rectTransform;
                line.anchoredPosition = (from + to) / 2;
                line.sizeDelta = new Vector2(Vector2.Distance(from, to), line.sizeDelta.y);
                line.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(to.y - from.y, to.x - from.x) * Mathf.Rad2Deg);
                image.color = moveAllowed && (a == here || b == here) ? _settings.OpenRoad : _settings.Road;
            }
        }

        private void RenderPieces(BoardProjection board)
        {
            var rules = _settings.Rules;
            var walk = Mathf.SmoothStep(0, 1, _walked / rules.WalkSeconds);
            var at = Travel(board, _detectiveFrom, _detectiveTo, walk, -1, out var scale);
            _detective.anchoredPosition = at + new Vector2(0, Mathf.Sin(walk * Mathf.PI) * 24 * scale);
            Resize(_detective, scale);

            // The hand reaches for the shadow, carries it, puts it down on time and goes back.
            var grab = rules.ShadowPlacedSeconds * GrabPart;
            var carry = _carried >= rules.ShadowPlacedSeconds ? 1 : Mathf.SmoothStep(0, 1, Mathf.InverseLerp(grab, rules.ShadowPlacedSeconds, _carried));
            var shadow = Travel(board, _shadowFrom, _shadowTo, carry, 1, out scale);
            shadow.y += Mathf.Sin(carry * Mathf.PI) * 36 * scale;
            _shadow.anchoredPosition = shadow;
            Resize(_shadow, scale);

            var middle = board.Project(0.5f, 0, out _);
            var useLeft = Position(board, _shadowFrom, out _).x < middle.x;
            for (var side = -1; side <= 1; side += 2)
            {
                var hand = side < 0 ? _leftHand : _rightHand;
                var rest = middle + new Vector2(side * _settings.HandDistance, 0);
                var tap = Mathf.Abs(Mathf.Sin(_drummed / DrumSeconds * Mathf.PI * 3)) * 10;
                if (HandMoving && side < 0 == useLeft)
                {
                    var reach = _carried < grab
                        ? Mathf.SmoothStep(0, 1, _carried / grab)
                        : 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(rules.ShadowPlacedSeconds, rules.HandSeconds, _carried));
                    rest = Vector2.Lerp(rest, shadow + new Vector2(0, _settings.PieceHeight * scale), reach);
                }
                hand.anchoredPosition = rest + new Vector2(0, tap);
            }
        }

        /// <summary>Goes on from the length it has when the state changes again on the way.</summary>
        private void MoveIncense(float dt)
        {
            var incense = _session.State.Incense;
            if (incense != _incenseTo)
            {
                _incenseFrom = _shownIncense;
                _incenseTo = incense;
                _burned = 0;
            }
            _burned = Mathf.Min(_burned + dt, _settings.Rules.IncenseSeconds);
            _shownIncense = Mathf.Lerp(_incenseFrom, _incenseTo, _burned / _settings.Rules.IncenseSeconds);
        }

        private void RenderPanels(float look, bool hud, bool turnAllowed)
        {
            _samePlaceMark.SetActive(_detective.gameObject.activeSelf && _detectiveTo == _shadowTo && !DetectiveWalking && _carried >= _settings.Rules.ShadowPlacedSeconds);
            var part = _session.Data.MaxIncense > 0 ? _shownIncense / _session.Data.MaxIncense : 0;
            // Burns from the top, so the bottom stays.
            _incense.rectTransform.sizeDelta = new Vector2(_incense.rectTransform.sizeDelta.x, _incenseLength * part);
            _incense.rectTransform.anchoredPosition = new Vector2(_incense.rectTransform.anchoredPosition.x, _incenseTop - _incenseLength * (1 - part));
            _ember.anchoredPosition = _incense.rectTransform.anchoredPosition;
            SetText(_incenseText, "남은 향\n" + InvestigationText.Incense(_incenseTo));

            _hud.SetActive(hud);
            _actions.SetActive(look <= 0);
            SetText(_hint, look <= 0 ? "고개 들기  Space" : look >= 1 ? "판으로 고개 숙이기  Space" : "");
            _hint.gameObject.SetActive(turnAllowed);
            _hint.rectTransform.anchoredPosition = new Vector2(0, look < 1 ? HintHeight : -HintHeight);
        }

        private string PeopleAt(string place) =>
            string.Join(" · ", _session.Data.People.Where(p => p.PlaceId == place).Select(p => p.Name));

        private Vector2 Position(BoardProjection board, InvestigationPlace place, out float scale)
        {
            var area = _settings.PlaceArea;
            return board.Project((place.X - area.x) / area.width, (place.Y - area.y) / area.height, out scale);
        }

        private Vector2 Travel(BoardProjection board, InvestigationPlace from, InvestigationPlace to, float t, int side, out float scale)
        {
            var a = Position(board, from, out var scaleA);
            var b = Position(board, to, out var scaleB);
            scale = Mathf.Lerp(scaleA, scaleB, t);
            return Vector2.Lerp(a, b, t) + new Vector2(side * _settings.PieceOffset * scale, 0);
        }

        private void Resize(RectTransform piece, float scale) =>
            piece.localScale = Vector3.one * (_settings.PieceHeight * scale / piece.sizeDelta.y);

        private static void SetText(TMP_Text target, string text)
        {
            if (target.text != text) target.text = text;
        }

        private static void SetAlpha(Image image, float alpha)
        {
            image.enabled = alpha > 0;
            var c = image.color;
            c.a = alpha;
            image.color = c;
        }
    }
}
