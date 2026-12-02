using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Tools > Intro > Fix Helicopter Facing + Seat
/// The AW109 model's nose points along +X, but HeliFlight flies along +Z, so W/S moved the helicopter sideways.
/// This turns the model (HeliFlight's "visual") so its nose points along +Z, turns HeliSeat with it,
/// and puts HeliSeat inside the model so the camera leans together with the cockpit.
public static class HelicopterFixTool
{
    [MenuItem("Tools/Intro/Fix Helicopter Facing + Seat")]
    static void Fix()
    {
        if (EditorApplication.isPlaying)
        {
            EditorUtility.DisplayDialog("Fix Helicopter", "Stop Play mode first, then run this again.", "OK");
            return;
        }

        var flight = Object.FindFirstObjectByType<HeliFlight>();
        if (!flight || !flight.visual)
        {
            EditorUtility.DisplayDialog("Fix Helicopter", "Couldn't find HeliFlight (with its Visual set) in the open scene.", "OK");
            return;
        }

        Transform model = flight.visual;
        var flow = Object.FindFirstObjectByType<GameFlowManager>();
        Transform seat = flow ? flow.heliSeat : null;

        Quaternion turn = Quaternion.Euler(0f, -90f, 0f);
        Vector3 nose = model.localRotation * Vector3.right;           // the model's nose, in Helicopter space
        bool alreadyFacing = Vector3.Dot(nose, Vector3.forward) > 0.9f;

        if (!alreadyFacing)
        {
            Undo.RecordObject(model, "Turn helicopter model");
            model.localRotation = turn * model.localRotation;
            model.localPosition = turn * model.localPosition;

            if (seat && seat.parent == model.parent)
            {
                Undo.RecordObject(seat, "Turn helicopter seat");
                seat.localPosition = turn * seat.localPosition;
                seat.localRotation = turn * seat.localRotation;
            }
        }

        if (seat && !seat.IsChildOf(model))
            Undo.SetTransformParent(seat, model, "Put seat inside helicopter model");

        EditorSceneManager.MarkSceneDirty(model.gameObject.scene);
        Selection.activeTransform = flight.transform;

        EditorUtility.DisplayDialog("Fix Helicopter",
            (alreadyFacing ? "The model already faced forward. " : "Turned the model so its nose faces forward (+Z). ") +
            (seat ? "HeliSeat is now inside the model, so the camera leans with the cockpit.\n\n" :
                    "No GameFlowManager/HeliSeat found, so the seat was not moved.\n\n") +
            "Now press Ctrl+S to save the scene. You may need to turn the Helicopter (Rotation Y) to face Mana One again.",
            "OK");
    }
}
