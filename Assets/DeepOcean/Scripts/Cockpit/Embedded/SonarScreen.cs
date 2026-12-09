using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// SONAR screen (GLB "Sonar_Screen", right of centre). LIVE.
///   LEFT - the EXISTING sonar screen (SonarDisplay: passive listening sweep, pings, echoes, creature shapes) is moved
///          onto this glass, unchanged, and recoloured to the dashboard's cyan. Over it, a contact overlay marks
///          every animal group the sensors track (CockpitContacts), heading-up like the sonar picture:
///            small cyan ring = identified animals · amber ring = UNIDENTIFIED · red pulsing ring = LARGE contact,
///            labelled MEG when it may be the megalodon. Contacts beyond the sonar range sit on the rim.
///          No SonarDisplay on the submarine? A plain sweep and range rings are drawn instead.
///   RIGHT - number of contacts (identified / unknown), the nearest one, passive / active ping mode, and the THREAT
///          box, which follows the megalodon encounter: large contact, turning, closing (with closing speed), impact
///          alert, hull struck, contact lost.
/// </summary>
public class SonarScreen : CockpitScreen
{
    [Header("Existing sonar screen")]
    [Tooltip("Move the existing sonar picture (SonarDisplay) onto this screen.")]
    public bool adoptSonarDisplay = true;
    [Tooltip("Recolour its phosphor to the dashboard's cyan.")]
    public bool recolour = true;
    [ColorUsage(false, true)] public Color phosphorColour = new Color(0.35f, 1.0f, 1.25f, 1f);

    [Header("Contacts overlay")]
    [Tooltip("Range at the rim when there is no SonarDisplay (scene metres).")]
    public float fallbackRange = 150f;
    [Range(4, 40)] public int maxMarkers = 20;

    protected override Source DataSource => Source.Live;

    class Marker { public RectTransform rt; public Image ring; public Text label; public bool pulse; }
    readonly List<Marker> markers = new List<Marker>();
    RectTransform overlay, sweep;
    Text count, countNote, nearest, mode, rangeText, threat;
    Image threatBox;
    float D, cx, cy, lastMegDist = -1f, lastMegTime, closing;
    bool adopted, ownSweep;
    float nextPulse;

    void Reset() { title = "Sonar"; refreshInterval = 0.1f; }

    protected override void Build()
    {
        D = H - 12f;
        ownSweep = false;
        float x0 = Pad, y0 = 6f;
        cx = x0 + D * 0.5f; cy = y0 + D * 0.5f;
        CockpitUI.Img(content, "Scope Well", x0, y0, D, D, CockpitUI.Circle, new Color(0.0f, 0.03f, 0.05f, 1f));

        overlay = surface.MakeOverlay("Sonar Contacts (own canvas)", x0, Strip + 2f + y0, D, D, 0.0016f);
        Diamond(overlay, "Own Ship", 12f, CockpitUI.Cyan).anchoredPosition = new Vector2(D * 0.5f, -D * 0.5f);
        for (int i = 0; i < maxMarkers; i++)
        {
            var m = new Marker { ring = CockpitUI.Img(overlay, "Contact " + i, 0, 0, 22, 22, CockpitUI.Ring, CockpitUI.Cyan) };
            m.rt = m.ring.rectTransform;
            m.rt.pivot = new Vector2(0.5f, 0.5f);
            m.label = CockpitUI.Label(m.ring.transform, "Label", 24, -2, 120, 26, "", 18, CockpitUI.Critical, TextAnchor.MiddleLeft, false, FontStyle.Bold);
            m.ring.gameObject.SetActive(false);
            markers.Add(m);
        }

        // right column
        float x = x0 + D + 16f, w = W - x - Pad;
        CockpitUI.Label(content, "Contacts Label", x, 2, w, 18, "CONTACTS", 14, CockpitUI.Dim, TextAnchor.MiddleLeft, false, FontStyle.Bold);
        count = CockpitUI.Label(content, "Count", x, 20, w, 40, "0", 34, CockpitUI.Text, TextAnchor.MiddleLeft, true, FontStyle.Bold);
        countNote = CockpitUI.Label(content, "Count Note", x, 60, w, 20, "", 14, CockpitUI.Dim, TextAnchor.MiddleLeft, false);
        CockpitUI.Label(content, "Nearest Label", x, 86, w, 18, "NEAREST", 14, CockpitUI.Dim, TextAnchor.MiddleLeft, false, FontStyle.Bold);
        nearest = CockpitUI.Label(content, "Nearest", x, 104, w, 26, "", 20, CockpitUI.Text, TextAnchor.MiddleLeft, true, FontStyle.Bold);
        mode = CockpitUI.Label(content, "Mode", x, 136, w, 22, "", 16, CockpitUI.Ok, TextAnchor.MiddleLeft, false, FontStyle.Bold);
        rangeText = CockpitUI.Label(content, "Range", x, 158, w, 18, "", 13, CockpitUI.Dim, TextAnchor.MiddleLeft, true);
        float tb = Mathf.Max(56f, H - 186f);
        threatBox = CockpitUI.Img(content, "Threat Box", x, H - tb - 4, w, tb, CockpitUI.Rounded, CockpitUI.Inset);
        threat = CockpitUI.Label(content, "Threat", x + 8, H - tb - 4, w - 16, tb, "", 15, CockpitUI.Dim, TextAnchor.MiddleCenter, false, FontStyle.Bold);
        threat.horizontalOverflow = HorizontalWrapMode.Wrap;

        if (Application.isPlaying && adoptSonarDisplay && CockpitData.SonarScreen != null) StartCoroutine(Adopt());
        else MakeOwnScope();
    }

