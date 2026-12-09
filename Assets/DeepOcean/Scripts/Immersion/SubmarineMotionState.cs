using System;
using UnityEngine;

/// <summary>What hit the hull.</summary>
public enum ImpactSource { Rock, Creature, Megalodon, Splash, Other }

/// <summary>One hull impact, as every immersion module receives it.</summary>
public struct SubImpact
{
    /// <summary>0 = a light touch, 1 = a heavy hit.</summary>
    public float strength01;
    /// <summary>Impact speed (m/s), as measured.</summary>
    public float speed;
    /// <summary>World position of the hit (on or near the hull).</summary>
    public Vector3 point;
    /// <summary>Direction from the submarine's centre towards the hit, in the SUBMARINE'S OWN axes (x right, y up, z forward).</summary>
    public Vector3 localDirection;
    public ImpactSource source;
}

/// <summary>Stages of a megalodon encounter (set by MegalodonEncounter, read by sound, lights, screen and NOVA).</summary>
public enum EncounterStage { Calm, SonarContact, Hunted, Approaching, Imminent, Attacked, Escaping }

/// <summary>
/// THE HUB of the immersion system. Put it on the submarine root (Orientation Cube) - the setup tool does this.
///
/// It MEASURES how the submarine really moves (position and rotation, every physics step, after the movement scripts
/// have run) and shares the result with every immersion module: NOVA motion feed, camera feel, particles, sound,
/// depth look, warning lights, hull integrity. So all feedback is always in step with the real movement, whichever
/// script drives the submarine (SubmarineLocomotion + Rotator, or SubmarineController).
///
/// It also notices impacts (rock, fish, the megalodon, hitting the water) and passes them on as one event,
/// and it looks around the hull for nearby rock and the seabed below.
/// Nothing here moves the submarine.
/// </summary>
[DefaultExecutionOrder(100)]   // after SubmarineLocomotion / Rotator / SubmarineController (order 0) have moved it
[DisallowMultipleComponent]
public class SubmarineMotionState : MonoBehaviour
{
    public static SubmarineMotionState Instance { get; private set; }

    [Header("What counts as 'full' (for the 0-1 values the effects use)")]
    [Tooltip("Speed (m/s) at which effects reach their normal maximum (cruise). Boost goes beyond this.")]
    public float cruiseSpeed = 5f;
    [Tooltip("Up/down speed (m/s) that counts as full ascent / descent.")]
    public float fullHeaveSpeed = 3.5f;
    [Tooltip("Turn rate (degrees per second) that counts as a full turn.")]
    public float fullTurnRate = 45f;
    [Tooltip("Acceleration (m/s²) that counts as full acceleration / braking.")]
    public float fullAcceleration = 3f;

    [Header("Smoothing")]
    [Tooltip("Seconds. Higher = calmer acceleration values (less twitchy feedback).")]
    [Range(0.02f, 1f)] public float accelerationSmoothing = 0.25f;
    [Tooltip("Seconds. Smoothing of speed and turn rates.")]
    [Range(0.02f, 1f)] public float rateSmoothing = 0.12f;

    [Header("Impact detection")]
    [Tooltip("Also detect the bumps that SubmarineLocomotion handles by itself (a sudden change of speed).")]
    public bool detectLocomotionImpacts = true;
    [Tooltip("A change of speed faster than this (m/s²) in one physics step counts as a hit.")]
    public float impactDecelThreshold = 40f;
    [Tooltip("Impact speed (m/s) that counts as a full-strength hit.")]
    public float fullImpactSpeed = 6f;
    [Tooltip("Impacts closer together than this (seconds) are merged into one.")]
    public float impactCooldown = 0.4f;
    [Tooltip("Hull radius (m) used to find what was hit.")]
    public float hullRadius = 1.2f;
    [Tooltip("Hitting the sea surface on the way down (the drop from the crane) counts as an impact.")]
    public bool splashImpact = true;

    [Header("Looking around the hull")]
    [Tooltip("How far (m) to look for rock around the hull.")]
    public float proximityRange = 10f;
    [Tooltip("How far (m) to look down for the seabed.")]
    public float seabedRange = 40f;
    [Tooltip("Checks per second (rock + seabed).")]
    [Range(1f, 20f)] public float lookRate = 5f;

