using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Tools > Intro > Research Helicopter > Build Details
/// Turns the AW109 into a marine research expedition helicopter WITHOUT replacing it: everything is added as child
/// objects under the helicopter model (in one group called "ResearchUpgrade"), plus a white / navy paint scheme
/// applied to the model's own parts (remembered, so "Remove Details" puts the original materials back).
///
/// Positions are written in metres of the real helicopter, measured in the "ResearchUpgrade" group:
///   X = right (the pilot sits in the right seat), Y = up (0 = bottom of the wheels), Z = forward (towards the nose),
///   origin under the main rotor. The numbers came from measuring the AW109 mesh itself (panel face, console, roof,
///   hull sides), so parts sit on the real surfaces.
/// </summary>
public static class ResearchHelicopterBuilder
{
    const string Folder = "Assets/Helicopter/ResearchUpgrade";
    const string MatFolder = Folder + "/Materials";
    const string MeshFolder = Folder + "/Meshes";
    const string UpgradeName = "ResearchUpgrade";
    const string HubName = "ResearchRotorHub";
    const string ModelNode = "Agusta Westland AW109.obj.cleaner.materialmerger.gles";
    static readonly Quaternion FrameRotation = new Quaternion(0.5f, 0.5f, 0.5f, 0.5f);   // model axes -> X right, Y up, Z nose
    const float PanelTilt = 17.95f;   // the AW109 instrument panel face leans back by this much

    // ------------------------------------------------------------------ materials
    static Material mHull, mNavy, mOrange, mFacia, mBezel, mKnob, mMetal, mChrome, mRubber, mSeat, mTrim, mScreenGlass,
                    mRed, mRedGlow, mGreenGlow, mWhiteGlow, mAmberGlow, mRedLens, mGreenLens, mClearLens, mCaseGrey,
                    mCaseWhite, mYellow, mRaftOrange, mFirstAid, mLivery, mLiveryOrange, mSearchGlow, mGuardRed;

    [MenuItem("Tools/Intro/Research Helicopter/Build Details", false, 20)]
    static void BuildMenu()
    {
        if (EditorApplication.isPlaying) { Dialog("Stop Play mode first, then run this again."); return; }
        var flight = Object.FindFirstObjectByType<HeliFlight>();
        if (!flight || !flight.visual) { Dialog("Couldn't find the Helicopter (HeliFlight with its Visual set) in the open scene."); return; }
        Build(flight);
    }

    [MenuItem("Tools/Intro/Research Helicopter/Remove Details", false, 21)]
    static void RemoveMenu()
    {
        if (EditorApplication.isPlaying) { Dialog("Stop Play mode first, then run this again."); return; }
        var flight = Object.FindFirstObjectByType<HeliFlight>();
        if (!flight || !flight.visual) { Dialog("Couldn't find the Helicopter in the open scene."); return; }
        if (!Remove(flight.visual)) Dialog("There were no research details to remove.");
        else
        {
            EditorSceneManager.MarkSceneDirty(flight.gameObject.scene);
            Dialog("Removed the research details and put the original materials back. Press Ctrl+S to save.");
        }
    }

    static void Dialog(string msg) => EditorUtility.DisplayDialog("Research Helicopter", msg, "OK");

    static bool Remove(Transform model)
    {
        bool any = false;
        var old = model.Find(UpgradeName);
        if (old)
        {
            var info = old.GetComponent<ResearchUpgradeInfo>();
            if (info)
            {
                foreach (var s in info.swaps) if (s != null && s.renderer) Undo.RecordObject(s.renderer, "Restore helicopter materials");
                info.RestoreMaterials();
            }
            Undo.DestroyObjectImmediate(old.gameObject);
            any = true;
        }
        foreach (var t in model.GetComponentsInChildren<Transform>(true).Where(t => t.name == HubName).ToArray())
        {
            Undo.DestroyObjectImmediate(t.gameObject);
            any = true;
        }
        return any;
    }

    static void Build(HeliFlight flight)
    {
        Transform model = flight.visual;
        Undo.SetCurrentGroupName("Build research helicopter details");
        int group = Undo.GetCurrentGroup();
        Remove(model);
        MakeMaterials();

        // the frame: metres of the real helicopter, X right / Y up / Z nose, origin under the rotor at wheel level
        var frameGo = new GameObject(UpgradeName);
        Undo.RegisterCreatedObjectUndo(frameGo, "Build research helicopter details");
        Transform frame = frameGo.transform;
        frame.SetParent(model, false);
        frameGo.layer = model.gameObject.layer;
        Transform node = model.Find(ModelNode);
        Vector3 nodePos = node ? node.localPosition : new Vector3(0.0501715f, -0.0498947f, -0.00017346f);
        frame.localPosition = nodePos + new Vector3(-0.0499f, 0.0499f, 0f);
        frame.localRotation = FrameRotation;
        frame.localScale = Vector3.one * 0.01f;

        var info = frameGo.AddComponent<ResearchUpgradeInfo>();
        frameGo.AddComponent<HeliAvionics>();
        float worldPerMetre = frame.lossyScale.x;

        PaintModel(model, info);

        BuildInstrumentPanel(G(frame, "Cockpit"));
        Transform cockpit = frame.Find("Cockpit");
        BuildCenterConsole(cockpit);
        BuildOverhead(cockpit);
        BuildControlsAndSafety(cockpit, worldPerMetre);
        BuildCabin(G(frame, "Cabin"));
        Transform exterior = G(frame, "Exterior");
        BuildLivery(exterior);
        BuildExteriorLights(exterior, worldPerMetre);
        BuildAntennasAndPanels(exterior);
        BuildMarkings(exterior);
        BuildRotorHub(model);

        SetLayerRecursive(frameGo, model.gameObject.layer);
        // the screens and labels drew themselves when they were added, before their settings were filled in: redraw
        foreach (var d in frameGo.GetComponentsInChildren<HeliDisplay>(true)) d.Rebuild();
        foreach (var l in frameGo.GetComponentsInChildren<HeliLabels>(true)) l.Rebuild();
        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(model.gameObject.scene);
        Selection.activeGameObject = frameGo;
        EditorGUIUtility.PingObject(frameGo);
        string shots = Capture(flight, false);

        Dialog("Preview pictures (cockpit and outside) were saved to:\n" + shots + "\n\n" +"Research helicopter details built.\n\n" +
               "Everything new is under:  Helicopter > " + model.name + " > ResearchUpgrade\n" +
               "(Cockpit, Cabin, Exterior). The rotor hub cap is under MainRotor > ResearchRotorHub.\n\n" +
               "Press Ctrl+S to save the scene. To undo it all: Ctrl+Z, or Tools > Intro > Research Helicopter > Remove Details.");
    }

    // ================================================================== materials

