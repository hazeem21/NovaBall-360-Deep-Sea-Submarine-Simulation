using System.Runtime.InteropServices;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Utilities;
using Hid = UnityEngine.InputSystem.HID.HID;   // short name: "HID" is both a namespace and a class

// VirtualRig  (EDITOR ONLY - lives in an "Editor" folder, so it is never put into the .exe)
// ----------
// "Plugs in" a pretend Thrustmaster HOTAS Warthog stick, Warthog throttle and TFRP rudder pedals
// while the game is playing in the Editor. The Virtual Controls window (VirtualControlsWindow.cs)
// moves them with the mouse.
//
// HOW IT FOOLS UNITY (and why that is useful):
// A real USB joystick tells Windows what it has in a "HID descriptor": a list such as
// "axis X 16 bits, axis Y 16 bits, hat switch, buttons 1..19". Unity reads that list and builds
// the device's controls from it: X+Y become "stick", button 1 becomes "trigger", button 19 becomes
// "button19", and so on. Here we hand Unity the SAME kind of list for each Thrustmaster device,
// so Unity builds the pretend devices with exactly the same control names as the real ones.
// Your ControllerTagger then labels them WarthogStick / WarthogThrottle / Rudder (it only looks at
// the USB product name), and every binding in SubControls ("<Joystick>{WarthogThrottle}/button24")
// fires as if the real rig were connected. Nothing else in the project had to change.
//
// The button / axis numbers come from the official manual diagrams (see
// "HOTAS Warthog - Control List.pdf"). The TFRP axis order is NOT in its manual (X / Y / Rz is the
// usual one), so that is the one thing to confirm on the real pedals in the lab.
[InitializeOnLoad]
public static class VirtualRig
{
    // ================================================================ settings
    // Marks our pretend devices so we can tell them apart from real ones.
    public const string Serial = "NovaBall-Virtual";

    // Real USB product names. ControllerTagger matches on these words ("warthog", "throttle", "rudder").
    public const string StickProduct = "Joystick - HOTAS Warthog";
    public const string ThrottleProduct = "Throttle - HOTAS Warthog";
    public const string RudderProduct = "T-Rudder";

    // Maker name for the pretend devices. On purpose NOT "Thrustmaster": Unity names a device's layout
    // "HID::<maker> <product>" and keeps it in memory. If the pretend devices used the real maker name,
    // a real Warthog plugged in later in the same session would be given OUR layout instead of its own.
    const string Maker = "NovaBall Virtual";

    // On / off switch, set by the window (tick box at the top). Devices only exist while the game is
    // playing in the Editor AND this is on.
    public static bool Enabled;

    // ================================================================ the controls (set by the window)
    // Values are in "physical" terms; ToRaw below turns them into the numbers the real hardware sends.

    // ---- Joystick ----
    public static Vector2 Stick;                               // x: -1 left .. +1 right,  y: -1 pushed forward .. +1 pulled back
    public static int StickHat = -1;                           // trim hat H1: -1 centred, 0 up, 1 up-right, 2 right ... 7 up-left (clockwise)
    public static readonly bool[] StickButtons = new bool[20]; // [1]..[19] = DirectInput button numbers ([0] unused)

    // ---- Throttle ----
    public static float LeftLever = 0.5f, RightLever = 0.5f;   // 0 pulled fully back .. 0.5 neutral (stop) .. 1 full forward
    public static Vector2 Slew;                                // slew mini-stick: x -1 left .. +1 right, y -1 up .. +1 down
    public static float Wheel = 0.5f;                          // friction control lever on the right of the base: 0 top .. 0.5 neutral .. 1 bottom
    public static int Coolie = -1;                             // coolie hat: -1 centred, 0 up, 2 right, 4 down, 6 left
    public static readonly bool[] ThrottleButtons = new bool[33]; // [1]..[32]

    // ---- TFRP pedals ----
    public static float Rudder;                                // -1 left foot forward .. +1 right foot forward
    public static float LeftBrake, RightBrake;                 // 0 off .. 1 pressed fully with the toes

