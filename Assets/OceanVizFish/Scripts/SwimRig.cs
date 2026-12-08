using UnityEngine;

/// <summary>
/// Bends an animal's bones so it swims like its own kind, in step with how fast OceanVizFish moves it.
///
///  - Spine: a wave runs from head to tail. The head stays almost still, the tail moves the most and a little
///    later than the body (progressive undulation). How much of the body takes part depends on the style.
///  - Strokes per second come from the real swimming speed (Strouhal number ~0.3), so a fish that speeds up beats
///    its tail faster, and a slow one cruises with gentle strokes.
///  - Turning: the body curves into the turn and leans (banks) a little, smoothed so there is no snapping.
///  - Fins / wings / flippers / legs have their own bones and beat with their own rhythm.
///
/// The rig (bones, skinned mesh copy) is built by Tools > OceanViz Fish > Swim Rigs > Rig All Swimmers.
/// Only the bones under the model move: the animal's own position and rotation are still OceanVizFish's (no fight).
/// </summary>
[DisallowMultipleComponent]
public class SwimRig : MonoBehaviour
{
    public enum Style
    {
        Thunniform,     // tuna, mackerel sharks, billfish: stiff body, only the tail beats
        Carangiform,    // most fish: back third of the body
        Subcarangiform, // cod, hake, requiem sharks, whale shark: back half of the body
        Labriform,      // parrotfish, damselfish: row with the side fins, small tail
        Fluke,          // dolphins, whales, dugong: tail beats UP and DOWN
        Pinniped,       // seals: hind flippers sweep side to side
        Batoid,         // manta: flaps its wings
        Mola,           // ocean sunfish: flaps the tall fins on its back and belly
        Crab            // walks
    }

    public enum FinKind { Pectoral, Wing, Vertical, Leg }

    /// <summary>What the side fins (pectorals / flippers) are used for in this species.</summary>
    public enum FinUse
    {
        Steer,   // held out like hydroplanes: they tilt to steer and to climb or dive, they don't paddle (sharks,
                 // tuna, billfish, dolphins, whales, dugong, seal)
        Hover,   // paddle gently when slow or hovering, folded back when cruising (most bony fish)
        Row      // they ARE the engine: flap all the time (parrotfish, damselfish)
    }

    [System.Serializable]
    public struct FinBone
    {
        public Transform bone;
        public FinKind kind;
        [Tooltip("+1 right / top / front-right…, -1 the mirror one.")] public float side;
        [Tooltip("Position in a chain (wing: 0 at the body, 2 at the tip), or the leg's gait offset.")] public int index;
    }

    [Tooltip("How this animal swims. Set by the rig tool from the species; change it and press Play to try another.")]
    public Style style = Style.Carangiform;

    [Header("Body wave")]
    [Tooltip("Half the side-to-side (or up-down) swing of the tail tip, as a fraction of body length. Real fish: ~0.1.")]
    [Range(0f, 0.3f)] public float tailAmplitude = 0.1f;
    [Tooltip("Length of the body wave, in body lengths. Long = stiff body (tuna ~1.3), short = wavy (eel ~0.6).")]
    [Range(0.4f, 3f)] public float wavelength = 1f;
    [Tooltip("How quickly the swing grows from head to tail. High = only the tail moves (tuna), low = the whole body.")]
    [Range(0.5f, 6f)] public float envelopePower = 2f;
    [Tooltip("Swing at the head, as a fraction of the tail's. Keep small so the head stays steady.")]
    [Range(0f, 0.3f)] public float headAmplitude = 0.03f;
    [Tooltip("Strokes per second follow the speed: frequency = Strouhal x speed / (tail swing). Real swimmers: 0.2–0.4.")]
    [Range(0.1f, 0.6f)] public float strouhal = 0.3f;
    [Tooltip("Slowest beat (strokes per second) even when hardly moving: a hovering fish still fans its tail.")]
    public float minBeatHz = 0.4f;
    [Tooltip("Fastest beat (strokes per second).")]
    public float maxBeatHz = 6f;

