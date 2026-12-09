using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// MISSION &amp; WARNINGS (upper dashboard). Mission name, mission clock, current zone and objective (from the
/// Navigation panel's route), and the MASTER ALARM: the most serious warnings from every panel (CockpitAlerts),
/// yellow for warnings, flashing red for critical alerts, with an optional alarm tone.
/// </summary>
public class MissionStatusPanel : CockpitPanel
{
    [Header("Mission")]
    public string missionName = "DEEP-SEA SURVEY  ·  DSV THE MEG";
    [Header("Alarm")]
    [Tooltip("Sound a soft two-tone alarm while there is a CRITICAL alert.")]
    public bool alarmSound = true;
    [Range(0f, 1f)] public float alarmVolume = 0.25f;
    [Tooltip("Your own alarm sound (empty = a generated two-tone chime).")]
    public AudioClip alarmClip;

    protected override Source DataSource => Source.Live;

    Text missionText, clockText, zoneText, objectiveText, masterText;
    Text[] alertText = new Text[3];
    Image masterLamp, masterBg;
    readonly List<CockpitAlerts.Entry> alerts = new List<CockpitAlerts.Entry>();
    AudioSource audioSource;
    float nextAlarm;
    AlertLevel highest;

    void Reset() { title = "Mission Status"; size = new Vector2(0.46f, 0.075f); refreshInterval = 0.25f; }

    protected override void Build()
    {
        float leftW = W * 0.46f;
        missionText = CockpitUI.Label(content, "Mission", Pad, 2, leftW, 26, missionName, 18, CockpitUI.Text, TextAnchor.MiddleLeft, false, FontStyle.Bold);
        clockText = CockpitUI.Label(content, "Clock", Pad, 28, 200, 24, "", 18, CockpitUI.Cyan, TextAnchor.MiddleLeft, true);
        zoneText = CockpitUI.Label(content, "Zone", Pad + 190, 28, leftW - 190, 24, "", 16, CockpitUI.Dim);
        objectiveText = CockpitUI.Label(content, "Objective", Pad, 52, leftW, 22, "", 15, CockpitUI.Dim);

        // master alarm
        float mx = Pad + leftW + 10f, mw = W - mx - Pad;
        masterBg = CockpitUI.Img(content, "Master Alarm", mx, 4, mw, H - 10, CockpitUI.Rounded, CockpitUI.Inset);
        CockpitUI.Isolate(masterBg.gameObject);   // it flashes: only this part is redrawn
        masterLamp = CockpitUI.Lamp(masterBg.transform, "Lamp", 12, 12, 20, CockpitUI.Ok);
        masterText = CockpitUI.Label(masterBg.transform, "Master", 40, 4, mw - 50, 28, "ALL SYSTEMS NOMINAL", 18, CockpitUI.Ok, TextAnchor.MiddleLeft, false, FontStyle.Bold);
        for (int i = 0; i < 3; i++)
            alertText[i] = CockpitUI.Label(masterBg.transform, "Alert " + i, 40, 32 + i * 0, mw - 50, 0, "", 15, CockpitUI.Dim);
        // one line under the headline, then the rest side by side is too crowded: show the 2nd and 3rd on one line
        CockpitUI.Place(alertText[1].rectTransform, 40, 32, mw - 50, 22);
        CockpitUI.Place(alertText[2].rectTransform, 40, 52, mw - 50, 18);
        alertText[0].gameObject.SetActive(false);

        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
        if (alarmClip == null) alarmClip = MakeChime();
    }

    protected override void Refresh()
    {
        if (T != null)
        {
            CockpitUI.Set(clockText, "T+ " + CockpitUI.Clock(T.MissionTime));
            CockpitUI.Set(zoneText, T.Underwater ? T.ZoneName.ToUpperInvariant() + "  ·  " + CockpitUI.Thousands(T.Depth) + " m" : "SURFACE");
        }
        string obj = NavigationPanel.CurrentObjective;
        CockpitUI.Set(objectiveText, string.IsNullOrEmpty(obj) ? "OBJECTIVE: explore and survey marine life" : "OBJECTIVE: " + obj);

        CockpitAlerts.GetSorted(alerts);
        highest = alerts.Count > 0 ? alerts[0].level : AlertLevel.None;
        if (alerts.Count == 0)
        {
            CockpitUI.Set(masterText, "ALL SYSTEMS NOMINAL", CockpitUI.Ok);
            CockpitUI.Set(alertText[1], "");
            CockpitUI.Set(alertText[2], "");
        }
        else
        {
            Color c = CockpitUI.ForLevel(alerts[0].level);
            string head = alerts[0].level == AlertLevel.Critical ? "⚠ " : alerts[0].level == AlertLevel.Warning ? "▲ " : "• ";
            CockpitUI.Set(masterText, head + alerts[0].text, c);
            CockpitUI.Set(alertText[1], alerts.Count > 1 ? alerts[1].text : "", alerts.Count > 1 ? CockpitUI.ForLevel(alerts[1].level) : CockpitUI.Dim);
            CockpitUI.Set(alertText[2], alerts.Count > 2 ? "+" + (alerts.Count - 2) + " more: " + alerts[2].text : "", CockpitUI.Dim);
        }
    }

    protected override void Tick()
    {
        if (masterLamp == null) return;
        Color c = highest == AlertLevel.None ? CockpitUI.Ok : CockpitUI.ForLevel(highest);
        bool flash = highest == AlertLevel.Critical && Mathf.Repeat(Time.time, 0.8f) < 0.4f;
        CockpitUI.Set(masterLamp, flash ? Color.white : c);
        CockpitUI.Set(masterBg, highest == AlertLevel.Critical ? new Color(0.35f, 0.04f, 0.04f, flash ? 0.95f : 0.7f)
                              : highest == AlertLevel.Warning ? new Color(0.25f, 0.18f, 0.02f, 0.85f) : CockpitUI.Inset);
        if (alarmSound && highest == AlertLevel.Critical && Time.time >= nextAlarm && audioSource != null && alarmClip != null)
        {
            audioSource.PlayOneShot(alarmClip, alarmVolume);
            nextAlarm = Time.time + 2.5f;
        }
    }

    // A soft two-tone chime (no sound file needed).
    static AudioClip MakeChime()
    {
        const int rate = 44100;
        int n = Mathf.RoundToInt(rate * 0.6f);
        var data = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)rate;
            float f = t < 0.3f ? 880f : 660f;
            float local = t < 0.3f ? t : t - 0.3f;
            float env = Mathf.Clamp01(local / 0.01f) * Mathf.Exp(-local * 9f);
            data[i] = Mathf.Sin(2f * Mathf.PI * f * t) * env * 0.5f;
        }
        var clip = AudioClip.Create("Cockpit Alarm", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
