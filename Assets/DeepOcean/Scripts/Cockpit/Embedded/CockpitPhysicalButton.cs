using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Makes one of the GLB cockpit's own buttons work (Headlight_Button, Sonar_Button, Engine_Button on the left
/// console, Emergency_Button on the dashboard). The button model is not replaced: it gets
///   - an ILLUMINATED CAP (a thin glowing disc on top) showing the real state of what it controls,
///   - a short press-down movement when pressed,
///   - the real action.
/// Pressing: click it with the mouse (desktop), or touch it with a VR controller ("poke"). Your keys and the
/// NOVA ball controls keep working exactly as before - the cap always shows the real state, whatever switched it.
///
/// Actions:  Headlights (toggle, like F) · Floodlights (toggle, like K) · Sonar Ping (like Tab) ·
///           Engine Page (flips the Engine screen's page) · Emergency Lights Out (all exterior lights OFF at once -
///           the way to hide from the megalodon; the cap flashes red while there is a critical warning).
/// No physics colliders are added (the press is detected from the button's bounds), so the submarine's
/// collisions are unchanged.
/// </summary>
public class CockpitPhysicalButton : MonoBehaviour
{
    public enum Action { None, Headlights, Floodlights, SonarPing, EnginePage, EmergencyLightsOut }

    [Tooltip("What the button does.")]
    public Action action = Action.Headlights;

    [Header("Pressing")]
    [Tooltip("Click it with the mouse (desktop testing).")]
    public bool mouseClick = true;
    [Tooltip("Touch it with a VR controller.")]
    public bool vrPoke = true;
    [Tooltip("Objects that press buttons by touching them. Empty = the XR rig's controllers / hands, found by name.")]
    public List<Transform> pokers = new List<Transform>();
    [Tooltip("How close (model units, ~metres in the cabin) a controller must come to press.")]
    public float pokeRadius = 0.025f;
    [Tooltip("How far the button travels when pressed (model units).")]
    public float pressTravel = 0.004f;

    [Header("Illuminated cap")]
    public bool illuminatedCap = true;
    [Tooltip("Unlit material for the glowing cap (made by the setup tool).")]
    public Material lampMaterial;
    [Tooltip("Cap size as a fraction of the button's width.")]
    [Range(0.2f, 1f)] public float capSize = 0.6f;
    [Range(0f, 1f)] public float offBrightness = 0.12f;

    /// <summary>Raised after the button's action ran.</summary>
    public event System.Action<CockpitPhysicalButton> Pressed;

    Renderer rend;
    Renderer cap;
    MaterialPropertyBlock mpb;
    Vector3 restLocal;
    float pressedUntil, cooldownUntil, nextFind;
    readonly HashSet<Transform> inside = new HashSet<Transform>();
    Color shownColour = new Color(-1, 0, 0);
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"), ColorId = Shader.PropertyToID("_Color");

    void Start()
    {
        rend = GetComponent<Renderer>();
        restLocal = transform.localPosition;
        if (illuminatedCap && lampMaterial != null && rend != null) MakeCap();
    }

    void MakeCap()
    {
        Bounds b = rend.bounds;   // world space
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "Illuminated Cap (made by CockpitPhysicalButton)";
        Destroy(go.GetComponent<Collider>());
        go.layer = gameObject.layer;
        Transform t = go.transform;
        t.SetParent(transform, true);
        Vector3 up = transform.parent != null ? transform.parent.up : Vector3.up;
        t.rotation = Quaternion.FromToRotation(Vector3.up, up);
        float width = Mathf.Min(b.size.x, b.size.z) * capSize;
        float thick = width * 0.08f;
        // a cylinder primitive is 1 wide and 2 high
        t.localScale = Vector3.one;
        Vector3 worldScale = new Vector3(width, thick * 0.5f, width);
        Vector3 ls = transform.lossyScale;
        t.localScale = new Vector3(worldScale.x / ls.x, worldScale.y / ls.y, worldScale.z / ls.z);
        t.position = new Vector3(b.center.x, b.center.y, b.center.z) + up * (b.extents.y + thick * 0.4f);
        cap = go.GetComponent<Renderer>();
        cap.sharedMaterial = lampMaterial;
        cap.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        cap.receiveShadows = false;
        mpb = new MaterialPropertyBlock();
    }

    void Update()
    {
        if (Time.time >= cooldownUntil)
        {
            if (mouseClick && MouseClicked()) Press();
            else if (vrPoke && Poked()) Press();
        }
        // press-down movement
        float k = Time.time < pressedUntil ? 1f : 0f;
        Vector3 down = transform.parent != null ? transform.parent.InverseTransformDirection(-transform.parent.up) : Vector3.down;
        Vector3 target = restLocal + down.normalized * pressTravel * k;
        if ((transform.localPosition - target).sqrMagnitude > 1e-10f) transform.localPosition = Vector3.MoveTowards(transform.localPosition, target, pressTravel * 12f * Time.deltaTime);
        if (cap != null) ShowState();
    }

