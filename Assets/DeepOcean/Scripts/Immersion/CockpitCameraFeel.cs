using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Small, comfortable camera feedback inside the cockpit, driven by the submarine's real motion (SubmarineMotionState):
///  - impacts: a short shake that dies away quickly (bigger for a megalodon hit);
///  - high speed / rough water: a very fine hull vibration;
///  - desktop only (no headset): a gentle lean when accelerating, turning, climbing and diving,
///    because a desktop player has no NOVA ball to feel it.
///
/// VR COMFORT: in a headset the view is never rotated by this script unless you tick "Rotate In VR", and position
/// shakes are scaled by "VR Scale". In the NOVA ball the body feels the motion; the eyes must stay steady.
///
/// It moves the camera's PARENT (Camera Offset), never the camera itself, so VRCockpitCamera's seat lock and head
/// tracking keep working. Put it on the submarine root (the setup tool does this).
/// </summary>
[DefaultExecutionOrder(10000)]   // after VRCockpitCamera and the XR rig have placed the camera
[RequireComponent(typeof(SubmarineMotionState))]
public class CockpitCameraFeel : MonoBehaviour
{
    [Tooltip("The cockpit camera. Empty = Camera.main.")]
    public Camera cockpitCamera;
    [Tooltip("Master strength of everything below.")]
    [Range(0f, 2f)] public float intensity = 1f;

    [Header("Impacts")]
    [Tooltip("Largest shake (metres) for a full-strength impact (desktop). 0.03 = 3 cm.")]
    [Range(0f, 0.15f)] public float impactShake = 0.035f;
    [Tooltip("Largest shake rotation (degrees) for a full-strength impact (desktop only, or VR with Rotate In VR).")]
    [Range(0f, 5f)] public float impactShakeDegrees = 1.2f;
    [Tooltip("Seconds for an impact shake to die away.")]
    [Range(0.1f, 2f)] public float impactShakeTime = 0.45f;
    [Tooltip("Megalodon hits shake this much more than rock hits.")]
    [Range(1f, 3f)] public float megalodonMultiplier = 1.6f;
    [Tooltip("Shake speed (Hz).")]
    [Range(4f, 30f)] public float shakeFrequency = 14f;

    [Header("Speed vibration")]
    [Tooltip("Fine hull vibration (metres) at full turbulence / top speed. Keep it tiny.")]
    [Range(0f, 0.01f)] public float vibration = 0.0015f;

    [Header("Desktop lean (no headset)")]
    [Tooltip("Lean the view with acceleration, turns and climbing (desktop only).")]
    public bool desktopLean = true;
    [Range(0f, 6f)] public float leanDegrees = 2f;
    [Tooltip("Seconds the lean takes to settle.")]
    [Range(0.1f, 2f)] public float leanSettleTime = 0.6f;

    [Header("VR comfort")]
    [Tooltip("Position shakes in a headset are scaled by this.")]
    [Range(0f, 1f)] public float vrScale = 0.4f;
    [Tooltip("Also rotate the view in VR (NOT recommended: rotating the eyes independently of the head causes discomfort).")]
    public bool rotateInVR = false;

    SubmarineMotionState hub;
    Transform target;              // the camera's parent we offset
    Vector3 appliedPos;
    Quaternion appliedRot = Quaternion.identity;
    float shake;                   // 0..1 remaining impact shake
    float shakeScale;
    Vector3 lean;                  // pitch, yaw, roll (deg)
    float seed;

    void Awake() { hub = GetComponent<SubmarineMotionState>(); seed = Random.value * 50f; }
    void OnEnable() { if (hub == null) hub = GetComponent<SubmarineMotionState>(); hub.Impacted += OnImpact; }

    void OnDisable()
    {
        if (hub != null) hub.Impacted -= OnImpact;
        RemoveOffset();
        target = null;
    }

    void OnImpact(SubImpact i)
    {
        float s = i.strength01 * (i.source == ImpactSource.Megalodon ? megalodonMultiplier : i.source == ImpactSource.Creature ? 0.4f : 1f);
        if (s > shake * shakeScale) { shake = 1f; shakeScale = s; }
    }

    void RemoveOffset()
    {
        if (target == null) return;
        target.localPosition -= appliedPos;
        target.localRotation = target.localRotation * Quaternion.Inverse(appliedRot);
        appliedPos = Vector3.zero;
        appliedRot = Quaternion.identity;
    }

    void LateUpdate()
    {
        Camera cam = cockpitCamera != null ? cockpitCamera : Camera.main;
        Transform parent = cam != null ? cam.transform.parent : null;
        if (parent != target) { RemoveOffset(); target = parent; }   // the rig was rebuilt (e.g. VR_Eye_Offset added)
        if (target == null) return;

        RemoveOffset();   // start from the rig's own pose every frame

        float dt = Time.deltaTime;
        bool vr = XRSettings.isDeviceActive;
        float posScale = intensity * (vr ? vrScale : 1f);
        bool allowRotation = !vr || rotateInVR;

        // ---- Impact shake (dies away) ----
        shake = Mathf.MoveTowards(shake, 0f, dt / Mathf.Max(0.05f, impactShakeTime));
        float s = shake * shake * shakeScale;   // ease out
        float t = Time.time * shakeFrequency;
        Vector3 n = new Vector3(Mathf.PerlinNoise(seed, t) - 0.5f, Mathf.PerlinNoise(seed + 7f, t) - 0.5f, Mathf.PerlinNoise(seed + 13f, t) - 0.5f) * 2f;
        Vector3 pos = n * (impactShake * s * posScale);
        Vector3 rotDeg = allowRotation ? new Vector3(n.y, n.z * 0.3f, n.x) * (impactShakeDegrees * s * intensity) : Vector3.zero;

        // ---- Fine vibration at speed / in rough water ----
        if (hub.Piloting)
        {
            float rough = Mathf.Max(hub.Turbulence01, Mathf.Clamp01((hub.Speed01 - 0.8f) / 2f));
            float tv = Time.time * 23f;
            pos += new Vector3(Mathf.PerlinNoise(seed + 3f, tv) - 0.5f, Mathf.PerlinNoise(seed + 9f, tv) - 0.5f, 0f) * (2f * vibration * rough * posScale);
        }

        // ---- Desktop lean ----
        Vector3 wantLean = Vector3.zero;
        if (desktopLean && !vr && hub.Piloting && hub.Underwater)
            wantLean = new Vector3(-hub.Surge01 * 0.6f - hub.Heave01 * 0.5f, 0f, -hub.Turn01 * 0.8f) * leanDegrees * intensity;
        lean = Vector3.Lerp(lean, wantLean, 1f - Mathf.Exp(-dt / leanSettleTime));
        if (allowRotation) rotDeg += lean;

        appliedPos = pos;
        appliedRot = Quaternion.Euler(rotDeg);
        target.localPosition += appliedPos;
        target.localRotation = target.localRotation * appliedRot;
    }
}
