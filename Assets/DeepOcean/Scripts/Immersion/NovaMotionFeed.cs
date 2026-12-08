using Eight360.SDK;
using UnityEngine;

/// <summary>
/// Feeds the Eight360 NOVA ball with the submarine's REAL motion, plus gentle, clamped comfort cues.
///
/// WHAT THE NOVA SDK SUPPORTS (Assets/E360/Scripts/NovaController.cs, unchanged):
///   NovaController reads ONE Rigidbody every physics step and sends UDP messages to the NOVA Control System:
///     - Quaternion:      the Rigidbody's orientation only.
///     - CuedQuaternion:  orientation + an extra tilt worked out from the Rigidbody's acceleration (tilt coordination,
///                        "Motion Cueing Factor", filtered by aAccelFilt / aQuatFilt).
///     - MotionCueing:    orientation + surge / sway / heave acceleration; the NOVA Control System does the cueing.
///     - Legacy:          old Euler format.
///   There is NO vibration, rumble, position or audio channel, and nothing else may be sent.
///
/// THE PROBLEM THIS FIXES: the submarine (Orientation Cube) is moved by SubmarineLocomotion through its transform,
/// with a KINEMATIC Rigidbody. A kinematic body moved like that reports zero velocity, so NovaController's
/// acceleration was always zero: in the scene's MotionCueing mode the ball only ever got the orientation.
///
/// HOW: this script makes a separate, invisible "NOVA Motion Cue Body" (a Rigidbody with no colliders that touches
/// nothing) and points NovaController at it. Every physics step it copies the submarine's real position and
/// orientation onto it, gives it the submarine's real (measured) velocity, and adds small comfort cues:
///   - gentle nose-up while ascending, nose-down while descending;
///   - a slight bank into turns;
///   - surge tilt (pressed back when accelerating, forward when braking) - only when the SDK isn't already cueing;
///   - a short, damped jolt on hull impacts (strongest for a megalodon hit);
///   - a slow, tiny wobble in rough water.
/// Every cue is limited in angle AND rate (Max Cue Angle, Max Cue Rate), filtered, and scaled by one master slider.
/// The ball always follows the real submarine orientation; cues only lean on it a few degrees.
/// Untick this component (or Feed Nova) and NovaController goes back to the submarine's own Rigidbody.
/// </summary>
[DefaultExecutionOrder(200)]   // after the movement scripts and the motion hub, before the physics step
[RequireComponent(typeof(SubmarineMotionState))]
public class NovaMotionFeed : MonoBehaviour
{
    public enum CueMode { Auto, Always, Never }

    [Header("NOVA")]
    [Tooltip("The Eight360 NovaController (found on this object if empty).")]
    public NovaController nova;
    [Tooltip("Ticked: NovaController gets the measured motion + comfort cues. Unticked: it reads the submarine's own Rigidbody, as before.")]
    public bool feedNova = true;
    [Tooltip("Master strength of ALL comfort cues (0 = only the real orientation and velocity). Start low on new riders.")]
    [Range(0f, 1f)] public float cueIntensity = 0.6f;

    [Header("Real motion")]
    [Tooltip("Give NovaController the submarine's real velocity, so MotionCueing / CuedQuaternion modes can cue acceleration.")]
    public bool sendRealVelocity = true;
    [Tooltip("Scale of the velocity passed on (1 = real). Lower it if the NOVA's acceleration cueing feels too strong.")]
    [Range(0f, 1f)] public float velocityScale = 1f;

    [Header("Smoothing and safety limits")]
    [Tooltip("Seconds. Smooths the orientation sent to the ball (removes the locomotion's fast hull jitter). 0 = none.")]
    [Range(0f, 0.3f)] public float orientationSmoothing = 0.08f;
    [Tooltip("The ball never turns faster than this (degrees per second) because of this script.")]
    public float maxAngularSpeed = 120f;
    [Tooltip("Comfort cues together never lean the ball more than this (degrees).")]
    [Range(0f, 15f)] public float maxCueAngle = 8f;
    [Tooltip("Comfort cues never change faster than this (degrees per second).")]
    [Range(1f, 60f)] public float maxCueRate = 12f;

