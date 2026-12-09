using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Base of every cockpit dashboard panel. It builds the shared frame (dark glass, thin cyan border, soft glow,
/// header with the title and a data tag) on a world-space canvas, then calls the panel's own Build() once and
/// Refresh() every "Refresh Interval" seconds - not every frame.
///
/// Data tag in the header:  LIVE = real simulation data,  SIM = simulated (placeholder model, ready to be
/// connected to gameplay later),  LIVE+SIM = a simulated model driven by real data.
///
/// The panel is drawn where this GameObject is, facing the way its blue (Z) axis points AWAY from the pilot.
/// Move / rotate the GameObject to move the panel. In Edit mode its outline is shown as a gizmo.
/// </summary>
public abstract class CockpitPanel : MonoBehaviour
{
    public enum Source { Live, Simulated, LiveAndSimulated }

    [Header("Panel")]
    [Tooltip("Title shown in the header.")]
    public string title = "PANEL";
    [Tooltip("Panel size (width, height) in the submarine model's units (the cockpit is about 2 units wide).")]
    public Vector2 size = new Vector2(0.3f, 0.15f);
    [Tooltip("Seconds between updates of the numbers (the radar sweep and blinking still run smoothly).")]
    public float refreshInterval = 0.2f;
    [Tooltip("Draw this panel as a floating screen. Untick it when the GLB dashboard screens show this data instead: " +
             "the panel then keeps working invisibly (its simulation, warnings and data), it just isn't drawn.")]
    public bool showFloatingPanel = true;

    protected const float Header = 44f;
    /// <summary>False when the panel runs invisibly (Show Floating Panel unticked).</summary>
    protected bool Visible => showFloatingPanel;
    GameObject frameCanvas;
    protected const float Pad = 14f;

    protected RectTransform content;   // the area under the header
    protected float W, H;              // content size, pixels
    protected CockpitTelemetry T => CockpitTelemetry.Instance;
    protected abstract Source DataSource { get; }

    Image border, glow, headerLine;
    Text titleText;
    float nextRefresh;
    AlertLevel level;
    readonly List<string> myAlerts = new List<string>();
    readonly HashSet<string> raisedThisRefresh = new HashSet<string>();

    protected virtual void Start()
    {
        BuildFrame();
        Build();
        nextRefresh = 0f;
        if (!showFloatingPanel) frameCanvas.SetActive(false);   // keeps running, isn't drawn
    }

    void Update()
    {
        Tick();
        if (Time.time < nextRefresh) return;
        nextRefresh = Time.time + Mathf.Max(0.02f, refreshInterval);
        raisedThisRefresh.Clear();
        AlertLevel before = level;
        level = AlertLevel.None;
        Refresh();
        // alerts this panel raised before but not now: clear them
        for (int i = myAlerts.Count - 1; i >= 0; i--)
            if (!raisedThisRefresh.Contains(myAlerts[i])) { CockpitAlerts.Clear(myAlerts[i]); myAlerts.RemoveAt(i); }
        if (level != before || border.color == Color.clear) ShowLevel();
    }

    protected virtual void OnDisable()
    {
        foreach (string id in myAlerts) CockpitAlerts.Clear(id);
        myAlerts.Clear();
    }

    /// <summary>Make the panel's widgets (pixels; content area is W x H).</summary>
    protected abstract void Build();
    /// <summary>Update the numbers (every Refresh Interval).</summary>
    protected abstract void Refresh();
    /// <summary>Light per-frame work (animations). Optional.</summary>
    protected virtual void Tick() { }

    /// <summary>Raise (or keep) an alert from this panel. It is cleared automatically when no longer raised.</summary>
    protected void Alert(string id, AlertLevel l, string text)
    {
        if (l == AlertLevel.None) return;
        string key = GetType().Name + "." + id;
        CockpitAlerts.Set(key, l, text);
        raisedThisRefresh.Add(key);
        if (!myAlerts.Contains(key)) myAlerts.Add(key);
        if (l > level) level = l;
    }

    void BuildFrame()
    {
        CockpitUI.WorldCanvas(transform, size, out RectTransform root);
        frameCanvas = root.gameObject;
        float pw = size.x * CockpitUI.PixelsPerUnit, ph = size.y * CockpitUI.PixelsPerUnit;

        glow = CockpitUI.Img(root, "Glow", -22, -22, pw + 44, ph + 44, CockpitUI.Glow, new Color(CockpitUI.Cyan.r, CockpitUI.Cyan.g, CockpitUI.Cyan.b, 0.10f));
        CockpitUI.Img(root, "Background", 0, 0, pw, ph, CockpitUI.Rounded, CockpitUI.Background);
        var head = CockpitUI.Img(root, "Header", 3, 3, pw - 6, Header - 3, CockpitUI.Rounded, CockpitUI.HeaderBg);
        headerLine = CockpitUI.Img(root, "Header Line", 10, Header, pw - 20, 2, CockpitUI.White, new Color(CockpitUI.Cyan.r, CockpitUI.Cyan.g, CockpitUI.Cyan.b, 0.35f));
        titleText = CockpitUI.Label(head.transform, "Title", 14, 0, pw - 180, Header - 3, title.ToUpperInvariant(), 22, CockpitUI.Cyan, TextAnchor.MiddleLeft, false, FontStyle.Bold);

        // data tag: LIVE / SIM / LIVE+SIM
        string tag; Color tc;
        switch (DataSource)
        {
            case Source.Live: tag = "LIVE"; tc = CockpitUI.Ok; break;
            case Source.Simulated: tag = "SIM"; tc = CockpitUI.SimTag; break;
            default: tag = "LIVE+SIM"; tc = CockpitUI.SimTag; break;
        }
        CockpitUI.Lamp(head.transform, "Tag Lamp", pw - 140, (Header - 3) * 0.5f - 6, 12, tc);
        CockpitUI.Label(head.transform, "Tag", pw - 122, 0, 110, Header - 3, tag, 18, tc, TextAnchor.MiddleLeft, true);

        border = CockpitUI.Img(root, "Border", 0, 0, pw, ph, CockpitUI.Outline, Color.clear);
        content = CockpitUI.Rect(root, "Content", 0, Header + 2, pw, ph - Header - 2);
        W = pw; H = ph - Header - 2;
        ShowLevel();
    }

    void ShowLevel()
    {
        Color c = level >= AlertLevel.Warning ? CockpitUI.ForLevel(level) : CockpitUI.Border;
        CockpitUI.Set(border, new Color(c.r, c.g, c.b, level >= AlertLevel.Warning ? 0.95f : c.a));
        CockpitUI.Set(glow, new Color(c.r, c.g, c.b, level >= AlertLevel.Warning ? 0.28f : 0.10f));
        CockpitUI.Set(headerLine, new Color(c.r, c.g, c.b, 0.45f));
    }

    // Outline in the Scene view (Edit mode), so you can see where the panel will be.
    void OnDrawGizmos()
    {
        if (!showFloatingPanel) return;
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(0.4f, 0.86f, 1f, 0.9f);
        Gizmos.DrawWireCube(Vector3.zero, new Vector3(size.x, size.y, 0f));
        Gizmos.color = new Color(0.4f, 0.86f, 1f, 0.12f);
        Gizmos.DrawCube(Vector3.zero, new Vector3(size.x, size.y, 0f));
    }

    // ---- small helpers for panels
    protected static string F0(float v) => v.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
    protected static string F1(float v) => v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
    protected static string F2(float v) => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Colour for a value that is bad when LOW (oxygen, battery, hull).</summary>
    protected static Color LowIsBad(float value, float warnBelow, float criticalBelow) =>
        value <= criticalBelow ? CockpitUI.Critical : value <= warnBelow ? CockpitUI.Warn : CockpitUI.Ok;
}
