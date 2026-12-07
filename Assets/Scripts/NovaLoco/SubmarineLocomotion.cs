using System.Reflection;
using UnityEngine;

// SubmarineLocomotion
// -------------------
// Force-based submarine model that drives the (untouched) Rotator ball.
//
//  SURGE  main propeller thrust vs. quadratic hull drag  -> real top speed, long coast, flank speed
//  HEAVE  ballast / vertical thrusters, slow to respond, heavy vertical drag
//  SWAY   small side thrusters, weak
//  YAW / PITCH  rudder + hydroplanes: work better the faster water flows past them
//  ROLL   trim tanks: slow, and a hull that wants to stay upright (Level = gyro stabiliser)
//
//  Attitude reaction (spring-damper "virtual angles"): accelerating lifts the bow (semi wheelie),
//  braking dips it, turning banks the hull, propeller torque rolls it slightly.
//
//  Vibration: flow noise (grows with speed squared) + propeller blade tone (rises with shaft rpm)
//  + cavitation rumble (only above a speed that depends on depth) + slow ocean current + impact tremor.
//
// Everything is read from SubControls. No input is read directly here.
[RequireComponent(typeof(Rotator))]
public class SubmarineLocomotion : MonoBehaviour
{
    [Header("Main propeller (surge)")]
    [Tooltip("Top speed at full throttle, m/s. 10 m/s = 19 knots.")]
    [SerializeField] float cruiseTopSpeed = 10f;
    [Tooltip("Acceleration from standstill at full throttle, m/s^2. Drag is derived from this and the top speed.")]
    [SerializeField] float launchAcceleration = 2.5f;
    [Tooltip("Thrust multiplier while Flank/Boost is held. Top speed grows with its square root: 2.56 = 1.6x speed (16 m/s, 31 knots).")]
    [SerializeField] float flankThrustMultiplier = 2.56f;
    [Tooltip("Astern thrust as a fraction of ahead thrust. 0.2 = top reverse speed about 0.45x ahead.")]
    [SerializeField, Range(0.05f, 1f)] float asternThrustFraction = 0.2f;
    [Tooltip("Seconds for the shaft to follow the throttle.")]
    [SerializeField] float propSpoolTime = 1.0f;

    [Header("Ballast / vertical thrusters (heave)")]
    [SerializeField] float heaveTopSpeed = 3f;
    [SerializeField] float heaveAcceleration = 1.0f;
    [Tooltip("Seconds for ballast to react to the control.")]
    [SerializeField] float ballastResponseTime = 1.5f;

    [Header("Side thrusters (sway)")]
    [SerializeField] float swayTopSpeed = 2f;
    [SerializeField] float swayAcceleration = 1.2f;
    [SerializeField] float swayResponseTime = 0.4f;

    [Header("Steering (deg/s at full control)")]
    [SerializeField] float maxYawRate = 40f;
    [SerializeField] float maxPitchRate = 35f;
    [SerializeField] float maxRollRate = 30f;
    [Tooltip("Seconds for the turn rate to follow the control (bigger = heavier hull).")]
    [SerializeField] float yawResponseTime = 1.0f;
    [SerializeField] float pitchResponseTime = 0.7f;
    [SerializeField] float rollResponseTime = 0.6f;
    [Tooltip("Rudder / hydroplane strength when almost stopped (0..1). Maneuvering thrusters keep some control.")]
    [SerializeField, Range(0f, 1f)] float lowSpeedAuthority = 0.3f;
    [Tooltip("Surge speed (m/s) at which rudder and planes reach full strength.")]
    [SerializeField] float fullAuthoritySpeed = 4f;
    [Tooltip("How hard the gyro stabiliser pulls back to level while Level is held.")]
    [SerializeField] float levelGain = 3f;

    [Header("Attitude reaction (feel)")]
    [Tooltip("Bow-up angle at full launch acceleration. Braking dips the bow by the same logic.")]
    [SerializeField] float maxWheelieAngle = 12f;
    [Tooltip("Spring speed in rad/s. Higher = snappier.")]
    [SerializeField] float wheelieFrequency = 3.2f;
    [Tooltip("Below 1 the bow overshoots a little and settles, like a real hull on its trim.")]
    [SerializeField] float wheelieDamping = 0.45f;
    [Tooltip("Tick this if the bow dips instead of lifting when you accelerate (depends on the Rotator's pitch direction).")]
    [SerializeField] bool invertWheelie = false;
    [Tooltip("Bank angle in a full-speed hard turn.")]
    [SerializeField] float maxTurnBank = 10f;
    [Tooltip("Steady roll caused by propeller torque at full thrust.")]
    [SerializeField] float propTorqueRoll = 1.5f;
    [SerializeField] float bankFrequency = 2.5f;
    [SerializeField] float bankDamping = 0.6f;