    [Header("Read-only (for checking)")]
    [SerializeField] bool piloting;
    [SerializeField] float speed;
    [SerializeField] float forwardSpeed;
    [SerializeField] float heaveSpeed;
    [SerializeField] Vector3 localAcceleration;
    [SerializeField] Vector3 turnRates;   // pitch, yaw, roll (deg/s, own axes)
    [SerializeField] float realDepth;
    [SerializeField] string zone = "";
    [SerializeField] float nearestRock = -1f;
    [SerializeField] float seabedBelow = -1f;
    [SerializeField] float turbulence;
    [SerializeField] EncounterStage stage;
    [SerializeField] float threat;

    // ---------------------------------------------------------------- public read-outs
    /// <summary>True while the pilot can drive (after the drop from the crane). Most effects stay quiet before.</summary>
    public bool Piloting => piloting;
    /// <summary>World velocity (m/s).</summary>
    public Vector3 Velocity { get; private set; }
    /// <summary>Velocity in the submarine's own axes (x right, y up, z forward).</summary>
    public Vector3 LocalVelocity { get; private set; }
    /// <summary>Smoothed acceleration in the submarine's own axes (m/s²).</summary>
    public Vector3 LocalAcceleration => localAcceleration;
    /// <summary>Smoothed turn rates in the submarine's own axes: x = pitch (+ nose down), y = yaw (+ right), z = roll (+ left).</summary>
    public Vector3 TurnRates => turnRates;
    public float Speed => speed;
    /// <summary>0 at rest, 1 at cruise speed, more while boosting.</summary>
    public float Speed01 => cruiseSpeed > 0f ? speed / cruiseSpeed : 0f;
    public float ForwardSpeed => forwardSpeed;
    /// <summary>World up/down speed (m/s, + = rising).</summary>
    public float HeaveSpeed => heaveSpeed;
    /// <summary>-1 full descent .. +1 full ascent.</summary>
    public float Heave01 => Mathf.Clamp(heaveSpeed / Mathf.Max(0.01f, fullHeaveSpeed), -1f, 1f);
    /// <summary>-1 full left turn .. +1 full right turn.</summary>
    public float Turn01 => Mathf.Clamp(turnRates.y / Mathf.Max(0.01f, fullTurnRate), -1f, 1f);
    /// <summary>-1 full braking .. +1 full acceleration (forward axis).</summary>
    public float Surge01 => Mathf.Clamp(localAcceleration.z / Mathf.Max(0.01f, fullAcceleration), -1f, 1f);

    /// <summary>Real ocean depth (m) for the gauge, 0..11,000.</summary>
    public float RealDepth => realDepth;
    /// <summary>0 = Sunlight, 1 = Twilight, 2 = Midnight, 3 = Abyssal, 4 = Hadal (the trench).</summary>
    public int ZoneIndex { get; private set; }
    /// <summary>Continuous zone position: 0.0 top of the Sunlight zone ... 4.99 bottom of the trench. Use it to blend.</summary>
    public float ZoneBlend { get; private set; }
    public bool Underwater { get; private set; }

    /// <summary>Distance (m) to the nearest rock around the hull, or -1 if none within range.</summary>
    public float NearestRockDistance => nearestRock;
    /// <summary>Direction to the nearest rock (world), when there is one.</summary>
    public Vector3 NearestRockDirection { get; private set; }
    /// <summary>Distance (m) down to the seabed, or -1 if it is further than Seabed Range.</summary>
    public float SeabedDistance => seabedBelow;

    /// <summary>0..1: how rough the water feels right now (speed, currents, rock close by, the megalodon's wake).</summary>
    public float Turbulence01 => turbulence;
    /// <summary>Extra turbulence from outside (the megalodon passing, a current). Decays by itself.</summary>
    public float ExternalTurbulence { get; set; }
    /// <summary>Current flow at the submarine (m/s, world), from UnderwaterCurrentZone volumes.</summary>
    public Vector3 CurrentFlow { get; private set; }

