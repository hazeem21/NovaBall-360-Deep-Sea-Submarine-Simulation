using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Style = SwimRig.Style;

/// <summary>
/// Tools > OceanViz Fish > Swim Rigs
///
/// Gives every OceanViz animal prefab (Assets/OceanVizFish/Prefabs) a SwimRig:
///  - Animals that were a single unrigged mesh get a skeleton: a spine from head to tail, plus fin / wing /
///    flipper / leg bones found from the shape of the model. The mesh is COPIED into
///    Species/&lt;name&gt;/Rigged/ and skinned to those bones; the original model, textures, materials, size and
///    direction are not changed.
///  - Animals that already have their own rig (octopus, squid, cuttlefish, turtle, angler fish) are skipped and
///    left exactly as they are.
///  - The old shader wiggle (FishAdvancedShaderGraph) is set to 0 on those species' materials, so the body is not
///    moved twice. "Remove Swim Rigs" puts the shader wiggle and the plain mesh back.
///
/// Run it again whenever you re-run the OceanViz Fish setup tool (that rebuilds the prefabs without rigs).
/// </summary>
public static class SwimRigBuilder
{
    const string PrefabFolder = "Assets/OceanVizFish/Prefabs";
    const string SpeciesFolder = "Assets/OceanVizFish/Species";
    const string BonesName = "SwimBones";

    // How each species really swims. Numbers: tail swing (fraction of body length, half), body-wave length (body
    // lengths), how much of the body bends (higher = only the tail), head swing (fraction of the tail's), slowest and
    // fastest strokes per second, fin swing (degrees), what the side fins do, body curve and lean in a turn, seconds to
    // settle into a turn (big animals are slower).
    struct Profile
    {
        public Style style; public float amp, wave, pow, head, minHz, maxHz, fin; public SwimRig.FinUse use;
        public float bend, bank, smooth;
    }
    static Profile P(Style s, float amp, float wave, float pow, float head, float minHz, float maxHz, float fin,
                     SwimRig.FinUse use, float bend, float bank, float smooth) =>
        new Profile { style = s, amp = amp, wave = wave, pow = pow, head = head, minHz = minHz, maxHz = maxHz, fin = fin,
                      use = use, bend = bend, bank = bank, smooth = smooth };

    const SwimRig.FinUse Steer = SwimRig.FinUse.Steer, Hover = SwimRig.FinUse.Hover, Row = SwimRig.FinUse.Row;

