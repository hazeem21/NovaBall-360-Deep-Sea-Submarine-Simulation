using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One OceanViz animal in The Meg. It swims EXACTLY like OceanViz's boids (OceanViz3 BoidSystem.cs, ported from ECS to
/// a MonoBehaviour), with each species' own numbers from OceanViz's entity_properties.json (OceanVizSpecies):
///
///  - SCHOOLING: the fish in the same grid cell (cell_radius) of its school give it alignment (their average heading)
///    and separation (away from their middle), each times the species' weight.
///  - RANDOM SWIMMING: the school has one target that glides to a new random place every state_change_timer_min..max
///    seconds (OceanVizSchool). Each fish aims at that target plus its own slowly drifting offset (three sine waves with
///    their own phase and frequency, 7.5 m; 5.75 m flat for seabed animals), so the school breathes and spreads.
///  - SPEED STATES: each time the target moves, every fish picks a new speed between speed_modifier_min and
///    speed_modifier_max, eases into it at state_transition_speed, with a small sine jitter on top.
///  - STEERING: heading = forward + dt * (wish - forward) * max_turn_rate, never more than max_turn_rate radians a
///    second, and never steeper than max_vertical_angle (+ a random -15..20 degrees per fish).
///  - DANGER: rock ahead and predators (sharks, the megalodon... and the submarine, for animals scared of it) are blended
///    in as OceanViz does; prey near a predator jumps to 3x speed.
///  - ANIMATION: the OceanViz fish shader's clock runs at animation_speed x the current speed, and the body bends into
///    turns (OceanViz's _CurrentVector: turn rate x 0.5, max 0.3, eased).
///
/// The Rigidbody stays (rocks and the submarine are solid), but the swimming sets its velocity directly every physics
/// step, as OceanViz moves its boids. The setup tool (Tools > OceanViz Fish) adds this to every fish prefab.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class OceanVizFish : MonoBehaviour
{
    [Header("Swimming")]
    [Tooltip("Swimming speed at speed modifier 1 (metres per second): OceanViz's move_speed.")]
    public float speed = 1f;
    [Tooltip("Only for animals OceanViz doesn't have: how fast it can turn (degrees per second).")]
    public float turnRate = 60f;
    [Tooltip("Crawl along the seabed instead of swimming (for crabs).")]
    public bool onSeabed;
    [Tooltip("Always stay at least this far below the surface (m).")]
    public float minDepth = 2f;
    [Tooltip("Cruise at least this many of its own body lengths per second, so an animal you made bigger in the scene " +
             "than in OceanViz doesn't flap on the spot. Never above 3 m/s from this rule. 0 = OceanViz's move_speed only.")]
    public float minBodyLengthsPerSecond = 2f;
    [Tooltip("Never slower than this (m/s) at speed modifier 1. Not used for crawlers or drifters (e.g. jellyfish).")]
    public float minSwimSpeed = 0.8f;
    [Tooltip("A drifter (jellyfish): keeps its own slow Speed, the two minimums above are not used.")]
    public bool drifter;

    [Header("Animation")]
    [Tooltip("How fast the body wiggles (OceanViz 'animation_speed'). Taken from OceanViz's file when the species is in it.")]
    public float animationSpeed = 5f;

    [Header("Appearing")]
    [Tooltip("Seconds to dissolve in when the ecosystem brings this animal in, and out when it leaves.")]
    public float fadeTime = 1.5f;

    [Header("Read-only (for checking)")]
    [SerializeField] string oceanVizSpecies;
    [SerializeField] float speedModifier = 1f;
    [SerializeField] float bend;

    [HideInInspector] public float placedScale;   // the size the setup tool gave it, so the tool can see if you resized it
    [HideInInspector] public Vector3 navSteer;   // set by FishNavigator: the way around the rock

    /// <summary>OceanViz's water current (LocationScript: on by default). Drifts small animals (1 m or less) sideways.</summary>
    public static bool WaterCurrentEnabled = true;

    public Vector3 Position => rb != null ? rb.position : transform.position;
    public Vector3 Velocity => rb != null ? rb.linearVelocity : Vector3.zero;
    public float BodyLength => bodyLength;
    public OceanVizSchool School => school;
    public OceanVizSpecies Species => species;
    /// <summary>OceanViz's MoveSpeedModifier: this fish's speed right now, relative to Speed.</summary>
    public float SpeedModifier => speedModifier;
    /// <summary>How solid it is drawn right now: 0 invisible .. 1 fully there (dissolving in/out between).</summary>
    public float Fade => fade;
    /// <summary>Drawn by a camera right now (any of its renderers).</summary>
    public bool IsVisible
    {
        get
        {
            if (renderers == null) return false;
            foreach (Renderer r in renderers) if (r != null && r.isVisible) return true;
            return false;
        }
    }
    /// <summary>Fully dissolved away (after FadeOut): the spawner can remove it now.</summary>
    public bool FadedOut => fade <= 0f && fadeTarget <= 0f;
    /// <summary>The fastest it may turn right now (degrees/second).</summary>
    public float TurnLimit { get; private set; } = 60f;

    static readonly int AccumulatedTimeId = Shader.PropertyToID("_AccumulatedTime");
    static readonly int AnimationSpeedId = Shader.PropertyToID("_AnimationSpeed");
    static readonly int CurrentVectorId = Shader.PropertyToID("_CurrentVector");
    static readonly int FadeId = Shader.PropertyToID("_Fade");

    // OceanViz BoidSystem constants.
    const float BendGain = 0.5f;
    const float BendMaxAbs = 0.3f;
    const float BendFlipTime = 0.4f;
    const float BendSlewRate = 2f * BendMaxAbs / BendFlipTime;
    const float BendAngularDeadzone = 0.08f;
    const float BendReturnSpeedMultiplier = 4f;
    const float BendZeroEpsilon = 0.008f;
    const float PredatorSizeToRadius = 1f;
    const float OpenWaterTargetOffset = 7.5f, SeabedTargetOffset = 5.75f;
    // OceanViz LocationScript water current defaults.
    const float CurrentNoiseScale = 400f, CurrentNoiseSpeed = 0.02f, CurrentStrength = 5f, CurrentMaxAffectedSize = 1f;
    static readonly Vector2 CurrentDirection = new Vector2(1f, -2.17f).normalized;

    /// <summary>Every active predator (OceanViz 'predator': sharks, marlin, the megalodon...). Prey keep away from them.</summary>
    static readonly List<OceanVizFish> predators = new List<OceanVizFish>();

    Rigidbody rb;
    Renderer[] renderers;
    Animation legacyAnimation;
    MaterialPropertyBlock block;
    OceanVizSchool school;
    OceanVizSpecies species;
    float bodyLength = 0.5f, bodyRadius = 0.1f, halfHeight = 0.1f;
    float fade = 1f, fadeTarget = 1f;     // 0 = invisible, 1 = fully there (FishAdvancedShaderGraph's _Fade)

    // OceanViz BoidUnique, per fish.
    float targetSpeedModifier = 1f;
    float maxVerticalAngleOffset;
    Vector3 offsetPhase, offsetFrequency;
    float jitterPhase;
    Vector3 previousHeading;
    float bendTarget;
    float animTime;

    // Nearest obstacle (rock, the submarine, other animals), from the look-ahead and from bumps.
    bool hasObstacle;
    Vector3 obstaclePoint;
    float obstacleUntil;
    // Nearest predator (worked out every 8th step).
    bool hasPredator;
    Vector3 predatorPos;
    float predatorHalf;

    const float BigBody = 3f;                         // m
    const float FullRateDistance = 12f;               // m from the camera: closer fish steer every physics step
    const float MaxEarlyDodge = 20f;                  // m: how much earlier it dodges a fast submarine
    const float StuckCheckEvery = 2f;                 // s
    float halfWidth = 0.1f;
    Vector3 rockPush;                                 // the way out of the rock its body touches (zero = free)
    Vector3 stuckFrom;
    float nextStuckCheck;
    int stuckChecks;
    /// <summary>It has hardly moved for a while (caught in rock): OceanVizSpawner gives it a new place.</summary>
    public bool Stuck => stuckChecks >= 3;
    float skippedTime;
    int obstacleMask, groundMask, step;
    int ignoredHull;                                  // OceanVizSchool.HullState when collisions were last switched off
    Collider body;                                    // its own Box Collider
    static readonly RaycastHit[] castHits = new RaycastHit[8];

    // A giant can't spin like a small fish: the bigger the body, the slower its fastest turn (degrees/second).
    float SizeTurnCap => Mathf.Max(6f, 3000f / Mathf.Max(1f, bodyLength));

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.useGravity = false;                                    // fish float
        rb.isKinematic = false;
        rb.constraints = RigidbodyConstraints.FreezeRotation;     // a bump can't spin it; it steers itself
        rb.interpolation = RigidbodyInterpolation.Interpolate;    // smooth movement on screen
        rb.collisionDetectionMode = CollisionDetectionMode.Discrete;   // slow swimmers: the cheap kind is enough
        rb.linearDamping = 0f;                                    // the swimming sets the velocity itself

        int layer = gameObject.layer;
        // Animals don't bump into each other (OceanViz's boids don't either): hundreds of them packed around the
        // camera made the physics very slow.
        if (layer != 0)
        {
            Physics.IgnoreLayerCollision(layer, layer, true);
            OceanNav.SkipLayers |= 1 << layer;
        }
        groundMask = layer != 0 ? ~(1 << layer) : Physics.DefaultRaycastLayers;   // crawlers stand on the ground, not on fish
        body = GetComponent<Collider>();

        renderers = GetComponentsInChildren<Renderer>();
        legacyAnimation = GetComponentInChildren<Animation>();
        block = new MaterialPropertyBlock();

        // Body size, from the Box Collider the setup tool made.
        var box = GetComponent<BoxCollider>();
        Vector3 size = box != null ? Vector3.Scale(box.size, transform.lossyScale) : Vector3.one * 0.5f;
        bodyLength = Mathf.Max(size.x, size.y, size.z);
        bodyRadius = Mathf.Max(0.05f, Mathf.Min(size.x, size.y) * 0.5f);
        halfHeight = size.y * 0.5f;
        halfWidth = size.x * 0.5f;
        // Small fish only look out for rock; big animals still steer around each other.
        obstacleMask = layer != 0 && bodyLength < BigBody ? Physics.DefaultRaycastLayers & ~(1 << layer) : Physics.DefaultRaycastLayers;

        // OceanViz's behaviour for this species (or its defaults for an animal OceanViz doesn't have).
        species = OceanVizSpecies.For(name);
        if (species != null)
        {
            animationSpeed = species.animation_speed;
            onSeabed |= species.seabed_bound;
        }
        else species = OceanVizSpecies.Default(speed, animationSpeed, onSeabed);
        oceanVizSpecies = species.fromOceanViz ? species.name : "(not in OceanViz: defaults)";

        bool jelly = drifter || name.IndexOf("Jellyfish", System.StringComparison.OrdinalIgnoreCase) >= 0;
        if (!onSeabed && !jelly)
            speed = Mathf.Max(speed, minSwimSpeed, Mathf.Min(bodyLength * minBodyLengthsPerSecond, 3f));

        school = GetComponentInParent<OceanVizSchool>();
        if (school == null) school = gameObject.AddComponent<OceanVizSchool>();

        // OceanViz BoidSchoolSpawnSystem: per-fish randomness.
        maxVerticalAngleOffset = Random.Range(-15f, 20f);
        animTime = Random.Range(-100f, 100f);
        offsetPhase = new Vector3(Random.value, Random.value, Random.value) * (2f * Mathf.PI);
        offsetFrequency = 0.85f * new Vector3(Random.Range(0.71f, 1.39f), Random.Range(0.77f, 1.43f), Random.Range(0.83f, 1.49f));
        jitterPhase = Random.value * 2f * Mathf.PI;
        targetSpeedModifier = speedModifier = 1f;
        previousHeading = transform.forward;
        step = Random.Range(0, 16);   // spread the look-ahead checks over the physics steps
    }

    void OnEnable()
    {
        if (school != null)
        {
            school.Join(this);
            // School mates don't collide (on the Fish layer no animals do, so only needed for one without that layer).
            if (body != null && gameObject.layer == 0)
                foreach (OceanVizFish other in school.Members)
                    if (other != null && other != this && other.body != null) Physics.IgnoreCollision(body, other.body, true);
        }
        if (species != null && species.predator && !predators.Contains(this)) predators.Add(this);
        IgnoreSubmarine();
        // (Re)start the bone animation every time the animal is switched on: the ecosystem re-uses animals.
        if (legacyAnimation != null && legacyAnimation.GetClipCount() > 0)
        {
            legacyAnimation.wrapMode = WrapMode.Loop;
            legacyAnimation.Play();
            foreach (AnimationState state in legacyAnimation) state.time = Random.value * state.length;
        }
    }

    // No physics bumps with the submarine (they would shake it): the swimming itself keeps the animals off the hull.
    void IgnoreSubmarine()
    {
        ignoredHull = OceanVizSchool.HullState;
        if (body == null) return;
        foreach (Collider c in OceanVizSchool.SubmarineColliders)
            if (c != null && c.enabled && c.gameObject.activeInHierarchy) Physics.IgnoreCollision(body, c, true);
    }

    void OnDisable()
    {
        if (school != null) school.Leave(this);
        predators.Remove(this);
    }

    /// <summary>Start invisible and dissolve in (the ecosystem just brought this animal in).</summary>
    public void FadeIn() { fade = 0f; fadeTarget = 1f; }
    /// <summary>Dissolve away (the ecosystem is sending this animal back to the pool).</summary>
    public void FadeOut() { fadeTarget = 0f; }
    /// <summary>Fully there at once (no fade).</summary>
    public void ShowNow() { fade = fadeTarget = 1f; }

    /// <summary>
    /// The school's target just moved to a new place (OceanViz's state change): pick a new speed for this fish,
    /// unless it is escaping a predator.
    /// </summary>
    public void OnStateChange()
    {
        if (targetSpeedModifier > species.speed_modifier_max && hasPredator) return;   // escaping: keep the burst
        targetSpeedModifier = Random.Range(species.speed_modifier_min, species.speed_modifier_max);
    }

    /// <summary>Moves the animal somewhere else at once (the ecosystem re-using it), and stops any old speed.</summary>
    public void Teleport(Vector3 position, Quaternion rotation)
    {
        transform.SetPositionAndRotation(position, rotation);
        if (rb == null) rb = GetComponent<Rigidbody>();
        if (rb == null) return;
        rb.position = position;
        rb.rotation = rotation;
        if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
        hasObstacle = false; hasPredator = false;
        previousHeading = rotation * Vector3.forward;
        bendTarget = bend = 0f;
        rockPush = Vector3.zero;
        stuckChecks = 0;
        stuckFrom = position;
        nextStuckCheck = Time.time + StuckCheckEvery;
    }

    void Update()
    {
        fade = Mathf.MoveTowards(fade, fadeTarget, Time.deltaTime / Mathf.Max(0.05f, fadeTime));
        float shownFade = fade * fade * (3f - 2f * fade);   // ease in and out
        if (block == null) block = new MaterialPropertyBlock();   // lost when scripts are recompiled during Play
        foreach (Renderer r in renderers)
        {
            if (r == null || !r.isVisible) continue;   // off screen: the clock keeps running, nothing to draw
            r.GetPropertyBlock(block);
            block.SetFloat(AccumulatedTimeId, animTime);
            block.SetFloat(AnimationSpeedId, animationSpeed * speedModifier);
            block.SetVector(CurrentVectorId, new Vector4(bend, 0f, 0f, 0f));
            block.SetFloat(FadeId, shownFade);
            r.SetPropertyBlock(block);
        }
        // A model with its own bone animation plays it at the swimming speed, like the shader wiggle.
        if (legacyAnimation != null)
            foreach (AnimationState state in legacyAnimation) state.speed = speedModifier;
    }

    // ------------------------------------------------------------------------------------------ OceanViz steering

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        if (dt <= 0f) return;
        if (ignoredHull != OceanVizSchool.HullState) IgnoreSubmarine();
        Vector3 pos = rb.position;
        // Small fish farther from the camera steer every 2nd step (they keep swimming in between): half the cost.
        if (skippedTime <= 0f && bodyLength < BigBody && school.FollowsCamera
            && !OceanVizSchool.NearHull(pos, 8f)
            && (pos - OceanVizSchool.CameraAreaCentre).sqrMagnitude > FullRateDistance * FullRateDistance)
        {
            skippedTime = dt;
            return;
        }
        dt += skippedTime;
        skippedTime = 0f;
        float time = Time.time;
        OceanVizSpecies sp = species;
        Vector3 forward = rb.rotation * Vector3.forward;
        bool overridden = school.Overridden;
        bool seabed = onSeabed;
        bool ramming = overridden && school.OverrideTarget != null;   // the megalodon charging the submarine

        // 1. Alignment and separation from the fish in the same cell (OceanViz counts itself in too).
        school.GetCell(pos, out int neighbours, out Vector3 cellForward, out Vector3 cellPosition);
        Vector3 alignment = Vector3.zero, separation = Vector3.zero;
        if (neighbours > 0)
        {
            alignment = sp.alignment_weight * SafeNormal(cellForward / neighbours - forward);
            separation = sp.separation_weight * SafeNormal(pos * neighbours - cellPosition);
        }

        // 2. The school's target, plus this fish's own drifting offset (none while hunting: straight at the prey).
        Vector3 target = school.Target;
        if (!overridden) target += TargetOffset(time, seabed);
        Vector3 toTarget = target - pos;
        if (seabed) toTarget.y = 0f;
        Vector3 targetHeading;
        if (navSteer != Vector3.zero && !overridden) targetHeading = sp.target_weight * navSteer.normalized;   // around rock
        else if (overridden && toTarget.sqrMagnitude < bodyLength * bodyLength * 0.25f) targetHeading = forward;   // prey inside its body: carry on through
        else targetHeading = sp.target_weight * SafeNormal(toTarget);
        Vector3 normalHeading = SafeNormal(alignment + separation + targetHeading, forward);

        // 3. The nearest obstacle (look ahead every 8th step, 16th for low-detail schools: it looks 2 seconds ahead).
        int every = school.LowDetail ? 15 : 7;
        if ((++step & every) == 0) LookAhead(forward);
        if (!seabed && (step & (bodyLength >= BigBody ? 3 : 15)) == 0) FeelRock(pos, forward);
        CheckStuck(pos, time);
        if (hasObstacle && time > obstacleUntil) hasObstacle = false;
        float obstacleRadius = sp.obstacle_aversion_distance + bodyLength * (ramming ? 0.15f : 0.5f);   // charging: rock nearby doesn't scare it off
        float obstacleDistance = float.MaxValue, tObstacle = 0f, obstacleBlend = 0.001f;
        Vector3 avoidObstacle = Vector3.zero;
        if (hasObstacle)
        {
            Vector3 away = pos - obstaclePoint;
            obstacleDistance = away.magnitude;
            avoidObstacle = obstaclePoint + SafeNormal(away) * obstacleRadius - pos;
            obstacleBlend = Mathf.Max(0.001f, obstacleRadius * 0.5f);
            tObstacle = Mathf.Clamp01(-(obstacleDistance - obstacleRadius) / obstacleBlend);
        }

        // 4. The nearest predator (prey only).
        bool preyInRange = false;
        float tPredator = 0f;
        Vector3 blendedAvoid = hasObstacle ? avoidObstacle : normalHeading;
        if (sp.prey || school.Scared)
        {
            if ((step & 7) == 0) FindPredator(pos);
            if (hasPredator)
            {
                Vector3 away = pos - predatorPos;
                float predatorDistance = away.magnitude;
                preyInRange = predatorDistance < sp.obstacle_aversion_distance + 2f + predatorHalf;
                float predatorRadius = sp.obstacle_aversion_distance + predatorHalf;
                Vector3 avoidPredator = predatorPos + SafeNormal(away) * predatorRadius - pos;
                float predatorBlend = Mathf.Max(0.001f, predatorRadius * 0.5f);
                tPredator = Mathf.Clamp01(-(predatorDistance - predatorRadius) / predatorBlend);
                float band = Mathf.Max(obstacleBlend, predatorBlend);
                float switchWeight = Mathf.Clamp01(0.5f + (obstacleDistance - predatorDistance) / (2f * band));
                blendedAvoid = SafeNormal(Vector3.Lerp(avoidObstacle, avoidPredator, switchWeight), normalHeading);
            }
        }

        // 5. Turn towards the wish, at the species' turn rate.
        float tAvoid = Mathf.Max(tObstacle, tPredator);
        Vector3 targetForward = SafeNormal(Vector3.Lerp(normalHeading, blendedAvoid, tAvoid), forward);

        Vector3 along = SwimAlong(pos, seabed);

        // 5a. The submarine's hull: never closer than Submarine Clearance. Turns away before, harder the closer. If the
        // submarine is coming at it, it starts earlier and dodges sideways, out of the submarine's path.
        float hullGap = ramming ? bodyLength * 0.45f : OceanVizSchool.SubmarineClearance + bodyLength * 0.5f;   // its nose/tail to the hull (charging: nose against it)
        float hullWarn = hullGap + 1.5f + speed * speedModifier + bodyLength * 0.5f;
        float tHull = 0f, hullDistance = float.MaxValue, closing = 0f;
        Vector3 hullAway = Vector3.zero, dodge = Vector3.zero;
        if (OceanVizSchool.TryNearestHull(pos, hullWarn + MaxEarlyDodge, out hullDistance, out hullAway))
        {
            if (seabed) hullAway = Flat(hullAway, hullAway);
            OceanVizSchool.TryGetSubmarine(out Vector3 subPos, out Vector3 subVelocity);
            closing = Mathf.Max(0f, Vector3.Dot(subVelocity - along, hullAway));   // how fast it really comes closer
            hullWarn += Mathf.Min(closing * 0.75f, MaxEarlyDodge);
            tHull = Mathf.Clamp01(1f - (hullDistance - hullGap) / Mathf.Max(0.01f, hullWarn - hullGap));
            dodge = hullAway;
            if (closing > 0.5f)
            {
                Vector3 side = Vector3.ProjectOnPlane(pos - subPos, subVelocity);
                if (seabed) side.y = 0f;
                if (side.sqrMagnitude < 0.01f) side = Vector3.Cross(Vector3.up, subVelocity);
                dodge = SafeNormal(hullAway * 0.3f + SafeNormal(side, hullAway), hullAway);
            }
            Vector3 slide = targetForward - hullAway * Mathf.Min(0f, Vector3.Dot(targetForward, hullAway));   // no heading into it
            if (!ramming) targetForward = SafeNormal(Vector3.Lerp(targetForward, SafeNormal(slide + dodge * 1.5f, dodge), tHull), forward);
        }
        if (seabed) targetForward = Flat(targetForward, forward);
        float turnDegrees = overridden ? school.OverrideTurnRate
                          : sp.fromOceanViz ? sp.max_turn_rate * Mathf.Rad2Deg : turnRate;
        turnDegrees = Mathf.Min(turnDegrees, SizeTurnCap);
        TurnLimit = turnDegrees;
        float turn = turnDegrees * Mathf.Deg2Rad * (1f + tHull * 2f);   // dodging the submarine: turns faster
        Vector3 next = SafeNormal(forward + dt * (targetForward - forward) * turn, forward);

        // Never steeper than the species allows (+ this fish's own offset).
        if (seabed) next = Flat(next, forward);
        else
        {
            float maxVertical = ramming ? 75f : overridden ? 45f : Mathf.Max(0f, sp.max_vertical_angle + maxVerticalAngleOffset);
            next = ClampVertical(next, maxVertical);
        }

        // Stay inside this species' depths (OceanViz's boundary steering) and under the surface.
        if (!overridden && !seabed) next = KeepInside(pos, next);
        float surfaceGap = Mathf.Max(minDepth, halfHeight + bodyLength * 0.25f);
        if (pos.y > OceanVizWorld.SurfaceY - surfaceGap && next.y > -0.2f) next = SafeNormal(new Vector3(next.x, -0.3f, next.z), forward);

        // Never more than the turn rate this step.
        float maxAngle = turn * dt;
        if (Vector3.Angle(forward, next) * Mathf.Deg2Rad > maxAngle)
            next = Vector3.RotateTowards(forward, next, maxAngle, 0f).normalized;

        // 6. Speed: prey near a predator bursts away at 3x.
        if (sp.prey || school.Scared)
        {
            if (preyInRange || school.Fleeing) targetSpeedModifier = OceanVizSpecies.EscapeSpeedModifier;
            else if (targetSpeedModifier > sp.speed_modifier_max) targetSpeedModifier = sp.speed_modifier_max;
        }
        float swimSpeed = overridden ? school.OverrideSpeed : speed * speedModifier;
        Vector3 velocity = next * swimSpeed;
        if (!overridden && !sp.predator) velocity += WaterCurrent(pos, time, sp);
        if (seabed) velocity.y = HoldOnSeabed(pos);

        velocity += along;

        // Part of its body touches rock: glide out of it, and stop pushing into it.
        if (rockPush != Vector3.zero)
        {
            Vector3 way = rockPush.normalized;
            velocity -= way * Mathf.Min(0f, Vector3.Dot(velocity, way));
            velocity += Vector3.ClampMagnitude(rockPush * 3f, 8f);
        }

        // Keep off the hull, whatever it was doing.
        if (tHull > 0f)
        {
            if (!ramming) velocity += dodge * Mathf.Min(closing, 15f) * tHull;                             // out of the submarine's path
            float close = Mathf.Clamp01(1f - (hullDistance - hullGap) / 1.5f);
            float inward = closing - Vector3.Dot(velocity - along, hullAway);
            if (inward > 0f) velocity += hullAway * inward * close;                          // never faster towards it than it comes
            if (hullDistance < hullGap) rb.position = pos + hullAway * (hullGap - hullDistance);   // too close or inside: out at once
        }

        // Hard ceiling: never leave the water.
        float roof = OceanVizWorld.SurfaceY - Mathf.Max(minDepth * 0.5f, surfaceGap * 0.8f);
        if (pos.y > roof) velocity.y = Mathf.Min(velocity.y, -0.5f - (pos.y - roof) * 2f);

        rb.linearVelocity = velocity;
        rb.MoveRotation(Quaternion.LookRotation(next, Vector3.up));

        // 7. OceanViz PostSteer: body bend from the turn, animation clock, speed easing.
        UpdateBend(next, dt);
        animTime += dt * animationSpeed * speedModifier;
        if (animTime >= 1000000f) animTime -= 1000000f;
        SmoothSpeed(time, dt);
    }

    // Swimming along with a fast submarine (OceanVizSpawner): only in open water, never into rock, out of the sea or out
    // of this species' depths. An animal that can't come along is left behind, and the spawner brings it back later.
    Vector3 SwimAlong(Vector3 pos, bool seabed)
    {
        Vector3 v = OceanVizSchool.SwimAlong;
        if (seabed || v == Vector3.zero || !school.FollowsCamera) return Vector3.zero;
        // Fallen back to the edge of the area around you: keep up completely, so it is not lost.
        Vector3 behind = pos - OceanVizSchool.CameraAreaCentre;
        if (Vector3.Dot(behind, v) < 0f && behind.sqrMagnitude > 0.5f * OceanVizSchool.CameraAreaRadius * OceanVizSchool.CameraAreaRadius)
            v += v.normalized * OceanVizSchool.PassingSpeed;
        if (v.y > 0f && pos.y > school.TopY - 2f || v.y < 0f && pos.y < school.BottomY + 2f) v.y = 0f;
        if ((step & 7) == 0) alongBlocked = rockPush != Vector3.zero || OceanVizWorld.IsRock(pos + v * 0.25f) || OceanVizWorld.IsRock(pos + v * 0.6f);
        return alongBlocked ? Vector3.zero : v;
    }
    bool alongBlocked;

    Vector3 TargetOffset(float time, bool seabed)
    {
        Vector3 o = new Vector3(Mathf.Sin(time * offsetFrequency.x + offsetPhase.x),
                                Mathf.Sin(time * offsetFrequency.y + offsetPhase.y),
                                Mathf.Sin(time * offsetFrequency.z + offsetPhase.z));
        if (seabed) { o.y = 0f; return SafeNormal(o, Vector3.right) * SeabedTargetOffset; }
        return SafeNormal(o, Vector3.right) * OpenWaterTargetOffset;
    }

    void UpdateBend(Vector3 heading, float dt)
    {
        Vector3 now = Flat(heading, Vector3.forward), before = Flat(previousHeading, now);
        float angularVelocity = Vector3.SignedAngle(before, now, Vector3.up) * Mathf.Deg2Rad / dt;
        float absW = Mathf.Abs(angularVelocity);
        angularVelocity = absW <= BendAngularDeadzone ? 0f : Mathf.Sign(angularVelocity) * (absW - BendAngularDeadzone);
        bendTarget = Mathf.Clamp(angularVelocity * BendGain, -BendMaxAbs, BendMaxAbs);
        previousHeading = heading;

        float goal = bendTarget, rate = BendSlewRate;
        if (Mathf.Abs(goal) <= BendZeroEpsilon) { goal = 0f; rate *= BendReturnSpeedMultiplier; }
        bend = Mathf.MoveTowards(bend, goal, rate * dt);
    }

    void SmoothSpeed(float time, float dt)
    {
        OceanVizSpecies sp = species;
        float target = targetSpeedModifier;
        if (target <= sp.speed_modifier_max)
        {
            float oscillation = Mathf.Sin(jitterPhase + time * OceanVizSpecies.SpeedJitterFrequency);
            target = Mathf.Clamp(target * (1f + OceanVizSpecies.SpeedJitterAmplitude * oscillation), sp.speed_modifier_min, sp.speed_modifier_max);
        }
        float k = Mathf.Max(0.0001f, sp.state_transition_speed);
        speedModifier = Mathf.Lerp(speedModifier, target, 1f - Mathf.Exp(-k * dt));
    }

    // OceanViz's water current: a slowly moving noise field pushes small, non-predator animals sideways.
    Vector3 WaterCurrent(Vector3 pos, float time, OceanVizSpecies sp)
    {
        if (!WaterCurrentEnabled || bodyLength > CurrentMaxAffectedSize) return Vector3.zero;
        float influence = sp.water_current_influence < 0f ? 1f : sp.water_current_influence;
        if (influence <= 0f) return Vector3.zero;
        Vector2 uv = new Vector2(pos.x, pos.z) / CurrentNoiseScale + CurrentDirection * time * CurrentNoiseSpeed;
        float force = (Mathf.PerlinNoise(uv.x, uv.y) - 0.5f) * 2f;
        float sizeMultiplier = Mathf.Lerp(2f, 1f, Mathf.Clamp01(bodyLength / CurrentMaxAffectedSize));
        float current = sp.move_speed * CurrentStrength * sizeMultiplier * influence;   // OceanViz's own move_speed
        Vector2 v = CurrentDirection * force * current;
        return new Vector3(v.x, 0f, v.y);
    }

    // Keeps the heading inside the species' depth band: the farther outside, the harder it turns back.
    Vector3 KeepInside(Vector3 pos, Vector3 heading)
    {
        float outside = 0f, dir = 0f;
        if (pos.y > school.TopY) { outside = pos.y - school.TopY; dir = -1f; }
        else if (pos.y < school.BottomY) { outside = school.BottomY - pos.y; dir = 1f; }
        float margin = Mathf.Max(0.001f, school.CellRadius * 2f);
        if (outside > 0f) heading = SafeNormal(heading + Vector3.up * (dir * Mathf.Clamp01(outside / margin)), heading);

        // OceanViz's boundary steering for the bounds around the camera: wandered out sideways? Turn back in.
        if (school.FollowsCamera)
        {
            Vector3 toCentre = OceanVizSchool.CameraAreaCentre - pos; toCentre.y = 0f;
            float beyond = toCentre.magnitude - OceanVizSchool.CameraAreaRadius;
            if (beyond > 0f) heading = SafeNormal(heading + toCentre.normalized * Mathf.Clamp01(beyond / margin), heading);
        }
        return heading;
    }

    // The nearest thing ahead (rock, another animal), skipping itself and its own school mates.
    void LookAhead(Vector3 forward)
    {
        float look = species.obstacle_aversion_distance + Mathf.Min(bodyLength, 40f) + speed * speedModifier * 2f;
        int n = Physics.SphereCastNonAlloc(rb.worldCenterOfMass, bodyRadius, forward, castHits, look,
                                           obstacleMask, QueryTriggerInteraction.Ignore);
        bool found = false;
        RaycastHit nearest = default;
        for (int i = 0; i < n; i++)
        {
            RaycastHit h = castHits[i];
            if (h.distance <= 0f) continue;                       // already touching at the start (e.g. its own body)
            if (h.collider == body || (h.rigidbody != null && h.rigidbody == rb)) continue;
            if (OceanVizSchool.IsSubmarineCollider(h.collider)) continue;   // kept off by the hull box
            if (school.Overridden && h.rigidbody != null && h.rigidbody == school.OverrideTarget) continue;   // a hunter doesn't dodge its prey
            var other = h.rigidbody != null ? h.rigidbody.GetComponent<OceanVizFish>() : null;
            if (other != null && other.school == school) continue;   // school mates: kept apart by separation
            if (!found || h.distance < nearest.distance) { nearest = h; found = true; }
        }
        if (found) { hasObstacle = true; obstaclePoint = nearest.point; obstacleUntil = Time.time + 1f; }
    }

    /// <summary>Does its head touch the submarine's hull? Then where.</summary>
    public bool HeadTouchesHull(out Vector3 point)
    {
        Vector3 pos = Position, forward = rb.rotation * Vector3.forward;
        for (int i = 0; i < 3; i++)   // nose, jaws, gills
        {
            point = pos + forward * (bodyLength * (0.5f - i * 0.12f));
            float reach = i == 0 ? 2f : 1f + bodyRadius * 0.5f;
            if (OceanVizSchool.TryNearestHull(point, reach, out float d, out Vector3 away)) { point -= away * d; return true; }
        }
        point = pos;
        return false;
    }

    // Does any part of its body touch the rock? The look-ahead only sees rock in front of it, and nothing once it is
    // inside: big animals swung their nose or tail into the walls and stayed there.
    void FeelRock(Vector3 pos, Vector3 forward)
    {
        rockPush = Vector3.zero;
        Feel(pos);
        if (bodyLength >= 1.5f)
        {
            Feel(pos + forward * (bodyLength * 0.42f));
            Feel(pos - forward * (bodyLength * 0.42f));
        }
        if (bodyLength >= BigBody && halfWidth > bodyRadius * 2f)   // mantas: the wing tips too
        {
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized * (halfWidth * 0.8f);
            Feel(pos + right);
            Feel(pos - right);
        }
        if (rockPush == Vector3.zero || school.OverrideTarget != null) return;   // charging: slides along the rock, keeps coming
        hasObstacle = true;                       // and turn away from it
        obstaclePoint = pos - rockPush.normalized * (bodyLength * 0.3f);
        obstacleUntil = Time.time + 1.5f;
    }

    void Feel(Vector3 p)
    {
        if (OceanVizWorld.TouchesRock(p, bodyRadius * 0.8f, out Vector3 push)) rockPush += push;
    }

    void CheckStuck(Vector3 pos, float time)
    {
        if (Stuck || time < nextStuckCheck) return;   // stuck: until the spawner has moved it
        bool first = nextStuckCheck <= 0f;
        nextStuckCheck = time + StuckCheckEvery;
        // Hardly any progress while touching something, or its middle still inside the rock.
        bool caught = !first && !onSeabed && (rockPush != Vector3.zero || hasObstacle)
                      && ((pos - stuckFrom).sqrMagnitude < 0.04f * speed * speed * StuckCheckEvery * StuckCheckEvery || OceanVizWorld.IsRock(pos));
        stuckChecks = caught ? stuckChecks + 1 : 0;
        stuckFrom = pos;
    }

    void FindPredator(Vector3 pos)
    {
        hasPredator = false;
        float best = float.MaxValue;
        if (species.prey)
            foreach (OceanVizFish p in predators)
            {
                if (p == null || p == this || p.school == school) continue;
                float d = (p.Position - pos).sqrMagnitude;
                if (d < best) { best = d; predatorPos = p.Position; predatorHalf = p.bodyLength * PredatorSizeToRadius; hasPredator = true; }
            }
        // Animals scared of the submarine treat it as a predator too, except while they swim around the camera: then
        // they may come close, and only the hull (Submarine Clearance) keeps them off it.
        if (school.Scared && !school.FollowsCamera &&OceanVizSchool.TryGetSubmarine(out Vector3 sub, out _))
        {
            float d = (sub - pos).sqrMagnitude;
            if (d < best) { predatorPos = sub; predatorHalf = OceanVizSchool.SubmarineSize * PredatorSizeToRadius; hasPredator = true; }
        }
    }

    // Crawlers: the up/down speed that keeps the underside on the ground.
    float HoldOnSeabed(Vector3 pos)
    {
        Vector3 from = pos + Vector3.up * (halfHeight * 0.9f);   // starts inside its own body, so the ray skips it
        if (Physics.Raycast(from, Vector3.down, out RaycastHit hit, 6f, groundMask, QueryTriggerInteraction.Ignore))
            return Mathf.Clamp((hit.point.y + halfHeight - pos.y) * 5f, -2f, 2f);
        return 0f;   // no ground yet (the abyss is still being built): wait
    }

    void OnCollisionEnter(Collision collision) => Bumped(collision);

    // Still pressed against it: keep turning away (it used to forget after 1.5 s and stay stuck).
    void OnCollisionStay(Collision collision) { if (Time.time > obstacleUntil - 0.75f) Bumped(collision); }

    void Bumped(Collision collision)
    {
        // Bumped into something (rock, submarine, manta...): it is now the nearest obstacle, so the fish turns away.
        if (collision.contactCount == 0) return;
        hasObstacle = true;
        obstaclePoint = collision.GetContact(0).point;
        obstacleUntil = Time.time + 1.5f;
    }

    // ------------------------------------------------------------------------------------------ helpers

    static Vector3 SafeNormal(Vector3 v, Vector3 fallback = default)
    {
        float m = v.magnitude;
        return m > 1e-5f ? v / m : fallback;
    }

    static Vector3 Flat(Vector3 v, Vector3 fallback)
    {
        v.y = 0f;
        return SafeNormal(v, SafeNormal(new Vector3(fallback.x, 0f, fallback.z), Vector3.forward));
    }

    // OceanViz: keeps the climb/dive within maxDegrees of level.
    static Vector3 ClampVertical(Vector3 heading, float maxDegrees)
    {
        Vector3 flat = new Vector3(heading.x, 0f, heading.z);
        if (flat.magnitude <= 0.0001f) return heading;
        float angle = Mathf.Asin(Mathf.Clamp(heading.y, -1f, 1f)) * Mathf.Rad2Deg;
        float clamped = Mathf.Clamp(angle, -maxDegrees, maxDegrees) * Mathf.Deg2Rad;
        Vector3 h = flat.normalized * Mathf.Cos(clamped);
        h.y = Mathf.Sin(clamped);
        return h.normalized;
    }
}