    /// <summary>Encounter stage, set by MegalodonEncounter.</summary>
    public EncounterStage Stage { get => stage; set => stage = value; }
    /// <summary>0..1 danger level, set by MegalodonEncounter.</summary>
    public float Threat01 { get => threat; set => threat = Mathf.Clamp01(value); }

    /// <summary>The submarine's headlights (for effects that depend on them).</summary>
    public bool HeadlightsOn => controller != null && controller.headlightsOn;
    public SubmarineController Controller => controller;

    /// <summary>Fired once per hull impact (already merged and graded).</summary>
    public event Action<SubImpact> Impacted;
    /// <summary>Time of the last impact (Time.time).</summary>
    public float LastImpactTime { get; private set; } = -999f;
    public SubImpact LastImpact { get; private set; }

    // ---------------------------------------------------------------- internals
    SubmarineController controller;
    Behaviour locomotion;           // SubmarineLocomotion (the Orientation Cube's driver), if present
    Vector3 lastPos, lastVel, rawLocalAccel;
    Quaternion lastRot;
    bool hasLast;
    float nextLook;
    float lastSurfaceTime = -99f, lastYForSplash;
    readonly RaycastHit[] hits = new RaycastHit[16];

    void Awake()
    {
        Instance = this;
        controller = GetComponent<SubmarineController>();
        locomotion = GetComponent("SubmarineLocomotion") as Behaviour;
    }

    void OnEnable()
    {
        Instance = this;
        if (controller == null) controller = GetComponent<SubmarineController>();
        if (controller != null) controller.Impact += OnControllerImpact;
    }

    void OnDisable()
    {
        if (controller != null) controller.Impact -= OnControllerImpact;
        if (Instance == this) Instance = null;
    }

    bool IsPiloting()
    {
        if (locomotion != null) return locomotion.isActiveAndEnabled;
        return controller != null && controller.isActiveAndEnabled && controller.controlMovement;
    }

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        piloting = IsPiloting();
        Vector3 pos = transform.position;
        Quaternion rot = transform.rotation;
        if (!hasLast) { lastPos = pos; lastRot = rot; hasLast = true; }

        // ---- Velocity and acceleration (from the real movement) ----
        Vector3 vel = (pos - lastPos) / dt;
        if (!piloting && vel.sqrMagnitude > 2500f) vel = Vector3.zero;   // a teleport / re-parent, not movement
        Vector3 accelWorld = (vel - lastVel) / dt;

        // ---- Sudden change of speed = a bump the locomotion script handled by itself ----
        if (detectLocomotionImpacts && piloting && accelWorld.magnitude > impactDecelThreshold && !AllStopPressed())
        {
            float before = lastVel.magnitude;
            Vector3 dir = lastVel.sqrMagnitude > 0.01f ? lastVel.normalized : -accelWorld.normalized;
            ImpactSource src = FindWhatWasHit(lastPos, dir, out Vector3 point);
            if (point == Vector3.zero) point = pos + dir * hullRadius;
            RegisterImpact(Mathf.Max(before, accelWorld.magnitude * dt), point, src);
            accelWorld = Vector3.zero;   // keep the smoothed acceleration free of the spike
        }

        Velocity = vel;
        Vector3 local = Quaternion.Inverse(rot) * vel;
        LocalVelocity = local;
        rawLocalAccel = Quaternion.Inverse(rot) * accelWorld;
        float ka = 1f - Mathf.Exp(-dt / accelerationSmoothing);
        localAcceleration = Vector3.Lerp(localAcceleration, Vector3.ClampMagnitude(rawLocalAccel, 30f), ka);

        // ---- Turn rates (own axes) ----
        Quaternion delta = Quaternion.Inverse(lastRot) * rot;
        delta.ToAngleAxis(out float angle, out Vector3 axis);
        if (angle > 180f) angle -= 360f;
        Vector3 rates = float.IsNaN(axis.x) || float.IsInfinity(axis.x) ? Vector3.zero : axis * (angle / dt);
        if (rates.magnitude > 720f) rates = Vector3.zero;   // a snap (re-centre / re-parent), not a turn
        float kr = 1f - Mathf.Exp(-dt / rateSmoothing);
        turnRates = Vector3.Lerp(turnRates, rates, kr);
        speed = Mathf.Lerp(speed, vel.magnitude, kr);
        forwardSpeed = Mathf.Lerp(forwardSpeed, local.z, kr);
        heaveSpeed = Mathf.Lerp(heaveSpeed, vel.y, kr);

