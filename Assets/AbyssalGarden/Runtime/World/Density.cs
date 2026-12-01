// Terrain density: > 0 inside rock. The garden part is a port of the original WGSL compute shader; the Blue Hole,
// its ledges, the abyssal cavern and the hadal trench are new.
using System;

namespace AbyssalGarden
{
    public static class Density
    {
        public static float Eval(float px, float py, float pz)
        {
            if (py < Layout.DeepY) return Pit(px, py, pz);
            // Under "Beach_Environment" the garden blends into the tropical bay's seabed (the Blue Hole itself is carved by Pit).
            float w = Layout.NearBeach(px, pz) ? Layout.BeachBlendAt(px, pz) : 0;
            float d = w >= 1 ? Layout.BeachGround(px, pz) - py : Garden(px, py, pz);
            if (w > 0 && w < 1) d = M.Mix(d, Layout.BeachGround(px, pz) - py, w);
            d = Math.Min(d, Pit(px, py, pz));
            return Math.Min(d, 3 - py);
        }

        /// <summary>Bounding radius used for the ring wall: the garden bowl, a corridor to the east and the shelf
        /// around the Blue Hole, joined smoothly.</summary>
        public static float WorldRadius(float x, float z)
        {
            float rg = M.Hypot(x, z);
            float rp = M.Hypot(x - Layout.PitX, z - Layout.PitZ) + 22;
            float rc = M.Seg2(x, z, 130, 0, 232, 0) + 126;
            return M.SMin(M.SMin(rg, rp, 30), rc, 30);
        }

        static float Garden(float px, float py, float pz)
        {
            float wx = Noise.GFbm(px * .04f + 11, py * .04f + 11, pz * .04f + 11, 3) - .5f;
            float wy = Noise.GFbm(px * .04f + 47, py * .04f + 47, pz * .04f + 47, 3) - .5f;
            float wz = Noise.GFbm(px * .04f + 83, py * .04f + 83, pz * .04f + 83, 3) - .5f;
            float qx = px + wx * 15, qz = pz + wz * 15;
            float g0 = -45.5f + 7 * (Noise.GFbm(qx * .011f, qz * .011f, 3, 4) - .5f) + 1.6f * (Noise.GFbm(qx * .07f, qz * .07f, 9, 3) - .5f);
            float tn = 3 * (Noise.GFbm(qx * .09f, qz * .09f, 2, 3) - .5f);
            float dm = -1e3f, de = 1e3f;
            var Ms = Layout.Mesas;
            for (int i = 0; i < Ms.Length; i += 8)
            {
                float top = Ms[i + 5];
                float yr = M.Clamp((py - g0) / (top - g0), 0, 1.3f);
                float e = M.Seg2(qx, qz, Ms[i], Ms[i + 1], Ms[i + 2], Ms[i + 3]) - Ms[i + 4];
                e -= Ms[i + 6] * M.SS(.3f, .92f, yr) + 3 * (1 - yr) * (1 - yr) - Ms[i + 7] * M.SS(0, .5f, yr) * (1 - M.SS(.5f, 1, yr));
                dm = M.SMax(dm, M.SMin(-e, top + tn - py, 3), 2.5f);
                de = Math.Min(de, e);
            }
            float clr = 0;
            var C = Layout.Clears;
            for (int i = 0; i < C.Length; i += 6)
                clr = Math.Max(clr, 1 - M.SS(0, C[i + 5], M.Seg2(qx, qz, C[i], C[i + 1], C[i + 2], C[i + 3]) - C[i + 4]));
            float rad = WorldRadius(px, pz) + wx * 14;
            float n = Noise.GFbm(qx * .0125f, qz * .0125f, 1.7f, 4);
            float ring = M.SS(156, 172, rad);
            float plat = Math.Max(M.SS(.5f, .565f, n) * (1 - clr), ring);
            float th = g0 + plat * M.Mix(26 + 17 * Noise.GFbm(qx * .03f, qz * .03f, 5, 2), 60, ring);
            float d = M.SMax(g0 + 4.5f * M.SS(10, 0, de) - py, dm, 3);
            d = M.SMax(d, (th - py) * .7f, 3);
            var A = Layout.Arches;
            for (int i = 0; i < A.Length; i += 7)
            {
                float rx0 = px + wx * 3 - A[i], ry0 = py + wy * 3 - A[i + 1], rz0 = pz + wz * 3 - A[i + 2];
                float cs = M.Cos(A[i + 3]), sn = M.Sin(A[i + 3]);
                float rx = cs * rx0 + sn * rz0, ry = ry0 / A[i + 6], rz = -sn * rx0 + cs * rz0;
                d = M.SMax(d, A[i + 5] - M.Hypot(M.Hypot(rx, ry) - A[i + 4], rz), 1.5f);
            }
            float hg = py - g0;
            float rk = M.Mix(.25f, 1, M.SS(.5f, 5, hg));
            d += rk * ((.5f - Noise.Wor(px * .17f + wx * 2, py * .17f + wy * 2, pz * .17f + wz * 2)) * 3.4f
                     + (.5f - Noise.Wor(px * .41f + 7, py * .41f + 7, pz * .41f + 7)) * 1.3f
                     + (Noise.GFbm(px * .3f, py * .3f, pz * .3f, 3) - .5f) * 2.2f);
            d += rk * 2.2f * (Math.Abs(M.Fract(py * .21f + wy * 2.2f) - .5f) - .25f);
            var H = Layout.Holes;
            for (int i = 0; i < H.Length; i += 7)
                d = M.SMin(d, M.Seg3(px + wx * 2, py + wy * 2, pz + wz * 2, H[i], H[i + 1], H[i + 2], H[i + 4], H[i + 5], H[i + 6]) - H[i + 3], 2);
            return d;
        }

