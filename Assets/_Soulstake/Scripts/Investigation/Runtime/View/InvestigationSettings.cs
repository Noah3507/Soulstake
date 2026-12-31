using System;
using UnityEngine;

namespace Soulstake.Investigation
{
    /// <summary>Tunable rules, times and layout. Never written at runtime.</summary>
    [CreateAssetMenu(menuName = "Soulstake/Investigation/Settings")]
    public sealed class InvestigationSettings : ScriptableObject
    {
        [Serializable]
        public sealed class ThreadLook
        {
            public ThreadState Thread;
            public Color Color = Color.white;
        }

        public InvestigationConfig Rules = new InvestigationConfig();

        [Header("Board, pixels at 1920x1080")]
        public BoardProjection HeadDown = new BoardProjection { CenterX = 888, FarY = 125, NearY = 857, FarHalfWidth = 615, NearHalfWidth = 797, Flatness = 0.8f };
        public BoardProjection HeadUp = new BoardProjection { CenterX = 888, FarY = 730, NearY = 1020, FarHalfWidth = 420, NearHalfWidth = 752, Flatness = 0.4f };
        [Tooltip("While places are chosen for the final accusation. Everything must fit beside the window on the right.")]
        public BoardProjection Choosing = new BoardProjection { CenterX = 590, FarY = 125, NearY = 857, FarHalfWidth = 400, NearHalfWidth = 510, Flatness = 0.8f };
        [Min(1)] public float ChoosingMarkerWidth = 110;
        [Tooltip("The part of the 0..1 coordinates of the place table that the board covers.")]
        public Rect PlaceArea = new Rect(0.08f, 0, 0.9f, 0.97f);
        [Min(1)] public float MarkerWidth = 130;
        [Min(1)] public float PieceHeight = 110;
        [Tooltip("Sideways distance of a piece from the center of its place, so two pieces stand next to each other.")]
        [Min(0)] public float PieceOffset = 40;

        [Header("Demon, center in pixels at 1920x1080")]
        public Vector2 DemonHeadDown = new Vector2(888, -250);
        public Vector2 DemonHeadUp = new Vector2(888, 455);
        [Tooltip("Distance of a resting hand from the middle of the board.")]
        [Min(0)] public float HandDistance = 240;

        [Header("Search")]
        [Tooltip("Size of the pictures the positions of the spots table refer to.")]
        public Vector2 SearchSize = new Vector2(1600, 900);

        [Header("Look")]
        [Tooltip("Provisional: the board behind the dialogue of a first visit.")]
        [Range(0, 1)] public float DimOpacity = 0.65f;
        public ThreadLook[] Threads = Array.Empty<ThreadLook>();
        public Color Road = new Color(0.45f, 0.5f, 0.5f, 0.6f);
        public Color OpenRoad = new Color(0.65f, 0.9f, 0.87f, 1);
        public Color Place = new Color(0.1f, 0.1f, 0.12f, 1);
        public Color OpenPlace = new Color(0.16f, 0.36f, 0.37f, 1);
        public Color CurrentPlace = new Color(0.4f, 0.27f, 0.09f, 1);

        public Color ChosenPlace = new Color(0.72f, 0.42f, 0.1f, 1);
        public Color ProvenPlace = new Color(0.2f, 0.45f, 0.25f, 1);
        [Range(0, 1)] public float RuledOutAlpha = 0.38f;

        public ThreadLook LookFor(ThreadState thread) => Array.Find(Threads, t => t.Thread == thread);
    }
}
