using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Tools > Deep Ocean > GLB Cockpit Dashboard. Turns the submarine model's OWN dashboard into the working cockpit:
///   - each GLB screen gets GlbScreenSurface (measures its glass now, in Edit mode) + its screen program;
///   - the GLB's buttons get CockpitPhysicalButton, the lever and joystick follow the motion, the cabin lights get a mood;
///   - the floating "Research Cockpit Dashboard" panels are hidden (they keep running invisibly: oxygen, battery,
///     cabin temperature, route and hull models, warnings).
/// Nothing in the GLB model is deleted or moved. Everything can be undone (Ctrl+Z) or removed with the Remove item.
/// </summary>
public static class GlbDashboardSetup
{
    const string Menu = "Tools/Deep Ocean/GLB Cockpit Dashboard/";
    const string MatFolder = "Assets/DeepOcean/Cockpit/Materials";

    struct ScreenSpec { public string node, title; public System.Type type; public float refresh; }
    static readonly ScreenSpec[] Screens =
    {
        new ScreenSpec { node = "Systems_Screen", type = typeof(StatusScreen), title = "Systems", refresh = 0.25f },
        new ScreenSpec { node = "Navigation_Screen", type = typeof(NavigationScreen), title = "Navigation", refresh = 0.2f },
        new ScreenSpec { node = "Depth_Pressure_Screen", type = typeof(DepthScreen), title = "Depth / Pressure", refresh = 0.15f },
        new ScreenSpec { node = "Sonar_Screen", type = typeof(SonarScreen), title = "Sonar", refresh = 0.1f },
        new ScreenSpec { node = "Creature_Detection_Screen", type = typeof(ScannerScreen), title = "Marine Scanner", refresh = 0.25f },
        new ScreenSpec { node = "Engine_Screen", type = typeof(EngineScreen), title = "Engine", refresh = 0.2f },
    };

    static readonly (string node, CockpitPhysicalButton.Action action)[] Buttons =
    {
        ("Headlight_Button", CockpitPhysicalButton.Action.Headlights),
        ("Sonar_Button", CockpitPhysicalButton.Action.SonarPing),
        ("Engine_Button", CockpitPhysicalButton.Action.EnginePage),
        ("Emergency_Button", CockpitPhysicalButton.Action.EmergencyLightsOut),
    };

    // ------------------------------------------------------------------ menu

    [MenuItem(Menu + "1. Set Up GLB Dashboard (screens, buttons, lights)")]
    static void SetUp()
    {
        if (EditorApplication.isPlaying) { EditorUtility.DisplayDialog("GLB Dashboard", "Stop Play mode first.", "OK"); return; }
        Transform model = FindModel();
        if (model == null)
        {
            EditorUtility.DisplayDialog("GLB Dashboard", "Couldn't find 'Submarine_Model' (with Cockpit_Interior) in the open scene.\n" +
                                        "Open DeepOcean_Main_Abyssal and try again.", "OK");
            return;
        }
        Undo.SetCurrentGroupName("Set Up GLB Dashboard");
        int group = Undo.GetCurrentGroup();
        var log = new List<string>();

        Material off = ScreenOffMaterial(), glass = GlassMaterial(), lamp = LampMaterial();
        EnsureDataSources(model, log);

        foreach (ScreenSpec s in Screens)
        {
            Transform t = Find(model, s.node);
            if (t == null) { log.Add($"✗ {s.node}: not found in the model"); continue; }
            var surf = GetOrAdd<GlbScreenSurface>(t.gameObject);
            Undo.RecordObject(surf, "Measure screen");
            surf.screenOffMaterial = off;
            surf.glassMaterial = glass;
            bool ok = surf.Measure();
            EditorUtility.SetDirty(surf);
            Component sc = t.GetComponent(s.type);
            var scr = (CockpitScreen)(sc != null ? sc : Undo.AddComponent(t.gameObject, s.type));
            Undo.RecordObject(scr, "Screen title");
            scr.title = s.title;
            scr.refreshInterval = s.refresh;
            EditorUtility.SetDirty(scr);
            log.Add(ok ? $"✓ {s.node} → {s.type.Name}   glass {surf.faceSize.x:0.000} × {surf.faceSize.y:0.000}"
                       : $"✗ {s.node}: couldn't measure the glass (no 'Screen_' material?) - the screen will stay dark");
        }

        foreach (var b in Buttons)
        {
            Transform t = Find(model, b.node);
            if (t == null) { log.Add($"✗ {b.node}: not found"); continue; }
            var pb = GetOrAdd<CockpitPhysicalButton>(t.gameObject);
            Undo.RecordObject(pb, "Button");
            pb.action = b.action;
            pb.lampMaterial = lamp;
            EditorUtility.SetDirty(pb);
            log.Add($"✓ {b.node} → {b.action}");
        }

        Transform interior = Find(model, "Cockpit_Interior");
        if (interior != null)
        {
            var anim = GetOrAdd<CockpitControlAnimator>(interior.gameObject);
            Undo.RecordObject(anim, "Controls");
            anim.throttleLever = Find(model, "Throttle_Lever");
            anim.joystick = Find(model, "Control_Joystick");
            EditorUtility.SetDirty(anim);
            log.Add($"✓ Throttle lever / joystick follow the motion ({(anim.throttleLever != null ? "lever" : "no lever")}, {(anim.joystick != null ? "joystick" : "no joystick")})");
        }
        Transform lights = Find(model, "Interior_Lights");
        if (lights != null)
        {
            if (lights.GetComponent<CabinLightMood>() == null) Undo.AddComponent<CabinLightMood>(lights.gameObject);
            log.Add($"✓ Cabin light mood on Interior_Lights ({lights.GetComponentsInChildren<Light>(true).Length} lights)");
        }

        int hidden = SetFloatingPanels(false);
        log.Add($"✓ {hidden} floating dashboard panels hidden (still running invisibly)");

        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(model.gameObject.scene);
        Debug.Log("[GLB Dashboard] Set up:\n" + string.Join("\n", log));
        EditorUtility.DisplayDialog("GLB Dashboard", string.Join("\n", log) + "\n\nSave the scene (Ctrl+S), then press Play.", "OK");
    }

