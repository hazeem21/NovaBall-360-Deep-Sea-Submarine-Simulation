using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// NAVIGATION screen (GLB "Navigation_Screen", left of centre). LIVE:
///   - a heading-up COMPASS TAPE that slides with the real heading (N / E / S / W, 10° ticks), the heading in big
///     numbers and the compass point (e.g. WSW);
///   - the next ROUTE waypoint as an amber marker on the tape, its bearing, distance, ETA and turn advice. The route
///     is the dashboard's NavigationPanel route: your own waypoints, or a clearly marked SIM survey loop;
///   - speed (knots and m/s), pitch and roll, and the position (east / north of the world origin, depth).
/// The tape lives on its own small canvas, so the numbers aren't redrawn every frame.
/// </summary>
public class NavigationScreen : CockpitScreen
{
    [Header("Compass tape")]
    [Tooltip("Degrees of heading shown across the tape.")]
    [Range(60f, 180f)] public float tapeSpan = 100f;
    [Tooltip("Within this many degrees of the waypoint's bearing counts as ON COURSE.")]
    public float onCourseTolerance = 5f;

    protected override Source DataSource => Source.Live;

    RectTransform tape, wpMarker;
    readonly List<RectTransform> items = new List<RectTransform>();
    readonly List<float> angles = new List<float>();
    readonly List<float> halfWidths = new List<float>();
    float tapeW, tapeH, shownHeading = -999f, wpRelative = 999f;
    Text heading, cardinal, speed, speedMs, attitude, routeTag, wpLine, distLine, turnLine, position;

    void Reset() { title = "Navigation"; refreshInterval = 0.2f; }

