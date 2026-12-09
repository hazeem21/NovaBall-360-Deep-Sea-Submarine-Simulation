using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Shows the submarine's window CRACKING, together with the cracking sound.
///
/// OceanAudioManager decides when the glass cracks (too many bangs, sooner when you are deep) and plays the sound. This
/// draws the cracks: they grow on the LOUD parts of the sound, so you see each "crack" as you hear it. Every new crack
/// adds another star; when the window is full the existing ones grow bigger. Back at the surface the glass is whole again.
///
/// Nothing to place in the scene: it adds itself to the window (Panoramic_Glass). To change the settings for good, add
/// this script to Panoramic_Glass yourself.
/// Test: press Play, dive, click "Ocean Audio Manager", then its three dots > "Test: crack the glass".
/// </summary>
public class GlassCracks : MonoBehaviour
{
    public const string GlassName = "Panoramic_Glass", EyeName = "Pilot_Eye_Position";
    const int Max = 8;   // the shader's arrays

    [Tooltip("Most crack stars in the window (then they only grow bigger).")]
    [Range(1, Max)] public int maxCracks = 6;
    [Tooltip("Size of a crack (smallest, biggest). 0.5 is about 30 degrees of your view.")]
    public Vector2 crackSize = new Vector2(0.45f, 0.75f);
    [Tooltip("Thickness of the lines.")]
    [Range(0.0005f, 0.01f)] public float lineWidth = 0.0022f;
    [Tooltip("How clearly you see the cracks.")]
    [Range(0f, 1f)] public float opacity = 0.85f;
    public Color colour = new Color(0.82f, 0.93f, 1f);

    class Star { public Vector3 dir; public float size, seed, grown, from, to, start, pitch; public bool growing; }

    // Where the cracks come: left/right and up/down (degrees) as the pilot sees the window. Not straight ahead first.
    static readonly Vector2[] Spots = { new(19, 6), new(-28, 10), new(40, -8), new(-12, -9), new(4, 17), new(-46, -6), new(20, -14), new(38, 12) };