    [Header("Fins")]
    [Tooltip("What the side fins do in this species.")]
    public FinUse pectoralUse = FinUse.Hover;
    [Tooltip("How far fins, wings, flippers or legs swing (degrees).")]
    [Range(0f, 60f)] public float finAngle = 12f;
    [Tooltip("Fin beats per tail beat (1 = together).")]
    public float finBeatMultiplier = 1f;
    [Tooltip("Delay along a wing from body to tip (radians per bone), so the flap travels out to the tip.")]
    public float finDelay = 0.6f;

    [Header("Turning")]
    [Tooltip("How much the body curves into a turn at full turning speed (fraction of body length at the tail).")]
    [Range(0f, 0.3f)] public float turnBend = 0.08f;
    [Tooltip("How far it leans into a turn at full turning speed (degrees).")]
    [Range(0f, 40f)] public float bankAngle = 8f;
    [Tooltip("Seconds to settle into a new turn (smooths out quick left/right changes).")]
    [Range(0.05f, 1.5f)] public float turnSmoothing = 0.35f;

    [Header("Performance")]
    [Tooltip("Farther than this from the camera the bones update every 2nd frame, and every 4th at 3x this.")]
    public float fullRateDistance = 40f;

    // ---- Built by the rig tool ----
    [HideInInspector] public Transform[] spine;          // head -> tail
    [HideInInspector] public float[] spineU;             // where each joint is: 0 head tip, 1 tail tip
    [HideInInspector] public float meshLength = 1f;      // body length in the model's own units
    [HideInInspector] public Quaternion rootBindRotation = Quaternion.identity;
    [HideInInspector] public FinBone[] fins;
    [HideInInspector] public Mesh originalMesh;          // for "Remove Swim Rigs"
    [HideInInspector] public Vector4[] originalWiggle;   // the shader wiggle values before the rig (restored on remove)

    OceanVizFish fish;
    Rigidbody rb;
    Renderer bodyRenderer;
    float phase, finPhase, speedSmooth, yawRate, pitchRate, beatHz;
    Vector3 lastForward;
    float[] lat, ver;
    int frameOffset;
    static Camera cam;
    static int camFrame = -1;

    void Awake()
    {
        fish = GetComponent<OceanVizFish>();
        rb = GetComponent<Rigidbody>();
        bodyRenderer = GetComponentInChildren<SkinnedMeshRenderer>(true);
        if (bodyRenderer == null) bodyRenderer = GetComponentInChildren<Renderer>(true);
        int n = spine != null ? spine.Length : 0;
        lat = new float[n + 1];
        ver = new float[n + 1];
        phase = Random.value * Mathf.PI * 2f;   // not every tail in step
        finPhase = Random.value * Mathf.PI * 2f;
        frameOffset = Random.Range(0, 4);
    }

    void OnEnable()
    {
        lastForward = transform.forward;
        yawRate = 0f;
        speedSmooth = Cruise;
    }

    float Cruise => fish != null ? Mathf.Max(0.05f, fish.speed) : 1f;
    float BodyLength => fish != null ? Mathf.Max(0.05f, fish.BodyLength) : 1f;

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        // --- How fast it is really swimming and turning (smoothed, so small physics wobbles don't show) ---
        Vector3 v = rb != null ? rb.linearVelocity : Vector3.zero;
        float forwardSpeed = Mathf.Max(0f, Vector3.Dot(v, transform.forward));
        speedSmooth = Mathf.Lerp(speedSmooth, forwardSpeed, 1f - Mathf.Exp(-dt * 3f));