    static readonly Dictionary<string, Profile> Profiles = new Dictionary<string, Profile>
    {
        // Mackerel sharks: thunniform. Stiff body, crescent tail beats from a narrow stalk; head swings a little;
        // pectorals are fixed hydroplanes.
        { "Megalodon",            P(Style.Thunniform, 0.09f, 1.3f, 3.2f, 0.04f, 0.25f, 1.2f, 6f, Steer, 0.05f, 8f, 0.6f) },
        { "Great White Shark",    P(Style.Thunniform, 0.09f, 1.3f, 3.2f, 0.04f, 0.30f, 1.5f, 6f, Steer, 0.05f, 8f, 0.5f) },
        { "Shortfin Mako",        P(Style.Thunniform, 0.08f, 1.4f, 3.5f, 0.03f, 0.50f, 3.0f, 5f, Steer, 0.04f, 10f, 0.35f) },
        // Tunas: the stiffest thunniform swimmers, fast small beats; pectorals tucked / used as planes.
        { "Atlantic Bonito",      P(Style.Thunniform, 0.07f, 1.4f, 4.0f, 0.02f, 1.5f, 8f, 4f, Steer, 0.04f, 8f, 0.3f) },
        { "Little Tunny",         P(Style.Thunniform, 0.07f, 1.4f, 4.0f, 0.02f, 1.5f, 8f, 4f, Steer, 0.04f, 8f, 0.3f) },
        // Billfish: thunniform; the bill and front body stay steady, pectorals held / folded.
        { "Atlantic Blue Marlin", P(Style.Thunniform, 0.07f, 1.4f, 4.0f, 0.02f, 0.6f, 3f, 4f, Steer, 0.03f, 6f, 0.45f) },
        { "Atlantic Sailfish",    P(Style.Thunniform, 0.07f, 1.4f, 4.0f, 0.02f, 0.7f, 4f, 4f, Steer, 0.03f, 6f, 0.4f) },
        { "Swordfish",            P(Style.Thunniform, 0.07f, 1.4f, 4.0f, 0.02f, 0.6f, 3f, 4f, Steer, 0.03f, 6f, 0.45f) },
        // Requiem / thresher / whale sharks: carangiform with a more flexible body and a visible head swing.
        { "Blue Shark",           P(Style.Carangiform, 0.11f, 0.95f, 1.8f, 0.07f, 0.3f, 2f, 7f, Steer, 0.10f, 6f, 0.45f) },
        { "Thresher Shark",       P(Style.Carangiform, 0.12f, 1.0f, 2.2f, 0.05f, 0.3f, 2f, 7f, Steer, 0.08f, 6f, 0.45f) },
        { "Whale Shark",          P(Style.Carangiform, 0.12f, 1.0f, 2.0f, 0.03f, 0.15f, 0.6f, 5f, Steer, 0.06f, 4f, 0.8f) },
        // Bony fish, carangiform: back third of the body; pectorals paddle when slow.
        { "Mahi Mahi",            P(Style.Carangiform, 0.10f, 1.0f, 2.4f, 0.03f, 1.0f, 6f, 15f, Hover, 0.10f, 10f, 0.3f) },
        // Subcarangiform: back half of the body bends.
        { "Common Dentex",        P(Style.Subcarangiform, 0.10f, 0.9f, 2.0f, 0.04f, 0.8f, 5f, 15f, Hover, 0.09f, 8f, 0.3f) },
        { "Sea Bass",             P(Style.Subcarangiform, 0.10f, 0.9f, 2.0f, 0.04f, 0.8f, 5f, 15f, Hover, 0.09f, 8f, 0.3f) },
        { "Grouper",              P(Style.Subcarangiform, 0.09f, 0.9f, 2.0f, 0.03f, 0.4f, 3f, 22f, Hover, 0.08f, 6f, 0.45f) },
        { "Red Mullet",           P(Style.Subcarangiform, 0.10f, 0.85f, 1.8f, 0.04f, 1.0f, 6f, 15f, Hover, 0.09f, 6f, 0.3f) },
        { "Cod",                  P(Style.Subcarangiform, 0.11f, 0.85f, 1.6f, 0.04f, 0.6f, 4f, 15f, Hover, 0.10f, 6f, 0.4f) },
        { "European Hake",        P(Style.Subcarangiform, 0.12f, 0.75f, 1.4f, 0.05f, 0.7f, 5f, 12f, Hover, 0.11f, 6f, 0.35f) },
        { "European Pilchard",    P(Style.Subcarangiform, 0.10f, 0.85f, 1.8f, 0.04f, 2.0f, 10f, 10f, Hover, 0.10f, 8f, 0.25f) },
        { "European Anchovy",     P(Style.Subcarangiform, 0.10f, 0.85f, 1.8f, 0.04f, 2.0f, 10f, 10f, Hover, 0.10f, 8f, 0.25f) },
        { "Myctophids",           P(Style.Subcarangiform, 0.10f, 0.85f, 1.7f, 0.04f, 1.5f, 8f, 10f, Hover, 0.10f, 8f, 0.25f) },
        // Labriform: the pectoral fins are the engine, body held stiff, tail only for bursts.
        { "Mediterranean Parrotfish", P(Style.Labriform, 0.04f, 1.2f, 3.0f, 0.02f, 1.2f, 4f, 35f, Row, 0.05f, 5f, 0.3f) },
        { "Damselfish",           P(Style.Labriform, 0.04f, 1.2f, 3.0f, 0.02f, 2.0f, 6f, 35f, Row, 0.05f, 5f, 0.3f) },
        // Cetaceans: dorso-ventral (UP-DOWN) fluke strokes from the back third; flippers steer; no sideways wave.
        { "Common Bottlenose Dolphin", P(Style.Fluke, 0.10f, 1.1f, 3.0f, 0.02f, 0.6f, 3f, 8f, Steer, 0.03f, 12f, 0.4f) },
        { "Common Dolphin",       P(Style.Fluke, 0.10f, 1.1f, 3.0f, 0.02f, 0.6f, 3f, 8f, Steer, 0.03f, 12f, 0.4f) },
        { "Striped Dolphin",      P(Style.Fluke, 0.10f, 1.1f, 3.0f, 0.02f, 0.6f, 3f, 8f, Steer, 0.03f, 12f, 0.4f) },
        { "Fin Whale",            P(Style.Fluke, 0.09f, 1.2f, 3.0f, 0.02f, 0.15f, 0.5f, 4f, Steer, 0.02f, 6f, 0.9f) },
        // Dugong: also an up-down fluke swimmer (slow); flippers for steering.
        { "Dungon",               P(Style.Fluke, 0.10f, 1.1f, 2.6f, 0.03f, 0.3f, 1.0f, 10f, Steer, 0.04f, 6f, 0.7f) },
        // True seal: side-to-side sweeps of the back body and hind flippers; front flippers held against the body.
        { "Monk Seal",            P(Style.Pinniped, 0.14f, 1.0f, 3.5f, 0.03f, 0.4f, 2f, 5f, Steer, 0.10f, 10f, 0.4f) },
        // Manta: slow, bird-like flapping of the wings, the flap travelling out to the tips; body steady.
        { "Manta Ray",            P(Style.Batoid, 0.02f, 1.0f, 1.5f, 0.10f, 0.2f, 0.5f, 45f, Steer, 0.02f, 18f, 0.8f) },
        // Sunfish: lift-based flapping of the tall dorsal and anal fins together; stiff body.
        { "Ocean Sunfish",        P(Style.Mola, 0.015f, 1.5f, 2.0f, 0.10f, 0.4f, 0.8f, 35f, Steer, 0.02f, 4f, 0.7f) },
        // Green crab: walks sideways (it does not swim).
        { "Green Crab",           P(Style.Crab, 0.15f, 1.0f, 1.0f, 0f, 1.0f, 4f, 20f, Steer, 0f, 0f, 0.3f) },
    };

