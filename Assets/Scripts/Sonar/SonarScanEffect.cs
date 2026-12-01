using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;          // URP: ScriptableRenderPass, UniversalResourceData
using UnityEngine.Rendering.RenderGraphModule;  // URP 17 (Unity 6) draws passes through the Render Graph

/// <summary>
/// Makes each sonar ping VISIBLE in the world: a green shell travels outward from the submarine and
/// lights up the seabed, rocks and creatures as it passes, leaving a short fading echo.
///
/// It listens to BOTH sub scripts, so it works on either submarine:
///   - SubmarineSonar.Pinged          (Erika's DeepOcean sub: Tab / P / joystick trigger)
///   - SubmarineLightAndSonar.OnPing  (the Nova "Orientation Cube" sub)
///
/// URP version (was an HDRP Custom Pass). Each frame, just before a camera renders, we hand URP one
/// extra full-screen pass (SonarScanPass below) that draws the FullScreen/SonarScan material on top of
/// the image. Doing it from code means nobody has to edit the URP Renderer asset, and it works in VR.
///
/// Put it on the submarine root.
/// </summary>
public class SonarScanEffect : MonoBehaviour
{
    [Tooltip("Material using the FullScreen/SonarScan shader.")]
    public Material scanMaterial;
    [Tooltip("How fast the visible ping travels (m/s). Real sound is ~1,500 m/s, which would be instant; this is slowed down so you can see it.")]
    public float speed = 60f;
    [Tooltip("Width of the bright leading edge (m).")]
    public float frontWidth = 2.5f;
    [Tooltip("Length of the fading echo behind the front (m).")]
    public float echoTrail = 25f;
    [ColorUsage(false, true)] public Color colour = new Color(0.25f, 1f, 0.45f);
    [Tooltip("Brightness of the ping (the same at every depth).")]
    public float brightness = 1.5f;

    [Header("Ping visible in open water")]
    [Tooltip("Material using Custom/SonarSpeck: specks in the water that flash as the wave passes.")]
    public Material speckMaterial;
    [Tooltip("Size of the box of specks around the sub (m).")]
    public float speckArea = 120f;
    public int speckCount = 14000;

    // Names of the global shader values both sonar shaders read (set every frame in Update).
    static readonly int OriginId = Shader.PropertyToID("_SonarPingOrigin");
    static readonly int ParamsId = Shader.PropertyToID("_SonarPingParams");
    static readonly int ColorId = Shader.PropertyToID("_SonarPingColor");

    Vector3 origin;          // where the current ping started
    float radius, range;     // how far it has travelled / how far it can go
    bool alive;              // is a ping on screen right now?
    SonarScanPass pass;      // the extra URP pass that draws the wave
    ParticleSystem specks;
    Vector3 lastFillPos;

    void OnEnable()
    {
        // listen to whichever sub is in the scene (subscribing to one that isn't there is harmless)
        SubmarineLightAndSonar.OnPing += StartPing;
        SubmarineSonar.Pinged += StartPing;

        // create the pass once, then ask to be told before every camera renders
        if (scanMaterial != null && pass == null) pass = new SonarScanPass(scanMaterial);
        RenderPipelineManager.beginCameraRendering += AddPassToCamera;
    }

    void OnDisable()
    {
        SubmarineLightAndSonar.OnPing -= StartPing;
        SubmarineSonar.Pinged -= StartPing;
        RenderPipelineManager.beginCameraRendering -= AddPassToCamera;
        Shader.SetGlobalVector(OriginId, Vector4.zero);   // w = 0 means "no ping": shaders draw nothing
    }

    /// <summary>Runs just before each camera renders: give URP our full-screen pass for this frame.</summary>
    void AddPassToCamera(ScriptableRenderContext context, Camera cam)
    {
        if (pass == null) return;
        // only real views (game + scene view), not reflection probes or material previews
        if (cam.cameraType != CameraType.Game && cam.cameraType != CameraType.SceneView) return;
        var data = cam.GetUniversalAdditionalCameraData();
        if (data == null || data.scriptableRenderer == null) return;
        data.scriptableRenderer.EnqueuePass(pass);   // URP forgets queued passes after each frame, so we add it every time
    }

