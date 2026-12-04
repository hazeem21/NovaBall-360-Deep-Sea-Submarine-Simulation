using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.Layouts;

// ControllerTagger
// ----------------
// Gives the NovaBall's three USB controllers a label ("usage") as soon as they are plugged in:
//   WarthogStick    - Thrustmaster HOTAS Warthog joystick  (USB name "Joystick - HOTAS Warthog")
//   WarthogThrottle - Thrustmaster HOTAS Warthog throttle  (USB name "Throttle - HOTAS Warthog")
//   Rudder          - Thrustmaster TFRP rudder pedals      (USB name "T-Rudder")
// Bindings in SubControls can then say "<Joystick>{WarthogThrottle}/button24" and only ever match
// that one device, no matter which USB port it is in or what other joysticks are connected.
//
// Not a MonoBehaviour: Unity runs Init() by itself when the game starts (also in a built .exe).
public static class ControllerTagger
{
    // The three labels. Other scripts use these constants instead of typing the strings.
    public const string Stick = "WarthogStick";
    public const string Throttle = "WarthogThrottle";
    public const string Rudder = "Rudder";

    // Runs once when the game starts, before the first scene loads.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Init()
    {
        dpadChanged = false;
        FixDpadLayout();
        InputSystem.onLayoutChange -= OnLayoutChange;   // OpenXR can register its "Dpad" again later (e.g. when XR starts)
        InputSystem.onLayoutChange += OnLayoutChange;
        InputSystem.onDeviceChange -= OnDeviceChange;   // never subscribe twice
        InputSystem.onDeviceChange += OnDeviceChange;   // devices plugged in later
        foreach (InputDevice device in InputSystem.devices)
            Tag(device);                                 // devices already plugged in
    }

    static void OnDeviceChange(InputDevice device, InputDeviceChange change)
    {
        if (change == InputDeviceChange.Added || change == InputDeviceChange.Reconnected)
            Tag(device);
    }

    // Works out which label a device should get from its USB product / maker name.
    // Returns null for anything that is not one of the NovaBall controllers.
    public static string TagFor(InputDevice device) => TagFor(device.description);

    public static string TagFor(InputDeviceDescription description)
    {
        string name = ((description.product ?? "") + " " + (description.manufacturer ?? "")).ToLowerInvariant();
        if (name.Contains("warthog"))
            return name.Contains("throttle") ? Throttle : Stick;   // the throttle's name contains "Throttle"
        if (name.Contains("rudder") || name.Contains("tfrp"))
            return Rudder;                                          // TFRP pedals show up as "T-Rudder"
        return null;
    }

    // FIX for this project: the OpenXR package registers its own device layout called "Dpad"
    // (in the Editor even when its D-Pad Binding feature is off). That replaces the Input System's
    // hat-switch control of the same name, so ANY joystick with a hat (both Warthog halves) fails
    // to be created ("Cannot instantiate device layout 'Dpad' as child..."). Here the normal hat
    // control is put back, and Warthog / pedal devices that failed are added again.
    // Re-registering inside the layout callback is not reliable, so only remember it here
    // and let FixIfNeeded() (called every frame by ControlsMenu) do the repair on the next frame.
    static bool dpadChanged;
    static void OnLayoutChange(string layoutName, InputControlLayoutChange change)
    {
        if (layoutName == "Dpad") dpadChanged = true;
    }

    static float nextCheck;
    public static void FixIfNeeded()
    {
        // Also re-check every 2 seconds, in case the change happened without a callback.
        if (!dpadChanged && Time.unscaledTime < nextCheck) return;
        dpadChanged = false;
        nextCheck = Time.unscaledTime + 2f;
        FixDpadLayout();
    }

    static void FixDpadLayout()
    {
        InputControlLayout dpad = InputSystem.LoadLayout("Dpad");
        if (dpad == null || !dpad.isDeviceLayout) return;          // not broken, nothing to do
        InputSystem.RegisterLayout<DpadControl>("Dpad");
        Debug.Log("[ControllerTagger] Restored the Input System's 'Dpad' hat layout (OpenXR had replaced it).");

        var unsupported = new List<InputDeviceDescription>();
        InputSystem.GetUnsupportedDevices(unsupported);
        foreach (InputDeviceDescription d in unsupported)
            if (TagFor(d) != null)
            {
                try { InputSystem.AddDevice(d); }
                catch (System.Exception e) { Debug.LogWarning("[ControllerTagger] Could not add " + d.product + ": " + e.Message); }
            }
    }

    static void Tag(InputDevice device)
    {
        string tag = TagFor(device);
        if (tag == null) return;                                    // keyboard, mouse, Logitech... leave alone
        InputSystem.SetDeviceUsage(device, tag);                    // bindings re-check themselves automatically
        Debug.Log($"[ControllerTagger] '{device.description.product}' (layout {device.layout}) labelled {tag}");
    }
}
