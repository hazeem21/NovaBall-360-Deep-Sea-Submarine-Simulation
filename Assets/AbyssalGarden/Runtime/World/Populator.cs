// Dresses the terrain. The sunlit garden is a port of the original world.js (kelp columns, ground cover, sponges,
// coral, rocks, set pieces, bubbles, fish and mantas); the deep zones are in Populator.Deep.cs.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace AbyssalGarden
{
    public sealed partial class Populator
    {
        readonly DensityField F;
        readonly WorldContent W;
        readonly Vector3[] wp, wn;      // all terrain vertices + normals
        readonly int[] shallow;         // vertex ids above Layout.DeepY
        readonly List<int>[] zoneVerts; // vertex ids per deep zone (twilight, midnight, abyss, hadal)
        readonly List<Vector3> flyPts = new List<Vector3>();
        readonly float[][] poses;
        readonly List<float> fl = new List<float>();
        int nth;

        public Populator(DensityField f, WorldContent w, Vector3[] pos, Vector3[] nrm)
        {
            F = f; W = w; wp = pos; wn = nrm;
            var sh = new List<int>();
            zoneVerts = new[] { new List<int>(), new List<int>(), new List<int>(), new List<int>() };
            for (int i = 0; i < wp.Length; i++)
            {
                float y = wp[i].y;
                if (y >= Layout.DeepY) sh.Add(i);
                else if (y >= -160) zoneVerts[0].Add(i);
                else if (y >= -300) zoneVerts[1].Add(i);
                else if (y >= -421) zoneVerts[2].Add(i);
                else zoneVerts[3].Add(i);
            }
            shallow = sh.ToArray();
            poses = new float[Layout.Poses.Length][];
            for (int i = 0; i < poses.Length; i++) poses[i] = (float[])Layout.Poses[i].Clone();
            BuildFlyPoints();
        }

        // ---------------------------------------------------------------- helpers
        static float rnd() => Rnd.Next();
        static float rr(float a, float b) => Rnd.Range(a, b);
        static int ri(int n) => (int)(Rnd.Next() * n);
        static float fract(float x) => x - Mathf.Floor(x);

        int PickShallow() => shallow[ri(shallow.Length)];

        void Leaf(CellList L, float x, float y, float z, float len, float yaw, float tilt, float wid, float hA, int type, float s1, float s2, float bend)
        {
            if (WorldContent.Keep != null && !WorldContent.Keep(x, y, z)) return;
            if (type == LeafType.Stem || (nth++ % W.Thin) == 0)
            {
                var l = L.At(x, y, z);
                l.Add(x); l.Add(y); l.Add(z); l.Add(len); l.Add(yaw); l.Add(tilt); l.Add(type == LeafType.Stem ? wid : wid * (1 + W.Lv / 2f)); l.Add(hA);
                l.Add(type); l.Add(s1); l.Add(s2); l.Add(bend);
            }
        }
        void Glint(float x, float y, float z, float hA, float seed, float pal, float size, float self = 0)
        {
            if ((nth++ % W.Thin) == 0) WorldContent.Push8(W.Glints, x, y, z, hA, seed, pal, size, self);
        }
        void Solid(int mesh, float x, float y, float z, float sc, Quaternion q, int mat, float seed, float ts = 1, float bob = 0)
        {
            var l = mesh > 3 && mesh < 10 ? W.Props[mesh - 4].At(x, y, z) : W.SolidList(mesh);
            WorldContent.Push12(l, x, y, z, sc, q, mat, seed, ts, bob);
        }
        static void Prop(CellList c, float x, float y, float z, float sc, Quaternion q, int mat, float seed, float ts = 1, float bob = 0)
            => WorldContent.Push12(c.At(x, y, z), x, y, z, sc, q, mat, seed, ts, bob);

        Vector2 Rel(int i, float f, float r)
        {
            var p = poses[i]; float fx = p[3] - p[0], fz = p[5] - p[2]; float l = M.Hypot(fx, fz); fx /= l; fz /= l;
            return new Vector2(p[0] + fx * f - fz * r, p[2] + fz * f + fx * r);
        }
        Vector3 Grad(float x, float y, float z) => F.Grad(x, y, z);
        float Dw(float x, float y, float z) => F.Sample(x, y, z);

        /// <summary>March from outside along -n onto the rock surface: returns position + normal, or null.</summary>
        bool Snap(float x, float y, float z, Vector3 n, out Vector3 p, out Vector3 pn)
        {
            float px = x + n.x * 2.5f, py = y + n.y * 2.5f, pz = z + n.z * 2.5f, prev = Dw(px, py, pz);
            p = default; pn = default;
            if (prev > 0) return false;
            for (int i = 0; i < 24; i++)
            {
                float qx = px - n.x * 0.25f, qy = py - n.y * 0.25f, qz = pz - n.z * 0.25f, d = Dw(qx, qy, qz);
                if (d > 0) { float t = prev / (prev - d); p = new Vector3(M.Mix(px, qx, t), M.Mix(py, qy, t), M.Mix(pz, qz, t)); pn = Grad(p.x, p.y, p.z); return true; }
                px = qx; py = qy; pz = qz; prev = d;
            }
            return false;
        }
        static void Tangent(Vector3 n, out Vector3 t1, out Vector3 t2)
        {
            Vector3 t = Mathf.Abs(n.y) < 0.9f ? new Vector3(n.z, 0, -n.x) : new Vector3(1, 0, 0);
            t = t.normalized;
            t1 = t; t2 = new Vector3(n.y * t.z - n.z * t.y, n.z * t.x - n.x * t.z, n.x * t.y - n.y * t.x);
        }
        // the fly path's points bucketed in an 8 m grid, so NearFly checks only the neighbouring cells
        const float FG = 8; const int FGX = 86, FGZ = 51;
        List<Vector3>[] flyGrid;
        bool NearFly(float x, float y, float z, float r) => NearFly(x, y, z, r, false);
        bool NearFly(float x, float y, float z, float r, bool anyHeight)
        {
            if (flyGrid == null)
            {
                flyGrid = new List<Vector3>[FGX * FGZ];
                foreach (var p in flyPts)
                {
                    int gx = Mathf.Clamp(M.Floor((p.x - Layout.OX) / FG), 0, FGX - 1), gz = Mathf.Clamp(M.Floor((p.z - Layout.OZ) / FG), 0, FGZ - 1);
                    (flyGrid[gx + FGX * gz] ??= new List<Vector3>()).Add(p);
                }
            }
            int x0 = Mathf.Clamp(M.Floor((x - r - Layout.OX) / FG), 0, FGX - 1), x1 = Mathf.Clamp(M.Floor((x + r - Layout.OX) / FG), 0, FGX - 1);
            int z0 = Mathf.Clamp(M.Floor((z - r - Layout.OZ) / FG), 0, FGZ - 1), z1 = Mathf.Clamp(M.Floor((z + r - Layout.OZ) / FG), 0, FGZ - 1);
            for (int gz = z0; gz <= z1; gz++)
                for (int gx = x0; gx <= x1; gx++)
                {
                    var l = flyGrid[gx + FGX * gz]; if (l == null) continue;
                    foreach (var p in l) if (M.Hypot(x - p.x, z - p.z) < r && (anyHeight || (y < p.y + 3 && y > p.y - 13))) return true;
                }
            return false;
        }
        bool NearPose(float x, float z, float r = 3)
        {
            foreach (var p in poses) if (M.Hypot(x - p[0], z - p[2]) < r) return true;
            return false;
        }
        /// <summary>Lowest floor at (x, z) that is still in the garden layer (the shelf, not the shaft below).</summary>
        public float GroundY(float x, float z, float minY = -60)
        {
            F.FloorsAt(x, z, fl);
            for (int i = fl.Count - 2; i >= 0; i -= 2) if (fl[i] > minY) return fl[i];
            return fl.Count > 0 ? fl[fl.Count - 2] : -45;
        }

        void BuildFlyPoints()
        {
            // Catmull-Rom over the original camera path; the populator keeps this corridor clear
            var fly = Layout.Fly; int n = fly.Length / 6;
            for (int k = 0; k <= 1200; k++)
            {
                float s = k / 1200f * (n - 1); int i = Mathf.Min((int)s, n - 2); float u = s - i;
                int i0 = Mathf.Max(i - 1, 0) * 6, i1 = i * 6, i2 = (i + 1) * 6, i3 = Mathf.Min(i + 2, n - 1) * 6;
                var p = new Vector3();
                for (int o = 0; o < 3; o++)
                {
                    float a = fly[i0 + o], b = fly[i1 + o], c = fly[i2 + o], d = fly[i3 + o];
                    p[o] = 0.5f * (2 * b + (c - a) * u + (2 * a - 5 * b + 4 * c - d) * u * u + (3 * b - a - 3 * c + d) * u * u * u);
                }
                flyPts.Add(p);
            }
            foreach (var p in poses) flyPts.Add(new Vector3(p[0], -40, p[2]));
        }

        void KelpFootprint(float x, float y, float z, float H)
        {
            if (WorldContent.Keep != null && !WorldContent.Keep(x, y, z)) return;
            int hx = Mathf.RoundToInt((x - WorldContent.VolMin.x) / WorldContent.VCell), hz = Mathf.RoundToInt((z - WorldContent.VolMin.z) / WorldContent.VCell);
            if (hx <= 0 || hz <= 0 || hx >= WorldContent.VX - 1 || hz >= WorldContent.VZ - 1) return;
            int y0 = M.Floor((y - WorldContent.VolMin.y) / WorldContent.VCell), y1 = M.Floor((y + H - WorldContent.VolMin.y) / WorldContent.VCell);
            for (int hy = Math.Max(y0, 0); hy <= Math.Min(y1, WorldContent.VY - 1); hy++)
                W.KelpAbs[hx + WorldContent.VX * (hy + WorldContent.VY * hz)] += 0.28f;
        }

        // ---------------------------------------------------------------- the sunlit garden
        public void Garden()
        {
            // --- kelp columns
            void Column(float x, float y, float z, float H, int kind, float dens)
            {
                int strands = 2 + (rnd() < 0.6f ? 1 : 0) + (rnd() < 0.3f ? 1 : 0);
                float ph = rnd() * M.TAU, tw = rr(0.1f, 0.28f), sr = rr(0.2f, 0.55f), sc = rr(0.75f, 1.25f);
                float la = rnd() * M.TAU, lm = rr(0, 0.11f), full = rr(0.55f, 1.3f) * dens;
                Vector3 Stem(int s, float h)
                {
                    float a = ph + s * M.TAU / strands + h * tw, r = sr * (1 - 0.6f * h / H), ln = lm * h * h / H;
                    return new Vector3(x + M.Cos(a) * r + M.Cos(la) * ln, z + M.Sin(a) * r + M.Sin(la) * ln, a);
                }
                for (int s = 0; s < strands; s++)
                    for (float h = 0; h < H - 1; h += 1.7f) { var p = Stem(s, h); Leaf(W.LeavesBig, p.x, y + h, p.y, 2.1f, p.z + M.PI / 2, 0.1f, 0.17f, h, LeafType.Stem, rnd(), rnd(), 0.3f); }
                int n = M.Floor(H * 30 * full);
                for (int i = 0; i < n; i++)
                {
                    float t = M.Pow(rnd(), 0.9f), h = t * H; var p = Stem(ri(strands), h);
                    float L = ((0.55f + 0.75f * rnd() * rnd()) * (1 - 0.5f * t * t) * sc + 0.25f) * (kind == 1 ? 1.25f : 1.15f);
                    float tilt = M.Mix(rr(0.4f, 1.0f), rr(0.15f, 0.45f), t);
                    int type = kind == 1 ? (rnd() < 0.8f ? 3 : 4) : kind == 2 ? (rnd() < 0.5f ? 4 : 0) : 0;
                    float yaw = rnd() * M.TAU;
                    float wid = L * (kind == 1 ? rr(0.09f, 0.13f) : rr(0.15f, 0.21f)) + 0.03f;
                    float s1 = rnd(), s2 = rnd(), bend = rr(0.38f, 0.95f);
                    Leaf(W.LeavesBig, p.x, y + h, p.y, L, yaw, tilt, wid, h, type, s1, s2, bend);
                }
                for (int i = M.Floor(H * (kind == 1 ? 16 : 13)); i > 0; i--)
                {
                    float h = rnd() * H, a = rnd() * M.TAU, r = rr(0.15f, 0.8f) * (1 - 0.5f * h / H), ln = lm * h * h / H;
                    float s0 = rnd(), pal = kind == 1 ? rnd() : rnd() * 0.6f, sz = rr(0.018f, 0.05f);
                    Glint(x + M.Cos(a) * r + M.Cos(la) * ln, y + h, z + M.Sin(a) * r + M.Sin(la) * ln, h, s0, pal, sz, 0);
                }
                KelpFootprint(x, y, z, H);
            }
            float[] KELPZ =
            {
                -32, -5, 13, 0.85f, 0, -86, 46, 1, 72, -26, 27, 0.9f, -60, -4, 11, 0.8f, 0, -36, 12, 0.55f, -17, -8, 6, 0.8f, 15, -8, 6, 0.8f, -4, 120, 20, 0.4f, -45, -63, 15, 0.9f,
                62, -26, 12, 0.9f, -100, 70, 30, 0.8f, 100, 60, 30, 0.8f, -95, -90, 32, 0.8f, 105, -85, 30, 0.7f,
                // the shelf around the Blue Hole
                175, 22, 16, 0.75f, 252, -118, 20, 0.8f, 352, 116, 22, 0.7f, 248, 118, 18, 0.8f, 360, -112, 20, 0.75f, 420, 30, 18, 0.7f,
            };
            float[] NOKELP = { -5, -106.5f, 8, 4.6f, -109.4f, 10, 14.2f, -112.3f, 12, -26, -100, 6, -20.5f, -101.7f, 4.5f, -14.8f, -104.5f, 6, -7.5f, -107.8f, 7, 4, 112, 11, 2, 4, 15, 42, 22, 12, 6, 78, 19, -58, -16, 8, 9, -66, 9, 8, -76, 8 };
            float KelpDens(float x, float z)
            {
                for (int i = 0; i < NOKELP.Length; i += 3) if (M.Hypot(x - NOKELP[i], z - NOKELP[i + 1]) < NOKELP[i + 2]) return 0;
                float d = M.SS(0.52f, 0.64f, Noise.Fbm(x * 0.022f, 4, z * 0.022f, 3)) * 0.5f;
                for (int i = 0; i < KELPZ.Length; i += 4) d = Math.Max(d, KELPZ[i + 3] * M.SS(KELPZ[i + 2], KELPZ[i + 2] * 0.75f, M.Hypot(x - KELPZ[i], z - KELPZ[i + 1])));
                return d;
            }
            var occ = new HashSet<long>();
            var cand = new List<int>();
            void TryColumn(float x, float z, int kind, bool force, float dens = 1)
            {
                long key = M.Floor(x / 2.3f) * 4096L + M.Floor(z / 2.3f);
                if (occ.Contains(key)) return;
                F.FloorsAt(x, z, fl); cand.Clear();
                for (int i = 0; i < fl.Count; i += 2) if (fl[i + 1] > 9 && fl[i] > Layout.DeepY + 4) cand.Add(i);
                if (cand.Count == 0) return;
                int ci = cand[ri(cand.Count)]; float y = fl[ci], room = fl[ci + 1];
                if (Grad(x, y, z).y < 0.55f) return;
                if (!force && NearFly(x, 0, z, 5, true)) return;
                occ.Add(key);
                Column(x, y - 0.3f, z, Math.Min(room - rr(0.8f, 5), force ? rr(30, 42) : rr(15, 40)), kind, dens);
            }
            Rnd.Seed(1);
            var hand = new List<float[]>();
            void H(Vector2 p, int kind, float dens = 1) => hand.Add(new[] { p.x, p.y, kind, dens });
            H(Rel(0, 11, -8.5f), 0); H(Rel(0, 16, -10.5f), 0); H(Rel(0, 21, -9), 0); H(Rel(0, 9, 7), 0); H(Rel(0, 14, 9.5f), 0); H(Rel(0, 19, 8), 0); H(Rel(0, 26, 6), 0);
            H(Rel(5, 6.5f, 5.2f), 1); H(Rel(5, 12, 7), 1); H(Rel(5, 15, -8), 0); H(Rel(5, 22, -5), 1); H(Rel(3, 12, -5.5f), 0); H(Rel(3, 16, 5.5f), 0); H(Rel(3, 20, -4.5f), 0); H(Rel(3, 25, 6), 0); H(Rel(3, 13, 8), 0); H(Rel(3, 30, -7), 0);
            H(new Vector2(24, 62), 1); H(new Vector2(-6, 96), 1); H(new Vector2(20, 96), 2); H(new Vector2(-10, 70), 0); H(new Vector2(16, 52), 1);
            H(Rel(4, 15, -9), 0, 1.2f); H(Rel(4, 19, -13), 0, 1.2f); H(Rel(4, 23, -8.5f), 0, 1.2f); H(Rel(4, 25, -15), 0, 1.2f);
            H(Rel(4, 25, 0.5f), 2, 1.2f); H(Rel(4, 27, -3), 2, 1.2f); H(Rel(4, 28, 3.5f), 2, 1.2f); H(Rel(4, 31, 0), 0, 1.3f); H(Rel(4, 33, -5), 0, 1.3f); H(Rel(4, 33, 5), 0, 1.3f); H(Rel(4, 21, 9), 0, 1.2f); H(Rel(4, 27, 11), 0, 1.2f);
            H(Rel(2, 6.5f, -5.5f), 0, 1.5f); H(Rel(2, 9.5f, -8), 0, 1.3f); H(Rel(2, 8, 6), 0, 1.4f); H(Rel(2, 12, 3.6f), 0, 1.3f); H(Rel(2, 17, -2.5f), 0, 1.2f); H(Rel(2, 21, 4), 0, 1.2f); H(Rel(2, 12, -4.5f), 2, 1.2f); H(Rel(2, 27, -9), 0, 1.2f); H(Rel(2, 30, 8.5f), 0, 1.2f); H(Rel(2, 37, -3), 0, 1.1f);
            H(Rel(2, 13.5f, 6.5f), 0, 1.3f); H(Rel(2, 14.5f, -7), 0, 1.3f); H(Rel(2, 6.5f, 6.5f), 0, 1.3f); H(Rel(2, 9, -8), 2, 1.3f);
            foreach (var p in hand) TryColumn(p[0], p[1], (int)p[2], true, p[3]);
            // random columns across the garden
            Rnd.Seed(2);
            for (int i = 0; i < 15000; i++)
            {
                float a = rnd() * M.TAU, r = M.Sqrt(rnd()) * 170, x = M.Cos(a) * r, z = M.Sin(a) * r;
                if (rnd() < KelpDens(x, z)) { int kind = Layout.ZoneP(x, z) > 0.5f && rnd() < 0.5f ? 1 : rnd() < 0.03f ? 2 : 0; TryColumn(x, z, kind, false); }
            }
            // and across the shelf around the Blue Hole (outside the shaft)
            for (int i = 0; i < 9000; i++)
            {
                float x = rr(130, 470), z = rr(-175, 175);
                if (M.Hypot(x - Layout.PitX, z - Layout.PitZ) < 116 || Density.WorldRadius(x, z) > 160) continue;
                if (rnd() < KelpDens(x, z)) TryColumn(x, z, rnd() < 0.04f ? 2 : 0, false);
            }

            // --- clusters of ribbon leaves on the ground
            void Cluster(float x, float y, float z, int n, int type, float lmin, float lmax, float wmin, float wmax, float tmax, float sway)
            {
                for (int i = 0; i < n; i++)
                {
                    float a = rnd() * M.TAU, r = rnd() * 0.5f, L = rr(lmin, lmax);
                    float tilt = rr(0.05f, tmax), wid = rr(wmin, wmax), s1 = rnd(), s2 = rnd(), bend = rr(0.3f, 0.8f);
                    Leaf(W.LeavesBig, x + M.Cos(a) * r, y - 0.15f, z + M.Sin(a) * r, L, a, tilt, wid, sway, type, s1, s2, bend);
                }
            }
            float[] HOT = { 0, 5, 30, 42, 30, 24, 6, 82, 34, -58, 10, 24, 4, -88, 30, -36, 44, 18, -46, -60, 20 };
            float Hot(float x, float z) { float h = 0.4f; for (int i = 0; i < HOT.Length; i += 3) h = Math.Max(h, M.SS(HOT[i + 2], HOT[i + 2] * 0.4f, M.Hypot(x - HOT[i], z - HOT[i + 1]))); return h; }
            Rnd.Seed(3);
            for (int i = 0; i < 40000; i++)
            {
                int k = PickShallow(); float x = wp[k].x, y = wp[k].y, z = wp[k].z, ny = wn[k].y;
                if (Density.WorldRadius(x, z) > 172 || y > -6 || y < -58) continue;
                float h = Hot(x, z), zp = Layout.ZoneP(x, z), u = rnd();
                if (NearFly(x, y, z, 4) || M.Hypot(x + 1, z - 2) < 9 || NearPose(x, z, 8)) continue;
                if (ny > 0.75f && u < 0.10f * h) { int n = 8 + (int)(rnd() * 14); Cluster(x, y, z, n, 2, 1.0f, 3.0f, 0.13f, 0.26f, 0.6f, 2.5f); }
                else if (ny > 0.6f && u < 0.10f * h + 0.07f * Math.Max(zp, h * 0.4f)) { int n = 10 + (int)(rnd() * 18); int t = rnd() < 0.8f ? 3 : 4; Cluster(x, y, z, n, t, 0.9f, 2.6f, 0.14f, 0.28f, 0.9f, 1.5f); }
                else if (ny < -0.35f && u < 0.5f * Math.Max(zp, 0.2f))
                { // hanging fronds
                    int n = 12 + (int)(rnd() * 20);
                    for (int j = 0; j < n; j++)
                    {
                        float ox = rr(-0.6f, 0.6f), oz = rr(-0.6f, 0.6f), L = rr(0.8f, 3.2f), yaw = rnd() * M.TAU, tilt = M.PI - rr(0, 0.4f), wid = rr(0.08f, 0.18f);
                        int t = zp > 0.3f || rnd() < 0.5f ? 6 : 0;
                        float s1 = rnd(), s2 = rnd(), bend = rr(0.3f, 0.6f);
                        Leaf(W.LeavesBig, x + ox, y + 0.2f, z + oz, L, yaw, tilt, wid, 0, t, s1, s2, bend);
                    }
                }
                else if (ny > -0.2f && ny < 0.8f && u < 0.07f)
                { // wall tufts
                    float yaw0 = M.Atan2(wn[k].z, wn[k].x); int n = 5 + (int)(rnd() * 7);
                    for (int j = 0; j < n; j++)
                    {
                        float L = rr(0.5f, 1.4f), yaw = yaw0 + rr(-0.9f, 0.9f), tilt = rr(0.3f, 1.1f), wid = rr(0.06f, 0.12f);
                        int t = zp > 0.4f && rnd() < 0.6f ? 3 : 0;
                        float s1 = rnd(), s2 = rnd(), bend = rr(0.2f, 0.6f);
                        Leaf(W.LeavesBig, x, y, z, L, yaw, tilt, wid, 0.5f, t, s1, s2, bend);
                    }
                }
            }
            // --- ground cover: dense carpets of small tufts in the magenta patches
            Rnd.Seed(4);
            var Mg = Layout.Magenta;
            for (int pi = 0; pi < Mg.Length; pi += 3)
                for (float i = Mg[pi + 2] * Mg[pi + 2] * M.PI * 45; i > 0; i--)
                {
                    float a = rnd() * M.TAU, r = M.Sqrt(rnd()) * Mg[pi + 2], x = Mg[pi] + M.Cos(a) * r, z = Mg[pi + 1] + M.Sin(a) * r;
                    if (rnd() > Layout.MagAt(x, z) + 0.12f || NearPose(x, z)) continue;
                    F.FloorsAt(x, z, fl); if (fl.Count == 0) continue;
                    float y = fl[fl.Count - 2]; if (y < -60 || Grad(x, y, z).y < 0.7f) continue;
                    int nl = 2 + ri(3); float yw = rnd() * M.TAU;
                    for (int j = 0; j < nl; j++) { float L = rr(0.08f, 0.26f), yaw = yw + j * M.TAU / nl + rr(-0.4f, 0.4f), tilt = rr(0.15f, 0.85f), wid = rr(0.035f, 0.07f), s1 = rnd(), s2 = rnd(), bend = rr(0.3f, 0.7f); Leaf(W.LeavesSmall, x, y - 0.03f, z, L, yaw, tilt, wid, 0, 5, s1, s2, bend); }
                    if (rnd() < 0.3f) for (int j = 0; j < 2; j++) { float ox = rr(-0.2f, 0.2f), oz = rr(-0.2f, 0.2f), L = rr(0.2f, 0.55f), yaw = rnd() * M.TAU, tilt = rr(0.05f, 0.6f), wid = rr(0.03f, 0.06f), s1 = rnd(), s2 = rnd(), bend = rr(0.3f, 0.8f); Leaf(W.LeavesSmall, x + ox, y - 0.04f, z + oz, L, yaw, tilt, wid, 0, 7, s1, s2, bend); }
                    if (rnd() < 0.3f) { float gy = y + rr(0.08f, 0.22f), s0 = rnd(), pal = 0.82f + rnd() * 0.18f, sz = rr(0.01f, 0.02f); Glint(x, gy, z, 0, s0, pal, sz, 0); }
                }
            Rnd.Seed(5);
            for (int i = 0; i < 620000; i++)
            {
                int k = PickShallow(); float ny = wn[k].y;
                if (ny < 0.72f) continue;
                float x = wp[k].x + rr(-0.6f, 0.6f), z = wp[k].z + rr(-0.6f, 0.6f), y = wp[k].y;
                if (M.Hypot(x, z) > 170 || y < -60 || NearPose(x, z)) continue;
                float m = Layout.MagAt(x, z), zp = Layout.ZoneP(x, z), u = rnd();
                if (m > 0.3f && u < m * 0.9f)
                    for (int j = 0; j < 4; j++) { float ox = rr(-0.1f, 0.1f), oz = rr(-0.1f, 0.1f), L = rr(0.12f, 0.34f), yaw = rnd() * M.TAU, tilt = rr(0.05f, 0.75f), wid = rr(0.04f, 0.08f), s1 = rnd(), s2 = rnd(), bend = rr(0.3f, 0.7f); Leaf(W.LeavesSmall, x + ox, y - 0.05f, z + oz, L, yaw, tilt, wid, 0, 5, s1, s2, bend); }
                else if (u < m * 0.9f + 0.5f * Math.Max(zp, Hot(x, z)) * M.SS(0.42f, 0.6f, Noise.Fbm(x * 0.09f, 9, z * 0.09f, 2)))
                    for (int j = 0; j < 3; j++) { float ox = rr(-0.1f, 0.1f), oz = rr(-0.1f, 0.1f), L = rr(0.25f, 0.7f), yaw = rnd() * M.TAU, tilt = rr(0.1f, 0.8f), wid = rr(0.05f, 0.1f), s1 = rnd(), s2 = rnd(), bend = rr(0.3f, 0.8f); Leaf(W.LeavesSmall, x + ox, y - 0.05f, z + oz, L, yaw, tilt, wid, 0, 7, s1, s2, bend); }
            }

            // --- sponges and coral (clustered on rock)
            var spots = new List<Vector3>();
            float[] ZS = { -58, 8, 30, 1, 0, 0, 30, 0.7f, 6, 84, 36, 0.9f, 4, -88, 22, 0.6f, 44, 20, 24, 0.5f };
            float Zw(float x, float z) { float h = 0.45f; for (int i = 0; i < ZS.Length; i += 4) h = Math.Max(h, ZS[i + 3] * M.SS(ZS[i + 2], ZS[i + 2] * 0.4f, M.Hypot(x - ZS[i], z - ZS[i + 1]))); return h; }
            Rnd.Seed(6);
            for (int i = 0; i < 13000; i++)
            {
                int k = PickShallow(); float x = wp[k].x, y = wp[k].y, z = wp[k].z;
                if (M.Hypot(x, z) > 170 || y > -8 || wn[k].y < -0.15f || rnd() > Zw(x, z) || NearFly(x, y, z, 3)) continue;
                Vector3 n0 = wn[k]; Tangent(n0, out var t1, out var t2);
                bool coral = wn[k].y > 0.85f || rnd() < 0.35f; int cnt = coral ? 2 + (int)(rnd() * 5) : 3 + (int)(rnd() * 9); float sd = rnd();
                for (int j = 0; j < cnt; j++)
                {
                    float a = rr(-1, 1) * (0.5f + cnt * 0.13f), b = rr(-1, 1) * (0.5f + cnt * 0.13f);
                    if (!Snap(x + t1.x * a + t2.x * b, y + t1.y * a + t2.y * b, z + t1.z * a + t2.z * b, n0, out var sp, out var sn)) continue;
                    float ux = sn.x, uy = sn.y + (coral ? 0.9f : 1.1f), uz = sn.z; float l = M.Hypot(ux, uy, uz); ux /= l; uy /= l; uz /= l;
                    var q = M.QMul(M.QFromY(ux, uy, uz), M.QAxis(0, 1, 0, rnd() * M.TAU));
                    float sc = coral ? rr(0.5f, 1.5f) : rr(0.35f, 0.9f) * (rnd() < 0.1f ? 1.6f : 1);
                    int mesh = coral ? 7 + ri(3) : 4 + ri(3);
                    Solid(mesh, sp.x - ux * 0.12f * sc, sp.y - uy * 0.12f * sc, sp.z - uz * 0.12f * sc, sc, q, coral ? Mat.Coral : Mat.Sponge, fract(sd + rr(-0.03f, 0.03f)), 1, 0);
                }
                if (!coral && rnd() < 0.3f) spots.Add(new Vector3(x + n0.x, y + n0.y + 0.5f, z + n0.z));
            }
            // dense sponge / coral gardens: x, z, radius, count
            Rnd.Seed(7);
            float[] GARD = { -68, -6, 9, 260, -66, 6, 7, 160, 16, 72, 7, 200, -6, 74, 6, 120, -13, -2, 6, 80, 8, -88, 8, 160, 44, 12, 7, 120, -62, 22, 6, 140, -47, 40, 6, 140, -30, 47, 6, 120, -12, 48, 5, 100, 14, 28, 6, 140, 28, 45, 6, 120, -36, -76, 6, 130, -49, -58, 6, 130, -58, -38, 6, 120 };
            for (int g = 0; g < GARD.Length; g += 4)
            {
                int made = 0;
                for (int i = 0; i < 400000 && made < GARD[g + 3]; i++)
                {
                    int k = PickShallow(); float x = wp[k].x, y = wp[k].y, z = wp[k].z;
                    if (M.Hypot(x - GARD[g], z - GARD[g + 1]) > GARD[g + 2] || y > -14 || wn[k].y < -0.1f || NearFly(x, y, z, 2.2f)) continue;
                    made++;
                    bool coral = wn[k].y > 0.85f || rnd() < 0.3f; float nx = wn[k].x, ny = wn[k].y + (coral ? 0.9f : 1.1f), nz = wn[k].z, l = M.Hypot(nx, ny, nz);
                    float sc = coral ? rr(0.5f, 1.4f) : rr(0.35f, 0.9f) * (rnd() < 0.15f ? 1.7f : 1);
                    int mesh = coral ? 7 + ri(3) : 4 + ri(3);
                    var q = M.QMul(M.QFromY(nx / l, ny / l, nz / l), M.QAxis(0, 1, 0, rnd() * M.TAU));
                    Solid(mesh, x - nx / l * 0.1f * sc, y - ny / l * 0.1f * sc, z - nz / l * 0.1f * sc, sc, q, coral ? Mat.Coral : Mat.Sponge, rnd(), 1, 0);
                }
            }
            // --- rocks: floating boulder clusters + scattered ground rocks
            var BOULD = new List<float[]>
            {
                new[] { -11, -11, -105, 14, 5f }, new[] { -56, -19, -18, 18, 6f }, new[] { 10, -13, -88, 22, 7f }, new[] { 24, -15, -24, 22, 7f }, new[] { -18, -12, 4, 14, 6f }, new[] { 30, -14, 30, 16, 6f },
                new[] { 36, -12, -70, 22, 8f }, new[] { -30, -13, -84, 16, 7f }, new[] { -58, -14, 0, 14, 6f }, new[] { 19, -13, 98, 18, 6f }, new[] { 62, -9, 34, 14, 6f },
                new[] { 232, -16, -64, 16, 7f }, new[] { 372, -14, 70, 18, 7f }, new[] { 196, -12, 30, 14, 6f },
            };
            Rnd.Seed(8);
            for (int i = 0; i < 9; i++) { float a = rnd() * M.TAU, r = rr(60, 150); BOULD.Add(new[] { M.Cos(a) * r, rr(-20, -9), M.Sin(a) * r, 10 + (int)(rnd() * 12), rr(5, 9) }); }
            foreach (var b in BOULD)
                for (int i = 0; i < b[3]; i++)
                {
                    float sc = rnd() < 0.12f ? rr(1.8f, 3.2f) : rr(0.35f, 1.5f);
                    float x = b[0] + rr(-1, 1) * b[4], y = b[1] + rr(-1, 1) * b[4] * 0.6f, z = b[2] + rr(-1, 1) * b[4];
                    if (Dw(x, y, z) > -sc) continue;
                    float bob = rr(0.12f, 0.4f), sd = rnd();
                    int mesh = ri(4); var q = M.QRand();
                    Solid(mesh, x, Math.Min(y, -2 - sc), z, sc, q, Mat.Rock, sd, 1, bob);
                    if (sc > 1.1f)
                        for (int j = 0; j < 7; j++)
                        {
                            int m2 = ri(4); float ox = rr(-1.6f, 1.6f) * sc, oy = rr(-1.4f, 1) * sc, oz = rr(-1.6f, 1.6f) * sc, s2 = rr(0.1f, 0.35f); var q2 = M.QRand();
                            Solid(m2, x + ox, Math.Min(y, -2 - sc) + oy, z + oz, s2, q2, Mat.Rock, sd, 1, bob);
                        }
                }
            Rnd.Seed(9);
            for (int i = 0; i < 2600; i++)
            {
                int k = PickShallow(); if (wn[k].y < 0.7f || M.Hypot(wp[k].x, wp[k].z) > 170 || wp[k].y < -60 || NearFly(wp[k].x, wp[k].y, wp[k].z, 6)) continue;
                float sc = rr(0.25f, 1.3f) * (rnd() < 0.1f ? 2 : 1);
                int mesh = ri(4); var q = M.QRand();
                Solid(mesh, wp[k].x, wp[k].y + sc * 0.2f, wp[k].z, sc, q, Mat.Rock, rnd(), 1, 0);
            }
            Rnd.Seed(10);
            for (int i = 0; i < 60000; i++)
            {
                int k = PickShallow(); float x = wp[k].x, y = wp[k].y, z = wp[k].z, ny = wn[k].y;
                if (Density.WorldRadius(x, z) > 172 || y > -3 || (ny > 0.8f && rnd() < 0.6f) || NearFly(x, y, z, 3.5f)) continue;
                float sc = (0.35f + 2.1f * M.Pow(rnd(), 2.6f)) * (ny > 0.8f ? 0.5f : 1); var q = M.QRand();
                int ci = (sc > 1.15f ? 3 : 0) + ri(3);
                WorldContent.Push12(W.Chunks[ci].At(x, y, z), x - wn[k].x * sc * 0.3f, y - ny * sc * 0.3f, z - wn[k].z * sc * 0.3f, sc, q, Mat.Rock, rnd(), sc > 1.15f ? 0 : 96, 0);
            }
            Rnd.Seed(11);
            for (int i = 0; i < 170000; i++)
            { // pebbles and rubble on the sea floor
                int k = PickShallow(); float x = wp[k].x + rr(-0.6f, 0.6f), z = wp[k].z + rr(-0.6f, 0.6f), y = wp[k].y;
                if (wn[k].y < 0.8f || Density.WorldRadius(x, z) > 170 || NearFly(x, y, z, 1.3f)) continue;
                float sc = 0.05f + 0.3f * M.Pow(rnd(), 2); var q = M.QRand(); float sd = rnd();
                if ((nth++ % W.Thin) == 0) WorldContent.Push12(W.Chunks[6].At(x, y, z), x, y - sc * 0.25f, z, sc, q, Mat.Rock, sd, 44, 0);
            }
            // --- set pieces
            Solid(10, -5, GroundY(-5, -4) - 0.6f, -4, 1, M.QMul(M.QAxis(0, 1, 0, 1.2f), M.QMul(M.QAxis(0, 0, 1, 0.16f), M.QAxis(1, 0, 0, -0.3f))), Mat.Fluke, 0.3f, 1, 0);       // whale fluke
            Solid(11, 59.5f, -23, 6, 1, M.QMul(M.QAxis(0, 1, 0, -M.PI / 2), M.QMul(M.QAxis(0, 0, 1, -0.1f), M.QAxis(1, 0, 0, 0.32f))), Mat.Wood, 0.5f, 1, 0); // ship hull
            // barrel sponges in front of viewpoint 4, small sponges around the fluke base
            Rnd.Seed(12);
            float[] BS = { 7, 3.2f, 1.3f, 4, 8.4f, 4.6f, 1.0f, 6, 9.6f, 2.6f, 1.5f, 4, 11, 5, 1.1f, 5, 8, -3.6f, 1.2f, 4, 12.5f, 2, 1.2f, 6, 9, 3.9f, 0.8f, 4 };
            for (int i = 0; i < BS.Length; i += 4)
            {
                var p = Rel(3, BS[i], BS[i + 1]); var c = poses[3];
                float ux = (c[0] - p.x) * 0.07f, uz = (c[2] - p.y) * 0.07f; float l = M.Hypot(ux, 1, uz);
                Solid((int)BS[i + 3], p.x, GroundY(p.x, p.y) - 0.1f, p.y, BS[i + 2], M.QFromY(ux / l, 1 / l, uz / l), Mat.Sponge, rnd(), 1, 0);
            }
            for (int i = 0; i < 9; i++)
            {
                float a = rnd() * M.TAU; float x = -5 + M.Cos(a) * rr(1.2f, 2.6f), z = -4 + M.Sin(a) * rr(1.5f, 4);
                float sc = rr(0.4f, 0.9f); var q = M.QAxis(0, 1, 0, rnd() * 6);
                Solid(6, x, GroundY(x, z) + 0.05f, z, sc, q, Mat.Sponge, rnd(), 1, 0);
            }

            // --- bubbles
            var VENTS = new List<Vector3>();
            float[] VV = { 4, -3, 4.5f, -3.5f, -1, 2, 2, -1, 5.5f, -7, 3, -9, 6, -90, 8, -84, 4, -93, -9, 3, 40, 20, -56, 12, 10, 80, -2, 30, 0, -30, 12, 2, 6, -2, 46, 30, -20, -103, -52, -12, 4, 70, 9, -74, 4, -78, 14, 26, 26, 40, -45, -64, -55, -40, -58, 22, -40, 40, -14, 45, -1, -9, -7, -6, 196, 34, 372, 66, 236, -60 };
            for (int i = 0; i < VV.Length; i += 2) VENTS.Add(new Vector3(VV[i], -44, VV[i + 1]));
            VENTS.Add(new Vector3(5, -35, -86)); VENTS.Add(new Vector3(9, -37, -92));
            Rnd.Seed(13);
            foreach (var s in spots) if (rnd() < 0.28f) VENTS.Add(s);
            foreach (var v in VENTS)
            {
                int n = 90 + (int)(rnd() * 70); float y0 = v.y == -44 ? GroundY(v.x, v.z) : v.y;
                for (int i = 0; i < n; i++)
                {
                    float sz = rnd() < 0.24f ? rr(0.1f, 0.3f) : rr(0.025f, 0.08f);
                    float ox = rr(-0.3f, 0.3f), oz = rr(-0.3f, 0.3f), seed = rnd(), speed = rr(1.1f, 2.4f) * (0.6f + sz * 3), wob = rr(0.05f, 0.16f);
                    WorldContent.Push8(W.Bubbles, v.x + ox, y0, v.z + oz, sz, seed, speed, -y0 - 0.2f, wob);
                }
            }

            // --- fish schools + mantas
            Rnd.Seed(14);
            float[][] SCH =
            {
                new[] { -2, -36, -10, 15, 520, 0.3f, 1, 0.945f }, new[] { 8, -30, -70, 22, 420, 0.32f, -1, -1 }, new[] { 48, -30, 14, 18, 360, 0.3f, 1, -1 }, new[] { -58, -30, -8, 11, 420, 0.28f, -1, 0.3f },
                new[] { 8, -36, 84, 16, 320, 0.28f, 1, -1 }, new[] { -90, -28, -70, 25, 300, 0.3f, 1, -1 }, new[] { 95, -30, 70, 25, 300, 0.3f, -1, -1 }, new[] { 0, -22, 20, 30, 380, 0.34f, -1, -1 },
                new[] { -30, -30, -100, 18, 300, 0.3f, 1, -1 }, new[] { 16, -36, 30, 12, 300, 0.3f, 1, -1 }, new[] { -48, -34, -58, 12, 300, 0.3f, -1, -1 }, new[] { -45, -35, 38, 14, 320, 0.3f, 1, -1 },
                new[] { 230, -30, 90, 20, 300, 0.3f, 1, -1 }, new[] { 360, -28, -90, 22, 300, 0.3f, -1, -1 },
            };
            foreach (var s in SCH)
            {
                float ss = s[7] < 0 ? rnd() : s[7];
                for (int i = 0; i < s[4]; i++) WorldContent.Push8(W.Fish, s[0], s[1], s[2], s[3], rnd(), s[6] * 1.9f / s[3], s[5], ss);
            }
            float[] MANTA = { 1, -28, 3.5f, 14, 3.012f, 0.085f, 3.6f, 0.1f, 49, -31, 24.5f, 5, 0.029f, -0.08f, 3.7f, 0.4f, 0, -14, -80, 34, 0.3f, 0.06f, 5.2f, 0.7f, -50, -18, 20, 26, 5, -0.075f, 3.8f, 0.55f, 10, -16, 86, 26, 2.2f, 0.07f, 4.4f, 0.85f, 20, -11, -20, 46, 4.2f, -0.045f, 5.6f, 0.25f, 300, -22, 0, 120, 1.1f, 0.03f, 5.0f, 0.6f };
            for (int i = 0; i < MANTA.Length; i += 8)
                if (WorldContent.Keep == null || WorldContent.Keep(MANTA[i], MANTA[i + 1], MANTA[i + 2]))
                    for (int j = 0; j < 8; j++) W.Mantas.Add(MANTA[i + j]);

            // --- drifting particles
            W.Snow = new float[9000 * 4];
            for (int i = 0; i < W.Snow.Length; i++) W.Snow[i] = rnd();

            // --- viewpoints 1-6 (y relative to the floor)
            string[] names = { "Kelp Garden", "Shipwreck", "Light Rays", "Sponge Canyon", "Kelp Basin", "Purple Grotto" };
            for (int i = 0; i < poses.Length; i++)
            {
                var p = poses[i]; float gy = GroundY(p[0], p[2]);
                W.ViewPos.Add(new Vector3(p[0], p[1] + gy, p[2])); W.ViewLook.Add(new Vector3(p[3], p[4], p[5])); W.ViewName.Add(names[i]);
            }
        }
    }
}
