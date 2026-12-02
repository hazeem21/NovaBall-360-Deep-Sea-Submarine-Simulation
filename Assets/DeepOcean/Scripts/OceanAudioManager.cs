using UnityEngine;

/// <summary>
/// Depth-based ocean sound for the submarine experience.
///
///   ABOVE THE SURFACE  -> "waves" loop
///   GOING UNDER        -> "submerge" plays once (splash / bubbles)
///   UNDERWATER         -> "underwater" ambience loop fades in after the splash
///                         (gets more muffled the deeper you go)
///   WHILE DESCENDING   -> "submarine sinking" (hull creaks) fades in while going down, fades out when you stop
///   EVERY SO OFTEN     -> "radar" and "sonar" pings at random intervals while underwater
///   DEEP ONLY          -> "sea alien" from the Bathypelagic zone (1,000 m+),
///                         "sea monster" from the Abyssopelagic zone (4,000 m+),
///                         at random times, more often the deeper you are, from a random left/right direction
///   WHALE ZONE         -> "whale sound" calls between 20 m and 1,000 m (where whales live)
///   TWILIGHT / DEEP    -> "haunting whale" - rare, distant, eerie whale song from 200 m to 4,000 m
///   HITTING / BUMPED   -> "collision" when the submarine hits rock or anything else, or a fish / the megalodon
///                         bumps into it (louder for harder hits)
///
/// INTRO STAGES (switched by GameFlowManager through SetMode):
///   Helicopter        -> ONLY "helicopter sound" + "air traffic talking" radio in the headset, nothing else
///   HelicopterLanded  -> the rotor sound winds down (quieter and lower) and "landing talking" radio plays once
///   OnCrane           -> "waves" outside + "inside crane" machinery while the submarine hangs on the claw
///   (claw opens)      -> "release claw" plays once, then the normal ocean sounds above take over (Ocean)
///
/// All sounds are 2D (heard "inside the cockpit"), so they work the same in the NOVA ball.
/// Attach to an empty GameObject "Ocean_Audio_Manager", drag the clips into the slots, press Play.
/// The script creates its own AudioSources as child objects when the game starts.
/// </summary>
public class OceanAudioManager : MonoBehaviour
{
    public enum AudioMode { Ocean, Helicopter, HelicopterLanded, OnCrane }

    [Header("Intro stage (GameFlowManager sets this automatically)")]
    [Tooltip("Ocean = normal submarine sounds. Helicopter / HelicopterLanded / OnCrane are the intro stages.")]
    public AudioMode mode = AudioMode.Ocean;

    [Header("Intro clips (drag from Assets/Sounds)")]
    public AudioClip helicopterSound;
    public AudioClip airTrafficTalking;
    public AudioClip landingTalking;
    public AudioClip insideCrane;
    public AudioClip releaseClaw;

    [Header("Intro volumes")]
    [Range(0f, 1f)] public float helicopterVolume = 0.9f;
    [Range(0f, 1f)] public float airTrafficVolume = 0.35f;
    [Range(0f, 1f)] public float landingTalkingVolume = 0.8f;
    [Range(0f, 1f)] public float insideCraneVolume = 0.6f;
    [Range(0f, 1f)] public float releaseClawVolume = 1f;
    [Tooltip("Seconds for the rotor sound to wind down after landing.")]
    public float rotorWindDownTime = 4f;
    [Tooltip("Rotor sound pitch at the end of the wind-down (1 = normal).")]
    [Range(0.3f, 1f)] public float rotorWindDownPitch = 0.55f;

    [Header("Depth")]
    [Tooltip("The shared depth scale (Assets/DeepOcean/Settings/OceanScaleSettings).")]
    public OceanScaleSettings scaleSettings;
    [Tooltip("Whose position decides above/under water. Leave empty to use the Main Camera. Later: the submarine.")]
    public Transform depthSource;
    [Tooltip("Go below this many metres under the surface to count as 'submerged'.")]
    public float submergeDepth = 1.5f;
    [Tooltip("Come back above this height (metres ABOVE the surface) to count as 'surfaced'. The gap stops flickering on waves.")]
    public float surfaceHeight = 0.3f;

    [Header("Clips (drag from Assets/Sounds)")]
    public AudioClip waves;
    public AudioClip submerge;
    public AudioClip underwater;
    public AudioClip submarineSinking;
    public AudioClip radar;
    public AudioClip sonar;
    public AudioClip seaAlien;
    public AudioClip seaMonster;
    public AudioClip whaleSound;
    public AudioClip hauntingWhale;
    public AudioClip collision;

