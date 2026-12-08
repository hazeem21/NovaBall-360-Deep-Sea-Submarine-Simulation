using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Bakes a NavMesh of the seabed AROUND THE SUBMARINE while you play, so the sea creatures know their way
/// around rocks, cliffs and trench walls (see OceanNav).
///
/// Why at runtime: the ocean is 20 x 32 km and 11 km deep, far too big to bake in the editor.
/// Only a square of 'Area Size' under the submarine is baked; it is re-baked in the background
/// (without freezing the game) when the submarine has moved 'Rebake Distance' away.
/// Creatures and the submarine itself are left out of the bake – only terrain and rock count.
///
/// Added automatically (by MarineLifeSpawner, or by the OceanViz fish schools as "Ocean_NavMesh") – you don't need to attach it yourself.
/// </summary>
public class OceanNavMeshBaker : MonoBehaviour
{
    public Transform submarine;
    [Tooltip("Width of the baked square around the submarine (m). Creatures appear up to ~70 m away and are removed at 200 m.")]
    public float areaSize = 400f;
    [Tooltip("Height of the baked box (m), centred on the seabed under the submarine. Big enough for steep trench walls.")]
    public float areaHeight = 800f;
    [Tooltip("Re-bake when the submarine is this far (m) from the last bake centre.")]
    public float rebakeDistance = 120f;
    [Tooltip("Detail of the NavMesh (m). Smaller = more accurate but slower to bake.")]
    public float voxelSize = 1f;
    [Tooltip("Steepest slope (degrees) the seabed may have to be part of the NavMesh.")]
    [Range(0f, 60f)] public float maxSlope = 60f;
    [Tooltip("The first few times, also re-bake after this many seconds (the Abyssal Garden rock is built while the game starts).")]
    public float rebakeEvery = 30f;

    [Header("Read-only (for checking)")]
    [SerializeField] bool baking;
    [SerializeField] int bakeCount;
    [SerializeField] int rockPiecesInLastBake;

    static OceanNavMeshBaker instanceInScene;

    /// <summary>Makes sure one baker exists in the scene (used by the OceanViz fish schools).</summary>
    public static void EnsureExists()
    {
        if (instanceInScene != null || !Application.isPlaying) return;
        instanceInScene = FindFirstObjectByType<OceanNavMeshBaker>();
        if (instanceInScene == null) instanceInScene = new GameObject("Ocean_NavMesh").AddComponent<OceanNavMeshBaker>();
    }

    NavMeshData data;
    NavMeshDataInstance instance;
    AsyncOperation operation;
    Vector3 lastCentre;
    bool hasBaked;
    int goodBakes;
    float lastBakeTime, nextFind;
    readonly List<NavMeshBuildSource> sources = new List<NavMeshBuildSource>();
    readonly List<NavMeshBuildMarkup> markups = new List<NavMeshBuildMarkup>();

    void OnEnable()
    {
        if (instanceInScene == null) instanceInScene = this;
        data = new NavMeshData();
        instance = NavMesh.AddNavMeshData(data);
        hasBaked = false;
    }

    void OnDisable()
    {
        instance.Remove();
    }

    void Update()
    {
        baking = operation != null && !operation.isDone;
        if (submarine == null && Time.time > nextFind)
        {
            nextFind = Time.time + 1f;
            var sub = FindFirstObjectByType<SubmarineController>();
            if (sub != null) submarine = sub.transform;
        }
        if (baking || submarine == null) return;

        Vector3 centre = submarine.position;
        if (!OceanNav.TryGetSeabedY(centre, out float seabedY)) return;
        centre.y = seabedY;

        Vector3 moved = centre - lastCentre;
        bool farEnough = new Vector2(moved.x, moved.z).magnitude > rebakeDistance || Mathf.Abs(moved.y) > areaHeight * 0.25f;
        // Retry soon while there was no rock yet (the world is still being built), and refresh a few times.
        // After a few good bakes only when the submarine has moved away: collecting the rock makes the game hitch.
        float wait = rockPiecesInLastBake == 0 ? 2f : goodBakes < 3 ? rebakeEvery : float.MaxValue;
        if (hasBaked && !farEnough && Time.time - lastBakeTime < wait) return;

        Bake(centre);
    }

    void Bake(Vector3 centre)
    {
        var bounds = new Bounds(centre, new Vector3(areaSize, areaHeight, areaSize));

        sources.Clear();
        NavMeshBuilder.CollectSources(bounds, ~OceanNav.SkipLayers, NavMeshCollectGeometry.PhysicsColliders, 0, markups, sources);
        // Only the seabed and rocks: leave out creatures and anything that moves (the submarine).
        sources.RemoveAll(s => s.component is Collider c && !OceanNav.IsObstacle(c));
        rockPiecesInLastBake = sources.Count;
        if (sources.Count > 0) goodBakes++;

        NavMeshBuildSettings settings = NavMesh.GetSettingsByID(0);
        settings.agentRadius = 1f;
        settings.agentHeight = 2f;
        settings.agentSlope = maxSlope;
        settings.agentClimb = 2f;
        settings.overrideVoxelSize = true;
        settings.voxelSize = Mathf.Max(0.1f, voxelSize);

        operation = NavMeshBuilder.UpdateNavMeshDataAsync(data, settings, sources, bounds);
        lastCentre = centre;
        hasBaked = true;
        lastBakeTime = Time.time;
        bakeCount++;
    }
}
