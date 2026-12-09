using Eight360.SDK;
using UnityEngine;

/// <summary>
/// The NOVA ball in the HELICOPTER. Put it on the Helicopter (Tools > Intro > Helicopter NOVA Ball > Add NOVA Ball).
///
/// The scene has one NovaController, on the submarine. It sends the rotation of ONE Rigidbody to the ball. While the
/// player sits in the helicopter, this script gives it an invisible body that turns like the helicopter; when the
/// player is moved to the submarine, the ball is eased over to the submarine and NovaController gets it back.
///
/// What the rider feels (and sees: the cockpit moves with the ball):
///   - the helicopter's turns, banking and nose-down flight;
///   - hits: a jolt away from what was hit, plus a short tremor (and a bounce when you fly it yourself);
///   - the bump of touching down on the helipad;
///   - air bumps, light turbulence and rotor vibration.
/// Like in the submarine, only rotation is sent (no acceleration). All shakes are limited by Max Jolt Angle, and the
/// ball is never asked to turn faster than Max Ball Speed.
/// </summary>
[DefaultExecutionOrder(150)]   // after HeliFlight / the autopilot (0) and HeliCollision (100)
[RequireComponent(typeof(HeliFlight))]
[DisallowMultipleComponent]
public class HeliNovaFeed : MonoBehaviour
{
    [Tooltip("Strength of every shake below (0 = only the helicopter's real turning and tilting). Start low with new riders.")]
    [Range(0f, 1.5f)] public float strength = 1f;

    [Tooltip("Makes the autopilot lean more (1 = as it flies by itself). When you fly, your own leaning is used.")]
    [Range(1f, 3f)] public float autopilotLean = 2f;

    [Header("Impacts (degrees)")]
    [Tooltip("Jolt when you hit something at full speed.")]
    [Range(0f, 10f)] public float hitJolt = 6f;
    [Tooltip("Hitting something this fast (m/s) is a full-strength hit.")]
    public float fullHitSpeed = 12f;
    [Tooltip("How fast (m/s) a full-strength hit throws the helicopter back. Only when you fly it yourself, not on autopilot.")]
    [Range(0f, 40f)] public float bounceSpeed = 22f;
    [Tooltip("Jolt when the helicopter touches down on the helipad.")]
    [Range(0f, 10f)] public float landingJolt = 3f;
    [Tooltip("Play the collision bang when the helicopter touches down on the helipad.")]
    public bool landingSound = false;

    [Header("In the air (degrees)")]
    [Tooltip("A sudden bump of air now and then.")]
    [Range(0f, 5f)] public float airBump = 1.5f;
    [Tooltip("Seconds between air bumps (shortest, longest).")]
    public Vector2 airBumpEvery = new Vector2(7f, 14f);
    [Tooltip("Light, steady wobble while flying.")]
    [Range(0f, 3f)] public float turbulence = 0.6f;
    [Tooltip("Rotor vibration.")]
    [Range(0f, 0.3f)] public float rotorVibration = 0.06f;

    [Header("Safety")]
    [Tooltip("All shakes together never tilt the ball more than this (degrees).")]
    [Range(0f, 15f)] public float maxJoltAngle = 8f;
    [Tooltip("The ball is never asked to turn faster than this (degrees per second).")]
    public float maxBallSpeed = 60f;
    [Tooltip("Seconds. Softens sudden starts and stops before they reach the ball.")]
    [Range(0f, 0.3f)] public float smoothing = 0.06f;
    [Tooltip("How fast (degrees per second) the ball is eased over to the submarine when you change seats.")]
    public float handOverSpeed = 20f;

    [Header("Read-only (for checking)")]
    [SerializeField] string status = "";
    [SerializeField] string lastBump = "";
    [SerializeField] Vector2 shakeDegrees;

    enum State { Off, Helicopter, HandOver }
    const float SpringSpeed = 10f, SpringDamping = 0.4f;   // about 1.6 shakes a second, dying away in about half a second
    const float KickTime = 0.08f;                          // a hit builds up over this time instead of in one step

