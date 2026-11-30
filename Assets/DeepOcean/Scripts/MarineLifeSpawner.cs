using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// MARINE LIFE BY DEPTH ZONE
///
/// Keeps sea creatures AROUND THE SUBMARINE, each only at the depths where it belongs
/// (dolphins and turtles near the surface, squid in the twilight, isopods on the trench floor...).
///
/// How it works (no hand-placing needed – the ocean is 20 x 32 km and 11 km deep):
///   - Every second it checks the submarine's depth.
///   - For every creature whose depth range includes that depth, it keeps "Max Alive" of them
///     within the spawn distance (mostly in front of the submarine, never right on top of it).
///   - Swimmers appear in open water; seabed creatures sit on the terrain.
///   - Creatures far behind the submarine are removed, so performance stays good (important in VR).
///   - Every creature gets a collider, so the SONAR detects it (OnSonarPingHit).
///   - NAVIGATION: a NavMesh of the seabed is baked around the submarine while playing (OceanNavMeshBaker),
///     so creatures find their way around rocks and cliffs instead of swimming into them.
///   - The submarine PUSHES creatures aside (MarineCreature) – it never gets stuck on a fish.
///   - "Chases Submarine" (the megalodon) makes a creature hunt the submarine instead of wandering.
///
/// Works with plain 3D models (.glb/.fbx) as well as prefabs:
///   - "Target Length" resizes any model to a real-world size in metres (downloaded models come in random sizes);
///   - "Model Yaw Offset" turns a model that faces sideways/backwards so it swims head-first;
///   - "Add Swim Behaviour" adds CreatureSwim (wandering + its own animation) to models without a script.
///
/// Attach to an empty GameObject "Marine_Life" (Tools > Deep Ocean > Add Marine Life does this and fills the list).
/// </summary>
public class MarineLifeSpawner : MonoBehaviour
{
    public enum Habitat { OpenWater, OnSeabed }

    [Serializable]
    public class Creature
    {
        public string label;
        [Tooltip("A prefab or a 3D model file (.glb / .fbx).")]
        public GameObject prefab;
        [Tooltip("OPTIONAL: an example of this animal placed in the Hierarchy (under Marine_Life/Animal_Templates).\n" +
                 "Resize / turn it in the Scene view; every spawned copy uses exactly that size and direction.\n" +
                 "Made by Tools > Deep Ocean > Put Animals In Hierarchy. Hidden while playing.")]
        public GameObject template;
        [Tooltip("Shallowest depth (metres) where this creature lives.")]
        public float minDepth = 0f;
        [Tooltip("Deepest depth (metres) where this creature lives.")]
        public float maxDepth = 200f;
        public Habitat habitat = Habitat.OpenWater;
        [Tooltip("How many may be around the submarine at the same time.")]
        [Min(0)] public int maxAlive = 3;

        [Header("Size and direction")]
        [Tooltip("Real length in metres (the model is resized to this). 0 = keep the model's own size.")]
        public float targetLength = 1f;
        [Tooltip("Random size variation (1 = exactly Target Length).")]
        public Vector2 sizeVariation = new Vector2(0.85f, 1.15f);
        [Tooltip("Turn the model if it swims sideways or backwards (try 90, -90 or 180).")]
        public float modelYawOffset = 0f;

        [Header("Animation")]
        [Tooltip("The model's own animation clip to loop (e.g. 'Swim Cycle'). Filled in by the Add Marine Life tool.")]
        public AnimationClip animationClip;
        [Tooltip("For rigged models WITHOUT animation: a procedural rig script that bends the bones and moves the animal\n" +
                 "(SharkSwimController, MantaController, JellyfishController, KrakenController). Empty = none.")]
        public string rigController = "";

