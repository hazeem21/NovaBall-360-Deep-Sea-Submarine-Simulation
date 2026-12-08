using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Tools > Deep Ocean > Submarine Cockpit > Build Interior
/// Turns the NOVA submarine's cockpit into a finished deep-sea research cockpit WITHOUT replacing the model:
///   1. a research-submarine paint scheme on the interior's own parts (navy panels, charcoal structure, brushed
///      titanium trim instead of yellow, navy leather seat) - remembered, so "Remove Interior" puts it back;
///   2. the five dashboard screens are aimed straight at the pilot's eyes, and the two outer ones are moved inwards
///      along the dashboard arc so the side consoles no longer hide them;
///   3. every screen gets a proper display housing: back shell, deep bezel, titanium trim, sun visor, soft keys,
///      brightness knobs, name plate and power LED;
///   4. a caution / advisory ANNUNCIATOR row with MASTER CAUTION / MASTER WARNING on the dashboard lip, lit by the
///      real systems (SubAnnunciator);
///   5. console details (titanium trims, cyan edge light, throttle scale, a working FLOOD LIGHTS button, placards);
///   6. an OVERHEAD panel with a live life-support display, circuit breakers, bus switches and a dome light;
///   7. cockpit lighting: a soft dashboard flood and cyan console glows, plus cyan LED lines along the dashboard.
/// Everything new is under Cockpit_Interior > SubCockpitUpgrade (the housings are under each screen).
/// Units are metres of the model in Cockpit_Interior: X = right, Y = up, Z = forward. The numbers were measured
/// from the GLB itself (dashboard arcs, console tops, ceiling).
/// </summary>
public static class SubCockpitBuilder
{
    public const string UpgradeName = "SubCockpitUpgrade";
    public const string HousingName = "SubCockpit_Housing";
    const string MatFolder = "Assets/DeepOcean/Cockpit/Materials";
    const string Menu = "Tools/Deep Ocean/Submarine Cockpit/";

    // where the screens are aimed: the pilot's eyes (between Pilot_Eye_Position and the VR camera's seated height)
    static readonly Vector3 Eye = new Vector3(0f, 0.43f, -0.3f);
    // dashboard arcs (seen from above): top rim and the lip below the screens
    const float RimZ0 = -0.17f, RimR = 0.78f, LipZ0 = -0.2625f, LipR = 0.6625f, LipTop = -0.335f;

    struct ScreenSpec { public string node, name; public int keys; public float moveToAngle; }
    static readonly ScreenSpec[] Screens =
    {
        new ScreenSpec { node = "Systems_Screen", name = "SYSTEMS", keys = 4, moveToAngle = -54f },
        new ScreenSpec { node = "Navigation_Screen", name = "NAVIGATION", keys = 5 },
        new ScreenSpec { node = "Depth_Pressure_Screen", name = "DEPTH  ·  PRESSURE", keys = 5 },
        new ScreenSpec { node = "Sonar_Screen", name = "SONAR", keys = 5 },
        new ScreenSpec { node = "Creature_Detection_Screen", name = "MARINE LIFE SCANNER", keys = 4, moveToAngle = 54f },
        new ScreenSpec { node = "Engine_Screen", name = "PROPULSION", keys = 3 },
    };

    static Material mTitanium, mPanel, mCharcoal, mHousing, mBezel, mKey, mKnob, mRubber, mSeatLeather, mSeatFabric,
                    mLed, mLedSoft, mLedDim, mLampFace, mPowerLed, mDome, mGuard, mScreenGlass, mLamp;

    // ================================================================== menu

    [MenuItem(Menu + "Build Interior", false, 1)]
    static void BuildMenu()
    {
        if (EditorApplication.isPlaying) { Dialog("Stop Play mode first, then run this again."); return; }
        string err = Build(out string shots);
        if (err != null) { Dialog(err); return; }
        Dialog("Submarine cockpit interior built.\n\nEverything new is under:  Submarine_Model > Cockpit_Interior > " + UpgradeName +
               "\n(the screen housings are under each screen, named " + HousingName + ").\n\n" +
               "Preview pictures from the pilot seat were saved to:\n" + shots + "\n\n" +
               "Press Ctrl+S to save the scene. To undo it all: Ctrl+Z, or Tools > Deep Ocean > Submarine Cockpit > Remove Interior.");
    }

    /// <summary>Build without dialogs (used by the preview trigger).</summary>
    public static void BuildQuiet()
    {
        string err = Build(out _);
        if (err != null) Debug.LogWarning("[Sub Cockpit] " + err);
    }

    [MenuItem(Menu + "Remove Interior", false, 2)]
    static void RemoveMenu()
    {
        if (EditorApplication.isPlaying) { Dialog("Stop Play mode first, then run this again."); return; }
        Transform interior = SubCockpitPreview.FindDeep("Cockpit_Interior");
        if (interior == null || !Remove(interior)) { Dialog("There was no cockpit interior upgrade to remove."); return; }
        EditorSceneManager.MarkSceneDirty(interior.gameObject.scene);
        Dialog("Removed the cockpit interior upgrade and put the model's materials and screens back. Press Ctrl+S to save.");
    }