    // SonarDisplay builds its picture in its own Start: wait for it, then put it on this glass.
    IEnumerator Adopt()
    {
        SonarDisplay sd = CockpitData.SonarScreen;
        for (int tries = 0; tries < 40 && !adopted && sd != null; tries++)
        {
            yield return new WaitForSeconds(0.25f);
            foreach (Transform t in sd.GetComponentsInChildren<Transform>(true))
            {
                if (t.name != "Sonar Display Panel") continue;
                t.SetParent(surface.Plane, false);
                t.localPosition = surface.PixelToPlane(cx, Strip + 2f + cy, 0.0006f);
                t.localRotation = Quaternion.identity;   // a Quad shows its face towards -Z: towards the pilot
                t.localScale = Vector3.one * ((D - 4f) / CockpitUI.PixelsPerUnit);
                var r = t.GetComponent<Renderer>();
                if (recolour && r != null && r.sharedMaterial != null && r.sharedMaterial.HasProperty("_Phosphor"))
                    r.sharedMaterial.SetColor("_Phosphor", phosphorColour);
                adopted = true;
                break;
            }
        }
        if (!adopted) MakeOwnScope();
    }

    void MakeOwnScope()
    {
        if (ownSweep) return;
        ownSweep = true;
        for (int i = 1; i <= 3; i++)
        {
            float s = D * i / 3f;
            CockpitUI.Img(content, "Range Ring " + i, cx - s * 0.5f, cy - s * 0.5f, s, s, CockpitUI.Ring, new Color(CockpitUI.Cyan.r, CockpitUI.Cyan.g, CockpitUI.Cyan.b, 0.22f));
        }
        CockpitUI.Img(content, "Cross H", cx - D * 0.5f, cy, D, 1, CockpitUI.White, CockpitUI.Faint);
        CockpitUI.Img(content, "Cross V", cx, cy - D * 0.5f, 1, D, CockpitUI.White, CockpitUI.Faint);
        Image s0 = CockpitUI.Img(overlay, "Sweep", D * 0.5f - 1.5f, 0, 3, D * 0.5f, CockpitUI.White, new Color(CockpitUI.Cyan.r, CockpitUI.Cyan.g, CockpitUI.Cyan.b, 0.7f));
        sweep = s0.rectTransform;
        sweep.pivot = new Vector2(0.5f, 0f);
        sweep.anchoredPosition = new Vector2(D * 0.5f, -D * 0.5f);
        sweep.SetAsFirstSibling();
    }

