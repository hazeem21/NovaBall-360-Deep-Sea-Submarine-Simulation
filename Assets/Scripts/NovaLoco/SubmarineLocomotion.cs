using System.Collections.Generic;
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
    // Was 2 m/s and 1.2 m/s^2: far too slow to notice in the scaled-up world (zem, 2026-12-07).
    [Tooltip("Top sliding speed (Q/E), m/s.")]
    [SerializeField] float swayTopSpeed = 5f;
    [Tooltip("How fast sliding builds up, m/s^2.")]
    [SerializeField] float swayAcceleration = 3f;
    [SerializeField] float swayResponseTime = 0.3f;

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
    [Tooltip("ON = turn the sub every rendered frame (smooth). OFF = let the NOVA Rotator turn it 50 times a second " +
             "in FixedUpdate, which looks jerky because the sub MOVES every frame but TURNS only 50x a second.")]
    [SerializeField] bool smoothRotation = true;

    [Header("Roll: auto-stabilise (zem, 8 Dec)")]
    [Tooltip("OFF = the Roll rows in the F10 menu do nothing (they stay in the menu for now). ON = the pilot can roll again.")]
    [SerializeField] bool allowManualRoll = false;
    [Tooltip("ON = a gyro keeps the hull level side to side all the time (no Level button needed). " +
             "Bumps and Megalodon hits still knock it over for a moment, then it rights itself.")]
    [SerializeField] bool autoLevelRoll = true;
    [Tooltip("How hard the auto-stabiliser pulls back to level. Bigger = snaps back faster.")]
    [SerializeField] float autoLevelRollGain = 2f;
    [Tooltip("ON = the hull leans a little into turns and from propeller torque (the old feel). OFF = stays flat.")]
    [SerializeField] bool bankInTurns = false;

    // ---------------------------------------------------------------- SPEED FOR THE SCALED WORLD
    // The seabed world is 7x bigger than its original design (trench floor ~3,900 m down), so the
    // speeds above, which are real-submarine numbers, felt painfully slow. These multipliers are applied
    // ON TOP of the values above at runtime. They are NEW fields, so they take effect even though the
    // scene still has the old numbers saved for the fields above: no retyping in the Inspector needed.
    // 1 = the original real-sub numbers. The sub keeps its weight (it still speeds up and coasts).
    [Header("Speed for the scaled world (multipliers, 1 = real sub)")]
    [Tooltip("Forward / back: top speed AND acceleration. 2.5 = cruise 25 m/s, flank ~40 m/s.")]
    [SerializeField] float surgeSpeedScale = 2.5f;
    [Tooltip("Dive / rise: top speed AND acceleration. 5 = 15 m/s: ~4.4 min from the surface to the trench floor (~2.7 min holding Flank).")]
    [SerializeField] float heaveSpeedScale = 5f;
    [Tooltip("Sideways slide: top speed AND acceleration. 3 = about 6 m/s with the scene's old values.")]
    [SerializeField] float swaySpeedScale = 3f;
    [Tooltip("Turn rates (yaw, pitch, roll).")]
    [SerializeField] float turnRateScale = 1.3f;
    [Tooltip("Multiplies every 'response time' (spool, ballast, side thrusters, rudder...). Below 1 = reacts sooner.")]
    [SerializeField] float responseTimeScale = 0.6f;
    [Tooltip("Flank (Shift / boost) also speeds up dive / rise, not only forward.")]
    [SerializeField] bool flankBoostsHeave = true;

    // The numbers actually used while driving = Inspector value x multiplier.
    float CruiseTop => cruiseTopSpeed * surgeSpeedScale;
    float LaunchAccel => launchAcceleration * surgeSpeedScale;
    float HeaveTop => heaveTopSpeed * heaveSpeedScale;
    float HeaveAccel => heaveAcceleration * heaveSpeedScale;
    float SwayTop => swayTopSpeed * swaySpeedScale;
    float SwayAccel => swayAcceleration * swaySpeedScale;
    float YawRate => maxYawRate * turnRateScale;
    float PitchRate => maxPitchRate * turnRateScale;
    float RollRate => maxRollRate * turnRateScale;
    float Resp(float t) => t * responseTimeScale;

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
    [Tooltip("Use the sub's whole Box Collider for collisions (Erika's TheMeg change, 7 Dec), so the nose and tail stop at rock too. " +
             "Off, or no Box Collider on this object = the old small sphere of Hull Radius at the centre.")]
    [SerializeField] bool useHullBox = true;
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

    readonly RaycastHit[] hitBuffer = new RaycastHit[32];   // 32: a whole-hull box cast can touch more things at once than a small sphere

    // Where Move() left the sub last frame. If something else moved it back (e.g. the surface limit in
    // SubmarineController.LateUpdate), the sub was BLOCKED and its stored speed in that direction is dropped.
    Vector3 positionAfterMove;
    bool hasMoved;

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

        // ---------------- 0. WAS IT BLOCKED? ----------------
        // Before: pushing up against the surface (or down into the seabed) kept building speed that went
        // nowhere. Then pressing the other way first had to cancel ~15 m/s of "ghost" speed: the sub seemed
        // stuck for seconds. Now that speed is thrown away the moment the sub is held back.
        if (hasMoved)
        {
            float pushedY = transform.position.y - positionAfterMove.y;
            if (pushedY < -0.001f && currentWorldHeave > 0f) currentWorldHeave = 0f;   // held down (surface limit)
            if (pushedY > 0.001f && currentWorldHeave < 0f) currentWorldHeave = 0f;    // held up
        }

        // ---------------- 1. PILOT ----------------
        float throttle = SubControls.Surge();
        float rudder = SubControls.Axis(SubControls.Yaw);
        float pitchIn = SubControls.Axis(SubControls.Pitch);
        float rollIn = SubControls.Axis(SubControls.Roll);
        float heaveIn = SubControls.Axis(SubControls.Heave);
        float swayIn = SubControls.Axis(SubControls.Sway);
        bool flank = SubControls.Held(SubControls.Boost);

        // All stop = a ONE-SHOT brake: every thruster pushes against the current movement until the sub is
        // nearly still. It is not instant.
        // Before: it only braked forward/back and waited for ALL speed to die, but up/down and sideways speed
        // only fade by drag, which is very weak when slow, so it could take minutes. Meanwhile every key was
        // ignored, so the sub seemed to "keep stopping". Now it brakes every direction, and touching ANY
        // movement control cancels it straight away, so you can always drive off again.
        if (SubControls.Pressed(SubControls.AllStop)) allStop = true;
        if (allStop)
        {
            bool pilotWantsToMove = Mathf.Abs(throttle) > 0.1f || Mathf.Abs(rudder) > 0.1f || Mathf.Abs(pitchIn) > 0.1f
                                 || Mathf.Abs(rollIn) > 0.1f || Mathf.Abs(heaveIn) > 0.1f || Mathf.Abs(swayIn) > 0.1f;
            if (pilotWantsToMove && !SubControls.Pressed(SubControls.AllStop)) allStop = false;   // you take over
            else
            {
                throttle = Brake(currentLocalVel.z);     // propeller against forward/back speed
                heaveIn = Brake(currentWorldHeave);      // ballast against up/down speed
                swayIn = Brake(currentLocalVel.x);       // side thrusters against sliding
                rudder = pitchIn = rollIn = 0f;
                flank = false;
                if (SpeedMetersPerSecond < 0.3f)         // nearly still: finish the stop and clear what's left
                {
                    allStop = false;
                    currentLocalVel = Vector3.zero;
                    currentWorldHeave = 0f;
                    propLevel = ballastLevel = swayLevel = 0f;
                }
            }
        }

        // ---------------- 2. LINEAR: thrust vs drag ----------------
        float thrustCmd = throttle * (flank && throttle > 0f ? flankThrustMultiplier : 1f);
        propLevel = Smooth(propLevel, thrustCmd, Resp(propSpoolTime), dt);
        float thrust = propLevel >= 0f ? propLevel : propLevel * asternThrustFraction;

        float prevSurge = currentLocalVel.z;
        currentLocalVel.z = Drive(prevSurge, thrust, LaunchAccel, CruiseTop, dt);
        surgeAccel = Smooth(surgeAccel, (currentLocalVel.z - prevSurge) / dt, 0.15f, dt);

        swayLevel = Smooth(swayLevel, swayIn, Resp(swayResponseTime), dt);
        currentLocalVel.x = Drive(currentLocalVel.x, swayLevel, SwayAccel, SwayTop, dt);

        ballastLevel = Smooth(ballastLevel, heaveIn, Resp(ballastResponseTime), dt);
        float heaveCmd = ballastLevel * (flank && flankBoostsHeave ? flankThrustMultiplier : 1f);   // Flank: ~1.6x dive/rise speed
        currentWorldHeave = Drive(currentWorldHeave, heaveCmd, HeaveAccel, HeaveTop, dt);

        // ---------------- 3. ANGULAR ----------------
        // Rudder and planes need water flowing past them; astern flow is less effective.
        float flow = Mathf.Clamp01(Mathf.Abs(currentLocalVel.z) / (fullAuthoritySpeed * surgeSpeedScale));
        float authority = Mathf.Lerp(lowSpeedAuthority, 1f, flow);
        if (currentLocalVel.z < -0.1f) authority *= 0.6f;

        float targetYaw = rudder * YawRate * authority;
        float targetPitch = pitchIn * PitchRate * authority;
        float targetRoll = allowManualRoll ? rollIn * RollRate : 0f;   // manual roll switched off = ignore the Roll rows

        // AUTO-STABILISE ROLL: always steer the roll back to 0 (hull level side to side), like holding Level but
        // only for roll. Same maths as the Level button below: the further it leans, the faster it turns back.
        if (autoLevelRoll && !allowManualRoll)
        {
            float lean = Mathf.DeltaAngle(0f, transform.localEulerAngles.z) - rollOffset;   // real lean, without the visual bank
            targetRoll = Mathf.Clamp(-lean * autoLevelRollGain, -RollRate, RollRate);
        }

        if (SubControls.Held(SubControls.Level) || allStop)
        {
            Vector3 euler = transform.localEulerAngles;
            // Remove the virtual wheelie / bank so the stabiliser levels the real hull, not the visual tilt.
            float pitchBase = Mathf.DeltaAngle(0f, euler.x) - pitchOffset;
            float rollBase = Mathf.DeltaAngle(0f, euler.z) - rollOffset;
            targetPitch = Mathf.Clamp(-pitchBase * levelGain, -PitchRate, PitchRate);
            targetRoll = Mathf.Clamp(-rollBase * levelGain, -RollRate, RollRate);
        }

        currentYawVel = Smooth(currentYawVel, targetYaw, Resp(yawResponseTime), dt);
        currentPitchVel = Smooth(currentPitchVel, targetPitch, Resp(pitchResponseTime), dt);
        currentRollVel = Smooth(currentRollVel, targetRoll, Resp(rollResponseTime), dt);

        // ---------------- 4. ATTITUDE REACTION ----------------
        // Accelerating lifts the bow (negative = nose up in the Rotator's convention), braking dips it.
        float accelNorm = Mathf.Clamp(surgeAccel / LaunchAccel, -1.5f, 1.5f);
        float wheelieTarget = -accelNorm * maxWheelieAngle * (invertWheelie ? -1f : 1f);
        SpringStep(ref pitchOffset, ref pitchOffsetVel, wheelieTarget, wheelieFrequency, wheelieDamping, dt);

        float yawNorm = YawRate > 0.01f ? currentYawVel / YawRate : 0f;
        float bankTarget = -yawNorm * flow * maxTurnBank + propTorqueRoll * Mathf.Clamp(propLevel, -1f, 1f);
        if (!bankInTurns) bankTarget = 0f;   // no lean into turns / from the propeller: the hull stays flat
        SpringStep(ref rollOffset, ref rollOffsetVel, bankTarget, bankFrequency, bankDamping, dt);

        // ---------------- 5. VIBRATION ----------------
        impactShockTimer = Mathf.Max(0f, impactShockTimer - dt);
        Vector3 vib = ComputeVibration(dt);

        // ---------------- 6. WRITE TO ROTATOR ----------------
        // The Rotator integrates these as deg/s. The offset velocities integrate to the virtual angles above.
        float pitchRate = currentPitchVel + pitchOffsetVel + vib.x;   // deg/s
        float yawRate = currentYawVel + vib.y;
        float rollRate = currentRollVel + rollOffsetVel + vib.z;
        if (smoothRotation)
        {
            // Turn here, every frame, with exactly the Rotator's own maths (Rotate in local space, deg/s * time).
            // The Rotator is told to stand still so the sub isn't turned twice. The NOVA ball still gets the
            // rotation, because NovaController reads the Rigidbody's rotation after each physics step.
            transform.Rotate(pitchRate * dt, yawRate * dt, rollRate * dt, Space.Self);
            pitchRate = yawRate = rollRate = 0f;
        }
        pitchField?.SetValue(rotator, pitchRate);
        yawField?.SetValue(rotator, yawRate);
        rollField?.SetValue(rotator, rollRate);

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

    // Full control against a speed (proportional when slow, so it doesn't overshoot and wobble).
    static float Brake(float speed) => -Mathf.Clamp(speed, -1f, 1f);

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
        float speedFrac = speed / CruiseTop;                                         // 1 = cruise, 1.6 = flank
        float rpm = Mathf.Clamp01(Mathf.Sqrt(Mathf.Abs(propLevel) / flankThrustMultiplier));

        // Cavitation: needs high speed AND high thrust; water pressure at depth pushes the onset speed up.
        float depth = Mathf.Max(0f, waterSurfaceY - transform.position.y);
        float onset = cavitationOnsetSpeed * surgeSpeedScale * (1f + depth / Mathf.Max(1f, cavitationDepthScale));
        float cav = Mathf.SmoothStep(0f, 1f, (speed - onset) / Mathf.Max(0.01f, cavitationRamp * surgeSpeedScale));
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
    SphereCollider hullProbe;            // an invisible sphere the size of the hull, only used to measure overlaps
    readonly HashSet<Collider> warnedStuckIn = new HashSet<Collider>();

    // The hull is inside collider c: move it straight out by the overlap amount (Unity measures it for us).
    void PushOutOf(Collider c)
    {
        // Whole-hull box (Erika's TheMeg change): measure the overlap with the real hull shape.
        BoxCollider box = HullBox();
        if (box != null)
        {
            Transform bt = box.transform;
            if (Physics.ComputePenetration(box, bt.position, bt.rotation,
                                           c, c.transform.position, c.transform.rotation, out Vector3 boxOut, out float boxDepth))
            {
                // At most 2 m per step (from Erika's PushOutOfSolids), so a deep overlap eases out instead of jumping.
                transform.position += Vector3.ClampMagnitude(boxOut * (boxDepth + 0.01f), 2f);
                DropSpeedInto(boxOut);   // and stop pushing back in
                if (warnedStuckIn.Add(c))
                    Debug.LogWarning($"[SubmarineLocomotion] Hull was inside '{c.name}', pushed it out by {boxDepth:0.00} m.");
            }
            return;
        }

        // No box: the old way, with an invisible sphere the size of Hull Radius.
        if (hullProbe == null)
        {
            // Disabled collider: it takes no part in physics or triggers, but ComputePenetration can still use it.
            hullProbe = gameObject.AddComponent<SphereCollider>();
            hullProbe.radius = hullRadius / Mathf.Max(0.0001f, transform.lossyScale.x);
            hullProbe.isTrigger = true;
            hullProbe.enabled = false;
        }
        if (Physics.ComputePenetration(hullProbe, transform.position, transform.rotation,
                                       c, c.transform.position, c.transform.rotation, out Vector3 outDir, out float depth))
        {
            transform.position += outDir * (depth + 0.01f);
            DropSpeedInto(outDir);       // and stop pushing back in
            if (warnedStuckIn.Add(c))
                Debug.LogWarning($"[SubmarineLocomotion] Hull was inside '{c.name}', pushed it out by {depth:0.00} m.");
        }
    }

    // Throws away the part of the stored speed that pushes into a surface with this normal.
    // (Before, only the move was slid along the rock; the speed itself kept growing into it.)
    void DropSpeedInto(Vector3 normal)
    {
        // Up/down: floor below (normal points up) and we're diving, or ceiling above and we're rising.
        if (normal.y > 0.3f && currentWorldHeave < 0f) currentWorldHeave *= 1f - normal.y;
        if (normal.y < -0.3f && currentWorldHeave > 0f) currentWorldHeave *= 1f + normal.y;

        // Forward/back and sideways, in the sub's own frame.
        Vector3 n = Quaternion.Inverse(MovementFrame()) * normal;
        if (currentLocalVel.z * n.z < 0f) currentLocalVel.z *= 1f - Mathf.Abs(n.z);
        if (currentLocalVel.x * n.x < 0f) currentLocalVel.x *= 1f - Mathf.Abs(n.x);
    }

    // ------------------------------------------------------------------ whole-hull box (from Erika's TheMeg, 7 Dec)
    const float HullSkin = 0.05f;   // a 5 cm gap kept between hull and rock, so the box never starts a cast already touching
    BoxCollider hullBox;
    bool hullLooked;

    // The Box Collider on the sub, if it can be used as the hull (enabled, solid, and Use Hull Box ticked).
    BoxCollider HullBox()
    {
        if (!useHullBox) return null;
        if (!hullLooked) { hullBox = GetComponent<BoxCollider>(); hullLooked = true; }
        return hullBox != null && hullBox.enabled && !hullBox.isTrigger ? hullBox : null;
    }

    // Centre, half-size and rotation of the box in the world (scale included).
    static void HullShape(BoxCollider box, out Vector3 centre, out Vector3 half, out Quaternion rot)
    {
        Transform t = box.transform;
        Vector3 s = t.lossyScale;
        centre = t.TransformPoint(box.center);
        half = Vector3.Scale(box.size * 0.5f, new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z)));
        rot = t.rotation;
    }

    // Sweeps the hull along dir for dist metres and fills hitBuffer. Box when there is one, otherwise the old sphere.
    int CastHull(Vector3 dir, float dist)
    {
        BoxCollider box = HullBox();
        if (box == null)
            return Physics.SphereCastNonAlloc(transform.position, hullRadius, dir, hitBuffer, dist,
                                              collisionLayers, QueryTriggerInteraction.Ignore);
        HullShape(box, out Vector3 c, out Vector3 half, out Quaternion rot);
        half -= Vector3.one * HullSkin;                     // slightly smaller box...
        return Physics.BoxCastNonAlloc(c, half, dir, hitBuffer, rot, dist + HullSkin,   // ...swept a skin further
                                       collisionLayers, QueryTriggerInteraction.Ignore);
    }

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
            int n = CastHull(dir, dist);   // whole-hull box, or the old sphere (see CastHull)
            int best = -1;
            float bestDist = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                Collider c = hitBuffer[i].collider;
                if (c.transform.IsChildOf(transform)) continue;                          // never hit our own hull
                if (ownBody != null && c.attachedRigidbody == ownBody) continue;          // ...or the rig's other colliders
                if (MarineCreature.IsCreature(c)) continue;                              // fish are pushed aside, not walls
                if (hitBuffer[i].rigidbody != null && !hitBuffer[i].rigidbody.isKinematic) continue;   // swimming animals with own physics

                // THE "CAN'T MOVE AFTER DIVING" BUG:
                // A hit at distance 0 means the hull is ALREADY INSIDE that collider (e.g. it slid a little into
                // the seabed, or the Abyssal Garden built a rock chunk around it). Unity then gives no real
                // surface normal, and the old code used "the way you're trying to go" as the wall. So EVERY
                // direction you pressed counted as "into the wall" and the move was cancelled: the sub froze.
                // Now: such hits don't block. Instead the hull is pushed back out of the rock (below).
                if (hitBuffer[i].distance <= 0f)
                {
                    PushOutOf(c);
                    continue;
                }
                if (hitBuffer[i].distance < bestDist) { bestDist = hitBuffer[i].distance; best = i; }
            }

            if (best >= 0)
            {
                RaycastHit hit = hitBuffer[best];
                Vector3 normal = hit.normal;     // (hits at distance 0 are handled above, so this is a real surface)
                Vector3 point = hit.point;
                float into = -Vector3.Dot(vel, normal);
                if (into > minImpactSpeed) HandleHullImpact(point, normal, into);   // gentle scraping just slides
                move = Vector3.ProjectOnPlane(move, normal);
                DropSpeedInto(normal);   // stop pushing into the rock, so going the other way works at once
            }
        }

        transform.position += move;
        positionAfterMove = transform.position;
        hasMoved = true;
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

    /// <summary>
    /// The megalodon rams the hull (called by Erika's MegalodonChase): the same shake and spin as hitting rock,
    /// but it throws the submarine further. awayFromHit = the way the submarine is pushed.
    /// </summary>
    public void Rammed(Vector3 hitPoint, Vector3 awayFromHit, float pushSpeed)
    {
        HandleHullImpact(hitPoint, awayFromHit, pushSpeed);   // shake, spin, sound
        impactKnockbackVel = awayFromHit * pushSpeed;         // then the big shove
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