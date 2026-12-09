using UnityEngine;

/// <summary>
/// Warning lights inside the cockpit: a slow amber pulse for warnings (contact closing, hull damaged) and a
/// fast red pulse for critical danger (megalodon about to strike, a hit, hull breach risk). It adds its own small
/// lights in the cabin and does not change the submarine's own lights, so SubmarineController keeps full control
/// of those. Driven by the encounter stage and by CockpitAlerts (anything any panel or script posts).
/// Put it on the submarine root (the setup tool does this).
/// </summary>
[RequireComponent(typeof(SubmarineMotionState))]
public class CockpitWarningLights : MonoBehaviour
{
    [Tooltip("The pilot's eye (empty = the child named Pilot_Eye_Position). The lights are placed around it.")]
    public Transform pilotEye;
    [Tooltip("Where the warning lights sit, relative to the eye (x right, y up, z forward).")]
    public Vector3[] lightPositions = { new Vector3(0f, 0.42f, 0.25f), new Vector3(0f, -0.55f, 0.65f) };
    [Tooltip("Range of each warning light (m). Small, so only the cabin is lit.")]
    public float range = 2.2f;

    [Header("Colours and strength (URP intensity)")]
    public Color warningColour = new Color(1f, 0.62f, 0.12f);
    public Color criticalColour = new Color(1f, 0.08f, 0.05f);
    public float warningIntensity = 0.8f;
    public float criticalIntensity = 2.2f;
    [Tooltip("Pulses per second.")]
    public float warningRate = 0.6f;
    public float criticalRate = 1.6f;

    [Header("What turns them on")]
    [Tooltip("Also react to alerts posted by other cockpit panels (CockpitAlerts).")]
    public bool followCockpitAlerts = true;

    [Header("Read-only")]
    [SerializeField] AlertLevel level;

    SubmarineMotionState hub;
    Light[] lights;
    float strength, phase;

    void Awake() { hub = GetComponent<SubmarineMotionState>(); }

    void Start()
    {
        if (pilotEye == null)
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
                if (t.name == "Pilot_Eye_Position") { pilotEye = t; break; }
        Transform basis = pilotEye != null ? pilotEye : transform;
        lights = new Light[lightPositions.Length];
        for (int i = 0; i < lightPositions.Length; i++)
        {
            var go = new GameObject("Cockpit Warning Light " + (i + 1));
            go.transform.SetParent(basis, false);
            go.transform.localPosition = lightPositions[i];
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.range = range;
            l.intensity = 0f;
            l.shadows = LightShadows.None;
            l.renderMode = LightRenderMode.ForcePixel;
            l.enabled = false;
            lights[i] = l;
        }
    }

    void OnDisable()
    {
        if (lights != null) foreach (var l in lights) if (l != null) l.enabled = false;
    }

    void Update()
    {
        if (lights == null) return;
        AlertLevel want = AlertLevel.None;
        switch (hub.Stage)
        {
            case EncounterStage.Approaching: want = AlertLevel.Warning; break;
            case EncounterStage.Imminent:
            case EncounterStage.Attacked: want = AlertLevel.Critical; break;
        }
        if (Time.time - hub.LastImpactTime < 1.5f && hub.LastImpact.strength01 > 0.5f) want = AlertLevel.Critical;
        if (followCockpitAlerts && CockpitAlerts.Highest > want) want = CockpitAlerts.Highest;
        if (!hub.Piloting) want = AlertLevel.None;
        level = want;

        bool critical = want >= AlertLevel.Critical;
        bool on = want >= AlertLevel.Warning;
        strength = Mathf.MoveTowards(strength, on ? 1f : 0f, Time.deltaTime * (on ? 3f : 1f));
        phase += Time.deltaTime * (critical ? criticalRate : warningRate);
        float pulse = 0.5f - 0.5f * Mathf.Cos(phase * Mathf.PI * 2f);   // smooth, never a hard strobe
        float intensity = (critical ? criticalIntensity : warningIntensity) * Mathf.Lerp(0.15f, 1f, pulse) * strength;
        Color colour = critical ? criticalColour : warningColour;

        foreach (var l in lights)
        {
            if (l == null) continue;
            l.enabled = intensity > 0.01f;
            l.intensity = intensity;
            l.color = colour;
        }
    }
}
