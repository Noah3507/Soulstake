using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Soulstake.VisualNovel
{
    public sealed class VnCharacterView : MonoBehaviour
    {
        [SerializeField] private CanvasGroup _group;
        [SerializeField] private Image _image;
        [SerializeField] private TMP_Text _label;

        private string _shown;
        private Color _tint = Color.white;

        public Sprite Sprite => _image.sprite;
        public float Alpha => _group.alpha;

        public void Forget() => _shown = null;

        public void Render(VnCharacterState state, VnResourceCatalog catalog, VnSettings settings)
        {
            var key = state.Id + "/" + state.Expression;
            var placement = catalog != null ? catalog.FindPlacement(state.Id) : null;
            if (_shown != key)
            {
                _shown = key;
                var sprite = catalog != null ? catalog.Find(VnResourceKind.Character, state.Id, state.Expression)?.Sprite : null;
                _tint = sprite != null ? Color.white : VnPictureView.PlaceholderColor(state.Id);
                _image.sprite = sprite != null ? sprite : settings.Silhouette;
                _label.gameObject.SetActive(sprite == null);
                _label.text = $"TODO_{state.Id}\n{state.Expression}";
            }

            var height = settings.CharacterHeight * (placement?.Scale ?? 1);
            var rect = _image.sprite != null ? _image.sprite.rect : new Rect(0, 0, 1, 2);
            _image.rectTransform.sizeDelta = new Vector2(height * rect.width / rect.height, height);
            var mirrored = state.Flipped != (placement?.MirrorSource ?? false);
            _image.rectTransform.localScale = new Vector3(mirrored ? -1 : 1, 1, 1);

            var offset = placement?.Offset ?? Vector2.zero;
            ((RectTransform)transform).anchoredPosition = new Vector2(state.X.Value * settings.SlotDistance, 0) + offset;
            _group.alpha = state.Alpha.Value;
            var b = state.Brightness.Value;
            _image.color = new Color(_tint.r * b, _tint.g * b, _tint.b * b, 1);
        }
    }
}
