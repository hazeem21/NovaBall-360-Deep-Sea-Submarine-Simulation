using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// MOVING VOLUMETRIC CLOUDS (URP, VR).
///
/// Draws the "DeepOcean/URP Volumetric Clouds" shader (the URP port of the imported VolClouds) on a big invisible
/// sphere that follows the camera, so the clouds fill the whole sky. Every frame it:
///   - blows the clouds along with the wind (Wind Speed, Wind Direction)
///   - slowly changes their shape (Shape Change Speed)
///   - keeps the cloud layer at its height above the sea (it follows the URP ocean if the sea level moves)
///
/// Created by Tools > Deep Ocean > Add Moving Clouds. Under the water the ocean surface hides the clouds.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class URPVolumetricClouds : MonoBehaviour
{
    [Tooltip("Material using the 'DeepOcean/URP Volumetric Clouds' shader. Change the look (amount, density, brightness, quality) on it.")]
    public Material cloudMaterial;

    [Header("Height (metres above the sea)")]
    [Tooltip("Bottom of the clouds.")]
    public float cloudBase = 500f;
    [Tooltip("Top of the clouds.")]
    public float cloudTop = 1500f;

    [Header("Movement")]
    [Tooltip("How fast the clouds drift across the sky (metres per second). 0 = still.")]
    [Range(0f, 100f)] public float windSpeed = 12f;
    [Tooltip("Where the wind blows TO, in degrees (0 = north / +Z, 90 = east / +X).")]
    [Range(0f, 360f)] public float windDirection = 60f;
    [Tooltip("How fast the clouds change shape while they drift. 0 = they keep their shape.")]
    [Range(0f, 5f)] public float shapeChangeSpeed = 0.4f;
    [Tooltip("Also move the clouds in Edit mode (Scene view).")]
    public bool animateInEditMode = true;

    [Header("Sky dome")]
    [Tooltip("Size of the invisible sphere the clouds are drawn on (metres). Kept inside the camera's far clip plane.")]
    public float domeRadius = 4000f;
    [Tooltip("Leave empty to follow the Main Camera (and the Scene view camera while editing).")]
    public Transform followTarget;

    static readonly int HeightId = Shader.PropertyToID("_H");
    static readonly int OffsetId = Shader.PropertyToID("_CloudOffset");
    static readonly int TimeId = Shader.PropertyToID("_CloudTime");

    Vector3 windOffset;          // how far the wind has carried the clouds (metres)
    float shapeTime;
    double lastEditorTime;
    MaterialPropertyBlock block;
    Mesh dome;

    void OnEnable()
    {
        if (dome == null) dome = BuildDome();
        GetComponent<MeshFilter>().sharedMesh = dome;
        var r = GetComponent<MeshRenderer>();
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.lightProbeUsage = LightProbeUsage.Off;
        r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        r.allowOcclusionWhenDynamic = false;
        if (cloudMaterial != null) r.sharedMaterial = cloudMaterial;
#if UNITY_EDITOR
        lastEditorTime = EditorApplication.timeSinceStartup;
#endif
    }

    void OnDisable()
    {
        if (dome != null) { if (Application.isPlaying) Destroy(dome); else DestroyImmediate(dome); dome = null; }
    }

    void OnValidate()
    {
        cloudTop = Mathf.Max(cloudTop, cloudBase + 10f);
        var r = GetComponent<MeshRenderer>();
        if (r != null && cloudMaterial != null) r.sharedMaterial = cloudMaterial;
    }

    void LateUpdate()
    {
        float dt;
        if (Application.isPlaying) dt = Time.deltaTime;
        else
        {
#if UNITY_EDITOR
            double now = EditorApplication.timeSinceStartup;
            dt = animateInEditMode ? Mathf.Min((float)(now - lastEditorTime), 0.1f) : 0f;
            lastEditorTime = now;
#else
            dt = 0f;
#endif
        }

        // ---- wind: slide the cloud pattern; change its shape slowly ----
        float a = windDirection * Mathf.Deg2Rad;
        Vector3 wind = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * windSpeed;
        windOffset -= wind * dt;                                   // pattern moves WITH the wind
        if (windOffset.sqrMagnitude > 4e10f) windOffset = Vector3.zero;   // keep the numbers small (after ~55 hours)
        shapeTime += dt * shapeChangeSpeed;   // 1 = each layer of detail drifts about 30 m/s on its own (the clouds "boil")
        if (shapeTime > 1e5f) shapeTime = 0f;

        // ---- follow the camera, keep the dome inside its far clip plane ----
        Camera cam = FindCamera(out Vector3 target);
        transform.SetPositionAndRotation(target, Quaternion.identity);
        float radius = domeRadius;
        if (cam != null) radius = Mathf.Min(radius, cam.farClipPlane * 0.9f);
        transform.localScale = Vector3.one * radius;

        // ---- cloud layer height above the sea ----
        float seaY = URPOcean.Instance != null && URPOcean.Instance.isActiveAndEnabled ? URPOcean.Instance.transform.position.y : 0f;

        var r = GetComponent<MeshRenderer>();
        if (block == null) block = new MaterialPropertyBlock();
        r.GetPropertyBlock(block);
        block.SetVector(HeightId, new Vector4(seaY + cloudBase, seaY + cloudTop, 0f, 0f));
        block.SetVector(OffsetId, windOffset);
        block.SetFloat(TimeId, shapeTime);
        r.SetPropertyBlock(block);
    }

    Camera FindCamera(out Vector3 target)
    {
#if UNITY_EDITOR
        if (!Application.isPlaying && SceneView.lastActiveSceneView != null && SceneView.lastActiveSceneView.camera != null)
        {
            target = SceneView.lastActiveSceneView.camera.transform.position;
            return SceneView.lastActiveSceneView.camera;
        }
#endif
        if (followTarget != null) { target = followTarget.position; return Camera.main; }
        Camera c = Camera.main;
        target = c != null ? c.transform.position : transform.position;
        return c;
    }

    // A simple sphere of radius 1 (the clouds are worked out per pixel, so it only needs to cover the sky).
    static Mesh BuildDome()
    {
        const int lon = 32, lat = 16;
        var verts = new Vector3[(lon + 1) * (lat + 1)];
        for (int y = 0; y <= lat; y++)
        {
            float v = Mathf.PI * y / lat;
            for (int x = 0; x <= lon; x++)
            {
                float u = 2f * Mathf.PI * x / lon;
                verts[x + y * (lon + 1)] = new Vector3(Mathf.Sin(v) * Mathf.Cos(u), Mathf.Cos(v), Mathf.Sin(v) * Mathf.Sin(u));
            }
        }
        var tris = new int[lon * lat * 6];
        int k = 0;
        for (int y = 0; y < lat; y++)
            for (int x = 0; x < lon; x++)
            {
                int i0 = x + y * (lon + 1), i1 = i0 + 1, i2 = i0 + lon + 1, i3 = i2 + 1;
                tris[k++] = i0; tris[k++] = i2; tris[k++] = i1;
                tris[k++] = i1; tris[k++] = i2; tris[k++] = i3;
            }
        var m = new Mesh { name = "Cloud Dome", hideFlags = HideFlags.DontSave, vertices = verts, triangles = tris };
        m.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);
        return m;
    }
}
