// Math, noise and random helpers shared by the world generator (port of the original math.js + the WGSL noise).
using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace AbyssalGarden
{
    /// <summary>Deterministic random stream. Each generator system reseeds it, so systems stay independent.
    /// Single-threaded use only (the world population runs on one worker thread).</summary>
    public static class Rnd
    {
        static int s = 20261110;

        public static void Seed(int k) { s = unchecked(20261110 + k * 7919); }

        public static float Next()
        {
            unchecked
            {
                s += 0x6D2B79F5;
                int t = (s ^ (int)((uint)s >> 15)) * (1 | s);
                t = (t + (t ^ (int)((uint)t >> 7)) * (61 | t)) ^ t;
                float r = (float)((uint)(t ^ (int)((uint)t >> 14)) / 4294967296.0);
                return r < 0.99999994f ? r : 0.99999994f;
            }
        }

        public static float Range(float a, float b) => a + (b - a) * Next();
        public static int Int(int n) => (int)(Next() * n);
    }

    public static class M
    {
        public const float PI = Mathf.PI, TAU = Mathf.PI * 2f;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Floor(float x) { int i = (int)x; return x < i ? i - 1 : i; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Fract(float x) => x - (float)Math.Floor(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Clamp(float x, float a, float b) => x < a ? a : x > b ? b : x;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Sat(float x) => x < 0 ? 0 : x > 1 ? 1 : x;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Mix(float a, float b, float t) => a + (b - a) * t;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float SS(float a, float b, float x)
        {
            float t = (x - a) / (b - a);
            t = t < 0 ? 0 : t > 1 ? 1 : t;
            return t * t * (3 - 2 * t);
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Hypot(float x, float y) => (float)Math.Sqrt(x * x + y * y);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Hypot(float x, float y, float z) => (float)Math.Sqrt(x * x + y * y + z * z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Sin(float x) => (float)Math.Sin(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Cos(float x) => (float)Math.Cos(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Pow(float x, float y) => (float)Math.Pow(x, y);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Sqrt(float x) => (float)Math.Sqrt(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Abs(float x) => x < 0 ? -x : x;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Exp(float x) => (float)Math.Exp(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Atan2(float y, float x) => (float)Math.Atan2(y, x);

        // polynomial smooth max / min (as in the WGSL density)
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float SMax(float a, float b, float k)
        {
            float h = Math.Max(k - Math.Abs(a - b), 0f) / k;
            return Math.Max(a, b) + h * h * k * 0.25f;
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float SMin(float a, float b, float k) => -SMax(-a, -b, k);

        // distance from p to segment a-b (2D)
        public static float Seg2(float px, float pz, float ax, float az, float bx, float bz)
        {
            float pax = px - ax, paz = pz - az, bax = bx - ax, baz = bz - az;
            float h = Clamp((pax * bax + paz * baz) / Math.Max(bax * bax + baz * baz, 1e-4f), 0, 1);
            return Hypot(pax - bax * h, paz - baz * h);
        }
        public static float Seg3(float px, float py, float pz, float ax, float ay, float az, float bx, float by, float bz)
        {
            float pax = px - ax, pay = py - ay, paz = pz - az, bax = bx - ax, bay = by - ay, baz = bz - az;
            float h = Clamp((pax * bax + pay * bay + paz * baz) / Math.Max(bax * bax + bay * bay + baz * baz, 1e-4f), 0, 1);
            return Hypot(pax - bax * h, pay - bay * h, paz - baz * h);
        }

        // quaternions as Unity Quaternions, built with the same formulas as the original (load-time only)
        public static Quaternion QAxis(float x, float y, float z, float a)
        {
            float l = Hypot(x, y, z); if (l == 0) l = 1;
            float s = Sin(a / 2) / l;
            return new Quaternion(x * s, y * s, z * s, Cos(a / 2));
        }
        public static Quaternion QMul(Quaternion a, Quaternion b) => new Quaternion(
            a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y,
            a.w * b.y - a.x * b.z + a.y * b.w + a.z * b.x,
            a.w * b.z + a.x * b.y - a.y * b.x + a.z * b.w,
            a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z);
        public static Quaternion QRand()
        {
            float x = Rnd.Range(-1, 1), y = Rnd.Range(-1, 1), z = Rnd.Range(-1, 1), w = Rnd.Range(-1, 1);
            float l = Mathf.Sqrt(x * x + y * y + z * z + w * w); if (l == 0) l = 1;
            return new Quaternion(x / l, y / l, z / l, w / l);
        }
        /// <summary>Shortest rotation taking +Y to n.</summary>
        public static Quaternion QFromY(float nx, float ny, float nz)
        {
            if (ny < -0.9999f) return new Quaternion(1, 0, 0, 0);
            float x = nz, y = 0, z = -nx, w = 1 + ny;
            float l = Mathf.Sqrt(x * x + y * y + z * z + w * w);
            return new Quaternion(x / l, y / l, z / l, w / l);
        }
    }

    public static class Noise
    {
        // ---------------------------------------------------------------- CPU value noise used by the placement code (math.js)
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float IHash(int x, int y, int z)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + z * 1274126177;
                h = (h ^ (int)((uint)h >> 13)) * 1274126177;
                return (uint)(h ^ (int)((uint)h >> 16)) * 2.3283064e-10f;
            }
        }

        public static float VNoise(float x, float y, float z)
        {
            int ix = M.Floor(x), iy = M.Floor(y), iz = M.Floor(z);
            float fx = x - ix, fy = y - iy, fz = z - iz;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy); fz = fz * fz * (3 - 2 * fz);
            float a = M.Mix(M.Mix(IHash(ix, iy, iz), IHash(ix + 1, iy, iz), fx), M.Mix(IHash(ix, iy + 1, iz), IHash(ix + 1, iy + 1, iz), fx), fy);
            float b = M.Mix(M.Mix(IHash(ix, iy, iz + 1), IHash(ix + 1, iy, iz + 1), fx), M.Mix(IHash(ix, iy + 1, iz + 1), IHash(ix + 1, iy + 1, iz + 1), fx), fy);
            return M.Mix(a, b, fz);
        }

        public static float Fbm(float x, float y, float z, int o = 4)
        {
            float a = 0.5f, s = 0;
            for (int i = 0; i < o; i++) { s += a * VNoise(x, y, z); x = x * 2.03f + 17.1f; y = y * 2.03f + 31.7f; z = z * 2.03f + 5.3f; a *= 0.5f; }
            return s / (1 - 2 * a);
        }

        // ---------------------------------------------------------------- GPU-style hash noise used by the terrain density (WGSL port)
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float Fr(float x) { int i = (int)x; float f = x - i; return f < 0 ? f + 1 : f; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float H31(float px, float py, float pz)
        {
            float qx = Fr(px * .1031f), qy = Fr(py * .1030f), qz = Fr(pz * .0973f);
            float d = qx * (qy + 33.33f) + qy * (qz + 33.33f) + qz * (qx + 33.33f);
            qx += d; qy += d; qz += d;
            return Fr((qx + qy) * qz);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void H33(float px, float py, float pz, out float rx, out float ry, out float rz)
        {
            float qx = Fr(px * .1031f), qy = Fr(py * .1030f), qz = Fr(pz * .0973f);
            float d = qx * (qy + 33.33f) + qy * (qx + 33.33f) + qz * (qz + 33.33f);
            qx += d; qy += d; qz += d;
            rx = Fr((qx + qy) * qz); ry = Fr((qx + qx) * qy); rz = Fr((qy + qx) * qx);
        }

        public static float GVn(float x, float y, float z)
        {
            int ix = M.Floor(x), iy = M.Floor(y), iz = M.Floor(z);
            float fx = x - ix, fy = y - iy, fz = z - iz;
            float ux = fx * fx * (3 - 2 * fx), uy = fy * fy * (3 - 2 * fy), uz = fz * fz * (3 - 2 * fz);
            float x0 = ix, y0 = iy, z0 = iz, x1 = ix + 1, y1 = iy + 1, z1 = iz + 1;
            float a = M.Mix(M.Mix(H31(x0, y0, z0), H31(x1, y0, z0), ux), M.Mix(H31(x0, y1, z0), H31(x1, y1, z0), ux), uy);
            float b = M.Mix(M.Mix(H31(x0, y0, z1), H31(x1, y0, z1), ux), M.Mix(H31(x0, y1, z1), H31(x1, y1, z1), ux), uy);
            return M.Mix(a, b, uz);
        }

        public static float GFbm(float x, float y, float z, int n)
        {
            float a = 0.5f, s = 0;
            for (int i = 0; i < n; i++) { s += a * GVn(x, y, z); x = x * 2.03f + 17.1f; y = y * 2.03f + 31.7f; z = z * 2.03f + 5.3f; a *= 0.5f; }
            return s / (1 - 2 * a);
        }

        /// <summary>Distance to the nearest Worley feature point.</summary>
        public static float Wor(float x, float y, float z)
        {
            int ix = M.Floor(x), iy = M.Floor(y), iz = M.Floor(z);
            float fx = x - ix, fy = y - iy, fz = z - iz, d = 9;
            for (int ox = -1; ox <= 1; ox++)
                for (int oy = -1; oy <= 1; oy++)
                    for (int oz = -1; oz <= 1; oz++)
                    {
                        H33(ix + ox, iy + oy, iz + oz, out float hx, out float hy, out float hz);
                        float rx = ox + hx - fx, ry = oy + hy - fy, rz = oz + hz - fz;
                        float dd = rx * rx + ry * ry + rz * rz;
                        if (dd < d) d = dd;
                    }
            return (float)Math.Sqrt(d);
        }
    }
}
