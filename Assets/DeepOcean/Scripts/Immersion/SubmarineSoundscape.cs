using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The sound of being inside a deep-sea research submarine, driven by its REAL motion (SubmarineMotionState).
/// Sounds are made in code by ProceduralSubAudio; drop your own clip into any slot to use it instead.
///
///  Ambience   engine hum (rear), machinery (pumps, fans), quiet electronics (dashboard), hull creaks around you,
///             water outside the hull, the deep ocean's rumble (louder and lower the deeper you go),
///             distant animal calls far out in the water.
///  Movement   engine pitch and load follow speed and acceleration, propeller wash grows with speed,
///             hydraulic servos whine while turning, water rushes louder and brighter the faster you go,
///             rough water rumbles against the hull.
///  Danger     sonar contact warning, a low tension drone and heavy thumps as the megalodon closes in,
///             the emergency alarm, hull impacts (boom + ringing steel), proximity beeps near rock.
/// Sounds inside the cabin come from where their machines are (3D), outside sounds are muffled by the hull.
/// It stays silent until the submarine is released into the water. The existing OceanAudioManager
/// (waves, splash, whale song, sonar ping, collision) keeps playing alongside it.
/// </summary>
[RequireComponent(typeof(SubmarineMotionState))]
public class SubmarineSoundscape : MonoBehaviour
{
    [Tooltip("Master volume of everything below.")]
    [Range(0f, 1f)] public float masterVolume = 0.85f;
    [Tooltip("The pilot's eye (empty = the child named Pilot_Eye_Position). Cabin sounds are placed around it.")]
    public Transform pilotEye;

    [Header("Ambience volumes")]
    [Range(0f, 1f)] public float engineVolume = 0.45f;
    [Range(0f, 1f)] public float machineryVolume = 0.16f;
    [Range(0f, 1f)] public float electronicsVolume = 0.07f;
    [Range(0f, 1f)] public float waterVolume = 0.35f;
    [Range(0f, 1f)] public float deepRumbleVolume = 0.5f;
    [Range(0f, 1f)] public float creakVolume = 0.45f;
    [Range(0f, 1f)] public float distantCallsVolume = 0.25f;

    [Header("Movement volumes")]
    [Range(0f, 1f)] public float propellerVolume = 0.35f;
    [Range(0f, 1f)] public float servoVolume = 0.18f;
    [Range(0f, 1f)] public float turbulenceVolume = 0.4f;
    [Range(0f, 1f)] public float bubbleVolume = 0.35f;
    [Tooltip("Engine pitch at rest and at full boost.")]
    public Vector2 enginePitch = new Vector2(0.82f, 1.3f);

    [Header("Danger volumes")]
    [Range(0f, 1f)] public float impactVolume = 0.9f;
    [Range(0f, 1f)] public float alarmVolume = 0.32f;
    [Range(0f, 1f)] public float sonarWarningVolume = 0.5f;
    [Range(0f, 1f)] public float tensionVolume = 0.6f;
    [Range(0f, 1f)] public float thumpVolume = 0.8f;
    [Tooltip("Beep faster as rock gets closer (like a parking sensor).")]
    public bool proximityBeeps = true;
    [Range(0f, 1f)] public float proximityBeepVolume = 0.12f;
    [Tooltip("Beeps start when rock is closer than this (m).")]
    public float proximityBeepRange = 5f;

    [Header("Timing")]
    [Tooltip("Seconds between hull creaks near the surface (min, max).")]
    public Vector2 creakIntervalShallow = new Vector2(25f, 55f);
    [Tooltip("Seconds between hull creaks in the deepest water (min, max). Diving makes them come sooner.")]
    public Vector2 creakIntervalDeep = new Vector2(7f, 18f);
    public Vector2 distantCallInterval = new Vector2(35f, 90f);

    [Header("Your own clips (optional - empty slots are synthesised)")]
    public AudioClip engineClip, machineryClip, electronicsClip, waterClip, propellerClip, servoClip,
                     deepRumbleClip, turbulenceClip, tensionClip, alarmClip, sonarWarningClip, thumpClip, proximityClip;
    public AudioClip[] creakClips, impactClips, heavyImpactClips, bubbleClips, distantCallClips;

