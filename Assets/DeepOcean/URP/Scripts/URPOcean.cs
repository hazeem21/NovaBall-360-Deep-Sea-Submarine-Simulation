using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// URP OCEAN SURFACE – the URP replacement for HDRP's "Ocean, Sea or Lake" water surface.
///
///  - Builds one big round-ish grid mesh (40 km across): very dense close to the camera, sparse far away,
///    so near waves look detailed and the ocean still reaches the horizon.
///  - Follows the camera (only left/right/forward, never up/down), so the ocean feels infinite.
///  - Holds the 4 Gerstner wave settings and sends them to the "DeepOcean/URP Ocean" material every frame.
///  - GetWaterHeight(x, z) gives the same wave height the shader draws, so other scripts can tell
///    whether the camera is above or below the water.
///
/// Attach to an empty GameObject called "Ocean_URP" at Y = 0 and assign the ocean material.
/// (The "Set Up URP Ocean" tool does all of this for you.)
/// </summary>
[ExecuteAlways]
public class URPOcean : MonoBehaviour
{
    public static URPOcean Instance { get; private set; }

    [Header("Look")]
    [Tooltip("Material using the 'DeepOcean/URP Ocean' shader.")]
    public Material oceanMaterial;

    [Header("Mesh")]
    [Tooltip("Distance from the camera to the edge of the ocean mesh (metres).")]
    public float oceanRadius = 20000f;
    [Tooltip("Vertices along each side. 250 = ~62,000 vertices.")]
    [Range(64, 400)] public int resolution = 250;
    [Tooltip("The mesh moves in steps of this size to avoid shimmering waves.")]
    public float snapSize = 4f;

    [Header("Follow")]
    [Tooltip("Leave empty to follow the Main Camera (and the Scene view camera while editing).")]
    public Transform followTarget;
    [Tooltip("While the Abyssal Garden is in the scene, keep the sea level at the garden's height (its surface moves up and down with it).")]
    public bool followAbyssalGarden = true;

    [Header("Waves  (direction X, direction Z, steepness 0-1, wavelength in metres)")]
    [Tooltip("Tip: click the ⋮ menu of this component and choose a 'Sea State' preset.")]
    public Vector4 waveA = new Vector4(1f, 0.2f, 0.06f, 80f);
    public Vector4 waveB = new Vector4(0.3f, 1f, 0.05f, 45f);
    public Vector4 waveC = new Vector4(1f, 1f, 0.05f, 22f);
    public Vector4 waveD = new Vector4(-0.6f, 0.8f, 0.04f, 12f);
    [Tooltip("1 = natural speed. 0 = frozen.")]
    public float waveSpeed = 1f;

    [Header("Read-only")]
    [SerializeField] float maxWaveHeight;   // highest crest above sea level, in metres

    // ---------- Sea state presets (⋮ menu of the component) ----------
    [ContextMenu("Sea State/Calm (≈0.7 m)")]
    void PresetCalm() => SetWaves(0.03f, 0.025f, 0.025f, 0.02f);

    [ContextMenu("Sea State/Moderate (≈1.4 m)  – default")]
    void PresetModerate() => SetWaves(0.06f, 0.05f, 0.05f, 0.04f);

    [ContextMenu("Sea State/Rough (≈2.8 m)")]
    void PresetRough() => SetWaves(0.12f, 0.10f, 0.09f, 0.07f);

    // ---------- Ocean colour presets (⋮ menu of the component) ----------
    [ContextMenu("Ocean Look/Open Pacific (deep blue) – recommended")]
    void LookPacific() => SetLook(new Color(0.02f, 0.11f, 0.20f), new Color(0.20f, 0.62f, 0.62f), new Color(0.10f, 0.55f, 0.50f), 8f, 0.8f);

    [ContextMenu("Ocean Look/Tropical (turquoise)")]
    void LookTropical() => SetLook(new Color(0.02f, 0.20f, 0.30f), new Color(0.25f, 0.80f, 0.75f), new Color(0.15f, 0.75f, 0.60f), 14f, 0.7f);

