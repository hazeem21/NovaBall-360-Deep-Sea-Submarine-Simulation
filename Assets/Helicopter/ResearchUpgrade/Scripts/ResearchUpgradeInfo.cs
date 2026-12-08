using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Sits on the "ResearchUpgrade" object made by Tools > Intro > Research Helicopter > Build Details.
/// It remembers the helicopter model's ORIGINAL materials (before the white / navy research paint scheme was applied),
/// so "Remove Details" can put the helicopter back exactly as it was. You do not need to change anything here.
/// </summary>
public class ResearchUpgradeInfo : MonoBehaviour
{
    [System.Serializable]
    public class MaterialSwap
    {
        public Renderer renderer;
        public Material[] original;
    }

    [TextArea(3, 10)]
    public string notes =
        "Everything under this object was added by the Research Helicopter builder.\n" +
        "Units here are metres of the real helicopter: X = right, Y = up, Z = forward (towards the nose).\n" +
        "Move a part: select it and change Position. Change a screen: select it, see HeliDisplay.\n" +
        "Rebuild: Tools > Intro > Research Helicopter > Build Details (your manual changes under here are replaced).";

    public List<MaterialSwap> swaps = new List<MaterialSwap>();

    public void RestoreMaterials()
    {
        foreach (var s in swaps)
            if (s != null && s.renderer && s.original != null) s.renderer.sharedMaterials = s.original;
        swaps.Clear();
    }
}
