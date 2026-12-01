using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Steers a procedurally animated animal (SharkSwimController, MantaController or KrakenController)
/// with the ocean navigation: it wanders to reachable points, goes around rocks and cliffs (OceanNav / NavMesh),
/// never sinks into the seabed, and – with "Chase Target" set – hunts the submarine (the megalodon).
///
/// It switches off the rig script's own wandering and drives its "speed" and "turn" instead, so the
/// body animation (tail beat, bending into turns) still matches the movement.
///
/// Added automatically by MarineLifeSpawner – you don't need to attach it yourself.
/// </summary>
[DefaultExecutionOrder(-50)]   // runs before the rig script, so it uses this frame's speed/turn
public class RigSwimNavigator : MonoBehaviour
{
    [Tooltip("How far from its spawn point it wanders (m).")]
    public float wanderRadius = 30f;
    [Tooltip("How far up/down it wanders (m).")]
    public float verticalWander = 10f;
    [Tooltip("Roughly how long the animal is (m).")]
    public float bodyLength = 5f;
    [Tooltip("Stays at least this high above the seabed (m).")]
    public float seabedClearance = 3f;

    [Header("Chasing")]
    [Tooltip("OPTIONAL: hunt this target (the submarine) instead of wandering.")]
    public Transform chaseTarget;
    [Tooltip("Starts chasing when the target is closer than this (m).")]
    public float detectDistance = 150f;
    [Tooltip("When it has caught up, it circles the target at this distance (m) instead of swimming through it.")]
    public float circleDistance = 15f;

    SharkSwimController shark;
    MantaController manta;
    KrakenController kraken;

    Vector3 home, target;
    readonly List<Vector3> route = new List<Vector3>();
    int routeIndex;
    float nextRouteTime, burstUntil, circleSide = 1f;

    void Start()
    {
        shark = GetComponent<SharkSwimController>();
        manta = GetComponent<MantaController>();
        kraken = GetComponent<KrakenController>();
        if (shark != null) shark.autoWander = false;
        if (manta != null) manta.autoWander = false;
        if (kraken != null) kraken.autoWander = false;
        home = transform.position;
        circleSide = Random.value < 0.5f ? -1f : 1f;
        PickWanderTarget();
    }

    Vector3 BodyForward => shark != null && shark.headIsBackward ? -transform.forward : transform.forward;

    void PickWanderTarget()
    {
        for (int i = 0; i < 6; i++)
        {
            Vector2 r = Random.insideUnitCircle * wanderRadius;
            Vector3 p = home + new Vector3(r.x, Random.Range(-verticalWander, verticalWander), r.y);
            if (OceanNav.TryGetSeabedY(p, out float seabedY)) p.y = Mathf.Max(p.y, seabedY + seabedClearance + bodyLength * 0.3f);
            if (SetDestination(p)) break;
        }
        nextRouteTime = Time.time + Random.Range(8f, 16f);
        if (Random.value < 0.25f) burstUntil = Time.time + Random.Range(1.5f, 3f);
    }

    bool SetDestination(Vector3 p)
    {
        target = p;
        routeIndex = 0;
        if (OceanNav.FindRoute(transform.position, p, bodyLength * 0.25f, seabedClearance + bodyLength * 0.3f, false, route)) return true;
        route.Clear(); route.Add(p);
        return false;
    }

    void Update()
    {
        bool chasing = chaseTarget != null &&
                       (chaseTarget.position - transform.position).sqrMagnitude < detectDistance * detectDistance;

        if (chasing && Time.time > nextRouteTime)
        {
            nextRouteTime = Time.time + 1f;
            Vector3 to = chaseTarget.position - transform.position;
            Vector3 goal = chaseTarget.position;
            if (to.magnitude < circleDistance * 1.5f)
            {
                Vector3 side = Vector3.Cross(Vector3.up, to.normalized) * circleSide;
                goal = chaseTarget.position - to.normalized * circleDistance * 0.5f + side * circleDistance;
            }
            SetDestination(goal);
        }
        else if (!chasing && (Time.time > nextRouteTime || routeIndex >= route.Count))
        {
            PickWanderTarget();
        }

        if (route.Count == 0) return;
        Vector3 waypoint = route[Mathf.Min(routeIndex, route.Count - 1)];
        Vector3 toPoint = waypoint - transform.position;
        Vector3 flat = new Vector3(toPoint.x, 0f, toPoint.z);
        if (flat.magnitude < bodyLength * 1.5f && routeIndex < route.Count) { routeIndex++; return; }

        // Turn: the rig script turns the body (and bends it into the turn).
        Vector3 fwd = BodyForward; fwd.y = 0f;
        float turn = Mathf.Clamp(Vector3.SignedAngle(fwd, flat, Vector3.up) / 45f, -1f, 1f);

        // Speed: 0 = cruise, 1 = burst. Chasing = full speed until it has caught up.
        float far = chaseTarget != null ? (chaseTarget.position - transform.position).magnitude : 0f;
        float speed = chasing ? (far > circleDistance * 2f ? 1f : 0.35f)
                              : Time.time < burstUntil ? 1f : Mathf.Lerp(0.15f, 0.35f, Mathf.Abs(turn));

        if (shark != null)
        {
            shark.turn = turn; shark.speed = speed;
            // Gentle pitch towards the waypoint's height (never more than 20 degrees).
            float bodyPitch = -Mathf.Clamp(Mathf.Atan2(toPoint.y, flat.magnitude) * Mathf.Rad2Deg, -20f, 20f);
            float wantPitch = shark.headIsBackward ? -bodyPitch : bodyPitch;
            Vector3 e = transform.eulerAngles;
            float pitch = Mathf.MoveTowardsAngle(e.x, wantPitch, 10f * Time.deltaTime);
            transform.rotation = Quaternion.Euler(pitch, e.y, 0f);
        }
        if (manta != null) { manta.turn = turn; manta.speed = speed; }
        if (kraken != null) { kraken.turn = turn; kraken.speed = speed; }

        // Manta / kraken scripts don't steer up and down themselves: drift towards the waypoint's height.
        if (shark == null)
        {
            float dy = Mathf.Clamp(toPoint.y, -1f, 1f) * Time.deltaTime;
            transform.position += Vector3.up * dy;
        }
    }

    void LateUpdate()
    {
        // Never into the seabed.
        Vector3 p = transform.position;
        if (OceanNav.TryGetSeabedY(p, out float seabedY) && p.y < seabedY + seabedClearance)
        {
            p.y = Mathf.MoveTowards(p.y, seabedY + seabedClearance, Mathf.Max(2f, seabedY + seabedClearance - p.y) * 3f * Time.deltaTime);
            transform.position = p;
        }
    }
}