    [MenuItem(Menu + "Look From Pilot Seat (Scene view)", false, 20)]
    static void LookFromSeat()
    {
        Transform interior = SubCockpitPreview.FindDeep("Cockpit_Interior");
        SceneView sv = SceneView.lastActiveSceneView;
        if (interior == null || sv == null) return;
        var tmp = new GameObject("~seat") { hideFlags = HideFlags.HideAndDontSave };
        tmp.transform.position = interior.TransformPoint(Eye);
        tmp.transform.rotation = interior.rotation * Quaternion.Euler(30f, 0f, 0f);
        sv.AlignViewToObject(tmp.transform);
        Object.DestroyImmediate(tmp);
    }

    static void Dialog(string msg) => EditorUtility.DisplayDialog("Submarine Cockpit", msg, "OK");

    // ================================================================== build / remove

    static string Build(out string shots)
    {
        shots = null;
        Transform interior = SubCockpitPreview.FindDeep("Cockpit_Interior");
        if (interior == null) return "Couldn't find the submarine's Cockpit_Interior in the open scene. Open DeepOcean_Main_Abyssal first.";

        Undo.SetCurrentGroupName("Build submarine cockpit interior");
        int group = Undo.GetCurrentGroup();
        Remove(interior);
        MakeMaterials();

        var go = new GameObject(UpgradeName);
        Undo.RegisterCreatedObjectUndo(go, "Build submarine cockpit interior");
        Transform up = go.transform;
        up.SetParent(interior, false);
        go.layer = interior.gameObject.layer;
        var info = go.AddComponent<SubCockpitInfo>();

        EnsureDataSources(interior);
        Paint(interior, info);
        BuildScreens(interior, info);
        BuildAnnunciators(G(up, "Annunciators"));
        BuildDashboardTrim(G(up, "DashboardTrim"));
        BuildConsoles(G(up, "Consoles"), interior);
        BuildOverhead(G(up, "OverheadPanel"), interior.lossyScale.x);
        BuildLights(G(up, "CockpitLights"), interior.lossyScale.x);

        foreach (Transform t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = interior.gameObject.layer;
        foreach (var l in go.GetComponentsInChildren<HeliLabels>(true)) l.Rebuild();
        foreach (var i in go.GetComponentsInChildren<SubInstrument>(true)) { i.enabled = false; i.enabled = true; }
        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(interior.gameObject.scene);
        Selection.activeGameObject = go;
        shots = SubCockpitPreview.Capture(false);
        return null;
    }

    static bool Remove(Transform interior)
    {
        bool any = false;
        Transform old = interior.Find(UpgradeName);
        if (old != null)
        {
            var info = old.GetComponent<SubCockpitInfo>();
            if (info != null)
            {
                foreach (var s in info.swaps) if (s != null && s.renderer) Undo.RecordObject(s.renderer, "Restore cockpit materials");
                foreach (var p in info.moved) if (p != null && p.target) Undo.RecordObject(p.target, "Restore screen");
                info.Restore();
            }
            Undo.DestroyObjectImmediate(old.gameObject);
            any = true;
        }
        foreach (Transform t in interior.GetComponentsInChildren<Transform>(true))
        {
            if (t == null || t.name != HousingName) continue;
            Undo.DestroyObjectImmediate(t.gameObject);
            any = true;
        }
        foreach (var s in interior.GetComponentsInChildren<GlbScreenSurface>(true))
        {
            if (s.raisedBezel) continue;
            Undo.RecordObject(s, "Restore bezel");
            s.raisedBezel = true;
        }
        return any;
    }

    // ================================================================== materials

    static void MakeMaterials()
    {
        EnsureFolder(MatFolder);
        mTitanium = Mat("Sub_Titanium", new Color(0.44f, 0.47f, 0.5f), 0.66f, 0.9f);
        mPanel = Mat("Sub_PanelNavy", new Color(0.032f, 0.05f, 0.085f), 0.42f, 0.3f);
        mCharcoal = Mat("Sub_Charcoal", new Color(0.07f, 0.082f, 0.1f), 0.38f, 0.35f);
        mHousing = Mat("Sub_DisplayHousing", new Color(0.05f, 0.06f, 0.075f), 0.55f, 0.6f);
        mBezel = Mat("Sub_Bezel", new Color(0.012f, 0.014f, 0.018f), 0.62f, 0.2f);
        mKey = Mat("Sub_SoftKey", new Color(0.07f, 0.08f, 0.095f), 0.35f, 0.1f);
        mKnob = Mat("Sub_Knob", new Color(0.05f, 0.055f, 0.062f), 0.5f, 0.6f);
        mRubber = Mat("Sub_Rubber", new Color(0.02f, 0.02f, 0.024f), 0.2f, 0f);
        mSeatLeather = Mat("Sub_SeatNavyLeather", new Color(0.045f, 0.07f, 0.12f), 0.5f, 0f);
        mSeatFabric = Mat("Sub_SeatNavyFabric", new Color(0.03f, 0.045f, 0.075f), 0.15f, 0f);
        mGuard = Mat("Sub_GuardRed", new Color(0.62f, 0.06f, 0.05f), 0.65f, 0f);
        mScreenGlass = Mat("Sub_ScreenGlass", new Color(0.008f, 0.012f, 0.018f), 0.95f, 0f);
        mLed = Mat("Sub_LedCyan", new Color(0.3f, 0.85f, 1f), 0.5f, 0f, new Color(0.35f, 1.6f, 2.2f));
        mLedSoft = Mat("Sub_LedCyanSoft", new Color(0.25f, 0.7f, 0.85f), 0.5f, 0f, new Color(0.15f, 0.65f, 0.95f));
        mLedDim = Mat("Sub_LedTealDim", new Color(0.1f, 0.35f, 0.4f), 0.5f, 0f, new Color(0.05f, 0.32f, 0.42f));
        mPowerLed = Mat("Sub_PowerLed", new Color(0.3f, 1f, 0.6f), 0.5f, 0f, new Color(0.3f, 1.8f, 0.8f));
        mDome = Mat("Sub_DomeLens", new Color(0.9f, 0.93f, 0.95f), 0.9f, 0f, new Color(1.4f, 1.5f, 1.6f));
        mLampFace = Mat("Sub_LampFace", new Color(0.02f, 0.03f, 0.045f), 0.9f, 0f, Color.black);
        mLamp = AssetDatabase.LoadAssetAtPath<Material>(MatFolder + "/Indicator_Lamp.mat");
        AssetDatabase.SaveAssets();
    }

    static Material Mat(string name, Color c, float smooth, float metal, Color? emission = null)
    {
        string path = MatFolder + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        if (m == null) { m = new Material(lit) { name = name }; AssetDatabase.CreateAsset(m, path); }
        else if (m.shader != lit) m.shader = lit;
        m.SetColor("_BaseColor", c);
        m.SetColor("_Color", c);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", metal);
        if (emission.HasValue)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission.Value);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        else
        {
            m.DisableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", Color.black);
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
    }

    // ================================================================== 0. data for the screens

    /// <summary>The screens and lamps read CockpitTelemetry, CockpitContacts and the dashboard's simulated systems
    /// (oxygen, battery, cabin temperature, route, hull, depth limits). If the scene lost them (they used to live on the
    /// "Research Cockpit Dashboard" object), they are added again, hidden, on "Cockpit Systems (data for the GLB screens)".</summary>
    static void EnsureDataSources(Transform interior)
    {
        Transform model = interior.parent != null ? interior.parent : interior;
        GameObject host = null;
        void Need<TComp>() where TComp : Component
        {
            if (Object.FindFirstObjectByType<TComp>(FindObjectsInactive.Include) != null) return;
            if (host == null)
            {
                Transform old = model.Find("Cockpit Systems (data for the GLB screens)");
                host = old != null ? old.gameObject : new GameObject("Cockpit Systems (data for the GLB screens)");
                if (old == null) { Undo.RegisterCreatedObjectUndo(host, "Cockpit Systems"); host.transform.SetParent(model, false); }
            }
            var c = Undo.AddComponent<TComp>(host);
            if (c is CockpitPanel p) p.showFloatingPanel = false;
            Debug.Log("[Sub Cockpit] Added missing data source " + typeof(TComp).Name + " (hidden) to " + host.name);
        }
        Need<CockpitTelemetry>();
        Need<CockpitContacts>();
        Need<LifeSupportPanel>();
        Need<PowerPanel>();
        Need<TemperaturePanel>();
        Need<NavigationPanel>();
        Need<HullIntegrityPanel>();
        Need<DepthPressurePanel>();
    }

    // ================================================================== 1. paint scheme

    static void Paint(Transform interior, SubCockpitInfo info)
    {
        var plan = new Dictionary<string, Material>
        {
            { "Paint_Yellow", mTitanium },           // the yellow trim lines become brushed titanium
            { "Interior_Panel", mPanel },            // dark navy panels
            { "Interior_Light_Grey", mCharcoal },    // charcoal structure (ribs, frames)
            { "Seat_Leather", mSeatLeather },
            { "Seat_Fabric", mSeatFabric },
        };
        // on the dashboard only: the green / amber diamond lamps become one calm teal accent
        var dashPlan = new Dictionary<string, Material> { { "Emit_Green", mLedDim }, { "Emit_Amber", mLedDim } };

        foreach (var r in interior.GetComponentsInChildren<MeshRenderer>(true))
        {
            Material[] mats = r.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                string n = mats[i].name.Replace(" (Instance)", "");
                if (plan.TryGetValue(n, out Material m) || ((r.name == "Dashboard" || r.name == "Cockpit_Structure") && dashPlan.TryGetValue(n, out m)))
                {
                    if (!changed)
                    {
                        Undo.RecordObject(r, "Paint cockpit");
                        info.swaps.Add(new SubCockpitInfo.MaterialSwap { renderer = r, original = r.sharedMaterials });
                    }
                    mats[i] = m;
                    changed = true;
                }
            }
            if (changed) r.sharedMaterials = mats;
        }
    }