    void Start()
    {
        BuildSpecks();
    }

    /// <summary>World-space particles spread around the sub. They are invisible until the ping passes them.</summary>
    void BuildSpecks()
    {
        if (speckMaterial == null) return;
        var go = new GameObject("Sonar Specks");
        go.transform.SetParent(transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        specks = ps;
        lastFillPos = transform.position;
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;   // specks stay put while the sub moves through them
        main.startLifetime = new ParticleSystem.MinMaxCurve(20f, 30f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.2f, 0.5f);
        main.maxParticles = speckCount;
        main.prewarm = true;
        main.loop = true;
        var em = ps.emission;
        em.rateOverTime = speckCount / 25f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = Vector3.one * speckArea;
        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.sharedMaterial = speckMaterial;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.maxParticleSize = 0.3f;
        ps.Play();
    }

    /// <summary>Start a visible ping from a point. Called by either sub's sonar script.</summary>
    public void StartPing(Vector3 from, float maxRange)
    {
        origin = from;
        range = Mathf.Max(1f, maxRange);
        radius = 0f;
        alive = true;
    }

    void Update()
    {
        // after a big jump (e.g. the zone teleport keys) refill the specks around the new position at once
        if (specks != null && (transform.position - lastFillPos).sqrMagnitude > speckArea * speckArea * 0.25f)
        {
            specks.Clear(true);
            specks.Simulate(25f, true, true);
            specks.Play(true);
            lastFillPos = transform.position;
        }
        if (specks != null && (transform.position - lastFillPos).sqrMagnitude > 1f && Time.frameCount % 30 == 0)
            lastFillPos = Vector3.Lerp(lastFillPos, transform.position, 0.5f);

        // grow the ping, and stop once it has gone past its range plus the fading echo
        if (alive)
        {
            radius += speed * Time.deltaTime;
            if (radius > range + echoTrail) alive = false;
        }
        // hand the numbers to the shaders
        Shader.SetGlobalVector(OriginId, new Vector4(origin.x, origin.y, origin.z, alive ? 1f : 0f));
        Shader.SetGlobalVector(ParamsId, new Vector4(radius, range, frontWidth, echoTrail));
        Shader.SetGlobalVector(ColorId, new Vector4(colour.r, colour.g, colour.b, brightness));
    }

    /// <summary>
    /// The URP pass: draws the scan material over the whole screen, after the scene and before
    /// post-processing (bloom etc.), adding its green on top (the shader uses Blend One One).
    /// </summary>
    class SonarScanPass : ScriptableRenderPass
    {
        readonly Material material;

        // what the draw function needs (Render Graph passes data this way instead of using fields)
        class PassData { public Material material; }

        public SonarScanPass(Material mat)
        {
            material = mat;
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            // the shader reads the depth texture to find where the seabed is, so tell URP to make one
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var resources = frameData.Get<UniversalResourceData>();   // this camera's colour and depth textures

            using (var builder = renderGraph.AddRasterRenderPass<PassData>("Sonar Scan", out var data))
            {
                data.material = material;
                // draw onto the camera image, keeping what is already there (we add to it)
                builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.Write);
                // we read the depth texture inside the shader
                if (resources.cameraDepthTexture.IsValid()) builder.UseTexture(resources.cameraDepthTexture, AccessFlags.Read);

                builder.SetRenderFunc((PassData d, RasterGraphContext ctx) =>
                {
                    // one full-screen triangle with our material (pass 0); scaleBias (1,1,0,0) = whole screen
                    Blitter.BlitTexture(ctx.cmd, new Vector4(1, 1, 0, 0), d.material, 0);
                });
            }
        }
    }
}
