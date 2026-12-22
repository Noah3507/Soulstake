using UnityEngine;
using UnityEngine.UI;

namespace Soulstake.VisualNovel
{
    /// <summary>Draws a <see cref="VnPictureState"/> with the cut, fade, wipe, noise and shutter transitions.</summary>
    public sealed class VnPictureLayer : MonoBehaviour
    {
        [SerializeField] private VnResourceKind _kind;
        [SerializeField] private VnPictureView _back;
        [SerializeField] private VnPictureView _front;
        [Header("Only needed for CG transitions")]
        [SerializeField] private RawImage _noise;
        [SerializeField] private RectTransform _shutterTop;
        [SerializeField] private RectTransform _shutterBottom;

        private Texture2D _noiseTexture;

        public VnPictureView Back => _back;
        public VnPictureView Front => _front;

        public void Forget()
        {
            _back.Forget();
            _front.Forget();
        }

        public void Render(VnPictureState state, VnResourceCatalog catalog)
        {
            var p = state.Progress.Value;
            var id = state.Id;
            var old = state.PreviousId;
            var noise = 0f;
            var shutter = 0f;

            if (!state.InTransition)
            {
                _back.Show(_kind, null, catalog, 0, 0, 1);
                _front.Show(_kind, id, catalog, 1, 0, 1);
            }
            else if (state.Transition == VnTransition.Wipe)
            {
                _back.Show(_kind, old, catalog, 1, p, 1);
                _front.Show(_kind, id, catalog, 1, 0, p);
            }
            else if (state.Transition == VnTransition.Fade)
            {
                // The old picture stays opaque underneath, so a crossfade never dips to black.
                _back.Show(_kind, old, catalog, id == null ? 1 - p : 1, 0, 1);
                _front.Show(_kind, id, catalog, p, 0, 1);
            }
            else
            {
                // Noise and shutter hide the swap at the halfway point.
                var peak = 1 - Mathf.Abs(2 * p - 1);
                if (state.Transition == VnTransition.Noise) noise = peak;
                else shutter = peak;
                _back.Show(_kind, p < 0.5f ? old : null, catalog, 1, 0, 1);
                _front.Show(_kind, p < 0.5f ? null : id, catalog, 1, 0, 1);
            }

            if (_noise != null) RenderNoise(noise);
            if (_shutterTop != null)
            {
                _shutterTop.gameObject.SetActive(shutter > 0);
                _shutterBottom.gameObject.SetActive(shutter > 0);
                _shutterTop.anchorMin = new Vector2(0, 1 - shutter / 2);
                _shutterBottom.anchorMax = new Vector2(1, shutter / 2);
            }
        }

        private void RenderNoise(float alpha)
        {
            _noise.gameObject.SetActive(alpha > 0);
            if (alpha <= 0) return;
            if (_noiseTexture == null)
            {
                const int size = 128;
                _noiseTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave
                };
                var pixels = new Color32[size * size];
                for (var i = 0; i < pixels.Length; i++)
                {
                    var v = (byte)Random.Range(0, 256);
                    pixels[i] = new Color32(v, v, v, 255);
                }
                _noiseTexture.SetPixels32(pixels);
                _noiseTexture.Apply();
                _noise.texture = _noiseTexture;
            }
            _noise.color = new Color(1, 1, 1, alpha);
            _noise.uvRect = new Rect(Random.value, Random.value, 3.75f, 2.1f);
        }

        private void OnDestroy()
        {
            if (_noiseTexture != null) Destroy(_noiseTexture);
        }
    }
}
