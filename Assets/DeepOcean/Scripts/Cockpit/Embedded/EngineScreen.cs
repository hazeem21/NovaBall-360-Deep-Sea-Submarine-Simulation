using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// ENGINE screen (GLB "Engine_Screen", the small screen on the right console). Two pages - the console's ENGINE
/// button (CockpitPhysicalButton, action "Engine Page") flips between them:
///   1 PROPULSION - thrust ring (LIVE, from the real forward speed), speed and direction, motor rpm (estimated from
///                  the thrust), power draw and battery (SIMULATED - PowerPanel, driven by the real loads).
///   2 LIGHTS &amp; SONAR - the real state of the headlights, floodlights, brightness and sonar (LIVE).
/// </summary>
public class EngineScreen : CockpitScreen
{
    [Tooltip("Motor speed at full thrust (rpm) - for the estimated rpm read-out.")]
    public float rpmAtFullThrust = 1800f;
    [Range(0, 1)] public int startPage = 0;

    protected override Source DataSource => Source.LiveAndSimulated;

    RectTransform[] pages;
    int page;
    Image thrustRing, battFill, brightFill, headLamp, floodLamp, sonarLamp;
    Text thrustText, speedText, rpmText, drawText, battText, headText, floodText, brightText, sonarText, autoText;

    void Reset() { title = "Engine"; refreshInterval = 0.2f; }

    /// <summary>Show the next page (the Engine button calls this).</summary>
    public void NextPage() { if (pages == null) return; ShowPage((page + 1) % pages.Length); Refresh(); }

    protected override void Build()
    {
        pages = new[] { CockpitUI.Rect(content, "Page Propulsion", 0, 0, W, H), CockpitUI.Rect(content, "Page Lights", 0, 0, W, H) };

        // page 1: propulsion
        RectTransform p = pages[0];
        float g = Mathf.Min(W - 2 * Pad, 150f), gx = (W - g) * 0.5f;
        thrustRing = CockpitUI.RingGauge(p, "Thrust", gx, 6, g);
        thrustText = CockpitUI.Label(p, "Thrust %", gx, 6 + g * 0.5f - 30, g, 44, "0%", 38, CockpitUI.Text, TextAnchor.MiddleCenter, true, FontStyle.Bold);
        CockpitUI.Label(p, "Thrust Label", gx, 6 + g * 0.5f + 12, g, 22, "THRUST", 16, CockpitUI.Dim, TextAnchor.MiddleCenter, false, FontStyle.Bold);
        float y = g + 14f, w = W - 2 * Pad;
        speedText = CockpitUI.Label(p, "Speed", Pad, y, w, 30, "", 24, CockpitUI.Text, TextAnchor.MiddleCenter, true, FontStyle.Bold);
        rpmText = CockpitUI.Label(p, "Rpm", Pad, y + 32, w, 24, "", 18, CockpitUI.Dim, TextAnchor.MiddleCenter, true);
        drawText = CockpitUI.Label(p, "Draw", Pad, y + 58, w, 24, "", 18, CockpitUI.Dim, TextAnchor.MiddleCenter, true);
        CockpitUI.Label(p, "Batt Label", Pad, H - 46, w, 20, "BATTERY", 15, CockpitUI.Dim, TextAnchor.MiddleLeft, false, FontStyle.Bold);
        SimMark(p, W - Pad - 44, H - 46);
        battText = CockpitUI.Label(p, "Batt", Pad, H - 46, w - 50, 20, "", 16, CockpitUI.Text, TextAnchor.MiddleRight, true);
        CockpitUI.Bar(p, "Batt Bar", Pad, H - 22, w, 12, out battFill);

        // page 2: lights & sonar
        p = pages[1];
        y = 8f;
        headText = Row(p, "HEADLIGHTS", ref y, out headLamp);
        floodText = Row(p, "FLOODLIGHTS", ref y, out floodLamp);
        CockpitUI.Label(p, "Bright Label", Pad, y, w, 22, "BRIGHTNESS", 17, CockpitUI.Dim, TextAnchor.MiddleLeft, false, FontStyle.Bold);
        brightText = CockpitUI.Label(p, "Bright", Pad, y, w, 22, "", 18, CockpitUI.Text, TextAnchor.MiddleRight, true);
        CockpitUI.Bar(p, "Bright Bar", Pad, y + 26, w, 12, out brightFill);
        y += 52f;
        sonarText = Row(p, "SONAR", ref y, out sonarLamp);
        autoText = CockpitUI.Label(p, "Auto", Pad, y - 6, w, 22, "", 16, CockpitUI.Dim, TextAnchor.MiddleLeft, true);
        CockpitUI.Label(p, "Keys", Pad, H - 26, w, 22, "KEYS  F lights · K flood · TAB ping", 14, CockpitUI.Faint, TextAnchor.MiddleCenter, false);

        ShowPage(Mathf.Clamp(startPage, 0, pages.Length - 1));
    }

