using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// EDITOR-ONLY:  Tools > Deep Ocean > Submarine Immersion > ...
/// Adds the immersion system to the submarine (the object with SubmarineController: "Orientation Cube"), one step at
/// a time so each can be tested on its own, or all at once. Every step can be undone with Ctrl+Z, and every
/// component can be switched off with its tick box. Nothing existing is removed or changed.
/// </summary>
public static class SubmarineImmersionSetup
{
    const string Menu = "Tools/Deep Ocean/Submarine Immersion/";
    const string AssetFolder = "Assets/DeepOcean/Immersion";

    [MenuItem(Menu + "Step 1 - Movement Feel + NOVA Feedback", priority = 1)]
    static void Step1() => Run("Movement Feel + NOVA", sub =>
    {
        Add<SubmarineMotionState>(sub);
        var inertia = Add<SubmarineInertia>(sub);
        var loco = sub.GetComponent("SubmarineLocomotion");
        if (loco != null)
        {
            // Use the same hull size as the locomotion's own collision check.
            var so = new SerializedObject(loco);
            var r = so.FindProperty("hullRadius");
            if (r != null) { Undo.RecordObject(inertia, "Inertia radius"); inertia.hullRadius = r.floatValue; }
        }
        Add<NovaMotionFeed>(sub);
        Add<CockpitCameraFeel>(sub);
        Add<ControllerHaptics>(sub);
        return "SubmarineMotionState, SubmarineInertia, NovaMotionFeed, CockpitCameraFeel, ControllerHaptics";
    });

    [MenuItem(Menu + "Step 2 - Underwater Environment (particles + depth look)", priority = 2)]
    static void Step2() => Run("Underwater Environment", sub =>
    {
        var p = Add<UnderwaterParticles>(sub);
        Undo.RecordObject(p, "Particle materials");
        MakeMaterials(p);
        Add<DepthAtmosphere>(sub);
        return "UnderwaterParticles (with materials in " + AssetFolder + "), DepthAtmosphere";
    });

    [MenuItem(Menu + "Step 3 - Submarine Soundscape", priority = 3)]
    static void Step3() => Run("Soundscape", sub =>
    {
        Add<SubmarineSoundscape>(sub);
        return "SubmarineSoundscape";
    });

    [MenuItem(Menu + "Step 4 - Danger: Hull, Warning Lights, Megalodon Encounter", priority = 4)]
    static void Step4() => Run("Danger + Megalodon", sub =>
    {
        Add<HullIntegrity>(sub);
        Add<HullIntegrityDisplay>(sub);
        Add<CockpitWarningLights>(sub);
        Add<MegalodonEncounter>(sub);
        return "HullIntegrity, HullIntegrityDisplay, CockpitWarningLights, MegalodonEncounter";
    });

    [MenuItem(Menu + "Add All Steps", priority = 20)]
    static void All()
    {
        Step1(); Step2(); Step3(); Step4();
    }

    [MenuItem(Menu + "Add Example Underwater Current In Front Of Submarine", priority = 40)]
    static void AddCurrent()
    {
        GameObject sub = FindSub();
        if (sub == null) return;
        var go = new GameObject("Underwater Current (example)");
        Undo.RegisterCreatedObjectUndo(go, "Add current");
        Transform t = sub.transform;
        Vector3 flat = Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized;
        if (flat.sqrMagnitude < 0.01f) flat = Vector3.forward;
        go.transform.position = t.position + flat * 60f + Vector3.down * 10f;
        go.transform.rotation = Quaternion.LookRotation(Vector3.Cross(Vector3.up, flat), Vector3.up);   // flows across your path
        go.transform.localScale = new Vector3(60f, 30f, 120f);
        go.AddComponent<UnderwaterCurrentZone>();
        Selection.activeGameObject = go;
        EditorSceneManager.MarkSceneDirty(go.scene);
        Debug.Log("[Immersion] Example current added 60 m ahead of the submarine, flowing across your path. Move / scale it in the Scene view.");
    }

