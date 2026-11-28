using System.Collections.Generic;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>Axis-aligned collision rectangle on the XZ plane.</summary>
    public struct Rect2
    {
        public float x0, x1, z0, z1;
        public Rect2(float x0, float x1, float z0, float z1) { this.x0 = x0; this.x1 = x1; this.z0 = z0; this.z1 = z1; }
        public bool Contains(float x, float z) => x > x0 && x < x1 && z > z0 && z < z1;
    }

    /// <summary>
    /// City grid constants, same numbers as index.html:
    /// N x N blocks of B metres separated by RD metre roads.
    /// </summary>
    public static class City
    {
        public const int N = 4;
        public const float B = 46f, RD = 14f, SW = 5f;
        public static readonly float T = N * B + (N + 1) * RD;
        public static readonly float H0 = -T / 2f;

        public static float RoadC(int i) => H0 + RD / 2f + i * (B + RD);
        public static float BlockC(int i) => H0 + RD + B / 2f + i * (B + RD);

        /// <summary>Collision rects. The first N*N entries are the blocks (curb height 0.2 m).</summary>
        public static readonly List<Rect2> Rects = new List<Rect2>();
        public static readonly List<Vector2> Blocks = new List<Vector2>();
        public static readonly HashSet<string> Parks = new HashSet<string> { "1,2", "2,0" };

        public static float GroundY(float x, float z)
        {
            for (int i = 0; i < N * N && i < Rects.Count; i++)
                if (Rects[i].Contains(x, z)) return 0.2f;
            return 0f;
        }
    }
}