    static void MakeMaterials()
    {
        if (!AssetDatabase.IsValidFolder(MatFolder)) AssetDatabase.CreateFolder(Folder, "Materials");
        mHull = Mat("Hull_White", new Color(0.92f, 0.93f, 0.94f), 0.78f, 0.15f);
        mNavy = Mat("Paint_Navy", new Color(0.05f, 0.09f, 0.18f), 0.72f, 0.2f);
        mOrange = Mat("Paint_SignalOrange", new Color(0.95f, 0.42f, 0.08f), 0.65f, 0.1f);
        mLivery = Mat("Livery_Navy", new Color(0.05f, 0.09f, 0.18f), 0.72f, 0.2f, null, true);
        mLiveryOrange = Mat("Livery_Orange", new Color(0.95f, 0.42f, 0.08f), 0.65f, 0.1f, null, true);
        mFacia = Mat("Cockpit_Facia", new Color(0.075f, 0.085f, 0.1f), 0.32f, 0.1f);
        mBezel = Mat("Cockpit_Bezel", new Color(0.03f, 0.032f, 0.036f), 0.55f, 0.2f);
        mKnob = Mat("Cockpit_Knob", new Color(0.12f, 0.12f, 0.13f), 0.45f, 0.3f);
        mMetal = Mat("Metal_Satin", new Color(0.55f, 0.57f, 0.6f), 0.6f, 0.85f);
        mChrome = Mat("Metal_Chrome", new Color(0.8f, 0.82f, 0.85f), 0.9f, 1f);
        mRubber = Mat("Rubber_Black", new Color(0.035f, 0.035f, 0.04f), 0.2f, 0f);
        mSeat = Mat("Seat_NavyLeather", new Color(0.07f, 0.1f, 0.16f), 0.45f, 0f);
        mTrim = Mat("Cabin_Trim", new Color(0.36f, 0.38f, 0.41f), 0.35f, 0.05f);
        mScreenGlass = Mat("Screen_Glass", new Color(0.01f, 0.012f, 0.016f), 0.95f, 0f);
        mRed = Mat("Paint_EmergencyRed", new Color(0.75f, 0.06f, 0.05f), 0.6f, 0.1f);
        mGuardRed = Mat("Guard_Red", new Color(0.7f, 0.08f, 0.06f), 0.7f, 0f);
        mYellow = Mat("Latch_Yellow", new Color(0.95f, 0.75f, 0.1f), 0.5f, 0.1f);
        mCaseGrey = Mat("Case_Grey", new Color(0.18f, 0.19f, 0.2f), 0.35f, 0f);
        mCaseWhite = Mat("Case_White", new Color(0.85f, 0.86f, 0.86f), 0.4f, 0f);
        mRaftOrange = Mat("LifeRaft_Orange", new Color(0.95f, 0.38f, 0.05f), 0.3f, 0f);
        mFirstAid = Mat("FirstAid_Green", new Color(0.05f, 0.45f, 0.2f), 0.45f, 0f);
        mRedLens = Mat("Lens_Red", new Color(0.5f, 0.02f, 0.02f), 0.95f, 0f, new Color(1.2f, 0.05f, 0.04f));
        mGreenLens = Mat("Lens_Green", new Color(0.02f, 0.4f, 0.1f), 0.95f, 0f, new Color(0.05f, 1.2f, 0.25f));
        mClearLens = Mat("Lens_Clear", new Color(0.75f, 0.78f, 0.8f), 0.95f, 0f, new Color(0.8f, 0.8f, 0.75f));
        mRedGlow = Mat("Glow_RedBeacon", new Color(1f, 0.1f, 0.08f), 0.5f, 0f, new Color(6f, 0.3f, 0.2f));
        mGreenGlow = Mat("Glow_Green", new Color(0.2f, 1f, 0.4f), 0.5f, 0f, new Color(0.2f, 1.6f, 0.5f));
        mWhiteGlow = Mat("Glow_Strobe", Color.white, 0.5f, 0f, new Color(8f, 8f, 8f));
        mAmberGlow = Mat("Glow_Amber", new Color(1f, 0.7f, 0.2f), 0.5f, 0f, new Color(1.5f, 0.9f, 0.2f));
        mSearchGlow = Mat("Glow_Searchlight", new Color(1f, 0.97f, 0.9f), 0.5f, 0f, new Color(10f, 9.5f, 8.5f));
        AssetDatabase.SaveAssets();
    }

    static Material Mat(string name, Color c, float smooth, float metal, Color? emission = null, bool doubleSided = false)
    {
        string path = MatFolder + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        if (!m)
        {
            m = new Material(lit) { name = name };
            AssetDatabase.CreateAsset(m, path);
        }
        else if (m.shader != lit) m.shader = lit;
        m.SetColor("_BaseColor", c);
        m.SetColor("_Color", c);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Glossiness", smooth);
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
        m.SetFloat("_Cull", doubleSided ? 0f : 2f);
        m.doubleSidedGI = doubleSided;
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>White hull, navy wheel sponsons, navy leather seats, charcoal panels, lighter cabin trim.</summary>
    static void PaintModel(Transform model, ResearchUpgradeInfo info)
    {
        var plan = new Dictionary<string, Material>
        {
            { "GeometryNode_86_0", mHull }, { "GeometryNode_86_1", mHull },          // fuselage skin
            { "GeometryNode_74_0", mNavy }, { "GeometryNode_74_1", mNavy },          // wheel sponsons
            { "GeometryNode_40_0", mSeat }, { "GeometryNode_40_1", mSeat },          // seats
            { "GeometryNode_52_0", mFacia }, { "GeometryNode_52_1", mFacia },        // instrument panel slab
            { "GeometryNode_64", mFacia },                                           // centre console
            { "GeometryNode_118_0", mTrim }, { "GeometryNode_118_1", mTrim },        // cabin side trim
            { "GeometryNode_130_0", mTrim }, { "GeometryNode_130_1", mTrim },        // cabin floor / frames / gear legs
        };
        foreach (var r in model.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (!plan.TryGetValue(r.name, out Material m)) continue;
            Undo.RecordObject(r, "Paint helicopter");
            info.swaps.Add(new ResearchUpgradeInfo.MaterialSwap { renderer = r, original = r.sharedMaterials });
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++) mats[i] = m;
            r.sharedMaterials = mats;
        }
    }

    // ================================================================== building blocks

    static Transform G(Transform parent, string name) => G(parent, name, Vector3.zero, Quaternion.identity);

