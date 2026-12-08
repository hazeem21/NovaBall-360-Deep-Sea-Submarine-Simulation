using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Vibration in the pilot's HANDS - the NOVA ball has no vibration channel, so impacts and the megalodon's
/// thumps are felt here instead: VR controllers (Meta Quest Touch, via OpenXR) and gamepads with rumble.
/// The Logitech flight joystick has no motors, so it can't vibrate. Everything is short and gentle.
/// </summary>
[RequireComponent(typeof(SubmarineMotionState))]
public class ControllerHaptics : MonoBehaviour
{
    [Range(0f, 1f)] public float intensity = 0.7f;
    [Tooltip("Buzz for a full-strength impact (seconds).")]
    public float impactDuration = 0.35f;
    [Tooltip("A faint, continuous rumble in rough water / at top speed (gamepads only).")]
    public bool engineRumble = true;
    [Range(0f, 0.3f)] public float engineRumbleStrength = 0.06f;
    [Tooltip("A pulse with each tension thump while the megalodon closes in.")]
    public bool threatPulses = true;

    SubmarineMotionState hub;
    readonly List<UnityEngine.XR.InputDevice> devices = new List<UnityEngine.XR.InputDevice>();
    float impactLeft, impactAmp, nextPulse;
    bool rumbling;

    void Awake() { hub = GetComponent<SubmarineMotionState>(); }
    void OnEnable() { if (hub == null) hub = GetComponent<SubmarineMotionState>(); hub.Impacted += OnImpact; }

    void OnDisable()
    {
        if (hub != null) hub.Impacted -= OnImpact;
        StopGamepad();
    }

    void OnApplicationPause(bool paused) { if (paused) StopGamepad(); }

    void OnImpact(SubImpact i)
    {
        if (!hub.Piloting) return;
        float a = Mathf.Clamp01(i.strength01 * (i.source == ImpactSource.Megalodon ? 1.3f : i.source == ImpactSource.Creature ? 0.4f : 1f)) * intensity;
        if (a <= 0.02f) return;
        impactAmp = Mathf.Max(impactAmp * (impactLeft > 0f ? 1f : 0f), a);
        impactLeft = impactDuration * Mathf.Lerp(0.5f, 1.5f, a);
        XrPulse(a, impactLeft);
    }

    void XrPulse(float amplitude, float seconds)
    {
        UnityEngine.XR.InputDevices.GetDevicesWithCharacteristics(UnityEngine.XR.InputDeviceCharacteristics.Controller, devices);
        foreach (var d in devices)
            if (d.TryGetHapticCapabilities(out var caps) && caps.supportsImpulse)
                d.SendHapticImpulse(0, Mathf.Clamp01(amplitude), seconds);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        impactLeft = Mathf.Max(0f, impactLeft - dt);
        if (impactLeft <= 0f) impactAmp = 0f;

        // Megalodon thumps (felt in the hands, matching SubmarineSoundscape's thump rhythm closely enough).
        float threat = hub.Threat01;
        if (threatPulses && hub.Piloting && hub.Stage >= EncounterStage.Hunted && threat > 0.2f && Time.time >= nextPulse)
        {
            nextPulse = Time.time + Mathf.Lerp(2.4f, 0.75f, threat);
            XrPulse(0.25f * threat * intensity, 0.08f);
        }

        // Gamepad motors: impact buzz + faint engine rumble.
        Gamepad pad = Gamepad.current;
        if (pad == null) return;
        float low = impactAmp * (impactLeft / Mathf.Max(0.01f, impactDuration));
        float high = low * 0.6f;
        if (engineRumble && hub.Piloting && hub.Underwater)
            low = Mathf.Max(low, engineRumbleStrength * intensity * Mathf.Max(hub.Turbulence01, Mathf.Clamp01(hub.Speed01 - 1f)));
        if (low > 0.005f) { pad.SetMotorSpeeds(Mathf.Clamp01(low), Mathf.Clamp01(high)); rumbling = true; }
        else StopGamepad();
    }

    void StopGamepad()
    {
        if (!rumbling) return;
        Gamepad.current?.SetMotorSpeeds(0f, 0f);
        rumbling = false;
    }
}
