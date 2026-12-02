using System.Collections;
using UnityEngine;

/// Opens/closes the crane claw fingers between two saved poses.
/// Set the poses in Edit mode: right-click the component header -> "1. Save CLOSED pose" / "2. Save OPEN pose".
public class CraneClaw : MonoBehaviour
{
    public Transform[] fingers;
    public float openSeconds = 1.5f;

    [SerializeField, HideInInspector] Vector3[] closedPos, openPos;
    [SerializeField, HideInInspector] Quaternion[] closedRot, openRot;

    public bool IsOpen { get; private set; }

    [ContextMenu("1. Save CLOSED pose (fingers as they are now)")]
    void SaveClosed()
    {
        RecordUndo(new Object[] { this }, "Save closed pose");
        closedPos = System.Array.ConvertAll(fingers, f => f.localPosition);
        closedRot = System.Array.ConvertAll(fingers, f => f.localRotation);
        Debug.Log("CraneClaw: CLOSED pose saved.", this);
    }

    [ContextMenu("2. Save OPEN pose (fingers as they are now)")]
    void SaveOpen()
    {
        RecordUndo(new Object[] { this }, "Save open pose");
        openPos = System.Array.ConvertAll(fingers, f => f.localPosition);
        openRot = System.Array.ConvertAll(fingers, f => f.localRotation);
        Debug.Log("CraneClaw: OPEN pose saved.", this);
    }

    [ContextMenu("Preview CLOSED")] void PreviewClosed() { RecordUndo(fingers, "Preview claw"); Apply(0f); }
    [ContextMenu("Preview OPEN")]   void PreviewOpen()   { RecordUndo(fingers, "Preview claw"); Apply(1f); }

    public IEnumerator Open()  { yield return Animate(0f, 1f); IsOpen = true; }
    public IEnumerator Close() { yield return Animate(1f, 0f); IsOpen = false; }

    IEnumerator Animate(float from, float to)
    {
        for (float t = 0f; t < 1f; t += Time.deltaTime / openSeconds)
        {
            Apply(Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t)));
            yield return null;
        }
        Apply(to);
    }

    void Apply(float k) // 0 = closed, 1 = open
    {
        bool ready = closedPos != null && openPos != null &&
                     closedPos.Length == fingers.Length && openPos.Length == fingers.Length;
        if (!ready) { Debug.LogWarning("CraneClaw: save the CLOSED and OPEN poses first.", this); return; }

        for (int i = 0; i < fingers.Length; i++)
        {
            fingers[i].localPosition = Vector3.Lerp(closedPos[i], openPos[i], k);
            fingers[i].localRotation = Quaternion.Slerp(closedRot[i], openRot[i], k);
        }
    }

    static void RecordUndo(Object[] targets, string label)
    {
#if UNITY_EDITOR
        UnityEditor.Undo.RecordObjects(targets, label);   // also marks the scene as changed so it saves
#endif
    }
}