    [MenuItem(Menu + "2. Look From Pilot Seat (Scene view)")]
    static void LookFromSeat()
    {
        Camera cam = Camera.main;
        SceneView sv = SceneView.lastActiveSceneView;
        if (cam == null || sv == null) { Debug.LogWarning("[GLB Dashboard] Needs a Main Camera and an open Scene view."); return; }
        sv.AlignViewToObject(cam.transform);
        sv.Repaint();
    }

    [MenuItem(Menu + "Hide Floating Dashboard Panels")]
    static void Hide() { Debug.Log($"[GLB Dashboard] {SetFloatingPanels(false)} floating panels hidden (still running)."); }

    [MenuItem(Menu + "Show Floating Dashboard Panels Again")]
    static void Show() { Debug.Log($"[GLB Dashboard] {SetFloatingPanels(true)} floating panels shown again."); }

    [MenuItem(Menu + "Re-measure Screen Glass")]
    static void Remeasure()
    {
        int n = 0;
        foreach (var s in Object.FindObjectsByType<GlbScreenSurface>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Undo.RecordObject(s, "Re-measure");
            s.measured = false;
            if (s.Measure()) n++;
            EditorUtility.SetDirty(s);
        }
        Debug.Log($"[GLB Dashboard] {n} screens measured.");
    }