    readonly List<Star> stars = new List<Star>();
    readonly Vector4[] dirs = new Vector4[Max], data = new Vector4[Max];
    OceanAudioManager sound;
    Renderer overlay;
    Material mat;
    AudioClip measured;
    float[] curve;          // how much of the clip's "crack" has sounded, 0-1, every 1/50 s
    float clipLength = 2f;
    int next;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (FindFirstObjectByType<GlassCracks>() != null) return;
        var sub = FindFirstObjectByType<SubmarineController>(FindObjectsInactive.Include);
        if (sub == null) return;
        foreach (Transform t in sub.GetComponentsInChildren<Transform>(true))
            if (t.name == GlassName) { t.gameObject.AddComponent<GlassCracks>(); return; }
        Debug.LogWarning($"[GlassCracks] No '{GlassName}' in the submarine: the glass cracks with sound only.");
    }

    void Start()
    {
        sound = FindFirstObjectByType<OceanAudioManager>();
        var shader = Resources.Load<Shader>("SubmarineGlassCracks");
        var filter = GetComponent<MeshFilter>();
        if (sound == null || shader == null || filter == null) { enabled = false; return; }

        // A copy of the window that only draws the cracks (the glass itself is not changed).
        mat = new Material(shader);
        var go = new GameObject("Glass Cracks");
        go.layer = gameObject.layer;
        go.transform.SetParent(transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
        overlay = go.AddComponent<MeshRenderer>();
        overlay.sharedMaterial = mat;
        overlay.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        overlay.receiveShadows = false;
        overlay.enabled = false;

        Vector3 eye = new Vector3(0f, 0.48f, -0.3f);
        foreach (Transform t in transform.parent != null ? transform.parent.GetComponentsInChildren<Transform>(true) : new Transform[0])
            if (t.name == EyeName) { eye = transform.InverseTransformPoint(t.position); break; }
        mat.SetVector("_CrackEye", eye);

        sound.GlassCracked += OnCrack;
        Measure(sound.cracking);   // now, not during the dive
    }

    void OnDestroy()
    {
        if (sound != null) sound.GlassCracked -= OnCrack;
        if (mat != null) Destroy(mat);
    }

    // strength 1 = a bang, less = the pressure working on glass that is already cracked
    void OnCrack(float strength, float pitch)
    {
        Measure(sound.cracking);
        if (strength >= 1f || stars.Count == 0)
        {
            if (stars.Count < Mathf.Clamp(maxCracks, 1, Max))
            {
                Vector2 spot = Spots[next++ % Spots.Length] + Random.insideUnitCircle * 5f;
                stars.Add(new Star { dir = Quaternion.Euler(-spot.y, spot.x, 0f) * Vector3.forward, size = Random.Range(crackSize.x, crackSize.y), seed = Random.Range(0f, 90f) });
                Grow(stars[stars.Count - 1], 0.7f, pitch);
                if (stars.Count > 1) Grow(stars[Random.Range(0, stars.Count - 1)], 0.2f, pitch);
                return;
            }
            foreach (Star s in stars) Grow(s, 0.15f, pitch);
        }
        else Grow(stars[Random.Range(0, stars.Count)], 0.2f, pitch);
    }

    void Grow(Star s, float by, float pitch)
    {
        s.from = s.grown;
        s.to = Mathf.Min(1.6f, s.grown + by);
        s.start = Time.time;
        s.pitch = Mathf.Max(0.1f, pitch);
        s.growing = true;
    }

    void Update()
    {
        if (stars.Count == 0) return;
        if (!sound.GlassIsCracked) { stars.Clear(); next = 0; overlay.enabled = false; return; }   // surfaced: whole again
        for (int i = 0; i < stars.Count; i++)
        {
            Star s = stars[i];
            if (s.growing)
            {
                float t = (Time.time - s.start) * s.pitch;
                // a first snap at once (the bang), then along with the sound
                s.grown = Mathf.Lerp(s.from, s.to, Mathf.Lerp(0.2f * Mathf.Clamp01(t / 0.08f), 1f, Sounded(t)));
                if (t >= clipLength) s.growing = false;
            }
            dirs[i] = new Vector4(s.dir.x, s.dir.y, s.dir.z, s.size);
            data[i] = new Vector4(s.grown, s.seed, 0f, 0f);
        }
        mat.SetVectorArray("_CrackDir", dirs);
        mat.SetVectorArray("_CrackData", data);
        mat.SetFloat("_CrackCount", stars.Count);
        mat.SetFloat("_LineWidth", lineWidth);
        mat.SetFloat("_Opacity", opacity);
        mat.SetColor("_LineColor", colour);
        overlay.enabled = true;
    }

    // ---------------------------------------------------------------- following the sound
    float Sounded(float t)
    {
        if (curve == null) return 1f - Mathf.Pow(1f - Mathf.Clamp01(t / clipLength), 3f);   // can't read the clip: quick, then slower
        float f = t * 50f;
        int i = Mathf.FloorToInt(f);
        if (i < 0) return 0f;
        return i >= curve.Length - 1 ? 1f : Mathf.Lerp(curve[i], curve[i + 1], f - i);
    }

    // Adds up the loud moments of the clip: where the sound cracks, the curve jumps up.
    void Measure(AudioClip clip)
    {
        if (clip == measured) return;
        if (clip != null && clip.loadState != AudioDataLoadState.Loaded)
        {
            clip.LoadAudioData();   // "Preload Audio Data" is off for this sound: load it now
            if (clip.loadState == AudioDataLoadState.Loading) { clipLength = Mathf.Max(0.1f, clip.length); return; }   // measured at the next crack
        }
        measured = clip;
        curve = null;
        clipLength = 2f;
        if (clip == null) return;
        clipLength = Mathf.Max(0.1f, clip.length);
        if (clip.loadType != AudioClipLoadType.DecompressOnLoad) return;
        var samples = new float[clip.samples * clip.channels];
        if (!clip.GetData(samples, 0)) return;
        int step = Mathf.Max(1, clip.frequency / 50) * clip.channels, n = samples.Length / step;
        if (n < 2) return;
        var c = new float[n + 1];
        for (int i = 0; i < n; i++)
        {
            float e = 0f;
            for (int k = i * step; k < (i + 1) * step; k++) e += samples[k] * samples[k];
            c[i + 1] = c[i] + Mathf.Pow(e / step, 0.75f);   // loud parts count most, quiet ones hardly
        }
        if (c[n] < 1e-7f) return;
        for (int i = 0; i <= n; i++) c[i] /= c[n];
        curve = c;
    }
}