    GameFlowManager flow;
    HeliFlight flight;
    HeliCollision hull;
    OceanAudioManager sound;
    Transform visual;
    NovaController nova;
    NovaMotionFeed subFeed;
    Rigidbody subBody, ball;
    State state;

    Quaternion restRot, cleanRot, shownRot;   // the model's own turn: level, as flown, and with the shake added
    Quaternion tilt = Quaternion.identity;    // the flown tilt, softened
    Quaternion ballRot, handOffset;
    float yawOffset, handFrom, handLeft, handSpeed;
    Vector2 shake, shakeVel, kick;            // x = nose down, y = roll left (degrees)
    float kickLeft, tremor, nextBump, seed, flying;
    Vector3 bounce;
    bool touchedDown;

    // ------------------------------------------------------------------ taking over and giving back

    void Awake()
    {
        flight = GetComponent<HeliFlight>();
        hull = GetComponent<HeliCollision>();
        visual = flight.visual;
        if (visual != null) restRot = cleanRot = shownRot = visual.localRotation;
        seed = Random.value * 100f;
    }

    void Start()   // every Awake has run; GameFlowManager may or may not have seated the player yet
    {
        flow = FindFirstObjectByType<GameFlowManager>();
        sound = FindFirstObjectByType<OceanAudioManager>();
        if (flow == null || visual == null || flow.skipHelicopter) { status = "Not used (no helicopter flight)"; return; }
        nova = flow.submarine != null ? flow.submarine.GetComponentInChildren<NovaController>(true) : null;
        if (nova == null) nova = FindFirstObjectByType<NovaController>();
        nextBump = Time.time + airBumpEvery.x;

        if (nova != null)
        {
            subBody = nova.rigidBody != null ? nova.rigidBody : nova.GetComponent<Rigidbody>();
            subFeed = nova.GetComponent<NovaMotionFeed>();
            if (subFeed != null && subFeed.enabled) subFeed.enabled = false; else subFeed = null;   // back on afterwards

            // Turn the ball's compass so that, once landed, it already points the way the submarine does.
            // You can't feel which way a ball points, but you would feel it turning when you change seats.
            float padYaw = transform.eulerAngles.y;
            var pad = flow.landingSpot != null ? flow.landingSpot.GetComponentInParent<HelipadLandingTarget>() : null;
            if (pad == null) pad = FindFirstObjectByType<HelipadLandingTarget>();
            if (pad != null && flow.useAutopilot) padYaw = pad.GetDesiredYaw();
            if (subBody != null) yawOffset = Heading(subBody.transform) - padYaw;

            var go = new GameObject("NOVA Helicopter Body (made by HeliNovaFeed)");
            go.transform.rotation = ballRot = Wanted();
            ball = go.AddComponent<Rigidbody>();
            ball.isKinematic = true;          // only its rotation is used, so no acceleration is ever sent
            ball.useGravity = false;
            ball.detectCollisions = false;
            nova.rigidBody = ball;
        }
        state = State.Helicopter;
    }

    void OnEnable() { if (hull == null) hull = GetComponent<HeliCollision>(); if (hull != null) hull.Hit += OnHit; }

    void OnDisable()
    {
        if (hull != null) hull.Hit -= OnHit;
        GiveBack();
    }

    void GiveBack()
    {
        if (state == State.Off) return;
        state = State.Off;
        if (nova != null && nova.rigidBody == ball && subBody != null) nova.rigidBody = subBody;
        if (subFeed != null) subFeed.enabled = true;
        if (ball != null) Destroy(ball.gameObject);
        if (visual != null && visual.localRotation.Equals(shownRot)) visual.localRotation = cleanRot;
        status = "The submarine has the ball";
    }

    static float Heading(Transform t)
    {
        Vector3 f = t.forward; f.y = 0f;
        return f.sqrMagnitude > 0.001f ? Quaternion.LookRotation(f).eulerAngles.y : t.eulerAngles.y;
    }