    // If an animal ends up waving its head instead of its tail, add its name here and rig again.
    static readonly HashSet<string> HeadAtMinusZ = new HashSet<string>();

    // Animals to keep exactly as they were before the swim rig (plain mesh + the OceanViz shader wiggle).
    static readonly HashSet<string> KeepOriginal = new HashSet<string> { "Ocean Sunfish" };

    // The OceanViz shader's own wiggle settings (set to 0 while rigged).
    static readonly string[] WiggleProps =
    {
        "_SideToSideAmplitude", "_YawAmplitude", "_RollingSpineAmplitude", "_SineDeformationAmplitude",
        "_Secondary1AnimationAmplitude", "_Secondary2AnimationAmplitude"
    };

    // ------------------------------------------------------------------------------------------------ menus

    [MenuItem("Tools/OceanViz Fish/Swim Rigs/Rig All Swimmers")]
    static void RigAll()
    {
        var log = new StringBuilder("[Swim Rigs] Rigged:\n");
        string[] paths = AllPrefabs();
        try
        {
            for (int i = 0; i < paths.Length; i++)
            {
                EditorUtility.DisplayProgressBar("Swim Rigs", Path.GetFileNameWithoutExtension(paths[i]), i / (float)paths.Length);
                RigPrefab(paths[i], log);
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
            AssetDatabase.SaveAssets();
        }
        Debug.Log(log.ToString());
    }

    [MenuItem("Tools/OceanViz Fish/Swim Rigs/Rig Selected Prefabs")]
    static void RigSelected()
    {
        var log = new StringBuilder("[Swim Rigs] Rigged:\n");
        foreach (Object o in Selection.objects)
        {
            string p = AssetDatabase.GetAssetPath(o);
            if (p.StartsWith(PrefabFolder) && p.EndsWith(".prefab")) RigPrefab(p, log);
        }
        AssetDatabase.SaveAssets();
        Debug.Log(log.ToString());
    }

    [MenuItem("Tools/OceanViz Fish/Swim Rigs/Remove Swim Rigs (back to shader wiggle)")]
    static void RemoveAll()
    {
        if (!EditorUtility.DisplayDialog("Remove Swim Rigs",
                "Put every OceanViz animal back to its plain mesh and the shader wiggle?", "Remove", "Cancel")) return;
        int count = 0;
        foreach (string path in AllPrefabs())
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var rig = root.GetComponent<SwimRig>();
                if (rig == null) continue;
                Transform model = root.transform.Find("Model");
                RestoreWiggle(rig, model != null ? model : root.transform);
                if (model != null) Unbuild(rig, model);
                Object.DestroyImmediate(rig);
                PrefabUtility.SaveAsPrefabAsset(root, path);
                count++;
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[Swim Rigs] Removed from {count} prefabs.");
    }

    static string[] AllPrefabs() =>
        AssetDatabase.FindAssets("t:Prefab", new[] { PrefabFolder }).Select(AssetDatabase.GUIDToAssetPath)
                     .Where(p => Path.GetDirectoryName(p).Replace('\\', '/') == PrefabFolder).OrderBy(p => p).ToArray();

    // ------------------------------------------------------------------------------------------------ one prefab

    static void RigPrefab(string path, StringBuilder log)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            if (root.GetComponent<OceanVizFish>() == null) return;
            Transform model = root.transform.Find("Model");
            if (model == null) { log.AppendLine($"  {name}: no 'Model' child, skipped."); return; }

            // Animals that came with their own rig (bones from the model, e.g. octopus, squid, cuttlefish, turtle,
            // angler fish) are left exactly as they are: no new bones, no SwimRig, materials untouched.
            bool ownRig = model.GetComponentInChildren<SkinnedMeshRenderer>(true) != null && model.Find(BonesName) == null;
            if (ownRig) { log.AppendLine($"  {name}: already has its own rig, left as it is."); return; }
            // Models made of several parts (e.g. the hawksbill turtle) have no single mesh to rig: left as they are.
            if (model.GetComponent<MeshFilter>() == null && model.GetComponent<SkinnedMeshRenderer>() == null)
            { log.AppendLine($"  {name}: made of several parts, left as it is."); return; }

            // Animals you chose to keep as they were before the rig: undo the rig if there is one, then leave them.
            if (KeepOriginal.Contains(name))
            {
                var old = root.GetComponent<SwimRig>();
                if (old == null) { log.AppendLine($"  {name}: kept as it was (no rig)."); return; }
                RestoreWiggle(old, model);
                Unbuild(old, model);
                Object.DestroyImmediate(old);
                PrefabUtility.SaveAsPrefabAsset(root, path);
                AssetDatabase.DeleteAsset(SpeciesFolder + "/" + name + "/Rigged");   // the skinned copy this tool made
                log.AppendLine($"  {name}: rig removed, back to its original mesh and shader wiggle.");
                return;
            }

            if (!Profiles.TryGetValue(name, out Profile profile))
            {
                profile = P(Style.Subcarangiform, 0.10f, 0.9f, 2f, 0.04f, 0.6f, 5f, 12f, Hover, 0.09f, 6f, 0.35f);
                log.AppendLine($"  {name}: not in the species list, using a general fish swim.");
            }
            Style style = profile.style;

            var rig = root.GetComponent<SwimRig>();
            if (rig == null) rig = root.AddComponent<SwimRig>();
            Unbuild(rig, model);            // start from the plain model (running the tool twice is fine)
            SetProfile(rig, profile);
            string result = Build(name, rig, model, style);
            if (result == null) return;
            SaveAndZeroWiggle(rig, model);
            log.AppendLine($"  {name}: {style}, {result}");
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        catch (System.Exception e) { Debug.LogError($"[Swim Rigs] {name}: {e}"); }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    static void SetProfile(SwimRig r, Profile p)
    {
        r.style = p.style;
        r.tailAmplitude = p.amp; r.wavelength = p.wave; r.envelopePower = p.pow; r.headAmplitude = p.head;
        r.strouhal = p.style == Style.Mola ? 0.15f : 0.3f;
        r.minBeatHz = p.minHz; r.maxBeatHz = p.maxHz;
        r.finAngle = p.fin; r.finBeatMultiplier = 1f; r.pectoralUse = p.use;
        r.finDelay = p.style == Style.Batoid ? 0.5f : 0.6f;
        r.turnBend = p.bend; r.bankAngle = p.bank; r.turnSmoothing = p.smooth;
    }

    // ------------------------------------------------------------------------------------------------ shader wiggle

    static List<Material> Materials(Transform model) =>
        model.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials)
             .Where(m => m != null).Distinct().ToList();

