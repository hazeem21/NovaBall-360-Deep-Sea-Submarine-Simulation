using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > Mana One > Add Submarine Checkpoint: puts the checkpoint in Mana One's submarine hangar and clears the space
/// for your submarine (hides the parked yellow submarine and the crane hook above it). Ctrl+Z undoes all of it.
/// </summary>
public static class MegCheckpointTool
{
    const string Shell = "ManaOne_SubmarineHangar_Shell";
    static readonly string[] InTheWay = { "ManaOne_DisplaySubmarine", "ManaOne_HangarGantryTrolley" };

    [MenuItem("Tools/Mana One/Add Submarine Checkpoint")]
    public static void Add()
    {
        if (Application.isPlaying) { Say("Press Stop first, then click this again."); return; }
        Transform shell = null;
        foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (t.name == Shell) { shell = t; break; }
        var room = shell != null ? shell.GetComponent<Renderer>() : null;
        if (room == null) { Say("I can't find Mana One's hangar (" + Shell + ") in this scene. Open DeepOcean_Main_Abyssal first."); return; }

        Undo.SetCurrentGroupName("Add Submarine Checkpoint");
        int group = Undo.GetCurrentGroup();
        foreach (Transform t in shell.root.GetComponentsInChildren<Transform>(true))
            if (System.Array.IndexOf(InTheWay, t.name) >= 0 && t.gameObject.activeSelf)
            {
                Undo.RecordObject(t.gameObject, "Hide " + t.name);
                t.gameObject.SetActive(false);
                PrefabUtility.RecordPrefabInstancePropertyModifications(t.gameObject);
            }

        var point = Object.FindFirstObjectByType<MegCheckpoint>(FindObjectsInactive.Include);
        bool added = point == null;
        if (added)
        {
            var go = new GameObject("Mana One Checkpoint");
            Undo.RegisterCreatedObjectUndo(go, "Add Submarine Checkpoint");
            go.transform.position = room.bounds.center + new Vector3(0f, 1f, -2.8f);   // the open space inside, gate towards +Z
            point = go.AddComponent<MegCheckpoint>();
        }
        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(shell.gameObject.scene);
        Selection.activeGameObject = point.gameObject;
        if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.FrameSelected();
        Say((added ? "The checkpoint is in Mana One's hangar (the green box)." : "The checkpoint was already there. I only cleared the space.") +
            "\n\nThe parked yellow submarine and the crane hook are hidden, so your submarine fits." +
            (StaticOcclusionCulling.umbraDataSize > 0 ? "\n\nPlease bake Occlusion Culling again (Window > Rendering > Occlusion Culling > Bake)." : "") +
            "\n\nNow press Ctrl+S.");
    }

    static void Say(string text)
    {
        if (Application.isBatchMode) Debug.Log("[Checkpoint] " + text);
        else EditorUtility.DisplayDialog("Submarine checkpoint", text, "OK");
    }
}
