using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A school of fish (or one lone animal) that roams the whole ocean, but only at the depths where this species
/// really lives. It works like an OceanViz boid school (BoidSchoolSpawnSystem): the school has ONE target that glides
/// to a new random place every state_change_timer_min..max seconds (OceanViz's numbers for the species), and at every
/// such state change each fish picks a new speed. Its fish (OceanVizFish, the child objects) chase that target, each
/// with its own drifting offset, and school with the fish in their own grid cell (cell_radius).
/// The setup tool (Tools > OceanViz Fish) makes these, one per school.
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

    [Header("Spawning (OceanVizSpawner)")]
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
    [Tooltip("Not used any more: OceanViz's state_change_timer decides when the school picks a new place.")]
    [HideInInspector] public float legTimeout = 90f;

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
    [SerializeField] Vector3 target;
    [SerializeField] float nextStateIn;

    public bool HasGoal { get; private set; }
    /// <summary>Where the target is gliding to (the end of the current leg).</summary>
    public Vector3 Goal => goal;
    /// <summary>OceanViz's school target: where it is right now on its glide. The fish chase this.</summary>
    public Vector3 Target => target;
    /// <summary>OceanViz's cell_radius for this school (never smaller than two of its biggest bodies).</summary>
    public float CellRadius => Mathf.Max(0.5f, species != null ? species.cell_radius : 8f, biggestBody * 2f);
    /// <summary>The OceanViz behaviour of this school's species (from its first fish).</summary>
    public OceanVizSpecies Species => species;
    public Vector3 Centre { get; private set; }
    public Vector3 Heading { get; private set; }
    public float TopY => topY;
    public float BottomY => bottomY;
    public float Spacing => Mathf.Max(0.1f, spacing, biggestBody * (biggestBody >= 2f ? minBodyLengthsApart : minBodyLengthsApart * 0.6f));
    float biggestBody;   // the longest school mate (m), at its size in the scene
    // How much open water a place must have around it: the animal's width, not its whole length, and never more
    // than 25 m (a giant like a 400 m megalodon would otherwise find no water big enough and circle on the spot).
    float Clearance => Mathf.Min(margin, Mathf.Min(25f, 3f + biggestBody * 0.3f));
    public int Count => members.Count;
    public IReadOnlyList<OceanVizFish> Members => members;
    /// <summary>True while running away from the submarine.</summary>
    public bool Fleeing => fleeing;
    /// <summary>True if this school is scared of the submarine at all.</summary>
    public bool Scared => scaredOfSubmarine;
    /// <summary>Swim-speed multiplier (higher while fleeing).</summary>
    public float SpeedBoost => fleeing ? fleeSpeedMultiplier : 1f;
    /// <summary>Set by OceanVizSpawner while the school is off screen or far away: its fish do cheaper checks.</summary>
    public bool LowDetail { get; set; }
    /// <summary>Detail level set by OceanVizSpawner: 0 near (everything), 1 medium, 2 far (cheapest). Never changes the look.</summary>
    public int Lod { get; set; }

    // ---- Home (persistent world): roam around this place instead of anywhere, so the animals stay in their own
    //      part of the ocean and are still there when you come back.
    bool hasHome;
    Vector3 home;
    float homeRadius;
    public void SetHome(Vector3 place, float radius) { home = place; homeRadius = radius; hasHome = radius > 0f; }
    public void ClearHome() => hasHome = false;

    /// <summary>
    /// OceanVizSpawner re-used this school somewhere new (it has already moved the fish there): forget the old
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
        target = legStart = goal = Centre;
        initialised = true;
        if (firstGoal.HasValue) StartLeg(firstGoal.Value, StateDuration());
        else { HasGoal = false; nextStateIn = 0f; }
    }

    readonly List<OceanVizFish> members = new List<OceanVizFish>();
    OceanVizSpecies species;
    // OceanViz BoidTarget: glides from legStart to goal in legDuration seconds.
    Vector3 legStart;
    float legDuration = 1f, legTimer;
    float pendingDuration;   // the next state's length, chosen before its place (so the leg fits it)
    // OceanViz's cells: the fish in the same cell school together.
    struct Cell { public int count; public Vector3 forward, position; }
    readonly Dictionary<Vector3Int, Cell> cells = new Dictionary<Vector3Int, Cell>();
    float cellSize = 8f;
    readonly List<Vector3> route = new List<Vector3>();
    int routeIndex;
    float margin = 1.5f;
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
    /// <summary>The submarine's size (m, half its longest side): how big a "predator" it is to scared animals.</summary>
    public static float SubmarineSize { get; private set; } = 3f;
    static float nextSubmarineSearch;
    static Vector3 lastSubPos, measuredSubVelocity;
    static float lastSubTime = -1f;

    // ---- The submarine's hull: one solid box the animals swim around.
    static Collider[] submarineColliders = new Collider[0];
    static readonly HashSet<Collider> submarineColliderSet = new HashSet<Collider>();
    static float submarineReach = 5f;   // from its pivot to its farthest point (m)

    /// <summary>How close (m) an animal's body may come to the submarine's hull. Set by OceanVizSpawner (library).</summary>
    public static float SubmarineClearance = 1f;

    /// <summary>Extra velocity (m/s) that lets the animals around the camera keep up with a fast submarine. Set by OceanVizSpawner.</summary>
    public static Vector3 SwimAlong;
    /// <summary>How fast (m/s) the submarine may pass them. Set by OceanVizSpawner (library).</summary>
    public static float PassingSpeed;

    static int hullState;
    static float hullStateTime = -1f;

    /// <summary>
    /// Changes when the submarine is found or one of its colliders is switched on or off. Unity then forgets which
    /// colliders ignore each other, so the animals set it again. Worked out once per physics step.
    /// </summary>
    public static int HullState
    {
        get
        {
            if (hullStateTime == Time.fixedTime) return hullState;
            hullStateTime = Time.fixedTime;
            int h = 17;
            foreach (Collider c in SubmarineColliders)
                h = unchecked(h * 31 + (c != null && c.enabled && c.gameObject.activeInHierarchy ? c.GetHashCode() : 1));
            return hullState = h;
        }
    }

    /// <summary>The submarine's solid colliders (found with the submarine).</summary>
    public static Collider[] SubmarineColliders { get { TryGetSubmarine(out _, out _); return submarineColliders; } }

    /// <summary>True if this collider is part of the submarine.</summary>
    public static bool IsSubmarineCollider(Collider c) => c != null && submarineColliderSet.Contains(c);

    // The hull as ONE box (m, turning with the submarine). Its ~80 separate colliders (seat, buttons, screens...) can't be
    // used: an animal between them was pushed away from the nearest one, not out of the submarine.
    static Vector3 hullCentre, hullHalf = Vector3.one;   // centre from its pivot, half size; along the submarine's axes

    static void FindHullBox(Transform sub, Bounds all, bool any)
    {
        var box = sub.GetComponent<BoxCollider>();   // the box SubmarineLocomotion moves the hull with
        if (box != null && !box.isTrigger)
        {
            Vector3 s = sub.lossyScale;
            hullCentre = Vector3.Scale(box.center, s);
            hullHalf = Vector3.Scale(box.size * 0.5f, new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z)));
        }
        else if (any)
        {
            hullCentre = Quaternion.Inverse(sub.rotation) * (all.center - sub.position);
            hullHalf = all.extents;
        }
    }

    // A point in the hull box's own space (its middle = 0), in metres.
    static Vector3 ToHull(Vector3 p) => Quaternion.Inverse(submarineTransform.rotation) * (p - submarineTransform.position) - hullCentre;

    /// <summary>True within 'extra' metres of the submarine, roughly (cheap).</summary>
    public static bool NearHull(Vector3 p, float extra)
    {
        if (submarineTransform == null) return false;
        float reach = submarineReach + extra;
        return (p - submarineTransform.position).sqrMagnitude < reach * reach;
    }

    /// <summary>
    /// The submarine's hull, if p is within 'within' metres of it: how far away it is (negative = that deep inside) and
    /// the shortest way out.
    /// </summary>
    public static bool TryNearestHull(Vector3 p, float within, out float distance, out Vector3 away)
    {
        distance = float.MaxValue;
        away = Vector3.zero;
        if (!NearHull(p, within)) return false;
        Vector3 q = ToHull(p);
        Vector3 d = q - new Vector3(Mathf.Clamp(q.x, -hullHalf.x, hullHalf.x), Mathf.Clamp(q.y, -hullHalf.y, hullHalf.y),
                                    Mathf.Clamp(q.z, -hullHalf.z, hullHalf.z));
        float m = d.magnitude;
        if (m > 0.0001f)
        {
            distance = m;
            away = submarineTransform.rotation * (d / m);
            return m <= within;
        }
        // Inside: out through the nearest side (not one that is above the water).
        float best = float.MaxValue;
        for (int axis = 0; axis < 3; axis++)
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float depth = hullHalf[axis] - q[axis] * sign;
                if (depth >= best) continue;
                Vector3 n = Vector3.zero;
                n[axis] = sign;
                n = submarineTransform.rotation * n;
                if (n.y > 0.5f && p.y + n.y * depth > OceanVizWorld.SurfaceY - 1f) continue;
                best = depth;
                away = n;
            }
        distance = -best;
        return true;
    }

    /// <summary>
    /// Is the submarine in the way between 'from' and 'to' for an animal that keeps 'gap' metres off it? Then 'via' is a
    /// place beside (over, under) the hull to swim to first.
    /// </summary>
    public static bool TryWayAroundHull(Vector3 from, Vector3 to, float gap, bool flat, out Vector3 via)
    {
        via = to;
        if (submarineTransform == null) return false;
        Vector3 a = ToHull(from), d = ToHull(to) - a, h = hullHalf + Vector3.one * gap;
        float t0 = 0f, t1 = 1f;
        for (int i = 0; i < 3; i++)   // does the line cross the box?
        {
            if (Mathf.Abs(d[i]) < 0.0001f) { if (Mathf.Abs(a[i]) > h[i]) return false; continue; }
            float u = (-h[i] - a[i]) / d[i], v = (h[i] - a[i]) / d[i];
            t0 = Mathf.Max(t0, Mathf.Min(u, v));
            t1 = Mathf.Min(t1, Mathf.Max(u, v));
            if (t0 > t1) return false;
        }
        // The side of the hull the line already passes closest to.
        Vector3 worldDir = to - from;
        Vector3 middle = submarineTransform.position + submarineTransform.rotation * hullCentre;
        Vector3 side = Vector3.ProjectOnPlane(from - middle, worldDir);
        if (flat || side.y > 0f && middle.y + h.y > OceanVizWorld.SurfaceY - 2f) side.y = 0f;   // crawlers, or no room above
        if (side.sqrMagnitude < 0.01f) side = Vector3.Cross(Vector3.up, worldDir);
        if (side.sqrMagnitude < 0.0001f) side = Vector3.right;
        side.Normalize();
        Vector3 s = Quaternion.Inverse(submarineTransform.rotation) * side;
        float edge = 1f / Mathf.Max(Mathf.Abs(s.x) / h.x, Mathf.Abs(s.y) / h.y, Mathf.Abs(s.z) / h.z);
        via = middle + side * (edge + 1f);
        return true;
    }

    /// <summary>Where the submarine is (and how fast it moves). False if there is no submarine in the scene.</summary>
    public static bool TryGetSubmarine(out Vector3 position, out Vector3 velocity)
    {
        if (submarineTransform == null && Time.time >= nextSubmarineSearch)
        {
            nextSubmarineSearch = Time.time + 1f;
            var sub = FindFirstObjectByType<SubmarineController>();
            if (sub != null)
            {
                submarineTransform = sub.transform; submarineBody = sub.GetComponent<Rigidbody>();
                Bounds b = new Bounds(sub.transform.position, Vector3.zero);
                bool any = false;
                foreach (Collider c in sub.GetComponentsInChildren<Collider>())
                    if (!c.isTrigger) { if (any) b.Encapsulate(c.bounds); else { b = c.bounds; any = true; } }
                if (any) SubmarineSize = Mathf.Clamp(Mathf.Max(b.size.x, b.size.y, b.size.z) * 0.5f, 1f, 20f);
                // Its solid parts: the animals never collide with these.
                var solid = new List<Collider>();
                foreach (Collider c in sub.GetComponentsInChildren<Collider>(true))
                    if (!c.isTrigger) solid.Add(c);
                submarineColliders = solid.ToArray();
                submarineColliderSet.Clear();
                foreach (Collider c in submarineColliders) submarineColliderSet.Add(c);
                FindHullBox(sub.transform, b, any);
                submarineReach = any ? Vector3.Distance(b.center, sub.transform.position) + b.extents.magnitude : 5f;
            }
        }
        if (submarineTransform == null) { position = velocity = Vector3.zero; return false; }
        position = submarineBody != null ? submarineBody.worldCenterOfMass : submarineTransform.position;
        if (submarineBody != null && !submarineBody.isKinematic) velocity = submarineBody.linearVelocity;
        else
        {
            // Moved by its transform (the NOVA ball's SubmarineLocomotion, kinematic Rigidbody): measure the speed
            // from how far it moved, smoothed. (A kinematic body's own velocity is always zero.)
            float t = Time.time;
            if (t > lastSubTime + 0.0001f)
            {
                if (lastSubTime >= 0f)
                {
                    float dt = t - lastSubTime;
                    Vector3 v = Vector3.ClampMagnitude((position - lastSubPos) / dt, 150f);
                    measuredSubVelocity = Vector3.Lerp(measuredSubVelocity, v, Mathf.Clamp01(dt * 6f));
                }
                lastSubPos = position;
                lastSubTime = t;
            }
            velocity = measuredSubVelocity;
        }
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
        if (species == null || !species.fromOceanViz) species = fish.Species;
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
        followingCameraLeg = false;
        goal = legStart = this.target = place;   // hunting: the target is the place itself, no glide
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
        legStart = target = goal;
        nextStateIn = 0f;
    }

    void Awake()
    {
        UpdateBand();
        if (useNavMesh) OceanNavMeshBaker.EnsureExists();
        isMegalodon = GetComponent<MegalodonChase>() != null;
    }

    // ---- OceanViz's boid bounds, around the camera.
    // In OceanViz the camera sits inside each habitat's boid bounds, and every school's target keeps jumping to random
    // places inside them: the animals swim freely all around you. Here those bounds travel with the camera
    // (OceanVizSpawner sets them every frame), so the animals stay around you and come along as you move.
    // The megalodon is not part of this: it roams its own waters and hunts with MegalodonChase.
    static bool cameraAreaOn;
    static Vector3 cameraAreaCentre;
    static float cameraAreaRadius = 35f, cameraAreaHalfHeight = 10f;
    bool isMegalodon;
    Vector3 legStartOffset, goalOffset;   // camera mode: the leg, relative to the camera

    /// <summary>Called by OceanVizSpawner every frame: the area around the camera that the schools roam in.</summary>
    public static void SetCameraArea(bool on, Vector3 centre, float radius, float halfHeight)
    {
        cameraAreaOn = on;
        cameraAreaCentre = centre;
        cameraAreaRadius = Mathf.Max(5f, radius);
        cameraAreaHalfHeight = Mathf.Max(1f, halfHeight);
    }

    /// <summary>True while this school roams the area around the camera (OceanViz bounds), not the open ocean.</summary>
    public bool FollowsCamera => cameraAreaOn && !isMegalodon && !Overridden;
    public static Vector3 CameraAreaCentre => cameraAreaCentre;
    public static float CameraAreaRadius => cameraAreaRadius;
    public static float CameraAreaHalfHeight => cameraAreaHalfHeight;

    // A random place inside the camera area (OceanViz: a random point in the bounds), at this species' depths.
    bool TryCameraPlace(out Vector3 offset)
    {
        bool onGround = nearBottom && heightAboveBottom.y <= 0.01f;
        for (int i = 0; i < 6; i++)
        {
            Vector2 r = Random.insideUnitCircle * cameraAreaRadius;
            Vector3 p = cameraAreaCentre + new Vector3(r.x, Random.Range(-cameraAreaHalfHeight, cameraAreaHalfHeight), r.y);
            if (nearBottom)
            {
                if (!OceanVizWorld.FloorBelow(p.x, p.z, Mathf.Max(topY, cameraAreaCentre.y + cameraAreaHalfHeight),
                                              Mathf.Min(bottomY, cameraAreaCentre.y - cameraAreaHalfHeight * 3f), out float floor)) continue;
                p.y = Mathf.Min(floor + Random.Range(heightAboveBottom.x, heightAboveBottom.y) + 0.3f, topY);
            }
            else p.y = Mathf.Clamp(p.y, bottomY + margin, topY - margin);
            if (!onGround && !OceanVizWorld.IsOpenWater(p, Clearance)) continue;
            if (TryNearestHull(p, SubmarineClearance + biggestBody * 0.5f + 3f, out _, out _)) continue;   // not at the submarine
            offset = p - cameraAreaCentre;
            return true;
        }
        offset = Vector3.zero;
        return false;
    }

    void StartCameraLeg(Vector3 offset, float duration)
    {
        legStartOffset = target - cameraAreaCentre;
        goalOffset = offset;
        route.Clear();
        routeIndex = 0;
        HasGoal = true;
        legDuration = Mathf.Max(0.1f, duration);
        legTimer = 0f;
        nextStateIn = legDuration;
        goal = cameraAreaCentre + goalOffset;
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
        float dt = Time.fixedDeltaTime;

        // Where the school is, and which way it is swimming.
        Vector3 c = Vector3.zero, v = Vector3.zero;
        foreach (OceanVizFish f in members) { c += f.Position; v += f.Velocity; }
        Centre = c / members.Count;
        Heading = v.sqrMagnitude > 0.0001f ? v.normalized : (HasGoal ? (goal - Centre).normalized : Vector3.zero);
        if (!initialised) { initialised = true; target = legStart = goal = Centre; nextStateIn = 0f; }

        BuildCells();
        if (!reactionDecided) DecideReaction();
        routePointsLeft = Mathf.Max(0, route.Count - routeIndex - 1);

        if (Overridden) { target = goal; return; }       // hunting (MegalodonChase): straight at the place
        if (UpdateFleeing()) { Glide(dt); return; }      // running from the submarine: that decides where to go

        // OceanViz: the target glides along its leg; when the state timer runs out, the next state starts.
        if (followingCameraLeg != FollowsCamera) { legStart = target; nextStateIn = 0f; followingCameraLeg = FollowsCamera; }
        Glide(dt);
        nextStateIn -= dt;
        if (nextStateIn <= 0f) NextState();
    }

    bool initialised;

    void Glide(float dt)
    {
        legTimer += dt;
        float t = Mathf.Clamp01(legTimer / Mathf.Max(0.0001f, legDuration));
        if (followingCameraLeg)
        {
            // The whole leg moves with the camera.
            goal = cameraAreaCentre + goalOffset;
            target = cameraAreaCentre + Vector3.Lerp(legStartOffset, goalOffset, t);
            target.y = Mathf.Clamp(target.y, bottomY, topY);
        }
        else target = Vector3.Lerp(legStart, goal, t);
    }

    bool followingCameraLeg;

    // A new state (OceanViz: target reposition): a new place for the target, a new speed for every fish.
    void NextState()
    {
        followingCameraLeg = FollowsCamera;
        if (followingCameraLeg)
        {
            if (!TryCameraPlace(out Vector3 offset)) { nextStateIn = Random.Range(0.75f, 1.25f); return; }   // try again soon (searching is slow)
            StartCameraLeg(offset, StateDuration());
            foreach (OceanVizFish f in members) if (f != null) f.OnStateChange();
            return;
        }
        if (routeIndex < route.Count - 1)
        {
            // Following a NavMesh route around rock: the next corner.
            Vector3 corner = route[++routeIndex];
            StartLeg(corner, Mathf.Max(StateDuration(), Vector3.Distance(target, corner) / LegSpeed));
        }
        else
        {
            pendingDuration = StateDuration();
            TryPickGoal();
            if (nextStateIn <= 0f) { nextStateIn = 0.25f; return; }   // no place found yet: try again soon
        }
        foreach (OceanVizFish f in members) if (f != null) f.OnStateChange();
    }

    /// <summary>The target starts gliding from where it is now to 'to', over 'duration' seconds.</summary>
    void StartLeg(Vector3 to, float duration)
    {
        followingCameraLeg = false;
        legStart = target;
        goal = to;
        HasGoal = true;
        legDuration = Mathf.Max(0.1f, duration);
        legTimer = 0f;
        nextStateIn = legDuration;
    }

    float StateDuration()
    {
        if (species == null) return Random.Range(3f, 10f);
        return Random.Range(species.state_change_timer_min, Mathf.Max(species.state_change_timer_min, species.state_change_timer_max));
    }

    // About how fast the fish travel (m/s): the target never runs far ahead of them.
    float LegSpeed => Mathf.Max(0.1f, members.Count > 0 && members[0] != null ? members[0].speed : 1f);

    // OceanViz: every fish goes into a grid cell of cell_radius; the fish in one cell school together.
    void BuildCells()
    {
        cells.Clear();
        cellSize = CellRadius;
        float inv = 1f / cellSize;
        foreach (OceanVizFish f in members)
        {
            if (f == null) continue;
            Vector3 p = f.Position;
            var key = new Vector3Int(Mathf.FloorToInt(p.x * inv), Mathf.FloorToInt(p.y * inv), Mathf.FloorToInt(p.z * inv));
            cells.TryGetValue(key, out Cell cell);
            cell.count++;
            cell.forward += f.transform.forward;
            cell.position += p;
            cells[key] = cell;
        }
    }

    /// <summary>The fish in the same cell as 'position' (including the asking fish): how many, their summed headings and positions.</summary>
    public void GetCell(Vector3 position, out int count, out Vector3 forward, out Vector3 positions)
    {
        float inv = 1f / cellSize;
        var key = new Vector3Int(Mathf.FloorToInt(position.x * inv), Mathf.FloorToInt(position.y * inv), Mathf.FloorToInt(position.z * inv));
        if (cells.TryGetValue(key, out Cell cell)) { count = cell.count; forward = cell.forward; positions = cell.position; }
        else { count = 0; forward = positions = Vector3.zero; }
    }

    float SchoolRadius => Mathf.Max(margin, Spacing * Mathf.Sqrt(members.Count));

    /// <summary>Flees from the submarine while it is close. Returns true while fleeing.</summary>
    bool UpdateFleeing()
    {
        if (FollowsCamera) { fleeing = false; return false; }   // OceanViz: only the per-fish predator check (OceanVizFish)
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
            nextStateIn = 0f;
            return false;
        }
        if (!fleeing) return false;

        // Following a NavMesh escape route around rock: on to its next corner.
        if (routeIndex < route.Count - 1 && (target - Centre).sqrMagnitude < 9f)
        {
            Vector3 corner = route[++routeIndex];
            StartLeg(corner, Vector3.Distance(target, corner) / (LegSpeed * OceanVizSpecies.EscapeSpeedModifier));
        }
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
            target = Centre;   // the target jumps to the school, then races away from the submarine
            StartLeg(p, Vector3.Distance(Centre, p) / (LegSpeed * OceanVizSpecies.EscapeSpeedModifier));
            return;
        }
        // Boxed in by rock: at least swim straight away from it.
        route.Clear();
        target = Centre;
        StartLeg(Centre + baseDir * Mathf.Min(dist, 6f), 6f / (LegSpeed * OceanVizSpecies.EscapeSpeedModifier));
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
        // OceanViz: the target moves to a new place in this state's time; keep that place within what the fish can
        // follow (about twice their own travel), so they chase it instead of being left far behind.
        float reach = LegSpeed * Mathf.Max(1f, pendingDuration) * 2f * Mathf.Max(0.1f, roamMultiplier);
        distance = Mathf.Min(distance, Mathf.Max(reach, CellRadius));
        Vector3 from = target;
        Vector3 p = from + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * distance;
        if (hasHome)
        {
            // Persistent world: stay around home. Wandered out? Head back in. Otherwise keep the trip inside.
            Vector3 fromHome = Centre - home; fromHome.y = 0f;
            Vector3 off = p - home; off.y = 0f;
            if (fromHome.magnitude > homeRadius)
            {
                Vector2 r = Random.insideUnitCircle * homeRadius * 0.6f;
                p.x = home.x + r.x; p.z = home.z + r.y;
            }
            else if (off.magnitude > homeRadius)
            {
                off = off.normalized * homeRadius * Random.Range(0.4f, 1f);
                p.x = home.x + off.x; p.z = home.z + off.z;
            }
            // Still no farther from the target than the fish can follow in this state's time.
            Vector3 leg = p - from; leg.y = 0f;
            if (leg.magnitude > distance) { leg = leg.normalized * distance; p.x = from.x + leg.x; p.z = from.z + leg.z; }
        }

        if (nearBottom)
        {
            // only seabed that lies within this species' depths
            if (!OceanVizWorld.FloorBelow(p.x, p.z, topY, bottomY, out float floor)) { Failed(); return; }
            p.y = Mathf.Min(floor + Random.Range(heightAboveBottom.x, heightAboveBottom.y) + 0.3f, topY);
        }
        else
        {
            // half the time a new depth anywhere in the range, otherwise near the current depth
            p.y = Random.value < 0.5f ? Mathf.Lerp(from.y, Random.Range(bottomY, topY), Mathf.Clamp01(distance / 40f)) : from.y + Random.Range(-8f, 8f);
            p.y = Mathf.Clamp(p.y, bottomY + margin, topY - margin);
        }

        bool onGround = nearBottom && heightAboveBottom.y <= 0.01f;   // crabs: check the way a little above the bumpy ground
        Vector3 lift = onGround ? Vector3.up * 1.5f : Vector3.zero;
        if (!onGround && !OceanVizWorld.IsOpenWater(p, Clearance)) { Failed(); return; }

        route.Clear();
        routeIndex = 0;
        if (!OceanVizWorld.ClearPath(from + lift, p + lift))
        {
            // Rock in the way: ask the NavMesh for a way around it (the target then glides corner by corner).
            if (!useNavMesh || !FindRouteAround(p, onGround)) { Failed(); return; }
            p = route[0];
        }

        failures = 0;
        StartLeg(p, Mathf.Max(pendingDuration, route.Count > 1 ? Vector3.Distance(from, p) / LegSpeed : 0f));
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
        StartLeg(to, Mathf.Max(pendingDuration, 3f));
    }

    void OnDrawGizmosSelected()
    {
        // Select a school in the Hierarchy while playing: the yellow line shows where it is heading (red while fleeing).
        if (!HasGoal) return;
        Gizmos.color = fleeing ? Color.red : Color.yellow;
        Gizmos.DrawLine(Centre, target);
        Gizmos.DrawWireSphere(target, 1f);
        Gizmos.color = Color.white;
        Gizmos.DrawLine(target, goal);   // where the target is gliding to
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

    /// <summary>
    /// Is a ball of this radius (m) touching the rock? Then 'push' is the way out (about how far to move, m).
    /// </summary>
    public static bool TouchesRock(Vector3 p, float radius, out Vector3 push)
    {
        push = Vector3.zero;
        Vector3 q = AbyssalGarden.Layout.ToDesign(p);
        float r = radius / S;
        float d = AbyssalGarden.Density.Eval(q.x, q.y, q.z);   // > 0 inside rock
        if (d < -r) return false;
        float e = Mathf.Max(0.3f, r * 0.5f);
        Vector3 slope = new Vector3(AbyssalGarden.Density.Eval(q.x + e, q.y, q.z) - d, AbyssalGarden.Density.Eval(q.x, q.y + e, q.z) - d,
                                    AbyssalGarden.Density.Eval(q.x, q.y, q.z + e) - d) / e;
        float steep = slope.magnitude;
        Vector3 way = steep > 0.01f ? -slope / steep : Vector3.up;
        float depth = d / Mathf.Max(0.5f, steep) + r;
        if (depth <= 0f) return false;
        push = way * (depth * S);
        return true;
    }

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