    static void SaveAndZeroWiggle(SwimRig rig, Transform model)
    {
        List<Material> mats = Materials(model);
        if (mats.Count == 0) return;
        if (rig.originalWiggle == null || rig.originalWiggle.Length != WiggleProps.Length)
            rig.originalWiggle = WiggleProps.Select(p => mats[0].HasProperty(p) ? mats[0].GetVector(p) : Vector4.zero).ToArray();
        foreach (Material m in mats)
        {
            foreach (string p in WiggleProps) if (m.HasProperty(p)) m.SetVector(p, Vector4.zero);
            EditorUtility.SetDirty(m);
        }
    }

    static void RestoreWiggle(SwimRig rig, Transform model)
    {
        if (rig.originalWiggle == null || rig.originalWiggle.Length != WiggleProps.Length) return;
        foreach (Material m in Materials(model))
        {
            for (int i = 0; i < WiggleProps.Length; i++)
                if (m.HasProperty(WiggleProps[i])) m.SetVector(WiggleProps[i], rig.originalWiggle[i]);
            EditorUtility.SetDirty(m);
        }
    }

    // ------------------------------------------------------------------------------------------------ un-rig

    // Back to a plain MeshFilter + MeshRenderer (only if this tool made the skinned mesh).
    static void Unbuild(SwimRig rig, Transform model)
    {
        Transform bones = model.Find(BonesName);
        var smr = model.GetComponent<SkinnedMeshRenderer>();
        if (smr != null && bones != null && rig.originalMesh != null)
        {
            Material[] mats = smr.sharedMaterials;
            ShadowCastingMode shadows = smr.shadowCastingMode;
            bool receive = smr.receiveShadows;
            Object.DestroyImmediate(smr);
            model.gameObject.AddComponent<MeshFilter>().sharedMesh = rig.originalMesh;
            var mr = model.gameObject.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats;
            mr.shadowCastingMode = shadows;
            mr.receiveShadows = receive;
        }
        if (bones != null) Object.DestroyImmediate(bones.gameObject);
        rig.spine = new Transform[0];
        rig.spineU = new float[0];
        rig.fins = new SwimRig.FinBone[0];
    }

    // ------------------------------------------------------------------------------------------------ build

    struct Influence { public int bone; public float w; }

