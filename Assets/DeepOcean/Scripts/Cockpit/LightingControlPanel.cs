using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// LIGHTING &amp; SYSTEM CONTROLS (lower dashboard). LIVE and FUNCTIONAL: the buttons operate the submarine's real
/// exterior lights through SubmarineController (the same as the keys), and the lamps show their real state.
///   HEADLIGHTS (key F) · FLOODLIGHTS (key K) · BRIGHTNESS − / + (keys - and =) · SONAR PING (key Tab / P)
/// Buttons can be clicked with the mouse (desktop) or a VR ray pointer if your XR rig has one; the keys and the
/// gamepad keep working as before - the panel always shows the real state, however the lights were switched.
/// </summary>
public class LightingControlPanel : CockpitPanel
{
    protected override Source DataSource => Source.Live;

    SubmarineController sub;
    SubmarineSonar sonar;
    Image headLamp, floodLamp, headBtn, floodBtn, brightFill;
    Text headState, floodState, brightText, pingState;

    void Reset() { title = "Lighting & Systems"; size = new Vector2(0.34f, 0.09f); refreshInterval = 0.1f; }

    protected override void Build()
    {
        sub = T != null ? T.submarine : FindFirstObjectByType<SubmarineController>();
        if (sub != null) sonar = sub.GetComponent<SubmarineSonar>();
        float bw = 170f, bh = H - 18f, y = 8f;
        headBtn = Toggle("HEADLIGHTS", "F", Pad, y, bw, bh, out headLamp, out headState,
                         () => { if (sub != null) sub.SetHeadlights(!sub.headlightsOn); });
        floodBtn = Toggle("FLOODLIGHTS", "K", Pad + bw + 10, y, bw, bh, out floodLamp, out floodState,
                          () => { if (sub != null) sub.SetFloodLights(!sub.floodLightsOn); });

        // brightness
        float bx = Pad + bw * 2f + 24f, bwid = 150f;
        CockpitUI.Label(content, "Brightness Label", bx, y, bwid, 20, "BRIGHTNESS  −/=", 14, CockpitUI.Dim);
        brightText = CockpitUI.Label(content, "Brightness", bx, y + 20, bwid, 30, "", 22, CockpitUI.Text, TextAnchor.MiddleLeft, true);
        CockpitUI.Bar(content, "Brightness Bar", bx, y + 54, bwid, 12, out brightFill);
        Button(bx, y + 72, 70, bh - 72, "−", () => { if (sub != null) sub.ChangeBrightness(-0.25f); });
        Button(bx + 80, y + 72, 70, bh - 72, "+", () => { if (sub != null) sub.ChangeBrightness(+0.25f); });

        // sonar ping
        float px = bx + bwid + 14f, pw = W - px - Pad;
        var pingBtn = Button(px, y, pw, bh, "", () => { if (sonar != null) sonar.Ping(); });
        CockpitUI.Label(pingBtn.transform, "Name", 0, 10, pw, 24, "SONAR PING", 18, CockpitUI.Cyan, TextAnchor.MiddleCenter, false, FontStyle.Bold);
        CockpitUI.Label(pingBtn.transform, "Key", 0, 34, pw, 20, "TAB / P", 14, CockpitUI.Dim, TextAnchor.MiddleCenter, true);
        pingState = CockpitUI.Label(pingBtn.transform, "State", 0, bh - 34, pw, 24, "", 16, CockpitUI.Ok, TextAnchor.MiddleCenter, true);
    }

    Image Toggle(string name, string key, float x, float y, float w, float h, out Image lamp, out Text state, UnityEngine.Events.UnityAction click)
    {
        Image b = Button(x, y, w, h, "", click);
        lamp = CockpitUI.Lamp(b.transform, "Lamp", 14, 14, 18, CockpitUI.Faint);
        CockpitUI.Label(b.transform, "Name", 40, 6, w - 48, 26, name, 18, CockpitUI.Text, TextAnchor.MiddleLeft, false, FontStyle.Bold);
        CockpitUI.Label(b.transform, "Key", 40, 30, w - 48, 20, "KEY " + key, 14, CockpitUI.Dim, TextAnchor.MiddleLeft, true);
        state = CockpitUI.Label(b.transform, "State", 0, h - 34, w, 28, "OFF", 22, CockpitUI.Dim, TextAnchor.MiddleCenter, true, FontStyle.Bold);
        return b;
    }

    Image Button(float x, float y, float w, float h, string label, UnityEngine.Events.UnityAction click)
    {
        Image bg = CockpitUI.Img(content, "Button " + label, x, y, w, h, CockpitUI.Rounded, CockpitUI.Inset);
        bg.raycastTarget = true;
        CockpitUI.Img(bg.transform, "Edge", 0, 0, w, h, CockpitUI.Outline, CockpitUI.Border);
        var button = bg.gameObject.AddComponent<Button>();
        var colours = button.colors;
        colours.highlightedColor = new Color(1.4f, 1.4f, 1.6f, 1f);
        colours.pressedColor = new Color(0.7f, 0.9f, 1f, 1f);
        button.colors = colours;
        button.onClick.AddListener(click);
        if (!string.IsNullOrEmpty(label))
            CockpitUI.Label(bg.transform, "Label", 0, 0, w, h, label, 28, CockpitUI.Text, TextAnchor.MiddleCenter, false, FontStyle.Bold);
        return bg;
    }

    protected override void Refresh()
    {
        bool head = sub != null && sub.headlightsOn, flood = sub != null && sub.floodLightsOn;
        CockpitUI.Set(headLamp, head ? CockpitUI.Ok : CockpitUI.Faint);
        CockpitUI.Set(headState, head ? "ON" : "OFF", head ? CockpitUI.Ok : CockpitUI.Dim);
        CockpitUI.Set(floodLamp, flood ? CockpitUI.Ok : CockpitUI.Faint);
        CockpitUI.Set(floodState, flood ? "ON" : "OFF", flood ? CockpitUI.Ok : CockpitUI.Dim);
        float b = sub != null ? sub.headlightBrightness : 0f;
        CockpitUI.Set(brightText, F0(b * 100f) + "%");
        CockpitUI.SetBar(brightFill, b / 3f, CockpitUI.Cyan);
        float since = T != null ? Time.time - T.LastPingTime : 999f;
        CockpitUI.Set(pingState, sonar == null ? "NO SONAR" : since < 1.5f ? "PINGING" : "READY",
                      sonar == null ? CockpitUI.Critical : since < 1.5f ? CockpitUI.Cyan : CockpitUI.Ok);
        if (sub == null) Alert("nosub", AlertLevel.Warning, "LIGHT CONTROL OFFLINE (NO SUBMARINE)");
    }
}
