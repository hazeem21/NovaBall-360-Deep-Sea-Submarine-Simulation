using UnityEngine;

/// <summary>
/// Flies the helicopter with the SAME controls as the submarine (SubControls, so F10 changes both):
///   forward / back (W, S, throttle levers), stick = nose up / down and lean, rudder (A, D, pedals) = turn,
///   rise / sink (Space, Left Ctrl), slide (Q, E), Flank speed (Left Shift) = faster.
/// It flies where the nose points, leans into turns, and levels itself when you let go.
/// </summary>
public class HeliFlight : MonoBehaviour
{
    public Transform visual;          // the helicopter model (child)

    [Header("Speed (m/s)")]
    public float topSpeed = 28f;
    public float climbTopSpeed = 10f;
    public float slideTopSpeed = 10f;
    [Tooltip("How quickly it speeds up and slows down (m/s every second).")]
    public float acceleration = 9f;
    [Tooltip("Top speed while Flank speed is held.")]
    public float boost = 1.6f;

    [Header("Turning and leaning (degrees)")]
    [Tooltip("Turn rate, degrees per second.")]
    public float turnRate = 45f;
    public float maxNose = 30f;
    public float maxLean = 40f;
    [Tooltip("Lean into rudder turns.")]
    public float turnLean = 18f;
    [Tooltip("Nose dips when speeding up and lifts when braking.")]
    public float surgeNose = 8f;
    [Tooltip("How quickly it leans. Higher = livelier.")]
    public float leanResponse = 2.8f;
    [Tooltip("It never leans faster than this (degrees per second), so the NOVA ball can keep up.")]
    public float maxLeanSpeed = 50f;

    [Tooltip("Never lower than this above the sea (m).")]
    public float minHeightAboveSea = 2f;

    float yaw, turn;
    Quaternion baseRot = Quaternion.identity;
    float nose, noseVel, lean, leanVel;      // nose + = down, lean + = left (Unity's X and Z)
    float speed, climb, slide, surge;
    Vector3 lastPos;
    HeliCollision hull;
    GameFlowManager flow;

    void Awake()
    {
        if (visual) baseRot = visual.localRotation;   // keeps your fixed orientation
        hull = GetComponent<HeliCollision>();
        flow = FindFirstObjectByType<GameFlowManager>();
    }

    void OnEnable()
    {
        // Re-sync when control is handed over from the autopilot: carry on at its angle.
        yaw = transform.eulerAngles.y;
        turn = noseVel = leanVel = speed = climb = slide = surge = nose = lean = 0f;
        lastPos = transform.position;
        if (!visual) return;
        Vector3 e = (visual.localRotation * Quaternion.Inverse(baseRot)).eulerAngles;
        nose = Mathf.Clamp(Mathf.DeltaAngle(0f, e.x), -maxNose, maxNose);
        lean = Mathf.Clamp(Mathf.DeltaAngle(0f, e.z), -maxLean, maxLean);
    }

    /// <summary>Carry on at this forward speed (when taking over from the autopilot).</summary>
    public void SetSpeed(float forwardSpeed) => speed = Mathf.Clamp(forwardSpeed, 0f, topSpeed);

    /// <summary>It flew into something: all speed is gone.</summary>
    public void StopDead() => speed = climb = slide = surge = 0f;

    void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        if (dt <= 0f) return;

        float throttle = SubControls.Surge();
        float rudder = SubControls.Axis(SubControls.Yaw);
        float noseIn = SubControls.Axis(SubControls.Pitch);      // + = nose down, like the submarine
        float leanIn = SubControls.Axis(SubControls.Roll);       // + = lean left, like the submarine
        float fast = SubControls.Held(SubControls.Boost) ? boost : 1f;

        // Held back by a wall: don't keep building up speed that goes nowhere.
        if (hull && hull.Touching)
        {
            float real = Vector3.Dot(transform.position - lastPos, transform.forward) / dt;
            speed = Mathf.Clamp(speed, Mathf.Min(0f, real), Mathf.Max(0f, real));
        }
        lastPos = transform.position;

        float before = speed;
        speed = Mathf.MoveTowards(speed, throttle * topSpeed * (throttle > 0f ? fast : 0.4f), acceleration * fast * dt);
        climb = Mathf.MoveTowards(climb, SubControls.Axis(SubControls.Heave) * climbTopSpeed * fast, acceleration * dt);
        slide = Mathf.MoveTowards(slide, SubControls.Axis(SubControls.Sway) * slideTopSpeed, acceleration * dt);
        surge = Mathf.Lerp(surge, Mathf.Clamp((speed - before) / (dt * acceleration), -1f, 1f), 1f - Mathf.Exp(-dt / 0.25f));

        // Leaning: a soft spring, so it swings a little like the submarine does.
        float noseWant = noseIn * maxNose + surge * surgeNose;
        float leanWant = Mathf.Clamp(leanIn * maxLean - rudder * turnLean - slide / Mathf.Max(0.1f, slideTopSpeed) * 10f, -maxLean, maxLean);
        Spring(ref nose, ref noseVel, noseWant, dt);
        Spring(ref lean, ref leanVel, leanWant, dt);

        // Turning: the rudder, plus a lean with the stick also turns it.
        turn = Mathf.Lerp(turn, Mathf.Clamp(rudder - leanIn * 0.6f, -1f, 1f) * turnRate, 1f - Mathf.Exp(-dt / 0.4f));
        yaw += turn * dt;
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        Vector3 ahead = transform.rotation * Quaternion.Euler(nose - surge * surgeNose, 0f, 0f) * Vector3.forward;
        Vector3 p = transform.position + (ahead * speed + transform.right * slide + Vector3.up * climb) * dt;
        if (flow != null)
        {
            float skids = hull ? transform.position.y - hull.BottomY : 0f;
            p.y = Mathf.Max(p.y, flow.SurfaceY(p) + minHeightAboveSea + skids);
        }
        transform.position = p;

        if (visual) visual.localRotation = Quaternion.Euler(nose, 0f, lean) * baseRot;
    }

    void Spring(ref float x, ref float v, float want, float dt)
    {
        v += (leanResponse * leanResponse * (want - x) - 2f * 0.65f * leanResponse * v) * dt;
        v = Mathf.Clamp(v, -maxLeanSpeed, maxLeanSpeed);
        x += v * dt;
    }
}