    [Header("Water vibration (deg/s of hull shake, scaled by Strength)")]
    [SerializeField] float vibrationStrength = 1f;
    [Tooltip("Slow ocean current drift, always present.")]
    [SerializeField] float idleCurrentAmp = 1.5f;
    [Tooltip("Turbulent flow noise at cruise speed. Grows with speed squared.")]
    [SerializeField] float flowNoiseAmp = 10f;
    [Tooltip("Propeller blade-rate shake at full shaft rpm.")]
    [SerializeField] float propellerAmp = 6f;
    [Tooltip("Violent rumble when the propeller cavitates.")]
    [SerializeField] float cavitationAmp = 22f;
    [Tooltip("Speed (m/s) at the surface where cavitation starts. Cruise is 10, flank is 16, so only flank cavitates.")]
    [SerializeField] float cavitationOnsetSpeed = 12f;
    [Tooltip("Speed range (m/s) over which cavitation fades in.")]
    [SerializeField] float cavitationRamp = 4f;
    [Tooltip("World Y of the water surface. Deeper water pressure delays cavitation.")]
    [SerializeField] float waterSurfaceY = 0f;
    [Tooltip("Depth (m) at which the cavitation onset speed has doubled.")]
    [SerializeField] float cavitationDepthScale = 250f;
    [SerializeField] float propBaseHz = 5f;
    [SerializeField] float propMaxHz = 9f;

    [Header("Hull collisions")]
    [SerializeField] float hullRadius = 0.6f;
    [SerializeField] float bounceForce = 5f;
    [Tooltip("Share of the impact speed that bounces back.")]
    [SerializeField] float restitution = 0.5f;
    [SerializeField] float impactSpinMultiplier = 35f;
    [SerializeField] float minImpactSpeed = 0.5f;
    [SerializeField] LayerMask collisionLayers = ~0;
    [Tooltip("Off = trigger volumes (camera zones, pickups, sonar areas) never shake the sub.")]
    [SerializeField] bool triggersCauseImpact = false;

    // ---- read-only info for a HUD ----
    public float SpeedMetersPerSecond => new Vector3(currentLocalVel.x, currentWorldHeave, currentLocalVel.z).magnitude;
    public float SpeedKnots => SpeedMetersPerSecond * 1.94384f;

    Rotator rotator;
    FieldInfo rollField, pitchField, yawField;
    Rigidbody ownBody;                  // the submarine's Rigidbody (its colliders never count as obstacles)
    SubmarineController subController;  // only used to report impacts (sounds etc. listen to its Impact event)

    Vector3 currentLocalVel;        // x = sway, z = surge (in the movement frame, y unused)
    float currentWorldHeave;
    Vector3 impactKnockbackVel;

    float propLevel;                // shaft thrust state, -1..flank
    float ballastLevel, swayLevel;
    float surgeAccel;               // smoothed, drives the wheelie
    float currentYawVel, currentPitchVel, currentRollVel;

    float pitchOffset, pitchOffsetVel;   // virtual angles, same sign as the pitch/roll velocities
    float rollOffset, rollOffsetVel;

    bool allStop;
    float impactShockTimer;
    float noiseSeed, propPhase, flowPhase, cavPhase;

    readonly RaycastHit[] hitBuffer = new RaycastHit[8];

    void Awake()
    {
        rotator = GetComponent<Rotator>();
        ownBody = GetComponentInParent<Rigidbody>();
        subController = GetComponentInParent<SubmarineController>();
        noiseSeed = Random.Range(0f, 100f);

        BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        rollField = typeof(Rotator).GetField("rollVelocity", flags);
        pitchField = typeof(Rotator).GetField("pitchVelocity", flags);
        yawField = typeof(Rotator).GetField("yawVelocity", flags);
        if (rollField == null || pitchField == null || yawField == null)
            Debug.LogError("[SubmarineLocomotion] Rotator is missing rollVelocity / pitchVelocity / yawVelocity fields.");
    }