    // ================================================================== 2 + 3. screens: aim, move, housings

    static void BuildScreens(Transform interior, SubCockpitInfo info)
    {
        foreach (ScreenSpec spec in Screens)
        {
            Transform t = FindUnder(interior, spec.node);
            if (t == null) { Debug.LogWarning("[Sub Cockpit] Screen not found: " + spec.node); continue; }
            var surf = t.GetComponent<GlbScreenSurface>();
            if (surf == null) { Debug.LogWarning("[Sub Cockpit] " + spec.node + " has no GlbScreenSurface - run Tools > Deep Ocean > GLB Cockpit Dashboard > 1. Set Up first."); continue; }
            if (!surf.measured)
            {
                Undo.RecordObject(surf, "Measure");
                // the slab's glass sub-mesh may have lost its "Screen_" material (Sonar_Screen shows Graphite twice):
                // the glass is the slab's last sub-mesh, so measure that one
                var mf = t.GetComponent<MeshFilter>();
                if (surf.faceSubmesh < 0 && mf != null && mf.sharedMesh != null && mf.sharedMesh.subMeshCount > 1)
                    surf.faceSubmesh = mf.sharedMesh.subMeshCount - 1;
                if (surf.Measure()) Debug.Log("[Sub Cockpit] Measured the glass of " + spec.node + " from its sub-mesh " + surf.faceSubmesh + ".");
                EditorUtility.SetDirty(surf);
            }
            if (!surf.measured) { Debug.LogWarning("[Sub Cockpit] Couldn't measure the glass of " + spec.node); continue; }

            Undo.RecordObject(t, "Aim screen");
            info.moved.Add(new SubCockpitInfo.Placement { target = t, localPosition = t.localPosition, localRotation = t.localRotation });

            Vector3 c = interior.InverseTransformPoint(t.TransformPoint(surf.faceCentre));
            if (spec.moveToAngle != 0f)
            {
                // slide along the dashboard arc, keeping the same distance from the arc's centre
                float r = new Vector2(c.x, c.z - RimZ0).magnitude;
                float a = spec.moveToAngle * Mathf.Deg2Rad;
                c = new Vector3(r * Mathf.Sin(a), -0.152f, RimZ0 + r * Mathf.Cos(a));   // raised into a pod above the console tops
            }
            Vector3 n = (Eye - c).normalized;
            Vector3 u = Vector3.ProjectOnPlane(Vector3.up, n).normalized;
            Quaternion faceLocal = Quaternion.LookRotation(-surf.faceNormal.normalized, surf.faceUp.normalized);
            Quaternion faceWanted = interior.rotation * Quaternion.LookRotation(-n, u);
            t.rotation = faceWanted * Quaternion.Inverse(faceLocal);
            t.position += interior.TransformPoint(c) - t.TransformPoint(surf.faceCentre);

            Undo.RecordObject(surf, "Housing replaces bezel");
            surf.raisedBezel = false;   // the housing's deep bezel replaces the thin runtime one
            EditorUtility.SetDirty(surf);

            BuildHousing(t, surf, spec, interior);
        }
    }

