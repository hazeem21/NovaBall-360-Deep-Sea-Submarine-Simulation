using UnityEngine;

/// <summary>
/// Flashes the research helicopter's exterior lights: red anti-collision beacons (top and belly) and white strobes,
/// while the steady red / green / white navigation lights stay on. Also switches the belly searchlight.
/// The flashing parts are just glowing meshes turned on and off (no real lights, so it costs nothing).
/// The searchlight is one real spotlight, OFF by default: tick "Searchlight On" or press the key to use it.
/// </summary>
public class HeliExteriorLights : MonoBehaviour
{
    [Tooltip("Red anti-collision beacons: flash once per cycle.")]
    public Renderer[] beacons;
    [Tooltip("White strobes: double flash per cycle.")]
    public Renderer[] strobes;
    [Tooltip("Seconds per flash cycle.")]
    public float cycle = 1.2f;

    [Header("Searchlight")]
    public Light searchlight;
    [Tooltip("The glowing lens of the searchlight (shown while it is on).")]
    public Renderer searchlightLens;
    public bool searchlightOn = false;
    public KeyCode searchlightKey = KeyCode.L;

    void OnEnable() => ApplySearchlight();

    void Update()
    {
        float t = Mathf.Repeat(Time.time, cycle) / cycle;
        bool beaconOn = t < 0.12f;
        bool strobeOn = (t > 0.5f && t < 0.54f) || (t > 0.62f && t < 0.66f);
        SetAll(beacons, beaconOn);
        SetAll(strobes, strobeOn);

        if (searchlightKey != KeyCode.None && Input.GetKeyDown(searchlightKey))
        {
            searchlightOn = !searchlightOn;
            ApplySearchlight();
        }
    }

    void OnValidate() => ApplySearchlight();

    void ApplySearchlight()
    {
        if (searchlight) searchlight.enabled = searchlightOn;
        if (searchlightLens) searchlightLens.enabled = searchlightOn;
    }

    static void SetAll(Renderer[] rs, bool on)
    {
        if (rs == null) return;
        foreach (var r in rs) if (r && r.enabled != on) r.enabled = on;
    }
}
