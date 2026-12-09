using System.Collections.Generic;
using UnityEngine;

/// Finds a way around rock to the school's next place with the seabed NavMesh (baked by OceanNavMeshBaker),
/// and tells OceanVizFish which way to swim. Only used when rock blocks the straight line.
/// The submarine moves and floats above the seabed, so it can't be in that NavMesh: a way around its hull is worked out
/// separately, a few times a second, and goes first.
[RequireComponent(typeof(OceanVizFish))]
public class FishNavigator : MonoBehaviour
{
    [Tooltip("How often (seconds) this fish checks its way. Higher = cheaper.")]
    public float checkEvery = 1.5f;
    [Tooltip("How strongly the route pulls the fish (1 = like the school's goal).")]
    public float routeStrength = 1.5f;

    OceanVizFish fish;
    OceanVizSchool school;
    readonly List<Vector3> route = new List<Vector3>();
    int index;
    float nextCheck, nextSubCheck;
    bool aroundSub;
    Vector3 via;

    void Awake()
    {
        fish = GetComponent<OceanVizFish>();
        school = GetComponentInParent<OceanVizSchool>();
        OceanNavMeshBaker.EnsureExists();                          // makes the "Ocean_NavMesh" baker if there is none
        nextCheck = Time.time + Random.value * checkEvery;          // not every fish on the same frame
    }

    void OnDisable()
    {
        if (fish != null) fish.navSteer = Vector3.zero;
        route.Clear();
    }

    void Update()
    {
        if (school == null || !school.HasGoal || school.Overridden) { fish.navSteer = Vector3.zero; return; }
        Vector3 me = fish.Position;

        if (Time.time >= nextCheck)
        {
            nextCheck = Time.time + checkEvery * (school.LowDetail ? 3f : 1f);
            index = 0;
            if (!OceanNav.FindRoute(me, school.Goal, fish.BodyLength * 0.5f, fish.BodyLength, fish.onSeabed, route))
                route.Clear();                                      // no way known: swim normally
        }

        // The submarine in the way: first to a place beside it.
        if (Time.time >= nextSubCheck)
        {
            nextSubCheck = Time.time + Random.Range(0.2f, 0.3f);
            aroundSub = OceanVizSchool.TryWayAroundHull(me, school.Target, OceanVizSchool.SubmarineClearance + fish.BodyLength * 0.5f,
                                                        fish.onSeabed, out via);
        }
        if (aroundSub) { fish.navSteer = (via - me).normalized * routeStrength; return; }

        // Skip the corners already reached.
        float reach = Mathf.Max(2f, fish.BodyLength);
        while (index < route.Count - 1 && (route[index] - me).sqrMagnitude < reach * reach) index++;

        // Only one point = the way is clear: no help needed.
        fish.navSteer = route.Count > 1 && index < route.Count ? (route[index] - me).normalized * routeStrength : Vector3.zero;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;   // the route around the rock (select the fish while playing)
        Vector3 from = fish != null ? fish.Position : transform.position;
        for (int i = index; i < route.Count; i++) { Gizmos.DrawLine(from, route[i]); from = route[i]; }
    }
}