using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// One lamp of the annunciator row on the dashboard lip (below the screens), built by
/// Tools > Deep Ocean > Submarine Cockpit > Build Interior. Like a real caution panel, a lamp stays dark while all
/// is well and lights up when its system needs attention; the status lamps (sonar, lights) light while that system
/// is working. Everything shown comes from the real cockpit systems:
///   O2 LOW / BATT LOW  - the dashboard's oxygen and battery models (SIM: these are simulated systems)
///   HULL               - hull integrity (HullIntegrity / HullIntegrityPanel)
///   DEPTH LIMIT        - depth against CockpitTelemetry > Max Operating Depth
///   SONAR PING         - lit for a moment after every active ping
///   HEADLT / FLOOD     - the submarine's real headlights / flood lights
///   LARGE CONTACT      - the megalodon encounter (sonar contact, hunted, closing)
///   IMPACT             - the hull was just hit
///   MASTER CAUTION / MASTER WARNING - the most serious cockpit alert (amber / flashing red)
/// The lamp's face sits on this object: its -Z side faces the pilot.
/// </summary>
public class SubAnnunciator : SubInstrument
{
    public enum Kind { OxygenLow, BatteryLow, Hull, DepthLimit, SonarPing, Headlights, Floodlights, LargeContact, Impact, MasterCaution, MasterWarning }

    public Kind kind;
    [Tooltip("Text on the lamp. Use \\n for two lines.")]
    public string legend = "LAMP";
    [Tooltip("Lamp face size in metres (width, height).")]
    public Vector2 size = new Vector2(0.044f, 0.022f);
    [Tooltip("The glowing face (made by the builder).")]
    public Renderer face;
    [Tooltip("Brightness of a lit lamp's glow.")]
    [Range(0.5f, 6f)] public float glow = 2.2f;

    Text text;
    MaterialPropertyBlock mpb;
    Color shownFace = new Color(-1f, 0f, 0f), shownText;
    static readonly int BaseId = Shader.PropertyToID("_BaseColor"), EmissionId = Shader.PropertyToID("_EmissionColor");

    protected override void Build()
    {
        RectTransform root = HeliUI.Canvas(transform, "~Legend", size, 7);
        root.localPosition = new Vector3(0f, 0f, -0.0009f);
        float w = size.x * HeliUI.PixelsPerMetre, h = size.y * HeliUI.PixelsPerMetre;
        string s = legend.Replace("\\n", "\n");
        int fs = Mathf.RoundToInt(h * (s.Contains("\n") ? 0.3f : 0.38f));
        text = HeliUI.Label(root, "Legend", 0, 0, w, h, s, fs, Dim, TextAnchor.MiddleCenter, false, FontStyle.Bold);
        text.lineSpacing = 0.9f;
        mpb = new MaterialPropertyBlock();
        shownFace = new Color(-1f, 0f, 0f);
    }

    public override void Refresh()
    {
        Color lit; bool on = State(out lit);
        // unlit: dark smoked glass with a faint legend; lit: the glass glows and the legend turns bright
        Color faceCol = on ? lit : new Color(0.02f, 0.03f, 0.045f, 1f);
        Color textCol = on ? Color.Lerp(lit, Color.white, 0.75f) : new Color(lit.r * 0.12f + 0.2f, lit.g * 0.12f + 0.24f, lit.b * 0.12f + 0.29f, 1f);
        if (face != null && faceCol != shownFace)
        {
            shownFace = faceCol;
            if (mpb == null) mpb = new MaterialPropertyBlock();
            face.GetPropertyBlock(mpb);
            mpb.SetColor(BaseId, on ? faceCol * 0.35f : faceCol);
            mpb.SetColor(EmissionId, on ? faceCol * glow * 0.45f : Color.black);
            face.SetPropertyBlock(mpb);
        }
        if (text != null && textCol != shownText) { shownText = textCol; text.color = textCol; }
    }

    protected override void Tick()
    {
        // the flashing lamps need more than the refresh rate
        if (kind == Kind.MasterWarning || kind == Kind.Impact || kind == Kind.SonarPing) Refresh();
    }

    bool Flash(float hz = 2.5f) => !Application.isPlaying || Mathf.Repeat(Time.time * hz, 1f) < 0.6f;

    /// <summary>Whether the lamp is lit, and its colour.</summary>
    bool State(out Color c)
    {
        SubmarineMotionState hub = CockpitData.Hub;
        switch (kind)
        {
            case Kind.OxygenLow:
            {
                c = Amber;
                LifeSupportPanel ls = CockpitData.LifeSupport;
                if (ls == null || !Application.isPlaying) return false;
                if (ls.Oxygen <= ls.criticalOxygen) { c = Red; return Flash(); }
                return ls.Oxygen <= ls.lowOxygen;
            }
            case Kind.BatteryLow:
            {
                c = Amber;
                PowerPanel p = CockpitData.Power;
                if (p == null || !Application.isPlaying) return false;
                if (p.Battery <= p.criticalBattery) { c = Red; return Flash(); }
                return p.Battery <= p.lowBattery;
            }
            case Kind.Hull:
            {
                c = Amber;
                float h = Application.isPlaying ? CockpitData.HullPercent : -1f;
                if (h < 0f) return false;
                if (h < 35f) { c = Red; return Flash(); }
                return h < 75f;
            }
            case Kind.DepthLimit:
            {
                c = Amber;
                if (T == null) return false;
                float max = Mathf.Max(1f, T.maxOperatingDepth);
                DepthPressurePanel dp = CockpitData.DepthPanel;
                float warn = dp != null ? dp.warningFraction : 0.85f, crit = dp != null ? dp.criticalFraction : 0.95f;
                if (T.Depth >= max * crit) { c = Red; return Flash(); }
                return T.Depth >= max * warn;
            }
            case Kind.SonarPing:
                c = Cyan;
                return T != null && Time.time - T.LastPingTime < 1.6f;
            case Kind.Headlights:
                c = Green;
                return T != null && T.HeadlightsOn;
            case Kind.Floodlights:
                c = Green;
                return T != null && T.FloodLightsOn;
            case Kind.LargeContact:
            {
                c = Amber;
                if (hub == null || !Application.isPlaying) return false;
                switch (hub.Stage)
                {
                    case EncounterStage.SonarContact: c = Cyan; return true;
                    case EncounterStage.Hunted: return true;
                    case EncounterStage.Approaching: c = Red; return true;
                    case EncounterStage.Imminent: case EncounterStage.Attacked: c = Red; return Flash(4f);
                    default: return false;
                }
            }
            case Kind.Impact:
                c = Red;
                return hub != null && Application.isPlaying && Time.time - hub.LastImpactTime < 3f && Flash(4f);
            case Kind.MasterCaution:
                c = Amber;
                return Application.isPlaying && CockpitAlerts.Highest == AlertLevel.Warning;
            case Kind.MasterWarning:
                c = Red;
                return Application.isPlaying && CockpitAlerts.Highest >= AlertLevel.Critical && Flash(3f);
        }
        c = Dim;
        return false;
    }
}
