using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A school of fish (or one lone animal) that roams the whole ocean, but only at the depths where this species
/// really lives. It keeps picking a new place to swim to; its fish (OceanVizFish, the child objects) follow it
/// together. The setup tool (Tools > OceanViz Fish) makes these, one per school.
///
/// NAVIGATION: if rock is in the way of the straight line to the new place, the school asks the NavMesh
/// (baked around the submarine by OceanNavMeshBaker) for a route around it, and swims along that route's
/// corners at its own depth, instead of giving up on that place.
///
/// THE SUBMARINE: prey animals (small fish, squid, crabs...) are scared of it. When it comes close they flee:
/// away from it and out of its path, faster than normal, around rock with the NavMesh if needed, and only calm
/// down once it is gone. Predators and big animals (sharks, octopus, the megalodon, whales, dolphins...) are not
/// scared and keep doing what they were doing. "Reaction To Submarine" = Auto decides this from the species
/// (name and size); set it to Flee or Ignore to choose yourself.
/// </summary>
[DefaultExecutionOrder(-50)]   // plans before its fish swim
public class OceanVizSchool : MonoBehaviour
{
    [Header("Where this species lives (real ocean depth, metres)")]
    [Tooltip("Shallowest real depth this species swims at.")]
    public float minRealDepth = 0f;
    [Tooltip("Deepest real depth this species swims at.")]
    public float maxRealDepth = 200f;
    [Tooltip("Stays close to the seabed (reef fish, cod, octopus, crabs...).")]
    public bool nearBottom;
    [Tooltip("Height above the seabed for bottom dwellers (m). 0 = on the ground (crabs).")]
    public Vector2 heightAboveBottom = new Vector2(1f, 5f);

    [Header("Ecosystem (OceanVizEcosystem, on OceanViz_Fish)")]
    [Tooltip("How likely this species is picked when the ecosystem brings a new group in near the submarine, " +
             "compared with the other species that live at that depth. -1 = Auto: small fish 1, 1 m+ 0.7, 3 m+ 0.35, " +
             "8 m+ 0.15, the megalodon 0.12. 0 = never brought in.")]
    public float spawnWeight = -1f;

    [Header("Roaming")]
    [Tooltip("How far away the next place to swim to may be (m), in the ORIGINAL world size. It grows with the World " +
             "Scale and with the animal's own size, so big animals (and the megalodon) travel far, not round in circles.")]
    public Vector2 legLength = new Vector2(20f, 80f);
    [Tooltip("Extra multiplier on how far it roams (1 = normal, 2 = twice as far each time).")]
    public float roamMultiplier = 1f;
    [Tooltip("Pick a new place if this one isn't reached in time (seconds).")]
    public float legTimeout = 90f;

    [Header("Schooling")]
    [Tooltip("Preferred distance between the fish (m). Never closer than Min Body Lengths Apart (below), so animals " +
             "you made bigger in the scene don't end up squeezed together.")]
    public float spacing = 1f;
    [Tooltip("Smallest gap between school mates, in body lengths. Big animals (2 m or longer: dolphins, orcas) keep " +
             "this much room; small fish keep a little less (tight bait balls look right).")]
    public float minBodyLengthsApart = 1.5f;

    [Header("Navigation")]
    [Tooltip("When rock blocks the way, find a route around it with the NavMesh.")]
    public bool useNavMesh = true;

    public enum SubmarineReaction { Auto, Flee, Ignore }
    [Header("The submarine")]
    [Tooltip("Auto: small prey animals flee; sharks, octopus, the megalodon and big animals (3 m or longer) are not scared.\n" +
             "Flee / Ignore: choose yourself for this school.")]
    public SubmarineReaction reactionToSubmarine = SubmarineReaction.Auto;
    [Tooltip("Starts fleeing when the submarine is closer than this (m) to the school (plus the school's own size).")]
    public float fleeDistance = 15f;
    [Tooltip("Calms down when the submarine is farther than Flee Distance times this.")]
    public float calmDistanceMultiplier = 1.6f;
    [Tooltip("How much faster the fish swim while fleeing.")]
    public float fleeSpeedMultiplier = 2.5f;

    [Header("Read-only (for checking)")]
    [SerializeField] int fishCount;
    [SerializeField] float topY, bottomY;
    [SerializeField] Vector3 goal;
    [SerializeField] int routePointsLeft;
    [SerializeField] bool scaredOfSubmarine;
    [SerializeField] bool fleeing;

