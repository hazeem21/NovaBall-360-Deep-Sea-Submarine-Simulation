using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Painted labels (placards) on a panel, all drawn on one small canvas so they cost almost nothing.
/// Edit the list in the Inspector: each label has its text, its position on the panel in metres
/// (x = right, y = up, measured from this GameObject), its letter height in millimetres and its colour.
/// The labels face the side this object's blue (Z) arrow points AWAY from. Nothing drawn here is saved in the scene.
/// </summary>
[ExecuteAlways]
public class HeliLabels : MonoBehaviour
{
    [System.Serializable]
    public class Entry
    {
        public string text = "LABEL";
        [Tooltip("Centre of the label on the panel, metres (x right, y up).")]
        public Vector2 position;
        [Tooltip("Letter height in millimetres.")]
        public float heightMm = 7f;
        public Color colour = new Color(0.86f, 0.88f, 0.9f, 1f);
        public bool bold = true;
    }

    [Tooltip("Area the labels can sit in (width, height) in metres. Labels outside it still show.")]
    public Vector2 area = new Vector2(0.3f, 0.2f);
    public List<Entry> labels = new List<Entry>();

    const string RootName = "~Labels";

    void OnEnable()
    {
        if (!gameObject.scene.IsValid()) return;
        Rebuild();
    }

    void OnDisable()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            var c = transform.GetChild(i);
            if (c.name != RootName) continue;
            if (Application.isPlaying) Destroy(c.gameObject); else DestroyImmediate(c.gameObject);
        }
    }

    void OnValidate()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.delayCall += () => { if (this && isActiveAndEnabled) Rebuild(); };
#endif
    }

    public void Add(string text, float x, float y, float heightMm = 7f, Color? colour = null, bool bold = true) =>
        labels.Add(new Entry { text = text, position = new Vector2(x, y), heightMm = heightMm, colour = colour ?? HeliUI.Placard, bold = bold });

    public void Rebuild()
    {
        OnDisable();
        var root = HeliUI.Canvas(transform, RootName, area, 6);
        float ppm = HeliUI.PixelsPerMetre;
        foreach (var e in labels)
        {
            if (e == null || string.IsNullOrEmpty(e.text)) continue;
            int size = Mathf.Max(4, Mathf.RoundToInt(e.heightMm / 1000f * ppm * 1.35f));
            var t = HeliUI.Label(root, "L", 0, 0, 10, 10, e.text, size, e.colour, TextAnchor.MiddleCenter, false,
                                 e.bold ? FontStyle.Bold : FontStyle.Normal);
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = e.position * ppm;
        }
    }
}
