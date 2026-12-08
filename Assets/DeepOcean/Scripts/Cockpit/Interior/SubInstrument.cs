using UnityEngine;

/// <summary>
/// Base of the small live instruments added to the submarine cockpit by
/// Tools > Deep Ocean > Submarine Cockpit > Build Interior (annunciator lamps, the overhead environment display).
/// Each one draws its own picture when it is enabled (also in Edit mode; nothing it draws is saved in the scene) and
/// refreshes it a few times a second from the cockpit's real systems (CockpitTelemetry, CockpitData, CockpitAlerts).
/// </summary>
[ExecuteAlways]
public abstract class SubInstrument : MonoBehaviour
{
    [Tooltip("Seconds between updates.")]
    [Range(0.05f, 1f)] public float refreshInterval = 0.2f;

    float next;

    protected CockpitTelemetry T => CockpitTelemetry.Instance;

    protected virtual void OnEnable()
    {
        if (!gameObject.scene.IsValid()) return;
        Clear();
        Build();
        Refresh();
    }

    protected virtual void OnDisable() => Clear();

    void Update()
    {
        if (!Application.isPlaying) return;
        Tick();
        if (Time.time < next) return;
        next = Time.time + refreshInterval;
        Refresh();
    }

    /// <summary>Make the picture (called on enable).</summary>
    protected abstract void Build();
    /// <summary>Update the values (every Refresh Interval in Play mode, once in Edit mode).</summary>
    public abstract void Refresh();
    /// <summary>Per-frame animation (optional).</summary>
    protected virtual void Tick() { }

    /// <summary>Things this instrument draws are children whose names start with "~": removed on disable.</summary>
    protected void Clear()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform c = transform.GetChild(i);
            if (!c.name.StartsWith("~")) continue;
            if (Application.isPlaying) Destroy(c.gameObject); else DestroyImmediate(c.gameObject);
        }
    }

    // ---- shared look (matches the dashboard screens)
    public static readonly Color Cyan = new Color(0.36f, 0.86f, 1f, 1f);
    public static readonly Color Teal = new Color(0.25f, 0.95f, 0.82f, 1f);
    public static readonly Color Green = new Color(0.35f, 0.95f, 0.55f, 1f);
    public static readonly Color Amber = new Color(1f, 0.74f, 0.2f, 1f);
    public static readonly Color Red = new Color(1f, 0.27f, 0.24f, 1f);
    public static readonly Color Text = new Color(0.88f, 0.95f, 1f, 1f);
    public static readonly Color Dim = new Color(0.5f, 0.62f, 0.72f, 1f);
    public static readonly Color Sim = new Color(0.72f, 0.66f, 0.95f, 1f);

    protected static string F0(float v) => v.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
    protected static string F1(float v) => v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
}
