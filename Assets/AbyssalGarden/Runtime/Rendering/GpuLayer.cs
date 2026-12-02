// GPU-instanced layers. Instances live in one structured buffer sorted by culling cell; every frame the visible
// cells are merged into contiguous runs (per distance band) and drawn with Graphics.RenderMeshPrimitives /
// RenderPrimitives. The vertex shaders read the instances by SV_InstanceID.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace AbyssalGarden
{
    public struct Band
    {
        public Mesh mesh;        // null: procedural (vertexCount per instance)
        public int vertexCount;  // procedural vertex count (leaves: 6 * (rows - 1))
        public int rows, stride;
        public float minD, maxD, widthMul;
    }

    public sealed class GpuLayer : IDisposable
    {
        public readonly string name;
        public readonly Material material;
        public Band[] bands;
        public bool scaleWithDetail = true;
        public float farDist = 150;
        readonly GraphicsBuffer buffer;
        readonly int count;
        readonly int[] cStart, cCount; readonly Bounds[] cBounds, wBounds; // non-empty cells, in buffer order (design / world space)
        readonly List<MaterialPropertyBlock> mpbs = new List<MaterialPropertyBlock>();
        static readonly int ID_Base = Shader.PropertyToID("_AG_Base"), ID_Stride = Shader.PropertyToID("_AG_Stride"), ID_Rows = Shader.PropertyToID("_AG_Rows"),
            ID_Width = Shader.PropertyToID("_AG_WidthMul"), ID_Far = Shader.PropertyToID("_AG_FarDist"), ID_Count = Shader.PropertyToID("_AG_Count");
        public int Count => count;

        /// <summary>Packs a cell list. floatsPerGpu: floats uploaded per instance (leaves pack 12 floats into 9).</summary>
        public GpuLayer(string name, Material mat, CellList src, string bufferName, float margin, bool leaves)
        {
            this.name = name; material = mat;
            var starts = new List<int>(); var counts = new List<int>(); var bounds = new List<Bounds>();
            int n = 0;
            for (int c = 0; c < Layout.Cells; c++) { var l = src.cells[c]; if (l != null && l.Count > 0) n += l.Count / src.stride; }
            count = n;
            int gpuStride = leaves ? 9 : src.stride;
            var data = new float[Math.Max(n, 1) * gpuStride];
            int k = 0;
            for (int c = 0; c < Layout.Cells; c++)
            {
                var l = src.cells[c]; if (l == null || l.Count == 0) continue;
                int m = l.Count / src.stride;
                var cb = Layout.CellBounds(c);
                float lo = 1e9f, hi = -1e9f;
                for (int i = 0; i < m; i++)
                {
                    int o = i * src.stride, d = (k + i) * gpuStride;
                    float y = l[o + 1], ext = leaves ? l[o + 3] : l[o + 3] * 4;
                    lo = Math.Min(lo, y - ext); hi = Math.Max(hi, y + ext);
                    if (leaves)
                    {
                        for (int j = 0; j < 8; j++) data[d + j] = l[o + j];
                        uint packed = (uint)Mathf.Clamp((int)l[o + 8], 0, 255) | ((uint)(Mathf.Clamp01(l[o + 9]) * 255) << 8) | ((uint)(Mathf.Clamp01(l[o + 10]) * 255) << 16) | ((uint)(Mathf.Clamp01(l[o + 11]) * 255) << 24);
                        data[d + 8] = BitConverter.Int32BitsToSingle((int)packed);
                    }
                    else for (int j = 0; j < src.stride; j++) data[d + j] = l[o + j];
                }
                var b = new Bounds(); b.SetMinMax(new Vector3(cb.min.x - margin, lo - margin, cb.min.z - margin), new Vector3(cb.max.x + margin, hi + margin, cb.max.z + margin));
                starts.Add(k); counts.Add(m); bounds.Add(b);
                k += m;
            }
            cStart = starts.ToArray(); cCount = counts.ToArray(); cBounds = bounds.ToArray();
            wBounds = new Bounds[cBounds.Length];
            UpdateWorldBounds();
            int nn = Math.Max(n, 1);
            buffer = leaves ? new GraphicsBuffer(GraphicsBuffer.Target.Structured, nn, 36)
                            : new GraphicsBuffer(GraphicsBuffer.Target.Structured, nn * src.stride / 4, 16);
            buffer.SetData(data);
            material.SetBuffer(bufferName, buffer);
        }

        Vector3 wOrigin;
        // Culling boxes in world space (design * Scale + Origin); redone when the garden is moved.
        void UpdateWorldBounds()
        {
            float S = Layout.Scale; Vector3 o = Layout.Origin;
            for (int i = 0; i < cBounds.Length; i++) wBounds[i] = new Bounds(cBounds[i].center * S + o, cBounds[i].size * S);
            wOrigin = o;
        }

        static float BoxDistance(Vector3 p, Bounds b)
        {
            Vector3 mn = b.min, mx = b.max;
            float dx = Math.Max(Math.Max(mn.x - p.x, p.x - mx.x), 0), dy = Math.Max(Math.Max(mn.y - p.y, p.y - mx.y), 0), dz = Math.Max(Math.Max(mn.z - p.z, p.z - mx.z), 0);
            return Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        public void Draw(Camera cam, Plane[] planes, float det, int layer)
        {
            if (count == 0 || bands == null) return;
            if (Layout.Origin != wOrigin) UpdateWorldBounds();
            Vector3 cp = Layout.ToDesign(cam.transform.position);   // distance bands in design space
            float s = scaleWithDetail ? det : 1;
            int run = -1, runEnd = -1, runBand = -1, used = 0;
            Bounds rb = default;
            for (int i = 0; i <= cStart.Length; i++)
            {
                int band = -1;
                if (i < cStart.Length)
                {
                    float d = BoxDistance(cp, cBounds[i]);
                    for (int j = 0; j < bands.Length; j++) if (d >= bands[j].minD * s && d < bands[j].maxD * s) { band = j; break; }
                    if (band >= 0 && !GeometryUtility.TestPlanesAABB(planes, wBounds[i])) band = -1;
                }
                if (band >= 0 && band == runBand) { runEnd = i; rb.Encapsulate(wBounds[i]); continue; }
                if (run >= 0) Flush(cam, run, runEnd, runBand, rb, det, layer, ref used);
                run = band >= 0 ? i : -1; runEnd = i; runBand = band; if (band >= 0) rb = wBounds[i];
            }
        }

        void Flush(Camera cam, int a, int b, int bandIdx, Bounds bounds, float det, int layer, ref int used)
        {
            var band = bands[bandIdx];
            int start = cStart[a], n = cStart[b] + cCount[b] - start;
            int stride = Math.Max(1, band.stride), inst = n / stride;
            if (inst <= 0) return;
            if (used >= mpbs.Count) mpbs.Add(new MaterialPropertyBlock());
            var mpb = mpbs[used++];
            mpb.SetInteger(ID_Base, start); mpb.SetInteger(ID_Stride, stride); mpb.SetInteger(ID_Count, n);
            mpb.SetInteger(ID_Rows, Math.Max(2, band.rows)); mpb.SetFloat(ID_Width, band.widthMul <= 0 ? 1 : band.widthMul); mpb.SetFloat(ID_Far, farDist * det);
            var rp = new RenderParams(material) { worldBounds = bounds, matProps = mpb, camera = cam, layer = layer, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            if (band.mesh != null) Graphics.RenderMeshPrimitives(rp, band.mesh, 0, inst);
            else Graphics.RenderPrimitives(rp, MeshTopology.Triangles, band.vertexCount, inst);
        }

        public void Dispose() { buffer?.Release(); }
    }

    /// <summary>A flat (uncelled) instance buffer drawn in one call: creatures, sprites, set pieces.</summary>
    public sealed class GpuBatch : IDisposable
    {
        public readonly Material material;
        public readonly Mesh mesh;
        public readonly int vertexCount, count;
        readonly GraphicsBuffer buffer;
        readonly MaterialPropertyBlock mpb = new MaterialPropertyBlock();
        public Bounds bounds = new Bounds(new Vector3(140, -280, 0), new Vector3(800, 700, 500));
        public int kind;

        public GpuBatch(Material mat, Mesh mesh, int vertexCount, List<float> data, int floatsPerInstance, string bufferName, int kind)
        {
            material = mat; this.mesh = mesh; this.vertexCount = vertexCount; this.kind = kind;
            count = data.Count / floatsPerInstance;
            int n4 = Math.Max(1, data.Count / 4);
            buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, n4, 16);
            var arr = new float[n4 * 4]; data.CopyTo(0, arr, 0, Math.Min(data.Count, arr.Length));
            buffer.SetData(arr);
            mpb.SetBuffer(bufferName, buffer);
            mpb.SetInteger("_AG_Kind", kind);
            mpb.SetInteger("_AG_Base", 0); mpb.SetInteger("_AG_Stride", 1); mpb.SetInteger("_AG_Count", count);
        }
        public GpuBatch(Material mat, Mesh mesh, int vertexCount, float[] data, int floatsPerInstance, string bufferName, int kind) : this(mat, mesh, vertexCount, new List<float>(data), floatsPerInstance, bufferName, kind) { }

        public void Draw(Camera cam, int layer)
        {
            if (count == 0) return;
            float S = Layout.Scale;
            var rp = new RenderParams(material) { worldBounds = new Bounds(bounds.center * S + Layout.Origin, bounds.size * S), matProps = mpb, camera = cam, layer = layer, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            if (mesh != null) Graphics.RenderMeshPrimitives(rp, mesh, 0, count);
            else Graphics.RenderPrimitives(rp, MeshTopology.Triangles, vertexCount, count);
        }

        public void Dispose() { buffer?.Release(); }
    }
}
