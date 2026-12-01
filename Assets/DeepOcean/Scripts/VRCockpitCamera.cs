using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;

/// <summary>
/// Makes the cockpit camera follow a VR headset (Meta Quest through Quest Link / Air Link, OpenXR on Windows).
/// Attach to the camera inside Submarine_Rig.
///
/// Works in two set-ups:
///   A) Plain camera (no XR Origin): it creates "VR_Eye_Offset" at the pilot's eyes, puts the camera
///      inside it and adds a Tracked Pose Driver, so your head moves the camera (look left/right/up/down, lean).
///   B) Unity's XR Origin (XR Rig): the XR Origin already tracks the head, so this script only adds re-centring.
///
/// Head tracking is ALWAYS connected (the headset often finishes starting a moment after Play begins).
/// Without a headset nothing moves, so the desktop Game view still works.
///
/// Re-centre any time: R key, or X button on the left Quest controller.
/// </summary>
public class VRCockpitCamera : MonoBehaviour
{
    [Tooltip("Seated experience: the headset's start position = the pilot's eyes. Recommended for a submarine / NOVA ball.")]
    public bool seatedTracking = true;

    [Tooltip("LOCK the camera to the pilot's seat: your head (or the XR Device Simulator) can only TURN the view " +
             "(look left/right/up/down), never slide the camera out of the cockpit. The camera always moves with the submarine.")]
    public bool lockHeadPosition = true;

    [Header("Desktop (no headset)")]
    [Tooltip("Without a VR headset: hold the RIGHT mouse button and move the mouse to look around the cockpit.\n" +
             "The camera only turns – it stays in the pilot's seat and moves with the submarine.")]
    public bool mouseLookWithoutHeadset = true;
    public float mouseSensitivity = 0.15f;
    [Range(10f, 89f)] public float maxLookUpDown = 80f;

    [Header("Read-only (for checking)")]
    [SerializeField] bool headsetActive;
    [SerializeField] bool usingXROrigin;

    InputAction recenterAction, hmdPosition, hmdRotation;

    void Start()
    {
        // Is this camera already inside Unity's XR Origin (XR Rig)? Then the XR Origin does the head tracking.
        usingXROrigin = transform.parent != null && transform.parent.name == "Camera Offset";

        if (!usingXROrigin)
            SetUpOwnHeadTracking();

        ApplyHeadLock();

        recenterAction = new InputAction("Recenter VR", InputActionType.Button);
        recenterAction.AddBinding("<Keyboard>/r");
        recenterAction.AddBinding("<XRController>{LeftHand}/{PrimaryButton}");
        recenterAction.Enable();

        StartCoroutine(RecenterWhenHeadsetReady());
    }

    void SetUpOwnHeadTracking()
    {
        // 1. Eye offset parent at the current (pilot eye) position.
        Transform offset = new GameObject("VR_Eye_Offset").transform;
        offset.SetParent(transform.parent, false);
        offset.localPosition = transform.localPosition;
        offset.localRotation = transform.localRotation;
        transform.SetParent(offset, false);
        transform.localPosition = Vector3.zero;
        transform.localRotation = Quaternion.identity;

        // 2. Camera follows the headset (position + rotation).
        var driver = GetComponent<TrackedPoseDriver>();
        if (driver == null) driver = gameObject.AddComponent<TrackedPoseDriver>();
        hmdPosition = new InputAction("HMD Position", InputActionType.Value, "<XRHMD>/centerEyePosition", expectedControlType: "Vector3");
        hmdRotation = new InputAction("HMD Rotation", InputActionType.Value, "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion");
        hmdPosition.Enable();
        hmdRotation.Enable();
        driver.positionInput = new InputActionProperty(hmdPosition);
        driver.rotationInput = new InputActionProperty(hmdRotation);
        driver.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
        driver.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
    }

    IEnumerator RecenterWhenHeadsetReady()
    {
        // Wait up to ~10 seconds for the headset to finish starting.
        for (float t = 0f; t < 10f && !XRSettings.isDeviceActive; t += Time.unscaledDeltaTime)
            yield return null;

        headsetActive = XRSettings.isDeviceActive;
        if (!headsetActive)
        {
            Debug.Log("[VRCockpitCamera] No VR headset found - desktop mode. (Head tracking is still connected if one starts later.)");
            yield break;
        }

        yield return null;   // one more frame so tracking has a first pose
        Recenter();
        Debug.Log($"[VRCockpitCamera] VR headset active ({(usingXROrigin ? "XR Origin" : "cockpit camera")}). Press R / left X to re-centre.");
    }

    /// <summary>Head tracking: rotation only (locked seat) or rotation + position.</summary>
    void ApplyHeadLock()
    {
        var driver = GetComponent<TrackedPoseDriver>();   // ours, or the one the XR Origin put on its camera
        if (driver != null)
            driver.trackingType = lockHeadPosition
                ? TrackedPoseDriver.TrackingType.RotationOnly
                : TrackedPoseDriver.TrackingType.RotationAndPosition;
        if (lockHeadPosition)
            transform.localPosition = Vector3.zero;
    }

    void LateUpdate()
    {
        // Safety net: keep the camera exactly in the pilot's seat, whatever else tries to move it.
        if (lockHeadPosition && transform.localPosition != Vector3.zero)
            transform.localPosition = Vector3.zero;

        DesktopMouseLook();
    }

    float lookYaw, lookPitch;

    /// <summary>No headset (and no XR simulator): right mouse button + mouse = turn your head in the cockpit.</summary>
    void DesktopMouseLook()
    {
        bool desktop = !XRSettings.isDeviceActive && !XRSimulatorDetector.IsSimulatorActive;
        var driver = GetComponent<TrackedPoseDriver>();
        if (driver != null && driver.enabled == desktop) driver.enabled = !desktop;   // headset drives the camera only in VR
        if (!desktop || !mouseLookWithoutHeadset) return;

        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.rightButton.isPressed)
        {
            Vector2 delta = mouse.delta.ReadValue();
            lookYaw = Mathf.Repeat(lookYaw + delta.x * mouseSensitivity + 180f, 360f) - 180f;
            lookPitch = Mathf.Clamp(lookPitch - delta.y * mouseSensitivity, -maxLookUpDown, maxLookUpDown);
        }
        // Middle mouse button: look straight ahead again
        if (mouse != null && mouse.middleButton.wasPressedThisFrame) lookYaw = lookPitch = 0f;

        transform.localRotation = Quaternion.Euler(lookPitch, lookYaw, 0f);
    }

    void Update()
    {
        if (recenterAction != null && recenterAction.WasPressedThisFrame())
        {
            // Ignore the R key while the XR simulator is using the keyboard.
            bool fromKeyboard = recenterAction.activeControl?.device is Keyboard;
            if (!(fromKeyboard && XRSimulatorDetector.IsSimulatorActive))
                Recenter();
        }
    }

    /// <summary>Puts your current head position/direction back onto the pilot's eyes.</summary>
    public void Recenter()
    {
        var subsystems = new List<XRInputSubsystem>();
        SubsystemManager.GetSubsystems(subsystems);
        foreach (XRInputSubsystem subsystem in subsystems)
        {
            if (seatedTracking)
                subsystem.TrySetTrackingOriginMode(TrackingOriginModeFlags.Device);
            subsystem.TryRecenter();
        }
    }

    void OnDestroy()
    {
        recenterAction?.Dispose();
        hmdPosition?.Dispose();
        hmdRotation?.Dispose();
    }
}