    public bool HasGoal { get; private set; }
    public Vector3 Goal => goal;
    public Vector3 Centre { get; private set; }
    public Vector3 Heading { get; private set; }
    public float TopY => topY;
    public float BottomY => bottomY;
    public float Spacing => Mathf.Max(0.1f, spacing, biggestBody * (biggestBody >= 2f ? minBodyLengthsApart : minBodyLengthsApart * 0.6f));
    float biggestBody;   // the longest school mate (m), at its size in the scene
    // How much open water a place must have around it: the animal's width, not its whole length, and never more
    // than 25 m (a giant like a 400 m megalodon would otherwise find no water big enough and circle on the spot).
    float Clearance => Mathf.Min(margin, Mathf.Min(25f, 3f + biggestBody * 0.15f));
    public int Count => members.Count;
    public IReadOnlyList<OceanVizFish> Members => members;
    /// <summary>True while running away from the submarine.</summary>
    public bool Fleeing => fleeing;
    /// <summary>True if this school is scared of the submarine at all.</summary>
    public bool Scared => scaredOfSubmarine;
    /// <summary>Swim-speed multiplier (higher while fleeing).</summary>
    public float SpeedBoost => fleeing ? fleeSpeedMultiplier : 1f;
    /// <summary>Set by OceanVizEcosystem while the school is off screen or far away: its fish do cheaper checks.</summary>
    public bool LowDetail { get; set; }

    /// <summary>
    /// OceanVizEcosystem re-used this school somewhere new (it has already moved the fish there): forget the old
    /// trip and start fresh, optionally with a first place to swim to.
    /// </summary>
    public void Recycle(Vector3? firstGoal)
    {
        EndOverride();
        route.Clear();
        routeIndex = 0;
        failures = 0;
        fleeing = false;
        nextFleePlan = 0f;
        Centre = transform.position;
        Heading = transform.forward;
        if (firstGoal.HasValue)
        {
            goal = firstGoal.Value;
            HasGoal = true;
            float sp = members.Count > 0 && members[0] != null ? Mathf.Max(0.1f, members[0].speed) : 1f;
            legEnd = Time.time + Mathf.Min(legTimeout, Vector3.Distance(Centre, goal) / sp * 2f + 10f);
        }
        else HasGoal = false;
    }

    readonly List<OceanVizFish> members = new List<OceanVizFish>();
    readonly List<Vector3> route = new List<Vector3>();
    int routeIndex;
    float legEnd, margin = 1.5f;
    int failures;
    bool reactionDecided;
    float nextFleePlan, calmAt;

    // Names of animals that are NOT scared of the submarine (predators, and big or curious animals).
    static readonly string[] Fearless =
    {
        "shark", "mako", "thresher", "megalodon", "octopus", "angler", "whale", "dolphin", "orca", "seal", "marlin", "sailfish", "swordfish", "manta", "sunfish",
    };
    const float BigAnimalLength = 3f;   // this long or longer: not scared either

    static Rigidbody submarineBody;
    static Transform submarineTransform;
    static float nextSubmarineSearch;

    /// <summary>Where the submarine is (and how fast it moves). False if there is no submarine in the scene.</summary>
    public static bool TryGetSubmarine(out Vector3 position, out Vector3 velocity)
    {
        if (submarineTransform == null && Time.time >= nextSubmarineSearch)
        {
            nextSubmarineSearch = Time.time + 1f;
            var sub = FindFirstObjectByType<SubmarineController>();
            if (sub != null) { submarineTransform = sub.transform; submarineBody = sub.GetComponent<Rigidbody>(); }
        }
        if (submarineTransform == null) { position = velocity = Vector3.zero; return false; }
        position = submarineBody != null ? submarineBody.worldCenterOfMass : submarineTransform.position;
        velocity = submarineBody != null ? submarineBody.linearVelocity : Vector3.zero;
        return true;
    }

