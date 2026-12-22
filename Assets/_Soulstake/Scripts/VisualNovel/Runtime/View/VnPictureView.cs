using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Soulstake.VisualNovel
{
    /// <summary>One full-screen picture that can be faded, wiped or replaced by a labelled placeholder.</summary>
    public sealed class VnPictureView : MonoBehaviour
    {
        [SerializeField] private CanvasGroup _group;
        [SerializeField] private RectMask2D _mask;
        [SerializeField] private Image _image;
        [SerializeField] private AspectRatioFitter _fitter;
        [SerializeField] private TMP_Text _label;

        private string _shown;

        public Sprite Sprite => _image.sprite;
        public bool IsShown => gameObject.activeSelf;

        public void Forget() => _shown = null;

        public void Show(VnResourceKind kind, string id, VnResourceCatalog catalog, float alpha, float wipeFrom, float wipeTo)
        {
            gameObject.SetActive(id != null && alpha > 0);
            if (id == null) return;
            if (_shown != id)
            {
                _shown = id;
                var entry = catalog != null ? catalog.Find(kind, id) : null;
                var sprite = entry?.Sprite;
                _image.sprite = sprite;
                _image.color = sprite != null ? Color.white : PlaceholderColor(id);
                _fitter.aspectRatio = sprite != null ? sprite.rect.width / sprite.rect.height : 16f / 9f;
                _label.gameObject.SetActive(sprite == null);
                _label.text = $"TODO_{id}";
            }
            _group.alpha = alpha;
            var width = ((RectTransform)transform).rect.width;
            _mask.padding = new Vector4(wipeFrom * width, 0, (1 - wipeTo) * width, 0);
        }

        /// <summary>Stable, muted color per ID so placeholders can be told apart.</summary>
        public static Color PlaceholderColor(string id)
        {
            unchecked
            {
                var hash = 17u;
                foreach (var c in id) hash = hash * 31 + c;
                return Color.HSVToRGB(hash % 360 / 360f, 0.35f, 0.45f);
            }
        }
    }
}