    Text Row(RectTransform p, string label, ref float y, out Image lamp)
    {
        float w = W - 2 * Pad;
        CockpitUI.Img(p, label + " Well", Pad, y, w, 40, CockpitUI.Rounded, CockpitUI.Inset);
        lamp = CockpitUI.Lamp(p, label + " Lamp", Pad + 10, y + 12, 16, CockpitUI.Faint);
        CockpitUI.Label(p, label + " Label", Pad + 34, y, w - 100, 40, label, 18, CockpitUI.Text, TextAnchor.MiddleLeft, false, FontStyle.Bold);
        Text state = CockpitUI.Label(p, label + " State", Pad, y, w - 10, 40, "", 18, CockpitUI.Dim, TextAnchor.MiddleRight, true, FontStyle.Bold);
        y += 48f;
        return state;
    }

    void ShowPage(int i)
    {
        page = i;
        for (int k = 0; k < pages.Length; k++) pages[k].gameObject.SetActive(k == i);
        SetTitle(i == 0 ? "ENGINE  1/2" : "LIGHTS  2/2", new Color(0.62f, 0.86f, 1f, 1f));
    }

    protected override void Refresh()
    {
        if (page == 0) RefreshPropulsion(); else RefreshLights();
    }

    void RefreshPropulsion()
    {
        if (T == null) { CockpitUI.Set(thrustText, "--", CockpitUI.Faint); return; }
        float fwd = T.ForwardSpeed;
        float thrust = Mathf.Clamp01(Mathf.Abs(fwd) / Mathf.Max(0.1f, CockpitData.FullSpeed));
        Color c = thrust > 0.9f ? CockpitUI.Warn : CockpitUI.Cyan;
        CockpitUI.SetRing(thrustRing, thrust, c);
        CockpitUI.Set(thrustText, F0(thrust * 100f) + "<size=20>%</size>", c == CockpitUI.Cyan ? CockpitUI.Text : c);
        CockpitUI.Set(speedText, F1(CockpitTelemetry.Knots(Mathf.Abs(fwd))) + " kn  " + (thrust < 0.02f ? "IDLE" : fwd >= 0f ? "AHEAD" : "ASTERN"));
        CockpitUI.Set(rpmText, "MOTOR ≈" + CockpitUI.Thousands(thrust * rpmAtFullThrust) + " rpm");
        PowerPanel pw = CockpitData.Power;
        if (pw != null)
        {
            CockpitUI.Set(drawText, "DRAW " + F1(pw.DrawKW) + " kW");
            Color bc = LowIsBad(pw.Battery, pw.lowBattery, pw.criticalBattery);
            CockpitUI.Set(battText, F0(pw.Battery) + " %", bc);
            CockpitUI.SetBar(battFill, pw.Battery / 100f, bc);
        }
        else { CockpitUI.Set(drawText, "DRAW -- (no power model)"); CockpitUI.Set(battText, "NO DATA", CockpitUI.Faint); CockpitUI.SetBar(battFill, 0f, CockpitUI.Faint); }
    }

    void RefreshLights()
    {
        SubmarineController sub = CockpitData.Sub;
        bool head = sub != null && sub.headlightsOn, flood = sub != null && sub.floodLightsOn;
        CockpitUI.Set(headLamp, head ? CockpitUI.Ok : CockpitUI.Faint);
        CockpitUI.Set(headText, sub == null ? "NO DATA" : head ? "ON" : "OFF", head ? CockpitUI.Ok : CockpitUI.Dim);
        CockpitUI.Set(floodLamp, flood ? CockpitUI.Ok : CockpitUI.Faint);
        CockpitUI.Set(floodText, sub == null ? "NO DATA" : flood ? "ON" : "OFF", flood ? CockpitUI.Ok : CockpitUI.Dim);
        float b = sub != null ? sub.headlightBrightness : 0f;
        CockpitUI.Set(brightText, F0(b * 100f) + " %");
        CockpitUI.SetBar(brightFill, b / 3f, CockpitUI.Cyan);

        SubmarineSonar sonar = CockpitData.Sonar;
        float since = T != null ? Time.time - T.LastPingTime : 999f;
        bool pinging = since < 1.5f;
        CockpitUI.Set(sonarLamp, sonar == null ? CockpitUI.Critical : pinging ? CockpitUI.Cyan : CockpitUI.Ok);
        CockpitUI.Set(sonarText, sonar == null ? "OFFLINE" : pinging ? "PINGING" : "READY", sonar == null ? CockpitUI.Critical : pinging ? CockpitUI.Cyan : CockpitUI.Ok);
        string auto = sonar == null ? "" : sonar.autoPingAlways ? $"AUTO-PING every {F1(sonar.pingInterval)} s" :
                      sonar.autoPingWhenLightsOff ? (head ? "AUTO-PING when lights off" : $"AUTO-PING every {F1(sonar.pingInterval)} s") : "MANUAL PING";
        CockpitUI.Set(autoText, auto);
    }
}
