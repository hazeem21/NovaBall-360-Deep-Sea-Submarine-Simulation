using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.HighDefinition;

/// <summary>
/// The submarine's SONAR SENSOR (based on the sonar from the "Nova Controller Test" scene).
///
/// A ping sends out an expanding sound wave from where the submarine is:
///   URP  -> a glowing cyan SCAN RING sweeps across the seabed, rocks, cliffs and creatures
///           ("DeepOcean/URP Sonar Scan" shader – visible from inside the cockpit and in VR)
///   HDRP -> a see-through expanding sphere
/// Everything with a collider inside "Max Sonar Range" is detected and receives the message
/// OnSonarPingHit (same as the test scene), so a future creature script can react, e.g. glow.
///
/// Ping:  Tab key  |  gamepad B (east)  |  LEFT index trigger on the Quest controller
/// Automatic pings every "Ping Interval" seconds while the headlights are OFF (like the test scene).
///
/// Attach to Submarine_Rig (the "Add NOVA + Sonar" tool does this for you).
/// </summary>
public class SubmarineSonar : MonoBehaviour
{
    [Header("Sonar")]
    [Tooltip("Nothing closer than this (m) is detected. (The visible wave always starts just outside the hull.)")]
    public float minSonarRange = 1f;
    [Tooltip("The sonar sphere grows to this radius (m); things up to here are detected.")]
    public float maxSonarRange = 45f;
    [Tooltip("How fast the sound wave expands (metres per second).")]
    public float waveExpandSpeed = 22f;
    [Tooltip("Ping automatically every few seconds while the headlights are OFF.")]
    public bool autoPingWhenLightsOff = true;
    [Tooltip("Ping automatically every few seconds ALL the time (lights on or off).")]
    public bool autoPingAlways = false;
    public float pingInterval = 3.5f;
    [Tooltip("Which layers the sonar can detect.")]
    public LayerMask detectableLayers = ~0;

    [Header("Look")]
    [Tooltip("Colour of the sonar wave / scan ring.")]
    public Color scanColor = new Color(0.2f, 1f, 0.85f, 1f);
    [Tooltip("URP scan ring brightness.")]
    [Range(0f, 5f)] public float scanBrightness = 2f;
    [Tooltip("URP scan ring width in metres.")]
    public float scanWidth = 2.5f;
    [Tooltip("OPTIONAL: your own wave material (leave EMPTY to use the built-in sonar scan).")]
    public Material customWaveMaterial;

    // Direct reference so the scan shader is included in builds (filled in automatically in the editor).
    [SerializeField, HideInInspector] Shader scanShaderRef;

    void OnValidate()
    {
        if (scanShaderRef == null) scanShaderRef = Shader.Find("DeepOcean/URP Sonar Scan");
    }

    [Header("Sound (optional)")]
    public AudioClip pingClip;
    [Range(0f, 1f)] public float pingVolume = 0.6f;
    [Tooltip("ON: the sound plays only when the sonar finds a creature / object (not just the seabed), " +
             "at the moment the wave reaches it – like an echo. OFF: a sound on every ping.")]
    public bool soundOnlyWhenDetected = true;
    [Tooltip("Play the ping sound the moment you send every ping (even in empty water), so you always hear the sonar. " +
             "The echo above still plays on top when something is found.")]
    public bool soundOnEveryPing = true;
    [Tooltip("Loudness of the echo compared to the ping (0-1).")]
    [Range(0f, 1f)] public float echoVolume = 0.5f;

    [Header("Read-only (for checking)")]
    [SerializeField] int lastPingDetections;
    [SerializeField] string waveMode;

    /// <summary>Called after every ping with the colliders that were detected (for UI / creatures later).</summary>
    public event Action<List<Collider>> PingDetected;

    readonly List<Collider> detected = new List<Collider>();
    Transform wave;
    Material waveMat;
    bool urpScan;
    float waveRadius, pingTimer;
    bool expanding;
    AudioSource audioSource, echoSource;
    SubmarineController submarine;
    InputAction pingAction;
    [Tooltip("ON: the ping button comes from the F10 controls list (SubControls 'Sonar ping': Tab and the Warthog " +
             "trigger by default, rebindable). OFF: the old hard-coded Tab and any joystick's trigger.")]
    [SerializeField] bool useSubControls = true;

    Vector3 pingForward = Vector3.forward;
    static readonly int ForwardId = Shader.PropertyToID("_SonarForward");
    static readonly int OriginId = Shader.PropertyToID("_SonarOrigin");
    static readonly int RadiusId = Shader.PropertyToID("_SonarRadius");
    static readonly int HullId   = Shader.PropertyToID("_SonarHull");
    static readonly int FadeId   = Shader.PropertyToID("_SonarFade");

