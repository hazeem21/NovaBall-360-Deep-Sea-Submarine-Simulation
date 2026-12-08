using AbyssalGarden;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// DEPTH &amp; PRESSURE (centre, lower). LIVE: the world's own depth gauge (AbyssalGarden.DepthZones).
///   - depth (m), vertical speed, depth zone, external pressure (bar and MPa);
///   - maximum operating depth and how much of it is used, with warning / critical levels;
///   - a vertical depth scale from the surface to the maximum depth, with the five ocean zones and a marker.
/// </summary>
public class DepthPressurePanel : CockpitPanel
{
    [Header("Depth limits")]
    [Tooltip("Warning when deeper than this share of the maximum operating depth (CockpitTelemetry).")]
    [Range(0.5f, 1f)] public float warningFraction = 0.85f;
    [Tooltip("Critical when deeper than this share.")]
    [Range(0.5f, 1.2f)] public float criticalFraction = 0.95f;

    protected override Source DataSource => Source.Live;

    Text depthText, zoneText, vsText, pressText, mpaText, maxText, usedText;
    Image usedFill, marker;
    RectTransform scale;
    float scaleTop, scaleHeight;
    static readonly Color[] ZoneColours =
    {
        new Color(0.30f, 0.75f, 0.95f, 0.55f), new Color(0.20f, 0.45f, 0.80f, 0.55f), new Color(0.15f, 0.22f, 0.55f, 0.6f),
        new Color(0.12f, 0.12f, 0.35f, 0.65f), new Color(0.10f, 0.06f, 0.22f, 0.75f),
    };

    void Reset() { title = "Depth & Pressure"; size = new Vector2(0.34f, 0.17f); refreshInterval = 0.1f; }

    protected override void Build()
    {
        float scaleW = 150f, left = Pad, right = W - scaleW - Pad * 2f;
        // big depth readout
        CockpitUI.Label(content, "Depth Label", left, 6, 200, 24, "DEPTH", 18, CockpitUI.Dim);
        depthText = CockpitUI.Label(content, "Depth", left, 26, right, 74, "0", 64, CockpitUI.Text, TextAnchor.MiddleLeft, true);
        zoneText = CockpitUI.Label(content, "Zone", left, 100, right, 26, "", 20, CockpitUI.Cyan);
        vsText = CockpitUI.Label(content, "Vertical Speed", left + right - 210, 8, 210, 24, "", 18, CockpitUI.Dim, TextAnchor.MiddleRight, true);

        // pressure
        float py = 136f;
        CockpitUI.Img(content, "Pressure Well", left, py, right, 62, CockpitUI.Rounded, CockpitUI.Inset);
        CockpitUI.Label(content, "Pressure Label", left + 12, py + 4, 220, 22, "EXTERNAL PRESSURE", 16, CockpitUI.Dim);
        pressText = CockpitUI.Label(content, "Pressure", left + 12, py + 24, 260, 36, "", 30, CockpitUI.Text, TextAnchor.MiddleLeft, true);
        mpaText = CockpitUI.Label(content, "MPa", left + right - 170, py + 24, 158, 36, "", 22, CockpitUI.Dim, TextAnchor.MiddleRight, true);

        // operating depth used
        float oy = py + 74f;
        maxText = CockpitUI.Label(content, "Max", left, oy, right, 22, "", 16, CockpitUI.Dim);
        usedText = CockpitUI.Label(content, "Used", left, oy, right, 22, "", 16, CockpitUI.Text, TextAnchor.MiddleRight, true);
        CockpitUI.Bar(content, "Used Bar", left, oy + 26, right, 16, out usedFill);

        // vertical depth scale: surface at the top, max operating depth at the bottom
        float sx = W - scaleW - Pad;
        scaleTop = 8f; scaleHeight = H - 16f;
        scale = CockpitUI.Img(content, "Depth Scale", sx, scaleTop, 46, scaleHeight, CockpitUI.Rounded, CockpitUI.Inset).rectTransform;
        float max = T != null ? T.maxOperatingDepth : 11000f;
        for (int i = 0; i < DepthZones.All.Length; i++)
        {
            float a = DepthZones.All[i].realTop / max, b = Mathf.Min(1f, DepthZones.All[i].realBottom / max);
            if (a >= 1f) break;
            CockpitUI.Img(scale, DepthZones.All[i].scientific, 3, 3 + a * (scaleHeight - 6), 40, (b - a) * (scaleHeight - 6), CockpitUI.White, ZoneColours[i]);
        }
        // ticks every 2000 m
        for (float d = 0f; d <= max + 1f; d += 2000f)
        {
            float y = scaleTop + 3 + d / max * (scaleHeight - 6);
            CockpitUI.Img(content, "Tick " + d, sx + 46, y - 1, 10, 2, CockpitUI.White, CockpitUI.Faint);
            CockpitUI.Label(content, "Tick Label " + d, sx + 60, y - 11, 90, 22, CockpitUI.Thousands(d), 15, CockpitUI.Dim, TextAnchor.MiddleLeft, true);
        }
        marker = CockpitUI.Img(content, "Marker", sx - 8, scaleTop, 62, 4, CockpitUI.White, CockpitUI.Ok);
    }

    protected override void Refresh()
    {
        if (T == null) return;
        float max = Mathf.Max(1f, T.maxOperatingDepth);
        float used = T.Depth / max;
        AlertLevel l = used >= criticalFraction ? AlertLevel.Critical : used >= warningFraction ? AlertLevel.Warning : AlertLevel.None;
        Color c = CockpitUI.ForLevel(l);

        CockpitUI.Set(depthText, CockpitUI.Thousands(T.Depth) + "<size=30> m</size>", l == AlertLevel.None ? CockpitUI.Text : c);
        CockpitUI.Set(zoneText, T.Underwater ? (T.ZoneName + "  ·  " + T.ZoneScientific).ToUpperInvariant() : "AT THE SURFACE");
        float vs = T.VerticalSpeed;
        string arrow = vs > 0.05f ? "▲ ASCENT " : vs < -0.05f ? "▼ DESCENT " : "■ HOLD ";
        CockpitUI.Set(vsText, arrow + F1(Mathf.Abs(vs)) + " m/s");
        CockpitUI.Set(pressText, F1(T.PressureBar) + "<size=20> bar</size>");
        CockpitUI.Set(mpaText, F2(T.PressureBar * 0.1f) + " MPa");
        CockpitUI.Set(maxText, "MAX OPERATING DEPTH  " + CockpitUI.Thousands(max) + " m");
        CockpitUI.Set(usedText, F0(used * 100f) + "%", l == AlertLevel.None ? CockpitUI.Text : c);
        CockpitUI.SetBar(usedFill, used, l == AlertLevel.None ? CockpitUI.Cyan : c);

        float y = scaleTop + 3 + Mathf.Clamp01(used) * (scaleHeight - 6);
        Vector2 pos = new Vector2(marker.rectTransform.anchoredPosition.x, -(y - 2f));
        if (marker.rectTransform.anchoredPosition != pos) marker.rectTransform.anchoredPosition = pos;
        CockpitUI.Set(marker, l == AlertLevel.None ? CockpitUI.Ok : c);

        if (l == AlertLevel.Critical) Alert("depth", l, $"DEPTH CRITICAL: {CockpitUI.Thousands(T.Depth)} m — {F0(used * 100f)}% OF RATED DEPTH");
        else if (l == AlertLevel.Warning) Alert("depth", l, $"APPROACHING RATED DEPTH ({F0(used * 100f)}%)");
    }
}
