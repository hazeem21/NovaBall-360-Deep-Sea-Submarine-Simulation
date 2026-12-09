using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// OceanViz's behaviour settings for every species (its entity_properties.json, kept in
/// Assets/OceanVizFish/Resources/OceanVizEntityProperties.json so the fish can read it while playing).
/// OceanVizFish and OceanVizSchool swim with these numbers exactly as OceanViz's BoidSystem does.
/// Animals OceanViz doesn't have (Angler Fish, Orca, Jellyfish...) get OceanViz's defaults, with their own speed.
/// </summary>
[Serializable]
public class OceanVizSpecies
{
    public const string JsonAssetPath = "Assets/OceanVizFish/Resources/OceanVizEntityProperties.json";
    const string ResourceName = "OceanVizEntityProperties";

    // Names exactly as in OceanViz's json file.
    public string name;
    public bool seabed_bound, predator, prey;
    public float water_current_influence = -1f;
    public float cell_radius = 8f;
    public float state_transition_speed = 1f;
    public float state_change_timer_min = 1f, state_change_timer_max = 10f;
    public float separation_weight = 1f, alignment_weight = 0.5f, target_weight = 1f;
    public float obstacle_aversion_distance = 2f;
    public float max_vertical_angle = 30f;
    public float max_turn_rate = 1f;           // OceanViz: radians per second (and the steering gain)
    public float move_speed = 1f;
    public float speed_modifier_min = 0.8f, speed_modifier_max = 1.2f;
    public float animation_speed = 1f;
    // Spawning (OceanViz DynamicEntitiesGroup / BoidSchoolSpawnSystem).
    public int maxPopulation = 10;
    public float spawn_clustering = 0.8f;
    public float scale_min = 0.45f, scale_max = 1.85f;

    /// <summary>True when this came from OceanViz's file (false: defaults for an animal OceanViz doesn't have).</summary>
    [NonSerialized] public bool fromOceanViz;

    // OceanViz constants (BoidAuthoring / BoidSystem).
    public const float SpeedJitterAmplitude = 0.08f;
    public const float SpeedJitterFrequency = 0.6f;
    public const float EscapeSpeedModifier = 3f;   // prey near a predator

#pragma warning disable 0649   // filled by JsonUtility
    [Serializable] class List { public OceanVizSpecies[] items; }
#pragma warning restore 0649
    static Dictionary<string, OceanVizSpecies> table;

    /// <summary>The settings for an animal, from its object or prefab name ("Atlantic Bonito (12)" → "Atlantic Bonito").</summary>
    public static OceanVizSpecies For(string objectName)
    {
        Load();
        string n = CleanName(objectName);
        if (table.TryGetValue(n, out OceanVizSpecies s)) return s;
        // "Atlantic Bonito 3", "Atlantic Bonito_School": the longest species name it starts with.
        OceanVizSpecies best = null;
        foreach (var kv in table)
            if (n.StartsWith(kv.Key, StringComparison.OrdinalIgnoreCase) && (best == null || kv.Key.Length > best.name.Length))
                best = kv.Value;
        return best;
    }

    static string CleanName(string n)
    {
        if (string.IsNullOrEmpty(n)) return "";
        n = n.Replace("(Clone)", "");
        int bracket = n.IndexOf(" (", StringComparison.Ordinal);
        if (bracket > 0) n = n.Substring(0, bracket);
        return n.Trim();
    }

    static void Load()
    {
        if (table != null) return;
        table = new Dictionary<string, OceanVizSpecies>(StringComparer.OrdinalIgnoreCase);
        var asset = Resources.Load<TextAsset>(ResourceName);
        if (asset == null) { Debug.LogWarning($"[OceanViz] {JsonAssetPath} not found: every animal uses default swimming."); return; }
        List list = JsonUtility.FromJson<List>("{\"items\":" + asset.text + "}");
        if (list?.items == null) return;
        foreach (OceanVizSpecies s in list.items)
        {
            if (s == null || string.IsNullOrEmpty(s.name)) continue;
            s.fromOceanViz = true;
            table[s.name] = s;
        }
    }

    /// <summary>OceanViz's defaults for an animal that isn't in its file.</summary>
    public static OceanVizSpecies Default(float moveSpeed, float animationSpeed, bool seabed)
    {
        return new OceanVizSpecies
        {
            name = "(default)",
            seabed_bound = seabed,
            move_speed = moveSpeed,
            animation_speed = animationSpeed,
            separation_weight = 1.5f, alignment_weight = 0.3f, target_weight = 1f,
            state_transition_speed = 1f,
            state_change_timer_min = 3f, state_change_timer_max = 10f,
            speed_modifier_min = 0.7f, speed_modifier_max = 1.3f,
        };
    }
}