    void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        if (dt <= 0f) return;

        // ---------------- 1. PILOT ----------------
        float throttle = SubControls.Surge();
        float rudder = SubControls.Axis(SubControls.Yaw);
        float pitchIn = SubControls.Axis(SubControls.Pitch);
        float rollIn = SubControls.Axis(SubControls.Roll);
        float heaveIn = SubControls.Axis(SubControls.Heave);
        float swayIn = SubControls.Axis(SubControls.Sway);
        bool flank = SubControls.Held(SubControls.Boost);

        // All stop = full astern (or ahead) on the propeller until the boat is nearly still. It is not instant.
        if (SubControls.Pressed(SubControls.AllStop)) allStop = true;
        if (allStop)
        {
            throttle = Mathf.Abs(currentLocalVel.z) > 0.05f ? -Mathf.Sign(currentLocalVel.z) : 0f;
            rudder = pitchIn = rollIn = heaveIn = swayIn = 0f;
            flank = false;
            if (SpeedMetersPerSecond < 0.2f) allStop = false;
        }

        // ---------------- 2. LINEAR: thrust vs drag ----------------
        float thrustCmd = throttle * (flank && throttle > 0f ? flankThrustMultiplier : 1f);
        propLevel = Smooth(propLevel, thrustCmd, propSpoolTime, dt);
        float thrust = propLevel >= 0f ? propLevel : propLevel * asternThrustFraction;

        float prevSurge = currentLocalVel.z;
        currentLocalVel.z = Drive(prevSurge, thrust, launchAcceleration, cruiseTopSpeed, dt);
        surgeAccel = Smooth(surgeAccel, (currentLocalVel.z - prevSurge) / dt, 0.15f, dt);

        swayLevel = Smooth(swayLevel, swayIn, swayResponseTime, dt);
        currentLocalVel.x = Drive(currentLocalVel.x, swayLevel, swayAcceleration, swayTopSpeed, dt);

        ballastLevel = Smooth(ballastLevel, heaveIn, ballastResponseTime, dt);
        currentWorldHeave = Drive(currentWorldHeave, ballastLevel, heaveAcceleration, heaveTopSpeed, dt);

        // ---------------- 3. ANGULAR ----------------
        // Rudder and planes need water flowing past them; astern flow is less effective.
        float flow = Mathf.Clamp01(Mathf.Abs(currentLocalVel.z) / fullAuthoritySpeed);
        float authority = Mathf.Lerp(lowSpeedAuthority, 1f, flow);
        if (currentLocalVel.z < -0.1f) authority *= 0.6f;

        float targetYaw = rudder * maxYawRate * authority;
        float targetPitch = pitchIn * maxPitchRate * authority;
        float targetRoll = rollIn * maxRollRate;

        if (SubControls.Held(SubControls.Level) || allStop)
        {
            Vector3 euler = transform.localEulerAngles;
            // Remove the virtual wheelie / bank so the stabiliser levels the real hull, not the visual tilt.
            float pitchBase = Mathf.DeltaAngle(0f, euler.x) - pitchOffset;
            float rollBase = Mathf.DeltaAngle(0f, euler.z) - rollOffset;
            targetPitch = Mathf.Clamp(-pitchBase * levelGain, -maxPitchRate, maxPitchRate);
            targetRoll = Mathf.Clamp(-rollBase * levelGain, -maxRollRate, maxRollRate);
        }

        currentYawVel = Smooth(currentYawVel, targetYaw, yawResponseTime, dt);
        currentPitchVel = Smooth(currentPitchVel, targetPitch, pitchResponseTime, dt);
        currentRollVel = Smooth(currentRollVel, targetRoll, rollResponseTime, dt);

        // ---------------- 4. ATTITUDE REACTION ----------------
        // Accelerating lifts the bow (negative = nose up in the Rotator's convention), braking dips it.
        float accelNorm = Mathf.Clamp(surgeAccel / launchAcceleration, -1.5f, 1.5f);
        float wheelieTarget = -accelNorm * maxWheelieAngle * (invertWheelie ? -1f : 1f);
        SpringStep(ref pitchOffset, ref pitchOffsetVel, wheelieTarget, wheelieFrequency, wheelieDamping, dt);

