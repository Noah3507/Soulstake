using UnityEngine;
using UnityEngine.UI;

namespace Soulstake.Investigation
{
    /// <summary>The lying board. Its picture is replaceable and follows the perspective.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class BoardSurface : MaskableGraphic, ICanvasRaycastFilter
    {
        private const int Rows = 24;

        [SerializeField] private Texture _picture;

        private BoardProjection _projection;

        public override Texture mainTexture => _picture != null ? _picture : s_WhiteTexture;

        public void Show(BoardProjection projection)
        {
            if (_projection.Equals(projection)) return;
            _projection = projection;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (_projection.NearHalfWidth <= 0) return;
            for (var i = 0; i <= Rows; i++)
            {
                var v = (float)i / Rows;
                vh.AddVert(_projection.Project(0, v, out _), color, new Vector4(0, 1 - v));
                vh.AddVert(_projection.Project(1, v, out _), color, new Vector4(1, 1 - v));
                if (i == 0) continue;
                var k = i * 2;
                vh.AddTriangle(k - 2, k - 1, k + 1);
                vh.AddTriangle(k - 2, k + 1, k);
            }
        }

        public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, screenPoint, eventCamera, out var p)) return false;
            var far = _projection.Project(0, 0, out _);
            var near = _projection.Project(0, 1, out _);
            var depth = Mathf.InverseLerp(far.y, near.y, p.y);
            if (p.y > far.y || p.y < near.y) return false;
            var center = _projection.CenterX - 960;
            return Mathf.Abs(p.x - center) <= Mathf.Lerp(center - far.x, center - near.x, depth);
        }
    }
}
