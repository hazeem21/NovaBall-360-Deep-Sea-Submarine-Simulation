using UnityEngine;

/// Builds a simple helipad (deck, painted ring, "H", edge lights) from primitives.
/// Add to an empty GameObject placed where you want the pad. The GameObject's forward
/// is the landing direction (the heli lands facing it). The deck TOP is at this object's Y.
[RequireComponent(typeof(HelipadLandingTarget))]
public class HelipadBuilder : MonoBehaviour
{
    [SerializeField] private bool buildOnAwake = true;
    [SerializeField] private float radius = 7f;
    [SerializeField] private float thickness = 0.5f;
    [SerializeField] private int lightCount = 20;
    [SerializeField] private Color deckColor = new Color(0.22f, 0.22f, 0.25f);
    [SerializeField] private Color markingColor = Color.white;
    [SerializeField] private Color lightColor = new Color(1f, 0.8f, 0.1f);

    private const string RootName = "Generated";
    private const string TouchdownName = "TouchdownPoint";

    private void Awake()
    {
        if (buildOnAwake) Build();
    }

    [ContextMenu("Build Helipad")]
    public void Build()
    {
        Transform old = transform.Find(RootName);
        if (old != null) SafeDestroy(old.gameObject);

        Transform root = new GameObject(RootName).transform;
        root.SetParent(transform, false);

        // Deck (top surface at local y = 0). Only the deck has a collider.
        Prim(PrimitiveType.Cylinder, "Deck", root,
            new Vector3(0f, -thickness * 0.5f, 0f),
            new Vector3(radius * 2f, thickness * 0.5f, radius * 2f), deckColor, true);

        // Painted ring: white disc with a deck-coloured disc on top.
        Prim(PrimitiveType.Cylinder, "RingOuter", root, new Vector3(0f, 0.005f, 0f),
            new Vector3(radius * 1.8f, 0.005f, radius * 1.8f), markingColor, false);
        Prim(PrimitiveType.Cylinder, "RingInner", root, new Vector3(0f, 0.015f, 0f),
            new Vector3(radius * 1.7f, 0.005f, radius * 1.7f), deckColor, false);

        // The "H"
        float s = radius * 0.5f;
        float y = 0.025f;
        Prim(PrimitiveType.Cube, "H_Left", root, new Vector3(-s * 0.45f, y, 0f),
            new Vector3(0.5f, 0.01f, s * 1.3f), markingColor, false);
        Prim(PrimitiveType.Cube, "H_Right", root, new Vector3(s * 0.45f, y, 0f),
            new Vector3(0.5f, 0.01f, s * 1.3f), markingColor, false);
        Prim(PrimitiveType.Cube, "H_Bar", root, new Vector3(0f, y, 0f),
            new Vector3(s * 0.9f, 0.01f, 0.5f), markingColor, false);

        // Edge lights
        for (int i = 0; i < lightCount; i++)
        {
            float a = i / (float)lightCount * Mathf.PI * 2f;
            Vector3 p = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius * 0.96f + Vector3.up * 0.15f;
            Prim(PrimitiveType.Sphere, "Light_" + i, root, p, Vector3.one * 0.35f, lightColor, false);
        }

        // Touchdown point (kept outside the Generated root so rebuilds don't remove it).
        Transform tp = transform.Find(TouchdownName);
        if (tp == null)
        {
            tp = new GameObject(TouchdownName).transform;
            tp.SetParent(transform, false);
        }
        tp.localPosition = Vector3.zero;
        tp.localRotation = Quaternion.identity;

        GetComponent<HelipadLandingTarget>().Configure(tp, 0f);
    }

    private Transform Prim(PrimitiveType type, string objName, Transform parent,
                           Vector3 localPos, Vector3 localScale, Color color, bool withCollider)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = objName;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = localScale;

        Collider col = go.GetComponent<Collider>();
        if (col != null) SafeDestroy(col);
        if (withCollider) go.AddComponent<MeshCollider>();

        Renderer r = go.GetComponent<Renderer>();
        Material m = new Material(r.sharedMaterial); // clone default (works in Built-in and URP)
        m.color = color;
        r.sharedMaterial = m;
        return go.transform;
    }

    private static void SafeDestroy(Object o)
    {
        if (Application.isPlaying) Destroy(o);
        else DestroyImmediate(o);
    }
}
