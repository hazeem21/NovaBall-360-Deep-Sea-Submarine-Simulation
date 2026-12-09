using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Base of the six programs that run on the GLB submarine's own screens (NavigationScreen, DepthScreen,
/// SonarScreen, ScannerScreen, StatusScreen, EngineScreen). Put one on a screen object next to GlbScreenSurface.
///
/// It draws the shared look - dark navy picture, a thin title strip and a LIVE / SIM tag - then calls the screen's
/// Build() once and Refresh() every "Refresh Interval" seconds (the numbers); Tick() runs every frame for the few
/// things that animate (sweep, compass tape), on their own small canvases so the rest isn't redrawn.
///
/// Reactions shared by every screen:
///   - the picture's edge turns amber / red with the cockpit's most serious warning and pulses red when the
///     megalodon is about to strike;
///   - the picture flickers for a moment when the hull is hit (SubmarineMotionState.Impacted);
///   - it dims slightly in the deep zones, where the cabin is darker (less glare, easier on the eyes).
/// Text sizes are chosen to be readable from the pilot seat in VR (the screens are ~1 m away, 15-19 degrees wide).
/// </summary>
[RequireComponent(typeof(GlbScreenSurface))]
public abstract class CockpitScreen : MonoBehaviour
{
    public enum Source { Live, Simulated, LiveAndSimulated }

    [Header("Screen")]
    [Tooltip("Title in the strip at the top of the screen.")]
    public string title = "SCREEN";
    [Tooltip("Seconds between number updates (animations stay smooth).")]
    [Range(0.05f, 1f)] public float refreshInterval = 0.2f;

    [Header("Reactions")]
    [Tooltip("Edge of the picture shows the cockpit's most serious warning (amber / red).")]
    public bool alertEdge = true;
    [Tooltip("Brief flicker when the hull is hit.")]
    public bool flickerOnImpact = true;
    [Tooltip("Brightness of the picture at the bottom of the ocean (1 = same as near the surface).")]
    [Range(0.5f, 1f)] public float deepBrightness = 0.85f;

    protected GlbScreenSurface surface;
    protected RectTransform content;          // under the title strip
    protected float W, H;                     // content size in pixels
    protected const float Strip = 34f;        // title strip height
    protected const float Pad = 12f;
    protected CockpitTelemetry T => CockpitTelemetry.Instance;
    protected abstract Source DataSource { get; }

    Image edge, stripLine;
    Text titleText;
    float nextRefresh, flickerUntil, flickerStrength;
    SubmarineMotionState hub;
    bool started;

    protected virtual void Start()
    {
        surface = GetComponent<GlbScreenSurface>();
        if (!surface.Build()) { enabled = false; return; }
        BuildFrame();
        Build();
        hub = CockpitData.Hub;
        if (hub != null) hub.Impacted += OnImpact;
        started = true;
    }

#if UNITY_EDITOR
    /// <summary>Draws the screen once in Edit mode (see CockpitScreenScenePreview). Nothing is saved.</summary>
    public void ShowPreview()
    {
        if (Application.isPlaying) return;
        surface = GetComponent<GlbScreenSurface>();
        surface.ClearPreview();
        if (!surface.Build()) return;
        try { BuildFrame(); Build(); Tick(); Refresh(); }
        finally { surface.FinishPreview(); }
    }
#endif

    protected virtual void OnDestroy() { if (hub != null) hub.Impacted -= OnImpact; }

    void OnImpact(SubImpact i)
    {
        if (!flickerOnImpact || i.source == ImpactSource.Splash || i.strength01 < 0.2f) return;
        flickerUntil = Time.time + Mathf.Lerp(0.15f, 0.5f, i.strength01);
        flickerStrength = Mathf.Lerp(0.3f, 0.75f, i.strength01);
    }

    void Update()
    {
        if (!started) return;
        Tick();
        UpdateReactions();
        if (Time.time < nextRefresh) return;
        nextRefresh = Time.time + refreshInterval;
        Refresh();
    }

    /// <summary>Make the widgets (pixels from the content's top-left; content is W x H).</summary>
    protected abstract void Build();
    /// <summary>Update the numbers (every Refresh Interval).</summary>
    protected abstract void Refresh();
    /// <summary>Per-frame animation (optional).</summary>
    protected virtual void Tick() { }

