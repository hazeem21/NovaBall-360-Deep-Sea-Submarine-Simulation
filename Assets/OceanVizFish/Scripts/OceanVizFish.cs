using UnityEngine;

/// <summary>
/// One OceanViz animal in The Meg.
///  - A real Rigidbody: rocks, the submarine and other creatures block it, and it blocks the submarine.
///  - Swims with its school (OceanVizSchool, on the parent object): towards the school's next place, close to the
///    others, the same way as the others, but never too close. A lone animal is a school of one.
///  - Feeds the OceanViz fish shader (FishAdvancedShaderGraph) its animation clock, so the body wiggles, and plays
///    the model's own bone animation if it was imported as a legacy Animation.
/// The setup tool (Tools > OceanViz Fish) adds this to every fish prefab, with values from OceanViz.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class OceanVizFish : MonoBehaviour
{
    [Header("Swimming")]
    [Tooltip("Swimming speed (metres per second).")]
    public float speed = 1f;
    [Tooltip("How fast it can turn (degrees per second).")]
    public float turnRate = 60f;
    [Tooltip("Crawl along the seabed instead of swimming (for crabs).")]
    public bool onSeabed;
    [Tooltip("Always stay at least this far below the surface (m).")]
    public float minDepth = 2f;

    [Header("Animation")]
    [Tooltip("How fast the body wiggles (OceanViz 'animation_speed').")]
    public float animationSpeed = 5f;

    [Header("Appearing")]
    [Tooltip("Seconds to dissolve in when the ecosystem brings this animal in, and out when it leaves.")]
    public float fadeTime = 1.5f;

    [HideInInspector] public float placedScale;   // the size the setup tool gave it, so the tool can see if you resized it

    public Vector3 Position => rb != null ? rb.position : transform.position;
    public Vector3 Velocity => rb != null ? rb.linearVelocity : Vector3.zero;
    public float BodyLength => bodyLength;
    /// <summary>Fully dissolved away (after FadeOut): the ecosystem can switch it off now.</summary>
    public bool FadedOut => fade <= 0f && fadeTarget <= 0f;

    static readonly int AccumulatedTimeId = Shader.PropertyToID("_AccumulatedTime");
    static readonly int AnimationSpeedId = Shader.PropertyToID("_AnimationSpeed");
    static readonly int FadeId = Shader.PropertyToID("_Fade");

    Rigidbody rb;
    Renderer[] renderers;
    MaterialPropertyBlock block;
    OceanVizSchool school;
    float bodyLength = 0.5f, bodyRadius = 0.1f, halfHeight = 0.1f;
    float speedFactor = 1f, animTime, bumpUntil;
    float fade = 1f, fadeTarget = 1f;     // 0 = invisible, 1 = fully there (FishAdvancedShaderGraph's _Fade)
    float wanderSeed;
    Vector3 avoid, bump;
    int obstacleMask, step;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.useGravity = false;                                    // fish float
        rb.constraints = RigidbodyConstraints.FreezeRotation;     // a bump can't spin it; it steers itself
        rb.interpolation = RigidbodyInterpolation.Interpolate;    // smooth movement on screen
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

        // Fish on the "Fish" layer don't collide with or avoid each other, so a school doesn't push itself apart.
        int layer = gameObject.layer;
        if (layer != 0) Physics.IgnoreLayerCollision(layer, layer, true);
        obstacleMask = layer != 0 ? ~(1 << layer) : Physics.DefaultRaycastLayers;

        renderers = GetComponentsInChildren<Renderer>();
        block = new MaterialPropertyBlock();

        // Body size, from the Box Collider the setup tool made.
        var box = GetComponent<BoxCollider>();
        Vector3 size = box != null ? Vector3.Scale(box.size, transform.lossyScale) : Vector3.one * 0.5f;
        bodyLength = Mathf.Max(size.x, size.y, size.z);
        bodyRadius = Mathf.Max(0.05f, Mathf.Min(size.x, size.y) * 0.5f);
        halfHeight = size.y * 0.5f;

        // Its school is the parent object. Dropped into the scene on its own? Then it is a school of one.
        school = GetComponentInParent<OceanVizSchool>();
        if (school == null) school = gameObject.AddComponent<OceanVizSchool>();
        step = Random.Range(0, 2);   // spread the look-ahead checks over two physics steps
        speedFactor = Random.Range(0.92f, 1.08f);   // not every fish exactly the same speed
        animTime = Random.value * 100f;             // not every tail in step
        wanderSeed = Random.value * 1000f;
    }

    void OnEnable()
    {
        if (school != null) school.Join(this);
        // (Re)start the bone animation every time the animal is switched on: the ecosystem re-uses animals,
        // and a legacy Animation does not always carry on by itself after its object was switched off.
        var anim = GetComponentInChildren<Animation>();
        if (anim != null && anim.GetClipCount() > 0)
        {
            anim.wrapMode = WrapMode.Loop;
            anim.Play();
            foreach (AnimationState state in anim) { state.time = Random.value * state.length; state.speed = speedFactor; }
        }
    }

    void OnDisable() { if (school != null) school.Leave(this); }

    /// <summary>Start invisible and dissolve in (the ecosystem just brought this animal in).</summary>
    public void FadeIn() { fade = 0f; fadeTarget = 1f; }
    /// <summary>Dissolve away (the ecosystem is sending this animal back to the pool).</summary>
    public void FadeOut() { fadeTarget = 0f; }
    /// <summary>Fully there at once (no fade).</summary>
    public void ShowNow() { fade = fadeTarget = 1f; }

    /// <summary>
    /// Moves the animal somewhere else at once (the ecosystem re-using it). Sets the Rigidbody too, so the
    /// interpolation doesn't draw one frame at the old place, and stops any old speed.
    /// </summary>
    public void Teleport(Vector3 position, Quaternion rotation)
    {
        transform.SetPositionAndRotation(position, rotation);
        if (rb == null) rb = GetComponent<Rigidbody>();
        if (rb == null) return;
        rb.position = position;
        rb.rotation = rotation;
        if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
        bumpUntil = 0f; avoid = Vector3.zero;
    }

    void Update()
    {
        // The OceanViz shader bends the body from this clock (OceanViz's "_AccumulatedTime").
        float swim = Mathf.Clamp(rb.linearVelocity.magnitude / Mathf.Max(0.01f, speed * speedFactor), 0.3f, 2f);
        animTime += Time.deltaTime * animationSpeed * speedFactor * swim;
        if (animTime > 100000f) animTime -= 100000f;
        fade = Mathf.MoveTowards(fade, fadeTarget, Time.deltaTime / Mathf.Max(0.05f, fadeTime));
        float shownFade = fade * fade * (3f - 2f * fade);   // ease in and out
        foreach (Renderer r in renderers)
        {
            if (r == null || !r.isVisible) continue;   // off screen: the clock keeps running, nothing to draw
            r.GetPropertyBlock(block);
            block.SetFloat(AccumulatedTimeId, animTime);
            block.SetFloat(AnimationSpeedId, animationSpeed * speedFactor);
            block.SetFloat(FadeId, shownFade);
            r.SetPropertyBlock(block);
        }
    }

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        Vector3 pos = rb.position, forward = transform.forward;
        Vector3 steer = Vector3.zero;
        float catchUp = 0f;

        // 1. Towards the school's next place.
        if (school.HasGoal)
        {
            Vector3 toGoal = school.Goal - pos;
            if (onSeabed) toGoal.y = 0f;
            if (toGoal.sqrMagnitude > 0.01f) steer += toGoal.normalized;
        }

        // 2. Stay with the school: close to the others, the same way as the others, never too close.
        if (school.Count > 1)
        {
            Vector3 toCentre = school.Centre - pos;
            float far = toCentre.magnitude / (school.Spacing * 3f);
            steer += toCentre.normalized * Mathf.Clamp(far, 0f, 3f) * 0.8f;   // cohesion: stronger the farther away
            steer += school.Heading * 0.8f;                                     // alignment
            steer += Separation(pos) * 1.5f;                                    // separation
            catchUp = Mathf.Clamp(Vector3.Dot(toCentre, forward) / (school.Spacing * 4f), -0.3f, 0.6f);
        }

        // 3. Look ahead for rocks, the submarine and other creatures (every other step, to save time;
        //    every 4th while the ecosystem has this school in low detail: off screen or far away).
        if ((++step & (school.LowDetail ? 3 : 1)) == 0)
        {
            avoid = Vector3.zero;
            float look = bodyLength + speed * 2f;
            if (Physics.SphereCast(rb.worldCenterOfMass, bodyRadius, forward, out RaycastHit hit, look,
                                   obstacleMask, QueryTriggerInteraction.Ignore))
                if (!(school.Overridden && hit.rigidbody != null && hit.rigidbody == school.OverrideTarget))   // a hunter doesn't dodge its prey
                    avoid = hit.normal * (0.5f + 2f * (1f - hit.distance / look));
        }
        steer += avoid;
        if (Time.time < bumpUntil) steer += bump;

        // 3a. A gentle wander, so the path curves naturally instead of running on rails.
        if (!school.Overridden)
        {
            float t = Time.time * 0.15f;
            steer += new Vector3(Mathf.PerlinNoise(t, wanderSeed) - 0.5f,
                                 (Mathf.PerlinNoise(wanderSeed, t) - 0.5f) * 0.3f,
                                 Mathf.PerlinNoise(t + 31.7f, wanderSeed + 17.3f) - 0.5f) * 0.6f;
        }

        // 3b. Scared of the submarine: each fish also darts away from it when it is very close.
        if (school.Scared && OceanVizSchool.TryGetSubmarine(out Vector3 subPos, out _))
        {
            Vector3 away = pos - subPos;
            float panic = bodyLength * 2f + 8f;
            float d = away.magnitude;
            if (d < panic && d > 0.001f) steer += away / d * (3f * (1f - d / panic) + 0.5f);
        }

        // 4. Stay at this species' depth, and under the surface.
        if (school.Overridden) { }   // hunting: at any depth
        else if (pos.y > school.TopY) steer.y -= 0.5f + (pos.y - school.TopY) * 0.3f;
        else if (pos.y < school.BottomY) steer.y += 0.5f + (school.BottomY - pos.y) * 0.3f;
        if (pos.y > OceanVizWorld.SurfaceY - minDepth) steer.y = Mathf.Min(steer.y, -0.5f);

        // Turn smoothly (never upside down), then swim forward.
        Vector3 dir = LimitPitch(steer.sqrMagnitude > 0.0001f ? steer : forward, onSeabed ? 0f : 0.5f);
        float turn = school.Overridden ? school.OverrideTurnRate : turnRate * (school.Fleeing ? 2f : 1f);
        rb.MoveRotation(Quaternion.RotateTowards(rb.rotation, Quaternion.LookRotation(dir, Vector3.up), turn * dt));

        float swimSpeed = school.Overridden ? school.OverrideSpeed : speed * speedFactor * (1f + catchUp) * school.SpeedBoost;
        if (!school.HasGoal) swimSpeed *= 0.8f;   // the school is still choosing where to go: cruise on, don't stall
        Vector3 wantVelocity = rb.rotation * Vector3.forward * swimSpeed;
        if (onSeabed) wantVelocity.y = HoldOnSeabed(pos);
        // MoveTowards (not "=") lets a bump push the fish for a moment before it swims on.
        rb.linearVelocity = Vector3.MoveTowards(rb.linearVelocity, wantVelocity, (swimSpeed * 2f + 1f) * dt);
    }

    // Pushes away from school mates that are closer than the school's spacing.
    Vector3 Separation(Vector3 pos)
    {
        Vector3 push = Vector3.zero;
        float s = school.Spacing, s2 = s * s;
        var members = school.Members;
        for (int i = 0; i < members.Count; i++)
        {
            OceanVizFish other = members[i];
            if (other == this || other == null) continue;
            Vector3 d = pos - other.Position;
            float d2 = d.sqrMagnitude;
            if (d2 < s2 && d2 > 0.000001f) push += d / d2 * s;   // stronger the closer
        }
        return Vector3.ClampMagnitude(push, 3f);
    }

    // Keeps a direction within maxY (0.5 = 30 degrees) of level, so the fish never swims straight up or flips over.
    static Vector3 LimitPitch(Vector3 dir, float maxY)
    {
        dir.Normalize();
        float y = Mathf.Clamp(dir.y, -maxY, maxY);
        Vector3 flat = new Vector3(dir.x, 0f, dir.z);
        if (flat.sqrMagnitude < 0.0001f) flat = Vector3.forward;
        return flat.normalized * Mathf.Sqrt(1f - y * y) + Vector3.up * y;
    }

    // Crawlers: the up/down speed that keeps the underside on the ground.
    float HoldOnSeabed(Vector3 pos)
    {
        Vector3 from = pos + Vector3.up * (halfHeight * 0.9f);   // starts inside its own body, so the ray skips it
        if (Physics.Raycast(from, Vector3.down, out RaycastHit hit, 6f, obstacleMask, QueryTriggerInteraction.Ignore))
            return Mathf.Clamp((hit.point.y + halfHeight - pos.y) * 5f, -2f, 2f);
        return 0f;   // no ground yet (the abyss is still being built): wait
    }

    void OnCollisionEnter(Collision collision)
    {
        // Bumped into something (rock, submarine, manta...): swerve away for a moment.
        if (collision.contactCount == 0) return;
        bump = collision.GetContact(0).normal * 2f;
        bumpUntil = Time.time + 1.5f;
    }
}