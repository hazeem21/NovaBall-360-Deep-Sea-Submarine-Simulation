using UnityEngine;

/// <summary>
/// Tells our scripts whether the XR Interaction Toolkit's simulator is running
/// (XR Interaction Simulator, or the older XR Device Simulator).
///
/// The simulator uses the keyboard to fake a headset and controllers (W A S D Q E, arrows, Space, Shift, C, R ...).
/// While it is running, the submarine scripts IGNORE their own keyboard keys, so the two don't fight.
/// You then drive the submarine through the simulated Quest controllers' thumbsticks and buttons,
/// exactly like with a real headset.
/// </summary>
public static class XRSimulatorDetector
{
    static bool cachedResult;
    static float nextCheckTime = -1f;

    /// <summary>True while an XR simulator is active in the scene (checked about once per second).</summary>
    public static bool IsSimulatorActive
    {
        get
        {
            if (Time.unscaledTime >= nextCheckTime)
            {
                nextCheckTime = Time.unscaledTime + 1f;
                cachedResult = FindSimulator();
            }
            return cachedResult;
        }
    }

    static bool FindSimulator()
    {
        // Compare by class name so this script works even if the XR Interaction Toolkit is removed later.
        foreach (MonoBehaviour behaviour in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (behaviour == null || !behaviour.isActiveAndEnabled) continue;
            string typeName = behaviour.GetType().Name;
            if (typeName == "XRInteractionSimulator" || typeName == "XRDeviceSimulator")
                return true;
        }
        return false;
    }
}
