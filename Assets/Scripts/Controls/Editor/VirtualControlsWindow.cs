using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

// VirtualControlsWindow  (EDITOR ONLY)
// ---------------------
// Window > Virtual Controls. A drawing of the Thrustmaster HOTAS Warthog stick, the Warthog throttle
// and the TFRP pedals that you work with the mouse while the game is playing. VirtualRig.cs turns
// what you do here into pretend USB devices, so the sub reacts exactly as it would to the real rig.
//
// MOUSE:
//   Left button  = press / drag (buttons are held only while you hold the mouse, like the real ones).
//   Right button = LOCK a button or hat direction down (orange outline), so you can hold it while
//                  you use something else. Right-click again to release it.
//   Switches that stay where you put them on the real throttle (boat switch, EAC, flaps...) toggle
//   with a left click.
//   Stick, slew, rudder and toe brakes spring back when you let go, unless "Hold position" is ticked.
//
// Under every control: its name on the real device, its number, and (in blue) the sub action that
// SubControls currently binds to it. That label comes from the live bindings, so it follows any
// change made in the F10 Controls menu.
public class VirtualControlsWindow : EditorWindow
{
    [MenuItem("Window/Virtual Controls")]
    static void Open()
    {
        var w = GetWindow<VirtualControlsWindow>("Virtual Controls");
        w.minSize = new Vector2(640, 420);
    }

    // ================================================================ window life
    void OnEnable()
    {
        linkLevers = EditorPrefs.GetBool(LinkKey, false);
        VirtualRig.Enabled = EditorPrefs.GetBool(PrefOn, true);   // remembers the tick box between sessions
        wantsMouseMove = true;
    }

    void OnDisable() => VirtualRig.Enabled = false;   // closing the window unplugs the pretend rig

    const string PrefOn = "NovaBall.VirtualRig.On";

    double nextRepaint;
    void Update()
    {
        // Redraw about 20 times a second while playing, so the "Sub receives" bars stay live.
        if (EditorApplication.isPlaying && EditorApplication.timeSinceStartup > nextRepaint)
        {
            nextRepaint = EditorApplication.timeSinceStartup + 0.05;
            Repaint();
        }
    }

    // ================================================================ colours and styles
    static readonly Color Panel = new Color(0.16f, 0.17f, 0.19f);
    static readonly Color Part = new Color(0.27f, 0.28f, 0.31f);
    static readonly Color PartDark = new Color(0.21f, 0.22f, 0.24f);
    static readonly Color Pressed = new Color(1f, 0.55f, 0.1f);      // orange, same idea as the cockpit display
    static readonly Color LockLine = new Color(1f, 0.75f, 0.2f);
    static readonly Color Bound = new Color(0.45f, 0.75f, 1f);       // blue = what the sub does with it

