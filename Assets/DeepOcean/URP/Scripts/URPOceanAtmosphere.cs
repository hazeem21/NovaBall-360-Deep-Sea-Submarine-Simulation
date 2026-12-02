using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// URP UNDERWATER + FIVE DEPTH ZONES  (URP replacement for HDRP's underwater effect and OceanZoneManager)
///
/// Every frame it checks the CAMERA against the URPOcean waves:
///   ABOVE water: normal sky, no fog, full sunlight, underwater Volume off.
///   BELOW water: URP fog = the water (colour + density), camera background = water colour,
///                flat dark-blue ambient light, the "Underwater" Volume on (blue colour filter + vignette),
///                and the look blends through the five zones as you go deeper:
///                sunlight fades out by ~1,000 m, colour goes blue -> navy -> black, visibility shrinks.
///
/// It also tracks the current depth / zone of the depth source (the submarine) for UI and creatures.
/// Attach to an empty GameObject "Ocean_Atmosphere_URP" (the "Set Up URP Ocean" tool does this).
/// </summary>
[ExecuteAlways]
public class URPOceanAtmosphere : MonoBehaviour
{
    [Serializable]
    public class DepthLook
    {
        public string label;
        [Tooltip("Depth in real metres where this look is exactly reached.")]
        public float depthMetres;
        [Tooltip("Natural sunlight left (1 = full sun, 0 = none).")]
        [Range(0f, 1f)] public float sunlight = 1f;
        [Tooltip("Colour of the water / fog around you.")]
        public Color waterColour = new Color(0.10f, 0.42f, 0.62f);
        [Tooltip("Fog density. Higher = you see less far. Roughly: visibility (m) ≈ 1.7 / density  (0.035 ≈ 50 m).")]
        public float fogDensity = 0.04f;
        [Tooltip("Brightness of the ambient (non-sun) light underwater.")]
        [Range(0f, 2f)] public float ambient = 1f;

        public DepthLook() { }
        public DepthLook(string label, float depth, float sun, Color water, float fog, float ambient)
        { this.label = label; depthMetres = depth; sunlight = sun; waterColour = water; fogDensity = fog; this.ambient = ambient; }
    }

    [Header("Depth")]
    public OceanScaleSettings scaleSettings;
    [Tooltip("Whose depth decides the ZONE (the submarine). Leave empty to use the camera.")]
    public Transform depthSource;

    [Header("Scene objects")]
    public URPOcean ocean;
    [Tooltip("The Sun (Directional Light).")]
    public Light sun;
    [Tooltip("Sun intensity at the surface (URP units, about 1-2).")]
    public float surfaceSunIntensity = 1.5f;
    [Tooltip("Global Volume with the underwater post-processing (Color Adjustments + Vignette). Its weight is switched 0/1.")]
    public Volume underwaterVolume;

    [Header("How the ocean looks at each depth (blended smoothly)")]
    public List<DepthLook> depthLooks = DefaultLooks();

    [Header("Waterline")]
    [Tooltip("The camera must be this far under (or over) the wave before the look switches. Stops flickering at the waterline.")]
    public float waterlineBuffer = 0.4f;
    [Tooltip("Seconds to fade between the above-water and underwater look.")]
    public float transitionTime = 0.6f;

    [Header("Editor")]
    [Tooltip("Preview the look while NOT playing, following the Scene view camera.")]
    public bool previewInEditMode = true;

    [Header("Read-only (for checking)")]
    [SerializeField] bool cameraUnderwater;
    [SerializeField] float currentDepthMetres;
    [SerializeField] OceanZoneId currentZone;
    [SerializeField] string currentZoneName;

    public float CurrentDepthMetres => currentDepthMetres;
    public OceanZoneId CurrentZone => currentZone;
    public bool CameraUnderwater => cameraUnderwater;
    public event Action<OceanZoneId> ZoneChanged;

    bool hasZone, savedAboveSettings;
    AmbientMode aboveAmbientMode = AmbientMode.Skybox;
    SphericalHarmonicsL2 aboveProbe;
    float underwaterBlend;
    static readonly int UnderwaterColorId = Shader.PropertyToID("_UnderwaterColor");

