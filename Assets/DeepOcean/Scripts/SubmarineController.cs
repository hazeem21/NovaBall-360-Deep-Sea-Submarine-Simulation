using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Drives the submarine. Two flight modes (choose in the Inspector, or press M while playing):
///
/// FREE 360°  (default – made for the Eight360 NOVA ball, which can turn the rider in every direction)
///   The submarine can pitch, roll and turn all the way round: loops, barrel rolls, upside down.
///   It moves along ITS OWN axes (forward is wherever the nose points).
///
///                         Keyboard        Gamepad             Meta Quest Touch
///   Forward / back ...... W / S           Left stick ↑ / ↓    LEFT thumbstick ↑ / ↓
///   Turn (yaw) .......... A / D           Left stick ← / →    LEFT thumbstick ← / →
///   Nose down / up ...... ↑ / ↓ arrows    Right stick ↑ / ↓   RIGHT thumbstick ↑ / ↓
///   Roll left / right ... ← / → arrows    Right stick ← / →   RIGHT thumbstick ← / →
///   Thrusters up / down . E / Q           RB / LB             Right grip / Left grip
///   Level out (hold) .... Space           X (west)            Y (left controller)
///   Boost (hold) ........ Left Shift      Right trigger       Right index trigger
///   Headlights .......... L               A (south)           A (right controller)
///   Switch flight mode .. M
///
/// GENTLE  (stable, can't flip: small automatic tilt only)
///   Same as above, but the right stick / right thumbstick / arrows ↑↓ move straight up and down.
///
/// The Rigidbody's origin is the pilot's HIP and its axes are x = right, y = up, z = forward,
/// as the NOVA SDK README requires. The "Build Submarine Rig" tool sets this up for you.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class SubmarineController : MonoBehaviour
{
    public enum FlightMode { Free360, Gentle }

    [Header("Movement")]
    [Tooltip("Ticked: this script drives the submarine (Free 360 / Gentle below).\n" +
             "Unticked: ANOTHER script moves it (e.g. the Orientation Cube's SubmarineLocomotion + Rotator). This one " +
             "then only does the lights, depth, surface limit and bumps - no second driver fighting the first.")]
    public bool controlMovement = true;
    [Tooltip("ON: the headlight buttons come from the F10 controls list (SubControls: 'Headlights' rows, F by default " +
             "and the Warthog EAC switch), so they can be rebound. OFF: the old hard-coded F key.")]
    public bool useSubControls = true;

    [Header("Flight mode")]
    [Tooltip("Free 360: full rotation in every direction (for the NOVA ball).\nGentle: always upright, only a small tilt.")]
    public FlightMode flightMode = FlightMode.Free360;

    [Header("Speeds (metres per second, degrees per second)")]
    public float maxForwardSpeed = 12f;
    public float maxReverseSpeed = 4f;
    public float maxVerticalSpeed = 6f;
    public float maxTurnRate = 30f;      // yaw
    public float maxPitchRate = 35f;     // Free 360 only
    public float maxRollRate = 45f;      // Free 360 only

    [Header("Smoothness (how quickly speed changes)")]
    public float acceleration = 3f;          // m/s per second, forward/back
    public float verticalAcceleration = 2f;  // m/s per second, up/down
    public float turnAcceleration = 40f;     // deg/s per second (yaw, pitch and roll)

    [Header("Dive boost (hold Left Shift / Right Trigger)")]
    [Tooltip("Movement speeds are multiplied by this while boosting, so the 11 km dive takes minutes, not hours.\n" +
             "x8: max ~48 m/s -> surface to Challenger Deep in about 4 minutes.")]
    public float boostMultiplier = 8f;

    [Header("Free 360 options")]
    [Tooltip("Ticked: pushing the stick / up arrow FORWARD tips the nose DOWN (like a plane). Unticked: the opposite.")]
    public bool stickForwardNoseDown = true;
    [Tooltip("How fast 'Level out' turns the submarine back upright (degrees per second).")]
    public float levelOutSpeed = 45f;
    [Tooltip("Slowly return upright by itself whenever you are not steering pitch/roll.")]
    public bool autoLevelWhenIdle = false;

    [Header("Gentle mode tilt")]
    [Tooltip("Max nose-down / nose-up angle while descending / ascending.")]
    [Range(0f, 30f)] public float maxPitch = 12f;
    [Tooltip("Max lean while turning.")]
    [Range(0f, 15f)] public float maxRoll = 5f;
    [Tooltip("How quickly the tilt follows the movement (higher = quicker).")]
    public float tiltResponse = 1.5f;

    [Header("Surface limit")]
    [Tooltip("The shared depth scale. Used to stop the submarine flying out of the water.")]
    public OceanScaleSettings scaleSettings;
    [Tooltip("The pilot's hip cannot rise higher than this many metres below the surface.\n" +
             "NEGATIVE = the hip may be ABOVE the surface, so the submarine floats high.\n" +
             "-0.95 keeps the waterline below the cockpit floor, so no water is seen inside the cabin at the surface.")]
    public float minDepthBelowSurface = -0.95f;

    [Header("Solid seabed")]
    [Tooltip("The seabed, rocks and cliffs are solid: the submarine stops or slides along them, never passes through.")]
    public bool solidSeabed = true;
    [Tooltip("Small safety gap kept between the hull and the rock (m).")]
    public float collisionSkin = 0.15f;
    [Tooltip("Hitting the rock faster than this (m/s) counts as an impact (see 'Touching Rock').")]
    public float impactSpeedThreshold = 1f;

    [Header("Floating on the waves (URP ocean)")]
    [Tooltip("At the surface, the submarine rides the waves: it bobs up and down and tilts with the wave slope.\n" +
             "Dive (Q / nose down + forward) to leave the surface.")]
    public bool floatOnWaves = true;
    [Tooltip("How close (m) to the floating height the submarine must be to be 'caught' by the waves.")]
    public float floatCatchDistance = 2.5f;
    [Tooltip("How firmly it follows the wave height (higher = stiffer, lower = softer bobbing).")]
    public float bobResponse = 3f;
    [Tooltip("How much it tilts with the waves (1 = follows the wave slope exactly).")]
    [Range(0f, 2f)] public float waveTiltAmount = 1f;
    [Tooltip("Maximum wave tilt in degrees.")]
    [Range(0f, 30f)] public float maxWaveTilt = 12f;
    [Tooltip("How quickly the tilt follows the waves (lower = slower, heavier rocking).")]
    public float waveTiltResponse = 1.5f;
    [Tooltip("Half the submarine's length (m), used to measure the wave slope under the hull.")]
    public float hullHalfLength = 1.8f;

    [Header("Lights")]
    [Tooltip("Main lights on? (L / gamepad A / Quest A). Starts off: it's daylight at the surface.")]
    public bool headlightsOn = false;
    [Tooltip("The 16 flood lights around the hull on? (K / gamepad D-pad right / Quest right-stick click). They only shine while the main lights are on.")]
    public bool floodLightsOn = true;
    [Tooltip("Lights switch ON automatically the first time you dive deeper than this (metres). 0 = never automatically.")]
    public float autoHeadlightsDepth = 150f;
    [Tooltip("Brightness of ALL outside lights (1 = normal). Change while playing with - / =  or gamepad D-pad up/down.")]
    [Range(0.1f, 3f)] public float headlightBrightness = 1f;

    [Header("Light values (realistic, applied when you press Play)")]
    [Tooltip("Main headlight brightness in URP (light fades with distance², so 1500 still lights the seabed ~30 m away).\n" +
             "The 16 flood lights keep the model designer's ratios to this (e.g. chin floods = 20%).")]
    public float headlightIntensityURP = 1500f;
    [Tooltip("Brightest cockpit light in URP (the others keep their ratio).")]
    public float cockpitIntensityURP = 1.5f;
    [Tooltip("Range of the two main headlights (m).")]
    public float headlightRange = 120f;
    [Tooltip("Range of the 16 flood lights (m).")]
    public float auxLightRange = 50f;
    [Tooltip("Range of the cockpit glow lights (m).")]
    public float interiorLightRange = 4f;
    [Tooltip("Real submersible LED lamps are daylight-white: about 5,600 K.")]
    public bool ledColourTemperature = true;
    [Range(4000f, 8000f)] public float ledKelvin = 5600f;
    [Tooltip("The main headlights cast soft shadows (rocks and creatures throw shadows like in real dive footage).")]
    public bool headlightShadows = true;

    [Header("Read-only (for checking)")]
    [SerializeField] float forwardSpeed;
    [SerializeField] float verticalSpeed;
    [SerializeField] Vector3 rotationRates;     // pitch, yaw, roll in degrees per second
    [SerializeField] Vector3 currentAngles;     // pitch, yaw, roll as Unity shows them
    [SerializeField] float depthMetres;
    [SerializeField] bool boosting;
    [SerializeField, Range(0f, 1f)] float boostAmount;   // 0 = normal speed, 1 = full boost (the joystick lever gives anything between)
    [SerializeField] bool floatingOnSurface;
    [SerializeField] bool touchingRock;

    /// <summary>True for one physics step after the hull hits rock (for sounds / NOVA bumps later).</summary>
    public bool TouchingRock => touchingRock;
    public void ReportImpact(float speed) => Impact?.Invoke(speed);
    /// <summary>
    /// Fired when the hull hits something: rock faster than 'impactSpeedThreshold' (the look-ahead check),
    /// or any physical bump (a fish or the megalodon swimming into it, scraping an object). The value is the impact speed (m/s).
    /// </summary>
    public event System.Action<float> Impact;
    Collider[] hullColliders = new Collider[0];

    Rigidbody rb;
    Quaternion pendingRotation;   // the rotation this physics step will apply (after wave tilt is added)
    float lastWaterY;
    bool hasLastWaterY;
    // Gentle mode state
    float yaw, gentlePitch, gentleRoll;
    // Inputs (-1..1)
    float throttleInput, turnInput, verticalInput, pitchInput, rollInput;
    bool levelInput, autoLightsDone;

    readonly List<Light> headlights = new List<Light>();
    readonly List<Light> auxLights = new List<Light>();
    readonly List<Light> cockpitLights = new List<Light>();
    readonly Dictionary<Light, float> baseIntensity = new Dictionary<Light, float>();

    public IReadOnlyList<Light> Headlights => headlights;
    public IReadOnlyList<Light> FloodLights => auxLights;

    // ---------------------------------------------------------------------------------
    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.useGravity = false;                                     // neutral buoyancy
        rb.freezeRotation = true;                                  // collisions can't spin us; we steer rotation ourselves
        if (controlMovement)
        {
            rb.interpolation = RigidbodyInterpolation.Interpolate;     // smooth camera
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        }
        else
        {
            // Another script moves the transform directly: the Rigidbody must not move it too.
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.None;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        }

        yaw = transform.eulerAngles.y;
        pendingRotation = rb.rotation;
        hullColliders = GetComponents<Collider>();   // the hull's own collider(s) on Submarine_Rig
        SortLights();
        ApplyLights();
    }

    /// <summary>
    /// Finds all 21 lights in the submarine model (2 headlights, 16 flood lights, 3 cockpit glows) and gives them
    /// realistic values. In URP the imported brightness is not usable, so each group is scaled so the
    /// brightest light gets the value set above – keeping the model designer's ratios between the lights.
    /// In HDRP the imported real-world (candela) values are already correct and are kept.
    /// </summary>
    void SortLights()
    {
        foreach (Light light in GetComponentsInChildren<Light>(true))
        {
            if (light.type == LightType.Directional) continue;
            if (light.name.Contains("Headlight")) headlights.Add(light);
            else if (light.name.StartsWith("Aux_")) auxLights.Add(light);
            else cockpitLights.Add(light);
        }

        bool urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline is UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;

        // Outside spot lights: scale so the brightest headlight = headlightIntensityURP (ratios kept).
        float maxSpot = 0f;
        foreach (Light l in headlights) maxSpot = Mathf.Max(maxSpot, l.intensity);
        foreach (Light l in auxLights) maxSpot = Mathf.Max(maxSpot, l.intensity);
        float spotScale = urp && maxSpot > 0f ? headlightIntensityURP / maxSpot : 1f;

        float maxCockpit = 0f;
        foreach (Light l in cockpitLights) maxCockpit = Mathf.Max(maxCockpit, l.intensity);
        float cockpitScale = urp && maxCockpit > 0f ? cockpitIntensityURP / maxCockpit : 1f;

        foreach (Light l in headlights) SetUpLight(l, l.intensity * spotScale, headlightRange, true, headlightShadows);
        foreach (Light l in auxLights)  SetUpLight(l, l.intensity * spotScale, auxLightRange, true, false);
        foreach (Light l in cockpitLights) SetUpLight(l, l.intensity * cockpitScale, interiorLightRange, false, false);

        Debug.Log($"[SubmarineController] Lights found: {headlights.Count} headlights, {auxLights.Count} flood lights, {cockpitLights.Count} cockpit lights" +
                  (urp ? $" (URP brightness: headlights {headlightIntensityURP}, cockpit {cockpitIntensityURP})." : " (HDRP: imported values kept)."));
        if (headlights.Count == 0)
            Debug.LogWarning("[SubmarineController] No headlight lights found in the submarine model.");
    }

    void SetUpLight(Light l, float intensity, float range, bool ledWhite, bool shadows)
    {
        baseIntensity[l] = intensity;
        l.range = range;
        if (ledWhite && ledColourTemperature)
        {
            l.useColorTemperature = true;
            l.colorTemperature = ledKelvin;
            l.color = Color.white;
        }
        if (shadows)
        {
            l.shadows = LightShadows.Soft;
            l.shadowStrength = 0.85f;
        }
        else if (ledWhite) l.shadows = LightShadows.None;   // 16 shadowed lights would be too slow for VR
    }

    void ApplyLights()
    {
        foreach (Light l in headlights)
        {
            l.enabled = headlightsOn;
            l.intensity = baseIntensity[l] * headlightBrightness;
        }
        foreach (Light l in auxLights)
        {
            l.enabled = headlightsOn && floodLightsOn;
            l.intensity = baseIntensity[l] * headlightBrightness;
        }
        foreach (Light l in cockpitLights)
        {
            l.enabled = true;   // the cabin glow is always on
            l.intensity = baseIntensity[l];
        }
    }

    /// <summary>Switch the outside lights on or off (can also be called by UI buttons later).</summary>
    public void SetHeadlights(bool on)
    {
        headlightsOn = on;
        ApplyLights();
        Debug.Log($"[SubmarineController] Lights {(on ? "ON" : "OFF")}" + (on && !floodLightsOn ? " (flood lights off)" : ""));
    }

    /// <summary>Switch the 16 flood lights on or off (K / D-pad right / Quest right-stick click).</summary>
    public void SetFloodLights(bool on)
    {
        floodLightsOn = on;
        ApplyLights();
        Debug.Log($"[SubmarineController] Flood lights {(on ? "ON" : "OFF")}" + (!headlightsOn ? " (they shine when the main lights are on – press L)" : ""));
    }

    /// <summary>Make all outside lights brighter (+) or dimmer (-).</summary>
    public void ChangeBrightness(float step)
    {
        headlightBrightness = Mathf.Clamp(headlightBrightness + step, 0.1f, 3f);
        ApplyLights();
        Debug.Log($"[SubmarineController] Light brightness x{headlightBrightness:0.00}");
    }

    /// <summary>Flip the headlights (for UI buttons / NOVA controls later).</summary>
    public void ToggleHeadlights() => SetHeadlights(!headlightsOn);

    // ---------------------------------------------------------------------------------
    // Meta Quest Touch controller actions (work through OpenXR when a headset is connected)
    InputAction xrLeftStick, xrRightStick, xrBoost, xrLights, xrGripUp, xrGripDown, xrLevel, xrFloods;

    void OnEnable()
    {
        xrLeftStick  = new InputAction("XR Left Stick",  InputActionType.Value, "<XRController>{LeftHand}/{Primary2DAxis}",  processors: "stickDeadzone");
        xrRightStick = new InputAction("XR Right Stick", InputActionType.Value, "<XRController>{RightHand}/{Primary2DAxis}", processors: "stickDeadzone");
        xrBoost      = new InputAction("XR Boost",       InputActionType.Value, "<XRController>{RightHand}/{Trigger}");
        xrLights     = new InputAction("XR Lights",      InputActionType.Button, "<XRController>{RightHand}/{PrimaryButton}");
        xrFloods     = new InputAction("XR Flood Lights", InputActionType.Button, "<XRController>{RightHand}/{Primary2DAxisClick}");
        xrGripUp     = new InputAction("XR Thrust Up",   InputActionType.Button, "<XRController>{RightHand}/{GripButton}");
        xrGripDown   = new InputAction("XR Thrust Down", InputActionType.Button, "<XRController>{LeftHand}/{GripButton}");
        xrLevel      = new InputAction("XR Level Out",   InputActionType.Button, "<XRController>{LeftHand}/{SecondaryButton}");
        foreach (var a in XrActions()) a.Enable();
        EnableJoystick();
    }

    void OnDisable()
    {
        foreach (var a in XrActions()) a?.Dispose();
        xrLeftStick = xrRightStick = xrBoost = xrLights = xrGripUp = xrGripDown = xrLevel = xrFloods = null;
        DisableJoystick();
    }

    InputAction[] XrActions() => new[] { xrLeftStick, xrRightStick, xrBoost, xrLights, xrGripUp, xrGripDown, xrLevel, xrFloods };

    // ---------------------------------------------------------------------------------
    // Flight joystick (Logitech Extreme 3D Pro, as in the Nova Controller Test project; any other joystick works
    // through the generic <Joystick> bindings):
    //   stick forward/back = pitch (forward = nose down), stick left/right = roll,
    //   hat up/down = forward/back, hat left/right and stick twist = turn,
    //   throttle lever = boost (centre or "-" = none, full "+" = full boost), trigger = sonar ping (SubmarineSonar).
    InputAction joyPitch, joyRoll, joyHat, joyTwist, joyThrottle;

    void EnableJoystick()
    {
        joyPitch = new InputAction("Joystick Pitch", InputActionType.Value, processors: "axisDeadzone");
        joyPitch.AddBinding("<HID::Logitech Logitech Extreme 3D>/stick/y"); joyPitch.AddBinding("<Joystick>/stick/y");
        joyRoll = new InputAction("Joystick Roll", InputActionType.Value, processors: "axisDeadzone");
        joyRoll.AddBinding("<HID::Logitech Logitech Extreme 3D>/stick/x"); joyRoll.AddBinding("<Joystick>/stick/x");
        joyHat = new InputAction("Joystick Hat", InputActionType.Value, expectedControlType: "Vector2");
        joyHat.AddBinding("<HID::Logitech Logitech Extreme 3D>/hat"); joyHat.AddBinding("<Joystick>/hat");
        joyTwist = new InputAction("Joystick Twist", InputActionType.Value, processors: "axisDeadzone");
        joyTwist.AddBinding("<HID::Logitech Logitech Extreme 3D>/twist"); joyTwist.AddBinding("<Joystick>/twist");
        joyThrottle = new InputAction("Joystick Throttle", InputActionType.Value);
        joyThrottle.AddBinding("<HID::Logitech Logitech Extreme 3D>/slider").WithProcessor("Invert");   // + end of the lever = +1
        foreach (var a in JoyActions()) a.Enable();
    }

    void DisableJoystick()
    {
        foreach (var a in JoyActions()) a?.Dispose();
        joyPitch = joyRoll = joyHat = joyTwist = joyThrottle = null;
    }

    InputAction[] JoyActions() => new[] { joyPitch, joyRoll, joyHat, joyTwist, joyThrottle };

    void Update()
    {
        ReadInput();
    }

    void ReadInput()
    {
        throttleInput = turnInput = verticalInput = pitchInput = rollInput = 0f;
        boosting = false; levelInput = false;
        bool toggleLights = false;
        bool free = flightMode == FlightMode.Free360;

        // Right stick / arrows ↑↓: pitch in Free 360, straight up/down in Gentle.
        float rightY = 0f, rightX = 0f, thrust = 0f;

        // The keyboard ALWAYS drives the submarine (also with the XR Device Simulator: the camera is locked
        // to the seat by VRCockpitCamera, so the simulator's W A S D / Q E can't pull the view away).
        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.wKey.isPressed) throttleInput += 1f;
            if (kb.sKey.isPressed) throttleInput -= 1f;
            if (kb.dKey.isPressed) turnInput += 1f;
            if (kb.aKey.isPressed) turnInput -= 1f;
            if (kb.eKey.isPressed) thrust += 1f;
            if (kb.qKey.isPressed) thrust -= 1f;
            if (kb.upArrowKey.isPressed) rightY += 1f;
            if (kb.downArrowKey.isPressed) rightY -= 1f;
            if (kb.rightArrowKey.isPressed) rightX += 1f;
            if (kb.leftArrowKey.isPressed) rightX -= 1f;
            boosting |= kb.leftShiftKey.isPressed;
            levelInput |= kb.spaceKey.isPressed;
            // L = headlights, but only when this script drives: the Orientation Cube's movement uses L (hold) to level
            // out. Then the headlights are on F (below), like the Nova Controller Test scene.
            if (controlMovement) toggleLights |= kb.lKey.wasPressedThisFrame;
            if (controlMovement && kb.mKey.wasPressedThisFrame) SwitchFlightMode();
            if (kb.kKey.wasPressedThisFrame) SetFloodLights(!floodLightsOn);
            if (kb.minusKey.wasPressedThisFrame) ChangeBrightness(-0.25f);
            if (kb.equalsKey.wasPressedThisFrame) ChangeBrightness(+0.25f);
        }

        // Gamepad D-pad: up/down = brighter/dimmer, right = flood lights
        if (Gamepad.current != null)
        {
            var dpad = Gamepad.current.dpad;
            if (dpad.up.wasPressedThisFrame) ChangeBrightness(+0.25f);
            if (dpad.down.wasPressedThisFrame) ChangeBrightness(-0.25f);
            if (dpad.right.wasPressedThisFrame) SetFloodLights(!floodLightsOn);
        }
        if (xrFloods != null && xrFloods.WasPressedThisFrame()) SetFloodLights(!floodLightsOn);

        // Extra keys (always on): number pad, if you prefer it.
        //   Numpad 8/2 forward/back, 4/6 turn, 1/3 nose up/down, 7/9 roll, +/- thrusters,
        //   Numpad Enter (hold) boost, Numpad 0 (hold) level out, F headlights.
        Keyboard simKb = Keyboard.current;
        if (simKb != null)
        {
            if (simKb.numpad8Key.isPressed) throttleInput += 1f;
            if (simKb.numpad2Key.isPressed) throttleInput -= 1f;
            if (simKb.numpad6Key.isPressed) turnInput += 1f;
            if (simKb.numpad4Key.isPressed) turnInput -= 1f;
            if (simKb.numpad3Key.isPressed) rightY += 1f;    // = right stick forward: nose down in Free 360
            if (simKb.numpad1Key.isPressed) rightY -= 1f;    // = right stick back:    nose up in Free 360
            if (simKb.numpad9Key.isPressed) rightX += 1f;    // roll right
            if (simKb.numpad7Key.isPressed) rightX -= 1f;    // roll left
            if (simKb.numpadPlusKey.isPressed) thrust += 1f;
            if (simKb.numpadMinusKey.isPressed) thrust -= 1f;
            boosting |= simKb.numpadEnterKey.isPressed;
            levelInput |= simKb.numpad0Key.isPressed;
            if (!useSubControls) toggleLights |= simKb.fKey.wasPressedThisFrame;   // old hard-coded F (now in SubControls)
        }

        if (xrLeftStick != null)
        {
            Vector2 l = xrLeftStick.ReadValue<Vector2>();
            Vector2 r = xrRightStick.ReadValue<Vector2>();
            throttleInput += l.y;
            turnInput += l.x;
            rightY += r.y;
            rightX += r.x;
            if (xrGripUp.IsPressed()) thrust += 1f;
            if (xrGripDown.IsPressed()) thrust -= 1f;
            boosting |= xrBoost.ReadValue<float>() > 0.5f;
            levelInput |= xrLevel.IsPressed();
            toggleLights |= xrLights.WasPressedThisFrame();
        }

        // Flight joystick
        float leverBoost = 0f;
        if (joyPitch != null)
        {
            rightY += joyPitch.ReadValue<float>();      // stick forward = nose down (like the arrow keys / right stick)
            rightX += joyRoll.ReadValue<float>();       // stick right = roll right
            Vector2 hat = joyHat.ReadValue<Vector2>();
            throttleInput += hat.y;                     // hat up = forward, down = back
            turnInput += hat.x + joyTwist.ReadValue<float>();   // hat left/right or twist = turn
            leverBoost = Mathf.Max(0f, joyThrottle.ReadValue<float>());   // only the "+" half boosts
        }

        Gamepad pad = Gamepad.current;
        if (pad != null)
        {
            Vector2 l = pad.leftStick.ReadValue();
            Vector2 r = pad.rightStick.ReadValue();
            throttleInput += l.y;
            turnInput += l.x;
            rightY += r.y;
            rightX += r.x;
            if (pad.rightShoulder.isPressed) thrust += 1f;
            if (pad.leftShoulder.isPressed) thrust -= 1f;
            boosting |= pad.rightTrigger.ReadValue() > 0.5f;
            levelInput |= pad.buttonWest.isPressed;
            toggleLights |= pad.buttonSouth.wasPressedThisFrame;
        }

        if (free)
        {
            pitchInput = stickForwardNoseDown ? rightY : -rightY;
            rollInput = rightX;
            verticalInput = thrust;
        }
        else
        {
            verticalInput = thrust + rightY;   // Gentle: right stick moves straight up/down
        }

        throttleInput = Mathf.Clamp(throttleInput, -1f, 1f);
        turnInput = Mathf.Clamp(turnInput, -1f, 1f);
        boostAmount = boosting ? 1f : Mathf.Clamp01(leverBoost);
        boosting = boostAmount > 0.01f;
        verticalInput = Mathf.Clamp(verticalInput, -1f, 1f);
        pitchInput = Mathf.Clamp(pitchInput, -1f, 1f);
        rollInput = Mathf.Clamp(rollInput, -1f, 1f);

        // Headlights from the F10 controls list: a press toggles, the Warthog on/off switch sets them directly.
        if (useSubControls)
        {
            toggleLights |= SubControls.Pressed(SubControls.LightsToggle);
            if (SubControls.Pressed(SubControls.LightsSwitch) || SubControls.Released(SubControls.LightsSwitch))
            {
                autoLightsDone = true;
                SetHeadlights(SubControls.Held(SubControls.LightsSwitch));
            }
        }

        if (toggleLights)
        {
            autoLightsDone = true;   // the pilot is in control now
            SetHeadlights(!headlightsOn);
        }

        // Switch the lights on by themselves when it gets dark (only once, and only if the pilot hasn't chosen).
        if (!autoLightsDone && autoHeadlightsDepth > 0f && depthMetres >= autoHeadlightsDepth)
        {
            autoLightsDone = true;
            if (!headlightsOn) SetHeadlights(true);
        }
    }

    /// <summary>Switch between Free 360 and Gentle while playing (M key).</summary>
    public void SwitchFlightMode()
    {
        flightMode = flightMode == FlightMode.Free360 ? FlightMode.Gentle : FlightMode.Free360;
        // Continue smoothly: take the current heading as the Gentle heading.
        Vector3 flatForward = Vector3.ProjectOnPlane(rb.rotation * Vector3.forward, Vector3.up);
        if (flatForward.sqrMagnitude < 0.001f) flatForward = Vector3.ProjectOnPlane(rb.rotation * Vector3.up, Vector3.up);
        yaw = Quaternion.LookRotation(flatForward.normalized, Vector3.up).eulerAngles.y;
        gentlePitch = gentleRoll = 0f;
        Debug.Log($"[SubmarineController] Flight mode: {flightMode}");
    }

    // ---------------------------------------------------------------------------------
    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        touchingRock = false;
        if (!controlMovement)
        {
            // Another script drives: only keep the read-outs up to date.
            if (scaleSettings != null) depthMetres = scaleSettings.WorldYToDepthMetres(transform.position.y);
            currentAngles = transform.eulerAngles;
            return;
        }
        if (flightMode == FlightMode.Free360) FlyFree360(dt);
        else FlyGentle(dt);

        ApplyWaveFloating(dt);
        ApplySolidSeabed(dt);
        rb.MoveRotation(pendingRotation);

        if (scaleSettings != null)
            depthMetres = scaleSettings.WorldYToDepthMetres(rb.position.y);
        currentAngles = rb.rotation.eulerAngles;
    }

    /// <summary>Full 6-direction flight: rotate around the submarine's own axes, move along its own axes.</summary>
    void FlyFree360(float dt)
    {
        float boost = Mathf.Lerp(1f, boostMultiplier, boostAmount);   // keys/buttons: full boost; joystick lever: any amount

        // ---- Rotation rates (smooth start/stop) ----
        // Unity: +X = nose down, +Y = turn right, +Z = roll LEFT  (so roll right = negative Z).
        Vector3 targetRates = new Vector3(pitchInput * maxPitchRate, turnInput * maxTurnRate, -rollInput * maxRollRate);
        rotationRates = Vector3.MoveTowards(rotationRates, targetRates, turnAcceleration * dt);

        Quaternion rotation = rb.rotation * Quaternion.Euler(rotationRates * dt);   // around its OWN axes

        // ---- Level out (hold Space / X / Y), or automatically when idle ----
        bool steeringTilt = Mathf.Abs(pitchInput) > 0.05f || Mathf.Abs(rollInput) > 0.05f;
        if (levelInput || (autoLevelWhenIdle && !steeringTilt))
        {
            Vector3 flatForward = Vector3.ProjectOnPlane(rotation * Vector3.forward, Vector3.up);
            if (flatForward.sqrMagnitude < 0.001f)
            {
                // Pointing straight down: pulling the nose up makes the ROOF the new forward.
                // Pointing straight up: pushing the nose down makes the FLOOR the new forward.
                float noseDown = Mathf.Sign(Vector3.Dot(rotation * Vector3.forward, Vector3.down));
                flatForward = Vector3.ProjectOnPlane(rotation * Vector3.up, Vector3.up) * noseDown;
            }
            if (flatForward.sqrMagnitude > 0.001f)
            {
                Quaternion upright = Quaternion.LookRotation(flatForward.normalized, Vector3.up);
                float speed = levelInput ? levelOutSpeed : levelOutSpeed * 0.3f;
                rotation = Quaternion.RotateTowards(rotation, upright, speed * dt);
            }
        }

        pendingRotation = rotation;

        // ---- Movement along the submarine's own axes ----
        Vector3 local = Quaternion.Inverse(rotation) * rb.linearVelocity;
        float targetForward = throttleInput >= 0f ? throttleInput * maxForwardSpeed : throttleInput * maxReverseSpeed;
        local.z = Mathf.MoveTowards(local.z, targetForward * boost, acceleration * boost * dt);
        local.x = Mathf.MoveTowards(local.x, 0f, acceleration * dt);                                    // no side drift
        local.y = Mathf.MoveTowards(local.y, verticalInput * maxVerticalSpeed * boost, verticalAcceleration * boost * dt);

        Vector3 world = rotation * local;
        world = ApplySurfaceLimit(world);
        rb.linearVelocity = world;

        forwardSpeed = local.z;
        verticalSpeed = world.y;
    }

    /// <summary>Stable flight: always upright, small automatic tilt only.</summary>
    void FlyGentle(float dt)
    {
        float boost = Mathf.Lerp(1f, boostMultiplier, boostAmount);   // keys/buttons: full boost; joystick lever: any amount

        // Work in a "flat" frame that only follows the heading (yaw), so tilting never changes the direction of travel.
        Quaternion heading = Quaternion.Euler(0f, yaw, 0f);
        Vector3 local = Quaternion.Inverse(heading) * rb.linearVelocity;

        float targetForward = throttleInput >= 0f ? throttleInput * maxForwardSpeed : throttleInput * maxReverseSpeed;
        local.z = Mathf.MoveTowards(local.z, targetForward * boost, acceleration * boost * dt);
        local.x = Mathf.MoveTowards(local.x, 0f, acceleration * dt);
        local.y = Mathf.MoveTowards(local.y, verticalInput * maxVerticalSpeed * boost, verticalAcceleration * boost * dt);

        Vector3 world = ApplySurfaceLimit(heading * local);
        rb.linearVelocity = world;

        // Turning
        rotationRates.y = Mathf.MoveTowards(rotationRates.y, turnInput * maxTurnRate, turnAcceleration * dt);
        rotationRates.x = rotationRates.z = 0f;
        yaw += rotationRates.y * dt;

        // Gentle tilt: nose down when diving, small lean in turns
        float verticalFraction = Mathf.Clamp(-world.y / Mathf.Max(0.01f, maxVerticalSpeed), -1f, 1f);
        float k = 1f - Mathf.Exp(-tiltResponse * dt);
        gentlePitch = Mathf.Lerp(gentlePitch, verticalFraction * maxPitch, k);
        gentleRoll = Mathf.Lerp(gentleRoll, -(rotationRates.y / Mathf.Max(0.01f, maxTurnRate)) * maxRoll, k);

        // Slerp so that switching from Free 360 back to Gentle rights the submarine smoothly.
        Quaternion target = Quaternion.Euler(gentlePitch, yaw, gentleRoll);
        pendingRotation = Quaternion.Slerp(rb.rotation, target, 1f - Mathf.Exp(-3f * dt));

        forwardSpeed = local.z;
        verticalSpeed = world.y;
    }

    /// <summary>Height of the water surface (with waves) at a point. Flat sea level if there is no URP ocean.</summary>
    float WaterY(Vector3 p)
    {
        URPOcean ocean = URPOcean.Instance;
        if (ocean != null && ocean.isActiveAndEnabled) return ocean.GetWaterHeight(p.x, p.z);
        return scaleSettings != null ? scaleSettings.surfaceY : 0f;
    }

    /// <summary>
    /// At the surface: bob with the wave height and rock with the wave slope (pitch + roll), like a floating boat.
    /// Lets go as soon as the pilot dives (Q, or nose down while moving).
    /// </summary>
    void ApplyWaveFloating(float dt)
    {
        floatingOnSurface = false;
        if (!floatOnWaves) { hasLastWaterY = false; return; }

        Vector3 p = rb.position;
        float waterY = WaterY(p);
        float waterVelocity = hasLastWaterY ? (waterY - lastWaterY) / dt : 0f;   // how fast the wave lifts/drops here
        lastWaterY = waterY; hasLastWaterY = true;

        float floatY = waterY - minDepthBelowSurface;   // the pilot's hip height when floating
        Vector3 forwardNow = pendingRotation * Vector3.forward;
        bool noseDownDive = Mathf.Abs(throttleInput) > 0.1f && Vector3.Dot(forwardNow * Mathf.Sign(throttleInput), Vector3.down) > 0.17f;
        bool wantsToDive = verticalInput < -0.1f || noseDownDive;
        if (wantsToDive || p.y < floatY - floatCatchDistance) return;

        floatingOnSurface = true;

        // ---- Bob: follow the wave height (plus the wave's own up/down speed, so it rides smoothly) ----
        Vector3 v = rb.linearVelocity;
        float targetVy = (floatY - p.y) * bobResponse + waterVelocity;
        if (verticalInput > 0.1f) targetVy = Mathf.Min(targetVy, v.y);   // already at the top: rising does nothing more
        v.y = Mathf.Lerp(v.y, targetVy, 1f - Mathf.Exp(-8f * dt));
        rb.linearVelocity = v;

        // ---- Rock: tilt with the wave slope under the hull ----
        bool steeringTilt = Mathf.Abs(pitchInput) > 0.05f || Mathf.Abs(rollInput) > 0.05f || levelInput;
        if (flightMode == FlightMode.Free360 && steeringTilt) return;   // the pilot is tilting on purpose

        Vector3 flatForward = Vector3.ProjectOnPlane(forwardNow, Vector3.up);
        if (flatForward.sqrMagnitude < 0.001f) return;
        flatForward.Normalize();
        Vector3 flatRight = Vector3.Cross(Vector3.up, flatForward);
        float L = Mathf.Max(0.5f, hullHalfLength);
        float hFront = WaterY(p + flatForward * L), hBack = WaterY(p - flatForward * L);
        float hRight = WaterY(p + flatRight * L * 0.6f), hLeft = WaterY(p - flatRight * L * 0.6f);

        // Unity: +X pitch = nose down (front lower), +Z roll = left side down (right higher).
        float wavePitch = Mathf.Atan2(hBack - hFront, 2f * L) * Mathf.Rad2Deg * waveTiltAmount;
        float waveRoll  = Mathf.Atan2(hRight - hLeft, 1.2f * L) * Mathf.Rad2Deg * waveTiltAmount;
        wavePitch = Mathf.Clamp(wavePitch, -maxWaveTilt, maxWaveTilt);
        waveRoll  = Mathf.Clamp(waveRoll,  -maxWaveTilt, maxWaveTilt);

        Quaternion onWave = Quaternion.LookRotation(flatForward, Vector3.up) * Quaternion.Euler(wavePitch, 0f, waveRoll);
        pendingRotation = Quaternion.Slerp(pendingRotation, onWave, 1f - Mathf.Exp(-waveTiltResponse * dt));
    }

    /// <summary>
    /// Makes the seabed, rocks and cliffs SOLID: before moving, the hull "looks ahead" along its movement.
    /// If rock is in the way, the part of the speed going INTO the rock is removed, so the submarine stops
    /// against it or slides along it (never through it, even at boost speed). A last safety check keeps the
    /// bottom of the hull above the terrain.
    /// </summary>
    /// <summary>
    /// Like rb.SweepTest, but sea creatures don't count: the submarine is far heavier than a fish,
    /// so it pushes them aside (MarineCreature) instead of stopping. Returns the nearest rock hit.
    /// </summary>
    bool SweepForRock(Vector3 direction, float distance, out RaycastHit nearest)
    {
        nearest = default;
        bool found = false;
        foreach (RaycastHit h in rb.SweepTestAll(direction, distance, QueryTriggerInteraction.Ignore))
        {
            if (MarineCreature.IsCreature(h.collider)) continue;
            // Swimming animals (OceanViz fish, the megalodon) have their own Rigidbody: let the physics engine
            // decide by mass. The 20-tonne submarine shoves a small fish aside; a huge animal can still shove back.
            if (h.rigidbody != null && h.rigidbody != rb && !h.rigidbody.isKinematic) continue;
            if (!found || h.distance < nearest.distance) { nearest = h; found = true; }
        }
        return found;
    }

    // Surface limit when another script drives (it doesn't know where the sea surface is): the pilot's hip never goes
    // higher than when floating. (When this script drives, Free 360 / Gentle and the wave floating do this.)
    void LateUpdate()
    {
        if (controlMovement || rb == null) return;
        float ceilingY = WaterY(transform.position) - minDepthBelowSurface;
        if (transform.position.y > ceilingY)
        {
            Vector3 p = transform.position;
            p.y = ceilingY;
            transform.position = p;
        }
    }

    /// <summary>Something hit the hull without a physics collision (the megalodon): crash sound and other reactions.</summary>
    // From Erika's TheMeg (7 Dec): her MegalodonChase calls ReportHit. Same job as ReportImpact above, kept under her name.
    public void ReportHit(float speed) => Impact?.Invoke(speed);

    void OnCollisionEnter(Collision collision)
    {
        // Physical bumps (fish, megalodon, objects) – rock is usually caught earlier by the look-ahead check.
        Impact?.Invoke(collision.relativeVelocity.magnitude);
    }

    void ApplySolidSeabed(float dt)
    {
        if (!solidSeabed) return;
        Vector3 v = rb.linearVelocity;

        // 1. Look ahead with the whole hull shape (up to 3 times, to slide along corners).
        for (int i = 0; i < 3; i++)
        {
            float distance = v.magnitude * dt;
            if (distance < 0.0001f) break;
            if (!SweepForRock(v.normalized, distance + collisionSkin, out RaycastHit hit)) break;
            float into = Vector3.Dot(v, hit.normal);
            if (into >= 0f) break;
            v -= hit.normal * into;                          // remove the speed going into the rock -> slide
            if (-into > impactSpeedThreshold)
            {
                touchingRock = true;
                Impact?.Invoke(-into);
            }
        }

        // 2. Safety net: never let the bottom of the hull sink into the terrain.
        foreach (Collider c in hullColliders)
        {
            if (c == null || !c.enabled || c.isTrigger) continue;
            Bounds b = c.bounds;
            if (TryGetSeabedY(b.center.x, b.center.z, out float seabedY) && b.min.y < seabedY)
                v.y = Mathf.Max(v.y, (seabedY - b.min.y) / dt * 0.5f);   // push back up out of the ground
        }

        rb.linearVelocity = v;
    }

    static bool TryGetSeabedY(float x, float z, out float y)
    {
        foreach (Terrain t in Terrain.activeTerrains)
        {
            Vector3 p = t.transform.position, s = t.terrainData.size;
            if (x >= p.x && x <= p.x + s.x && z >= p.z && z <= p.z + s.z)
            {
                y = p.y + t.SampleHeight(new Vector3(x, 0f, z));
                return true;
            }
        }
        y = 0f;
        return false;
    }

    /// <summary>Stops the submarine rising out of the water.</summary>
    Vector3 ApplySurfaceLimit(Vector3 worldVelocity)
    {
        if (scaleSettings == null) return worldVelocity;
        float ceilingY = WaterY(rb.position) - minDepthBelowSurface;   // follows the waves
        if (rb.position.y >= ceilingY && worldVelocity.y > 0f) worldVelocity.y = 0f;
        if (rb.position.y > ceilingY + 0.5f) worldVelocity.y = Mathf.Min(worldVelocity.y, -1f);   // gently push back down
        return worldVelocity;
    }
}
