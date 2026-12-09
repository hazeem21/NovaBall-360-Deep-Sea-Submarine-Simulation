using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A small cockpit monitor (left of the dashboard, mirroring the sonar screen): hull integrity with a bar,
/// the sonar contact / megalodon distance, the ocean zone and depth, and the most serious cockpit warning with a
/// blinking lamp. Built at runtime with the shared CockpitUI look. Move it with Panel Offset (relative to the eye).
/// </summary>
[RequireComponent(typeof(HullIntegrity))]
public class HullIntegrityDisplay : MonoBehaviour
{
    [Tooltip("The pilot's eye (empty = the child named Pilot_Eye_Position).")]
    public Transform pilotEye;
    [Tooltip("Where the monitor sits relative to the eye (x right, y up, z forward). The sonar screen is at (0.346, -0.697, 0.759).")]
    public Vector3 panelOffset = new Vector3(-0.346f, -0.697f, 0.759f);
    [Tooltip("Width and height of the monitor (in the submarine model's units).")]
    public Vector2 panelSize = new Vector2(0.25f, 0.15f);
    [Tooltip("Don't build this monitor when the cockpit dashboard (its Hull Integrity panel) is in the scene - the dashboard already shows the hull, sonar and warnings.")]
    public bool hideIfDashboardPresent = true;

    HullIntegrity hull;
    bool decided;
    SubmarineMotionState hub;
    Text hullValue, hullState, contact, zoneLine, alertLine;
    Image hullFill, lamp;
    readonly List<CockpitAlerts.Entry> alerts = new List<CockpitAlerts.Entry>();
    int alertVersion = -1;
    float nextText;

    void Start()
    {
        hull = GetComponent<HullIntegrity>();
        hub = GetComponent<SubmarineMotionState>();
        if (pilotEye == null)
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
                if (t.name == "Pilot_Eye_Position") { pilotEye = t; break; }
    }

    void Build()
    {
        Transform parent = pilotEye != null ? pilotEye.parent : transform;
        Vector3 eyeLocal = pilotEye != null ? pilotEye.localPosition : Vector3.zero;
        var panel = new GameObject("Hull Monitor (made by HullIntegrityDisplay)").transform;
        panel.SetParent(parent, false);
        panel.localPosition = eyeLocal + panelOffset;
        panel.localRotation = Quaternion.LookRotation(panel.localPosition - eyeLocal, Vector3.up);   // faces the eye

        CockpitUI.WorldCanvas(panel, panelSize, out RectTransform root);
        float W = panelSize.x * CockpitUI.PixelsPerUnit, H = panelSize.y * CockpitUI.PixelsPerUnit;
        CockpitUI.Img(root, "Background", 0, 0, W, H, CockpitUI.Rounded, CockpitUI.Background);
        CockpitUI.Img(root, "Border", 0, 0, W, H, CockpitUI.Outline, CockpitUI.Border);
        CockpitUI.Img(root, "Header", 6, 6, W - 12, 34, CockpitUI.Rounded, CockpitUI.HeaderBg);
        CockpitUI.Label(root, "Title", 18, 6, W - 80, 34, "HULL  /  THREAT", 20, CockpitUI.Cyan, TextAnchor.MiddleLeft, false, FontStyle.Bold);
        lamp = CockpitUI.Lamp(root, "Lamp", W - 40, 14, 18, CockpitUI.Ok);

        float pad = 18, y = 50;
        CockpitUI.Label(root, "HullLabel", pad, y, 120, 30, "HULL", 18, CockpitUI.Dim);
        hullValue = CockpitUI.Label(root, "HullValue", pad, y, W - 2 * pad, 30, "100 %", 28, CockpitUI.Text, TextAnchor.MiddleRight, true, FontStyle.Bold);
        y += 36;
        CockpitUI.Bar(root, "HullBar", pad, y, W - 2 * pad, 16, out hullFill);
        y += 22;
        hullState = CockpitUI.Label(root, "HullState", pad, y, W - 2 * pad, 24, "NOMINAL", 16, CockpitUI.Ok);
        y += 30;
        contact = CockpitUI.Label(root, "Contact", pad, y, W - 2 * pad, 26, "SONAR  CLEAR", 17, CockpitUI.Text, TextAnchor.MiddleLeft, true);
        y += 28;
        zoneLine = CockpitUI.Label(root, "Zone", pad, y, W - 2 * pad, 24, "", 15, CockpitUI.Dim, TextAnchor.MiddleLeft, true);
        alertLine = CockpitUI.Label(root, "Alert", pad, H - 34, W - 2 * pad, 26, "", 16, CockpitUI.Warn, TextAnchor.MiddleLeft, false, FontStyle.Bold);
    }

