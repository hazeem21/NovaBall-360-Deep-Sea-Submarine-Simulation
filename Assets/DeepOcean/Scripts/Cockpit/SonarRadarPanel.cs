using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// SONAR RADAR (left, upper). LIVE: a circular, heading-up plan display of the real animal groups around the
/// submarine (CockpitContacts), with an animated sweep. Blips light up as the sweep passes and fade until the next.
///   cyan dot = identified animal group   ·   amber ring = UNIDENTIFIED signal (not pinged / not seen yet)
///   red, pulsing = LARGE contact; a megalodon is labelled and raises a critical alert.
/// The sweep and the blips live on their own small canvas, so the panel's text isn't redrawn every frame.
/// </summary>
public class SonarRadarPanel : CockpitPanel
{
    [Header("Radar")]
    [Tooltip("Range at the outer ring (scene metres).")]
    public float range = 300f;
    [Tooltip("Seconds per sweep revolution.")]
    public float sweepPeriod = 3f;
    [Tooltip("Most blips drawn at once.")]
    public int maxBlips = 40;

    protected override Source DataSource => Source.Live;

    class Blip { public RectTransform rt; public Image dot, halo; public Text label; public float bearing; public bool large; }

    readonly List<Blip> blips = new List<Blip>();
    int used;
    RectTransform scope, sweep;
    float diameter, sweepAngle;
    Text footer, largeText;
    readonly Text[] ringLabels = new Text[4];

    void Reset() { title = "Sonar Radar"; size = new Vector2(0.24f, 0.27f); refreshInterval = 0.2f; }

    protected override void Build()
    {
        diameter = Mathf.Min(W - Pad * 2f, H - 64f);
        float x0 = (W - diameter) * 0.5f, y0 = 6f;
        var bg = CockpitUI.Rect(content, "Scope", x0, y0, diameter, diameter);
        var raw = bg.gameObject.AddComponent<RawImage>();
        raw.texture = ScopeTexture(512);
        raw.raycastTarget = false;

        scope = CockpitUI.Rect(content, "Dynamic", x0, y0, diameter, diameter);
        CockpitUI.Isolate(scope.gameObject);   // sweep + blips redraw every frame: only this little canvas
        var sw = CockpitUI.Img(scope, "Sweep", 0, 0, diameter, diameter, SweepSprite(256), new Color(CockpitUI.Cyan.r, CockpitUI.Cyan.g, CockpitUI.Cyan.b, 0.9f));
        sweep = sw.rectTransform;
        CockpitUI.PlaceCentred(sweep, diameter * 0.5f, diameter * 0.5f, diameter, diameter);
        // own ship
        CockpitUI.Img(scope, "Own Ship", diameter * 0.5f - 7, diameter * 0.5f - 7, 14, 14, CockpitUI.Circle, CockpitUI.Ok);

        for (int i = 0; i < 4; i++)
        {
            float r = diameter * 0.5f * (i + 1) / 4f;
            ringLabels[i] = CockpitUI.Label(content, "Ring " + i, x0 + diameter * 0.5f + r * 0.71f + 2, y0 + diameter * 0.5f - r * 0.71f - 18, 80, 18,
                                            F0(range * (i + 1) / 4f), 13, CockpitUI.Dim, TextAnchor.MiddleLeft, true);
        }
        CockpitUI.Label(content, "Ahead", x0 + diameter * 0.5f - 40, y0 - 2, 80, 18, "BOW", 13, CockpitUI.Dim, TextAnchor.MiddleCenter, true);
        footer = CockpitUI.Label(content, "Footer", Pad, H - 54, W - Pad * 2f, 22, "", 15, CockpitUI.Dim, TextAnchor.MiddleLeft, true);
        largeText = CockpitUI.Label(content, "Large", Pad, H - 30, W - Pad * 2f, 24, "", 17, CockpitUI.Critical, TextAnchor.MiddleLeft, false, FontStyle.Bold);
    }

    Blip GetBlip()
    {
        if (used < blips.Count) return blips[used++];
        var b = new Blip();
        b.rt = CockpitUI.Rect(scope, "Blip", 0, 0, 16, 16);
        b.halo = CockpitUI.Img(b.rt, "Halo", -8, -8, 32, 32, CockpitUI.Ring, Color.clear);
        b.dot = CockpitUI.Img(b.rt, "Dot", 0, 0, 16, 16, CockpitUI.Circle, CockpitUI.Cyan);
        b.label = CockpitUI.Label(b.rt, "Label", 20, -4, 200, 22, "", 15, CockpitUI.Critical, TextAnchor.MiddleLeft, false, FontStyle.Bold);
        blips.Add(b);
        used++;
        return b;
    }