    void Start()
    {
        submarine = GetComponent<SubmarineController>();
        hullBox = GetComponent<BoxCollider>();
        CreateWave();

        if (pingClip != null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
            audioSource.ignoreListenerPause = true;
            echoSource = gameObject.AddComponent<AudioSource>();   // a second source, so the echo doesn't cut the ping
            echoSource.playOnAwake = false;
            echoSource.spatialBlend = 0f;
        }
        else
        {
            Debug.LogWarning("[SubmarineSonar] No Ping Clip set: the sonar is silent. Drag Assets/Sounds/sonar.mp3 into Ping Clip.");
        }

        pingAction = new InputAction("Sonar Ping", InputActionType.Button);
        if (!useSubControls) pingAction.AddBinding("<Keyboard>/tab");   // Tab now comes from SubControls
        pingAction.AddBinding("<Keyboard>/p");
        pingAction.AddBinding("<Gamepad>/buttonEast");
        pingAction.AddBinding("<XRController>{LeftHand}/{TriggerButton}");
        if (!useSubControls)
        {
            // Old: ANY joystick's trigger. With SubControls the Warthog trigger is in the controls list instead,
            // so it isn't read twice.
            pingAction.AddBinding("<HID::Logitech Logitech Extreme 3D>/trigger");   // flight joystick trigger
            pingAction.AddBinding("<Joystick>/trigger");
        }
        pingAction.Enable();

        Debug.Log($"[SubmarineSonar] Ready ({waveMode}). Ping: Tab or P | gamepad B | Quest left trigger. " +
                  (autoPingAlways ? $"Auto-ping every {pingInterval} s." :
                   autoPingWhenLightsOff ? $"Auto-ping every {pingInterval} s while the headlights are OFF." : "No auto-ping."));
    }

    void OnDestroy()
    {
        pingAction?.Dispose();
        if (wave != null) Destroy(wave.gameObject);
    }

    // The hull, from the submarine's Box Collider: the wave starts outside it and is never drawn inside it.
    BoxCollider hullBox;
    Vector3 WaveCentre => hullBox != null ? transform.TransformPoint(hullBox.center) : transform.position;
    float WaveStart => Mathf.Min(maxSonarRange * 0.5f, hullBox != null
        ? Mathf.Max(minSonarRange, Vector3.Scale(hullBox.size, transform.lossyScale).magnitude * 0.5f) : Mathf.Max(0.1f, minSonarRange));

    void CreateWave()
    {
        // The wave lives in the WORLD (not inside the submarine), so it spreads out from where you pinged.
        GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphere.name = "SonarWave";
        Destroy(sphere.GetComponent<Collider>());     // the wave must never collide with anything
        var renderer = sphere.GetComponent<MeshRenderer>();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        bool isHDRP = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline is HDRenderPipelineAsset;
        Shader scanShader = scanShaderRef != null ? scanShaderRef : Shader.Find("DeepOcean/URP Sonar Scan");

        if (customWaveMaterial != null)
        {
            waveMat = new Material(customWaveMaterial);
            waveMode = "Custom material";
        }
        else if (!isHDRP && scanShader != null)
        {
            waveMat = new Material(scanShader);
            urpScan = true;
            waveMode = "URP sonar scan ring";
        }
        else if (isHDRP)
        {
            Shader unlit = Shader.Find("HDRP/Unlit");
            if (unlit != null)
            {
                waveMat = new Material(unlit);
                HDMaterial.SetSurfaceType(waveMat, true);          // transparent
                waveMat.SetFloat("_DoubleSidedEnable", 1f);         // visible from inside the sphere too
                HDMaterial.ValidateMaterial(waveMat);
            }
            waveMode = "HDRP sphere";
        }
        else
        {
            Debug.LogWarning("[SubmarineSonar] 'DeepOcean/URP Sonar Scan' shader not found – the wave will not be visible.");
            waveMode = "None";
        }

        if (waveMat != null) renderer.sharedMaterial = waveMat;
        wave = sphere.transform;
        wave.gameObject.SetActive(false);
    }

    void Update()
    {
        bool lightsOff = submarine != null && submarine.enabled && !submarine.headlightsOn; // only once the sub has been dropped (the controller turn off while hangs on the crane)
        if (autoPingAlways || (autoPingWhenLightsOff && lightsOff))
        {
            pingTimer += Time.deltaTime;
            if (pingTimer >= pingInterval) Ping();
        }

        bool pingPressed = pingAction != null && pingAction.WasPressedThisFrame();          // P, gamepad B, Quest trigger
        if (useSubControls) pingPressed |= SubControls.Pressed(SubControls.SonarPing);     // Tab / Warthog trigger / F10 rebind
        if (pingPressed)
            Ping();

        AnimateWave();
    }

