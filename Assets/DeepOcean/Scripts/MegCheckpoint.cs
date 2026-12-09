using UnityEngine;

/// <summary>
/// THE SAFE PLACE: the submarine hangar in Mana One.
///
/// Once the megalodon hunts you, it never gives up (MegalodonChase: Relentless) until the submarine is inside this box.
/// Then: the megalodon leaves and swims home, the alarm stops, a chime plays and the gate lights turn green.
/// The sonar screen in the cockpit shows the way here while you are hunted.
///
/// Gate lights: blue = calm, flashing orange = you are hunted, come here!, green = safe.
/// Put it in the scene with Tools > Mana One > Add Submarine Checkpoint. The green box in the Scene view is the safe area:
/// move the object to move it, change Size to make it bigger or smaller.
/// </summary>
public class MegCheckpoint : MonoBehaviour
{
    public static MegCheckpoint Instance { get; private set; }
    /// <summary>The submarine is in the hangar: the megalodon can't hunt it now.</summary>
    public static bool SubmarineSafe => Instance != null && Instance.inside;

    [Tooltip("Size of the safe area (m).")]
    public Vector3 size = new Vector3(40f, 34f, 94f);
    [Tooltip("The submarine is slowed to this speed (m/s) inside, so it doesn't crash into the back wall. 0 = off.")]
    public float speedInside = 6f;

    [Header("Gate lights")]
    public Color calmColour = new Color(0.2f, 0.7f, 1f);
    public Color huntedColour = new Color(1f, 0.45f, 0.05f);
    public Color safeColour = new Color(0.15f, 1f, 0.35f);
    [Tooltip("Width and height of the light ring (m). It sits at the gate end of the box.")]
    public Vector2 ringSize = new Vector2(39f, 33f);
    [Tooltip("Moves the light ring (m): right, up, out of the gate.")]
    public Vector3 ringOffset = new Vector3(0f, -3f, 4f);
    [Tooltip("Brightness of the lamps inside the hangar. 0 = no lamps.")]
    public float lampBrightness = 60f;

    [Header("Sound")]
    [Tooltip("Plays when you reach the checkpoint. Empty = a simple chime.")]
    public AudioClip reachedSound;
    [Range(0f, 1f)] public float reachedVolume = 0.6f;

    [Header("Read-only (for checking)")]
    [SerializeField] bool inside;
    [SerializeField] bool hunted;
    [SerializeField] int timesReached;

    /// <summary>A megalodon is hunting the submarine right now, and how far away it is (m).</summary>
    public bool Hunted => hunted;
    public float MegalodonDistance { get; private set; } = -1f;
    /// <summary>The gate: where to steer to.</summary>
    public Vector3 Gate => transform.TransformPoint(new Vector3(0f, 0f, size.z * 0.5f));
    public event System.Action Reached;

    SubmarineController submarine;
    SubmarineLocomotion locomotion;
    BoxCollider hull;
    OceanAudioManager sound;
    AudioSource source;
    LineRenderer ring;
    Material ringMaterial;
    Light[] lamps;
    MegalodonChase[] megs = new MegalodonChase[0];
    float nextFind;

    void OnEnable() => Instance = this;
    void OnDisable() { if (Instance == this) Instance = null; }

    void Start()
    {
        sound = FindFirstObjectByType<OceanAudioManager>();
        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        MakeLights();
    }

    void OnDestroy() { if (ringMaterial != null) Destroy(ringMaterial); }

    void Update()
    {
        if (Time.time >= nextFind)
        {
            nextFind = Time.time + 1f;
            megs = FindObjectsByType<MegalodonChase>(FindObjectsSortMode.None);
            if (submarine == null)
            {
                submarine = FindFirstObjectByType<SubmarineController>();
                if (submarine != null) { locomotion = submarine.GetComponent<SubmarineLocomotion>(); hull = submarine.GetComponent<BoxCollider>(); }
            }
        }
        hunted = false;
        MegalodonDistance = -1f;
        if (submarine != null)
        {
            Vector3 sub = submarine.transform.position;
            foreach (MegalodonChase m in megs)
            {
                if (m == null || !m.IsHunting) continue;
                hunted = true;
                if (MegalodonDistance < 0f || m.DistanceToSubmarine < MegalodonDistance) MegalodonDistance = m.DistanceToSubmarine;
            }
            Vector3 p = transform.InverseTransformPoint(hull != null ? submarine.transform.TransformPoint(hull.center) : sub);
            // A little bigger on the way out, so it doesn't flicker at the edge.
            Vector3 half = size * 0.5f + Vector3.one * (inside ? 3f : 0f);
            bool now = Mathf.Abs(p.x) < half.x && Mathf.Abs(p.y) < half.y && Mathf.Abs(p.z) < half.z;
            if (now && !inside) Reach();
            inside = now;
            if (inside && speedInside > 0f && locomotion != null && locomotion.isActiveAndEnabled) locomotion.SlowTo(speedInside, 25f);
        }
        UpdateLights();
    }

