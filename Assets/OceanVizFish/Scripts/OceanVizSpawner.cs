using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Spawns the OceanViz animals by itself while playing, the way OceanViz does when you press "Add" for a species in
/// its UI (DynamicEntitiesGroup + BoidSchoolSpawnSystem), only automatic:
///
///  - SPECIES BY DEPTH: every species whose real depth range includes the camera's depth is added; when you dive or
///    climb out of its range it dissolves away. So new species appear as you go deeper, like changing OceanViz's location.
///  - POPULATION: OceanViz starts a species at 25% of its maxPopulation (Population Share in the library). If all the
///    species here add up to more than Max Animals, each is scaled down by the same share (each keeps at least one).
///  - EVERY ANIMAL ON ITS OWN: each animal is created separately at a random point near its species' spawn spot
///    (spawn_clustering decides how spread out), with a random heading and a random size (scale_min..scale_max).
///    They then swim freely around you (OceanVizSchool's area around the camera, OceanVizFish's boid steering).
///  - LEFT BEHIND: an animal you have left far behind, out of view, is moved back near you, out of view.
///  - THE MEGALODON roams its own deep waters and hunts the submarine (MegalodonChase); it is always there.
///
/// Nothing to place in the scene: it starts by itself in any scene with the submarine. The species and the settings
/// are in Assets/OceanVizFish/Resources/OceanVizSpeciesLibrary.asset (rebuilt from the prefabs when you press Play).
/// The animals are put under an object called "OceanViz_Fish" (one child per species), which the sonar and the cockpit
/// contacts read.
/// </summary>
[DefaultExecutionOrder(-70)]   // before the schools plan and the fish swim
public class OceanVizSpawner : MonoBehaviour
{
    public const string RootName = "OceanViz_Fish";

    [Header("Live status (read-only)")]
    [SerializeField] float cameraRealDepth;
    [SerializeField] int activeSpecies;
    [SerializeField] int activeAnimals;
    [SerializeField] int wantedAnimals;
    [SerializeField, TextArea(2, 10)] string speciesHere;

    class Group
    {
        public OceanVizSpeciesLibrary.Species species;
        public OceanVizSchool school;
        public float nextTry;      // no room found for it: don't search again before this time
        public int failedTries;
        public readonly List<OceanVizFish> fish = new List<OceanVizFish>();
        public int wanted;
        public bool leaving;
        public Vector3 spawnCentre;
        public float clusterRadius;
        public float bodyHalf;
    }

    OceanVizSpeciesLibrary library;
    readonly List<Group> groups = new List<Group>();
    readonly List<Group> megalodons = new List<Group>();
    Transform staging;   // switched off: new animals are sized here before they wake up
    Camera cam;
    float nextCheck;
    bool firstSpawn = true;
    int relocateGroup, relocateFish;
    const float MaxCatchUp = 0.06f;
    readonly System.Text.StringBuilder sb = new System.Text.StringBuilder();

    // ---------------------------------------------------------------- start by itself

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        // A spawner is already placed in the scene: use that one.
        if (FindFirstObjectByType<OceanVizSpawner>(FindObjectsInactive.Include) != null) return; 
        
        OceanVizSpeciesLibrary lib = OceanVizSpeciesLibrary.Load();
        if (lib == null || lib.species.Count == 0) return;
        if (FindFirstObjectByType<SubmarineController>() == null) return;   // only in the ocean scene

