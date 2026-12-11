using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

// SubControls
// -----------
// The ONE list of everything the pilot can do, with default bindings for the keyboard, the
// Warthog stick, the Warthog throttle and the TFRP pedals. Sub scripts never ask for a key or a
// button directly; they ask this class, e.g. SubControls.Held(SubControls.Boost).
//
// ONE ROW = ONE MOVEMENT. A two-way movement such as Roll is split into two rows,
// "Roll: list to port" and "Roll: list to starboard". Every row has exactly TWO binding slots
// (e.g. a key AND a Warthog button/axis), and each slot can be changed on its own in the
// Controls menu (F10).
//
// An analog axis (stick, slew, pedals) can still drive a movement row: the row only uses the
// half of the axis that points its way. When you rebind with the stick, just move it the way
// you want that movement to go; the menu works out the direction for you.
//
// The sub scripts don't need to know about the split: SubControls.Axis(SubControls.Roll)
// still returns -1..1 (starboard row minus port row).
//
// Changes are saved in controls_v2.json when "Apply changes" is pressed and loaded on every start
// (see SavePath for where), so the defaults below are only a starting point.
public static class SubControls
{
    // ================================================================ names
    // ---- Two-way movements: the name the sub scripts ask for with Axis(...) (-1..1) ----
    public const string ForwardBack = "Surge";
    public const string Heave = "Heave";
    public const string Sway = "Sway";
    public const string Yaw = "Yaw";
    public const string Pitch = "Pitch";
    public const string Roll = "Roll";

    // ---- ...and the two one-way rows each of them is made of (shown in the Controls menu) ----
    // In each pair the first name is shown first in the menu.
    public const string SurgeAhead = "Forward (main propeller ahead)";
    public const string SurgeAstern = "Back (main propeller astern)";
    public const string HeaveDive = "Heave (ballast tanks): dive";
    public const string HeaveRise = "Heave (ballast tanks): rise";
    public const string SwayPort = "Sway (side thrusters): port";
    public const string SwayStarboard = "Sway (side thrusters): starboard";
    public const string YawPort = "Yaw (rudder): turn to port";
    public const string YawStarboard = "Yaw (rudder): turn to starboard";
    public const string PitchUp = "Pitch (hydroplanes): bow up";
    public const string PitchDown = "Pitch (hydroplanes): bow down";
    public const string RollPort = "Roll (trim tanks): list to port";
    public const string RollStarboard = "Roll (trim tanks): list to starboard";

    // ---- Propulsion levers (0..1: idle .. full) ----
    public const string LeftLever = "Propeller throttle (port)";
    public const string RightLever = "Propeller throttle (starboard)";
    public const string LeftBrake = "Astern / braking (port pedal)";
    public const string RightBrake = "Astern / braking (starboard pedal)";

    // ---- Buttons ----
    public const string Reverse = "Astern gear (hold)";
    public const string Boost = "Flank speed (hold)";
    public const string Level = "Level out / even keel (hold)";
    public const string AllStop = "All stop";
    public const string LightsToggle = "Headlights (press to toggle)";
    public const string LightsSwitch = "Headlights (on/off switch)";
    public const string SonarPing = "Active sonar ping";
    public const string SwitchCamera = "Switch camera";
    public const string Release = "Release from crane";   // intro: the crane claw lets go of the sub (GameFlowManager)
    public const string ReturnToCrane = "Return to crane (hold)";   // reset: back onto the crane claw (GameFlowManager)
    // How many binding slots every row has.
    public const int Slots = 2;

    // Short-cuts for the device part of a path. "{...}" = only the device with that label (see ControllerTagger).
    const string S = "<Joystick>{" + ControllerTagger.Stick + "}/";
    const string T = "<Joystick>{" + ControllerTagger.Throttle + "}/";
    const string R = "<Joystick>{" + ControllerTagger.Rudder + "}/";
    public const string DZ = "axisDeadzone(min=0.08)";   // ignore tiny movements around the centre
    const string SlewDZ = "axisDeadzone(min=0.2)";       // the throttle's slew mini-stick is twitchy, so a bigger dead zone
    const string HalfAxis = "clamp(min=0,max=1)";        // keep only the half of the axis that points this row's way

