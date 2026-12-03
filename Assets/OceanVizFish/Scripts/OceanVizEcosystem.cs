using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// The submarine is the centre of the ocean. This keeps a living ecosystem AROUND it and nowhere else:
///
///  1. POOL. Every school the setup tool placed (OceanViz_Fish > ...) is a pooled animal group. Groups far from the
///     submarine are switched off completely (no physics body, no scripts, no rendering), and are re-used near the
///     submarine when it needs life around it: nothing is ever Instantiated or Destroyed while playing.
///  2. DEPTH. A group may only be used where its species really lives (OceanVizSchool's Min/Max Real Depth). Each
///     check the submarine's depth decides which species can be near it, so a megalodon never turns up in the
///     sunlight zone and shallow reef fish never turn up in the trench. Near a zone border both zones' species mix,
///     so new species appear gradually as you dive.
///  3. DISTANCE. Groups inside the Observation Radius are simulated; past the Deactivation Radius they go back to
///     the pool. The gap between the two stops groups flickering on and off at the edge.
///  4. VIEW (frustum). Unity already skips drawing anything outside the camera's view. On top of that:
///       - groups are brought in OUTSIDE the view (behind, beside, above or below the submarine) or far away in the
///         murk, never popping into existence in front of you;
///       - groups that are off screen or far away run in "low detail" (fewer obstacle checks, no shader updates,
///         bone animation paused by Unity's culling);
///       - a group is only removed while you can't see it, so nothing vanishes in front of you.
///  5. LIFE. New groups get a first destination: many swim across the submarine's view (passing by, never into
///     it), the rest roam on their own. Big animals are rarer than small ones (Spawn Weight).
///
/// Put it on the OceanViz_Fish object. It is added automatically when you press Play if it is missing.
/// Watch it work: select OceanViz_Fish while playing and read "Live status" at the bottom of the Inspector.
/// </summary>
[DefaultExecutionOrder(-70)]   // before the schools plan and the fish swim
public class OceanVizEcosystem : MonoBehaviour
{
    [Header("Observation area around the submarine (m)")]
    [Tooltip("Groups closer than this to the submarine are active (simulated, and drawn when in view). Also how far away new groups are brought in.")]
    public float observationRadius = 120f;
    [Tooltip("Active groups farther than this go back to the pool. Keep it larger than the Observation Radius.")]
    public float deactivationRadius = 160f;
    [Tooltip("New groups are never brought in closer than this, so nothing appears on top of or inside the submarine.")]
    public float minSpawnDistance = 25f;
    [Tooltip("How far above and below the submarine (m) animals are brought in, as a share of the Observation Radius. Lower = animals stay nearer your own depth.")]
    [Range(0.2f, 1f)] public float verticalReach = 0.6f;
    [Tooltip("New groups inside the view are only allowed this far out (share of the Observation Radius), where the murk hides them arriving. Closer in, they come from outside the view.")]
    [Range(0.5f, 1f)] public float inViewSpawnFraction = 0.8f;

    [Header("Population")]
    [Tooltip("Most animals active at once, anywhere.")]
    public int maxActiveAnimals = 260;
    [Tooltip("Most animals active while the submarine is in each zone: Sunlight, Twilight, Midnight, Abyssal, Hadal. Life thins out with depth, like the real ocean.")]
    public int[] maxAnimalsPerZone = { 260, 180, 70, 45, 35 };
    [Tooltip("Multiplies both limits above. 0.5 = half as busy, 2 = twice as busy.")]
    [Range(0f, 3f)] public float spawnDensity = 1f;
    [Tooltip("Most groups of the same species near the submarine at once, so one species doesn't take over.")]
    public int maxGroupsPerSpecies = 3;
    [Tooltip("How many groups may be brought in per check (spreads the work, no spikes).")]
    [Range(1, 8)] public int spawnsPerCheck = 2;

    [Header("Megalodon")]
    [Tooltip("Megalodons (schools with MegalodonChase) are never pooled: always switched on, simulated and drawn, " +
             "wherever the submarine is. They roam their own depths and come after the submarine when they see it.")]
    public bool keepMegalodonsActive = true;