    void DecideReaction()
    {
        reactionDecided = true;
        if (reactionToSubmarine != SubmarineReaction.Auto) { scaredOfSubmarine = reactionToSubmarine == SubmarineReaction.Flee; return; }
        if (GetComponent<MegalodonChase>() != null) { scaredOfSubmarine = false; return; }
        string n = name.ToLowerInvariant();
        foreach (string f in Fearless) if (n.Contains(f)) { scaredOfSubmarine = false; return; }
        float length = 0f;
        foreach (OceanVizFish f in members) if (f != null) length = Mathf.Max(length, f.BodyLength);
        scaredOfSubmarine = length < BigAnimalLength;
    }

    public void Join(OceanVizFish fish)
    {
        if (!members.Contains(fish)) members.Add(fish);
        margin = Mathf.Max(margin, fish.BodyLength * 0.5f + 1f);
        biggestBody = Mathf.Max(biggestBody, fish.BodyLength);
    }

    public void Leave(OceanVizFish fish) => members.Remove(fish);

    // ---- Steering from outside (MegalodonChase): swim to this place, at this speed and turn rate, at any depth.
    public bool Overridden { get; private set; }
    public float OverrideSpeed { get; private set; }
    public float OverrideTurnRate { get; private set; }
    public Rigidbody OverrideTarget { get; private set; }   // the fish don't swerve away from this one: they ram it

    public void Override(Vector3 place, float speed, float turnRate, Rigidbody target)
    {
        Overridden = true;
        route.Clear();
        goal = place;
        HasGoal = true;
        OverrideSpeed = speed;
        OverrideTurnRate = turnRate;
        OverrideTarget = target;
    }

    public void EndOverride()
    {
        if (!Overridden) return;
        Overridden = false;
        OverrideTarget = null;
        route.Clear();
        HasGoal = false;   // choose a new place to roam
    }

    void Awake()
    {
        UpdateBand();
        if (useNavMesh) OceanNavMeshBaker.EnsureExists();
    }
    void OnValidate() => UpdateBand();

    // The depths in the scene (y) that match this species' real depths.
    void UpdateBand()
    {
        topY = Mathf.Min(OceanVizWorld.WorldY(minRealDepth), OceanVizWorld.SurfaceY - 2f);
        bottomY = Mathf.Min(topY - 1f, OceanVizWorld.WorldY(maxRealDepth));
    }

    void FixedUpdate()
    {
        fishCount = members.Count;
        if (members.Count == 0) return;

        // Where the school is, and which way it is swimming.
        Vector3 c = Vector3.zero, v = Vector3.zero;
        foreach (OceanVizFish f in members) { c += f.Position; v += f.Velocity; }
        Centre = c / members.Count;
        Heading = v.sqrMagnitude > 0.0001f ? v.normalized : (HasGoal ? (goal - Centre).normalized : Vector3.zero);

        if (!reactionDecided) DecideReaction();
        if (UpdateFleeing()) return;   // running from the submarine: that decides where to go

        // Arrived, or taking too long: time for a new place.
        float arrive = Mathf.Max(4f, Spacing * Mathf.Sqrt(members.Count) * 1.5f);
        routePointsLeft = Mathf.Max(0, route.Count - routeIndex - 1);
        // Following a NavMesh route: on to its next corner.
        if (!Overridden && HasGoal && routeIndex < route.Count - 1 && (goal - Centre).sqrMagnitude < arrive * arrive)
        {
            goal = route[++routeIndex];
            return;
        }
        if (!Overridden && (!HasGoal || (goal - Centre).sqrMagnitude < arrive * arrive || Time.time > legEnd)) TryPickGoal();
    }

    float SchoolRadius => Mathf.Max(margin, Spacing * Mathf.Sqrt(members.Count));

    /// <summary>Flees from the submarine while it is close. Returns true while fleeing.</summary>
    bool UpdateFleeing()
    {
        if (!scaredOfSubmarine || Overridden || !TryGetSubmarine(out Vector3 subPos, out Vector3 subVel))
        {
            fleeing = false;
            return false;
        }

        float distance = Vector3.Distance(Centre, subPos);
        float start = fleeDistance + SchoolRadius;
        if (distance < start)
        {
            calmAt = Time.time + 2f;   // keep running a little after it has passed
            if (!fleeing || Time.time >= nextFleePlan || (goal - Centre).sqrMagnitude < 9f)
            {
                PlanEscape(subPos, subVel);
                nextFleePlan = Time.time + 0.75f;   // re-plan as the submarine moves
            }
            fleeing = true;
        }
        else if (fleeing && distance > start * calmDistanceMultiplier && Time.time > calmAt)
        {
            // Safe again: back to normal roaming.
            fleeing = false;
            route.Clear();
            HasGoal = false;
            return false;
        }
        if (!fleeing) return false;

        // Following a NavMesh escape route around rock: on to its next corner.
        if (routeIndex < route.Count - 1 && (goal - Centre).sqrMagnitude < 9f) goal = route[++routeIndex];
        return true;
    }

