using UnityEngine;
using UnityEngine.Rendering;
using AbyssalGarden;

/// <summary>
/// Makes the normal objects (Mana One, the crane, the submarine, the OceanViz fish) look like they are in the same
/// water as the Abyssal Garden, and takes the sunlight away as you dive.
///
/// The Abyssal world works out its own light and fog in its own shaders. Normal materials know nothing about that, so
/// Mana One looked sharp and sunny at every depth. While the camera is under water this hands Unity the Abyssal water's
/// fog, all-round light, reflections and sunlight for the camera's depth (the formulas in AbyssalCommon.cginc and
/// OceanAtmosphere.cs). Above the water everything is put back exactly as it was in the scene.
///
/// Nothing to place in the scene: it starts by itself with the Abyssal world. To change the settings, press Play and
/// select "Underwater Scene Match" in the Hierarchy to try values, or add this script to an object in the scene to keep them.
/// </summary>
[DefaultExecutionOrder(1000)]
public class UnderwaterSceneMatch : MonoBehaviour
{
    [Tooltip("Brightness of normal objects under water (1 = the same as the Abyssal world).")]
    [Range(0f, 3f)] public float brightness = 1f;
    [Tooltip("How thick the water looks on normal objects (1 = the same as the Abyssal world).")]
    [Range(0f, 3f)] public float fogAmount = 1f;
    [Tooltip("A little light that always stays, so the submarine's cabin is never pitch black deep down.")]
    [Range(0f, 0.5f)] public float smallestLight = 0.05f;

    [Header("Read-only (for checking)")]
    [SerializeField] bool underwater;
    [SerializeField] float realDepth;
    [SerializeField] float sunBrightness;

    // The same numbers as AbyssalCommon.cginc and OceanAtmosphere.cs.
    static readonly Vector3 KD = new Vector3(.056f, .0245f, .0170f), KDZ = new Vector3(.034f, .023f, .018f), KDF = new Vector3(.043f, .045f, .042f);
    static readonly Vector3 PCOL = new Vector3(.58f, .66f, .98f), SUNC = new Vector3(1.7f, 1.6f, 1.45f), PSIG = new Vector3(.034f, .026f, .022f);
    static readonly Vector3 KDeep = new Vector3(.05f, .022f, .017f);

