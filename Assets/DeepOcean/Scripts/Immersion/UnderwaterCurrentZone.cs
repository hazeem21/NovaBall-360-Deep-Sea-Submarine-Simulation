using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// An underwater current: a box of moving water. Inside it the submarine is gently pushed along the BLUE arrow
/// (the object's forward), the water feels rough (NOVA wobble, camera, rumble) and drifting particles stream past.
///
/// How to add one: GameObject > Create Empty, name it e.g. "Current - Canyon", add this component, then move,
/// turn and scale it in the Scene view. The box is the object's scale (a yellow gizmo shows it; the arrow shows the flow).
/// It uses no collider, so it never counts as a hull impact.
/// </summary>
public class UnderwaterCurrentZone : MonoBehaviour
{
    [Tooltip("Flow speed in the middle of the box (m/s). Real ocean currents: 0.1 - 2 m/s.")]
    [Range(0f, 5f)] public float flowSpeed = 0.8f;
    [Tooltip("How rough the water is inside (0 = smooth flow, 1 = strong turbulence).")]
    [Range(0f, 1f)] public float turbulence = 0.35f;
    [Tooltip("Slow changes of strength (0 = steady, 1 = strong gusts).")]
    [Range(0f, 1f)] public float gustiness = 0.4f;
    [Tooltip("How soft the edges of the box are (fraction of the box that fades in).")]
    [Range(0.01f, 0.5f)] public float edgeSoftness = 0.2f;

    static readonly List<UnderwaterCurrentZone> zones = new List<UnderwaterCurrentZone>();

    void OnEnable() { if (!zones.Contains(this)) zones.Add(this); }
    void OnDisable() { zones.Remove(this); }

    /// <summary>Weight 0..1 of this zone at a world point (1 inside, fading out at the edges).</summary>
    float WeightAt(Vector3 world)
    {
        Vector3 p = transform.InverseTransformPoint(world);   // box is -0.5..0.5 in local space
        Vector3 a = new Vector3(Mathf.Abs(p.x), Mathf.Abs(p.y), Mathf.Abs(p.z));
        if (a.x > 0.5f || a.y > 0.5f || a.z > 0.5f) return 0f;
        float edge = Mathf.Max(0.001f, edgeSoftness * 0.5f);
        float w = Mathf.Clamp01((0.5f - a.x) / edge) * Mathf.Clamp01((0.5f - a.y) / edge) * Mathf.Clamp01((0.5f - a.z) / edge);
        return w * w * (3f - 2f * w);
    }

    /// <summary>The total current flow (m/s, world) at a point, and how turbulent it is there (0..1).</summary>
    public static Vector3 Sample(Vector3 world, out float turbulence01)
    {
        Vector3 flow = Vector3.zero;
        turbulence01 = 0f;
        for (int i = 0; i < zones.Count; i++)
        {
            var z = zones[i];
            if (z == null) continue;
            float w = z.WeightAt(world);
            if (w <= 0f) continue;
            float gust = 1f + z.gustiness * 0.5f * (Mathf.PerlinNoise(Time.time * 0.13f, i * 7.1f) * 2f - 1f);
            flow += z.transform.forward * (z.flowSpeed * gust * w);
            turbulence01 = Mathf.Max(turbulence01, z.turbulence * w * Mathf.Lerp(0.7f, 1.2f, Mathf.PerlinNoise(Time.time * 0.4f, i * 3.3f)));
        }
        turbulence01 = Mathf.Clamp01(turbulence01);
        return flow;
    }

    void OnDrawGizmos()
    {
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.25f);
        Gizmos.DrawWireCube(Vector3.zero, Vector3.one);
        Gizmos.matrix = Matrix4x4.identity;
        Gizmos.color = new Color(0.2f, 0.7f, 1f, 0.9f);
        Vector3 c = transform.position, f = transform.forward * Mathf.Max(2f, transform.lossyScale.z * 0.35f);
        Gizmos.DrawLine(c - f, c + f);
        Gizmos.DrawLine(c + f, c + f * 0.8f + transform.right * f.magnitude * 0.12f);
        Gizmos.DrawLine(c + f, c + f * 0.8f - transform.right * f.magnitude * 0.12f);
    }
}
