using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Tools > Deep Ocean > Build Research Cockpit Dashboard
/// Creates "Research Cockpit Dashboard" inside the submarine model (next to Pilot_Eye_Position) with ten panels
/// arranged around the pilot's view, each its own GameObject and script:
///
///   upper   : Mission Status (mission, clock, objective, MASTER ALARM)
///   centre  : Navigation &amp; Compass, Depth &amp; Pressure
///   lower   : Lighting &amp; Systems controls
///   left    : Sonar Radar, Marine Scanner (your existing SonarDisplay screen, framed and enhanced)
///   right   : Life Support, Battery &amp; Power, Hull Integrity, Temperature
///
/// Each panel is placed by angle from the pilot's eye (yaw = left/right, pitch = up/down) and distance, facing the
/// eye. Move any panel afterwards like a normal object; its outline shows in the Scene view. Undo works.
/// Nothing of the submarine, its locomotion or the NOVA ball controls is changed.
/// </summary>
public static class CockpitDashboardBuilder
{
    const string RootName = "Research Cockpit Dashboard";

    struct Spec
    {
        public string name; public System.Type type; public string title; public Vector2 size; public float yaw, pitch, dist, refresh;
        public Spec(string n, System.Type t, string title, Vector2 s, float yaw, float pitch, float dist, float refresh)
        { name = n; type = t; this.title = title; size = s; this.yaw = yaw; this.pitch = pitch; this.dist = dist; this.refresh = refresh; }
    }

    // yaw: + right, pitch: + up, degrees from straight ahead; dist and size in the submarine model's units
    static readonly Spec[] Layout =
    {
        new Spec("Mission Status Panel",     typeof(MissionStatusPanel),   "Mission Status",       new Vector2(0.46f, 0.075f),   0f, -13f,  0.85f, 0.25f),
        new Spec("Navigation Panel",         typeof(NavigationPanel),      "Navigation & Compass", new Vector2(0.34f, 0.15f),    0f, -24f,  0.78f, 0.05f),
        new Spec("Depth Pressure Panel",     typeof(DepthPressurePanel),   "Depth & Pressure",     new Vector2(0.34f, 0.17f),    0f, -38.5f, 0.74f, 0.1f),
        new Spec("Lighting Controls Panel",  typeof(LightingControlPanel), "Lighting & Systems",   new Vector2(0.34f, 0.09f),    0f, -53f,  0.68f, 0.1f),
        new Spec("Sonar Radar Panel",        typeof(SonarRadarPanel),      "Sonar Radar",          new Vector2(0.24f, 0.27f),  -32f, -19f,  0.80f, 0.2f),
        new Spec("Marine Scanner Panel",     typeof(ScannerPanel),         "Marine Scanner",       new Vector2(0.38f, 0.22f),  -35f, -38f,  0.78f, 0.25f),
        new Spec("Life Support Panel",       typeof(LifeSupportPanel),     "Oxygen · Life Support", new Vector2(0.16f, 0.13f),  26f, -22f,  0.78f, 0.25f),
        new Spec("Battery Power Panel",      typeof(PowerPanel),           "Battery · Power",      new Vector2(0.16f, 0.13f),   40f, -22f,  0.78f, 0.25f),
        new Spec("Hull Integrity Panel",     typeof(HullIntegrityPanel),   "Hull Integrity",       new Vector2(0.16f, 0.13f),   26f, -36f,  0.78f, 0.2f),
        new Spec("Temperature Panel",        typeof(TemperaturePanel),     "Temperature",          new Vector2(0.16f, 0.13f),   40f, -36f,  0.78f, 0.5f),
    };

    [MenuItem("Tools/Deep Ocean/Build Research Cockpit Dashboard")]
    static void Build()
    {
        if (Application.isPlaying) { EditorUtility.DisplayDialog("Cockpit Dashboard", "Stop Play mode first (changes made while playing are lost).", "OK"); return; }
        var sub = Object.FindFirstObjectByType<SubmarineController>();
        if (sub == null) { EditorUtility.DisplayDialog("Cockpit Dashboard", "No submarine (SubmarineController) in the open scene.", "OK"); return; }
        Transform eye = null;
        foreach (Transform t in sub.GetComponentsInChildren<Transform>(true)) if (t.name == "Pilot_Eye_Position") { eye = t; break; }
        if (eye == null) { EditorUtility.DisplayDialog("Cockpit Dashboard", "Couldn't find Pilot_Eye_Position inside the submarine.", "OK"); return; }
        Transform parent = eye.parent;

        Transform old = parent.Find(RootName);
        if (old != null)
        {
            if (!EditorUtility.DisplayDialog("Cockpit Dashboard", $"'{RootName}' already exists. Replace it with a fresh one (your changes to it are lost; Undo can bring it back)?", "Replace", "Cancel")) return;
            Undo.DestroyObjectImmediate(old.gameObject);
        }

        var root = new GameObject(RootName);
        Undo.RegisterCreatedObjectUndo(root, "Build Research Cockpit Dashboard");
        root.layer = parent.gameObject.layer;
        root.transform.SetParent(parent, false);
        var tel = root.AddComponent<CockpitTelemetry>();
        tel.submarine = sub;
        root.AddComponent<CockpitContacts>();

        Vector3 e = eye.localPosition;
        foreach (Spec s in Layout)
        {
            var go = new GameObject(s.name);
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(root.transform, false);
            float yaw = s.yaw * Mathf.Deg2Rad, pitch = s.pitch * Mathf.Deg2Rad;
            Vector3 dir = new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Cos(yaw) * Mathf.Cos(pitch));
            go.transform.localPosition = e + dir * s.dist;
            go.transform.localRotation = Quaternion.LookRotation(dir, Vector3.up);   // faces the pilot
            var panel = (CockpitPanel)go.AddComponent(s.type);
            panel.title = s.title;
            panel.size = s.size;
            panel.refreshInterval = s.refresh;
            if (panel is ScannerPanel scanner) scanner.sonarDisplay = sub.GetComponent<SonarDisplay>();
        }

        // Clicking the lighting buttons with the mouse needs an EventSystem (the scene normally has one already).
        if (Object.FindFirstObjectByType<EventSystem>() == null)
        {
            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
            Undo.RegisterCreatedObjectUndo(es, "Add EventSystem");
        }

        Selection.activeGameObject = root;
        EditorSceneManager.MarkSceneDirty(root.scene);
        Debug.Log($"[Cockpit] Built '{RootName}' with {Layout.Length} panels under {parent.name}. Save the scene (Ctrl+S), then press Play. " +
                  "Select a panel to move it; its outline shows in the Scene view.", root);
    }

    [MenuItem("Tools/Deep Ocean/Remove Research Cockpit Dashboard")]
    static void Remove()
    {
        var tel = Object.FindFirstObjectByType<CockpitTelemetry>(FindObjectsInactive.Include);
        if (tel == null) { EditorUtility.DisplayDialog("Cockpit Dashboard", "There is no Research Cockpit Dashboard in the open scene.", "OK"); return; }
        if (!EditorUtility.DisplayDialog("Cockpit Dashboard", "Remove the Research Cockpit Dashboard? (Undo can bring it back. The existing sonar screen is not affected.)", "Remove", "Cancel")) return;
        var scene = tel.gameObject.scene;
        Undo.DestroyObjectImmediate(tel.gameObject);
        EditorSceneManager.MarkSceneDirty(scene);
    }
}
