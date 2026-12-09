using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// MARINE SCANNER screen (GLB "Creature_Detection_Screen", far right). LIVE - the existing scanner's data:
/// the animals around you (CockpitContacts), identified by the real sonar pings or by coming close enough to see,
/// with the field-guide entry (MarineSpeciesInfo).
///   - TARGET: the nearest identified group (a large animal takes priority): species, scientific name, distance,
///     bearing, group size, length, habitat and a short note. Unidentified signals say so and tell you to ping.
///   - the next contacts in a short list.
///   - PREDATOR mode: when a possible megalodon is tracked, the target switches to it and the screen turns red.
/// </summary>
public class ScannerScreen : CockpitScreen
{
    [Tooltip("Rows in the contact list under the target.")]
    [Range(0, 4)] public int listRows = 3;

    protected override Source DataSource => Source.Live;

    Text targetHead, name1, sci, line1, line2, note, listHead, hint;
    Text[] rows;
    Image accent, targetWell;

    void Reset() { title = "Marine Scanner"; refreshInterval = 0.25f; }

    protected override void Build()
    {
        float y = 4f, w = W - 2f * Pad;
        targetWell = CockpitUI.Img(content, "Target Well", Pad, y, w, 196, CockpitUI.Rounded, CockpitUI.Inset);
        accent = CockpitUI.Img(content, "Target Accent", Pad + 4, y + 10, 4, 176, CockpitUI.White, CockpitUI.Cyan);
        float x = Pad + 16f, tw = w - 24f;
        targetHead = CockpitUI.Label(content, "Target Head", x, y + 4, tw, 24, "TARGET", 18, CockpitUI.Dim, TextAnchor.MiddleLeft, false, FontStyle.Bold);
        name1 = CockpitUI.Label(content, "Species", x, y + 28, tw, 42, "", 34, CockpitUI.Text, TextAnchor.MiddleLeft, false, FontStyle.Bold);
        sci = CockpitUI.Label(content, "Scientific", x, y + 70, tw, 28, "", 22, CockpitUI.Cyan, TextAnchor.MiddleLeft, false, FontStyle.Italic);
        line1 = CockpitUI.Label(content, "Range Bearing", x, y + 100, tw, 28, "", 23, CockpitUI.Text, TextAnchor.MiddleLeft, true, FontStyle.Bold);
        line2 = CockpitUI.Label(content, "Size Habitat", x, y + 128, tw, 24, "", 18, CockpitUI.Dim, TextAnchor.MiddleLeft, false);
        note = CockpitUI.Label(content, "Note", x, y + 152, tw, 40, "", 17, CockpitUI.Text, TextAnchor.UpperLeft, false);
        note.horizontalOverflow = HorizontalWrapMode.Wrap;
        line2.horizontalOverflow = HorizontalWrapMode.Wrap;

        y += 204f;
        listHead = CockpitUI.Label(content, "List Head", Pad, y, w, 22, "OTHER CONTACTS", 17, CockpitUI.Dim, TextAnchor.MiddleLeft, false, FontStyle.Bold);
        rows = new Text[listRows];
        for (int i = 0; i < listRows; i++)
            rows[i] = CockpitUI.Label(content, "Row " + i, Pad, y + 24 + i * 27, w, 26, "", 20, CockpitUI.Text, TextAnchor.MiddleLeft, true);
        hint = CockpitUI.Label(content, "Hint", Pad, H - 26, w, 24, "", 16, CockpitUI.Dim, TextAnchor.MiddleCenter, false);
    }