        Vector3 fwd = transform.forward;
        Vector3 a = Vector3.ProjectOnPlane(lastForward, Vector3.up), b = Vector3.ProjectOnPlane(fwd, Vector3.up);
        float yawNow = (a.sqrMagnitude > 1e-6f && b.sqrMagnitude > 1e-6f) ? Vector3.SignedAngle(a, b, Vector3.up) / dt : 0f;
        float pitchNow = (Mathf.Asin(Mathf.Clamp(fwd.y, -1f, 1f)) - Mathf.Asin(Mathf.Clamp(lastForward.y, -1f, 1f))) * Mathf.Rad2Deg / dt;
        lastForward = fwd;
        // Big animals settle into a turn more slowly (a 400 m body can't flick its tail left/right like a sardine).
        float smoothing = turnSmoothing * Mathf.Clamp(BodyLength / 10f, 1f, 4f);
        float k = 1f - Mathf.Exp(-dt / Mathf.Max(0.02f, smoothing));
        yawRate = Mathf.Lerp(yawRate, yawNow, k);
        pitchRate = Mathf.Lerp(pitchRate, pitchNow, k);
        // Bend by how hard it turns compared with the fastest it may turn NOW (hunting turns faster, giants slower).
        float turnMax = fish != null ? Mathf.Max(5f, fish.TurnLimit) : 60f;
        float turn = Mathf.Clamp(yawRate / turnMax, -1f, 1f);
        turn = Mathf.Sign(turn) * Mathf.Max(0f, Mathf.Abs(turn) - 0.1f) / 0.9f;   // ignore tiny turns: no tail flicker
        float climb = Mathf.Clamp(pitchRate / (turnMax * 0.5f), -1f, 1f);   // + = nose going up

        // --- Strokes per second from the speed (Strouhal), changed gradually so the rhythm never jumps ---
        float swing = Mathf.Max(0.02f, 2f * tailAmplitude * BodyLength);   // tail tip, side to side (m)
        float wantHz = Mathf.Clamp(strouhal * speedSmooth / swing, minBeatHz, maxBeatHz);
        wantHz *= 1f + 0.3f * Mathf.Abs(turn);                              // a few harder strokes in a turn
        beatHz = beatHz <= 0f ? wantHz : Mathf.Lerp(beatHz, wantHz, 1f - Mathf.Exp(-dt * 2f));
        phase = Mathf.Repeat(phase + beatHz * dt * Mathf.PI * 2f, Mathf.PI * 2f);
        finPhase = Mathf.Repeat(finPhase + beatHz * finBeatMultiplier * dt * Mathf.PI * 2f, Mathf.PI * 2f);

        float ratio = Mathf.Clamp(speedSmooth / Cruise, 0f, 2f);

        if (spine == null || spine.Length == 0) return;

        // --- Level of detail: off screen = nothing to draw; far away = fewer updates (the rhythm keeps going) ---
        if (bodyRenderer != null && !bodyRenderer.isVisible) return;
        int every = UpdateEvery();
        // Far detail level (persistent world): bones every 4th frame at most (the guard below still keeps the stroke smooth).
        if (fish != null && fish.School != null && fish.School.Lod >= 2) every = Mathf.Max(every, 4);
        // Never skip so many frames that a fast tail beat is drawn only a few times per stroke (that looks like
        // shaking): keep at least ~10 poses per stroke.
        float fps = 1f / Mathf.Max(0.001f, Time.smoothDeltaTime);
        every = Mathf.Min(every, Mathf.Max(1, Mathf.FloorToInt(fps / (Mathf.Max(beatHz, beatHz * finBeatMultiplier) * 10f))));
        if (every > 1 && (Time.frameCount + frameOffset) % every != 0) return;