    void Update()
    {
        if (!decided)
        {
            // Decided on the first frame, after HullIntegrity has looked for the dashboard panel.
            decided = true;
            if (hideIfDashboardPresent && hull.DashboardPanelFound)
            {
                Debug.Log("[HullIntegrityDisplay] The cockpit dashboard shows the hull: this small monitor is not needed.");
                enabled = false;
                return;
            }
            Build();
        }
        if (hullFill == null) return;
        float v = hull.Integrity01;
        Color c = v < hull.criticalBelow01 ? CockpitUI.Critical : v < hull.warningBelow01 ? CockpitUI.Warn : CockpitUI.Ok;
        CockpitUI.SetBar(hullFill, v, c);

        // The lamp blinks with the most serious alert.
        AlertLevel top = CockpitAlerts.Highest;
        bool blink = top >= AlertLevel.Warning && Mathf.Repeat(Time.time * (top >= AlertLevel.Critical ? 2f : 1f), 1f) < 0.5f;
        CockpitUI.Set(lamp, top >= AlertLevel.Warning ? (blink ? CockpitUI.ForLevel(top) : CockpitUI.Inset) : CockpitUI.Ok);

        if (Time.time < nextText) return;   // text 5 times a second is plenty
        nextText = Time.time + 0.2f;
        CockpitUI.Set(hullValue, Mathf.RoundToInt(hull.integrity) + " %", c);
        CockpitUI.Set(hullState, v < hull.criticalBelow01 ? "CRITICAL - BREACH RISK" : v < hull.warningBelow01 ? "DAMAGED" : "NOMINAL", c);

        var enc = MegalodonEncounter.Instance;
        string ct = "SONAR  CLEAR";
        Color cc = CockpitUI.Text;
        if (enc != null && hub != null && enc.NearestDistance >= 0f && hub.Stage != EncounterStage.Calm)
        {
            float k = Mathf.Max(1f, AbyssalGarden.Layout.Scale);
            int m = Mathf.RoundToInt(enc.NearestDistance / k);
            switch (hub.Stage)
            {
                case EncounterStage.SonarContact: ct = $"LARGE CONTACT  {m} m"; cc = CockpitUI.Cyan; break;
                case EncounterStage.Hunted: ct = $"CONTACT TURNING  {m} m"; cc = CockpitUI.Warn; break;
                case EncounterStage.Approaching: ct = $"CLOSING  {m} m"; cc = CockpitUI.Warn; break;
                case EncounterStage.Imminent:
                case EncounterStage.Attacked: ct = $"IMPACT ALERT  {m} m"; cc = CockpitUI.Critical; break;
                case EncounterStage.Escaping: ct = "CONTACT LOST"; cc = CockpitUI.Dim; break;
            }
        }
        CockpitUI.Set(contact, ct, cc);
        if (hub != null)
            CockpitUI.Set(zoneLine, $"{AbyssalGarden.DepthZones.All[hub.ZoneIndex].name.ToUpperInvariant()}  {CockpitUI.Thousands(hub.RealDepth)} m");

        if (CockpitAlerts.Version != alertVersion)
        {
            alertVersion = CockpitAlerts.Version;
            CockpitAlerts.GetSorted(alerts);
            if (alerts.Count > 0 && alerts[0].level >= AlertLevel.Warning) CockpitUI.Set(alertLine, alerts[0].text, CockpitUI.ForLevel(alerts[0].level));
            else CockpitUI.Set(alertLine, "");
        }
    }
}
