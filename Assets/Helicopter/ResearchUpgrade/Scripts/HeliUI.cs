using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The research helicopter's avionics look: colours, fonts, generated sprites (no image files) and small helpers that
/// build world-space UI. Layout helpers work in PIXELS from the TOP-LEFT of the parent (x right, y down).
/// Everything made here is marked DontSave, so screens built in Edit mode are never written into the scene.
/// </summary>
public static class HeliUI
{
    /// <summary>Canvas pixels per metre of the real helicopter (the cockpit frame's units). 2000 = crisp text in VR.</summary>
    public const float PixelsPerMetre = 2000f;

    // ---- palette: modern glass cockpit, dark navy glass with white / cyan symbology
    public static readonly Color ScreenBg = new Color(0.015f, 0.025f, 0.045f, 1f);
    public static readonly Color Well = new Color(0.04f, 0.06f, 0.09f, 1f);
    public static readonly Color Line = new Color(0.32f, 0.42f, 0.52f, 1f);
    public static readonly Color White = new Color(0.93f, 0.96f, 1f, 1f);
    public static readonly Color Dim = new Color(0.55f, 0.64f, 0.74f, 1f);
    public static readonly Color Cyan = new Color(0.35f, 0.85f, 1f, 1f);
    public static readonly Color Magenta = new Color(0.95f, 0.35f, 0.95f, 1f);
    public static readonly Color Green = new Color(0.30f, 0.92f, 0.45f, 1f);
    public static readonly Color Amber = new Color(1f, 0.72f, 0.15f, 1f);
    public static readonly Color Red = new Color(1f, 0.25f, 0.22f, 1f);
    public static readonly Color Sky = new Color(0.16f, 0.42f, 0.78f, 1f);
    public static readonly Color Ground = new Color(0.45f, 0.29f, 0.14f, 1f);
    public static readonly Color Symbol = new Color(1f, 0.82f, 0.1f, 1f);   // aircraft symbol (yellow)
    public static readonly Color Placard = new Color(0.86f, 0.88f, 0.9f, 1f); // painted panel labels

    // ---- fonts: a clean OS font if there is one, else Unity's built-in font
    static Font font, mono;
    public static Font Font => font != null ? font : font = MakeFont(new[] { "Segoe UI", "Roboto", "Helvetica Neue", "Arial" });
    public static Font Mono => mono != null ? mono : mono = MakeFont(new[] { "Consolas", "Roboto Mono", "Menlo", "Courier New" });

    static Font MakeFont(string[] names)
    {
        Font f = null;
        try { f = Font.CreateDynamicFontFromOSFont(names, 32); } catch (System.Exception) { }
        if (f == null) f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (f != null) f.hideFlags = HideFlags.DontSave;
        return f;
    }

    // ---- generated sprites
    static Sprite rounded, outline, circle, ring, solid, thinRing;
    public static Sprite Rounded => rounded != null ? rounded : rounded = RoundedSprite(64, 10f, 0f);
    public static Sprite Outline => outline != null ? outline : outline = RoundedSprite(64, 10f, 2.5f);
    public static Sprite Circle => circle != null ? circle : circle = DiscSprite(128, 0f);
    public static Sprite Ring => ring != null ? ring : ring = DiscSprite(256, 0.9f);
    public static Sprite ThinRing => thinRing != null ? thinRing : thinRing = DiscSprite(512, 0.985f);
    public static Sprite Solid => solid != null ? solid : solid = SolidSprite();

    static Texture2D NewTex(int size, string name) =>
        new Texture2D(size, size, TextureFormat.RGBA32, false) { name = name, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };

    static Sprite MakeSprite(Texture2D tex, Vector4 border)
    {
        var s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
        s.hideFlags = HideFlags.DontSave;
        return s;
    }

    static Sprite RoundedSprite(int size, float radius, float stroke)
    {
        var tex = NewTex(size, "HeliRounded");
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float h = size * 0.5f - 0.5f;
            float qx = Mathf.Abs(x + 0.5f - size * 0.5f) - (h - radius);
            float qy = Mathf.Abs(y + 0.5f - size * 0.5f) - (h - radius);
            float d = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
            float a = stroke > 0f ? Mathf.Clamp01(stroke - Mathf.Abs(d + stroke * 0.5f) + 0.5f) : Mathf.Clamp01(0.5f - d);
            px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        float b = radius + 3f;
        return MakeSprite(tex, new Vector4(b, b, b, b));
    }

