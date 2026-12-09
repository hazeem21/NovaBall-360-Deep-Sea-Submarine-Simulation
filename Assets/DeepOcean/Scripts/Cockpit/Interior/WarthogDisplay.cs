using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

/// <summary>
/// Shows the pilot's real Thrustmaster Warthog (stick + throttle) inside the cockpit, because in the headset you can't
/// see your hands.
///   - Buttons that do something are CYAN. The button you press turns ORANGE.
///   - Optional (off): name tags beside the controls, and a message above the dashboard saying what you pressed.
///   - The stick and the levers move with the real ones.
/// No Warthog plugged in? The keyboard lights the matching button, so you can test it at your desk.
/// It only SHOWS the controls; it never steers the submarine.
/// Added by Tools > Deep Ocean > Submarine Cockpit > Add Warthog Controller.
/// </summary>
public class WarthogDisplay : MonoBehaviour
{
    [Header("Show / hide")]
    [Tooltip("Show the name tags next to the stick and throttle.")]
    public bool showNameTags = false;
    [Tooltip("Key that shows / hides the name tags while playing (None = no key).")]
    public Key nameTagsKey = Key.None;
    [Tooltip("Show the message above the dashboard when a button is pressed.")]
    public bool showButtonMessage = false;
    [Tooltip("Colour the buttons that do something cyan. The pressed button always turns orange.")]
    public bool tintUsedButtons = true;
    [Tooltip("How long the message stays (seconds).")]
    [Range(0.5f, 6f)] public float messageSeconds = 2.5f;

    [Header("Size and place (cockpit units)")]
    [Range(0.5f, 2f)] public float textSize = 1f;
    public Vector3 stickTagsAt = new Vector3(0.40f, 0.135f, 0.2f);
    public Vector3 throttleTagsAt = new Vector3(-0.63f, 0.03f, -0.16f);
    public Vector3 messageAt = new Vector3(0f, 0f, 0.43f);

    [Header("Movement (degrees)")]
    [Range(0f, 30f)] public float stickTilt = 14f;
    public float leverIdle = -14f, leverFull = 22f;

    [Header("Set by the tool")]
    public Transform stick;
    public Transform throttle;
    public Material usedMaterial;      // cyan: this button does something
    public Material pressedMaterial;   // orange: pressed now
    public List<Renderer> hiddenRenderers = new List<Renderer>();       // the old joystick / lever, shown again on Remove
    public List<GameObject> hiddenObjects = new List<GameObject>();

    static readonly Color Orange = new Color(1f, 0.6f, 0.1f);

    class Part
    {
        public string tag, node, name;
        public string[] controls;       // Input System names; "stick" and "hat" mean the whole mini-stick / hat
        public bool[] was;
        public bool lightUp = true;     // false = only the name tag reacts (the whole grip or lever would be too much)
        public Transform t;
        public Renderer[] rends;
        public Material[][] normal;
        public List<InputAction> actions = new List<InputAction>();
        public string function = "";
        public float until;             // stays lit at least until this time, so quick taps are seen
        public bool wasAction;
        public int look = -1;
        public Text row; public Image rowBack; public LineRenderer line, dot;
    }

    const string S = ControllerTagger.Stick, T = ControllerTagger.Throttle;

    // Button numbers from the HOTAS Warthog manual, pages 4-6. Unity calls button 1 "trigger".
    static Part P(string tag, string node, string name, params string[] controls) =>
        new Part { tag = tag, node = node, name = name, controls = controls, was = new bool[controls.Length] };

    static string[] N(params int[] numbers) => System.Array.ConvertAll(numbers, n => n == 1 ? "trigger" : "button" + n);

