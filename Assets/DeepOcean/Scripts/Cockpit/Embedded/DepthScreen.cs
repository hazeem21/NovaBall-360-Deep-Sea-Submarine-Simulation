using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// DEPTH &amp; PRESSURE screen (GLB "Depth_Pressure_Screen", the centre). LIVE, from the world's own depth gauge:
///   - the depth in big numbers, the ocean zone, the pressure (bar and psi) and the climb / dive rate;
///   - a depth LADDER on the right: how deep you are against the MAXIMUM OPERATING DEPTH (red line), with an amber
///     band where the hull is getting close to its limit (CockpitTelemetry > Max Operating Depth);
///   - the MASTER WARNING band at the bottom: the most serious cockpit warning from every system (hull, oxygen,
///     battery, megalodon, ...). It flashes red for critical warnings. This is the screen straight ahead of you.
/// </summary>
public class DepthScreen : CockpitScreen
{
    [Header("Depth ladder")]
    [Tooltip("Depths marked on the ladder (real metres).")]
    public float[] ladderMarks = { 200f, 1000f, 4000f, 6000f, 11000f };
    [Tooltip("Depth is 'close to the limit' from this fraction of the maximum operating depth (used if the dashboard's Depth panel isn't there).")]
    [Range(0.5f, 1f)] public float warningFraction = 0.85f;
    [Range(0.5f, 1.2f)] public float criticalFraction = 0.95f;

    protected override Source DataSource => Source.Live;

    Text depth, zone, pressure, psi, rate, alertText, maxLabel;
    Image ladderFill, alertBand;
    RectTransform marker, maxLine, warnBand;
    float ladderX, ladderY, ladderH, ladderScale;
    readonly List<CockpitAlerts.Entry> alerts = new List<CockpitAlerts.Entry>();
    int alertVersion = -1;
    AlertLevel alertLevel;

    void Reset() { title = "Depth / Pressure"; refreshInterval = 0.15f; }

    protected override void Build()
    {
        float lw = W - 170f;
        CockpitUI.Label(content, "Depth Label", Pad, 2, 200, 24, "DEPTH", 18, CockpitUI.Dim, TextAnchor.MiddleLeft, false, FontStyle.Bold);
        depth = CockpitUI.Label(content, "Depth", Pad, 22, lw, 84, "0", 80, CockpitUI.Text, TextAnchor.MiddleLeft, true, FontStyle.Bold);
        zone = CockpitUI.Label(content, "Zone", Pad, 106, lw, 28, "", 22, CockpitUI.Cyan, TextAnchor.MiddleLeft, false, FontStyle.Bold);
        CockpitUI.Img(content, "Divider", Pad, 140, lw, 1, CockpitUI.White, CockpitUI.Faint);
        CockpitUI.Label(content, "Pressure Label", Pad, 146, 200, 22, "PRESSURE", 18, CockpitUI.Dim, TextAnchor.MiddleLeft, false, FontStyle.Bold);
        pressure = CockpitUI.Label(content, "Pressure", Pad, 168, lw * 0.6f, 42, "", 36, CockpitUI.Text, TextAnchor.MiddleLeft, true, FontStyle.Bold);
        psi = CockpitUI.Label(content, "Psi", Pad, 210, lw * 0.6f, 24, "", 18, CockpitUI.Dim, TextAnchor.MiddleLeft, true);
        CockpitUI.Label(content, "Rate Label", Pad + lw * 0.6f, 146, lw * 0.4f, 22, "RATE", 18, CockpitUI.Dim, TextAnchor.MiddleLeft, false, FontStyle.Bold);
        rate = CockpitUI.Label(content, "Rate", Pad + lw * 0.6f, 168, lw * 0.4f, 42, "", 26, CockpitUI.Text, TextAnchor.MiddleLeft, true, FontStyle.Bold);

        // depth ladder
        ladderX = W - 150f; ladderY = 8f; ladderH = H - 62f;
        float maxDepth = MaxDepth();
        ladderScale = Mathf.Max(maxDepth * 1.08f, 1000f);
        CockpitUI.Img(content, "Ladder Well", ladderX, ladderY, 34, ladderH, CockpitUI.Rounded, CockpitUI.Inset);
        warnBand = CockpitUI.Img(content, "Ladder Warning Band", ladderX + 3, 0, 28, 0, CockpitUI.White, new Color(CockpitUI.Warn.r, CockpitUI.Warn.g, CockpitUI.Warn.b, 0.25f)).rectTransform;
        ladderFill = CockpitUI.Img(content, "Ladder Fill", ladderX + 6, ladderY + 3, 22, 0, CockpitUI.White, new Color(CockpitUI.Cyan.r, CockpitUI.Cyan.g, CockpitUI.Cyan.b, 0.55f));
        foreach (float m in ladderMarks)
        {
            if (m > ladderScale) continue;
            float y = LadderY(m);
            CockpitUI.Img(content, "Mark " + m, ladderX - 6, y - 1, 46, 2, CockpitUI.White, CockpitUI.Dim);
            CockpitUI.Label(content, "Mark Label " + m, ladderX + 44, y - 11, 100, 22, Short(m), 17, CockpitUI.Dim, TextAnchor.MiddleLeft, true);
        }
        maxLine = CockpitUI.Img(content, "Max Depth Line", ladderX - 8, 0, 50, 3, CockpitUI.White, CockpitUI.Critical).rectTransform;
        maxLabel = CockpitUI.Label(content, "Max Depth Label", ladderX + 44, 0, 104, 22, "", 17, CockpitUI.Critical, TextAnchor.MiddleLeft, true, FontStyle.Bold);
        marker = Diamond(content, "Depth Marker", 16f, CockpitUI.Text);
        PlaceLimits(maxDepth);

        // master warning band
        alertBand = CockpitUI.Img(content, "Alert Band", Pad, H - 44, W - 2 * Pad, 38, CockpitUI.Rounded, CockpitUI.Inset);
        alertText = CockpitUI.Label(content, "Alert", Pad + 12, H - 44, W - 2 * Pad - 24, 38, "", 21, CockpitUI.Ok, TextAnchor.MiddleCenter, false, FontStyle.Bold);
    }

