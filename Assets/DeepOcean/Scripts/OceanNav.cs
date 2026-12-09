using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Shared "where can I swim?" helpers for the sea creatures.
///
/// Unity's NavMesh is a map of the SEABED (a walkable surface), not of the open water, so swimmers use it like this:
///   - If the straight line to where they want to go is clear water, they just swim there.
///   - If rock / a cliff / a trench wall is in the way, they ask the NavMesh for a route along the seabed below
///     and follow its corners, at their own swimming height (always kept above the seabed).
/// Seabed crawlers (isopods, sea cucumbers...) walk the NavMesh route directly.
/// The NavMesh itself is baked around the submarine by OceanNavMeshBaker.
/// </summary>
public static class OceanNav
{
    static readonly RaycastHit[] hits = new RaycastHit[16];
    static readonly NavMeshPath path = new NavMeshPath();

    /// <summary>Layers that never hold rock (the OceanViz fish): skipped, so hundreds of fish don't slow the checks down.</summary>
    public static int SkipLayers;

    /// <summary>An obstacle is anything solid that isn't a creature or a moving body (the submarine).</summary>
    public static bool IsObstacle(Collider c) =>
        c != null && !c.isTrigger && !MarineCreature.IsCreature(c) && c.attachedRigidbody == null;

    /// <summary>World Y of the ground below this point: terrain first, otherwise a ray down onto rock meshes.</summary>
    public static bool TryGetSeabedY(Vector3 p, out float y)
    {
        foreach (Terrain t in Terrain.activeTerrains)
        {
            Vector3 tp = t.transform.position, s = t.terrainData.size;
            if (p.x >= tp.x && p.x <= tp.x + s.x && p.z >= tp.z && p.z <= tp.z + s.z)
            {
                y = tp.y + t.SampleHeight(p);
                return true;
            }
        }

        int n = Physics.RaycastNonAlloc(p + Vector3.up * 50f, Vector3.down, hits, 3000f, ~SkipLayers, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        y = 0f;
        for (int i = 0; i < n; i++)
        {
            if (!IsObstacle(hits[i].collider)) continue;
            if (hits[i].distance < best) { best = hits[i].distance; y = hits[i].point.y; }
        }
        return best < float.MaxValue;
    }

    /// <summary>True if rock is in the way between a and b for something of this radius.</summary>
    public static bool IsBlocked(Vector3 a, Vector3 b, float radius)
    {
        Vector3 d = b - a;
        float dist = d.magnitude;
        if (dist < 0.01f) return false;
        int n = Physics.SphereCastNonAlloc(a, Mathf.Max(0.05f, radius), d / dist, hits, dist, ~SkipLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
            if (IsObstacle(hits[i].collider) && hits[i].distance > 0f) return true;
        return false;
    }

    /// <summary>
    /// Fills 'route' with the points to swim through to reach 'to'.
    /// Returns false if there is no way there (pick a different destination).
    /// </summary>
    public static bool FindRoute(Vector3 from, Vector3 to, float radius, float clearance, bool onSeabed, List<Vector3> route)
    {
        route.Clear();
        if (!onSeabed && !IsBlocked(from, to, radius)) { route.Add(to); return true; }

        // Route along the seabed NavMesh.
        if (!TryGetSeabedY(from, out float fromGround) || !TryGetSeabedY(to, out float toGround)) return false;
        float search = Mathf.Max(10f, clearance * 2f);
        if (!NavMesh.SamplePosition(new Vector3(from.x, fromGround, from.z), out NavMeshHit start, search, NavMesh.AllAreas)) return false;
        if (!NavMesh.SamplePosition(new Vector3(to.x, toGround, to.z), out NavMeshHit end, search, NavMesh.AllAreas)) return false;
        if (!NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)
            return false;

        Vector3[] corners = path.corners;
        for (int i = 1; i < corners.Length; i++)
        {
            Vector3 c = corners[i];
            if (onSeabed) { route.Add(c); continue; }
            // Swim at a height between the start and target heights, but never lower than 'clearance' above the seabed.
            float t = corners.Length > 1 ? (float)i / (corners.Length - 1) : 1f;
            float y = Mathf.Lerp(from.y, to.y, t);
            route.Add(new Vector3(c.x, Mathf.Max(y, c.y + clearance), c.z));
        }
        if (route.Count == 0) return false;   // start and end are the same spot on the NavMesh
        if (!onSeabed) route[route.Count - 1] = to;
        return route.Count > 0;
    }
}
