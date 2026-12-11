using UnityEditor;
using UnityEngine;

// VirtualControlsPreview  (EDITOR ONLY)
// ----------------------
// The 3D view on the right of the Virtual Controls window: the cockpit's Warthog stick, Warthog throttle
// and TFRP pedal models, moving with the pretend (or real) controllers.
//
// HOW: while the game plays, a small "photo studio" is built far above the sea (nothing else is
// near it): the three models, two lamps and a camera that films them into a texture. The window
// shows that texture. The models are moved by the cockpit's own scripts, WarthogDisplay and
// RudderPedalsDisplay, exactly as in the cockpit. They read the controllers through ControllerTagger,
// so they react to the Virtual Controls window, a real Warthog, or the keyboard, with no extra code here.
// Everything is created in Play mode only, so Unity throws it away when you stop. Nothing is saved
// into the scene.
public static class VirtualControlsPreview
{
    // The cockpit's models and button colours (the same files the cockpit uses).
    const string Folder = "Assets/DeepOcean/Cockpit/Warthog/";
    const string StickModel = Folder + "HotasWarthog_Joystick_0402 (1).fbx";
    const string ThrottleModel = Folder + "HotasWarthog_Throttle_0404 (1).fbx";
    const string PedalsModel = Folder + "TFRP_Rudder_B679 (1).fbx";
    const string UsedMat = Folder + "Warthog_Used.mat";
    const string PressedMat = Folder + "Warthog_Pressed.mat";

    // Far above the sea, so the studio never shows up in the game and the game never lights it.
    static readonly Vector3 StudioAt = new Vector3(0f, 30000f, 0f);

    const string StudioName = "Virtual Controls Preview (editor only)";
    static GameObject studio;
    static Camera cam;
    static RenderTexture texture;

    // Camera orbit around the middle of the controls (changed by dragging in the window).
    public static float Yaw = 0f, Pitch = 50f, Distance = 1.6f;            // 50 degrees down: you see the tops and the base panel
    public static void ResetView() { Yaw = 0f; Pitch = 50f; Distance = 1.6f; }
    static readonly Vector3 LookAt = new Vector3(0f, -0.08f, 0.14f);   // between the hands and the pedals

    public static string Problem = "";

    // Returns the picture to draw, or null when not playing. Builds the studio the first time.
    public static Texture Get(int width, int height)
    {
        if (!EditorApplication.isPlaying) { studio = null; return null; }
        if (studio == null && Problem == "") Build();
        if (studio == null) return null;

        // Keep the texture the size of the window area (sharp picture, no stretching).
        width = Mathf.Clamp(width, 64, 2048); height = Mathf.Clamp(height, 64, 2048);
        if (texture == null || texture.width != width || texture.height != height)
        {
            if (texture != null) texture.Release();
            texture = new RenderTexture(width, height, 24) { name = "Virtual Controls Preview", antiAliasing = 4 };
            cam.targetTexture = texture;
        }

        // Place the camera on its orbit.
        Quaternion turn = Quaternion.Euler(Pitch, Yaw, 0f);                     // Yaw 0 = behind the pilot, looking forward
        Vector3 centre = studio.transform.TransformPoint(LookAt);
        cam.transform.SetPositionAndRotation(centre - turn * Vector3.forward * Distance, turn);
        MoveSlider();
        return texture;
    }

    // ---- The side slider on the throttle base (the Warthog's "slider" axis) ----
    // The cockpit's WarthogDisplay moves the stick and both levers but leaves this part still, so the preview
    // slides it itself, from the window's slider value. It runs only here, so the cockpit is not changed.
    static Transform slider;          // "Throttle_TrimWheel": named by ThrustmasterParts when the throttle is set up
    static Vector3 sliderRest;        // where the model put it (taken as the middle of its travel)
    static float sliderNow = 0.5f;    // smoothed 0..1, so it glides instead of jumping
    const float SliderTravel = 0.008f;  // full travel along the base, in model units (about the part's own length)

    static void MoveSlider()
    {
        if (slider == null)
        {
            // The part only gets its name after the display's Start() has run, so keep looking until it is there.
            foreach (Transform t in studio.GetComponentsInChildren<Transform>(true))
                if (t.name == "Throttle_TrimWheel") { slider = t; sliderRest = t.localPosition; break; }
            if (slider == null) return;
            SeparateLevers();
        }
        sliderNow = Mathf.Lerp(sliderNow, VirtualRig.Wheel, 0.35f);
        // Slides front-to-back along the side of the base. The model faces backwards (its +z points at the pilot),
        // so the top of the window's bar (INCR, the far end on the real throttle) is the model's -z.
        slider.localPosition = sliderRest - Vector3.forward * ((0.5f - sliderNow) * SliderTravel);
    }

    // ---- Gap between the two throttle levers ----
    // In the model the two handles are built touching (their inner sides even overlap by about half a millimetre),
    // so as soon as one lever moves and the other doesn't, they cut into each other. Both levers turn around the
    // same line, so pushing each one sideways a little, away from the other, leaves a thin gap like the real
    // throttle has, and they can then pass each other cleanly. Runs once, right after the throttle is set up.
    const float LeverGap = 0.0009f;   // how far each lever moves sideways, in model units (about a millimetre)