    static void BuildHousing(Transform screen, GlbScreenSurface surf, ScreenSpec spec, Transform interior)
    {
        var go = new GameObject(HousingName);
        Undo.RegisterCreatedObjectUndo(go, "Screen housing");
        Transform h = go.transform;
        h.SetParent(screen, false);
        h.localPosition = surf.faceCentre;
        h.localRotation = Quaternion.LookRotation(-surf.faceNormal.normalized, surf.faceUp.normalized);
        h.localScale = Vector3.one * (interior.lossyScale.x / Mathf.Max(1e-6f, screen.lossyScale.x));
        // inside: x right, y up along the glass, -z = towards the pilot, 0 = the glass surface

        float w = surf.faceSize.x, ht = surf.faceSize.y;
        bool small = w < 0.22f;
        float top = small ? 0.018f : 0.026f, chin = small ? 0.034f : 0.046f, side = small ? 0.014f : 0.02f;
        float shellW = w + side * 2f, shellH = ht + top + chin, shellY = (top - chin) * 0.5f;

        // back shell (the slab's own rounded body sits inside it) and a chamfer ring of titanium
        Box(h, "BackShell", new Vector3(0f, shellY, 0.024f), new Vector3(shellW, shellH, 0.036f), mHousing, null, true);
        Frame(h, "TitaniumTrim", new Vector2(shellW + 0.004f, shellH + 0.004f), 0.003f, shellY, 0.0055f, 0.014f, mTitanium);
        Box(h, "ShellFace", new Vector3(0f, shellY, 0.0055f), new Vector3(shellW - 0.002f, shellH - 0.002f, 0.003f), mHousing);

        // deep bezel around the glass (overlaps the glass edge to hide the slab's rounded corners)
        float bw = small ? 0.009f : 0.012f;
        Frame(h, "Bezel", new Vector2(w + 0.004f, ht + 0.004f), bw, 0f, -0.002f, 0.012f, mBezel);
        Frame(h, "BezelLip", new Vector2(w + 0.004f - bw * 2f + 0.003f, ht + 0.004f - bw * 2f + 0.003f), 0.0015f, 0f, -0.0075f, 0.002f, mTitanium);

        // sun visor over the top edge, with a cyan light line under it that grazes the glass
        float visorZ = small ? 0.02f : 0.03f;
        Box(h, "Visor", new Vector3(0f, ht * 0.5f + top - 0.002f, -visorZ * 0.5f + 0.004f), new Vector3(shellW, 0.004f, visorZ + 0.008f), mHousing, null, true);
        Box(h, "VisorEdge", new Vector3(0f, ht * 0.5f + top - 0.002f, -visorZ + 0.0f), new Vector3(shellW, 0.0045f, 0.003f), mTitanium);
        Box(h, "VisorLed", new Vector3(0f, ht * 0.5f + top - 0.0045f, -visorZ * 0.5f), new Vector3(w * 0.9f, 0.0012f, 0.002f), mLedSoft);

        // chin: soft keys with a cyan tick each, brightness knobs, name plate, power LED
        float keyY = -ht * 0.5f - chin * 0.55f;
        float span = w * (small ? 0.5f : 0.56f);
        for (int i = 0; i < spec.keys; i++)
        {
            float x = spec.keys == 1 ? 0f : -span * 0.5f + span * i / (spec.keys - 1);
            Box(h, "SoftKey" + (i + 1), new Vector3(x, keyY, 0.0012f), new Vector3(small ? 0.02f : 0.026f, small ? 0.009f : 0.011f, 0.0075f), mKey);
            Box(h, "SoftKeyTick" + (i + 1), new Vector3(x, keyY + (small ? 0.0062f : 0.0075f), 0.0024f), new Vector3(0.01f, 0.0012f, 0.004f), mLedDim);
        }
        float kx = w * 0.5f - (small ? 0.004f : 0.006f);
        foreach (float s in new[] { -1f, 1f })
        {
            Cyl(h, "Knob", new Vector3(s * kx, keyY, -0.0015f), small ? 0.0075f : 0.0095f, 0.012f, mKnob, OutOfPanel);
            Cyl(h, "KnobCap", new Vector3(s * kx, keyY, -0.0078f), small ? 0.005f : 0.0065f, 0.0012f, mTitanium, OutOfPanel);
        }
        Cyl(h, "PowerLed", new Vector3(shellW * 0.5f - 0.012f, ht * 0.5f + top * 0.45f, 0.002f), 0.0022f, 0.003f, mPowerLed, OutOfPanel);

        var lab = Labels(h, "NamePlate", new Vector3(0f, ht * 0.5f + top * 0.45f, 0.0035f), Quaternion.identity, new Vector2(shellW, top));
        lab.Add(spec.name, 0f, 0f, small ? 4.2f : 5.2f, new Color(0.62f, 0.75f, 0.85f));
    }