    // Two-way movement name -> (its -1 row, its +1 row). Axis() uses it; ControlConflicts too.
    static readonly Dictionary<string, (string neg, string pos)> pairs = new Dictionary<string, (string, string)>();
    // Rows that belong to a two-way movement (the menu uses this to work out the stick direction on rebind).
    static readonly HashSet<string> directionRows = new HashSet<string>();

    static InputActionMap map;

    // The map, built on first use. ControlsMenu reads it to list every action and binding.
    public static InputActionMap Map { get { if (map == null) Build(); return map; } }

    // ---- Where the bindings are saved (press "Apply changes" in the F10 menu) ----
    // New file name on purpose: the old controls.json was written for the old two-way rows and can't be read any more.
    const string FileName = "controls_v2.json";

    // IN THE EDITOR: Assets/StreamingAssets/controls_v2.json. Unity copies StreamingAssets into every build,
    //   so the bindings you set up in the Editor become the starting bindings of the .exe.
    // IN THE .EXE: next to the .exe (e.g. BUILD/controls_v2.json), so copying the whole BUILD folder to the
    //   lab PC carries the bindings with it.
    public static string SavePath => Application.isEditor
        ? ShippedPath
        : Path.Combine(Directory.GetParent(Application.dataPath).FullName, FileName);

    // The copy that ships inside the build (StreamingAssets). Used by the .exe when it has no file of its own yet.
    static string ShippedPath => Path.Combine(Application.streamingAssetsPath, FileName);

    // Backup place if the .exe folder can't be written to (e.g. under Program Files):
    // %USERPROFILE%\AppData\LocalLow\<Company>\<Product>\controls_v2.json
    static string FallbackPath => Path.Combine(Application.persistentDataPath, FileName);

    // The file that is actually read at start: the first one that exists, in this order.
    public static string LoadedFrom
    {
        get
        {
            foreach (string p in new[] { SavePath, FallbackPath, ShippedPath })
                if (File.Exists(p)) return p;
            return null;   // nothing saved yet: the defaults written in Build() are used
        }
    }

    // Build when the game starts so the controls are ready before the sub's first Update.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Init()
    {
        if (map != null) { map.Disable(); map.Dispose(); map = null; }   // fresh start each Play (domain reload off)
        Build();
    }

    static void Build()
    {
        map = new InputActionMap("Submarine");
        pairs.Clear();
        directionRows.Clear();

        // ---------- MOVEMENTS (one row per direction) ----------
        // TwoWay(name, -1 row, +1 row, key for -1, key for +1, analog axis, is that axis reversed?)
        // The analog axis goes in the 2nd slot of both rows, each row using its own half.
        TwoWay(ForwardBack, SurgeAstern, SurgeAhead, "<Keyboard>/s", "<Keyboard>/w", positiveFirst: true);   // Forward row above Back; levers also drive surge, see Surge()
        TwoWay(Heave, HeaveDive, HeaveRise, "<Keyboard>/leftCtrl", "<Keyboard>/space", T + "stick/y", false, SlewDZ);   // throttle slew up/down
        TwoWay(Sway, SwayPort, SwayStarboard, "<Keyboard>/q", "<Keyboard>/e", T + "stick/x", false, SlewDZ);         // throttle slew left/right
        TwoWay(Yaw, YawPort, YawStarboard, "<Keyboard>/a", "<Keyboard>/d", R + "rz", false);                         // pedals: slide = rudder
        TwoWay(Pitch, PitchUp, PitchDown, "<Keyboard>/upArrow", "<Keyboard>/downArrow", S + "stick/y", true);        // stick forward = Up arrow
        TwoWay(Roll, RollPort, RollStarboard, "<Keyboard>/c", "<Keyboard>/z", S + "stick/x", true);                  // stick right = C

        // ---------- LEVERS (read as 0 = idle .. 1 = full) ----------
        // Warthog levers send 0 at full forward and the maximum at idle, so they are inverted.
        LeverRow(LeftLever, T + "rz", "invert");          // left lever = Rz
        LeverRow(RightLever, T + "z", "invert");          // right lever = Z
        LeverRow(LeftBrake, R + "stick/x", "");           // TFRP left toe brake (X; check on the device)
        LeverRow(RightBrake, R + "stick/y", "");          // TFRP right toe brake (Y; check on the device)

        // ---------- BUTTONS (slot 1, slot 2; "" = empty) ----------
        Button(Reverse, T + "button10", "");                         // boat switch back (latches)
        Button(Boost, "<Keyboard>/leftShift", T + "button15");
        Button(Level, "<Keyboard>/l", S + "button4");                // stick paddle lever S4
        Button(AllStop, "<Keyboard>/x", S + "button2");              // stick red button S2 (key moved R -> X: R is now Release)
        Button(LightsToggle, "<Keyboard>/f", "");
        Button(LightsSwitch, T + "button24", "");                    // EAC toggle: up = lights on, down = off
        Button(SonarPing, "<Keyboard>/tab", S + "trigger");          // stick trigger TG1
        Button(SwitchCamera, "<Keyboard>/v", S + "button19");        // stick H4 pushed in
        Button(Release, "<Keyboard>/r", "");                         // drop the sub from the crane at the start
        Button(ReturnToCrane, "<Keyboard>/backspace", "");          // hold to reset to the crane; map a HOTAS button in F10

        Load();          // apply the player's saved changes on top of the defaults
        map.Enable();
    }

