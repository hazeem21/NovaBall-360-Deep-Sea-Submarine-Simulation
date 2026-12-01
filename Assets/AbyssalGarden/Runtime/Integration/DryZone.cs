// Keeps the water OUT of a building (like OceanCabinMask does for the submarine, but any number of boxes).
// Put it on a room / module of a building: the box (Center / Size, in this object's own space) is dry air.
//  - the URP ocean surface and the Abyssal sea surface are not drawn inside it,
//  - the Abyssal world draws nothing inside it (light shafts, marine snow, bubbles, plants, fish, rock),
//  - while the camera is inside one, there is no underwater fog on the building around you
//    (the sea outside the windows keeps its own water colour),
//  - OceanViz fish treat it as solid and swim around it.
// Size left at zero = fitted to this object's mesh. With no Dry Zone in the scene, the ManaOne research platform
// gets them automatically at Play (one per room shell); use "Abyssal Garden > Keep Water Out of Building" to add
// them for good (and see / adjust them in the Scene view).
using System.Collections.Generic;
using UnityEngine;

namespace AbyssalGarden
{
    [ExecuteAlways]
    [DefaultExecutionOrder(32000)]   // after the scripts that set the underwater fog each frame
    [AddComponentMenu("Abyssal Garden/Dry Zone")]
    public class DryZone : MonoBehaviour
    {
        public const int Max = 16;   // must match AG_MAX_DRY in AbyssalCommon.cginc and URPOcean.shader

        [Tooltip("Centre of the dry box, in this object's own space.")]
        public Vector3 center;
        [Tooltip("Full size of the dry box, in this object's own space. Zero = fitted to this object's mesh.")]
        public Vector3 size;
        [Tooltip("Shrinks the box a little so the water still meets the outside of the walls without a gap.")]
        [Range(0.8f, 1.05f)] public float scale = 0.97f;
        [Tooltip("No underwater fog while the camera is inside this zone.")]
        public bool noFogInside = true;

        static readonly List<DryZone> zones = new List<DryZone>();
        static readonly Matrix4x4[] w2l = new Matrix4x4[Max];
        static readonly Vector4[] half = new Vector4[Max];
        static int uploadedFrame = -1, count;
        static readonly int ID_Count = Shader.PropertyToID("_AG_DryCount"), ID_W2L = Shader.PropertyToID("_AG_DryW2L"), ID_Half = Shader.PropertyToID("_AG_DryHalf");

        public static IReadOnlyList<DryZone> All => zones;

        void OnEnable()
        {
            if (size == Vector3.zero) FitToMesh();
            if (!zones.Contains(this)) zones.Add(this);
            uploadedFrame = -1;
        }

        void OnDisable()
        {
            zones.Remove(this);
            uploadedFrame = -1;
            if (zones.Count == 0) { count = 0; Shader.SetGlobalFloat(ID_Count, 0); }
        }

        [ContextMenu("Fit To Mesh")]
        public void FitToMesh()
        {
            var mf = GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return;
            var b = mf.sharedMesh.bounds;
            center = b.center; size = b.size;
        }

        Matrix4x4 BoxToWorld() => transform.localToWorldMatrix * Matrix4x4.Translate(center);
        Vector3 Half() => size * (0.5f * scale);

        /// <summary>True when a world position is inside any dry zone.</summary>
        public static bool Contains(Vector3 world)
        {
            for (int i = 0; i < zones.Count; i++)
                if (zones[i] != null && Contains1(zones[i], world)) return true;
            return false;
        }

        void LateUpdate()
        {
            if (uploadedFrame == Time.frameCount) return;
            uploadedFrame = Time.frameCount;
            Upload();

            // no water between you and the walls while you are inside the building
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 p = cam.transform.position;
            foreach (var z in zones)
                if (z != null && z.noFogInside && Contains1(z, p)) { RenderSettings.fog = false; break; }
        }

        static bool Contains1(DryZone z, Vector3 world)
        {
            Vector3 l = z.transform.InverseTransformPoint(world) - z.center, h = z.Half();
            return Mathf.Abs(l.x) < h.x && Mathf.Abs(l.y) < h.y && Mathf.Abs(l.z) < h.z;
        }

        static void Upload()
        {
            count = 0;
            foreach (var z in zones)
            {
                if (z == null || count >= Max) continue;
                // the shaders work in world metres with an axis-aligned box after this matrix (scale taken out into 'half')
                var m = z.BoxToWorld();
                Vector3 sx = m.GetColumn(0), sy = m.GetColumn(1), sz = m.GetColumn(2);
                Vector3 s = new Vector3(sx.magnitude, sy.magnitude, sz.magnitude);
                var rigid = Matrix4x4.TRS(m.GetColumn(3), Quaternion.LookRotation(sz / Mathf.Max(s.z, 1e-6f), sy / Mathf.Max(s.y, 1e-6f)), Vector3.one);
                w2l[count] = rigid.inverse;
                half[count] = Vector3.Scale(z.Half(), s);
                count++;
            }
            for (int i = count; i < Max; i++) { w2l[i] = Matrix4x4.identity; half[i] = Vector4.zero; }
            Shader.SetGlobalFloat(ID_Count, count);
            Shader.SetGlobalMatrixArray(ID_W2L, w2l);
            Shader.SetGlobalVectorArray(ID_Half, half);
        }

        // ---------------------------------------------------------------- the ManaOne platform, automatically
        public const string PlatformName = "ManaOne_Marine_Research_Centre";

        /// <summary>The parts of a building that get a dry zone: every room shell, the hull and the underwater base.</summary>
        public static bool IsRoom(GameObject go)
        {
            string n = go.name;
            return go.GetComponent<MeshFilter>() != null &&
                   (n.EndsWith("_Shell") || n.EndsWith("HullPlatform") || n.EndsWith("UnderwaterBase"));
        }

        /// <summary>Adds a Dry Zone to every room of the building; returns how many were added.</summary>
        public static int AddTo(GameObject building)
        {
            int added = 0;
            foreach (var t in building.GetComponentsInChildren<Transform>(true))
                if (IsRoom(t.gameObject) && t.GetComponent<DryZone>() == null) { t.gameObject.AddComponent<DryZone>(); added++; }
            return added;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoAddToPlatform()
        {
            if (FindAnyObjectByType<DryZone>(FindObjectsInactive.Include) != null) return;
            var platform = GameObject.Find(PlatformName);
            if (platform != null) AddTo(platform);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.3f, 0.8f, 1f, 0.7f);
            Gizmos.matrix = BoxToWorld();
            Gizmos.DrawWireCube(Vector3.zero, size * scale);
        }
    }
}