    /// <summary>Four bars making a rectangular frame of outer size 'outer', bar width bw, centred at (0, y), at depth z.</summary>
    static void Frame(Transform p, string name, Vector2 outer, float bw, float y, float z, float depth, Material m)
    {
        Transform f = G(p, name);
        Box(f, "Top", new Vector3(0f, y + outer.y * 0.5f - bw * 0.5f, z), new Vector3(outer.x, bw, depth), m);
        Box(f, "Bottom", new Vector3(0f, y - outer.y * 0.5f + bw * 0.5f, z), new Vector3(outer.x, bw, depth), m);
        Box(f, "Left", new Vector3(-outer.x * 0.5f + bw * 0.5f, y, z), new Vector3(bw, outer.y - bw * 2f, depth), m);
        Box(f, "Right", new Vector3(outer.x * 0.5f - bw * 0.5f, y, z), new Vector3(bw, outer.y - bw * 2f, depth), m);
    }

    // ================================================================== 4. annunciator row on the dashboard lip

    static void BuildAnnunciators(Transform root)
    {
        const float R = 0.684f;
        Tile(root, "MasterCaution", -7f, R, SubAnnunciator.Kind.MasterCaution, "MASTER\\nCAUTION", true);
        Tile(root, "MasterWarning", 7f, R, SubAnnunciator.Kind.MasterWarning, "MASTER\\nWARNING", true);
        var left = new[] { (SubAnnunciator.Kind.Hull, "HULL"), (SubAnnunciator.Kind.DepthLimit, "DEPTH\\nLIMIT"),
                           (SubAnnunciator.Kind.OxygenLow, "O2\\nLOW"), (SubAnnunciator.Kind.BatteryLow, "BATT\\nLOW") };
        var right = new[] { (SubAnnunciator.Kind.LargeContact, "LARGE\\nCONTACT"), (SubAnnunciator.Kind.Impact, "IMPACT"),
                            (SubAnnunciator.Kind.SonarPing, "SONAR\\nPING"), (SubAnnunciator.Kind.Headlights, "HEAD\\nLIGHTS") };
        for (int i = 0; i < 4; i++)
        {
            float a = 13.2f + i * 4.75f;
            Tile(root, left[i].Item1.ToString(), -a, R, left[i].Item1, left[i].Item2, false,
                 left[i].Item1 == SubAnnunciator.Kind.OxygenLow || left[i].Item1 == SubAnnunciator.Kind.BatteryLow);
            Tile(root, right[i].Item1.ToString(), a, R, right[i].Item1, right[i].Item2, false);
        }
        // a titanium sill the lamps stand on
        for (int i = -13; i <= 13; i++)
        {
            if (i == 0) continue;   // the emergency button sits in the middle
            float a0 = i * 2.4f;
            Vector3 p = Arc(LipZ0, R, a0, LipTop + 0.002f);
            Box(root, "Sill", p, new Vector3(2.4f * Mathf.Deg2Rad * R + 0.001f, 0.004f, 0.034f), mHousing, Quaternion.Euler(0f, a0, 0f));
        }
    }

