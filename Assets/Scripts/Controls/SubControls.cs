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
// Every binding can be changed while the game runs (ControlsMenu, F10). Changes are saved as
// "overrides" in controls.json next to the build's save data and loaded on the next start,
// so the defaults below are only a starting point.
public static class SubControls
{
    // ---- Action names (shown in the Controls menu, also used as keys in controls.json) ----
    // Linear movements (-1..1)
    public const string ForwardBack = "Surge (main propeller): astern / ahead";
    public const string Heave = "Heave (ballast tanks): dive / rise";
    public const string Sway = "Sway (side thrusters): port / starboard";
    // Rotational movements (-1..1)
    public const string Yaw = "Yaw (rudder): turn to port / starboard";
    public const string Pitch = "Pitch (hydroplanes): bow up / bow down";
    public const string Roll = "Roll (trim tanks): list to port / starboard";
    // Propulsion levers (0..1: idle .. full)
    public const string LeftLever = "Propeller throttle (port)";
    public const string RightLever = "Propeller throttle (starboard)";
    public const string LeftBrake = "Astern / braking (port pedal)";
    public const string RightBrake = "Astern / braking (starboard pedal)";
    // Buttons
    public const string Reverse = "Astern gear (hold)";
    public const string Boost = "Flank speed (hold)";
    public const string Level = "Level out / even keel (hold)";
    public const string AllStop = "All stop";
    public const string LightsToggle = "Headlights (press to toggle)";
    public const string LightsSwitch = "Headlights (on/off switch)";
    public const string SonarPing = "Active sonar ping";
    public const string SwitchCamera = "Switch camera";

    // Short-cuts for the device part of a path. "{...}" = only the device with that label (see ControllerTagger).
    const string S = "<Joystick>{" + ControllerTagger.Stick + "}/";
    const string T = "<Joystick>{" + ControllerTagger.Throttle + "}/";
    const string R = "<Joystick>{" + ControllerTagger.Rudder + "}/";
    const string DZ = "axisDeadzone(min=0.08)";   // ignore tiny movements around the centre

    static InputActionMap map;

    // The map, built on first use. ControlsMenu reads it to list every action and binding.
    public static InputActionMap Map { get { if (map == null) Build(); return map; } }

    // Where the player's changes are saved. In a build: %USERPROFILE%\AppData\LocalLow\<Company>\<Product>\controls.json
    public static string SavePath => Path.Combine(Application.persistentDataPath, "controls.json");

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

        // ---------- AXES ----------
        // Keyboard pairs use a "1D axis" composite: negative key = -1, positive key = +1.
        InputAction a;

        a = AxisAction(ForwardBack);
        Keys(a, "<Keyboard>/s", "<Keyboard>/w");
        Spare(a);

        a = AxisAction(Yaw);
        Keys(a, "<Keyboard>/a", "<Keyboard>/d");
        a.AddBinding(R + "rz").WithProcessor(DZ);               // pedals: slide = rudder (Rz axis)
        a.AddBinding(S + "hat/x");                              // stick H1 hat left/right (backup)
        Spare(a);

        a = AxisAction(Pitch);                                        // +1 = Down arrow
        Keys(a, "<Keyboard>/upArrow", "<Keyboard>/downArrow");
        a.AddBinding(S + "stick/y").WithProcessors("invert," + DZ);   // push stick forward = same as Up arrow
        Spare(a);

        a = AxisAction(Roll);                                         // +1 = Z, -1 = C
        Keys(a, "<Keyboard>/c", "<Keyboard>/z");
        a.AddBinding(S + "stick/x").WithProcessors("invert," + DZ);   // stick right = same as C
        Spare(a);

        a = AxisAction(Heave);                                        // +1 = up (Space)
        Keys(a, "<Keyboard>/leftCtrl", "<Keyboard>/space");
        a.AddBinding(T + "stick/y").WithProcessor("axisDeadzone(min=0.2)");   // throttle slew mini-stick up/down
        a.AddBinding(S + "hat/y");                                            // stick H1 hat up/down (backup)
        Spare(a);