        /// <summary>Rock of the Blue Hole: everything outside the warped shaft or below the floor is rock.</summary>
        public static float Pit(float px, float py, float pz)
        {
            float dx = px - Layout.PitX, dz = pz - Layout.PitZ;
            float r0 = M.Hypot(dx, dz);
            if (r0 > 160) return r0 - 138;
            float wx = Noise.GFbm(px * .018f + 3, py * .018f, pz * .018f, 3) - .5f;
            float wz = Noise.GFbm(px * .018f + 19, py * .018f + 7, pz * .018f, 3) - .5f;
            float ex = dx + wx * 22, ez = dz + wz * 22;
            float r = M.Hypot(ex, ez) + 1e-3f;
            float R = Layout.PitRadius(py) + 10 * (Noise.GFbm(ex / r * 2.2f + 40, py * .012f, ez / r * 2.2f, 3) - .5f);
            float det = (.5f - Noise.Wor(px * .09f, py * .09f, pz * .09f)) * 5
                      + (Noise.GFbm(px * .21f, py * .21f, pz * .21f, 3) - .5f) * 2.6f
                      + 2f * (Math.Abs(M.Fract(py * .11f + wx * 1.6f) - .5f) - .25f);
            float wall = r - R + det;
            float fl = Layout.FloorY + 5f * (Noise.GFbm(px * .025f, 4, pz * .025f, 3) - .5f) + .6f * M.Sin(px * .35f + M.Sin(pz * .1f) * 2);
            float floorRock = fl - py;
            if (py < Layout.FloorY + 20) floorRock = Math.Min(floorRock, Trench(px, py, pz, wx));
            return M.SMax(wall, floorRock, 6);
        }

        static float Trench(float px, float py, float pz, float wx)
        {
            float tz = pz - Layout.PitZ;
            float dp = Math.Abs(px - Layout.TrenchX(pz) + wx * 8);
            float fd = M.Clamp((Layout.FloorY - py) / (Layout.FloorY - Layout.TrenchY), 0, 1);
            float halfW = M.Mix(15, 6, fd) + 9 * M.SS(Layout.FloorY - 14, Layout.FloorY + 4, py);
            float det = (.5f - Noise.Wor(px * .13f + 5, py * .13f, pz * .13f)) * 3.5f + 1.5f * (Math.Abs(M.Fract(py * .17f + wx) - .5f) - .25f);
            float side = dp - halfW + det;
            float bottom = (Layout.TrenchY + 3 * Noise.GFbm(px * .05f, 2, pz * .05f, 2)) - py;
            float ends = Math.Abs(tz) - (Layout.TrenchHalfLen - 22 * fd);
            return Math.Max(Math.Max(side, bottom), ends);
        }
    }
}
