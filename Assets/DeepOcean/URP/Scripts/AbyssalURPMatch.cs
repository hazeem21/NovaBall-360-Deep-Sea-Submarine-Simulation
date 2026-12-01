using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using AbyssalGarden;

/// <summary>
/// Makes the URP side of the scene look like the Abyssal Garden world around it: the submarine, the OceanViz fish,
/// the underside of the URP ocean, and everything else drawn with normal URP materials.
///
/// URPOceanAtmosphere was made for the old 11 km ocean (10 m of depth per Unity unit), so in the Abyssal scene it
/// thinks the kelp garden is 450 m deep and paints URP objects dark navy, while the Abyssal world lights the same
/// water bright blue. While the camera is under water, this script runs right after URPOceanAtmosphere and replaces
/// its fog, ambient light, sun and water colour with the Abyssal world's own values (the same formulas as
/// AbyssalCommon.cginc and OceanAtmosphere.cs). It also makes every depth read-out use the Abyssal depth zones.
///
/// SURFACE: the URP ocean surface (seen from above the water) is given the Abyssal water's colour and clarity,
/// so the sea you float on and the sea you see through the lower window are the same water. The material's own
/// colours are put back when you stop playing, so the material file is not changed.
///
/// Put it on the same object as URPOceanAtmosphere ("Ocean_Atmosphere_URP").
/// </summary>
[DefaultExecutionOrder(1000)]   // after URPOceanAtmosphere
public class AbyssalURPMatch : MonoBehaviour
{
    [Tooltip("Found automatically on this object.")]
    public URPOceanAtmosphere atmosphere;
    [Tooltip("Point the Sun the same way as the Abyssal world's sun, so shading matches its light rays and caustics.")]
    public bool alignSun = true;
    [Tooltip("Brightness of URP objects compared with the Abyssal world (1 = the same).")]
    [Range(0.25f, 3f)] public float brightness = 1f;
    [Tooltip("Ambient (all-round) light on URP objects compared with the Abyssal world (1 = the same).")]
    [Range(0f, 3f)] public float ambientScale = 1f;
    [Tooltip("Seconds to fade at the waterline.")]
    public float transitionTime = 0.6f;

    [Header("Ocean surface (seen from above the water)")]
    [Tooltip("Colour the URP ocean surface with the Abyssal world's water, so both look like the same sea.")]
    public bool matchOceanSurface = true;
    [Tooltip("How far you can see into the water from above (m) before it turns fully into the deep water colour.")]
    public float surfaceClarity = 25f;
    [Tooltip("How dark the open (deep) water looks from above, compared with the Abyssal water colour.")]
    [Range(0.1f, 1f)] public float deepWaterBrightness = 0.35f;

    [Header("Read-only (for checking)")]
    [SerializeField] bool abyssalWorldFound;
    [SerializeField] float realDepthMetres;
    [SerializeField] Color fogColour;
    [SerializeField] float fogDensity;

    // The same numbers as AbyssalCommon.cginc (KD, KDZ, KDF, PCOL, SUNC, PSIG) and OceanAtmosphere.cs (KDeep, deep zone).
    static readonly Vector3 KD = new Vector3(.056f, .0245f, .0170f), KDZ = new Vector3(.034f, .023f, .018f), KDF = new Vector3(.043f, .045f, .042f);
    static readonly Vector3 PCOL = new Vector3(.58f, .66f, .98f), SUNC = new Vector3(1.7f, 1.6f, 1.45f), PSIG = new Vector3(.034f, .026f, .022f);
    static readonly Vector3 KDeep = new Vector3(.05f, .022f, .017f);
    const float DeepY = -60f;
    static readonly int UnderwaterColorId = Shader.PropertyToID("_UnderwaterColor");
    static readonly int DeepColorId = Shader.PropertyToID("_DeepColor"), ShallowColorId = Shader.PropertyToID("_ShallowColor"),
        ScatterColorId = Shader.PropertyToID("_ScatterColor"), DepthMaxId = Shader.PropertyToID("_DepthMaxDistance");

    // The ocean material's own look, put back when this stops.
    Material surfaceMaterial;
    Color savedDeep, savedShallow, savedScatter;
    float savedDepthMax;

    AbyssalWorld world;
    float nextSearch, blend;
    Light sun;
    Color sunColour;
    bool sunUsedTemperature;
    readonly Dictionary<Light, float> otherLights = new Dictionary<Light, float>();   // the Moon etc., and their normal brightness


    void OnEnable() => OceanScaleSettings.UseAbyssalDepthZones = true;

    void OnDisable()
    {
        OceanScaleSettings.UseAbyssalDepthZones = false;
        RestoreLights();
        RestoreSurface();
    }

