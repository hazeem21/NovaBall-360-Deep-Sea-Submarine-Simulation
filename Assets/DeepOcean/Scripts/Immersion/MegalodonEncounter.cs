using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Directs the megalodon encounter so sound, lights, screen, hull and NOVA ball all tell the same story.
/// It only WATCHES the megalodons (MegalodonChase decides how they hunt) and sets the danger stage on the hub:
///
///   1. Sonar Contact  - a large animal is within sonar range: "UNIDENTIFIED LARGE CONTACT", a sonar warning.
///   2. Hunted         - it has noticed you (your lights) and turns towards you: a low warning drone begins.
///   3. Approaching    - it is closing in: the drone and heavy thumps grow, amber cockpit lights,
///                       "CONTACT CLOSING - KILL LIGHTS AND EVADE".
///   4. Imminent       - it is about to strike: red lights, the alarm, the edges of the view close in,
///                       the water churns (NOVA wobble) as its huge body passes.
///   5. Attacked       - it hits the hull (a physical collision, or its jaws reach the hull): a heavy impact,
///                       camera shake, NOVA jolt, the submarine is shoved aside, hull integrity drops.
///   6. Escaping       - it lost you (lights off, out of sight): "CONTACT LOST", everything calms down slowly.
///
/// Put it on the submarine root (the setup tool does this). It finds the megalodons (MegalodonChase) by itself.
/// </summary>
[RequireComponent(typeof(SubmarineMotionState))]
public class MegalodonEncounter : MonoBehaviour
{
    public static MegalodonEncounter Instance { get; private set; }

    [Header("Ranges (metres; multiplied by the World Scale like MegalodonChase)")]
    [Tooltip("The sonar picks up a megalodon within this distance.")]
    public float sonarRange = 160f;
    [Tooltip("Hunting and closer than this: 'Approaching'.")]
    public float approachRange = 70f;
    [Tooltip("Hunting and closer than this: 'Imminent'.")]
    public float imminentRange = 22f;
    [Tooltip("Its body within this distance of the hull counts as a hit, even without a physical collision.")]
    public float biteReach = 2.5f;
    public bool scaleWithWorld = true;

    [Header("Attack")]
    [Tooltip("Seconds between two hits.")]
    public float attackCooldown = 6f;
    [Tooltip("How hard a hit shoves the submarine (m/s).")]
    public float shoveSpeed = 3.5f;
    [Tooltip("Turbulence (0-1) felt as its huge body passes close by.")]
    [Range(0f, 1f)] public float wakeTurbulence = 0.7f;
    [Tooltip("Seconds the 'Attacked' stage lasts after a hit.")]
    public float attackedSeconds = 4f;
    [Tooltip("Seconds of calm-down after it gives up.")]
    public float escapeSeconds = 8f;

    [Header("Read-only")]
    [SerializeField] EncounterStage stage;
    [SerializeField] float nearestDistance = -1f;
    [SerializeField] bool hunting;
    [SerializeField] float closingSpeed;
    [SerializeField] int megalodonsFound;

    /// <summary>Distance (m) from the hull to the nearest megalodon's body, or -1 if none.</summary>
    public float NearestDistance => nearestDistance;
    public bool AnyHunting => hunting;
    public EncounterStage Stage => stage;
    public float ClosingSpeed => closingSpeed;

    SubmarineMotionState hub;
    SubmarineInertia inertia;
    readonly List<MegalodonChase> megs = new List<MegalodonChase>();
    MegalodonChase nearest;
    float nextFind, lastAttack = -999f, stageUntil, threat, lastDistance = -1f;

    void Awake() { hub = GetComponent<SubmarineMotionState>(); inertia = GetComponent<SubmarineInertia>(); }

    void OnEnable()
    {
        Instance = this;
        if (hub == null) hub = GetComponent<SubmarineMotionState>();
        hub.Impacted += OnImpact;
    }

    void OnDisable()
    {
        if (hub != null) { hub.Impacted -= OnImpact; hub.Stage = EncounterStage.Calm; hub.Threat01 = 0f; }
        foreach (var id in new[] { "megContact", "megAction", "megAttack" }) CockpitAlerts.Clear(id);
        if (Instance == this) Instance = null;
    }

