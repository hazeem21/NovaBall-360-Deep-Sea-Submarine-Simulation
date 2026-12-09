using UnityEngine;

/// <summary>
/// Moves the GLB cockpit's own THROTTLE LEVER and CONTROL JOYSTICK with the submarine's real motion, so the
/// controls in front of you match what the submarine is doing (you steer with the NOVA ball / keys as before -
/// these only follow; they never steer).
///   Throttle lever: tilts forward with the forward speed, back when going astern.
///   Joystick: tilts left / right with the turn rate and forward / back with climbing and diving.
/// Both pivot at the bottom of their model, gently smoothed. Untick to leave them still.
/// </summary>
public class CockpitControlAnimator : MonoBehaviour
{
    [Header("Throttle lever")]
    public Transform throttleLever;
    [Tooltip("Lever angle at full ahead (degrees; astern goes the other way).")]
    [Range(0f, 45f)] public float leverAngle = 28f;
    [Tooltip("Turn the lever about this axis of its parent (x = tilts forward/back).")]
    public Vector3 leverAxis = Vector3.right;

    [Header("Joystick")]
    public Transform joystick;
    [Range(0f, 30f)] public float stickAngle = 14f;

    [Header("Feel")]
    [Tooltip("How quickly the controls follow (higher = snappier).")]
    [Range(1f, 20f)] public float response = 6f;

    struct Pose { public Transform t; public Vector3 pos, pivot; public Quaternion rot; public bool ok; }
    Pose lever, stick;
    float leverNow, pitchNow, rollNow;

    void Start()
    {
        lever = Capture(throttleLever);
        stick = Capture(joystick);
    }

    static Pose Capture(Transform t)
    {
        var p = new Pose { t = t };
        if (t == null || t.parent == null) return p;
        p.pos = t.localPosition; p.rot = t.localRotation;
        // pivot = bottom centre of the model, in the parent's space
        var rs = t.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) { p.pivot = p.pos; p.ok = true; return p; }
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        Vector3 bottom = b.center - t.parent.up * ExtentAlong(b, t.parent.up);
        p.pivot = t.parent.InverseTransformPoint(bottom);
        p.ok = true;
        return p;
    }

    static float ExtentAlong(Bounds b, Vector3 dir) => Mathf.Abs(dir.x) * b.extents.x + Mathf.Abs(dir.y) * b.extents.y + Mathf.Abs(dir.z) * b.extents.z;

    static void Apply(Pose p, Quaternion r)
    {
        if (!p.ok) return;
        p.t.localRotation = r * p.rot;
        p.t.localPosition = p.pivot + r * (p.pos - p.pivot);
    }

    void LateUpdate()
    {
        float k = 1f - Mathf.Exp(-response * Time.deltaTime);
        CockpitTelemetry tel = CockpitTelemetry.Instance;
        SubmarineMotionState hub = CockpitData.Hub;

        float fwd01 = tel != null ? Mathf.Clamp(tel.ForwardSpeed / Mathf.Max(0.1f, CockpitData.FullSpeed), -1f, 1f) : 0f;
        leverNow = Mathf.Lerp(leverNow, fwd01, k);
        Apply(lever, Quaternion.AngleAxis(leverNow * leverAngle, leverAxis));

        float turn = hub != null ? hub.Turn01 : 0f, heave = hub != null ? hub.Heave01 : 0f;
        rollNow = Mathf.Lerp(rollNow, turn, k);
        pitchNow = Mathf.Lerp(pitchNow, -heave, k);
        Apply(stick, Quaternion.Euler(pitchNow * stickAngle, 0f, -rollNow * stickAngle));
    }

    void OnDisable()
    {
        if (lever.ok) { lever.t.localPosition = lever.pos; lever.t.localRotation = lever.rot; }
        if (stick.ok) { stick.t.localPosition = stick.pos; stick.t.localRotation = stick.rot; }
    }
}
