using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// NAVIGATION &amp; COMPASS (centre, upper).
///   LIVE: compass tape (N, E, S, W, heading-up), heading in degrees, speed (knots and m/s), pitch, position.
///   ROUTE: an exploration route of waypoints. Fill "Waypoints" with your own points (Transforms) to make it real;
///   left empty, a SIMULATED survey loop is laid out around where the dive starts (marked "SIM ROUTE").
///   The next waypoint's direction is shown as a marker on the compass tape, with distance and turn advice.
/// </summary>
public class NavigationPanel : CockpitPanel
{
    [Header("Exploration route")]
    [Tooltip("Your own route (in order). Empty = a simulated survey loop around the starting point.")]
    public Transform[] waypoints;
    [Tooltip("Simulated loop: distance of its corners from the start (m).")]
    public float simulatedLoopSize = 400f;
    [Tooltip("A waypoint counts as reached within this distance (m, sideways).")]
    public float arriveDistance = 40f;
    [Tooltip("Degrees of heading shown across the compass tape.")]
    public float tapeSpan = 120f;

    /// <summary>The current objective, for the Mission Status panel.</summary>
    public static string CurrentObjective { get; private set; } = "";

    // Read-outs of the route (used by the GLB dashboard's Navigation screen).
    public bool HasRoute => route.Count > 0;
    public Vector3 NextWaypoint => route.Count > 0 ? route[Mathf.Clamp(routeIndex, 0, route.Count - 1)] : Vector3.zero;
    public int WaypointNumber => routeIndex + 1;
    public int WaypointCount => route.Count;
    public bool SimulatedRoute => waypoints == null || waypoints.Length == 0;

    protected override Source DataSource => waypoints != null && waypoints.Length > 0 ? Source.Live : Source.LiveAndSimulated;

    Text headingText, cardinalText, speedText, knotsText, posText, pitchText, wpText, wpDistText, turnText, routeTag;
    RectTransform tape, wpMarker;
    readonly List<RectTransform> tapeItems = new List<RectTransform>();
    readonly List<float> tapeAngles = new List<float>();
    float tapeW, tapeH;
    readonly List<Vector3> route = new List<Vector3>();
    int routeIndex;
    bool routeMade;

    void Reset() { title = "Navigation"; size = new Vector2(0.34f, 0.15f); refreshInterval = 0.05f; }

    protected override void Build()
    {
        // compass tape
        tapeW = W - Pad * 2f; tapeH = 64f;
        var well = CockpitUI.Img(content, "Compass Well", Pad, 6, tapeW, tapeH, CockpitUI.Rounded, CockpitUI.Inset);
        tape = CockpitUI.Rect(well.transform, "Tape", 0, 0, tapeW, tapeH);
        tape.gameObject.AddComponent<RectMask2D>();
        CockpitUI.Isolate(tape.gameObject);
        for (int a = 0; a < 360; a += 10)
        {
            bool major = a % 30 == 0;
            string label = a % 90 == 0 ? (a == 0 ? "N" : a == 90 ? "E" : a == 180 ? "S" : "W") : major ? (a / 10).ToString("00") : null;
            var item = CockpitUI.Rect(tape, "Tick " + a, 0, 0, 60, tapeH);
            CockpitUI.Img(item, "Line", 29, tapeH - (major ? 22 : 12), 2, major ? 22 : 12, CockpitUI.White, major ? CockpitUI.Dim : CockpitUI.Faint);
            if (label != null)
                CockpitUI.Label(item, "Label", 0, 4, 60, 30, label, a % 90 == 0 ? 26 : 18, a % 90 == 0 ? CockpitUI.Cyan : CockpitUI.Dim,
                                TextAnchor.MiddleCenter, a % 90 != 0, a % 90 == 0 ? FontStyle.Bold : FontStyle.Normal);
            tapeItems.Add(item); tapeAngles.Add(a);
        }
        wpMarker = CockpitUI.Img(tape, "Waypoint Marker", 0, 0, 18, 18, CockpitUI.Circle, CockpitUI.Warn).rectTransform;
        // lubber line (the bow)
        CockpitUI.Img(well.transform, "Lubber", tapeW * 0.5f - 1.5f, 0, 3, tapeH, CockpitUI.White, CockpitUI.Ok);

        // heading and speed
        float y = tapeH + 14f;
        headingText = CockpitUI.Label(content, "Heading", Pad, y, 220, 56, "000°", 48, CockpitUI.Text, TextAnchor.MiddleLeft, true);
        cardinalText = CockpitUI.Label(content, "Cardinal", Pad + 160, y + 4, 80, 50, "N", 26, CockpitUI.Cyan, TextAnchor.MiddleLeft, false, FontStyle.Bold);
        CockpitUI.Label(content, "Speed Label", Pad + 250, y, 140, 20, "SPEED", 15, CockpitUI.Dim);
        knotsText = CockpitUI.Label(content, "Knots", Pad + 250, y + 18, 160, 40, "", 30, CockpitUI.Text, TextAnchor.MiddleLeft, true);
        speedText = CockpitUI.Label(content, "Speed m/s", Pad + 250, y + 50, 160, 20, "", 15, CockpitUI.Dim, TextAnchor.MiddleLeft, true);
        pitchText = CockpitUI.Label(content, "Pitch", Pad, y + 56, 230, 20, "", 15, CockpitUI.Dim, TextAnchor.MiddleLeft, true);

        // route
        float rx = Pad + 430f, rw = W - rx - Pad;
        CockpitUI.Img(content, "Route Well", rx, y, rw, 84, CockpitUI.Rounded, CockpitUI.Inset);
        routeTag = CockpitUI.Label(content, "Route Tag", rx + 10, y + 2, rw - 20, 20, "ROUTE", 15, CockpitUI.Dim);
        wpText = CockpitUI.Label(content, "Waypoint", rx + 10, y + 22, rw - 20, 26, "", 21, CockpitUI.Warn, TextAnchor.MiddleLeft, true);
        wpDistText = CockpitUI.Label(content, "Waypoint Distance", rx + 10, y + 46, rw - 20, 20, "", 16, CockpitUI.Text, TextAnchor.MiddleLeft, true);
        turnText = CockpitUI.Label(content, "Turn", rx + 10, y + 64, rw - 20, 20, "", 15, CockpitUI.Cyan);
        posText = CockpitUI.Label(content, "Position", Pad, H - 26, W - Pad * 2f, 22, "", 15, CockpitUI.Dim, TextAnchor.MiddleLeft, true);
    }