    // The pretend devices (null while not added). The window reads them to show which sub action each control drives.
    public static InputDevice StickDevice { get; private set; }
    public static InputDevice ThrottleDevice { get; private set; }
    public static InputDevice RudderDevice { get; private set; }

    // A real device with the same product name is plugged in: we then leave that one alone.
    public static bool RealStick, RealThrottle, RealRudder;

    // Last error while adding a device (shown in the window), "" when fine.
    public static string Problem = "";

    // ================================================================ start-up
    // [InitializeOnLoad] makes Unity run this constructor when the Editor loads the scripts.
    static VirtualRig()
    {
        EditorApplication.update -= TickAndSend;                   // never hook up twice
        EditorApplication.update += TickAndSend;                   // adds / removes the devices, sends their state
        InputSystem.onBeforeUpdate -= SendAll;
        InputSystem.onBeforeUpdate += SendAll;                     // sends their state just before Unity reads input
        EditorApplication.playModeStateChanged -= OnPlayMode;
        EditorApplication.playModeStateChanged += OnPlayMode;
    }

    static void OnPlayMode(PlayModeStateChange change)
    {
        // Leaving Play: unplug, so the pretend devices never stay around in Edit mode.
        if (change == PlayModeStateChange.ExitingPlayMode) RemoveAll();
    }

    // Puts every control back to rest (stick centred, levers idle, buttons up).
    public static void ResetAll()
    {
        Stick = Vector2.zero; StickHat = -1; System.Array.Clear(StickButtons, 0, StickButtons.Length);
        LeftLever = RightLever = 0.5f;                             // back to neutral Slew = Vector2.zero; Wheel = 0.5f; Coolie = -1;
        System.Array.Clear(ThrottleButtons, 0, ThrottleButtons.Length);
        Rudder = LeftBrake = RightBrake = 0f;
    }

    // ================================================================ plugging in / out
    static double nextTry;

    static void Tick()
    {
        if (!EditorApplication.isPlaying || !Enabled) { RemoveAll(); return; }

        // Is a REAL one of each plugged in? Then don't add (or remove) our pretend copy.
        RealStick = RealPlugged(StickProduct);
        RealThrottle = RealPlugged(ThrottleProduct);
        RealRudder = RealPlugged(RudderProduct);
        if (RealStick) Remove(ref stick);
        if (RealThrottle) Remove(ref throttle);
        if (RealRudder) Remove(ref rudder);

        // Adding can fail for a moment (see FixDpad), so try at most twice a second.
        if (EditorApplication.timeSinceStartup < nextTry) return;
        nextTry = EditorApplication.timeSinceStartup + 0.5;

        try
        {
            // Find() first: after Unity reloads the scripts our variables are empty, but the pretend devices
            // are still plugged in. Re-use them instead of adding a second copy.
            if (!RealStick && !IsAdded(stick)) stick = Find(StickProduct) ?? Add(StickProduct, 0x0402, StickDescriptor());
            if (!RealThrottle && !IsAdded(throttle)) throttle = Find(ThrottleProduct) ?? Add(ThrottleProduct, 0x0404, ThrottleDescriptor());
            if (!RealRudder && !IsAdded(rudder)) rudder = Find(RudderProduct) ?? Add(RudderProduct, 0xB679, RudderDescriptor());
            Problem = "";
        }
        catch (System.Exception e)
        {
            Problem = e.Message;   // e.g. the OpenXR "Dpad" problem: FixDpad runs again on the next try
        }
        StickDevice = stick; ThrottleDevice = throttle; RudderDevice = rudder;
    }

    // Editor tick: also sends. Unity only calls onBeforeUpdate when it has input to process, which
    // may not happen every frame, so this makes sure our reports keep flowing.
    static void TickAndSend()
    {
        Tick();
        SendAll();
    }

    static InputDevice stick, throttle, rudder;

    static bool IsAdded(InputDevice d) => d != null && d.added;

