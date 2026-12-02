using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>
/// Tools > OceanViz Fish > Add All Fish To Open Scene
///  1. Reads Assets/OceanVizFish/Species/entity_properties.json (OceanViz's settings for every species).
///  2. For every species: imports normal.png as a Normal Map, makes a material with the OceanViz fish shader,
///     and saves a prefab (Rigidbody + Box Collider + OceanVizFish + the model) in Assets/OceanVizFish/Prefabs.
///  3. Places schools of every species at random all over the ocean, each only at the depths where that species
///     really lives (one OceanVizSchool per school), under "OceanViz_Fish".
/// Running it again rebuilds everything and replaces the fish it added before.
///
/// YOUR OWN SPECIES: a folder in Assets/OceanVizFish/Species that is not in OceanViz's list (e.g. "Angler Fish") is
/// added too, using its settings from ExtraSpecies below. The model may be model.glb or any .glb / .fbx in the folder,
/// and the textures are found by name (BaseColor / Normal / Metal(lic/ness) / Roughness / Emission / Emissive).
///
/// YOUR SIZES ARE KEPT: before rebuilding, it looks at how big you made each species (resizing fish or a school in
/// the scene, or the prefab in Assets/OceanVizFish/Prefabs: its root or its "Model") and uses that size again.
/// Scene sizes are saved per species in Assets/OceanVizFish/FishSizes.json (delete a line there, or the file,
/// to go back to the original size).
/// </summary>
public static class OceanVizFishSetup
{
    const string RootFolder = "Assets/OceanVizFish";
    const string SpeciesFolder = RootFolder + "/Species";
    const string MaterialFolder = RootFolder + "/Materials";
    const string PrefabFolder = RootFolder + "/Prefabs";
    const string ShaderName = "Shader Graphs/FishAdvancedShaderGraph";
    const string SceneRootName = "OceanViz_Fish";
    const string FishLayerName = "Fish";
    static readonly string[] Skip = { "Seabird Gannet", "Seabird Shearwater" };   // birds, not sea life

    // ---------------------------------------------------------------- OceanViz settings (names as in the json file)
    [Serializable] class V3 { public float x, y, z; }
    [Serializable]
    class Preset
    {
        public string name;
        public float animation_speed, move_speed, sine_wavelength;
        public float secondary_1_animation_amplitude, invert_secondary_1_animation, invert_secondary_2_animation;
        public float positive_y_clip, negative_y_clip;
        public V3 sine_deformation_amplitude, secondary_2_animation_amplitude, side_to_side_amplitude, yaw_amplitude, rolling_spine_amplitude;
        public bool bone_animated, seabed_bound;
        public string[] tags, habitats;
        public bool Has(string tag) => tags != null && Array.IndexOf(tags, tag) >= 0;
        public bool Lives(string habitat) => habitats != null && Array.IndexOf(habitats, habitat) >= 0;
    }
    [Serializable] class PresetList { public Preset[] items; }

    class Species { public Preset preset; public GameObject prefab; public Vector3 size; }

