using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// One screen or instrument face in the research helicopter cockpit. Pick what it shows with "Kind", set its size in
/// metres, and move / rotate this GameObject to place it: the picture faces the side its blue (Z) arrow points AWAY from.
/// It draws itself in Edit mode too (nothing it draws is saved into the scene) and reads live numbers from the
/// HeliAvionics above it.
/// </summary>
[ExecuteAlways]
public class HeliDisplay : MonoBehaviour
{
    public enum Kind
    {
        PrimaryFlight, NavigationMap, EngineFuel, ResearchMission,
        StandbyAttitude, StandbyAirspeed, StandbyAltimeter, Compass,
        Annunciators, MasterWarning, Readout, MissionComputer, SurveyLaptop
    }

    [Tooltip("What this screen shows.")]
    public Kind kind = Kind.PrimaryFlight;
    [Tooltip("Screen size (width, height) in metres of the real helicopter.")]
    public Vector2 size = new Vector2(0.165f, 0.2f);
    [Tooltip("Brightness of the picture (0.4 = dim night setting, 1 = full).")]
    [Range(0.2f, 1f)] public float brightness = 1f;

    [Header("Readout / Mission Computer only")]
    [Tooltip("Title shown at the top (Readout and Mission Computer).")]
    public string title = "COM";
    [Tooltip("Lines of text. Start a line with ! for amber, + for green, * for cyan.")]
    [TextArea(2, 6)] public string text = "118.300\n121.500";

    HeliAvionics av;
    RectTransform root;
    float W, H;
    float nextText;
    readonly List<System.Action> frameUpdates = new List<System.Action>();
    readonly List<System.Action> textUpdates = new List<System.Action>();

    const string RootName = "~Screen";

    void OnEnable()
    {
        if (!gameObject.scene.IsValid()) return;
        Rebuild();
    }

    void OnDisable() => Clear();

    void OnValidate()
    {
#if UNITY_EDITOR
        // rebuild after an Inspector change (not inside OnValidate itself, Unity does not allow creating objects there)
        UnityEditor.EditorApplication.delayCall += () => { if (this && isActiveAndEnabled) Rebuild(); };
#endif
    }

