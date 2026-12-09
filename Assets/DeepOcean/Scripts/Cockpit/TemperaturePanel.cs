using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// TEMPERATURE (right, lower).
///   EXTERNAL water: LIVE - the world's own temperature for the depth you are at (AbyssalGarden.DepthZones:
///   ~22 °C at the surface, ~4 °C below 1000 m, ~1.5 °C in the abyss).
///   CABIN: SIMULATED - heaters hold the set point while there is power (PowerPanel), the cold sea slowly leaks in,
///   the crew and electronics add a little heat.
/// Warnings: cabin too cold / too warm, and near-freezing water.
/// </summary>
public class TemperaturePanel : CockpitPanel
{
    [Header("Cabin model (simulated)")]
    public float cabinSetPoint = 21f;
    [Tooltip("How fast the sea's temperature leaks into the cabin (0 = perfect insulation).")]
    [Range(0f, 0.2f)] public float hullLeak = 0.04f;
    [Tooltip("How fast the heaters correct the cabin temperature.")]
    [Range(0f, 1f)] public float heaterStrength = 0.15f;
    [Tooltip("The battery that powers the heaters (empty = found by itself; none = always powered).")]
    public PowerPanel power;
    public float simulationSpeed = 60f;

    [Header("Warnings")]
    public Vector2 cabinComfort = new Vector2(16f, 28f);
    [Tooltip("Info when the water is colder than this (°C).")]
    public float nearFreezingWater = 2.5f;

    public float CabinTemperature { get; private set; }

    protected override Source DataSource => Source.LiveAndSimulated;

    Text extText, cabText, extSub, cabSub, gradText;
    Image extFill, cabFill;

    void Reset() { title = "Temperature"; size = new Vector2(0.16f, 0.13f); refreshInterval = 0.5f; }

    protected override void Start()
    {
        CabinTemperature = cabinSetPoint;
        if (power == null) power = FindFirstObjectByType<PowerPanel>();
        base.Start();
    }

    protected override void Build()
    {
        float half = (W - Pad * 3f) * 0.5f;
        Column(Pad, half, "EXTERNAL", "WATER · LIVE", out extText, out extSub, out extFill);
        Column(Pad * 2f + half, half, "CABIN", "INTERNAL · SIM", out cabText, out cabSub, out cabFill);
        gradText = CockpitUI.Label(content, "Gradient", Pad, H - 28, W - Pad * 2f, 22, "", 15, CockpitUI.Dim, TextAnchor.MiddleCenter, true);
    }

    void Column(float x, float w, string head, string sub, out Text value, out Text subText, out Image fill)
    {
        CockpitUI.Img(content, head + " Well", x, 4, w, 150, CockpitUI.Rounded, CockpitUI.Inset);
        CockpitUI.Label(content, head + " Label", x + 10, 8, w - 20, 22, head, 16, CockpitUI.Dim);
        value = CockpitUI.Label(content, head + " Value", x + 10, 32, w - 20, 50, "", 40, CockpitUI.Text, TextAnchor.MiddleLeft, true);
        subText = CockpitUI.Label(content, head + " Sub", x + 10, 84, w - 20, 20, sub, 14, CockpitUI.Dim);
        CockpitUI.Bar(content, head + " Bar", x + 10, 116, w - 20, 14, out fill);
    }

    protected override void Refresh()
    {
        float water = T != null ? (T.Underwater ? T.WaterTemperature : 24f) : 15f;
        bool heated = power == null || power.Battery > 0f;
        float dt = refreshInterval * simulationSpeed / 60f;   // minutes of simulated time
        CabinTemperature += ((water - CabinTemperature) * hullLeak + (heated ? (cabinSetPoint - CabinTemperature) * heaterStrength : 0f)) * dt;

        CockpitUI.Set(extText, F1(water) + "<size=22> °C</size>", water <= nearFreezingWater ? CockpitUI.Cyan : CockpitUI.Text);
        CockpitUI.SetBar(extFill, Mathf.InverseLerp(-2f, 30f, water), CockpitUI.Cyan);
        bool cold = CabinTemperature < cabinComfort.x, hot = CabinTemperature > cabinComfort.y;
        Color cc = cold || hot ? CockpitUI.Warn : CockpitUI.Ok;
        CockpitUI.Set(cabText, F1(CabinTemperature) + "<size=22> °C</size>", cold || hot ? cc : CockpitUI.Text);
        CockpitUI.Set(cabSub, heated ? "HEATERS ON · SET " + F0(cabinSetPoint) + "°" : "HEATERS OFF (NO POWER)", heated ? CockpitUI.Dim : CockpitUI.Warn);
        CockpitUI.SetBar(cabFill, Mathf.InverseLerp(-2f, 30f, CabinTemperature), cc);
        CockpitUI.Set(gradText, "HULL GRADIENT  " + F1(CabinTemperature - water) + " °C");

        if (cold) Alert("cabin", AlertLevel.Warning, $"CABIN COLD {F1(CabinTemperature)} °C");
        else if (hot) Alert("cabin", AlertLevel.Warning, $"CABIN HOT {F1(CabinTemperature)} °C");
        if (T != null && T.Underwater && water <= nearFreezingWater) Alert("water", AlertLevel.Info, $"NEAR-FREEZING WATER {F1(water)} °C");
    }
}