    float MaxDepth() => T != null ? T.maxOperatingDepth : 11000f;
    float LadderY(float d) => ladderY + 3f + Mathf.Sqrt(Mathf.Clamp01(d / ladderScale)) * (ladderH - 6f);   // square-root scale: the shallow part gets room
    static string Short(float m) => m >= 1000f ? F0(m / 1000f) + "k m" : F0(m) + " m";

    void PlaceLimits(float maxDepth)
    {
        float warn = WarnFraction() * maxDepth;
        float y0 = LadderY(warn), y1 = LadderY(maxDepth);
        CockpitUI.Place(warnBand, ladderX + 3, y0, 28, Mathf.Max(0f, y1 - y0));
        CockpitUI.Place(maxLine, ladderX - 8, y1 - 1.5f, 50, 3);
        CockpitUI.Place(maxLabel.rectTransform, ladderX + 44, y1 + 2, 104, 22);
        CockpitUI.Set(maxLabel, "MAX " + Short(maxDepth));
    }

    float WarnFraction() => CockpitData.DepthPanel != null ? CockpitData.DepthPanel.warningFraction : warningFraction;
    float CritFraction() => CockpitData.DepthPanel != null ? CockpitData.DepthPanel.criticalFraction : criticalFraction;

    protected override void Refresh()
    {
        RefreshAlerts();
        if (T == null) { CockpitUI.Set(depth, "--", CockpitUI.Faint); return; }

        float d = T.Depth, max = MaxDepth();
        Color dc = d >= max * CritFraction() ? CockpitUI.Critical : d >= max * WarnFraction() ? CockpitUI.Warn : CockpitUI.Text;
        CockpitUI.Set(depth, CockpitUI.Thousands(d) + "<size=34> m</size>", dc);
        CockpitUI.Set(zone, T.Underwater ? T.ZoneName.ToUpperInvariant() + (string.IsNullOrEmpty(T.ZoneScientific) ? "" : "  ·  " + T.ZoneScientific.ToUpperInvariant()) : "SURFACE");
        CockpitUI.Set(pressure, F1(T.PressureBar) + "<size=22> bar</size>", dc == CockpitUI.Text ? CockpitUI.Text : dc);
        CockpitUI.Set(psi, "≈ " + CockpitUI.Thousands(T.PressureBar * 14.5038f) + " psi  ·  " + F0(d / Mathf.Max(1f, max) * 100f) + "% OF MAX");
        float v = T.VerticalSpeed;
        if (Mathf.Abs(v) < 0.05f) CockpitUI.Set(rate, "— HOLD", CockpitUI.Dim);
        else CockpitUI.Set(rate, (v > 0f ? "▲ " : "▼ ") + F1(Mathf.Abs(v)) + "<size=18> m/s</size>", v > 0f ? CockpitUI.Ok : CockpitUI.Cyan);

        // ladder
        if (!Mathf.Approximately(ladderScale, Mathf.Max(max * 1.08f, 1000f))) { ladderScale = Mathf.Max(max * 1.08f, 1000f); PlaceLimits(max); }
        float y = LadderY(d);
        CockpitUI.Place(ladderFill.rectTransform, ladderX + 6, ladderY + 3, 22, Mathf.Max(0f, y - ladderY - 3f));
        CockpitUI.Set(ladderFill, dc == CockpitUI.Text ? new Color(CockpitUI.Cyan.r, CockpitUI.Cyan.g, CockpitUI.Cyan.b, 0.55f) : dc);
        marker.anchoredPosition = new Vector2(ladderX - 12f + 8f, -y);
    }

    void RefreshAlerts()
    {
        if (CockpitAlerts.Version != alertVersion)
        {
            alertVersion = CockpitAlerts.Version;
            CockpitAlerts.GetSorted(alerts);
            if (alerts.Count > 0 && alerts[0].level >= AlertLevel.Info)
            {
                alertLevel = alerts[0].level;
                string more = alerts.Count > 1 ? $"   +{alerts.Count - 1}" : "";
                CockpitUI.Set(alertText, alerts[0].text + more, alertLevel >= AlertLevel.Critical ? Color.white : CockpitUI.ForLevel(alertLevel));
            }
            else
            {
                alertLevel = AlertLevel.None;
                CockpitUI.Set(alertText, "ALL SYSTEMS NOMINAL", CockpitUI.Ok);
            }
        }
        // critical: the band flashes red (5 times a second is plenty for a flash)
        Color band = CockpitUI.Inset;
        if (alertLevel >= AlertLevel.Critical) band = Mathf.Repeat(Time.time * 2f, 1f) < 0.5f ? new Color(0.55f, 0.06f, 0.06f, 1f) : new Color(0.25f, 0.03f, 0.03f, 1f);
        else if (alertLevel >= AlertLevel.Warning) band = new Color(0.30f, 0.22f, 0.03f, 1f);
        CockpitUI.Set(alertBand, band);
    }
}