        [Header("Movement")]
        [Tooltip("Add the simple swimming behaviour (turn OFF for prefabs that already have their own movement script).\n" +
                 "Ignored when a Rig Controller is used – that script moves the animal itself.")]
        public bool addSwimBehaviour = true;
        [Tooltip("Swimming / crawling speed (m/s). 0 = stays still.")]
        public float swimSpeed = 1.5f;
        [Tooltip("How far it wanders from where it appeared (m).")]
        public float wanderRadius = 30f;
        [Tooltip("Hunts the submarine instead of wandering (e.g. the megalodon). It circles the submarine when it catches up.")]
        public bool chasesSubmarine = false;

        [NonSerialized] public List<GameObject> alive = new List<GameObject>();
    }

    [Header("References")]
    public OceanScaleSettings scaleSettings;
    [Tooltip("The submarine (Submarine_Rig).")]
    public Transform submarine;

    [Header("Where creatures appear")]
    [Tooltip("Closest distance from the submarine a creature may appear (so it never pops up in your face).")]
    public float minSpawnDistance = 25f;
    [Tooltip("Farthest distance from the submarine a creature may appear.")]
    public float maxSpawnDistance = 70f;
    [Tooltip("How far above/below the submarine open-water creatures may appear.")]
    public float verticalSpread = 20f;
    [Tooltip("Prefer spawning in front of the submarine (0 = all around, 1 = mostly in front).")]
    [Range(0f, 1f)] public float preferInFront = 0.6f;
    [Tooltip("Creatures farther than this from the submarine are removed.")]
    public float despawnDistance = 200f;
    [Tooltip("Give each creature a collider so the sonar can detect it.")]
    public bool addSonarCollider = true;

    [Header("Navigation")]
    [Tooltip("Bake a NavMesh of the seabed around the submarine while playing, so creatures go around rocks and cliffs.")]
    public bool useNavigation = true;
    [Tooltip("Small fish dart away when the submarine comes closer than this (m). 0 = they don't flee.")]
    public float fleeDistance = 8f;

    [Header("Creatures")]
    public List<Creature> creatures = new List<Creature>();

    [HideInInspector] public int chaseSetupVersion;   // used by the Add Marine Life tool (ticks the megalodon's chase once)

    [Header("Read-only (for checking)")]
    [SerializeField] float submarineDepth;
    [SerializeField] int totalAlive;

    float nextCheck;

    void Start()
    {
        // The examples in the Hierarchy are only for editing – hide them in the game.
        foreach (Creature c in creatures)
            if (c.template != null) c.template.SetActive(false);

        if (useNavigation)
        {
            var baker = GetComponent<OceanNavMeshBaker>();
            if (baker == null) baker = gameObject.AddComponent<OceanNavMeshBaker>();
            baker.submarine = submarine;
        }
    }

    void Update()
    {
        if (submarine == null || scaleSettings == null) return;
        if (Time.time < nextCheck) return;
        nextCheck = Time.time + 1f;

        submarineDepth = scaleSettings.WorldYToDepthMetres(submarine.position.y);
        totalAlive = 0;

        foreach (Creature c in creatures)
        {
            if (c.alive == null) c.alive = new List<GameObject>();
            c.alive.RemoveAll(go => go == null);
            for (int i = c.alive.Count - 1; i >= 0; i--)
            {
                if ((c.alive[i].transform.position - submarine.position).sqrMagnitude > despawnDistance * despawnDistance)
                {
                    Destroy(c.alive[i]);
                    c.alive.RemoveAt(i);
                }
            }

            // Seabed creatures: only when the submarine is within reach of the bottom at that depth.
            bool inRange = submarineDepth >= c.minDepth - verticalSpread && submarineDepth <= c.maxDepth + verticalSpread;
            if (c.prefab != null && inRange && c.alive.Count < c.maxAlive)
            {
                GameObject spawned = TrySpawn(c);
                if (spawned != null) c.alive.Add(spawned);
            }
            totalAlive += c.alive.Count;
        }
    }