    /// <summary>How the helicopter is turned and tilted right now, shake included.</summary>
    Quaternion Wanted() => Quaternion.Euler(0f, yawOffset, 0f) * transform.rotation * (visual.localRotation * Quaternion.Inverse(restRot));

    // ------------------------------------------------------------------ impacts

    void OnHit(Vector3 point, Vector3 away, float speed)
    {
        if (state != State.Helicopter || speed < 0.5f) return;
        if (flow.stage != GameFlowManager.Stage.FlyingHelicopter) return;      // landing: see LateUpdate
        if (away.y > 0.5f && OverPad(5f)) return;
        float s = Mathf.Clamp01(speed / Mathf.Max(0.1f, fullHitSpeed));
        Jolt(-away, Mathf.Lerp(0.3f, 1f, s) * hitJolt, 0.6f);
        if (flight.enabled) flight.StopDead();
        if (flight.enabled) bounce = away * (bounceSpeed * Mathf.Lerp(0.3f, 1f, s));
        if (sound != null) sound.PlayImpact(Mathf.Lerp(1f, 5f, s));
        lastBump = $"Hit at {speed:F1} m/s";
    }

    /// <summary>Shakes the helicopter as if something hit it from this world direction.</summary>
    void Jolt(Vector3 from, float degrees, float tremorSeconds)
    {
        Vector3 d = transform.InverseTransformDirection(from).normalized;
        // Hit in front: nose dips. Hit on the right: rolls left. Straight up or down: nose dips, a little roll.
        Vector2 dir = new Vector2(d.z + 0.8f * Mathf.Abs(d.y), d.x + 0.25f * d.y);
        if (dir.sqrMagnitude < 0.01f) dir = Vector2.right;
        kick = dir.normalized * (degrees * SpringSpeed * 1.75f);    // so the first swing reaches about 'degrees'
        kickLeft = KickTime;
        tremor = Mathf.Max(tremor, tremorSeconds);
    }

    bool OverPad(float height)
    {
        if (flow.landingSpot == null || hull == null) return false;
        Vector3 p = flow.landingSpot.position, h = transform.position;
        return new Vector2(h.x - p.x, h.z - p.z).magnitude < flow.padRadius && hull.BottomY - p.y < height;
    }

    [ContextMenu("Test: hit from the front")] void TestFront() => TestHit(transform.forward);
    [ContextMenu("Test: hit from the right")] void TestRight() => TestHit(transform.right);

    void TestHit(Vector3 from)
    {
        if (state != State.Helicopter) { Debug.Log("[Helicopter NOVA] Press Play first, and test while you sit in the helicopter."); return; }
        Jolt(from, hitJolt, 0.6f);
        if (sound != null) sound.PlayImpact(5f);
        lastBump = "Test hit";
    }

    // ------------------------------------------------------------------ every frame

