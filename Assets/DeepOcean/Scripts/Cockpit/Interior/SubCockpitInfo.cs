using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Sits on the "SubCockpitUpgrade" object made by Tools > Deep Ocean > Submarine Cockpit > Build Interior.
/// It remembers what the builder changed on the submarine model itself (the interior paint and where the dashboard
/// screens were before they were re-aimed at the seat), so "Remove Interior" can put the model back exactly as it was.
/// You do not need to change anything here.
/// </summary>
public class SubCockpitInfo : MonoBehaviour
{
    [System.Serializable]
    public class MaterialSwap
    {
        public Renderer renderer;
        public Material[] original;
    }

    [System.Serializable]
    public class Placement
    {
        public Transform target;
        public Vector3 localPosition;
        public Quaternion localRotation;
    }

    [TextArea(3, 10)]
    public string notes =
        "Everything under this object was added by the Submarine Cockpit builder (Tools > Deep Ocean > Submarine Cockpit).\n" +
        "Units are metres of the submarine model: X = right, Y = up, Z = forward (towards the window).\n" +
        "The screen housings are children of each dashboard screen (named SubCockpit_Housing).\n" +
        "Rebuild: Tools > Deep Ocean > Submarine Cockpit > Build Interior (manual changes under here are replaced).";

    public List<MaterialSwap> swaps = new List<MaterialSwap>();
    public List<Placement> moved = new List<Placement>();

    public void Restore()
    {
        foreach (var s in swaps)
            if (s != null && s.renderer && s.original != null) s.renderer.sharedMaterials = s.original;
        foreach (var p in moved)
            if (p != null && p.target) { p.target.localPosition = p.localPosition; p.target.localRotation = p.localRotation; }
        swaps.Clear();
        moved.Clear();
    }
}