    GameObject TrySpawn(Creature c)
    {
        for (int attempt = 0; attempt < 8; attempt++)
        {
            // Horizontal direction, biased towards where the submarine is heading.
            Vector3 forward = Vector3.ProjectOnPlane(submarine.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
            forward.Normalize();
            Vector2 randomDir = UnityEngine.Random.insideUnitCircle.normalized;
            Vector3 dir = Vector3.Slerp(new Vector3(randomDir.x, 0f, randomDir.y), forward, preferInFront * UnityEngine.Random.value).normalized;
            Vector3 pos = submarine.position + dir * UnityEngine.Random.Range(minSpawnDistance, maxSpawnDistance);

            if (!TryGetSeabedY(pos.x, pos.z, out float seabedY)) continue;

            if (c.habitat == Habitat.OnSeabed)
            {
                pos.y = seabedY;
                if (submarine.position.y - seabedY > maxSpawnDistance) continue;   // seabed too far below to see
            }
            else
            {
                pos.y = submarine.position.y + UnityEngine.Random.Range(-verticalSpread, verticalSpread);
                pos.y = Mathf.Max(pos.y, seabedY + 4f);
            }

            float depth = scaleSettings.WorldYToDepthMetres(pos.y);
            if (depth < Mathf.Max(c.minDepth, 3f) || depth > c.maxDepth) continue;

            return CreateCreature(c, pos);
        }
        return null;   // no good spot this time – try again next second
    }

    GameObject CreateCreature(Creature c, Vector3 pos)
    {
        if (c.template != null) return CreateFromTemplate(c, pos);

        // Wrapper object: it moves and turns; the model inside can be rotated to face forward.
        var root = new GameObject(c.prefab.name);
        root.transform.SetParent(transform, false);
        root.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f));

        GameObject model = Instantiate(c.prefab, root.transform);
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.Euler(0f, c.modelYawOffset, 0f);

        // Resize to a real-world length.
        if (TryGetBounds(model, out Bounds b) && c.targetLength > 0f)
        {
            float length = Mathf.Max(b.size.x, b.size.y, b.size.z);
            if (length > 0.0001f)
            {
                float variation = UnityEngine.Random.Range(c.sizeVariation.x, c.sizeVariation.y);
                model.transform.localScale *= c.targetLength * variation / length;
            }
        }

        // Centre the model on the wrapper; seabed creatures rest their underside on the ground.
        if (TryGetBounds(model, out b))
        {
            Vector3 offset = root.transform.position - b.center;
            if (c.habitat == Habitat.OnSeabed) offset.y = root.transform.position.y - b.min.y;
            model.transform.position += offset;
        }