    [Header("Behaviour of new groups")]
    [Tooltip("Chance that a new group's first trip crosses the submarine's view (swims past the windows).")]
    [Range(0f, 1f)] public float passByChance = 0.55f;
    [Tooltip("Passing groups keep at least this far from the submarine (m).")]
    public float passByClearance = 12f;

    [Header("Performance")]
    [Tooltip("Seconds between checks (distance, depth, view, pooling). The fish themselves still move every frame.")]
    public float checkInterval = 0.25f;
    [Tooltip("Visible groups closer than this run at full detail; farther or off-screen ones run in low detail.")]
    public float fullDetailDistance = 70f;
    [Tooltip("The camera that looks out of the submarine. Empty = the main camera (the VR headset camera).")]
    public Camera viewCamera;

    [Header("Live status (read-only, while playing)")]
    [SerializeField] string submarineZone;
    [SerializeField] float submarineRealDepth;
    [SerializeField] int activeGroups;
    [SerializeField] int activeAnimals;
    [SerializeField] int visibleAnimals;
    [SerializeField] int lowDetailGroups;
    [SerializeField] int pooledGroups;
    [SerializeField, TextArea(2, 8)] string activeSpecies;

    // ---------------------------------------------------------------- the pool
    class Group
    {
        public OceanVizSchool school;
        public MegalodonChase chase;
        public string species;
        public OceanVizFish[] fish;
        public Renderer[] renderers;
        public bool active;
        public bool leaving;      // dissolving away; switched off once every fish has faded out
        public bool alwaysOn;     // a megalodon: never goes back to the pool
        public float weight;
        public float activatedAt;
    }

    readonly List<Group> groups = new List<Group>();
    readonly Dictionary<string, int> activePerSpecies = new Dictionary<string, int>();
    readonly List<string> eligibleSpecies = new List<string>();
    readonly List<float> eligibleWeights = new List<float>();
    readonly Dictionary<string, List<Group>> pooledBySpecies = new Dictionary<string, List<Group>>();
    readonly Plane[] frustum = new Plane[6];
    readonly StringBuilder sb = new StringBuilder();
    float nextCheck;
    bool haveFrustum, started, startedFading;

    public int ActiveAnimals => activeAnimals;
    public int ActiveGroups => activeGroups;