    static Transform G(Transform parent, string name, Vector3 pos, Quaternion rot)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot;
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
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        r.lightProbeUsage = LightProbeUsage.BlendProbes;
        return go;
    }

    static GameObject Box(Transform p, string n, Vector3 c, Vector3 size, Material m, Quaternion? rot = null, bool shadows = false) =>
        Prim(PrimitiveType.Cube, p, n, c, size, rot ?? Quaternion.identity, m, shadows);

    /// <summary>Cylinder of radius r and length h along its own Y axis (rotate with rot).</summary>
    static GameObject Cyl(Transform p, string n, Vector3 c, float r, float h, Material m, Quaternion? rot = null, bool shadows = false) =>
        Prim(PrimitiveType.Cylinder, p, n, c, new Vector3(r * 2f, h * 0.5f, r * 2f), rot ?? Quaternion.identity, m, shadows);

    static GameObject Ball(Transform p, string n, Vector3 c, Vector3 diameters, Material m, Quaternion? rot = null) =>
        Prim(PrimitiveType.Sphere, p, n, c, diameters, rot ?? Quaternion.identity, m);

    static GameObject Pill(Transform p, string n, Vector3 c, float r, float length, Material m, Quaternion? rot = null, bool shadows = false) =>
        Prim(PrimitiveType.Capsule, p, n, c, new Vector3(r * 2f, length * 0.5f, r * 2f), rot ?? Quaternion.identity, m, shadows);

    /// <summary>Points a panel-face child out of the panel (towards the pilot = local -Z).</summary>
    static readonly Quaternion OutOfPanel = Quaternion.Euler(90f, 0f, 0f);

    static HeliDisplay Disp(Transform parent, string name, Vector3 pos, Quaternion rot, HeliDisplay.Kind kind, Vector2 size,
                              string title = null, string text = null)
    {
        var t = G(parent, name, pos, rot);
        var d = t.gameObject.AddComponent<HeliDisplay>();
        d.kind = kind;
        d.size = size;
        if (title != null) d.title = title;
        if (text != null) d.text = text;
        return d;
    }

    static HeliLabels Labels(Transform parent, string name, Vector3 pos, Quaternion rot, Vector2 area)
    {
        var t = G(parent, name, pos, rot);
        var l = t.gameObject.AddComponent<HeliLabels>();
        l.area = area;
        return l;
    }

    /// <summary>Rotation for something lying on a surface with normal n: its -Z faces out of the surface, its Y points along 'up'.</summary>
    static Quaternion OnSurface(Vector3 n, Vector3 up) => Quaternion.LookRotation(-n.normalized, up);

    static void SetLayerRecursive(GameObject go, int layer)
    {
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
    }

    // ================================================================== 1. instrument panel

    static void BuildInstrumentPanel(Transform cockpit)
    {
        // Lies on the AW109's own panel face: bottom edge at Y 1.015 / Z 2.837, leaning back 17.95 degrees.
        // Inside: x = across (right +), y = up the panel face from its bottom edge, z = towards the pilot is NEGATIVE.
        Transform panel = G(cockpit, "InstrumentPanel", new Vector3(0f, 1.015f, 2.837f), Quaternion.Euler(PanelTilt, 0f, 0f));

        // facia plates following the panel's arched top edge
        Transform facia = G(panel, "Facia");
        Box(facia, "Main", new Vector3(0f, 0.158f, -0.003f), new Vector3(1.2f, 0.316f, 0.006f), mFacia);
        Box(facia, "CentreUpper", new Vector3(0f, 0.413f, -0.003f), new Vector3(0.27f, 0.194f, 0.006f), mFacia);
        for (int s = -1; s <= 1; s += 2)
        {
            Box(facia, s > 0 ? "RightUpper" : "LeftUpper", new Vector3(s * 0.275f, 0.378f, -0.003f), new Vector3(0.28f, 0.124f, 0.006f), mFacia);
            Box(facia, s > 0 ? "RightOuter" : "LeftOuter", new Vector3(s * 0.4675f, 0.351f, -0.003f), new Vector3(0.105f, 0.07f, 0.006f), mFacia);
        }

        // main displays: pilot (right) PFD + navigation, co-pilot (left) PFD + research mission, engine page in the middle
        Vector2 big = new Vector2(0.165f, 0.2f), bigBezel = new Vector2(0.19f, 0.228f);
        Transform displays = G(panel, "Displays");
        Display(displays, "PFD_Pilot", new Vector2(0.43f, 0.165f), big, bigBezel, HeliDisplay.Kind.PrimaryFlight);
        Display(displays, "NAV_Pilot", new Vector2(0.235f, 0.165f), big, bigBezel, HeliDisplay.Kind.NavigationMap);
        Display(displays, "PFD_CoPilot", new Vector2(-0.43f, 0.165f), big, bigBezel, HeliDisplay.Kind.PrimaryFlight);
        Display(displays, "MISSION_CoPilot", new Vector2(-0.235f, 0.165f), big, bigBezel, HeliDisplay.Kind.ResearchMission);
        Display(displays, "EICAS_Centre", new Vector2(0f, 0.172f), new Vector2(0.226f, 0.178f), new Vector2(0.25f, 0.2f), HeliDisplay.Kind.EngineFuel);

        // soft keys under each big display, and a rotary knob each side
        Transform keys = G(panel, "BezelKeys");
        foreach (float cx in new[] { 0.43f, 0.235f, -0.43f, -0.235f })
        {
            for (int i = 0; i < 5; i++)
                Box(keys, "Key", new Vector3(cx - 0.068f + i * 0.034f, 0.034f, -0.009f), new Vector3(0.026f, 0.013f, 0.007f), mKnob);
            Cyl(keys, "Knob", new Vector3(cx - 0.083f, 0.012f, -0.012f), 0.008f, 0.014f, mKnob, OutOfPanel);
            Cyl(keys, "Knob", new Vector3(cx + 0.083f, 0.012f, -0.012f), 0.008f, 0.014f, mKnob, OutOfPanel);
        }
        Cyl(keys, "PanelDimmer", new Vector3(-0.05f, 0.04f, -0.012f), 0.01f, 0.016f, mKnob, OutOfPanel);
        Cyl(keys, "DisplayDimmer", new Vector3(0.05f, 0.04f, -0.012f), 0.01f, 0.016f, mKnob, OutOfPanel);

        // standby instruments (backup airspeed, attitude, altimeter) and the caution/advisory lights
        Transform stby = G(panel, "StandbyInstruments");
        StandbyGauge(stby, "Standby_Airspeed", -0.085f, HeliDisplay.Kind.StandbyAirspeed);
        StandbyGauge(stby, "Standby_Attitude", 0f, HeliDisplay.Kind.StandbyAttitude);
        StandbyGauge(stby, "Standby_Altimeter", 0.085f, HeliDisplay.Kind.StandbyAltimeter);
        Box(stby, "AnnunciatorBezel", new Vector3(0f, 0.462f, -0.007f), new Vector3(0.25f, 0.058f, 0.008f), mBezel);
        Disp(stby, "Annunciator_Panel", new Vector3(0f, 0.462f, -0.0115f), Quaternion.identity, HeliDisplay.Kind.Annunciators, new Vector2(0.24f, 0.048f));

        // master warning / caution push-buttons in front of each pilot
        Transform warn = G(panel, "WarningLights");
        for (int s = -1; s <= 1; s += 2)
        {
            Box(warn, "MasterBezel", new Vector3(s * 0.21f, 0.375f, -0.007f), new Vector3(0.085f, 0.042f, 0.008f), mBezel);
            Disp(warn, s > 0 ? "MasterWarning_Pilot" : "MasterWarning_CoPilot", new Vector3(s * 0.21f, 0.375f, -0.0115f), Quaternion.identity,
                   HeliDisplay.Kind.MasterWarning, new Vector2(0.075f, 0.032f));
        }

        // autopilot (AFCS) buttons, pilot side
        Transform afcs = G(panel, "AutopilotButtons");
        string[] modes = { "AP1", "AP2", "HDG", "ALT" };
        var afcsLabels = Labels(afcs, "AFCS_Labels", new Vector3(0.345f, 0.375f, -0.0145f), Quaternion.identity, new Vector2(0.14f, 0.05f));
        for (int i = 0; i < 4; i++)
        {
            float x = 0.3f + i * 0.03f;
            Box(afcs, "Btn_" + modes[i], new Vector3(x, 0.372f, -0.009f), new Vector3(0.025f, 0.02f, 0.008f), mKnob);
            afcsLabels.Add(modes[i], x - 0.345f, -0.003f, 4.2f, i < 2 ? HeliUI.Green : HeliUI.Placard);
        }

        // emergency float arming and ELT (emergency locator) guarded switches, co-pilot side: over-water operations
        Transform emer = G(panel, "EmergencySwitches");
        GuardedSwitch(emer, "FloatArm", new Vector3(-0.33f, 0.372f, 0f));
        GuardedSwitch(emer, "FloatDeploy", new Vector3(-0.30f, 0.372f, 0f));
        GuardedSwitch(emer, "ELT", new Vector3(-0.37f, 0.372f, 0f));

        // painted labels on the facia
        var lab = Labels(panel, "Panel_Labels", new Vector3(0f, 0.26f, -0.0065f), Quaternion.identity, new Vector2(1.2f, 0.52f));
        float y0 = -0.26f;   // label positions are measured from the centre of the label area
        lab.Add("STBY INSTRUMENTS", 0f, 0.42f + y0, 4.5f, HeliUI.Dim);
        lab.Add("AFCS", 0.345f, 0.405f + y0, 4.5f);
        lab.Add("ARM   DEPLOY   ELT", -0.333f, 0.405f + y0, 4f, new Color(1f, 0.55f, 0.45f));
        lab.Add("EMER FLOATS", -0.315f, 0.345f + y0, 3.6f, new Color(1f, 0.55f, 0.45f));
        lab.Add("PANEL", -0.05f, 0.018f + y0, 3.6f, HeliUI.Dim);
        lab.Add("DISPLAY", 0.05f, 0.018f + y0, 3.6f, HeliUI.Dim);
        lab.Add("PILOT", 0.52f, 0.29f + y0, 4f, HeliUI.Dim);
        lab.Add("CO-PILOT", -0.52f, 0.29f + y0, 4f, HeliUI.Dim);

        // whiskey compass on the centre windshield post
        Transform comp = G(cockpit, "StandbyCompass");
        Box(comp, "Housing", new Vector3(0f, 1.645f, 2.875f), new Vector3(0.085f, 0.05f, 0.055f), mBezel);
        Cyl(comp, "Stem", new Vector3(0f, 1.678f, 2.885f), 0.007f, 0.03f, mMetal);
        Disp(comp, "Compass_Card", new Vector3(0f, 1.645f, 2.8465f), Quaternion.identity, HeliDisplay.Kind.Compass, new Vector2(0.07f, 0.032f));
    }

    static void Display(Transform parent, string name, Vector2 centre, Vector2 screen, Vector2 bezel, HeliDisplay.Kind kind)
    {
        Transform unit = G(parent, name, new Vector3(centre.x, centre.y, 0f), Quaternion.identity);
        Box(unit, "Bezel", new Vector3(0f, 0f, -0.012f), new Vector3(bezel.x, bezel.y, 0.012f), mBezel);
        Box(unit, "Glass", new Vector3(0f, 0f, -0.0181f), new Vector3(screen.x + 0.004f, screen.y + 0.004f, 0.0004f), mScreenGlass);
        Disp(unit, "Screen", new Vector3(0f, 0f, -0.0186f), Quaternion.identity, kind, screen);
    }

    static void StandbyGauge(Transform parent, string name, float x, HeliDisplay.Kind kind)
    {
        Transform unit = G(parent, name, new Vector3(x, 0.37f, 0f), Quaternion.identity);
        Cyl(unit, "Bezel", new Vector3(0f, 0f, -0.008f), 0.04f, 0.01f, mBezel, OutOfPanel);
        Disp(unit, "Face", new Vector3(0f, 0f, -0.0135f), Quaternion.identity, kind, new Vector2(0.072f, 0.072f));
    }

    static void GuardedSwitch(Transform parent, string name, Vector3 at)
    {
        Transform unit = G(parent, name, at, Quaternion.identity);
        Cyl(unit, "Base", new Vector3(0f, 0f, -0.007f), 0.007f, 0.006f, mMetal, OutOfPanel);
        Cyl(unit, "Lever", new Vector3(0f, -0.004f, -0.014f), 0.0025f, 0.016f, mChrome, Quaternion.Euler(60f, 0f, 0f));
        Box(unit, "RedGuard", new Vector3(0f, 0f, -0.016f), new Vector3(0.02f, 0.03f, 0.018f), mGuardRed);
    }

    // ================================================================== 2. centre console (radios, research comms, mission computer)

    static void BuildCenterConsole(Transform cockpit)
    {
        // The AW109 console top is flat at Y 1.015 from Z 2.36 to 2.84 (0.27 m wide), then slopes down towards the seats.
        Transform con = G(cockpit, "CenterConsole");
        Quaternion faceUp = Quaternion.Euler(90f, 0f, 0f);          // screens lying on top, reading towards the nose
        const float top = 1.015f;

        // Audio control panel
        Transform audio = ConsoleModule(con, "AudioPanel", 2.783f, 0.085f);
        string[] chans = { "COM1", "COM2", "VHF-FM", "SAT", "ICS", "PA" };
        var audioLab = Labels(audio, "Labels", new Vector3(0f, top + 0.0145f, 2.783f), faceUp, new Vector2(0.25f, 0.085f));
        for (int i = 0; i < 6; i++)
        {
            float x = -0.1f + i * 0.04f;
            Box(audio, "Btn_" + chans[i], new Vector3(x, top + 0.0115f, 2.79f), new Vector3(0.03f, 0.007f, 0.018f), i < 2 || i == 3 ? mAmberGlow : mKnob);
            audioLab.Add(chans[i], x, -0.025f, 4.2f);
        }
        audioLab.Add("AUDIO", -0.085f, 0.032f, 4.5f, HeliUI.Dim);

        // COM radio
        Transform com = ConsoleModule(con, "COM_Radio", 2.683f, 0.09f);
        Disp(com, "LCD", new Vector3(-0.03f, top + 0.0095f, 2.683f), faceUp, HeliDisplay.Kind.Readout, new Vector2(0.15f, 0.05f),
               "COM 1", "118.300  ACT\n*121.500  SBY");
        DualKnob(com, new Vector3(0.085f, top, 2.683f));
        Labels(com, "Label", new Vector3(0f, top + 0.0095f, 2.683f), faceUp, new Vector2(0.25f, 0.09f)).Add("VHF COM", -0.03f, -0.036f, 4f, HeliUI.Dim);

        // Marine VHF / research network radio (talks to the research vessel and Mana One)
        Transform marine = ConsoleModule(con, "MarineVHF_ResearchNet", 2.583f, 0.09f);
        Disp(marine, "LCD", new Vector3(-0.03f, top + 0.0095f, 2.583f), faceUp, HeliDisplay.Kind.Readout, new Vector2(0.15f, 0.055f),
               "MARINE VHF-FM", "*CH 16   156.800\n+RESEARCH NET 2");
        DualKnob(marine, new Vector3(0.085f, top, 2.59f));
        Box(marine, "DSC_Distress", new Vector3(0.085f, top + 0.0115f, 2.553f), new Vector3(0.026f, 0.007f, 0.016f), mGuardRed);
        var mLab = Labels(marine, "Label", new Vector3(0f, top + 0.0095f, 2.583f), faceUp, new Vector2(0.25f, 0.09f));
        mLab.Add("MARINE / RESEARCH NET", -0.03f, -0.038f, 3.8f, HeliUI.Dim);
        mLab.Add("DISTRESS", 0.085f, -0.04f, 3.2f, new Color(1f, 0.5f, 0.4f));

        // Transponder
        Transform xpdr = ConsoleModule(con, "Transponder", 2.495f, 0.07f);
        Disp(xpdr, "LCD", new Vector3(-0.04f, top + 0.0095f, 2.495f), faceUp, HeliDisplay.Kind.Readout, new Vector2(0.12f, 0.04f),
               "XPDR", "7000  ALT");
        for (int i = 0; i < 3; i++) Cyl(xpdr, "Knob", new Vector3(0.05f + i * 0.025f, top + 0.016f, 2.495f), 0.008f, 0.012f, mKnob);

        // Satellite communication
        Transform sat = ConsoleModule(con, "SATCOM_Terminal", 2.415f, 0.07f);
        Disp(sat, "LCD", new Vector3(-0.035f, top + 0.0095f, 2.415f), faceUp, HeliDisplay.Kind.Readout, new Vector2(0.14f, 0.045f),
               "SATCOM  IRIDIUM", "+LINK OK  MANA OPS");
        Box(sat, "CallButton", new Vector3(0.07f, top + 0.0115f, 2.415f), new Vector3(0.028f, 0.007f, 0.02f), mGreenGlow);
        Box(sat, "EndButton", new Vector3(0.1f, top + 0.0115f, 2.415f), new Vector3(0.02f, 0.007f, 0.02f), mKnob);

        // Research mission computer (keyboard unit) on the sloping part of the console
        const float slope = 17.5f;
        Quaternion slopeRot = Quaternion.Euler(-slope, 0f, 0f);
        Vector3 cduCentre = new Vector3(0f, 0.957f, 2.165f);
        Vector3 n = slopeRot * Vector3.up;
        Transform cdu = G(con, "MissionComputer");
        Box(cdu, "Housing", cduCentre + n * 0.005f, new Vector3(0.25f, 0.01f, 0.3f), mBezel, slopeRot);
        Disp(cdu, "CDU", cduCentre + n * 0.0105f, Quaternion.LookRotation(-n, slopeRot * Vector3.forward), HeliDisplay.Kind.MissionComputer,
               new Vector2(0.23f, 0.28f), "RESEARCH MISSION COMPUTER",
               "*ROUTE  HELI BASE > MANA ONE\nWPT 1  MANA ONE    PAD 1\n+SUB DSV-1   READY ON CRANE\nDIVE   SITE A  4000 M\n!WX    WIND 240/12  SEA 3");
    }

    static Transform ConsoleModule(Transform con, string name, float z, float depth)
    {
        Transform m = G(con, name);
        Box(m, "Faceplate", new Vector3(0f, 1.015f + 0.004f, z), new Vector3(0.25f, 0.008f, depth - 0.004f), mFacia);
        return m;
    }

    static void DualKnob(Transform parent, Vector3 baseOnTop)
    {
        Cyl(parent, "KnobOuter", baseOnTop + new Vector3(0f, 0.014f, 0f), 0.014f, 0.01f, mKnob);
        Cyl(parent, "KnobInner", baseOnTop + new Vector3(0f, 0.023f, 0f), 0.009f, 0.01f, mKnob);
    }

    // ================================================================== 3. overhead panel (engine controls, switches, breakers)

    static void BuildOverhead(Transform cockpit)
    {
        // Lies on the underside of the AW109's black roof console (between the two roof windows).
        Vector3 n = new Vector3(0f, -0.953f, -0.302f);           // surface faces down and back, towards the pilots
        Vector3 aft = new Vector3(0f, 0.302f, -0.953f);           // panel "up" (top of the labels) = towards the tail
        Transform oh = G(cockpit, "OverheadPanel", new Vector3(0f, 2.0722f, 2.14f), OnSurface(n, aft));
        // inside: x = right, y = towards the tail, z = towards the pilot is NEGATIVE
        Box(oh, "Plate", new Vector3(0f, 0f, -0.003f), new Vector3(0.3f, 0.42f, 0.006f), mFacia);
        var lab = Labels(oh, "Labels", new Vector3(0f, 0f, -0.0065f), Quaternion.identity, new Vector2(0.3f, 0.42f));

        // engine control levers (throttles) and fuel shut-off valves, at the front of the panel
        for (int e = 0; e < 2; e++)
        {
            float x = e == 0 ? -0.045f : 0.045f;
            Box(oh, "ECL_Slot" + (e + 1), new Vector3(x, -0.16f, -0.0065f), new Vector3(0.016f, 0.085f, 0.002f), mRubber);
            Cyl(oh, "ECL_Lever" + (e + 1), new Vector3(x, -0.145f, -0.03f), 0.005f, 0.05f, mMetal, Quaternion.Euler(90f, 0f, 0f));
            Box(oh, "ECL_Knob" + (e + 1), new Vector3(x, -0.145f, -0.058f), new Vector3(0.032f, 0.022f, 0.016f), mKnob);
            GuardedSwitchOverhead(oh, "FuelShutoff" + (e + 1), new Vector3(e == 0 ? -0.115f : 0.115f, -0.16f, 0f));
            lab.Add("ENG " + (e + 1), x, -0.1f, 4.5f);
            lab.Add("FUEL " + (e + 1) + " SOV", e == 0 ? -0.115f : 0.115f, -0.125f, 3.5f, new Color(1f, 0.55f, 0.45f));
        }
        lab.Add("ENGINE CONTROL", 0f, -0.198f, 4f, HeliUI.Dim);
        lab.Add("OFF  IDLE  FLT", 0f, -0.18f, 3f, HeliUI.Dim);

        // two rows of toggle switches
        string[] row1 = { "BATT", "GEN 1", "GEN 2", "AVIONICS", "PITOT HTR", "FUEL PUMP" };
        string[] row2 = { "NAV LT", "ANTI COLL", "STROBE", "SEARCH LT", "FLOAT ARM", "CABIN LT" };
        for (int i = 0; i < 6; i++)
        {
            float x = -0.125f + i * 0.05f;
            Toggle(oh, row1[i], new Vector3(x, -0.05f, 0f));
            Toggle(oh, row2[i], new Vector3(x, 0.03f, 0f));
            lab.Add(row1[i], x, -0.075f, 3.3f);
            lab.Add(row2[i], x, 0.005f, 3.3f);
        }
        lab.Add("ELECTRICAL", 0f, -0.092f, 3.6f, HeliUI.Dim);
        lab.Add("LIGHTS / SYSTEMS", 0f, 0.058f, 3.6f, HeliUI.Dim);

        // circuit breaker panel at the back
        for (int r = 0; r < 2; r++)
        for (int i = 0; i < 8; i++)
            Cyl(oh, "Breaker", new Vector3(-0.123f + i * 0.035f, 0.115f + r * 0.04f, -0.01f), 0.0055f, 0.012f, mRubber, OutOfPanel);
        lab.Add("CIRCUIT BREAKERS", 0f, 0.192f, 3.6f, HeliUI.Dim);
        lab.Add("AVNX   NAV   COM   SAT   XPDR   FLT   ENG   LT", 0f, 0.095f, 2.6f, HeliUI.Dim);
        lab.Add("FUEL   OIL   XMSN   HYD   ICS   ELT   AFCS  MISC", 0f, 0.135f, 2.6f, HeliUI.Dim);
    }

    static void Toggle(Transform parent, string name, Vector3 at)
    {
        Transform t = G(parent, "Switch_" + name, at, Quaternion.identity);
        Cyl(t, "Nut", new Vector3(0f, 0f, -0.008f), 0.0065f, 0.005f, mMetal, OutOfPanel);
        Cyl(t, "Lever", new Vector3(0f, -0.004f, -0.016f), 0.0022f, 0.017f, mChrome, Quaternion.Euler(65f, 0f, 0f));
    }

    static void GuardedSwitchOverhead(Transform parent, string name, Vector3 at)
    {
        Transform t = G(parent, name, at, Quaternion.identity);
        Cyl(t, "Nut", new Vector3(0f, 0f, -0.008f), 0.007f, 0.005f, mMetal, OutOfPanel);
        Box(t, "RedGuard", new Vector3(0f, 0f, -0.016f), new Vector3(0.022f, 0.032f, 0.018f), mGuardRed);
    }

    // ================================================================== 4. flight controls, seats, safety

    static void BuildControlsAndSafety(Transform cockpit, float worldPerMetre)
    {
        Transform ctl = G(cockpit, "FlightControlDetails");
        // cyclic stick grips (the sticks themselves are the model's): trim hat, trigger and radio button
        for (int s = -1; s <= 1; s += 2)
        {
            string side = s > 0 ? "Pilot" : "CoPilot";
            Vector3 grip = new Vector3(s * 0.396f, 1.49f, 2.255f);
            Cyl(ctl, "Cyclic_TrimHat_" + side, grip + new Vector3(0f, 0.006f, 0.012f), 0.0065f, 0.01f, mKnob);
            Box(ctl, "Cyclic_Trigger_" + side, grip + new Vector3(0f, -0.05f, 0.03f), new Vector3(0.012f, 0.022f, 0.008f), mGuardRed);
            Cyl(ctl, "Cyclic_RadioButton_" + side, grip + new Vector3(-s * 0.017f, -0.015f, 0f), 0.005f, 0.008f, mChrome, Quaternion.Euler(0f, 0f, 90f));
            // collective head (switch box and twist-grip throttle) on the model's collective lever
            Vector3 col = new Vector3(s * 0.775f, 1.249f, 1.49f);
            Cyl(ctl, "Collective_TwistGrip_" + side, col + new Vector3(0f, 0f, 0.0f), 0.022f, 0.07f, mRubber, Quaternion.Euler(90f, 0f, 0f));
            Box(ctl, "Collective_SwitchBox_" + side, col + new Vector3(0f, 0.012f, 0.065f), new Vector3(0.045f, 0.04f, 0.05f), mBezel);
            Cyl(ctl, "Collective_Button_" + side, col + new Vector3(0f, 0.034f, 0.07f), 0.005f, 0.008f, mGuardRed);
        }

        // fire extinguisher between the pilot seats, against the back of the console
        Transform safety = G(cockpit, "SafetyEquipment");
        Cyl(safety, "FireExtinguisher", new Vector3(0f, 0.765f, 1.915f), 0.045f, 0.3f, mRed, null, true);
        Cyl(safety, "FireExtinguisher_Valve", new Vector3(0f, 0.93f, 1.915f), 0.018f, 0.03f, mRubber);
        Box(safety, "FireExtinguisher_Handle", new Vector3(0f, 0.95f, 1.905f), new Vector3(0.012f, 0.008f, 0.06f), mMetal);
        Cyl(safety, "Bracket_Strap", new Vector3(0f, 0.82f, 1.915f), 0.047f, 0.025f, mMetal);

        // soft cockpit flood light so the controls are readable inside the fuselage's shadow
        var lightGo = G(cockpit, "Cockpit_FloodLight", new Vector3(0f, 1.95f, 2.25f), Quaternion.identity).gameObject;
        var flood = lightGo.AddComponent<Light>();
        flood.type = LightType.Point;
        flood.color = new Color(1f, 0.93f, 0.85f);
        flood.range = 1.6f * worldPerMetre;
        flood.intensity = 0.6f;
        flood.shadows = LightShadows.None;
        flood.renderMode = LightRenderMode.Auto;
    }

    // ================================================================== 5. research expedition equipment (cabin)

    static void BuildCabin(Transform cabin)
    {
        Transform eq = G(cabin, "ResearchEquipment");
        // rear bench seat cushions are at Y 0.99; the cabin floor at Y 0.61
        // navy expedition duffel on the right seat
        Pill(eq, "Duffel_Navy", new Vector3(0.48f, 1.1f, -0.08f), 0.1f, 0.44f, mNavy, Quaternion.Euler(0f, 0f, 90f), true);
        Cyl(eq, "Duffel_Strap", new Vector3(0.48f, 1.1f, -0.08f), 0.103f, 0.03f, mOrange, Quaternion.Euler(0f, 0f, 90f));
        Box(eq, "Duffel_Handle", new Vector3(0.48f, 1.2f, -0.08f), new Vector3(0.12f, 0.012f, 0.025f), mRubber);

        // life raft valise on the left seat
        Box(eq, "LifeRaft", new Vector3(-0.48f, 1.07f, -0.1f), new Vector3(0.42f, 0.15f, 0.3f), mRaftOrange, null, true);
        Box(eq, "LifeRaft_Strap1", new Vector3(-0.58f, 1.07f, -0.1f), new Vector3(0.03f, 0.155f, 0.305f), mRubber);
        Box(eq, "LifeRaft_Strap2", new Vector3(-0.38f, 1.07f, -0.1f), new Vector3(0.03f, 0.155f, 0.305f), mRubber);
        Labels(eq, "LifeRaft_Label", new Vector3(-0.48f, 1.146f, -0.1f), Quaternion.Euler(90f, 0f, 0f), new Vector2(0.3f, 0.2f))
            .Add("LIFE RAFT  6 PERS", 0f, 0f, 14f, Color.black);

        // rugged research laptop on the middle seat, open towards the cockpit
        Box(eq, "Laptop_Base", new Vector3(0f, 1.006f, -0.06f), new Vector3(0.3f, 0.022f, 0.22f), mCaseGrey);
        Vector3 hinge = new Vector3(0f, 1.017f, -0.17f);
        Vector3 lidUp = new Vector3(0f, Mathf.Cos(15f * Mathf.Deg2Rad), -Mathf.Sin(15f * Mathf.Deg2Rad));
        Vector3 lidN = new Vector3(0f, Mathf.Sin(15f * Mathf.Deg2Rad), Mathf.Cos(15f * Mathf.Deg2Rad));
        Quaternion lidRot = Quaternion.LookRotation(-lidN, lidUp);
        Box(eq, "Laptop_Lid", hinge + lidUp * 0.105f, new Vector3(0.3f, 0.21f, 0.012f), mCaseGrey, lidRot);
        Disp(eq, "Laptop_Screen", hinge + lidUp * 0.105f + lidN * 0.0065f, lidRot, HeliDisplay.Kind.SurveyLaptop, new Vector2(0.27f, 0.18f));

        // hard equipment cases strapped to the floor
        Box(eq, "Case_OceanSensors", new Vector3(0.24f, 0.715f, 0.55f), new Vector3(0.52f, 0.2f, 0.34f), mCaseGrey, null, true);
        Box(eq, "Case_Handle", new Vector3(0.24f, 0.822f, 0.55f), new Vector3(0.14f, 0.015f, 0.03f), mRubber);
        for (int i = -1; i <= 1; i += 2)
            Box(eq, "Case_Latch", new Vector3(0.24f + i * 0.15f, 0.73f, 0.722f), new Vector3(0.04f, 0.05f, 0.008f), mYellow);
        Labels(eq, "Case_Label", new Vector3(0.24f, 0.8155f, 0.5f), Quaternion.Euler(90f, 0f, 0f), new Vector2(0.5f, 0.3f))
            .Add("OCEAN SENSORS", 0f, -0.06f, 22f, HeliUI.Placard);
        Box(eq, "Case_CTD", new Vector3(-0.32f, 0.69f, 0.56f), new Vector3(0.38f, 0.16f, 0.3f), mCaseWhite, null, true);
        Box(eq, "Case_CTD_Band", new Vector3(-0.32f, 0.69f, 0.56f), new Vector3(0.385f, 0.04f, 0.305f), mNavy);
        Labels(eq, "CTD_Label", new Vector3(-0.32f, 0.7705f, 0.56f), Quaternion.Euler(90f, 0f, 0f), new Vector2(0.36f, 0.28f))
            .Add("CTD PROBE", 0f, 0f, 24f, new Color(0.05f, 0.09f, 0.18f));
        for (int i = -1; i <= 1; i += 2)
            Box(eq, "CargoStrap", new Vector3(0.24f + i * 0.17f, 0.717f, 0.55f), new Vector3(0.03f, 0.205f, 0.345f), mOrange);
        // roll-top dry bag by the right cabin wall
        Cyl(eq, "DryBag", new Vector3(0.6f, 0.78f, 0.42f), 0.09f, 0.32f, mOrange, null, true);
        Box(eq, "DryBag_RollTop", new Vector3(0.6f, 0.955f, 0.42f), new Vector3(0.17f, 0.04f, 0.05f), mRubber);

        // first-aid kit on the rear wall above the bench
        Transform aid = G(cabin, "EmergencyEquipment");
        Box(aid, "FirstAidKit", new Vector3(0.35f, 2.0f, -0.44f), new Vector3(0.28f, 0.18f, 0.09f), mCaseWhite, null, true);
        Box(aid, "FirstAid_CrossV", new Vector3(0.35f, 2.0f, -0.3935f), new Vector3(0.025f, 0.08f, 0.004f), mFirstAid);
        Box(aid, "FirstAid_CrossH", new Vector3(0.35f, 2.0f, -0.3935f), new Vector3(0.08f, 0.025f, 0.004f), mFirstAid);
        Labels(aid, "FirstAid_Label", new Vector3(0.35f, 1.935f, -0.393f), Quaternion.Euler(0f, 180f, 0f), new Vector2(0.28f, 0.05f))
            .Add("FIRST AID", 0f, 0f, 14f, new Color(0.05f, 0.45f, 0.2f));
        Cyl(aid, "FireExtinguisher_Cabin", new Vector3(-0.35f, 1.98f, -0.44f), 0.04f, 0.26f, mRed, null, true);
        Box(aid, "Extinguisher_Bracket", new Vector3(-0.35f, 1.98f, -0.475f), new Vector3(0.07f, 0.03f, 0.02f), mMetal);
    }

    // ================================================================== 6. exterior

    static void BuildLivery(Transform exterior)
    {
        // Paint-scheme shells generated from the AW109 hull itself, a few millimetres proud of the skin.
        Transform liv = G(exterior, "Livery");
        AddLiveryMesh(liv, "Livery_NavyBelly", mLivery, 0.539f, 0.951f, 1.06f);
        AddLiveryMesh(liv, "Livery_OrangeStripe", mLiveryOrange, 0.961f, 0.997f, 1.1f);
        AddLiveryMesh(liv, "Livery_NavyFin", mLivery, 2.75f, 4.153f, -7.24f);
        AddLiveryMesh(liv, "Livery_BoomStripe", mLivery, 1.697f, 1.821f, -4.35f);
    }

    static void AddLiveryMesh(Transform parent, string name, Material m, float minY, float maxY, float centreZ)
    {
        string path = MeshFolder + "/" + name + ".obj";
        Mesh mesh = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().FirstOrDefault();
        if (!mesh) { Debug.LogWarning("Research helicopter: livery mesh missing: " + path); return; }
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = ShadowCastingMode.Off;
        // the OBJ is in metres of this frame; fix the scale / direction if the importer changed them
        Bounds b = mesh.bounds;
        float k = b.size.y > 1e-5f ? (maxY - minY) / b.size.y : 1f;
        float zSign = Mathf.Sign(b.center.z) == Mathf.Sign(centreZ) || Mathf.Abs(centreZ) < 0.2f ? 1f : -1f;
        go.transform.localScale = new Vector3(k, k, k * zSign);
        go.transform.localPosition = new Vector3(0f, minY - b.min.y * k, 0f);
    }

    static void BuildExteriorLights(Transform exterior, float worldPerMetre)
    {
        Transform lights = G(exterior, "Lights");
        var ctrl = lights.gameObject.AddComponent<HeliExteriorLights>();
        var beacons = new List<Renderer>();
        var strobes = new List<Renderer>();

        // navigation lights: red on the left stabiliser tip, green on the right, white at the tail
        NavLight(lights, "NavLight_Red_Left", new Vector3(-1.598f, 2.073f, -5.54f), mRedLens, Vector3.left);
        NavLight(lights, "NavLight_Green_Right", new Vector3(1.598f, 2.073f, -5.54f), mGreenLens, Vector3.right);
        NavLight(lights, "NavLight_White_Tail", new Vector3(0f, 2.5f, -8.432f), mClearLens, Vector3.back);
        strobes.Add(Ball(lights, "Strobe_Left", new Vector3(-1.6f, 2.073f, -5.6f), Vector3.one * 0.045f, mWhiteGlow).GetComponent<Renderer>());
        strobes.Add(Ball(lights, "Strobe_Right", new Vector3(1.6f, 2.073f, -5.6f), Vector3.one * 0.045f, mWhiteGlow).GetComponent<Renderer>());
        strobes.Add(Ball(lights, "Strobe_Tail", new Vector3(0f, 2.52f, -8.45f), Vector3.one * 0.045f, mWhiteGlow).GetComponent<Renderer>());

        // red anti-collision beacons: top of the fin and under the cabin
        Cyl(lights, "Beacon_Top_Base", new Vector3(0f, 4.16f, -7.39f), 0.035f, 0.02f, mNavy);
        Ball(lights, "Beacon_Top_Dome", new Vector3(0f, 4.18f, -7.39f), new Vector3(0.06f, 0.05f, 0.06f), mRedLens);
        beacons.Add(Ball(lights, "Beacon_Top_Flash", new Vector3(0f, 4.18f, -7.39f), new Vector3(0.075f, 0.065f, 0.075f), mRedGlow).GetComponent<Renderer>());
        Cyl(lights, "Beacon_Belly_Base", new Vector3(0f, 0.56f, 0.2f), 0.04f, 0.02f, mNavy);
        Ball(lights, "Beacon_Belly_Dome", new Vector3(0f, 0.545f, 0.2f), new Vector3(0.07f, 0.05f, 0.07f), mRedLens);
        beacons.Add(Ball(lights, "Beacon_Belly_Flash", new Vector3(0f, 0.545f, 0.2f), new Vector3(0.085f, 0.065f, 0.085f), mRedGlow).GetComponent<Renderer>());

        // steerable searchlight under the nose, right side
        Transform sl = G(exterior, "Searchlight");
        Box(sl, "Mount", new Vector3(0.3f, 0.52f, 2.2f), new Vector3(0.06f, 0.05f, 0.07f), mMetal, null, true);
        Box(sl, "Yoke_L", new Vector3(0.23f, 0.46f, 2.22f), new Vector3(0.012f, 0.1f, 0.04f), mMetal);
        Box(sl, "Yoke_R", new Vector3(0.37f, 0.46f, 2.22f), new Vector3(0.012f, 0.1f, 0.04f), mMetal);
        Box(sl, "Yoke_Top", new Vector3(0.3f, 0.505f, 2.22f), new Vector3(0.15f, 0.012f, 0.04f), mMetal);
        Vector3 aim = new Vector3(0f, -Mathf.Sin(25f * Mathf.Deg2Rad), Mathf.Cos(25f * Mathf.Deg2Rad));
        Quaternion along = Quaternion.FromToRotation(Vector3.up, aim);
        Vector3 head = new Vector3(0.3f, 0.44f, 2.22f);
        Cyl(sl, "Housing", head, 0.062f, 0.15f, mNavy, along, true);
        Cyl(sl, "Reflector_Rim", head + aim * 0.078f, 0.064f, 0.008f, mChrome, along);
        Cyl(sl, "Lens", head + aim * 0.079f, 0.057f, 0.004f, mClearLens, along);
        var glow = Cyl(sl, "Lens_Glow", head + aim * 0.082f, 0.055f, 0.003f, mSearchGlow, along);
        var spotGo = G(sl, "SpotLight", head + aim * 0.09f, Quaternion.LookRotation(aim, Vector3.up)).gameObject;
        var spot = spotGo.AddComponent<Light>();
        spot.type = LightType.Spot;
        spot.color = new Color(1f, 0.96f, 0.88f);
        spot.spotAngle = 22f;
        spot.innerSpotAngle = 12f;
        spot.range = 60f * worldPerMetre;
        spot.intensity = 8f;
        spot.shadows = LightShadows.None;
        spot.enabled = false;

        ctrl.beacons = beacons.ToArray();
        ctrl.strobes = strobes.ToArray();
        ctrl.searchlight = spot;
        ctrl.searchlightLens = glow.GetComponent<Renderer>();
        ctrl.searchlightOn = false;
        glow.GetComponent<Renderer>().enabled = false;
    }

    static void NavLight(Transform parent, string name, Vector3 at, Material lens, Vector3 outward)
    {
        Transform t = G(parent, name, at, Quaternion.identity);
        Box(t, "Housing", -outward * 0.012f, new Vector3(0.035f, 0.035f, 0.06f), mNavy);
        Ball(t, "Lens", outward * 0.01f, new Vector3(0.04f, 0.035f, 0.05f), lens);
    }

    static void BuildAntennasAndPanels(Transform exterior)
    {
        Transform ant = G(exterior, "Antennas");
        Quaternion rakeBack = Quaternion.Euler(-25f, 0f, 0f);
        for (int s = -1; s <= 1; s += 2)
        {
            Vector3 b = new Vector3(s * 0.4f, 2.552f, -0.75f);
            Box(ant, s > 0 ? "VHF1_Blade" : "VHF2_Blade", b + rakeBack * Vector3.up * 0.085f, new Vector3(0.012f, 0.17f, 0.085f), mHull, rakeBack, true);
            Box(ant, "Blade_Base", b + new Vector3(0f, 0.004f, -0.01f), new Vector3(0.03f, 0.008f, 0.13f), mNavy);
        }
        // GPS antenna and satellite-communication radome on top of the tail boom
        Ball(ant, "GPS_Antenna", new Vector3(0f, 2.392f, -2.62f), new Vector3(0.09f, 0.03f, 0.12f), mHull);
        Cyl(ant, "SATCOM_Base", new Vector3(0f, 2.388f, -3.3f), 0.105f, 0.022f, mMetal, null, true);
        Ball(ant, "SATCOM_Radome", new Vector3(0f, 2.4f, -3.3f), new Vector3(0.2f, 0.13f, 0.2f), mHull);
        // marine VHF-FM blade and DME blade under the belly (pointing down), radar-altimeter patches
        Quaternion down = Quaternion.Euler(180f + 25f, 0f, 0f);
        Box(ant, "MarineVHF_Blade", new Vector3(0f, 0.59f, -1.0f) + down * Vector3.up * 0.1f, new Vector3(0.012f, 0.2f, 0.1f), mNavy, down, true);
        Box(ant, "DME_Blade", new Vector3(0f, 0.565f, 1.4f) + down * Vector3.up * 0.045f, new Vector3(0.01f, 0.09f, 0.06f), mNavy, down);
        for (int s = -1; s <= 1; s += 2)
            Box(ant, "RadarAltimeter_Antenna", new Vector3(s * 0.18f, 0.548f, 1.75f), new Vector3(0.1f, 0.008f, 0.1f), mRubber);

        // door handles
        Transform doors = G(exterior, "DoorHandles");
        foreach (float z in new[] { 1.66f, 1.38f })
        for (int s = -1; s <= 1; s += 2)
        {
            float x = s * (z > 1.5f ? 0.797f : 0.804f);
            Box(doors, "Recess", new Vector3(x + s * 0.002f, 1.08f, z), new Vector3(0.004f, 0.036f, 0.13f), mRubber);
            Box(doors, "Handle", new Vector3(x + s * 0.011f, 1.08f, z), new Vector3(0.012f, 0.016f, 0.11f), mChrome);
        }

        // access panels: tail boom, engine cowlings, fuel filler
        Transform panels = G(exterior, "AccessPanels");
        for (int s = -1; s <= 1; s += 2)
        {
            Vector3 nBoom = new Vector3(s * 0.95f, 0.3f, -0.08f).normalized;
            AccessPanel(panels, "Boom_AccessPanel", new Vector3(s * 0.512f, 1.95f, -3.1f), nBoom, new Vector2(0.22f, 0.1f));
            Vector3 nCowl = new Vector3(s * 0.96f, 0.27f, 0.1f).normalized;
            AccessPanel(panels, "Engine_Cowling_Panel", new Vector3(s * 0.787f, 2.3f, -0.8f), nCowl, new Vector2(0.34f, 0.16f));
            for (int i = 0; i < 4; i++)   // intake louvres
                Box(panels, "Louvre", new Vector3(s * 0.79f, 2.255f + i * 0.03f, -0.8f) + nCowl * 0.006f, new Vector3(0.004f, 0.008f, 0.22f), mRubber,
                    Quaternion.LookRotation(Vector3.forward, Vector3.Cross(Vector3.forward, nCowl)));
        }
        Vector3 nFuel = new Vector3(0.99f, -0.11f, -0.08f).normalized;
        Cyl(panels, "FuelFiller_Cap", new Vector3(0.766f, 1.36f, -1.1f) + nFuel * 0.003f, 0.03f, 0.006f, mMetal, Quaternion.FromToRotation(Vector3.up, nFuel));
    }

    static void AccessPanel(Transform parent, string name, Vector3 at, Vector3 n, Vector2 size)
    {
        Quaternion rot = OnSurface(n, Vector3.up);
        Transform t = G(parent, name, at + n * 0.003f, rot);
        Box(t, "Plate", Vector3.zero, new Vector3(size.x, size.y, 0.003f), mHull);
        Box(t, "Seam_Top", new Vector3(0f, size.y * 0.5f, 0f), new Vector3(size.x, 0.003f, 0.0035f), mKnob);
        Box(t, "Seam_Bottom", new Vector3(0f, -size.y * 0.5f, 0f), new Vector3(size.x, 0.003f, 0.0035f), mKnob);
        Box(t, "Seam_Front", new Vector3(size.x * 0.5f, 0f, 0f), new Vector3(0.003f, size.y, 0.0035f), mKnob);
        Box(t, "Seam_Back", new Vector3(-size.x * 0.5f, 0f, 0f), new Vector3(0.003f, size.y, 0.0035f), mKnob);
        for (int i = 0; i < 4; i++)
        {
            float sx = (i % 2 == 0 ? -1 : 1) * (size.x * 0.5f - 0.012f), sy = (i < 2 ? -1 : 1) * (size.y * 0.5f - 0.012f);
            Cyl(t, "Screw", new Vector3(sx, sy, -0.002f), 0.0035f, 0.002f, mMetal, OutOfPanel);
        }
    }

    static void BuildMarkings(Transform exterior)
    {
        Transform mk = G(exterior, "Markings");
        Color navy = new Color(0.05f, 0.09f, 0.18f);
        Color red = new Color(0.8f, 0.08f, 0.06f);
        for (int s = -1; s <= 1; s += 2)
        {
            string side = s > 0 ? "Right" : "Left";
            // cabin side lettering, between the orange stripe and the windows
            Vector3 nCab = new Vector3(s * 0.98f, -0.19f, -0.013f).normalized;
            var cab = Labels(mk, "Cabin_Lettering_" + side, new Vector3(s * 0.808f, 1.075f, 0.35f), OnSurface(nCab, Vector3.up), new Vector2(1.6f, 0.16f));
            cab.Add("DEEP OCEAN RESEARCH", 0f, 0.022f, 62f, navy);
            cab.Add("MANA ONE EXPEDITION", 0f, -0.045f, 22f, new Color(0.95f, 0.42f, 0.08f));

            // registration on the tail boom (the boom narrows towards the tail, so the lettering is turned to follow it)
            Vector3 nBoom = new Vector3(s * 0.99f, 0.1f, -0.078f).normalized;
            Labels(mk, "Registration_" + side, new Vector3(s * 0.447f, 1.96f, -4.2f), OnSurface(nBoom, Vector3.up), new Vector2(1.2f, 0.2f))
                .Add("ZK-DOR", 0f, 0f, 120f, navy);

            // fin identification
            Vector3 nFin = new Vector3(s * 1f, 0f, -0.05f).normalized;
            Labels(mk, "Fin_ID_" + side, new Vector3(s * 0.052f, 3.33f, -7.17f), OnSurface(nFin, Vector3.up), new Vector2(0.5f, 0.2f))
                .Add("DOR-01", 0f, 0f, 55f, new Color(0.92f, 0.93f, 0.94f));

            // tail-rotor warning (the tail rotor is on the left; mark both sides)
            Vector3 nDanger = new Vector3(s * 0.99f, -0.12f, -0.11f).normalized;
            var danger = Labels(mk, "TailRotor_Warning_" + side, new Vector3(s * (s > 0 ? 0.291f : 0.314f), 2.0f, s > 0 ? -5.75f : -5.6f),
                                OnSurface(nDanger, Vector3.up), new Vector2(0.4f, 0.12f));
            danger.Add("DANGER  TAIL ROTOR", 0f, 0.012f, 22f, red);
            danger.Add("KEEP CLEAR", 0f, -0.022f, 15f, red);

            // NO STEP on the wheel sponsons
            Labels(mk, "NoStep_" + side, new Vector3(s * 1.0f, 0.846f, -0.9f), OnSurface(new Vector3(s * 0.09f, 0.99f, 0.04f), Vector3.forward),
                   new Vector2(0.3f, 0.1f)).Add("NO STEP", 0f, 0f, 24f, Color.black);

            // emergency exit marking above the cabin door handle
            Labels(mk, "Exit_" + side, new Vector3(s * 0.81f, 1.125f, 1.38f), OnSurface(new Vector3(s * 0.99f, -0.13f, 0f), Vector3.up), new Vector2(0.2f, 0.05f))
                .Add("EXIT  PULL", 0f, 0f, 14f, red);
        }
        // fuel filler marking, right side
        Labels(mk, "Fuel_Marking", new Vector3(0.772f, 1.3f, -1.1f), OnSurface(new Vector3(0.99f, -0.11f, -0.08f), Vector3.up), new Vector2(0.3f, 0.06f))
            .Add("FUEL  JET A-1", 0f, -0.01f, 16f, Color.black);
    }

    static void BuildRotorHub(Transform model)
    {
        Transform rotor = model.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "MainRotor");
        if (!rotor) return;
        // same metre frame as the rest, centred on the rotor hub; it spins with the rotor
        var hub = new GameObject(HubName).transform;
        Undo.RegisterCreatedObjectUndo(hub.gameObject, "Build research helicopter details");
        hub.SetParent(rotor, false);
        hub.localPosition = Vector3.zero;
        hub.localRotation = FrameRotation;
        hub.localScale = Vector3.one * 0.01f;
        Ball(hub, "HubCap", new Vector3(0f, 0.2f, 0f), new Vector3(0.34f, 0.15f, 0.34f), mHull);
        Cyl(hub, "HubCap_NavyRing", new Vector3(0f, 0.175f, 0f), 0.172f, 0.025f, mNavy);
        Cyl(hub, "HubCap_Tip", new Vector3(0f, 0.27f, 0f), 0.03f, 0.02f, mOrange);
        SetLayerRecursive(hub.gameObject, model.gameObject.layer);
    }

    // ================================================================== preview shots

    [MenuItem("Tools/Intro/Research Helicopter/Capture Preview Shots", false, 40)]
    static void CaptureMenu()
    {
        var flight = Object.FindFirstObjectByType<HeliFlight>();
        if (!flight || !flight.visual) { Dialog("Couldn't find the Helicopter in the open scene."); return; }
        if (!flight.visual.Find(UpgradeName)) { Dialog("Build the details first (Tools > Intro > Research Helicopter > Build Details)."); return; }
        Capture(flight, true);
    }

    /// <summary>Saves pictures from the pilot's seat and from outside into the project's HeliPreview folder (not in Assets).</summary>
    static string Capture(HeliFlight flight, bool reveal)
    {
        Transform frame = flight.visual.Find(UpgradeName);
        string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "HeliPreview"));
        Directory.CreateDirectory(dir);

        foreach (var a in frame.GetComponentsInChildren<HeliAvionics>(true)) a.Refresh();
        foreach (var d in frame.GetComponentsInChildren<HeliDisplay>(true)) d.Refresh();
        Canvas.ForceUpdateCanvases();

        var flow = Object.FindFirstObjectByType<GameFlowManager>();
        Vector3 eyeLocal = new Vector3(0.42f, 1.62f, 1.78f);
        Vector3 eye = flow && flow.heliSeat ? flow.heliSeat.position : frame.TransformPoint(eyeLocal);
        float s = frame.lossyScale.x;

        Shot(dir, "1_cockpit_forward", eye, frame, new Vector3(-12f, 0f, 0f), 75f, 0.02f * s);
        Shot(dir, "2_panel_centre", eye, frame, new Vector3(-22f, -22f, 0f), 70f, 0.02f * s);
        Shot(dir, "3_console", eye, frame, new Vector3(-48f, -30f, 0f), 70f, 0.02f * s);
        Shot(dir, "4_overhead", eye, frame, new Vector3(45f, -25f, 0f), 75f, 0.02f * s);
        Shot(dir, "5_copilot_side", eye, frame, new Vector3(-15f, -55f, 0f), 75f, 0.02f * s);
        Shot(dir, "6_cabin", frame.TransformPoint(new Vector3(0f, 1.75f, 1.5f)), frame, new Vector3(-20f, 180f, 0f), 80f, 0.02f * s);
        Vector3 c = frame.TransformPoint(new Vector3(0f, 1.8f, -1.5f));
        Shot(dir, "7_exterior_front_right", c + frame.TransformVector(new Vector3(7f, 1.2f, 8.5f)), frame, null, 45f, 0.05f * s, c);
        Shot(dir, "8_exterior_left_rear", c + frame.TransformVector(new Vector3(-8f, 2.2f, -6f)), frame, null, 45f, 0.05f * s, c);
        Shot(dir, "9_exterior_side_right", c + frame.TransformVector(new Vector3(11f, 0.6f, 0.5f)), frame, null, 45f, 0.05f * s, c);
        Shot(dir, "10_nose_cockpit", frame.TransformPoint(new Vector3(0.9f, 1.9f, 4.6f)), frame, null, 55f, 0.02f * s, frame.TransformPoint(new Vector3(0.1f, 1.3f, 2.4f)));
        Debug.Log("Research helicopter preview shots saved to " + dir);
        if (reveal) EditorUtility.RevealInFinder(dir);
        return dir;
    }

    static void Shot(string dir, string name, Vector3 pos, Transform frame, Vector3? localEuler, float fov, float near, Vector3? lookAt = null)
    {
        var go = new GameObject("~PreviewCam") { hideFlags = HideFlags.HideAndDontSave };
        var cam = go.AddComponent<Camera>();
        cam.enabled = false;
        cam.fieldOfView = fov;
        cam.nearClipPlane = near;
        cam.farClipPlane = 5000f;
        cam.clearFlags = CameraClearFlags.Skybox;
        go.transform.position = pos;
        go.transform.rotation = lookAt.HasValue ? Quaternion.LookRotation(lookAt.Value - pos, frame.up)
                                                : frame.rotation * Quaternion.Euler(localEuler ?? Vector3.zero);
        Canvas.ForceUpdateCanvases();

        const int w = 1280, h = 720;
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
        var req = new RenderPipeline.StandardRequest { destination = rt };
        if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
        else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }

        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;
        File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        rt.Release();
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(go);
    }
}
