// Gives the GPU-drawn creatures of the Abyssal Garden (fish schools, mantas, lanternfish, anglers, snailfish and
// jellyfish) real physics bodies, so the submarine cannot pass through them.
//
// These creatures have no GameObjects: the creature shader moves them with a formula of time (fishFrame and
// jellyFrame in AbyssalCommon.cginc, the manta path in AbyssalCreature.shader). This component runs the same
// formulas on the CPU and moves invisible kinematic Rigidbodies along with the drawn animals.
// Only the creatures closest to the submarine get a body (a fixed pool), so thousands of fish cost almost nothing.
// AbyssalWorld adds this component by itself once the world is built (its "Creature Colliders" box).
using System;
using System.Collections.Generic;
using UnityEngine;

namespace AbyssalGarden
{
    public class AbyssalCreatureColliders : MonoBehaviour
    {
        public enum Kind { Fish = 0, Manta = 1, Lantern = 2, Angler = 3, Jelly = 4, Snailfish = 5 }

        [Tooltip("What the bodies gather around. Empty = the object called 'Submarine_Rig', else the main camera.")]
        public Transform focus;
        [Tooltip("How many creatures have a body at the same time (the ones closest to the submarine).")]
        [Range(16, 512)] public int poolSize = 256;
        [Tooltip("Creatures closer than this to the submarine's hull get a body (m).")]
        public float activeDistance = 30f;
        [Tooltip("Body size compared with the drawn animal (1 = the same size).")]
        [Range(0.5f, 1.5f)] public float sizeScale = 0.9f;

        [Header("Read-only (for checking)")]
        [SerializeField] int creatures;
        [SerializeField] int withBody;

        class Group { public Kind kind; public float[] d; public int count; public Bounds mesh; }
        class Body { public Rigidbody rb; public BoxCollider box; public int g = -1, i = -1; }

        readonly List<Group> groups = new List<Group>();
        readonly List<Body> bodies = new List<Body>();
        readonly List<(float dist, int g, int i)> near = new List<(float dist, int g, int i)>();
        readonly HashSet<long> wanted = new HashSet<long>();
        AbyssalWorld world;
        Transform holder, collidersOf;
        Collider[] focusColliders = Array.Empty<Collider>();
        Rigidbody focusBody;
        float nextAssign;

        /// <summary>Called by AbyssalWorld when it has (re)built the world.</summary>
        public void Begin(AbyssalWorld w)
        {
            ClearAll();
            world = w;
            holder = new GameObject("Creature Bodies").transform;
            holder.SetParent(transform, false);
            for (int n = 0; n < poolSize; n++)
            {
                var go = new GameObject("Body");
                go.layer = gameObject.layer;
                go.transform.SetParent(holder, false);
                var rb = go.AddComponent<Rigidbody>();
                rb.isKinematic = true;   // moved by the formula, never pushed by anything
                rb.useGravity = false;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                var box = go.AddComponent<BoxCollider>();
                box.enabled = false;     // switched on when it is given a creature
                bodies.Add(new Body { rb = rb, box = box });
            }
        }

        /// <summary>One kind of creature: its data (8 numbers each, as sent to the shader) and its mesh size.</summary>
        public void Add(Kind kind, List<float> data, Bounds meshBounds)
        {
            if (data == null || data.Count < 8) return;
            groups.Add(new Group { kind = kind, d = data.ToArray(), count = data.Count / 8, mesh = meshBounds });
            creatures += data.Count / 8;
        }

        public void ClearAll()
        {
            groups.Clear();
            bodies.Clear();
            creatures = withBody = 0;
            if (holder != null) { if (Application.isPlaying) Destroy(holder.gameObject); else DestroyImmediate(holder.gameObject); }
            holder = null;
        }

        void FixedUpdate()
        {
            if (groups.Count == 0 || bodies.Count == 0) return;
            float t = world != null ? world.CreatureTime : Time.time;
            if (Time.time >= nextAssign) { nextAssign = Time.time + 0.2f; Assign(t); }
            foreach (Body b in bodies)
            {
                if (b.g < 0) continue;
                Pose(groups[b.g], b.i, t, out Vector3 p, out Quaternion q, out _);
                b.rb.MovePosition(p);
                b.rb.MoveRotation(q);
            }
        }