    // The scene's own look, put back above the water.
    bool changed;
    bool fog;
    FogMode fogMode;
    Color fogColor;
    float fogDensity, reflection;
    SphericalHarmonicsL2 ambient;
    Light sun;
    Color sunColor;
    float sunIntensity;
    bool sunTemperature;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (FindFirstObjectByType<AbyssalWorld>() == null) return;
        if (FindFirstObjectByType<AbyssalURPMatch>() != null || FindFirstObjectByType<UnderwaterSceneMatch>() != null) return;   // already has one
        new GameObject("Underwater Scene Match").AddComponent<UnderwaterSceneMatch>();
    }

    void OnDisable() => Restore();

    void LateUpdate()
    {
        Camera cam = Camera.main;
        AbyssalWorld world = AbyssalWorld.Active;
        underwater = cam != null && world != null && world.Ready && Layout.DesignY(cam.transform.position.y) < 0f;
        if (!underwater) { Restore(); return; }
        Save();

        realDepth = DepthZones.RealDepth(cam.transform.position.y);
        Vector3 p = Layout.ToDesign(cam.transform.position);
        float y = Mathf.Min(p.y, 0f), deep = Mathf.Max(-60f - y, 0f);
        float zx = p.x - Layout.Purple.x, zz = p.z - Layout.Purple.y;
        float z = M.SS(44f, 26f, Mathf.Sqrt(zx * zx + zz * zz));
        float exposure = OceanAtmosphere.Exposure(y);
        float left = OceanAtmosphere.SunLeft(cam.transform.position.y);   // AbyssalWorld: Sun Fades From / Sun Gone At
        Vector3 deepAtt = Exp(-KDeep * deep) * left;
        float glow = Mathf.Lerp(0f, .0012f, M.SS(-90f, -220f, y));

        // The colour of far-away water (looking level), and how fast it hides things.
        Color wc = OceanAtmosphere.WaterColour(y);
        Vector3 water = Vector3.Lerp(new Vector3(wc.r, wc.g, wc.b), PCOL, z);
        Vector3 sigma = Vector3.Lerp(Vector3.Lerp(new Vector3(.058f, .0235f, .0195f), new Vector3(.042f, .016f, .013f), M.SS(-50f, -180f, y)), PSIG, z);
        Vector3 farWater = (Vector3.Scale(water, Exp(Vector3.Lerp(KD, KDF, z) * y - KDeep * deep)) * (1.22f * left) + new Vector3(.02f, .06f, .14f) * glow) * exposure;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogColor = ToColor(farWater).gamma;
        RenderSettings.fogDensity = (0.2126f * sigma.x + 0.7152f * sigma.y + 0.0722f * sigma.z) / Layout.Scale * fogAmount;

        // The all-round light and the sunlight that reach this depth.
        Vector3 k = Vector3.Lerp(KD, KDZ, z);
        Vector3 ambBase = Vector3.Lerp(new Vector3(.22f, .60f, .80f), new Vector3(.34f, .56f, .82f), z);
        Vector3 around = (Vector3.Scale(Vector3.Scale(ambBase, Exp(k * (y * 1.2f))) * (.78f * (.55f + .45f * Mathf.Clamp01(-y / 30f))) + new Vector3(.003f, .010f, .016f), deepAtt)
                          + new Vector3(.10f, .25f, .55f) * (glow * .7f)) * (exposure * brightness);
        var probe = new SphericalHarmonicsL2();
        probe.AddAmbientLight(ToColor(Vector3.Max(around, Vector3.one * smallestLight)));
        // In one of Mana One's rooms: the building's normal indoor light, not the dim light of the water outside.
        bool room = OceanDryZones.Contains(cam.transform.position);
        RenderSettings.ambientProbe = room ? ambient : probe;

        Vector3 light = Vector3.Scale(Vector3.Scale(SUNC, Exp(k * (y / Mathf.Max(.2f, Layout.SunDir.y)))), deepAtt)
                        * ((.5f + .5f * Mathf.Clamp01(-y / 30f)) * exposure * brightness);
        sunBrightness = Mathf.Max(light.x, Mathf.Max(light.y, light.z));
        RenderSettings.reflectionIntensity = room ? reflection : reflection * Mathf.Clamp01(sunBrightness);
        if (sun != null)
        {
            sun.useColorTemperature = false;
            sun.color = sunBrightness > 1e-5f ? ToColor(light / sunBrightness).gamma : Color.black;
            sun.intensity = Mathf.Min(sunBrightness, sunIntensity);
        }
    }

    void Save()
    {
        if (changed) return;
        changed = true;
        fog = RenderSettings.fog; fogMode = RenderSettings.fogMode; fogColor = RenderSettings.fogColor; fogDensity = RenderSettings.fogDensity;
        reflection = RenderSettings.reflectionIntensity;
        ambient = RenderSettings.ambientProbe;
        sun = RenderSettings.sun;
        if (sun != null) { sunColor = sun.color; sunIntensity = sun.intensity; sunTemperature = sun.useColorTemperature; }
    }

    void Restore()
    {
        if (!changed) return;
        changed = false;
        RenderSettings.fog = fog; RenderSettings.fogMode = fogMode; RenderSettings.fogColor = fogColor; RenderSettings.fogDensity = fogDensity;
        RenderSettings.reflectionIntensity = reflection;
        RenderSettings.ambientProbe = ambient;
        if (sun != null) { sun.color = sunColor; sun.intensity = sunIntensity; sun.useColorTemperature = sunTemperature; }
    }

    static Vector3 Exp(Vector3 v) => new Vector3(Mathf.Exp(v.x), Mathf.Exp(v.y), Mathf.Exp(v.z));
    static Color ToColor(Vector3 v) => new Color(v.x, v.y, v.z, 1f);
}