    static Vector3 Arc(float z0, float r, float deg, float y) =>
        new Vector3(r * Mathf.Sin(deg * Mathf.Deg2Rad), y, z0 + r * Mathf.Cos(deg * Mathf.Deg2Rad));

    static void Tile(Transform root, string name, float deg, float r, SubAnnunciator.Kind kind, string legend, bool master, bool sim = false)
    {
        Vector2 face = master ? new Vector2(0.048f, 0.03f) : new Vector2(0.044f, 0.024f);
        Vector3 basePos = Arc(LipZ0, r, deg, LipTop);
        Vector3 c = basePos + Vector3.up * (face.y * 0.5f + 0.006f);
        Vector3 n = (Eye - c).normalized;
        Quaternion rot = Quaternion.LookRotation(-n, Vector3.ProjectOnPlane(Vector3.up, n).normalized);
        Transform t = G(root, name, c, rot);
        // housing (sinks into the sill below), black frame and the lamp face
        Box(t, "Housing", new Vector3(0f, -0.004f, 0.0135f), new Vector3(face.x + 0.008f, face.y + 0.016f, 0.026f), mHousing, null, true);
        Frame(t, "Frame", face + new Vector2(0.006f, 0.006f), 0.003f, 0f, -0.0012f, 0.004f, master ? mTitanium : mBezel);
        var fq = Prim(PrimitiveType.Quad, t, "Face", new Vector3(0f, 0f, -0.0004f), new Vector3(face.x, face.y, 1f), Quaternion.identity, mLampFace);
        var a = t.gameObject.AddComponent<SubAnnunciator>();
        a.kind = kind;
        a.legend = legend;
        a.size = face;
        a.face = fq.GetComponent<Renderer>();
        a.refreshInterval = 0.2f;
        if (sim)
            Labels(t, "SimNote", new Vector3(0f, -face.y * 0.5f - 0.0055f, -0.0012f), Quaternion.identity, new Vector2(face.x, 0.008f))
                .Add("SIM", 0f, 0f, 2.6f, SubInstrument.Sim);
    }

    // ================================================================== 5. dashboard trim lines

    static void BuildDashboardTrim(Transform root)
    {
        // cyan LED line along the front edge of the lip, under the lamps
        Transform lip = G(root, "LipLedLine");
        for (int i = -16; i <= 16; i++)
        {
            float a = i * 2.6f;
            Vector3 p = Arc(LipZ0, LipR + 0.004f, a, LipTop - 0.009f);
            Box(lip, "Seg", p, new Vector3(2.6f * Mathf.Deg2Rad * (LipR + 0.004f) + 0.0005f, 0.0028f, 0.003f), mLed, Quaternion.Euler(0f, a, 0f));
        }
    }

    // ================================================================== 6. side consoles