        a = AxisAction(Sway);                                         // +1 = right (E)
        Keys(a, "<Keyboard>/q", "<Keyboard>/e");
        a.AddBinding(T + "stick/x").WithProcessor("axisDeadzone(min=0.2)");   // throttle slew mini-stick left/right
        Spare(a);

        // ---------- LEVERS (read as 0 = idle .. 1 = full) ----------
        // Warthog levers send 0 at full forward and the maximum at idle, so they are inverted.
        a = AxisAction(LeftLever);
        a.AddBinding(T + "rz").WithProcessor("invert");         // left lever = Rz
        Spare(a);

        a = AxisAction(RightLever);
        a.AddBinding(T + "z").WithProcessor("invert");          // right lever = Z
        Spare(a);

        a = AxisAction(LeftBrake);
        a.AddBinding(R + "stick/x");                            // TFRP left toe brake (X; check on the device)
        Spare(a);

        a = AxisAction(RightBrake);
        a.AddBinding(R + "stick/y");                            // TFRP right toe brake (Y; check on the device)
        Spare(a);

        // ---------- BUTTONS ----------
        Button(Reverse, T + "button10");                        // boat switch back (latches)
        Button(Boost, "<Keyboard>/leftShift", "<Keyboard>/rightShift", T + "button15");
        Button(Level, "<Keyboard>/l", S + "button4");           // stick paddle lever S4
        Button(AllStop, "<Keyboard>/r", S + "button2");         // stick red button S2
        Button(LightsToggle, "<Keyboard>/f");
        Button(LightsSwitch, T + "button24");                   // EAC toggle: up = lights on, down = off
        Button(SonarPing, "<Keyboard>/tab", S + "trigger");     // stick trigger TG1
        Button(SwitchCamera, "<Keyboard>/v", S + "button19");   // stick H4 pushed in

        Load();          // apply the player's saved changes on top of the defaults
        map.Enable();
    }

    // ---- helpers used by Build ----
    static InputAction AxisAction(string name) => map.AddAction(name, InputActionType.Value, expectedControlLayout: "Axis");

    static void Keys(InputAction a, string negative, string positive)
    {
        a.AddCompositeBinding("1DAxis").With("Negative", negative).With("Positive", positive);
    }

    // An empty binding slot. The Controls menu can fill it with any button/axis, and it is saved like the rest.
    static void Spare(InputAction a) => a.AddBinding("");

    static void Button(string name, params string[] paths)
    {
        InputAction a = map.AddAction(name, InputActionType.Button);
        foreach (string p in paths) a.AddBinding(p);
        Spare(a);
        Spare(a);
    }

    // ---- reading (used by the sub scripts) ----
    public static InputAction Get(string name) => Map.FindAction(name);

    public static float Axis(string name) => Get(name)?.ReadValue<float>() ?? 0f;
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

    // Forward / back for the sub, all sources combined (-1..1):
    // keyboard W/S + throttle levers (average, reversed while Reverse is held) - toe brakes.
    public static float Surge()
    {
        float levers = 0f; int count = 0;
        if (Get(LeftLever).controls.Count > 0) { levers += Lever(LeftLever); count++; }
        if (Get(RightLever).controls.Count > 0) { levers += Lever(RightLever); count++; }
        if (count > 0) levers /= count;
        if (Held(Reverse)) levers = -levers;
        float brake = Mathf.Max(Lever(LeftBrake), Lever(RightBrake));
        return Mathf.Clamp(Axis(ForwardBack) + levers - brake, -1f, 1f);
    }

    // ---- saving ----
    public static void Save()
    {
        File.WriteAllText(SavePath, Map.SaveBindingOverridesAsJson());
        Debug.Log("[SubControls] Saved " + SavePath);
    }

    static void Load()
    {
        if (!File.Exists(SavePath)) return;
        try { map.LoadBindingOverridesFromJson(File.ReadAllText(SavePath)); }
        catch (System.Exception e) { Debug.LogWarning("[SubControls] Could not read controls.json: " + e.Message); }
    }

    // Back to the defaults written above, and forget the saved file.
    public static void ResetAll()
    {
        Map.RemoveAllBindingOverrides();
        if (File.Exists(SavePath)) File.Delete(SavePath);
    }
}