    [Header("Volumes")]
    [Range(0f, 1f)] public float wavesVolume = 0.8f;
    [Range(0f, 1f)] public float submergeVolume = 1f;
    [Range(0f, 1f)] public float underwaterVolume = 0.7f;
    [Range(0f, 1f)] public float sinkingVolume = 0.6f;
    [Range(0f, 1f)] public float radarVolume = 0.35f;
    [Range(0f, 1f)] public float sonarVolume = 0.5f;
    [Range(0f, 1f)] public float creatureVolume = 0.8f;
    [Range(0f, 1f)] public float whaleVolume = 0.7f;
    [Range(0f, 1f)] public float hauntingWhaleVolume = 0.5f;
    [Range(0f, 1f)] public float collisionVolume = 1f;
    [Tooltip("Seconds to fade loops in/out.")]
    public float fadeTime = 2f;

    [Header("Underwater ambience")]
    [Tooltip("Seconds after the splash before the underwater ambience starts fading in.")]
    public float underwaterDelay = 2.5f;
    [Tooltip("Muffling: low-pass cutoff (Hz) at the surface and at the trench floor.")]
    public float cutoffAtSurface = 8000f;
    public float cutoffAtBottom = 1200f;
    [Tooltip("Pitch at the trench floor (1 = normal). A slightly lower pitch feels heavier and deeper.")]
    [Range(0.5f, 1f)] public float pitchAtBottom = 0.85f;

    [Header("Submarine sinking (hull sounds while descending)")]
    [Tooltip("Descent speed (metres per second) at which the sinking sound is at full volume.")]
    public float fullSinkingSpeed = 3f;
    [Tooltip("Below this descent speed (m/s) the sinking sound is silent.")]
    public float minSinkingSpeed = 0.3f;

    [Header("Radar and sonar (random intervals, seconds)")]
    public Vector2 radarInterval = new Vector2(20f, 45f);
    public Vector2 sonarInterval = new Vector2(60f, 120f);

    [Header("Deep-sea creatures")]
    [Tooltip("'Sea alien' can be heard below this depth (metres). 1000 = Bathypelagic.")]
    public float seaAlienMinDepth = 1000f;
    [Tooltip("'Sea monster' can be heard below this depth (metres). 4000 = Abyssopelagic.")]
    public float seaMonsterMinDepth = 4000f;
    [Tooltip("Seconds between creature sounds when just past the minimum depth...")]
    public Vector2 creatureIntervalShallow = new Vector2(60f, 120f);
    [Tooltip("...and at the trench floor (more frequent the deeper you are).")]
    public Vector2 creatureIntervalDeep = new Vector2(20f, 45f);

    [Header("Whales")]
    [Tooltip("'Whale sound' calls are heard between these depths (metres).")]
    public Vector2 whaleDepthRange = new Vector2(20f, 1000f);
    public Vector2 whaleInterval = new Vector2(40f, 90f);
    [Tooltip("'Haunting whale' song is heard between these depths (metres). Rare and far away.")]
    public Vector2 hauntingWhaleDepthRange = new Vector2(200f, 4000f);
    public Vector2 hauntingWhaleInterval = new Vector2(90f, 180f);

    [Header("Collision")]
    [Tooltip("The submarine whose rock impacts play the collision sound. Leave empty to find it automatically.")]
    public SubmarineController submarine;
    [Tooltip("Slowest bump (m/s) that still makes a sound – e.g. a slow fish swimming into the hull.")]
    public float minImpactSpeed = 0.3f;
    [Tooltip("Impact speed (m/s) at which the collision sound is at full volume. Softer hits are quieter.")]
    public float fullImpactSpeed = 5f;
    [Tooltip("Minimum seconds between two collision sounds (stops it repeating while scraping along rock).")]
    public float collisionCooldown = 1.2f;

    [Header("Read-only (for checking)")]
    [SerializeField] bool isSubmerged;
    [SerializeField] float depthMetres;
    [SerializeField] float descentSpeed;

    // Audio sources created at start
    AudioSource wavesSource, underwaterSource, sinkingSource, oneShotSource, creatureSource;
    AudioSource helicopterSource, airTrafficSource, craneSource, landingTalkSource;
    AudioLowPassFilter underwaterFilter;

    bool InHelicopter => mode == AudioMode.Helicopter || mode == AudioMode.HelicopterLanded;

    /// <summary>Switch the intro stage (called by GameFlowManager).</summary>
    public void SetMode(AudioMode newMode) => mode = newMode;

