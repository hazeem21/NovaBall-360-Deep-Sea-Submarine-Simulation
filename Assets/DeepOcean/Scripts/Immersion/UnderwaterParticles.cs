using System;
using UnityEngine;

/// <summary>
/// The water you can SEE around the submarine. Everything lives in world space, so it stays in the water while the
/// submarine moves through it: moving forward makes it stream past the windows, turning swings it round the
/// glass, and nothing is animated on its own. Four layers:
///  1. Suspended particles ("marine snow"): more of them the deeper you go; lit by daylight near the surface,
///     only by your headlights in the dark.
///  2. Speed streaks: drifting particles that stretch into short streaks at speed (a strong sense of motion).
///  3. Bubbles: occasional bursts rising past the windows - more when diving, boosting or after a hit.
///  4. Sediment: clouds of silt kicked up when you move close above the seabed (and from rock hits).
///
/// THE COCKPIT STAYS CLEAR: every particle closer than "Clear Radius" to your eyes is invisible (the URP particle
/// shader's camera fading), so nothing floats inside the cabin.
/// Put it on the submarine root (the setup tool does this and makes the materials).
/// </summary>
[RequireComponent(typeof(SubmarineMotionState))]
public class UnderwaterParticles : MonoBehaviour
{
    [Header("Materials (made by the setup tool; empty = made at runtime in the editor)")]
    public Material specksMaterial;
    public Material bubbleMaterial;
    public Material sedimentMaterial;

    [Header("Keep the cockpit clear")]
    [Tooltip("Particles closer than this to the eyes (m) are invisible.")]
    [Range(0.5f, 5f)] public float clearRadius = 1.7f;
    [Tooltip("Over this distance (m) beyond the clear radius they fade in.")]
    [Range(0.1f, 5f)] public float fadeInDistance = 1.3f;
    [Tooltip("The pilot's eye (empty = the child named Pilot_Eye_Position, or the camera).")]
    public Transform pilotEye;

    [Header("1. Suspended particles")]
    public bool suspendedParticles = true;
    [Tooltip("Particles per second near the surface and in the trench (more sediment deeper down).")]
    public Vector2 specksPerSecond = new Vector2(140f, 520f);
    public int maxSpecks = 2600;
    [Tooltip("Size of the box of water around the submarine that is filled (m): width, height, length.")]
    public Vector3 specksBox = new Vector3(26f, 18f, 34f);
    [Tooltip("The box is moved this far ahead of the submarine (m), where you look.")]
    public float specksBoxAhead = 7f;
    public Vector2 speckSize = new Vector2(0.012f, 0.045f);

    [Header("2. Speed streaks")]
    public bool speedStreaks = true;
    [Tooltip("Streak particles per second at cruise speed.")]
    public float streaksPerSecond = 180f;
    public int maxStreaks = 700;
    [Tooltip("How long the streaks get with speed.")]
    [Range(0f, 0.2f)] public float streakStretch = 0.045f;

    [Header("3. Bubbles")]
    public bool bubbles = true;
    [Tooltip("Seconds between random bubble bursts (min, max).")]
    public Vector2 bubbleInterval = new Vector2(6f, 16f);
    public Vector2Int bubblesPerBurst = new Vector2Int(10, 34);
    [Tooltip("Where bubbles leave the hull, relative to the pilot's eye (x right, y up, z forward). Keep them outside the glass.")]
    public Vector3[] bubbleVents =
    {
        new Vector3(-1.1f, -1.0f, 1.9f), new Vector3(1.1f, -1.0f, 1.9f),
        new Vector3(-1.7f, -0.7f, 0.3f), new Vector3(1.7f, -0.7f, 0.3f),
    };
    public Vector2 bubbleSize = new Vector2(0.015f, 0.07f);

    [Header("4. Sediment from the seabed")]
    public bool sediment = true;
    [Tooltip("Below this height above the seabed (m) moving stirs up silt.")]
    public float sedimentHeight = 7f;
    public float sedimentPerSecond = 40f;
    public int maxSediment = 350;

    [Header("Light and colour")]
    [Tooltip("Particle tint near the surface (sunlit) and deep down (in the headlights).")]
    public Color shallowTint = new Color(0.78f, 0.95f, 1f);
    public Color deepTint = new Color(0.92f, 0.94f, 0.9f);
    [Tooltip("Brightness in full daylight.")]
    [Range(0f, 2f)] public float daylightBrightness = 0.45f;
    [Tooltip("Extra brightness while the headlights are on (in the dark, they are the only light).")]
    [Range(0f, 2f)] public float headlightBrightness = 0.55f;
    [Tooltip("Silt colour.")]
    public Color sedimentColour = new Color(0.42f, 0.4f, 0.34f, 0.32f);

