using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// EDITOR-ONLY one-click tool:  Tools > Deep Ocean > Add Live Sonar Screen (right cockpit screen)
///
/// Puts the green live sonar screen (SonarDisplay, from the Nova Controller Test project) on Submarine_Rig, on the
/// RIGHT cockpit screen, with the same position and size as in that project. It shows:
///   - passive: moving fish heard as bearing lines, refreshed by the rotating sweep;
///   - active: echoes of rock and fish after every ping (Tab / P, gamepad B, Quest left trigger, joystick trigger).
/// Running it again only updates the settings. Undo with Ctrl+Z.
/// </summary>
public static class LiveSonarScreenTool
{
    const string MaterialPath = "Assets/Materials/Sonar/SonarDisplay.mat";

    [MenuItem("Tools/Deep Ocean/Add Live Sonar Screen (right cockpit screen)")]
    static void AddScreen()
    {
        GameObject rig = GameObject.Find("Submarine_Rig");
        if (rig == null)
        {
            EditorUtility.DisplayDialog("Live sonar screen", "Could not find 'Submarine_Rig' in the open scene.\nOpen DeepOcean_Main_Abyssal first.", "OK");
            return;
        }

        var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (material == null)
        {
            EditorUtility.DisplayDialog("Live sonar screen", $"The screen material is missing:\n{MaterialPath}", "OK");
            return;
        }

        var screen = rig.GetComponent<SonarDisplay>();
        if (screen == null) screen = Undo.AddComponent<SonarDisplay>(rig);
        else Undo.RecordObject(screen, "Live sonar screen");

        screen.displayMaterial = material;
        screen.eyeName = "Pilot_Eye_Position";
        screen.panelOffset = new Vector3(0.346f, -0.697f, 0.759f);   // right cockpit screen (as in the Nova Controller Test scene)
        screen.panelSize = 0.21f;
        screen.range = 150f;
        screen.contactRoots = new[] { "OceanViz_Fish" };              // the fish in the Abyssal scene

        bool eyeFound = false;
        foreach (Transform t in rig.GetComponentsInChildren<Transform>(true))
            if (t.name == screen.eyeName) { eyeFound = true; break; }

        EditorUtility.SetDirty(screen);
        EditorSceneManager.MarkSceneDirty(rig.scene);
        Selection.activeGameObject = rig;

        string msg = "The live sonar screen is on the right cockpit screen. It is built when you press Play.\n\n" +
                     "Ping with Tab / P, gamepad B, the Quest left trigger or the joystick trigger.\n\nPress Ctrl+S to save the scene.";
        if (!eyeFound)
            msg += "\n\nNote: 'Pilot_Eye_Position' was not found under Submarine_Rig, so the screen is placed relative to the rig itself. " +
                   "Adjust 'Panel Offset' on the Sonar Display component if it is in the wrong place.";
        EditorUtility.DisplayDialog("Live sonar screen", msg, "OK");
    }
}