    // ================================================================ helpers used by Build

    // A two-way movement becomes two one-way rows. Each row reads 0 (not moving) .. 1 (full).
    static void TwoWay(string axisName, string negRow, string posRow, string negKey, string posKey,
                       string analog = null, bool analogReversed = false, string deadzone = DZ, bool positiveFirst = false)
    {
        // The menu lists rows in the order they are created, so create the +1 row first if asked
        // (e.g. Forward above Back).
        if (positiveFirst) { MakeRow(posRow, posKey, analog, analogReversed, deadzone); MakeRow(negRow, negKey, analog, !analogReversed, deadzone); }
        else { MakeRow(negRow, negKey, analog, !analogReversed, deadzone); MakeRow(posRow, posKey, analog, analogReversed, deadzone); }

        pairs[axisName] = (negRow, posRow);
        directionRows.Add(negRow);
        directionRows.Add(posRow);

    }

    // One movement row: slot 1 = key, slot 2 = analog axis (or empty).
    // flip = true when this row wants the axis' negative half
    // (-1 row: flipped unless the axis was already reversed; +1 row: flipped only if reversed).
    static void MakeRow(string row, string key, string analog, bool flip, string deadzone)
    {
        InputAction a = RowAction(row);
        Add(a, key, "");
        Add(a, analog, analog == null ? "" : HalfAxisProcessors(flip, deadzone));
    }

    // Processors for an analog axis on a one-way row: dead zone, then flip if needed, then keep the 0..1 half.
    // (Processors run left to right.)
    public static string HalfAxisProcessors(bool flip, string deadzone = DZ) =>
        deadzone + (flip ? ",invert" : "") + "," + HalfAxis;

    // A lever / toe brake: one analog axis in slot 1, slot 2 free.
    static void LeverRow(string name, string path, string processors)
    {
        InputAction a = RowAction(name);
        Add(a, path, processors);
        Add(a, "", "");
    }

    // "Value" type so the strongest input wins when both slots are used at once.
    static InputAction RowAction(string name) => map.AddAction(name, InputActionType.Value, expectedControlLayout: "Axis");

    // A button row with exactly two slots ("" = empty slot the Controls menu can fill).
    static void Button(string name, string slot1, string slot2)
    {
        InputAction a = map.AddAction(name, InputActionType.Button);
        Add(a, slot1, "");
        Add(a, slot2, "");
    }

    // Adds one slot. null/"" path = empty slot. Processors only added when there are some.
    static void Add(InputAction a, string path, string processors)
    {
        var b = a.AddBinding(path ?? "");
        if (!string.IsNullOrEmpty(processors)) b.WithProcessors(processors);
    }

    // ================================================================ info for the menu / conflict check