    /// <summary>Picks a place away from the submarine and out of its path, in open water (or around rock with the NavMesh).</summary>
    void PlanEscape(Vector3 subPos, Vector3 subVel)
    {
        Vector3 away = Centre - subPos;
        away.y *= 0.3f;                                    // mostly sideways, a little up or down
        if (away.sqrMagnitude < 0.01f) away = Random.onUnitSphere;
        away.Normalize();
        // Get out of the way it is going, not just straight ahead of it.
        Vector3 path = subVel.sqrMagnitude > 0.25f ? subVel.normalized : away;
        Vector3 side = Vector3.Cross(Vector3.up, path);
        if (side.sqrMagnitude < 0.001f) side = Vector3.Cross(Vector3.forward, path);
        side.Normalize();
        if (Vector3.Dot(side, away) < 0f) side = -side;
        Vector3 baseDir = (away + side * (subVel.sqrMagnitude > 0.25f ? 0.8f : 0.2f)).normalized;

        float dist = Mathf.Max(fleeDistance * 2f, 15f) + SchoolRadius;
        bool onGround = nearBottom && heightAboveBottom.y <= 0.01f;
        Vector3 lift = onGround ? Vector3.up * 1.5f : Vector3.zero;
        for (int i = 0; i < 9; i++)
        {
            // straight away first, then fan out left and right
            float angle = i == 0 ? 0f : ((i % 2 == 1) ? 1f : -1f) * ((i + 1) / 2) * 30f;
            Vector3 p = Centre + Quaternion.Euler(0f, angle, 0f) * baseDir * dist;
            if (nearBottom)
            {
                if (!OceanVizWorld.FloorBelow(p.x, p.z, Mathf.Max(topY, Centre.y + 10f), bottomY - 10f, out float floor)) continue;
                p.y = Mathf.Min(floor + Mathf.Max(heightAboveBottom.x, 0f) + 0.3f, topY);
            }
            else p.y = Mathf.Clamp(p.y, bottomY + margin, topY - margin);
            if (!onGround && !OceanVizWorld.IsOpenWater(p, Clearance)) continue;

            route.Clear();
            routeIndex = 0;
            if (!OceanVizWorld.ClearPath(Centre + lift, p + lift))
            {
                if (!useNavMesh || !FindRouteAround(p, onGround)) continue;
                p = route[0];
            }
            goal = p;
            HasGoal = true;
            legEnd = Time.time + 15f;
            return;
        }
        // Boxed in by rock: at least swim straight away from it.
        route.Clear();
        goal = Centre + baseDir * Mathf.Min(dist, 6f);
        HasGoal = true;
    }

    // Tries a few new places per physics step, until it finds one in open water at the right depth.
    void TryPickGoal()
    {
        for (int attempt = 0; attempt < 4; attempt++)
        {
            int before = failures;
            TryOneGoal();
            if (failures <= before) return;   // found one (or gave up and swam to the open side)
        }
    }

