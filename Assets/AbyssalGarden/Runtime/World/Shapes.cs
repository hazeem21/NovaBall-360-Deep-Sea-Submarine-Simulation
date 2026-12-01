// Procedural meshes. Rocks, sponges, coral, tube sponges, the whale fluke, the ship, the manta and the fish are
// ports of the original; the deep-sea shapes (glass sponge, vent chimney, basalt, crystals, anglerfish, jellyfish) are new.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace AbyssalGarden
{
    public static class Shapes
    {
        static Vector3 Nrm(Vector3 v) { float l = v.magnitude; return l > 0 ? v / l : v; }

        // ---------------------------------------------------------------- icosphere
        public static MeshBuilder Icosphere(int sub, Func<float, float, float, Vector3> fn)
        {
            var m = new MeshBuilder();
            float t = (1 + Mathf.Sqrt(5)) / 2;
            var V = new List<Vector3>
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0), new Vector3(0, -1, t), new Vector3(0, 1, t),
                new Vector3(0, -1, -t), new Vector3(0, 1, -t), new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
            };
            for (int i = 0; i < V.Count; i++) V[i] = V[i].normalized;
            var F = new List<int[]>
            {
                new[] { 0, 11, 5 }, new[] { 0, 5, 1 }, new[] { 0, 1, 7 }, new[] { 0, 7, 10 }, new[] { 0, 10, 11 }, new[] { 1, 5, 9 }, new[] { 5, 11, 4 }, new[] { 11, 10, 2 }, new[] { 10, 7, 6 }, new[] { 7, 1, 8 },
                new[] { 3, 9, 4 }, new[] { 3, 4, 2 }, new[] { 3, 2, 6 }, new[] { 3, 6, 8 }, new[] { 3, 8, 9 }, new[] { 4, 9, 5 }, new[] { 2, 4, 11 }, new[] { 6, 2, 10 }, new[] { 8, 6, 7 }, new[] { 9, 8, 1 },
            };
            for (int s = 0; s < sub; s++)
            {
                var cache = new Dictionary<long, int>(); var F2 = new List<int[]>();
                int Mid(int a, int b)
                {
                    long key = a < b ? a * 65536L + b : b * 65536L + a;
                    if (!cache.TryGetValue(key, out int r)) { V.Add((V[a] + V[b]).normalized); r = V.Count - 1; cache[key] = r; }
                    return r;
                }
                foreach (var f in F) { int ab = Mid(f[0], f[1]), bc = Mid(f[1], f[2]), ca = Mid(f[2], f[0]); F2.Add(new[] { f[0], ab, ca }); F2.Add(new[] { f[1], bc, ab }); F2.Add(new[] { f[2], ca, bc }); F2.Add(new[] { ab, bc, ca }); }
                F = F2;
            }
            foreach (var v in V) { Vector3 p = fn != null ? fn(v.x, v.y, v.z) : v; m.V(p); }
            foreach (var f in F) m.Tri(f[0], f[1], f[2]);
            return m;
        }

        // ---------------------------------------------------------------- rocks
        public static MeshBuilder Chunk(int sd, int sub = 2, int det = -1, int lv = 0)
        {
            bool dt = det < 0 ? sub > 2 : det > 0;
            if (lv > 1 && sub > 1) sub--; // Low: a quarter of the triangles
            Rnd.Seed(100 + sd);
            var pl = new float[4][];
            for (int i = 0; i < 4; i++)
            {
                var q = M.QRand(); float w = Rnd.Range(0.8f, 0.98f);
                float l = M.Hypot(q.x, q.y, q.z); if (l == 0) l = 1;
                pl[i] = new[] { q.x / l, q.y / l, q.z / l, w };
            }
            return Icosphere(sub, (x, y, z) =>
            {
                float r = 1 + (Noise.Fbm(x * 1.6f + sd, y * 1.6f, z * 1.6f, 2) - 0.5f) * 0.9f + (dt ? (Noise.Fbm(x * 4 + sd, y * 4, z * 4, 2) - 0.5f) * 0.25f : 0);
                float px = x * r, py = y * r * 0.8f, pz = z * r;
                foreach (var p in pl) { float d = px * p[0] + py * p[1] + pz * p[2] - p[3]; if (d > 0) { px -= p[0] * d; py -= p[1] * d; pz -= p[2] * d; } }
                return new Vector3(px, py, pz);
            });
        }

        // ---------------------------------------------------------------- lathe (sponges, glass sponges, chimneys)
        public static MeshBuilder Lathe(float[][] prof, int seg, float lump, float ribs = 0)
        {
            var m = new MeshBuilder(); var rings = new List<int[]>();
            foreach (var pr in prof)
            {
                float r = pr[0], h = pr[1], ao = pr[2]; var ring = new int[seg];
                for (int s = 0; s < seg; s++)
                {
                    float a = s / (float)seg * M.TAU;
                    float rl = r * (1 + lump * (Noise.Fbm(M.Cos(a) * 1.5f + h * 2, h * 3, M.Sin(a) * 1.5f, 2) - 0.5f) + 0.07f * M.Cos(ribs * a + h * 1.5f));
                    ring[s] = m.V(M.Cos(a) * rl, h, M.Sin(a) * rl, ao);
                }
                rings.Add(ring);
            }
            for (int k = 0; k < rings.Count - 1; k++)
                for (int s = 0; s < seg; s++) { int s2 = (s + 1) % seg; m.Quad(rings[k][s], rings[k + 1][s], rings[k + 1][s2], rings[k][s2]); }
            return m;
        }

        public static MeshBuilder Sponge(int i)
        {
            switch (i)
            {
                case 0: return Lathe(new[] { new[] { 0, 0, 0.5f }, new[] { 0.34f, 0, 0.6f }, new[] { 0.5f, 0.2f, 0.85f }, new[] { 0.6f, 0.6f, 1 }, new[] { 0.55f, 0.95f, 1 }, new[] { 0.47f, 1.08f, 1 }, new[] { 0.38f, 1.1f, 0.9f }, new[] { 0.3f, 1.0f, 0.45f }, new[] { 0.26f, 0.6f, 0.15f }, new[] { 0, 0.35f, 0.05f } }, 18, 0.3f, 9);
                case 1: return Lathe(new[] { new[] { 0, 0, 0.5f }, new[] { 0.2f, 0, 0.6f }, new[] { 0.26f, 0.5f, 0.85f }, new[] { 0.4f, 1.25f, 1 }, new[] { 0.4f, 1.42f, 1 }, new[] { 0.33f, 1.48f, 0.9f }, new[] { 0.26f, 1.38f, 0.4f }, new[] { 0.18f, 0.8f, 0.12f }, new[] { 0, 0.5f, 0.05f } }, 16, 0.35f, 8);
                default: return Lathe(new[] { new[] { 0, 0, 0.5f }, new[] { 0.5f, 0, 0.7f }, new[] { 0.72f, 0.18f, 1 }, new[] { 0.74f, 0.38f, 1 }, new[] { 0.62f, 0.5f, 0.9f }, new[] { 0.48f, 0.42f, 0.45f }, new[] { 0.4f, 0.2f, 0.15f }, new[] { 0, 0.14f, 0.06f } }, 18, 0.25f, 10);
            }
        }

        public static MeshBuilder GlassSponge() => Lathe(new[]
        {
            new[] { 0, 0, 0.35f }, new[] { 0.1f, 0, 0.45f }, new[] { 0.13f, 0.35f, 0.6f }, new[] { 0.17f, 0.9f, 0.8f }, new[] { 0.23f, 1.45f, 0.95f },
            new[] { 0.28f, 1.85f, 1 }, new[] { 0.3f, 2.0f, 1 }, new[] { 0.26f, 2.02f, 0.85f }, new[] { 0.2f, 1.85f, 0.45f }, new[] { 0, 1.5f, 0.15f },
        }, 18, 0.16f, 14);

        /// <summary>Hydrothermal vent chimney: a lumpy mineral column with a hollow mouth. aux = height fraction.</summary>
        public static MeshBuilder Chimney() => Lathe(new[]
        {
            new[] { 0f, 0, 0 }, new[] { 1.5f, 0, 0 }, new[] { 1.35f, 0.7f, 0.1f }, new[] { 1.05f, 1.8f, 0.25f }, new[] { 0.95f, 2.6f, 0.4f }, new[] { 0.78f, 3.6f, 0.55f },
            new[] { 0.7f, 4.4f, 0.7f }, new[] { 0.62f, 5.2f, 0.85f }, new[] { 0.68f, 5.7f, 0.95f }, new[] { 0.5f, 5.9f, 1 }, new[] { 0.32f, 5.75f, 1 }, new[] { 0, 5.2f, 1 },
        }, 16, 0.55f, 5);

        // ---------------------------------------------------------------- coral
        public static MeshBuilder Coral(int fan, bool lo)
        {
            Rnd.Seed(200 + fan);
            var m = new MeshBuilder();
            void Br(Vector3 p, Vector3 d, float r, float len, int depth)
            {
                var pts = new List<Vector3> { p }; Vector3 q = p;
                for (int i = 0; i < 3; i++)
                {
                    float a = d.x + Rnd.Range(-0.3f, 0.3f), b = d.y + Rnd.Range(-0.1f, 0.3f), c = d.z + (fan > 0 ? Rnd.Range(-0.05f, 0.05f) : Rnd.Range(-0.3f, 0.3f));
                    d = Nrm(new Vector3(a, b, c)); q += d * len / 3; pts.Add(q);
                }
                if (depth == 0) pts.Add(q + d * r * 1.6f);
                int dp = depth;
                if (lo) m.Tube(depth > 0 ? new List<Vector3> { pts[0], pts[3] } : new List<Vector3> { pts[0], pts[3], pts[4] }, k => (k > 1 ? r * 0.36f : r * (1 - 0.22f * k)) * 1.25f, 3, true, k => M.Clamp(1 - (dp + 1 - k) / 5f, 0, 1));
                else m.Tube(pts, k => k > 3 ? r * 0.36f : r * (1 - 0.22f * k / 3), fan > 0 ? 5 : 6, true, k => M.Clamp(1 - (dp + 1 - k / 3f) / 5f, 0, 1));
                if (depth > 0)
                {
                    int n = 2 + (Rnd.Next() < 0.5f ? 1 : 0);
                    for (int i = 0; i < n; i++)
                    {
                        float a = d.x + Rnd.Range(-0.8f, 0.8f), b = d.y + Rnd.Range(-0.1f, 0.5f), c = d.z + (fan > 0 ? Rnd.Range(-0.08f, 0.08f) : Rnd.Range(-0.8f, 0.8f));
                        Br(q, Nrm(new Vector3(a, b, c)), r * 0.78f, len * 0.8f, depth - 1);
                    }
                }
            }
            int n0 = fan > 0 ? 1 : 2 + (int)(Rnd.Next() * 2);
            for (int i = 0; i < n0; i++)
            {
                float x = Rnd.Range(-0.08f, 0.08f), z = Rnd.Range(-0.08f, 0.08f);
                float dx = Rnd.Range(-0.5f, 0.5f), dz = fan > 0 ? 0 : Rnd.Range(-0.5f, 0.5f);
                Br(new Vector3(x, 0, z), Nrm(new Vector3(dx, 1, dz)), fan > 0 ? 0.06f : 0.08f, fan > 0 ? 0.5f : 0.45f, 3);
            }
            return m;
        }

        /// <summary>Cluster of tube sponges; tips = (position, radius) of each opening, for tube-worm plumes.</summary>
        public static MeshBuilder Tubes(List<Vector4> tips = null)
        {
            Rnd.Seed(210);
            var m = new MeshBuilder();
            for (int i = 0; i < 9; i++)
            {
                float a = Rnd.Next() * M.TAU, r0 = Rnd.Range(0, 0.28f), h = Rnd.Range(0.45f, 1.1f), rad = Rnd.Range(0.07f, 0.12f), lean = Rnd.Range(0.05f, 0.3f);
                var pts = new List<Vector3>();
                for (int k = 0; k <= 4; k++) pts.Add(new Vector3(M.Cos(a) * (r0 + lean * k / 4f * h), h * k / 4f, M.Sin(a) * (r0 + lean * k / 4f * h)));
                m.Tube(pts, k => rad * (0.8f + 0.25f * k / 4f), 12, false, k => 0.35f + 0.65f * k / 4f);
                Vector3 e = pts[4]; int n = m.Count; int c = m.V(e.x, e.y - rad * 1.2f, e.z, 0.05f);
                for (int s2 = 0; s2 < 12; s2++) m.Tri(n - 12 + s2, n - 12 + (s2 + 1) % 12, c);
                tips?.Add(new Vector4(e.x, e.y, e.z, rad));
            }
            return m;
        }

        // ---------------------------------------------------------------- stone whale fluke: SDF of tapered capsules -> surface nets
        public static MeshBuilder Fluke()
        {
            var C = new List<float[]>();
            void Chain(float[][] pts, float zs) { for (int i = 0; i < pts.Length - 1; i++) C.Add(new[] { pts[i][0], pts[i][1], pts[i][2], pts[i][3], pts[i + 1][0], pts[i + 1][1], pts[i + 1][2], pts[i + 1][3], zs }); }
            Chain(new[] { new[] { 0, -1.6f, 3.7f, 1.2f }, new[] { 0, 1.8f, 2.35f, 0.98f }, new[] { 0, 4.6f, 1.0f, 0.76f }, new[] { 0, 6.9f, 0.1f, 0.6f } }, 0.8f);
            Chain(new[] { new[] { 0, 6.6f, 0.1f, 0.72f }, new[] { 1.9f, 7.9f, 0, 0.98f }, new[] { 3.9f, 8.8f, -0.1f, 0.9f }, new[] { 5.7f, 9.8f, -0.25f, 0.64f }, new[] { 7.0f, 11.2f, -0.4f, 0.38f }, new[] { 7.7f, 12.8f, -0.55f, 0.2f }, new[] { 7.9f, 14.1f, -0.65f, 0.1f } }, 0.18f);
            Chain(new[] { new[] { 0, 6.6f, 0.1f, 0.72f }, new[] { -1.7f, 8.3f, 0.05f, 0.96f }, new[] { -3.3f, 9.7f, -0.05f, 0.88f }, new[] { -4.7f, 11.2f, -0.2f, 0.64f }, new[] { -5.6f, 12.9f, -0.4f, 0.38f }, new[] { -6.0f, 14.6f, -0.5f, 0.2f }, new[] { -5.9f, 15.9f, -0.6f, 0.1f } }, 0.18f);
            var CA = C.ToArray();
            float Sdf(float x, float y, float z)
            {
                float d = 1e9f;
                foreach (var c in CA)
                {
                    float zs = c[8], pz = z / zs, az = c[2] / zs, bz = c[6] / zs;
                    float bax = c[4] - c[0], bay = c[5] - c[1], baz = bz - az, pax = x - c[0], pay = y - c[1], paz = pz - az;
                    float h = M.Clamp((pax * bax + pay * bay + paz * baz) / (bax * bax + bay * bay + baz * baz), 0, 1);
                    float e = (M.Hypot(pax - bax * h, pay - bay * h, paz - baz * h) - M.Mix(c[3], c[7], h)) * zs;
                    const float k = 0.45f; float hh = Math.Max(k - Math.Abs(d - e), 0) / k;
                    d = Math.Min(d, e) - hh * hh * k * 0.25f;
                }
                return d;
            }
            const float vs = 0.09f, ox = -7.6f, oy = -2.6f, oz = -2.2f; const int nx = 186, ny = 216, nz = 76;
            var D = new float[nx * ny * nz];
            Parallel.For(0, nz, z => { for (int y = 0; y < ny; y++) for (int x = 0; x < nx; x++) D[x + nx * (y + ny * z)] = -Sdf(ox + x * vs, oy + y * vs, oz + z * vs); });
            var pos = new List<Vector3>(); var idx = new List<int>();
            SurfaceNets.Run(D, nx, ny, nz, pos, idx);
            var m = new MeshBuilder();
            var nrm = new Vector3[pos.Count];
            for (int k = 0; k < pos.Count; k++)
            {
                Vector3 g = pos[k]; const float e = 0.7f;
                float ax = SurfaceNets.Sample(D, nx, ny, nz, g.x - e, g.y, g.z) - SurfaceNets.Sample(D, nx, ny, nz, g.x + e, g.y, g.z);
                float ay = SurfaceNets.Sample(D, nx, ny, nz, g.x, g.y - e, g.z) - SurfaceNets.Sample(D, nx, ny, nz, g.x, g.y + e, g.z);
                float az = SurfaceNets.Sample(D, nx, ny, nz, g.x, g.y, g.z - e) - SurfaceNets.Sample(D, nx, ny, nz, g.x, g.y, g.z + e);
                nrm[k] = Nrm(new Vector3(ax, ay, az));
                m.V(ox + g.x * vs, oy + g.y * vs, oz + g.z * vs, 1);
            }
            m.I.AddRange(idx);
            m.FixedNormals = nrm;
            return m;
        }

        // ---------------------------------------------------------------- sunken ship (bow at +x)
        public static MeshBuilder Ship()
        {
            Rnd.Seed(220);
            var m = new MeshBuilder();
            const float Lh = 17, B = 5.6f, Dp = 7.6f;
            float hb(float x) => B * M.Pow(Math.Max(1 - M.Pow(Math.Abs(x / Lh), x < 0 ? 3.6f : 2.6f), 0), 0.5f);
            float dp(float x) => Dp * (1 - 0.36f * M.Pow(Math.Abs(x / Lh), 2.5f));
            float sheer(float x) => 0.5f + (x > 0 ? 3.0f : 3.8f) * M.Pow(Math.Abs(x / Lh), 2.2f);
            Vector3 pt(float x, float ph, float off = 0)
            {
                float b = hb(x) + off, d = dp(x) + off, s = sheer(x);
                return new Vector3(x, s - (d + s) * M.Pow(Math.Max(M.Cos(ph), 0), 0.66f), b * Math.Sign(ph) * M.Pow(Math.Abs(M.Sin(ph)), 0.8f));
            }
            Vector3 outFn(Vector3 p, int k) { float l = M.Hypot(p.y + 0.5f, p.z * 1.3f); if (l == 0) l = 1; return new Vector3(0, (p.y + 0.5f) / l, p.z * 1.3f / l); }
            Vector3 up(Vector3 p, int k) => Vector3.up;
            var keel = new List<Vector3>();
            for (int i = 0; i <= 44; i++) { float x = M.Mix(-Lh - 1.0f, Lh + 2.4f, i / 44f), e = Math.Max(Math.Abs(x) / Lh - 0.78f, 0) * 4.2f; keel.Add(new Vector3(x, -dp(M.Clamp(x, -Lh, Lh)) - 0.3f + e * e * e * 4.2f, 0)); }
            m.Sweep(keel, 0.55f, 0.95f, up);
            for (double xd = -Lh + 0.7; xd < Lh - 0.3; xd += 0.8)
            {
                float x = (float)xd;
                float a0 = Rnd.Next() < 0.1f ? Rnd.Range(-0.9f, -0.2f) : -M.PI / 2;
                float a1 = Rnd.Next() < 0.1f ? Rnd.Range(0.2f, 0.9f) : M.PI / 2;
                var pts = new List<Vector3>();
                for (int i = 0; i <= 16; i++) pts.Add(pt(x, M.Mix(a0, a1, i / 16f)));
                m.Sweep(pts, 0.24f, 0.3f, outFn);
            }
            float holeX = Rnd.Range(-6, 2), holeS = Rnd.Next() < 0.5f ? 1 : -1;
            float[][] BR = { new[] { holeX, holeS * 0.8f, 3.2f, 0.42f }, new[] { 7, -holeS * 0.95f, 2.4f, 0.34f }, new[] { 12, holeS * 0.5f, 1.7f, 0.28f }, new[] { -11, -holeS * 0.55f, 2.1f, 0.3f } };
            bool holed(float x, float ph)
            {
                foreach (var h in BR) { float a = (x - h[0]) / h[2], b = (ph - h[1]) / h[3]; if (a * a + b * b < 1 + 0.45f * M.Sin(x * 3.1f + ph * 9)) return true; }
                return false;
            }
            const int NS = 14; var xs = new List<float>();
            for (double x = -Lh + 0.35; x <= Lh - 0.3; x += 0.85) xs.Add((float)x);
            for (int j = 0; j < NS; j++)
            {
                float p0 = M.Mix(-1.5f, 1.5f, j / (float)NS), p1 = M.Mix(-1.5f, 1.5f, (j + 1) / (float)NS);
                int sg = p0 + p1 < 0 ? -1 : 1; float lo = sg < 0 ? p1 : p0, hi = sg < 0 ? p0 : p1;
                int[] pv = null;
                foreach (float x in xs)
                {
                    var cu = new[] { m.V(pt(x, lo, 0.27f)), m.V(pt(x, hi, 0.14f)), m.V(pt(x, lo, 0.1f)), m.V(pt(x, hi, 0.1f)) };
                    if (pv != null && !holed(x - 0.42f, (p0 + p1) / 2))
                    {
                        if (sg > 0) { m.Quad(pv[0], pv[1], cu[1], cu[0]); m.Quad(pv[2], cu[2], cu[3], pv[3]); }
                        else { m.Quad(pv[0], cu[0], cu[1], pv[1]); m.Quad(pv[2], pv[3], cu[3], cu[2]); }
                    }
                    pv = cu;
                }
            }
            foreach (int sgn in new[] { -1, 1 })
            {
                var pts = new List<Vector3>();
                for (double x = -Lh + 0.6; x <= Lh - 0.6; x += 1) pts.Add(pt((float)x, sgn * M.PI / 2, 0.2f));
                m.Sweep(pts, 0.3f, 0.28f, up);
                // stern castle bulwarks
                for (int j = 0; j < 3; j++)
                {
                    pts = new List<Vector3>();
                    for (double xd = -Lh + 0.4; xd <= -Lh + 8.5 - j; xd += 0.9) { float x = (float)xd; pts.Add(new Vector3(x, sheer(x) + 0.55f + j * 0.86f, sgn * (Math.Max(hb(x), 2.6f) + 0.15f))); }
                    int s = sgn; m.Sweep(pts, 0.82f, 0.09f, (p, k) => new Vector3(0, 0, s));
                }
            }
            // transom
            for (double yd = -3; yd < sheer(-Lh) + 3; yd += 0.86)
            {
                float y = (float)yd, w = Math.Max(1.2f, 2.9f * M.SS(-4.5f, 1.5f, y));
                if (Rnd.Next() < 0.9f) m.Sweep(new List<Vector3> { new Vector3(-Lh + 0.35f, y, -w), new Vector3(-Lh + 0.35f, y, w) }, 0.82f, 0.1f, (p, k) => Vector3.right);
            }
            for (double xd = -Lh + 2; xd < Lh - 2; xd += Rnd.Range(1.8f, 3.2f))
            {
                float x = (float)xd;
                m.Sweep(new List<Vector3> { new Vector3(x, sheer(x) - 0.25f, -hb(x)), new Vector3(x, sheer(x) - 0.2f, 0), new Vector3(x, sheer(x) - 0.25f, hb(x)) }, 0.26f, 0.26f, up);
            }
            for (double zd = -3.9; zd <= 3.9; zd += 0.62)
            {
                float z = (float)zd; float x = -Lh + Rnd.Range(1, 5);
                while (x < Lh - 4)
                {
                    float x1 = Math.Min(x + Rnd.Range(3, 9), Lh - 3.5f);
                    if (Rnd.Next() < 0.6f)
                    {
                        var pts = new List<Vector3>();
                        for (float xx = x; xx <= x1; xx += 1) if (hb(xx) > Math.Abs(z) + 0.3f) pts.Add(new Vector3(xx, sheer(xx) - 0.05f, z));
                        if (pts.Count > 1) m.Sweep(pts, 0.56f, 0.07f, up);
                    }
                    x = x1 + Rnd.Range(0.5f, 3);
                }
            }
            // foremast with yards, broken main mast, bowsprit
            m.Sweep(new List<Vector3> { new Vector3(7, -Dp + 0.6f, 0), new Vector3(7.1f, 1, 0), new Vector3(7.4f, 8, 0.3f), new Vector3(7.8f, 15, 0.8f) }, k => 0.62f - k * 0.1f, k => 0.62f - k * 0.1f, (p, k) => Vector3.right);
            m.Sweep(new List<Vector3> { new Vector3(7.5f, 9.5f, -5.2f), new Vector3(7.5f, 9.6f, 0.3f), new Vector3(7.5f, 9.2f, 5.6f) }, 0.26f, 0.26f, up);
            m.Sweep(new List<Vector3> { new Vector3(7.7f, 13.2f, -3.2f), new Vector3(7.7f, 13.3f, 3.6f) }, 0.2f, 0.2f, up);
            m.Sweep(new List<Vector3> { new Vector3(-3, -Dp + 0.6f, 0), new Vector3(-3.2f, 1, 0.2f), new Vector3(-3.9f, 6, 1.0f), new Vector3(-5.2f, 9.5f, 2.6f) }, k => 0.74f - k * 0.1f, k => 0.74f - k * 0.1f, (p, k) => Vector3.right);
            m.Sweep(new List<Vector3> { new Vector3(Lh + 1.4f, 2.6f, 0), new Vector3(Lh + 8, 5.2f, 0.2f) }, 0.34f, 0.34f, up);
            return m;
        }

        // ---------------------------------------------------------------- manta ray: span along x (half span 1), nose +z; aux = span coordinate
        public static MeshBuilder Manta()
        {
            var m = new MeshBuilder(); const int NU = 72, MS = 22; var rings = new List<int[]>();
            for (int j = 0; j <= NU; j++)
            {
                float u = j / (float)NU * 2 - 1, au = Math.Abs(u);
                float zl = 0.52f - 0.74f * M.Pow(au, 1.35f) + 0.07f * M.Exp(-M.Pow((au - 0.13f) / 0.05f, 2)) - 0.05f * M.Exp(-M.Pow(au / 0.05f, 2)) - 0.08f * M.Pow(au, 5);
                float zt = -0.5f + 0.3f * M.Pow(au, 0.8f) + 0.02f - 0.08f * M.Pow(au, 5);
                if (zl < zt + 0.004f) zl = zt + 0.004f;
                float th = 0.08f * M.Pow(1 - au, 1.15f) + 0.004f + 0.12f * M.Exp(-M.Pow(u / 0.2f, 2));
                var ring = new int[MS];
                for (int k = 0; k < MS; k++) { float a = k / (float)MS * M.TAU; ring[k] = m.V(u, th * M.Sin(a) * (0.62f + 0.38f * M.Cos(a)), M.Mix(zt, zl, 0.5f + 0.5f * M.Cos(a)), u); }
                rings.Add(ring);
            }
            for (int j = 0; j < NU; j++) for (int k = 0; k < MS; k++) { int k2 = (k + 1) % MS; m.Quad(rings[j][k], rings[j + 1][k], rings[j + 1][k2], rings[j][k2]); }
            var tail = new List<Vector3>(); for (int i = 0; i <= 8; i++) tail.Add(new Vector3(0, 0, -0.42f - i * 0.19f));
            int n0 = m.Count;
            m.Tube(tail, k => 0.016f * (1 - k / 9f), 4, true);
            for (int k = n0; k < m.Aux.Count; k++) m.Aux[k] = 0;
            foreach (float sx in new[] { -1f, 1f }) // cephalic fins
            {
                int n1 = m.Count;
                m.Tube(new List<Vector3> { new Vector3(sx * 0.12f, -0.02f, 0.48f), new Vector3(sx * 0.135f, -0.05f, 0.6f), new Vector3(sx * 0.115f, -0.09f, 0.69f), new Vector3(sx * 0.085f, -0.125f, 0.74f) }, k => 0.045f * (1 - k / 4.4f), 6, true);
                for (int k = n1; k < m.Aux.Count; k++) m.Aux[k] = sx * 0.1f;
            }
            return m;
        }

        public static MeshBuilder Fish()
        {
            var m = new MeshBuilder();
            float[] X = { 0.5f, 0.3f, 0.05f, -0.22f, -0.34f }, H = { 0.01f, 0.13f, 0.17f, 0.09f, 0.035f }, W = { 0.01f, 0.05f, 0.065f, 0.03f, 0.012f };
            var rings = new List<int[]>();
            for (int i = 0; i < 5; i++) { var r = new int[6]; for (int k = 0; k < 6; k++) { float a = k / 6f * M.TAU; r[k] = m.V(X[i], M.Sin(a) * H[i], M.Cos(a) * W[i]); } rings.Add(r); }
            for (int i = 0; i < 4; i++) for (int k = 0; k < 6; k++) { int k2 = (k + 1) % 6; m.Quad(rings[i][k], rings[i + 1][k], rings[i + 1][k2], rings[i][k2]); }
            int a0 = m.V(-0.33f, 0, 0), b = m.V(-0.56f, 0.2f, 0), c = m.V(-0.47f, 0, 0), d = m.V(-0.56f, -0.2f, 0);
            m.Tri(a0, b, c); m.Tri(a0, c, d);
            return m;
        }

        // ---------------------------------------------------------------- new deep-sea shapes
        /// <summary>Anglerfish: a bulbous dark body (nose +x like the fish) with a lure stalk; aux 1 on the stalk.</summary>
        public static MeshBuilder Angler()
        {
            var m = new MeshBuilder();
            float[] X = { 0.56f, 0.46f, 0.28f, 0.02f, -0.22f, -0.38f, -0.46f };
            float[] H = { 0.05f, 0.24f, 0.34f, 0.3f, 0.18f, 0.08f, 0.03f };
            float[] W = { 0.06f, 0.2f, 0.27f, 0.23f, 0.12f, 0.05f, 0.02f };
            const int S = 10; var rings = new List<int[]>();
            for (int i = 0; i < X.Length; i++)
            {
                var r = new int[S];
                for (int k = 0; k < S; k++) { float a = k / (float)S * M.TAU; float lump = 1 + 0.06f * M.Sin(a * 3 + i * 1.7f); r[k] = m.V(X[i], M.Sin(a) * H[i] * lump - (i < 2 ? 0.05f : 0), M.Cos(a) * W[i] * lump, 0); }
                rings.Add(r);
            }
            for (int i = 0; i < X.Length - 1; i++) for (int k = 0; k < S; k++) { int k2 = (k + 1) % S; m.Quad(rings[i][k], rings[i + 1][k], rings[i + 1][k2], rings[i][k2]); }
            // tail fin
            int a0 = m.V(-0.44f, 0, 0, 0), b = m.V(-0.72f, 0.2f, 0, 0), c = m.V(-0.62f, 0, 0, 0), d = m.V(-0.72f, -0.2f, 0, 0);
            m.Tri(a0, b, c); m.Tri(a0, c, d);
            // teeth: small spikes along the jaw line
            for (int t = 0; t < 7; t++)
            {
                float z = M.Mix(-0.16f, 0.16f, t / 6f), x = 0.5f - Math.Abs(z) * 0.5f;
                int p = m.V(x, -0.06f, z - 0.015f, 0.5f), q = m.V(x, -0.06f, z + 0.015f, 0.5f), r = m.V(x + 0.01f, 0.03f, z, 0.5f);
                m.Tri(p, q, r); m.Tri(q, p, r);
            }
            // illicium: the lure stalk arcing forward over the head
            m.Tube(new List<Vector3> { new Vector3(0.3f, 0.3f, 0), new Vector3(0.45f, 0.48f, 0), new Vector3(0.66f, 0.55f, 0), new Vector3(0.8f, 0.46f, 0) }, k => 0.014f, 4, true, k => 1);
            return m;
        }

        /// <summary>Jellyfish bell (radius 1 at the rim, rim at y = 0); aux = 0 at the apex, 1 at the rim.</summary>
        public static MeshBuilder JellyBell()
        {
            var m = new MeshBuilder(); const int S = 28, R = 12; var rings = new List<int[]>();
            for (int k = 0; k <= R; k++)
            {
                float t = k / (float)R, ph = t * M.PI * 0.5f * 1.08f;
                float r = M.Sin(ph), h = M.Cos(ph) * 0.62f - 0.06f * t * t;
                var ring = new int[S];
                for (int s = 0; s < S; s++)
                {
                    float a = s / (float)S * M.TAU, scal = 1 + 0.04f * t * M.Sin(a * 8); // scalloped margin
                    ring[s] = m.V(M.Cos(a) * r * scal, h, M.Sin(a) * r * scal, t);
                }
                rings.Add(ring);
            }
            int top = m.V(0, 0.64f, 0, 0);
            for (int s = 0; s < S; s++) m.Tri(top, rings[0][(s + 1) % S], rings[0][s]);
            for (int k = 0; k < R; k++) for (int s = 0; s < S; s++) { int s2 = (s + 1) % S; m.Quad(rings[k][s], rings[k][s2], rings[k + 1][s2], rings[k + 1][s]); }
            return m;
        }

        static void HexPrism(MeshBuilder m, Vector3 b, Vector3 axis, float rad, float h, float tip, float yaw, float aux0, float aux1)
        {
            Vector3 up = axis.normalized;
            Vector3 t1 = Vector3.Cross(up, Mathf.Abs(up.y) < 0.9f ? Vector3.up : Vector3.right).normalized, t2 = Vector3.Cross(up, t1);
            var lo = new Vector3[6]; var hi = new Vector3[6];
            for (int s = 0; s < 6; s++)
            {
                float a = yaw + s / 6f * M.TAU;
                Vector3 o = (t1 * M.Cos(a) + t2 * M.Sin(a)) * rad;
                lo[s] = b + o; hi[s] = b + o + up * h;
            }
            for (int s = 0; s < 6; s++) // sides, flat shaded
            {
                int s2 = (s + 1) % 6;
                int a = m.V(lo[s], aux0), c = m.V(lo[s2], aux0), d = m.V(hi[s2], aux1), e = m.V(hi[s], aux1);
                m.Quad(a, e, d, c);
            }
            Vector3 apex = b + up * (h + tip);
            if (tip > 0) for (int s = 0; s < 6; s++) { int s2 = (s + 1) % 6; m.Tri(m.V(hi[s], aux1), m.V(apex, 1), m.V(hi[s2], aux1)); }
            else { int c0 = m.V(apex, aux1); for (int s = 0; s < 6; s++) m.Tri(m.V(hi[s], aux1), c0, m.V(hi[(s + 1) % 6], aux1)); }
        }

        /// <summary>A cluster of hexagonal basalt columns (columnar jointing). aux = height fraction.</summary>
        public static MeshBuilder Basalt(int sd)
        {
            Rnd.Seed(300 + sd);
            var m = new MeshBuilder();
            const float r = 0.45f; float dx = r * 1.732f;
            for (int i = -2; i <= 2; i++)
                for (int j = -2; j <= 2; j++)
                {
                    if (Math.Abs(i + j) > 2 || Rnd.Next() < 0.18f) continue;
                    float x = (i + j * 0.5f) * dx, z = j * r * 1.5f * 1.155f;
                    float h = Rnd.Range(0.6f, 3.2f) * (1.25f - 0.12f * (Math.Abs(i) + Math.Abs(j)));
                    HexPrism(m, new Vector3(x, -0.3f, z), Vector3.up, r * 0.97f, h, 0, M.PI / 6, 0.15f, 1);
                }
            return m;
        }

        /// <summary>A cluster of pointed crystals radiating from the base. aux = 0 at the base, 1 at the tips.</summary>
        public static MeshBuilder Crystals(int sd)
        {
            Rnd.Seed(320 + sd);
            var m = new MeshBuilder();
            int n = 6 + (int)(Rnd.Next() * 5);
            for (int i = 0; i < n; i++)
            {
                var axis = new Vector3(Rnd.Range(-0.7f, 0.7f), 1, Rnd.Range(-0.7f, 0.7f));
                float h = Rnd.Range(0.4f, 1.4f) * (i == 0 ? 1.4f : 1), rad = Rnd.Range(0.06f, 0.14f) * (i == 0 ? 1.4f : 1);
                HexPrism(m, new Vector3(Rnd.Range(-0.15f, 0.15f), -0.05f, Rnd.Range(-0.15f, 0.15f)), axis, rad, h, rad * 2.2f, Rnd.Next() * 3, 0.1f, 0.75f);
            }
            return m;
        }
    }
}
