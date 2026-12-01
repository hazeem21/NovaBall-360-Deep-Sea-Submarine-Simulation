using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;

/// <summary>
/// VR COLOUR BOOST – headset screens (and Quest Link's video compression) make the picture look duller
/// and flatter than the Unity editor. This switches on a "VR Boost" Volume (brighter, more contrast,
/// more colour, softer tonemapping) ONLY while a VR headset is active, so the desktop look stays the same.
///
/// Attach to the GameObject that has the VR Boost Volume (the "Add VR Colour Boost" tool does this).
/// Tick "Preview In Editor" to see the boosted look without the headset.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(Volume))]
public class VRLookBoost : MonoBehaviour
{
    [Tooltip("Show the VR look in the editor / Game view too (for tuning without the headset).")]
    public bool previewInEditor = false;

    [Header("Read-only")]
    [SerializeField] bool boostActive;

    Volume volume;

    void OnEnable() { volume = GetComponent<Volume>(); }

    void Update()
    {
        boostActive = XRSettings.isDeviceActive || previewInEditor;
        if (volume != null) volume.weight = boostActive ? 1f : 0f;
    }
}
