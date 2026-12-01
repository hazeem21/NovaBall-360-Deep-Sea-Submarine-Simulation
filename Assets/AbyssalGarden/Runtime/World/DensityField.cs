// The density sampled on the voxel lattice, chunk by chunk (multi-threaded), plus chunked surface nets.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace AbyssalGarden
{
    public sealed class ChunkMeshData
    {
        public int cx, cy, cz;
        public Vector3[] pos, nrm;
        public Color32[] col;
        public int[] tri;
    }

    public sealed class DensityField
    {
        public const int N = Layout.CN, P = N + 4; // chunk samples are padded by 2 voxels on every side
        public readonly float[][] data = new float[Layout.CX * Layout.CY * Layout.CZ][];
        public readonly sbyte[] state = new sbyte[Layout.CX * Layout.CY * Layout.CZ]; // 0 sampled, 1 all rock, -1 all water
        public int sampledChunks;
        public const int NXv = Layout.CX * N, NYv = Layout.CY * N, NZv = Layout.CZ * N;

        static int Idx(int cx, int cy, int cz) => cx + Layout.CX * (cy + Layout.CY * cz);

        /// <summary>Cheap analytic test whether a chunk can contain the rock surface. 0 = must sample.</summary>
        static sbyte Classify(int cx, int cy, int cz)
        {
            float s = N * Layout.VS;
            float x0 = Layout.OX + cx * s, y0 = Layout.OY + cy * s, z0 = Layout.OZ + cz * s, x1 = x0 + s, y1 = y0 + s, z1 = z0 + s;
            // distance from a point to the chunk's xz rectangle
            float BoxDist(float px, float pz) { float dx = Math.Max(Math.Max(x0 - px, px - x1), 0), dz = Math.Max(Math.Max(z0 - pz, pz - z1), 0); return M.Hypot(dx, dz); }
            float BoxFar(float px, float pz) { float dx = Math.Max(Math.Abs(x0 - px), Math.Abs(x1 - px)), dz = Math.Max(Math.Abs(z0 - pz), Math.Abs(z1 - pz)); return M.Hypot(dx, dz); }
            if (y0 > 3.5f) return -1;
            if (y1 >= Layout.DeepY)
            {
                // the tropical beach (it can be moved and turned): the surface is somewhere in here
                if (Math.Max(Math.Max(Layout.BeachLocalX(x0, z0), Layout.BeachLocalX(x1, z0)), Math.Max(Layout.BeachLocalX(x0, z1), Layout.BeachLocalX(x1, z1))) > Layout.BeachX0 - 8) return 0;
                // outside the ring wall everything below the surface is rock
                float half = M.Hypot(s, s) * 0.5f, cxm = (x0 + x1) * 0.5f, czm = (z0 + z1) * 0.5f;
                float lb = Density.WorldRadius(cxm, czm) - half - 15 - 8;
                if (lb > 176) return 1;
                return 0;
            }
            // deep chunk: only the shaft is carved
            float rmin = BoxDist(Layout.PitX, Layout.PitZ), rmax = BoxFar(Layout.PitX, Layout.PitZ);
            float Rlo = 1e9f, Rhi = -1e9f;
            for (int k = 0; k <= 8; k++) { float R = Layout.PitRadius(M.Mix(y0, y1, k / 8f)); Rlo = Math.Min(Rlo, R); Rhi = Math.Max(Rhi, R); }
            const float MARGIN = 26;
            if (rmin > Rhi + MARGIN) return 1;
            if (rmax < Rlo - MARGIN && y0 > Layout.FloorY + 12) return -1;
            if (y1 < Layout.FloorY - 12)
            {
                if (y1 < Layout.TrenchY - 8) return 1;
                float tx0 = Layout.PitX - 19 - 24 - 12, tx1 = Layout.PitX + 19 + 24 + 12;
                if (x1 < tx0 || x0 > tx1 || z1 < Layout.PitZ - Layout.TrenchHalfLen - 12 || z0 > Layout.PitZ + Layout.TrenchHalfLen + 12) return 1;
            }
            return 0;
        }

        /// <summary>Marks the chunks that are all rock or all water; returns the ones that must be sampled.</summary>
        public List<int> ClassifyAll()
        {
            var todo = new List<int>();
            for (int cz = 0; cz < Layout.CZ; cz++)
                for (int cy = 0; cy < Layout.CY; cy++)
                    for (int cx = 0; cx < Layout.CX; cx++)
                    {
                        sbyte c = Classify(cx, cy, cz);
                        state[Idx(cx, cy, cz)] = c;
                        if (c == 0) todo.Add(Idx(cx, cy, cz));
                    }
            return todo;
        }

        void Store(int id, float[] D)
        {
            bool pos = false, neg = false;
            for (int i = 0; i < D.Length && !(pos && neg); i++) { if (D[i] > 0) pos = true; else neg = true; }
            if (pos && neg) data[id] = D; else state[id] = (sbyte)(pos ? 1 : -1);
        }

        /// <summary>Samples the chunks on the GPU (AbyssalDensity.compute), in batches. Main thread only;
        /// yields between batches so a loading screen can update.</summary>
        public System.Collections.IEnumerable EvaluateGPU(ComputeShader cs, Action<float> progress)
        {
            var todo = ClassifyAll();
            var prims = new List<Vector4>();
            var Ms = Layout.Mesas; for (int i = 0; i < Ms.Length; i += 8) { prims.Add(new Vector4(Ms[i], Ms[i + 1], Ms[i + 2], Ms[i + 3])); prims.Add(new Vector4(Ms[i + 4], Ms[i + 5], Ms[i + 6], Ms[i + 7])); }
            var A = Layout.Arches; for (int i = 0; i < A.Length; i += 7) { prims.Add(new Vector4(A[i], A[i + 1], A[i + 2], A[i + 3])); prims.Add(new Vector4(A[i + 4], A[i + 5], A[i + 6], 0)); }
            var H = Layout.Holes; for (int i = 0; i < H.Length; i += 7) { prims.Add(new Vector4(H[i], H[i + 1], H[i + 2], H[i + 3])); prims.Add(new Vector4(H[i + 4], H[i + 5], H[i + 6], 0)); }
            var C = Layout.Clears; for (int i = 0; i < C.Length; i += 6) { prims.Add(new Vector4(C[i], C[i + 1], C[i + 2], C[i + 3])); prims.Add(new Vector4(C[i + 4], C[i + 5], 0, 0)); }
            const int BATCH = 96, CH = P * P * P;
            var primBuf = new GraphicsBuffer(GraphicsBuffer.Target.Structured, prims.Count, 16);
            var chunkBuf = new GraphicsBuffer(GraphicsBuffer.Target.Structured, BATCH, 16);
            var outBuf = new GraphicsBuffer(GraphicsBuffer.Target.Structured, BATCH * CH, 4);
            try
            {
                primBuf.SetData(prims);
                int k = cs.FindKernel("Dens");
                cs.SetVector("_Grid", new Vector4(Layout.OX, Layout.OY, Layout.OZ, Layout.VS));
                cs.SetVector("_BeachFrame", Layout.BeachFrame);
                cs.SetVectorArray("_BeachPads", Layout.BeachPads);
                cs.SetInts("_Counts", Ms.Length / 8, A.Length / 7, H.Length / 7, C.Length / 6);
                cs.SetBuffer(k, "_Prims", primBuf); cs.SetBuffer(k, "_Chunks", chunkBuf); cs.SetBuffer(k, "_Out", outBuf);
                var coords = new int[BATCH * 4];
                var result = new float[BATCH * CH];
                for (int b0 = 0; b0 < todo.Count; b0 += BATCH)
                {
                    int n = Math.Min(BATCH, todo.Count - b0);
                    for (int j = 0; j < n; j++) { int id = todo[b0 + j]; coords[j * 4] = id % Layout.CX; coords[j * 4 + 1] = (id / Layout.CX) % Layout.CY; coords[j * 4 + 2] = id / (Layout.CX * Layout.CY); coords[j * 4 + 3] = j; }
                    chunkBuf.SetData(coords);
                    cs.Dispatch(k, P / 4, P / 4, P / 4 * n);
                    outBuf.GetData(result, 0, 0, n * CH);
                    Parallel.For(0, n, j => { var D = new float[CH]; Array.Copy(result, j * CH, D, 0, CH); Store(todo[b0 + j], D); });
                    progress?.Invoke((b0 + n) / (float)todo.Count);
                    yield return null;
                }
            }
            finally { primBuf.Release(); chunkBuf.Release(); outBuf.Release(); }
            int cnt = 0; foreach (var d in data) if (d != null) cnt++;
            sampledChunks = cnt;
        }

        /// <summary>Samples every chunk that can contain the surface on the CPU, in parallel (fallback). Progress goes 0..1.</summary>
        public void Evaluate(Action<float> progress)
        {
            var todo = ClassifyAll();
            int done = 0;
            Parallel.For(0, todo.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) }, t =>
            {
                int id = todo[t], cx = id % Layout.CX, cy = (id / Layout.CX) % Layout.CY, cz = id / (Layout.CX * Layout.CY);
                var D = new float[P * P * P];
                bool pos = false, neg = false;
                for (int z = 0; z < P; z++)
                {
                    float wz = Layout.OZ + (cz * N - 2 + z) * Layout.VS;
                    for (int y = 0; y < P; y++)
                    {
                        float wy = Layout.OY + (cy * N - 2 + y) * Layout.VS;
                        int o = P * (y + P * z);
                        for (int x = 0; x < P; x++)
                        {
                            float wx = Layout.OX + (cx * N - 2 + x) * Layout.VS;
                            float d = Density.Eval(wx, wy, wz);
                            D[o + x] = d;
                            if (d > 0) pos = true; else neg = true;
                        }
                    }
                }
                if (pos && neg) data[id] = D;
                else state[id] = (sbyte)(pos ? 1 : -1);
                int k = Interlocked.Increment(ref done);
                progress?.Invoke(k / (float)todo.Count);
            });
            int n = 0; foreach (var d in data) if (d != null) n++;
            sampledChunks = n;
        }

        // ---------------------------------------------------------------- lattice queries
        public float Voxel(int i, int j, int k)
        {
            if (j >= NYv) return -8;
            if (i < 0 || k < 0 || j < 0 || i >= NXv || k >= NZv) return 8;
            int id = Idx(i >> 5, j >> 5, k >> 5);
            float[] D = data[id];
            if (D == null) return state[id] > 0 ? 8 : -8;
            return D[(i & 31) + 2 + P * ((j & 31) + 2 + P * ((k & 31) + 2))];
        }

        /// <summary>Trilinear density at a world position.</summary>
        public float Sample(float x, float y, float z)
        {
            float gx = (x - Layout.OX) / Layout.VS, gy = (y - Layout.OY) / Layout.VS, gz = (z - Layout.OZ) / Layout.VS;
            int ix = M.Floor(gx), iy = M.Floor(gy), iz = M.Floor(gz);
            float fx = gx - ix, fy = gy - iy, fz = gz - iz;
            float a = M.Mix(M.Mix(Voxel(ix, iy, iz), Voxel(ix + 1, iy, iz), fx), M.Mix(Voxel(ix, iy + 1, iz), Voxel(ix + 1, iy + 1, iz), fx), fy);
            float b = M.Mix(M.Mix(Voxel(ix, iy, iz + 1), Voxel(ix + 1, iy, iz + 1), fx), M.Mix(Voxel(ix, iy + 1, iz + 1), Voxel(ix + 1, iy + 1, iz + 1), fx), fy);
            return M.Mix(a, b, fz);
        }

        public Vector3 Grad(float x, float y, float z)
        {
            const float e = 0.6f;
            float nx = Sample(x - e, y, z) - Sample(x + e, y, z), ny = Sample(x, y - e, z) - Sample(x, y + e, z), nz = Sample(x, y, z - e) - Sample(x, y, z + e);
            float l = M.Hypot(nx, ny, nz); if (l == 0) l = 1;
            return new Vector3(nx / l, ny / l, nz / l);
        }

        /// <summary>Floors in the column at (x, z), top to bottom: pairs of (floor height, clear water above it).</summary>
        public void FloorsAt(float x, float z, List<float> fl)
        {
            fl.Clear();
            int ix = Mathf.Clamp(Mathf.RoundToInt((x - Layout.OX) / Layout.VS), 1, NXv - 2), iz = Mathf.Clamp(Mathf.RoundToInt((z - Layout.OZ) / Layout.VS), 1, NZv - 2);
            float ceil = 3;
            float da = Voxel(ix, NYv - 1, iz);
            for (int gy = NYv - 2; gy >= 0; gy--)
            {
                float d = Voxel(ix, gy, iz);
                if (da <= 0 && d > 0) { float y = Layout.OY + (gy + d / (d - da)) * Layout.VS; fl.Add(y); fl.Add(Math.Min(ceil, 0) - y); }
                else if (da > 0 && d <= 0) ceil = Layout.OY + (gy + 0.5f) * Layout.VS;
                da = d;
            }
        }

        // ---------------------------------------------------------------- chunked surface nets
        static float SampleLocal(float[] D, float x, float y, float z) => SurfaceNets.Sample(D, P, P, P, x, y, z);

        public ChunkMeshData Mesh(int id)
        {
            float[] D = data[id];
            if (D == null) return null;
            int cx = id % Layout.CX, cy = (id / Layout.CX) % Layout.CY, cz = id / (Layout.CX * Layout.CY);
            const int C = N + 1; // cells with local min corner 1..N+1
            var cell = new int[C * C * C];
            for (int i = 0; i < cell.Length; i++) cell[i] = -1;
            var lp = new List<Vector3>(4096);
            int L(int x, int y, int z) => x + P * (y + P * z);
            for (int z = 1; z <= N + 1; z++)
                for (int y = 1; y <= N + 1; y++)
                    for (int x = 1; x <= N + 1; x++)
                    {
                        int i0 = L(x, y, z);
                        float d0 = D[i0], d1 = D[i0 + 1], d2 = D[i0 + P], d3 = D[i0 + P + 1];
                        float d4 = D[i0 + P * P], d5 = D[i0 + P * P + 1], d6 = D[i0 + P * P + P], d7 = D[i0 + P * P + P + 1];
                        int m = (d0 > 0 ? 1 : 0) | (d1 > 0 ? 2 : 0) | (d2 > 0 ? 4 : 0) | (d3 > 0 ? 8 : 0) | (d4 > 0 ? 16 : 0) | (d5 > 0 ? 32 : 0) | (d6 > 0 ? 64 : 0) | (d7 > 0 ? 128 : 0);
                        if (m == 0 || m == 255) continue;
                        SurfaceNets.CellVertex(d0, d1, d2, d3, d4, d5, d6, d7, out float sx, out float sy, out float sz);
                        cell[(x - 1) + C * ((y - 1) + C * (z - 1))] = lp.Count;
                        lp.Add(new Vector3(x + sx, y + sy, z + sz));
                    }
            int Cell(int x, int y, int z) => cell[(x - 1) + C * ((y - 1) + C * (z - 1))];
            var idx = new List<int>(8192);
            // quads for the edges owned by this chunk (start sample in [2, N+2) on every axis)
            for (int z = 2; z < N + 2; z++)
                for (int y = 2; y < N + 2; y++)
                    for (int x = 2; x < N + 2; x++)
                    {
                        int vi = Cell(x, y, z);
                        if (vi < 0) continue;
                        int i0 = L(x, y, z);
                        float d0 = D[i0];
                        bool s0 = d0 > 0;
                        if ((D[i0 + 1] > 0) != s0) SurfaceNets.Emit(idx, s0, vi, Cell(x, y - 1, z), Cell(x, y - 1, z - 1), Cell(x, y, z - 1));
                        if ((D[i0 + P] > 0) != s0) SurfaceNets.Emit(idx, s0, vi, Cell(x, y, z - 1), Cell(x - 1, y, z - 1), Cell(x - 1, y, z));
                        if ((D[i0 + P * P] > 0) != s0) SurfaceNets.Emit(idx, s0, vi, Cell(x - 1, y, z), Cell(x - 1, y - 1, z), Cell(x, y - 1, z));
                    }
            if (idx.Count == 0) return null;
            RemoveSpecks(idx, lp);
            if (idx.Count == 0) return null;
            // compact the vertices actually used
            var remap = new int[lp.Count];
            for (int i = 0; i < remap.Length; i++) remap[i] = -1;
            var pos = new List<Vector3>(); var nrm = new List<Vector3>();
            var tri = new int[idx.Count];
            float bx = Layout.OX + (cx * N - 2) * Layout.VS, by = Layout.OY + (cy * N - 2) * Layout.VS, bz = Layout.OZ + (cz * N - 2) * Layout.VS;
            for (int t = 0; t < idx.Count; t++)
            {
                int v = idx[t];
                if (remap[v] < 0)
                {
                    remap[v] = pos.Count;
                    Vector3 g = lp[v];
                    const float e = 0.8f;
                    float nx = SampleLocal(D, g.x - e, g.y, g.z) - SampleLocal(D, g.x + e, g.y, g.z);
                    float ny = SampleLocal(D, g.x, g.y - e, g.z) - SampleLocal(D, g.x, g.y + e, g.z);
                    float nz = SampleLocal(D, g.x, g.y, g.z - e) - SampleLocal(D, g.x, g.y, g.z + e);
                    var n = new Vector3(nx, ny, nz); float l = n.magnitude;
                    nrm.Add(l > 0 ? n / l : Vector3.up);
                    pos.Add(new Vector3(bx + g.x * Layout.VS, by + g.y * Layout.VS, bz + g.z * Layout.VS));
                }
                tri[t] = remap[v];
            }
            return new ChunkMeshData { cx = cx, cy = cy, cz = cz, pos = pos.ToArray(), nrm = nrm.ToArray(), tri = tri };
        }

        /// <summary>Drops tiny closed pieces (floating specks of noise) that lie fully inside the chunk.</summary>
        static void RemoveSpecks(List<int> idx, List<Vector3> lp)
        {
            int n = lp.Count;
            var parent = new int[n];
            for (int i = 0; i < n; i++) parent[i] = i;
            int Find(int a) { while (parent[a] != a) { parent[a] = parent[parent[a]]; a = parent[a]; } return a; }
            for (int t = 0; t < idx.Count; t += 3)
            {
                int a = Find(idx[t]), b = Find(idx[t + 1]), c = Find(idx[t + 2]);
                if (a != b) parent[a] = b;
                b = Find(b); c = Find(c);
                if (b != c) parent[b] = c;
            }
            var tris = new Dictionary<int, int>(); var edge = new HashSet<int>();
            for (int t = 0; t < idx.Count; t += 3)
            {
                int r = Find(idx[t]);
                tris.TryGetValue(r, out int k); tris[r] = k + 1;
            }
            for (int v = 0; v < n; v++)
            {
                Vector3 g = lp[v];
                if (g.x < 2.2f || g.y < 2.2f || g.z < 2.2f || g.x > N + 1.8f || g.y > N + 1.8f || g.z > N + 1.8f) edge.Add(Find(v));
            }
            bool any = false;
            foreach (var kv in tris) if (kv.Value < 40 && !edge.Contains(kv.Key)) { any = true; break; }
            if (!any) return;
            var keep = new List<int>(idx.Count);
            for (int t = 0; t < idx.Count; t += 3)
            {
                int r = Find(idx[t]);
                if (tris[r] < 40 && !edge.Contains(r)) continue;
                keep.Add(idx[t]); keep.Add(idx[t + 1]); keep.Add(idx[t + 2]);
            }
            idx.Clear(); idx.AddRange(keep);
        }

        /// <summary>Per-vertex sun visibility (r) and cavity occlusion (g), marched through the field.</summary>
        public void Shade(ChunkMeshData c)
        {
            var col = new Color32[c.pos.Length];
            Vector3 L = Layout.SunDir;
            for (int i = 0; i < c.pos.Length; i++)
            {
                Vector3 p = c.pos[i], n = c.nrm[i];
                // cavity: openness a little way out along the normal (as the original's volume AO)
                float o1 = M.Sat(0.5f - Sample(p.x + n.x * 2.5f, p.y + n.y * 2.5f, p.z + n.z * 2.5f) / 12f);
                float o2 = M.Sat(0.5f - Sample(p.x + n.x * 6f, p.y + n.y * 6f, p.z + n.z * 6f) / 12f);
                float ao = M.Sat((o1 - 0.5f) * 8) * 0.55f + M.Sat((o2 - 0.5f) * 2.7f) * 0.45f;
                // sun: march toward the light (only where sunlight still matters)
                float sun = 1;
                if (p.y > -110)
                {
                    float t = 1.2f;
                    for (int k = 0; k < 26 && sun > 0; k++)
                    {
                        float qx = p.x + n.x * 0.6f + L.x * t, qy = p.y + n.y * 0.6f + L.y * t, qz = p.z + n.z * 0.6f + L.z * t;
                        if (qy > 2) break;
                        float d = Sample(qx, qy, qz);
                        if (d > 0) sun -= M.Sat(d * 0.7f + 0.3f);
                        t += 1.0f + t * 0.12f;
                    }
                    sun = M.Sat(sun);
                }
                col[i] = new Color32((byte)(sun * 255), (byte)(ao * 255), 0, 255);
            }
            c.col = col;
        }
    }
}