    // Our pretend device with this product name, if one is already plugged in. Removes any extra copies.
    static InputDevice Find(string product)
    {
        InputDevice keep = null;
        foreach (InputDevice d in InputSystem.devices.ToArray())   // copy: we may remove while looping
        {
            if (d.description.product != product || d.description.serial != Serial) continue;
            if (keep == null) keep = d;
            else InputSystem.RemoveDevice(d);
        }
        return keep;
    }

    static bool RealPlugged(string product)
    {
        foreach (InputDevice d in InputSystem.devices)
            if (d.description.product == product && d.description.serial != Serial) return true;
        return false;
    }

    static InputDevice Add(string product, int productId, Hid.HIDDeviceDescriptor hid)
    {
        FixDpad();
        hid.vendorId = 0x044F;                                     // Thrustmaster's USB vendor number
        hid.productId = productId;                                 // stick 0402, throttle 0404, T-Rudder B679
        hid.usagePage = Hid.UsagePage.GenericDesktop;
        hid.usage = (int)Hid.GenericDesktop.Joystick;              // "I am a joystick" -> Unity bases it on the Joystick layout
        var description = new InputDeviceDescription
        {
            interfaceName = "HID",                                 // go through Unity's normal HID route, like real hardware
            product = product,
            manufacturer = Maker,
            serial = Serial,
            capabilities = hid.ToJson(),                           // the descriptor Unity builds the controls from
        };
        InputDevice d = InputSystem.AddDevice(description);       // ControllerTagger labels it straight away (onDeviceChange)
        Debug.Log($"[VirtualRig] Added pretend '{product}' (layout {d.layout}).");
        return d;
    }

    static void RemoveAll()
    {
        Remove(ref stick); Remove(ref throttle); Remove(ref rudder);
        foreach (InputDevice d in InputSystem.devices.ToArray())   // leftovers from before a script reload
            if (d.description.serial == Serial) InputSystem.RemoveDevice(d);
        StickDevice = ThrottleDevice = RudderDevice = null;
    }

    static void Remove(ref InputDevice d)
    {
        if (IsAdded(d)) InputSystem.RemoveDevice(d);
        d = null;
    }

    // Same repair as ControllerTagger.FixDpadLayout: the OpenXR package replaces the Input System's
    // "Dpad" hat control with a device layout of the same name, and then NO joystick with a hat can be
    // created (real or pretend). ControllerTagger only repairs it every 2 s, so do it here before adding.
    static void FixDpad()
    {
        InputControlLayout dpad = InputSystem.LoadLayout("Dpad");
        if (dpad != null && dpad.isDeviceLayout) InputSystem.RegisterLayout<DpadControl>("Dpad");
    }

    // ================================================================ HID descriptors
    // Each one lists what the device sends, in order, starting after the 1-byte report number.
    // Offsets are in BITS. Only the usages (X, Y, Rz, button 7...) decide the control names; the
    // offsets and sizes only have to match our report structs further down.

    static Hid.HIDElementDescriptor Axis(Hid.GenericDesktop usage, int bitOffset, int max) => new Hid.HIDElementDescriptor
    {
        usagePage = Hid.UsagePage.GenericDesktop, usage = (int)usage,
        reportType = Hid.HIDReportType.Input, reportId = 1,
        reportOffsetInBits = bitOffset, reportSizeInBits = 16,
        logicalMin = 0, logicalMax = max,                          // same range as the real device -> same scaling
        flags = Hid.HIDElementFlags.Variable,
    };

    static Hid.HIDElementDescriptor Hat(int bitOffset) => new Hid.HIDElementDescriptor
    {
        usagePage = Hid.UsagePage.GenericDesktop, usage = (int)Hid.GenericDesktop.HatSwitch,
        reportType = Hid.HIDReportType.Input, reportId = 1,
        reportOffsetInBits = bitOffset, reportSizeInBits = 8,
        logicalMin = 0, logicalMax = 7,                            // 8 directions, 0 = up, clockwise
        flags = Hid.HIDElementFlags.Variable | Hid.HIDElementFlags.NullState,   // 8 = centred
    };

