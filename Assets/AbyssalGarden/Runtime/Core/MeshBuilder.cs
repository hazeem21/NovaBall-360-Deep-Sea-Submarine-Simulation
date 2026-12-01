// Procedural mesh builder (port of the original Mesh class) plus naive surface nets.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace AbyssalGarden
{
    /// <summary>Thread-safe mesh data: positions, one "aux" value per vertex (stored in uv.x, used for AO /
    /// animation masks) and triangle indices. Call <see cref="ToMesh"/> on the main thread.</summary>
    public sealed class MeshBuilder
    {
        public readonly List<float> P = new List<float>();
        public readonly List<int> I = new List<int>();
        public readonly List<float> Aux = new List<float>();
        public Vector3[] FixedNormals; // optional: normals computed elsewhere (surface nets)

        public int V(float x, float y, float z, float aux = 1)
        {
            P.Add(x); P.Add(y); P.Add(z); Aux.Add(aux);
            return P.Count / 3 - 1;
        }
        public int V(Vector3 p, float aux = 1) => V(p.x, p.y, p.z, aux);
        public int Count => P.Count / 3;
        public void Tri(int a, int b, int c) { I.Add(a); I.Add(b); I.Add(c); }
        public void Quad(int a, int b, int c, int d) { I.Add(a); I.Add(b); I.Add(c); I.Add(a); I.Add(c); I.Add(d); }

        /// <summary>Box-section sweep along a polyline; faces get their own vertices (hard edges).</summary>
        public void Sweep(IList<Vector3> pts, Func<int, float> w, Func<int, float> h, Func<Vector3, int, Vector3> upFn, bool caps = true)
        {
            var rings = new List<int[]>();
            for (int k = 0; k < pts.Count; k++)
            {
                Vector3 p = pts[k], a = pts[Math.Max(k - 1, 0)], b = pts[Math.Min(k + 1, pts.Count - 1)];
                float tx = b.x - a.x, ty = b.y - a.y, tz = b.z - a.z; float tl = M.Hypot(tx, ty, tz); if (tl == 0) tl = 1; tx /= tl; ty /= tl; tz /= tl;
                Vector3 u0 = upFn != null ? upFn(p, k) : Vector3.up;
                float sx = u0.y * tz - u0.z * ty, sy = u0.z * tx - u0.x * tz, sz = u0.x * ty - u0.y * tx; float sl = M.Hypot(sx, sy, sz); if (sl == 0) sl = 1; sx /= sl; sy /= sl; sz /= sl;
                float ux = ty * sz - tz * sy, uy = tz * sx - tx * sz, uz = tx * sy - ty * sx;
                float ww = w(k), hh = h(k);
                var c = new Vector3[4];
                int[,] E = { { -1, -1 }, { 1, -1 }, { 1, 1 }, { -1, 1 } };
                for (int s = 0; s < 4; s++) { float e = E[s, 0], f = E[s, 1]; c[s] = new Vector3(p.x + sx * e * ww / 2 + ux * f * hh / 2, p.y + sy * e * ww / 2 + uy * f * hh / 2, p.z + sz * e * ww / 2 + uz * f * hh / 2); }
                var r = new int[8];
                for (int s = 0; s < 4; s++) { r[s * 2] = V(c[s]); r[s * 2 + 1] = V(c[(s + 1) % 4]); }
                rings.Add(r);
                if (caps && (k == 0 || k == pts.Count - 1))
                {
                    int q0 = V(c[0]), q1 = V(c[1]), q2 = V(c[2]), q3 = V(c[3]);
                    if (k == 0) Quad(q0, q1, q2, q3); else Quad(q3, q2, q1, q0);
                }
            }
            for (int k = 0; k < rings.Count - 1; k++)
                for (int s = 0; s < 4; s++)
                {
                    int a = rings[k][s * 2], b = rings[k][s * 2 + 1], c = rings[k + 1][s * 2 + 1], d = rings[k + 1][s * 2];
                    Quad(a, d, c, b);
                }
        }
        public void Sweep(IList<Vector3> pts, float w, float h, Func<Vector3, int, Vector3> upFn, bool caps = true) => Sweep(pts, _ => w, _ => h, upFn, caps);

        /// <summary>Round tube along a polyline with a radius function.</summary>
        public void Tube(IList<Vector3> pts, Func<int, float> rad, int sides = 6, bool capEnd = true, Func<int, float> auxFn = null)
        {
            var rings = new List<int[]>();
            float ux = 0.31f, uy = 0.9f, uz = 0.3f;
            for (int k = 0; k < pts.Count; k++)
            {
                Vector3 p = pts[k], a = pts[Math.Max(k - 1, 0)], b = pts[Math.Min(k + 1, pts.Count - 1)];
                float tx = b.x - a.x, ty = b.y - a.y, tz = b.z - a.z; float tl = M.Hypot(tx, ty, tz); if (tl == 0) tl = 1; tx /= tl; ty /= tl; tz /= tl;
                float sx = uy * tz - uz * ty, sy = uz * tx - ux * tz, sz = ux * ty - uy * tx; float sl = M.Hypot(sx, sy, sz); if (sl == 0) sl = 1; sx /= sl; sy /= sl; sz /= sl;
                ux = ty * sz - tz * sy; uy = tz * sx - tx * sz; uz = tx * sy - ty * sx;
                float r = rad(k); var ring = new int[sides];
                float aux = auxFn != null ? auxFn(k) : Math.Min(1f, 0.35f + 0.65f * k / Math.Max(pts.Count - 1, 1));
                for (int s = 0; s < sides; s++)
                {
                    float an = s / (float)sides * M.TAU, ca = M.Cos(an), sa = M.Sin(an);
                    ring[s] = V(p.x + (sx * ca + ux * sa) * r, p.y + (sy * ca + uy * sa) * r, p.z + (sz * ca + uz * sa) * r, aux);
                }
                rings.Add(ring);
            }
            for (int k = 0; k < rings.Count - 1; k++)
                for (int s = 0; s < sides; s++) { int s2 = (s + 1) % sides; Quad(rings[k][s], rings[k][s2], rings[k + 1][s2], rings[k + 1][s]); }
            if (capEnd)
            {
                Vector3 e = pts[pts.Count - 1];
                int c = V(e.x, e.y, e.z, auxFn != null ? auxFn(pts.Count - 1) : 1);
                int[] r = rings[rings.Count - 1];
                for (int s = 0; s < sides; s++) Tri(r[s], r[(s + 1) % sides], c);
            }
        }

        /// <summary>Area-weighted normals (or the fixed ones). Returns arrays ready for a Unity mesh.</summary>
        public void Build(out Vector3[] pos, out Vector3[] nrm, out Vector2[] uv, out int[] tris, Func<Vector3, Vector3, Vector3> nrmFn = null)
        {
            int n = Count;
            pos = new Vector3[n]; nrm = new Vector3[n]; uv = new Vector2[n]; tris = I.ToArray();
            for (int k = 0; k < n; k++) { pos[k] = new Vector3(P[k * 3], P[k * 3 + 1], P[k * 3 + 2]); uv[k] = new Vector2(Mathf.Clamp(Aux[k], -1, 1), 0); }
            if (FixedNormals != null) { Array.Copy(FixedNormals, nrm, n); return; }
            for (int t = 0; t < tris.Length; t += 3)
            {
                Vector3 a = pos[tris[t]], b = pos[tris[t + 1]], c = pos[tris[t + 2]];
                Vector3 fn = Vector3.Cross(b - a, c - a);
                nrm[tris[t]] += fn; nrm[tris[t + 1]] += fn; nrm[tris[t + 2]] += fn;
            }
            for (int k = 0; k < n; k++)
            {
                Vector3 v = nrm[k];
                if (nrmFn != null) v = nrmFn(pos[k], v);
                float l = v.magnitude;
                nrm[k] = l > 0 ? v / l : Vector3.up;
            }
        }

        public Mesh ToMesh(string name, Func<Vector3, Vector3, Vector3> nrmFn = null)
        {
            Build(out var pos, out var nrm, out var uv, out var tris, nrmFn);
            var m = new Mesh { name = name };
            if (pos.Length > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(pos); m.SetNormals(nrm); m.SetUVs(0, uv); m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }
    }

    public static class SurfaceNets
    {
        /// <summary>Naive surface nets over a whole scalar grid (&gt;0 inside). Returns grid-space positions and triangles.</summary>
        public static void Run(float[] D, int nx, int ny, int nz, List<Vector3> pos, List<int> idx)
        {
            int sl = nx * ny;
            var cur = new int[sl]; var prev = new int[sl];
            for (int z = 0; z < nz - 1; z++)
            {
                for (int y = 0; y < ny - 1; y++)
                {
                    int i0 = nx * (y + ny * z);
                    for (int x = 0; x < nx - 1; x++, i0++)
                    {
                        float d0 = D[i0], d1 = D[i0 + 1], d2 = D[i0 + nx], d3 = D[i0 + nx + 1];
                        float d4 = D[i0 + sl], d5 = D[i0 + sl + 1], d6 = D[i0 + sl + nx], d7 = D[i0 + sl + nx + 1];
                        int m = (d0 > 0 ? 1 : 0) | (d1 > 0 ? 2 : 0) | (d2 > 0 ? 4 : 0) | (d3 > 0 ? 8 : 0) | (d4 > 0 ? 16 : 0) | (d5 > 0 ? 32 : 0) | (d6 > 0 ? 64 : 0) | (d7 > 0 ? 128 : 0);
                        if (m == 0 || m == 255) continue;
                        CellVertex(d0, d1, d2, d3, d4, d5, d6, d7, out float sx, out float sy, out float sz);
                        int vi = pos.Count;
                        pos.Add(new Vector3(x + sx, y + sy, z + sz));
                        int ci = x + nx * y;
                        cur[ci] = vi;
                        bool s0 = d0 > 0;
                        if ((d1 > 0) != s0 && y > 0 && z > 0) Emit(idx, s0, vi, cur[ci - nx], prev[ci - nx], prev[ci]);
                        if ((d2 > 0) != s0 && x > 0 && z > 0) Emit(idx, s0, vi, prev[ci], prev[ci - 1], cur[ci - 1]);
                        if ((d4 > 0) != s0 && x > 0 && y > 0) Emit(idx, s0, vi, cur[ci - 1], cur[ci - 1 - nx], cur[ci - nx]);
                    }
                }
                var t = cur; cur = prev; prev = t;
            }
        }

        public static void Emit(List<int> idx, bool s0, int a, int b, int c, int d)
        {
            if (s0) { idx.Add(a); idx.Add(b); idx.Add(c); idx.Add(a); idx.Add(c); idx.Add(d); }
            else { idx.Add(a); idx.Add(c); idx.Add(b); idx.Add(a); idx.Add(d); idx.Add(c); }
        }

        /// <summary>Average of the edge crossings of one cell (cell-local 0..1 coordinates).</summary>
        public static void CellVertex(float d0, float d1, float d2, float d3, float d4, float d5, float d6, float d7, out float ox, out float oy, out float oz)
        {
            float sx = 0, sy = 0, sz = 0, t; int n = 0;
            if ((d0 > 0) != (d1 > 0)) { t = d0 / (d0 - d1); sx += t; n++; }
            if ((d2 > 0) != (d3 > 0)) { t = d2 / (d2 - d3); sx += t; sy += 1; n++; }
            if ((d4 > 0) != (d5 > 0)) { t = d4 / (d4 - d5); sx += t; sz += 1; n++; }
            if ((d6 > 0) != (d7 > 0)) { t = d6 / (d6 - d7); sx += t; sy += 1; sz += 1; n++; }
            if ((d0 > 0) != (d2 > 0)) { t = d0 / (d0 - d2); sy += t; n++; }
            if ((d1 > 0) != (d3 > 0)) { t = d1 / (d1 - d3); sy += t; sx += 1; n++; }
            if ((d4 > 0) != (d6 > 0)) { t = d4 / (d4 - d6); sy += t; sz += 1; n++; }
            if ((d5 > 0) != (d7 > 0)) { t = d5 / (d5 - d7); sy += t; sx += 1; sz += 1; n++; }
            if ((d0 > 0) != (d4 > 0)) { t = d0 / (d0 - d4); sz += t; n++; }
            if ((d1 > 0) != (d5 > 0)) { t = d1 / (d1 - d5); sz += t; sx += 1; n++; }
            if ((d2 > 0) != (d6 > 0)) { t = d2 / (d2 - d6); sz += t; sy += 1; n++; }
            if ((d3 > 0) != (d7 > 0)) { t = d3 / (d3 - d7); sz += t; sx += 1; sy += 1; n++; }
            ox = sx / n; oy = sy / n; oz = sz / n;
        }

        /// <summary>Trilinear sample of a grid in grid coordinates.</summary>
        public static float Sample(float[] D, int nx, int ny, int nz, float x, float y, float z)
        {
            x = M.Clamp(x, 0, nx - 1.001f); y = M.Clamp(y, 0, ny - 1.001f); z = M.Clamp(z, 0, nz - 1.001f);
            int ix = (int)x, iy = (int)y, iz = (int)z; float fx = x - ix, fy = y - iy, fz = z - iz;
            int i = ix + nx * (iy + ny * iz), sl = nx * ny;
            float a = M.Mix(M.Mix(D[i], D[i + 1], fx), M.Mix(D[i + nx], D[i + nx + 1], fx), fy);
            float b = M.Mix(M.Mix(D[i + sl], D[i + sl + 1], fx), M.Mix(D[i + sl + nx], D[i + sl + nx + 1], fx), fy);
            return M.Mix(a, b, fz);
        }
    }
}