    float Range => CockpitData.SonarScreen != null ? CockpitData.SonarScreen.range : fallbackRange;

    protected override void Tick()
    {
        if (Time.time < nextPulse) return;   // 15 updates a second is smooth enough and keeps the overlay cheap
        nextPulse = Time.time + 0.066f;
        if (sweep != null) sweep.localRotation = Quaternion.Euler(0f, 0f, -Mathf.Repeat(Time.time / 4f, 1f) * 360f);
        float p = 0.45f + 0.55f * Mathf.Abs(Mathf.Sin(Time.time * 4f));
        foreach (Marker m in markers)
            if (m.pulse && m.ring.gameObject.activeSelf) CockpitUI.Set(m.ring, new Color(CockpitUI.Critical.r, CockpitUI.Critical.g, CockpitUI.Critical.b, Mathf.Round(p * 8f) / 8f));
    }

    protected override void Refresh()
    {
        float range = Range;
        CockpitContacts sensors = CockpitData.Contacts;
        int used = 0, total = 0, ident = 0, large = 0;
        CockpitContacts.Contact near = null;
        if (sensors != null)
        {
            foreach (CockpitContacts.Contact c in sensors.Contacts)
            {
                total++;
                if (c.identified) ident++;
                if (c.large) large++;
                if (near == null) near = c;   // the list is sorted nearest first
                if (used >= markers.Count) continue;
                Marker m = markers[used++];
                float r = Mathf.Min(c.distance / Mathf.Max(1f, range), 1f) * (D * 0.5f - 12f);
                float b = c.bearing * Mathf.Deg2Rad;
                bool rim = c.distance > range;
                if (!m.ring.gameObject.activeSelf) m.ring.gameObject.SetActive(true);
                m.rt.anchoredPosition = new Vector2(D * 0.5f + Mathf.Sin(b) * r, -(D * 0.5f - Mathf.Cos(b) * r));
                float size = c.large ? 30f : rim ? 12f : 20f;
                if (m.rt.sizeDelta.x != size) m.rt.sizeDelta = new Vector2(size, size);
                m.pulse = c.large;
                if (!c.large) CockpitUI.Set(m.ring, c.identified ? new Color(CockpitUI.Cyan.r, CockpitUI.Cyan.g, CockpitUI.Cyan.b, rim ? 0.4f : 0.9f)
                                                                 : new Color(CockpitUI.Warn.r, CockpitUI.Warn.g, CockpitUI.Warn.b, rim ? 0.4f : 0.95f));
                CockpitUI.Set(m.label, c.megalodon ? (c.identified ? "MEGALODON" : "MEG?") : c.large ? "LARGE" : "");
            }
        }
        for (int i = used; i < markers.Count; i++) if (markers[i].ring.gameObject.activeSelf) markers[i].ring.gameObject.SetActive(false);

        if (sensors == null) { CockpitUI.Set(count, "--", CockpitUI.Faint); CockpitUI.Set(countNote, "NO SENSOR DATA", CockpitUI.Warn); }
        else
        {
            CockpitUI.Set(count, total.ToString(), large > 0 ? CockpitUI.Critical : CockpitUI.Text);
            CockpitUI.Set(countNote, $"{ident} ID · {total - ident} UNKNOWN" + (large > 0 ? $" · {large} LARGE" : ""), large > 0 ? CockpitUI.Warn : CockpitUI.Dim);
        }
        CockpitUI.Set(nearest, near != null ? $"{F0(near.distance)} m  {F0(Mathf.Repeat(near.bearing, 360f)).PadLeft(3, '0')}°" : "—",
                      near != null && near.large ? CockpitUI.Critical : CockpitUI.Text);

        // passive / active, like the scanner
        SubmarineSonar sonar = CockpitData.Sonar;
        float since = T != null ? Time.time - T.LastPingTime : 999f;
        float echoTime = 2f * range / Mathf.Max(1f, sonar != null ? sonar.waveExpandSpeed : 60f) + 0.5f;
        bool active = since < echoTime;
        CockpitUI.Set(mode, active ? "● ACTIVE PING" : "○ PASSIVE", active ? CockpitUI.Cyan : CockpitUI.Ok);
        CockpitUI.Set(rangeText, "RANGE " + F0(range) + " m · HDG-UP");

        RefreshThreat();
    }

