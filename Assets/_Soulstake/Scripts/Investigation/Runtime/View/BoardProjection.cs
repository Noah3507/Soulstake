using System;
using UnityEngine;

namespace Soulstake.Investigation
{
    /// <summary>
    /// Where the board lies on the screen, in pixels of a 1920x1080 frame measured from its top left.
    /// The board narrows toward its far edge like a real table does.
    /// </summary>
    [Serializable]
    public struct BoardProjection
    {
        public float CenterX;
        public float FarY;
        public float NearY;
        public float FarHalfWidth;
        public float NearHalfWidth;
        [Tooltip("Height of a circle lying on the board, compared to its width.")]
        [Range(0, 1)] public float Flatness;

        /// <param name="u">0 left, 1 right.</param>
        /// <param name="v">0 far edge, 1 near edge.</param>
        /// <param name="scale">Size of things at this depth. 1 at the near edge.</param>
        /// <returns>Position from the center of the frame, y up.</returns>
        public Vector2 Project(float u, float v, out float scale)
        {
            var far = FarHalfWidth / NearHalfWidth;
            scale = 1 / (1 + (1 - v) * (1 / far - 1));
            var y = Mathf.Approximately(far, 1) ? Mathf.Lerp(FarY, NearY, v) : Mathf.Lerp(FarY, NearY, (scale - far) / (1 - far));
            return new Vector2(CenterX + (u * 2 - 1) * NearHalfWidth * scale - 960, 540 - y);
        }

        public static BoardProjection Lerp(BoardProjection a, BoardProjection b, float t) => new BoardProjection
        {
            CenterX = Mathf.Lerp(a.CenterX, b.CenterX, t),
            FarY = Mathf.Lerp(a.FarY, b.FarY, t),
            NearY = Mathf.Lerp(a.NearY, b.NearY, t),
            FarHalfWidth = Mathf.Lerp(a.FarHalfWidth, b.FarHalfWidth, t),
            NearHalfWidth = Mathf.Lerp(a.NearHalfWidth, b.NearHalfWidth, t),
            Flatness = Mathf.Lerp(a.Flatness, b.Flatness, t)
        };
    }
}