    static string Build(string name, SwimRig rig, Transform model, Style style)
    {
        var mf = model.GetComponent<MeshFilter>();
        var mr = model.GetComponent<MeshRenderer>();
        if (mf == null || mr == null || mf.sharedMesh == null)
        {
            Debug.LogWarning($"[Swim Rigs] {name}: the Model has no plain mesh to rig, skipped.");
            return null;
        }
        Mesh src = mf.sharedMesh;
        Vector3[] verts = src.vertices;
        if (verts == null || verts.Length == 0)
        {
            Debug.LogError($"[Swim Rigs] {name}: can't read the mesh '{src.name}'. Tick Read/Write on its model import settings and run again.");
            return null;
        }

        // --- The body's own directions in the mesh: forward (to the head), up, right ---
        Vector3 f = MeshDir(model, Vector3.forward), up = MeshDir(model, Vector3.up);
        if (HeadAtMinusZ.Contains(name)) f = -f;
        up = Vector3.ProjectOnPlane(up, f).normalized;
        Vector3 right = Vector3.Cross(up, f).normalized;
        Quaternion q = Quaternion.LookRotation(f, up);

        int nv = verts.Length;
        float[] s = new float[nv], lat = new float[nv], ver = new float[nv], u = new float[nv];
        float sMin = float.MaxValue, sMax = float.MinValue;
        for (int i = 0; i < nv; i++)
        {
            s[i] = Vector3.Dot(verts[i], f); lat[i] = Vector3.Dot(verts[i], right); ver[i] = Vector3.Dot(verts[i], up);
            sMin = Mathf.Min(sMin, s[i]); sMax = Mathf.Max(sMax, s[i]);
        }
        float L = Mathf.Max(1e-4f, sMax - sMin);
        for (int i = 0; i < nv; i++) u[i] = (sMax - s[i]) / L;   // 0 at the head tip, 1 at the tail tip

        // --- The body's centre line and thickness, in 32 slices from head to tail ---
        const int B = 32;
        var binLat = new List<float>[B]; var binVer = new List<float>[B];
        for (int b = 0; b < B; b++) { binLat[b] = new List<float>(); binVer[b] = new List<float>(); }
        for (int i = 0; i < nv; i++) { int b = Bin(u[i], B); binLat[b].Add(lat[i]); binVer[b].Add(ver[i]); }
        float[] cLat = new float[B], cVer = new float[B], rLat = new float[B], rVer = new float[B];
        float allLat = Median(lat.ToList()), allVer = Median(ver.ToList());
        for (int b = 0; b < B; b++)
        {
            cLat[b] = binLat[b].Count > 0 ? Median(binLat[b]) : allLat;
            cVer[b] = binVer[b].Count > 0 ? Median(binVer[b]) : allVer;
            // The OUTLINE of the slice (its widest point). Not an average: low-poly models have most of their points
            // on the centre line (back and belly ridges), which made the body look far too thin before.
            rLat[b] = binLat[b].Count > 0 ? binLat[b].Max(x => Mathf.Abs(x - cLat[b])) : -1f;
            rVer[b] = binVer[b].Count > 0 ? binVer[b].Max(x => Mathf.Abs(x - cVer[b])) : -1f;
        }
        // The body outline without the fins: a fin is a bump on the smooth outline, so compare each slice with the
        // slices well in front of and behind it.
        float[] bodyLat = BodyOutline(rLat, L * 0.01f);

        Vector3 PointAt(float uu, float latOff, float verOff)
        {
            int b = Bin(uu, B);
            return f * (sMax - uu * L) + right * (cLat[b] + latOff) + up * (cVer[b] + verOff);
        }

        // --- Spine joints (head -> tail). The tail end gets more joints, so the tail bends smoothly. ---
        int nSpine; float uStart;
        switch (style)
        {
            case Style.Thunniform: nSpine = 6; uStart = 0.25f; break;
            case Style.Subcarangiform: nSpine = 8; uStart = 0.15f; break;
            case Style.Labriform: nSpine = 5; uStart = 0.3f; break;
            case Style.Fluke: nSpine = 7; uStart = 0.25f; break;
            case Style.Pinniped: nSpine = 7; uStart = 0.2f; break;
            case Style.Batoid: nSpine = 4; uStart = 0.2f; break;
            case Style.Mola: nSpine = 3; uStart = 0.3f; break;
            case Style.Crab: nSpine = 1; uStart = 0.5f; break;
            default: nSpine = 7; uStart = 0.2f; break;
        }
        float uEnd = 0.92f;
        float[] ju = new float[nSpine];
        for (int k = 0; k < nSpine; k++)
            ju[k] = nSpine == 1 ? uStart : uStart + (uEnd - uStart) * Mathf.Pow(k / (float)(nSpine - 1), 0.85f);

        // --- Make the bones (under Model/SwimBones, so they are in the mesh's own space) ---
        var holder = new GameObject(BonesName).transform;
        holder.SetParent(model, false);
        var spine = new Transform[nSpine];
        var spinePos = new Vector3[nSpine];
        for (int k = 0; k < nSpine; k++)
        {
            spinePos[k] = PointAt(ju[k], 0f, 0f);
            var t = new GameObject("Spine" + k).transform;
            t.SetParent(k == 0 ? holder : spine[k - 1], false);
            t.localPosition = k == 0 ? spinePos[0] : Quaternion.Inverse(q) * (spinePos[k] - spinePos[k - 1]);
            t.localRotation = k == 0 ? q : Quaternion.identity;
            spine[k] = t;
        }

        var bones = new List<Transform>(spine);
        var fins = new List<SwimRig.FinBone>();
        var finInfl = new List<Influence>[nv];   // extra (fin) influences per vertex, each with a weight 0..1

        Transform AddFin(string boneName, Transform parent, Vector3 parentPos, Vector3 pos, SwimRig.FinKind kind, float side, int index)
        {
            var t = new GameObject(boneName).transform;
            t.SetParent(parent, false);
            t.localPosition = Quaternion.Inverse(q) * (pos - parentPos);
            t.localRotation = Quaternion.identity;
            bones.Add(t);
            fins.Add(new SwimRig.FinBone { bone = t, kind = kind, side = side, index = index });
            return t;
        }
        int SpineBoneAt(float uu)
        {
            int k = 0;
            while (k + 1 < nSpine && ju[k + 1] <= uu) k++;
            return k;
        }
        void AddInfl(int i, int bone, float w)
        {
            if (w <= 0.001f) return;
            (finInfl[i] ??= new List<Influence>()).Add(new Influence { bone = bone, w = w });
        }
        int minFinVerts = Mathf.Max(6, nv / 300);

        // --- Fins, from the model's shape ---
        if (style == Style.Batoid)
        {
            // Wings: everything far out to the side. Three bones per wing, body -> tip.
            float W = 0f;
            for (int i = 0; i < nv; i++) W = Mathf.Max(W, Mathf.Abs(lat[i] - allLat));
            float[] wingX = { 0.25f, 0.5f, 0.75f };
            foreach (float side in new[] { 1f, -1f })
            {
                var idx = Enumerable.Range(0, nv).Where(i => (lat[i] - allLat) * side > 0.2f * W).ToList();
                if (idx.Count < minFinVerts) continue;
                float wu = idx.Average(i => u[i]);
                float wv = Median(idx.Select(i => ver[i]).ToList()) - cVer[Bin(wu, B)];
                int pb = SpineBoneAt(wu);
                Transform parent = spine[pb]; Vector3 parentPos = spinePos[pb];
                int first = bones.Count;
                for (int c = 0; c < 3; c++)
                {
                    Vector3 p = f * (sMax - wu * L) + right * (allLat + side * wingX[c] * W) + up * (cVer[Bin(wu, B)] + wv);
                    parent = AddFin((side > 0 ? "WingR" : "WingL") + c, parent, parentPos, p, SwimRig.FinKind.Wing, side, c);
                    parentPos = p;
                }
                for (int i = 0; i < nv; i++)
                {
                    float x = (lat[i] - allLat) * side / W;
                    float w = Smooth(0.12f, 0.28f, x);
                    if (w <= 0f) continue;
                    float y = Mathf.Clamp((x - wingX[0]) / (wingX[1] - wingX[0]), 0f, 2f);
                    int c0 = Mathf.Min(1, Mathf.FloorToInt(y)); float g = Mathf.Clamp01(y - c0);
                    g = g * g * (3f - 2f * g);
                    AddInfl(i, first + c0, w * (1f - g));
                    AddInfl(i, first + c0 + 1, w * g);
                }
            }
        }
        else if (style == Style.Mola)
        {
            // Tall dorsal (top) and anal (bottom) fins at the back.
            // The body's own height = the disc in front of the fins.
            var front = Enumerable.Range(0, nv).Where(i => u[i] > 0.3f && u[i] < 0.55f)
                                  .Select(i => Mathf.Abs(ver[i] - cVer[Bin(u[i], B)])).ToList();
            float rRef = front.Count > 0 ? front.Max() : L * 0.3f;
            foreach (float side in new[] { 1f, -1f })
            {
                var w = new float[nv];
                for (int i = 0; i < nv; i++)
                {
                    float d = (ver[i] - cVer[Bin(u[i], B)]) * side;
                    w[i] = Smooth(0.5f, 0.6f, u[i]) * Smooth(0.75f * rRef, 1.1f * rRef, d);
                }
                AddSimpleFin(w, side > 0 ? "DorsalFin" : "AnalFin", SwimRig.FinKind.Vertical, side, 0, b2 => 0f, b2 => side * 0.75f * rRef);
            }
        }
        else if (style == Style.Crab)
        {
            // A crab walks SIDEWAYS. In the Green Crab model the legs spread along the model's Z, which is the way the
            // prefab moves, so its legs are on the LEADING and TRAILING ends of the movement axis (not on the sides).
            // Shell = the top 30% of the model; legs = everything past the shell along the movement axis.
            float yMin = ver.Min(), yMax = ver.Max();
            var shellIdx = Enumerable.Range(0, nv).Where(i => ver[i] > yMax - 0.3f * (yMax - yMin)).ToList();
            float sc = Median(shellIdx.Select(i => s[i]).ToList());
            float shell = Mathf.Max(L * 0.05f, shellIdx.Max(i => Mathf.Abs(s[i] - sc)));
            float shellSide = Mathf.Max(L * 0.05f, shellIdx.Max(i => Mathf.Abs(lat[i] - allLat)));
            foreach (float lead in new[] { 1f, -1f })            // +1 = the legs on the side it walks towards
                foreach (float half in new[] { 1f, -1f })        // the two halves of the shell (front / back of the crab)
                {
                    var w = new float[nv];
                    for (int i = 0; i < nv; i++)
                    {
                        float outward = Smooth(0.9f * shell, 1.4f * shell, (s[i] - sc) * lead);
                        float inHalf = Smooth(-0.15f * shellSide, 0.15f * shellSide, (lat[i] - allLat) * half);
                        w[i] = outward * inHalf;
                    }
                    int pair = (lead > 0) == (half > 0) ? 0 : 1;   // diagonal leg groups step together
                    var legVer = Enumerable.Range(0, nv).Where(i => w[i] > 0.5f).Select(i => ver[i]).ToList();
                    Vector3 root = f * (sc + lead * shell) + right * (allLat + half * 0.5f * shellSide)
                                   + up * (legVer.Count > 0 ? Median(legVer) : allVer);
                    AddFinAt(w, (lead > 0 ? "Leg_Lead" : "Leg_Trail") + (half > 0 ? "R" : "L"), SwimRig.FinKind.Leg, lead, pair, root);
                }
        }
        else
        {
            // Pectoral fins / flippers: sticking out past the body outline, in the front half. Only if the model has
            // a real fin on BOTH sides (many small fish models have no separate fin shape: then no fin bones at all,
            // rather than bending the side of the body).
            var wSide = new Dictionary<float, float[]>();
            foreach (float side in new[] { 1f, -1f })
            {
                var w = new float[nv];
                for (int i = 0; i < nv; i++)
                {
                    int b = Bin(u[i], B);
                    float d = (lat[i] - cLat[b]) * side;
                    float region = Smooth(0.1f, 0.18f, u[i]) * (1f - Smooth(0.5f, 0.6f, u[i]));
                    w[i] = region * Smooth(1.25f * bodyLat[b], 1.6f * bodyLat[b], d);
                }
                wSide[side] = w;
            }
            if (wSide.Values.All(w => w.Count(x => x > 0.5f) >= minFinVerts))
                foreach (float side in new[] { 1f, -1f })
                    AddSimpleFin(wSide[side], side > 0 ? "PectoralR" : "PectoralL", SwimRig.FinKind.Pectoral, side, 0,
                                 b2 => side * bodyLat[b2], b2 => 0f);
        }

        // One fin bone at the root of the fin vertices weighted by w (if there are enough of them).
        void AddSimpleFin(float[] w, string boneName, SwimRig.FinKind kind, float side, int index,
                          System.Func<int, float> latOff, System.Func<int, float> verOff)
        {
            var idx = Enumerable.Range(0, nv).Where(i => w[i] > 0.5f).ToList();
            if (idx.Count < minFinVerts) return;
            float fu = idx.Average(i => u[i]);
            int b = Bin(fu, B);
            float vOff = kind == SwimRig.FinKind.Pectoral || kind == SwimRig.FinKind.Leg
                ? Median(idx.Select(i => ver[i]).ToList()) - cVer[b] : verOff(b);
            AddFinAt(w, boneName, kind, side, index, PointAt(fu, latOff(b), vOff));
        }

        // One fin bone with its root at 'root', moving the vertices weighted by w.
        void AddFinAt(float[] w, string boneName, SwimRig.FinKind kind, float side, int index, Vector3 root)
        {
            if (w.Count(x => x > 0.5f) < minFinVerts) return;
            int pb = SpineBoneAt((sMax - Vector3.Dot(root, f)) / L);
            int boneIndex = bones.Count;
            AddFin(boneName, spine[pb], spinePos[pb], root, kind, side, index);
            for (int i = 0; i < nv; i++) AddInfl(i, boneIndex, w[i]);
        }

        // --- Skin weights: spine blend (2 bones) + fin, best 4 ---
        var weights = new BoneWeight[nv];
        var infl = new List<Influence>(6);
        for (int i = 0; i < nv; i++)
        {
            infl.Clear();
            float finTotal = 0f;
            if (finInfl[i] != null) { foreach (var fx in finInfl[i]) finTotal += fx.w; }
            float finScale = finTotal > 1f ? 1f / finTotal : 1f;
            float spineShare = 1f - Mathf.Min(1f, finTotal);

            // Where along the spine (0.. nSpine-1, with blending centred on the middle of each bone).
            float x;
            if (u[i] <= ju[0]) x = 0f;
            else
            {
                int k = SpineBoneAt(u[i]);
                float uNext = k + 1 < nSpine ? ju[k + 1] : 1f;
                x = k + Mathf.Clamp01((u[i] - ju[k]) / Mathf.Max(1e-4f, uNext - ju[k]));
            }
            float xs = x - 0.5f;
            int b0 = Mathf.FloorToInt(xs); float t = xs - b0;
            t = t * t * (3f - 2f * t);
            if (b0 < 0) { b0 = 0; t = 0f; }
            if (b0 >= nSpine - 1) { b0 = nSpine - 1; t = 0f; }
            infl.Add(new Influence { bone = b0, w = spineShare * (1f - t) });
            if (t > 0f) infl.Add(new Influence { bone = b0 + 1, w = spineShare * t });
            if (finInfl[i] != null) foreach (var fi in finInfl[i]) infl.Add(new Influence { bone = fi.bone, w = fi.w * finScale });

            var best = infl.GroupBy(a => a.bone).Select(g => new Influence { bone = g.Key, w = g.Sum(a => a.w) })
                           .Where(a => a.w > 0f).OrderByDescending(a => a.w).Take(4).ToArray();
            float sum = best.Sum(a => a.w);
            if (sum <= 0f) { best = new[] { new Influence { bone = 0, w = 1f } }; sum = 1f; }
            var bw = new BoneWeight();
            for (int j = 0; j < best.Length; j++)
            {
                float wj = best[j].w / sum;
                switch (j)
                {
                    case 0: bw.boneIndex0 = best[j].bone; bw.weight0 = wj; break;
                    case 1: bw.boneIndex1 = best[j].bone; bw.weight1 = wj; break;
                    case 2: bw.boneIndex2 = best[j].bone; bw.weight2 = wj; break;
                    case 3: bw.boneIndex3 = best[j].bone; bw.weight3 = wj; break;
                }
            }
            weights[i] = bw;
        }

        // --- The skinned copy of the mesh (the original stays as it is) ---
        Transform[] boneArr = bones.ToArray();
        var bind = new Matrix4x4[boneArr.Length];
        for (int i = 0; i < boneArr.Length; i++) bind[i] = boneArr[i].worldToLocalMatrix * model.localToWorldMatrix;

        Mesh rigged = Object.Instantiate(src);
        rigged.name = src.name + " (swim rig)";
        rigged.boneWeights = weights;
        rigged.bindposes = bind;
        rigged = SaveMesh(name, rigged);

        // Bounds around the root bone, with room for the tail and fins to swing.
        Matrix4x4 toRoot = Matrix4x4.TRS(spinePos[0], q, Vector3.one).inverse;
        var bounds = new Bounds(toRoot.MultiplyPoint3x4(verts[0]), Vector3.zero);
        for (int i = 1; i < nv; i++) bounds.Encapsulate(toRoot.MultiplyPoint3x4(verts[i]));
        bounds.Expand(L * 0.3f);

        // --- Swap the plain renderer for a skinned one, same materials and settings ---
        Material[] mats = mr.sharedMaterials;
        ShadowCastingMode shadows = mr.shadowCastingMode;
        bool receive = mr.receiveShadows;
        rig.originalMesh = src;
        Object.DestroyImmediate(mr);
        Object.DestroyImmediate(mf);
        var smr = model.gameObject.AddComponent<SkinnedMeshRenderer>();
        smr.sharedMesh = rigged;
        smr.bones = boneArr;
        smr.rootBone = spine[0];
        smr.sharedMaterials = mats;
        smr.shadowCastingMode = shadows;
        smr.receiveShadows = receive;
        smr.updateWhenOffscreen = false;
        smr.skinnedMotionVectors = false;
        smr.localBounds = bounds;

        rig.spine = spine;
        rig.spineU = ju;
        rig.meshLength = L;
        rig.rootBindRotation = q;
        rig.fins = fins.ToArray();
        return $"{nSpine} spine bones, {fins.Count} fin bones ({string.Join(", ", fins.Select(x => x.bone.name))})";
    }

