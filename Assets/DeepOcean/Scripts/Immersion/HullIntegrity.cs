using System;
using UnityEngine;

/// <summary>
/// The hull's condition, 100 % when you set off. Every impact damages it in proportion to how hard it was
/// (rock, a fish, the megalodon - which hits far harder). It posts cockpit warnings through CockpitAlerts
/// ("HULL IMPACT", "HULL INTEGRITY 64 %", "HULL BREACH RISK") and the soundscape sounds the alarm when it is critical.
/// The small HULL panel (HullIntegrityDisplay) shows it. Other scripts can read Integrity01 or listen to Damaged / Failed.
/// </summary>
[RequireComponent(typeof(SubmarineMotionState))]
public class HullIntegrity : MonoBehaviour
{
    [Tooltip("Current hull integrity (percent).")]
    [Range(0f, 100f)] public float integrity = 100f;

    [Header("Damage per full-strength impact (percent)")]
    public float rockDamage = 6f;
    public float creatureDamage = 1f;
    [Tooltip("Damage of one megalodon hit (percent), whatever its measured speed.")]
    public Vector2 megalodonDamage = new Vector2(12f, 20f);
    [Tooltip("Impacts weaker than this (0-1) do no damage (light touches, the splash).")]
    [Range(0f, 0.5f)] public float minimumStrength = 0.15f;

    [Header("Repair")]
    [Tooltip("Slow self-repair (percent per minute). 0 = damage stays.")]
    public float repairPerMinute = 0f;

    [Header("Warnings (0-1)")]
    [Range(0f, 1f)] public float warningBelow01 = 0.75f;
    [Range(0f, 1f)] public float criticalBelow01 = 0.4f;
    [Tooltip("How long (seconds) the 'HULL IMPACT' warning stays up after a hit.")]
    public float impactAlertSeconds = 3f;

    [Header("Cockpit dashboard")]
    [Tooltip("If the cockpit dashboard's Hull Integrity panel is in the scene, keep ONE hull value: this script counts every " +
             "impact (the panel alone can't see rock bumps or megalodon bites), the panel keeps its depth-pressure damage, " +
             "and the panel shows the result and posts the hull warnings.")]
    public bool syncDashboardPanel = true;

    public float Integrity01 => integrity / 100f;
    /// <summary>True when the dashboard's Hull Integrity panel shows the hull (then HullIntegrityDisplay hides itself).</summary>
    public bool DashboardPanelFound => panel != null;
    /// <summary>Fired after damage: (damage in percent, the impact).</summary>
    public event Action<float, SubImpact> Damaged;
    /// <summary>Fired once when the hull reaches 0 %.</summary>
    public event Action Failed;

    const string AlertHull = "immersion.hull", AlertImpact = "immersion.hullImpact";

    SubmarineMotionState hub;
    float impactAlertUntil;
    bool failed;

    // The dashboard's HullIntegrityPanel, found by name so this script never depends on it being there.
    MonoBehaviour panel;
    System.Reflection.PropertyInfo panelIntegrity;
    float lastSynced = -1f;

    void Awake() { hub = GetComponent<SubmarineMotionState>(); }
    void OnEnable() { if (hub == null) hub = GetComponent<SubmarineMotionState>(); hub.Impacted += OnImpact; }

    void Start()
    {
        if (!syncDashboardPanel) return;
        foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (mb == null || mb.GetType().Name != "HullIntegrityPanel") continue;
            var prop = mb.GetType().GetProperty("Integrity");
            if (prop == null || prop.PropertyType != typeof(float) || !prop.CanRead || !prop.CanWrite) continue;
            panel = mb; panelIntegrity = prop;
            // Impacts are counted here (graded by what hit), so the panel must not count them a second time.
            var perSpeed = mb.GetType().GetField("damagePerImpactSpeed");
            if (perSpeed != null && perSpeed.FieldType == typeof(float)) perSpeed.SetValue(mb, 0f);
            Debug.Log("[HullIntegrity] Dashboard Hull Integrity panel found: it now shows this hull value.");
            break;
        }
    }

    void OnDisable()
    {
        if (hub != null) hub.Impacted -= OnImpact;
        CockpitAlerts.Clear(AlertHull); CockpitAlerts.Clear(AlertImpact);
    }

    void SyncPanel()
    {
        if (panel == null || panelIntegrity == null) return;
        float shown = (float)panelIntegrity.GetValue(panel);
        if (lastSynced >= 0f && shown < lastSynced - 0.0001f) integrity = Mathf.Max(0f, integrity - (lastSynced - shown));   // its pressure damage
        panelIntegrity.SetValue(panel, integrity);
        lastSynced = integrity;
    }

    void OnImpact(SubImpact i)
    {
        if (i.source == ImpactSource.Splash || i.strength01 < minimumStrength) return;
        float dmg = i.source == ImpactSource.Megalodon ? UnityEngine.Random.Range(megalodonDamage.x, megalodonDamage.y)
                  : i.source == ImpactSource.Creature ? creatureDamage * i.strength01
                  : rockDamage * i.strength01 * i.strength01;
        integrity = Mathf.Max(0f, integrity - dmg);
        impactAlertUntil = Time.time + impactAlertSeconds;
        CockpitAlerts.Set(AlertImpact, i.source == ImpactSource.Megalodon || i.strength01 > 0.5f ? AlertLevel.Critical : AlertLevel.Warning,
                          i.source == ImpactSource.Megalodon ? "HULL STRUCK - LARGE ANIMAL" : "HULL IMPACT");
        Damaged?.Invoke(dmg, i);
        if (integrity <= 0f && !failed)
        {
            failed = true;
            Debug.LogWarning("[HullIntegrity] Hull integrity 0 %.");
            Failed?.Invoke();
        }
    }

    void Update()
    {
        if (repairPerMinute > 0f && integrity < 100f && !failed) integrity = Mathf.Min(100f, integrity + repairPerMinute / 60f * Time.deltaTime);
        SyncPanel();

        if (Time.time > impactAlertUntil) CockpitAlerts.Clear(AlertImpact);
        if (panel != null) { CockpitAlerts.Clear(AlertHull); return; }   // the dashboard panel posts the hull level warnings
        float v = Integrity01;
        string pct = Mathf.RoundToInt(integrity) + " %";
        if (v < criticalBelow01) CockpitAlerts.Set(AlertHull, AlertLevel.Critical, "HULL BREACH RISK " + pct);
        else if (v < warningBelow01) CockpitAlerts.Set(AlertHull, AlertLevel.Warning, "HULL INTEGRITY " + pct);
        else CockpitAlerts.Clear(AlertHull);
    }

    /// <summary>Back to 100 % (e.g. a new dive).</summary>
    public void Repair()
    {
        integrity = 100f; failed = false;
        if (panel != null) panel.GetType().GetMethod("Repair", System.Type.EmptyTypes)?.Invoke(panel, null);
        lastSynced = -1f;
    }
}