    protected override void Build()
    {
        // compass tape on its own canvas (it moves every frame)
        tapeW = W - 2f * Pad; tapeH = 66f;
        float tapeY = 4f;
        CockpitUI.Img(content, "Tape Well", Pad, tapeY, tapeW, tapeH, CockpitUI.Rounded, CockpitUI.Inset);
        tape = surface.MakeOverlay("Compass Tape (own canvas)", Pad, Strip + 2f + tapeY, tapeW, tapeH);
        tape.gameObject.AddComponent<RectMask2D>();
        for (int a = 0; a < 360; a += 5)
        {
            bool major = a % 30 == 0, mid = a % 10 == 0;
            float h = major ? 18f : mid ? 12f : 7f;
            Image tick = CockpitUI.Img(tape, "Tick " + a, 0, 0, major ? 3f : 2f, h, CockpitUI.White, major ? CockpitUI.Text : CockpitUI.Dim);
            Add(tick.rectTransform, a, major ? 1.5f : 1f);
            if (!major) continue;
            string s = a == 0 ? "N" : a == 90 ? "E" : a == 180 ? "S" : a == 270 ? "W" : (a / 10).ToString();
            bool cardinalPoint = a % 90 == 0;
            Text t = CockpitUI.Label(tape, "Label " + a, 0, 22, 60, 26, s, cardinalPoint ? 22 : 17,
                                     a == 0 ? CockpitUI.Warn : cardinalPoint ? CockpitUI.Cyan : CockpitUI.Text, TextAnchor.MiddleCenter, false, FontStyle.Bold);
            Add(t.rectTransform, a, 30f);
        }
        wpMarker = Diamond(tape, "Waypoint", 16f, CockpitUI.Warn);
        // lubber line (the bow) - fixed in the centre
        CockpitUI.Img(tape, "Lubber", tapeW * 0.5f - 1.5f, 0, 3, tapeH, CockpitUI.White, new Color(CockpitUI.Cyan.r, CockpitUI.Cyan.g, CockpitUI.Cyan.b, 0.9f));

        // heading read-out under the tape
        float y = tapeY + tapeH + 2f;
        heading = CockpitUI.Label(content, "Heading", W * 0.5f - 100, y, 130, 46, "---°", 40, CockpitUI.Text, TextAnchor.MiddleRight, true, FontStyle.Bold);
        cardinal = CockpitUI.Label(content, "Cardinal", W * 0.5f + 36, y + 4, 90, 42, "", 22, CockpitUI.Cyan, TextAnchor.MiddleLeft, false, FontStyle.Bold);

        // speed / attitude (left), route (right) - sized from the space that is left, so nothing overlaps
        y += 50f;
        float bottom = H - 30f, rows = bottom - y - 4f;
        float colW = W * 0.36f;
        CockpitUI.Img(content, "Divider", Pad, y - 3f, W - 2 * Pad, 1, CockpitUI.White, CockpitUI.Faint);
        CockpitUI.Label(content, "Speed Label", Pad, y, colW, 18, "SPEED", 14, CockpitUI.Dim, TextAnchor.MiddleLeft, false, FontStyle.Bold);
        speed = CockpitUI.Label(content, "Speed", Pad, y + 18, colW, 38, "", 32, CockpitUI.Text, TextAnchor.MiddleLeft, true, FontStyle.Bold);
        speedMs = CockpitUI.Label(content, "Speed m/s", Pad, y + 58, colW, 20, "", 15, CockpitUI.Dim, TextAnchor.MiddleLeft, true);
        attitude = CockpitUI.Label(content, "Attitude", Pad, y + 80, colW, 20, "", 15, CockpitUI.Dim, TextAnchor.MiddleLeft, true);

        float rx = Pad + colW + 8f, rw = W - rx - Pad, rh = Mathf.Max(96f, rows);
        CockpitUI.Img(content, "Route Well", rx, y, rw, rh, CockpitUI.Rounded, new Color(0.02f, 0.045f, 0.075f, 0.95f));
        float step = (rh - 8f) / 4f;
        routeTag = CockpitUI.Label(content, "Route Tag", rx + 10, y + 4, rw - 20, step, "ROUTE", 14, CockpitUI.Dim, TextAnchor.MiddleLeft, false, FontStyle.Bold);
        wpLine = CockpitUI.Label(content, "Waypoint", rx + 10, y + 4 + step, rw - 20, step, "", 20, CockpitUI.Warn, TextAnchor.MiddleLeft, true, FontStyle.Bold);
        distLine = CockpitUI.Label(content, "Distance", rx + 10, y + 4 + step * 2f, rw - 20, step, "", 16, CockpitUI.Text, TextAnchor.MiddleLeft, true);
        turnLine = CockpitUI.Label(content, "Turn", rx + 10, y + 4 + step * 3f, rw - 20, step, "", 18, CockpitUI.Cyan, TextAnchor.MiddleLeft, false, FontStyle.Bold);

        position = CockpitUI.Label(content, "Position", Pad, H - 26, W - 2 * Pad, 22, "", 14, CockpitUI.Dim, TextAnchor.MiddleCenter, true);
    }

