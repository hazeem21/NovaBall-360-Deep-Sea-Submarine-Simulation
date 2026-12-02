using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The megalodon hunts the submarine's lights.
///  - While the submarine's headlights are ON (L key), the megalodon notices them when it is close enough
///    (Notice Distance) and there is nothing but water in between: light doesn't shine through rock.
///  - Then it leaves its deep water and charges. It doesn't swerve away from the submarine: it rams it.
///  - If rock gets in the way, it finds the shortest way around it to the submarine with the NavMesh
///    (baked around the submarine by OceanNavMeshBaker). Only if the NavMesh has no route (e.g. inside the
///    Blue Hole shaft) does it follow the submarine's wake instead.
///  - Lights OFF for a few seconds (Memory), or no sight of them for Give Up After seconds: it gives up,
///    swims back the way it came, and roams its own depths again.
/// Put it on the megalodon's school object (OceanViz_Fish > Megalodon 1). The setup tool does this for you.
/// </summary>
[DefaultExecutionOrder(-60)]   // decides before the school plans and the fish swim
[RequireComponent(typeof(OceanVizSchool))]
public class MegalodonChase : MonoBehaviour
{
    [Tooltip("The submarine. Found automatically if empty.")]
    public SubmarineController submarine;
    [Tooltip("How far away it notices the headlights (m).")]
    public float noticeDistance = 150f;
    [Tooltip("Speed while hunting (m/s). The submarine's top speed is 12 m/s, or 96 with boost.")]
    public float chaseSpeed = 10f;
    [Tooltip("How fast it turns while hunting (degrees per second).")]
    public float chaseTurnRate = 35f;
    [Tooltip("Speed on the way back to its own depths (m/s).")]
    public float returnSpeed = 4f;
    [Tooltip("Keeps hunting this many seconds after the lights go off.")]
    public float memory = 6f;
    [Tooltip("Gives up after this many seconds without seeing the lights.")]
    public float giveUpAfter = 20f;
    [Tooltip("When rock hides the submarine, find a way around it with the NavMesh (otherwise: follow the wake).")]
    public bool useNavMesh = true;
    [Tooltip("How often (seconds) the route around the rock is worked out again while hunting.")]
    public float rerouteEvery = 1f;
    [Tooltip("Only hunts while the submarine is at most this far (real ocean metres) above the shallowest depth the " +
             "megalodon lives at (its school's Min Real Depth). Shallower than that, it ignores the lights and goes " +
             "back down, so it is never met in the sunlight zone.")]
    public float maxChaseAboveHabitat = 300f;

    [Header("Read-only (for checking)")]
    [SerializeField] string state = "Roaming";
    [SerializeField] float distanceToSubmarine;

    enum Mode { Roaming, Hunting, Returning }
    Mode mode = Mode.Roaming;
    OceanVizSchool school;
    Rigidbody subBody;
    float lastSeen = -999f, lastLightsOn = -999f, nextLook, nextSearch, nextRoute;
    bool canSee;
    Vector3 lastSeenAt;
    readonly List<Vector3> wake = new List<Vector3>();      // where the submarine went after it was lost from sight
    readonly List<Vector3> wayBack = new List<Vector3>();   // where the megalodon itself came from
    readonly List<Vector3> route = new List<Vector3>();     // NavMesh route around the rock to the submarine
    int routeIndex;

    public bool IsHunting => mode == Mode.Hunting;

    /// <summary>OceanVizEcosystem moved or pooled this megalodon: forget the hunt and the way back.</summary>
    public void ResetChase()
    {
        mode = Mode.Roaming;
        state = "Roaming";
        wake.Clear(); wayBack.Clear(); route.Clear();
        routeIndex = 0;
        lastSeen = lastLightsOn = -999f;
        canSee = false;
        if (school != null) school.EndOverride();
    }   // ExtraOceanSounds roars and growls while this is true

    void Awake()
    {
        school = GetComponent<OceanVizSchool>();
        if (useNavMesh) OceanNavMeshBaker.EnsureExists();
    }

