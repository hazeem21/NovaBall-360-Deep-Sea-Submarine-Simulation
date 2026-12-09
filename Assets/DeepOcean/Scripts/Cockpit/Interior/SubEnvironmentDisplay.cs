using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The small LIFE SUPPORT display in the overhead panel (built by Tools > Deep Ocean > Submarine Cockpit > Build Interior).
/// Four tiles: OXYGEN and CABIN temperature come from the dashboard's simulated systems (marked SIM in purple),
/// WATER temperature and outside PRESSURE are LIVE from the world's depth zones. In Edit mode it shows dashes.
/// The picture faces the side this object's blue (Z) arrow points AWAY from.
/// </summary>
public class SubEnvironmentDisplay : SubInstrument
{
    [Tooltip("Screen size in metres (width, height).")]
    public Vector2 size = new Vector2(0.15f, 0.085f);

    Text o2, cabin, water, pressure;
    Image o2Fill;

    protected override void Build()
    {
        RectTransform root = HeliUI.Canvas(transform, "~Screen", size, 6);
        float W = size.x * HeliUI.PixelsPerMetre, H = size.y * HeliUI.PixelsPerMetre;
        HeliUI.Img(root, "Bg", 0, 0, W, H, HeliUI.Solid, new Color(0.012f, 0.022f, 0.04f, 1f));
        HeliUI.Img(root, "Header", 0, 0, W, 26, HeliUI.Solid, new Color(0.035f, 0.075f, 0.12f, 1f));
        HeliUI.Img(root, "Header Line", 0, 26, W, 1.5f, HeliUI.Solid, new Color(Cyan.r, Cyan.g, Cyan.b, 0.5f));
        HeliUI.Label(root, "Title", 10, 0, W - 20, 26, "LIFE SUPPORT  ·  ENVIRONMENT", 15, Cyan, TextAnchor.MiddleLeft, false, FontStyle.Bold);

        float cw = (W - 30f) / 2f, ch = (H - 26f - 30f) / 2f, y0 = 36f;
        o2 = Cell(root, 10, y0, cw, ch, "OXYGEN", true);
        cabin = Cell(root, 20 + cw, y0, cw, ch, "CABIN", true);
        water = Cell(root, 10, y0 + ch + 10, cw, ch, "WATER", false);
        pressure = Cell(root, 20 + cw, y0 + ch + 10, cw, ch, "OUTSIDE", false);
        var well = HeliUI.Img(root, "O2 Bar", 18, y0 + ch - 12, cw - 16, 5, HeliUI.Rounded, new Color(1f, 1f, 1f, 0.08f));
        o2Fill = HeliUI.Img(well.transform, "Fill", 0, 0, cw - 16, 5, HeliUI.Rounded, Green);
        o2Fill.type = Image.Type.Filled;
        o2Fill.fillMethod = Image.FillMethod.Horizontal;
    }

    Text Cell(RectTransform root, float x, float y, float w, float h, string label, bool sim)
    {
        var bg = HeliUI.Img(root, label, x, y, w, h, HeliUI.Rounded, new Color(0.04f, 0.065f, 0.1f, 1f));
        HeliUI.Label(bg.transform, "Label", 8, 2, w - 16, 18, label, 13, Dim, TextAnchor.MiddleLeft, false, FontStyle.Bold);
        HeliUI.Label(bg.transform, "Src", 8, 2, w - 16, 18, sim ? "SIM" : "LIVE", 11, sim ? Sim : Green, TextAnchor.MiddleRight, false, FontStyle.Bold);
        return HeliUI.Label(bg.transform, "Value", 8, 18, w - 16, h - 24, "--", 30, Text, TextAnchor.MiddleLeft, true, FontStyle.Bold);
    }

    public override void Refresh()
    {
        bool play = Application.isPlaying;
        LifeSupportPanel ls = play ? CockpitData.LifeSupport : null;
        if (ls != null)
        {
            Color c = ls.Oxygen <= ls.criticalOxygen ? Red : ls.Oxygen <= ls.lowOxygen ? Amber : Text;
            HeliUI.Set(o2, F0(ls.Oxygen) + "<size=18> %</size>", c);
            if (o2Fill != null) { o2Fill.fillAmount = Mathf.Clamp01(ls.Oxygen / 100f); HeliUI.Set(o2Fill, c == Text ? Green : c); }
        }
        else { HeliUI.Set(o2, "--", Dim); if (o2Fill != null) o2Fill.fillAmount = 0f; }

        TemperaturePanel tp = play ? CockpitData.Temperature : null;
        HeliUI.Set(cabin, tp != null ? F1(tp.CabinTemperature) + "<size=18> °C</size>" : "--", tp != null ? Text : Dim);
        HeliUI.Set(water, T != null ? F1(T.WaterTemperature) + "<size=18> °C</size>" : "--", T != null ? Cyan : Dim);
        HeliUI.Set(pressure, T != null ? F1(T.PressureBar) + "<size=18> bar</size>" : "--", T != null ? Cyan : Dim);
    }
}