    /// <summary>The URP ocean surface in the Abyssal water's colours (sunlit zone, just below the surface).</summary>
    void MatchSurface()
    {
        URPOcean ocean = atmosphere != null ? atmosphere.ocean : null;
        Material m = ocean != null ? ocean.oceanMaterial : null;
        if (m == null) return;
        if (surfaceMaterial != m)
        {
            RestoreSurface();
            surfaceMaterial = m;
            savedDeep = m.GetColor(DeepColorId); savedShallow = m.GetColor(ShallowColorId);
            savedScatter = m.GetColor(ScatterColorId); savedDepthMax = m.GetFloat(DepthMaxId);
        }

        // The Abyssal water colour at the surface (linear, as the Abyssal shaders use it).
        Color water = OceanAtmosphere.WaterColour(-2f);
        Color deep = water * deepWaterBrightness;                    // open water seen from above
        // Shallow water only shows where the sea floor is close under the surface - in this world that is the tropical
        // bay - so the shallow tint is its turquoise; the open sea keeps the deep blue below.
        Color shallow = Color.Lerp(Color.Lerp(water, Color.white, 0.3f), Color.Lerp(OceanAtmosphere.TropicalColour, Color.white, 0.25f),
                                   OceanAtmosphere.TropicalStrength);
        Color scatter = Color.Lerp(water, new Color(0.2f, 0.9f, 0.8f), 0.35f);   // sun through the wave crests
        deep.a = shallow.a = scatter.a = 1f;
        // Material colours are set in gamma (sRGB) space; the Abyssal values are linear.
        m.SetColor(DeepColorId, deep.gamma);
        m.SetColor(ShallowColorId, shallow.gamma);
        m.SetColor(ScatterColorId, scatter.gamma);
        m.SetFloat(DepthMaxId, surfaceClarity);
    }

    void RestoreSurface()
    {
        if (surfaceMaterial == null) return;
        surfaceMaterial.SetColor(DeepColorId, savedDeep);
        surfaceMaterial.SetColor(ShallowColorId, savedShallow);
        surfaceMaterial.SetColor(ScatterColorId, savedScatter);
        surfaceMaterial.SetFloat(DepthMaxId, savedDepthMax);
        surfaceMaterial = null;
    }

