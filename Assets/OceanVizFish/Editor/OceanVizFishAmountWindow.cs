using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > OceanViz Fish > Fish Amount
/// Sets how many fish "Add All Fish To Open Scene" places (saved in Assets/OceanVizFish/FishAmount.json).
/// A bigger Abyssal world (World Scale) has much more water, so it needs more fish to feel alive.
/// The megalodons are never multiplied: there are always exactly two.
/// </summary>
public class OceanVizFishAmountWindow : EditorWindow
{
    float amount = 1f;

    [MenuItem("Tools/OceanViz Fish/Fish Amount...")]
    static void Open()
    {
        var w = GetWindow<OceanVizFishAmountWindow>(true, "OceanViz Fish Amount");
        w.minSize = new Vector2(380, 260);
        w.amount = OceanVizFishSetup.LoadAmount();
    }

    void OnGUI()
    {
        float scale = AbyssalGarden.Layout.Scale;
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("How many fish to place", EditorStyles.boldLabel);
        amount = EditorGUILayout.Slider(new GUIContent("Fish Amount",
            "1 = the normal numbers. 4 = four times as many schools and lone animals, spread over the ocean."), amount, 0.25f, 8f);

        int count = OceanVizFishSetup.EstimateCount(amount);
        EditorGUILayout.LabelField($"About {count:N0} animals (the 2 megalodons included, never multiplied).");
        EditorGUILayout.LabelField($"Abyssal World Scale: {scale:0.#}  (the ocean floor area is {scale * scale:0.#}x the original).");

        if (count > 2500)
            EditorGUILayout.HelpBox("Every fish is a physics body. This many can lower the frame rate, especially in VR. " +
                                    "Try it, and turn it down if it stutters.", MessageType.Warning);

        // Recommendation: grow with the world, but slower than its area (so VR keeps a good frame rate).
        float recommended = Mathf.Clamp(Mathf.Round(scale * 2f) / 2f, 1f, 8f);
        if (GUILayout.Button($"Recommended for World Scale {scale:0.#}: {recommended:0.#}  (about {OceanVizFishSetup.EstimateCount(recommended):N0} animals)"))
            amount = recommended;

        EditorGUILayout.Space();
        if (GUILayout.Button("Save")) Save();
        if (GUILayout.Button("Save and Add All Fish To Open Scene", GUILayout.Height(30)))
        {
            Save();
            OceanVizFishSetup.AddAll();
        }
    }

    void Save()
    {
        OceanVizFishSetup.SaveAmount(amount);
        Debug.Log($"[OceanViz Fish] Fish Amount set to {amount:0.##} (about {OceanVizFishSetup.EstimateCount(amount):N0} animals). " +
                  "Run Add All Fish To Open Scene to place them.");
    }
}