    [Header("Attitude cues (degrees at full)")]
    [Tooltip("Nose up while ascending / nose down while descending, like a real submersible trimming.")]
    [Range(0f, 10f)] public float heavePitch = 4f;
    [Tooltip("Lean into turns (right turn = right side down).")]
    [Range(0f, 10f)] public float turnBank = 4f;
    [Tooltip("Surge tilt: lean back when accelerating, forward when braking (tilt coordination).\n" +
             "Auto: only in Quaternion mode - MotionCueing and CuedQuaternion already cue acceleration from the real velocity.")]
    public CueMode surgeTilt = CueMode.Auto;
    [Range(0f, 10f)] public float surgePitch = 3f;
    [Tooltip("Seconds the attitude cues take to settle (higher = slower, smoother).")]
    [Range(0.1f, 3f)] public float cueSettleTime = 0.8f;

    [Header("Impacts")]
    [Tooltip("Largest jolt (degrees) for a full-strength impact.")]
    [Range(0f, 8f)] public float impactJolt = 3.5f;
    [Tooltip("Jolt size for a megalodon hit compared to a rock hit.")]
    [Range(0.5f, 2f)] public float megalodonJoltMultiplier = 1.4f;
    [Tooltip("Seconds for a jolt to settle.")]
    [Range(0.2f, 2f)] public float joltSettleTime = 0.6f;
    [Tooltip("Short velocity kick (m/s) added on impacts, felt through the NOVA's acceleration cueing.")]
    [Range(0f, 3f)] public float impactVelocityKick = 1.2f;

    [Header("Turbulence")]
    [Tooltip("Wobble (degrees) in fully rough water (high speed, currents, the megalodon passing).")]
    [Range(0f, 3f)] public float turbulenceWobble = 0.8f;
    [Tooltip("Wobble speed (Hz). Around 1 Hz feels like water; avoid 0.1-0.4 Hz (most likely to cause nausea).")]
    [Range(0.5f, 3f)] public float turbulenceFrequency = 1.1f;

    [Header("Read-only")]
    [SerializeField] string status = "";
    [SerializeField] Vector3 cueDegrees;   // pitch, 0, roll currently added

    SubmarineMotionState hub;
    Rigidbody subBody, cueBody;
    Quaternion smoothRot;
    Vector2 attitude;            // smoothed pitch / roll attitude cue (deg)
    Vector2 jolt, joltVel;       // damped spring jolt (deg)
    Vector3 kick;                // decaying velocity kick (m/s, world)
    bool hasRot;
    float seed;

    void Awake()
    {
        hub = GetComponent<SubmarineMotionState>();
        subBody = GetComponent<Rigidbody>();
        if (nova == null) nova = GetComponent<NovaController>();
        seed = Random.value * 100f;
        CreateCueBody();
        // Runs before NovaController.Start, so the NOVA connection opens on the cue body.
        if (feedNova && nova != null && cueBody != null) nova.rigidBody = cueBody;
    }

    void OnEnable() { if (hub == null) hub = GetComponent<SubmarineMotionState>(); hub.Impacted += OnImpact; }

    void OnDisable()
    {
        if (hub != null) hub.Impacted -= OnImpact;
        if (nova != null && subBody != null && nova.rigidBody == cueBody) nova.rigidBody = subBody;   // back to the original
    }

    void OnDestroy() { if (cueBody != null) Destroy(cueBody.gameObject); }

    void CreateCueBody()
    {
        var go = new GameObject("NOVA Motion Cue Body (made by NovaMotionFeed)");
        go.transform.SetPositionAndRotation(transform.position, transform.rotation);
        cueBody = go.AddComponent<Rigidbody>();
        cueBody.useGravity = false;
        cueBody.isKinematic = false;         // a dynamic body keeps the velocity we give it (a kinematic one reports zero)
        cueBody.detectCollisions = false;    // no colliders, touches nothing
        cueBody.linearDamping = 0f;
        cueBody.angularDamping = 0f;
        cueBody.interpolation = RigidbodyInterpolation.None;
        cueBody.mass = 1f;
        smoothRot = transform.rotation;
        hasRot = true;
    }

    void OnImpact(SubImpact i)
    {
        if (!hub.Piloting && i.source != ImpactSource.Splash) return;
        float a = impactJolt * i.strength01 * (i.source == ImpactSource.Megalodon ? megalodonJoltMultiplier : 1f);
        if (i.source == ImpactSource.Creature) a *= 0.4f;
        // Hit in front: the hull stops, you lurch forward (nose-down jolt). Hit on the right: you're thrown left.
        Vector3 d = i.localDirection;
        joltVel += new Vector2(d.z, d.x) * (a * 9f);   // an initial "kick" to the damped spring (deg/s)
        kick += transform.TransformDirection(-d) * (impactVelocityKick * i.strength01);
    }