    /// <summary>Plays the "landing talking" radio once (called by GameFlowManager on touchdown).</summary>
    public void PlayLandingTalk()
    {
        if (landingTalking == null || landingTalkSource == null) return;
        landingTalkSource.volume = landingTalkingVolume;
        landingTalkSource.Play();
    }

    /// <summary>True while the landing radio talk is still playing.</summary>
    public bool LandingTalkPlaying => landingTalkSource != null && landingTalkSource.isPlaying;

    /// <summary>Plays the claw-release clunk once.</summary>
    public void PlayClawRelease()
    {
        if (releaseClaw != null && oneShotSource != null) oneShotSource.PlayOneShot(releaseClaw, releaseClawVolume);
    }

    float underwaterTarget, sinkingTarget, wavesTarget;
    float submergedTime;
    float lastDepth;
    float nextRadarTime, nextSonarTime, nextAlienTime, nextMonsterTime;
    float nextWhaleTime, nextHauntingWhaleTime;
    float lastCollisionTime = -999f;

    // ---------------------------------------------------------------------------------
    void Start()
    {
        wavesSource      = CreateSource("Audio_Waves", waves, loop: true);
        underwaterSource = CreateSource("Audio_Underwater", underwater, loop: true);
        sinkingSource    = CreateSource("Audio_SubmarineSinking", submarineSinking, loop: true);
        oneShotSource    = CreateSource("Audio_OneShots", null, loop: false);
        creatureSource   = CreateSource("Audio_Creatures", null, loop: false);
        oneShotSource.volume = 1f;   // PlayOneShot multiplies by this, so at 0 every one-shot (collision, sonar...) was silent
        underwaterFilter = underwaterSource.gameObject.AddComponent<AudioLowPassFilter>();
        underwaterFilter.cutoffFrequency = cutoffAtSurface;

        // Start in the correct state without playing the splash.
        float y = GetSourcePosition().y;
        isSubmerged = scaleSettings != null && y < SeaLevel() - submergeDepth;
        submergedTime = isSubmerged ? -999f : 0f;
        lastDepth = CurrentDepth(y);

        helicopterSource = CreateSource("Audio_Helicopter", helicopterSound, loop: true);
        airTrafficSource = CreateSource("Audio_AirTraffic", airTrafficTalking, loop: true);
        craneSource      = CreateSource("Audio_InsideCrane", insideCrane, loop: true);
        landingTalkSource = CreateSource("Audio_LandingTalking", landingTalking, loop: false);

        wavesSource.volume = (isSubmerged || InHelicopter) ? 0f : wavesVolume;
        underwaterSource.volume = (isSubmerged && !InHelicopter) ? underwaterVolume : 0f;
        sinkingSource.volume = 0f;
        helicopterSource.volume = mode == AudioMode.Helicopter ? helicopterVolume : 0f;
        airTrafficSource.volume = mode == AudioMode.Helicopter ? airTrafficVolume : 0f;
        craneSource.volume      = mode == AudioMode.OnCrane ? insideCraneVolume : 0f;
        StartLoop(wavesSource);
        StartLoop(underwaterSource);
        StartLoop(sinkingSource);
        StartLoop(helicopterSource);
        StartLoop(airTrafficSource);
        StartLoop(craneSource);

        ScheduleAll();
    }

    void OnEnable()
    {
        if (submarine == null) submarine = FindFirstObjectByType<SubmarineController>();
        if (submarine != null) submarine.Impact += OnSubmarineImpact;
    }

    void OnDisable()
    {
        if (submarine != null) submarine.Impact -= OnSubmarineImpact;
    }

    /// <summary>Plays the collision sound; harder hits are louder. A cooldown stops it spamming while scraping.</summary>
    void OnSubmarineImpact(float impactSpeed)
    {
        if (collision == null || oneShotSource == null) return;
        if (impactSpeed < minImpactSpeed) return;
        if (Time.time - lastCollisionTime < collisionCooldown) return;
        lastCollisionTime = Time.time;

        if (impactSpeed < minImpactSpeed) return;
        float strength = Mathf.InverseLerp(minImpactSpeed, fullImpactSpeed, impactSpeed);
        oneShotSource.PlayOneShot(collision, collisionVolume * Mathf.Lerp(0.35f, 1f, strength));
    }