    float K => scaleWithWorld ? Mathf.Max(1f, AbyssalGarden.Layout.Scale) : 1f;

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        if (Time.time >= nextFind)
        {
            nextFind = Time.time + 3f;
            megs.Clear();
            megs.AddRange(FindObjectsByType<MegalodonChase>(FindObjectsSortMode.None));
            megalodonsFound = megs.Count;
        }

        // ---- Nearest megalodon (distance from its body to the hull) ----
        Vector3 sub = transform.position;
        float best = float.MaxValue;
        MegalodonChase bestMeg = null;
        bool anyHunting = false;
        foreach (var m in megs)
        {
            if (m == null || !m.isActiveAndEnabled) continue;
            anyHunting |= m.IsHunting;
            float d = BodyDistance(m, sub);
            if (d < best) { best = d; bestMeg = m; }
        }
        nearest = bestMeg;
        hunting = anyHunting;
        nearestDistance = bestMeg != null ? best : -1f;
        closingSpeed = lastDistance >= 0f && nearestDistance >= 0f
            ? Mathf.Lerp(closingSpeed, (lastDistance - nearestDistance) / dt, 1f - Mathf.Exp(-dt * 3f)) : 0f;
        lastDistance = nearestDistance;

        bool piloting = hub.Piloting && hub.Underwater;
        float k = K;

        // ---- Its jaws reach the hull (when no physical collision registered it) ----
        if (piloting && nearest != null && nearest.IsHunting && nearestDistance >= 0f && nearestDistance < biteReach * Mathf.Sqrt(k)
            && Time.time - lastAttack > attackCooldown)
        {
            Vector3 hitPoint = ClosestBodyPoint(nearest, sub);
            hub.ReportImpact(8f, hitPoint, ImpactSource.Megalodon);   // OnImpact below does the rest
        }

        // ---- Stage ----
        EncounterStage want = EncounterStage.Calm;
        if (piloting && nearestDistance >= 0f)
        {
            if (hunting)
            {
                if (nearestDistance < imminentRange * k) want = EncounterStage.Imminent;
                else if (nearestDistance < approachRange * k) want = EncounterStage.Approaching;
                else want = EncounterStage.Hunted;
            }
            else if (nearestDistance < sonarRange * k) want = EncounterStage.SonarContact;
        }
        if (Time.time < stageUntil && stage == EncounterStage.Attacked && want != EncounterStage.Calm) want = EncounterStage.Attacked;
        if (stage >= EncounterStage.Hunted && !hunting && want <= EncounterStage.SonarContact && stage != EncounterStage.Escaping)
        {
            want = EncounterStage.Escaping;   // it gave up
            stageUntil = Time.time + escapeSeconds;
        }
        else if (stage == EncounterStage.Escaping && Time.time < stageUntil && !hunting) want = EncounterStage.Escaping;
        stage = want;
        hub.Stage = stage;

        // ---- Threat 0..1 (rises quickly, falls slowly) ----
        float t = 0f;
        switch (stage)
        {
            case EncounterStage.SonarContact: t = 0.12f; break;
            case EncounterStage.Hunted: t = 0.3f; break;
            case EncounterStage.Approaching:
            case EncounterStage.Imminent:
                t = Mathf.Lerp(0.45f, 1f, Mathf.InverseLerp(approachRange * k, imminentRange * k * 0.5f, nearestDistance)); break;
            case EncounterStage.Attacked: t = 1f; break;
            case EncounterStage.Escaping: t = 0.15f * Mathf.Clamp01((stageUntil - Time.time) / escapeSeconds); break;
        }
        threat = Mathf.MoveTowards(threat, t, dt * (t > threat ? 0.8f : 0.12f));
        hub.Threat01 = threat;

        // ---- Its wake: rough water as the huge body passes close ----
        if (piloting && nearestDistance >= 0f && nearestDistance < imminentRange * k)
        {
            float close = 1f - nearestDistance / (imminentRange * k);
            hub.ExternalTurbulence = Mathf.Max(hub.ExternalTurbulence, wakeTurbulence * close);
        }