    void TryOneGoal()
    {
        // Boxed in (the Blue Hole shaft, a reef): try closer and closer places instead of standing still.
        float shorter = failures > 30 ? 0.2f : failures > 15 ? 0.4f : failures > 6 ? 0.7f : 1f;
        // Mostly carry on roughly the way the school is already swimming (no back-and-forth), sometimes anywhere.
        float angle;
        Vector3 flat = new Vector3(Heading.x, 0f, Heading.z);
        if (flat.sqrMagnitude > 0.01f && Random.value < 0.75f)
            angle = Mathf.Atan2(flat.z, flat.x) + Random.Range(-70f, 70f) * Mathf.Deg2Rad;
        else
            angle = Random.value * Mathf.PI * 2f;
        // Roam far: the legs grow with the World Scale (the ocean is that many times bigger) and with the animal's size.
        float world = Mathf.Max(1f, AbyssalGarden.Layout.Scale * 0.5f);
        float distance = Mathf.Max(5f, Mathf.Max(Random.Range(legLength.x, legLength.y) * world, biggestBody * Random.Range(6f, 15f))
                                        * Mathf.Max(0.1f, roamMultiplier) * shorter);
        Vector3 p = Centre + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * distance;

        if (nearBottom)
        {
            // only seabed that lies within this species' depths
            if (!OceanVizWorld.FloorBelow(p.x, p.z, topY, bottomY, out float floor)) { Failed(); return; }
            p.y = Mathf.Min(floor + Random.Range(heightAboveBottom.x, heightAboveBottom.y) + 0.3f, topY);
        }
        else
        {
            // half the time a new depth anywhere in the range, otherwise near the current depth
            p.y = Random.value < 0.5f ? Random.Range(bottomY, topY) : Centre.y + Random.Range(-8f, 8f);
            p.y = Mathf.Clamp(p.y, bottomY + margin, topY - margin);
        }

        bool onGround = nearBottom && heightAboveBottom.y <= 0.01f;   // crabs: check the way a little above the bumpy ground
        Vector3 lift = onGround ? Vector3.up * 1.5f : Vector3.zero;
        if (!onGround && !OceanVizWorld.IsOpenWater(p, Clearance)) { Failed(); return; }

        route.Clear();
        routeIndex = 0;
        if (!OceanVizWorld.ClearPath(Centre + lift, p + lift))
        {
            // Rock in the way: ask the NavMesh for a way around it.
            if (!useNavMesh || !FindRouteAround(p, onGround)) { Failed(); return; }
            p = route[0];
        }

        goal = p;
        HasGoal = true;
        failures = 0;
        float speed = members[0] != null ? Mathf.Max(0.1f, members[0].speed) : 1f;
        legEnd = Time.time + Mathf.Min(legTimeout * (route.Count > 1 ? 2f : 1f), distance / speed * (route.Count > 1 ? 3f : 2f) + 10f);
    }

    /// <summary>A NavMesh route to 'to', each corner moved into open water at a depth this species likes.</summary>
    bool FindRouteAround(Vector3 to, bool onGround)
    {
        float clearance = onGround ? 0f : Mathf.Max(margin, heightAboveBottom.x + 0.5f);
        if (!OceanNav.FindRoute(Centre, to, margin * 0.5f, clearance, onGround, route)) { route.Clear(); return false; }
        for (int i = 0; i < route.Count; i++)
        {
            Vector3 c = route[i];
            if (onGround) continue;
            // Lift the corner until it is open water (max 10 m), and keep it inside this species' depths.
            for (int up = 0; up < 10 && !OceanVizWorld.IsOpenWater(c, Clearance); up++) c.y += 1f;
            c.y = Mathf.Clamp(c.y, bottomY, topY);
            route[i] = c;
        }
        return route.Count > 0;
    }

    void Failed()
    {
        route.Clear();
        if (++failures < 60) return;
        // After many misses (a reef fish on its rock, the narrow Blue Hole): a short swim to whichever side is open,
        // never "stay here" (that made animals circle on the spot).
        failures = 0;
        Vector3 fwd = new Vector3(Heading.x, 0f, Heading.z);
        if (fwd.sqrMagnitude < 0.01f) fwd = transform.forward;
        fwd.y = 0f; fwd = fwd.sqrMagnitude > 0.01f ? fwd.normalized : Vector3.forward;
        Vector3[] tryDirs = { fwd, Quaternion.Euler(0f, 60f, 0f) * fwd, Quaternion.Euler(0f, -60f, 0f) * fwd,
                              Quaternion.Euler(0f, 120f, 0f) * fwd, Quaternion.Euler(0f, -120f, 0f) * fwd, -fwd };
        Vector3 to = Centre - fwd * 6f;
        foreach (Vector3 d in tryDirs)
        {
            Vector3 c = Centre + d * 10f;
            c.y = Mathf.Clamp(c.y, bottomY + margin, topY - margin);
            if (OceanVizWorld.IsOpenWater(c, Clearance) && OceanVizWorld.ClearPath(Centre, c)) { to = c; break; }
        }
        goal = to;
        HasGoal = true;
        legEnd = Time.time + 8f;
    }