    /// <summary>Raised on every ping (position, range), e.g. for the live sonar screen (SonarDisplay).</summary>
    public static event System.Action<Vector3, float> Pinged;

    /// <summary>Send one sonar ping.</summary>
    public void Ping()
    {
        Pinged?.Invoke(transform.position, maxSonarRange);
        pingTimer = 0f;
        waveRadius = WaveStart;   // the sphere starts just outside the hull
        expanding = true;
        if (wave != null)
        {
            wave.position = WaveCentre;
            wave.gameObject.SetActive(true);
        }

        pingForward = transform.forward;
        if (audioSource != null && (soundOnEveryPing || !soundOnlyWhenDetected)) audioSource.PlayOneShot(pingClip, pingVolume);

        // Detect everything around the submarine (but not the submarine itself).
        detected.Clear();
        float nearestObject = float.MaxValue;
        foreach (Collider col in Physics.OverlapSphere(transform.position, maxSonarRange, detectableLayers, QueryTriggerInteraction.Ignore))
        {
            if (col.transform.IsChildOf(transform)) continue;
            float distance = Vector3.Distance(transform.position, col.ClosestPoint(transform.position));
            if (distance < minSonarRange) continue;          // only between min and max range (1 - 45 m)
            detected.Add(col);
            col.SendMessage("OnSonarPingHit", SendMessageOptions.DontRequireReceiver);
            if (!(col is TerrainCollider))   // creatures / objects, not the seabed
                nearestObject = Mathf.Min(nearestObject, distance);
        }
        lastPingDetections = detected.Count;
        PingDetected?.Invoke(detected);

        // Echo: play the sound only when something was found, at the moment the wave reaches it.
        if (audioSource != null && soundOnlyWhenDetected && nearestObject < float.MaxValue)
        {
            float delay = nearestObject / Mathf.Max(1f, waveExpandSpeed);
            AudioSource src = echoSource != null ? echoSource : audioSource;
            src.clip = pingClip;
            src.volume = pingVolume * (soundOnEveryPing ? echoVolume : 1f);
            src.PlayDelayed(delay);
        }
        Debug.Log($"[SubmarineSonar] Ping – {detected.Count} hit(s) within {minSonarRange}-{maxSonarRange} m" +
                  (nearestObject < float.MaxValue ? $", nearest object {nearestObject:0} m" : ", no objects (only seabed / open water)"));
    }

    void AnimateWave()
    {
        if (!expanding || wave == null) return;
        wave.position = WaveCentre;   // the submarine can be faster than the wave: keep it around us, or we'd fly through it

        waveRadius += waveExpandSpeed * Time.deltaTime;
        float progress = Mathf.Clamp01(Mathf.InverseLerp(WaveStart, maxSonarRange, waveRadius));
        float fade = 1f - progress * progress;   // fades out near the maximum range

        if (urpScan)
        {
            // The sphere IS the sound wave: radius = waveRadius (1 m -> max range).
            wave.localScale = Vector3.one * waveRadius * 2f;   // a sphere's diameter = 2 x radius
            waveMat.SetVector(OriginId, wave.position);
            waveMat.SetFloat(RadiusId, waveRadius);
            // World -> hull box (inside = -0.5 to 0.5), 4% bigger than the collider.
            Matrix4x4 hull = hullBox != null
                ? transform.localToWorldMatrix * Matrix4x4.TRS(hullBox.center, Quaternion.identity, hullBox.size * 1.04f)
                : Matrix4x4.TRS(transform.position, Quaternion.identity, Vector3.one * 6f);
            Shader.SetGlobalMatrix(HullId, hull.inverse);
            waveMat.SetFloat(FadeId, fade);
            waveMat.SetColor("_ScanColor", scanColor);
            waveMat.SetFloat("_Intensity", scanBrightness);
            waveMat.SetFloat("_ScanWidth", scanWidth);
        }
        else if (waveMat != null)
        {
            wave.localScale = Vector3.one * waveRadius * 2f;   // diameter = 2 x radius
            Color c = new Color(scanColor.r, scanColor.g, scanColor.b, 0.12f * fade);
            if (waveMat.HasProperty("_UnlitColor")) waveMat.SetColor("_UnlitColor", c);
            if (waveMat.HasProperty("_BaseColor")) waveMat.SetColor("_BaseColor", c);
            if (waveMat.HasProperty("_PulseColor")) waveMat.SetColor("_PulseColor", scanColor);
            if (waveMat.HasProperty("_Alpha")) waveMat.SetFloat("_Alpha", 0.6f * fade);
        }

        if (waveRadius >= maxSonarRange)
        {
            expanding = false;
            wave.gameObject.SetActive(false);
        }
    }
}
