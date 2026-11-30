using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Simple, natural-looking swimming for a sea creature model that has no movement script of its own.
///
/// The creature wanders around the place where it was spawned: it picks a random point nearby
/// (within "Wander Radius"), finds a way there (see OceanNav: straight through open water, or around rocks
/// and cliffs using the seabed NavMesh), swims there smoothly, turns gently, and then picks a new point.
/// It never goes into the seabed.
/// Seabed creatures (isopods, sea cucumbers, brittle stars) crawl very slowly along the NavMesh on the bottom.
/// Small fish dart away when the submarine comes close.
/// With "Chase Target" set (e.g. the megalodon), it hunts the submarine instead of wandering.
/// If the model has an animation (e.g. a swimming loop), it is played automatically.
///
/// Added automatically by MarineLifeSpawner – you don't need to attach it yourself.
/// </summary>
public class CreatureSwim : MonoBehaviour
{
    [Tooltip("Swimming speed in metres per second.")]
    public float speed = 1.5f;
    [Tooltip("How fast it can turn (degrees per second).")]
    public float turnRate = 35f;
    [Tooltip("How far from its spawn point it wanders (m).")]
    public float wanderRadius = 30f;
    [Tooltip("How far up/down it wanders (m).")]
    public float verticalWander = 8f;
    [Tooltip("Crawl along the seabed instead of swimming.")]
    public bool onSeabed = false;
    [Tooltip("Height above the seabed when crawling (m).")]
    public float seabedOffset = 0f;
    [Tooltip("Gentle up/down body bob while swimming (m).")]
    public float bobAmount = 0.15f;

    [Header("Navigation")]
    [Tooltip("Find a way around rocks and cliffs (open water: straight line; blocked: NavMesh route).")]
    public bool useNavigation = true;
    [Tooltip("Roughly how big the animal is (m). Used to check if it fits through gaps.")]
    public float bodySize = 1f;
    [Tooltip("Swimmers stay at least this high above the seabed (m).")]
    public float seabedClearance = 2f;

    [Header("Submarine")]
    [Tooltip("The submarine. Filled in by the spawner.")]
    public Transform submarine;
    [Tooltip("Dart away when the submarine comes closer than this (m). 0 = don't flee.")]
    public float fleeDistance = 8f;
    [Tooltip("OPTIONAL: hunt this target (the submarine) instead of wandering – e.g. for the megalodon.")]
    public Transform chaseTarget;
    [Tooltip("Speed multiplier while chasing.")]
    public float chaseSpeedMultiplier = 2f;
    [Tooltip("While chasing, circle the target at this distance (m) instead of swimming through it.")]
    public float circleDistance = 12f;

    Vector3 home, target;
    float bobPhase, fleeUntil, nextRouteTime, nextObstacleCheck;
    readonly List<Vector3> route = new List<Vector3>();
    int routeIndex;

    void Start()
    {
        home = transform.position;
        bobPhase = Random.value * 10f;
        PickTarget();

        // Play the model's own animation if it has one (glTF models import as a legacy Animation).
        var anim = GetComponentInChildren<Animation>();
        if (anim != null && anim.clip != null)
        {
            anim.wrapMode = WrapMode.Loop;
            anim.Play();
            foreach (AnimationState s in anim) s.time = Random.value * s.length;   // not all in sync
        }
    }

    /// <summary>Picks a new wander point it can actually reach (tries a few times).</summary>
    void PickTarget()
    {
        for (int i = 0; i < 6; i++)
        {
            Vector2 r = Random.insideUnitCircle * wanderRadius;
            Vector3 p = home + new Vector3(r.x, onSeabed ? 0f : Random.Range(-verticalWander, verticalWander), r.y);
            if (OceanNav.TryGetSeabedY(p, out float seabedY))
                p.y = onSeabed ? seabedY : Mathf.Max(p.y, seabedY + seabedClearance + bodySize);
            if (SetDestination(p)) return;
        }
        // Nowhere reachable found: just turn around towards home.
        target = home;
        route.Clear(); route.Add(home); routeIndex = 0;
    }

    bool SetDestination(Vector3 p)
    {
        target = p;
        routeIndex = 0;
        if (!useNavigation) { route.Clear(); route.Add(p); return true; }
        return OceanNav.FindRoute(transform.position, p, bodySize * 0.5f, seabedClearance + bodySize * 0.5f, onSeabed, route);
    }

