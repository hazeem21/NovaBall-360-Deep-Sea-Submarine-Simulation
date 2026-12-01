using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// VOLUMETRIC CLOUDS IN THE SKY (LemonSpawn VolClouds, made to work in URP and VR).
///
/// VolClouds draws its clouds on a big sphere around the camera with a ray-marching material. This component does that
/// set-up for every camera (the VR camera, the Scene view): it keeps a hidden cloud sphere centred on the camera that is
/// drawing, sized to fit inside its far clip plane, gives the shader the direction of the scene's Sun, lets the clouds
/// slowly change shape and drift, and hides them while the camera is under the sea.
///
/// Change the look on the material (Cloud Material): Height (from, to) in metres, Scale, Subtract (less = more cloud),
/// Density, Brightness... Lower "Max Detail" if the frame rate drops (the clouds are expensive, twice over in VR).
/// Add it with Abyssal Garden > Add Volumetric Clouds.
/// </summary>
[ExecuteAlways]
[AddComponentMenu("Ocean/Volumetric Clouds Sky")]
public class VolCloudsSky : MonoBehaviour
{
    [Tooltip("The VolClouds material (shader LemonSpawn/VolumetricClouds).")]
    public Material cloudMaterial;
    [Tooltip("The sun the clouds are lit by. Empty = the scene's Sun (Lighting settings), or the brightest directional light.")]
    public Light sun;
    [Tooltip("Radius of the cloud sphere (m). It is made smaller automatically if the camera's far clip plane is closer.")]
    public float radius = 2500f;
    [Tooltip("How fast the clouds change shape (0 = frozen).")]
    public float evolveSpeed = 0.01f;
    [Tooltip("Wind: how fast the clouds drift (x, z), in cloud-pattern units per second.")]
    public Vector2 wind = new Vector2(0.0004f, 0.00015f);
    [Tooltip("Hide the clouds while the camera is below the sea surface.")]
    public bool hideUnderwater = true;
    [Tooltip("Height of the sea surface (m).")]
    public float seaLevel = 0f;

    static readonly int ID_Sun = Shader.PropertyToID("_VC_SunDir"), ID_Time = Shader.PropertyToID("_CloudTime"),
        ID_X = Shader.PropertyToID("_XShift"), ID_Z = Shader.PropertyToID("_ZShift");

    GameObject sphere;
    MeshRenderer sphereRenderer;
    MaterialPropertyBlock mpb;
    float time;
    Vector2 drift;

    void OnEnable()
    {
        RenderPipelineManager.beginCameraRendering += BeforeCamera;
        MakeSphere();
    }

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= BeforeCamera;
        if (sphere != null) DestroyImmediate(sphere);
        sphere = null; sphereRenderer = null;
    }

    void MakeSphere()
    {
        if (sphere != null) return;
        sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphere.name = "VolClouds Sphere";
        sphere.hideFlags = HideFlags.HideAndDontSave;   // made again every time, never saved in the scene
        var col = sphere.GetComponent<Collider>();
        if (col != null) DestroyImmediate(col);
        sphere.transform.SetParent(transform, false);
        sphereRenderer = sphere.GetComponent<MeshRenderer>();
        sphereRenderer.shadowCastingMode = ShadowCastingMode.Off;
        sphereRenderer.receiveShadows = false;
        sphereRenderer.lightProbeUsage = LightProbeUsage.Off;
        sphereRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        sphereRenderer.allowOcclusionWhenDynamic = false;
    }

    void Update()
    {
        float dt = Application.isPlaying ? Time.deltaTime : 0f;
        time += dt * evolveSpeed;   // as the VolClouds example scene (Time.time * 0.01); they change form after ~20
        drift += wind * dt;

        if (sphereRenderer == null) MakeSphere();
        sphereRenderer.sharedMaterial = cloudMaterial;
        mpb ??= new MaterialPropertyBlock();
        float x0 = 0, z0 = 0;
        if (cloudMaterial != null)
        {
            if (cloudMaterial.HasProperty(ID_X)) x0 = cloudMaterial.GetFloat(ID_X);
            if (cloudMaterial.HasProperty(ID_Z)) z0 = cloudMaterial.GetFloat(ID_Z);
        }
        mpb.SetFloat(ID_Time, time);
        mpb.SetFloat(ID_X, x0 + drift.x);
        mpb.SetFloat(ID_Z, z0 + drift.y);
        sphereRenderer.SetPropertyBlock(mpb);

        Light s = sun != null ? sun : RenderSettings.sun;
        if (s == null)
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional && (s == null || l.intensity > s.intensity)) s = l;
        Vector3 toSun = s != null ? -s.transform.forward : new Vector3(0.3f, 0.8f, -0.3f).normalized;
        Shader.SetGlobalVector(ID_Sun, toSun);
    }

    // Before each camera draws: centre the cloud sphere on it (so the clouds are always "around" whoever looks).
    void BeforeCamera(ScriptableRenderContext ctx, Camera cam)
    {
        if (sphere == null || cloudMaterial == null) return;
        if (cam.cameraType != CameraType.Game && cam.cameraType != CameraType.SceneView) return;
        Vector3 p = cam.transform.position;
        bool show = !(hideUnderwater && p.y < seaLevel);
        sphereRenderer.enabled = show;
        if (!show) return;
        float r = Mathf.Min(radius, cam.farClipPlane * 0.45f);
        sphere.transform.position = p;
        sphere.transform.rotation = Quaternion.identity;
        sphere.transform.localScale = Vector3.one * (2f * r) / Mathf.Max(1e-4f, transform.lossyScale.x);
    }
}