    // What the menu SHOWS for each row: the sailor's word plus the plain word in brackets.
    // Only the text on screen changes; the row's real name (used in controls_v2.json and by the sub
    // scripts) stays the same, so bindings that were already saved still load.
    static readonly Dictionary<string, string> labels = new Dictionary<string, string>
    {
        { SurgeAhead,    "Forward (go ahead)" },
        { SurgeAstern,   "Back (astern / reverse)" },
        { HeaveDive,     "Dive (sink / go down)" },
        { HeaveRise,     "Rise (go up)" },
        { SwayPort,      "Sway port (slide left)" },
        { SwayStarboard, "Sway starboard (slide right)" },
        { YawPort,       "Yaw port (turn left)" },
        { YawStarboard,  "Yaw starboard (turn right)" },
        { PitchUp,       "Pitch bow up (nose up)" },
        { PitchDown,     "Pitch bow down (nose down)" },
        { RollPort,      "Roll port (tilt left)" },
        { RollStarboard, "Roll starboard (tilt right)" },
        { LeftLever,     "Throttle lever port (left)" },
        { RightLever,    "Throttle lever starboard (right)" },
        { LeftBrake,     "Toe brake port (left pedal)" },
        { RightBrake,    "Toe brake starboard (right pedal)" },
        { Reverse,       "Astern gear, hold (levers go backwards)" },
        { Boost,         "Flank speed, hold (top speed)" },
        { Level,         "Even keel, hold (level the sub)" },
        { AllStop,       "All stop (brake to a halt)" },
        { LightsToggle,  "Headlights (press: on / off)" },
        { LightsSwitch,  "Headlights (switch: up on, down off)" },
        { SonarPing,     "Sonar ping" },
        { SwitchCamera,  "Switch camera (inside / outside)" },
        { Release,       "Release (crane drops the sub)" },
        { ReturnToCrane, "Return to crane (hold 1.5 s: reset the dive)" },
    };

    // The on-screen text for a row (falls back to its real name if it has no label).
    public static string Label(string actionName) => labels.TryGetValue(actionName, out string l) ? l : actionName;

    // True for rows that are one direction of a two-way movement (e.g. "Roll: list to port").
    public static bool IsDirectionRow(string actionName) { if (map == null) Build(); return directionRows.Contains(actionName); }

    // True for the lever / toe-brake rows.
    public static bool IsLeverRow(string actionName) =>
        actionName == LeftLever || actionName == RightLever || actionName == LeftBrake || actionName == RightBrake;

    // The two-way movement a row belongs to ("Roll" for both Roll rows), or null.
    public static string MovementOf(string actionName)
    {
        if (map == null) Build();
        foreach (var p in pairs)
            if (p.Value.neg == actionName || p.Value.pos == actionName) return p.Key;
        return null;
    }

    // ================================================================ reading (used by the sub scripts)
    public static InputAction Get(string name) => Map.FindAction(name);

    // A two-way movement (-1..1) = its +1 row minus its -1 row. Any other row: its own value.
    public static float Axis(string name)
    {
        if (map == null) Build();
        if (pairs.TryGetValue(name, out var p))
            return Mathf.Clamp(Row(p.pos) - Row(p.neg), -1f, 1f);
        return Get(name)?.ReadValue<float>() ?? 0f;
    }

    static float Row(string name) => Mathf.Clamp01(Get(name)?.ReadValue<float>() ?? 0f);

    public static bool Held(string name) => Get(name)?.IsPressed() ?? false;
    public static bool Pressed(string name) => Get(name)?.WasPressedThisFrame() ?? false;
    public static bool Released(string name) => Get(name)?.WasReleasedThisFrame() ?? false;

    // A lever / toe brake as 0 (idle) .. 1 (full). Axes report -1..1, so they are shifted to 0..1.
    // A plain button bound here (e.g. a key) counts as 0 or 1. Nothing connected = 0.
    public static float Lever(string name)
    {
        InputAction a = Get(name);
        // No control connected, or not moved/reported yet (e.g. window lost focus and the device was
        // reset): treat as idle, so the sub never drives off on its own.
        if (a == null || a.activeControl == null) return 0f;
        InputControl c = a.activeControl;
        float v = a.ReadValue<float>();
        if (c is ButtonControl) return Mathf.Clamp01(v);
        return Mathf.Clamp01((v + 1f) * 0.5f);
    }

    // Where the throttle levers' "stop" is.
    // true  = the MIDDLE of the lever travel is neutral: push forward = ahead, pull back = astern (zem, 2026-12-11).
    // false = the old way: lever fully back = stop, forward = ahead, astern only while Reverse is held.
    public static bool LeverNeutralAtMiddle = true;
    const float NeutralDeadZone = 0.05f;   // +-5% around the middle still counts as stop (a real lever never sits exactly at 50%)