    // Added automatically to the fish root when the scene starts, so you don't have to run the setup tool again.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        var root = GameObject.Find("OceanViz_Fish");
        if (root != null && root.GetComponent<OceanVizEcosystem>() == null) root.AddComponent<OceanVizEcosystem>();
    }

    void OnValidate()
    {
        observationRadius = Mathf.Max(10f, observationRadius);
        deactivationRadius = Mathf.Max(observationRadius + 5f, deactivationRadius);
        minSpawnDistance = Mathf.Clamp(minSpawnDistance, 0f, observationRadius * 0.8f);
        checkInterval = Mathf.Max(0.02f, checkInterval);
        if (maxAnimalsPerZone == null || maxAnimalsPerZone.Length != 5)
        {
            var z = new[] { 260, 180, 70, 45, 35 };
            if (maxAnimalsPerZone != null) for (int i = 0; i < Mathf.Min(5, maxAnimalsPerZone.Length); i++) z[i] = maxAnimalsPerZone[i];
            maxAnimalsPerZone = z;
        }
    }

    void Start()
    {
        // Every school under this object (also switched-off ones) joins the pool.
        foreach (OceanVizSchool s in GetComponentsInChildren<OceanVizSchool>(true))
        {
            var g = new Group
            {
                school = s,
                chase = s.GetComponent<MegalodonChase>(),
                species = SpeciesOf(s),
                fish = s.GetComponentsInChildren<OceanVizFish>(true),
                renderers = s.GetComponentsInChildren<Renderer>(true),
                active = s.gameObject.activeSelf,
            };
            if (g.fish.Length == 0) continue;
            g.weight = s.spawnWeight >= 0f ? s.spawnWeight : AutoWeight(g);
            g.alwaysOn = keepMegalodonsActive && g.chase != null;
            if (g.alwaysOn)
            {
                // Switched on for good, fully visible, at full detail.
                s.gameObject.SetActive(true);
                foreach (OceanVizFish f in g.fish) if (f != null) f.ShowNow();
                g.active = true;
                s.LowDetail = false;
            }
            groups.Add(g);
        }

        // The pool re-places every other group whenever it is used, but megalodons stay where they were saved in the
        // scene. If that is outside their depth band or inside rock (e.g. after changing the World Scale), move them.
        foreach (Group g in groups) if (g.alwaysOn) EnsureInOwnWaters(g);

        started = true;
        Check(true);
        startedFading = true;   // from now on, animals dissolve in
    }

    void Update()
    {
        if (!started || Time.time < nextCheck) return;
        nextCheck = Time.time + checkInterval;
        Check(false);
    }

    // ---------------------------------------------------------------- one check
    void Check(bool first)
    {
        if (!OceanVizSchool.TryGetSubmarine(out Vector3 sub, out _)) return;   // no submarine (yet): leave everything as it is

        Camera cam = viewCamera != null ? viewCamera : Camera.main;
        haveFrustum = cam != null;
        if (haveFrustum) GeometryUtility.CalculateFrustumPlanes(cam, frustum);

        int zone = AbyssalGarden.DepthZones.IndexAt(sub.y);
        submarineZone = AbyssalGarden.DepthZones.All[zone].name + " (" + AbyssalGarden.DepthZones.All[zone].scientific + ")";
        submarineRealDepth = Mathf.Round(AbyssalGarden.DepthZones.RealDepth(sub.y));
        float reachY = observationRadius * verticalReach;
        float reachTop = sub.y + reachY, reachBottom = sub.y - reachY;

        int zoneCap = maxAnimalsPerZone != null && zone < maxAnimalsPerZone.Length ? maxAnimalsPerZone[zone] : maxActiveAnimals;
        int budget = Mathf.RoundToInt(Mathf.Min(maxActiveAnimals, zoneCap) * spawnDensity);

        // 1. Active groups: keep, go to low detail, or go back to the pool.
        activeAnimals = 0; activeGroups = 0; visibleAnimals = 0; lowDetailGroups = 0;
        activePerSpecies.Clear();
        float deact2 = deactivationRadius * deactivationRadius;
        float full2 = fullDetailDistance * fullDetailDistance;
        foreach (Group g in groups)
        {
            if (g.alwaysOn)
            {
                // Megalodon: never pooled, never faded, never low detail, and not part of the zone's animal budget.
                if (!g.school.gameObject.activeSelf) g.school.gameObject.SetActive(true);
                g.active = true;
                g.leaving = false;
                g.school.LowDetail = false;
                Count(g.species, 1);
                continue;
            }
            if (!g.active) continue;
            bool visible = AnyVisible(g);
            if (g.leaving)
            {
                // Dissolving away: switch it off once it has faded out (or as soon as nobody can see it).
                if (!visible || AllFadedOut(g)) DeactivateNow(g);
                continue;
            }
            Vector3 c = CentreOf(g);
            float d2 = (c - sub).sqrMagnitude;
            bool hunting = g.chase != null && g.chase.IsHunting;
            bool depthOk = Overlaps(g.school, reachTop, reachBottom);

            if (!hunting && (d2 > deact2 || !depthOk))
            {
                // Out of sight (or the very first check): back to the pool at once.
                if (first || !visible) { DeactivateNow(g); continue; }
                // Too far but still on screen: dissolve into the murk instead of vanishing.
                if (d2 > deact2) { BeginLeaving(g); continue; }
                // Wrong depth but on screen: let it swim on until you look away.
            }

            bool low = !visible || d2 > full2;
            g.school.LowDetail = low;
            if (low) lowDetailGroups++;
            if (visible) visibleAnimals += g.fish.Length;
            activeGroups++;
            activeAnimals += g.fish.Length;
            Count(g.species, 1);
        }

        // Over budget (Spawn Density lowered, or a crowded zone left behind): send back the farthest groups you can't see.
        while (activeAnimals > budget && RemoveFarthestHidden(sub)) { }

        // 2. Bring in new groups around the submarine, from the species that live at this depth.
        int tries = first ? 40 : spawnsPerCheck;
        for (int i = 0; i < tries && activeAnimals < budget; i++)
        {
            Group g = PickGroup(reachTop, reachBottom, budget - activeAnimals);
            if (g == null) break;
            if (!Bring(g, sub, cam, reachTop, reachBottom, first)) continue;
            activeGroups++;
            activeAnimals += g.fish.Length;
            Count(g.species, 1);
        }

        int megalodons = 0;
        foreach (Group g in groups) if (g.alwaysOn) megalodons++;
        pooledGroups = groups.Count - activeGroups - megalodons;
        UpdateSpeciesText();
    }

    // ---------------------------------------------------------------- choosing who comes
    // A weighted random species among those that live at this depth and still have a group in the pool.
    Group PickGroup(float reachTop, float reachBottom, int room)
    {
        foreach (var kv in pooledBySpecies) kv.Value.Clear();   // lists are kept and re-used: no garbage per check
        foreach (Group g in groups)
        {
            if (g.alwaysOn || g.active || g.fish.Length > room && room < 8) continue;   // don't squeeze a big school into a tiny gap
            if (!Overlaps(g.school, reachTop, reachBottom)) continue;
            if (activePerSpecies.TryGetValue(g.species, out int n) && n >= maxGroupsPerSpecies) continue;
            if (!pooledBySpecies.TryGetValue(g.species, out var list)) pooledBySpecies[g.species] = list = new List<Group>();
            list.Add(g);
        }

        eligibleSpecies.Clear(); eligibleWeights.Clear();
        float total = 0f;
        foreach (var kv in pooledBySpecies)
        {
            if (kv.Value.Count == 0) continue;
            float w = Mathf.Max(0f, kv.Value[0].weight);
            if (w <= 0f) continue;
            eligibleSpecies.Add(kv.Key); eligibleWeights.Add(w); total += w;
        }
        if (total <= 0f) return null;
        float r = Random.value * total;
        for (int i = 0; i < eligibleSpecies.Count; i++)
        {
            r -= eligibleWeights[i];
            if (r > 0f && i < eligibleSpecies.Count - 1) continue;
            var list = pooledBySpecies[eligibleSpecies[i]];
            return list[Random.Range(0, list.Count)];
        }
        return null;
    }

    // Small animals are common, big ones rare (used when the school's Spawn Weight is -1 = Auto).
    static float AutoWeight(Group g)
    {
        float length = 0f;
        foreach (OceanVizFish f in g.fish) if (f != null) length = Mathf.Max(length, BodyLengthOf(f));
        if (g.chase != null) return 0.12f;   // the megalodon: a rare, memorable encounter
        if (length >= 8f) return 0.15f;      // whales, whale sharks
        if (length >= 3f) return 0.35f;      // sharks, marlin, mantas, dolphins
        if (length >= 1f) return 0.7f;
        return 1f;                           // small fish, schools
    }

    static float BodyLengthOf(OceanVizFish f)
    {
        var box = f.GetComponent<BoxCollider>();
        if (box == null) return 0.5f;
        Vector3 s = Vector3.Scale(box.size, f.transform.lossyScale);
        return Mathf.Max(s.x, s.y, s.z);
    }

    // ---------------------------------------------------------------- bringing a group in
    bool Bring(Group g, Vector3 sub, Camera cam, float reachTop, float reachBottom, bool first)
    {
        OceanVizSchool s = g.school;
        float top = Mathf.Min(s.TopY, reachTop), bottom = Mathf.Max(s.BottomY, reachBottom);
        if (top <= bottom || g.leaving) return false;
        float half = 0.5f, spread = 0f;
        foreach (OceanVizFish f in g.fish) if (f != null) half = Mathf.Max(half, BodyLengthOf(f) * 0.5f);
        Vector3 formationCentre = FormationCentre(g, out spread);
        float margin = half + Mathf.Min(spread, 6f) + 1f;
        bool crawler = false;
        foreach (OceanVizFish f in g.fish) if (f != null && f.onSeabed) { crawler = true; break; }

        for (int attempt = 0; attempt < 12; attempt++)
        {
            // Anywhere around the submarine: in front, beside, behind, above, below; at any distance in the area.
            Vector3 dir = Random.onUnitSphere; dir.y *= 0.6f;
            if (dir.sqrMagnitude < 0.01f) continue;
            dir.Normalize();
            float minD = Mathf.Max(minSpawnDistance, margin + 4f);
            float dist = Mathf.Lerp(minD, observationRadius * 0.95f, Mathf.Sqrt(Random.value));   // more room far out
            Vector3 p = sub + dir * dist;

            if (s.nearBottom)
            {
                if (!OceanVizWorld.FloorBelow(p.x, p.z, top, bottom - 2f, out float floor)) continue;
                float h = crawler ? half + 0.3f : Random.Range(s.heightAboveBottom.x, Mathf.Max(s.heightAboveBottom.x, s.heightAboveBottom.y));
                p.y = Mathf.Min(floor + h, s.TopY);
                if (p.y < s.BottomY - 2f) continue;
            }
            else
            {
                if (top - bottom < margin * 2f) p.y = (top + bottom) * 0.5f;
                else p.y = Mathf.Clamp(p.y, bottom + margin, top - margin);
            }
            if (p.y > OceanVizWorld.SurfaceY - (half + 2f)) continue;

            float d = Vector3.Distance(p, sub);
            if (d < minD || d > observationRadius) continue;
            // Don't pop into view close up: inside the view only far out, where the murk hides the arrival.
            if (!first && haveFrustum && InView(p, margin) && d < observationRadius * inViewSpawnFraction) continue;
            if (!crawler && !OceanVizWorld.IsOpenWater(p, Mathf.Min(margin, half + 2f, 25f))) continue;

            Place(g, p, formationCentre, sub, cam);
            return true;
        }
        return false;
    }

    // Moves the whole group (keeping its formation) to p, turns it, gives it a first trip, and switches it on.
    void Place(Group g, Vector3 p, Vector3 formationCentre, Vector3 sub, Camera cam)
    {
        OceanVizSchool s = g.school;
        Vector3? firstGoal = null;
        Vector3 heading;

        Vector3 toSub = sub - p; toSub.y = 0f;
        if (toSub.sqrMagnitude < 0.01f) toSub = Vector3.forward;
        toSub.Normalize();
        if (Random.value < passByChance && TryPassBy(s, p, sub, toSub, out Vector3 goal))
        {
            firstGoal = goal;
            heading = goal - p; heading.y = 0f;
        }
        else
        {
            heading = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;   // its own way
        }
        if (heading.sqrMagnitude < 0.01f) heading = Vector3.forward;
        Quaternion look = Quaternion.LookRotation(heading.normalized, Vector3.up);

        // The formation turns with the heading, around its centre.
        Quaternion turn = look * Quaternion.Inverse(Quaternion.LookRotation(AverageForward(g), Vector3.up));
        foreach (OceanVizFish f in g.fish)
        {
            if (f == null) continue;
            Vector3 offset = turn * (f.transform.position - formationCentre);
            if (offset.sqrMagnitude > 400f) offset = offset.normalized * 20f;   // a straggler left far behind: bring it in
            // Rigidbody too, so the interpolation doesn't draw one frame at the old place (a flash).
            f.Teleport(p + offset, look * Quaternion.Euler(0f, Random.Range(-12f, 12f), 0f));
        }
        s.transform.position = p;

        s.gameObject.SetActive(true);
        Physics.SyncTransforms();
        // Dissolve in (the first check of the game shows the starting animals at once).
        foreach (OceanVizFish f in g.fish) if (f != null) { if (startedFading) f.FadeIn(); else f.ShowNow(); }
        g.leaving = false;
        s.Recycle(firstGoal);
        if (g.chase != null) g.chase.ResetChase();
        g.active = true;
        g.activatedAt = Time.time;
        s.LowDetail = true;   // until the next check sees it
    }

    // A first trip that crosses the submarine's view: to the far side, offset sideways so it passes, never hits.
    bool TryPassBy(OceanVizSchool s, Vector3 p, Vector3 sub, Vector3 toSub, out Vector3 goal)
    {
        Vector3 side = Vector3.Cross(Vector3.up, toSub);
        for (int i = 0; i < 4; i++)
        {
            float offset = Random.Range(passByClearance, Mathf.Max(passByClearance + 1f, observationRadius * 0.4f)) * (Random.value < 0.5f ? -1f : 1f);
            float beyond = Random.Range(0.3f, 0.9f) * observationRadius;
            goal = sub + side * offset + toSub * beyond;
            goal.y = Mathf.Clamp(p.y + Random.Range(-6f, 6f), s.BottomY + 1f, s.TopY - 1f);
            if (s.nearBottom) continue;   // bottom dwellers roam their seabed on their own
            if (!OceanVizWorld.IsOpenWater(goal, 2f) || !OceanVizWorld.ClearPath(p, goal)) continue;
            return true;
        }
        goal = p;
        return false;
    }

    // A megalodon that starts outside its own depths or inside rock: move it into open water in its band,
    // below the submarine if there is one (so the stalking doesn't take ages), else around where it was.
    void EnsureInOwnWaters(Group g)
    {
        OceanVizSchool s = g.school;
        Vector3 centre = FormationCentre(g, out float spread);
        float half = 0.5f;
        foreach (OceanVizFish f in g.fish) if (f != null) half = Mathf.Max(half, BodyLengthOf(f) * 0.5f);
        float margin = half + Mathf.Min(spread, 6f) + 1f;

        bool inBand = centre.y <= s.TopY && centre.y >= s.BottomY;
        if (inBand && OceanVizWorld.IsOpenWater(centre, Mathf.Min(margin, half + 2f, 25f))) return;

        Vector3 around = OceanVizSchool.TryGetSubmarine(out Vector3 sub, out _) ? sub : centre;
        float top = s.TopY - margin, bottom = s.BottomY + margin;
        if (top < bottom) top = bottom = (s.TopY + s.BottomY) * 0.5f;

        for (int attempt = 0; attempt < 200; attempt++)
        {
            float r = Mathf.Lerp(0f, 400f, attempt / 200f) * WorldScale();
            Vector2 off = Random.insideUnitCircle * Mathf.Max(20f, r);
            float y = Mathf.Lerp(top, Mathf.Max(bottom, top - 300f * WorldScale()), Random.value);   // the top of its band first
            Vector3 p = new Vector3(around.x + off.x, y, around.z + off.y);
            if (!OceanVizWorld.IsOpenWater(p, Mathf.Min(margin, half + 2f, 25f))) continue;

            Camera cam = viewCamera != null ? viewCamera : Camera.main;
            Place(g, p, centre, around, cam);
            Debug.Log($"[OceanViz] {s.name} started outside its own waters; moved to depth {AbyssalGarden.DepthZones.RealDepth(p.y):0} m.");
            return;
        }
        Debug.LogWarning($"[OceanViz] {s.name}: couldn't find open water in its depth band to move it to.", s);
    }

    // Searches scale with the World Scale (the world is that many times bigger than the original design).
    static float WorldScale() => Mathf.Max(1f, AbyssalGarden.Layout.Scale);

    // ---------------------------------------------------------------- back to the pool
    // At once (nobody can see it).
    void DeactivateNow(Group g)
    {
        if (g.chase != null) g.chase.ResetChase();
        foreach (OceanVizFish f in g.fish) if (f != null) f.ShowNow();   // fully there next time it is used
        g.school.gameObject.SetActive(false);   // physics bodies, scripts and renderers all stop
        g.active = false;
        g.leaving = false;
    }

    // Slowly: it dissolves away, and the next checks switch it off when it has gone.
    void BeginLeaving(Group g)
    {
        if (g.chase != null) g.chase.ResetChase();
        foreach (OceanVizFish f in g.fish) if (f != null) f.FadeOut();
        g.leaving = true;
    }

    static bool AllFadedOut(Group g)
    {
        foreach (OceanVizFish f in g.fish) if (f != null && f.isActiveAndEnabled && !f.FadedOut) return false;
        return true;
    }

    bool RemoveFarthestHidden(Vector3 sub)
    {
        Group worst = null; float worstD = -1f;
        foreach (Group g in groups)
        {
            if (g.alwaysOn || !g.active || g.leaving || AnyVisible(g) || (g.chase != null && g.chase.IsHunting)) continue;
            float d = (CentreOf(g) - sub).sqrMagnitude;
            if (d > worstD) { worstD = d; worst = g; }
        }
        if (worst == null) return false;
        DeactivateNow(worst);
        activeGroups--;
        activeAnimals -= worst.fish.Length;
        Count(worst.species, -1);
        return true;
    }

    // ---------------------------------------------------------------- helpers
    // The species' depth band (in the scene) reaches into the band of water around the submarine.
    static bool Overlaps(OceanVizSchool s, float reachTop, float reachBottom) => s.TopY >= reachBottom && s.BottomY <= reachTop;

    bool InView(Vector3 p, float radius)
    {
        for (int i = 0; i < 6; i++) if (frustum[i].GetDistanceToPoint(p) < -radius) return false;
        return true;
    }

    // Seen by the GAME camera (Renderer.isVisible would also count the Scene view while testing in the Editor).
    bool AnyVisible(Group g)
    {
        foreach (Renderer r in g.renderers)
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            if (haveFrustum ? GeometryUtility.TestPlanesAABB(frustum, r.bounds) : r.isVisible) return true;
        }
        return false;
    }

    static Vector3 CentreOf(Group g)
    {
        if (g.school.Count > 0) return g.school.Centre;
        return FormationCentre(g, out _);
    }

    static Vector3 FormationCentre(Group g, out float spread)
    {
        Vector3 c = Vector3.zero; int n = 0;
        foreach (OceanVizFish f in g.fish) if (f != null) { c += f.transform.position; n++; }
        c = n > 0 ? c / n : g.school.transform.position;
        spread = 0f;
        foreach (OceanVizFish f in g.fish) if (f != null) spread = Mathf.Max(spread, Vector3.Distance(c, f.transform.position));
        return c;
    }

    static Vector3 AverageForward(Group g)
    {
        Vector3 v = Vector3.zero;
        foreach (OceanVizFish f in g.fish) if (f != null) v += f.transform.forward;
        v.y = 0f;
        return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.forward;
    }

    void Count(string species, int delta)
    {
        activePerSpecies.TryGetValue(species, out int n);
        activePerSpecies[species] = Mathf.Max(0, n + delta);
    }

    // "Cod school 3" -> "Cod", "Blue Shark 2" -> "Blue Shark".
    static string SpeciesOf(OceanVizSchool s)
    {
        string n = s.name;
        int i = n.IndexOf(" school ", System.StringComparison.Ordinal);
        if (i > 0) return n.Substring(0, i);
        int sp = n.LastIndexOf(' ');
        if (sp > 0 && int.TryParse(n.Substring(sp + 1), out _)) return n.Substring(0, sp);
        return n;
    }

    void UpdateSpeciesText()
    {
        sb.Clear();
        foreach (var kv in activePerSpecies)
        {
            if (kv.Value <= 0) continue;
            if (sb.Length > 0) sb.Append(", ");
            sb.Append(kv.Key);
            if (kv.Value > 1) sb.Append(" x").Append(kv.Value);
        }
        activeSpecies = sb.ToString();
    }

    /// <summary>Species names of the groups active right now (for tests and debugging).</summary>
    public void GetActiveSpecies(List<string> into)
    {
        into.Clear();
        foreach (var kv in activePerSpecies) if (kv.Value > 0) into.Add(kv.Key);
    }

    /// <summary>For tests and debugging: re-runs the check now (e.g. right after moving the submarine).</summary>
    public void CheckNow() { nextCheck = Time.time + checkInterval; Check(false); }

    void OnDrawGizmosSelected()
    {
        if (!OceanVizSchool.TryGetSubmarine(out Vector3 sub, out _)) return;
        Gizmos.color = new Color(0.2f, 1f, 0.6f, 0.6f);
        Gizmos.DrawWireSphere(sub, observationRadius);
        Gizmos.color = new Color(1f, 0.5f, 0.2f, 0.4f);
        Gizmos.DrawWireSphere(sub, deactivationRadius);
        Gizmos.color = new Color(1f, 1f, 1f, 0.3f);
        Gizmos.DrawWireSphere(sub, minSpawnDistance);
    }
}
