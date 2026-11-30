using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Drives the "DeepOcean/URP Underwater Light" full-screen effect: CAUSTICS on the seabed / rocks / hull
/// and GOD RAYS in the water, like the sunlit shallow ocean of the "Abyssal Garden" demo.
///
/// Every frame it sends the sun direction and colour, the sea level, the water colour and whether the camera
/// is underwater (from URPOceanAtmosphere) to the shader. Both effects fade out with depth automatically.
///
/// Put it on Ocean_Atmosphere_URP (the "Abyssal Look" tool does this).
/// The effect itself is drawn by a "Full Screen Pass Renderer Feature" on PC_Renderer (see the guide).
/// </summary>
[ExecuteAlways]
public class UnderwaterLightController : MonoBehaviour
{
    [Header("References")]
    public URPOceanAtmosphere atmosphere;
    public Light sun;
    public URPOcean ocean;

    [Header("Caustics (light patterns on the seabed)")]
    [Range(0f, 4f)] public float causticStrength = 1.4f;
    [Tooltip("Size of one caustic cell in metres.")]
    public float causticScale = 2.2f;
    [Tooltip("Caustics fade out over this depth (m) below the surface.")]
    public float causticFadeDepth = 35f;
    [Tooltip("Rainbow colour split at the edges of the caustic lines.")]
    [Range(0f, 0.2f)] public float chromatic = 0.06f;
    [Tooltip("How fast the caustics move.")]
    public float causticSpeed = 1f;

    [Header("God rays (light shafts in the water)")]
    [Range(0f, 3f)] public float rayStrength = 0.9f;
    [Tooltip("How far in front of the camera the shafts are visible (m).")]
    public float rayLength = 60f;
    [Tooltip("The shafts fade out over this depth (m) below the surface.")]
    public float rayFadeDepth = 60f;

    [Tooltip("Show the effect in the Scene view while not playing.")]
    public bool previewInEditMode = true;

    static readonly int UnderwaterId = Shader.PropertyToID("_UW_Underwater");
    static readonly int SurfaceYId   = Shader.PropertyToID("_UW_SurfaceY");
    static readonly int SunDirId     = Shader.PropertyToID("_UW_SunDir");
    static readonly int SunColorId   = Shader.PropertyToID("_UW_SunColor");
    static readonly int WaterColorId = Shader.PropertyToID("_UW_WaterColor");
    static readonly int TimeId       = Shader.PropertyToID("_UW_Time");
    static readonly int CStrengthId  = Shader.PropertyToID("_UW_CausticStrength");
    static readonly int CScaleId     = Shader.PropertyToID("_UW_CausticScale");
    static readonly int CFadeId      = Shader.PropertyToID("_UW_CausticFadeDepth");
    static readonly int RStrengthId  = Shader.PropertyToID("_UW_RayStrength");
    static readonly int RLengthId    = Shader.PropertyToID("_UW_RayLength");
    static readonly int RFadeId      = Shader.PropertyToID("_UW_RayFadeDepth");
    static readonly int ChromaticId  = Shader.PropertyToID("_UW_Chromatic");

    float underwaterSmooth;

    void OnEnable()
    {
        if (atmosphere == null) atmosphere = GetComponent<URPOceanAtmosphere>();
    }

    void OnDisable()
    {
        Shader.SetGlobalFloat(UnderwaterId, 0f);   // switch the effect off
    }

    void LateUpdate()
    {
        if (!Application.isPlaying && !previewInEditMode) { Shader.SetGlobalFloat(UnderwaterId, 0f); return; }

        bool under = atmosphere != null && atmosphere.CameraUnderwater;
        underwaterSmooth = Mathf.MoveTowards(underwaterSmooth, under ? 1f : 0f, Time.deltaTime > 0f ? Time.deltaTime * 3f : 1f);
        Shader.SetGlobalFloat(UnderwaterId, underwaterSmooth);

        float surfaceY = ocean != null ? ocean.transform.position.y : 0f;
        Shader.SetGlobalFloat(SurfaceYId, surfaceY);

        Vector3 toSun = sun != null ? -sun.transform.forward : new Vector3(0.3f, 0.9f, 0.2f).normalized;
        if (toSun.y < 0.15f) toSun = new Vector3(toSun.x, 0.15f, toSun.z).normalized;   // sun below the horizon: keep a little light
        Shader.SetGlobalVector(SunDirId, toSun);

        // The atmosphere dims the Sun with depth, so the sun colour here already fades in the deep.
        Color sunCol = sun != null ? sun.color * (sun.useColorTemperature ? Mathf.CorrelatedColorTemperatureToRGB(sun.colorTemperature) : Color.white) * sun.intensity
                                   : new Color(1.7f, 1.6f, 1.45f);
        Shader.SetGlobalVector(SunColorId, new Vector3(sunCol.r, sunCol.g, sunCol.b));
        Shader.SetGlobalVector(WaterColorId, (Vector4)RenderSettings.fogColor);

        float time = Application.isPlaying ? Time.time : (float)EditorTime();
        Shader.SetGlobalFloat(TimeId, time * causticSpeed);
        Shader.SetGlobalFloat(CStrengthId, causticStrength);
        Shader.SetGlobalFloat(CScaleId, causticScale);
        Shader.SetGlobalFloat(CFadeId, causticFadeDepth);
        Shader.SetGlobalFloat(RStrengthId, rayStrength);
        Shader.SetGlobalFloat(RLengthId, rayLength);
        Shader.SetGlobalFloat(RFadeId, rayFadeDepth);
        Shader.SetGlobalFloat(ChromaticId, chromatic);
    }

    static double EditorTime()
    {
#if UNITY_EDITOR
        return EditorApplication.timeSinceStartup;
#else
        return Time.time;
#endif
    }
}