    // One lever as the sub should use it: 0..1 (old way) or -1 astern .. 0 stop .. +1 ahead (middle-neutral).
    static float LeverDrive(string name)
    {
        if (!LeverNeutralAtMiddle) return Lever(name);
        InputAction a = Get(name);
        if (a == null || a.activeControl == null) return 0f;          // not reported yet: stop (never full astern by accident)
        float centred = Lever(name) * 2f - 1f;                         // 0..1 -> -1..1, 0.5 -> 0
        if (Mathf.Abs(centred) < NeutralDeadZone) return 0f;
        // rescale so just outside the dead zone is still a gentle push, and the ends are still full power
        return Mathf.Sign(centred) * (Mathf.Abs(centred) - NeutralDeadZone) / (1f - NeutralDeadZone);
    }

    // Forward / back for the sub, all sources combined (-1..1):
    // keyboard W/S + throttle levers (average, reversed while Reverse is held) - toe brakes.
    public static float Surge()
    {
        float levers = 0f; int count = 0;
        if (Get(LeftLever).controls.Count > 0) { levers += LeverDrive(LeftLever); count++; }
        if (Get(RightLever).controls.Count > 0) { levers += LeverDrive(RightLever); count++; }
        if (count > 0) levers /= count;
        if (Held(Reverse)) levers = -levers;
        float brake = Mathf.Max(Lever(LeftBrake), Lever(RightBrake));
        return Mathf.Clamp(Axis(ForwardBack) + levers - brake, -1f, 1f);
    }

    // ================================================================ saving
    // Our own small file: one entry per changed slot (row name + slot number + what it is bound to).
    // Simpler and sturdier than Unity's override JSON, which matches slots by ids that change every start.
    [System.Serializable] class SavedSlot { public string action; public int slot; public string path; public string processors; }
    [System.Serializable] class SavedFile { public int version = 2; public List<SavedSlot> slots = new List<SavedSlot>(); }

    public static void Save()
    {
        var file = new SavedFile();
        foreach (InputAction a in Map.actions)
            for (int i = 0; i < a.bindings.Count; i++)
            {
                InputBinding b = a.bindings[i];
                if (b.overridePath == null && b.overrideProcessors == null) continue;   // still the default
                file.slots.Add(new SavedSlot { action = a.name, slot = i, path = b.effectivePath ?? "", processors = b.effectiveProcessors ?? "" });
            }
        string json = JsonUtility.ToJson(file, true);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SavePath));   // e.g. creates Assets/StreamingAssets the first time
            File.WriteAllText(SavePath, json);
            Debug.Log("[SubControls] Saved " + SavePath);
        }
        catch (System.Exception e)
        {
            // Folder not writable: save to the user's AppData instead (still loaded on the next start).
            File.WriteAllText(FallbackPath, json);
            Debug.LogWarning("[SubControls] Could not write " + SavePath + " (" + e.Message + "), saved to " + FallbackPath);
        }
    }

    // Throw away changes that were not applied: back to the defaults + whatever the saved file says.
    public static void ReloadSaved()
    {
        Map.RemoveAllBindingOverrides();
        Load();
    }

    static void Load()
    {
        string path = LoadedFrom;
        if (path == null) return;
        try
        {
            var file = JsonUtility.FromJson<SavedFile>(File.ReadAllText(path));
            if (file?.slots == null) return;
            foreach (SavedSlot s in file.slots)
            {
                InputAction a = map.FindAction(s.action);
                if (a == null || s.slot < 0 || s.slot >= a.bindings.Count) continue;   // row renamed/removed: skip it
                a.ApplyBindingOverride(s.slot, new InputBinding { overridePath = s.path ?? "", overrideProcessors = s.processors ?? "" });
            }
        }
        catch (System.Exception e) { Debug.LogWarning("[SubControls] Could not read " + path + ": " + e.Message); }
    }

    // Back to the defaults written above. Like any other change, it is only kept after "Apply changes".
    public static void ResetAll() => Map.RemoveAllBindingOverrides();
}