    AudioSource CreateSource(string name, AudioClip clip, bool loop)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var source = go.AddComponent<AudioSource>();
        source.clip = clip;
        source.loop = loop;
        source.playOnAwake = false;
        source.spatialBlend = 0f;   // 2D: heard inside the cockpit
        source.volume = 0f;
        return source;
    }

    static void StartLoop(AudioSource source)
    {
        if (source.clip != null && !source.isPlaying) source.Play();
    }

    // ---------------------------------------------------------------------------------
    void Update()
    {
        if (scaleSettings == null) return;

        float y = GetSourcePosition().y;
        depthMetres = CurrentDepth(y);

        // Vertical speed (positive = going down), smoothed so it doesn't jitter.
        float instantSpeed = Time.deltaTime > 0f ? (depthMetres - lastDepth) / Time.deltaTime : 0f;
        descentSpeed = Mathf.Lerp(descentSpeed, instantSpeed, 1f - Mathf.Exp(-4f * Time.deltaTime));
        lastDepth = depthMetres;

        UpdateSubmergedState(y);
        UpdateLoops();
        UpdateRandomSounds();
    }

    float CurrentDepth(float y) => scaleSettings != null ? scaleSettings.WorldYToDepthMetres(y) : 0f;

    Vector3 GetSourcePosition()
    {
        if (depthSource != null) return depthSource.position;
        if (Camera.main != null) return Camera.main.transform.position;
        return transform.position;
    }

    // The sea level: the URP ocean's height (it follows the Abyssal Garden when that is moved), else the scale setting.
    float SeaLevel()
    {
        URPOcean ocean = URPOcean.Instance;
        if (ocean != null && ocean.isActiveAndEnabled) return ocean.transform.position.y;
        return scaleSettings != null ? scaleSettings.surfaceY : 0f;
    }

    void UpdateSubmergedState(float y)
    {
        float surfaceY = SeaLevel();

        if (!isSubmerged && y < surfaceY - submergeDepth)
        {
            // Just went under the water.
            isSubmerged = true;
            submergedTime = Time.time;
            if (submerge != null) oneShotSource.PlayOneShot(submerge, submergeVolume);
            ScheduleAll();
        }
        else if (isSubmerged && y > surfaceY + surfaceHeight)
        {
            // Back above the water.
            isSubmerged = false;
        }
    }

    void UpdateLoops()
    {
        // Targets (in the helicopter you hear only the helicopter)
        wavesTarget = (isSubmerged || InHelicopter) ? 0f : wavesVolume;
        bool ambienceReady = isSubmerged && !InHelicopter && Time.time - submergedTime >= underwaterDelay;
        underwaterTarget = ambienceReady ? underwaterVolume : 0f;

        float sinkAmount = Mathf.InverseLerp(minSinkingSpeed, fullSinkingSpeed, descentSpeed);
        sinkingTarget = (isSubmerged && !InHelicopter) ? sinkingVolume * sinkAmount : 0f;

        // Fade towards targets
        float step = Time.deltaTime / Mathf.Max(0.01f, fadeTime);
        wavesSource.volume      = Mathf.MoveTowards(wavesSource.volume, wavesTarget, step);
        underwaterSource.volume = Mathf.MoveTowards(underwaterSource.volume, underwaterTarget, step);
        sinkingSource.volume    = Mathf.MoveTowards(sinkingSource.volume, sinkingTarget, step);

        UpdateIntroLoops(step);

        // Deeper = more muffled and slightly lower.
        float depth01 = scaleSettings.maxDepthMetres > 0f ? Mathf.Clamp01(depthMetres / scaleSettings.maxDepthMetres) : 0f;
        float curve = Mathf.Sqrt(depth01);   // changes faster near the top, slower at the bottom
        underwaterFilter.cutoffFrequency = Mathf.Lerp(cutoffAtSurface, cutoffAtBottom, curve);
        underwaterSource.pitch = Mathf.Lerp(1f, pitchAtBottom, curve);
    }

    void UpdateIntroLoops(float step)
    {
        // Rotor sound: full while flying; after landing it winds down (quieter + lower pitch); gone otherwise.
        if (mode == AudioMode.Helicopter)
        {
            helicopterSource.volume = Mathf.MoveTowards(helicopterSource.volume, helicopterVolume, step);
            helicopterSource.pitch = Mathf.MoveTowards(helicopterSource.pitch, 1f, step);
        }
        else if (mode == AudioMode.HelicopterLanded)
        {
            float windDown = Time.deltaTime / Mathf.Max(0.01f, rotorWindDownTime);
            helicopterSource.volume = Mathf.MoveTowards(helicopterSource.volume, 0f, helicopterVolume * windDown);
            helicopterSource.pitch = Mathf.MoveTowards(helicopterSource.pitch, rotorWindDownPitch, (1f - rotorWindDownPitch) * windDown);
        }
        else
        {
            helicopterSource.volume = Mathf.MoveTowards(helicopterSource.volume, 0f, step);
        }

        float airTarget   = mode == AudioMode.Helicopter ? airTrafficVolume : 0f;
        float craneTarget = mode == AudioMode.OnCrane ? insideCraneVolume : 0f;
        airTrafficSource.volume = Mathf.MoveTowards(airTrafficSource.volume, airTarget, step);
        craneSource.volume      = Mathf.MoveTowards(craneSource.volume, craneTarget, step);

        // Landing radio: if it is cut short (you skip to the submarine), fade it out instead of stopping abruptly
        if (mode != AudioMode.HelicopterLanded && landingTalkSource.isPlaying)
        {
            landingTalkSource.volume = Mathf.MoveTowards(landingTalkSource.volume, 0f, step);
            if (landingTalkSource.volume <= 0f) landingTalkSource.Stop();
        }
    }

    void UpdateRandomSounds()
    {
        if (!isSubmerged || mode != AudioMode.Ocean) return;
        float now = Time.time;

        if (radar != null && now >= nextRadarTime)
        {
            oneShotSource.PlayOneShot(radar, radarVolume);
            nextRadarTime = now + Random.Range(radarInterval.x, radarInterval.y);
        }

        if (sonar != null && now >= nextSonarTime)
        {
            oneShotSource.PlayOneShot(sonar, sonarVolume);
            nextSonarTime = now + Random.Range(sonarInterval.x, sonarInterval.y);
        }

        if (seaAlien != null && depthMetres >= seaAlienMinDepth && now >= nextAlienTime)
        {
            PlayCreature(seaAlien);
            nextAlienTime = now + CreatureDelay(seaAlienMinDepth);
        }

        if (seaMonster != null && depthMetres >= seaMonsterMinDepth && now >= nextMonsterTime)
        {
            PlayCreature(seaMonster);
            nextMonsterTime = now + CreatureDelay(seaMonsterMinDepth);
        }

        if (whaleSound != null && InRange(depthMetres, whaleDepthRange) && now >= nextWhaleTime)
        {
            PlayCreature(whaleSound, whaleVolume, 0.9f, 1.05f);
            nextWhaleTime = now + Random.Range(whaleInterval.x, whaleInterval.y);
        }

        if (hauntingWhale != null && InRange(depthMetres, hauntingWhaleDepthRange) && now >= nextHauntingWhaleTime)
        {
            PlayCreature(hauntingWhale, hauntingWhaleVolume, 0.8f, 0.95f);   // lower pitch = further, eerier
            nextHauntingWhaleTime = now + Random.Range(hauntingWhaleInterval.x, hauntingWhaleInterval.y);
        }
    }

    static bool InRange(float value, Vector2 range) => value >= range.x && value <= range.y;

    /// <summary>Plays a creature sound from a random left/right direction at a random distance (volume).</summary>
    void PlayCreature(AudioClip clip) => PlayCreature(clip, creatureVolume, 0.85f, 1.05f);

    void PlayCreature(AudioClip clip, float volume, float minPitch, float maxPitch)
    {
        if (creatureSource.isPlaying) return;   // never two creatures on top of each other
        creatureSource.clip = clip;
        creatureSource.panStereo = Random.Range(-0.8f, 0.8f);           // from the left or the right
        creatureSource.pitch = Random.Range(minPitch, maxPitch);        // each call sounds a little different
        creatureSource.volume = volume * Random.Range(0.5f, 1f);        // near or far away
        creatureSource.Play();
    }

    /// <summary>The deeper below the creature's minimum depth, the shorter the wait.</summary>
    float CreatureDelay(float minDepth)
    {
        float deep01 = Mathf.InverseLerp(minDepth, scaleSettings.maxDepthMetres, depthMetres);
        float min = Mathf.Lerp(creatureIntervalShallow.x, creatureIntervalDeep.x, deep01);
        float max = Mathf.Lerp(creatureIntervalShallow.y, creatureIntervalDeep.y, deep01);
        return Random.Range(min, max);
    }

    /// <summary>Sets the first time each random sound may play (not all at once).</summary>
    void ScheduleAll()
    {
        float now = Time.time;
        nextRadarTime   = now + Random.Range(8f, radarInterval.x);
        nextSonarTime   = now + Random.Range(15f, sonarInterval.x);
        nextAlienTime   = now + Random.Range(10f, creatureIntervalShallow.x);
        nextMonsterTime = now + Random.Range(10f, creatureIntervalShallow.x);
        nextWhaleTime   = now + Random.Range(10f, whaleInterval.x);
        nextHauntingWhaleTime = now + Random.Range(30f, hauntingWhaleInterval.x);
    }
}