        float ampScale = Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(ratio)) * (1f + 0.25f * Mathf.Abs(turn));
        PoseSpine(ampScale, turn);
        PoseFins(ratio, turn, climb);
    }

    int UpdateEvery()
    {
        if (camFrame != Time.frameCount) { cam = Camera.main; camFrame = Time.frameCount; }
        if (cam == null) return 1;
        float d = Vector3.Distance(cam.transform.position, transform.position) - BodyLength;
        if (d > fullRateDistance * 3f) return 4;
        if (d > fullRateDistance) return 2;
        return 1;
    }

    // The body wave: sideways (lat) and up-down (ver) offset of the spine at u (0 head .. 1 tail), in model units.
    void Wave(float u, float ampScale, float turn, out float side, out float up)
    {
        float env = headAmplitude + (1f - headAmplitude) * Mathf.Pow(u, envelopePower);
        float w = tailAmplitude * meshLength * ampScale * env * Mathf.Sin(phase - u * Mathf.PI * 2f / wavelength);
        // In a turn the tail swings out, so the body curves around the turn.
        float bend = -turnBend * meshLength * turn * u * u;
        side = bend; up = 0f;
        switch (style)
        {
            case Style.Fluke: up = w; break;                               // up and down
            case Style.Batoid: up = w * 0.35f; break;                      // a ripple along the disc
            case Style.Crab: side = 0f; break;
            default: side += w; break;
        }
    }

    void PoseSpine(float ampScale, float turn)
    {
        int n = spine.Length;
        for (int k = 0; k <= n; k++)
            Wave(k < n ? spineU[k] : 1f, ampScale, turn, out lat[k], out ver[k]);

        float prevYaw = 0f, prevPitch = 0f;
        for (int k = 0; k < n; k++)
        {
            float u0 = spineU[k], u1 = k + 1 < n ? spineU[k + 1] : 1f;
            float seg = Mathf.Max(1e-4f, (u1 - u0) * meshLength);
            // Direction of this bone's piece of the body, from the offsets at both its ends.
            float yaw = -Mathf.Atan2(lat[k + 1] - lat[k], seg) * Mathf.Rad2Deg;
            float pitch = Mathf.Atan2(ver[k + 1] - ver[k], seg) * Mathf.Rad2Deg;
            Quaternion bendQ = Quaternion.Euler(pitch - prevPitch, yaw - prevYaw, 0f);
            if (k == 0)
            {
                // The head bone also leans the whole animal into the turn (roll around its own length).
                float bank = bankAngle * turn;
                if (style == Style.Crab) bank = 0f;
                float bob = style == Style.Crab ? 2f * Mathf.Sin(finPhase * 2f) : 0f;
                spine[0].localRotation = rootBindRotation * Quaternion.AngleAxis(-bank, Vector3.forward)   // top leans into the turn
                                         * Quaternion.AngleAxis(bob, Vector3.right) * bendQ;
            }
            else if (spine[k] != null) spine[k].localRotation = bendQ;
            prevYaw = yaw; prevPitch = pitch;
        }
    }

    void PoseFins(float ratio, float turn, float climb)
    {
        if (fins == null) return;
        // Side fins work hardest when slow (hovering, braking) and fold back when fast.
        float slow = 1f - Mathf.Clamp01(ratio);
        for (int i = 0; i < fins.Length; i++)
        {
            FinBone f = fins[i];
            if (f.bone == null) continue;
            float angle;
            switch (f.kind)
            {
                case FinKind.Wing:
                    // Flap travels from the body out to the tip; each bone adds its share.
                    angle = finAngle * 0.38f * f.side * Mathf.Sin(finPhase - f.index * finDelay)
                            + f.side * bankAngle * 0.15f * turn;
                    break;
                case FinKind.Vertical:
                    // Dorsal and anal fins sweep to the same side together.
                    angle = finAngle * f.side * Mathf.Sin(finPhase);
                    break;
                case FinKind.Leg:
                    // Sideways walking: the legs stick out along the walking direction, so a step is a lift
                    // around the crab's front-back axis (local X). side = +1 leading legs, -1 trailing legs.
                    // Diagonal leg groups (index 0 / 1) step in turn.
                    float lift = finAngle * Mathf.Max(0f, Mathf.Sin(finPhase + f.index * Mathf.PI));
                    f.bone.localRotation = Quaternion.AngleAxis(-lift * f.side, Vector3.right);
                    continue;
                default: // Pectoral
                    if (pectoralUse == FinUse.Steer)
                    {
                        // Hydroplanes: tilt (angle of attack) to climb or dive, lower the inside fin in a turn,
                        // and only a slight passive flutter from the water.
                        float attack = finAngle * climb;
                        float dihedral = finAngle * 0.6f * f.side * turn + finAngle * 0.08f * f.side * Mathf.Sin(finPhase);
                        f.bone.localRotation = Quaternion.AngleAxis(dihedral, Vector3.forward)
                                               * Quaternion.AngleAxis(-attack, Vector3.right);
                        continue;
                    }
                    float amount = pectoralUse == FinUse.Row ? 1f : Mathf.Lerp(0.2f, 1f, slow);
                    // In a turn the inside fin brakes (spreads out) a little more.
                    float brake = Mathf.Max(0f, f.side * turn) * 0.5f;
                    angle = finAngle * f.side * (amount * Mathf.Sin(finPhase) + brake);
                    break;
            }
            f.bone.localRotation = Quaternion.AngleAxis(angle, Vector3.forward);
        }
    }
}
