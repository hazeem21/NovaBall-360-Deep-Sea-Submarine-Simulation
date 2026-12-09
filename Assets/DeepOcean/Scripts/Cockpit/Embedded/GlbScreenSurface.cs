using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Turns one of the GLB submarine's own screens (Navigation_Screen, Sonar_Screen, ...) into a working display.
///
/// How it fits the model:
///   The GLB screen is a graphite BEZEL (kept as it is) around a glass FACE (material "Screen_..."). The setup tool
///   measures that face from the mesh: its centre, the way it faces the pilot, which way is "up" and its exact size.
///   At Play the display is built exactly on that face:
///     1. the face's baked picture is swapped for dark, glossy glass (Screen Off Material) - the bezel is untouched;
///     2. the live picture (a small world-space canvas) sits 1.5 mm in front of the glass, inset from the bezel;
///     3. a clear cover glass (Glass Material) sits on top, so cabin lights and reflections slide over the picture.
///   It follows the screen if the model moves, because everything is a child of the screen object.
///
/// One display script (NavigationScreen, DepthScreen, ...) on the same object draws the content.
/// Fine-tune with Inset / Position Nudge / Size Scale; press "Measure Screen Face" (the ⋮ menu) after changing the model.
/// </summary>
[DisallowMultipleComponent]
public class GlbScreenSurface : MonoBehaviour
{
    [Header("Screen face (measured from the GLB mesh by the setup tool)")]
    [Tooltip("The screen-glass material's name starts with this (the GLB names them Screen_NAV, Screen_SONAR, ...).")]
    public string screenMaterialPrefix = "Screen_";
    [Tooltip("Measured. Centre of the glass, in this object's local space.")]
    public Vector3 faceCentre;
    [Tooltip("Measured. Points out of the glass towards the pilot.")]
    public Vector3 faceNormal = Vector3.back;
    [Tooltip("Measured. The picture's 'up' along the glass.")]
    public Vector3 faceUp = Vector3.up;
    [Tooltip("Measured. Width and height of the flat glass (model units).")]
    public Vector2 faceSize = new Vector2(0.3f, 0.2f);
    [Tooltip("Measured. Which part (sub-mesh) of the mesh is the glass.")]
    public int faceSubmesh = -1;
    public bool measured;

    [Header("Fit (fine-tuning)")]
    [Tooltip("Distance of the picture in front of the glass (model units: 0.0015 = 1.5 mm). Raise it a little if the picture flickers.")]
    [Range(0.0005f, 0.01f)] public float surfaceOffset = 0.0015f;
    [Tooltip("Dark glass margin left between the picture and the bezel, as a fraction of the glass.")]
    [Range(0f, 0.2f)] public float inset = 0.05f;
    [Tooltip("Move the picture along the glass (x = right, y = up, model units).")]
    public Vector2 positionNudge;
    [Tooltip("Scale the picture (1 = fills the glass minus the inset).")]
    [Range(0.5f, 1.2f)] public float sizeScale = 1f;

    [Header("Look")]
    [Tooltip("Swap the GLB's baked screen picture for dark glossy glass (the live picture is drawn on top).")]
    public bool replaceBakedPicture = true;
    [Tooltip("Dark, glossy 'screen off' glass (made by the setup tool).")]
    public Material screenOffMaterial;
    [Tooltip("Put a clear reflective cover glass over the picture.")]
    public bool coverGlass = true;
    [Tooltip("Clear, reflective cover glass (made by the setup tool).")]
    public Material glassMaterial;
    [Tooltip("Add a thin raised frame around the glass, in the screen's own graphite material (the GLB screen is a flat slab).")]
    public bool raisedBezel = true;
    [Tooltip("Frame width and height above the glass (model units).")]
    public Vector2 bezelWidthHeight = new Vector2(0.008f, 0.004f);

    /// <summary>The display's canvas root (pixels: PixelSize, origin top-left).</summary>
    public RectTransform Root { get; private set; }
    public Vector2 PixelSize { get; private set; }
    /// <summary>The picture's plane: x right, y up, -z towards the pilot. Size in model units = PictureSize.</summary>
    public Transform Plane { get; private set; }
    public Vector2 PictureSize { get; private set; }
    public CanvasGroup Group { get; private set; }
    public bool Built => Root != null;