    static Mesh SaveMesh(string species, Mesh mesh)
    {
        string folder = SpeciesFolder + "/" + species;
        if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder(SpeciesFolder, species);
        string rigFolder = folder + "/Rigged";
        if (!AssetDatabase.IsValidFolder(rigFolder)) AssetDatabase.CreateFolder(folder, "Rigged");
        string path = rigFolder + "/" + species + " Swim Mesh.asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null)
        {
            // Overwrite in place, so everything pointing at it keeps working.
            EditorUtility.CopySerialized(mesh, existing);
            Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(existing);
            return existing;
        }
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    // ------------------------------------------------------------------------------------------------ helpers

    // A direction of the prefab root, in the Model's mesh space.
    static Vector3 MeshDir(Transform model, Vector3 rootDir)
    {
        Vector3 d = Quaternion.Inverse(model.localRotation) * rootDir;
        Vector3 sc = model.localScale;
        d = new Vector3(d.x / NonZero(sc.x), d.y / NonZero(sc.y), d.z / NonZero(sc.z));
        return d.normalized;
    }

    static float NonZero(float x) => Mathf.Abs(x) < 1e-6f ? 1e-6f : x;
    static int Bin(float u, int b) => Mathf.Clamp((int)(u * b), 0, b - 1);
    static float Smooth(float a, float b, float x) => a >= b ? (x >= b ? 1f : 0f) : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));

    static float Median(List<float> v) => Percentile(v, 0.5f);

    static float Percentile(List<float> v, float p)
    {
        if (v.Count == 0) return 0f;
        v.Sort();
        return v[Mathf.Clamp(Mathf.RoundToInt(p * (v.Count - 1)), 0, v.Count - 1)];
    }

    // Body outline without fin bumps: fill empty slices, widen by one slice, then never wider than the larger of
    // the slices 5 either side (a fin is a short bump; the body changes width smoothly).
    static float[] BodyOutline(float[] a, float floor)
    {
        int n = a.Length;
        var f = (float[])a.Clone();
        for (int i = 0; i < n; i++)
            if (f[i] < 0f) f[i] = Mathf.Max(i > 0 ? a[i - 1] : 0f, i + 1 < n ? a[i + 1] : 0f, 0f);
        var d = new float[n];
        for (int i = 0; i < n; i++)
            d[i] = Mathf.Max(f[Mathf.Max(0, i - 1)], f[i], f[Mathf.Min(n - 1, i + 1)]);
        var r = new float[n];
        for (int i = 0; i < n; i++)
            r[i] = Mathf.Max(floor, Mathf.Min(d[i], Mathf.Max(d[Mathf.Max(0, i - 5)], d[Mathf.Min(n - 1, i + 5)])));
        return r;
    }

    // The smallest valid value within +-range slices (body thickness without the fins), never below 'floor'.
    static float[] MinNear(float[] a, int range, float floor)
    {
        var r = new float[a.Length];
        for (int i = 0; i < a.Length; i++)
        {
            float m = float.MaxValue;
            for (int j = Mathf.Max(0, i - range); j <= Mathf.Min(a.Length - 1, i + range); j++)
                if (a[j] >= 0f) m = Mathf.Min(m, a[j]);
            r[i] = m == float.MaxValue ? floor : Mathf.Max(floor, m);
        }
        return r;
    }
}