        AddBehaviours(c, root, model);
        return root;
    }

    /// <summary>Copy of the example in the Hierarchy: same size and direction as you set it there.</summary>
    GameObject CreateFromTemplate(Creature c, Vector3 pos)
    {
        Quaternion rot = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f) * c.template.transform.rotation;
        GameObject root = Instantiate(c.template, pos, rot, transform);
        root.name = c.template.name;
        root.transform.localScale = c.template.transform.localScale * UnityEngine.Random.Range(c.sizeVariation.x, c.sizeVariation.y);
        GameObject model = root.transform.childCount > 0 ? root.transform.GetChild(0).gameObject : root;
        root.SetActive(true);   // the template is hidden during play, so the copy starts hidden too

        if (c.habitat == Habitat.OnSeabed && TryGetBounds(root, out Bounds b))
            root.transform.position += Vector3.up * (pos.y - b.min.y);   // rest the underside on the seabed

        AddBehaviours(c, root, model);
        return root;
    }

    /// <summary>Swimming / rig script / clip / sonar collider + glow.</summary>
    void AddBehaviours(Creature c, GameObject root, GameObject model)
    {
        // The object that actually moves (and therefore carries the sonar collider).
        GameObject mover = root;

        float length = TryGetBounds(root, out Bounds size) ? Mathf.Max(size.size.x, size.size.y, size.size.z) : Mathf.Max(0.1f, c.targetLength);
        Transform chase = c.chasesSubmarine ? submarine : null;

        // Rigged model without animation: a procedural rig script (from Assets/Scripts) bends the bones AND moves it.
        Type rigType = FindType(c.rigController);
        if (rigType != null)
        {
            model.AddComponent(rigType);
            mover = model;
            // Shark / manta / kraken scripts: steer them with the navigation (and the chase).
            if (rigType == typeof(SharkSwimController) || rigType == typeof(MantaController) || rigType == typeof(KrakenController))
            {
                var nav = model.AddComponent<RigSwimNavigator>();
                nav.wanderRadius = c.wanderRadius;
                nav.bodyLength = length;
                nav.chaseTarget = chase;
                nav.circleDistance = Mathf.Max(12f, length * 1.2f);
            }
        }
        else if (c.addSwimBehaviour)
        {
            var swim = root.AddComponent<CreatureSwim>();
            swim.speed = c.swimSpeed;
            swim.wanderRadius = c.wanderRadius;
            swim.onSeabed = c.habitat == Habitat.OnSeabed;
            swim.turnRate = c.habitat == Habitat.OnSeabed ? 15f : 35f;
            swim.useNavigation = useNavigation;
            swim.bodySize = length;
            swim.submarine = submarine;
            swim.fleeDistance = length < 3f ? fleeDistance : 0f;   // only small animals flee
            swim.chaseTarget = chase;
            swim.circleDistance = Mathf.Max(10f, length * 1.2f);
        }

        // Model with its own animation clip: play it on a loop.
        if (c.animationClip != null && rigType == null)
        {
            var player = model.AddComponent<CreatureClipPlayer>();
            player.clip = c.animationClip;
        }

        if (addSonarCollider)
        {
            AddSonarCollider(mover);
            mover.AddComponent<SonarHighlight>();   // glows cyan for a moment when the sonar wave reaches it
        }

        // Last, so it sees all colliders: the submarine pushes this creature aside instead of getting stuck on it.
        var marine = mover.AddComponent<MarineCreature>();
        marine.submarine = submarine;
        marine.bodyLength = length;
    }

    /// <summary>Finds a script class by name (e.g. "JellyfishController") without needing a direct reference.</summary>
    static Type FindType(string typeName)
    {
        if (string.IsNullOrEmpty(typeName)) return null;
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type t = assembly.GetType(typeName);
            if (t != null && typeof(MonoBehaviour).IsAssignableFrom(t)) return t;
        }
        return null;
    }

    static bool TryGetBounds(GameObject go, out Bounds bounds)
    {
        bounds = default;
        bool found = false;
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
        {
            if (!found) { bounds = r.bounds; found = true; }
            else bounds.Encapsulate(r.bounds);
        }
        return found;
    }

    /// <summary>World Y of the seabed at (x, z), from whichever terrain tile is there.</summary>
    static bool TryGetSeabedY(float x, float z, out float y)
    {
        foreach (Terrain t in Terrain.activeTerrains)
        {
            Vector3 p = t.transform.position, s = t.terrainData.size;
            if (x >= p.x && x <= p.x + s.x && z >= p.z && z <= p.z + s.z)
            {
                y = p.y + t.SampleHeight(new Vector3(x, 0f, z));
                return true;
            }
        }
        y = 0f;
        return false;
    }

    static void AddSonarCollider(GameObject root)
    {
        if (root.GetComponentInChildren<Collider>() != null) return;
        if (!TryGetBounds(root, out Bounds b)) return;
        var sphere = root.AddComponent<SphereCollider>();
        sphere.center = root.transform.InverseTransformPoint(b.center);
        Vector3 s = root.transform.lossyScale;
        float scale = Mathf.Max(0.0001f, Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z)));
        sphere.radius = Mathf.Max(0.2f, Mathf.Max(b.extents.x, b.extents.y, b.extents.z) * 0.7f) / scale;   // collider radius is in local units
    }

    /// <summary>Remove every creature (e.g. when restarting the dive).</summary>
    public void ClearAll()
    {
        foreach (Creature c in creatures)
        {
            if (c.alive == null) continue;
            foreach (GameObject go in c.alive) if (go != null) Destroy(go);
            c.alive.Clear();
        }
    }
}
