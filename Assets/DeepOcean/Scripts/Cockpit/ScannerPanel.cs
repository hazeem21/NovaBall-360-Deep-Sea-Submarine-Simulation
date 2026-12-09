using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// MARINE SCANNER (left, lower) - the ENHANCED version of your existing sonar screen (SonarDisplay).
/// It does NOT replace it: SonarDisplay still listens, pings and draws the echoes and fish shapes exactly as before.
/// This panel:
///   - frames the existing screen in the cockpit's instrument style (it moves SonarDisplay's screen into this panel,
///     so you place it by moving this panel; untick "Adopt Sonar Screen" to leave it where SonarDisplay put it);
///   - recolours its phosphor to the dashboard's cyan (optional);
///   - adds a CONTACTS list (species, distance, bearing; UNIDENTIFIED until pinged), a FIELD GUIDE entry for the
///     nearest identified animal (scientific name, habitat, note, size) and a status line (mode, last ping, auto-ping).
/// LIVE: contacts come from the real animals (CockpitContacts), identification from the real sonar pings.
/// </summary>
public class ScannerPanel : CockpitPanel
{
    [Header("Existing scanner")]
    [Tooltip("Your existing sonar screen. Empty = found on the submarine.")]
    public SonarDisplay sonarDisplay;
    [Tooltip("Move the existing sonar screen into this panel's frame.")]
    public bool adoptSonarScreen = true;
    [Tooltip("Recolour the screen's phosphor to match the dashboard.")]
    public bool recolourScreen = true;
    [ColorUsage(false, true)] public Color phosphorColour = new Color(0.35f, 1.0f, 1.25f, 1f);
    [Tooltip("Rows in the contacts list.")]
    [Range(2, 7)] public int listedContacts = 5;

    protected override Source DataSource => Source.Live;

    SubmarineSonar sonar;
    float screenSize, screenX, screenY;
    Text modeText, statusText, rangeText, countText, guideName, guideSci, guideHabitat, guideNote, guideSize, offlineText;
    Text[] rowName, rowDist;
    Image[] rowLamp;
    bool adopted;

    void Reset() { title = "Marine Scanner"; size = new Vector2(0.38f, 0.22f); refreshInterval = 0.25f; }

    protected override void Start()
    {
        if (sonarDisplay == null) sonarDisplay = FindFirstObjectByType<SonarDisplay>();
        if (sonarDisplay != null) sonar = sonarDisplay.GetComponent<SubmarineSonar>();
        base.Start();
        if (adoptSonarScreen && Visible) StartCoroutine(AdoptScreen());   // hidden: the GLB Sonar screen adopts it
    }

