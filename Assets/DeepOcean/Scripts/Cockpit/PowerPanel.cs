using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// BATTERY &amp; POWER (right, upper). LIVE+SIM: the battery itself is simulated (there is no power system in the
/// game yet), but the power it uses comes from the REAL systems:
///   hotel load (always) + life support + headlights (if really on) + floodlights (if really on, x brightness) +
///   propulsion (from the real speed) + a short sonar burst on every real ping.
/// So switching the lights off or slowing down really saves battery. Low / critical battery raise warnings.
/// Gameplay hooks: Battery (0-100) can be read or set; Recharge() fills it.
/// </summary>
public class PowerPanel : CockpitPanel
{
    [Header("Battery model (simulated)")]
    [Range(0f, 100f)] public float startBattery = 100f;
    [Tooltip("Battery capacity (kWh). A deep research submarine: ~100 kWh.")]
    public float capacityKWh = 100f;
    [Tooltip("The model runs this many times faster than real time. 1 = real time.")]
    public float simulationSpeed = 60f;

    [Header("Loads (kW)")]
    public float hotelLoad = 0.8f;
    public float lifeSupportLoad = 0.4f;
    public float headlightsLoad = 0.6f;
    public float floodlightsLoad = 0.9f;
    [Tooltip("Propulsion power at full speed (kW).")]
    public float propulsionAtFullSpeed = 9f;
    [Tooltip("The speed (m/s) counted as full speed.")]
    public float fullSpeed = 20f;
    public float sonarPingLoad = 2.5f;

    [Header("Warnings")]
    public float lowBattery = 20f;
    public float criticalBattery = 8f;

    /// <summary>True = the simulation is frozen (helicopter / crane). GameFlowManager sets it; false once the dive starts.</summary>
    public bool SimPaused { get; set; }
    public float Battery { get; set; }
    public float DrawKW { get; private set; }
    public void Recharge() => Battery = 100f;

    protected override Source DataSource => Source.LiveAndSimulated;

    Image ring, drawFill;
    Text pctText, drawText, leftText;
    Text[] sysText = new Text[4];
    Image[] sysLamp = new Image[4];
    static readonly string[] SysNames = { "PROPULSION", "LIGHTS", "SONAR", "LIFE SUPPORT" };

    void Reset() { title = "Battery & Power"; size = new Vector2(0.16f, 0.13f); refreshInterval = 0.25f; }

    protected override void Start() { Battery = startBattery; base.Start(); }

    protected override void Build()
    {
        float g = 120f;
        ring = CockpitUI.RingGauge(content, "Battery Ring", Pad, 6, g);
        pctText = CockpitUI.Label(content, "Battery %", Pad, 6 + g * 0.5f - 24, g, 40, "100", 34, CockpitUI.Text, TextAnchor.MiddleCenter, true);
        CockpitUI.Label(content, "Unit", Pad, 6 + g * 0.5f + 12, g, 22, "BATT %", 15, CockpitUI.Dim, TextAnchor.MiddleCenter);
        float x = Pad + g + 14f, w = W - x - Pad;
        CockpitUI.Label(content, "Draw Label", x, 4, w, 20, "POWER DRAW", 15, CockpitUI.Dim);
        drawText = CockpitUI.Label(content, "Draw", x, 22, w, 30, "", 24, CockpitUI.Text, TextAnchor.MiddleLeft, true);
        CockpitUI.Bar(content, "Draw Bar", x, 54, w, 12, out drawFill);
        leftText = CockpitUI.Label(content, "Left", x, 70, w, 22, "", 15, CockpitUI.Dim, TextAnchor.MiddleLeft, true);
        for (int i = 0; i < 4; i++)
        {
            float sy = 134f + (i / 2) * 26f, sx = Pad + (i % 2) * (W - Pad * 2f) * 0.5f;
            sysLamp[i] = CockpitUI.Lamp(content, SysNames[i] + " Lamp", sx, sy + 6, 12, CockpitUI.Ok);
            sysText[i] = CockpitUI.Label(content, SysNames[i], sx + 18, sy, (W - Pad * 2f) * 0.5f - 20, 24, SysNames[i], 15, CockpitUI.Dim);
        }
    }

    protected override void Refresh()
    {
        bool head = T != null && T.HeadlightsOn, flood = T != null && T.FloodLightsOn;
        float speed = T != null ? T.Speed : 0f;
        bool pinging = T != null && Time.time - T.LastPingTime < 1f;
        bool alive = Battery > 0f;

        float prop = propulsionAtFullSpeed * Mathf.Pow(Mathf.Clamp01(speed / Mathf.Max(0.1f, fullSpeed)), 2.2f);
        float bright = T != null ? Mathf.Max(0.3f, T.Brightness) : 1f;
        DrawKW = alive ? hotelLoad + lifeSupportLoad + (head ? headlightsLoad * bright : 0f) + (flood ? floodlightsLoad * bright : 0f)
                         + prop + (pinging ? sonarPingLoad : 0f) : 0f;
        if (!SimPaused) Battery = Mathf.Max(0f, Battery - DrawKW * (refreshInterval * simulationSpeed / 3600f) / Mathf.Max(0.1f, capacityKWh) * 100f);

        Color c = LowIsBad(Battery, lowBattery, criticalBattery);
        CockpitUI.SetRing(ring, Battery / 100f, c);
        CockpitUI.Set(pctText, F0(Battery), c);
        CockpitUI.Set(drawText, F1(DrawKW) + "<size=16> kW</size>");
        float maxDraw = hotelLoad + lifeSupportLoad + headlightsLoad + floodlightsLoad + propulsionAtFullSpeed + sonarPingLoad;
        CockpitUI.SetBar(drawFill, DrawKW / maxDraw, DrawKW > maxDraw * 0.7f ? CockpitUI.Warn : CockpitUI.Cyan);
        float hours = Battery / 100f * capacityKWh / Mathf.Max(0.1f, DrawKW);
        CockpitUI.Set(leftText, "≈" + F1(hours) + " h LEFT");

        bool[] on = { alive && speed > 0.3f, alive && (head || flood), alive, alive };
        string[] st = { speed > 0.3f ? "ON" : "IDLE", head || flood ? "ON" : "OFF", pinging ? "PING" : "READY", "ON" };
        for (int i = 0; i < 4; i++)
        {
            Color lc = !alive ? CockpitUI.Critical : on[i] ? CockpitUI.Ok : CockpitUI.Faint;
            CockpitUI.Set(sysLamp[i], lc);
            CockpitUI.Set(sysText[i], SysNames[i] + " " + st[i]);
        }

        if (Battery <= criticalBattery) Alert("battery", AlertLevel.Critical, $"BATTERY CRITICAL {F0(Battery)}% — SHED LOAD / ASCEND");
        else if (Battery <= lowBattery) Alert("battery", AlertLevel.Warning, $"LOW BATTERY {F0(Battery)}%");
    }
}