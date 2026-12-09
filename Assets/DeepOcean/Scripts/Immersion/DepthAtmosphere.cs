using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// The colour and mood of the water by depth, as a URP post-processing Volume layered ON TOP of the Abyssal world's
/// own fog, water colour, light shafts and caustics (those are not changed). One look per ocean zone, blended
/// continuously with depth, and eased over a few seconds, so every transition is gradual:
///   Sunlight (0-200 m) bright blue - Twilight darker blue - Midnight dark - Abyssal very dark - Hadal (the trench).
/// It also reacts to danger and impacts: the edges of the view close in and redden as the megalodon closes in,
/// and an impact gives a brief pulse.
/// Only the settings ticked below are overridden; everything else comes from the scene's own volumes.
/// Put it on the submarine root (the setup tool does this).
/// </summary>
[RequireComponent(typeof(SubmarineMotionState))]
public class DepthAtmosphere : MonoBehaviour
{
    [System.Serializable]
    public class ZoneLook
    {
        public string zone;
        [Tooltip("Colour multiplied over the view (white = no change).")]
        public Color colourFilter = Color.white;
        [Tooltip("Exposure change in stops (negative = darker).")]
        [Range(-2f, 1f)] public float exposure;
        [Range(-60f, 30f)] public float saturation;
        [Range(-40f, 40f)] public float contrast;
        [Tooltip("Darkening of the edges of the view.")]
        [Range(0f, 0.6f)] public float vignette = 0.25f;
    }

    [Tooltip("Master strength (0 = off, 1 = full).")]
    [Range(0f, 1f)] public float intensity = 1f;
    [Tooltip("Priority over the scene's other volumes (higher wins for the settings this one overrides).")]
    public float volumePriority = 20f;
    [Tooltip("Seconds the look takes to follow a depth change (higher = more gradual).")]
    [Range(0.2f, 10f)] public float transitionTime = 3f;

    [Header("One look per zone (Sunlight, Twilight, Midnight, Abyssal, Hadal / trench)")]
    public ZoneLook[] zones =
    {
        new ZoneLook { zone = "Sunlight (0-200 m)",      colourFilter = new Color(0.95f, 1f, 1f),       exposure = 0f,     saturation = 0f,   contrast = 0f, vignette = 0.22f },
        new ZoneLook { zone = "Twilight (200-1,000 m)",  colourFilter = new Color(0.8f, 0.9f, 1f),      exposure = -0.15f, saturation = -10f, contrast = 4f, vignette = 0.27f },
        new ZoneLook { zone = "Midnight (1-4 km)",       colourFilter = new Color(0.68f, 0.8f, 1f),     exposure = -0.25f, saturation = -18f, contrast = 8f, vignette = 0.32f },
        new ZoneLook { zone = "Abyssal (4-6 km)",        colourFilter = new Color(0.62f, 0.74f, 0.98f), exposure = -0.3f,  saturation = -24f, contrast = 10f, vignette = 0.36f },
        new ZoneLook { zone = "Hadal / trench (6-11 km)", colourFilter = new Color(0.56f, 0.66f, 0.92f), exposure = -0.35f, saturation = -30f, contrast = 12f, vignette = 0.42f },
    };

    [Header("What to override")]
    public bool colourAndExposure = true;
    public bool vignette = true;
    [Tooltip("A brief colour fringe on impacts.")]
    public bool impactChromaticAberration = true;
    [Tooltip("A slow, subtle 'looking through water and thick glass' breathing distortion. Off in VR (it can cause discomfort).")]
    public bool glassDistortion = true;
    [Range(0f, 0.1f)] public float glassDistortionAmount = 0.025f;

    [Header("Danger")]
    [Tooltip("Vignette colour at full threat (megalodon about to strike).")]
    public Color dangerColour = new Color(0.35f, 0.02f, 0.02f);
    [Tooltip("Extra vignette at full threat.")]
    [Range(0f, 0.4f)] public float dangerVignette = 0.15f;
    [Tooltip("Size of the impact pulse.")]
    [Range(0f, 1f)] public float impactPulse = 0.6f;

    [Header("Read-only")]
    [SerializeField] float zoneBlend;

    SubmarineMotionState hub;
    Volume volume;
    VolumeProfile profile;
    ColorAdjustments colour;
    Vignette vig;
    ChromaticAberration chroma;
    LensDistortion lens;
    float pulse, blend = -1f;

    void Awake() { hub = GetComponent<SubmarineMotionState>(); }