        // Gives the bodies to the creatures closest to the submarine.
        void Assign(float t)
        {
            Bounds hull = FocusBounds();
            near.Clear();
            for (int g = 0; g < groups.Count; g++)
            {
                Group gr = groups[g];
                for (int i = 0; i < gr.count; i++)
                {
                    Pose(gr, i, t, out Vector3 p, out _, out float size);
                    float reach = activeDistance + MaxExtent(gr) * size;
                    float d2 = hull.SqrDistance(p);
                    if (d2 < reach * reach) near.Add((d2, g, i));
                }
            }
            near.Sort((a, b) => a.dist.CompareTo(b.dist));
            wanted.Clear();
            for (int n = 0; n < near.Count && n < bodies.Count; n++) wanted.Add(Key(near[n].g, near[n].i));

            // 1. bodies whose creature is now too far away become free
            foreach (Body b in bodies)
                if (b.g >= 0 && !wanted.Remove(Key(b.g, b.i))) { b.g = b.i = -1; b.box.enabled = false; }

            // 2. creatures that just came close get a free body, which jumps straight to them
            int free = 0;
            foreach (long key in wanted)
            {
                while (free < bodies.Count && bodies[free].g >= 0) free++;
                if (free >= bodies.Count) break;
                Body b = bodies[free];
                b.g = (int)(key >> 32);
                b.i = (int)(key & 0xffffffffL);
                Group gr = groups[b.g];
                Pose(gr, b.i, t, out Vector3 p, out Quaternion q, out float size);
                Vector3 c = gr.mesh.center * size;
                if (IsFishFamily(gr.kind)) c.z = -c.z;   // see Pose: a fish's local z is flipped
                b.box.center = c;
                b.box.size = gr.mesh.size * (size * sizeScale);
                b.rb.position = p;
                b.rb.rotation = q;
                b.rb.transform.SetPositionAndRotation(p, q);
                b.box.enabled = true;
            }

            withBody = 0;
            foreach (Body b in bodies) if (b.g >= 0) withBody++;
        }

        // The submarine's hull, stretched a little in the direction it is moving.
        Bounds FocusBounds()
        {
            if (focus == null)
            {
                GameObject sub = GameObject.Find("Submarine_Rig");
                if (sub != null) focus = sub.transform;
                else if (Camera.main != null) focus = Camera.main.transform;
            }
            if (focus == null) return new Bounds(Vector3.zero, Vector3.zero);
            if (collidersOf != focus)
            {
                collidersOf = focus;
                focusColliders = focus.GetComponentsInChildren<Collider>();
                focusBody = focus.GetComponentInParent<Rigidbody>();
            }
            var hull = new Bounds(focus.position, Vector3.one);
            foreach (Collider c in focusColliders)
                if (c != null && c.enabled && !c.isTrigger) hull.Encapsulate(c.bounds);
            if (focusBody != null) hull.Encapsulate(hull.center + focusBody.linearVelocity * 0.5f);
            return hull;
        }

        // Position, rotation and size of creature i, exactly as the creature shader draws it at time t (in WORLD space).
        static void Pose(Group gr, int i, float t, out Vector3 pos, out Quaternion rot, out float size)
        {
            PoseDesign(gr, i, t, out pos, out rot, out size);
            float S = Layout.Scale;   // the formulas work in design space; the world is Scale times bigger
            pos = pos * S + Layout.Origin;
            size *= S;
        }

