using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The megalodon hunts the submarine when it can SEE it, and what it can see depends on how much sunlight reaches it:
///  - Sunlight zone (0-200 m):     it sees the submarine itself clearly, but only up to Sunlit Sight (15-20 m).
///  - Twilight zone (200-1,000 m): only a faint silhouette within Twilight Sight (a few metres) - or the submarine's
///                                 headlights, which stand out from far away (Notice Distance).
///  - Midnight zone and deeper:    pitch dark. It can't see the submarine at all, only its headlights (like the
///                                 flashes of bioluminescent animals), up to Notice Distance.
///  Rock blocks the view (light doesn't shine through rock). Once locked on, it keeps track a bit further.
///  - While it isn't hunting, it stalks the submarine from its own depths, so it is never too far away.
///  - Then it leaves its deep water and charges. It doesn't swerve away from the submarine: it rams it.
///  - If rock gets in the way, it finds the shortest way around it to the submarine with the NavMesh
///    (baked around the submarine by OceanNavMeshBaker). Only if the NavMesh has no route (e.g. inside the
///    Blue Hole shaft) does it follow the submarine's wake instead.
///  - Lights OFF for a few seconds (Memory), or no sight of them for Give Up After seconds: it gives up,
///    swims back the way it came, and roams its own depths again.
/// With a Mana One checkpoint in the scene (MegCheckpoint) and Relentless ticked, it also FEELS the submarine (lights off
/// or behind rock doesn't help), and once it hunts it never gives up until the submarine is inside the checkpoint.
/// Put it on the megalodon's school object (OceanViz_Fish > Megalodon 1). The setup tool does this for you.
/// </summary>
[DefaultExecutionOrder(-60)]   // decides before the school plans and the fish swim
[RequireComponent(typeof(OceanVizSchool))]
public class MegalodonChase : MonoBehaviour
{
    [Tooltip("The submarine. Found automatically if empty.")]
    public SubmarineController submarine;
    [Tooltip("How far away it notices the submarine's headlights in the dark (m): twilight zone and deeper.")]
    public float noticeDistance = 150f;

    [Header("Relentless (needs the Mana One checkpoint in the scene)")]
    [Tooltip("Once it hunts you, it never gives up until you reach the checkpoint: not with the lights off, not behind rock.")]
    public bool relentless = true;
    [Tooltip("It feels the submarine moving within this distance (m, grows with the world scale), lights on or off.")]
    public float feelDistance = 100f;
    [Tooltip("The hunt starts once the submarine is this deep (real ocean metres). Then it follows you all the way up.")]
    public float huntStartsBelow = 500f;

    [Header("Eyesight by depth (real metres of ocean)")]
    [Tooltip("Sunlight zone (0-200 m): how far it sees the submarine itself clearly, lights or not (m).")]
    public float sunlitSight = 20f;
    [Tooltip("Twilight zone (200-1,000 m): how far it makes out the submarine's faint silhouette without lights (m).")]
    public float twilightSight = 4f;
    [Tooltip("Bottom of the sunlight zone (m).")]
    public float sunlitZoneBottom = 200f;
    [Tooltip("Bottom of the twilight zone (m). Deeper is pitch dark: only the headlights can be seen.")]
    public float twilightZoneBottom = 1000f;
    [Tooltip("Once it is hunting, it keeps track of you this many times further than it first noticed you.")]
    public float lockedOnRangeMultiplier = 1.5f;
    [Tooltip("Hunt at any depth it sees you (megalodons hunted near the surface too). Off: only near its own depths.")]
    public bool huntAtAnyDepth = true;
    [Tooltip("The world is 'World Scale' times bigger than the original design (AbyssalWorldSettings). Ticked: the " +
             "distances above (sight, notice, stalk) grow with it, so it notices your headlights from as far away as " +
             "it did in the original-size world. Unticked: the numbers are real metres in this scene.")]
    public bool scaleWithWorld = true;

    [Header("Stalking (while not hunting)")]
    [Tooltip("Follow the submarine around from its own depths, so you can meet it wherever you dive.")]
    public bool stalkSubmarine = true;
    [Tooltip("Farther than this (sideways, m) from the submarine, it swims towards it; closer, it roams freely.")]
    public float stalkRadius = 250f;
    [Tooltip("Speed while stalking (m/s).")]
    public float stalkSpeed = 15f;
    [Tooltip("Speed while hunting, close to you (m/s). The submarine does about 25 m/s, or 40 with boost: only boost gets you away.")]
    public float chaseSpeed = 28f;
    [Tooltip("Speed (m/s) while it is still far away (over 120 m), so it reaches you in time. Slows to Chase Speed for the hit.")]
    public float rushSpeed = 45f;

    [Header("Attack")]
    [Tooltip("How fast a hit throws the submarine (m/s).")]
    public float hitPush = 14f;
    [Tooltip("After a hit it swims off for this many seconds, then charges again.")]
    public float circleSeconds = 7f;

    [Header("Hunting (more)")]
    [Tooltip("How fast it turns while hunting (degrees per second).")]
    public float chaseTurnRate = 60f;
    [Tooltip("Speed on the way back to its own depths (m/s).")]
    public float returnSpeed = 15f;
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
    [SerializeField] float sightRange;
    [SerializeField] float megalodonRealDepth;

