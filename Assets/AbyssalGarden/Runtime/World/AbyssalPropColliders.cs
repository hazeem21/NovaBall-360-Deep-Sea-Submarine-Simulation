// Makes the GPU-drawn solid pieces of the Abyssal Garden (rocks, boulders, coral, sponges, worm tubes, glass sponges,
// chimneys, basalt columns, crystals, the floating boulders, the whale fluke and the shipwreck) SOLID, so the
// submarine and the OceanViz fish bump into them instead of passing through.
//
// These pieces have no GameObjects: they are drawn straight from instance lists (position, size, rotation). There are
// far too many for one collider each, so this keeps a fixed pool of invisible Mesh Colliders and puts them on the
// pieces closest to the submarine (re-checked a few times a second). The terrain (seabed and cliffs) already has its
// own colliders; kelp, grass and pebbles stay soft on purpose.
// AbyssalWorld adds this component by itself once the world is built (its "Prop Colliders" box).
using System;
using System.Collections.Generic;
using UnityEngine;

namespace AbyssalGarden
{
    public class AbyssalPropColliders : MonoBehaviour
    {
        [Tooltip("What the colliders gather around. Empty = 'Submarine_Rig', else 'Orientation Cube', else the main camera.")]
        public Transform focus;
        [Tooltip("How many pieces are solid at the same time (the ones closest to the submarine).")]
        [Range(32, 2048)] public int poolSize = 600;
        [Tooltip("Pieces closer than this to the submarine are solid (m).")]
        public float activeDistance = 60f;
        [Tooltip("Seconds between checks of which pieces are near.")]
        public float checkInterval = 0.5f;
        [Tooltip("Only look again once the submarine has moved this far (m) since the last look (or every few seconds).")]
        public float recheckDistance = 4f;

        [Header("Read-only (for checking)")]
        [SerializeField] int pieces;
        [SerializeField] int solidNow;

        class Kind { public Mesh mesh; public float radius; public float[] d; public int count; }
        class Slot { public MeshCollider col; public int k = -1, i = -1; }

        const int Stride = 12;   // per piece: x, y, z, size | rotation quaternion | material, seed, fade, bob
        readonly List<Kind> kinds = new List<Kind>();
        readonly List<Slot> slots = new List<Slot>();
        readonly List<(float d2, int k, int i)> near = new List<(float d2, int k, int i)>();
        readonly HashSet<long> wanted = new HashSet<long>();
        readonly List<Slot> freeSlots = new List<Slot>();
        Transform holder;
        float nextCheck, lastFullCheck = -999f;
        Vector3 lastFocusPos = new Vector3(float.MaxValue, 0f, 0f);
        readonly HashSet<Mesh> baked = new HashSet<Mesh>();

        /// <summary>Called by AbyssalWorld when it has (re)built the world.</summary>
        public void Begin()
        {
            ClearAll();
            holder = new GameObject("Prop Colliders").transform;
            holder.SetParent(transform, false);
        }

        /// <summary>One kind of piece: its instance list (12 numbers each, design space) and the mesh to collide with.</summary>
        public void Add(CellList list, Mesh mesh)
        {
            if (list == null || mesh == null) return;
            var all = new List<float>();
            foreach (List<float> cell in list.cells) if (cell != null) all.AddRange(cell);
            Add(all, mesh);
        }

        public void Add(List<float> data, Mesh mesh)
        {
            if (data == null || mesh == null || data.Count < Stride) return;
            Vector3 e = mesh.bounds.extents;
            float r = mesh.bounds.center.magnitude + Mathf.Max(e.x, Mathf.Max(e.y, e.z));
            // Cook the collision shape ONCE now. Otherwise every collider that is moved onto this kind of piece
            // would cook the mesh again (that was the main cost of this component).
            if (baked.Add(mesh)) Physics.BakeMesh(mesh.GetInstanceID(), false);
            kinds.Add(new Kind { mesh = mesh, radius = r, d = data.ToArray(), count = data.Count / Stride });
            pieces += data.Count / Stride;
        }

        public void ClearAll()
        {
            kinds.Clear();
            slots.Clear();
            baked.Clear();
            lastFocusPos = new Vector3(float.MaxValue, 0f, 0f);
            pieces = solidNow = 0;
            if (holder != null) { if (Application.isPlaying) Destroy(holder.gameObject); else DestroyImmediate(holder.gameObject); }
            holder = null;
        }

        void Update()
        {
            if (kinds.Count == 0 || holder == null || Time.time < nextCheck) return;
            nextCheck = Time.time + Mathf.Max(0.05f, checkInterval);
            Assign();
        }