    readonly List<Part> parts = new List<Part>
    {
        P(S, "Stick_Trigger", "Trigger", N(1, 6)),
        P(S, "Stick_S2", "Red button", N(2)),
        P(S, "Stick_S1", "Front button", N(5)),
        P(S, "Stick_S3", "Little-finger button", N(3)),
        P(S, "Stick_Paddle", "Paddle", N(4)),
        P(S, "Stick_Hat", "Top hat", "hat"),
        P(S, "Stick_HatLeft", "Left hat", N(7, 8, 9, 10)),
        P(S, "Stick_HatRight", "Right hat", N(11, 12, 13, 14)),
        P(S, "Stick_HatSide", "Side hat", N(15, 16, 17, 18, 19)),
        P(S, "Stick_Body", "Move stick", "stick"),
        P(T, "Throttle_Slew", "Mini-stick", "stick", "trigger"),
        P(T, "Throttle_Coolie", "Front hat", "hat"),
        P(T, "Throttle_LTB", "Red button", N(15)),
        P(T, "Throttle_Pinky", "Little-finger switch", N(13, 14)),
        P(T, "Throttle_Mic", "Thumb hat", N(2, 3, 4, 5, 6)),
        P(T, "Throttle_Speedbrake", "Speedbrake switch", N(7, 8)),
        P(T, "Throttle_Boat", "Boat switch", N(9, 10)),
        P(T, "Throttle_ChinaHat", "China hat", N(11, 12)),
        P(T, "Throttle_EFL", "Fuel flow L", N(16)),
        P(T, "Throttle_EFR", "Fuel flow R", N(17)),
        P(T, "Throttle_EOL", "Engine L switch", N(18, 31)),
        P(T, "Throttle_EOR", "Engine R switch", N(19, 32)),
        P(T, "Throttle_APU", "APU switch", N(20)),
        P(T, "Throttle_LGButton", "L/G button", N(21)),
        P(T, "Throttle_Flaps", "Flaps switch", N(22, 23)),
        P(T, "Throttle_EAC", "EAC switch", N(24)),
        P(T, "Throttle_RDR", "RDR switch", N(25)),
        P(T, "Throttle_APButton", "Autopilot button", N(26)),
        P(T, "Throttle_AP", "Autopilot switch", N(27, 28)),
        P(T, "Throttle_TrimWheel", "Side slider", "slider"),
        P(T, "LeverL_Body", "Left lever", "rz", "button30"),
        P(T, "LeverR_Body", "Right lever", "z", "button29"),
    };

    Transform grip, leverL, leverR;
    Quaternion gripRest, leftRest, rightRest;
    float tiltX, tiltY, left01, right01;
    InputDevice stickDevice, throttleDevice;
    Canvas stickTags, throttleTags, message;
    CanvasGroup messageGroup;
    Text messageText;
    Material overlay;
    float messageUntil, nextScan;
    string shownRows = "";
    bool devicesKnown;

    readonly ThrustmasterParts newModel = new ThrustmasterParts();
    System.Func<string, bool> switchOn;
    float idleAngle, fullAngle;

    void Start()
    {
        // the HotasWarthog FBX models: give their parts the names used below
        Transform newStick = ThrustmasterParts.Game(stick), newThrottle = ThrustmasterParts.Game(throttle);
        if (newStick) ThrustmasterParts.PrepareStick(newStick);
        if (newThrottle) newModel.PrepareThrottle(newThrottle);
        idleAngle = newThrottle ? -ThrustmasterParts.LeverSwing : leverIdle;
        fullAngle = newThrottle ? ThrustmasterParts.LeverSwing : leverFull;
        switchOn = c => Value(throttleDevice, c) > 0.3f;

        foreach (Part p in parts)
        {
            p.t = Find(p.tag == S ? stick : throttle, p.node);
            if (p.t == null) continue;
            p.lightUp = !p.node.EndsWith("_Body");
            p.rends = p.t.GetComponentsInChildren<Renderer>();
            p.normal = System.Array.ConvertAll(p.rends, r => r.sharedMaterials);
        }
        grip = Find(stick, "Stick_Grip"); leverL = Find(throttle, "Lever_Left"); leverR = Find(throttle, "Lever_Right");
        Quaternion inv = Quaternion.Inverse(transform.rotation);
        if (grip) gripRest = inv * grip.rotation;
        if (leverL) leftRest = inv * leverL.rotation;
        if (leverR) rightRest = inv * leverR.rotation;

        // lines and dots are drawn on top of the model, so you can find a button that is behind the grip
        overlay = new Material(Canvas.GetDefaultCanvasMaterial());
        overlay.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
        overlay.renderQueue = 3500;

        stickTags = MakeCanvas("Stick Tags", stickTagsAt, 0.0008f);
        throttleTags = MakeCanvas("Throttle Tags", throttleTagsAt, 0.0008f);
        message = MakeCanvas("Button Message", messageAt, 0.001f);
        var rt = (RectTransform)message.transform;
        rt.sizeDelta = new Vector2(440f, 58f);
        messageGroup = message.gameObject.AddComponent<CanvasGroup>();
        messageGroup.alpha = 0f;
        CockpitUI.Img(rt, "Back", 0, 0, 440, 58, CockpitUI.Rounded, CockpitUI.Background);
        CockpitUI.Img(rt, "Edge", 0, 0, 440, 58, CockpitUI.Outline, Orange);
        messageText = CockpitUI.Label(rt, "Text", 10, 0, 420, 58, "", 22, CockpitUI.Text, TextAnchor.MiddleCenter);
    }