    [MenuItem(Menu + "Remove Immersion From Submarine", priority = 60)]
    static void Remove()
    {
        GameObject sub = FindSub();
        if (sub == null) return;
        if (!EditorUtility.DisplayDialog("Remove immersion", "Remove all immersion components from '" + sub.name + "'?\n(Undo with Ctrl+Z.)", "Remove", "Cancel")) return;
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        // Dependants first (they require SubmarineMotionState / HullIntegrity).
        RemoveIf<HullIntegrityDisplay>(sub); RemoveIf<CockpitWarningLights>(sub); RemoveIf<MegalodonEncounter>(sub);
        RemoveIf<HullIntegrity>(sub); RemoveIf<SubmarineSoundscape>(sub); RemoveIf<DepthAtmosphere>(sub);
        RemoveIf<UnderwaterParticles>(sub); RemoveIf<ControllerHaptics>(sub); RemoveIf<CockpitCameraFeel>(sub);
        RemoveIf<NovaMotionFeed>(sub); RemoveIf<SubmarineInertia>(sub); RemoveIf<SubmarineMotionState>(sub);
        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(sub.scene);
        Debug.Log("[Immersion] Removed from " + sub.name + ".");
    }

    // ------------------------------------------------------------------ helpers
    static GameObject FindSub()
    {
        var c = Object.FindFirstObjectByType<SubmarineController>();
        if (c == null)
        {
            EditorUtility.DisplayDialog("Submarine Immersion", "No SubmarineController found in the open scene.\nOpen DeepOcean_Main_Abyssal first.", "OK");
            return null;
        }
        return c.gameObject;
    }

    static void Run(string what, System.Func<GameObject, string> step)
    {
        if (EditorApplication.isPlaying)
        {
            EditorUtility.DisplayDialog("Submarine Immersion", "Stop Play mode first, so the change is saved in the scene.", "OK");
            return;
        }
        GameObject sub = FindSub();
        if (sub == null) return;
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        string added = step(sub);
        Undo.CollapseUndoOperations(group);
        Undo.SetCurrentGroupName("Submarine Immersion: " + what);
        EditorSceneManager.MarkSceneDirty(sub.scene);
        Selection.activeGameObject = sub;
        Debug.Log($"[Immersion] {what}: on '{sub.name}' - {added}. Save the scene (Ctrl+S), then press Play.");
    }

    static T Add<T>(GameObject go) where T : Component
    {
        var c = go.GetComponent<T>();
        return c != null ? c : Undo.AddComponent<T>(go);
    }

    static void RemoveIf<T>(GameObject go) where T : Component
    {
        var c = go.GetComponent<T>();
        if (c != null) Undo.DestroyObjectImmediate(c);
    }

    /// <summary>Saves the particle textures and URP materials as assets (so builds include the right shader variants).</summary>
    static void MakeMaterials(UnderwaterParticles p)
    {
        Directory.CreateDirectory(AssetFolder);
        Texture2D dot = SaveTexture(ImmersionAssets.MakeSoftDot(64), AssetFolder + "/Immersion_SoftDot.png");
        Texture2D bubble = SaveTexture(ImmersionAssets.MakeBubble(64), AssetFolder + "/Immersion_Bubble.png");
        float near = p.clearRadius, far = p.clearRadius + p.fadeInDistance;
        if (p.specksMaterial == null) p.specksMaterial = SaveMaterial("Immersion_Specks", dot, true, near, far);
        if (p.bubbleMaterial == null) p.bubbleMaterial = SaveMaterial("Immersion_Bubbles", bubble, true, near, far);
        if (p.sedimentMaterial == null) p.sedimentMaterial = SaveMaterial("Immersion_Sediment", dot, false, near, far);
    }

    static Texture2D SaveTexture(Texture2D tex, string path)
    {
        var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (existing != null) return existing;
        File.WriteAllBytes(path, tex.EncodeToPNG());
        AssetDatabase.ImportAsset(path);
        if (AssetImporter.GetAtPath(path) is TextureImporter ti)
        {
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static Material SaveMaterial(string name, Texture tex, bool additive, float near, float far)
    {
        string path = AssetFolder + "/" + name + ".mat";
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null) return existing;
        var m = ImmersionAssets.MakeParticleMaterial(name, tex, additive, near, far);
        if (m == null) { Debug.LogWarning("[Immersion] URP particle shader not found; particle materials will be made at runtime."); return null; }
        AssetDatabase.CreateAsset(m, path);
        AssetDatabase.SaveAssets();
        return m;
    }
}