    [MenuItem(Menu + "Remove GLB Dashboard")]
    static void Remove()
    {
        if (!EditorUtility.DisplayDialog("GLB Dashboard", "Remove the GLB dashboard components and show the floating panels again?\n(The GLB model itself is not touched.)", "Remove", "Cancel")) return;
        Undo.SetCurrentGroupName("Remove GLB Dashboard");
        foreach (var c in Object.FindObjectsByType<CockpitScreen>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Undo.DestroyObjectImmediate(c);
        foreach (var c in Object.FindObjectsByType<GlbScreenSurface>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Undo.DestroyObjectImmediate(c);
        foreach (var c in Object.FindObjectsByType<CockpitPhysicalButton>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Undo.DestroyObjectImmediate(c);
        foreach (var c in Object.FindObjectsByType<CockpitControlAnimator>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Undo.DestroyObjectImmediate(c);
        foreach (var c in Object.FindObjectsByType<CabinLightMood>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Undo.DestroyObjectImmediate(c);
        SetFloatingPanels(true);
        Debug.Log("[GLB Dashboard] Removed.");
    }

    // ------------------------------------------------------------------ helpers

    static TComp GetOrAdd<TComp>(GameObject go) where TComp : Component
    {
        TComp c = go.GetComponent<TComp>();
        return c != null ? c : Undo.AddComponent<TComp>(go);
    }

    static Transform FindModel()
    {
        foreach (GameObject root in EditorSceneManager.GetActiveScene().GetRootGameObjects())
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == "Submarine_Model" && Find(t, "Cockpit_Interior") != null) return t;
        return null;
    }

    static Transform Find(Transform root, string name)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
        return null;
    }

    static int SetFloatingPanels(bool show)
    {
        int n = 0;
        foreach (var p in Object.FindObjectsByType<CockpitPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (p.showFloatingPanel == show) continue;
            Undo.RecordObject(p, show ? "Show floating panel" : "Hide floating panel");
            p.showFloatingPanel = show;
            EditorUtility.SetDirty(p);
            n++;
        }
        if (n > 0) EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        return n;
    }

    /// <summary>The screens read CockpitTelemetry / CockpitContacts and the simulated systems. Adds any that are missing
    /// (hidden), on a "Cockpit Systems" object - normally the Research Cockpit Dashboard already has them.</summary>
    static void EnsureDataSources(Transform model, List<string> log)
    {
        GameObject host = null;
        GameObject Host()
        {
            if (host != null) return host;
            host = new GameObject("Cockpit Systems (data for the GLB screens)");
            Undo.RegisterCreatedObjectUndo(host, "Cockpit Systems");
            host.transform.SetParent(model, false);
            return host;
        }
        void Need<TComp>(string what) where TComp : Component
        {
            if (Object.FindFirstObjectByType<TComp>(FindObjectsInactive.Include) != null) return;
            var c = Undo.AddComponent<TComp>(Host());
            if (c is CockpitPanel p) p.showFloatingPanel = false;
            log.Add($"+ added {typeof(TComp).Name} ({what})");
        }
        Need<CockpitTelemetry>("depth, speed, heading");
        Need<CockpitContacts>("animals for sonar and scanner");
        Need<LifeSupportPanel>("oxygen model");
        Need<PowerPanel>("battery model");
        Need<TemperaturePanel>("cabin temperature model");
        Need<NavigationPanel>("route");
        Need<HullIntegrityPanel>("hull model");
    }

    // ---- materials (saved as assets so the right shader variants are in builds)

    static Material ScreenOffMaterial() => MakeMat("Display_ScreenOff", "Universal Render Pipeline/Lit", m =>
    {
        m.SetColor("_BaseColor", new Color(0.006f, 0.010f, 0.016f, 1f));
        m.SetFloat("_Metallic", 0f);
        m.SetFloat("_Smoothness", 0.9f);
    });

    static Material GlassMaterial() => MakeMat("Display_CoverGlass", "Universal Render Pipeline/Lit", m =>
    {
        m.SetColor("_BaseColor", new Color(0.55f, 0.75f, 0.9f, 0.035f));
        m.SetFloat("_Metallic", 0f);
        m.SetFloat("_Smoothness", 0.96f);
        m.SetFloat("_Surface", 1f);                       // transparent
        m.SetFloat("_Blend", 0f);                         // alpha
        m.SetFloat("_BlendModePreserveSpecular", 1f);     // keep reflections bright on clear glass
        m.SetFloat("_SrcBlend", (float)BlendMode.One);
        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_ReceiveShadows", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
        m.EnableKeyword("_RECEIVE_SHADOWS_OFF");
        m.SetShaderPassEnabled("DepthOnly", false);
        m.SetShaderPassEnabled("ShadowCaster", false);
        m.renderQueue = (int)RenderQueue.Transparent + 50;   // after the screen pictures
        UrpSetup(m);
    });

    static Material LampMaterial() => MakeMat("Indicator_Lamp", "Universal Render Pipeline/Unlit", m =>
    {
        m.SetColor("_BaseColor", Color.white);
    });

    static Material MakeMat(string name, string shader, System.Action<Material> setup)
    {
        string path = MatFolder + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        Shader sh = Shader.Find(shader);
        if (sh == null) { Debug.LogWarning($"[GLB Dashboard] Shader '{shader}' not found - {name} not made."); return null; }
        EnsureFolder(MatFolder);
        m = new Material(sh) { name = name };
        setup(m);
        AssetDatabase.CreateAsset(m, path);
        AssetDatabase.SaveAssets();
        return m;
    }

    // Let URP's own material editor finish the setup if it is available (same result as ticking the options by hand).
    static void UrpSetup(Material m)
    {
        var t = System.Type.GetType("UnityEditor.BaseShaderGUI, Unity.RenderPipelines.Universal.Editor");
        var method = t?.GetMethod("SetupMaterialBlendMode", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static,
                                  null, new[] { typeof(Material) }, null);
        try { method?.Invoke(null, new object[] { m }); } catch (System.Exception e) { Debug.Log("[GLB Dashboard] URP blend setup skipped: " + e.Message); }
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
    }
}
