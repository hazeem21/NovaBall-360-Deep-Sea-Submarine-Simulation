using UnityEngine;
using UnityEngine.Rendering;   // LensFlareComponentSRP (the sun's "Lens Flare (SRP)") lives here
using AbyssalGarden;           // DepthZones: turns a world height into real metres, same maths as the cockpit depth gauge

/// Turns the sun's shadows and lens flare OFF when the camera is deep, and back ON near the surface.
/// Why: every shadow caster is drawn a second time into the shadow map (~500 extra draw calls),
/// but deep down the sun is too weak for those shadows to be visible.
[RequireComponent(typeof(Light))]           // this script only makes sense on a Light
public class DeepSunSwitch : MonoBehaviour
{
    [Tooltip("Deeper than this (real metres) the sun stops casting shadows.")]
    public float offBelowMetres = 60f;

    [Tooltip("Shallower than this the shadows come back. A bit less than Off Below, " +
             "so they don't flicker on/off when you hover right at the edge.")]
    public float onAboveMetres = 50f;

    [Tooltip("How often to check the depth (seconds). Depth changes slowly, no need to check every frame.")]
    public float checkEvery = 0.5f;

    Light sun;                       // the Light on this object (the Sun)
    LensFlareComponentSRP flare;     // the sun's lens flare (can be missing, that's fine)
    LightShadows normalShadows;      // the shadow type set in the Inspector (Soft/Hard), so we can put it back
    bool deep;                       // are we currently in "deep" mode?
    float nextCheck;                 // the time of the next depth check

    void Awake()
    {
        sun = GetComponent<Light>();                    // find the Light once, not every frame (cheaper)
        flare = GetComponent<LensFlareComponentSRP>();  // null if there's no lens flare
        normalShadows = sun.shadows;                    // remember the original shadow setting
    }

    void Update()
    {
        if (Time.time < nextCheck) return;              // not time yet: do nothing (almost free)
        nextCheck = Time.time + checkEvery;

        Camera cam = Camera.main;                       // the player's camera (tagged MainCamera)
        if (cam == null) return;                        // no camera yet (e.g. while loading): try again later

        float depth = DepthZones.RealDepth(cam.transform.position.y);   // real metres below the surface

        // Two thresholds (called "hysteresis"): go deep below 60 m, only come back above 50 m.
        bool nowDeep = deep ? depth > onAboveMetres : depth > offBelowMetres;
        if (nowDeep == deep) return;                    // nothing changed: don't touch the light
        deep = nowDeep;

        sun.shadows = deep ? LightShadows.None : normalShadows;   // shadows off when deep, original when shallow
        if (flare != null) flare.enabled = !deep;                  // the sun can't be seen from deep water anyway
    }
}