    void Reach()
    {
        timesReached++;
        inside = true;
        Debug.Log(hunted ? "[Checkpoint] You made it! The megalodon gives up." : "[Checkpoint] Submarine in the hangar: safe.");
        foreach (MegalodonChase m in megs) if (m != null) m.GoHome();
        hunted = false;
        if (sound != null) sound.CalmDown();
        source.PlayOneShot(reachedSound != null ? reachedSound : Chime(), reachedVolume);
        Reached?.Invoke();
    }

    // ---------------------------------------------------------------- lights and chime
    void MakeLights()
    {
        // An eight-sided ring of light around the gate. It is not dimmed by the water, so you can steer by it.
        var go = new GameObject("Gate Light Ring");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(ringOffset.x, ringOffset.y, size.z * 0.5f + ringOffset.z);
        ring = go.AddComponent<LineRenderer>();
        ring.useWorldSpace = false;
        ring.loop = true;
        ring.positionCount = 8;
        float a = ringSize.x * 0.5f, b = ringSize.y * 0.5f, k = 0.45f;
        ring.SetPositions(new[] { new Vector3(-a, -b * k), new Vector3(-a, b * k), new Vector3(-a * k, b), new Vector3(a * k, b),
                                  new Vector3(a, b * k), new Vector3(a, -b * k), new Vector3(a * k, -b), new Vector3(-a * k, -b) });
        ring.widthMultiplier = 0.8f;
        ring.numCornerVertices = 2;
        ringMaterial = new Material(Shader.Find("Sprites/Default"));
        ring.sharedMaterial = ringMaterial;
        ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        lamps = new Light[lampBrightness > 0f ? 2 : 0];
        for (int i = 0; i < lamps.Length; i++)
        {
            var lamp = new GameObject("Hangar Lamp " + (i + 1));
            lamp.transform.SetParent(transform, false);
            lamp.transform.localPosition = new Vector3(0f, size.y * 0.4f, size.z * (i == 0 ? 0.25f : -0.2f));
            lamps[i] = lamp.AddComponent<Light>();
            lamps[i].type = LightType.Point;
            lamps[i].range = 55f;
            lamps[i].shadows = LightShadows.None;
        }
    }

    void UpdateLights()
    {
        Color c = inside ? safeColour : hunted ? huntedColour : calmColour;
        float blink = hunted && !inside ? 0.35f + 0.65f * Mathf.Abs(Mathf.Sin(Time.time * 4f)) : 1f;
        Color shown = c * blink;
        shown.a = 1f;
        ring.startColor = ring.endColor = shown;
        foreach (Light l in lamps)
        {
            l.color = Color.Lerp(Color.white, c, inside || hunted ? 0.7f : 0.3f);
            l.intensity = lampBrightness * blink;
        }
    }

    AudioClip chime;
    AudioClip Chime()
    {
        if (chime != null) return chime;
        const int rate = 44100;
        var d = new float[(int)(rate * 1.6f)];
        float[] notes = { 523.25f, 659.25f, 783.99f };   // three notes going up
        for (int n = 0; n < notes.Length; n++)
            for (int i = (int)(n * 0.18f * rate); i < d.Length; i++)
            {
                float t = i / (float)rate - n * 0.18f;
                d[i] += 0.25f * Mathf.Sin(2f * Mathf.PI * notes[n] * t) * Mathf.Exp(-3.5f * t) * Mathf.Clamp01(t * 200f);
            }
        chime = AudioClip.Create("Checkpoint chime", d.Length, 1, rate, false);
        chime.SetData(d, 0);
        return chime;
    }

    void OnDrawGizmos()
    {
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(0.15f, 1f, 0.35f, 0.9f);
        Gizmos.DrawWireCube(Vector3.zero, size);
        Gizmos.color = new Color(0.15f, 1f, 0.35f, 0.06f);
        Gizmos.DrawCube(Vector3.zero, size);
    }
}