    void FixedUpdate()
    {
        if (nova == null) nova = GetComponent<NovaController>();
        if (cueBody == null) CreateCueBody();
        float dt = Time.fixedDeltaTime;

        // Keep NovaController pointed at the right body (also if the box is ticked/unticked while playing).
        if (nova != null)
        {
            Rigidbody wanted = feedNova ? cueBody : subBody;
            if (nova.rigidBody != wanted && wanted != null) nova.rigidBody = wanted;
            status = !feedNova ? "Off: NovaController reads the submarine's own Rigidbody"
                   : nova.active ? $"Feeding NOVA ({nova.controlMode})" : "Feeding the cue body (NOVA not connected yet)";
        }
        else status = "No NovaController found: cues are computed but nothing is sent";

        // ---- 1. Real orientation, smoothed and rate-limited ----
        Quaternion target = transform.rotation;
        if (!hasRot) { smoothRot = target; hasRot = true; }
        Quaternion next = orientationSmoothing > 0f ? Quaternion.Slerp(smoothRot, target, 1f - Mathf.Exp(-dt / orientationSmoothing)) : target;
        smoothRot = Quaternion.RotateTowards(smoothRot, next, maxAngularSpeed * dt);
        if (Quaternion.Angle(smoothRot, target) > 45f) smoothRot = target;   // a snap (re-centre, crane): don't drag the ball through it

        // ---- 2. Attitude cues (heave pitch, turn bank, surge tilt) ----
        bool active = hub.Piloting && hub.Underwater;
        float pitch = 0f, roll = 0f;
        if (active)
        {
            pitch += -hub.Heave01 * heavePitch;                 // ascending -> nose up (Unity: -X = nose up)
            roll += -hub.Turn01 * turnBank;                     // right turn -> right side down (Unity: -Z = roll right)
            if (SurgeTiltOn()) pitch += -hub.Surge01 * surgePitch;   // accelerating -> lean back
        }
        Vector2 wantAttitude = new Vector2(pitch, roll) * cueIntensity;
        Vector2 settled = Vector2.Lerp(attitude, wantAttitude, 1f - Mathf.Exp(-dt / cueSettleTime));
        attitude = Vector2.MoveTowards(attitude, settled, maxCueRate * dt);

        // ---- 3. Impact jolt: a damped spring (one soft overshoot, then still) ----
        float w = 2f * Mathf.PI / Mathf.Max(0.2f, joltSettleTime);
        joltVel += (-w * w * jolt - 2f * 0.55f * w * joltVel) * dt;
        jolt += joltVel * dt;
        jolt = Vector2.ClampMagnitude(jolt, maxCueAngle);

        // ---- 4. Turbulence wobble ----
        float t = Time.time * turbulenceFrequency;
        Vector2 wobble = active
            ? new Vector2(Mathf.PerlinNoise(seed, t) - 0.5f, Mathf.PerlinNoise(seed + 31f, t * 0.9f) - 0.5f) * (2f * turbulenceWobble * hub.Turbulence01 * cueIntensity)
            : Vector2.zero;

        Vector2 total = Vector2.ClampMagnitude(attitude + jolt * cueIntensity + wobble, maxCueAngle);
        cueDegrees = new Vector3(total.x, 0f, total.y);
        Quaternion final = smoothRot * Quaternion.Euler(total.x, 0f, total.y);

        // ---- 5. Velocity (real, measured) + impact kick ----
        kick = Vector3.Lerp(kick, Vector3.zero, 1f - Mathf.Exp(-dt / 0.25f));
        Vector3 vel = sendRealVelocity && hub.Piloting ? hub.Velocity * velocityScale + kick * cueIntensity : Vector3.zero;

        cueBody.position = transform.position;
        cueBody.rotation = final;
        cueBody.linearVelocity = vel;
        cueBody.angularVelocity = Vector3.zero;
    }

    bool SurgeTiltOn()
    {
        if (surgeTilt == CueMode.Always) return true;
        if (surgeTilt == CueMode.Never) return false;
        return nova == null || nova.GetControlMode() == NovaController.Mode.Quaternion;   // Auto
    }
}