    protected override void Build()
    {
        // the screen well (the existing sonar screen sits in it)
        screenSize = H - 60f;
        screenX = Pad; screenY = 22f;
        CockpitUI.Label(content, "Bow", screenX, 0, screenSize, 20, "▲ BOW", 14, CockpitUI.Dim, TextAnchor.MiddleCenter, true);
        CockpitUI.Img(content, "Screen Well", screenX, screenY, screenSize, screenSize, CockpitUI.Rounded, CockpitUI.Inset);
        CockpitUI.Img(content, "Screen Bezel", screenX, screenY, screenSize, screenSize, CockpitUI.Outline, CockpitUI.Border);
        offlineText = CockpitUI.Label(content, "Offline", screenX, screenY, screenSize, screenSize, "CONNECTING TO SONAR…", 18, CockpitUI.Dim, TextAnchor.MiddleCenter);
        rangeText = CockpitUI.Label(content, "Range", screenX, screenY + screenSize + 2, screenSize, 22, "", 15, CockpitUI.Dim, TextAnchor.MiddleCenter, true);

        // contacts list
        float x = screenX + screenSize + 16f, w = W - x - Pad;
        CockpitUI.Label(content, "Contacts Head", x, 0, w, 22, "CONTACTS", 16, CockpitUI.Cyan, TextAnchor.MiddleLeft, false, FontStyle.Bold);
        countText = CockpitUI.Label(content, "Count", x, 0, w, 22, "", 15, CockpitUI.Dim, TextAnchor.MiddleRight, true);
        rowName = new Text[listedContacts]; rowDist = new Text[listedContacts]; rowLamp = new Image[listedContacts];
        for (int i = 0; i < listedContacts; i++)
        {
            float y = 26f + i * 28f;
            CockpitUI.Img(content, "Row " + i, x, y, w, 26, CockpitUI.Rounded, i % 2 == 0 ? CockpitUI.Inset : new Color(0, 0, 0, 0.2f));
            rowLamp[i] = CockpitUI.Lamp(content, "Row Lamp " + i, x + 8, y + 8, 10, CockpitUI.Faint);
            rowName[i] = CockpitUI.Label(content, "Row Name " + i, x + 24, y, w - 140, 26, "", 16, CockpitUI.Text);
            rowDist[i] = CockpitUI.Label(content, "Row Dist " + i, x + w - 132, y, 124, 26, "", 15, CockpitUI.Dim, TextAnchor.MiddleRight, true);
        }

        // field guide
        float gy = 30f + listedContacts * 28f + 6f, gh = H - gy - 34f;
        CockpitUI.Img(content, "Guide Well", x, gy, w, gh, CockpitUI.Rounded, CockpitUI.Inset);
        CockpitUI.Img(content, "Guide Accent", x, gy + 8, 3, gh - 16, CockpitUI.White, CockpitUI.Cyan);
        CockpitUI.Label(content, "Guide Head", x + 12, gy + 2, w - 20, 20, "FIELD GUIDE", 13, CockpitUI.Dim);
        guideName = CockpitUI.Label(content, "Guide Name", x + 12, gy + 20, w - 20, 28, "", 21, CockpitUI.Text, TextAnchor.MiddleLeft, false, FontStyle.Bold);
        guideSci = CockpitUI.Label(content, "Guide Sci", x + 12, gy + 46, w - 20, 22, "", 16, CockpitUI.Cyan, TextAnchor.MiddleLeft, false, FontStyle.Italic);
        guideHabitat = CockpitUI.Label(content, "Guide Habitat", x + 12, gy + 68, w - 20, 20, "", 14, CockpitUI.Dim, TextAnchor.MiddleLeft, true);
        guideSize = CockpitUI.Label(content, "Guide Size", x + 12, gy + 88, w - 20, 20, "", 14, CockpitUI.Dim, TextAnchor.MiddleLeft, true);
        guideNote = CockpitUI.Label(content, "Guide Note", x + 12, gy + 108, w - 20, 22, "", 15, CockpitUI.Text);

        // status line
        modeText = CockpitUI.Label(content, "Mode", x, H - 30, 220, 26, "", 16, CockpitUI.Ok, TextAnchor.MiddleLeft, false, FontStyle.Bold);
        statusText = CockpitUI.Label(content, "Status", x + 170, H - 30, w - 170, 26, "", 14, CockpitUI.Dim, TextAnchor.MiddleRight, true);
    }

    // SonarDisplay builds its screen in its own Start: wait for it, then move it into this frame.
    IEnumerator AdoptScreen()
    {
        for (int tries = 0; tries < 40 && !adopted; tries++)
        {
            yield return new WaitForSeconds(0.25f);
            if (sonarDisplay == null) break;
            foreach (Transform t in sonarDisplay.GetComponentsInChildren<Transform>(true))
            {
                if (t.name != "Sonar Display Panel") continue;
                float pw = size.x * CockpitUI.PixelsPerUnit, ph = size.y * CockpitUI.PixelsPerUnit;
                float cx = screenX + screenSize * 0.5f, cy = Header + 2f + screenY + screenSize * 0.5f;
                t.SetParent(transform, false);
                t.localPosition = new Vector3((cx - pw * 0.5f) / CockpitUI.PixelsPerUnit, (ph * 0.5f - cy) / CockpitUI.PixelsPerUnit, -0.0015f);
                t.localRotation = Quaternion.identity;
                t.localScale = Vector3.one * ((screenSize - 10f) / CockpitUI.PixelsPerUnit);
                var r = t.GetComponent<Renderer>();
                if (recolourScreen && r != null && r.sharedMaterial != null && r.sharedMaterial.HasProperty("_Phosphor"))
                    r.sharedMaterial.SetColor("_Phosphor", phosphorColour);
                adopted = true;
                break;
            }
        }
    }