        lastPos = pos; lastRot = rot; lastVel = vel;

        // ---- Depth ----
        float y = pos.y;
        realDepth = AbyssalGarden.DepthZones.RealDepth(y);
        int zi = AbyssalGarden.DepthZones.IndexAt(y);
        ZoneIndex = zi;
        float top = AbyssalGarden.DepthZones.WorldTop(zi), bottom = AbyssalGarden.DepthZones.WorldBottom(zi);
        ZoneBlend = zi + Mathf.Clamp01(Mathf.InverseLerp(top, bottom, y));
        zone = AbyssalGarden.DepthZones.All[zi].name;
        float surface = OceanVizWorld.SurfaceY;
        bool under = y < surface - 0.5f;
        if (splashImpact && under && !Underwater && Time.time - lastSurfaceTime > 3f)
        {
            // Smoothed fall speed: the crane drop moves the submarine every frame, not every physics step.
            float fall = Mathf.Max(-heaveSpeed, (lastYForSplash - y) / dt);
            if (fall > 4f)
            {
                lastSurfaceTime = Time.time;
                RegisterImpact(fall, pos + Vector3.down * hullRadius, ImpactSource.Splash);
            }
        }
        lastYForSplash = y;
        Underwater = under;

        // ---- Currents ----
        CurrentFlow = UnderwaterCurrentZone.Sample(pos, out float currentTurb);

        // ---- Turbulence: speed, currents, nearby rock, the megalodon's wake ----
        float fromSpeed = Mathf.Clamp01((Speed01 - 0.6f) / 1.4f) * 0.6f;
        float fromRock = nearestRock > 0f ? Mathf.Clamp01(1f - nearestRock / proximityRange) * Mathf.Clamp01(Speed01) * 0.35f : 0f;
        float target = Mathf.Clamp01(Mathf.Max(fromSpeed, currentTurb, fromRock, ExternalTurbulence));
        turbulence = Mathf.Lerp(turbulence, target, 1f - Mathf.Exp(-dt * 2f));
        ExternalTurbulence = Mathf.MoveTowards(ExternalTurbulence, 0f, dt * 0.5f);
        if (!under) turbulence = Mathf.Lerp(turbulence, 0f, 1f - Mathf.Exp(-dt * 4f));