    void OnDestroy()
    {
        if (overlay) Destroy(overlay);
    }

    static Transform Find(Transform root, string name)
    {
        if (root == null) return null;
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
        return null;
    }

    Canvas MakeCanvas(string name, Vector3 at, float unitsPerPixel)
    {
        var go = new GameObject(name, typeof(RectTransform)) { layer = gameObject.layer };
        go.transform.SetParent(transform, false);
        go.transform.localPosition = at;
        go.transform.localScale = Vector3.one * unitsPerPixel * textSize;
        var c = go.AddComponent<Canvas>();
        c.renderMode = RenderMode.WorldSpace;
        c.sortingOrder = 6;
        go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 3f;
        return c;
    }

    // ------------------------------------------------------------------ what each button does (from the F10 menu)

    void Scan()
    {
        stickDevice = throttleDevice = null;
        foreach (InputDevice d in InputSystem.devices)
        {
            string tag = ControllerTagger.TagFor(d);
            if (tag == S) stickDevice = d; else if (tag == T) throttleDevice = d;
        }

        string rows = "";
        foreach (Part p in parts)
        {
            p.actions.Clear();
            var says = new List<string>();
            foreach (InputAction a in SubControls.Map.actions)
                foreach (InputBinding b in a.bindings)
                {
                    if (!Uses(p, b.effectivePath)) continue;
                    if (!p.actions.Contains(a)) p.actions.Add(a);
                    string s = Short(a.name);
                    if (!says.Contains(s)) says.Add(s);
                }
            p.function = string.Join(" + ", says);
            if (p.t != null && p.function != "") rows += p.node + p.function + "|";
        }
        if (rows == shownRows) return;
        shownRows = rows;
        BuildRows(stickTags, S);
        BuildRows(throttleTags, T);
    }

    static bool Uses(Part p, string path)
    {
        string start = "<Joystick>{" + p.tag + "}/";
        if (string.IsNullOrEmpty(path) || !path.StartsWith(start)) return false;
        string c = path.Substring(start.Length);
        if (c == "button1") c = "trigger";
        foreach (string k in p.controls) if (c == k || c.StartsWith(k + "/")) return true;
        return false;
    }

    static string Short(string action)
    {
        switch (SubControls.MovementOf(action))
        {
            case SubControls.ForwardBack: return "Forward / back";
            case SubControls.Heave: return "Rise / dive";
            case SubControls.Sway: return "Slide left / right";
            case SubControls.Yaw: return "Turn left / right";
            case SubControls.Pitch: return "Nose up / down";
            case SubControls.Roll: return "Tilt left / right";
        }
        switch (action)
        {
            case SubControls.LeftLever: case SubControls.RightLever: return "Speed";
            case SubControls.LeftBrake: case SubControls.RightBrake: return "Brake";
            case SubControls.Reverse: return "Go backwards";
            case SubControls.Boost: return "Top speed (hold)";
            case SubControls.Level: return "Level the sub (hold)";
            case SubControls.AllStop: return "Stop";
            case SubControls.LightsToggle: case SubControls.LightsSwitch: return "Headlights";
            case SubControls.SonarPing: return "Sonar";
            case SubControls.SwitchCamera: return "Switch camera";
            case SubControls.Release: return "Release from crane";
        }
        return SubControls.Label(action);
    }