    protected override void Refresh()
    {
        CockpitContacts sensors = CockpitData.Contacts;
        if (sensors == null)
        {
            CockpitUI.Set(targetHead, "TARGET", CockpitUI.Dim);
            CockpitUI.Set(name1, "NO SENSOR DATA", CockpitUI.Warn);
            CockpitUI.Set(sci, "CockpitContacts is not in the scene");
            CockpitUI.Set(line1, ""); CockpitUI.Set(line2, ""); CockpitUI.Set(note, ""); CockpitUI.Set(hint, "");
            foreach (Text r in rows) CockpitUI.Set(r, "");
            return;
        }

        // pick the target: a possible megalodon first, then the nearest identified (large first), then the nearest
        CockpitContacts.Contact target = null, firstIdent = null, firstLarge = null, first = null;
        int unknown = 0;
        foreach (CockpitContacts.Contact c in sensors.Contacts)
        {
            if (first == null) first = c;
            if (!c.identified) unknown++;
            if (c.megalodon && (target == null || !target.megalodon)) target = c;
            if (c.identified && c.large && firstLarge == null) firstLarge = c;
            if (c.identified && firstIdent == null) firstIdent = c;
        }
        if (target == null) target = firstLarge ?? firstIdent ?? first;

        bool predator = target != null && (target.megalodon || target.large);
        Color accentC = predator ? CockpitUI.Critical : target != null && !target.identified ? CockpitUI.Warn : CockpitUI.Cyan;
        CockpitUI.Set(accent, accentC);
        CockpitUI.Set(targetWell, predator ? new Color(0.16f, 0.03f, 0.03f, 1f) : CockpitUI.Inset);
        SetTitle(predator ? "MARINE SCANNER · PREDATOR" : "MARINE SCANNER", predator ? CockpitUI.Critical : CockpitUI.Cyan);

        if (target == null)
        {
            CockpitUI.Set(targetHead, "TARGET", CockpitUI.Dim);
            CockpitUI.Set(name1, "SCANNING…", CockpitUI.Dim);
            CockpitUI.Set(sci, "No animals within " + F0(sensors.trackingRange) + " m");
            CockpitUI.Set(line1, ""); CockpitUI.Set(line2, ""); CockpitUI.Set(note, "");
        }
        else
        {
            CockpitUI.Set(targetHead, predator ? "▲ LARGE PREDATOR" : target.identified ? "TARGET · IDENTIFIED" : "TARGET · UNIDENTIFIED",
                          predator ? CockpitUI.Critical : target.identified ? CockpitUI.Ok : CockpitUI.Warn);
            string where = $"{F0(target.distance)} m · BRG {F0(Mathf.Repeat(target.bearing, 360f)).PadLeft(3, '0')}° · " +
                           (target.relativeHeight > 2f ? "ABOVE" : target.relativeHeight < -2f ? "BELOW" : "LEVEL");
            CockpitUI.Set(line1, where, predator ? CockpitUI.Critical : CockpitUI.Text);
            if (target.identified)
            {
                bool known = MarineSpeciesInfo.TryGet(target.species, out MarineSpeciesInfo.Entry e);
                CockpitUI.Set(name1, target.species.ToUpperInvariant() + (target.count > 1 ? $"  ×{target.count}" : ""), predator ? CockpitUI.Critical : CockpitUI.Text);
                CockpitUI.Set(sci, known ? e.scientific : "Species not in the field guide");
                CockpitUI.Set(line2, $"LENGTH ≈{F1(target.size)} m" + (known ? "  ·  " + e.habitat.ToUpperInvariant() : ""));
                CockpitUI.Set(note, known ? e.note : "", known && e.extinctOrMythic ? CockpitUI.Warn : CockpitUI.Text);
            }
            else
            {
                CockpitUI.Set(name1, target.large ? "LARGE UNKNOWN SIGNAL" : "UNIDENTIFIED SIGNAL", target.large ? CockpitUI.Critical : CockpitUI.Warn);
                CockpitUI.Set(sci, "Send a sonar ping to identify");
                CockpitUI.Set(line2, target.large ? $"SIZE ≈{F0(target.size)} m · ONE BODY" : $"GROUP OF {target.count}");
                CockpitUI.Set(note, "");
            }
        }

        // the next contacts
        int shown = 0;
        foreach (CockpitContacts.Contact c in sensors.Contacts)
        {
            if (shown >= rows.Length) break;
            if (c == target) continue;
            string n = c.identified ? c.species.ToUpperInvariant() : "UNIDENTIFIED";
            CockpitUI.Set(rows[shown++], $"{n,-16} {F0(c.distance),5} m {F0(Mathf.Repeat(c.bearing, 360f)).PadLeft(3, '0')}°",
                          c.large ? CockpitUI.Critical : c.identified ? CockpitUI.Text : CockpitUI.Warn);
        }
        for (int i = shown; i < rows.Length; i++) CockpitUI.Set(rows[i], i == 0 && shown == 0 ? "—" : "", CockpitUI.Dim);
        CockpitUI.Set(hint, unknown > 0 ? $"{unknown} UNIDENTIFIED · PING TO IDENTIFY (SONAR BUTTON / TAB)" : "ALL CONTACTS IDENTIFIED",
                      unknown > 0 ? CockpitUI.Warn : CockpitUI.Dim);
    }
}