    GUIStyle titleStyle, small, tiny, boundStyle;
    void MakeStyles()
    {
        if (titleStyle != null) return;
        titleStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 13, normal = { textColor = Color.white } };
        small = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white }, clipping = TextClipping.Clip };
        tiny = new GUIStyle(EditorStyles.miniLabel) { fontSize = 9, alignment = TextAnchor.UpperCenter, normal = { textColor = new Color(0.75f, 0.75f, 0.75f) }, wordWrap = true, clipping = TextClipping.Clip };
        boundStyle = new GUIStyle(tiny) { normal = { textColor = Bound } };
    }

    // ================================================================ state kept by the window
    readonly HashSet<string> locked = new HashSet<string>();             // right-click locked buttons / hat directions
    readonly Dictionary<string, int> threeWay = new Dictionary<string, int>();   // 3-position switches: -1 front, 0 middle, +1 back
    bool holdStick, holdSlew, holdPedals;
    const string LinkKey = "NovaBall.VirtualControls.LinkLevers";
    bool linkLevers;   // both throttle levers move as one. Read from EditorPrefs in OnEnable: Unity does not allow
                       // EditorPrefs in a window's field setup, and the error there left the window's other lists empty.
    Vector2 scroll;

    // ================================================================ drawing
    const float ContentW = 1740, ContentH = 760;   // 1210 for the controls + 530 for the 3D view

    void OnGUI()
    {
        MakeStyles();
        DrawTopBar();

        scroll = GUI.BeginScrollView(new Rect(0, 46, position.width, position.height - 46), scroll, new Rect(0, 0, ContentW, ContentH));
        RefreshBindings();
        DrawStick(new Rect(8, 6, 360, 560));
        DrawThrottle(new Rect(376, 6, 540, 560));
        DrawPedals(new Rect(924, 6, 278, 560));
        DrawOutput(new Rect(8, 574, 1194, 178));
        Draw3D(new Rect(1210, 6, 522, 746));
        GUI.EndScrollView();

        ApplyThreeWaySwitches();
    }

    void DrawTopBar()
    {
        GUILayout.BeginHorizontal(EditorStyles.toolbar);
        bool on = GUILayout.Toggle(VirtualRig.Enabled, " Virtual rig ON", EditorStyles.toolbarButton, GUILayout.Width(110));
        if (on != VirtualRig.Enabled) { VirtualRig.Enabled = on; EditorPrefs.SetBool(PrefOn, on); }
        if (GUILayout.Button("Reset all", EditorStyles.toolbarButton, GUILayout.Width(70)))
        {
            VirtualRig.ResetAll(); locked.Clear(); threeWay.Clear();
        }
        GUILayout.Space(10);
        GUILayout.Label(Status("Stick", VirtualRig.StickDevice, VirtualRig.RealStick) + "    " +
                        Status("Throttle", VirtualRig.ThrottleDevice, VirtualRig.RealThrottle) + "    " +
                        Status("Pedals", VirtualRig.RudderDevice, VirtualRig.RealRudder), EditorStyles.miniLabel);
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();

        // Second line: what needs attention.
        string msg;
        if (!EditorApplication.isPlaying) msg = "Press Play. The pretend devices are plugged in only while the game runs.";
        else if (!VirtualRig.Enabled) msg = "Virtual rig is OFF.";
        else if (VirtualRig.Problem != "") msg = "Could not add a device yet: " + VirtualRig.Problem;
        else if (unmatched.Count > 0) msg = "WARNING " + unmatched.Count + " binding(s) point at a control the device does not have: " + string.Join(";  ", unmatched);
        else msg = "All Warthog / pedal bindings in SubControls find their control.  Right-click = lock a button down.";
        EditorGUILayout.LabelField(msg, unmatched.Count > 0 ? EditorStyles.boldLabel : EditorStyles.miniLabel);
    }

    static string Status(string name, InputDevice d, bool real) =>
        name + ": " + (real ? "REAL device connected" : d != null ? "virtual" : "-");

    // ---------------------------------------------------------------- joystick
    void DrawStick(Rect r)
    {
        Box(r, "JOYSTICK  (right hand)");
        float x = r.x + 12, y = r.y + 30;

        // Main stick X/Y. Screen up = pushed forward (y -1).
        Vector2 s = VirtualRig.Stick;
        s = Pad(new Rect(x, y, 190, 190), s, !holdStick, "stick");
        VirtualRig.Stick = s;
        Caption(new Rect(x, y + 192, 190, 42), "Stick  X / Y", "stick/x", "stick/y", VirtualRig.StickDevice);
        holdStick = GUI.Toggle(new Rect(x, y + 236, 190, 16), holdStick, " Hold position", EditorStyles.miniLabel);

        // H1 trim hat (the only real POV hat on the stick).
        float hx = x + 205;
        VirtualRig.StickHat = Hat8(new Rect(hx, y, 120, 120), VirtualRig.StickHat, "H1", 8);
        Caption(new Rect(hx, y + 122, 120, 30), "H1 trim hat", "hat", null, VirtualRig.StickDevice);

        // Trigger and grip buttons.
        float by = y + 262;
        Btn(new Rect(x, by, 80, 40), VirtualRig.StickButtons, 1, "TG1 trigger", VirtualRig.StickDevice);
        Btn(new Rect(x + 86, by, 80, 40), VirtualRig.StickButtons, 6, "TG2 (hard)", VirtualRig.StickDevice);
        Btn(new Rect(x + 172, by, 80, 40), VirtualRig.StickButtons, 5, "S1 index", VirtualRig.StickDevice);
        Btn(new Rect(x + 258, by, 80, 40), VirtualRig.StickButtons, 2, "S2 red", VirtualRig.StickDevice);
        Btn(new Rect(x, by + 66, 80, 40), VirtualRig.StickButtons, 3, "S3 pinkie", VirtualRig.StickDevice);
        Btn(new Rect(x + 86, by + 66, 80, 40), VirtualRig.StickButtons, 4, "S4 paddle", VirtualRig.StickDevice);

        // H2, H3, H4: 4 buttons each (H4 can also be pushed in).
        float gy = by + 130;
        Hat4(new Rect(x, gy, 100, 100), VirtualRig.StickButtons, "H2 TMS", 7, 8, 9, 10, 0, VirtualRig.StickDevice);
        Hat4(new Rect(x + 115, gy, 100, 100), VirtualRig.StickButtons, "H3 DMS", 11, 12, 13, 14, 0, VirtualRig.StickDevice);
        Hat4(new Rect(x + 230, gy, 100, 100), VirtualRig.StickButtons, "H4 CMS", 15, 16, 17, 18, 19, VirtualRig.StickDevice);
    }

    // ---------------------------------------------------------------- throttle
    void DrawThrottle(Rect r)
    {
        Box(r, "THROTTLE + BASE  (left hand)");
        float x = r.x + 12, y = r.y + 44;
        InputDevice d = VirtualRig.ThrottleDevice;
        bool[] b = VirtualRig.ThrottleButtons;

        // The two levers: top = full forward, the line across the middle = neutral (50%, the sub stops there).
        float oldL = VirtualRig.LeftLever, oldR = VirtualRig.RightLever;
        float newL = LeverSlider(new Rect(x, y, 44, 190), oldL, "lev L");
        Caption(new Rect(x - 8, y + 192, 60, 30), "Left Rz", "rz", null, d);
        float newR = LeverSlider(new Rect(x + 56, y, 44, 190), oldR, "lev R");
        Caption(new Rect(x + 48, y + 192, 60, 30), "Right Z", "z", null, d);
        // Linked: like the real throttle with its lever lock, moving either lever moves both.
        if (linkLevers)
        {
            if (newL != oldL) newR = newL;          // the left one was dragged, the right one follows
            else if (newR != oldR) newL = newR;     // the right one was dragged, the left one follows
        }
        VirtualRig.LeftLever = newL; VirtualRig.RightLever = newR;
        bool link = GUI.Toggle(new Rect(x + 118, y + 226, 100, 34), linkLevers, linkLevers ? "Levers LINKED" : "Link levers", "Button");
        if (link != linkLevers)
        {
            linkLevers = link;
            EditorPrefs.SetBool(LinkKey, link);                                   // remembered next time
            if (link) VirtualRig.LeftLever = VirtualRig.RightLever = (VirtualRig.LeftLever + VirtualRig.RightLever) * 0.5f;   // meet in the middle
        }
        Toggle(new Rect(x - 4, y + 226, 52, 34), b, 30, "L OFF", d);   // lever lifted past idle
        Toggle(new Rect(x + 52, y + 226, 52, 34), b, 29, "R OFF", d);

        // Grip: slew, coolie, mic switch, other switches.
        float gx = x + 118;
        VirtualRig.Slew = Pad(new Rect(gx, y, 100, 100), VirtualRig.Slew, !holdSlew, "slew");
        Caption(new Rect(gx, y + 102, 100, 34), "Slew X / Y", "stick/x", "stick/y", d);
        holdSlew = GUI.Toggle(new Rect(gx, y + 136, 100, 16), holdSlew, " Hold", EditorStyles.miniLabel);
        Btn(new Rect(gx, y + 154, 100, 30), b, 1, "Slew push", d);

        VirtualRig.Coolie = Hat8(new Rect(gx + 112, y, 100, 100), VirtualRig.Coolie, "CS", 4);
        Caption(new Rect(gx + 112, y + 102, 100, 30), "Coolie hat", "hat", null, d);
        Hat4(new Rect(gx + 224, y, 100, 100), b, "Mic switch", 3, 4, 5, 6, 2, d);

        float sy = y + 186;
        ThreeWayBox(new Rect(gx + 112, sy, 100, 76), "speedbrake", "Speed brake", 7, true, 8, false, d);
        ThreeWayBox(new Rect(gx + 224, sy, 100, 76), "boat", "Boat switch", 9, true, 10, true, d);
        ThreeWayBox(new Rect(gx + 336, sy, 60, 76), "china", "China hat", 11, false, 12, false, d);
        ThreeWayBox(new Rect(gx + 336, y, 60, 76), "pinky", "Pinkie", 13, true, 14, true, d);
        Btn(new Rect(gx + 336, y + 104, 60, 40), b, 15, "LTB", d);

        // Base panel switches (most of them stay where they are put).
        float py = y + 286, w = 74, h = 34;
        GUI.Label(new Rect(x, py - 20, 300, 18), "Base panel", small);
        Toggle(new Rect(x, py, w, h), b, 16, "EFL NORM", d);
        Toggle(new Rect(x + 80, py, w, h), b, 17, "EFR NORM", d);
        Toggle(new Rect(x + 160, py, w, h), b, 20, "APU START", d);
        Btn(new Rect(x + 240, py, w, h), b, 21, "L/G HORN", d);
        Toggle(new Rect(x + 320, py, w, h), b, 24, "EAC ARM", d);
        Toggle(new Rect(x + 400, py, w, h), b, 25, "RDR NRM", d);

        float qy = py + 66;
        ThreeWayBox(new Rect(x, qy, 74, 76), "eol", "Eng L  IGN/MOTOR", 31, false, 18, true, d);
        ThreeWayBox(new Rect(x + 80, qy, 74, 76), "eor", "Eng R  IGN/MOTOR", 32, false, 19, true, d);
        ThreeWayBox(new Rect(x + 160, qy, 74, 76), "flaps", "Flaps UP/DN", 22, true, 23, true, d);
        ThreeWayBox(new Rect(x + 240, qy, 74, 76), "ap", "AP PATH/ALT", 27, true, 28, true, d);
        Btn(new Rect(x + 320, qy, 74, h), b, 26, "AP ENGAGE", d);

        // Side slider on the base (the "slider" axis; the 3D view slides the same part). Top = 0.
        VirtualRig.Wheel = 1f - LeverSlider(new Rect(r.xMax - 50, py - 4, 34, 150), 1f - VirtualRig.Wheel, "wheel");   // neutral line in the middle, like the levers
        Caption(new Rect(r.xMax - 70, py + 148, 70, 30), "Side slider (N = middle)", "slider", null, d);
    }

    // ---------------------------------------------------------------- pedals
    void DrawPedals(Rect r)
    {
        Box(r, "TFRP PEDALS");
        float x = r.x + 14, y = r.y + 34;
        InputDevice d = VirtualRig.RudderDevice;

        // Rudder: drag left / right across the pedal picture.
        Rect area = new Rect(x, y, r.width - 28, 170);
        VirtualRig.Rudder = HDrag(area, VirtualRig.Rudder, !holdPedals, "rudder");
        // Picture: the pedal whose foot goes forward moves up.
        float off = VirtualRig.Rudder * 35f;
        EditorGUI.DrawRect(new Rect(area.x + 30, area.y + 60 + off, 60, 70), Part);
        EditorGUI.DrawRect(new Rect(area.xMax - 90, area.y + 60 - off, 60, 70), Part);
        GUI.Label(new Rect(area.x, area.y + 4, area.width, 18), "drag left / right  =  rudder", small);
        Caption(new Rect(x, y + 172, area.width, 30), "Rudder  (" + VirtualRig.Rudder.ToString("+0.00;-0.00") + ")", "rz", null, d);
        holdPedals = GUI.Toggle(new Rect(x, y + 204, 200, 16), holdPedals, " Hold position", EditorStyles.miniLabel);

        // Toe brakes: 0 at the bottom, pressed = up.
        float by = y + 236;
        VirtualRig.LeftBrake = VSlider(new Rect(x + 30, by, 50, 200), VirtualRig.LeftBrake, !holdPedals, "brake L", true);
        Caption(new Rect(x, by + 202, 110, 30), "Left toe brake", "stick/x", null, d);
        VirtualRig.RightBrake = VSlider(new Rect(r.xMax - 94, by, 50, 200), VirtualRig.RightBrake, !holdPedals, "brake R", true);
        Caption(new Rect(r.xMax - 124, by + 202, 110, 30), "Right toe brake", "stick/y", null, d);
    }

    // ---------------------------------------------------------------- what the sub receives
    void DrawOutput(Rect r)
    {
        Box(r, "WHAT THE SUB RECEIVES  (SubControls, live)");
        if (!EditorApplication.isPlaying) { GUI.Label(new Rect(r.x + 12, r.y + 40, 400, 20), "Press Play to see the values.", small); return; }

        string[] axes = { SubControls.ForwardBack, SubControls.Heave, SubControls.Sway, SubControls.Yaw, SubControls.Pitch, SubControls.Roll };
        float x = r.x + 12, y = r.y + 30;
        for (int i = 0; i < axes.Length; i++)
            Bar(new Rect(x + (i % 3) * 200, y + (i / 3) * 26, 190, 20), axes[i], SubControls.Axis(axes[i]), true);
        Bar(new Rect(x, y + 56, 190, 20), "Surge (all)", SubControls.Surge(), true);
        Bar(new Rect(x + 200, y + 56, 190, 20), "Lever L", SubControls.Lever(SubControls.LeftLever), false);
        Bar(new Rect(x + 400, y + 56, 190, 20), "Lever R", SubControls.Lever(SubControls.RightLever), false);
        Bar(new Rect(x + 200, y + 82, 190, 20), "Brake L", SubControls.Lever(SubControls.LeftBrake), false);
        Bar(new Rect(x + 400, y + 82, 190, 20), "Brake R", SubControls.Lever(SubControls.RightBrake), false);

        // Every button row that is held right now.
        var held = new List<string>();
        foreach (InputAction a in SubControls.Map.actions)
            if (a.type == InputActionType.Button && a.IsPressed()) held.Add(SubControls.Label(a.name));
        GUI.Label(new Rect(x + 620, y, r.width - 640, 20), "Held buttons:", small);
        GUI.Label(new Rect(x + 620, y + 20, r.width - 640, 110), held.Count == 0 ? "(none)" : string.Join("\n", held),
                  new GUIStyle(small) { alignment = TextAnchor.UpperLeft, normal = { textColor = Pressed } });
    }

    // ---------------------------------------------------------------- 3D models (VirtualControlsPreview.cs)
    void Draw3D(Rect r)
    {
        Box(r, "3D VIEW  (cockpit models)");
        Rect view = new Rect(r.x + 8, r.y + 28, r.width - 16, r.height - 58);
        Texture tex = VirtualControlsPreview.Get((int)view.width, (int)view.height);
        if (tex != null) GUI.DrawTexture(view, tex, ScaleMode.StretchToFill, false);
        else
        {
            EditorGUI.DrawRect(view, PartDark);
            string why = VirtualControlsPreview.Problem != "" ? VirtualControlsPreview.Problem : "Press Play to see the stick, throttle and pedals move.";
            GUI.Label(view, why, small);
        }

        // Left-drag in the view = turn around the controls, scroll = closer / further.
        int id = GUIUtility.GetControlID("view3d".GetHashCode(), FocusType.Passive, view);
        Event e = Event.current;
        switch (e.GetTypeForControl(id))
        {
            case EventType.MouseDown:
                if (e.button == 0 && view.Contains(e.mousePosition)) { GUIUtility.hotControl = id; e.Use(); }
                break;
            case EventType.MouseDrag:
                if (GUIUtility.hotControl == id)
                {
                    VirtualControlsPreview.Yaw += e.delta.x * 0.4f;
                    VirtualControlsPreview.Pitch = Mathf.Clamp(VirtualControlsPreview.Pitch + e.delta.y * 0.4f, -10f, 85f);
                    e.Use();
                }
                break;
            case EventType.MouseUp:
                if (GUIUtility.hotControl == id) { GUIUtility.hotControl = 0; e.Use(); }
                break;
            case EventType.ScrollWheel:
                if (view.Contains(e.mousePosition))
                {
                    VirtualControlsPreview.Distance = Mathf.Clamp(VirtualControlsPreview.Distance * (1f + e.delta.y * 0.05f), 0.3f, 4f);
                    e.Use();
                }
                break;
        }

        GUI.Label(new Rect(r.x + 8, r.yMax - 26, 300, 20), "drag = turn around,  scroll = zoom", small);
        if (GUI.Button(new Rect(r.xMax - 98, r.yMax - 26, 90, 20), "Reset view"))
        {
            VirtualControlsPreview.ResetView();
        }
    }

    // ================================================================ widgets
    void Box(Rect r, string text)
    {
        EditorGUI.DrawRect(r, Panel);
        GUI.Label(new Rect(r.x + 10, r.y + 4, r.width - 20, 20), text, titleStyle);
    }

    // A ±1 bar (centred) or 0..1 bar (from the left).
    void Bar(Rect r, string label, float v, bool centred)
    {
        EditorGUI.DrawRect(r, PartDark);
        if (centred)
        {
            float mid = r.x + r.width / 2, w = v * r.width / 2;
            EditorGUI.DrawRect(new Rect(Mathf.Min(mid, mid + w), r.y, Mathf.Abs(w), r.height), Pressed);
            EditorGUI.DrawRect(new Rect(mid, r.y, 1, r.height), Color.gray);
        }
        else EditorGUI.DrawRect(new Rect(r.x, r.y, v * r.width, r.height), Pressed);
        GUI.Label(r, label + "  " + v.ToString("+0.00;-0.00"), small);
    }

    // Two-line caption: name, then the sub action(s) bound to the control(s).
    void Caption(Rect r, string name, string control1, string control2, InputDevice d)
    {
        GUI.Label(new Rect(r.x, r.y, r.width, 13), name, tiny);
        string b = BoundTo(d, control1);
        if (control2 != null) { string b2 = BoundTo(d, control2); if (b2 != "") b = b == "" ? b2 : b + " / " + b2; }
        GUI.Label(new Rect(r.x, r.y + 12, r.width, r.height - 12), new GUIContent(b == "" ? "-" : b, b), boundStyle);
    }

    // ---- 2D pad (stick, slew). Returns -1..1 on both axes, screen up = -1 on y.
    Vector2 Pad(Rect r, Vector2 v, bool spring, string key)
    {
        int id = GUIUtility.GetControlID(key.GetHashCode(), FocusType.Passive, r);
        Event e = Event.current;
        switch (e.GetTypeForControl(id))
        {
            case EventType.MouseDown:
                if (e.button == 0 && r.Contains(e.mousePosition)) { GUIUtility.hotControl = id; v = PadValue(r, e.mousePosition); e.Use(); }
                break;
            case EventType.MouseDrag:
                if (GUIUtility.hotControl == id) { v = PadValue(r, e.mousePosition); e.Use(); }
                break;
            case EventType.MouseUp:
                if (GUIUtility.hotControl == id) { GUIUtility.hotControl = 0; if (spring) v = Vector2.zero; e.Use(); }
                break;
        }
        EditorGUI.DrawRect(r, PartDark);
        EditorGUI.DrawRect(new Rect(r.center.x, r.y, 1, r.height), Color.gray);
        EditorGUI.DrawRect(new Rect(r.x, r.center.y, r.width, 1), Color.gray);
        Vector2 p = new Vector2(r.center.x + v.x * r.width / 2, r.center.y + v.y * r.height / 2);
        EditorGUI.DrawRect(new Rect(p.x - 7, p.y - 7, 14, 14), GUIUtility.hotControl == id ? Pressed : Color.white);
        GUI.Label(new Rect(r.x, r.y + 2, r.width, 14), "fwd / up", small);
        return v;
    }

    static Vector2 PadValue(Rect r, Vector2 m) => new Vector2(
        Mathf.Clamp((m.x - r.center.x) / (r.width / 2), -1f, 1f),
        Mathf.Clamp((m.y - r.center.y) / (r.height / 2), -1f, 1f));

    // ---- a throttle lever: the normal slider, plus a neutral line at 50% that the lever clicks into when
    //      you let go near it (within 4%), so it is easy to stop exactly at neutral, like a detent.
    float LeverSlider(Rect r, float v, string key)
    {
        v = VSlider(r, v, false, key, true);
        float mid = r.yMax - 0.5f * r.height;
        EditorGUI.DrawRect(new Rect(r.x - 6, mid - 1, r.width + 12, 2), Bound);                      // the neutral line
        GUI.Label(new Rect(r.xMax - 2, mid - 8, 30, 14), "N", small);
        if (Mathf.Abs(v - 0.5f) < 0.04f && GUIUtility.hotControl == 0) v = 0.5f;               // let go near it: it sits on it
        return v;
    }

    // ---- vertical slider: 0 at the bottom, 1 at the top.
    float VSlider(Rect r, float v, bool spring, string key, bool showValue)
    {
        int id = GUIUtility.GetControlID(key.GetHashCode(), FocusType.Passive, r);
        Event e = Event.current;
        switch (e.GetTypeForControl(id))
        {
            case EventType.MouseDown:
                if (e.button == 0 && r.Contains(e.mousePosition)) { GUIUtility.hotControl = id; v = Mathf.Clamp01((r.yMax - e.mousePosition.y) / r.height); e.Use(); }
                break;
            case EventType.MouseDrag:
                if (GUIUtility.hotControl == id) { v = Mathf.Clamp01((r.yMax - e.mousePosition.y) / r.height); e.Use(); }
                break;
            case EventType.MouseUp:
                if (GUIUtility.hotControl == id) { GUIUtility.hotControl = 0; if (spring) v = 0f; e.Use(); }
                break;
        }
        EditorGUI.DrawRect(r, PartDark);
        EditorGUI.DrawRect(new Rect(r.x, r.yMax - v * r.height, r.width, v * r.height), new Color(1f, 0.55f, 0.1f, 0.35f));
        EditorGUI.DrawRect(new Rect(r.x - 3, r.yMax - v * r.height - 5, r.width + 6, 10), GUIUtility.hotControl == id ? Pressed : Color.white);
        if (showValue) GUI.Label(new Rect(r.x - 10, r.y - 16, r.width + 20, 14), (v * 100f).ToString("0") + "%", small);
        return v;
    }

    // ---- horizontal drag area: -1 left .. +1 right.
    float HDrag(Rect r, float v, bool spring, string key)
    {
        int id = GUIUtility.GetControlID(key.GetHashCode(), FocusType.Passive, r);
        Event e = Event.current;
        switch (e.GetTypeForControl(id))
        {
            case EventType.MouseDown:
                if (e.button == 0 && r.Contains(e.mousePosition)) { GUIUtility.hotControl = id; v = Mathf.Clamp((e.mousePosition.x - r.center.x) / (r.width / 2), -1f, 1f); e.Use(); }
                break;
            case EventType.MouseDrag:
                if (GUIUtility.hotControl == id) { v = Mathf.Clamp((e.mousePosition.x - r.center.x) / (r.width / 2), -1f, 1f); e.Use(); }
                break;
            case EventType.MouseUp:
                if (GUIUtility.hotControl == id) { GUIUtility.hotControl = 0; if (spring) v = 0f; e.Use(); }
                break;
        }
        EditorGUI.DrawRect(r, PartDark);
        EditorGUI.DrawRect(new Rect(r.center.x + v * r.width / 2 - 2, r.y, 4, r.height), GUIUtility.hotControl == id ? Pressed : Color.gray);
        return v;
    }

    // ---- momentary cell: true while the left mouse is held on it, or while locked (right-click).
    bool Momentary(Rect r, string key, string text, string sub)
    {
        int id = GUIUtility.GetControlID(key.GetHashCode(), FocusType.Passive, r);
        Event e = Event.current;
        switch (e.GetTypeForControl(id))
        {
            case EventType.MouseDown:
                if (!r.Contains(e.mousePosition)) break;
                if (e.button == 1) { if (!locked.Remove(key)) locked.Add(key); e.Use(); }
                else if (e.button == 0) { GUIUtility.hotControl = id; e.Use(); }
                break;
            case EventType.MouseUp:
                if (GUIUtility.hotControl == id) { GUIUtility.hotControl = 0; e.Use(); }
                break;
        }
        bool on = GUIUtility.hotControl == id || locked.Contains(key);
        Cell(r, text, sub, on, locked.Contains(key));
        return on;
    }

    void Cell(Rect r, string text, string sub, bool on, bool isLocked)
    {
        if (isLocked) EditorGUI.DrawRect(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), LockLine);
        EditorGUI.DrawRect(r, on ? Pressed : Part);
        GUI.Label(new Rect(r.x, r.y, r.width, sub == null ? r.height : r.height * 0.55f), text, small);
        if (sub != null) GUI.Label(new Rect(r.x, r.y + r.height * 0.5f, r.width, r.height * 0.5f), sub, tiny);
    }

    // A momentary button with its number and the action bound to it underneath.
    void Btn(Rect r, bool[] buttons, int n, string name, InputDevice d)
    {
        buttons[n] = Momentary(r, name + n, name, "#" + n);
        BoundLabel(new Rect(r.x - 4, r.yMax, r.width + 8, 24), d, n);
    }

    // A switch that stays where it is put: left-click toggles.
    void Toggle(Rect r, bool[] buttons, int n, string name, InputDevice d)
    {
        int id = GUIUtility.GetControlID((name + n).GetHashCode(), FocusType.Passive, r);
        Event e = Event.current;
        if (e.GetTypeForControl(id) == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition)) { buttons[n] = !buttons[n]; e.Use(); }
        Cell(r, name, "#" + n + (buttons[n] ? "  ON" : "  off"), buttons[n], false);
        BoundLabel(new Rect(r.x - 4, r.yMax, r.width + 8, 24), d, n);
    }

    void BoundLabel(Rect r, InputDevice d, int n)
    {
        string b = BoundTo(d, n == 1 ? "trigger" : "button" + n);   // Unity calls button 1 "trigger" on every HID joystick
        if (b != "") GUI.Label(r, new GUIContent(b, b), boundStyle);
    }

    // 4 buttons (+ optional push) laid out as a cross.
    void Hat4(Rect r, bool[] buttons, string name, int up, int right, int down, int left, int push, InputDevice d)
    {
        float c = r.width / 3;
        buttons[up] = Momentary(new Rect(r.x + c, r.y, c - 2, c - 2), name + up, "▲", "#" + up);
        buttons[right] = Momentary(new Rect(r.x + 2 * c, r.y + c, c - 2, c - 2), name + right, "▶", "#" + right);
        buttons[down] = Momentary(new Rect(r.x + c, r.y + 2 * c, c - 2, c - 2), name + down, "▼", "#" + down);
        buttons[left] = Momentary(new Rect(r.x, r.y + c, c - 2, c - 2), name + left, "◀", "#" + left);
        if (push > 0) buttons[push] = Momentary(new Rect(r.x + c, r.y + c, c - 2, c - 2), name + push, "push", "#" + push);
        else GUI.Label(new Rect(r.x + c, r.y + c, c, c), name.Split(' ')[0], small);
        GUI.Label(new Rect(r.x, r.yMax, r.width, 13), name, tiny);
        // Which sub actions the 4/5 buttons drive (hover for the full text).
        var parts = new List<string>();
        foreach (int n in new[] { up, right, down, left, push })
            if (n > 0) { string b = BoundTo(d, "button" + n); if (b != "") parts.Add("#" + n + " " + b); }
        string all = string.Join(", ", parts);
        GUI.Label(new Rect(r.x - 6, r.yMax + 12, r.width + 12, 26), new GUIContent(all, all), boundStyle);
    }

    // 8-way POV hat as a 3x3 grid. Returns -1 centred, 0 up ... 7 up-left (clockwise).
    // ways = 8 for the trim hat, 4 for the coolie switch (no diagonals).
    int Hat8(Rect r, int dir, string key, int ways)
    {
        // grid cell (col,row) -> direction number
        int[,] map = { { 7, 0, 1 }, { 6, -1, 2 }, { 5, 4, 3 } };
        float c = r.width / 3;
        int result = -1;
        for (int row = 0; row < 3; row++)
            for (int col = 0; col < 3; col++)
            {
                int d = map[row, col];
                if (d < 0) { EditorGUI.DrawRect(new Rect(r.x + c, r.y + c, c - 2, c - 2), PartDark); continue; }
                if (ways == 4 && d % 2 == 1) continue;            // no diagonals on a 4-way hat
                string[] arrows = { "▲", "◥", "▶", "◢", "▼", "◣", "◀", "◤" };
                if (Momentary(new Rect(r.x + col * c, r.y + row * c, c - 2, c - 2), key + d, arrows[d], null) && result < 0) result = d;
            }
        return result;
    }

    // 3-position switch: front / middle / back. Each end is either latching (stays) or momentary (springs to middle).
    void ThreeWayBox(Rect r, string key, string name, int front, bool frontLatches, int back, bool backLatches, InputDevice d)
    {
        threeWay.TryGetValue(key, out int pos);
        float h = (r.height - 14) / 3;
        int newPos = pos;
        // front cell
        Rect f = new Rect(r.x, r.y, r.width, h - 2), m = new Rect(r.x, r.y + h, r.width, h - 2), b = new Rect(r.x, r.y + 2 * h, r.width, h - 2);
        newPos = Side(f, key + "f", "#" + front + (frontLatches ? "" : " (hold)"), pos == -1, frontLatches, -1, newPos);
        int midId = GUIUtility.GetControlID((key + "m").GetHashCode(), FocusType.Passive, m);
        if (Event.current.GetTypeForControl(midId) == EventType.MouseDown && Event.current.button == 0 && m.Contains(Event.current.mousePosition)) { newPos = 0; Event.current.Use(); }
        Cell(m, "middle", null, false, false);
        newPos = Side(b, key + "b", "#" + back + (backLatches ? "" : " (hold)"), pos == 1, backLatches, 1, newPos);
        threeWay[key] = newPos;
        string bound = BoundTo(d, "button" + front) + (BoundTo(d, "button" + back) == "" ? "" : " / " + BoundTo(d, "button" + back));
        GUI.Label(new Rect(r.x - 6, r.yMax - 12, r.width + 12, 13), name, tiny);
        if (bound.Trim(' ', '/') != "") GUI.Label(new Rect(r.x - 6, r.yMax, r.width + 12, 24), new GUIContent(bound.Trim(' ', '/'), bound), boundStyle);
        threeWayButtons[key] = (front, back);
    }

    // One end of a 3-position switch. Latching: click to go there. Momentary: there only while held (or locked).
    int Side(Rect r, string key, string text, bool isThere, bool latches, int value, int pos)
    {
        if (latches)
        {
            int id = GUIUtility.GetControlID(key.GetHashCode(), FocusType.Passive, r);
            Event e = Event.current;
            if (e.GetTypeForControl(id) == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition)) { pos = value; e.Use(); }
            Cell(r, text, null, isThere, false);
            return pos;
        }
        bool held = Momentary(r, key, text, null);
        if (held) return value;
        return pos == value ? 0 : pos;          // let go -> spring back to the middle
    }

    // 3-position switches write their two button numbers here every frame.
    readonly Dictionary<string, (int front, int back)> threeWayButtons = new Dictionary<string, (int, int)>();
    void ApplyThreeWaySwitches()
    {
        foreach (var kv in threeWayButtons)
        {
            threeWay.TryGetValue(kv.Key, out int pos);
            VirtualRig.ThrottleButtons[kv.Value.front] = pos == -1;
            VirtualRig.ThrottleButtons[kv.Value.back] = pos == 1;
        }
    }

    // ================================================================ which sub action uses which control
    // control -> "Forward, Roll port" etc. Rebuilt twice a second (bindings can change in the F10 menu).
    readonly Dictionary<InputControl, string> boundNames = new Dictionary<InputControl, string>();
    readonly List<string> unmatched = new List<string>();
    double nextBindingRefresh;

    void RefreshBindings()
    {
        if (Event.current.type != EventType.Layout || EditorApplication.timeSinceStartup < nextBindingRefresh) return;
        nextBindingRefresh = EditorApplication.timeSinceStartup + 0.5;
        boundNames.Clear();
        unmatched.Clear();
        if (!EditorApplication.isPlaying) return;

        foreach (InputAction a in SubControls.Map.actions)
        {
            // Which of our devices' controls does this row use?
            foreach (InputControl c in a.controls)
            {
                InputControl key = c;
                boundNames.TryGetValue(key, out string s);
                string label = SubControls.Label(a.name);
                if (s == null) boundNames[key] = label;
                else if (!s.Contains(label)) boundNames[key] = s + ", " + label;
            }
            // Bindings aimed at a Warthog / pedal control that does not exist (e.g. a typo, "button33").
            foreach (InputBinding b in a.bindings)
            {
                string p = b.effectivePath;
                if (string.IsNullOrEmpty(p)) continue;
                InputDevice target = p.Contains("{" + ControllerTagger.Stick + "}") ? VirtualRig.StickDevice
                                   : p.Contains("{" + ControllerTagger.Throttle + "}") ? VirtualRig.ThrottleDevice
                                   : p.Contains("{" + ControllerTagger.Rudder + "}") ? VirtualRig.RudderDevice : null;
                if (target == null) continue;
                bool found = false;
                using (var list = InputSystem.FindControls(p))
                    foreach (InputControl c in list) if (c.device == target) { found = true; break; }
                if (!found) unmatched.Add(SubControls.Label(a.name) + " -> " + p);
            }
        }
    }

    // The sub actions bound to one control (or its parent: binding "stick/x" also shows on the stick).
    string BoundTo(InputDevice d, string controlPath)
    {
        if (d == null || controlPath == null) return "";
        InputControl c = d.TryGetChildControl(controlPath);
        if (c == null) return "";
        var names = new List<string>();
        foreach (var kv in boundNames)
            if (kv.Key == c || kv.Key.parent == c) names.Add(kv.Value);
        return string.Join(", ", names);
    }
}
