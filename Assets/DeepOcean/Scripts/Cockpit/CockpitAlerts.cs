using System.Collections.Generic;
using UnityEngine;

public enum AlertLevel { None = 0, Info = 1, Warning = 2, Critical = 3 }

/// <summary>
/// One shared list of cockpit warnings. Each panel posts its own (by id) when something is wrong and clears it when
/// it is fine again; the Mission Status panel (upper dashboard) shows the most serious ones and sounds the alarm.
/// Gameplay code can post alerts too: CockpitAlerts.Set("myId", AlertLevel.Warning, "TEXT").
/// </summary>
public static class CockpitAlerts
{
    public struct Entry
    {
        public string id, text;
        public AlertLevel level;
        public float since;
    }

    static readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();

    /// <summary>Goes up by one every time the list changes (panels redraw only then).</summary>
    public static int Version { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() { entries.Clear(); Version++; }

    public static void Set(string id, AlertLevel level, string text)
    {
        if (level == AlertLevel.None) { Clear(id); return; }
        if (entries.TryGetValue(id, out Entry old) && old.level == level && old.text == text) return;
        entries[id] = new Entry { id = id, level = level, text = text, since = old.level == level ? old.since : Time.time };
        Version++;
    }

    public static void Clear(string id)
    {
        if (entries.Remove(id)) Version++;
    }

    public static AlertLevel Highest
    {
        get
        {
            AlertLevel h = AlertLevel.None;
            foreach (var kv in entries) if (kv.Value.level > h) h = kv.Value.level;
            return h;
        }
    }

    /// <summary>All alerts, most serious (then newest) first.</summary>
    public static void GetSorted(List<Entry> into)
    {
        into.Clear();
        into.AddRange(entries.Values);
        into.Sort((a, b) => a.level != b.level ? b.level.CompareTo(a.level) : b.since.CompareTo(a.since));
    }
}