    void Clear()
    {
        frameUpdates.Clear();
        textUpdates.Clear();
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            var c = transform.GetChild(i);
            if (c.name == RootName)
            {
                if (Application.isPlaying) Destroy(c.gameObject); else DestroyImmediate(c.gameObject);
            }
        }
        root = null;
    }

    public void Rebuild()
    {
        Clear();
        av = GetComponentInParent<HeliAvionics>();
        root = HeliUI.Canvas(transform, RootName, size);
        W = size.x * HeliUI.PixelsPerMetre;
        H = size.y * HeliUI.PixelsPerMetre;
        switch (kind)
        {
            case Kind.PrimaryFlight: BuildPfd(); break;
            case Kind.NavigationMap: BuildNav(); break;
            case Kind.EngineFuel: BuildEicas(); break;
            case Kind.ResearchMission: BuildMission(); break;
            case Kind.StandbyAttitude: BuildStandbyAdi(); break;
            case Kind.StandbyAirspeed: BuildRoundGauge(false); break;
            case Kind.StandbyAltimeter: BuildRoundGauge(true); break;
            case Kind.Compass: BuildCompass(); break;
            case Kind.Annunciators: BuildAnnunciators(); break;
            case Kind.MasterWarning: BuildMasterWarning(); break;
            case Kind.Readout: BuildReadout(); break;
            case Kind.MissionComputer: BuildCdu(); break;
            case Kind.SurveyLaptop: BuildSurvey(); break;
        }
        if (brightness < 0.999f)
            foreach (var g in root.GetComponentsInChildren<Graphic>(true))
            { var c = g.color; g.color = new Color(c.r * brightness, c.g * brightness, c.b * brightness, c.a); }
        nextText = 0f;
        Refresh();
    }

    void Update() => Refresh();

    /// <summary>Updates the picture from the latest flight data.</summary>
    public void Refresh()
    {
        if (root == null || av == null) return;
        foreach (var a in frameUpdates) a();
        float now = Application.isPlaying ? Time.time : 0f;
        if (!Application.isPlaying || now >= nextText)
        {
            nextText = now + 0.1f;
            foreach (var a in textUpdates) a();
        }
    }

    // =====================================================================================  helpers

    RectTransform Masked(Transform parent, string name, float x, float y, float w, float h, Color bg)
    {
        var img = HeliUI.Img(parent, name, x, y, w, h, HeliUI.Solid, bg);
        img.gameObject.AddComponent<RectMask2D>();
        HeliUI.Isolate(img.gameObject);
        return img.rectTransform;
    }

    static RectTransform Middle(RectTransform rt)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        return rt;
    }

    /// <summary>A moving number scale (speed, altitude, heading tapes): a few recycled labels, not hundreds.</summary>
    class Tape
    {
        public RectTransform[] slots;
        public Text[] labels;
        int lastBase = int.MinValue;
        public float step, pxPer;
        public bool horizontal;
        public System.Func<float, string> format;
        public System.Func<float, bool> show;

        public void Set(float value)
        {
            int baseIdx = Mathf.FloorToInt(value / step);
            int half = slots.Length / 2;
            for (int i = 0; i < slots.Length; i++)
            {
                float v = (baseIdx + i - half) * step;
                float off = (v - value) * pxPer;
                slots[i].anchoredPosition = horizontal ? new Vector2(off, 0f) : new Vector2(0f, off);
                if (baseIdx != lastBase)
                {
                    bool on = show == null || show(v);
                    labels[i].text = on ? format(v) : "";
                }
            }
            lastBase = baseIdx;
        }
    }

    Tape MakeTape(RectTransform area, int count, float step, float pxPer, bool horizontal, int fontSize,
                  System.Func<float, string> format, System.Func<float, bool> show, bool tickRight)
    {
        var t = new Tape { step = step, pxPer = pxPer, horizontal = horizontal, format = format, show = show,
                           slots = new RectTransform[count], labels = new Text[count] };
        Vector2 a = area.sizeDelta;
        for (int i = 0; i < count; i++)
        {
            var slot = Middle(HeliUI.Rect(area, "Slot" + i, 0, 0, horizontal ? 60 : a.x, horizontal ? a.y : 24));
            t.slots[i] = slot;
            if (horizontal)
            {
                HeliUI.Img(slot, "Tick", 29, 0, 2, 10, HeliUI.Solid, HeliUI.White);
                t.labels[i] = HeliUI.Label(slot, "L", 0, 10, 60, a.y - 10, "", fontSize, HeliUI.White, TextAnchor.MiddleCenter);
            }
            else
            {
                HeliUI.Img(slot, "Tick", tickRight ? a.x - 9 : 0, 11, 9, 2, HeliUI.Solid, HeliUI.White);
                t.labels[i] = HeliUI.Label(slot, "L", tickRight ? 0 : 10, 0, a.x - 12, 24, "", fontSize, HeliUI.White,
                                           tickRight ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft);
                // half-step tick between this label and the next one down
                HeliUI.Img(slot, "Tick2", tickRight ? a.x - 5 : 0, 11 + step * pxPer * 0.5f, 5, 2, HeliUI.Solid, HeliUI.Dim);
            }
        }
        return t;
    }

    static string CompassLabel(float v)
    {
        int d = Mathf.RoundToInt(Mathf.Repeat(v, 360f));
        switch (d) { case 0: return "N"; case 90: return "E"; case 180: return "S"; case 270: return "W"; }
        return (d / 10).ToString();
    }

    static Color LineColour(ref string line)
    {
        if (line.StartsWith("!")) { line = line.Substring(1); return HeliUI.Amber; }
        if (line.StartsWith("+")) { line = line.Substring(1); return HeliUI.Green; }
        if (line.StartsWith("*")) { line = line.Substring(1); return HeliUI.Cyan; }
        return HeliUI.White;
    }

    void Frame(string head, Color headColour)
    {
        HeliUI.Img(root, "Bg", 0, 0, W, H, HeliUI.Solid, HeliUI.ScreenBg);
        if (!string.IsNullOrEmpty(head))
        {
            HeliUI.Img(root, "HeadLine", 8, 30, W - 16, 1.5f, HeliUI.Solid, HeliUI.Line);
            HeliUI.Label(root, "Head", 10, 3, W - 20, 26, head, 17, headColour, TextAnchor.MiddleLeft, false, FontStyle.Bold);
        }
    }

    // =====================================================================================  PFD

    void BuildPfd()
    {
        Frame(null, HeliUI.White);
        float adiX = 52, adiY = 34, adiW = W - 104, adiH = H * 0.66f;
        float cx = adiW * 0.5f, cy = adiH * 0.5f;
        const float pxPerDeg = 5.5f;

        // mode strip
        HeliUI.Img(root, "ModeBg", 0, 0, W, 28, HeliUI.Solid, new Color(0.03f, 0.05f, 0.08f, 1f));
        HeliUI.Label(root, "Modes", 8, 2, W - 16, 24, "<color=#55EE77>ATT   HDG   ALT</color>      <color=#66D9FF>GPS1</color>", 15, HeliUI.White, TextAnchor.MiddleLeft, true);

        // attitude: sky / ground that roll and pitch behind the fixed aircraft symbol
        var adi = Masked(root, "Attitude", adiX, adiY, adiW, adiH, HeliUI.Sky);
        var roll = Middle(HeliUI.Rect(adi, "Roll", 0, 0, 10, 10));
        var pitch = Middle(HeliUI.Rect(roll, "Pitch", 0, 0, 10, 10));
        var sky = Middle(HeliUI.Img(pitch, "Sky", 0, 0, 900, 450, HeliUI.Solid, HeliUI.Sky).rectTransform); sky.anchoredPosition = new Vector2(0, 225);
        var gnd = Middle(HeliUI.Img(pitch, "Ground", 0, 0, 900, 450, HeliUI.Solid, HeliUI.Ground).rectTransform); gnd.anchoredPosition = new Vector2(0, -225);
        Middle(HeliUI.Img(pitch, "Horizon", 0, 0, 900, 2.5f, HeliUI.Solid, HeliUI.White).rectTransform);
        for (int p = -30; p <= 30; p += 5)
        {
            if (p == 0) continue;
            bool major = p % 10 == 0;
            float w = major ? 70 : 34;
            var l = Middle(HeliUI.Img(pitch, "P" + p, 0, 0, w, 2, HeliUI.Solid, HeliUI.White).rectTransform);
            l.anchoredPosition = new Vector2(0, p * pxPerDeg);
            if (major)
                for (int s = -1; s <= 1; s += 2)
                {
                    var t = HeliUI.Label(pitch, "PL", 0, 0, 30, 18, Mathf.Abs(p).ToString(), 13, HeliUI.White, TextAnchor.MiddleCenter);
                    Middle(t.rectTransform).anchoredPosition = new Vector2(s * (w * 0.5f + 16), p * pxPerDeg);
                }
        }
        // bank scale (turns with the horizon) and fixed pointer
        float rr = adiH * 0.5f - 14;
        foreach (int b in new[] { -60, -45, -30, -20, -10, 0, 10, 20, 30, 45, 60 })
        {
            float a = b * Mathf.Deg2Rad;
            var tk = Middle(HeliUI.Img(roll, "B" + b, 0, 0, 2.5f, b % 30 == 0 ? 14 : 8, HeliUI.Solid, HeliUI.White).rectTransform);
            tk.anchoredPosition = new Vector2(Mathf.Sin(a) * rr, Mathf.Cos(a) * rr);
            tk.localRotation = Quaternion.Euler(0, 0, -b);
        }
        var ptr = HeliUI.ImgC(adi, "BankPointer", cx, cy - rr + 14, 10, 10, HeliUI.Solid, HeliUI.Symbol);
        ptr.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
        // aircraft symbol
        HeliUI.ImgC(adi, "WingL", cx - 46, cy, 44, 6, HeliUI.Solid, HeliUI.Symbol);
        HeliUI.ImgC(adi, "WingR", cx + 46, cy, 44, 6, HeliUI.Solid, HeliUI.Symbol);
        HeliUI.ImgC(adi, "Dot", cx, cy, 8, 8, HeliUI.Solid, HeliUI.Symbol);
        var ra = HeliUI.Label(adi, "RadAlt", 0, adiH - 26, adiW, 22, "", 16, HeliUI.Green, TextAnchor.MiddleCenter, true, FontStyle.Bold);

        frameUpdates.Add(() =>
        {
            roll.localRotation = Quaternion.Euler(0, 0, av.RollDeg);
            pitch.anchoredPosition = new Vector2(0, -Mathf.Clamp(av.PitchDeg, -35f, 35f) * pxPerDeg);
        });

        // speed tape (left) and altitude tape (right)
        var spdArea = Masked(root, "SpeedTape", 2, adiY + 8, 46, adiH - 16, HeliUI.Well);
        var spd = MakeTape(spdArea, 9, 10f, 3.2f, false, 14, v => v.ToString("0"), v => v >= 0f, true);
        var altArea = Masked(root, "AltTape", W - 48, adiY + 8, 46, adiH - 16, HeliUI.Well);
        var alt = MakeTape(altArea, 9, 100f, 0.32f, false, 13, v => v.ToString("0"), null, false);
        float boxY = adiY + adiH * 0.5f - 14;
        HeliUI.Img(root, "SpdBox", 0, boxY, 50, 28, HeliUI.Solid, Color.black);
        HeliUI.Img(root, "SpdBoxEdge", 0, boxY, 50, 28, HeliUI.Outline, HeliUI.White);
        var spdTxt = HeliUI.Label(root, "Spd", 2, boxY, 44, 28, "", 18, HeliUI.White, TextAnchor.MiddleRight, true, FontStyle.Bold);
        HeliUI.Img(root, "AltBox", W - 54, boxY, 54, 28, HeliUI.Solid, Color.black);
        HeliUI.Img(root, "AltBoxEdge", W - 54, boxY, 54, 28, HeliUI.Outline, HeliUI.White);
        var altTxt = HeliUI.Label(root, "Alt", W - 52, boxY, 50, 28, "", 17, HeliUI.White, TextAnchor.MiddleRight, true, FontStyle.Bold);
        HeliUI.Label(root, "KT", 2, adiY + adiH - 6, 46, 16, "KT", 12, HeliUI.Dim, TextAnchor.MiddleCenter);
        HeliUI.Label(root, "FT", W - 48, adiY + adiH - 6, 46, 16, "FT", 12, HeliUI.Dim, TextAnchor.MiddleCenter);
        var vs = HeliUI.Label(root, "VS", W - 52, adiY - 4, 52, 16, "", 12, HeliUI.White, TextAnchor.MiddleRight, true);

        // heading tape
        float hy = adiY + adiH + 14;
        var hdgArea = Masked(root, "HeadingTape", 30, hy, W - 60, 34, HeliUI.Well);
        var hdg = MakeTape(hdgArea, 9, 10f, 5.2f, true, 14, CompassLabel, v => Mathf.RoundToInt(Mathf.Repeat(v, 360f)) % 30 == 0, false);
        HeliUI.Img(root, "HdgBox", W * 0.5f - 28, hy - 12, 56, 24, HeliUI.Solid, Color.black);
        HeliUI.Img(root, "HdgBoxEdge", W * 0.5f - 28, hy - 12, 56, 24, HeliUI.Outline, HeliUI.White);
        var hdgTxt = HeliUI.Label(root, "Hdg", W * 0.5f - 28, hy - 12, 56, 24, "", 16, HeliUI.White, TextAnchor.MiddleCenter, true, FontStyle.Bold);
        var nav1 = HeliUI.Label(root, "Nav1", 10, hy + 40, W - 20, 20, "", 14, HeliUI.Magenta, TextAnchor.MiddleLeft, true);
        var nav2 = HeliUI.Label(root, "Nav2", 10, hy + 60, W - 20, 20, "", 14, HeliUI.Cyan, TextAnchor.MiddleLeft, true);

        frameUpdates.Add(() =>
        {
            spd.Set(av.AirspeedKt);
            alt.Set(av.AltitudeFt);
            hdg.Set(av.HeadingDeg);
        });
        textUpdates.Add(() =>
        {
            HeliUI.Set(spdTxt, Mathf.RoundToInt(av.AirspeedKt).ToString());
            HeliUI.Set(altTxt, (Mathf.RoundToInt(av.AltitudeFt / 10f) * 10).ToString());
            HeliUI.Set(hdgTxt, HeliUI.Heading3(av.HeadingDeg) + "°");
            int v = Mathf.RoundToInt(av.VerticalSpeedFpm / 50f) * 50;
            HeliUI.Set(vs, v == 0 ? "VS 0" : (v > 0 ? "VS +" : "VS ") + v);
            HeliUI.Set(ra, av.RadarAltFt < 2500f ? "RA " + Mathf.RoundToInt(av.RadarAltFt) : "");
            HeliUI.Set(nav1, av.HasDestination ? $"{av.destinationName}  {av.DestDistanceNm:0.0} NM  {HeliUI.Heading3(av.DestBearingDeg)}°" : "NO ROUTE");
            HeliUI.Set(nav2, $"NR {av.RotorPct:0}%   GS {av.GroundSpeedKt:0} KT");
        });
    }

    // =====================================================================================  Navigation map

    void BuildNav()
    {
        Frame("NAV  GPS", HeliUI.Cyan);
        var trk = HeliUI.Label(root, "Trk", 0, 3, W - 10, 26, "", 15, HeliUI.White, TextAnchor.MiddleRight, true);
        float cx = W * 0.5f, cy = H * 0.68f, R = Mathf.Min(W * 0.46f, cy - 50);

        var map = Masked(root, "Map", 0, 32, W, H - 32 - 58, new Color(0.02f, 0.05f, 0.1f, 1f));
        float my = cy - 32;   // centre inside the map rect
        // faint lat/long grid dots
        for (int gx = 1; gx < 8; gx++)
        for (int gy = 1; gy < 8; gy++)
            HeliUI.ImgC(map, "g", gx * W / 8f, gy * (H - 90) / 8f, 2, 2, HeliUI.Solid, new Color(0.25f, 0.4f, 0.55f, 0.45f));
        HeliUI.ImgC(map, "RangeOuter", cx, my, R * 2, R * 2, HeliUI.ThinRing, HeliUI.Line);
        HeliUI.ImgC(map, "RangeInner", cx, my, R, R, HeliUI.ThinRing, new Color(0.32f, 0.42f, 0.52f, 0.6f));
        var rangeTxt = HeliUI.Label(map, "Range", cx + R * 0.36f, my - R * 0.5f - 12, 60, 18, "", 12, HeliUI.Dim, TextAnchor.MiddleLeft, true);

        // compass rose, heading up (turns as the helicopter turns)
        var rose = Middle(HeliUI.Rect(map, "Rose", 0, 0, 10, 10));
        rose.anchorMin = rose.anchorMax = new Vector2(0f, 1f);
        rose.anchoredPosition = new Vector2(cx, -my);
        for (int d = 0; d < 360; d += 10)
        {
            float a = d * Mathf.Deg2Rad;
            bool major = d % 30 == 0;
            var tk = Middle(HeliUI.Img(rose, "T" + d, 0, 0, 2, major ? 12 : 6, HeliUI.Solid, HeliUI.White).rectTransform);
            tk.anchoredPosition = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * (R - (major ? 6 : 3));
            tk.localRotation = Quaternion.Euler(0, 0, -d);
            if (major)
            {
                var l = HeliUI.Label(rose, "L" + d, 0, 0, 30, 20, CompassLabel(d), 15, d % 90 == 0 ? HeliUI.White : HeliUI.Dim, TextAnchor.MiddleCenter, false, FontStyle.Bold);
                Middle(l.rectTransform).anchoredPosition = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * (R - 24);
                l.rectTransform.localRotation = Quaternion.Euler(0, 0, -d);
            }
        }
        // route to the destination
        var route = HeliUI.ImgC(map, "Route", cx, my, 10, 2.5f, HeliUI.Solid, HeliUI.Magenta).rectTransform;
        var wpt = HeliUI.ImgC(map, "Waypoint", cx, my, 12, 12, HeliUI.Solid, HeliUI.Magenta).rectTransform;
        wpt.localRotation = Quaternion.Euler(0, 0, 45);
        var wptName = HeliUI.Label(map, "WptName", 0, 0, 110, 18, av ? av.destinationName : "", 13, HeliUI.Magenta, TextAnchor.MiddleLeft, true);
        // own helicopter (fixed, nose up)
        HeliUI.ImgC(map, "Own", cx, my, 6, 22, HeliUI.Solid, HeliUI.Symbol);
        HeliUI.ImgC(map, "OwnBar", cx, my - 2, 18, 4, HeliUI.Solid, HeliUI.Symbol);
        HeliUI.ImgC(map, "Lubber", cx, my - R - 2, 4, 14, HeliUI.Solid, HeliUI.Symbol);

        // data strip
        HeliUI.Img(root, "DataBg", 0, H - 58, W, 58, HeliUI.Solid, new Color(0.03f, 0.05f, 0.08f, 1f));
        var d1 = HeliUI.Label(root, "D1", 10, H - 56, W - 20, 26, "", 15, HeliUI.Magenta, TextAnchor.MiddleLeft, true);
        var d2 = HeliUI.Label(root, "D2", 10, H - 30, W - 20, 26, "", 14, HeliUI.White, TextAnchor.MiddleLeft, true);

        float[] ranges = { 1f, 2f, 5f, 10f, 20f, 50f, 100f };
        float range = 10f;
        frameUpdates.Add(() =>
        {
            rose.localRotation = Quaternion.Euler(0, 0, av.HeadingDeg);
            if (!av.HasDestination) { route.gameObject.SetActive(false); wpt.gameObject.SetActive(false); return; }
            range = ranges[ranges.Length - 1];
            foreach (float r in ranges) if (av.DestDistanceNm < r * 0.85f) { range = r; break; }
            float rel = (av.DestBearingDeg - av.HeadingDeg) * Mathf.Deg2Rad;
            float dist = Mathf.Min(1f, av.DestDistanceNm / range) * R;
            Vector2 p = new Vector2(Mathf.Sin(rel), Mathf.Cos(rel)) * dist;
            wpt.anchoredPosition = new Vector2(cx + p.x, -my + p.y);
            wptName.rectTransform.anchoredPosition = new Vector2(cx + p.x + 10, -my + p.y + 18);
            route.anchoredPosition = new Vector2(cx + p.x * 0.5f, -my + p.y * 0.5f);
            route.sizeDelta = new Vector2(Mathf.Max(1f, dist), 2.5f);
            route.localRotation = Quaternion.Euler(0, 0, 90f - rel * Mathf.Rad2Deg);
        });
        textUpdates.Add(() =>
        {
            HeliUI.Set(trk, $"TRK {HeliUI.Heading3(av.HeadingDeg)}°   GS {av.GroundSpeedKt:0}");
            HeliUI.Set(rangeTxt, range * 0.5f + " NM");
            if (av.HasDestination)
            {
                string eta = av.DestEtaMin < 0f ? "--:--" : $"{Mathf.FloorToInt(av.DestEtaMin):00}:{Mathf.FloorToInt(av.DestEtaMin * 60f) % 60:00}";
                HeliUI.Set(d1, $"WPT {av.destinationName}   {av.DestDistanceNm:0.0} NM");
                HeliUI.Set(d2, $"BRG {HeliUI.Heading3(av.DestBearingDeg)}°   ETA {eta}   GPS 3D");
            }
            else { HeliUI.Set(d1, "NO ACTIVE ROUTE"); HeliUI.Set(d2, "GPS 3D  RAIM OK"); }
        });
    }

    // =====================================================================================  Engine & fuel

    void BuildEicas()
    {
        Frame("ENGINES · FUEL", HeliUI.White);
        float top = 40, barH = H * 0.42f;
        string[] names = { "TQ", "TOT", "N1" };
        float colW = (W - 20) / 6f;
        var fills = new Image[2, 3];
        var vals = new Text[2, 3];
        for (int e = 0; e < 2; e++)
        for (int k = 0; k < 3; k++)
        {
            int col = k * 2 + e;
            float x = 10 + col * colW + colW * 0.28f;
            fills[e, k] = HeliUI.VBar(root, $"{names[k]}{e + 1}", x, top + 22, colW * 0.44f, barH);
            vals[e, k] = HeliUI.Label(root, "V", x - 14, top + 26 + barH, colW * 0.44f + 28, 20, "", 15, HeliUI.Green, TextAnchor.MiddleCenter, true, FontStyle.Bold);
            HeliUI.Label(root, "E", x - 8, top, colW * 0.44f + 16, 20, (e + 1).ToString(), 13, HeliUI.Dim, TextAnchor.MiddleCenter);
        }
        for (int k = 0; k < 3; k++)
            HeliUI.Label(root, "N", 10 + k * 2 * colW, top + barH + 46, colW * 2, 18, names[k] + (k == 1 ? " °C" : " %"), 13, HeliUI.Dim, TextAnchor.MiddleCenter);

        float fy = top + barH + 70;
        HeliUI.Img(root, "Sep", 8, fy, W - 16, 1.5f, HeliUI.Solid, HeliUI.Line);
        var nr = HeliUI.Label(root, "NR", 10, fy + 4, W * 0.45f, 26, "", 18, HeliUI.Green, TextAnchor.MiddleLeft, true, FontStyle.Bold);
        var fuel = HeliUI.Label(root, "Fuel", W * 0.45f, fy + 4, W * 0.55f - 10, 26, "", 17, HeliUI.Green, TextAnchor.MiddleRight, true, FontStyle.Bold);
        var fuelBarWell = HeliUI.Img(root, "FuelBar", 10, fy + 34, W - 20, 10, HeliUI.Solid, HeliUI.Well);
        var fuelFill = HeliUI.Img(fuelBarWell.transform, "Fill", 0, 0, W - 20, 10, HeliUI.Solid, HeliUI.Green);
        fuelFill.rectTransform.anchorMin = Vector2.zero; fuelFill.rectTransform.anchorMax = Vector2.one;
        fuelFill.rectTransform.pivot = new Vector2(0f, 0.5f); fuelFill.rectTransform.offsetMin = fuelFill.rectTransform.offsetMax = Vector2.zero;
        var ff = HeliUI.Label(root, "FF", 10, fy + 48, W - 20, 20, "", 13, HeliUI.White, TextAnchor.MiddleLeft, true);
        var cas = HeliUI.Label(root, "CAS", 10, fy + 70, W - 20, H - fy - 74, "", 14, HeliUI.Cyan, TextAnchor.UpperLeft, true);

        frameUpdates.Add(() =>
        {
            for (int e = 0; e < 2; e++)
            {
                HeliUI.SetFill(fills[e, 0], av.TorquePct[e] / 120f, av.TorquePct[e] > 100f ? HeliUI.Amber : HeliUI.Green);
                HeliUI.SetFill(fills[e, 1], av.TotC[e] / 1000f, av.TotC[e] > 850f ? HeliUI.Amber : HeliUI.Green);
                HeliUI.SetFill(fills[e, 2], av.N1Pct[e] / 110f, HeliUI.Green);
            }
            float f01 = av.FuelKg / Mathf.Max(1f, av.fuelCapacityKg);
            fuelFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(f01), 1f);
            HeliUI.Set(fuelFill, av.LowFuel ? HeliUI.Amber : HeliUI.Green);
        });
        textUpdates.Add(() =>
        {
            for (int e = 0; e < 2; e++)
            {
                HeliUI.Set(vals[e, 0], av.TorquePct[e].ToString("0"));
                HeliUI.Set(vals[e, 1], av.TotC[e].ToString("0"));
                HeliUI.Set(vals[e, 2], av.N1Pct[e].ToString("0.0"));
            }
            HeliUI.Set(nr, $"NR {av.RotorPct:0}%", av.RotorPct < 90f && av.RotorPct > 5f ? HeliUI.Amber : HeliUI.Green);
            HeliUI.Set(fuel, $"FUEL {av.FuelKg:0} KG", av.LowFuel ? HeliUI.Amber : HeliUI.Green);
            float endur = av.FuelFlowKgH > 1f ? av.FuelKg / av.FuelFlowKgH : 0f;
            HeliUI.Set(ff, $"FF {av.FuelFlowKgH:0} KG/H   ENDUR {Mathf.FloorToInt(endur)}:{Mathf.FloorToInt(endur * 60f) % 60:00}   OIL OK");
            string msg = "";
            if (av.LowFuel) msg += "<color=#FFB826>FUEL LOW</color>\n";
            if (av.RotorPct < 90f && av.RotorPct > 5f) msg += "<color=#FFB826>ROTOR RPM</color>\n";
            msg += "FLOATS ARMED\nSATCOM LINK";
            HeliUI.Set(cas, msg);
        });
    }

    // =====================================================================================  Research mission

    void BuildMission()
    {
        Frame("RESEARCH MISSION", HeliUI.Cyan);
        HeliUI.ImgC(root, "LinkDot", W - 78, 16, 9, 9, HeliUI.Circle, HeliUI.Green);
        HeliUI.Label(root, "Link", W - 70, 3, 64, 26, "SAT", 14, HeliUI.Green, TextAnchor.MiddleLeft, true, FontStyle.Bold);
        var body = HeliUI.Label(root, "Body", 10, 38, W - 20, H * 0.55f, "", 14, HeliUI.White, TextAnchor.UpperLeft, true);
        body.lineSpacing = 1.15f;

        // sea-floor profile: shelf -> slope -> abyssal plain, with the dive site marked
        float py = H * 0.66f, ph = H - py - 22;
        HeliUI.Img(root, "ProfileBg", 8, py, W - 16, ph, HeliUI.Solid, new Color(0.02f, 0.06f, 0.12f, 1f));
        int cols = 48;
        float cw = (W - 16) / cols;
        for (int i = 0; i < cols; i++)
        {
            float t = i / (cols - 1f);
            float depth = Mathf.Lerp(0.12f, 0.92f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.15f, 0.55f, t)))
                          + Mathf.Sin(i * 1.7f) * 0.02f;
            float h = ph * (1f - depth);
            HeliUI.Img(root, "Col", 8 + i * cw, py + ph - h, cw + 0.5f, h, HeliUI.Solid, new Color(0.18f, 0.32f, 0.42f, 1f));
        }
        HeliUI.Img(root, "Surface", 8, py + 2, W - 16, 1.5f, HeliUI.Solid, HeliUI.Cyan);
        float siteX = 8 + (W - 16) * 0.78f;
        HeliUI.Img(root, "SiteLine", siteX, py + 4, 1.5f, ph * 0.9f - 6, HeliUI.Solid, HeliUI.Amber);
        HeliUI.Label(root, "SiteTxt", siteX - 120, py + 6, 114, 18, "DIVE SITE", 12, HeliUI.Amber, TextAnchor.MiddleRight, true);
        var depthTxt = HeliUI.Label(root, "Depth", 8, H - 20, W - 16, 18, "", 12, HeliUI.Dim, TextAnchor.MiddleLeft, true);

        textUpdates.Add(() =>
        {
            string dist = av.HasDestination ? $"{av.DestDistanceNm:0.0} NM" : "--";
            string eta = av.DestEtaMin < 0f ? "--" : $"{Mathf.CeilToInt(av.DestEtaMin)} MIN";
            int t = Mathf.FloorToInt(av.MissionTime);
            HeliUI.Set(body,
                $"<color=#8CA3BD>MISSION</color>  {av.missionName}\n" +
                $"<color=#8CA3BD>DEST</color>     {av.destinationName} PLATFORM\n" +
                $"<color=#8CA3BD>DIST/ETA</color> <color=#F25AF2>{dist}  {eta}</color>\n" +
                $"<color=#8CA3BD>SUB</color>      <color=#4DEB73>DSV READY ON CRANE</color>\n" +
                $"<color=#8CA3BD>SEA</color>      {av.seaTempC:0.0}°C  {av.seaState}\n" +
                $"<color=#8CA3BD>WIND</color>     {HeliUI.Heading3(av.windDirection)}° / {av.windKt:0} KT\n" +
                $"<color=#8CA3BD>CLOCK</color>    {t / 3600:00}:{t / 60 % 60:00}:{t % 60:00}");
            HeliUI.Set(depthTxt, $"{av.diveSite}   {av.diveDepthM:0} M");
        });
    }

    // =====================================================================================  standby instruments

    void Bezel()
    {
        float d = Mathf.Min(W, H);
        HeliUI.ImgC(root, "Face", W * 0.5f, H * 0.5f, d, d, HeliUI.Circle, new Color(0.02f, 0.02f, 0.025f, 1f));
        HeliUI.ImgC(root, "Rim", W * 0.5f, H * 0.5f, d, d, HeliUI.Ring, new Color(0.22f, 0.24f, 0.27f, 1f));
    }

    void BuildStandbyAdi()
    {
        Bezel();
        float d = Mathf.Min(W, H) * 0.86f;
        var maskImg = HeliUI.ImgC(root, "Mask", W * 0.5f, H * 0.5f, d, d, HeliUI.Circle, Color.white);
        maskImg.gameObject.AddComponent<Mask>().showMaskGraphic = false;
        HeliUI.Isolate(maskImg.gameObject);
        var roll = Middle(HeliUI.Rect(maskImg.transform, "Roll", 0, 0, 10, 10));
        var pitch = Middle(HeliUI.Rect(roll, "Pitch", 0, 0, 10, 10));
        float k = d / 60f;
        Middle(HeliUI.Img(pitch, "Sky", 0, 0, d * 3, d * 1.5f, HeliUI.Solid, HeliUI.Sky).rectTransform).anchoredPosition = new Vector2(0, d * 0.75f);
        Middle(HeliUI.Img(pitch, "Ground", 0, 0, d * 3, d * 1.5f, HeliUI.Solid, HeliUI.Ground).rectTransform).anchoredPosition = new Vector2(0, -d * 0.75f);
        Middle(HeliUI.Img(pitch, "Horizon", 0, 0, d * 3, 2, HeliUI.Solid, HeliUI.White).rectTransform);
        for (int p = -20; p <= 20; p += 10)
            if (p != 0) Middle(HeliUI.Img(pitch, "P", 0, 0, d * 0.3f, 1.5f, HeliUI.Solid, HeliUI.White).rectTransform).anchoredPosition = new Vector2(0, p * k);
        HeliUI.ImgC(root, "WL", W * 0.5f - d * 0.2f, H * 0.5f, d * 0.22f, 4, HeliUI.Solid, HeliUI.Symbol);
        HeliUI.ImgC(root, "WR", W * 0.5f + d * 0.2f, H * 0.5f, d * 0.22f, 4, HeliUI.Solid, HeliUI.Symbol);
        HeliUI.ImgC(root, "C", W * 0.5f, H * 0.5f, 5, 5, HeliUI.Solid, HeliUI.Symbol);
        frameUpdates.Add(() =>
        {
            roll.localRotation = Quaternion.Euler(0, 0, av.RollDeg);
            pitch.anchoredPosition = new Vector2(0, -Mathf.Clamp(av.PitchDeg, -25f, 25f) * k);
        });
    }

    void BuildRoundGauge(bool altimeter)
    {
        Bezel();
        float d = Mathf.Min(W, H), r = d * 0.42f, cx = W * 0.5f, cy = H * 0.5f;
        // airspeed: 0..180 kt over 315 degrees; altimeter: 0..1000 ft per turn
        float sweep = altimeter ? 360f : 315f;
        int ticks = altimeter ? 50 : 36;               // every 20 ft / every 5 kt
        for (int i = 0; i < ticks; i++)
        {
            float frac = altimeter ? i / 50f : i * 5f / 180f;
            float ang = frac * sweep * Mathf.Deg2Rad;
            bool big = altimeter ? i % 5 == 0 : i % 4 == 0;
            var tk = HeliUI.ImgC(root, "T", cx + Mathf.Sin(ang) * (r - (big ? 5 : 3)), cy - Mathf.Cos(ang) * (r - (big ? 5 : 3)), 1.6f, big ? 9 : 5, HeliUI.Solid, HeliUI.White);
            tk.rectTransform.localRotation = Quaternion.Euler(0, 0, -frac * sweep);
        }
        int numbers = altimeter ? 10 : 9;              // 0..9 (hundreds of feet) / 0..160 kt
        for (int i = 0; i < numbers; i++)
        {
            float frac = altimeter ? i / 10f : i * 20f / 180f;
            float ang = frac * sweep * Mathf.Deg2Rad;
            string s = altimeter ? i.ToString() : (i * 20).ToString();
            var l = HeliUI.Label(root, "N", 0, 0, 26, 14, s, 10, HeliUI.White, TextAnchor.MiddleCenter, false, FontStyle.Bold);
            l.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            l.rectTransform.anchoredPosition = new Vector2(cx + Mathf.Sin(ang) * (r - 17), -cy + Mathf.Cos(ang) * (r - 17));
        }
        HeliUI.Label(root, "Unit", cx - 20, cy + r * 0.35f, 40, 12, altimeter ? "ALT" : "KNOTS", 8, HeliUI.Dim, TextAnchor.MiddleCenter);
        Text window = altimeter ? HeliUI.Label(root, "Win", cx - 18, cy - r * 0.5f, 36, 14, "", 10, HeliUI.White, TextAnchor.MiddleCenter, true) : null;
        var needle = HeliUI.Rect(root, "Needle", 0, 0, 3, r * 0.92f);
        needle.pivot = new Vector2(0.5f, 0.08f);
        needle.anchoredPosition = new Vector2(cx, -cy);
        var needleImg = needle.gameObject.AddComponent<Image>();
        needleImg.sprite = HeliUI.Solid;
        needleImg.raycastTarget = false;
        HeliUI.Isolate(needle.gameObject);
        HeliUI.ImgC(root, "Hub", cx, cy, 7, 7, HeliUI.Circle, new Color(0.3f, 0.3f, 0.32f, 1f));
        frameUpdates.Add(() =>
        {
            float a = altimeter ? Mathf.Repeat(av.AltitudeFt, 1000f) / 1000f * 360f
                                : Mathf.Clamp(av.AirspeedKt, 0f, 180f) / 180f * 315f;
            needle.localRotation = Quaternion.Euler(0, 0, -a);
        });
        if (altimeter) textUpdates.Add(() => HeliUI.Set(window, Mathf.FloorToInt(Mathf.Max(0f, av.AltitudeFt) / 1000f).ToString("00")));
    }

    // =====================================================================================  compass, annunciators, master warning

    void BuildCompass()
    {
        HeliUI.Img(root, "Bg", 0, 0, W, H, HeliUI.Solid, new Color(0.01f, 0.01f, 0.012f, 1f));
        var area = Masked(root, "Card", 4, 4, W - 8, H - 8, new Color(0.08f, 0.08f, 0.07f, 1f));
        var tape = MakeTape(area, 7, 10f, 3.5f, true, 13, CompassLabel, v => Mathf.RoundToInt(Mathf.Repeat(v, 360f)) % 30 == 0, false);
        HeliUI.Img(root, "Lubber", W * 0.5f - 1, 2, 2, H - 4, HeliUI.Solid, HeliUI.Red);
        frameUpdates.Add(() => tape.Set(av.HeadingDeg));
    }

    void BuildAnnunciators()
    {
        HeliUI.Img(root, "Bg", 0, 0, W, H, HeliUI.Solid, new Color(0.01f, 0.01f, 0.012f, 1f));
        string[] names = { "ENG 1 OUT", "ENG 2 OUT", "XMSN OIL", "FUEL LOW", "GEN 1", "GEN 2", "FLOATS ARM", "SAT LINK" };
        int cols = 4, rows = 2;
        float cw = (W - 4) / cols, ch = (H - 4) / rows;
        var lamps = new Image[names.Length];
        var texts = new Text[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            float x = 2 + (i % cols) * cw, y = 2 + (i / cols) * ch;
            lamps[i] = HeliUI.Img(root, names[i], x + 1.5f, y + 1.5f, cw - 3, ch - 3, HeliUI.Rounded, new Color(0.05f, 0.05f, 0.05f, 1f));
            texts[i] = HeliUI.Label(root, "T", x, y, cw, ch, names[i], 11, new Color(0.25f, 0.25f, 0.25f, 1f), TextAnchor.MiddleCenter, false, FontStyle.Bold);
        }
        textUpdates.Add(() =>
        {
            for (int i = 0; i < names.Length; i++)
            {
                Color lit = Color.clear;
                if (i == 3 && av.LowFuel) lit = HeliUI.Amber;
                if (i >= 6) lit = HeliUI.Green;
                bool on = lit.a > 0f;
                HeliUI.Set(lamps[i], on ? new Color(lit.r * 0.25f, lit.g * 0.25f, lit.b * 0.25f, 1f) : new Color(0.05f, 0.05f, 0.05f, 1f));
                HeliUI.Set(texts[i], on ? lit : new Color(0.25f, 0.25f, 0.25f, 1f));
            }
        });
    }

    void BuildMasterWarning()
    {
        float bw = W * 0.5f - 3;
        var warn = HeliUI.Img(root, "Warning", 0, 0, bw, H, HeliUI.Rounded, new Color(0.18f, 0.03f, 0.03f, 1f));
        var warnT = HeliUI.Label(root, "WT", 0, 0, bw, H, "MASTER\nWARNING", 11, new Color(0.45f, 0.12f, 0.1f, 1f), TextAnchor.MiddleCenter, false, FontStyle.Bold);
        var caut = HeliUI.Img(root, "Caution", W - bw, 0, bw, H, HeliUI.Rounded, new Color(0.16f, 0.11f, 0.02f, 1f));
        var cautT = HeliUI.Label(root, "CT", W - bw, 0, bw, H, "MASTER\nCAUTION", 11, new Color(0.45f, 0.32f, 0.08f, 1f), TextAnchor.MiddleCenter, false, FontStyle.Bold);
        warnT.lineSpacing = cautT.lineSpacing = 0.9f;
        textUpdates.Add(() =>
        {
            bool blink = av.MasterCaution && (!Application.isPlaying || Mathf.Repeat(Time.time, 1f) < 0.6f);
            HeliUI.Set(caut, blink ? new Color(0.9f, 0.6f, 0.1f, 1f) : new Color(0.16f, 0.11f, 0.02f, 1f));
            HeliUI.Set(cautT, blink ? Color.black : new Color(0.45f, 0.32f, 0.08f, 1f));
            HeliUI.Set(warn, new Color(0.18f, 0.03f, 0.03f, 1f));
        });
    }

    // =====================================================================================  radios, mission computer, laptop

    void BuildReadout()
    {
        HeliUI.Img(root, "Bg", 0, 0, W, H, HeliUI.Solid, new Color(0.01f, 0.03f, 0.03f, 1f));
        float th = Mathf.Min(16f, H * 0.3f);
        HeliUI.Label(root, "Title", 6, 1, W - 12, th, title, Mathf.RoundToInt(th * 0.72f), HeliUI.Dim, TextAnchor.MiddleLeft, true, FontStyle.Bold);
        string[] lines = (text ?? "").Split('\n');
        float lh = (H - th - 4) / Mathf.Max(1, lines.Length);
        int fs = Mathf.Clamp(Mathf.RoundToInt(lh * 0.72f), 8, 30);
        for (int i = 0; i < lines.Length; i++)
        {
            string s = lines[i];
            Color c = LineColour(ref s);
            if (c == HeliUI.White) c = HeliUI.Green;
            HeliUI.Label(root, "L" + i, 6, th + 2 + i * lh, W - 12, lh, s, fs, c, TextAnchor.MiddleLeft, true, FontStyle.Bold);
        }
    }

    void BuildCdu()
    {
        HeliUI.Img(root, "Bg", 0, 0, W, H, HeliUI.Solid, new Color(0.06f, 0.07f, 0.08f, 1f));
        float sh = H * 0.48f;
        HeliUI.Img(root, "Screen", 8, 8, W - 16, sh, HeliUI.Solid, HeliUI.ScreenBg);
        HeliUI.Label(root, "Title", 14, 10, W - 28, 20, title, 14, HeliUI.Cyan, TextAnchor.MiddleCenter, true, FontStyle.Bold);
        string[] lines = (text ?? "").Split('\n');
        float lh = (sh - 30) / Mathf.Max(4, lines.Length);
        for (int i = 0; i < lines.Length; i++)
        {
            string s = lines[i];
            Color c = LineColour(ref s);
            HeliUI.Label(root, "L" + i, 14, 30 + i * lh, W - 28, lh, s, 12, c, TextAnchor.MiddleLeft, true);
        }
        // keypad
        string keys = "ABCDEFG123HIJKLMN456OPQRSTU789VWXYZ/-.0+";
        int cols = 10, rows = 4;
        float kx = 8, ky = sh + 16, kw = (W - 16) / cols, kh = (H - ky - 8) / rows;
        for (int i = 0; i < keys.Length && i < cols * rows; i++)
        {
            float x = kx + (i % cols) * kw, y = ky + (i / cols) * kh;
            HeliUI.Img(root, "K", x + 1.5f, y + 1.5f, kw - 3, kh - 3, HeliUI.Rounded, new Color(0.16f, 0.17f, 0.19f, 1f));
            HeliUI.Label(root, "KT", x, y, kw, kh, keys[i].ToString(), 10, HeliUI.Placard, TextAnchor.MiddleCenter, false, FontStyle.Bold);
        }
    }

    void BuildSurvey()
    {
        Frame("MULTIBEAM SURVEY PLAN · SITE A", HeliUI.Cyan);
        // bathymetry heat-map made of small cells
        int cols = 26, rows = 13;
        float gx = 8, gy = 36, gw = W * 0.68f, gh = H - gy - 10;
        float cw = gw / cols, ch = gh / rows;
        for (int y = 0; y < rows; y++)
        for (int x = 0; x < cols; x++)
        {
            float u = x / (cols - 1f), v = y / (rows - 1f);
            float depth = Mathf.Clamp01(0.25f + 0.55f * u + 0.12f * Mathf.Sin(u * 7f + v * 3f) + 0.08f * Mathf.Cos(v * 9f - u * 4f));
            Color c = Color.Lerp(new Color(0.2f, 0.85f, 0.75f), new Color(0.05f, 0.08f, 0.45f), depth);
            HeliUI.Img(root, "c", gx + x * cw, gy + y * ch, cw + 0.4f, ch + 0.4f, HeliUI.Solid, c);
        }
        // survey lines
        for (int i = 0; i < 5; i++)
            HeliUI.Img(root, "Line", gx + gw * (0.45f + i * 0.1f), gy + 6, 1.5f, gh - 12, HeliUI.Solid, new Color(1f, 1f, 1f, 0.7f));
        HeliUI.ImgC(root, "Site", gx + gw * 0.78f, gy + gh * 0.55f, 10, 10, HeliUI.Solid, HeliUI.Amber).rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
        HeliUI.Label(root, "Info", gx + gw + 10, gy, W - gw - 24, gh,
            "<color=#8CA3BD>DEPTH</color>\n4,012 M\n\n<color=#8CA3BD>LINES</color>\n5 × 2.0 KM\n\n<color=#8CA3BD>SPEED</color>\n4 KT\n\n<color=#4DEB73>PLAN READY</color>",
            12, HeliUI.White, TextAnchor.UpperLeft, true);
    }
}