    static void BuildConsoles(Transform root, Transform interior)
    {
        const float top = -0.118f;
        foreach (float s in new[] { -1f, 1f })
        {
            string side = s < 0f ? "Left" : "Right";
            Transform c = G(root, side);
            // titanium edge trims along the top, and a cyan light line on the inner face facing the pilot
            Box(c, "TrimInner", new Vector3(s * 0.362f, top + 0.003f, 0f), new Vector3(0.006f, 0.006f, 0.54f), mTitanium);
            Box(c, "TrimOuter", new Vector3(s * 0.514f, top + 0.003f, 0f), new Vector3(0.006f, 0.006f, 0.54f), mTitanium);
            Box(c, "InnerLed", new Vector3(s * 0.3445f, top - 0.022f, 0f), new Vector3(0.002f, 0.003f, 0.5f), mLedSoft);
        }

        // LEFT: throttle scale beside the lever, a working FLOOD LIGHTS button under the other three, placards
        Transform left = root.Find("Left");
        Quaternion flatUpRight = Quaternion.LookRotation(Vector3.down, Vector3.left);   // lying on the top, text along +Z
        Transform gate = G(left, "ThrottleScale");
        Box(gate, "Plate", new Vector3(-0.402f, top + 0.0015f, -0.13f), new Vector3(0.026f, 0.003f, 0.15f), mPanel);
        for (int i = 0; i <= 10; i++)
        {
            float z = -0.195f + i * 0.013f;
            bool major = i % 5 == 0;
            Box(gate, "Tick", new Vector3(-0.408f + (major ? 0f : 0.003f), top + 0.0032f, z), new Vector3(major ? 0.012f : 0.006f, 0.0006f, 0.0014f), major ? mLed : mLedDim);
        }
        var gl = Labels(gate, "Labels", new Vector3(-0.394f, top + 0.0034f, -0.13f), flatUpRight, new Vector2(0.15f, 0.02f));
        gl.Add("THRUST", 0f, -0.0055f, 3.6f, new Color(0.62f, 0.75f, 0.85f));
        gl.Add("0", -0.065f, 0.002f, 3f, SubInstrument.Dim);
        gl.Add("50", 0f, 0.002f, 3f, SubInstrument.Dim);
        gl.Add("100", 0.065f, 0.002f, 3f, SubInstrument.Dim);

        Transform flood = G(left, "FloodLightButton", new Vector3(-0.418f, top, -0.03f), Quaternion.identity);
        Cyl(flood, "Bezel", new Vector3(0f, 0.002f, 0f), 0.024f, 0.004f, mTitanium);
        var btn = Cyl(flood, "Button", new Vector3(0f, 0.008f, 0f), 0.019f, 0.01f, mKnob);
        var pb = btn.AddComponent<CockpitPhysicalButton>();
        pb.action = CockpitPhysicalButton.Action.Floodlights;
        pb.lampMaterial = mLamp;
        pb.illuminatedCap = mLamp != null;
        Labels(flood, "Label", new Vector3(-0.034f, 0.0025f, 0f), flatUpRight, new Vector2(0.06f, 0.02f))
            .Add("FLOOD", 0f, 0f, 4.4f, new Color(0.62f, 0.75f, 0.85f));

        // RIGHT: placards beside the joystick
        Transform right = root.Find("Right");
        Box(right, "StickPlate", new Vector3(0.42f, top + 0.0012f, 0.16f), new Vector3(0.15f, 0.0024f, 0.15f), mPanel);
        Frame(G(right, "StickPlateTrim", new Vector3(0.42f, top + 0.0026f, 0.16f), Quaternion.Euler(90f, 0f, 0f)), "Trim",
              new Vector2(0.15f, 0.15f), 0.003f, 0f, 0f, 0.0015f, mTitanium);
        var rl = Labels(right, "StickLabels", new Vector3(0.42f, top + 0.0028f, 0.16f), Quaternion.LookRotation(Vector3.down, Vector3.forward), new Vector2(0.15f, 0.15f));
        rl.Add("HELM", 0f, -0.064f, 4.2f, new Color(0.62f, 0.75f, 0.85f));
        rl.Add("FWD", 0f, 0.066f, 3f, SubInstrument.Dim);
        rl.Add("PORT", -0.06f, 0f, 3f, SubInstrument.Dim);
        rl.Add("STBD", 0.06f, 0f, 3f, SubInstrument.Dim);
    }

    // ================================================================== 7. overhead panel

    static void BuildOverhead(Transform root, float worldPerMetre)
    {
        // hangs under the cabin ceiling above the seat, tilted to face the pilot
        Vector3 centre = new Vector3(0f, 1.045f, 0.0f);
        Vector3 n = (Eye - centre).normalized;
        Vector3 fwd = Vector3.ProjectOnPlane(Vector3.back, n).normalized;   // panel "up" = towards the pilot (reads correctly looking up)
        Transform p = G(root, "Panel", centre, Quaternion.LookRotation(-n, fwd));
        // inside: x right, y towards the pilot (aft), -z down towards the pilot's eyes
        Box(p, "Housing", new Vector3(0f, 0f, 0.04f), new Vector3(0.34f, 0.28f, 0.08f), mHousing, null, true);
        Box(p, "Plate", new Vector3(0f, 0f, -0.003f), new Vector3(0.33f, 0.27f, 0.006f), mPanel);
        Frame(p, "Trim", new Vector2(0.344f, 0.284f), 0.004f, 0f, -0.001f, 0.012f, mTitanium);

        // life support display
        Box(p, "DisplayBezel", new Vector3(0f, -0.045f, -0.008f), new Vector3(0.172f, 0.104f, 0.01f), mBezel);
        Frame(p, "DisplayTrim", new Vector2(0.176f, 0.108f), 0.0018f, -0.045f, -0.0125f, 0.002f, mTitanium);
        var dispT = G(p, "LifeSupportDisplay", new Vector3(0f, -0.045f, -0.0136f), Quaternion.identity);
        var disp = dispT.gameObject.AddComponent<SubEnvironmentDisplay>();
        disp.size = new Vector2(0.156f, 0.088f);
        disp.refreshInterval = 0.5f;

        var lab = Labels(p, "Labels", new Vector3(0f, 0f, -0.0065f), Quaternion.identity, new Vector2(0.33f, 0.27f));
        Color placard = new Color(0.62f, 0.75f, 0.85f);

        // bus switches either side of the display (cabin electrics: set dressing, no gameplay function)
        string[] l = { "MAIN BUS", "AUX BUS", "AVIONICS" }, r = { "COMMS", "CAM REC", "HEATER" };
        for (int i = 0; i < 3; i++)
        {
            float y = -0.012f - i * 0.034f;
            Toggle(p, l[i], new Vector3(-0.135f, y, 0f));
            Toggle(p, r[i], new Vector3(0.135f, y, 0f));
            lab.Add(l[i], -0.135f, y - 0.016f, 2.8f, placard);
            lab.Add(r[i], 0.135f, y - 0.016f, 2.8f, placard);
        }
        // circuit breakers at the back edge (towards the pilot)
        for (int row = 0; row < 2; row++)
        for (int i = 0; i < 9; i++)
            Cyl(p, "Breaker", new Vector3(-0.124f + i * 0.031f, 0.072f + row * 0.03f, -0.009f), 0.0055f, 0.012f, mRubber, OutOfPanel);
        lab.Add("CIRCUIT BREAKERS", 0f, 0.048f, 3.2f, SubInstrument.Dim);
        lab.Add("SONAR  NAV  LIGHTS  THRUST  O2  SCRUB  COMMS  CAM  AUX", 0f, 0.122f, 2.1f, SubInstrument.Dim);

        // dome light at the window end, lighting the dashboard
        Cyl(p, "DomeLens", new Vector3(0f, -0.118f, -0.004f), 0.018f, 0.008f, mDome, OutOfPanel);
        Frame(p, "DomeTrim", new Vector2(0.06f, 0.012f), 0.002f, -0.118f, -0.003f, 0.004f, mTitanium);
    }

