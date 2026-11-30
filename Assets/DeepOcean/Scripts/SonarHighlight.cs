using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Makes a creature GLOW for a moment when the sonar wave reaches it (cyan outline + soft inner glow),
/// then fade back to normal – like it "lights up" on the sonar.
///
/// The submarine's SubmarineSonar sends "OnSonarPingHit" to everything it detects; this receives it.
/// The glow starts when the expanding wave actually REACHES the creature (not all at once).
/// Added automatically by MarineLifeSpawner to every creature.
/// </summary>
public class SonarHighlight : MonoBehaviour
{
    public Color glowColor = new Color(0.2f, 1f, 0.85f);
    [Tooltip("How bright the glow is at its peak.")]
    public float peakStrength = 1.5f;
    [Tooltip("How long the glow takes to fade out (s).")]
    public float fadeTime = 2f;
    [Tooltip("Speed of the sonar wave (m/s), so the glow starts when the wave arrives. Taken from the sonar if found.")]
    public float waveSpeed = 22f;

    // Shared shader reference so it is included in builds (filled in automatically in the editor).
    [SerializeField, HideInInspector] Shader highlightShader;
    void OnValidate() { if (highlightShader == null) highlightShader = Shader.Find("DeepOcean/URP Sonar Highlight"); }

    Material highlightMat;
    readonly List<Renderer> renderers = new List<Renderer>();
    float glowStartTime = -100f;
    bool added;

    static readonly int StrengthId = Shader.PropertyToID("_Strength");
    static readonly int ColorId = Shader.PropertyToID("_HighlightColor");

    /// <summary>Called by SubmarineSonar (SendMessage) when a ping detects this creature.</summary>
    void OnSonarPingHit()
    {
        // Start glowing when the wave front reaches us.
        var sonar = FindFirstObjectByType<SubmarineSonar>();
        float speed = sonar != null ? sonar.waveExpandSpeed : waveSpeed;
        float distance = sonar != null ? Vector3.Distance(sonar.transform.position, transform.position) : 0f;
        glowStartTime = Time.time + distance / Mathf.Max(1f, speed);
        AddHighlightMaterial();
    }

    void AddHighlightMaterial()
    {
        if (added) return;
        Shader shader = highlightShader != null ? highlightShader : Shader.Find("DeepOcean/URP Sonar Highlight");
        if (shader == null) return;
        highlightMat = new Material(shader);
        highlightMat.SetColor(ColorId, glowColor);
        highlightMat.SetFloat(StrengthId, 0f);

        // Draw the creature a second time with the glow material on top.
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            var mats = new List<Material>(r.sharedMaterials) { highlightMat };
            r.sharedMaterials = mats.ToArray();
            renderers.Add(r);
        }
        added = true;
    }

    void RemoveHighlightMaterial()
    {
        foreach (Renderer r in renderers)
        {
            if (r == null) continue;
            var mats = new List<Material>(r.sharedMaterials);
            mats.Remove(highlightMat);
            r.sharedMaterials = mats.ToArray();
        }
        renderers.Clear();
        added = false;
    }

    void Update()
    {
        if (!added) return;
        float t = Time.time - glowStartTime;
        if (t < 0f) return;                          // the wave hasn't arrived yet
        if (t > fadeTime) { RemoveHighlightMaterial(); return; }

        // Quick flash up, then a slow fade.
        float rise = Mathf.Clamp01(t / 0.15f);
        float fade = 1f - Mathf.Clamp01((t - 0.15f) / Mathf.Max(0.01f, fadeTime - 0.15f));
        highlightMat.SetFloat(StrengthId, peakStrength * rise * fade * fade);
    }

    void OnDestroy()
    {
        if (highlightMat != null) Destroy(highlightMat);
    }
}