    // count buttons, one bit each, numbered 1..count (Unity names them trigger, button2, button3...)
    static void Buttons(System.Collections.Generic.List<Hid.HIDElementDescriptor> list, int bitOffset, int count)
    {
        for (int i = 1; i <= count; i++)
            list.Add(new Hid.HIDElementDescriptor
            {
                usagePage = Hid.UsagePage.Button, usage = i,
                reportType = Hid.HIDReportType.Input, reportId = 1,
                reportOffsetInBits = bitOffset + i - 1, reportSizeInBits = 1,
                logicalMin = 0, logicalMax = 1, flags = Hid.HIDElementFlags.Variable,
            });
    }

    // Joystick: X, Y (16-bit), trim hat H1, 19 buttons.
    static Hid.HIDDeviceDescriptor StickDescriptor()
    {
        var e = new System.Collections.Generic.List<Hid.HIDElementDescriptor>
        {
            Axis(Hid.GenericDesktop.X, 8, 65535),
            Axis(Hid.GenericDesktop.Y, 24, 65535),
            Hat(40),
        };
        Buttons(e, 48, 19);
        return new Hid.HIDDeviceDescriptor { inputReportSize = Marshal.SizeOf<StickReport>(), elements = e.ToArray() };
    }

    // Throttle: slew X/Y (0..1023), right lever Z, left lever Rz (14-bit), wheel = Slider, coolie hat, 32 buttons.
    static Hid.HIDDeviceDescriptor ThrottleDescriptor()
    {
        var e = new System.Collections.Generic.List<Hid.HIDElementDescriptor>
        {
            Axis(Hid.GenericDesktop.X, 8, 1023),
            Axis(Hid.GenericDesktop.Y, 24, 1023),
            Axis(Hid.GenericDesktop.Z, 40, 16383),
            Axis(Hid.GenericDesktop.Rz, 56, 16383),
            Axis(Hid.GenericDesktop.Slider, 72, 1023),
            Hat(88),
        };
        Buttons(e, 96, 32);
        return new Hid.HIDDeviceDescriptor { inputReportSize = Marshal.SizeOf<ThrottleReport>(), elements = e.ToArray() };
    }

    // TFRP pedals: left toe brake X, right toe brake Y, rudder Rz. No buttons.
    static Hid.HIDDeviceDescriptor RudderDescriptor()
    {
        var e = new System.Collections.Generic.List<Hid.HIDElementDescriptor>
        {
            Axis(Hid.GenericDesktop.X, 8, 65535),
            Axis(Hid.GenericDesktop.Y, 24, 65535),
            Axis(Hid.GenericDesktop.Rz, 40, 65535),
        };
        return new Hid.HIDDeviceDescriptor { inputReportSize = Marshal.SizeOf<RudderReport>(), elements = e.ToArray() };
    }

    // ================================================================ reports (what gets "sent over USB")
    // One struct per device, laid out byte for byte like the descriptor above ("Explicit" = we say
    // where each field sits). IInputStateTypeInfo tells Unity it is HID-format data.
    static readonly FourCC HidFormat = new FourCC('H', 'I', 'D');

    [StructLayout(LayoutKind.Explicit, Size = 10)]
    struct StickReport : IInputStateTypeInfo
    {
        public FourCC format => HidFormat;
        [FieldOffset(0)] public byte reportId;
        [FieldOffset(1)] public ushort x;
        [FieldOffset(3)] public ushort y;
        [FieldOffset(5)] public byte hat;
        [FieldOffset(6)] public uint buttons;       // bit 0 = button 1 ...
    }