        static void PoseDesign(Group gr, int i, float t, out Vector3 pos, out Quaternion rot, out float size)
        {
            float[] d = gr.d;
            int o = i * 8;
            float ax = d[o], ay = d[o + 1], az = d[o + 2], aw = d[o + 3];
            float bx = d[o + 4], by = d[o + 5], bz = d[o + 6], bw = d[o + 7];

            if (gr.kind == Kind.Manta)
            {
                // AbyssalCreature.shader, _AG_Kind == 1: wide circles, banking
                float R = aw, ta = t * by + bx;
                pos = new Vector3(ax + R * Mathf.Cos(ta), ay + 2.5f * Mathf.Sin(2f * ta + bw), az + R * 0.75f * Mathf.Sin(ta));
                Vector3 T = new Vector3(-R * Mathf.Sin(ta), 5f * Mathf.Cos(2f * ta + bw), R * 0.75f * Mathf.Cos(ta)).normalized * Mathf.Sign(by);
                Vector3 S = Vector3.Cross(Vector3.up, T).normalized, U = Vector3.Cross(T, S);
                float bank = -0.28f * Mathf.Sign(by);
                U = U * Mathf.Cos(bank) - S * Mathf.Sin(bank);
                rot = Quaternion.LookRotation(T, U);   // x = wing, y = up, z = forward: the manta mesh's own axes
                size = bz;
                return;
            }
            if (gr.kind == Kind.Jelly)
            {
                // AbyssalCommon.cginc, jellyFrame: slow drift plus a little rise on every pulse
                float s = bx;
                float ph = t * (0.55f + 0.35f * Hash(s, 3u)) + s * 40f;
                pos = new Vector3(ax + Mathf.Sin(t * 0.021f * by + s * 7f) * 9f,
                                  ay + Mathf.Sin(t * 0.043f + s * 3f) * 2.5f + 0.35f * Mathf.Sin(ph - 1.2f) * aw,
                                  az + Mathf.Cos(t * 0.017f * by + s * 11f) * 9f);
                rot = Quaternion.identity;
                size = aw;
                return;
            }
            {
                // AbyssalCommon.cginc, fishFrame: schools circling with vertical weaving (also lanternfish, anglers, snailfish)
                float s = bx;
                float hx = Hash(s, 0u), hy = Hash(s, 1u), hz = Hash(s, 2u);
                float R = aw;
                float ta = t * by + bw * 6.3f + (hx - 0.5f) * (26f / R);
                float ph = bw * 17f;
                Vector3 P = new Vector3(ax + R * Mathf.Cos(ta), ay + 2.2f * Mathf.Sin(3f * ta + ph), az + R * 0.6f * Mathf.Sin(ta));
                Vector3 T = new Vector3(-R * Mathf.Sin(ta), 6.6f * Mathf.Cos(3f * ta + ph), R * 0.6f * Mathf.Cos(ta)).normalized * Mathf.Sign(by);
                Vector3 S = Vector3.Cross(Vector3.up, T).normalized, U = Vector3.Cross(T, S);
                P += S * ((hy - 0.5f) * 5f + Mathf.Sin(t * 0.6f + s * 40f) * 0.5f)
                   + U * ((hz - 0.5f) * 3.2f + Mathf.Cos(t * 0.5f + s * 31f) * 0.4f);
                pos = P;
                rot = Quaternion.LookRotation(-S, U);   // x = head-to-tail (T), y = U, z = -S
                size = bz * (0.75f + 0.5f * hz);
            }
        }

        /// <summary>Same as hc() in AbyssalCommon.cginc: integer maths, so the CPU and the GPU get exactly the same number.</summary>
        public static float Hash(float x, uint k)
        {
            uint u = (uint)BitConverter.SingleToInt32Bits(x) + k * 0x9E3779B9u;
            u ^= u >> 16; u *= 0x7feb352du; u ^= u >> 15; u *= 0x846ca68bu; u ^= u >> 16;
            return (u >> 8) * (1f / 16777216f);
        }

        static bool IsFishFamily(Kind k) => k != Kind.Manta && k != Kind.Jelly;
        static float MaxExtent(Group g) => Mathf.Max(g.mesh.extents.x, Mathf.Max(g.mesh.extents.y, g.mesh.extents.z));
        static long Key(int g, int i) => ((long)g << 32) | (uint)i;

        void OnDrawGizmosSelected()
        {
            // Select "Abyssal Garden" while playing to see the bodies as green boxes in the Scene view.
            Gizmos.color = Color.green;
            foreach (Body b in bodies)
            {
                if (b.g < 0 || b.rb == null) continue;
                Gizmos.matrix = b.rb.transform.localToWorldMatrix;
                Gizmos.DrawWireCube(b.box.center, b.box.size);
            }
            Gizmos.matrix = Matrix4x4.identity;
        }
    }
}