    static Sprite DiscSprite(int size, float inner)
    {
        var tex = NewTex(size, "HeliDisc");
        var px = new Color32[size * size];
        float r = size * 0.5f - 1f, ri = r * inner;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float d = new Vector2(x + 0.5f - size * 0.5f, y + 0.5f - size * 0.5f).magnitude;
            float a = Mathf.Clamp01(r - d + 0.5f);
            if (inner > 0f) a *= Mathf.Clamp01(d - ri + 0.5f);
            px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return MakeSprite(tex, Vector4.zero);
    }

    static Sprite SolidSprite()
    {
        var tex = NewTex(4, "HeliSolid");
        var px = new Color32[16];
        for (int i = 0; i < 16; i++) px[i] = new Color32(255, 255, 255, 255);
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return MakeSprite(tex, Vector4.zero);
    }

    // ---- building
    /// <summary>A world-space canvas covering sizeMetres, centred on its parent, facing the parent's -Z side.</summary>
    public static RectTransform Canvas(Transform parent, string name, Vector2 sizeMetres, int sortingOrder = 5)
    {
        var go = new GameObject(name, typeof(RectTransform)) { hideFlags = HideFlags.DontSave };
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = sortingOrder;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.dynamicPixelsPerUnit = 3f;
        var rt = (RectTransform)go.transform;
        rt.sizeDelta = sizeMetres * PixelsPerMetre;
        rt.localScale = Vector3.one / PixelsPerMetre;
        rt.localPosition = Vector3.zero;
        rt.localRotation = Quaternion.identity;
        return rt;
    }

    /// <summary>Gives a part its own canvas, so changing it every frame does not rebuild the rest.</summary>
    public static void Isolate(GameObject go)
    {
        if (go.GetComponent<Canvas>() == null) go.AddComponent<Canvas>();
    }

    public static RectTransform Rect(Transform parent, string name, float x, float y, float w, float h)
    {
        var go = new GameObject(name, typeof(RectTransform)) { hideFlags = HideFlags.DontSave };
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

    /// <summary>Centre-anchored rect (for things that move or rotate).</summary>
    public static RectTransform Centred(Transform parent, string name, float cx, float cy, float w, float h)
    {
        var rt = Rect(parent, name, 0, 0, w, h);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(cx, -cy);
        return rt;
    }

    public static Image Img(Transform parent, string name, float x, float y, float w, float h, Sprite sprite, Color colour)
    {
        var rt = Rect(parent, name, x, y, w, h);
        return AddImage(rt, sprite, colour);
    }

    public static Image ImgC(Transform parent, string name, float cx, float cy, float w, float h, Sprite sprite, Color colour)
    {
        var rt = Centred(parent, name, cx, cy, w, h);
        return AddImage(rt, sprite, colour);
    }

    static Image AddImage(RectTransform rt, Sprite sprite, Color colour)
    {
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

    /// <summary>A thin straight line from a to b (pixels, top-left origin).</summary>
    public static Image LineSeg(Transform parent, string name, Vector2 a, Vector2 b, float thickness, Color colour)
    {
        Vector2 mid = (a + b) * 0.5f;
        float len = Vector2.Distance(a, b);
        var img = ImgC(parent, name, mid.x, mid.y, len, thickness, Solid, colour);
        float ang = Mathf.Atan2(-(b.y - a.y), b.x - a.x) * Mathf.Rad2Deg;
        img.rectTransform.localRotation = Quaternion.Euler(0, 0, ang);
        return img;
    }

    public static void Set(Text t, string s) { if (t != null && t.text != s) t.text = s; }
    public static void Set(Text t, string s, Color c) { if (t == null) return; if (t.text != s) t.text = s; if (t.color != c) t.color = c; }
    public static void Set(Graphic g, Color c) { if (g != null && g.color != c) g.color = c; }

    /// <summary>Vertical bar gauge fill (bottom-up). Returns the fill image; set it with SetFill.</summary>
    public static Image VBar(Transform parent, string name, float x, float y, float w, float h)
    {
        Image well = Img(parent, name, x, y, w, h, Solid, Well);
        Img(well.transform, "Edge", -1, -1, w + 2, h + 2, Outline, Line);
        var fill = Img(well.transform, "Fill", 0, 0, w, h, Solid, Green);
        var rt = fill.rectTransform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.pivot = new Vector2(0.5f, 0f);
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        return fill;
    }

    public static void SetFill(Image fill, float v01, Color c)
    {
        if (fill == null) return;
        v01 = Mathf.Clamp01(v01);
        var rt = fill.rectTransform;
        var max = new Vector2(1f, v01);
        if (rt.anchorMax != max) rt.anchorMax = max;
        Set(fill, c);
    }

    public static string Heading3(float h)
    {
        int d = Mathf.RoundToInt(Mathf.Repeat(h, 360f));
        if (d == 0) d = 360;
        return d.ToString("000");
    }
}