    [Header("Read-only")]
    [SerializeField] bool alarmOn;

    SubmarineMotionState hub;
    UnderwaterParticles particles;
    HullIntegrity hull;
    AudioSource engine, machinery, electronics, water, propeller, servo, rumble, turbulence, tension, alarm;
    AudioLowPassFilter waterFilter;
    readonly List<AudioSource> pool = new List<AudioSource>();
    int poolNext;
    float master, nextCreak, nextCall, nextThump, nextBeep, pendingCreakAt = -1f;
    EncounterStage lastStage;
    bool built;

    void Awake() { hub = GetComponent<SubmarineMotionState>(); }

    void OnEnable()
    {
        if (hub == null) hub = GetComponent<SubmarineMotionState>();
        hub.Impacted += OnImpact;
        particles = GetComponent<UnderwaterParticles>();
        if (particles != null) particles.BubbleBurst += OnBubbles;
    }

    void OnDisable()
    {
        if (hub != null) hub.Impacted -= OnImpact;
        if (particles != null) particles.BubbleBurst -= OnBubbles;
    }

    void Start()
    {
        if (pilotEye == null)
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
                if (t.name == "Pilot_Eye_Position") { pilotEye = t; break; }
        hull = GetComponent<HullIntegrity>();
        Build();
    }

    // ------------------------------------------------------------------ set-up
    void Build()
    {
        float t0 = Time.realtimeSinceStartup;
        if (engineClip == null) engineClip = ProceduralSubAudio.EngineHum();
        if (machineryClip == null) machineryClip = ProceduralSubAudio.Machinery();
        if (electronicsClip == null) electronicsClip = ProceduralSubAudio.Electronics();
        if (waterClip == null) waterClip = ProceduralSubAudio.WaterFlow();
        if (propellerClip == null) propellerClip = ProceduralSubAudio.Propeller();
        if (servoClip == null) servoClip = ProceduralSubAudio.Servo();
        if (deepRumbleClip == null) deepRumbleClip = ProceduralSubAudio.DeepRumble();
        if (turbulenceClip == null) turbulenceClip = ProceduralSubAudio.TurbulenceRumble();
        if (tensionClip == null) tensionClip = ProceduralSubAudio.TensionDrone();
        if (alarmClip == null) alarmClip = ProceduralSubAudio.Alarm();
        if (sonarWarningClip == null) sonarWarningClip = ProceduralSubAudio.SonarWarning();
        if (thumpClip == null) thumpClip = ProceduralSubAudio.Thump();
        if (proximityClip == null) proximityClip = ProceduralSubAudio.ProximityBeep();
        if (creakClips == null || creakClips.Length == 0) creakClips = new[] { ProceduralSubAudio.HullCreak(11), ProceduralSubAudio.HullCreak(23), ProceduralSubAudio.HullCreak(37), ProceduralSubAudio.HullCreak(41) };
        if (impactClips == null || impactClips.Length == 0) impactClips = new[] { ProceduralSubAudio.HullImpact(5, false), ProceduralSubAudio.HullImpact(9, false) };
        if (heavyImpactClips == null || heavyImpactClips.Length == 0) heavyImpactClips = new[] { ProceduralSubAudio.HullImpact(17, true) };
        if (bubbleClips == null || bubbleClips.Length == 0) bubbleClips = new[] { ProceduralSubAudio.Bubbles(3), ProceduralSubAudio.Bubbles(8) };
        if (distantCallClips == null || distantCallClips.Length == 0) distantCallClips = new[] { ProceduralSubAudio.DistantCall(4), ProceduralSubAudio.DistantCall(12), ProceduralSubAudio.DistantCall(29) };

        // Positions are relative to the pilot's eye: x right, y up, z forward (metres).
        engine      = Loop("Engine",      engineClip,      new Vector3(0f, -0.5f, -2.4f), 0.55f, 1.5f);
        machinery   = Loop("Machinery",   machineryClip,   new Vector3(-0.9f, -0.4f, -1.3f), 0.75f, 0.8f);
        electronics = Loop("Electronics", electronicsClip, new Vector3(0f, -0.45f, 0.6f), 0.85f, 0.35f);
        water       = Loop("Water Flow",  waterClip,       new Vector3(0f, 0f, 1.6f), 0.35f, 2f);
        propeller   = Loop("Propeller",   propellerClip,   new Vector3(0f, -0.3f, -3.2f), 0.6f, 2f);
        servo       = Loop("Servo",       servoClip,       new Vector3(0.3f, -0.7f, -1.6f), 0.6f, 1f);
        rumble      = Loop("Deep Rumble", deepRumbleClip,  Vector3.zero, 0f, 1f);
        turbulence  = Loop("Turbulence",  turbulenceClip,  Vector3.zero, 0f, 1f);
        tension     = Loop("Tension",     tensionClip,     Vector3.zero, 0f, 1f);
        alarm       = Loop("Alarm",       alarmClip,       new Vector3(0f, 0.45f, 0.2f), 0.6f, 0.6f);
        waterFilter = water.gameObject.AddComponent<AudioLowPassFilter>();
        waterFilter.cutoffFrequency = 400f;
        for (int i = 0; i < 8; i++) pool.Add(Source("One-shot " + i, null, false, Vector3.zero, 1f, 1f));

        ScheduleCreak(); ScheduleCall();
        built = true;
        Debug.Log($"[SubmarineSoundscape] Sounds ready ({(Time.realtimeSinceStartup - t0) * 1000f:0} ms).");
    }