    void Update()
    {
        if (speed <= 0f) return;
        float dt = Time.deltaTime;
        float moveSpeed = speed;

        if (chaseTarget != null) moveSpeed *= UpdateChase();
        else if (!onSeabed) moveSpeed *= UpdateFlee();

        if (route.Count == 0) { PickTarget(); return; }

        // Every so often, check that no rock has appeared right ahead (e.g. after being pushed by the submarine).
        if (useNavigation && Time.time > nextObstacleCheck)
        {
            nextObstacleCheck = Time.time + 0.5f;
            Vector3 ahead = transform.position + transform.forward * Mathf.Max(3f, moveSpeed * 2f);
            if (!onSeabed && OceanNav.IsBlocked(transform.position, ahead, bodySize * 0.5f)) SetDestination(target);
        }

        Vector3 waypoint = route[Mathf.Min(routeIndex, route.Count - 1)];
        Vector3 toPoint = waypoint - transform.position;
        if (onSeabed) toPoint.y = 0f;
        if (toPoint.magnitude < Mathf.Max(1f, moveSpeed))
        {
            routeIndex++;
            if (routeIndex >= route.Count && chaseTarget == null && Time.time > fleeUntil) PickTarget();
            return;
        }

        // Turn smoothly towards the next point (gentle pitch only, never upside down).
        Vector3 dir = toPoint.normalized;
        if (onSeabed) dir.y = 0f;
        else dir.y = Mathf.Clamp(dir.y, -0.35f, 0.35f);
        Quaternion want = Quaternion.LookRotation(dir.normalized, Vector3.up);
        float turn = turnRate * (Time.time < fleeUntil ? 3f : 1f);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, want, turn * dt);

        // Move forward the way it is facing.
        Vector3 pos = transform.position + transform.forward * moveSpeed * dt;

        // Stay out of the seabed (or on it, for crawlers).
        if (OceanNav.TryGetSeabedY(pos, out float seabedY))
        {
            if (onSeabed) pos.y = seabedY + seabedOffset;
            else if (pos.y < seabedY + seabedClearance) pos.y = seabedY + seabedClearance;
        }

        // Gentle body bob for swimmers
        if (!onSeabed && bobAmount > 0f)
        {
            bobPhase += dt * moveSpeed;
            pos.y += Mathf.Sin(bobPhase * 1.3f) * bobAmount * dt;
        }

        transform.position = pos;
    }

    /// <summary>Small fish dart away from an approaching submarine. Returns the speed multiplier.</summary>
    float UpdateFlee()
    {
        if (submarine == null || fleeDistance <= 0f) return 1f;
        Vector3 away = transform.position - submarine.position;
        if (away.magnitude < fleeDistance && Time.time > fleeUntil)
        {
            fleeUntil = Time.time + Random.Range(1.5f, 3f);
            Vector3 escape = transform.position + (away.normalized + Random.insideUnitSphere * 0.4f).normalized * fleeDistance * 2f;
            if (OceanNav.TryGetSeabedY(escape, out float seabedY)) escape.y = Mathf.Max(escape.y, seabedY + seabedClearance);
            if (!SetDestination(escape)) { route.Clear(); route.Add(escape); routeIndex = 0; }
        }
        return Time.time < fleeUntil ? 2.5f : 1f;
    }

    /// <summary>Hunts the chase target: re-plans the route every second, circles when close. Returns the speed multiplier.</summary>
    float UpdateChase()
    {
        Vector3 to = chaseTarget.position - transform.position;
        float distance = to.magnitude;
        if (Time.time > nextRouteTime)
        {
            nextRouteTime = Time.time + 1f;
            Vector3 goal = chaseTarget.position;
            if (distance < circleDistance * 1.5f)
            {
                // Close: circle around the target instead of swimming into it.
                Vector3 side = Vector3.Cross(Vector3.up, to.normalized);
                goal = chaseTarget.position - to.normalized * circleDistance * 0.5f + side * circleDistance;
            }
            if (!SetDestination(goal)) { route.Clear(); route.Add(goal); routeIndex = 0; }
        }
        return distance > circleDistance * 2f ? chaseSpeedMultiplier : 1f;
    }
}