        // The fish used to be placed in the scene by the setup tool. Those are replaced by spawned ones.
        GameObject old = GameObject.Find(RootName);
        if (old != null)
        {
            Debug.LogWarning("[OceanViz] The scene still has the old placed fish ('OceanViz_Fish'). They are removed while " +
                             "playing; remove them for good with Tools > OceanViz Fish > Build Fish Prefabs (or Remove Old Placed Fish).");
            old.name = RootName + " (old, removed)";
            old.SetActive(false);
            Destroy(old);
        }
        var root = new GameObject(RootName);
        root.AddComponent<OceanVizSpawner>().library = lib;
    }

    void Awake()
    {
        if (library == null) library = OceanVizSpeciesLibrary.Load();
        var stage = new GameObject("OceanViz_Spawning");
        stage.SetActive(false);
        staging = stage.transform;
    }

    void OnDestroy()
    {
        OceanVizSchool.SetCameraArea(false, Vector3.zero, 35f, 10f);
        OceanVizSchool.SwimAlong = Vector3.zero;
        if (staging != null) Destroy(staging.gameObject);
    }

    // ---------------------------------------------------------------- every frame

    void Update()
    {
        if (library == null) return;
        // A slow frame may catch up at most 3 physics steps (Unity's setting allowed 16, which made slow frames slower).
        if (Time.maximumDeltaTime > MaxCatchUp) Time.maximumDeltaTime = MaxCatchUp;
        if (cam == null || !cam.isActiveAndEnabled) cam = Camera.main;
        if (cam == null) return;
        Vector3 eye = cam.transform.position;
        OceanVizSchool.SetCameraArea(true, eye, library.areaRadius, library.areaHalfHeight);
        OceanVizSchool.PassingSpeed = library.passingSpeed; OceanVizSchool.SwimAlong = SwimAlongVelocity(eye);
        OceanVizSchool.SubmarineClearance = Mathf.Max(0f, library.submarineClearance);

        if (Time.time >= nextCheck)
        {
            nextCheck = Time.time + Mathf.Max(0.05f, library.checkInterval);
            Check(eye);
        }
        SpawnSome(eye);
        RelocateLeftBehind(eye);
        CleanUp();
    }

    // The fish swim a few m/s and the submarine up to 60: without this they are left behind at once. They get the part of
    // the submarine's speed above Passing Speed, so they are passed as slowly as in The Meg project.
    Vector3 SwimAlongVelocity(Vector3 eye)
    {
        if (library.passingSpeed <= 0f || eye.y > OceanVizWorld.SurfaceY) return Vector3.zero;
        if (!OceanVizSchool.TryGetSubmarine(out _, out Vector3 v) || !OceanVizSchool.NearHull(eye, 10f)) return Vector3.zero;   // not on board
        float speed = v.magnitude;
        return speed <= library.passingSpeed ? Vector3.zero : v * (1f - library.passingSpeed / speed);
    }

    // Which species belong at this depth, and how many of each.
    void Check(Vector3 eye)
    {
        cameraRealDepth = Mathf.Round(AbyssalGarden.DepthZones.RealDepth(eye.y));

        // The megalodons: always there, a fixed number, each one on its own.
        foreach (var sp in library.species)
            if (sp.enabled && sp.megalodon && sp.prefab != null)
                while (megalodons.Count < Mathf.Max(1, sp.maxPopulation)) megalodons.Add(CreateGroup(sp, eye, 1, true));

        // Everyone else: the species living at this depth.
        var here = new List<OceanVizSpeciesLibrary.Species>();
        var want = new List<int>();
        int total = 0;
        foreach (var sp in library.species)
        {
            if (!sp.enabled || sp.megalodon || sp.prefab == null) continue;
            if (cameraRealDepth < sp.minRealDepth - library.depthMargin || cameraRealDepth > sp.maxRealDepth + library.depthMargin) continue;
            int n = sp.fixedCount ? sp.maxPopulation
                                  : Mathf.Max(1, Mathf.RoundToInt(sp.maxPopulation * library.populationShare * Mathf.Max(0.01f, library.amount)));
            here.Add(sp); want.Add(n); total += n;
        }
        float share = total > library.maxAnimals && total > 0 ? library.maxAnimals / (float)total : 1f;

        wantedAnimals = 0;
        var stillWanted = new HashSet<Group>();
        for (int i = 0; i < here.Count; i++)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(want[i] * share));
            wantedAnimals += n;
            Group g = groups.Find(x => x.species == here[i]);
            if (g == null) { g = CreateGroup(here[i], eye, n, false); groups.Add(g); }
            if (g.leaving) foreach (OceanVizFish f in g.fish) if (f != null) f.FadeIn();   // came back: dissolve in again
            g.leaving = false;
            g.wanted = n;
            stillWanted.Add(g);
        }
        foreach (Group g in groups)
            if (!g.leaving && !stillWanted.Contains(g))
            {
                g.leaving = true;   // out of its depth now: dissolve away
                foreach (OceanVizFish f in g.fish) if (f != null) f.FadeOut();
            }

        UpdateStatus();
    }

    // ---------------------------------------------------------------- creating

    Group CreateGroup(OceanVizSpeciesLibrary.Species sp, Vector3 eye, int wanted, bool megalodon)
    {
        var go = new GameObject(sp.name);
        go.SetActive(false);                  // set it up before it wakes up
        go.transform.SetParent(transform, false);

        var g = new Group { species = sp, wanted = wanted };
        g.bodyHalf = BodyHalf(sp);
        var school = go.AddComponent<OceanVizSchool>();
        school.minRealDepth = sp.minRealDepth;
        school.maxRealDepth = sp.maxRealDepth;
        school.nearBottom = sp.nearBottom || sp.crawler;
        school.heightAboveBottom = sp.crawler ? Vector2.zero : new Vector2(0.5f + g.bodyHalf, 3f + g.bodyHalf * 2f);
        school.spacing = Mathf.Clamp(g.bodyHalf * 2.5f, 0.3f, 40f);
        if (megalodon)
        {
            var chase = go.AddComponent<MegalodonChase>();
            if (!string.IsNullOrEmpty(sp.chaseSettings)) JsonUtility.FromJsonOverwrite(sp.chaseSettings, chase);
        }
        g.school = school;
        go.SetActive(true);

        // OceanViz: the animals are spawned around one spot, spread by spawn_clustering:
        // radius = bounds extent x (1 - clustering)^2 (never so tight that they spawn inside each other).
        g.spawnCentre = megalodon ? MegalodonSpot(school, eye) : AreaPoint(sp, school, eye, true);
        go.transform.position = g.spawnCentre;
        float oneMinus = 1f - Mathf.Clamp01(sp.spawnClustering);
        float packed = g.bodyHalf * 3f * Mathf.Pow(Mathf.Max(1, wanted), 1f / 3f);   // room for them all
        g.clusterRadius = Mathf.Max(library.areaRadius * oneMinus * oneMinus, packed);
        return g;
    }

    // Creates up to Spawn Per Frame new animals for the groups that need more.
    void SpawnSome(Vector3 eye)
    {
        int budget = Mathf.Max(1, library.spawnPerFrame);
        foreach (Group g in megalodons)
        {
            // No room for it? Try again later: it must never use up the other animals' turn.
            if (g.fish.Count >= g.wanted || Time.time < g.nextTry) continue;
            if (SpawnOne(g, eye)) budget--; else g.nextTry = Time.time + 1f;
        }
        foreach (Group g in groups)
        {
            if (g.leaving || Time.time < g.nextTry) continue;
            bool failed = false;
            while (budget > 0 && g.fish.Count < g.wanted)
            {
                if (!SpawnOne(g, eye)) { failed = true; break; }
                g.failedTries = 0;
                budget--;
            }
            if (failed)
            {
                // No room here (e.g. a seabed animal while you are far above the seabed). Searching the rock is slow:
                // wait longer after every miss (0.1 to 2 s) instead of searching every frame, one search per frame.
                g.nextTry = Time.time + Mathf.Min(2f, 0.1f * (1 << Mathf.Min(g.failedTries++, 5))) * Random.Range(0.8f, 1.2f);
                break;
            }
            if (budget <= 0) break;
        }
        // Too many (fewer wanted now): dissolve the extra ones away.
        foreach (Group g in groups)
            for (int i = g.wanted; i < g.fish.Count; i++) if (g.fish[i] != null) g.fish[i].FadeOut();
        if (budget > 0) firstSpawn = false;   // everything that was wanted at the start is there
    }

    bool SpawnOne(Group g, Vector3 eye)
    {
        OceanVizSpeciesLibrary.Species sp = g.species;
        if (!TryFishSpot(g, out Vector3 pos))
        {
            g.spawnCentre = g.species.megalodon ? MegalodonSpot(g.school, eye) : AreaPoint(sp, g.school, eye, true);   // try elsewhere next time
            return false;
        }
        // OceanViz: a random heading and a random size for every animal.
        Quaternion rot = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        GameObject obj = Instantiate(sp.prefab, pos, rot, staging);   // asleep: sized before it wakes up
        obj.name = sp.name;
        float average = Mathf.Max(0.01f, (sp.scaleMin + sp.scaleMax) * 0.5f);
        float scale = SizeOf(sp) * (sp.megalodon ? 1f : Mathf.Lerp(1f, Random.Range(sp.scaleMin, sp.scaleMax) / average, library.sizeVariation));
        obj.transform.localScale = Vector3.one * scale;
        // NavMesh AI: finds a way around rock along the seabed NavMesh (baked around the submarine) when the straight
        // line is blocked. The megalodon has its own (MegalodonChase).
        if (library.useNavMesh && !sp.megalodon && obj.GetComponent<FishNavigator>() == null)
        {
            var nav = obj.AddComponent<FishNavigator>();
            nav.checkEvery = library.navCheckEvery;
        }
        obj.transform.SetParent(g.school.transform, true);         // wakes up here, in its school
        var fish = obj.GetComponent<OceanVizFish>();
        if (fish == null) { Destroy(obj); return false; }
        fish.placedScale = scale;
        if (firstSpawn) fish.ShowNow(); else fish.FadeIn();
        g.fish.Add(fish);
        return true;
    }

    // A place for one more animal near its group's spawn spot, in water at its depth (on the seabed for crawlers).
    bool TryFishSpot(Group g, out Vector3 p)
    {
        OceanVizSpeciesLibrary.Species sp = g.species;
        OceanVizSchool s = g.school;
        for (int attempt = 0; attempt < 6; attempt++)
        {
            p = g.spawnCentre + Random.insideUnitSphere * g.clusterRadius;
            if (sp.crawler || sp.nearBottom)
            {
                if (!OceanVizWorld.FloorBelow(p.x, p.z, Mathf.Max(s.TopY, p.y + 10f), s.BottomY - 20f, out float floor)) continue;
                p.y = sp.crawler ? floor + g.bodyHalf * 0.5f + 0.3f
                                 : Mathf.Min(floor + Random.Range(s.heightAboveBottom.x, s.heightAboveBottom.y), s.TopY);
                if (sp.crawler) return true;
            }
            else p.y = Mathf.Clamp(p.y, s.BottomY + g.bodyHalf, Mathf.Min(s.TopY, OceanVizWorld.SurfaceY - 2f - g.bodyHalf));
            if (!Fits(p, g.bodyHalf) || NearSubmarine(p, g.bodyHalf)) continue;
            return true;
        }
        p = Vector3.zero;
        return false;
    }

    // A random place in the area around the camera (OceanViz's bounds) at this species' depths, out of view if it can.
    Vector3 AreaPoint(OceanVizSpeciesLibrary.Species sp, OceanVizSchool s, Vector3 eye, bool hidden)
    {
        Vector3 fallback = eye;
        for (int i = 0; i < 16; i++)
        {
            Vector2 r = Random.insideUnitCircle * library.areaRadius;
            Vector3 p = eye + new Vector3(r.x, Random.Range(-library.areaHalfHeight, library.areaHalfHeight), r.y);
            p.y = Mathf.Clamp(p.y, s.BottomY + 1f, Mathf.Min(s.TopY, OceanVizWorld.SurfaceY - 2f - BodyHalf(sp)));
            if ((sp.nearBottom || sp.crawler) &&
                OceanVizWorld.FloorBelow(p.x, p.z, Mathf.Max(s.TopY, eye.y + library.areaHalfHeight), s.BottomY - 20f, out float floor))
                p.y = Mathf.Min(floor + (sp.crawler ? 0.5f : 2f), s.TopY);
            if (!(sp.crawler ? !OceanVizWorld.IsRock(p) : Fits(p, BodyHalf(sp))) || NearSubmarine(p, BodyHalf(sp) + library.areaRadius * 0.1f)) continue;
            fallback = p;
            if (hidden && i < 12 && InView(p)) continue;
            return p;
        }
        return fallback;
    }

    // The megalodon's own waters: somewhere around you, but at its depth, in open water.
    Vector3 MegalodonSpot(OceanVizSchool s, Vector3 eye)
    {
        for (int i = 0; i < 40; i++)
        {
            float angle = Random.value * Mathf.PI * 2f, distance = Random.Range(150f, 300f);
            Vector3 p = eye + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * distance;
            p.y = Random.Range(s.BottomY + 20f, Mathf.Max(s.BottomY + 20f, s.TopY - 20f));
            if (OceanVizWorld.IsOpenWater(p, 12f)) return p;
        }
        // Nothing but rock around here: the middle of the Blue Hole, which is always open water.
        Vector3 hole = AbyssalGarden.Layout.ToWorld(new Vector3(AbyssalGarden.Layout.PitX, AbyssalGarden.Layout.FloorY, AbyssalGarden.Layout.PitZ));
        hole.y = Random.Range(Mathf.Max(s.BottomY, hole.y) + 100f, s.TopY - 40f);
        return hole;
    }

    // Room for its whole body (small fish: just not in the rock).
    static bool Fits(Vector3 p, float bodyHalf) =>
        bodyHalf < 1.5f ? !OceanVizWorld.IsRock(p) : OceanVizWorld.IsOpenWater(p, Mathf.Min(25f, bodyHalf * 0.8f));

    // Inside (or right next to) the submarine: no animal is spawned there.
    bool NearSubmarine(Vector3 p, float bodyHalf) =>
        OceanVizSchool.TryNearestHull(p, library.submarineClearance + bodyHalf * 2f + 1f, out _, out _);

    bool InView(Vector3 p)
    {
        if (cam == null) return false;
        Vector3 v = cam.WorldToViewportPoint(p);
        return v.z > 0f && v.x > -0.1f && v.x < 1.1f && v.y > -0.1f && v.y < 1.1f;
    }

    // The species' own size and its Size setting, times Fish Size (not the megalodon).
    float SizeOf(OceanVizSpeciesLibrary.Species sp) =>
        sp.scale * (sp.megalodon ? 1f : Mathf.Max(0.05f, library.fishSize))
                 * (sp.size > 0f ? sp.size : 1f);

    float BodyHalf(OceanVizSpeciesLibrary.Species sp)
    {
        var box = sp.prefab != null ? sp.prefab.GetComponent<BoxCollider>() : null;
        Vector3 size = box != null ? box.size : Vector3.one * 0.5f;
        return Mathf.Max(size.x, size.y, size.z) * 0.5f * SizeOf(sp);   // the box is in the prefab's own space; Scale includes the prefab's scale
    }

    // ---------------------------------------------------------------- keeping it tidy

    // You moved on fast: animals left far behind, out of view, come back near you (out of view).
    // A few animals are checked each frame and at most one is moved: finding a place is slow, and moving dozens in one
    // frame made the game freeze while the submarine was travelling.
    void RelocateLeftBehind(Vector3 eye)
    {
        float far2 = library.leftBehindDistance * library.leftBehindDistance;
        for (int checks = 0; checks < 30 && groups.Count > 0; checks++)
        {
            if (relocateGroup >= groups.Count) relocateGroup = 0;
            Group g = groups[relocateGroup];
            if (g.leaving || relocateFish >= g.fish.Count) { relocateGroup++; relocateFish = 0; continue; }
            OceanVizFish f = g.fish[relocateFish++];
            if (f == null) continue;
            if (f.Stuck)
            {
                if (f.IsVisible && !f.FadedOut) { f.FadeOut(); continue; }   // dissolve away first, then move it
            }
            else if ((f.Position - eye).sqrMagnitude < far2 || f.IsVisible) continue;
            Vector3 p = AreaPoint(g.species, g.school, eye, true);
            if ((p - eye).sqrMagnitude < 0.01f) return;   // no room found this time (that would be where you are)
            f.Teleport(p, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            f.FadeIn();
            return;
        }
    }

    // Removes animals that have dissolved away, and species that have left.
    void CleanUp()
    {
        for (int gi = groups.Count - 1; gi >= 0; gi--)
        {
            Group g = groups[gi];
            for (int i = g.fish.Count - 1; i >= 0; i--)
            {
                OceanVizFish f = g.fish[i];
                if (f == null) { g.fish.RemoveAt(i); continue; }
                bool extra = g.leaving || i >= g.wanted;
                if (extra && (f.FadedOut || !f.IsVisible)) { Destroy(f.gameObject); g.fish.RemoveAt(i); }
            }
            if (g.leaving && g.fish.Count == 0)
            {
                if (g.school != null) Destroy(g.school.gameObject);
                groups.RemoveAt(gi);
            }
        }
    }

    void UpdateStatus()
    {
        activeSpecies = 0; activeAnimals = 0;
        sb.Clear();
        foreach (Group g in groups)
        {
            if (g.leaving) continue;
            activeSpecies++;
            activeAnimals += g.fish.Count;
            sb.Append(g.species.name).Append(": ").Append(g.fish.Count).Append('/').Append(g.wanted).Append('\n');
        }
        foreach (Group g in megalodons) activeAnimals += g.fish.Count;
        speciesHere = sb.ToString();
    }
}
