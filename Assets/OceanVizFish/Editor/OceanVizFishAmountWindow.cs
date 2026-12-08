using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > OceanViz Fish > Fish Amount
/// How many of each species OceanVizSpawner spawns around you (saved in Assets/OceanVizFish/FishAmount.json and copied
/// into the species library when you press Play). 1 = OceanViz's own starting numbers (25% of each species'
/// maxPopulation). The library's Max Animals still caps the total; the megalodons are never multiplied.
/// </summary>
public class OceanVizFishAmountWindow : EditorWindow
{
    float amount = 1f;

    [MenuItem("Tools/OceanViz Fish/Fish Amount...")]
    static void Open()
    {
        var w = GetWindow<OceanVizFishAmountWindow>(true, "OceanViz Fish Amount");
        w.minSize = new Vector2(380, 200);
        w.amount = OceanVizFishSetup.LoadAmount();
    }

    void OnGUI()
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("How many fish spawn around you", EditorStyles.boldLabel);
        amount = EditorGUILayout.Slider(new GUIContent("Fish Amount",
            "1 = OceanViz's starting numbers. 2 = twice as many of every species (up to the library's Max Animals)."), amount, 0.1f, 8f);

        var lib = AssetDatabase.LoadAssetAtPath<OceanVizSpeciesLibrary>(OceanVizSpeciesLibrary.AssetPath);
        if (lib != null)
            EditorGUILayout.HelpBox($"Never more than {lib.maxAnimals} animals at once (Max Animals in the species library). " +
                                    "Every fish is a physics body: keep it modest for VR.", MessageType.Info);

        EditorGUILayout.Space();
        if (GUILayout.Button("Save", GUILayout.Height(28))) Save();
        if (lib != null && GUILayout.Button("Open the species library (Max Animals, area size...)"))
            Selection.activeObject = lib;
    }

    void Save()
    {
        OceanVizFishSetup.SaveAmount(amount);
        OceanVizSpeciesLibraryBuilder.Build(false);
        Debug.Log($"[OceanViz Fish] Fish Amount set to {amount:0.##}. It is used the next time you press Play.");
    }
}