    enum Mode { Roaming, Hunting, Returning }
    Mode mode = Mode.Roaming;
    OceanVizSchool school;
    Rigidbody subBody;
    float lastSeen = -999f, lastInSight = -999f, nextLook, nextSearch, nextRoute;
    bool canSee, stalking;
    Vector3 lastSeenAt;
    readonly List<Vector3> wake = new List<Vector3>();      // where the submarine went after it was lost from sight
    readonly List<Vector3> wayBack = new List<Vector3>();   // where the megalodon itself came from
    readonly List<Vector3> route = new List<Vector3>();     // NavMesh route around the rock to the submarine
    int routeIndex;
    float circleUntil;
    Vector3 circleTo;
    SubmarineLocomotion locomotion;

    float leaveAloneUntil;   // after the checkpoint: goes home first

    public bool IsHunting => mode == Mode.Hunting;
    public float DistanceToSubmarine => distanceToSubmarine;

    /// <summary>The submarine reached the checkpoint: gives up and swims home. It doesn't hunt again for this many seconds.</summary>
    public void GoHome(float leaveAloneSeconds = 45f)
    {
        leaveAloneUntil = Time.time + leaveAloneSeconds;
        lastSeen = lastInSight = -999f;
        circleUntil = 0f;
        canSee = false;
    }

