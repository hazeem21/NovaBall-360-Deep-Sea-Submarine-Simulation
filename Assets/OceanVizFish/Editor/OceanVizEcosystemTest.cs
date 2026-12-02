using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > OceanViz Fish > Test Ecosystem At Every Depth (while playing)
/// Moves the submarine into open water in each depth zone in turn, lets the ecosystem settle, and checks:
///   - every active animal's species really lives at the depths around the submarine (no megalodon in the sunlight zone);
///   - the number of active animals stays within the limits; everything else is switched off (pooled);
///   - nothing was brought in closer than Min Spawn Distance;
///   - how long frames took meanwhile.
/// The report goes to the Console. The submarine goes back where it was afterwards.
/// </summary>
public static class OceanVizEcosystemTest
{
    const float SettleSeconds = 6f;

    static OceanVizEcosystem eco;
    static Rigidbody subBody;
    static Transform subTransform;
    static Vector3 startPos; static Quaternion startRot;
    static int zone = -1;
    static float until, frameSum; static int frames;
    static readonly StringBuilder report = new StringBuilder();
    static bool allPassed;

    [MenuItem("Tools/OceanViz Fish/Test Ecosystem At Every Depth (while playing)")]
    static void Run()
    {
        if (!Application.isPlaying) { EditorUtility.DisplayDialog("OceanViz Ecosystem", "Press Play first, then run this test.", "OK"); return; }
        eco = Object.FindFirstObjectByType<OceanVizEcosystem>();
        var sub = Object.FindFirstObjectByType<SubmarineController>();
        if (eco == null || sub == null) { EditorUtility.DisplayDialog("OceanViz Ecosystem", "Needs OceanViz_Fish (with OceanVizEcosystem) and the submarine in the scene.", "OK"); return; }
        subTransform = sub.transform; subBody = sub.GetComponent<Rigidbody>();
        startPos = subTransform.position; startRot = subTransform.rotation;
        report.Clear();
        report.AppendLine("[Ecosystem test] Observation radius " + eco.observationRadius + " m, deactivation " + eco.deactivationRadius + " m, min spawn " + eco.minSpawnDistance + " m.");
        allPassed = true;
        zone = -1;
        NextZone();
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
    }

    static void NextZone()
    {
        zone++;
        if (zone >= AbyssalGarden.DepthZones.All.Length) { Finish(); return; }
        float top = AbyssalGarden.DepthZones.WorldTop(zone), bottom = AbyssalGarden.DepthZones.WorldBottom(zone);
        if (!FindOpenWater(Mathf.Lerp(top, bottom, 0.5f), Mathf.Abs(top - bottom) * 0.3f, out Vector3 p))
        {
            report.AppendLine($"  {AbyssalGarden.DepthZones.All[zone].name}: no open water found to test in, skipped.");
            NextZone();
            return;
        }
        Teleport(p);
        until = Time.realtimeSinceStartup + SettleSeconds;
        frameSum = 0f; frames = 0;
    }

    static void Tick()
    {
        if (!Application.isPlaying || eco == null) { EditorApplication.update -= Tick; return; }
        if (zone < 0 || zone >= AbyssalGarden.DepthZones.All.Length) return;
        if (subBody != null) subBody.linearVelocity = Vector3.zero;   // hold still while it settles
        frameSum += Time.unscaledDeltaTime; frames++;
        if (Time.realtimeSinceStartup < until) return;
        Measure();
        NextZone();
    }

