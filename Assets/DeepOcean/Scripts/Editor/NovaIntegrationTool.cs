using Eight360.SDK;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// EDITOR-ONLY one-click tool:  Tools > Deep Ocean > Add NOVA + Sonar to Submarine
///
/// Brings the NOVA ball set-up from the "Nova Controller Test" scene into the main scene:
///   - adds the ORIGINAL Eight360 NovaController (unchanged script) to Submarine_Rig, using the
///     Submarine_Rig Rigidbody (pilot's hip, x right / y up / z forward, as the NOVA README requires);
///   - copies the NOVA settings your friend used on the "Orientation Cube" prefab
///     (IP address, port, control mode, filter values);
///   - adds the SubmarineSonar sensor (HDRP version of the test scene's sonar ping).
///
/// It does NOT copy the test scene's own movement / light / camera scripts, because the main scene
/// already has those (SubmarineController, VR camera, view toggle) and two of each would fight.
/// Undo with Ctrl+Z.
/// </summary>
public static class NovaIntegrationTool
{
    const string FriendPrefabPath = "Assets/Prefabs/Orientation Cube.prefab";

    [MenuItem("Tools/Deep Ocean/Add NOVA + Sonar to Submarine")]
    static void AddNovaAndSonar()
    {
        GameObject rig = GameObject.Find("Submarine_Rig");
        if (rig == null || rig.GetComponent<Rigidbody>() == null)
        {
            EditorUtility.DisplayDialog("NOVA", "Could not find 'Submarine_Rig' with a Rigidbody in this scene.\nOpen DeepOcean_Main first.", "OK");
            return;
        }

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();

        // ---------- 1. NOVA Controller ----------
        var nova = rig.GetComponent<NovaController>();
        if (nova == null) nova = Undo.AddComponent<NovaController>(rig);
        Undo.RecordObject(nova, "NOVA settings");

        nova.rigidBody = rig.GetComponent<Rigidbody>();

        // Copy your friend's settings from the Orientation Cube prefab, if it is there.
        var friendPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FriendPrefabPath);
        var friendNova = friendPrefab != null ? friendPrefab.GetComponent<NovaController>() : null;
        string source;
        if (friendNova != null)
        {
            nova.novaIpAddress = friendNova.novaIpAddress;
            nova.novaPort = friendNova.novaPort;
            nova.controlMode = friendNova.controlMode;
            nova.motionCueingFactor = friendNova.motionCueingFactor;
            nova.aAccelFilt = friendNova.aAccelFilt;
            nova.aQuatFilt = friendNova.aQuatFilt;
            source = "copied from Orientation Cube prefab";
        }
        else
        {
            nova.novaIpAddress = "localhost";
            nova.novaPort = 28360;
            source = "defaults (Orientation Cube prefab not found)";
        }

        // ---------- 2. Sonar sensor ----------
        var sonar = rig.GetComponent<SubmarineSonar>();
        if (sonar == null) sonar = Undo.AddComponent<SubmarineSonar>(rig);

        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(rig.scene);
        Selection.activeGameObject = rig;

        Debug.Log($"[NOVA] NovaController added to Submarine_Rig ({source}): " +
                  $"{nova.novaIpAddress}:{nova.novaPort}, mode {nova.controlMode}. SubmarineSonar added.");
    }
}