    void LateUpdate()
    {
        if (state == State.Off) return;
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        if (state == State.Helicopter && flow.player != null && flow.subSeat != null && flow.player.parent == flow.subSeat)
        {
            // The player has just been moved to the submarine: from here the ball eases over to it.
            if (ball == null || subBody == null) { GiveBack(); return; }
            handOffset = ballRot * Quaternion.Inverse(subBody.transform.rotation);
            handFrom = handLeft = Quaternion.Angle(handOffset, Quaternion.identity);
            handSpeed = 0f;
            state = State.HandOver;
        }
        if (state == State.HandOver) { HandOver(dt); return; }

        bool air = flow.stage == GameFlowManager.Stage.FlyingHelicopter;
        flying = Mathf.MoveTowards(flying, air ? 1f : 0f, dt);

        if (air && Time.time >= nextBump)
        {
            nextBump = Time.time + Random.Range(airBumpEvery.x, Mathf.Max(airBumpEvery.x, airBumpEvery.y));
            Vector2 side = Random.insideUnitCircle;
            Jolt(transform.TransformDirection(new Vector3(side.x, 0f, side.y)), airBump * Random.Range(0.5f, 1f), 0.15f);
            lastBump = "Air bump";
        }
        if (!air && !touchedDown && hull != null && flow.landingSpot != null && OverPad(5f) &&
            (hull.Grounded || hull.BottomY - flow.landingSpot.position.y < 0.08f))
        {
            touchedDown = true;
            Jolt(Vector3.down, landingJolt, 0.35f);
            if (landingSound && sound != null) sound.PlayImpact(1.5f);
            lastBump = "Touchdown";
        }

        if (bounce.sqrMagnitude > 0.01f)
        {
            if (air && flight.enabled) transform.position += bounce * dt;
            bounce *= Mathf.Exp(-3.5f * dt);
        }

        Shake(dt);

        // HeliFlight and the autopilot set the model's tilt fresh each frame; after landing nobody does.
        if (!visual.localRotation.Equals(shownRot)) cleanRot = visual.localRotation;
        Quaternion flown = air ? cleanRot * Quaternion.Inverse(restRot) : Quaternion.identity;   // landed: level
        if (air && !flight.enabled) flown = Quaternion.SlerpUnclamped(Quaternion.identity, flown, autopilotLean);
        tilt = Quaternion.Slerp(tilt, flown, 1f - Mathf.Exp(-dt / (flight.enabled ? 0.1f : 0.35f)));
        visual.localRotation = Quaternion.Euler(shakeDegrees.x, 0f, shakeDegrees.y) * tilt * restRot;
        shownRot = visual.localRotation;

        if (ball == null) { status = "No NovaController found: the cockpit shakes, but nothing is sent"; return; }
        status = nova.active ? "The helicopter has the ball" : "The helicopter has the ball (NOVA not connected)";
    }

    void Shake(float dt)
    {
        int steps = Mathf.Clamp(Mathf.CeilToInt(dt / 0.01f), 1, 20);
        float h = Mathf.Min(dt, 0.2f) / steps;
        for (int i = 0; i < steps; i++)
        {
            if (kickLeft > 0f) { shakeVel += kick * (Mathf.Min(h, kickLeft) / KickTime); kickLeft -= h; }
            shakeVel += (-SpringSpeed * SpringSpeed * shake - 2f * SpringDamping * SpringSpeed * shakeVel) * h;
            shake += shakeVel * h;
        }
        tremor = Mathf.Max(0f, tremor - dt);

        float t = Time.time;
        Vector2 wobble = new Vector2(Mathf.PerlinNoise(seed, t * 1.1f) - 0.5f, Mathf.PerlinNoise(seed + 31f, t) - 0.5f) * (2f * turbulence * flying);
        Vector2 buzz = new Vector2(Mathf.Sin(t * 44f), Mathf.Sin(t * 41f + 1f)) * (rotorVibration * flying)
                     + new Vector2(Mathf.Sin(t * 38f), Mathf.Sin(t * 33f + 2f)) * (0.4f * Mathf.Clamp01(tremor * 3f));
        shakeDegrees = Vector2.ClampMagnitude((shake + wobble + buzz) * strength, maxJoltAngle);
    }

    void HandOver(float dt)
    {
        handLeft = Mathf.SmoothDamp(handLeft, 0f, ref handSpeed, 0.6f, handOverSpeed, dt);
        status = "Easing the ball over to the submarine";
        if (handLeft < 0.05f) { GiveBack(); return; }
    }

    void FixedUpdate()   // the ball gets one message per physics step, so its speed is limited per step
    {
        if (ball == null || state == State.Off) return;
        if (state == State.HandOver)
            ballRot = Quaternion.Slerp(Quaternion.identity, handOffset, handLeft / Mathf.Max(0.05f, handFrom)) * subBody.transform.rotation;
        else
        {
            float dt = Time.fixedDeltaTime;
            Quaternion soft = smoothing > 0f ? Quaternion.Slerp(ballRot, Wanted(), 1f - Mathf.Exp(-dt / smoothing)) : Wanted();
            ballRot = Quaternion.RotateTowards(ballRot, soft, maxBallSpeed * dt);
        }
        ball.transform.rotation = ballRot;
        ball.rotation = ballRot;      // NovaController reads this one
    }
}