    [ContextMenu("Ocean Look/Cold North Atlantic (dark grey-green)")]
    void LookAtlantic() => SetLook(new Color(0.03f, 0.08f, 0.09f), new Color(0.18f, 0.40f, 0.38f), new Color(0.12f, 0.40f, 0.35f), 6f, 0.9f);

    void SetLook(Color deep, Color shallow, Color scatter, float depthForDeep, float reflection)
    {
        if (oceanMaterial == null) return;
#if UNITY_EDITOR
        Undo.RecordObject(oceanMaterial, "Ocean look");
#endif
        oceanMaterial.SetColor("_DeepColor", deep);
        oceanMaterial.SetColor("_ShallowColor", shallow);
        oceanMaterial.SetColor("_ScatterColor", scatter);
        oceanMaterial.SetFloat("_DepthMaxDistance", depthForDeep);
        oceanMaterial.SetFloat("_ReflectionStrength", reflection);
        oceanMaterial.SetFloat("_FoamAmount", 0.15f);
#if UNITY_EDITOR
        EditorUtility.SetDirty(oceanMaterial);
#endif
    }

    void SetWaves(float a, float b, float c, float d)
    {
#if UNITY_EDITOR
        Undo.RecordObject(this, "Sea state");
#endif
        waveA = new Vector4(1f, 0.2f, a, 80f);
        waveB = new Vector4(0.3f, 1f, b, 45f);
        waveC = new Vector4(1f, 1f, c, 22f);
        waveD = new Vector4(-0.6f, 0.8f, d, 12f);
    }

    Mesh mesh;
    MeshFilter meshFilter;
    MeshRenderer meshRenderer;
    float oceanTime;
    int builtResolution;
    float builtRadius;

    static readonly int WaveAId = Shader.PropertyToID("_WaveA");
    static readonly int WaveBId = Shader.PropertyToID("_WaveB");
    static readonly int WaveCId = Shader.PropertyToID("_WaveC");
    static readonly int WaveDId = Shader.PropertyToID("_WaveD");
    static readonly int TimeId  = Shader.PropertyToID("_OceanTime");

    // ---------------------------------------------------------------------------------
    void OnEnable()
    {
        Instance = this;
        meshFilter = GetComponent<MeshFilter>();
        if (meshFilter == null) meshFilter = gameObject.AddComponent<MeshFilter>();
        meshRenderer = GetComponent<MeshRenderer>();
        if (meshRenderer == null) meshRenderer = gameObject.AddComponent<MeshRenderer>();
        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        BuildMesh();
    }

    void OnDisable()
    {
        if (Instance == this) Instance = null;
    }

    void OnValidate()
    {
        if (isActiveAndEnabled && (resolution != builtResolution || !Mathf.Approximately(oceanRadius, builtRadius)))
            BuildMesh();
    }

    /// <summary>A grid whose spacing grows with distance: x = sign(u) * u² * radius.</summary>
    void BuildMesh()
    {
        if (mesh == null)
        {
            mesh = new Mesh { name = "URP Ocean Grid", hideFlags = HideFlags.DontSave };
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        }
        mesh.Clear();

        int n = Mathf.Max(8, resolution);
        var vertices = new Vector3[n * n];
        for (int z = 0; z < n; z++)
        for (int x = 0; x < n; x++)
        {
            float u = x / (float)(n - 1) * 2f - 1f;
            float v = z / (float)(n - 1) * 2f - 1f;
            vertices[z * n + x] = new Vector3(Mathf.Sign(u) * u * u * oceanRadius, 0f, Mathf.Sign(v) * v * v * oceanRadius);
        }

        var triangles = new int[(n - 1) * (n - 1) * 6];
        int t = 0;
        for (int z = 0; z < n - 1; z++)
        for (int x = 0; x < n - 1; x++)
        {
            int i = z * n + x;
            triangles[t++] = i;     triangles[t++] = i + n; triangles[t++] = i + 1;
            triangles[t++] = i + 1; triangles[t++] = i + n; triangles[t++] = i + n + 1;
        }

        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        // Huge bounds so the waves (which move vertices in the shader) are never culled.
        mesh.bounds = new Bounds(Vector3.zero, new Vector3(oceanRadius * 2f, 200f, oceanRadius * 2f));
        meshFilter.sharedMesh = mesh;
        if (oceanMaterial != null) meshRenderer.sharedMaterial = oceanMaterial;

        builtResolution = resolution;
        builtRadius = oceanRadius;
    }

