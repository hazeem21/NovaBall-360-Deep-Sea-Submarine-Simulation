using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// OXYGEN &amp; LIFE SUPPORT (right, upper). SIMULATED: there is no oxygen system in the game yet, so this is a
/// small, realistic model ready to be connected later:
///   oxygen tanks hold "Endurance Hours" of breathing for the crew at rest; use goes up with crew activity (when the
///   submarine is manoeuvring hard) and the simulation runs "Simulation Speed" times faster than real time so the
///   change is visible during a dive. Low / critical oxygen raise cockpit warnings.
/// Gameplay hooks: Oxygen (0-100) can be read or set; Refill() fills the tanks.
/// </summary>
public class LifeSupportPanel : CockpitPanel
{
    [Header("Oxygen model (simulated)")]
    [Tooltip("Oxygen at the start (%).")]
    [Range(0f, 100f)] public float startOxygen = 100f;
    [Tooltip("How long full tanks last for the crew at rest (hours). Deep research submarines carry ~72 h.")]
    public float enduranceHours = 72f;
    [Tooltip("Crew on board.")]
    [Range(1, 3)] public int crew = 1;
    [Tooltip("The model runs this many times faster than real time (so you can see it change in a dive). 1 = real time.")]
    public float simulationSpeed = 60f;
    [Tooltip("Warning below this oxygen (%).")]
    public float lowOxygen = 25f;
    [Tooltip("Critical below this oxygen (%).")]
    public float criticalOxygen = 10f;

    /// <summary>True = the simulation is frozen (helicopter / crane). GameFlowManager sets it; false once the dive starts.</summary>
    public bool SimPaused { get; set; }

    /// <summary>Remaining oxygen, 0-100 %.</summary>
    public float Oxygen { get; set; }
    public void Refill() => Oxygen = 100f;

    protected override Source DataSource => Source.LiveAndSimulated;

    Image ring;
    Text pctText, useText, remainText, co2Text, statusText, crewText;
    Image statusLamp;
    float use;   // litres of O2 per minute

    void Reset() { title = "Life Support"; size = new Vector2(0.16f, 0.13f); refreshInterval = 0.25f; }

    protected override void Start() { Oxygen = startOxygen; base.Start(); }

    protected override void Build()
    {
        float g = 112f;
        ring = CockpitUI.RingGauge(content, "Oxygen Ring", Pad, 8, g);
        pctText = CockpitUI.Label(content, "Oxygen %", Pad, 8 + g * 0.5f - 26, g, 40, "100", 36, CockpitUI.Text, TextAnchor.MiddleCenter, true);
        CockpitUI.Label(content, "O2", Pad, 8 + g * 0.5f + 12, g, 22, "O₂ %", 16, CockpitUI.Dim, TextAnchor.MiddleCenter);
        float x = Pad + g + 14f, w = W - x - Pad;
        statusLamp = CockpitUI.Lamp(content, "Status Lamp", x, 12, 14, CockpitUI.Ok);
        statusText = CockpitUI.Label(content, "Status", x + 22, 2, w - 22, 32, "NOMINAL", 18, CockpitUI.Ok, TextAnchor.MiddleLeft, false, FontStyle.Bold);
        useText = CockpitUI.Label(content, "Use", x, 38, w, 24, "", 17, CockpitUI.Text, TextAnchor.MiddleLeft, true);
        remainText = CockpitUI.Label(content, "Remaining", x, 64, w, 24, "", 17, CockpitUI.Text, TextAnchor.MiddleLeft, true);
        co2Text = CockpitUI.Label(content, "CO2", x, 90, w, 24, "", 15, CockpitUI.Dim, TextAnchor.MiddleLeft, true);
        crewText = CockpitUI.Label(content, "Crew", x, 114, w, 24, "", 15, CockpitUI.Dim, TextAnchor.MiddleLeft, true);
    }

    protected override void Refresh()
    {
        // O2 use: ~0.35 L/min per person at rest, more when the pilot works the controls hard (live manoeuvring)
        float activity = T != null ? Mathf.Clamp01(T.Speed / 15f + Mathf.Abs(T.VerticalSpeed) / 6f) : 0f;
        use = 0.35f * crew * (1f + activity * 0.8f);
        // full tanks = enduranceHours at rest
        float fullLitres = 0.35f * crew * 60f * enduranceHours;
        if (!SimPaused) Oxygen = Mathf.Max(0f, Oxygen - use * (refreshInterval * simulationSpeed / 60f) / fullLitres * 100f);

        Color c = LowIsBad(Oxygen, lowOxygen, criticalOxygen);
        CockpitUI.SetRing(ring, Oxygen / 100f, c);
        CockpitUI.Set(pctText, F0(Oxygen), c);
        CockpitUI.Set(useText, "USE  " + F2(use) + " L/min");
        float hoursLeft = Oxygen / 100f * fullLitres / Mathf.Max(0.01f, use) / 60f;
        CockpitUI.Set(remainText, "LEFT " + F1(hoursLeft) + " h");
        CockpitUI.Set(co2Text, "CO₂ SCRUBBER  " + (Oxygen > 0f ? "ACTIVE" : "OFF"));
        CockpitUI.Set(crewText, "CREW " + crew + " · SIM ×" + F0(simulationSpeed));

        string status = Oxygen <= criticalOxygen ? "CRITICAL" : Oxygen <= lowOxygen ? "LOW OXYGEN" : "NOMINAL";
        CockpitUI.Set(statusText, status, c);
        CockpitUI.Set(statusLamp, c);
        if (Oxygen <= criticalOxygen) Alert("o2", AlertLevel.Critical, $"OXYGEN CRITICAL {F0(Oxygen)}% — ASCEND NOW");
        else if (Oxygen <= lowOxygen) Alert("o2", AlertLevel.Warning, $"LOW OXYGEN {F0(Oxygen)}%");
    }
}