using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// EDITOR-ONLY one-click tool:  Tools > Deep Ocean > Add Marine Life
///
/// TO ADD MORE ANIMALS LATER: drop the model (.glb / .fbx / .prefab) into your Animals folder and click this again.
/// Only NEW animals are added; the ones already in the list (and your changes to them) are kept.
///
/// Where it looks: every folder whose name contains "Animal" or "Creature" (e.g. Assets/Animals,
/// Assets/Creatures, Assets/Models/Animals), including sub-folders.
///
/// DEPTH for each animal, in this order:
///   1. the folder name, if it says the zone, e.g. "1_Sunlight_0-200m" or "4_Abyssal_Trench_Floor";
///   2. otherwise the animal's file name (dolphin, squid, isopod, megalodon, lantern, sentinel...);
///   3. otherwise 3-1,000 m (change it in the Inspector – the label says "SET DEPTH").
/// SIZE, NUMBER and SPEED also come from the file name. Everything can be changed afterwards in the Inspector.
///
/// YOUR CHANGES ARE KEPT: every size / setting you change (in the list, or by resizing an example under
/// Animal_Templates) is remembered in Assets/DeepOcean/Settings/MarineLifeMemory.asset, and these tools reuse it
/// instead of the defaults – also in a new scene or after deleting an example.
/// </summary>
public static class MarineLifeSetupTool
{
    // ---- Known animals: file-name keyword -> size (m), how many at once, speed (m/s), depth range, habitat ----
    // The FIRST matching keyword wins, so more specific words are listed before general ones.
    struct Info
    {
        public float length; public int count; public float speed; public float minD, maxD; public bool seabed;
        public Info(float l, int c, float s, float min, float max, bool seabed = false)
        { length = l; count = c; speed = s; minD = min; maxD = max; this.seabed = seabed; }
    }

    static readonly (string key, Info info)[] KnownCreatures =
    {
        // ---- Sunlight zone (0-200 m) ----
        ("orca",        new Info(6.5f, 1, 2.5f,     3,   200)),
        ("dolphin",     new Info(2.5f, 3, 3.0f,     3,   200)),
        ("sword",       new Info(3.0f, 2, 3.0f,     3,   300)),
        ("turtle",      new Info(1.1f, 2, 0.7f,     3,   200)),
        ("sardine",     new Info(0.3f, 10, 1.5f,    3,   200)),
        ("fish_pack",   new Info(3.0f, 2, 1.2f,     3,   200)),   // a whole school in one model
        // ---- Twilight zone (200-1,000 m) ----
        ("bobtail",     new Info(0.35f, 4, 0.5f,  200,  1000)),
        ("viperfish",   new Info(0.4f, 4, 0.8f,   200,  2000)),
        ("squid",       new Info(1.8f, 3, 1.0f,   200,  1000)),
        ("whale",       new Info(20f, 1, 1.5f,     20,  1000)),   // blue whale ~500 m, sperm whale deeper
        // ---- Midnight / abyss ----
        ("manta",       new Info(5f, 2, 1.2f,    1000,  4000)),
        ("luminous",    new Info(0.8f, 10, 0.3f,  200,  6000)),   // glowing jellyfish
        ("drift",       new Info(0.8f, 10, 0.3f,  200,  6000)),
        ("jelly",       new Info(0.8f, 10, 0.3f,  200,  6000)),
        ("lantern",     new Info(2.5f, 2, 0.8f,  1000,  6000)),   // anglerfish-like "Abyssal Lantern Terror"
        ("angler",      new Info(0.6f, 4, 0.4f,  1000,  4500)),   // infographic: 4,500 m
        // ---- Abyss / Hadal ----
        ("sentinel",    new Info(6f, 1, 1.0f,    4000, 11000)),   // "Abyssal Sentinel"
        ("octopus",     new Info(4f, 1, 0.5f,    4000,  9000)),   // OctopusMonster / Kraken
        ("kraken",      new Info(8f, 1, 0.5f,    4000,  9000)),
        ("megalodon",   new Info(16f, 1, 3.0f,   6000, 11000)),   // "The Meg" – lives in the Hadal trench
        ("pliosaur",    new Info(10f, 1, 2.5f,   4000, 11000)),
        ("mosasaur",    new Info(12f, 1, 2.5f,   4000, 11000)),
        // ---- On the trench floor ----
        ("brittle",     new Info(0.5f, 6, 0.03f, 4000, 11000, true)),
        ("isopod",      new Info(0.45f, 5, 0.12f, 4000, 11000, true)),
        ("cucumber",    new Info(0.5f, 5, 0.02f, 4000, 11000, true)),
        // ---- General words last ----
        ("fishe",       new Info(0.5f, 5, 1.2f,     3,   200)),
        ("fish",        new Info(0.5f, 5, 1.2f,     3,   200)),
    };