    public Vector3 RightAxis => Vector3.Cross(faceUp, -faceNormal).normalized;

    const string DisplayName = "Live Display (made by GlbScreenSurface)";

    static void Kill(Object o) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }

#if UNITY_EDITOR
    /// <summary>Scene view preview (Edit mode): covers the baked picture with dark glass, without changing the model's
    /// materials, and marks everything as temporary so it is never saved in the scene.</summary>
    public void FinishPreview()
    {
        if (screenOffMaterial != null)
        {
            var back = GameObject.CreatePrimitive(PrimitiveType.Quad);
            back.name = "Preview Back";
            Kill(back.GetComponent<Collider>());
            back.transform.SetParent(Plane, false);
            back.transform.localPosition = new Vector3(-positionNudge.x, -positionNudge.y, surfaceOffset * 0.5f);   // between the glass and the picture
            back.transform.localScale = new Vector3(faceSize.x, faceSize.y, 1f);
            back.GetComponent<MeshRenderer>().sharedMaterial = screenOffMaterial;
        }
        foreach (Transform t in Plane.GetComponentsInChildren<Transform>(true))
            t.gameObject.hideFlags = HideFlags.HideInHierarchy | HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild | HideFlags.NotEditable;
    }

    public void ClearPreview()
    {
        if (Application.isPlaying) return;
        for (int i = transform.childCount - 1; i >= 0; i--)
            if (transform.GetChild(i).name == DisplayName) DestroyImmediate(transform.GetChild(i).gameObject);
        Root = null; Plane = null; Group = null;
    }