        if (Time.time >= nextLook)
        {
            nextLook = Time.time + 1f / lookRate;
            LookAround(pos, rot);
        }
    }

    // SubmarineLocomotion's emergency all-stop (R) also stops instantly: not an impact.
    static bool AllStopPressed()
    {
        var kb = UnityEngine.InputSystem.Keyboard.current;
        return kb != null && kb.rKey.isPressed;
    }

    // ---------------------------------------------------------------- impacts
    void OnCollisionEnter(Collision c)
    {
        // Physical bumps: a fish or the megalodon swimming into the hull.
        Vector3 point = c.contactCount > 0 ? c.GetContact(0).point : c.transform.position;
        RegisterImpact(c.relativeVelocity.magnitude, point, Classify(c.collider));
    }

    void OnControllerImpact(float impactSpeed)
    {
        // SubmarineController's own rock look-ahead (only when it drives). Physical bumps also arrive here,
        // but OnCollisionEnter above already counted those (merged by the cooldown).
        Vector3 dir = Velocity.sqrMagnitude > 0.01f ? Velocity.normalized : transform.forward;
        RegisterImpact(impactSpeed, transform.position + dir * hullRadius, ImpactSource.Rock);
    }

    /// <summary>
    /// Report an impact from any script (e.g. MegalodonEncounter's bite). Every module reacts to it:
    /// sound, camera, NOVA jolt, particles, hull integrity, warning lights.
    /// </summary>
    public void ReportImpact(float impactSpeed, Vector3 worldPoint, ImpactSource source) => RegisterImpact(impactSpeed, worldPoint, source);

    void RegisterImpact(float impactSpeed, Vector3 worldPoint, ImpactSource source)
    {
        float strength = Mathf.Clamp01(impactSpeed / Mathf.Max(0.1f, fullImpactSpeed));
        if (source == ImpactSource.Megalodon) strength = Mathf.Max(strength, 0.75f);
        if (strength < 0.05f) return;

        // Merge hits that arrive together (one bump is often seen by two detectors).
        if (Time.time - LastImpactTime < impactCooldown && strength <= LastImpact.strength01 * 1.5f
            && !(source == ImpactSource.Megalodon && LastImpact.source != ImpactSource.Megalodon))
            return;

        Vector3 localDir = transform.InverseTransformDirection(worldPoint - transform.position);
        localDir = localDir.sqrMagnitude > 0.0001f ? localDir.normalized : Vector3.forward;
        var info = new SubImpact { strength01 = strength, speed = impactSpeed, point = worldPoint, localDirection = localDir, source = source };
        LastImpact = info;
        LastImpactTime = Time.time;
        Impacted?.Invoke(info);
    }

    ImpactSource FindWhatWasHit(Vector3 from, Vector3 dir, out Vector3 point)
    {
        point = Vector3.zero;
        int n = Physics.SphereCastNonAlloc(from, hullRadius * 0.5f, dir, hits, hullRadius + 3f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        ImpactSource src = ImpactSource.Rock;
        for (int i = 0; i < n; i++)
        {
            Collider col = hits[i].collider;
            if (col == null || col.transform.IsChildOf(transform)) continue;
            if (hits[i].distance < best)
            {
                best = hits[i].distance;
                point = hits[i].distance > 0f ? hits[i].point : col.ClosestPoint(from);
                src = Classify(col);
            }
        }
        return src;
    }

    static ImpactSource Classify(Collider col)
    {
        if (col == null) return ImpactSource.Other;
        if (col.GetComponentInParent<MegalodonChase>() != null) return ImpactSource.Megalodon;
        if (col.GetComponentInParent<OceanVizFish>() != null || MarineCreature.IsCreature(col)) return ImpactSource.Creature;
        Rigidbody body = col.attachedRigidbody;
        if (body != null && !body.isKinematic) return ImpactSource.Creature;
        return ImpactSource.Rock;
    }

    // ---------------------------------------------------------------- rock and seabed around the hull
    static readonly Vector3[] LookDirs =
    {
        new Vector3(0, 0, 1), new Vector3(0.7f, 0, 0.7f), new Vector3(-0.7f, 0, 0.7f), new Vector3(1, 0, 0), new Vector3(-1, 0, 0),
        new Vector3(0, 1, 0), new Vector3(0, -1, 0), new Vector3(0, 0, -1), new Vector3(0, 0.6f, 0.8f), new Vector3(0, -0.6f, 0.8f),
    };

    void LookAround(Vector3 pos, Quaternion rot)
    {
        float best = float.MaxValue;
        Vector3 bestDir = Vector3.zero;
        foreach (Vector3 d in LookDirs)
        {
            Vector3 dir = rot * d.normalized;
            if (CastRock(pos, dir, proximityRange + hullRadius, out float dist) && dist < best) { best = dist; bestDir = dir; }
        }
        nearestRock = best < float.MaxValue ? Mathf.Max(0f, best - hullRadius) : -1f;
        NearestRockDirection = bestDir;

        seabedBelow = CastRock(pos, Vector3.down, seabedRange + hullRadius, out float down) ? Mathf.Max(0f, down - hullRadius) : -1f;
    }

    bool CastRock(Vector3 from, Vector3 dir, float range, out float distance)
    {
        distance = float.MaxValue;
        int n = Physics.RaycastNonAlloc(from, dir, hits, range, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            Collider col = hits[i].collider;
            if (col == null || col.transform.IsChildOf(transform)) continue;
            if (Classify(col) != ImpactSource.Rock) continue;   // fish don't count as rock
            if (hits[i].distance < distance) distance = hits[i].distance;
        }
        return distance < float.MaxValue;
    }
}