        float yawNorm = maxYawRate > 0.01f ? currentYawVel / maxYawRate : 0f;
        float bankTarget = -yawNorm * flow * maxTurnBank + propTorqueRoll * Mathf.Clamp(propLevel, -1f, 1f);
        SpringStep(ref rollOffset, ref rollOffsetVel, bankTarget, bankFrequency, bankDamping, dt);

        // ---------------- 5. VIBRATION ----------------
        impactShockTimer = Mathf.Max(0f, impactShockTimer - dt);
        Vector3 vib = ComputeVibration(dt);

        // ---------------- 6. WRITE TO ROTATOR ----------------
        // The Rotator integrates these as deg/s. The offset velocities integrate to the virtual angles above.
        pitchField?.SetValue(rotator, currentPitchVel + pitchOffsetVel + vib.x);
        yawField?.SetValue(rotator, currentYawVel + vib.y);
        rollField?.SetValue(rotator, currentRollVel + rollOffsetVel + vib.z);

        // ---------------- 7. MOVE ----------------
        Move(dt);
    }

    // ================================================================== physics helpers
    // a = thrust * a0 - k * v|v|, with k chosen so that full thrust tops out at topSpeed.
    static float Drive(float v, float command, float accel, float topSpeed, float dt)
    {
        float k = accel / (topSpeed * topSpeed);
        return v + (accel * command - k * v * Mathf.Abs(v)) * dt;
    }

    static float Smooth(float current, float target, float tau, float dt)
    {
        if (tau <= 0.0001f) return target;
        return Mathf.Lerp(current, target, 1f - Mathf.Exp(-dt / tau));
    }

    static void SpringStep(ref float x, ref float v, float target, float omega, float zeta, float dt)
    {
        float acc = omega * omega * (target - x) - 2f * zeta * omega * v;
        v += acc * dt;
        x += v * dt;
    }

    // Travel direction ignores the visual wheelie / bank, so the boat doesn't climb when the bow lifts.
    Quaternion MovementFrame() => transform.rotation * Quaternion.Euler(-pitchOffset, 0f, -rollOffset);

    // ================================================================== vibration
    Vector3 ComputeVibration(float dt)
    {
        float speed = SpeedMetersPerSecond;
        float speedFrac = speed / cruiseTopSpeed;                                   // 1 = cruise, 1.6 = flank
        float rpm = Mathf.Clamp01(Mathf.Sqrt(Mathf.Abs(propLevel) / flankThrustMultiplier));

        // Cavitation: needs high speed AND high thrust; water pressure at depth pushes the onset speed up.
        float depth = Mathf.Max(0f, waterSurfaceY - transform.position.y);
        float onset = cavitationOnsetSpeed * (1f + depth / Mathf.Max(1f, cavitationDepthScale));
        float cav = Mathf.SmoothStep(0f, 1f, (speed - onset) / Mathf.Max(0.01f, cavitationRamp));
        cav *= Mathf.Clamp01(Mathf.Abs(propLevel));

        // Phase accumulators keep the pitch of each tone smooth while the speed changes.
        propPhase += 2f * Mathf.PI * (propBaseHz + rpm * propMaxHz) * dt;
        flowPhase += (6f + speedFrac * 10f) * dt;
        cavPhase += (28f + cav * 20f) * dt;

        float aIdle = idleCurrentAmp;
        float aFlow = flowNoiseAmp * speedFrac * speedFrac;     // dynamic pressure ~ v^2
        float aProp = propellerAmp * rpm * rpm;
        float aCav = cavitationAmp * cav;
        float aShock = impactShockTimer * 25f;
        float drift = Time.time * 0.35f;
        float shockT = Time.time * 30f;

        float pitch = N(0f, flowPhase) * aFlow * 0.7f + Mathf.Sin(propPhase) * aProp * 0.4f
                    + N(1f, cavPhase) * aCav * 0.8f + N(2f, drift) * aIdle + N(3f, shockT) * aShock;
        float yaw = N(10f, flowPhase * 0.85f) * aFlow * 0.5f + Mathf.Cos(propPhase) * aProp * 0.3f
                    + N(11f, cavPhase) * aCav * 0.6f + N(12f, drift) * aIdle * 0.7f + N(13f, shockT) * aShock * 0.6f;
        float roll = N(20f, flowPhase * 1.15f) * aFlow * 0.9f + Mathf.Sin(propPhase + 1.3f) * aProp
                    + N(21f, cavPhase) * aCav + N(22f, drift) * aIdle * 0.5f + N(23f, shockT) * aShock * 1.2f;

        return new Vector3(pitch, yaw, roll) * vibrationStrength;
    }

    float N(float offset, float t) => (Mathf.PerlinNoise(noiseSeed + offset, t) - 0.5f) * 2f;

    // ================================================================== movement + collisions
    void Move(float dt)
    {
        impactKnockbackVel *= Mathf.Exp(-3.5f * dt);

        Vector3 vel = MovementFrame() * new Vector3(currentLocalVel.x, 0f, currentLocalVel.z)
                      + Vector3.up * currentWorldHeave + impactKnockbackVel;
        Vector3 move = vel * dt;
        float dist = move.magnitude;

        if (dist > 0.0001f)
        {
            Vector3 dir = move / dist;
            int n = Physics.SphereCastNonAlloc(transform.position, hullRadius, dir, hitBuffer, dist,
                                               collisionLayers, QueryTriggerInteraction.Ignore);
            int best = -1;
            float bestDist = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                Collider c = hitBuffer[i].collider;
                if (c.transform.IsChildOf(transform)) continue;                          // never hit our own hull
                if (ownBody != null && c.attachedRigidbody == ownBody) continue;          // ...or the rig's other colliders
                if (MarineCreature.IsCreature(c)) continue;                              // fish are pushed aside, not walls
                if (hitBuffer[i].rigidbody != null && !hitBuffer[i].rigidbody.isKinematic) continue;   // swimming animals with own physics
                if (hitBuffer[i].distance < bestDist) { bestDist = hitBuffer[i].distance; best = i; }
            }

            if (best >= 0)
            {
                RaycastHit hit = hitBuffer[best];
                Vector3 normal = hit.distance > 0f ? hit.normal : -dir;
                Vector3 point = hit.distance > 0f ? hit.point : transform.position + dir * hullRadius;
                float into = -Vector3.Dot(vel, normal);
                if (into > minImpactSpeed) HandleHullImpact(point, normal, into);   // gentle scraping just slides
                move = Vector3.ProjectOnPlane(move, normal);
            }
        }

        transform.position += move;
    }

    bool InLayerMask(GameObject go) => (collisionLayers.value & (1 << go.layer)) != 0;

    // Dynamic objects (e.g. a moving Megalodon) bumping into the sub.
    void OnCollisionEnter(Collision collision)
    {
        if (collision.contactCount == 0 || !InLayerMask(collision.gameObject)) return;
        if (MarineCreature.IsCreature(collision.collider)) return;                       // small fish don't shake the hull
        if (collision.relativeVelocity.magnitude < minImpactSpeed) return;
        ContactPoint c = collision.GetContact(0);
        HandleHullImpact(c.point, c.normal, collision.relativeVelocity.magnitude);
    }

    // Trigger volumes are ignored by default: camera zones, pickups and sonar areas are not hull hits.
    void OnTriggerEnter(Collider other)
    {
        if (!triggersCauseImpact || !InLayerMask(other.gameObject)) return;
        Vector3 closest = other.ClosestPoint(transform.position);
        Vector3 normal = (transform.position - closest).normalized;
        if (normal == Vector3.zero) normal = -transform.forward;
        HandleHullImpact(closest, normal, Mathf.Max(SpeedMetersPerSecond, 2f));
    }

    void HandleHullImpact(Vector3 hitPoint, Vector3 hitNormal, float impactSpeed)
    {
        if (impactShockTimer > 0.35f) return;   // one hit per moment
        impactShockTimer = 0.5f;                // 0.5 s hull tremor (see ComputeVibration)
        if (subController != null) subController.ReportImpact(impactSpeed);   // sounds / bumps listening to Impact

        impactKnockbackVel = hitNormal * (bounceForce + impactSpeed * restitution);
        currentLocalVel *= 0.25f;               // the wall absorbs most of the momentum
        currentWorldHeave *= 0.25f;
        surgeAccel = 0f;

        Vector3 localHitDir = transform.InverseTransformPoint(hitPoint).normalized;
        currentPitchVel += localHitDir.y * impactSpinMultiplier;      // hit on top pitches the nose down
        currentRollVel -= localHitDir.x * impactSpinMultiplier;
        currentYawVel += localHitDir.x * impactSpinMultiplier * 0.7f;
    }
}