    void BuildFrame()
    {
        RectTransform root = surface.Root;
        float pw = surface.PixelSize.x, ph = surface.PixelSize.y;
        // deep navy glass, a touch lighter towards the top like a backlit scientific display
        CockpitUI.Img(root, "Picture", 0, 0, pw, ph, CockpitUI.White, new Color(0.006f, 0.014f, 0.028f, 1f));
        CockpitUI.Img(root, "Backlight", -pw * 0.1f, -ph * 0.35f, pw * 1.2f, ph * 0.95f, CockpitUI.Glow, new Color(0.07f, 0.16f, 0.26f, 0.32f));
        var strip = CockpitUI.Img(root, "Title Strip", 0, 0, pw, Strip, CockpitUI.White, new Color(0.02f, 0.05f, 0.085f, 0.85f));
        stripLine = CockpitUI.Img(root, "Title Line", 0, Strip, pw, 1.5f, CockpitUI.White, new Color(CockpitUI.Cyan.r, CockpitUI.Cyan.g, CockpitUI.Cyan.b, 0.22f));
        CockpitUI.Img(root, "Title Accent", 0, Strip - 1f, 64, 3f, CockpitUI.White, CockpitUI.Cyan);
        CockpitUI.Img(strip.transform, "Title Marker", 12, Strip * 0.5f - 5f, 4, 10, CockpitUI.White, CockpitUI.Cyan);
        titleText = CockpitUI.Label(strip.transform, "Title", 24, 0, pw - 140, Strip, Spaced(title.ToUpperInvariant()), pw < 380f ? 13 : 17,
                                    new Color(0.62f, 0.86f, 1f, 1f), TextAnchor.MiddleLeft, false, FontStyle.Bold);
        string tag; Color tc;
        switch (DataSource)
        {
            case Source.Live: tag = "LIVE"; tc = CockpitUI.Ok; break;
            case Source.Simulated: tag = "SIM"; tc = CockpitUI.SimTag; break;
            default: tag = "LIVE + SIM"; tc = CockpitUI.SimTag; break;
        }
        bool narrow = pw < 380f;   // the small Engine screen: dot only, so the title has room
        float tw = narrow ? 22f : tag.Length * 9f + 30f;
        var pill = CockpitUI.Img(strip.transform, "Tag Pill", pw - tw - 10, 7, tw, Strip - 14, CockpitUI.Outline, new Color(tc.r, tc.g, tc.b, 0.55f));
        CockpitUI.Lamp(pill.transform, "Tag Dot", 8, (Strip - 14) * 0.5f - 3.5f, 7, tc);
        if (!narrow) CockpitUI.Label(pill.transform, "Tag", 18, 0, tw - 24, Strip - 14, tag, 13, tc, TextAnchor.MiddleCenter, false, FontStyle.Bold);
        content = CockpitUI.Rect(root, "Content", 0, Strip + 2, pw, ph - Strip - 2);
        W = pw; H = ph - Strip - 2;
        // instrument corner marks
        Color cm = new Color(CockpitUI.Cyan.r, CockpitUI.Cyan.g, CockpitUI.Cyan.b, 0.45f);
        foreach (var (x, y) in new[] { (2f, ph - 2f), (pw - 2f, ph - 2f) })
        {
            float sx = x < pw * 0.5f ? 0f : -14f;
            CockpitUI.Img(root, "Corner H", x + sx, y - 2f, 14, 2, CockpitUI.White, cm);
            CockpitUI.Img(root, "Corner V", x < pw * 0.5f ? x : x - 2f, y - 14f, 2, 14, CockpitUI.White, cm);
        }
        edge = CockpitUI.Img(root, "Edge", 0, 0, pw, ph, CockpitUI.Outline, Color.clear);
        edge.transform.SetAsLastSibling();
    }

    /// <summary>Change the title text at runtime (e.g. a page name).</summary>
    protected void SetTitle(string s, Color c) => CockpitUI.Set(titleText, Spaced(s), c);

    /// <summary>Letter-spaced capitals for titles (S O N A R), the way instrument faces are lettered.</summary>
    protected static string Spaced(string s)
    {
        var sb = new System.Text.StringBuilder(s.Length * 2);
        for (int i = 0; i < s.Length; i++)
        {
            sb.Append(s[i]);
            if (i < s.Length - 1 && s[i] != ' ' && s[i + 1] != ' ') sb.Append(' ');   // thin space
            else if (s[i] == ' ') sb.Append("  ");
        }
        return sb.ToString();
    }

    void UpdateReactions()
    {
        // brightness: a little dimmer deep down; flicker after a hit
        float a = 1f;
        if (hub != null) a = Mathf.Lerp(1f, deepBrightness, Mathf.Clamp01(hub.ZoneIndex / 4f));
        if (Time.time < flickerUntil) a *= 1f - flickerStrength * (Random.value > 0.5f ? 1f : 0.35f);
        if (surface.Group != null && Mathf.Abs(surface.Group.alpha - a) > 0.005f) surface.Group.alpha = a;

        if (!alertEdge) return;
        AlertLevel top = CockpitAlerts.Highest;
        bool strike = hub != null && (hub.Stage == EncounterStage.Imminent || hub.Stage == EncounterStage.Attacked);
        Color c, line;
        if (strike || top >= AlertLevel.Critical)
        {
            float p = 0.55f + 0.45f * Mathf.Sin(Time.time * (strike ? 9f : 5f));
            // steps of 1/16 so the edge isn't redrawn every frame for changes nobody can see
            c = new Color(CockpitUI.Critical.r, CockpitUI.Critical.g, CockpitUI.Critical.b, Mathf.Round(Mathf.Lerp(0.35f, 1f, p) * 16f) / 16f);
            line = new Color(c.r, c.g, c.b, 0.6f);
        }
        else if (top >= AlertLevel.Warning) { c = new Color(CockpitUI.Warn.r, CockpitUI.Warn.g, CockpitUI.Warn.b, 0.45f); line = new Color(CockpitUI.Warn.r, CockpitUI.Warn.g, CockpitUI.Warn.b, 0.4f); }
        else { c = Color.clear; line = new Color(CockpitUI.Cyan.r, CockpitUI.Cyan.g, CockpitUI.Cyan.b, 0.22f); }
        CockpitUI.Set(edge, c);
        CockpitUI.Set(stripLine, line);
    }

