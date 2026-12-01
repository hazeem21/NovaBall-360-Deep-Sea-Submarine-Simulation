using UnityEngine;

/// <summary>
/// KEEPS THE WATER OUT OF THE SUBMARINE (URP ocean).
///
/// Defines an invisible egg-shaped "dry zone" around the inside of the hull. The URP ocean shader
/// does not draw any water surface inside this zone, so when the submarine floats at (or dives through)
/// the surface, you never see the sea INSIDE the cockpit – but you still see it OUTSIDE the glass.
///
/// Attach to Submarine_Rig. The size is taken automatically from the rig's Box Collider
/// (the hull size); adjust "Size" / "Center" if needed. Tick "Show Gizmo" to see the zone in the Scene view.
/// </summary>
[ExecuteAlways]
public class OceanCabinMask : MonoBehaviour
{
    [Tooltip("Centre of the dry zone, relative to the submarine.")]
    public Vector3 center;
    [Tooltip("Full size of the dry zone (width, height, length). Taken from the Box Collider if left at zero.")]
    public Vector3 size;
    [Tooltip("Shrink the zone slightly so no gap appears around the outside of the hull.")]
    [Range(0.5f, 1.2f)] public float scale = 0.95f;
    public bool showGizmo = true;

    static readonly int MatrixId  = Shader.PropertyToID("_OceanCabinWorldToLocal");
    static readonly int HalfId    = Shader.PropertyToID("_OceanCabinHalfSize");
    static readonly int EnabledId = Shader.PropertyToID("_OceanCabinEnabled");

    void Reset() { FitToCollider(); }

    void OnEnable()
    {
        if (size == Vector3.zero) FitToCollider();
    }

    [ContextMenu("Fit To Box Collider")]
    void FitToCollider()
    {
        var box = GetComponent<BoxCollider>();
        if (box == null) return;
        center = box.center;
        size = box.size;
    }

    void LateUpdate()
    {
        Vector3 half = Vector3.Scale(size * 0.5f * scale, transform.lossyScale);
        Matrix4x4 cabinToWorld = Matrix4x4.TRS(transform.TransformPoint(center), transform.rotation, Vector3.one);
        Shader.SetGlobalMatrix(MatrixId, cabinToWorld.inverse);
        Shader.SetGlobalVector(HalfId, half);
        Shader.SetGlobalFloat(EnabledId, 1f);
    }

    void OnDisable()
    {
        Shader.SetGlobalFloat(EnabledId, 0f);
    }

    void OnDrawGizmosSelected()
    {
        if (!showGizmo) return;
        Gizmos.color = new Color(0.2f, 1f, 0.6f, 0.6f);
        Gizmos.matrix = Matrix4x4.TRS(transform.TransformPoint(center), transform.rotation, Vector3.Scale(size * scale, transform.lossyScale));
        Gizmos.DrawWireSphere(Vector3.zero, 0.5f);   // unit sphere scaled = the egg-shaped dry zone
    }
}
