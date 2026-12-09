using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// SYSTEMS screen (GLB "Systems_Screen", far left). Six tiles, each with a big number, a bar and a status note:
///   O₂          SIMULATED  - LifeSupportPanel's oxygen model (no oxygen system in the game yet)
///   BATTERY     SIMULATED  - PowerPanel's battery, drained by the REAL lights, speed and sonar pings
///   HULL        LIVE       - HullIntegrity (rock bumps, megalodon bites) / the dashboard's hull model
///   ENGINE      LIVE       - thrust from the real forward speed
///   WATER       LIVE       - the world's water temperature at your depth
///   CABIN       SIMULATED  - TemperaturePanel's heater model
/// Simulated values carry a purple "SIM" mark; a missing system shows "NO DATA" instead of a made-up number.
/// </summary>
public class StatusScreen : CockpitScreen
{
    [Header("Warning levels")]
    public float lowOxygen = 25f, criticalOxygen = 10f;
    public float lowBattery = 20f, criticalBattery = 8f;
    public float hullWarning = 75f, hullCritical = 40f;
    [Tooltip("Comfortable cabin temperature range (°C).")]
    public Vector2 cabinComfort = new Vector2(16f, 28f);
    [Tooltip("Water colder than this shows NEAR FREEZING (°C).")]
    public float nearFreezingWater = 2.5f;

    protected override Source DataSource => Source.LiveAndSimulated;

    class Tile { public Text value, note; public Image fill; }
    Tile o2, battery, hull, engine, water, cabin;

    void Reset() { title = "Systems"; refreshInterval = 0.25f; }

    protected override void Build()
    {
        o2 = MakeTile(0, 0, "O₂", true);
        battery = MakeTile(1, 0, "BATTERY", true);
        hull = MakeTile(2, 0, "HULL", false);
        engine = MakeTile(0, 1, "ENGINE", false);
        water = MakeTile(1, 1, "WATER", false);
        cabin = MakeTile(2, 1, "CABIN", true);
    }

    Tile MakeTile(int col, int row, string label, bool simulated)
    {
        const float gap = 8f;
        float tw = (W - 2f * Pad - 2f * gap) / 3f, th = (H - Pad - gap - 6f) / 2f;
        float x = Pad + col * (tw + gap), y = 6f + row * (th + gap);
        CockpitUI.Img(content, label + " Well", x, y, tw, th, CockpitUI.Rounded, CockpitUI.Inset);
        CockpitUI.Img(content, label + " Edge", x, y, tw, th, CockpitUI.Outline, new Color(1f, 1f, 1f, 0.06f));
        CockpitUI.Label(content, label + " Label", x + 10, y + 4, tw - 20, 26, label, 20, CockpitUI.Dim, TextAnchor.MiddleLeft, false, FontStyle.Bold);
        if (simulated) SimMark(content, x + tw - 52, y + 7);
        var t = new Tile
        {
            value = CockpitUI.Label(content, label + " Value", x + 6, y + 32, tw - 12, 58, "--", 46, CockpitUI.Text, TextAnchor.MiddleCenter, true, FontStyle.Bold),
            note = CockpitUI.Label(content, label + " Note", x + 6, y + 90, tw - 12, 24, "", 17, CockpitUI.Dim, TextAnchor.MiddleCenter, false),
        };
        CockpitUI.Bar(content, label + " Bar", x + 12, y + th - 24, tw - 24, 12, out t.fill);
        return t;
    }

    static void Show(Tile t, string value, string note, float bar01, Color c)
    {
        CockpitUI.Set(t.value, value, c);
        CockpitUI.Set(t.note, note, c == CockpitUI.Ok || c == CockpitUI.Text ? CockpitUI.Dim : c);
        CockpitUI.SetBar(t.fill, bar01, c);
    }

    static void NoData(Tile t) { CockpitUI.Set(t.value, "--", CockpitUI.Faint); CockpitUI.Set(t.note, "NO DATA", CockpitUI.Faint); CockpitUI.SetBar(t.fill, 0f, CockpitUI.Faint); }

    protected override void Refresh()
    {
        // O2 (simulated life support)
        LifeSupportPanel ls = CockpitData.LifeSupport;
        if (ls != null) Show(o2, F0(ls.Oxygen) + "<size=24>%</size>", ls.Oxygen <= criticalOxygen ? "CRITICAL" : ls.Oxygen <= lowOxygen ? "LOW" : "NOMINAL",
                             ls.Oxygen / 100f, LowIsBad(ls.Oxygen, lowOxygen, criticalOxygen));
        else NoData(o2);

        // battery (simulated, driven by the real loads)
        PowerPanel pw = CockpitData.Power;
        if (pw != null) Show(battery, F0(pw.Battery) + "<size=24>%</size>", F1(pw.DrawKW) + " kW DRAW",
                             pw.Battery / 100f, LowIsBad(pw.Battery, lowBattery, criticalBattery));
        else NoData(battery);

        // hull (live)
        float h = CockpitData.HullPercent;
        if (h >= 0f) Show(hull, F0(h) + "<size=24>%</size>", h < hullCritical ? "BREACH RISK" : h < hullWarning ? "DAMAGED" : "INTACT",
                          h / 100f, LowIsBad(h, hullWarning, hullCritical));
        else NoData(hull);

        if (T == null) { NoData(engine); NoData(water); NoData(cabin); return; }

        // engine (live thrust from the real speed)
        float thrust = Mathf.Clamp01(Mathf.Abs(T.ForwardSpeed) / Mathf.Max(0.1f, CockpitData.FullSpeed));
        string dir = thrust < 0.02f ? "IDLE" : T.ForwardSpeed >= 0f ? "AHEAD" : "ASTERN";
        Show(engine, F0(thrust * 100f) + "<size=24>%</size>", dir, thrust, thrust > 0.9f ? CockpitUI.Warn : CockpitUI.Cyan);

        // water (live)
        float wt = T.WaterTemperature;
        Show(water, F1(wt) + "<size=24>°C</size>", wt < nearFreezingWater ? "NEAR FREEZING" : T.ZoneName.ToUpperInvariant(),
             Mathf.InverseLerp(-2f, 30f, wt), wt < nearFreezingWater ? CockpitUI.Cyan : CockpitUI.Text);

        // cabin (simulated heaters)
        TemperaturePanel tp = CockpitData.Temperature;
        if (tp != null)
        {
            float ct = tp.CabinTemperature;
            bool cold = ct < cabinComfort.x, hot = ct > cabinComfort.y;
            Show(cabin, F1(ct) + "<size=24>°C</size>", cold ? "TOO COLD" : hot ? "TOO WARM" : "COMFORT",
                 Mathf.InverseLerp(5f, 35f, ct), cold || hot ? CockpitUI.Warn : CockpitUI.Ok);
        }
        else NoData(cabin);
    }
}