    // ---------------------------------------------------------------------------------
    void LateUpdate()
    {
        if (Application.isPlaying) oceanTime += Time.deltaTime * waveSpeed;
#if UNITY_EDITOR
        else oceanTime = (float)EditorApplication.timeSinceStartup * waveSpeed;
#endif
        FollowCamera();
        PushToMaterial();
    }

    void FollowCamera()
    {
        Vector3 target = Vector3.zero;
        bool found = false;
#if UNITY_EDITOR
        if (!Application.isPlaying && SceneView.lastActiveSceneView != null && SceneView.lastActiveSceneView.camera != null)
        { target = SceneView.lastActiveSceneView.camera.transform.position; found = true; }
#endif
        if (!found && followTarget != null) { target = followTarget.position; found = true; }
        if (!found && Camera.main != null) { target = Camera.main.transform.position; found = true; }
        if (!found) return;

        float s = Mathf.Max(0.01f, snapSize);
        Vector3 p = transform.position;
        p.x = Mathf.Round(target.x / s) * s;
        p.z = Mathf.Round(target.z / s) * s;
        // Y stays where you put it (0 = sea level), unless the Abyssal Garden is here: then its sea level is the garden's height.
        if (followAbyssalGarden && AbyssalGarden.AbyssalWorld.Active != null) p.y = AbyssalGarden.Layout.Origin.y;
        transform.position = p;
    }

    void PushToMaterial()
    {
        if (oceanMaterial == null) return;
        if (meshRenderer != null && meshRenderer.sharedMaterial != oceanMaterial) meshRenderer.sharedMaterial = oceanMaterial;
        oceanMaterial.SetVector(WaveAId, waveA);
        oceanMaterial.SetVector(WaveBId, waveB);
        oceanMaterial.SetVector(WaveCId, waveC);
        oceanMaterial.SetVector(WaveDId, waveD);
        oceanMaterial.SetFloat(TimeId, oceanTime);

        // Highest possible crest = sum of the wave amplitudes (steepness / k). The shader uses it for foam.
        maxWaveHeight = Amplitude(waveA) + Amplitude(waveB) + Amplitude(waveC) + Amplitude(waveD);
        oceanMaterial.SetFloat(MaxHeightId, maxWaveHeight);
    }

    static float Amplitude(Vector4 wave) => wave.z * Mathf.Max(wave.w, 0.01f) / (2f * Mathf.PI);
    static readonly int MaxHeightId = Shader.PropertyToID("_WaveMaxHeight");

    // ---------------------------------------------------------------------------------
    /// <summary>
    /// World Y of the water surface at (x, z) – the same waves as the shader.
    /// Gerstner waves also move the surface sideways; two correction steps make the answer accurate.
    /// </summary>
    public float GetWaterHeight(float x, float z)
    {
        Vector2 p = new Vector2(x, z);
        Vector2 guess = p;
        for (int i = 0; i < 2; i++)
        {
            Vector3 off = WaveOffset(guess);
            guess = p - new Vector2(off.x, off.z);
        }
        return transform.position.y + WaveOffset(guess).y;
    }

    Vector3 WaveOffset(Vector2 p)
    {
        return Gerstner(waveA, p) + Gerstner(waveB, p) + Gerstner(waveC, p) + Gerstner(waveD, p);
    }

    Vector3 Gerstner(Vector4 wave, Vector2 p)
    {
        float steepness = wave.z;
        float k = 2f * Mathf.PI / Mathf.Max(wave.w, 0.01f);
        float c = Mathf.Sqrt(9.8f / k);
        Vector2 d = new Vector2(wave.x + 1e-5f, wave.y + 1e-5f).normalized;
        float f = k * (Vector2.Dot(d, p) - c * oceanTime);
        float a = steepness / k;
        return new Vector3(d.x * a * Mathf.Cos(f), a * Mathf.Sin(f), d.y * a * Mathf.Cos(f));
    }
}