    [MenuItem("Tools/Deep Ocean/Add Marine Life")]
    static void AddMarineLife()
    {
        var spawner = Object.FindFirstObjectByType<MarineLifeSpawner>();
        if (spawner == null)
        {
            var go = new GameObject("Marine_Life");
            Undo.RegisterCreatedObjectUndo(go, "Marine Life");
            spawner = go.AddComponent<MarineLifeSpawner>();
        }
        Undo.RecordObject(spawner, "Marine Life setup");
        MarineLifeMemory.Remember(spawner);   // save the current sizes first
        MarineLifeMemory memory = MarineLifeMemory.Load(create: false);

        GameObject rig = GameObject.Find("Submarine_Rig");
        if (rig != null) spawner.submarine = rig.transform;
        string[] scaleGuids = AssetDatabase.FindAssets("t:OceanScaleSettings");
        if (scaleGuids.Length > 0) spawner.scaleSettings = AssetDatabase.LoadAssetAtPath<OceanScaleSettings>(AssetDatabase.GUIDToAssetPath(scaleGuids[0]));

        // The megalodon hunts the submarine (set once; untick 'Chases Submarine' in the list if you don't want it).
        if (spawner.chaseSetupVersion < 1)
        {
            foreach (var c in spawner.creatures)
                if (c.prefab != null && c.prefab.name.ToLowerInvariant().Contains("megalodon")) c.chasesSubmarine = true;
            spawner.chaseSetupVersion = 1;
        }

        // Remove list entries whose model was deleted.
        int removed = spawner.creatures.RemoveAll(c => c.prefab == null);

        var existing = new HashSet<GameObject>();
        foreach (var c in spawner.creatures) existing.Add(c.prefab);

        // Give animals already in the list their animation, if they don't have one yet.
        int animated = 0;
        foreach (var c in spawner.creatures)
        {
            if (c.animationClip != null || !string.IsNullOrEmpty(c.rigController)) continue;
            if (SetUpAnimation(c, AssetDatabase.GetAssetPath(c.prefab))) animated++;
        }

        string[] folders = FindAnimalFolders();
        int added = 0, skipped = 0;
        var addedNames = new List<string>();
        foreach (string guid in AssetDatabase.FindAssets("t:GameObject", folders))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.Contains("/_Reduced") || path.Contains("_unused")) continue;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext != ".glb" && ext != ".gltf" && ext != ".fbx" && ext != ".prefab") continue;

            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (asset == null) { skipped++; continue; }
            if (existing.Contains(asset)) continue;
            if (asset.GetComponentInChildren<Renderer>(true) == null) { skipped++; continue; }   // broken / empty

            string fileName = Path.GetFileNameWithoutExtension(path);

            // Seen this animal before? Use the settings you gave it last time, not the defaults.
            MarineLifeMemory.Entry remembered = memory != null ? memory.Find(asset) : null;
            if (remembered != null && remembered.settings != null)
            {
                spawner.creatures.Add(MarineLifeMemory.Copy(remembered.settings));
                existing.Add(asset);
                addedNames.Add(fileName + " (your saved settings)");
                added++;
                continue;
            }

            string folderName = Path.GetFileName(Path.GetDirectoryName(path));
            Info info = GetInfo(fileName, folderName, out bool knownDepth);
            bool hasOwnScript = asset.GetComponentInChildren<MonoBehaviour>(true) != null;

            var creature = new MarineLifeSpawner.Creature
            {
                label = $"{fileName}  ({info.minD:N0}-{info.maxD:N0} m)" + (knownDepth ? "" : "  SET DEPTH"),
                prefab = asset,
                minDepth = info.minD,
                maxDepth = info.maxD,
                habitat = info.seabed ? MarineLifeSpawner.Habitat.OnSeabed : MarineLifeSpawner.Habitat.OpenWater,
                maxAlive = info.count,
                targetLength = info.length,
                swimSpeed = info.speed,
                wanderRadius = info.seabed ? 4f : 30f,
                modelYawOffset = GuessYawOffset(asset),
                addSwimBehaviour = !hasOwnScript,
                chasesSubmarine = fileName.ToLowerInvariant().Contains("megalodon"),
            };
            if (SetUpAnimation(creature, path)) animated++;
            spawner.creatures.Add(creature);
            existing.Add(asset);
            addedNames.Add(fileName);
            added++;
        }

        EditorUtility.SetDirty(spawner);
        EditorSceneManager.MarkSceneDirty(spawner.gameObject.scene);
        MarineLifeMemory.Remember(spawner);
        Selection.activeGameObject = spawner.gameObject;
        Debug.Log($"[Marine Life] Looked in: {string.Join(", ", folders)}\n" +
                  $"{added} new creature(s) added" + (added > 0 ? ": " + string.Join(", ", addedNames) : "") +
                  $". {spawner.creatures.Count} in the list now. {animated} creature(s) given an animation." +
                  (removed > 0 ? $" {removed} deleted model(s) removed from the list." : "") +
                  (skipped > 0 ? $" {skipped} file(s) skipped (empty or broken)." : ""));
    }

    /// <summary>
    /// Tools > Deep Ocean > Put Animals In Hierarchy (edit size)
    ///
    /// Puts one example of every animal in the list into the Hierarchy, under Marine_Life/Animal_Templates,
    /// lined up next to the submarine's start position so you can compare sizes. Select one and use the
    /// Scale tool (or Transform > Scale) to resize it, or rotate it if it faces the wrong way.
    /// Every animal the spawner creates is then an exact copy of its example. The examples are hidden while playing.
    /// Running it again only adds examples for animals that don't have one yet.
    /// </summary>
    [MenuItem("Tools/Deep Ocean/Put Animals In Hierarchy (edit size)")]
    static void PutAnimalsInHierarchy()
    {
        var spawner = Object.FindFirstObjectByType<MarineLifeSpawner>();
        if (spawner == null || spawner.creatures.Count == 0)
        {
            EditorUtility.DisplayDialog("Animals", "Run Tools > Deep Ocean > Add Marine Life first.", "OK");
            return;
        }
        Undo.RecordObject(spawner, "Animal templates");
        MarineLifeMemory.Remember(spawner);   // save the current sizes first
        MarineLifeMemory memory = MarineLifeMemory.Load(create: false);

        Transform folder = spawner.transform.Find("Animal_Templates");
        if (folder == null)
        {
            var f = new GameObject("Animal_Templates");
            Undo.RegisterCreatedObjectUndo(f, "Animal templates");
            f.transform.SetParent(spawner.transform, false);
            folder = f.transform;
        }

        // Line them up 15 m to the right of the submarine's start, just under the surface.
        GameObject rig = GameObject.Find("Submarine_Rig");
        Vector3 start = (rig != null ? rig.transform.position : Vector3.zero) + new Vector3(15f, 0f, 10f);
        start.y = -8f;
        float x = 0f;
        foreach (Transform t in folder) x = Mathf.Max(x, t.position.x - start.x + 5f);   // continue after existing ones

        int made = 0;
        foreach (var c in spawner.creatures)
        {
            if (c.prefab == null || c.template != null) continue;

            var root = new GameObject(Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(c.prefab)));
            Undo.RegisterCreatedObjectUndo(root, "Animal template");
            root.transform.SetParent(folder, false);

            var model = (GameObject)PrefabUtility.InstantiatePrefab(c.prefab, root.transform);
            if (model == null) model = Object.Instantiate(c.prefab, root.transform);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.Euler(0f, c.modelYawOffset, 0f);

            float length = 1f;
            MarineLifeMemory.Entry remembered = memory != null ? memory.Find(c.prefab) : null;
            if (remembered != null && remembered.hasTemplate)
            {
                // You sized / turned this animal before: put it back exactly like that.
                root.transform.rotation = remembered.rootRotation;
                root.transform.localScale = remembered.rootScale;
                model.transform.localPosition = remembered.modelLocalPosition;
                model.transform.localRotation = remembered.modelLocalRotation;
                model.transform.localScale = remembered.modelLocalScale;
                if (TryGetBounds(model, out Bounds rb)) length = Mathf.Max(rb.size.x, rb.size.z);
            }
            // Otherwise: real-world size from Target Length, then centre the model on its parent.
            else if (TryGetBounds(model, out Bounds b))
            {
                float size = Mathf.Max(b.size.x, b.size.y, b.size.z);
                if (c.targetLength > 0f && size > 0.0001f) model.transform.localScale *= c.targetLength / size;
                if (TryGetBounds(model, out b))
                {
                    model.transform.position += root.transform.position - b.center;
                    length = Mathf.Max(b.size.x, b.size.z);
                }
            }

            root.transform.position = start + Vector3.right * (x + length * 0.5f);
            x += length + 3f;
            c.template = root;
            made++;
        }

        EditorUtility.SetDirty(spawner);
        EditorSceneManager.MarkSceneDirty(spawner.gameObject.scene);
        MarineLifeMemory.Remember(spawner);
        Selection.activeGameObject = folder.gameObject;
        if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.FrameSelected();
        Debug.Log($"[Marine Life] {made} animal example(s) put in Marine_Life/Animal_Templates. " +
                  "Resize or rotate them in the Scene view – spawned animals copy them. They are hidden while playing.");
    }

    static bool TryGetBounds(GameObject go, out Bounds bounds)
    {
        bounds = default;
        bool found = false;
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
        {
            if (!found) { bounds = r.bounds; found = true; } else bounds.Encapsulate(r.bounds);
        }
        return found;
    }

    // Rigged models WITHOUT animation -> procedural rig scripts from Assets/Scripts (they bend the bones and swim).
    static readonly (string key, string controller)[] RigControllers =
    {
        ("luminous", "JellyfishController"), ("drift", "JellyfishController"), ("jelly", "JellyfishController"),
        ("manta",    "MantaController"),
        ("octopus",  "KrakenController"),    ("kraken", "KrakenController"),
        ("megalodon","SharkSwimController"), ("shark", "SharkSwimController"), ("whale", "SharkSwimController"),
        ("lantern",  "SharkSwimController"), ("angler", "SharkSwimController"), ("sentinel", "SharkSwimController"),
    };

    /// <summary>
    /// Animated model -> its best clip (a "swim" clip if there is one, else "idle", else the first).
    /// Rigged model without clips -> a matching procedural rig script, if that script exists in the project.
    /// Returns true if something was set.
    /// </summary>
    static bool SetUpAnimation(MarineLifeSpawner.Creature c, string path)
    {
        if (string.IsNullOrEmpty(path)) return false;

        // 1. Clips inside the model file
        AnimationClip best = null;
        int bestScore = -1;
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(path))
        {
            if (!(o is AnimationClip clip) || clip.name.StartsWith("__preview__")) continue;
            string n = clip.name.ToLowerInvariant();
            int score = n.Contains("swim_slow") || n.Contains("swim cycle") ? 4 : n.Contains("swim") ? 3 : n.Contains("idle") ? 2 : 1;
            if (n.Contains("attack") || n.Contains("bite") || n.Contains("break") || n.Contains("bust")) score = 0;
            if (score > bestScore) { best = clip; bestScore = score; }
        }
        if (best != null) { c.animationClip = best; return true; }

        // 2. Rigged but not animated -> procedural rig script
        var prefab = c.prefab;
        if (prefab == null || prefab.GetComponentInChildren<SkinnedMeshRenderer>(true) == null) return false;
        string fileName = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
        foreach (var (key, controller) in RigControllers)
        {
            if (!fileName.Contains(key)) continue;
            if (!ScriptExists(controller)) return false;
            c.rigController = controller;
            c.addSwimBehaviour = false;   // the rig script moves the animal itself
            return true;
        }
        return false;
    }

    static bool ScriptExists(string typeName)
    {
        foreach (var assembly in System.AppDomain.CurrentDomain.GetAssemblies())
            if (assembly.GetType(typeName) != null) return true;
        return false;
    }

    /// <summary>All folders under Assets whose name contains "animal" or "creature" (not inside DeepOcean / Samples).</summary>
    static string[] FindAnimalFolders()
    {
        var result = new List<string>();
        foreach (string dir in Directory.GetDirectories("Assets", "*", SearchOption.AllDirectories))
        {
            string path = dir.Replace('\\', '/');
            if (path.StartsWith("Assets/DeepOcean") || path.StartsWith("Assets/Samples")) continue;
            string name = Path.GetFileName(path).ToLowerInvariant();
            if (!name.Contains("animal") && !name.Contains("creature")) continue;
            // Skip sub-folders of a folder we already have (FindAssets searches sub-folders anyway).
            bool inside = false;
            foreach (string r in result) if (path.StartsWith(r + "/")) inside = true;
            if (!inside) result.Add(path);
        }
        if (result.Count == 0) result.Add("Assets");
        return result.ToArray();
    }

    /// <summary>Size/count/speed from the file name; depth from the folder name if it says so, else from the file name.</summary>
    static Info GetInfo(string fileName, string folderName, out bool knownDepth)
    {
        string n = fileName.ToLowerInvariant();
        Info info = new Info(1.5f, 3, 1.2f, 3, 1000);
        knownDepth = false;
        foreach (var (key, i) in KnownCreatures)
            if (n.Contains(key)) { info = i; knownDepth = true; break; }

        string folder = folderName.ToLowerInvariant();
        if (folder.Contains("floor") || folder.Contains("seabed") || folder.Contains("bottom")) info.seabed = true;
        if (TryGetDepthFromFolder(folder, out float min, out float max))
        {
            info.minD = min; info.maxD = max;
            knownDepth = true;
        }
        return info;
    }

    /// <summary>Depth from a folder name like "1_Sunlight_0-200m" or "4_Abyssal_Trench_Floor". False if the name doesn't say a zone.</summary>
    static bool TryGetDepthFromFolder(string f, out float min, out float max)
    {
        min = 3f; max = 1000f;
        Match m = Regex.Match(f, @"(\d+)\s*-\s*(\d+)\s*m");
        if (m.Success) { min = Mathf.Max(3f, float.Parse(m.Groups[1].Value)); max = float.Parse(m.Groups[2].Value); return true; }
        if (f.Contains("sunlight") || f.Contains("epipelagic")) { min = 3f; max = 200f; return true; }
        if (f.Contains("twilight") || f.Contains("mesopelagic")) { min = 200f; max = 1000f; return true; }
        if (f.Contains("midnight") || f.Contains("bathy")) { min = 1000f; max = 4000f; return true; }
        if (f.Contains("trench") || f.Contains("hadal")) { min = 4000f; max = 11000f; return true; }
        if (f.Contains("abyss")) { min = 4000f; max = 6000f; return true; }
        if (f.Contains("prehistoric")) { min = 4000f; max = 11000f; return true; }
        return false;   // e.g. "Animals": use the animal's own depth from its file name
    }

    /// <summary>
    /// Models should swim along their LONG axis. If a model is longer left-right (X) than front-back (Z),
    /// it is lying sideways: turn it 90°. (If it then swims backwards, change the offset to -90 in the Inspector.)
    /// </summary>
    static float GuessYawOffset(GameObject asset)
    {
        var temp = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        if (temp == null) temp = Object.Instantiate(asset);
        float yaw = 0f;
        Bounds b = default; bool found = false;
        foreach (Renderer r in temp.GetComponentsInChildren<Renderer>())
        {
            if (!found) { b = r.bounds; found = true; } else b.Encapsulate(r.bounds);
        }
        if (found && b.size.x > b.size.z * 1.3f) yaw = 90f;
        Object.DestroyImmediate(temp);
        return yaw;
    }
}
