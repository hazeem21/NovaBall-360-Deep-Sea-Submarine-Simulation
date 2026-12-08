using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Keeps Assets/OceanVizFish/Resources/OceanVizSpeciesLibrary.asset (what OceanVizSpawner spawns) up to date by itself:
/// rebuilt from the fish prefabs every time you press Play and before every build, so there is nothing to place or
/// fill in. For each prefab it takes OceanViz's numbers (maxPopulation, spawn_clustering, scale_min/max), where the
/// species lives (OceanVizFishSetup's depth list) and your size for it (FishSizes.json). Your settings at the top of
/// the asset, a species you switched off, and the megalodon's chase settings are kept.
/// </summary>
[InitializeOnLoad]
public class OceanVizSpeciesLibraryBuilder : IPreprocessBuildWithReport
{
    const string PrefabFolder = "Assets/OceanVizFish/Prefabs";

    static OceanVizSpeciesLibraryBuilder()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.ExitingEditMode) Build(false);
        };
    }

    public int callbackOrder => 0;
    public void OnPreprocessBuild(BuildReport report) => Build(false);

    [MenuItem("Tools/OceanViz Fish/Rebuild Species Library (done by itself on Play)")]
    static void BuildFromMenu()
    {
        OceanVizSpeciesLibrary lib = Build(true);
        if (lib != null) Selection.activeObject = lib;
    }

    /// <summary>Rebuilds the species list from the prefabs. Only saves when something changed.</summary>
    public static OceanVizSpeciesLibrary Build(bool log)
    {
        string[] prefabPaths = Directory.Exists(PrefabFolder)
            ? AssetDatabase.FindAssets("t:Prefab", new[] { PrefabFolder }).Select(AssetDatabase.GUIDToAssetPath)
                           .Where(p => Path.GetDirectoryName(p).Replace('\\', '/') == PrefabFolder).OrderBy(p => p).ToArray()
            : new string[0];
        if (prefabPaths.Length == 0) return null;

        OceanVizSpeciesLibrary lib = AssetDatabase.LoadAssetAtPath<OceanVizSpeciesLibrary>(OceanVizSpeciesLibrary.AssetPath);
        bool created = lib == null;
        if (created)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(OceanVizSpeciesLibrary.AssetPath));
            lib = ScriptableObject.CreateInstance<OceanVizSpeciesLibrary>();
        }
        string before = created ? "" : JsonUtility.ToJson(lib);

        var old = lib.species.Where(s => s != null && !string.IsNullOrEmpty(s.name)).GroupBy(s => s.name).ToDictionary(g => g.Key, g => g.First());
        Dictionary<string, float> sizes = OceanVizFishSetup.LoadSizes();
        lib.amount = OceanVizFishSetup.LoadAmount();

        var list = new List<OceanVizSpeciesLibrary.Species>();
        foreach (string path in prefabPaths)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) continue;
            var fish = prefab.GetComponent<OceanVizFish>();
            if (fish == null) continue;
            string name = prefab.name;
            OceanVizSpecies ov = OceanVizSpecies.For(name);
            bool fromOceanViz = ov != null && ov.fromOceanViz && ov.name == name;
            bool megalodon = name == "Megalodon";
            OceanVizFishSetup.LifeFor(name, ov != null && ov.seabed_bound, out float minDepth, out float maxDepth, out bool bottom, out int groups, out int size);

            var e = new OceanVizSpeciesLibrary.Species
            {
                name = name,
                prefab = prefab,
                minRealDepth = minDepth,
                maxRealDepth = maxDepth,
                nearBottom = bottom,
                crawler = fromOceanViz ? ov.seabed_bound : fish.onSeabed,
                scale = prefab.transform.localScale.x * (sizes.TryGetValue(name, out float s) ? s : 1f),
                megalodon = megalodon,
                // OceanViz species: its maxPopulation (spawned at Population Share). Others, and the megalodon: the
                // number from the depth list (groups x size), as it is.
                maxPopulation = megalodon ? Mathf.Max(1, groups * size) : fromOceanViz ? Mathf.Max(1, ov.maxPopulation) : Mathf.Max(1, groups * size),
                fixedCount = megalodon || !fromOceanViz,
                spawnClustering = fromOceanViz ? ov.spawn_clustering : 0.8f,
                scaleMin = fromOceanViz ? ov.scale_min : 0.85f,
                scaleMax = fromOceanViz ? ov.scale_max : 1.15f,
            };
            if (old.TryGetValue(name, out var was)) { e.enabled = was.enabled; e.size = was.size > 0f ? was.size : 1f; e.chaseSettings = was.chaseSettings; }
            list.Add(e);
        }
        lib.species = list;
        CaptureChaseSettings(lib);

        if (created) AssetDatabase.CreateAsset(lib, OceanVizSpeciesLibrary.AssetPath);
        else if (JsonUtility.ToJson(lib) != before) EditorUtility.SetDirty(lib);
        else { if (log) Debug.Log($"[OceanViz] Species library is up to date ({list.Count} species)."); return lib; }
        AssetDatabase.SaveAssets();
        if (log || created) Debug.Log($"[OceanViz] Species library rebuilt: {list.Count} species ({OceanVizSpeciesLibrary.AssetPath}).");
        return lib;
    }

    /// <summary>
    /// The megalodon used to be a school in the scene with MegalodonChase on it. If one is still in an open scene, its
    /// settings (sight, speeds...) are kept for the spawned megalodons.
    /// </summary>
    public static void CaptureChaseSettings(OceanVizSpeciesLibrary lib)
    {
        if (lib == null) return;
        MegalodonChase chase = null;
        for (int i = 0; i < EditorSceneManager.sceneCount && chase == null; i++)
        {
            var scene = EditorSceneManager.GetSceneAt(i);
            if (!scene.isLoaded) continue;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                chase = root.GetComponentInChildren<MegalodonChase>(true);
                if (chase != null) break;
            }
        }
        if (chase == null) return;
        string json = JsonUtility.ToJson(chase);
        foreach (var s in lib.species) if (s.megalodon) s.chaseSettings = json;
    }
}