    static void Toggle(Transform parent, string name, Vector3 at)
    {
        Transform t = G(parent, "Switch_" + name, at, Quaternion.identity);
        Cyl(t, "Nut", new Vector3(0f, 0f, -0.007f), 0.006f, 0.005f, mTitanium, OutOfPanel);
        Cyl(t, "Lever", new Vector3(0f, 0.0034f, -0.0142f), 0.002f, 0.016f, mTitanium, Quaternion.Euler(-65f, 0f, 0f));
        Cyl(t, "Led", new Vector3(0.012f, 0f, -0.006f), 0.0018f, 0.002f, mPowerLed, OutOfPanel);
    }

    // ================================================================== 8. lights

    static void BuildLights(Transform root, float s)
    {
        // soft white flood from the overhead dome light onto the dashboard (makes panels and labels readable)
        var dash = G(root, "DashboardFlood", new Vector3(0f, 1.0f, 0.08f), Quaternion.LookRotation(new Vector3(0f, -0.25f, 0.55f) - new Vector3(0f, 1.0f, 0.08f)));
        var l = dash.gameObject.AddComponent<Light>();
        l.type = LightType.Spot;
        l.color = new Color(0.86f, 0.93f, 1f);
        l.spotAngle = 95f;
        l.innerSpotAngle = 45f;
        l.range = 2.0f * s;
        l.intensity = 1.1f;
        l.shadows = LightShadows.None;

        // cyan glows over both consoles
        foreach (float x in new[] { -0.44f, 0.44f })
        {
            var g = G(root, x < 0 ? "ConsoleGlow_Left" : "ConsoleGlow_Right", new Vector3(x, 0.08f, 0.02f), Quaternion.identity);
            var pl = g.gameObject.AddComponent<Light>();
            pl.type = LightType.Point;
            pl.color = new Color(0.35f, 0.8f, 1f);
            pl.range = 0.45f * s;
            pl.intensity = 0.55f;
            pl.shadows = LightShadows.None;
        }
    }

    // ================================================================== building blocks

    static Transform FindUnder(Transform root, string name)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
        return null;
    }

    static Transform G(Transform parent, string name) => G(parent, name, Vector3.zero, Quaternion.identity);

    static Transform G(Transform parent, string name, Vector3 pos, Quaternion rot)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot;
        go.layer = parent.gameObject.layer;
        return go.transform;
    }

    static GameObject Prim(PrimitiveType type, Transform parent, string name, Vector3 pos, Vector3 scale, Quaternion rot, Material m, bool shadows = false)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot;
        go.transform.localScale = scale;
        go.layer = parent.gameObject.layer;
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        r.lightProbeUsage = LightProbeUsage.BlendProbes;
        return go;
    }

    static GameObject Box(Transform p, string n, Vector3 c, Vector3 size, Material m, Quaternion? rot = null, bool shadows = false) =>
        Prim(PrimitiveType.Cube, p, n, c, size, rot ?? Quaternion.identity, m, shadows);

    /// <summary>Cylinder of radius r and length h along its own Y axis (rotate with rot).</summary>
    static GameObject Cyl(Transform p, string n, Vector3 c, float r, float h, Material m, Quaternion? rot = null) =>
        Prim(PrimitiveType.Cylinder, p, n, c, new Vector3(r * 2f, h * 0.5f, r * 2f), rot ?? Quaternion.identity, m);

    /// <summary>Points a panel-face child out of the panel (towards the pilot = local -Z).</summary>
    static readonly Quaternion OutOfPanel = Quaternion.Euler(90f, 0f, 0f);

    static HeliLabels Labels(Transform parent, string name, Vector3 pos, Quaternion rot, Vector2 area)
    {
        var t = G(parent, name, pos, rot);
        var l = t.gameObject.AddComponent<HeliLabels>();
        l.area = area;
        return l;
    }
}