    void FixedUpdate()
    {
        if (submarine == null)
        {
            if (Time.time < nextSearch) return;
            nextSearch = Time.time + 1f;
            submarine = FindFirstObjectByType<SubmarineController>();
            if (submarine == null) return;
        }
        if (subBody == null) subBody = submarine.GetComponent<Rigidbody>();
        if (school.Count == 0) return;

        Vector3 me = school.Centre;
        Vector3 sub = subBody != null ? subBody.worldCenterOfMass : submarine.transform.position;
        distanceToSubmarine = Vector3.Distance(me, sub);
        // Too shallow for it: the submarine's lights don't tempt it out of its own deep water.
        bool inReach = AbyssalGarden.DepthZones.RealDepth(sub.y) >= school.minRealDepth - maxChaseAboveHabitat;
        bool lightsOn = submarine.headlightsOn && inReach;
        if (lightsOn) lastLightsOn = Time.time;

        // Can it see the lights? (4 times a second; the check walks through the rock formula along the way)
        if (Time.time >= nextLook)
        {
            nextLook = Time.time + 0.25f;
            canSee = lightsOn && distanceToSubmarine < noticeDistance && OceanVizWorld.ClearPath(me, sub);
            if (canSee) { lastSeen = Time.time; lastSeenAt = sub; }
        }

        bool hunt = inReach && Time.time - lastSeen < giveUpAfter && Time.time - lastLightsOn < memory;
        if (hunt)
        {
            if (mode != Mode.Hunting) { mode = Mode.Hunting; Debug.Log("[Megalodon] It has seen your lights!"); }
            Remember(wayBack, me, 5f, 300);   // so it can find its way home later
            Vector3 target;
            if (canSee)
            {
                wake.Clear();
                route.Clear();
                Vector3 lead = subBody != null ? subBody.linearVelocity * 0.5f : Vector3.zero;
                target = sub + lead;   // straight at it, a little ahead of where it is going
                state = "Hunting: it can see your lights";
            }
            else
            {
                // Always keep your wake, as a back-up route.
                if (wake.Count == 0) wake.Add(lastSeenAt);   // first to where it last saw you...
                Remember(wake, sub, 3f, 300);                // ...then along your wake, around the rocks
                while (wake.Count > 1 && (wake[0] - me).sqrMagnitude < 36f) wake.RemoveAt(0);

                // The shortest way around the rock, from the NavMesh (worked out again every second, as you move).
                if (useNavMesh && Time.time >= nextRoute)
                {
                    nextRoute = Time.time + rerouteEvery;
                    FindRouteTo(me, sub);
                }
                float reach = Mathf.Max(6f, BodyLength() * 0.5f);
                while (routeIndex < route.Count - 1 && (route[routeIndex] - me).sqrMagnitude < reach * reach) routeIndex++;

                if (routeIndex < route.Count)
                {
                    target = route[routeIndex];
                    state = "Hunting: going around the rock to you (NavMesh)";
                }
                else
                {
                    target = wake[0];
                    state = "Hunting: following your wake (no NavMesh route)";
                }
            }
            school.Override(target, chaseSpeed, chaseTurnRate, subBody);
        }
        else if (mode != Mode.Roaming)
        {
            if (mode == Mode.Hunting) { mode = Mode.Returning; wake.Clear(); route.Clear(); Debug.Log("[Megalodon] It lost you and goes back to the deep."); }
            while (wayBack.Count > 0 && (wayBack[wayBack.Count - 1] - me).sqrMagnitude < 64f) wayBack.RemoveAt(wayBack.Count - 1);
            if (wayBack.Count > 0 && me.y > school.TopY)
            {
                // still above its own depths: retrace the way it came
                school.Override(wayBack[wayBack.Count - 1], returnSpeed, chaseTurnRate * 0.5f, null);
                state = "Going back to the deep";
            }
            else
            {
                mode = Mode.Roaming;
                wayBack.Clear();
                school.EndOverride();
            }
        }
        else
        {
            state = !lightsOn ? "Roaming (your lights are off)"
                  : distanceToSubmarine < noticeDistance ? "Roaming (lights on, but rock is in the way)"
                  : "Roaming (lights on, too far away to notice)";
        }
    }

    float BodyLength()
    {
        var members = school.Members;
        return members.Count > 0 && members[0] != null ? members[0].BodyLength : 10f;
    }

    /// <summary>A NavMesh route from the megalodon to the submarine, each corner moved up into open water.</summary>
    void FindRouteTo(Vector3 me, Vector3 sub)
    {
        float body = BodyLength();
        route.Clear();
        routeIndex = 0;
        if (!OceanNav.FindRoute(me, sub, body * 0.25f, body * 0.5f, false, route)) { route.Clear(); return; }
        for (int i = 0; i < route.Count - 1; i++)   // the last point is the submarine itself
        {
            Vector3 c = route[i];
            for (int up = 0; up < 15 && !OceanVizWorld.IsOpenWater(c, body * 0.4f); up++) c.y += 1f;
            route[i] = c;
        }
    }

    static void Remember(List<Vector3> list, Vector3 p, float spacing, int max)
    {
        if (list.Count == 0 || (list[list.Count - 1] - p).sqrMagnitude > spacing * spacing) list.Add(p);
        if (list.Count > max) list.RemoveAt(0);
    }

    void OnDrawGizmosSelected()
    {
        // Select the megalodon's school while playing: red = your wake, grey = its way home, magenta = NavMesh route.
        Gizmos.color = Color.red;
        for (int i = 1; i < wake.Count; i++) Gizmos.DrawLine(wake[i - 1], wake[i]);
        Gizmos.color = Color.grey;
        for (int i = 1; i < wayBack.Count; i++) Gizmos.DrawLine(wayBack[i - 1], wayBack[i]);
        Gizmos.color = Color.magenta;   // magenta = the NavMesh route around the rock
        for (int i = routeIndex + 1; i < route.Count; i++) Gizmos.DrawLine(route[i - 1], route[i]);
    }
}