    // ---- helpers for screens
    protected static string F0(float v) => v.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
    protected static string F1(float v) => v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
    protected static Color LowIsBad(float v, float warn, float crit) => v <= crit ? CockpitUI.Critical : v <= warn ? CockpitUI.Warn : CockpitUI.Ok;

    /// <summary>A small "SIM" marker for a simulated value (placeholder system).</summary>
    protected static Text SimMark(Transform parent, float x, float y) =>
        CockpitUI.Label(parent, "Sim Mark", x, y, 44, 20, "SIM", 15, CockpitUI.SimTag, TextAnchor.MiddleRight, true);

    /// <summary>A thin triangle-ish marker (a rotated square).</summary>
    protected static RectTransform Diamond(Transform parent, string name, float size, Color c)
    {
        Image d = CockpitUI.Img(parent, name, 0, 0, size, size, CockpitUI.White, c);
        d.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        d.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        return d.rectTransform;
    }
}

/// <summary>
/// Where the screens get their data: the real systems, and the dashboard's simulated systems (oxygen, battery,
/// cabin temperature, route) which keep running even when their floating panels are hidden. Found once and cached
/// (looked for again every 2 s while missing, so the order things start in doesn't matter).
/// </summary>
public static class CockpitData
{
    class Slot<TObj> where TObj : Object
    {
        TObj value; float nextTry;
        public TObj Get()
        {
            if (value == null && Time.unscaledTime >= nextTry)
            {
                nextTry = Time.unscaledTime + 2f;
                value = Object.FindFirstObjectByType<TObj>();
            }
            return value;
        }
    }

    static readonly Slot<SubmarineMotionState> hub = new Slot<SubmarineMotionState>();
    static readonly Slot<SubmarineController> sub = new Slot<SubmarineController>();
    static readonly Slot<SubmarineSonar> sonar = new Slot<SubmarineSonar>();
    static readonly Slot<SonarDisplay> sonarScreen = new Slot<SonarDisplay>();
    static readonly Slot<HullIntegrity> hull = new Slot<HullIntegrity>();
    static readonly Slot<HullIntegrityPanel> hullPanel = new Slot<HullIntegrityPanel>();
    static readonly Slot<LifeSupportPanel> lifeSupport = new Slot<LifeSupportPanel>();
    static readonly Slot<PowerPanel> power = new Slot<PowerPanel>();
    static readonly Slot<TemperaturePanel> temperature = new Slot<TemperaturePanel>();
    static readonly Slot<NavigationPanel> navigation = new Slot<NavigationPanel>();
    static readonly Slot<DepthPressurePanel> depthPanel = new Slot<DepthPressurePanel>();

    public static SubmarineMotionState Hub => SubmarineMotionState.Instance != null ? SubmarineMotionState.Instance : hub.Get();
    public static SubmarineController Sub => CockpitTelemetry.Instance != null && CockpitTelemetry.Instance.submarine != null ? CockpitTelemetry.Instance.submarine : sub.Get();
    public static SubmarineSonar Sonar => sonar.Get();
    public static SonarDisplay SonarScreen => sonarScreen.Get();
    public static MegalodonEncounter Encounter => MegalodonEncounter.Instance;
    public static CockpitContacts Contacts => CockpitContacts.Instance;
    public static LifeSupportPanel LifeSupport => lifeSupport.Get();
    public static PowerPanel Power => power.Get();
    public static TemperaturePanel Temperature => temperature.Get();
    public static NavigationPanel Navigation => navigation.Get();
    public static DepthPressurePanel DepthPanel => depthPanel.Get();

    /// <summary>Hull integrity 0-100, or -1 when there is no hull system.</summary>
    public static float HullPercent
    {
        get
        {
            HullIntegrity h = hull.Get();
            if (h != null && h.isActiveAndEnabled) return h.integrity;
            HullIntegrityPanel p = hullPanel.Get();
            return p != null ? p.Integrity : -1f;
        }
    }

    /// <summary>Speed (m/s) treated as 100 % thrust.</summary>
    public static float FullSpeed => Power != null ? Power.fullSpeed : 20f;
}
