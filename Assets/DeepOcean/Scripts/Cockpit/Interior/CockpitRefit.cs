using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Sits on "Cockpit Refit" (new seat + two short HOTAS stands). It only remembers what was hidden or moved, so
/// Tools > Deep Ocean > Submarine Cockpit > Undo Seat And Stands can put the old seat and consoles back.
/// </summary>
public class CockpitRefit : MonoBehaviour
{
    [System.Serializable] public class Moved { public Transform target; public Vector3 localPosition; public Quaternion localRotation; }

    public List<Renderer> hiddenRenderers = new List<Renderer>();
    public List<GameObject> hiddenObjects = new List<GameObject>();
    public List<Moved> moved = new List<Moved>();
}
