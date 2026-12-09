using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// KEEPS THE SEA OUT OF A BUILDING (URP ocean).
///
/// The ocean is one big surface. Where a building stands in the water, that surface passes straight
/// through its rooms, so you see the sea INSIDE the building. This component marks the rooms as
/// box-shaped "dry zones": the URP ocean shader draws no water inside them (it still draws it outside
/// the walls and windows). The Abyssal Garden shaders (kelp, plants, rock, creatures) are also cut
/// away inside these boxes, so nothing grows through the floors into the rooms.
///
/// Attach to the root of the building (e.g. ManaOne_Marine_Research_Xcentre). Every child whose name
/// contains one of the "Room Name Filters" (default "_Shell") becomes a dry box that follows that mesh's
/// bounds, position, rotation and scale. Add extra hand-placed boxes under "Extra Boxes" if a space is
/// missed. Select the object to see the boxes (green) in the Scene view.
///
/// Up to 32 boxes in total across all OceanDryZones components in the scene.
/// </summary>
[ExecuteAlways]
public class OceanDryZones : MonoBehaviour
{
    [System.Serializable]
    public struct Box
    {
        [Tooltip("Centre of the box, relative to this object.")]
        public Vector3 center;
        [Tooltip("Full size of the box, relative to this object.")]
        public Vector3 size;
    }

    public const int MaxBoxes = 32;

    [Tooltip("Children whose name contains any of these words become dry rooms (their mesh bounds are used).")]
    public string[] roomNameFilters = { "_Shell" };
    [Tooltip("Hand-placed dry boxes (in this object's space), for spaces the filters miss.")]
    public List<Box> extraBoxes = new List<Box>();
    [Tooltip("Shrink every box slightly so the water still meets the outside of the walls.")]
    [Range(0.8f, 1.05f)] public float scale = 0.98f;
    public bool showGizmo = true;

    static readonly List<OceanDryZones> Active = new List<OceanDryZones>();
    static readonly Matrix4x4[] Matrices = new Matrix4x4[MaxBoxes];
    static readonly int MatricesId = Shader.PropertyToID("_OceanDryBoxes");
    static readonly int CountId = Shader.PropertyToID("_OceanDryBoxCount");
    static int lastUploadFrame = -1;

    readonly List<MeshFilter> rooms = new List<MeshFilter>();

    void OnEnable()
    {
        if (!Active.Contains(this)) Active.Add(this);
        CollectRooms();
    }

    void OnDisable()
    {
        Active.Remove(this);
        lastUploadFrame = -1;
        Upload();
    }

    void OnValidate() { CollectRooms(); }

    void OnTransformChildrenChanged() { CollectRooms(); }

    [ContextMenu("Find Rooms Again")]
    public void CollectRooms()
    {
        rooms.Clear();
        foreach (var mf in GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;
            foreach (var f in roomNameFilters)
            {
                if (!string.IsNullOrEmpty(f) && mf.name.Contains(f)) { rooms.Add(mf); break; }
            }
        }
    }

    void LateUpdate()
    {
        // Several components share one global list: upload it once per frame.
        if (lastUploadFrame == Time.frameCount && Application.isPlaying) return;
        lastUploadFrame = Time.frameCount;
        Upload();
    }

    /// <summary>World matrices that map each dry box onto the cube -1..1.</summary>
    void AppendBoxes(List<Matrix4x4> boxToWorld)
    {
        foreach (var mf in rooms)
        {
            if (mf == null || mf.sharedMesh == null || !mf.gameObject.activeInHierarchy) continue;
            // A Static room: in Play Unity swaps its mesh for one big combined mesh, so the mesh's own bounds are wrong
            // (the dry boxes ended up far away and the sea came into the rooms). Its renderer still knows its real place.
            var r = mf.GetComponent<Renderer>();
            if (r != null && r.isPartOfStaticBatch)
            {
                boxToWorld.Add(Matrix4x4.TRS(r.bounds.center, Quaternion.identity, r.bounds.extents * scale));
                continue;
            }
            Bounds b = mf.sharedMesh.bounds;
            boxToWorld.Add(mf.transform.localToWorldMatrix * Matrix4x4.TRS(b.center, Quaternion.identity, b.extents * scale));
        }
        foreach (var e in extraBoxes)
            boxToWorld.Add(transform.localToWorldMatrix * Matrix4x4.TRS(e.center, Quaternion.identity, e.size * 0.5f * scale));
    }

    static readonly List<Matrix4x4> Scratch = new List<Matrix4x4>();
    static readonly List<Matrix4x4> ContainsScratch = new List<Matrix4x4>();

    /// <summary>True if the point is inside any dry room (used so the camera inside a room is not "underwater").</summary>
    public static bool Contains(Vector3 worldPos)
    {
        ContainsScratch.Clear();
        foreach (var z in Active) if (z != null && z.isActiveAndEnabled) z.AppendBoxes(ContainsScratch);
        foreach (var m in ContainsScratch)
        {
            Vector3 p = m.inverse.MultiplyPoint3x4(worldPos);
            if (Mathf.Abs(p.x) < 1f && Mathf.Abs(p.y) < 1f && Mathf.Abs(p.z) < 1f) return true;
        }
        return false;
    }

    static void Upload()
    {
        Scratch.Clear();
        foreach (var z in Active) if (z != null && z.isActiveAndEnabled) z.AppendBoxes(Scratch);

        int count = Mathf.Min(Scratch.Count, MaxBoxes);
        if (Scratch.Count > MaxBoxes)
            Debug.LogWarning($"OceanDryZones: {Scratch.Count} dry boxes, only the first {MaxBoxes} are used.");
        for (int i = 0; i < MaxBoxes; i++)
            Matrices[i] = i < count ? Scratch[i].inverse : Matrix4x4.identity;

        Shader.SetGlobalMatrixArray(MatricesId, Matrices);
        Shader.SetGlobalInt(CountId, count);
    }

    void OnDrawGizmosSelected()
    {
        if (!showGizmo) return;
        var list = new List<Matrix4x4>();
        AppendBoxes(list);
        Gizmos.color = new Color(0.2f, 1f, 0.6f, 0.8f);
        foreach (var m in list)
        {
            Gizmos.matrix = m;
            Gizmos.DrawWireCube(Vector3.zero, Vector3.one * 2f);
        }
        Gizmos.matrix = Matrix4x4.identity;
    }
}