    // ---------------------------------------------------------------- menu
    [MenuItem("Tools/OceanViz Fish/Add All Fish To Open Scene")]
    internal static void AddAll()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (!EditorUtility.DisplayDialog("OceanViz Fish",
                $"Build the fish prefabs and add every OceanViz species to '{scene.name}'?\n\nFish added before by this tool are replaced.",
                "Add fish", "Cancel")) return;
        try
        {
            Dictionary<string, float> sizes = LoadSizes();
            RememberSceneSizes(sizes);   // before anything is replaced
            SaveSizes(sizes);
            List<Species> species = PrepareAll();
            int count = PlaceAll(species, sizes);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorUtility.DisplayDialog("OceanViz Fish",
                $"Added {count} animals of {species.Count} species under '{SceneRootName}'.\n\nPress Ctrl+S to save the scene.", "OK");
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            EditorUtility.DisplayDialog("OceanViz Fish", "Something went wrong:\n\n" + e.Message + "\n\nThe Console has the details.", "OK");
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    [MenuItem("Tools/OceanViz Fish/Remove Fish From Open Scene")]
    static void RemoveAll()
    {
        GameObject root = GameObject.Find(SceneRootName);
        if (root == null) { EditorUtility.DisplayDialog("OceanViz Fish", "This scene has no OceanViz fish.", "OK"); return; }
        var scene = root.scene;
        Dictionary<string, float> sizes = LoadSizes();
        RememberSceneSizes(sizes);   // so adding them again later brings back your sizes
        SaveSizes(sizes);
        Undo.DestroyObjectImmediate(root);
        EditorSceneManager.MarkSceneDirty(scene);
    }

    // ---------------------------------------------------------------- 1 + 2: materials and prefabs
    static List<Species> PrepareAll()
    {
        string jsonPath = SpeciesFolder + "/entity_properties.json";
        if (!File.Exists(jsonPath))
            throw new Exception($"'{jsonPath}' was not found. Do Step 1 of the guide first.");
        Shader shader = Shader.Find(ShaderName);
        if (shader == null)
            throw new Exception($"The shader '{ShaderName}' was not found. Copy the three shader files (Step 1) and let Unity import them.");

        PresetList list = JsonUtility.FromJson<PresetList>("{\"items\":" + File.ReadAllText(jsonPath) + "}");
        CreateFolder(MaterialFolder);
        CreateFolder(PrefabFolder);
        int fishLayer = CreateLayer(FishLayerName);

        var result = new List<Species>();
        for (int i = 0; i < list.items.Length; i++)
        {
            Preset p = list.items[i];
            if (Array.IndexOf(Skip, p.name) >= 0) continue;
            string folder = SpeciesFolder + "/" + p.name;
            if (ModelPath(folder) == null) { Debug.LogWarning($"[OceanViz Fish] {p.name}: no model (.glb / .fbx), skipped."); continue; }
            EditorUtility.DisplayProgressBar("OceanViz Fish", "Preparing " + p.name, (float)i / list.items.Length);
            Species s = MakePrefab(p, folder, shader, fishLayer);
            if (s != null) result.Add(s);
        }

        // Your own species (not in OceanViz's list): only if its folder and model are there.
        foreach (Preset p in ExtraSpecies())
        {
            if (Array.Exists(list.items, x => x.name == p.name)) continue;
            string folder = SpeciesFolder + "/" + p.name;
            if (ModelPath(folder) == null) continue;
            EditorUtility.DisplayProgressBar("OceanViz Fish", "Preparing " + p.name, 1f);
            Species s = MakePrefab(p, folder, shader, fishLayer);
            if (s != null) result.Add(s);
        }
        AssetDatabase.SaveAssets();
        return result;
    }

    static Species MakePrefab(Preset p, string folder, Shader shader, int fishLayer)
    {
        string glbPath = ModelPath(folder);
        var model = glbPath != null ? AssetDatabase.LoadAssetAtPath<GameObject>(glbPath) : null;
        if (model == null) { Debug.LogWarning($"[OceanViz Fish] {p.name}: the model did not import as a 3D model, skipped."); return null; }

        // The first mesh in the file, the same one OceanViz uses.
        var smr = model.GetComponentInChildren<SkinnedMeshRenderer>(true);
        var mf = model.GetComponentInChildren<MeshFilter>(true);
        bool skinned = p.bone_animated && smr != null;
        Mesh mesh = skinned ? smr.sharedMesh : (mf != null ? mf.sharedMesh : (smr != null ? smr.sharedMesh : null));
        if (mesh == null) { Debug.LogWarning($"[OceanViz Fish] {p.name}: no mesh in {Path.GetFileName(glbPath)}, skipped."); return null; }

        Material mat = MakeMaterial(p, folder, shader, mesh);
        // Your own models with no texture files in their folder (textures inside the .glb, several materials):
        // keep the model's own materials instead of the OceanViz fish material.
        bool ownLook = ExtraLength.ContainsKey(p.name)
                       && TexturePath(folder, "base_color", "basecolor", "albedo", "diffuse") == null;
        // Your own models made of several parts (e.g. the hawksbill turtle: 13 meshes): use the whole model.
        bool wholeModel = skinned || (ExtraLength.ContainsKey(p.name) && model.GetComponentsInChildren<Renderer>(true).Length > 1);

        // Keep the size / direction you gave the prefab before (its root, and its "Model" child).
        var oldPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + "/" + p.name + ".prefab");
        Vector3 oldRootScale = oldPrefab != null ? oldPrefab.transform.localScale : Vector3.one;
        Transform oldModel = oldPrefab != null ? oldPrefab.transform.Find("Model") : null;
        Quaternion oldModelRotation = oldModel != null ? oldModel.localRotation : Quaternion.identity;
        Vector3 oldModelScale = oldModel != null ? oldModel.localScale : Vector3.one;

        var root = new GameObject(p.name);
        try
        {
            GameObject body;
            if (wholeModel)
            {
                // Rigged animals (cuttlefish, octopus, squid, turtle): the whole model with its bones.
                GameObject rig = Object.Instantiate(model);
                if (ExtraLength.ContainsKey(p.name))
                {
                    // Your own models: "Model" is an empty holder that sets the direction and size, and the animated
                    // model ("Rig") sits inside it, so the animation can never turn or move the fish itself.
                    body = new GameObject("Model");
                    body.transform.SetParent(root.transform, false);
                    rig.name = "Rig";
                    rig.transform.SetParent(body.transform, false);
                }
                else
                {
                    body = rig;
                    body.name = "Model";
                    body.transform.SetParent(root.transform, false);
                }
                foreach (var sk in body.GetComponentsInChildren<SkinnedMeshRenderer>(true)) sk.updateWhenOffscreen = true;
                // glTFast "Mecanim" import keeps the animation as clips: play the best one with The Meg's CreatureClipPlayer.
                if (rig.GetComponentInChildren<Animation>(true) == null)
                {
                    AnimationClip clip = BestClip(glbPath, p.name);
                    if (clip != null) rig.AddComponent<CreatureClipPlayer>().clip = clip;
                }
            }
            else
            {
                // Everyone else: just the mesh. The shader does the swimming.
                body = new GameObject("Model");
                body.transform.SetParent(root.transform, false);
                body.AddComponent<MeshFilter>().sharedMesh = mesh;
                body.AddComponent<MeshRenderer>().sharedMaterials = Enumerable.Repeat(mat, Mathf.Max(1, mesh.subMeshCount)).ToArray();
            }
            bool knownYaw = ExtraYaw.TryGetValue(p.name, out float headYaw);
            if (oldModel != null)
            {
                body.transform.localRotation = oldModelRotation;
                body.transform.localScale = oldModelScale;
                // An earlier version of this tool turned your own models +90 degrees, which made the angler fish swim
                // tail-first. If the prefab still has exactly that turn, use the correct one instead.
                if (knownYaw && Mathf.Abs(Mathf.DeltaAngle(oldModelRotation.eulerAngles.y, 90f)) < 1f
                    && Mathf.Abs(Mathf.DeltaAngle(headYaw, 90f)) > 1f)
                    body.transform.localRotation = Quaternion.Euler(0f, headYaw, 0f);
            }
            else if (ExtraLength.TryGetValue(p.name, out float targetLength))
            {
                // Your own model, first time: turn it so its HEAD points forward (+Z) and give it a real-world length.
                // (Turn or resize the prefab's "Model" afterwards if needed; the tool keeps your change.)
                Bounds raw = RendererBounds(body);
                float yaw = knownYaw ? headYaw : (raw.size.x > raw.size.z * 1.3f ? 90f : 0f);
                body.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                float longest = Mathf.Max(raw.size.x, raw.size.y, raw.size.z);
                if (longest > 0.0001f) body.transform.localScale *= targetLength / longest;
            }
            // Models exported from Maya/Blender can carry their scene camera (e.g. the Angler Fish's "persp1") or lights.
            // A camera inside a fish takes over the screen when the fish spawns, so remove them.
            foreach (var c in body.GetComponentsInChildren<Camera>(true)) Object.DestroyImmediate(c.gameObject);
            foreach (var l in body.GetComponentsInChildren<Light>(true)) Object.DestroyImmediate(l.gameObject);
            foreach (var a in body.GetComponentsInChildren<AudioListener>(true)) Object.DestroyImmediate(a);

            foreach (Renderer r in body.GetComponentsInChildren<Renderer>(true))
            {
                if (!ownLook) r.sharedMaterials = Enumerable.Repeat(mat, Mathf.Max(1, r.sharedMaterials.Length)).ToArray();
                r.shadowCastingMode = ShadowCastingMode.Off;   // like OceanViz; cheaper
            }

            // Centre the model on the prefab's pivot, so the fish turns around the middle of its body.
            Bounds b = RendererBounds(body);
            if (b.size.sqrMagnitude < 0.000001f) b = mesh.bounds;
            body.transform.localPosition -= b.center;
            Vector3 size = b.size;

            var box = root.AddComponent<BoxCollider>();
            box.size = size * 0.9f;                           // a little inside the fin tips
            var fish = root.AddComponent<OceanVizFish>();     // this also adds the Rigidbody
            var rb = root.GetComponent<Rigidbody>();
            rb.mass = Mathf.Max(0.05f, size.x * size.y * size.z * 500f);   // about half the box is animal, 1000 kg per m3
            rb.useGravity = false;
            rb.linearDamping = 0.5f;
            rb.angularDamping = 5f;
            rb.constraints = RigidbodyConstraints.FreezeRotation;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            float length = Mathf.Max(size.x, size.y, size.z);
            fish.speed = Mathf.Clamp(p.move_speed, 0.25f, 4f);
            fish.animationSpeed = p.animation_speed;
            fish.turnRate = Mathf.Clamp(120f / (1f + length), 10f, 90f);
            fish.onSeabed = p.seabed_bound;
            fish.minDepth = Mathf.Max(1.5f, length * 0.6f);

            root.transform.localScale = oldRootScale;
            if (fishLayer > 0) SetLayer(root, fishLayer);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabFolder + "/" + p.name + ".prefab");
            return new Species { preset = p, prefab = prefab, size = size };
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    static Material MakeMaterial(Preset p, string folder, Shader shader, Mesh mesh)
    {
        string path = MaterialFolder + "/" + p.name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
        mat.shader = shader;

        SetTexture(mat, "_BaseColor", TexturePath(folder, "base_color", "basecolor", "albedo", "diffuse"), false);
        SetTexture(mat, "_Normal", TexturePath(folder, "normal"), true);
        SetTexture(mat, "_Metallic", TexturePath(folder, "metallic", "metalness"), false);
        SetTexture(mat, "_Roughness", TexturePath(folder, "roughness"), false);
        SetTexture(mat, "_Emission", TexturePath(folder, "emission", "emissive"), false);

        // The swim animation: the same numbers OceanViz uses for this species.
        mat.SetFloat("_AnimationSpeed", p.animation_speed);
        mat.SetFloat("_SineWavelength", p.sine_wavelength);
        mat.SetVector("_SineDeformationAmplitude", V(p.sine_deformation_amplitude));
        mat.SetFloat("_Secondary1AnimationAmplitude", p.secondary_1_animation_amplitude);
        mat.SetFloat("_InvertSecondary1Animation", p.invert_secondary_1_animation);
        mat.SetVector("_Secondary2AnimationAmplitude", V(p.secondary_2_animation_amplitude));
        mat.SetFloat("_InvertSecondary2Animation", p.invert_secondary_2_animation);
        mat.SetVector("_SideToSideAmplitude", V(p.side_to_side_amplitude));
        mat.SetVector("_YawAmplitude", V(p.yaw_amplitude));
        mat.SetVector("_RollingSpineAmplitude", V(p.rolling_spine_amplitude));
        mat.SetFloat("_PositiveYClip", p.positive_y_clip);
        mat.SetFloat("_NegativeYClip", p.negative_y_clip);
        mat.SetFloat("_MeshZMin", mesh.bounds.min.z);   // head and tail of the mesh
        mat.SetFloat("_MeshZMax", mesh.bounds.max.z);
        mat.SetVector("_CurrentVector", Vector4.zero);
        // OceanViz can split the screen into several views; The Meg has one, so the fish show everywhere on screen.
        mat.SetVector("_ScreenDisplayStart", new Vector4(-1f, 0f, 0f, 0f));
        mat.SetVector("_ScreenDisplayEnd", new Vector4(2f, 0f, 0f, 0f));
        mat.SetVector("_ViewScaleMultipliers", Vector4.one);
        mat.SetFloat("_ViewScaleBlendWidth", 0.035f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static void SetTexture(Material mat, string property, string path, bool normalMap)
    {
        if (path == null || !File.Exists(path)) return;
        if (normalMap && AssetImporter.GetAtPath(path) is TextureImporter importer && importer.textureType != TextureImporterType.NormalMap)
        {
            importer.textureType = TextureImporterType.NormalMap;
            importer.SaveAndReimport();
        }
        mat.SetTexture(property, AssetDatabase.LoadAssetAtPath<Texture2D>(path));
    }

    static Vector4 V(V3 v) => v == null ? Vector4.zero : new Vector4(v.x, v.y, v.z, 0f);

    // ---------------------------------------------------------------- 3: put them in the ocean
    // How many fish: set in Tools > OceanViz Fish > Fish Amount (saved in Assets/OceanVizFish/FishAmount.json).
    // 1 = the numbers in the list below. 4 = four times as many schools / lone animals, spread over the ocean.
    internal const string AmountFile = RootFolder + "/FishAmount.json";
    [Serializable] internal class AmountSettings { public float amount = 1f; }

    internal static float LoadAmount()
    {
        if (!File.Exists(AmountFile)) return 1f;
        var a = JsonUtility.FromJson<AmountSettings>(File.ReadAllText(AmountFile));
        return a != null && a.amount > 0f ? a.amount : 1f;
    }

    internal static void SaveAmount(float amount)
    {
        File.WriteAllText(AmountFile, JsonUtility.ToJson(new AmountSettings { amount = amount }, true));
        AssetDatabase.ImportAsset(AmountFile);
    }

    // Species that always come in exactly the number listed (the Fish Amount does not change them).
    internal static readonly string[] FixedCount = { "Megalodon" };

    /// <summary>Groups and group size for a species at this Fish Amount.</summary>
    internal static void Population(string species, int groups, int size, float amount, out int outGroups, out int outSize)
    {
        outGroups = groups; outSize = size;
        if (Array.IndexOf(FixedCount, species) >= 0) return;
        if (amount >= 1f)
            outGroups = Mathf.Max(1, Mathf.RoundToInt(groups * amount));   // more schools, spread over the bigger ocean
        else if (size > 1)
            outSize = Mathf.Max(2, Mathf.RoundToInt(size * amount));       // fewer: smaller schools...
        else
            outGroups = Mathf.Max(1, Mathf.RoundToInt(groups * amount));   // ...and fewer lone animals
    }

    /// <summary>About how many animals the tool will place at this Fish Amount.</summary>
    internal static int EstimateCount(float amount)
    {
        int total = 0;
        foreach (var kv in Lives)
        {
            if (ModelPath(SpeciesFolder + "/" + kv.Key) == null) continue;   // no model yet (the deep-sea slots)
            Population(kv.Key, kv.Value.groups, kv.Value.size, amount, out int g, out int n);
            total += g * n;
        }
        return total;
    }
    const int LayoutSeed = 2026;        // change this number for a different random layout

    // Where each species lives in the real ocean (approximate typical depths, metres), whether it keeps close to the
    // seabed, and how many groups of how many animals to add. A group of 1 is a lone animal.
    struct Life
    {
        public float minDepth, maxDepth;
        public bool bottom;
        public int groups, size;
        public Life(float minDepth, float maxDepth, bool bottom, int groups, int size)
        {
            this.minDepth = minDepth; this.maxDepth = maxDepth; this.bottom = bottom; this.groups = groups; this.size = size;
        }
    }

    static readonly Dictionary<string, Life> Lives = new Dictionary<string, Life>
    {
        //                                         min m   max m  bottom  groups  size
        { "European Anchovy",          new Life(    0,    150, false,      3,    30) },
        { "European Pilchard",         new Life(    0,    100, false,      3,    30) },
        { "Damselfish",                new Life(    0,     50, true,       3,    20) },
        { "Mediterranean Parrotfish",  new Life(    0,     50, true,       3,    12) },
        { "Red Mullet",                new Life(   10,    300, true,       3,    15) },
        { "Sea Bass",                  new Life(    0,    100, false,      2,    15) },
        { "Common Dentex",             new Life(   15,    200, true,       2,    12) },
        { "Cod",                       new Life(   20,    600, true,       2,    15) },
        { "European Hake",             new Life(   70,   1000, false,      2,    15) },
        { "Atlantic Bonito",           new Life(    0,    200, false,      2,    20) },
        { "Little Tunny",              new Life(    0,    150, false,      2,    20) },
        { "Mahi Mahi",                 new Life(    0,     85, false,      2,     8) },
        { "Grouper",                   new Life(   10,    300, true,       3,     3) },
        { "European Squid",            new Life(    0,    500, false,      2,     8) },
        { "Common Cuttlefish",         new Life(    0,    200, true,       4,     1) },
        { "Common Octopus",            new Life(    0,    200, true,       3,     1) },
        { "Green Crab",                new Life(    0,     60, true,       6,     1) },
        { "Dungon",                    new Life(    0,     40, true,       2,     1) },
        { "Common Bottlenose Dolphin", new Life(    0,    200, false,      2,     5) },
        { "Common Dolphin",            new Life(    0,    200, false,      2,     8) },
        { "Striped Dolphin",           new Life(    0,    300, false,      2,     8) },
        { "Monk Seal",                 new Life(    0,    250, false,      2,     1) },
        { "Loggerhead Sea Turtle",     new Life(    0,    200, false,      3,     1) },
        { "Manta Ray",                 new Life(    0,    400, false,      3,     1) },
        { "Atlantic Blue Marlin",      new Life(    0,    200, false,      3,     1) },
        { "Atlantic Sailfish",         new Life(    0,    200, false,      3,     1) },
        { "Swordfish",                 new Life(    0,    800, false,      3,     1) },
        { "Ocean Sunfish",             new Life(    0,    600, false,      3,     1) },
        { "Blue Shark",                new Life(    0,    400, false,      3,     1) },
        { "Shortfin Mako",             new Life(    0,    500, false,      2,     1) },
        { "Thresher Shark",            new Life(    0,    500, false,      2,     1) },
        { "Great White Shark",         new Life(    0,    500, false,      2,     1) },
        { "Whale Shark",               new Life(    0,    300, false,      2,     1) },
        { "Fin Whale",                 new Life(    0,    400, false,      1,     1) },
        { "Myctophids",                new Life(  200,   1500, false,      3,    30) },   // lanternfish: the twilight zone
        { "Megalodon",                 new Life( 1000,  11000, false,      2,     1) },
        { "Angler Fish",               new Life( 1000,   4500, false,     12,     1) },
        // Your models moved in from Assets/Animals
        { "Orca",                      new Life(    0,    300, false,      2,     4) },   // pods hunting near the surface
        { "Hawksbill Sea Turtle",      new Life(    0,     50, false,      3,     1) },   // coral reefs
        { "Jellyfish",                 new Life(    0,   1000, false,      3,     6) },   // drifting groups
        { "Giant Manta",               new Life(    0,    400, false,      2,     1) },   // oceanic manta (Mobula birostris)
        { "Pacific Viperfish",         new Life(  200,   4400, false,      4,     1) },   // Chauliodus macouni: lone ambush hunter
        { "Mosasaurus",                new Life(  300,   3000, false,      2,     1) },   // prehistoric monsters, like the megalodon
        { "Pliosaurus",                new Life(  300,   3000, false,      2,     1) },
        { "Kraken",                    new Life( 1500,   5000, false,      1,     1) },   // the legend of the deep   // your own species: lone hunters of the midnight zone   // The Meg: two of them, deep, below the thermocline

        // Deep-sea species ready for your own models: put a model (.glb / .fbx, textures optional) in
        // Assets/OceanVizFish/Species/<name>/ and run Add All Fish To Open Scene. Depths are their real ranges.
        { "Hatchetfish",               new Life(  200,   1500, false,      3,    20) },   // Argyropelecus: twilight zone, in loose schools
        { "Gulper Eel",                new Life(  500,   3000, false,      4,     1) },   // Eurypharynx: lone, mostly midnight zone
        { "Vampire Squid",             new Life(  600,   1200, false,      3,     1) },   // Vampyroteuthis: the oxygen-minimum layer
        { "Dumbo Octopus",             new Life( 1000,   7000, true,       4,     1) },   // Grimpoteuthis: hovers just above the abyssal floor
        { "Tripod Fish",               new Life( 1000,   6000, true,       5,     1) },   // Bathypterois: stands on its fins on the seabed
        { "Sea Cucumber",              new Life( 4000,  10000, true,       5,     1) },   // abyssal and hadal floor (e.g. Enypniastes, Scotoplanes)
        { "Hadal Snailfish",           new Life( 6000,   8200, true,       4,     6) },   // Pseudoliparis swirei: the deepest fish known (about 8,200 m)
        { "Amphipod",                  new Life( 6000,  10900, true,       4,    25) },   // Hirondellea gigas: swarms at the bottom of the trench
    };

    static Life LifeOf(Preset p)
    {
        if (Lives.TryGetValue(p.name, out Life life)) return life;
        bool school = p.Has("schooling");
        return new Life(0f, 200f, p.seabed_bound, 2, school ? 12 : 1);   // a species not in the list above
    }

    static int PlaceAll(List<Species> list, Dictionary<string, float> sizes)
    {
        float amount = LoadAmount();
        GameObject old = GameObject.Find(SceneRootName);
        // Keep your OceanVizEcosystem settings (observation radius, limits...) when the fish are rebuilt.
        var oldEco = old != null ? old.GetComponent<OceanVizEcosystem>() : null;
        string ecoSettings = oldEco != null ? EditorJsonUtility.ToJson(oldEco) : null;
        if (old != null) Undo.DestroyObjectImmediate(old);
        var root = new GameObject(SceneRootName);
        Undo.RegisterCreatedObjectUndo(root, "Add OceanViz Fish");
        var eco = root.AddComponent<OceanVizEcosystem>();   // keeps life around the submarine (pooling, depth, view)
        if (ecoSettings != null) EditorJsonUtility.FromJsonOverwrite(ecoSettings, eco);

        var rng = new System.Random(LayoutSeed);
        int placed = 0;
        for (int i = 0; i < list.Count; i++)
        {
            Species s = list[i];
            Preset p = s.preset;
            EditorUtility.DisplayProgressBar("OceanViz Fish", "Placing " + p.name, (float)i / list.Count);

            Life life = LifeOf(p);
            Population(p.name, life.groups, life.size, amount, out int groups, out int size);

            // Your size for this species (from the scene before, or FishSizes.json) times the prefab's own size.
            float baseScale = sizes.TryGetValue(p.name, out float saved) ? saved : 1f;
            float prefabScale = s.prefab.transform.localScale.x;
            Vector3 bodySize = s.size * prefabScale * baseScale;
            float half = Mathf.Max(bodySize.x, bodySize.y, bodySize.z) * 0.5f;
            float spacing = Mathf.Clamp(half * 2.5f, 0.3f, 6f);                                   // about a body length apart
            float spread = size > 1 ? Mathf.Clamp(spacing * Mathf.Sqrt(size) * 1.2f, 1.5f, 15f) : 0f;
            float top = Mathf.Min(OceanVizWorld.WorldY(life.minDepth), OceanVizWorld.SurfaceY - 2f - half);
            float bottom = Mathf.Min(top - 1f, OceanVizWorld.WorldY(life.maxDepth));
            bool crawler = p.seabed_bound;
            float speed = Mathf.Clamp(p.move_speed, 0.25f, 4f);

            for (int g = 0; g < groups; g++)
            {
                if (!FindSpot(life.bottom, crawler, top, bottom, half + spread + 1f, bodySize, rng, out Vector3 centre))
                {
                    Debug.LogWarning($"[OceanViz Fish] No room found for a group of {p.name}.");
                    continue;
                }

                var group = new GameObject(size > 1 ? $"{p.name} school {g + 1}" : $"{p.name} {g + 1}");
                group.transform.SetParent(root.transform, false);
                group.transform.position = centre;
                var school = group.AddComponent<OceanVizSchool>();
                school.minRealDepth = life.minDepth;
                school.maxRealDepth = life.maxDepth;
                school.nearBottom = life.bottom;
                school.heightAboveBottom = crawler ? Vector2.zero : new Vector2(0.5f + half, 3f + half * 2f);
                school.spacing = spacing;
                school.legLength = new Vector2(Mathf.Clamp(speed * 20f, 8f, 30f), Mathf.Clamp(speed * 60f, 25f, 100f));
                if (p.name == "Megalodon") group.AddComponent<MegalodonChase>();   // hunts the submarine's lights (Step 8)

                float yaw = R(rng, 0f, 360f);   // a school all faces the same way
                for (int n = 0; n < size; n++)
                {
                    Vector3 pos = centre;
                    if (n > 0 && !FindSpotNear(centre, spread, crawler, half, bodySize, rng, out pos)) continue;
                    var fish = (GameObject)PrefabUtility.InstantiatePrefab(s.prefab, group.transform);
                    fish.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw + R(rng, -15f, 15f), 0f));
                    float scale = prefabScale * baseScale * R(rng, 0.85f, 1.15f);
                    fish.transform.localScale = Vector3.one * scale;
                    var ovf = fish.GetComponent<OceanVizFish>();
                    if (ovf != null) ovf.placedScale = scale;
                    placed++;
                }
            }
        }
        return placed;
    }

    // A random place anywhere in the ocean at this species' depth: open water for swimmers, the seabed for bottom dwellers.
    static bool FindSpot(bool bottomDweller, bool crawler, float top, float bottom, float margin, Vector3 size, System.Random rng, out Vector3 p)
    {
        float half = Mathf.Max(size.x, size.y, size.z) * 0.5f;
        for (int attempt = 0; attempt < 3000; attempt++)
        {
            if (bottomDweller)
            {
                // the seabed is in the kelp garden (the Blue Hole is a shaft with its floor 420 m down)
                float S = AbyssalGarden.Layout.Scale;   // the Abyssal world's World Scale
                Vector3 o = AbyssalGarden.Layout.Origin;   // where the garden has been moved to
                float x = R(rng, -90f, 90f) * S + o.x, z = R(rng, -110f, 140f) * S + o.z;
                if (!OceanVizWorld.FloorBelow(x, z, top, bottom, out float floor)) continue;
                float height = crawler ? size.y * 0.5f + 0.3f : R(rng, 0.5f + half, 3f + half * 2f);
                p = new Vector3(x, Mathf.Min(floor + height, top), z);
                if (crawler || OceanVizWorld.IsOpenWater(p, Mathf.Min(margin, half + 1.5f))) return true;
            }
            else
            {
                // the whole scene: kelp garden, the passage east and the Blue Hole
                float S = AbyssalGarden.Layout.Scale;
                Vector3 o = AbyssalGarden.Layout.Origin;
                p = new Vector3(R(rng, -170f, 470f) * S + o.x, R(rng, bottom, top), R(rng, -170f, 190f) * S + o.z);
                if (OceanVizWorld.IsOpenWater(p, margin)) return true;
            }
        }
        p = Vector3.zero;
        return false;
    }

    // A place for one more fish of a school, close to the school's centre.
    static bool FindSpotNear(Vector3 centre, float spread, bool crawler, float half, Vector3 size, System.Random rng, out Vector3 p)
    {
        for (int attempt = 0; attempt < 40; attempt++)
        {
            p = centre + new Vector3(R(rng, -spread, spread), R(rng, -spread, spread) * 0.4f, R(rng, -spread, spread));
            if (crawler)
            {
                if (!OceanVizWorld.FloorBelow(p.x, p.z, centre.y + 3f, centre.y - 10f, out float floor)) continue;
                p.y = floor + size.y * 0.5f + 0.3f;
                return true;
            }
            if (OceanVizWorld.IsOpenWater(p, half + 0.5f)) return true;
        }
        p = centre;
        return false;
    }

    // ---------------------------------------------------------------- remembering your sizes
    const string SizeFile = RootFolder + "/FishSizes.json";
    [Serializable] class SizeEntry { public string species; public float scale = 1f; }
    [Serializable] class SizeList { public List<SizeEntry> items = new List<SizeEntry>(); }

    static Dictionary<string, float> LoadSizes()
    {
        var sizes = new Dictionary<string, float>();
        if (!File.Exists(SizeFile)) return sizes;
        SizeList list = JsonUtility.FromJson<SizeList>(File.ReadAllText(SizeFile));
        if (list != null && list.items != null)
            foreach (SizeEntry e in list.items)
                if (!string.IsNullOrEmpty(e.species) && e.scale > 0f) sizes[e.species] = e.scale;
        return sizes;
    }

    static void SaveSizes(Dictionary<string, float> sizes)
    {
        var list = new SizeList();
        foreach (var kv in sizes.OrderBy(k => k.Key)) list.items.Add(new SizeEntry { species = kv.Key, scale = kv.Value });
        File.WriteAllText(SizeFile, JsonUtility.ToJson(list, true));
        AssetDatabase.ImportAsset(SizeFile);
    }

    /// <summary>
    /// Looks at the fish now in the scene: if you resized a species (its fish, or their school object),
    /// that species' size is updated in 'sizes'.
    /// </summary>
    static void RememberSceneSizes(Dictionary<string, float> sizes)
    {
        GameObject root = GameObject.Find(SceneRootName);
        if (root == null) return;

        var changes = new Dictionary<string, List<float>>();   // species -> how much each fish was resized
        var oldFish = new Dictionary<string, List<float>>();   // fish placed before this tool remembered sizes
        foreach (OceanVizFish fish in root.GetComponentsInChildren<OceanVizFish>(true))
        {
            GameObject source = PrefabUtility.GetCorrespondingObjectFromSource(fish.gameObject);
            string species = source != null ? source.name : fish.name;
            float prefabScale = source != null ? Mathf.Max(0.0001f, source.transform.localScale.x) : 1f;
            float now = fish.transform.lossyScale.x;
            if (fish.placedScale > 0f) Add(changes, species, now / fish.placedScale);
            else Add(oldFish, species, now / prefabScale);
        }

        foreach (var kv in changes)
        {
            float change = Median(kv.Value);
            if (Mathf.Abs(change - 1f) < 0.01f) continue;   // not resized
            float before = sizes.TryGetValue(kv.Key, out float b) ? b : 1f;
            sizes[kv.Key] = before * change;
            Debug.Log($"[OceanViz Fish] {kv.Key}: keeping your size (x{sizes[kv.Key]:0.##}).");
        }
        foreach (var kv in oldFish)
        {
            // The tool used to give each fish a random 0.85-1.15: only a clear difference means you resized it.
            float size = Median(kv.Value);
            if (changes.ContainsKey(kv.Key) || Mathf.Abs(size - 1f) < 0.12f) continue;
            sizes[kv.Key] = size;
            Debug.Log($"[OceanViz Fish] {kv.Key}: keeping your size (x{size:0.##}).");
        }
    }

    static void Add(Dictionary<string, List<float>> d, string key, float value)
    {
        if (!d.TryGetValue(key, out List<float> list)) d[key] = list = new List<float>();
        list.Add(value);
    }

    static float Median(List<float> values)
    {
        values.Sort();
        return values[values.Count / 2];
    }

    // ---------------------------------------------------------------- your own species (not in OceanViz's list)
    // Real-world length (m) given to the model the first time it is built.
    static readonly Dictionary<string, float> ExtraLength = new Dictionary<string, float>
    {
        { "Angler Fish", 0.8f },
        { "Orca", 6.5f },
        { "Hawksbill Sea Turtle", 0.9f },
        { "Jellyfish", 0.6f },
        { "Giant Manta", 5f },               // wingspan (its widest side)
        { "Pacific Viperfish", 0.25f },
        { "Mosasaurus", 15f },
        { "Pliosaurus", 10f },
        { "Kraken", 12f },
        { "Hatchetfish", 0.08f },
        { "Gulper Eel", 0.8f },
        { "Vampire Squid", 0.3f },
        { "Dumbo Octopus", 0.3f },
        { "Tripod Fish", 0.35f },
        { "Sea Cucumber", 0.25f },
        { "Hadal Snailfish", 0.25f },
        { "Amphipod", 0.05f },
    };

    // How much to turn the model (degrees around Y) so its HEAD points forward (+Z).
    // The angler fish model lies along X with its head and lure at +X (tail at -X): -90 turns +X to +Z.
    static readonly Dictionary<string, float> ExtraYaw = new Dictionary<string, float>
    {
        { "Angler Fish", -90f },
        // These models already have the head at +Z.
        { "Orca", 0f }, { "Hawksbill Sea Turtle", 0f }, { "Giant Manta", 0f }, { "Mosasaurus", 0f }, { "Pliosaurus", 0f },
        { "Jellyfish", 0f }, { "Kraken", 0f },
        // The viperfish lies along X with its head at +X (check it in the prefab; turn its Model 180 if it swims backwards).
        { "Pacific Viperfish", -90f },
    };

    // The clip to play when a model has several (names contain this text). Otherwise the one that moves the most.
    static readonly Dictionary<string, string> PreferredClip = new Dictionary<string, string>
    {
        { "Mosasaurus", "swimcasual" },
        { "Pliosaurus", "swim_slow" },
    };

    static IEnumerable<Preset> ExtraSpecies()
    {
        // Angler fish: a rigged, animated model (its own swim animation moves it, so no shader wave).
        yield return new Preset
        {
            name = "Angler Fish",
            move_speed = 0.6f, animation_speed = 1.5f, sine_wavelength = 1f,
            positive_y_clip = 1f, negative_y_clip = 1f,
            sine_deformation_amplitude = new V3(), secondary_2_animation_amplitude = new V3(), side_to_side_amplitude = new V3(),
            yaw_amplitude = new V3(), rolling_spine_amplitude = new V3(),
            bone_animated = true, seabed_bound = false,
            tags = new[] { "lone", "predator", "deep" }, habitats = new string[0],
        };

        // The deep-sea species in the list above (only added when you give them a model folder).
        // name, swim speed (m/s), animation speed, crawls on the seabed
        var deep = new (string name, float speed, float anim, bool crawler)[]
        {
            ("Hatchetfish", 0.5f, 4f, false), ("Gulper Eel", 0.3f, 1.2f, false), ("Vampire Squid", 0.35f, 1.5f, false),
            ("Dumbo Octopus", 0.25f, 1.2f, false), ("Tripod Fish", 0.15f, 1f, false), ("Sea Cucumber", 0.05f, 0.5f, true),
            ("Hadal Snailfish", 0.3f, 2f, false), ("Amphipod", 0.3f, 6f, false),
            // your models moved in from Assets/Animals
            ("Orca", 2.5f, 1f, false), ("Hawksbill Sea Turtle", 0.5f, 1f, false), ("Jellyfish", 0.25f, 1f, false),
            ("Giant Manta", 0.8f, 1f, false), ("Pacific Viperfish", 0.4f, 1.5f, false), ("Mosasaurus", 1.5f, 1f, false),
            ("Pliosaurus", 1.5f, 1f, false), ("Kraken", 0.5f, 1f, false),
        };
        foreach (var d in deep)
            yield return new Preset
            {
                name = d.name,
                move_speed = d.speed, animation_speed = d.anim, sine_wavelength = 1f,
                positive_y_clip = 1f, negative_y_clip = 1f,
                // a rigged model plays its own animation; a plain mesh just glides (no shader wave)
                sine_deformation_amplitude = new V3(), secondary_2_animation_amplitude = new V3(), side_to_side_amplitude = new V3(),
                yaw_amplitude = new V3(), rolling_spine_amplitude = new V3(),
                bone_animated = true, seabed_bound = d.crawler,
                tags = new[] { "deep" }, habitats = new string[0],
            };
    }

    /// <summary>The species' 3D model: model.glb, otherwise the first .glb / .gltf / .fbx in its folder. Null if none.</summary>
    static string ModelPath(string folder)
    {
        if (!Directory.Exists(folder)) return null;
        if (File.Exists(folder + "/model.glb")) return folder + "/model.glb";
        foreach (string ext in new[] { "*.glb", "*.gltf", "*.fbx" })
        {
            string[] files = Directory.GetFiles(folder, ext);
            if (files.Length > 0) return files[0].Replace('\\', '/');
        }
        return null;
    }

    /// <summary>A texture in the folder whose file name contains one of the keys (e.g. "basecolor"). Null if none.</summary>
    static string TexturePath(string folder, params string[] keys)
    {
        if (!Directory.Exists(folder)) return null;
        foreach (string file in Directory.GetFiles(folder))
        {
            string ext = Path.GetExtension(file).ToLowerInvariant();
            if (ext != ".png" && ext != ".jpg" && ext != ".jpeg" && ext != ".tga") continue;
            string n = Path.GetFileNameWithoutExtension(file).ToLowerInvariant().Replace("-", "_");
            foreach (string k in keys)
                if (n == k || n.Contains(k)) return file.Replace('\\', '/');
        }
        return null;
    }

    // ---------------------------------------------------------------- helpers
    static float R(System.Random rng, float a, float b) => a + (float)rng.NextDouble() * (b - a);

    static Bounds RendererBounds(GameObject go)
    {
        Renderer[] rs = go.GetComponentsInChildren<Renderer>(true);
        if (rs.Length == 0) return new Bounds(Vector3.zero, Vector3.zero);
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        return b;
    }

    /// <summary>
    /// The clip that actually MOVES the most (not simply the longest one): some models carry a long "pose" clip
    /// with no movement at all (the loggerhead turtle's 11.5 s clip has 2 keys and still flippers).
    /// </summary>
    static AnimationClip BestClip(string path, string species = null)
    {
        if (species != null && PreferredClip.TryGetValue(species, out string want))
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(path))
                if (o is AnimationClip pc && !pc.legacy && pc.name.ToLowerInvariant().Contains(want)) return pc;
        AnimationClip best = null;
        float bestMotion = -1f;
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(path))
        {
            if (!(o is AnimationClip c) || c.legacy || c.name.StartsWith("__preview__") || c.length < 0.1f) continue;
            float motion = Motion(c);
            if (motion > bestMotion + 0.001f || (Mathf.Abs(motion - bestMotion) <= 0.001f && best != null && c.length > best.length))
            {
                best = c;
                bestMotion = motion;
            }
        }
        return best;
    }

    /// <summary>How much a clip moves: the total range of all its rotation curves (0 = a still pose).</summary>
    static float Motion(AnimationClip clip)
    {
        float total = 0f;
        foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(clip))
        {
            if (!b.propertyName.Contains("Rotation")) continue;   // bone swings; positions and scales hardly change
            AnimationCurve curve = AnimationUtility.GetEditorCurve(clip, b);
            if (curve == null || curve.length < 2) continue;
            float lo = float.MaxValue, hi = float.MinValue;
            // sample the curve (keys alone can miss the peaks between them)
            for (int i = 0; i <= 32; i++)
            {
                float v = curve.Evaluate(clip.length * i / 32f);
                lo = Mathf.Min(lo, v); hi = Mathf.Max(hi, v);
            }
            total += hi - lo;
        }
        return total;
    }

    [MenuItem("Tools/OceanViz Fish/Refresh Animations (keep fish where they are)")]
    static void RefreshAnimations()
    {
        int fixedCount = 0;
        var report = new List<string>();
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { PrefabFolder }))
        {
            string prefabPath = AssetDatabase.GUIDToAssetPath(guid);
            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                var player = root.GetComponentInChildren<CreatureClipPlayer>(true);
                if (player == null) continue;
                string glb = ModelPath(SpeciesFolder + "/" + root.name);
                if (glb == null) continue;
                AnimationClip clip = BestClip(glb, root.name);
                if (clip == null || clip == player.clip) continue;
                report.Add($"{root.name}: '{(player.clip != null ? player.clip.name : "none")}' -> '{clip.name}'");
                player.clip = clip;
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                fixedCount++;
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        AssetDatabase.SaveAssets();
        string msg = fixedCount == 0 ? "Every animal already plays its best animation."
                                     : $"{fixedCount} animal(s) now play a better animation:\n\n" + string.Join("\n", report);
        Debug.Log("[OceanViz Fish] " + msg.Replace("\n\n", " ").Replace("\n", "; "));
        EditorUtility.DisplayDialog("OceanViz Fish", msg + "\n\nThe fish in the scene update by themselves (they are copies of the prefabs).", "OK");
    }

    static void SetLayer(GameObject go, int layer)
    {
        go.layer = layer;
        foreach (Transform child in go.transform) SetLayer(child.gameObject, layer);
    }

    // Adds a "Fish" layer in the first free slot (Project Settings > Tags and Layers), so fish can ignore each other.
    static int CreateLayer(string name)
    {
        int layer = LayerMask.NameToLayer(name);
        if (layer >= 0) return layer;
        var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        SerializedProperty layers = tagManager.FindProperty("layers");
        for (int i = 8; i < layers.arraySize; i++)
        {
            SerializedProperty slot = layers.GetArrayElementAtIndex(i);
            if (!string.IsNullOrEmpty(slot.stringValue)) continue;
            slot.stringValue = name;
            tagManager.ApplyModifiedProperties();
            return i;
        }
        Debug.LogWarning("[OceanViz Fish] No free layer for 'Fish'. The fish use the Default layer.");
        return 0;
    }

    static void CreateFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        CreateFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}