    Transform Basis => pilotEye != null ? pilotEye : transform;

    AudioSource Source(string name, AudioClip clip, bool loop, Vector3 localPos, float spatial, float minDistance)
    {
        var go = new GameObject("Sound - " + name);
        go.transform.SetParent(Basis, false);
        go.transform.localPosition = localPos;
        var s = go.AddComponent<AudioSource>();
        s.clip = clip;
        s.loop = loop;
        s.playOnAwake = false;
        s.spatialBlend = spatial;
        s.minDistance = minDistance;
        s.maxDistance = 60f;
        s.rolloffMode = AudioRolloffMode.Logarithmic;
        s.dopplerLevel = 0f;
        s.volume = 0f;
        s.priority = loop ? 60 : 80;
        return s;
    }

    AudioSource Loop(string name, AudioClip clip, Vector3 localPos, float spatial, float minDistance)
    {
        var s = Source(name, clip, true, localPos, spatial, minDistance);
        if (clip != null)
        {
            s.time = Random.Range(0f, clip.length * 0.9f);   // don't start every loop at the same point
            s.Play();
        }
        return s;
    }

    AudioSource NextPooled()
    {
        for (int i = 0; i < pool.Count; i++)
        {
            var s = pool[(poolNext + i) % pool.Count];
            if (!s.isPlaying) { poolNext = (poolNext + i + 1) % pool.Count; return s; }
        }
        poolNext = (poolNext + 1) % pool.Count;
        return pool[poolNext];
    }

    /// <summary>Play a one-shot from a world position (inside the hull it is heard from that side).</summary>
    void PlayAt(AudioClip clip, Vector3 world, float volume, float pitch = 1f, float spatial = 0.7f, float minDistance = 1.5f, bool muffled = false)
    {
        if (clip == null || volume <= 0.001f) return;
        var s = NextPooled();
        s.transform.position = world;
        s.clip = clip;
        s.volume = Mathf.Clamp01(volume * master);
        s.pitch = pitch;
        s.spatialBlend = spatial;
        s.minDistance = minDistance;
        s.maxDistance = muffled ? 200f : 60f;
        var lp = s.GetComponent<AudioLowPassFilter>();
        if (muffled) { if (lp == null) lp = s.gameObject.AddComponent<AudioLowPassFilter>(); lp.enabled = true; lp.cutoffFrequency = 650f; }
        else if (lp != null) lp.enabled = false;
        s.Play();
    }