    static void SeparateLevers()
    {
        Transform left = null, right = null;
        foreach (Transform t in studio.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "Lever_Left") left = t;
            if (t.name == "Lever_Right") right = t;
        }
        if (left == null || right == null) return;
        // Which way is "away" depends on how the model is turned, so take it from where the two turning points are.
        float away = Mathf.Sign(left.localPosition.x - right.localPosition.x);
        left.localPosition += new Vector3(away * LeverGap, 0f, 0f);
        right.localPosition -= new Vector3(away * LeverGap, 0f, 0f);
    }

    static void AddDisplay(Transform stick, Transform throttle)
    {
        var display = (stick != null ? stick : throttle).gameObject.AddComponent<WarthogDisplay>();
        display.stick = stick;
        display.throttle = throttle;
        display.usedMaterial = AssetDatabase.LoadAssetAtPath<Material>(UsedMat);
        display.pressedMaterial = AssetDatabase.LoadAssetAtPath<Material>(PressedMat);
        display.showNameTags = false;                                           // the window already shows names
        display.showButtonMessage = false;
    }

    static void Build()
    {
        var stickFbx = AssetDatabase.LoadAssetAtPath<GameObject>(StickModel);
        var throttleFbx = AssetDatabase.LoadAssetAtPath<GameObject>(ThrottleModel);
        var pedalsFbx = AssetDatabase.LoadAssetAtPath<GameObject>(PedalsModel);
        if (stickFbx == null || throttleFbx == null || pedalsFbx == null)
        {
            Problem = "Could not find the Warthog / pedal models in " + Folder;
            return;
        }

        // Remove any studio left over from an earlier Play (e.g. after Unity reloaded the scripts), otherwise
        // two sets of models sit in the same place and you see a "ghost" copy.
        foreach (GameObject old in Resources.FindObjectsOfTypeAll<GameObject>())
            if (old != null && old.name == StudioName && old.transform.parent == null) Object.DestroyImmediate(old);

        // A normal Play-mode object: Unity deletes it by itself when Play stops, and nothing is saved during Play.
        slider = null;                    // the old studio's slider is gone with it
        studio = new GameObject(StudioName);
        studio.transform.position = StudioAt;

        // ---- Spacing: seen from above, the three never overlap (stick and throttle 20 cm either side of the
        //      middle, pedals 32 cm further forward), so turning the view around can't push one into another ----
        // ---- The controls: same models and sizes as "Warthog Controller" in the sub's cockpit, but moved
        //      closer together, the pedals made smaller, and the stick and throttle each turned 35 degrees
        //      toward the middle, so all three fit in one picture and their side buttons face the camera ----
        var controller = new GameObject("Warthog Controller").transform;
        controller.SetParent(studio.transform, false);
        Transform stick = Holder(controller, "Stick", new Vector3(0.2f, 0f, 0f), 0.8f, -35f);         // right hand
        Model(stickFbx, stick, new Vector3(0f, 0.05f, 0f), new Vector3(0f, 180f, 0f), 1f);
        Transform throttle = Holder(controller, "Throttle", new Vector3(-0.2f, 0f, 0f), 0.8f, 35f);      // left hand
        Model(throttleFbx, throttle, new Vector3(0f, -0.02f, 0f), new Vector3(0f, 180f, 0f), 6f);
        Transform pedals = Holder(controller, "Rudder Pedals", new Vector3(0f, -0.25f, 0.32f), 0.3f);   // feet (cockpit: 0.6)
        Model(pedalsFbx, pedals, new Vector3(-0.01f, -0.02f, 0.05f), new Vector3(315f, 180f, 0f), 1f);

        // The cockpit's display scripts do the moving. Their Start() runs on the next frame, after these fields are set.
        // One display per device, each sitting on that device's own holder. The display turns the stick and the
        // levers around ITS OWN axes, so it has to be turned the same way as the device. With one display on the
        // un-turned parent, the 35-degree turn made the levers slide diagonally instead of straight along the slot.
        AddDisplay(stick, null);
        AddDisplay(null, throttle);
        pedals.gameObject.AddComponent<RudderPedalsDisplay>();

        // ---- Two lamps (point lights only reach a few metres, so they light nothing in the game) ----
        Lamp("Key light", new Vector3(-0.8f, 1.0f, -1.0f), 2.5f);
        Lamp("Fill light", new Vector3(1.0f, 0.4f, 0.8f), 1.2f);

        // ---- The camera that films the studio into a texture ----
        var camGo = new GameObject("Preview Camera");
        camGo.transform.SetParent(studio.transform, false);
        cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.12f, 0.13f, 0.15f);
        cam.nearClipPlane = 0.02f;
        cam.farClipPlane = 8f;                                                  // sees only the studio
        cam.fieldOfView = 35f;
        cam.stereoTargetEye = StereoTargetEyeMask.None;                         // never draw into the VR headset

        // No shadows in the preview. The game's Sun casts hard shadows, and on objects this small they
        // land on the very surface that casts them ("shadow acne"), which looks like rough, speckled plastic.
        var urpCam = camGo.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        urpCam.renderShadows = false;
        cam.depth = -100;
    }

    // turnY = degrees the whole device is turned around its upright axis (+ = clockwise seen from above).
    static Transform Holder(Transform parent, string name, Vector3 at, float scale, float turnY = 0f)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = at;
        t.localEulerAngles = new Vector3(0f, turnY, 0f);
        t.localScale = Vector3.one * scale;
        return t;
    }

    static void Model(GameObject fbx, Transform holder, Vector3 at, Vector3 euler, float scale)
    {
        var m = (GameObject)Object.Instantiate(fbx, holder, false);
        m.name = fbx.name;
        m.transform.localPosition = at;
        m.transform.localEulerAngles = euler;
        m.transform.localScale = Vector3.one * scale;
    }

    static void Lamp(string name, Vector3 at, float intensity)
    {
        var go = new GameObject(name);
        go.transform.SetParent(studio.transform, false);
        go.transform.localPosition = at;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.range = 6f;
        l.intensity = intensity;
        l.shadows = LightShadows.None;
    }
}