    protected override void Refresh()
    {
        CockpitContacts sensors = CockpitContacts.Instance;
        used = 0;
        int count = 0, unident = 0;
        CockpitContacts.Contact biggest = null;
        if (sensors != null)
        {
            foreach (CockpitContacts.Contact c in sensors.Contacts)
            {
                if (c.distance > range) break;   // sorted by distance
                count++;
                if (!c.identified) unident++;
                if (c.large && (biggest == null || c.megalodon && !biggest.megalodon)) biggest = c;
                if (used >= maxBlips) continue;

                Blip b = GetBlip();
                float r = c.distance / range * diameter * 0.5f;
                float a = c.bearing * Mathf.Deg2Rad;
                float px = diameter * 0.5f + Mathf.Sin(a) * r, py = diameter * 0.5f - Mathf.Cos(a) * r;
                float s = c.large ? 22f : Mathf.Clamp(8f + c.size * 2f, 9f, 16f);
                CockpitUI.PlaceCentred(b.rt, px, py, s, s);
                CockpitUI.Place(b.dot.rectTransform, 0, 0, s, s);
                CockpitUI.Place(b.halo.rectTransform, -s * 0.6f, -s * 0.6f, s * 2.2f, s * 2.2f);
                b.dot.sprite = c.identified || c.large ? CockpitUI.Circle : CockpitUI.Ring;
                b.bearing = c.bearing;
                b.large = c.large;
                b.dot.color = c.large ? CockpitUI.Critical : c.identified ? CockpitUI.Cyan : CockpitUI.Warn;
                string label = c.megalodon ? (c.identified ? "MEGALODON" : "MEGALODON?") : c.large ? "LARGE" : "";
                CockpitUI.Set(b.label, label);
                if (!b.rt.gameObject.activeSelf) b.rt.gameObject.SetActive(true);
            }
        }
        for (int i = used; i < blips.Count; i++) if (blips[i].rt.gameObject.activeSelf) blips[i].rt.gameObject.SetActive(false);

        CockpitUI.Set(footer, $"RANGE {F0(range)} m · CONTACTS {count} · UNIDENT {unident}");
        if (biggest != null)
        {
            string what = biggest.megalodon ? "POSSIBLE MEGALODON" : "LARGE CONTACT";
            CockpitUI.Set(largeText, $"{what}  {F0(biggest.distance)} m  BRG {F0(biggest.bearing).PadLeft(3, '0')}°");
            Alert(biggest.megalodon ? "megalodon" : "large", biggest.megalodon ? AlertLevel.Critical : AlertLevel.Warning,
                  $"{what} — {F0(biggest.distance)} m, BEARING {F0(biggest.bearing).PadLeft(3, '0')}° (RELATIVE)");
        }
        else CockpitUI.Set(largeText, "");
    }

    protected override void Tick()
    {
        if (sweep == null) return;
        sweepAngle = Mathf.Repeat(sweepAngle + 360f * Time.deltaTime / Mathf.Max(0.5f, sweepPeriod), 360f);
        sweep.localRotation = Quaternion.Euler(0f, 0f, -sweepAngle);   // clockwise
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 6f);
        for (int i = 0; i < used; i++)
        {
            Blip b = blips[i];
            // bright just after the sweep passes, fading until the next pass
            float since = Mathf.Repeat(sweepAngle - b.bearing, 360f) / 360f;
            float glow = 0.25f + 0.75f * Mathf.Pow(1f - since, 1.6f);
            Color c = b.dot.color; c.a = b.large ? Mathf.Max(glow, 0.6f) : glow;
            b.dot.color = c;
            b.halo.color = b.large ? new Color(CockpitUI.Critical.r, CockpitUI.Critical.g, CockpitUI.Critical.b, 0.25f + 0.5f * pulse) : Color.clear;
        }
    }

    // ---- generated graphics
    static Texture2D scopeTex;
    static Texture2D ScopeTexture(int n)
    {
        if (scopeTex != null) return scopeTex;
        scopeTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "RadarScope", wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[n * n];
        float c = n * 0.5f, R = c - 2f;
        Color line = new Color(0.40f, 0.86f, 1f, 1f);
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float dx = x + 0.5f - c, dy = y + 0.5f - c, d = Mathf.Sqrt(dx * dx + dy * dy);
            if (d > R + 1f) { px[y * n + x] = new Color32(0, 0, 0, 0); continue; }
            float a = 0.92f;                                                     // dark disc
            Color col = new Color(0.01f, 0.04f, 0.06f, 1f);
            float ring = 0f;
            for (int i = 1; i <= 4; i++) ring = Mathf.Max(ring, Mathf.Clamp01(1.2f - Mathf.Abs(d - R * i / 4f)));
            float cross = Mathf.Max(Mathf.Clamp01(1f - Mathf.Abs(dx)), Mathf.Clamp01(1f - Mathf.Abs(dy))) * (d < R ? 0.6f : 0f);
            float ang = Mathf.Atan2(dx, dy) * Mathf.Rad2Deg;
            float tick = d > R - 10f && Mathf.Abs(Mathf.DeltaAngle(ang, Mathf.Round(ang / 10f) * 10f)) < 0.45f ? 0.8f : 0f;
            float l = Mathf.Max(ring * 0.45f, Mathf.Max(cross * 0.35f, tick));
            col = Color.Lerp(col, line, l);
            float edge = Mathf.Clamp01(R + 1f - d);
            px[y * n + x] = new Color(col.r, col.g, col.b, a * edge);
        }
        scopeTex.SetPixels32(px);
        scopeTex.Apply(false, true);
        return scopeTex;
    }

    static Sprite sweepSprite;
    static Sprite SweepSprite(int n)
    {
        if (sweepSprite != null) return sweepSprite;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "RadarSweep", wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[n * n];
        float c = n * 0.5f, R = c - 2f;
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float dx = x + 0.5f - c, dy = y + 0.5f - c, d = Mathf.Sqrt(dx * dx + dy * dy);
            float ang = Mathf.Atan2(dx, dy) * Mathf.Rad2Deg;   // 0 = up, clockwise positive
            float behind = -ang;                                 // the trail is anticlockwise of the leading edge (up)
            float a = 0f;
            if (behind >= 0f && behind < 70f) a = Mathf.Pow(1f - behind / 70f, 2f) * 0.32f;
            if (Mathf.Abs(ang) < 1.2f && dy > 0f) a = 0.9f;      // the bright leading line
            a *= Mathf.Clamp01(R - d) * Mathf.Clamp01(d / 6f);
            px[y * n + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f));
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return sweepSprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
    }
}
