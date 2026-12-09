using UnityEngine;

/// <summary>
/// Gives the submarine the momentum of a heavy vehicle in water, ON TOP of the existing movement script
/// (it does not change SubmarineLocomotion or the NOVA joystick controls):
///  - Turning while moving: the hull keeps sliding a little in the old direction before the new one takes over.
///  - Stopping suddenly: a short glide instead of an instant stop.
///  - Currents (UnderwaterCurrentZone) push the submarine gently.
///  - A megalodon hit shoves the submarine (MegalodonEncounter calls Shove).
/// Every extra movement is checked against rock with a sphere cast, like the locomotion's own, so it never pushes
/// the hull into the seabed. Untick the component to get the old movement back exactly.
/// </summary>
[DefaultExecutionOrder(150)]   // after the movement scripts (0) and the motion hub (100)
[RequireComponent(typeof(SubmarineMotionState))]
public class SubmarineInertia : MonoBehaviour
{
    [Header("Momentum")]
    [Tooltip("0 = none (old movement), 1 = strong. How much of the old motion carries on when you turn or stop.")]
    [Range(0f, 1f)] public float inertia = 0.45f;
    [Tooltip("Seconds the hull takes to follow a change of direction. 0.3-0.6 feels heavy but controlled.")]
    [Range(0.05f, 2f)] public float momentumTime = 0.45f;
    [Tooltip("The extra slide never goes faster than this (m/s).")]
    public float maxSlideSpeed = 2.5f;

    [Header("Currents")]
    [Tooltip("How strongly UnderwaterCurrentZone volumes push the submarine (1 = moves with the water).")]
    [Range(0f, 1f)] public float currentInfluence = 0.6f;

    [Header("Shoves (megalodon hits)")]
    [Tooltip("How quickly a shove dies away in the water (per second).")]
    public float shoveDamping = 1.6f;
    [Tooltip("A shove never moves the submarine faster than this (m/s).")]
    public float maxShoveSpeed = 6f;

    [Header("Collision check")]
    [Tooltip("Radius of the sphere used to check the extra movement against rock (m). Match SubmarineLocomotion's Hull Radius.")]
    public float hullRadius = 0.6f;
    public LayerMask collisionLayers = ~0;

    [Header("Read-only")]
    [SerializeField] Vector3 slideVelocity;
    [SerializeField] Vector3 shoveVelocity;

    SubmarineMotionState hub;
    Vector3 inertialVelocity, lastPosAfter, currentVelocity;
    bool hasLast, resetMomentum;
    readonly RaycastHit[] hits = new RaycastHit[8];

    void Awake() { hub = GetComponent<SubmarineMotionState>(); }

    void OnEnable() { hub = GetComponent<SubmarineMotionState>(); hub.Impacted += OnImpact; hasLast = false; }
    void OnDisable() { if (hub != null) hub.Impacted -= OnImpact; }

    void OnImpact(SubImpact i) { resetMomentum = true; }   // don't slide on into what we just hit

    /// <summary>Push the submarine with a velocity (m/s, world) that dies away in the water.</summary>
    public void Shove(Vector3 worldVelocity)
    {
        shoveVelocity = Vector3.ClampMagnitude(shoveVelocity + worldVelocity, maxShoveSpeed);
    }

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        Vector3 pos = transform.position;
        if (!hub.Piloting)
        {
            hasLast = false;
            inertialVelocity = Vector3.zero; slideVelocity = Vector3.zero; shoveVelocity = Vector3.zero; currentVelocity = Vector3.zero;
            return;
        }
        if (!hasLast) { lastPosAfter = pos; inertialVelocity = Vector3.zero; hasLast = true; }

        // What the movement script did this step (our own extra movement from last step is not included).
        Vector3 driven = (pos - lastPosAfter) / dt;
        if (driven.sqrMagnitude > 10000f) driven = Vector3.zero;   // a teleport

        if (resetMomentum) { inertialVelocity = driven; resetMomentum = false; }
        inertialVelocity = Vector3.Lerp(inertialVelocity, driven, 1f - Mathf.Exp(-dt / momentumTime));
        slideVelocity = Vector3.ClampMagnitude((inertialVelocity - driven) * inertia, maxSlideSpeed);

        currentVelocity = Vector3.Lerp(currentVelocity, hub.CurrentFlow * currentInfluence, 1f - Mathf.Exp(-dt * 0.8f));
        shoveVelocity = Vector3.Lerp(shoveVelocity, Vector3.zero, 1f - Mathf.Exp(-dt * shoveDamping));

        Vector3 move = (slideVelocity + currentVelocity + shoveVelocity) * dt;
        float dist = move.magnitude;
        if (dist > 0.00001f)
        {
            if (SweepRock(pos, move / dist, dist, out RaycastHit hit))
            {
                move = Vector3.ProjectOnPlane(move, hit.normal);   // slide along the rock, never into it
                shoveVelocity = Vector3.ProjectOnPlane(shoveVelocity, hit.normal);
                if (move.sqrMagnitude > 1e-8f && SweepRock(pos, move.normalized, move.magnitude, out _)) move = Vector3.zero;
            }
            transform.position = pos + move;
        }
        lastPosAfter = transform.position;
    }

    bool SweepRock(Vector3 from, Vector3 dir, float dist, out RaycastHit nearest)
    {
        nearest = default;
        bool found = false;
        int n = Physics.SphereCastNonAlloc(from, hullRadius, dir, hits, dist, collisionLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            Collider c = hits[i].collider;
            if (c == null || c.transform.IsChildOf(transform)) continue;
            Rigidbody rb = c.attachedRigidbody;
            if (rb != null && !rb.isKinematic) continue;   // swimming animals get pushed by physics, not by us
            if (!found || hits[i].distance < nearest.distance) { nearest = hits[i]; found = true; }
        }
        return found;
    }
}