    void OnDrawGizmosSelected()
    {
        // Select a school in the Hierarchy while playing: the yellow line shows where it is heading (red while fleeing).
        if (!HasGoal) return;
        Gizmos.color = fleeing ? Color.red : Color.yellow;
        Gizmos.DrawLine(Centre, goal);
        Gizmos.DrawWireSphere(goal, 1f);
        // Cyan = the rest of a NavMesh route around rock.
        Gizmos.color = Color.cyan;
        for (int i = routeIndex + 1; i < route.Count; i++) Gizmos.DrawLine(route[i - 1], route[i]);
    }
}

/// <summary>
/// What the fish know about the ocean: where the rock is (the same formula AbyssalWorld builds its seabed with),
/// where the surface is, and how deep each part of the scene is in the real ocean (AbyssalGarden's depth zones).
/// </summary>
public static class OceanVizWorld
{
    // The sea level: the Abyssal Garden's height (the URP ocean follows it too). 0 when the garden hasn't been moved.
    public static float SurfaceY => AbyssalGarden.Layout.Origin.y;

    // The rock formula is in the Abyssal world's design space; the world is AbyssalGarden.Layout.Scale times bigger.
    static float S => AbyssalGarden.Layout.Scale;

    public static bool IsRock(Vector3 p) { Vector3 d = AbyssalGarden.Layout.ToDesign(p); return AbyssalGarden.Density.Eval(d.x, d.y, d.z) > 0f; }

    static readonly Vector3[] Around =
    {
        new Vector3(1, 0, 0), new Vector3(-1, 0, 0), new Vector3(0, 1, 0), new Vector3(0, -1, 0), new Vector3(0, 0, 1), new Vector3(0, 0, -1),
        new Vector3(0.7f, 0, 0.7f), new Vector3(-0.7f, 0, 0.7f), new Vector3(0.7f, 0, -0.7f), new Vector3(-0.7f, 0, -0.7f),
    };

    /// <summary>True when everything within <paramref name="margin"/> of p is water: no rock, and below the surface.</summary>
    public static bool IsOpenWater(Vector3 p, float margin)
    {
        if (p.y > SurfaceY - (margin + 1f)) return false;
        if (IsRock(p)) return false;
        foreach (Vector3 d in Around) if (IsRock(p + d * margin)) return false;
        return true;
    }

    /// <summary>True when a fish can swim from a to b in a straight line without going through rock.</summary>
    public static bool ClearPath(Vector3 a, Vector3 b)
    {
        int steps = Mathf.CeilToInt(Vector3.Distance(a, b) / 3f);
        for (int i = 1; i < steps; i++)
            if (IsRock(Vector3.Lerp(a, b, i / (float)steps))) return false;
        return true;
    }

    /// <summary>The top of the rock below (x, z), searched from fromY down to toY.</summary>
    public static bool FloorBelow(float x, float z, float fromY, float toY, out float floorY)
    {
        // Big steps (0.5 m of the original world, so the cost stays the same at any World Scale), then a fine
        // search back up inside the last step to find the surface to within 0.5 m.
        float step = 0.5f * S;
        for (float y = fromY; y > toY; y -= step)
        {
            if (!IsRock(new Vector3(x, y, z))) continue;
            float top = y;
            for (float up = y + 0.5f; up < y + step; up += 0.5f)
            {
                if (!IsRock(new Vector3(x, up, z))) break;
                top = up;
            }
            floorY = top + 0.5f;
            return true;
        }
        floorY = toY;
        return false;
    }

    /// <summary>
    /// The height (y) in the scene for a real ocean depth in metres. The scene squeezes the real 11 km of ocean into
    /// about 575 m (AbyssalGarden's depth zones): sunlight zone 0 to -62, twilight to -160, midnight to -300,
    /// abyss to -421, hadal trench to -575 – all times the World Scale (AbyssalWorldSettings).
    /// </summary>
    public static float WorldY(float realDepth)
    {
        AbyssalGarden.DepthZone[] zones = AbyssalGarden.DepthZones.All;
        foreach (AbyssalGarden.DepthZone z in zones)
            if (realDepth <= z.realBottom)
                return AbyssalGarden.Layout.WorldY(Mathf.Lerp(z.top, z.bottom, Mathf.InverseLerp(z.realTop, z.realBottom, realDepth)));
        return AbyssalGarden.Layout.WorldY(zones[zones.Length - 1].bottom);
    }
}