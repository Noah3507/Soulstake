using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Soulstake.VisualNovel
{
    /// <summary>Draws the current <see cref="VnState"/>. Holds no playback logic.</summary>
    public sealed class VnStageView : MonoBehaviour
    {
        [SerializeField] private RectTransform _screen;
        [SerializeField] private VnPictureLayer _background;
        [SerializeField] private RectTransform _characterRoot;
        [SerializeField] private VnCharacterView _characterTemplate;
        [SerializeField] private VnPictureLayer _cg;
        [SerializeField] private Image _cover;
        [SerializeField] private Image _flash;
        [SerializeField] private VnTextView _text;

        private readonly Dictionary<int, VnCharacterView> _characters = new Dictionary<int, VnCharacterView>();
        private int _run = -1;

        public VnPictureLayer Background => _background;
        public VnPictureLayer Cg => _cg;
        public VnTextView Text => _text;
        public Image Cover => _cover;
        public Image Flash => _flash;
        public RectTransform Screen => _screen;
        public IReadOnlyCollection<VnCharacterView> Characters => _characters.Values;

        public void Render(VnRunner runner, VnResourceCatalog catalog, VnSettings settings, bool reduceMotion)
        {
            var state = runner.State;
            if (_run != runner.RunId)
            {
                // A new run may use another catalog, and restarts character numbering.
                _run = runner.RunId;
                foreach (var view in _characters.Values) Destroy(view.gameObject);
                _characters.Clear();
                _background.Forget();
                _cg.Forget();
            }

            _background.Render(state.Background, catalog);
            _cg.Render(state.Cg, catalog);
            RenderCharacters(state, catalog, settings);
            SetAlpha(_cover, state.Cover.Value);
            SetAlpha(_flash, reduceMotion ? 0 : state.Flash.Value * settings.FlashOpacity);

            var shake = reduceMotion ? Vector2.zero : ShakeOffset(state, settings);
            var amplitude = shake == Vector2.zero ? 0 : state.ShakeStrength * settings.PixelsPerShakeStrength;
            Shake(_screen, state.ShakeTarget == "screen", shake, amplitude);
            Shake((RectTransform)_background.transform, state.ShakeTarget == "bg", shake, amplitude);
            _text.Render(runner, settings);
        }

        private void RenderCharacters(VnState state, VnResourceCatalog catalog, VnSettings settings)
        {
            foreach (var c in state.Characters)
            {
                if (!_characters.TryGetValue(c.InstanceId, out var view))
                {
                    view = Instantiate(_characterTemplate, _characterRoot);
                    view.name = c.Id;
                    view.gameObject.SetActive(true);
                    _characters.Add(c.InstanceId, view);
                }
                view.Render(c, catalog, settings);
            }

            if (_characters.Count == state.Characters.Count) return;
            var gone = new List<int>();
            foreach (var id in _characters.Keys)
                if (!state.Characters.Exists(c => c.InstanceId == id)) gone.Add(id);
            foreach (var id in gone)
            {
                Destroy(_characters[id].gameObject);
                _characters.Remove(id);
            }
        }

        private static Vector2 ShakeOffset(VnState state, VnSettings settings)
        {
            if (state.ShakeTarget == null) return Vector2.zero;
            var p = state.ShakeProgress.Value;
            var swing = Mathf.Sin(p * state.ShakeCount * 2 * Mathf.PI) * (1 - p);
            return new Vector2(swing, swing * 0.4f) * (state.ShakeStrength * settings.PixelsPerShakeStrength);
        }

        private static void Shake(RectTransform target, bool active, Vector2 offset, float amplitude)
        {
            target.anchoredPosition = active ? offset : Vector2.zero;
            // Grow slightly while shaking so no empty edge shows.
            target.localScale = Vector3.one * (active ? 1 + 2 * amplitude / 1080 : 1);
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
