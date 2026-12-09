using UnityEngine;

/// Stops the helicopter flying through Mana One (the helipad, buildings, crane...) or anything else with a collider.
/// HeliFlight moves the helicopter directly (no physics), so a Rigidbody alone would not stop it. Instead, right
/// after HeliFlight has moved it each frame, this pushes it back out of whatever it overlaps. Coming down onto the
/// helipad, it simply rests on the deck.
/// Put it on the Helicopter (the object with HeliFlight). The body box is fitted to the model automatically.
[DefaultExecutionOrder(100)]   // after HeliFlight
public class HeliCollision : MonoBehaviour
{
    [Tooltip("Box around the helicopter body. Made and fitted automatically when the game starts if empty.")]
    public BoxCollider body;
    [Tooltip("Fit the box to the helicopter model (without the rotor blades) when the game starts.")]
    public bool autoFitBox = true;
    [Tooltip("Small gap kept between the helicopter and what it touches.")]
    public float skin = 0.02f;

    [Header("Read-only (for checking)")]
    [SerializeField] bool grounded;
    [SerializeField] string touching = "";

    /// <summary>True while it is resting on something below it (e.g. the helipad deck).</summary>
    public bool Grounded => grounded;
    /// <summary>True while it is pushed back by anything.</summary>
    public bool Touching => touching.Length > 0;
    /// <summary>World height of the bottom of the helicopter body (the skids).</summary>
    public float BottomY => body ? body.bounds.min.y : transform.position.y;

    /// <summary>Flew into something new: point, direction away from it, speed into it (m/s). Used by HeliNovaFeed.</summary>
    public event System.Action<Vector3, Vector3, float> Hit;

    readonly Collider[] hits = new Collider[32];
    Vector3 lastPosition;
    float lastTouch = -999f;
    bool hasLast;

    void Awake()
    {
        if (!body)
        {
            body = gameObject.AddComponent<BoxCollider>();
            autoFitBox = true;
        }
        if (autoFitBox) FitBox();
    }

    void LateUpdate()
    {
        grounded = false;
        touching = "";
        if (!body || !body.enabled) return;
        Vector3 moved = hasLast ? transform.position - lastPosition : Vector3.zero;
        Vector3 hitDir = Vector3.zero, hitPoint = Vector3.zero;

        for (int pass = 0; pass < 4; pass++)
        {
            Physics.SyncTransforms();   // make the physics world see where HeliFlight just moved us
            Vector3 centre = transform.TransformPoint(body.center);
            Vector3 half = Vector3.Scale(body.size * 0.5f, transform.lossyScale);
            int n = Physics.OverlapBoxNonAlloc(centre, half, hits, transform.rotation, ~0, QueryTriggerInteraction.Ignore);

            bool pushed = false;
            for (int i = 0; i < n; i++)
            {
                Collider other = hits[i];
                if (other == body || other.transform.IsChildOf(transform)) continue;

                if (Physics.ComputePenetration(body, transform.position, transform.rotation,
                                               other, other.transform.position, other.transform.rotation,
                                               out Vector3 dir, out float dist))
                {
                    transform.position += dir * (dist + skin);
                    if (dir.y > 0.5f) grounded = true;
                    if (hitDir == Vector3.zero) { hitDir = dir; hitPoint = centre - dir * half.magnitude; }
                    touching = other.name;
                    pushed = true;
                }
            }
            if (!pushed) break;
        }

        lastPosition = transform.position;
        hasLast = true;
        if (hitDir == Vector3.zero) return;
        bool newHit = Time.time - lastTouch > 0.35f;   // leaning on a wall is one hit, not one every frame
        lastTouch = Time.time;
        if (newHit && Time.deltaTime > 0f) Hit?.Invoke(hitPoint, hitDir, Mathf.Max(0f, -Vector3.Dot(moved, hitDir)) / Time.deltaTime);
    }

    [ContextMenu("Fit box to model")]
    void FitBox()
    {
        bool first = true;
        Bounds b = default;
        foreach (var mf in GetComponentsInChildren<MeshFilter>())
        {
            // blades would make the box far too wide; the research details (antennas, lights, paint) are not the body
            if (!mf.sharedMesh || IsRotor(mf.transform) || IsUnder(mf.transform, "ResearchUpgrade")) continue;
            Bounds mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = mb.center + Vector3.Scale(mb.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 local = transform.InverseTransformPoint(mf.transform.TransformPoint(corner));
                if (first) { b = new Bounds(local, Vector3.zero); first = false; }
                else b.Encapsulate(local);
            }
        }
        if (first) return;
        body.center = b.center;
        body.size = b.size;
    }

    bool IsRotor(Transform t)
    {
        for (; t != null && t != transform; t = t.parent)
            if (t.name.Contains("Rotor")) return true;
        return false;
    }

    bool IsUnder(Transform t, string name)
    {
        for (; t != null && t != transform; t = t.parent)
            if (t.name == name) return true;
        return false;
    }
}