    void Start()
    {
        if (atmosphere == null) atmosphere = GetComponent<URPOceanAtmosphere>();
        if (atmosphere == null) atmosphere = FindFirstObjectByType<URPOceanAtmosphere>();
        sun = atmosphere != null ? atmosphere.sun : null;
        if (sun != null)
        {
            sunColour = sun.color;
            sunUsedTemperature = sun.useColorTemperature;
            if (alignSun) sun.transform.rotation = Quaternion.LookRotation(-Layout.SunDir);   // a light shines along its forward
        }
        foreach (Light l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            if (l.type == LightType.Directional && l != sun) otherLights[l] = l.intensity;
    }

    void LateUpdate()
    {
        if (world == null && Time.time >= nextSearch) { world = FindFirstObjectByType<AbyssalWorld>(); nextSearch = Time.time + 1f; }
        abyssalWorldFound = world != null;
        if (matchOceanSurface && world != null && world.Ready) MatchSurface();
        else RestoreSurface();
        Camera cam = Camera.main;
        if (cam == null) return;

        bool under = atmosphere != null && atmosphere.CameraUnderwater && world != null && world.Ready;
        blend = Mathf.MoveTowards(blend, under ? 1f : 0f, Time.deltaTime / Mathf.Max(0.01f, transitionTime));
        if (blend <= 0f) { RestoreLights(); return; }   // above water: URPOceanAtmosphere's normal look

        // ---- the Abyssal water at the camera (as OceanAtmosphere.Apply and AbyssalCommon.cginc work it out) ----
        realDepthMetres = DepthZones.RealDepth(cam.transform.position.y);
        Vector3 cp = cam.transform.position / Layout.Scale;   // the Abyssal water is worked out in design space (World Scale)
        float y = Mathf.Min(cp.y, 0f);
        float zx = cp.x - Layout.Purple.x, zz = cp.z - Layout.Purple.y;                 // the purple sponge garden
        float z = Mathf.Clamp01((44f - Mathf.Sqrt(zx * zx + zz * zz)) / 18f); z = z * z * (3f - 2f * z);
        float exposure = OceanAtmosphere.Exposure(cp.y) * brightness;                    // the eye adapting to the dark
        float deep = Mathf.Max(DeepY - cp.y, 0f);
        Vector3 deepAtt = Exp(-KDeep * deep);
        float deepGlow = Mathf.Lerp(0f, .0012f, M.SS(-90f, -220f, cp.y));

        // Fog: the colour of far-away water looking level (fogIn with a level ray), and how fast it hides things (sigma).
        float trop = OceanAtmosphere.TropicalFactor(cp);   // the tropical bay: turquoise, clearer water
        Vector3 water = Vector3.Lerp(ToV(Color.Lerp(OceanAtmosphere.WaterColour(cp.y), OceanAtmosphere.TropicalColour, trop)), PCOL, z);
        Vector3 sigma = Vector3.Lerp(Vector3.Lerp(new Vector3(.058f, .0235f, .0195f), new Vector3(.042f, .016f, .013f), M.SS(-50f, -180f, cp.y)), PSIG, z)
                        * Mathf.Lerp(1f, OceanAtmosphere.TropicalClarity, trop);
        Vector3 c0 = Vector3.Lerp(KD, KDF, z) * (-y) + KDeep * deep;
        Vector3 fill = Vector3.one - Exp(-sigma * Mathf.Lerp(240f, 380f, OceanAtmosphere.Deepness(cp.y)));
        float day = Mathf.Clamp01(OceanAtmosphere.Daylight);   // time of day (as _AG_Night in AbyssalCommon.cginc)
        Vector3 farWater = Vector3.Scale(Vector3.Scale(water, Exp(-c0)) * (1.22f * day) + new Vector3(.02f, .06f, .14f) * deepGlow, fill) * exposure;

        // Sun and all-round light reaching this depth (sunE and amb in AbyssalCommon.cginc).
        Vector3 k = Vector3.Lerp(KD, KDZ, z);
        float shallow = 0.5f + 0.5f * Mathf.Clamp01(-cp.y / 30f);
        Vector3 sunLight = Vector3.Scale(Vector3.Scale(SUNC, Exp(k * (y / Mathf.Max(0.2f, Layout.SunDir.y)))), deepAtt) * (shallow * exposure * day);
        Vector3 ambBase = Vector3.Lerp(new Vector3(.22f, .60f, .80f), new Vector3(.34f, .56f, .82f), z);
        Vector3 ambient = (Vector3.Scale(Vector3.Scale(ambBase, Exp(k * (y * 1.2f))) * (1.3f * 0.6f * (0.55f + 0.45f * Mathf.Clamp01(-cp.y / 30f)))
                           + new Vector3(.003f, .010f, .016f), deepAtt) * day + new Vector3(.10f, .25f, .55f) * (deepGlow * 0.7f)) * (exposure * ambientScale);

        // ---- hand it to URP (the numbers above are linear; Unity's colour settings are not, hence .gamma) ----
        fogColour = ToColor(farWater).gamma;
        fogDensity = (0.2126f * sigma.x + 0.7152f * sigma.y + 0.0722f * sigma.z) / Layout.Scale;   // per world metre
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Exponential;   // like the Abyssal fog: exp(-sigma * distance)
        RenderSettings.fogColor = Color.Lerp(RenderSettings.fogColor, fogColour, blend);
        RenderSettings.fogDensity = Mathf.Lerp(RenderSettings.fogDensity, fogDensity, blend);

        Color ambientColour = ToColor(ambient);
        if (RenderSettings.ambientMode == AmbientMode.Flat) RenderSettings.ambientLight = Color.Lerp(RenderSettings.ambientLight, ambientColour.gamma, blend);
        var probe = new SphericalHarmonicsL2();
        probe.AddAmbientLight(ambientColour);
        RenderSettings.ambientProbe = RenderSettings.ambientProbe * (1f - blend) + probe * blend;
        RenderSettings.reflectionIntensity = Mathf.Lerp(RenderSettings.reflectionIntensity, Mathf.Clamp01(Lum(sunLight)), blend);

        if (sun != null)
        {
            float peak = Mathf.Max(sunLight.x, Mathf.Max(sunLight.y, sunLight.z));
            sun.useColorTemperature = false;
            sun.color = Color.Lerp(sunColour, peak > 1e-5f ? ToColor(sunLight / peak).gamma : Color.black, blend);
            sun.intensity = Mathf.Lerp(sun.intensity, peak, blend);
        }
        foreach (var pair in otherLights)
            if (pair.Key != null) pair.Key.intensity = pair.Value * (1f - blend);   // no moonlight under the sea

        cam.backgroundColor = Color.Lerp(cam.backgroundColor, fogColour, blend);
        URPOcean ocean = atmosphere.ocean;
        if (ocean != null && ocean.oceanMaterial != null) ocean.oceanMaterial.SetColor(UnderwaterColorId, fogColour);
    }

    void RestoreLights()
    {
        if (sun != null) { sun.color = sunColour; sun.useColorTemperature = sunUsedTemperature; }
        foreach (var pair in otherLights) if (pair.Key != null) pair.Key.intensity = pair.Value;
    }

    static Vector3 Exp(Vector3 v) => new Vector3(Mathf.Exp(v.x), Mathf.Exp(v.y), Mathf.Exp(v.z));
    static Vector3 ToV(Color c) => new Vector3(c.r, c.g, c.b);
    static Color ToColor(Vector3 v) => new Color(v.x, v.y, v.z, 1f);
    static float Lum(Vector3 v) => 0.2126f * v.x + 0.7152f * v.y + 0.0722f * v.z;
}