#endif

    /// <summary>Builds the display on the glass (once). Returns false if the face is unknown.</summary>
    public bool Build()
    {
        if (Built) return true;
        if (!measured && !Measure()) { Debug.LogWarning($"[GlbScreenSurface] {name}: screen face not measured (run the setup tool in Edit mode).", this); return false; }

        var mr = GetComponent<MeshRenderer>();
        Material frameMat = null;
        if (mr != null)
        {
            Material[] mats = mr.sharedMaterials;
            for (int i = 0; i < mats.Length; i++) if (i != faceSubmesh && mats[i] != null) { frameMat = mats[i]; break; }   // the graphite body
            if (Application.isPlaying && replaceBakedPicture && screenOffMaterial != null && faceSubmesh >= 0 && faceSubmesh < mats.Length)
            {
                mats[faceSubmesh] = screenOffMaterial;
                mr.sharedMaterials = mats;
            }
        }

        Vector3 n = faceNormal.normalized, up = faceUp.normalized, right = RightAxis;
        PictureSize = faceSize * (1f - 2f * inset) * sizeScale;

        var planeGo = new GameObject(DisplayName);
        planeGo.layer = gameObject.layer;
        Plane = planeGo.transform;
        Plane.SetParent(transform, false);
        Plane.localPosition = faceCentre + n * surfaceOffset + right * positionNudge.x + up * positionNudge.y;
        Plane.localRotation = Quaternion.LookRotation(-n, up);   // a canvas is seen from its -Z side

        CockpitUI.WorldCanvas(Plane, PictureSize, out RectTransform root);
        Root = root;
        PixelSize = root.sizeDelta;
        Group = root.gameObject.AddComponent<CanvasGroup>();
        Group.interactable = false; Group.blocksRaycasts = false;
        var ray = root.GetComponent<GraphicRaycaster>();
        if (ray != null) Kill(ray);   // nothing to click on the screens (the physical buttons do that)

        if (coverGlass && glassMaterial != null)
        {
            var glass = GameObject.CreatePrimitive(PrimitiveType.Quad);
            glass.name = "Cover Glass";
            Kill(glass.GetComponent<Collider>());
            glass.layer = gameObject.layer;
            glass.transform.SetParent(Plane, false);
            glass.transform.localPosition = new Vector3(0f, 0f, -surfaceOffset * 0.6f);
            glass.transform.localRotation = Quaternion.identity;   // a Quad's visible side faces -Z: towards the pilot
            float bw = raisedBezel && frameMat != null ? bezelWidthHeight.x : faceSize.y * inset * 0.5f;
            glass.transform.localScale = new Vector3(faceSize.x - 2f * bw, faceSize.y - 2f * bw, 1f);
            var r = glass.GetComponent<MeshRenderer>();
            r.sharedMaterial = glassMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
        if (raisedBezel && frameMat != null) MakeBezel(frameMat);
        return true;
    }

    // four thin bars around the glass's edge, standing up from the glass towards the pilot
    void MakeBezel(Material m)
    {
        float bw = bezelWidthHeight.x, bh = bezelWidthHeight.y;
        float hw = faceSize.x * 0.5f, hh = faceSize.y * 0.5f;
        float z = surfaceOffset - bh * 0.5f;   // the Plane is surfaceOffset in front of the glass; -z = towards the pilot
        var frame = new GameObject("Bezel");
        frame.layer = gameObject.layer;
        frame.transform.SetParent(Plane, false);
        Bar(frame.transform, m, new Vector3(0f, hh - bw * 0.5f, z), new Vector3(faceSize.x, bw, bh));
        Bar(frame.transform, m, new Vector3(0f, -hh + bw * 0.5f, z), new Vector3(faceSize.x, bw, bh));
        Bar(frame.transform, m, new Vector3(-hw + bw * 0.5f, 0f, z), new Vector3(bw, faceSize.y - 2f * bw, bh));
        Bar(frame.transform, m, new Vector3(hw - bw * 0.5f, 0f, z), new Vector3(bw, faceSize.y - 2f * bw, bh));
    }

    void Bar(Transform parent, Material m, Vector3 pos, Vector3 size)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Kill(go.GetComponent<Collider>());
        go.layer = gameObject.layer;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = size;
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    /// <summary>A separate small canvas just in front of the picture, for parts drawn over something (the sonar overlay).
    /// Its own canvas, so it is rebuilt alone (cheap) - x, y, w, h in the display's pixels.</summary>
    public RectTransform MakeOverlay(string overlayName, float x, float y, float w, float h, float lift = 0.0012f)
    {
        var go = new GameObject(overlayName);
        go.layer = gameObject.layer;
        Transform t = go.transform;
        t.SetParent(Plane, false);
        float ppu = CockpitUI.PixelsPerUnit;
        t.localPosition = new Vector3((x + w * 0.5f - PixelSize.x * 0.5f) / ppu, (PixelSize.y * 0.5f - y - h * 0.5f) / ppu, -lift);
        t.localRotation = Quaternion.identity;
        CockpitUI.WorldCanvas(t, new Vector2(w, h) / ppu, out RectTransform rt);
        var ray = rt.GetComponent<GraphicRaycaster>();
        if (ray != null) Kill(ray);
        return rt;
    }

    /// <summary>Local position (on the Plane) of a display pixel - to put 3D things (the sonar screen) on the picture.</summary>
    public Vector3 PixelToPlane(float x, float y, float lift)
    {
        float ppu = CockpitUI.PixelsPerUnit;
        return new Vector3((x - PixelSize.x * 0.5f) / ppu, (PixelSize.y * 0.5f - y) / ppu, -lift);
    }

    // ---------------------------------------------------------------- measuring the glass

    /// <summary>Finds the glass face in the mesh. Works in the Editor; in a build only if the mesh is readable
    /// (the setup tool measures in the Editor and saves the result, so builds don't need to).</summary>
    [ContextMenu("Measure Screen Face")]
    public bool Measure()
    {
        var mf = GetComponent<MeshFilter>();
        var mr = GetComponent<MeshRenderer>();
        if (mf == null || mf.sharedMesh == null || mr == null) return false;
        Mesh mesh = mf.sharedMesh;
        if (Application.isPlaying && !Application.isEditor && !mesh.isReadable) return false;

        Material[] mats = mr.sharedMaterials;
        int sub = -1;
        for (int i = 0; i < mats.Length && i < mesh.subMeshCount; i++)
            if (mats[i] != null && mats[i].name.StartsWith(screenMaterialPrefix)) { sub = i; break; }
        if (sub < 0 && faceSubmesh >= 0 && faceSubmesh < mesh.subMeshCount) sub = faceSubmesh;   // already swapped
        if (sub < 0) return false;

        var verts = new List<Vector3>();
        mesh.GetVertices(verts);
        int[] tris = mesh.GetTriangles(sub);
        if (tris.Length < 3) return false;

        // the glass faces the pilot: area-weighted normal, turned towards the eye
        Vector3 nsum = Vector3.zero, csum = Vector3.zero;
        var used = new HashSet<int>();
        for (int i = 0; i < tris.Length; i += 3)
        {
            Vector3 a = verts[tris[i]], b = verts[tris[i + 1]], c = verts[tris[i + 2]];
            nsum += Vector3.Cross(b - a, c - a);
            used.Add(tris[i]); used.Add(tris[i + 1]); used.Add(tris[i + 2]);
        }
        foreach (int i in used) csum += verts[i];
        Vector3 centroid = csum / used.Count;
        Vector3 n = nsum.normalized;
        Transform eye = FindEye();
        Vector3 toEye = eye != null ? transform.InverseTransformPoint(eye.position) - centroid : transform.InverseTransformDirection(Vector3.up);
        if (Vector3.Dot(n, toEye) < 0f) n = -n;

        // the flat front of the glass (the bevel around it is lower)
        float hMin = float.MaxValue, hMax = float.MinValue;
        foreach (int i in used) { float h = Vector3.Dot(verts[i] - centroid, n); hMin = Mathf.Min(hMin, h); hMax = Mathf.Max(hMax, h); }
        float thr = hMax - Mathf.Max((hMax - hMin) * 0.1f, 1e-4f);
        var front = new List<Vector3>();
        foreach (int i in used) if (Vector3.Dot(verts[i] - centroid, n) >= thr) front.Add(verts[i]);
        if (front.Count < 3) return false;

        // "up" = the submarine's up laid onto the glass, then squared to the glass's own edges
        Vector3 subUp = transform.InverseTransformDirection(eye != null ? eye.parent.up : Vector3.up);
        Vector3 u0 = Vector3.ProjectOnPlane(subUp, n);
        if (u0.sqrMagnitude < 1e-6f) u0 = Vector3.ProjectOnPlane(Vector3.forward, n);
        u0.Normalize();
        Vector3 r0 = Vector3.Cross(u0, -n).normalized;
        Vector3 c2 = Vector3.zero;
        foreach (Vector3 v in front) c2 += v;
        c2 /= front.Count;
        float xx = 0, yy = 0, xy = 0;
        foreach (Vector3 v in front) { float x = Vector3.Dot(v - c2, r0), y = Vector3.Dot(v - c2, u0); xx += x * x; yy += y * y; xy += x * y; }
        float th = 0.5f * Mathf.Atan2(2f * xy, xx - yy);
        Vector3 A = Mathf.Cos(th) * r0 + Mathf.Sin(th) * u0, B = -Mathf.Sin(th) * r0 + Mathf.Cos(th) * u0;
        Vector3 up = Mathf.Abs(Vector3.Dot(A, u0)) > Mathf.Abs(Vector3.Dot(B, u0)) ? A : B;
        if (Vector3.Dot(up, u0) < 0f) up = -up;
        Vector3 right = Vector3.Cross(up, -n).normalized;

        float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
        foreach (Vector3 v in front)
        {
            float x = Vector3.Dot(v - c2, right), y = Vector3.Dot(v - c2, up);
            minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x); minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
        }
        faceCentre = c2 + right * (minX + maxX) * 0.5f + up * (minY + maxY) * 0.5f;
        faceNormal = n;
        faceUp = up;
        faceSize = new Vector2(maxX - minX, maxY - minY);
        faceSubmesh = sub;
        measured = true;
        return true;
    }

    Transform FindEye()
    {
        foreach (Transform t in transform.root.GetComponentsInChildren<Transform>(true))
            if (t.name == "Pilot_Eye_Position") return t;
        return null;
    }

    void OnDrawGizmosSelected()
    {
        if (!measured) return;
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(0.4f, 0.86f, 1f, 0.9f);
        Vector3 r = RightAxis * faceSize.x * 0.5f, u = faceUp.normalized * faceSize.y * 0.5f, c = faceCentre + faceNormal.normalized * surfaceOffset;
        Gizmos.DrawLine(c - r - u, c + r - u); Gizmos.DrawLine(c + r - u, c + r + u);
        Gizmos.DrawLine(c + r + u, c - r + u); Gizmos.DrawLine(c - r + u, c - r - u);
        Gizmos.DrawLine(c, c + faceNormal.normalized * 0.05f);
    }
}
