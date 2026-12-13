using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HULL INTEGRITY (right, lower). LIVE+SIM: the hull's condition is a simulated number, damaged by REAL events:
///   - collisions: every real impact (SubmarineController) harder than "Safe Impact Speed" takes integrity away,
///     from the section that hit (bow, stern, port, starboard, keel/dome by the direction it was moving);
///   - pressure: deeper than the maximum operating depth (CockpitTelemetry), the hull is stressed every second.
/// Damage warning and critical alert levels. Gameplay hooks: Integrity (0-100), Repair().
/// </summary>
public class HullIntegrityPanel : CockpitPanel
{
    [Header("Damage model")]
    [Tooltip("Impacts slower than this (m/s) do no damage.")]
    public float safeImpactSpeed = 1.5f;
    [Tooltip("Integrity lost per m/s of impact above the safe speed (%).")]
    public float damagePerImpactSpeed = 2.5f;
    [Tooltip("Integrity lost per second for every 1% beyond the maximum operating depth.")]
    public float overDepthDamage = 0.15f;
    public float warningBelow = 60f;
    public float criticalBelow = 30f;

    /// <summary>True = the simulation is frozen (helicopter / crane). GameFlowManager sets it; false once the dive starts.</summary>
    public bool SimPaused { get; set; }
    public float Integrity { get; set; } = 100f;
    public void Repair() { Integrity = 100f; for (int i = 0; i < sections.Length; i++) sections[i] = 100f; lastImpactTime = -999f; }

    protected override Source DataSource => Source.LiveAndSimulated;

    static readonly string[] Names = { "BOW", "STERN", "PORT", "STBD", "KEEL", "DOME" };
    readonly float[] sections = { 100f, 100f, 100f, 100f, 100f, 100f };
    Image[] sectionFill = new Image[6];
    Text[] sectionText = new Text[6];
    Image ring;
    Text pctText, stateText, lastText;
    float lastImpactTime = -999f, lastImpactDamage;
    bool hooked;

    void Reset() { title = "Hull Integrity"; size = new Vector2(0.16f, 0.13f); refreshInterval = 0.2f; }

    void Hook()
    {
        if (hooked || T == null) return;
        T.Impact += OnImpact;
        hooked = true;
    }

    protected override void OnDisable()
    {
        if (hooked && T != null) T.Impact -= OnImpact;
        hooked = false;
        base.OnDisable();
    }

    void OnImpact(float speed, Vector3 localDir)
    {
        if (SimPaused) return;   // no damage while in the helicopter / on the crane
        float dmg = Mathf.Max(0f, speed - safeImpactSpeed) * damagePerImpactSpeed;
        if (dmg <= 0f) return;
        // which section hit: the way the submarine was moving
        Vector3 d = localDir.sqrMagnitude > 0.01f ? localDir.normalized : Vector3.forward;
        int s = Mathf.Abs(d.z) >= Mathf.Abs(d.x) && Mathf.Abs(d.z) >= Mathf.Abs(d.y) ? (d.z > 0 ? 0 : 1)
              : Mathf.Abs(d.x) >= Mathf.Abs(d.y) ? (d.x < 0 ? 2 : 3) : (d.y < 0 ? 4 : 5);
        sections[s] = Mathf.Max(0f, sections[s] - dmg * 2f);
        Integrity = Mathf.Max(0f, Integrity - dmg);
        lastImpactTime = Time.time; lastImpactDamage = dmg;
    }

    protected override void Build()
    {
        float g = 104f;
        ring = CockpitUI.RingGauge(content, "Hull Ring", Pad, 6, g);
        pctText = CockpitUI.Label(content, "Hull %", Pad, 6 + g * 0.5f - 22, g, 36, "100", 30, CockpitUI.Text, TextAnchor.MiddleCenter, true);
        CockpitUI.Label(content, "Unit", Pad, 6 + g * 0.5f + 10, g, 20, "HULL %", 14, CockpitUI.Dim, TextAnchor.MiddleCenter);
        float x = Pad + g + 14f, w = W - x - Pad;
        stateText = CockpitUI.Label(content, "State", x, 4, w, 30, "STRUCTURE OK", 18, CockpitUI.Ok, TextAnchor.MiddleLeft, false, FontStyle.Bold);
        lastText = CockpitUI.Label(content, "Last Impact", x, 34, w, 22, "", 15, CockpitUI.Dim, TextAnchor.MiddleLeft, true);
        // section bars
        for (int i = 0; i < 6; i++)
        {
            float sy = 124f + (i / 2) * 22f, sx = Pad + (i % 2) * (W - Pad * 2f) * 0.5f, sw = (W - Pad * 2f) * 0.5f - 12f;
            sectionText[i] = CockpitUI.Label(content, Names[i], sx, sy, 60, 20, Names[i], 14, CockpitUI.Dim, TextAnchor.MiddleLeft, true);
            CockpitUI.Bar(content, Names[i] + " Bar", sx + 62, sy + 5, sw - 62, 10, out sectionFill[i]);
        }
    }

    protected override void Refresh()
    {
        Hook();
        // pressure stress below the rated depth
        if (!SimPaused && T != null && T.maxOperatingDepth > 0f && T.Depth > T.maxOperatingDepth)
        {
            float over = (T.Depth / T.maxOperatingDepth - 1f) * 100f;
            float dmg = over * overDepthDamage * refreshInterval;
            Integrity = Mathf.Max(0f, Integrity - dmg);
            for (int i = 0; i < sections.Length; i++) sections[i] = Mathf.Max(0f, sections[i] - dmg);
            Alert("pressure", AlertLevel.Critical, "HULL OVERPRESSURE — BEYOND RATED DEPTH");
        }

        Color c = LowIsBad(Integrity, warningBelow, criticalBelow);
        CockpitUI.SetRing(ring, Integrity / 100f, c);
        CockpitUI.Set(pctText, F0(Integrity), c);
        string state = Integrity <= criticalBelow ? "CRITICAL DAMAGE" : Integrity <= warningBelow ? "HULL DAMAGED" : Integrity < 99.5f ? "MINOR DAMAGE" : "STRUCTURE OK";
        CockpitUI.Set(stateText, state, Integrity < 99.5f && Integrity > warningBelow ? CockpitUI.Warn : c);
        float since = Time.time - lastImpactTime;
        CockpitUI.Set(lastText, since < 600f ? $"IMPACT −{F1(lastImpactDamage)}%  {F0(since)} s ago" : "NO RECENT IMPACTS",
                      since < 3f ? CockpitUI.Warn : CockpitUI.Dim);
        for (int i = 0; i < 6; i++) CockpitUI.SetBar(sectionFill[i], sections[i] / 100f, LowIsBad(sections[i], warningBelow, criticalBelow));

        if (Integrity <= criticalBelow) Alert("hull", AlertLevel.Critical, $"CRITICAL HULL DAMAGE {F0(Integrity)}%");
        else if (Integrity <= warningBelow) Alert("hull", AlertLevel.Warning, $"HULL INTEGRITY {F0(Integrity)}%");
        if (since < 3f) Alert("impact", AlertLevel.Warning, "COLLISION DETECTED");
    }
}