    static List<DepthLook> DefaultLooks()
    {
        return new List<DepthLook>
        {
            //               label                          depth   sun    water colour                          fog     ambient
            // Fog density ≈ 1.7 / visibility.  Deep water is very CLEAR (just dark), so headlights reach ~25-30 m.
            new DepthLook("Surface (Epipelagic)",              0f, 1.00f, new Color(0.10f, 0.42f, 0.62f),  0.030f, 1.00f),  // ~57 m
            new DepthLook("50 m (Epipelagic)",                50f, 0.45f, new Color(0.07f, 0.33f, 0.52f),  0.032f, 0.70f),  // ~53 m
            new DepthLook("200 m (start Mesopelagic)",       200f, 0.06f, new Color(0.03f, 0.17f, 0.32f),  0.040f, 0.30f),  // ~42 m
            new DepthLook("1,000 m (start Bathypelagic)",   1000f, 0.00f, new Color(0.010f, 0.050f, 0.110f), 0.050f, 0.08f), // ~34 m
            new DepthLook("4,000 m (start Abyssopelagic)",  4000f, 0.00f, new Color(0.004f, 0.016f, 0.040f), 0.055f, 0.05f), // ~31 m
            new DepthLook("6,000 m (start Hadal)",          6000f, 0.00f, new Color(0.002f, 0.008f, 0.020f), 0.060f, 0.04f), // ~28 m
            new DepthLook("11,000 m (trench floor)",       11000f, 0.00f, new Color(0.001f, 0.004f, 0.010f), 0.065f, 0.03f), // ~26 m
        };
    }

    void Reset() { depthLooks = DefaultLooks(); }

    /// <summary>⋮ menu: put the depth looks back to the recommended values (keeps all the other slots).</summary>
    [ContextMenu("Use Recommended Depth Looks")]
    void UseRecommendedLooks()
    {
#if UNITY_EDITOR
        Undo.RecordObject(this, "Depth looks");
#endif
        depthLooks = DefaultLooks();
    }

    // ---------------------------------------------------------------------------------
    void OnEnable()
    {
#if UNITY_EDITOR
        EditorApplication.update += EditorTick;
#endif
    }

    void OnDisable()
    {
#if UNITY_EDITOR
        EditorApplication.update -= EditorTick;
#endif
        ApplyAbove(GetCamera());   // never leave the scene stuck "underwater"
    }

#if UNITY_EDITOR
    void EditorTick()
    {
        if (!Application.isPlaying && previewInEditMode && this != null && isActiveAndEnabled) Refresh();
    }
#endif

    void LateUpdate()
    {
        if (Application.isPlaying) Refresh();
    }

    // ---------------------------------------------------------------------------------
    Camera GetCamera()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying && SceneView.lastActiveSceneView != null && SceneView.lastActiveSceneView.camera != null)
            return SceneView.lastActiveSceneView.camera;