    void Add(RectTransform rt, float angle, float halfWidth)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        items.Add(rt); angles.Add(angle); halfWidths.Add(halfWidth);
    }

    protected override void Tick()
    {
        if (T == null || tape == null) return;
        float h = T.Heading;
        if (Mathf.Abs(Mathf.DeltaAngle(h, shownHeading)) < 0.05f) return;   // nothing moved: don't touch the canvas
        shownHeading = h;
        float pxPerDeg = tapeW / tapeSpan, half = tapeSpan * 0.5f + 6f;
        for (int i = 0; i < items.Count; i++)
        {
            float d = Mathf.DeltaAngle(h, angles[i]);
            bool on = Mathf.Abs(d) < half;
            if (items[i].gameObject.activeSelf != on) items[i].gameObject.SetActive(on);
            if (on) items[i].anchoredPosition = new Vector2(tapeW * 0.5f + d * pxPerDeg, items[i].anchoredPosition.y);
        }
        PlaceWaypoint();
    }

    void PlaceWaypoint()
    {
        if (wpMarker == null) return;
        bool show = wpRelative < 900f;
        if (wpMarker.gameObject.activeSelf != show) wpMarker.gameObject.SetActive(show);
        if (!show) return;
        float lim = tapeSpan * 0.5f - 2f;
        float d = Mathf.Clamp(wpRelative, -lim, lim);
        wpMarker.anchoredPosition = new Vector2(tapeW * 0.5f + d * tapeW / tapeSpan, -(tapeH - 10f));
    }

    protected override void Refresh()
    {
        if (T == null) { CockpitUI.Set(heading, "---°"); return; }
        CockpitUI.Set(heading, F0(Mathf.Repeat(Mathf.Round(T.Heading), 360f)).PadLeft(3, '0') + "°");
        CockpitUI.Set(cardinal, Compass16(T.Heading));

        float fwd = T.ForwardSpeed;
        CockpitUI.Set(speed, F1(CockpitTelemetry.Knots(Mathf.Abs(fwd))) + "<size=18> kn</size>" + (fwd < -0.05f ? "<size=15> AST</size>" : ""));
        CockpitUI.Set(speedMs, F1(T.Speed) + " m/s  ·  V " + (T.VerticalSpeed >= 0f ? "+" : "") + F1(T.VerticalSpeed));
        CockpitUI.Set(attitude, $"PITCH {Signed(T.Pitch)}°  ROLL {Signed(T.Roll)}°");

        Vector3 o = AbyssalGarden.Layout.Origin;
        CockpitUI.Set(position, $"E {Signed(T.Position.x - o.x)}   N {Signed(T.Position.z - o.z)}   DEPTH {CockpitUI.Thousands(T.Depth)} m");

        // route
        NavigationPanel nav = CockpitData.Navigation;
        if (nav == null || !nav.HasRoute)
        {
            wpRelative = 999f;
            CockpitUI.Set(routeTag, "ROUTE", CockpitUI.Dim);
            CockpitUI.Set(wpLine, nav == null ? "NO NAV COMPUTER" : "NO ROUTE", CockpitUI.Dim);
            CockpitUI.Set(distLine, nav == null ? "Route needs the NavigationPanel" : "Free exploration");
            CockpitUI.Set(turnLine, "");
        }
        else
        {
            Vector3 to = nav.NextWaypoint - T.Position;
            to.y = 0f;
            float bearing = Mathf.Repeat(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, 360f);
            wpRelative = Mathf.DeltaAngle(T.Heading, bearing);
            CockpitUI.Set(routeTag, nav.SimulatedRoute ? "SIM ROUTE · SURVEY LOOP" : "EXPLORATION ROUTE", nav.SimulatedRoute ? CockpitUI.SimTag : CockpitUI.Dim);
            CockpitUI.Set(wpLine, $"WP {nav.WaypointNumber}/{nav.WaypointCount}  BRG {F0(bearing).PadLeft(3, '0')}°", CockpitUI.Warn);
            float dist = to.magnitude, spd = Mathf.Abs(fwd);
            CockpitUI.Set(distLine, $"{CockpitUI.Thousands(dist)} m   ETA " + (spd > 0.2f ? CockpitUI.Clock(dist / spd) : "--:--:--"));
            if (Mathf.Abs(wpRelative) <= onCourseTolerance) CockpitUI.Set(turnLine, "ON COURSE", CockpitUI.Ok);
            else CockpitUI.Set(turnLine, (wpRelative > 0f ? "TURN RIGHT " : "TURN LEFT ") + F0(Mathf.Abs(wpRelative)) + "°", CockpitUI.Cyan);
        }
        PlaceWaypoint();
    }

    static string Signed(float v) => (v >= 0f ? "+" : "−") + F0(Mathf.Abs(v));

    static string Compass16(float heading)
    {
        string[] n = { "N", "NNE", "NE", "ENE", "E", "ESE", "SE", "SSE", "S", "SSW", "SW", "WSW", "W", "WNW", "NW", "NNW" };
        return n[Mathf.RoundToInt(Mathf.Repeat(heading, 360f) / 22.5f) % 16];
    }
}