        void Assign()
        {
            Transform f = Focus();
            if (f == null) return;
            // Nothing new can have come near while the submarine stays (about) where it was.
            if ((f.position - lastFocusPos).sqrMagnitude < recheckDistance * recheckDistance && Time.time - lastFullCheck < 3f) return;
            lastFocusPos = f.position; lastFullCheck = Time.time;
            float S = Layout.Scale;
            Vector3 o = Layout.Origin;
            Vector3 c = (f.position - o) / S;   // the submarine in design space
            float reach = activeDistance / S;

            near.Clear();
            for (int k = 0; k < kinds.Count; k++)
            {
                Kind kd = kinds[k];
                float[] d = kd.d;
                for (int i = 0, j = 0; i < kd.count; i++, j += Stride)
                {
                    float dx = d[j] - c.x, dy = d[j + 1] - c.y, dz = d[j + 2] - c.z;
                    float r = reach + kd.radius * d[j + 3];
                    float d2 = dx * dx + dy * dy + dz * dz;
                    // Sorted by the distance to the piece's SURFACE: a big boulder right in front of the hull has its middle
                    // far away, and must not lose its collider to a crowd of small corals.
                    if (d2 < r * r) near.Add((Mathf.Max(0f, Mathf.Sqrt(d2) - kd.radius * d[j + 3]), k, i));
                }
            }
            near.Sort((a, b) => a.d2.CompareTo(b.d2));
            wanted.Clear();
            for (int n = 0; n < near.Count && n < poolSize; n++) wanted.Add(Key(near[n].k, near[n].i));

            // 1. colliders whose piece is now too far away become free
            foreach (Slot s in slots)
                if (s.k >= 0 && !wanted.Remove(Key(s.k, s.i))) { s.k = s.i = -1; s.col.enabled = false; }

            // 2. pieces that just came close get a free collider: one that already has this mesh if possible
            //    (no mesh swap at all), else any free one, else a new one until the pool is full
            freeSlots.Clear();
            foreach (Slot fs in slots) if (fs.k < 0) freeSlots.Add(fs);
            foreach (long key in wanted)
            {
                Mesh want = kinds[(int)(key >> 32)].mesh;
                Slot s = null;
                int pick = -1;
                for (int n = freeSlots.Count - 1; n >= 0; n--)
                    if (freeSlots[n].col.sharedMesh == want) { pick = n; break; }
                if (pick < 0 && freeSlots.Count > 0) pick = freeSlots.Count - 1;
                if (pick >= 0) { s = freeSlots[pick]; freeSlots[pick] = freeSlots[freeSlots.Count - 1]; freeSlots.RemoveAt(freeSlots.Count - 1); }
                else
                {
                    if (slots.Count >= poolSize) break;
                    var go = new GameObject("Prop");
                    go.layer = gameObject.layer;
                    go.transform.SetParent(holder, false);
                    s = new Slot { col = go.AddComponent<MeshCollider>() };
                    slots.Add(s);
                }
                s.k = (int)(key >> 32);
                s.i = (int)(key & 0xffffffffL);
                Kind kd = kinds[s.k];
                int j = s.i * Stride;
                float[] d = kd.d;
                var t = s.col.transform;
                t.SetPositionAndRotation(new Vector3(d[j], d[j + 1], d[j + 2]) * S + o,
                                         new Quaternion(d[j + 4], d[j + 5], d[j + 6], d[j + 7]));
                t.localScale = Vector3.one * (d[j + 3] * S);
                if (s.col.sharedMesh != kd.mesh) s.col.sharedMesh = kd.mesh;
                s.col.enabled = true;
            }

            solidNow = 0;
            foreach (Slot s in slots) if (s.k >= 0) solidNow++;
        }

        Transform Focus()
        {
            if (focus != null) return focus;
            GameObject sub = GameObject.Find("Submarine_Rig");
            if (sub == null) sub = GameObject.Find("Orientation Cube");
            if (sub != null) focus = sub.transform;
            else if (Camera.main != null) return Camera.main.transform;
            return focus;
        }

        static long Key(int k, int i) => ((long)k << 32) | (uint)i;

        void OnDrawGizmosSelected()
        {
            // Select "Abyssal Garden" while playing to see the solid pieces in the Scene view.
            Gizmos.color = new Color(1f, 0.6f, 0.1f, 0.8f);
            foreach (Slot s in slots)
            {
                if (s.k < 0 || s.col == null) continue;
                Gizmos.matrix = s.col.transform.localToWorldMatrix;
                Gizmos.DrawWireMesh(s.col.sharedMesh);
            }
            Gizmos.matrix = Matrix4x4.identity;
        }
    }
}
