using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Press V (the "Switch camera" control in the F10 menu, default V / stick hat H4 push),
/// Numpad ., gamepad Y / north button, or B on the right Quest controller to switch between:
///   COCKPIT view  - the pilot's eyes (used in the NOVA ball)
///   OUTSIDE view  - behind and above the submarine, so you can SEE it moving (for testing)
///
/// Attach to the Main Camera that sits inside Submarine_Rig.
/// Works in VR too: then it moves the "VR_Eye_Offset" parent (the headset still controls the camera itself).
/// </summary>
public class SubmarineViewToggle : MonoBehaviour
{
    [Tooltip("Outside camera position, relative to the submarine (x right, y up, z forward). Negative Z = behind.")]
    public Vector3 outsideOffset = new Vector3(0f, 4f, -14f);
    [Tooltip("How much the outside camera looks down (degrees).")]
    public float outsidePitch = 12f;
    [Tooltip("Start in the outside view.")]
    public bool startOutside = false;

    Transform target;          // what we move: the camera, or its VR_Eye_Offset parent in VR
    Vector3 cockpitPosition;
    Quaternion cockpitRotation;
    bool outside;
    InputAction toggleAction;

    void OnEnable()
    {
        toggleAction = new InputAction("Toggle View", InputActionType.Button);
        // C was removed here: C is Roll in SubControls, so it used to roll AND switch the camera.
        // V (and the Warthog stick button) now come from SubControls.SwitchCamera, see Update().
        toggleAction.AddBinding("<Keyboard>/numpadPeriod");   // Numpad . works even while an XR simulator is running
        toggleAction.AddBinding("<Gamepad>/buttonNorth");
        toggleAction.AddBinding("<XRController>{RightHand}/{SecondaryButton}");   // B on the right Quest controller
        toggleAction.Enable();
    }

    void OnDisable()
    {
        toggleAction?.Dispose();
        toggleAction = null;
    }

    void Start()
    {
        if (startOutside) SetView(true);
    }

    void Update()
    {
        // Switch view when EITHER:
        //  - the "Switch camera" control from SubControls is pressed (V by default, stick hat H4 push,
        //    and whatever the pilot rebinds it to in the F10 Controls menu), OR
        //  - one of this script's extra buttons is pressed (Numpad ., gamepad Y, Quest B).
        // Using "||" means one press switches the view once, even if both fire in the same frame.
        bool switchPressed = SubControls.Pressed(SubControls.SwitchCamera);
        bool extraPressed = toggleAction != null && toggleAction.WasPressedThisFrame();
        if (switchPressed || extraPressed)
            SetView(!outside);
    }

    /// <summary>
    /// In VR the headset controls the camera itself, so move its holder instead:
    ///   our own set-up:  "VR_Eye_Offset"
    ///   Unity XR Origin: the XR Origin object (parent of "Camera Offset")
    /// </summary>
    Transform CurrentTarget()
    {
        Transform parent = transform.parent;
        if (parent == null) return transform;
        if (parent.name == "VR_Eye_Offset") return parent;
        if (parent.name == "Camera Offset" && parent.parent != null) return parent.parent;
        return transform;
    }

    void SetView(bool showOutside)
    {
        Transform t = CurrentTarget();
        if (t != target)
        {
            // Remember the cockpit position of whatever we are about to move.
            target = t;
            cockpitPosition = target.localPosition;
            cockpitRotation = target.localRotation;
        }

        outside = showOutside;
        if (outside)
        {
            target.localPosition = outsideOffset;
            target.localRotation = Quaternion.Euler(outsidePitch, 0f, 0f);
        }
        else
        {
            target.localPosition = cockpitPosition;
            target.localRotation = cockpitRotation;
        }
    }
}