    /// <summary>Fired when a burst of bubbles leaves the hull (world position, how many). SubmarineSoundscape listens.</summary>
    public event Action<Vector3, int> BubbleBurst;

    SubmarineMotionState hub;
    ParticleSystem specks, streaks, bubbleSys, silt;
    ParticleSystemRenderer streakRenderer;
    Material specksMat, streakMat, bubbleMat, siltMat;   // runtime instances (tinted per frame)
    float nextBubbles;
    bool wasUnder;
    static Texture2D dotTex, bubbleTex;

    void Awake() { hub = GetComponent<SubmarineMotionState>(); }

    void OnEnable()
    {
        if (hub == null) hub = GetComponent<SubmarineMotionState>();
        hub.Impacted += OnImpact;
    }

    void OnDisable() { if (hub != null) hub.Impacted -= OnImpact; }

    void Start()
    {
        if (pilotEye == null)
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
                if (t.name == "Pilot_Eye_Position") { pilotEye = t; break; }

        specksMat = Instance(specksMaterial, "Immersion Specks", false, true);
        streakMat = Instance(specksMaterial, "Immersion Streaks", false, true);
        bubbleMat = Instance(bubbleMaterial, "Immersion Bubbles", true, true);
        siltMat = Instance(sedimentMaterial, "Immersion Sediment", false, false);

        var root = new GameObject("Underwater Particles").transform;
        root.SetParent(transform, false);

        if (suspendedParticles) specks = MakeSpecks(root);
        if (speedStreaks) streaks = MakeStreaks(root);
        if (bubbles) bubbleSys = MakeBubbles(root);
        if (sediment) silt = MakeSediment();
        nextBubbles = Time.time + UnityEngine.Random.Range(bubbleInterval.x, bubbleInterval.y);
    }

    void OnDestroy()
    {
        if (silt != null) Destroy(silt.gameObject);
        foreach (var m in new[] { specksMat, streakMat, bubbleMat, siltMat }) if (m != null) Destroy(m);
    }

    // A per-object copy of the material (so we can tint it), with the fade distances from this component.
    Material Instance(Material source, string name, bool bubble, bool additive)
    {
        Material m;
        if (source != null) m = new Material(source) { name = name };
        else
        {
            if (dotTex == null) dotTex = ImmersionAssets.MakeSoftDot();
            if (bubbleTex == null) bubbleTex = ImmersionAssets.MakeBubble();
            m = ImmersionAssets.MakeParticleMaterial(name, bubble ? bubbleTex : dotTex, additive, clearRadius, clearRadius + fadeInDistance);
            if (m == null) { Debug.LogWarning("[UnderwaterParticles] URP particle shader not found."); return null; }
        }
        m.SetFloat("_CameraNearFadeDistance", clearRadius);
        m.SetFloat("_CameraFarFadeDistance", clearRadius + fadeInDistance);
        m.SetVector("_CameraFadeParams", new Vector4(clearRadius, 1f / fadeInDistance, 0f, 0f));
        m.EnableKeyword("_FADING_ON");
        return m;
    }