    [StructLayout(LayoutKind.Explicit, Size = 16)]
    struct ThrottleReport : IInputStateTypeInfo
    {
        public FourCC format => HidFormat;
        [FieldOffset(0)] public byte reportId;
        [FieldOffset(1)] public ushort slewX;
        [FieldOffset(3)] public ushort slewY;
        [FieldOffset(5)] public ushort z;           // right lever
        [FieldOffset(7)] public ushort rz;          // left lever
        [FieldOffset(9)] public ushort slider;      // wheel
        [FieldOffset(11)] public byte hat;          // coolie
        [FieldOffset(12)] public uint buttons;
    }

    [StructLayout(LayoutKind.Explicit, Size = 7)]
    struct RudderReport : IInputStateTypeInfo
    {
        public FourCC format => HidFormat;
        [FieldOffset(0)] public byte reportId;
        [FieldOffset(1)] public ushort x;           // left toe brake
        [FieldOffset(3)] public ushort y;           // right toe brake
        [FieldOffset(5)] public ushort rz;          // rudder
    }

    // -1..1 -> 0..max (centre in the middle)
    static ushort Centred(float v, int max) => (ushort)Mathf.RoundToInt((Mathf.Clamp(v, -1f, 1f) + 1f) * 0.5f * max);
    // 0..1 -> 0..max
    static ushort Scaled(float v, int max) => (ushort)Mathf.RoundToInt(Mathf.Clamp01(v) * max);
    // hat: -1 (centred) -> 8 = the "nothing pressed" value
    static byte HatValue(int dir) => (byte)(dir < 0 ? 8 : dir & 7);

    static uint Bits(bool[] pressed)
    {
        uint bits = 0;
        for (int i = 1; i < pressed.Length && i <= 32; i++)
            if (pressed[i]) bits |= 1u << (i - 1);
        return bits;
    }

    // ================================================================ sending
    // Real joysticks repeat their report all the time; we send whenever something changed and also
    // every 0.25 s, so the devices recover if Unity resets them (e.g. when the Editor loses focus).
    static StickReport lastStick; static ThrottleReport lastThrottle; static RudderReport lastRudder;
    static double nextRefresh;

    static void SendAll()
    {
        if (!EditorApplication.isPlaying) return;
        bool refresh = EditorApplication.timeSinceStartup >= nextRefresh;
        if (refresh) nextRefresh = EditorApplication.timeSinceStartup + 0.25;

        if (IsAdded(stick))
        {
            // TG2 (button 6, pull the trigger harder) always holds TG1 (button 1) down too, like the real trigger.
            uint buttons = Bits(StickButtons);
            if (StickButtons[6]) buttons |= 1u;
            var r = new StickReport
            {
                reportId = 1,
                x = Centred(Stick.x, 65535),                       // left = 0, right = 65535
                y = Centred(Stick.y, 65535),                       // forward = 0, back = 65535
                hat = HatValue(StickHat),
                buttons = buttons,
            };
            if (refresh || !r.Equals(lastStick)) { InputSystem.QueueStateEvent(stick, r); lastStick = r; }
        }

        if (IsAdded(throttle))
        {
            var r = new ThrottleReport
            {
                reportId = 1,
                slewX = Centred(Slew.x, 1023),
                slewY = Centred(Slew.y, 1023),                     // up = 0
                z = Scaled(1f - RightLever, 16383),                // full forward = 0, idle = 16383
                rz = Scaled(1f - LeftLever, 16383),
                slider = Scaled(Wheel, 1023),                      // top = 0
                hat = HatValue(Coolie),
                buttons = Bits(ThrottleButtons),
            };
            if (refresh || !r.Equals(lastThrottle)) { InputSystem.QueueStateEvent(throttle, r); lastThrottle = r; }
        }

        if (IsAdded(rudder))
        {
            var r = new RudderReport
            {
                reportId = 1,
                x = Scaled(LeftBrake, 65535),                      // 0 at rest
                y = Scaled(RightBrake, 65535),
                rz = Centred(Rudder, 65535),                       // left foot forward = 0
            };
            if (refresh || !r.Equals(lastRudder)) { InputSystem.QueueStateEvent(rudder, r); lastRudder = r; }
        }
    }
}