    void RefreshThreat()
    {
        SubmarineMotionState hub = CockpitData.Hub;
        MegalodonEncounter enc = CockpitData.Encounter;
        EncounterStage st = hub != null ? hub.Stage : EncounterStage.Calm;
        float dist = enc != null ? enc.NearestDistance : -1f;
        if (dist >= 0f && lastMegDist >= 0f && Time.time > lastMegTime)
            closing = Mathf.Lerp(closing, (lastMegDist - dist) / (Time.time - lastMegTime), 0.3f);
        lastMegDist = dist; lastMegTime = Time.time;

        bool flash = Mathf.Repeat(Time.time * 2.5f, 1f) < 0.5f;
        string d = dist >= 0f ? F0(dist) + " m" : "";
        string text; Color tc, box;
        switch (st)
        {
            case EncounterStage.SonarContact: text = "UNIDENTIFIED LARGE CONTACT\n" + d; tc = CockpitUI.Warn; box = new Color(0.22f, 0.16f, 0.02f, 1f); break;
            case EncounterStage.Hunted: text = "LARGE CONTACT TURNING\n" + d; tc = CockpitUI.Warn; box = new Color(0.26f, 0.18f, 0.02f, 1f); break;
            case EncounterStage.Approaching:
                text = $"CLOSING {F1(Mathf.Max(0f, closing))} m/s · {d}\nKILL THE LIGHTS"; tc = CockpitUI.Critical; box = new Color(0.28f, 0.07f, 0.05f, 1f); break;
            case EncounterStage.Imminent: text = "IMPACT ALERT\n" + d; tc = Color.white; box = flash ? new Color(0.6f, 0.06f, 0.06f, 1f) : new Color(0.3f, 0.03f, 0.03f, 1f); break;
            case EncounterStage.Attacked: text = "HULL STRUCK\nBRACE"; tc = Color.white; box = flash ? new Color(0.6f, 0.06f, 0.06f, 1f) : new Color(0.3f, 0.03f, 0.03f, 1f); break;
            case EncounterStage.Escaping: text = "CONTACT LOST"; tc = CockpitUI.Cyan; box = CockpitUI.Inset; break;
            default: text = enc == null ? "THREAT WATCH OFF" : "NO LARGE CONTACTS"; tc = CockpitUI.Dim; box = CockpitUI.Inset; break;
        }
        // The Mana One checkpoint: while you are hunted, the way to the hangar (bearing like the contacts: 0 = straight ahead).
        MegCheckpoint home = MegCheckpoint.Instance;
        if (home != null && T != null && T.submarine != null && (home.Hunted || MegCheckpoint.SubmarineSafe))
        {
            if (MegCheckpoint.SubmarineSafe) { text = "CHECKPOINT\nYOU ARE SAFE"; tc = CockpitUI.Ok; box = CockpitUI.Inset; }
            else
            {
                Transform sub = T.submarine.transform;
                Vector3 to = home.Gate - sub.position;
                float turn = Vector3.SignedAngle(Vector3.ProjectOnPlane(sub.forward, Vector3.up), Vector3.ProjectOnPlane(to, Vector3.up), Vector3.up);
                string way = Mathf.Abs(turn) < 10f ? "AHEAD" : (turn < 0f ? "LEFT " : "RIGHT ") + F0(Mathf.Abs(turn)) + "°";
                if (to.y > 15f) way += " · UP"; else if (to.y < -15f) way += " · DOWN";
                text = $"MEG HUNTING · {F0(home.MegalodonDistance)} m\nMANA ONE {F0(to.magnitude)} m\n{way}";
                tc = Color.white;
                box = flash ? new Color(0.6f, 0.06f, 0.06f, 1f) : new Color(0.3f, 0.03f, 0.03f, 1f);
            }
        }
        CockpitUI.Set(threat, text, tc);
        CockpitUI.Set(threatBox, box);
    }
}