    protected override void Refresh()
    {
        bool screenOk = sonarDisplay != null && sonarDisplay.displayMaterial != null;
        bool showOffline = !screenOk || (adoptSonarScreen && !adopted);
        if (offlineText.gameObject.activeSelf != showOffline) offlineText.gameObject.SetActive(showOffline);
        if (!screenOk)
        {
            CockpitUI.Set(offlineText, sonarDisplay == null ? "NO SONAR DISPLAY\nON THE SUBMARINE" : "SONAR SCREEN OFFLINE\n(no Display Material)", CockpitUI.Warn);
            Alert("screen", AlertLevel.Warning, "MARINE SCANNER SCREEN OFFLINE");
        }

        float range = sonarDisplay != null ? sonarDisplay.range : 150f;
        CockpitUI.Set(rangeText, "RANGE " + F0(range) + " m · HEADING-UP");

        // contacts within the scanner's range
        CockpitContacts sensors = CockpitContacts.Instance;
        int shown = 0, inRange = 0, ident = 0;
        CockpitContacts.Contact guide = null;
        if (sensors != null)
        {
            foreach (CockpitContacts.Contact c in sensors.Contacts)
            {
                if (c.distance > range) break;
                inRange++;
                if (c.identified) { ident++; if (guide == null || c.large && !guide.large) guide = c; }
                if (shown >= rowName.Length) continue;
                string name = c.identified ? c.species.ToUpperInvariant() + (c.count > 1 ? $" ×{c.count}" : "") : "UNIDENTIFIED SIGNAL";
                Color col = c.large ? CockpitUI.Critical : c.identified ? CockpitUI.Text : CockpitUI.Warn;
                CockpitUI.Set(rowName[shown], name, col);
                CockpitUI.Set(rowDist[shown], $"{F0(c.distance)} m {F0(c.bearing).PadLeft(3, '0')}°");
                CockpitUI.Set(rowLamp[shown], c.large ? CockpitUI.Critical : c.identified ? CockpitUI.Ok : CockpitUI.Warn);
                shown++;
            }
        }
        for (int i = shown; i < rowName.Length; i++)
        {
            CockpitUI.Set(rowName[i], i == 0 && shown == 0 ? "No contacts in range" : "", CockpitUI.Dim);
            CockpitUI.Set(rowDist[i], "");
            CockpitUI.Set(rowLamp[i], new Color(0, 0, 0, 0));
        }
        CockpitUI.Set(countText, $"{ident}/{inRange} IDENTIFIED");

        // field guide
        if (guide != null)
        {
            bool known = MarineSpeciesInfo.TryGet(guide.species, out MarineSpeciesInfo.Entry e);
            CockpitUI.Set(guideName, guide.species.ToUpperInvariant(), guide.large ? CockpitUI.Critical : CockpitUI.Text);
            CockpitUI.Set(guideSci, known ? e.scientific : "species record not in database");
            CockpitUI.Set(guideHabitat, known ? "HABITAT  " + e.habitat : "");
            CockpitUI.Set(guideSize, $"LENGTH ≈{F1(guide.size)} m · GROUP {guide.count} · {F0(guide.distance)} m");
            CockpitUI.Set(guideNote, known ? e.note : "", known && e.extinctOrMythic ? CockpitUI.Warn : CockpitUI.Text);
        }
        else
        {
            CockpitUI.Set(guideName, "—", CockpitUI.Dim);
            CockpitUI.Set(guideSci, inRange > 0 ? "Signals not identified yet" : "Scanning…");
            CockpitUI.Set(guideHabitat, inRange > 0 ? "Send a sonar ping (Tab / P) to identify them" : "");
            CockpitUI.Set(guideSize, "");
            CockpitUI.Set(guideNote, "");
        }

        // mode and status
        float since = T != null ? Time.time - T.LastPingTime : 999f;
        float echoTime = 2f * range / Mathf.Max(1f, sonar != null ? sonar.waveExpandSpeed : 60f) + 0.5f;
        bool activePing = since < echoTime;
        CockpitUI.Set(modeText, activePing ? "● ACTIVE PING" : "○ PASSIVE LISTEN", activePing ? CockpitUI.Cyan : CockpitUI.Ok);
        string auto = sonar == null ? "" : sonar.autoPingAlways ? $"AUTO {F1(sonar.pingInterval)} s" :
                      sonar.autoPingWhenLightsOff && T != null && !T.HeadlightsOn ? $"AUTO {F1(sonar.pingInterval)} s" : "MANUAL";
        CockpitUI.Set(statusText, (since < 600f ? $"PING {F0(since)} s AGO · " : "NO PING · ") + auto);
    }
}