    void OnEnable()
    {
        if (hub == null) hub = GetComponent<SubmarineMotionState>();
        hub.Impacted += OnImpact;
        if (volume == null) Build();
        volume.enabled = true;
    }

    void OnDisable()
    {
        if (hub != null) hub.Impacted -= OnImpact;
        if (volume != null) volume.enabled = false;
    }

    void OnDestroy()
    {
        if (volume != null) Destroy(volume.gameObject);
        if (profile != null) Destroy(profile);
    }

    void Build()
    {
        var go = new GameObject("Depth Atmosphere Volume (made by DepthAtmosphere)");
        go.transform.SetParent(transform, false);
        volume = go.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = volumePriority;
        profile = ScriptableObject.CreateInstance<VolumeProfile>();
        profile.name = "Depth Atmosphere (runtime)";
        colour = profile.Add<ColorAdjustments>(false);
        vig = profile.Add<Vignette>(false);
        chroma = profile.Add<ChromaticAberration>(false);
        lens = profile.Add<LensDistortion>(false);
        volume.sharedProfile = profile;
    }

    void OnImpact(SubImpact i)
    {
        float s = i.strength01 * (i.source == ImpactSource.Megalodon ? 1.4f : i.source == ImpactSource.Creature ? 0.3f : 1f);
        pulse = Mathf.Max(pulse, Mathf.Clamp01(s));
    }

    void Update()
    {
        if (volume == null) return;
        float dt = Time.deltaTime;
        volume.priority = volumePriority;

        float target = hub.ZoneBlend;
        blend = blend < 0f ? target : Mathf.Lerp(blend, target, 1f - Mathf.Exp(-dt / Mathf.Max(0.05f, transitionTime)));
        zoneBlend = blend;
        Sample(blend, out Color filter, out float expo, out float sat, out float con, out float vigAmount);

        float w = hub.Underwater ? intensity : 0f;
        volume.weight = Mathf.MoveTowards(volume.weight, w, dt * 0.7f);   // fades in after the splash

        pulse = Mathf.MoveTowards(pulse, 0f, dt * 1.6f);
        float threat = hub.Threat01;
        bool vr = UnityEngine.XR.XRSettings.isDeviceActive;

        colour.active = colourAndExposure;
        colour.colorFilter.Override(filter);
        colour.postExposure.Override(expo - pulse * 0.15f * impactPulse);
        colour.saturation.Override(sat);
        colour.contrast.Override(con);

        vig.active = vignette;
        vig.intensity.Override(Mathf.Clamp01(vigAmount + threat * dangerVignette + pulse * 0.15f * impactPulse));
        vig.color.Override(Color.Lerp(Color.black, dangerColour, Mathf.Max(threat * threat, pulse * 0.6f)));
        vig.smoothness.Override(0.5f);

        chroma.active = impactChromaticAberration;
        chroma.intensity.Override(Mathf.Clamp01(pulse * pulse * impactPulse + threat * 0.05f));

        bool distort = glassDistortion && !vr;
        lens.active = distort;
        if (distort)
        {
            float breath = Mathf.Sin(Time.time * 0.35f) * 0.5f + Mathf.Sin(Time.time * 0.13f + 1.3f) * 0.5f;
            lens.intensity.Override(glassDistortionAmount * (0.5f + 0.5f * breath) + pulse * 0.08f * impactPulse);
            lens.scale.Override(1.01f);
        }
    }

    void Sample(float z, out Color filter, out float expo, out float sat, out float con, out float vigAmount)
    {
        if (zones == null || zones.Length == 0) { filter = Color.white; expo = sat = con = 0f; vigAmount = 0.2f; return; }
        int last = zones.Length - 1;
        z = Mathf.Clamp(z, 0f, last + 0.999f);
        // Each zone's look is its middle; blend between the middles of neighbouring zones.
        float f = Mathf.Clamp(z - 0.5f, 0f, last);
        int a = Mathf.FloorToInt(f), b = Mathf.Min(a + 1, last);
        float t = Mathf.SmoothStep(0f, 1f, f - a);
        ZoneLook A = zones[a], B = zones[b];
        filter = Color.Lerp(A.colourFilter, B.colourFilter, t);
        expo = Mathf.Lerp(A.exposure, B.exposure, t);
        sat = Mathf.Lerp(A.saturation, B.saturation, t);
        con = Mathf.Lerp(A.contrast, B.contrast, t);
        vigAmount = Mathf.Lerp(A.vignette, B.vignette, t);
    }
}