    void MakeRoute()
    {
        routeMade = true;
        route.Clear();
        if (waypoints != null && waypoints.Length > 0)
        {
            foreach (Transform t in waypoints) if (t != null) route.Add(t.position);
            return;
        }
        // simulated survey loop: a square around the start, at the starting depth
        Vector3 s = T.Position;
        float k = simulatedLoopSize;
        route.Add(s + new Vector3(0, 0, k));
        route.Add(s + new Vector3(k, 0, k));
        route.Add(s + new Vector3(k, 0, -k));
        route.Add(s + new Vector3(-k, 0, -k));
        route.Add(s + new Vector3(-k, 0, k));
    }

    protected override void Tick()
    {
        if (T == null || tape == null) return;
        // the tape slides smoothly with the heading (cheap: ~36 positions)
        float h = T.Heading, pxPerDeg = tapeW / tapeSpan;
        for (int i = 0; i < tapeItems.Count; i++)
        {
            float d = Mathf.DeltaAngle(h, tapeAngles[i]);
            bool on = Mathf.Abs(d) < tapeSpan * 0.5f + 8f;
            if (tapeItems[i].gameObject.activeSelf != on) tapeItems[i].gameObject.SetActive(on);
            if (on) tapeItems[i].anchoredPosition = new Vector2(tapeW * 0.5f + d * pxPerDeg - 30f, 0f);
        }
    }

    protected override void Refresh()
    {
        if (T == null) return;
        if (!routeMade && T.Position != Vector3.zero) MakeRoute();

        CockpitUI.Set(headingText, F0(Mathf.Repeat(T.Heading, 360f)).PadLeft(3, '0') + "°");
        CockpitUI.Set(cardinalText, CockpitUI.Compass(T.Heading));
        CockpitUI.Set(knotsText, F1(CockpitTelemetry.Knots(Mathf.Abs(T.ForwardSpeed))) + "<size=18> kn</size>");
        CockpitUI.Set(speedText, F1(T.Speed) + " m/s " + (T.ForwardSpeed < -0.1f ? "ASTERN" : "AHEAD"));
        CockpitUI.Set(pitchText, "PITCH " + F0(T.Pitch) + "°   ROLL " + F0(T.Roll) + "°");
        CockpitUI.Set(posText, "POS  E " + F1(T.Position.x) + "   N " + F1(T.Position.z) + "   ALT " + F1(T.Position.y) + " (scene m)");

        if (route.Count == 0) { CockpitUI.Set(wpText, "NO ROUTE"); wpMarker.gameObject.SetActive(false); CurrentObjective = "Free exploration"; return; }
        Vector3 to = route[routeIndex] - T.Position;
        Vector3 flat = new Vector3(to.x, 0f, to.z);
        if (flat.magnitude < arriveDistance) { routeIndex = (routeIndex + 1) % route.Count; to = route[routeIndex] - T.Position; flat = new Vector3(to.x, 0f, to.z); }
        float bearing = Mathf.Repeat(Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg, 360f);
        float turn = Mathf.DeltaAngle(T.Heading, bearing);
        bool sim = waypoints == null || waypoints.Length == 0;
        CockpitUI.Set(routeTag, sim ? "SIM ROUTE · SURVEY LOOP" : "EXPLORATION ROUTE", sim ? CockpitUI.SimTag : CockpitUI.Dim);
        CockpitUI.Set(wpText, $"WP {routeIndex + 1}/{route.Count}  BRG {F0(bearing).PadLeft(3, '0')}°");
        float spd = Mathf.Max(0.1f, Mathf.Abs(T.ForwardSpeed));
        CockpitUI.Set(wpDistText, $"{CockpitUI.Thousands(flat.magnitude)} m   ETA {CockpitUI.Clock(flat.magnitude / spd)}");
        CockpitUI.Set(turnText, Mathf.Abs(turn) < 5f ? "ON COURSE" : (turn > 0 ? "TURN STARBOARD " : "TURN PORT ") + F0(Mathf.Abs(turn)) + "°",
                      Mathf.Abs(turn) < 5f ? CockpitUI.Ok : CockpitUI.Cyan);
        CurrentObjective = $"Survey waypoint {routeIndex + 1}/{route.Count} — {CockpitUI.Thousands(flat.magnitude)} m, bearing {F0(bearing)}°";

        // marker on the tape (pinned to the edge when it's behind)
        float d = Mathf.Clamp(turn, -tapeSpan * 0.5f, tapeSpan * 0.5f);
        wpMarker.gameObject.SetActive(true);
        wpMarker.anchoredPosition = new Vector2(tapeW * 0.5f + d * tapeW / tapeSpan - 9f, -(tapeH - 22f));
    }
}