    // ---------------------------------------------------------------- building the systems
    static ParticleSystem NewSystem(Transform parent, string name, Material mat, int max)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;   // the particles stay in the water
        main.maxParticles = max;
        main.loop = true;
        main.playOnAwake = false;
        main.startSpeed = 0f;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.sortingFudge = 10f;
        return ps;
    }

    static Gradient FadeInOut(float inEnd, float outStart, float peak = 1f)
    {
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(peak, inEnd), new GradientAlphaKey(peak, outStart), new GradientAlphaKey(0f, 1f) });
        return g;
    }

    ParticleSystem MakeSpecks(Transform root)
    {
        var ps = NewSystem(root, "Suspended Particles", specksMat, maxSpecks);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(9f, 15f);
        main.startSize = new ParticleSystem.MinMaxCurve(speckSize.x, speckSize.y);
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = specksBox;
        shape.position = new Vector3(0f, 0f, specksBoxAhead);
        var col = ps.colorOverLifetime; col.enabled = true; col.color = FadeInOut(0.15f, 0.8f);
        var noise = ps.noise; noise.enabled = true; noise.strength = 0.06f; noise.frequency = 0.2f; noise.scrollSpeed = 0.05f;
        var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(0f, 0f);
        vel.y = new ParticleSystem.MinMaxCurve(-0.035f, 0.005f);   // marine snow slowly sinks
        vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
        var em = ps.emission; em.rateOverTime = 0f;   // starts when the submarine is under water (see Update)
        ps.Play();
        return ps;
    }

    ParticleSystem MakeStreaks(Transform root)
    {
        var ps = NewSystem(root, "Speed Streaks", streakMat, maxStreaks);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 4f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.05f);
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(specksBox.x * 0.8f, specksBox.y * 0.8f, 18f);
        shape.position = new Vector3(0f, 0f, specksBoxAhead + 14f);   // ahead: they come towards the windows
        var col = ps.colorOverLifetime; col.enabled = true; col.color = FadeInOut(0.2f, 0.7f, 0.8f);
        var em = ps.emission; em.rateOverTime = 0f;
        streakRenderer = ps.GetComponent<ParticleSystemRenderer>();
        streakRenderer.renderMode = ParticleSystemRenderMode.Stretch;
        streakRenderer.lengthScale = 1f;
        streakRenderer.velocityScale = 0f;
        streakRenderer.cameraVelocityScale = 0f;
        ps.Play();
        return ps;
    }

    ParticleSystem MakeBubbles(Transform root)
    {
        var ps = NewSystem(root, "Bubbles", bubbleMat, 400);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(3f, 5.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(bubbleSize.x, bubbleSize.y);
        var em = ps.emission; em.rateOverTime = 0f;
        var shape = ps.shape; shape.enabled = false;
        var force = ps.forceOverLifetime; force.enabled = true; force.space = ParticleSystemSimulationSpace.World;
        force.x = new ParticleSystem.MinMaxCurve(0f, 0f);
        force.y = new ParticleSystem.MinMaxCurve(0.25f, 0.5f);   // buoyancy
        force.z = new ParticleSystem.MinMaxCurve(0f, 0f);
        var limit = ps.limitVelocityOverLifetime; limit.enabled = true; limit.limit = 1.3f; limit.dampen = 0.15f;
        var noise = ps.noise; noise.enabled = true; noise.strength = 0.35f; noise.frequency = 1.4f; noise.scrollSpeed = 0.6f;
        var size = ps.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.8f, 1f, 1.3f));
        var col = ps.colorOverLifetime; col.enabled = true; col.color = FadeInOut(0.05f, 0.75f);
        ps.Play();
        return ps;
    }

    ParticleSystem MakeSediment()
    {
        // Not a child of the submarine: it sits on the seabed under it, level, whatever the hull's angle.
        var ps = NewSystem(null, "Seabed Sediment (Underwater Particles)", siltMat, maxSediment);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(4f, 7f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.6f, 1.8f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.5f);
        var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Hemisphere; shape.radius = 3f;
        shape.rotation = new Vector3(-90f, 0f, 0f);   // hemisphere opens upwards
        var size = ps.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.5f, 1f, 1.6f));
        var col = ps.colorOverLifetime; col.enabled = true; col.color = FadeInOut(0.2f, 0.5f);
        var limit = ps.limitVelocityOverLifetime; limit.enabled = true; limit.limit = 0.3f; limit.dampen = 0.2f;
        var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f);
        var em = ps.emission; em.rateOverTime = 0f;
        ps.Play();
        return ps;
    }

    // ---------------------------------------------------------------- every frame
    void Update()
    {
        bool under = hub.Underwater;
        float depth = hub.RealDepth;
        float deep01 = Mathf.Clamp01(hub.ZoneBlend / 4.5f);
        float daylight = ImmersionAssets.Daylight(depth);
        float lights = hub.HeadlightsOn ? headlightBrightness : 0f;
        float brightness = daylightBrightness * daylight + lights;
        Color tint = Color.Lerp(deepTint, shallowTint, daylight);

        if (specks != null)
        {
            var em = specks.emission;
            em.rateOverTime = under ? Mathf.Lerp(specksPerSecond.x, specksPerSecond.y, deep01) : 0f;
            // Just went under: fill the water around the submarine at once (not in the air before the drop).
            if (under && !wasUnder) { specks.Simulate(8f, true, true); specks.Play(); }
            SetColour(specksMat, tint, brightness);
        }
        wasUnder = under;

        if (streaks != null)
        {
            float sp = hub.Piloting ? Mathf.Clamp01(hub.Speed01) : 0f;
            float fast = Mathf.Max(0f, hub.Speed01 - 1f);   // boosting
            var em = streaks.emission;
            em.rateOverTime = under ? streaksPerSecond * (sp * sp + fast * 0.5f) : 0f;
            streakRenderer.cameraVelocityScale = streakStretch * Mathf.Clamp01(hub.Speed01 * 0.7f);
            SetColour(streakMat, tint, brightness * 0.8f);
        }

        if (bubbleSys != null)
        {
            SetColour(bubbleMat, Color.Lerp(new Color(0.85f, 0.95f, 1f), Color.white, 1f - daylight), Mathf.Max(0.25f, daylight * 0.8f + lights * 0.9f));
            if (under && hub.Piloting)
            {
                // Bubbles come more often while diving (ballast venting) and boosting.
                float busy = Mathf.Clamp01(-hub.Heave01) + Mathf.Clamp01(hub.Speed01 - 1f);
                if (Time.time >= nextBubbles)
                {
                    EmitBubbles(RandomVent(), UnityEngine.Random.Range(bubblesPerBurst.x, bubblesPerBurst.y + 1));
                    float wait = UnityEngine.Random.Range(bubbleInterval.x, bubbleInterval.y);
                    nextBubbles = Time.time + wait / (1f + busy * 2f);
                }
            }
        }

        if (silt != null)
        {
            float h = hub.SeabedDistance;
            var em = silt.emission;
            if (under && hub.Piloting && h >= 0f && h < sedimentHeight)
            {
                float near = 1f - h / sedimentHeight;
                float stir = Mathf.Clamp01(hub.Speed01) + Mathf.Clamp01(-hub.Heave01) * 0.8f + hub.Turbulence01 * 0.5f;
                em.rateOverTime = sedimentPerSecond * near * near * stir;
                silt.transform.SetPositionAndRotation(transform.position + Vector3.down * (h + 1.2f), Quaternion.identity);
            }
            else em.rateOverTime = 0f;
            Color c = sedimentColour;
            float lit = Mathf.Clamp01(daylight * 0.8f + lights * 0.8f + 0.08f);
            SetColour(siltMat, new Color(c.r * lit, c.g * lit, c.b * lit), c.a, true);
        }
    }

    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

    static void SetColour(Material m, Color tint, float alphaOrBrightness, bool alphaBlended = false)
    {
        if (m == null) return;
        // Additive: alpha = how bright. Alpha blended: alpha = how dense.
        Color c = alphaBlended ? new Color(tint.r, tint.g, tint.b, alphaOrBrightness) : new Color(tint.r, tint.g, tint.b, Mathf.Clamp01(alphaOrBrightness));
        m.SetColor(BaseColor, c);
    }

    Vector3 RandomVent()
    {
        Transform basis = pilotEye != null ? pilotEye : transform;
        Vector3 local = bubbleVents != null && bubbleVents.Length > 0 ? bubbleVents[UnityEngine.Random.Range(0, bubbleVents.Length)] : new Vector3(0f, -1f, 1.5f);
        return basis.position + transform.rotation * local;
    }

    /// <summary>Release a burst of bubbles at a world position.</summary>
    public void EmitBubbles(Vector3 worldPos, int count)
    {
        if (bubbleSys == null || count <= 0) return;
        var p = new ParticleSystem.EmitParams();
        for (int i = 0; i < count; i++)
        {
            p.position = worldPos + UnityEngine.Random.insideUnitSphere * 0.25f;
            p.velocity = new Vector3(UnityEngine.Random.Range(-0.15f, 0.15f), UnityEngine.Random.Range(0.3f, 0.8f), UnityEngine.Random.Range(-0.15f, 0.15f));
            p.startLifetime = UnityEngine.Random.Range(3f, 5.5f);
            p.startSize = UnityEngine.Random.Range(bubbleSize.x, bubbleSize.y);
            bubbleSys.Emit(p, 1);
        }
        BubbleBurst?.Invoke(worldPos, count);
    }

    void OnImpact(SubImpact i)
    {
        if (!hub.Underwater && i.source != ImpactSource.Splash) return;
        // Air knocked out of crevices / the splash trail.
        int n = Mathf.RoundToInt(Mathf.Lerp(8f, i.source == ImpactSource.Splash ? 120f : 45f, i.strength01));
        EmitBubbles(i.source == ImpactSource.Splash ? transform.position + Vector3.up * 0.5f : i.point, n);

        if (silt != null && i.source == ImpactSource.Rock)
        {
            var p = new ParticleSystem.EmitParams { position = i.point };
            for (int k = 0; k < Mathf.RoundToInt(10 + 30 * i.strength01); k++)
            {
                p.position = i.point + UnityEngine.Random.insideUnitSphere * 0.8f;
                p.velocity = UnityEngine.Random.insideUnitSphere * 0.6f;
                silt.Emit(p, 1);
            }
        }
    }
}