#endif
        return Camera.main;
    }

    void Refresh()
    {
        if (scaleSettings == null || depthLooks == null || depthLooks.Count == 0) return;
        Camera cam = GetCamera();
        if (cam == null) return;

        // ---- Zone tracking (depth of the submarine, or the camera) ----
        Vector3 sourcePos = (Application.isPlaying && depthSource != null) ? depthSource.position : cam.transform.position;
        currentDepthMetres = scaleSettings.WorldYToDepthMetres(sourcePos.y);
        OceanZoneId zone = OceanZones.FromDepth(currentDepthMetres);
        if (!hasZone || zone != currentZone)
        {
            currentZone = zone;
            currentZoneName = OceanZones.Get(zone).displayName;
            hasZone = true;
            if (Application.isPlaying) ZoneChanged?.Invoke(zone);
        }

        // ---- Is the CAMERA under the waves? ----
        // A buffer zone stops passing waves at the waterline from flipping the look on and off.
        Vector3 camPos = cam.transform.position;
        float waterY = ocean != null ? ocean.GetWaterHeight(camPos.x, camPos.z) : scaleSettings.surfaceY;
        if (!cameraUnderwater && camPos.y < waterY - waterlineBuffer) cameraUnderwater = true;
        else if (cameraUnderwater && camPos.y > waterY + waterlineBuffer) cameraUnderwater = false;
        // Inside a dry room of a building (OceanDryZones) you are in air, even below the water line.
        if (cameraUnderwater && OceanDryZones.Contains(camPos)) cameraUnderwater = false;

        // Fade smoothly (like water washing over a lens) instead of switching instantly.
        float dt = Application.isPlaying ? Time.deltaTime : 0.02f;
        underwaterBlend = Mathf.MoveTowards(underwaterBlend, cameraUnderwater ? 1f : 0f, dt / Mathf.Max(0.01f, transitionTime));

        float camDepth = scaleSettings.WorldYToDepthMetres(camPos.y);
        DepthLook look = Evaluate(camDepth);
        ApplyBlend(cam, look, underwaterBlend);
    }

    /// <summary>Mixes the above-water look (u = 0) and the underwater look (u = 1).</summary>
    void ApplyBlend(Camera cam, DepthLook look, float u)
    {
        // Remember the normal sky lighting while fully above water.
        if (u <= 0f || !savedAboveSettings)
        {
            if (u <= 0f && RenderSettings.ambientMode == AmbientMode.Flat)
            {
                // The scene was saved with the underwater light: switch back to sky light first.
                RenderSettings.ambientMode = AmbientMode.Skybox;
                DynamicGI.UpdateEnvironment();
            }
            else if (RenderSettings.ambientMode != AmbientMode.Flat)
            {
                aboveAmbientMode = RenderSettings.ambientMode;
                aboveProbe = RenderSettings.ambientProbe;
                savedAboveSettings = true;
            }
        }

        if (sun != null) sun.intensity = surfaceSunIntensity * Mathf.Lerp(1f, look.sunlight, u);

        // Fog thickens in as you go under
        RenderSettings.fog = u > 0.001f;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = look.waterColour;
        RenderSettings.fogDensity = look.fogDensity * u;

        // Shiny things (creatures, the hull) must not keep reflecting the bright sky in the dark deep sea.
        RenderSettings.reflectionIntensity = Mathf.Lerp(1f, Mathf.Clamp01(look.sunlight * 0.8f + look.ambient * 0.2f), u);

        // Ambient light: blend the sky light into the dim water light
        Color waterAmbient = look.waterColour * look.ambient * 2f;
        var waterProbe = new SphericalHarmonicsL2();
        waterProbe.AddAmbientLight(waterAmbient);
        if (u >= 0.999f)
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = waterAmbient;
            RenderSettings.ambientProbe = waterProbe;
        }
        else if (u > 0.001f)
        {
            RenderSettings.ambientProbe = aboveProbe * (1f - u) + waterProbe * u;
        }
        else
        {
            if (RenderSettings.ambientMode == AmbientMode.Flat) RenderSettings.ambientMode = savedAboveSettings ? aboveAmbientMode : AmbientMode.Skybox;
            if (savedAboveSettings) RenderSettings.ambientProbe = aboveProbe;
        }

        // Background: water colour once mostly under, sky otherwise
        if (cam != null)
        {
            cam.clearFlags = u > 0.5f ? CameraClearFlags.SolidColor : CameraClearFlags.Skybox;
            cam.backgroundColor = look.waterColour;
        }
        if (underwaterVolume != null) underwaterVolume.weight = u;
        if (ocean != null && ocean.oceanMaterial != null) ocean.oceanMaterial.SetColor(UnderwaterColorId, look.waterColour);
    }

    void ApplyAbove(Camera cam)
    {
        underwaterBlend = 0f;
        cameraUnderwater = false;
        RenderSettings.fog = false;
        RenderSettings.reflectionIntensity = 1f;
        if (RenderSettings.ambientMode == AmbientMode.Flat) RenderSettings.ambientMode = savedAboveSettings ? aboveAmbientMode : AmbientMode.Skybox;
        if (savedAboveSettings) RenderSettings.ambientProbe = aboveProbe;
        else DynamicGI.UpdateEnvironment();
        if (cam != null) cam.clearFlags = CameraClearFlags.Skybox;
        if (underwaterVolume != null) underwaterVolume.weight = 0f;
        if (sun != null) sun.intensity = surfaceSunIntensity;
    }

    /// <summary>Finds the two looks either side of this depth and blends them smoothly.</summary>
    DepthLook Evaluate(float depth)
    {
        DepthLook first = depthLooks[0];
        if (depth <= first.depthMetres) return first;
        for (int i = 0; i < depthLooks.Count - 1; i++)
        {
            DepthLook a = depthLooks[i], b = depthLooks[i + 1];
            if (depth <= b.depthMetres)
            {
                float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a.depthMetres, b.depthMetres, depth));
                return new DepthLook("blend", depth,
                    Mathf.Lerp(a.sunlight, b.sunlight, t),
                    Color.Lerp(a.waterColour, b.waterColour, t),
                    Mathf.Lerp(a.fogDensity, b.fogDensity, t),
                    Mathf.Lerp(a.ambient, b.ambient, t));
            }
        }
        return depthLooks[depthLooks.Count - 1];
    }
}