    void BuildRows(Canvas canvas, string tag)
    {
        for (int i = canvas.transform.childCount - 1; i >= 0; i--) Destroy(canvas.transform.GetChild(i).gameObject);
        const float w = 345f, h = 22f, gap = 3f;
        int n = 0;
        foreach (Part p in parts)
        {
            if (p.tag != tag) continue;
            if (p.line) Destroy(p.line.gameObject);
            if (p.dot) Destroy(p.dot.gameObject);
            p.row = null; p.rowBack = null; p.line = null; p.dot = null; p.look = -1;
            if (p.t == null) continue;
            p.dot = MakeDot(p.node);
            if (p.function == "") continue;
            p.rowBack = CockpitUI.Img(canvas.transform, p.node, 0, n * (h + gap), w, h, CockpitUI.Rounded, CockpitUI.Background);
            p.row = CockpitUI.Label(p.rowBack.transform, "Text", 8, 0, w - 16, h, "", 15, CockpitUI.Text);
            var lg = new GameObject("Line " + p.node) { layer = gameObject.layer };
            lg.transform.SetParent(transform, false);
            p.line = lg.AddComponent<LineRenderer>();
            p.line.sharedMaterial = overlay;
            p.line.positionCount = 2;
            p.line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            n++;
        }
        ((RectTransform)canvas.transform).sizeDelta = new Vector2(w, Mathf.Max(1f, n * (h + gap)));
    }

    // a round dot: a very short line with round ends
    LineRenderer MakeDot(string node)
    {
        var go = new GameObject("Dot " + node) { layer = gameObject.layer };
        go.transform.SetParent(transform, false);
        var l = go.AddComponent<LineRenderer>();
        l.sharedMaterial = overlay;
        l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        l.positionCount = 2;
        l.numCapVertices = 10;
        l.startColor = l.endColor = Orange;
        l.enabled = false;
        return l;
    }

    // ------------------------------------------------------------------ every frame

    void LateUpdate()
    {
        if (Time.unscaledTime >= nextScan) { nextScan = Time.unscaledTime + 1f; Scan(); }
        if (Keyboard.current != null && nameTagsKey != Key.None && Keyboard.current[nameTagsKey].wasPressedThisFrame) showNameTags = !showNameTags;

        Move();
        newModel.UpdateSwitches(switchOn);

        // tags, lines and dots only while you look from inside the cockpit (they would show through the hull)
        Camera cam = Camera.main;
        bool inside = cam != null && cam.isActiveAndEnabled &&
                      (cam.transform.position - transform.TransformPoint(0f, 0.4f, -0.3f)).magnitude < 1.2f * transform.lossyScale.x;
        stickTags.enabled = throttleTags.enabled = inside && showNameTags;

        foreach (Part p in parts) if (p.t != null) Show(p, IsOn(p), inside, cam);
        devicesKnown = true;

        float left = messageUntil - Time.unscaledTime;
        messageGroup.alpha = showButtonMessage ? Mathf.Clamp01(left * 3f) : 0f;
        message.enabled = inside && showButtonMessage && left > 0f;
        if (!inside) return;
        Face(stickTags.transform, cam); Face(throttleTags.transform, cam); Face(message.transform, cam);
    }

    void Face(Transform t, Camera cam) => t.rotation = Quaternion.LookRotation(t.position - cam.transform.position, transform.up);

    static float Value(InputDevice d, string control)
    {
        InputControl c = d?.TryGetChildControl(control);
        if (c is Vector2Control v) return v.ReadValue().magnitude;
        if (c is ButtonControl b) return b.isPressed ? 1f : 0f;
        if (c is AxisControl a) return a.ReadValue();
        return 0f;
    }

    bool IsOn(Part p)
    {
        InputDevice d = p.tag == S ? stickDevice : throttleDevice;

        // real buttons. Many Warthog switches stay where you leave them: a switch that does nothing only
        // flashes when you move it; one that has a job stays lit while it is on.
        bool pressed = false, newPress = false;
        for (int i = 0; i < p.controls.Length; i++)
        {
            string c = p.controls[i];
            if (c == "z" || c == "rz" || c == "slider") continue;     // levers have no "pressed"
            bool now = Value(d, c) > 0.3f;
            if (now && !p.was[i] && devicesKnown && c != "stick") newPress = true;
            p.was[i] = now;
            // 29 and 30 are the levers' OFF position, not something you press
            if (c != "button29" && c != "button30") pressed |= now;
            else newPress &= !now;
        }

        // the same job done with the keyboard (or any other slot in the F10 menu)
        bool action = false;
        foreach (InputAction a in p.actions)
            action |= SubControls.IsLeverRow(a.name) ? SubControls.Lever(a.name) > 0.1f
                    : SubControls.IsDirectionRow(a.name) ? a.ReadValue<float>() > 0.3f : a.IsPressed();
        bool moving = p.node == "Stick_Body" || p.node == "Throttle_Slew" || p.node.StartsWith("Lever");
        if (action && !p.wasAction && !moving) newPress = true;
        p.wasAction = action;

        if (newPress)
        {
            p.until = Time.unscaledTime + 0.6f;
            messageUntil = Time.unscaledTime + messageSeconds;
            string what = p.function != "" ? p.function : "No function";
            string where = (p.tag == S ? "Stick: " : "Throttle: ") + p.name;
            CockpitUI.Set(messageText, $"<b>{what}</b>\n<size=16><color=#9FC3D8>{where}</color></size>");
        }
        bool stays = p.function != "" || p.tag == S;      // everything on the stick springs back by itself
        return action || (pressed && stays) || Time.unscaledTime < p.until;
    }

