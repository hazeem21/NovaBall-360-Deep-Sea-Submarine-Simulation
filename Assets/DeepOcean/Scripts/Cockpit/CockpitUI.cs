using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The cockpit dashboard's shared look: colours, fonts, generated sprites (no image files needed) and small helpers
/// that build UI pieces. Every panel uses this, so they all share one design language:
/// dark navy glass, thin cyan borders, green = normal, yellow = warning, red = critical.
/// Layout helpers work in PIXELS from the TOP-LEFT of the parent (easy to read: x right, y down).
/// </summary>
public static class CockpitUI
{
    /// <summary>Canvas pixels per metre of panel (in the submarine model's units). 2000 = sharp text in VR.</summary>
    public const float PixelsPerUnit = 2000f;

    // ---- palette (deep-sea research instrument)
    public static readonly Color Background = new Color(0.025f, 0.045f, 0.075f, 0.93f);   // dark navy
    public static readonly Color Inset = new Color(0.01f, 0.02f, 0.035f, 0.95f);          // near-black wells
    public static readonly Color HeaderBg = new Color(0.05f, 0.11f, 0.17f, 0.95f);        // charcoal-blue strip
    public static readonly Color Border = new Color(0.30f, 0.78f, 0.95f, 0.55f);           // thin cyan line
    public static readonly Color Cyan = new Color(0.40f, 0.86f, 1.00f, 1f);                // highlights
    public static readonly Color Text = new Color(0.86f, 0.94f, 1.00f, 1f);                // values
    public static readonly Color Dim = new Color(0.47f, 0.60f, 0.70f, 1f);                 // labels, units
    public static readonly Color Faint = new Color(0.30f, 0.42f, 0.52f, 0.6f);             // grid lines, ticks
    public static readonly Color Ok = new Color(0.33f, 0.93f, 0.55f, 1f);                  // normal
    public static readonly Color Warn = new Color(1.00f, 0.78f, 0.22f, 1f);                // warning
    public static readonly Color Critical = new Color(1.00f, 0.30f, 0.28f, 1f);            // critical
    public static readonly Color SimTag = new Color(0.72f, 0.66f, 0.95f, 1f);              // simulated data marker

    public static Color ForLevel(AlertLevel level) =>
        level == AlertLevel.Critical ? Critical : level == AlertLevel.Warning ? Warn : level == AlertLevel.Info ? Cyan : Ok;

    // ---- fonts: a clean OS font if there is one (Segoe UI / Consolas on Windows), else Unity's built-in font
    static Font font, mono;
    public static Font Font => font != null ? font : font = MakeFont(new[] { "Segoe UI", "Roboto", "Helvetica Neue", "Arial" });
    public static Font Mono => mono != null ? mono : mono = MakeFont(new[] { "Consolas", "Roboto Mono", "Menlo", "Courier New" });

    static Font MakeFont(string[] names)
    {
        Font f = null;
        try { f = Font.CreateDynamicFontFromOSFont(names, 32); } catch (System.Exception) { }
        if (f == null) f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        return f;
    }

    // ---- generated sprites
    static Sprite rounded, outline, glow, circle, ring, white;
    /// <summary>Rounded rectangle, filled (9-sliced).</summary>
    public static Sprite Rounded => rounded != null ? rounded : rounded = RoundedSprite(64, 14f, 0f, 0f);
    /// <summary>Rounded rectangle, thin outline only (9-sliced).</summary>
    public static Sprite Outline => outline != null ? outline : outline = RoundedSprite(64, 14f, 2.2f, 0f);
    /// <summary>Soft glow around a rounded rectangle (9-sliced).</summary>
    public static Sprite Glow => glow != null ? glow : glow = RoundedSprite(96, 26f, 0f, 14f);
    public static Sprite Circle => circle != null ? circle : circle = DiscSprite(64, 0f);
    /// <summary>Thick ring (for radial gauges with Image.Type.Filled).</summary>
    public static Sprite Ring => ring != null ? ring : ring = DiscSprite(256, 0.78f);
    public static Sprite White => white != null ? white : white = SolidSprite();

