// Everything the populator produces: instance lists sorted into culling cells, creatures, particles and viewpoints.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace AbyssalGarden
{
    /// <summary>Instances of one kind, bucketed by culling cell. Each instance is <see cref="stride"/> floats.</summary>
    public sealed class CellList
    {
        public readonly int stride;
        public readonly List<float>[] cells = new List<float>[Layout.Cells];
        public CellList(int stride) { this.stride = stride; }
        public List<float> At(float x, float y, float z)
        {
            int c = Layout.CellOf(x, y, z);
            return cells[c] ??= new List<float>(stride * 16);
        }
        public int Count { get { int n = 0; foreach (var l in cells) if (l != null) n += l.Count / stride; return n; } }
    }

    /// <summary>Mesh ids of the instanced solids.</summary>
    public enum SolidMesh
    {
        Boulder0, Boulder1, Boulder2, Boulder3, Sponge0, Sponge1, Sponge2, Coral0, Coral1, Tubes, Fluke, Ship,
    }

    /// <summary>Material ids read by the solid shader.</summary>
    public static class Mat
    {
        public const int Terrain = 0, Rock = 1, Fluke = 2, Wood = 3, Sponge = 4, Coral = 5, Glass = 6, Chimney = 7, Basalt = 8, WormTube = 9, Crystal = 10, Nodule = 11;
    }

    /// <summary>Leaf types read by the leaf shader (0-7 as in the original, 8+ new deep-sea growths).</summary>
    public static class LeafType
    {
        public const int Kelp = 0, Stem = 1, Grass = 2, Iridescent = 3, Golden = 4, Magenta = 5, Hanging = 6, Teal = 7;
        public const int SeaWhip = 8, GlowCyan = 9, Crinoid = 10, WormPlume = 11, GlowMagenta = 12, Anemone = 13;
    }

    public sealed class WorldContent
    {
        public readonly int Lv, Thin;
        public WorldContent(int lv) { Lv = lv; Thin = 1 << lv; }

        // leaves: x, y, z, len, yaw, tilt, width, height-along-kelp, type, s1, s2, bend
        public readonly CellList LeavesBig = new CellList(12), LeavesSmall = new CellList(12);
        // glints: x, y, z, height-along-kelp, seed, palette, size, self-lit
        public readonly List<float> Glints = new List<float>();
        // solids (12 floats): x, y, z, scale, qx, qy, qz, qw, material, seed, triplanar scale / fade distance, bob
        public readonly List<float>[] Solids = new List<float>[12];
        public readonly CellList[] Props = { new CellList(12), new CellList(12), new CellList(12), new CellList(12), new CellList(12), new CellList(12) }; // meshes 4..9
        public readonly CellList[] Chunks = { new CellList(12), new CellList(12), new CellList(12), new CellList(12), new CellList(12), new CellList(12), new CellList(12) };
        // deep props: glass sponge, chimney, basalt x3, crystals x2, nodules
        public readonly CellList Glass = new CellList(12), Chimneys = new CellList(12), Nodules = new CellList(12);
        public readonly CellList[] Basalt = { new CellList(12), new CellList(12), new CellList(12) };
        public readonly CellList[] Crystals = { new CellList(12), new CellList(12) };

        // creatures (8 floats each)
        public readonly List<float> Fish = new List<float>(), Mantas = new List<float>(), Lantern = new List<float>(), Anglers = new List<float>(), Snailfish = new List<float>(), Jellies = new List<float>();
        // particles (8 floats each, snow 4)
        public readonly List<float> Bubbles = new List<float>(), Smoke = new List<float>(), Glows = new List<float>();
        public float[] Snow;
        public readonly List<Vector4> VentLights = new List<Vector4>();

        // skylight volume absorption from kelp canopies (volume grid)
        public const int VX = 352, VY = 28, VZ = 160; public const float VCell = 2.5f;   // VX = lattice width / VCell (beach included)
        public static readonly Vector3 VolMin = new Vector3(Layout.OX, -66, Layout.OZ);
        public readonly float[] KelpAbs = new float[VX * VY * VZ];

        // viewpoints: position + look-at
        public readonly List<Vector3> ViewPos = new List<Vector3>(), ViewLook = new List<Vector3>();
        public readonly List<string> ViewName = new List<string>();

        public List<float> SolidList(int mesh) => Solids[mesh] ??= new List<float>();

        /// <summary>While set, content at the positions it rejects is not added (keeps the garden out of the tropical bay).</summary>
        public static Func<float, float, float, bool> Keep;

        public static void Push12(List<float> l, float x, float y, float z, float sc, Quaternion q, float mat, float seed, float ts, float bob)
        {
            if (Keep != null && !Keep(x, y, z)) return;
            l.Add(x); l.Add(y); l.Add(z); l.Add(sc); l.Add(q.x); l.Add(q.y); l.Add(q.z); l.Add(q.w); l.Add(mat); l.Add(seed); l.Add(ts); l.Add(bob);
        }
        public static void Push8(List<float> l, float a, float b, float c, float d, float e, float f, float g, float h)
        {
            if (Keep != null && !Keep(a, b, c)) return;   // a, b, c is the position for every Push8 list
            l.Add(a); l.Add(b); l.Add(c); l.Add(d); l.Add(e); l.Add(f); l.Add(g); l.Add(h);
        }
    }
}