        UpdateAlerts(piloting);
    }

    void UpdateAlerts(bool piloting)
    {
        if (!piloting) { CockpitAlerts.Clear("megContact"); CockpitAlerts.Clear("megAction"); return; }
        string dist = nearestDistance >= 0f ? $" {Mathf.RoundToInt(nearestDistance / K)} m" : "";
        switch (stage)
        {
            case EncounterStage.SonarContact:
                CockpitAlerts.Set("megContact", AlertLevel.Info, "SONAR: UNIDENTIFIED LARGE CONTACT" + dist);
                CockpitAlerts.Clear("megAction"); break;
            case EncounterStage.Hunted:
                CockpitAlerts.Set("megContact", AlertLevel.Warning, "LARGE CONTACT TURNING TOWARDS US" + dist);
                CockpitAlerts.Set("megAction", AlertLevel.Info, "LIGHTS DRAW IT IN - CONSIDER LIGHTS OFF"); break;
            case EncounterStage.Approaching:
                CockpitAlerts.Set("megContact", AlertLevel.Warning, "CONTACT CLOSING" + dist);
                CockpitAlerts.Set("megAction", hub.HeadlightsOn ? AlertLevel.Warning : AlertLevel.Info,
                                  hub.HeadlightsOn ? "KILL THE LIGHTS AND EVADE" : "LIGHTS OFF - KEEP MOVING AWAY"); break;
            case EncounterStage.Imminent:
            case EncounterStage.Attacked:
                CockpitAlerts.Set("megContact", AlertLevel.Critical, "COLLISION IMMINENT" + dist);
                CockpitAlerts.Set("megAction", AlertLevel.Critical, hub.HeadlightsOn ? "LIGHTS OFF - EVADE NOW" : "EVADE - MOVE AWAY"); break;
            case EncounterStage.Escaping:
                CockpitAlerts.Set("megContact", AlertLevel.Info, "CONTACT LOST");
                CockpitAlerts.Clear("megAction"); break;
            default:
                CockpitAlerts.Clear("megContact"); CockpitAlerts.Clear("megAction"); break;
        }
        if (Time.time - lastAttack > attackedSeconds) CockpitAlerts.Clear("megAttack");
    }

    void OnImpact(SubImpact i)
    {
        if (i.source != ImpactSource.Megalodon) return;
        if (Time.time - lastAttack < 1f) return;
        lastAttack = Time.time;
        stage = EncounterStage.Attacked;
        stageUntil = Time.time + attackedSeconds;
        hub.Stage = stage;
        threat = 1f;
        hub.Threat01 = 1f;
        hub.ExternalTurbulence = 1f;
        CockpitAlerts.Set("megAttack", AlertLevel.Critical, "MEGALODON ATTACK");

        // Shove the submarine away from the hit (and a little sideways, as the body sweeps past).
        if (inertia != null)
        {
            Vector3 away = -transform.TransformDirection(i.localDirection);
            Vector3 sweep = nearest != null && nearest.TryGetComponent(out OceanVizSchool school) && school.Count > 0 && school.Members[0] != null
                ? school.Members[0].transform.forward : Vector3.zero;
            inertia.Shove((away + sweep * 0.5f).normalized * shoveSpeed);
        }
    }

    static float BodyDistance(MegalodonChase m, Vector3 sub)
    {
        if (!m.TryGetComponent(out OceanVizSchool school) || school.Count == 0) return Vector3.Distance(m.transform.position, sub);
        float best = float.MaxValue;
        var members = school.Members;
        for (int i = 0; i < members.Count; i++)
        {
            var f = members[i];
            if (f == null) continue;
            // Treat the body as a capsule along its length.
            float half = f.BodyLength * 0.5f;
            Vector3 a = f.transform.position + f.transform.forward * half, b = f.transform.position - f.transform.forward * half;
            float d = DistanceToSegment(sub, a, b) - f.BodyLength * 0.12f;
            best = Mathf.Min(best, Mathf.Max(0f, d));
        }
        return best < float.MaxValue ? best : Vector3.Distance(school.Centre, sub);
    }

    static Vector3 ClosestBodyPoint(MegalodonChase m, Vector3 sub)
    {
        if (!m.TryGetComponent(out OceanVizSchool school) || school.Count == 0 || school.Members[0] == null) return m.transform.position;
        var f = school.Members[0];
        float half = f.BodyLength * 0.5f;
        Vector3 a = f.transform.position + f.transform.forward * half, b = f.transform.position - f.transform.forward * half;
        Vector3 ab = b - a;
        float t = Mathf.Clamp01(Vector3.Dot(sub - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
        return a + ab * t;
    }

    static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a;
        float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
        return Vector3.Distance(p, a + ab * t);
    }
}