    /// <summary>OceanVizSpawner moved or pooled this megalodon: forget the hunt and the way back.</summary>
    public void ResetChase()
    {
        mode = Mode.Roaming;
        state = "Roaming";
        wake.Clear(); wayBack.Clear(); route.Clear();
        routeIndex = 0;
        lastSeen = lastInSight = -999f;
        circleUntil = 0f;
        canSee = false;
        stalking = false;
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
        // Optional: only hunt near its own depths (off by default - it hunts wherever it can see you).
        bool inReach = huntAtAnyDepth || AbyssalGarden.DepthZones.RealDepth(sub.y) >= school.minRealDepth - maxChaseAboveHabitat;
        bool lightsOn = submarine.headlightsOn;

        // How far it can see the submarine right now: depends on the daylight at its depth and the headlights.
        megalodonRealDepth = AbyssalGarden.DepthZones.RealDepth(me.y);
        sightRange = inReach ? SightRange(megalodonRealDepth, lightsOn) : 0f;
        if (mode == Mode.Hunting) sightRange *= lockedOnRangeMultiplier;
        bool inSight = distanceToSubmarine < sightRange;
        if (inSight) lastInSight = Time.time;

        // Can it see you? (4 times a second; the check walks through the rock formula along the way)
        if (Time.time >= nextLook)
        {
            nextLook = Time.time + 0.25f;
            canSee = inSight && OceanVizWorld.ClearPath(me, sub);
            if (canSee) { lastSeen = Time.time; lastSeenAt = sub; }
        }

        bool hunt = Time.time - lastSeen < giveUpAfter && Time.time - lastInSight < memory;
        if (relentless && MegCheckpoint.Instance != null)
        {
            bool feels = distanceToSubmarine < feelDistance * WorldK && sub.y < OceanVizWorld.SurfaceY;
            if (mode == Mode.Hunting) hunt = true;   // never lets go...
            else hunt = (hunt || feels) && AbyssalGarden.DepthZones.RealDepth(sub.y) >= huntStartsBelow;
            if (hunt && mode != Mode.Hunting && !canSee) lastSeenAt = sub;
            if (MegCheckpoint.SubmarineSafe || Time.time < leaveAloneUntil) hunt = false;   // ...until you are in the hangar
        }
        if (hunt)
        {
            stalking = false;
            if (mode != Mode.Hunting)
            {
                mode = Mode.Hunting;
                Debug.Log(!canSee ? "[Megalodon] It feels you!" : megalodonRealDepth < twilightZoneBottom && !lightsOn
                    ? "[Megalodon] It has seen you!" : "[Megalodon] It has seen your lights!");
            }
            Remember(wayBack, me, 5f, 300);   // so it can find its way home later
            Vector3 target;
            if (canSee)
            {
                wake.Clear();
                route.Clear();
                Vector3 lead = OceanVizSchool.TryGetSubmarine(out _, out Vector3 subVelocity) ? Vector3.ClampMagnitude(subVelocity * 0.5f, 20f) : Vector3.zero;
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
            // Never chase above the water (e.g. the submarine still hanging on the crane): wait just under it.
            target.y = Mathf.Min(target.y, OceanVizWorld.SurfaceY - Mathf.Max(2f, BodyLength() * 0.5f));
            if (Time.time >= circleUntil) TryHit(sub);
            if (Time.time < circleUntil)
            {
                // Just hit you: swims off in a wide curve, then comes back for more.
                state = "Hunting: hit you, coming round again";
                school.Override(circleTo, rushSpeed * 0.6f, chaseTurnRate, null);
            }
            else
                school.Override(target, Mathf.Lerp(chaseSpeed, rushSpeed, Mathf.InverseLerp(40f, 120f, distanceToSubmarine)), chaseTurnRate, subBody);
        }
        else if (mode != Mode.Roaming)
        {
            if (mode == Mode.Hunting) { mode = Mode.Returning; wake.Clear(); route.Clear(); Debug.Log("[Megalodon] It lost you and goes back to the deep."); }
            // It is too long to turn on the spot: passing near a point is enough (else it circles around it for ever). Skips
            // ahead to the farthest point of the way home it can already reach in a straight line.
            float passed = Mathf.Max(8f, BodyLength());
            while (wayBack.Count > 0 && (wayBack[wayBack.Count - 1] - me).sqrMagnitude < passed * passed) wayBack.RemoveAt(wayBack.Count - 1);
            if (Time.time >= nextRoute && wayBack.Count > 1)
            {
                nextRoute = Time.time + 1f;
                for (int i = Mathf.Max(0, wayBack.Count - 40); i < wayBack.Count - 1; i += 5)
                    if (OceanVizWorld.ClearPath(me, wayBack[i])) { wayBack.RemoveRange(i + 1, wayBack.Count - i - 1); break; }
            }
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
            Stalk(me, sub);
            string sight = sightRange <= 0f
                ? "pitch dark: it can only see your headlights, and they are off"
                : inSight ? "you're in sight range, but rock is in the way"
                : $"you're {distanceToSubmarine:0} m away, it can see {sightRange:0} m";
            state = (stalking ? "Stalking you from its depths (" : "Roaming (") + sight + ")";
        }
    }

    /// <summary>Its head reaches the hull: the submarine is thrown aside, shakes and takes the crash.</summary>
    void TryHit(Vector3 sub)
    {
        if (sub.y > OceanVizWorld.SurfaceY) return;
        if (locomotion == null) locomotion = submarine.GetComponent<SubmarineLocomotion>();
        if (locomotion != null ? !locomotion.isActiveAndEnabled : !submarine.controlMovement) return;   // not being piloted
        foreach (OceanVizFish f in school.Members)
        {
            if (f == null || !f.HeadTouchesHull(out Vector3 point)) continue;
            Vector3 swim = f.transform.forward;
            Vector3 push = (sub - point).normalized + swim;
            push = push.sqrMagnitude > 0.01f ? push.normalized : swim;
            if (locomotion != null && locomotion.isActiveAndEnabled) locomotion.Rammed(point, push, hitPush);
            else submarine.ReportImpact(8f);   // Rammed already reports the hit (crash sound)

            Vector3 side = Vector3.Cross(Vector3.up, swim);
            side = side.sqrMagnitude > 0.01f ? side.normalized : Vector3.right;
            if (Random.value < 0.5f) side = -side;
            circleTo = f.Position + side * 150f - swim * 60f;
            for (int up = 0; up < 8 && OceanVizWorld.IsRock(circleTo); up++) circleTo = Vector3.Lerp(circleTo, f.Position, 0.25f);
            circleTo.y = Mathf.Min(circleTo.y, OceanVizWorld.SurfaceY - BodyLength() * 0.5f);
            circleUntil = Time.time + circleSeconds;
            Debug.Log("[Megalodon] It hit you!");
            return;
        }
    }

    /// <summary>How far (m) it can see the submarine, from the daylight at its depth and the submarine's headlights.</summary>
    float SightRange(float realDepth, bool lightsOn)
    {
        float k = WorldK;
        if (realDepth < sunlitZoneBottom) return sunlitSight * k;          // daylight: sees it clearly, but not far
        float lights = lightsOn ? noticeDistance * k : 0f;
        if (realDepth < twilightZoneBottom) return Mathf.Max(twilightSight * k, lights);   // a faint silhouette, or the lights
        return lights;                                                     // pitch dark: only the lights
    }

    /// <summary>While roaming: if the submarine is far away (sideways), swim towards it, staying at its own depths.</summary>
    void Stalk(Vector3 me, Vector3 sub)
    {
        Vector2 flat = new Vector2(sub.x - me.x, sub.z - me.z);
        bool far = flat.magnitude > stalkRadius * WorldK;
        // Deep enough to be hunted: it comes looking for you, until it feels you.
        bool looking = relentless && MegCheckpoint.Instance != null && !MegCheckpoint.SubmarineSafe && Time.time >= leaveAloneUntil
            && AbyssalGarden.DepthZones.RealDepth(sub.y) >= huntStartsBelow && distanceToSubmarine > feelDistance * WorldK * 0.8f;
        if (stalkSubmarine && (far || looking))
        {
            float half = Mathf.Max(2f, BodyLength() * 0.5f);
            float y = Mathf.Clamp(sub.y, school.BottomY + half, school.TopY - half);   // its own depth band
            school.Override(new Vector3(sub.x, y, sub.z), looking ? chaseSpeed : stalkSpeed, chaseTurnRate * 0.5f, null);
            stalking = true;
        }
        else if (stalking)
        {
            stalking = false;
            school.EndOverride();   // close enough: roam freely around here
        }
    }

    float WorldK => scaleWithWorld ? Mathf.Max(1f, AbyssalGarden.Layout.Scale) : 1f;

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