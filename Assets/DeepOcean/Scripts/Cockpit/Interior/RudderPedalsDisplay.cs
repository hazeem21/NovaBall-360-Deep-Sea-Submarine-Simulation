using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

/// <summary>
/// Moves the TFRP rudder pedals in the cockpit like the real ones under the pilot's feet:
///   - slide the real pedals: one pedal goes forward, the other comes back
///   - press with your toes: that pedal tips forward
/// Pedals not plugged in? They follow the Yaw keys (A / D), so you can test at your desk.
/// It only SHOWS the pedals. What they do is set in the F10 menu.
/// Added by Tools > Deep Ocean > Submarine Cockpit > Set Up New HOTAS And Pedals.
/// </summary>
public class RudderPedalsDisplay : MonoBehaviour
{
    [Tooltip("How far each pedal slides (model units).")]
    [Range(0f, 0.08f)] public float slide = 0.05f;
    [Tooltip("How far a pedal tips when you press with your toes (degrees).")]
    [Range(0f, 25f)] public float toeTilt = 14f;
    [Tooltip("Tick if the pedals slide the wrong way round.")]
    public bool reverseSlide;
    [Tooltip("Tick if pressing the left toe tips the right pedal.")]
    public bool swapToes;

    class Axis { public InputControl<float> control; public float rest; }

    Transform left, right;
    Vector3 leftRest, rightRest, rail;
    InputDevice device;
    Axis rudder = new Axis(), toeL = new Axis(), toeR = new Axis();
    float yaw, pressL, pressR, nextScan;

    void Start()
    {
        Transform game = ThrustmasterParts.Game(transform);
        if (game == null) { enabled = false; return; }
        Transform parts = game.Find("RootGeometryContainer");
        left = ThrustmasterParts.Pivot(game, "Pedal_Left", new Vector3(-0.161f, 0.045f, -0.17f));
        right = ThrustmasterParts.Pivot(game, "Pedal_Right", new Vector3(0.181f, 0.045f, -0.17f));
        foreach (string n in new[] { "apr", "mijloc_scaun", "nail02", "nail03" }) Move(parts, n, left);
        foreach (string n in new[] { "apr_right", "mijloc_scaun01", "nail", "nail01" }) Move(parts, n, right);
        leftRest = left.localPosition; rightRest = right.localPosition;
        rail = new Vector3(0f, Mathf.Sin(56.5f * Mathf.Deg2Rad), -Mathf.Cos(56.5f * Mathf.Deg2Rad));    // along the two metal rails (the FBX faces backwards)
    }

    static void Move(Transform parts, string name, Transform to) { Transform t = parts.Find(name); if (t) t.SetParent(to, true); }

    void Scan()
    {
        device = null;
        foreach (InputDevice d in InputSystem.devices) if (ControllerTagger.TagFor(d) == ControllerTagger.Rudder) device = d;
        Use(rudder, SubControls.YawStarboard, "rz");
        Use(toeL, SubControls.LeftBrake, "stick/x");
        Use(toeR, SubControls.RightBrake, "stick/y");
    }

    // the axis chosen for this row in the F10 menu, or else the usual one
    void Use(Axis a, string row, string usual)
    {
        const string start = "<Joystick>{" + ControllerTagger.Rudder + "}/";
        string path = usual;
        foreach (InputBinding b in SubControls.Get(row).bindings)
            if (b.effectivePath != null && b.effectivePath.StartsWith(start)) path = b.effectivePath.Substring(start.Length);
        var c = device?.TryGetChildControl(path) as InputControl<float>;
        if (c is ButtonControl) c = device.TryGetChildControl(usual) as InputControl<float>;
        if (c == a.control) return;
        a.control = c; a.rest = 0f;
    }

    // a toe pedal rests at one END of its axis (which end depends on the axis) and reports nothing until it is first moved
    static float Toe(Axis a, string row)
    {
        if (a.control == null) return SubControls.Lever(row);
        float v = a.control.ReadValue();
        if (a.rest == 0f) { if (Mathf.Abs(v) < 0.5f) return 0f; a.rest = Mathf.Sign(v); }
        return Mathf.Clamp01(Mathf.Abs(v - a.rest) * 0.5f);
    }

    void LateUpdate()
    {
        if (Time.unscaledTime >= nextScan) { nextScan = Time.unscaledTime + 1f; Scan(); }
        float y = rudder.control != null ? rudder.control.ReadValue() : SubControls.Axis(SubControls.Yaw);
        float l = Toe(toeL, SubControls.LeftBrake), r = Toe(toeR, SubControls.RightBrake);
        if (reverseSlide) y = -y;
        if (swapToes) (l, r) = (r, l);

        float k = 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime);
        yaw = Mathf.Lerp(yaw, Mathf.Clamp(y, -1f, 1f), k); pressL = Mathf.Lerp(pressL, l, k); pressR = Mathf.Lerp(pressR, r, k);

        left.localPosition = leftRest - rail * (yaw * slide);
        right.localPosition = rightRest + rail * (yaw * slide);
        left.localRotation = Quaternion.Euler(-pressL * toeTilt, 0f, 0f);
        right.localRotation = Quaternion.Euler(-pressR * toeTilt, 0f, 0f);
    }
}