    Vector3 AroundHull(float spread = 1f)
    {
        Vector3 local = new Vector3(Random.Range(-1.6f, 1.6f), Random.Range(-0.9f, 0.9f), Random.Range(-2.2f, 1.8f)) * spread;
        return Basis.position + transform.rotation * local;
    }

    static AudioClip Pick(AudioClip[] clips) => clips != null && clips.Length > 0 ? clips[Random.Range(0, clips.Length)] : null;

    // ------------------------------------------------------------------ every frame
    void Update()
    {
        if (!built) return;
        float dt = Time.deltaTime;
        bool on = hub.Piloting && hub.Underwater;
        master = Mathf.MoveTowards(master, on ? masterVolume : 0f, dt * 0.5f);   // fades in after the splash

        float speed01 = Mathf.Clamp(hub.Speed01, 0f, 3f);
        float cruise = Mathf.Clamp01(speed01);
        float boost = Mathf.Clamp01((speed01 - 1f) / 2f);
        float effort = Mathf.Clamp01(Mathf.Abs(hub.Surge01));
        float deep01 = Mathf.Clamp01(hub.ZoneBlend / 4.5f);
        Vector3 rates = hub.TurnRates;
        float steering = Mathf.Clamp01(new Vector3(rates.x, rates.y, rates.z * 0.6f).magnitude / Mathf.Max(1f, hub.fullTurnRate));

        // Engine: deeper load and higher pitch as it pushes harder.
        Set(engine, engineVolume * (0.55f + 0.3f * cruise + 0.15f * effort + 0.1f * boost),
            Mathf.Lerp(enginePitch.x, enginePitch.y, cruise * 0.55f + boost * 0.45f) + 0.05f * effort);
        Set(machinery, machineryVolume, 1f);
        Set(electronics, electronicsVolume, 1f);
        Set(propeller, propellerVolume * Mathf.Clamp01(cruise * 0.8f + boost * 0.4f + Mathf.Abs(hub.Heave01) * 0.4f),
            Mathf.Lerp(0.7f, 1.25f, cruise * 0.6f + boost * 0.4f));
        Set(servo, servoVolume * steering, 0.85f + 0.3f * steering);
        Set(water, waterVolume * Mathf.Clamp01(0.12f + cruise * 0.6f + boost * 0.4f), 0.9f + 0.2f * cruise);
        waterFilter.cutoffFrequency = Mathf.Lerp(waterFilter.cutoffFrequency, 280f + 2300f * Mathf.Clamp01(speed01 / 2f), 1f - Mathf.Exp(-dt * 3f));
        Set(rumble, deepRumbleVolume * Mathf.Lerp(0.15f, 1f, deep01), Mathf.Lerp(1f, 0.78f, deep01));
        Set(turbulence, turbulenceVolume * hub.Turbulence01, 0.9f + 0.2f * hub.Turbulence01);

        // ---- Danger ----
        float threat = hub.Threat01;
        Set(tension, tensionVolume * Mathf.Pow(threat, 1.4f), 1f + 0.06f * threat);
        bool hullCritical = hull != null && hull.Integrity01 < hull.criticalBelow01;
        alarmOn = on && (hub.Stage == EncounterStage.Imminent || hub.Stage == EncounterStage.Attacked || hullCritical);
        Set(alarm, alarmOn ? alarmVolume : 0f, 1f, alarmOn ? 4f : 1f);

        if (on && hub.Stage != lastStage)
        {
            if (hub.Stage == EncounterStage.SonarContact || (hub.Stage == EncounterStage.Hunted && lastStage < EncounterStage.Hunted))
                PlayAt(sonarWarningClip, Basis.position + transform.rotation * new Vector3(0.35f, -0.5f, 0.7f), sonarWarningVolume, 1f, 0.6f, 0.5f);
        }
        lastStage = hub.Stage;

        if (on && threat > 0.15f && Time.time >= nextThump && hub.Stage >= EncounterStage.Hunted)
        {
            nextThump = Time.time + Mathf.Lerp(2.4f, 0.75f, threat);
            PlayAt(thumpClip, Basis.position, thumpVolume * Mathf.Lerp(0.35f, 1f, threat), Random.Range(0.95f, 1.05f), 0f);
        }

        if (on && proximityBeeps && hub.NearestRockDistance >= 0f && hub.NearestRockDistance < proximityBeepRange && Time.time >= nextBeep)
        {
            float close = 1f - hub.NearestRockDistance / proximityBeepRange;
            nextBeep = Time.time + Mathf.Lerp(1.2f, 0.18f, close);
            PlayAt(proximityClip, Basis.position + transform.rotation * new Vector3(0f, -0.45f, 0.6f), proximityBeepVolume, 1f, 0.5f, 0.4f);
        }

        // ---- Creaks: more often deep down and while diving; one follows every big hit ----
        if (on && (Time.time >= nextCreak || (pendingCreakAt > 0f && Time.time >= pendingCreakAt)))
        {
            pendingCreakAt = -1f;
            float pitch = Mathf.Lerp(1.05f, 0.8f, deep01) * Random.Range(0.92f, 1.08f);
            PlayAt(Pick(creakClips), AroundHull(), creakVolume * Mathf.Lerp(0.5f, 1f, deep01), pitch, 0.85f, 1.2f);
            ScheduleCreak();
        }

        if (on && Time.time >= nextCall)
        {
            ScheduleCall();
            Vector3 dir = Quaternion.Euler(Random.Range(-25f, 15f), Random.Range(0f, 360f), 0f) * Vector3.forward;
            PlayAt(Pick(distantCallClips), transform.position + dir * Random.Range(40f, 90f), distantCallsVolume, Random.Range(0.75f, 1.1f), 1f, 25f, true);
        }
    }