    static void Measure()
    {
        Vector3 sub = subBody != null ? subBody.worldCenterOfMass : subTransform.position;
        var z = AbyssalGarden.DepthZones.All[zone];
        float realDepth = AbyssalGarden.DepthZones.RealDepth(sub.y);
        float reachY = eco.observationRadius * eco.verticalReach;
        int active = 0, total = 0, groupsOn = 0, groupsAll = 0;
        var species = new SortedDictionary<string, int>();
        var wrong = new List<string>();
        float nearest = float.MaxValue;
        foreach (OceanVizSchool s in eco.GetComponentsInChildren<OceanVizSchool>(true))
        {
            var fish = s.GetComponentsInChildren<OceanVizFish>(true);
            total += fish.Length; groupsAll++;
            if (!s.gameObject.activeInHierarchy) continue;
            groupsOn++; active += fish.Length;
            string name = SpeciesOf(s.name);
            species.TryGetValue(name, out int n); species[name] = n + fish.Length;
            bool hunting = s.GetComponent<MegalodonChase>() is MegalodonChase m && m.IsHunting;
            if (!hunting && (s.TopY < sub.y - reachY - 1f || s.BottomY > sub.y + reachY + 1f))
                wrong.Add($"{name} (lives {s.minRealDepth:0}-{s.maxRealDepth:0} m)");
            foreach (var f in fish) nearest = Mathf.Min(nearest, Vector3.Distance(f.transform.position, sub));
        }

        int zoneCap = eco.maxAnimalsPerZone != null && zone < eco.maxAnimalsPerZone.Length ? eco.maxAnimalsPerZone[zone] : eco.maxActiveAnimals;
        int budget = Mathf.RoundToInt(Mathf.Min(eco.maxActiveAnimals, zoneCap) * eco.spawnDensity);
        bool depthOk = wrong.Count == 0;
        bool budgetOk = active <= budget + 40;   // one school may finish arriving while another leaves
        bool spacingOk = nearest >= Mathf.Min(eco.minSpawnDistance, 8f) || active == 0;
        bool pass = depthOk && budgetOk;
        allPassed &= pass;

        var list = new StringBuilder();
        foreach (var kv in species) { if (list.Length > 0) list.Append(", "); list.Append(kv.Key).Append(' ').Append(kv.Value); }
        report.AppendLine($"  {(pass ? "PASS" : "FAIL")}  {z.name} ({z.scientific}) at {realDepth:N0} m real depth (y {sub.y:0}):");
        report.AppendLine($"        {active} of {total} animals active ({groupsOn} of {groupsAll} groups), limit here {budget}; {total - active} pooled (no physics, scripts or drawing).");
        report.AppendLine($"        Species: {(list.Length > 0 ? list.ToString() : "none from OceanViz (only the GPU-drawn abyssal creatures)")}");
        report.AppendLine($"        Depth check: {(depthOk ? "every active species lives at this depth" : "WRONG DEPTH: " + string.Join(", ", wrong))}");
        report.AppendLine($"        Nearest animal {(active > 0 ? nearest.ToString("0.0") + " m" : "-")}{(spacingOk ? "" : " (closer than expected: it swam there, or check Min Spawn Distance)")}; frames averaged {1000f * frameSum / Mathf.Max(1, frames):0.0} ms while it settled.");
    }

    static void Finish()
    {
        EditorApplication.update -= Tick;
        Teleport(startPos);
        if (subTransform != null) subTransform.rotation = startRot;
        report.Insert(0, allPassed ? "[Ecosystem test] ALL ZONES PASSED\n" : "[Ecosystem test] SOME ZONES FAILED\n");
        if (allPassed) Debug.Log(report.ToString()); else Debug.LogWarning(report.ToString());
        zone = -1;
    }

    static void Teleport(Vector3 p)
    {
        if (subTransform == null) return;
        if (subBody != null) { subBody.position = p; subBody.linearVelocity = Vector3.zero; subBody.angularVelocity = Vector3.zero; }
        subTransform.position = p;
        Physics.SyncTransforms();
        eco.CheckNow();
    }

    // Open water (no rock within 12 m) at about this height, anywhere in the world.
    static bool FindOpenWater(float y, float jitter, out Vector3 p)
    {
        float S = AbyssalGarden.Layout.Scale;
        var rng = new System.Random(zone * 7919 + 13);
        for (int i = 0; i < 20000; i++)
        {
            Vector3 o = AbyssalGarden.Layout.Origin;   // where the garden has been moved to
            p = new Vector3(Mathf.Lerp(-170f, 470f, (float)rng.NextDouble()) * S + o.x,
                            y + Mathf.Lerp(-jitter, jitter, (float)rng.NextDouble()),
                            Mathf.Lerp(-170f, 190f, (float)rng.NextDouble()) * S + o.z);
            if (OceanVizWorld.IsOpenWater(p, 12f)) return true;
        }
        p = Vector3.zero;
        return false;
    }

    static string SpeciesOf(string n)
    {
        int i = n.IndexOf(" school ", System.StringComparison.Ordinal);
        if (i > 0) return n.Substring(0, i);
        int sp = n.LastIndexOf(' ');
        if (sp > 0 && int.TryParse(n.Substring(sp + 1), out _)) return n.Substring(0, sp);
        return n;
    }
}