    /// <summary>Press the button from code (e.g. a UI ray or a test).</summary>
    public void Press()
    {
        cooldownUntil = Time.time + 0.35f;
        pressedUntil = Time.time + 0.15f;
        SubmarineController sub = CockpitData.Sub;
        switch (action)
        {
            case Action.Headlights: if (sub != null) sub.SetHeadlights(!sub.headlightsOn); break;
            case Action.Floodlights: if (sub != null) sub.SetFloodLights(!sub.floodLightsOn); break;
            case Action.SonarPing: if (CockpitData.Sonar != null) CockpitData.Sonar.Ping(); break;
            case Action.EnginePage:
                var es = FindFirstObjectByType<EngineScreen>();
                if (es != null) es.NextPage();
                break;
            case Action.EmergencyLightsOut:
                if (sub != null) { sub.SetHeadlights(false); sub.SetFloodLights(false); }
                break;
        }
        Pressed?.Invoke(this);
    }

    void ShowState()
    {
        SubmarineController sub = CockpitData.Sub;
        Color on = CockpitUI.Ok, c;
        switch (action)
        {
            case Action.Headlights: c = sub != null && sub.headlightsOn ? on : Off(on); break;
            case Action.Floodlights: c = sub != null && sub.floodLightsOn ? on : Off(on); break;
            case Action.SonarPing:
                float since = CockpitTelemetry.Instance != null ? Time.time - CockpitTelemetry.Instance.LastPingTime : 999f;
                c = CockpitData.Sonar == null ? Off(CockpitUI.Critical) : since < 1f ? CockpitUI.Cyan * 1.6f : Color.Lerp(Off(CockpitUI.Cyan), CockpitUI.Cyan, 0.45f);
                break;
            case Action.EnginePage:
                float thrust = CockpitTelemetry.Instance != null ? Mathf.Abs(CockpitTelemetry.Instance.ForwardSpeed) / Mathf.Max(0.1f, CockpitData.FullSpeed) : 0f;
                c = thrust > 0.9f ? CockpitUI.Warn : thrust > 0.02f ? on : Color.Lerp(Off(on), on, 0.4f);
                break;
            case Action.EmergencyLightsOut:
                SubmarineMotionState hub = CockpitData.Hub;
                bool danger = CockpitAlerts.Highest >= AlertLevel.Critical ||
                              hub != null && (hub.Stage == EncounterStage.Approaching || hub.Stage == EncounterStage.Imminent || hub.Stage == EncounterStage.Attacked);
                c = danger ? (Mathf.Repeat(Time.time * 2f, 1f) < 0.5f ? CockpitUI.Critical * 1.6f : Off(CockpitUI.Critical)) : Color.Lerp(Off(CockpitUI.Critical), CockpitUI.Critical, 0.25f);
                break;
            default: c = Off(on); break;
        }
        if (Time.time < pressedUntil) c *= 1.5f;
        c.a = 1f;
        if (c == shownColour) return;
        shownColour = c;
        cap.GetPropertyBlock(mpb);
        mpb.SetColor(BaseColorId, c);
        mpb.SetColor(ColorId, c);
        cap.SetPropertyBlock(mpb);
    }

    Color Off(Color c) => new Color(c.r * offBrightness, c.g * offBrightness, c.b * offBrightness, 1f);

    // ---------------------------------------------------------------- input

    bool MouseClicked()
    {
        if (!SubControls.Map.enabled) return false;   // clicking in the F10 screen, not in the cockpit
        Camera cam = Camera.main;
        if (cam == null || rend == null) return false;
        Vector2 pos;
#if ENABLE_INPUT_SYSTEM
        if (Mouse.current == null || !Mouse.current.leftButton.wasPressedThisFrame) return false;
        pos = Mouse.current.position.ReadValue();
#else
        if (!Input.GetMouseButtonDown(0)) return false;
        pos = Input.mousePosition;
#endif
        Ray ray = cam.ScreenPointToRay(pos);
        Bounds b = rend.bounds;
        b.Expand(b.size.magnitude * 0.15f);
        return b.IntersectRay(ray);
    }

    bool Poked()
    {
        if (rend == null) return false;
        if (pokers.Count == 0 && Time.time >= nextFind) FindPokers();
        if (pokers.Count == 0) return false;
        Bounds b = rend.bounds;
        float scale = transform.lossyScale.x;
        float r2 = pokeRadius * scale * pokeRadius * scale;
        bool pressed = false;
        foreach (Transform p in pokers)
        {
            if (p == null || !p.gameObject.activeInHierarchy) continue;
            bool now = b.SqrDistance(p.position) < r2;
            if (now && !inside.Contains(p)) { inside.Add(p); pressed = true; }   // only on the way in
            else if (!now) inside.Remove(p);
        }
        return pressed;
    }

    void FindPokers()
    {
        nextFind = Time.time + 3f;
        Transform root = transform.root;
        foreach (Transform t in root.GetComponentsInChildren<Transform>(false))
        {
            string n = t.name;
            if ((n.Contains("Controller") && (n.Contains("Left") || n.Contains("Right"))) || n == "Left Hand" || n == "Right Hand")
                pokers.Add(t);
        }
    }
}