    void Show(Part p, bool on, bool inside, Camera cam)
    {
        int look = on ? 2 : p.function != "" && tintUsedButtons ? 1 : 0;
        if (look != p.look)
        {
            p.look = look;
            Material m = look == 2 ? pressedMaterial : look == 1 ? usedMaterial : null;
            if (p.lightUp)
                for (int i = 0; i < p.rends.Length; i++)
                    p.rends[i].sharedMaterials = m == null ? p.normal[i] : System.Array.ConvertAll(p.normal[i], _ => m);
            if (p.row != null)
            {
                p.row.text = on ? $"<b>{p.name}:  {p.function}</b>" : $"<color=#66DBFF>{p.name}:</color>  {p.function}";
                p.row.color = on ? Color.black : CockpitUI.Text;
                p.rowBack.color = on ? Orange : CockpitUI.Background;
            }
            if (p.line != null)
                p.line.startColor = p.line.endColor = on ? Orange : new Color(0.4f, 0.86f, 1f, 0.35f);
        }

        // where the button is (the lever and grip tags point at their middle)
        Vector3 at = p.rends.Length > 0 ? p.rends[0].bounds.center : p.t.position;
        float s = transform.lossyScale.x;
        if (p.dot != null)
        {
            bool dot = on && inside && p.lightUp && showNameTags;
            p.dot.enabled = dot;
            if (dot)
            {
                p.dot.startWidth = p.dot.endWidth = 0.011f * s;
                Vector3 tiny = cam.transform.right * (0.0005f * s);
                p.dot.SetPosition(0, at - tiny);
                p.dot.SetPosition(1, at + tiny);
            }
        }
        if (p.line != null)
        {
            p.line.enabled = inside && showNameTags;
            if (!p.line.enabled) return;
            p.line.startWidth = p.line.endWidth = (on ? 0.0022f : 0.0009f) * s;
            // from the edge of the name tag that is nearest to the button
            RectTransform r = p.rowBack.rectTransform;
            Vector3 a = r.TransformPoint(new Vector3(0f, -r.rect.height * 0.5f, 0f));
            Vector3 b = r.TransformPoint(new Vector3(r.rect.width, -r.rect.height * 0.5f, 0f));
            p.line.SetPosition(0, (a - at).sqrMagnitude < (b - at).sqrMagnitude ? a : b);
            p.line.SetPosition(1, at);
        }
    }

    void Move()
    {
        float x, y, l, r;
        if (stickDevice != null && stickDevice.TryGetChildControl("stick") is Vector2Control v) { Vector2 q = v.ReadValue(); x = q.x; y = q.y; }
        else { x = -SubControls.Axis(SubControls.Roll); y = -SubControls.Axis(SubControls.Pitch); }   // same directions as the real stick

        // Warthog levers send their lowest value at full forward
        if (throttleDevice != null) { l = 0.5f - 0.5f * Value(throttleDevice, "rz"); r = 0.5f - 0.5f * Value(throttleDevice, "z"); }
        else l = r = Mathf.Clamp01(SubControls.Surge());

        float k = 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime);
        tiltX = Mathf.Lerp(tiltX, x, k); tiltY = Mathf.Lerp(tiltY, y, k);
        left01 = Mathf.Lerp(left01, l, k); right01 = Mathf.Lerp(right01, r, k);

        if (grip) grip.rotation = transform.rotation * Quaternion.Euler(tiltY * stickTilt, 0f, -tiltX * stickTilt) * gripRest;
        if (leverL) leverL.rotation = transform.rotation * Quaternion.Euler(Mathf.Lerp(idleAngle, fullAngle, left01), 0f, 0f) * leftRest;
        if (leverR) leverR.rotation = transform.rotation * Quaternion.Euler(Mathf.Lerp(idleAngle, fullAngle, right01), 0f, 0f) * rightRest;
    }
}
