using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gives the GLB's own cabin lights (Interior_Lights: Dashboard_Glow, Cabin_Overhead, ...) a mood that follows the dive.
///   DEEP: the cabin is turned down a little and cooled towards blue as you go deeper ("night running"), so the
///         screens and the view outside stay easy to read in the dark zones.
///   DANGER: when the megalodon closes in, or a critical warning is up, the cabin shifts towards red and pulses
///         slowly (on top of CockpitWarningLights' own warning lamps, if you added them).
/// The lights' own settings are remembered and restored when this is switched off.
/// </summary>
public class CabinLightMood : MonoBehaviour
{
    [Header("Deep zones")]
    [Tooltip("Cabin brightness at the bottom of the ocean (1 = unchanged).")]
    [Range(0.3f, 1f)] public float deepIntensity = 0.7f;
    public Color deepTint = new Color(0.55f, 0.8f, 1f);
    [Range(0f, 1f)] public float deepTintAmount = 0.35f;

    [Header("Danger")]
    public Color dangerColour = new Color(1f, 0.18f, 0.12f);
    [Range(0f, 1f)] public float dangerAmount = 0.65f;
    [Tooltip("Pulses per second when in danger.")]
    public float pulseRate = 0.8f;

    [Header("Smoothing")]
    [Tooltip("Seconds to settle into a new mood.")]
    public float transitionTime = 1.5f;

    struct Orig { public Light l; public Color c; public float i; }
    readonly List<Orig> lights = new List<Orig>();
    float deep, danger;
    OceanAudioManager oceanAudio;

    void OnEnable()
    {
        lights.Clear();
        foreach (Light l in GetComponentsInChildren<Light>(true)) lights.Add(new Orig { l = l, c = l.color, i = l.intensity });
    }

    void OnDisable()
    {
        foreach (Orig o in lights) if (o.l != null) { o.l.color = o.c; o.l.intensity = o.i; }
    }

    void Update()
    {
        SubmarineMotionState hub = CockpitData.Hub;
        float deepTarget = hub != null ? Mathf.Clamp01(hub.ZoneIndex / 4f) : 0f;
        float dangerTarget = 0f;
        if (hub != null)
            switch (hub.Stage)
            {
                case EncounterStage.Hunted: dangerTarget = 0.25f; break;
                case EncounterStage.Approaching: dangerTarget = 0.6f; break;
                case EncounterStage.Imminent:
                case EncounterStage.Attacked: dangerTarget = 1f; break;
            }
        if (oceanAudio == null) oceanAudio = FindFirstObjectByType<OceanAudioManager>();
        if (oceanAudio != null && oceanAudio.EmergencyOn) dangerTarget = 1f;
        if (CockpitAlerts.Highest >= AlertLevel.Critical) dangerTarget = Mathf.Max(dangerTarget, 0.5f);

        float k = 1f - Mathf.Exp(-Time.deltaTime * 3f / Mathf.Max(0.05f, transitionTime));
        deep = Mathf.Lerp(deep, deepTarget, k);
        danger = Mathf.Lerp(danger, dangerTarget, k);
        float pulse = danger > 0.01f ? 0.75f + 0.25f * Mathf.Sin(Time.time * pulseRate * Mathf.PI * 2f) : 1f;

        foreach (Orig o in lights)
        {
            if (o.l == null) continue;
            Color c = Color.Lerp(o.c, o.c * deepTint, deep * deepTintAmount);
            c = Color.Lerp(c, dangerColour, danger * dangerAmount);
            o.l.color = c;
            o.l.intensity = o.i * Mathf.Lerp(1f, deepIntensity, deep) * Mathf.Lerp(1f, pulse, danger);
        }
    }
}