    void Set(AudioSource s, float volume, float pitch, float fadeSpeed = 1.5f)
    {
        if (s == null) return;
        float target = Mathf.Clamp01(volume * master);
        s.volume = Mathf.MoveTowards(s.volume, target, Time.deltaTime * fadeSpeed);
        s.pitch = Mathf.Lerp(s.pitch, pitch, 1f - Mathf.Exp(-Time.deltaTime * 2.5f));
        if (!s.isPlaying && s.clip != null && s.volume > 0f) s.Play();
    }

    void ScheduleCreak()
    {
        float deep01 = hub != null ? Mathf.Clamp01(hub.ZoneBlend / 4.5f) : 0f;
        float diving = hub != null ? Mathf.Clamp01(-hub.Heave01) : 0f;
        Vector2 range = Vector2.Lerp(creakIntervalShallow, creakIntervalDeep, deep01);
        nextCreak = Time.time + Random.Range(range.x, range.y) / (1f + diving * 1.5f);
    }

    void ScheduleCall() => nextCall = Time.time + Random.Range(distantCallInterval.x, distantCallInterval.y);

    // ------------------------------------------------------------------ events
    void OnImpact(SubImpact i)
    {
        if (!built) return;
        if (i.source == ImpactSource.Splash) return;   // OceanAudioManager plays the splash itself
        bool heavy = i.source == ImpactSource.Megalodon || i.strength01 > 0.6f;
        float vol = impactVolume * Mathf.Lerp(0.3f, 1f, i.strength01) * (i.source == ImpactSource.Creature ? 0.5f : 1f);
        // Heard from the side that was hit, but close to the pilot (it's their hull).
        Vector3 at = Basis.position + transform.rotation * (i.localDirection * 1.3f);
        PlayAt(Pick(heavy ? heavyImpactClips : impactClips), at, vol, Random.Range(0.92f, 1.06f), 0.55f, 1.5f);
        if (i.strength01 > 0.35f) pendingCreakAt = Time.time + Random.Range(0.6f, 1.6f);   // the hull groans afterwards
    }

    void OnBubbles(Vector3 world, int count)
    {
        if (!built || master <= 0.01f) return;
        PlayAt(Pick(bubbleClips), world, bubbleVolume * Mathf.Clamp01(count / 30f), Random.Range(0.85f, 1.2f), 0.9f, 1f, true);
    }
}