    static Sprite RoundedSprite(int size, float radius, float stroke, float soft)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "CockpitRounded", wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[size * size];
        float inset = soft > 0f ? soft : 0.5f;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            // signed distance to a rounded rectangle filling the texture (minus the soft edge)
            float hx = size * 0.5f - inset, hy = hx;
            float qx = Mathf.Abs(x + 0.5f - size * 0.5f) - (hx - radius);
            float qy = Mathf.Abs(y + 0.5f - size * 0.5f) - (hy - radius);
            float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
            float a;
            if (soft > 0f) { float g = Mathf.Clamp01(1f - Mathf.Max(0f, outside) / soft); a = g * g; }
            else if (stroke > 0f) a = Mathf.Clamp01(stroke - Mathf.Abs(outside + stroke * 0.5f) + 0.5f);
            else a = Mathf.Clamp01(0.5f - outside);
            byte b = (byte)Mathf.RoundToInt(a * 255f);
            px[y * size + x] = new Color32(255, 255, 255, b);
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        float border = radius + inset + 2f;
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                             new Vector4(border, border, border, border));
    }

    static Sprite DiscSprite(int size, float innerFraction)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "CockpitDisc", wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[size * size];
        float r = size * 0.5f - 1f, inner = r * innerFraction;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float d = new Vector2(x + 0.5f - size * 0.5f, y + 0.5f - size * 0.5f).magnitude;
            float a = Mathf.Clamp01(r - d + 0.5f);
            if (innerFraction > 0f) a *= Mathf.Clamp01(d - inner + 0.5f);
            px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    static Sprite SolidSprite()
    {
        var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false) { name = "CockpitWhite" };
        var px = new Color32[16];
        for (int i = 0; i < 16; i++) px[i] = new Color32(255, 255, 255, 255);
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 100f);
    }

    // ---- layout helpers (pixels, from the parent's top-left corner)
    public static RectTransform Rect(Transform parent, string name, float x, float y, float w, float h)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        Place(rt, x, y, w, h);
        return rt;
    }

    public static void Place(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(w, h);
    }

    /// <summary>Centre-anchored placement (for things that rotate or move: blips, needles, markers).</summary>
    public static void PlaceCentred(RectTransform rt, float cx, float cy, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(cx, -cy);
        rt.sizeDelta = new Vector2(w, h);
    }

    public static Image Img(Transform parent, string name, float x, float y, float w, float h, Sprite sprite, Color colour)
    {
        var rt = Rect(parent, name, x, y, w, h);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.color = colour;
        img.raycastTarget = false;
        if (sprite != null && sprite.border != Vector4.zero) img.type = Image.Type.Sliced;
        return img;
    }

    public static Text Label(Transform parent, string name, float x, float y, float w, float h, string text, int size,
                             Color colour, TextAnchor anchor = TextAnchor.MiddleLeft, bool mono = false, FontStyle style = FontStyle.Normal)
    {
        var rt = Rect(parent, name, x, y, w, h);
        var t = rt.gameObject.AddComponent<Text>();
        t.font = mono ? Mono : Font;
        t.fontSize = size;
        t.fontStyle = style;
        t.color = colour;
        t.alignment = anchor;
        t.text = text;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.supportRichText = true;
        return t;
    }

    /// <summary>Sets text only if it changed (no needless canvas rebuilds).</summary>
    public static void Set(Text t, string s) { if (t != null && t.text != s) t.text = s; }
    public static void Set(Text t, string s, Color c) { if (t == null) return; if (t.text != s) t.text = s; if (t.color != c) t.color = c; }
    public static void Set(Graphic g, Color c) { if (g != null && g.color != c) g.color = c; }

    /// <summary>A horizontal bar (well + fill). Set its value with SetBar.</summary>
    public static RectTransform Bar(Transform parent, string name, float x, float y, float w, float h, out Image fill)
    {
        Image well = Img(parent, name, x, y, w, h, Rounded, Inset);
        Img(well.transform, "Edge", 0, 0, w, h, Outline, Faint);
        fill = Img(well.transform, "Fill", 2, 2, w - 4, h - 4, Rounded, Ok);
        fill.rectTransform.anchorMin = new Vector2(0f, 0f);
        fill.rectTransform.anchorMax = new Vector2(1f, 1f);
        fill.rectTransform.pivot = new Vector2(0f, 0.5f);
        fill.rectTransform.offsetMin = new Vector2(2f, 2f);
        fill.rectTransform.offsetMax = new Vector2(-2f, -2f);
        return well.rectTransform;
    }

    public static void SetBar(Image fill, float value01, Color colour)
    {
        if (fill == null) return;
        value01 = Mathf.Clamp01(value01);
        var rt = fill.rectTransform;
        var max = new Vector2(value01, 1f);
        if (rt.anchorMax != max) rt.anchorMax = max;
        fill.enabled = value01 > 0.001f;
        Set(fill, colour);
    }

    /// <summary>A ring gauge (background ring + radial fill). Value with SetRing.</summary>
    public static Image RingGauge(Transform parent, string name, float x, float y, float size)
    {
        Img(parent, name + " Track", x, y, size, size, Ring, new Color(1f, 1f, 1f, 0.08f));
        Image fill = Img(parent, name, x, y, size, size, Ring, Ok);
        fill.type = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Radial360;
        fill.fillOrigin = (int)Image.Origin360.Top;
        fill.fillClockwise = true;
        return fill;
    }

    public static void SetRing(Image fill, float value01, Color colour)
    {
        if (fill == null) return;
        value01 = Mathf.Clamp01(value01);
        if (Mathf.Abs(fill.fillAmount - value01) > 0.001f) fill.fillAmount = value01;
        Set(fill, colour);
    }

    /// <summary>A small status lamp (dot).</summary>
    public static Image Lamp(Transform parent, string name, float x, float y, float size, Color colour) =>
        Img(parent, name, x, y, size, size, Circle, colour);

    /// <summary>A world-space canvas that fills a panel of the given size (in the parent's units).</summary>
    public static Canvas WorldCanvas(Transform panel, Vector2 sizeUnits, out RectTransform rootRect)
    {
        var go = new GameObject("UI", typeof(RectTransform));
        go.layer = panel.gameObject.layer;
        go.transform.SetParent(panel, false);
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = Camera.main;
        canvas.sortingOrder = 5;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.dynamicPixelsPerUnit = 3f;   // sharper text
        go.AddComponent<GraphicRaycaster>();
        rootRect = (RectTransform)go.transform;
        rootRect.sizeDelta = sizeUnits * PixelsPerUnit;
        rootRect.localScale = Vector3.one / PixelsPerUnit;
        rootRect.localPosition = Vector3.zero;
        rootRect.localRotation = Quaternion.identity;
        return canvas;
    }

    /// <summary>A nested canvas for a part that changes every frame (radar sweep, blinking lamp): only it is rebuilt.</summary>
    public static void Isolate(GameObject go)
    {
        if (go.GetComponent<Canvas>() == null) go.AddComponent<Canvas>();
    }

    // ---- formatting
    public static string Compass(float heading)
    {
        string[] names = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        return names[Mathf.RoundToInt(Mathf.Repeat(heading, 360f) / 45f) % 8];
    }

    public static string Thousands(float v) => Mathf.RoundToInt(v).ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

    public static string Clock(float seconds)
    {
        int s = Mathf.Max(0, Mathf.FloorToInt(seconds));
        return $"{s / 3600:00}:{s / 60 % 60:00}:{s % 60:00}";
    }
}
