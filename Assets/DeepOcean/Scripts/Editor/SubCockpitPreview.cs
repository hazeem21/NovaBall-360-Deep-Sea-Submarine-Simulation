using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Tools > Deep Ocean > Submarine Cockpit > Capture Preview Shots
/// Saves pictures of the submarine cockpit, taken from the pilot's eyes (the model's Pilot_Eye_Position), into the
/// project's "SubPreview" folder (next to Assets, not inside it). It only takes pictures: nothing in the scene changes.
/// </summary>
[InitializeOnLoad]
public static class SubCockpitPreview
{
    // A file with this name in the project's Temp folder asks for one capture the next time scripts reload.
    const string TriggerFile = "Temp/SubCockpit.capture";

    const string PlayFlag = "SubCockpit.playCapture";

    static SubCockpitPreview()
    {
        // second half of a "play" capture: we are now in Play mode - wait for the screens to start, shoot, stop
        if (SessionState.GetBool(PlayFlag, false) && EditorApplication.isPlayingOrWillChangePlaymode)
        {
            double at = EditorApplication.timeSinceStartup + 14.0;
            EditorApplication.CallbackFunction tick = null;
            tick = () =>
            {
                if (!EditorApplication.isPlaying || EditorApplication.timeSinceStartup < at) return;
                EditorApplication.update -= tick;
                SessionState.SetBool(PlayFlag, false);
                try { Capture(false, "play_"); } catch (System.Exception e) { Debug.LogException(e); }
                EditorApplication.ExitPlaymode();
            };
            EditorApplication.update += tick;
            return;
        }
        EditorApplication.delayCall += () =>
        {
            string trigger = Path.GetFullPath(Path.Combine(Application.dataPath, "..", TriggerFile));
            if (!File.Exists(trigger) || EditorApplication.isPlayingOrWillChangePlaymode) return;
            string mode = File.ReadAllText(trigger).Trim();
            File.Delete(trigger);
            try
            {
                if (mode.Contains("build")) SubCockpitBuilder.BuildQuiet();
                if (mode.Contains("play"))
                {
                    SessionState.SetBool(PlayFlag, true);
                    EditorApplication.EnterPlaymode();
                    return;
                }
                Capture(false);
            }
            catch (System.Exception e) { Debug.LogException(e); }
        };
    }

    [MenuItem("Tools/Deep Ocean/Submarine Cockpit/Capture Preview Shots", false, 40)]
    static void CaptureMenu() => Capture(true);

    public static string Capture(bool reveal) => Capture(reveal, "");

    public static string Capture(bool reveal, string prefix)
    {
        string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "SubPreview"));
        Directory.CreateDirectory(dir);
        var log = new StringBuilder();

        Transform interior = FindDeep("Cockpit_Interior");
        Transform eyeT = FindDeep("Pilot_Eye_Position");
        if (interior == null || eyeT == null)
        {
            File.WriteAllText(Path.Combine(dir, prefix + "log.txt"), "Cockpit_Interior or Pilot_Eye_Position not found in the open scene.");
            Debug.LogWarning("[Sub Cockpit] Cockpit_Interior / Pilot_Eye_Position not found.");
            return dir;
        }
        Transform frame = interior;   // X right, Y up, Z forward (towards the dashboard), metres of the model
        float s = frame.lossyScale.x;
        Vector3 eye = eyeT.position;

        log.AppendLine("scene: " + interior.gameObject.scene.path);
        log.AppendLine("interior path: " + PathOf(interior));
        log.AppendLine($"interior lossyScale {frame.lossyScale}  rotation {frame.rotation.eulerAngles}");
        log.AppendLine($"eye local (interior) {frame.InverseTransformPoint(eye):F3}");
        log.AppendLine($"interior right {frame.right:F3} up {frame.up:F3} fwd {frame.forward:F3}");
        if (Camera.main) log.AppendLine($"Camera.main {PathOf(Camera.main.transform)} local {frame.InverseTransformPoint(Camera.main.transform.position):F3}");
        foreach (string n in new[] { "Systems_Screen", "Navigation_Screen", "Depth_Pressure_Screen", "Sonar_Screen", "Creature_Detection_Screen", "Engine_Screen", "Emergency_Button", "Pilot_Seat", "Dashboard" })
        {
            Transform t = FindDeep(n);
            var r = t ? t.GetComponent<Renderer>() : null;
            if (r) log.AppendLine($"{n}: centre {frame.InverseTransformPoint(r.bounds.center):F3}  size {(r.bounds.size / s):F3}");
            var gs = t ? t.GetComponent<GlbScreenSurface>() : null;
            if (r) log.AppendLine("    mats: " + string.Join(", ", System.Array.ConvertAll(r.sharedMaterials, m => m ? m.name : "null")) +
                                  (gs ? $"  measured={gs.measured} sub={gs.faceSubmesh} size={gs.faceSize:F3}" : "  (no GlbScreenSurface)") +
                                  "  comps: " + string.Join(",", System.Array.ConvertAll(t.GetComponents<Component>(), c => c ? c.GetType().Name : "null")));
        }
        var root = interior.root;
        log.AppendLine("root: " + root.name);
        var upg = FindDeep(SubCockpitBuilder.UpgradeName);
        log.AppendLine("upgrade present: " + (upg != null));

        foreach (var a in Object.FindObjectsByType<SubInstrument>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) a.Refresh();
        Canvas.ForceUpdateCanvases();

        float near = 0.02f * s;
        Shot(dir, prefix + "1_seat_forward", eye, frame, new Vector3(18f, 0f, 0f), 80f, near);
        Shot(dir, prefix + "2_dashboard", eye, frame, new Vector3(38f, 0f, 0f), 75f, near);
        Shot(dir, prefix + "3_dash_left", eye, frame, new Vector3(38f, -32f, 0f), 70f, near);
        Shot(dir, prefix + "4_dash_right", eye, frame, new Vector3(38f, 32f, 0f), 70f, near);
        Shot(dir, prefix + "5_console_left", eye, frame, new Vector3(50f, -60f, 0f), 75f, near);
        Shot(dir, prefix + "6_console_right", eye, frame, new Vector3(50f, 60f, 0f), 75f, near);
        Shot(dir, prefix + "7_overhead", eye, frame, new Vector3(-55f, 0f, 0f), 85f, near);
        Shot(dir, prefix + "8_wide_vr", eye, frame, new Vector3(25f, 0f, 0f), 105f, near);
        Shot(dir, prefix + "9_side_left", eye, frame, new Vector3(5f, -95f, 0f), 85f, near);
        Shot(dir, prefix + "10_rear_from_dash", frame.TransformPoint(new Vector3(0f, 0.25f, 0.55f)), frame, null, 85f, near, frame.TransformPoint(new Vector3(0f, -0.05f, -0.6f)));
        Shot(dir, prefix + "11_closeup_centre", frame.TransformPoint(new Vector3(0f, 0.12f, -0.05f)), frame, null, 55f, near, frame.TransformPoint(new Vector3(0f, -0.25f, 0.5f)));
        Shot(dir, prefix + "12_outside_front", frame.TransformPoint(new Vector3(1.4f, 0.6f, 3.4f)), frame, null, 50f, 0.05f * s, frame.TransformPoint(new Vector3(0f, 0f, 0.3f)));

        File.WriteAllText(Path.Combine(dir, prefix + "log.txt"), log.ToString());
        Debug.Log("[Sub Cockpit] Preview shots saved to " + dir);
        if (reveal) EditorUtility.RevealInFinder(dir);
        return dir;
    }

    static void Shot(string dir, string name, Vector3 pos, Transform frame, Vector3? localEuler, float fov, float near, Vector3? lookAt = null)
    {
        var go = new GameObject("~SubPreviewCam") { hideFlags = HideFlags.HideAndDontSave };
        var cam = go.AddComponent<Camera>();
        cam.enabled = false;
        cam.fieldOfView = fov;
        cam.nearClipPlane = near;
        cam.farClipPlane = 3000f;
        Camera main = Camera.main;
        if (main)
        {
            cam.clearFlags = main.clearFlags;
            cam.backgroundColor = main.backgroundColor;
            cam.cullingMask = main.cullingMask;
        }
        go.transform.position = pos;
        go.transform.rotation = lookAt.HasValue ? Quaternion.LookRotation(lookAt.Value - pos, frame.up)
                                                : frame.rotation * Quaternion.Euler(localEuler ?? Vector3.zero);
        Canvas.ForceUpdateCanvases();

        const int w = 1280, h = 720;
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
        var req = new RenderPipeline.StandardRequest { destination = rt };
        if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
        else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }

        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;
        File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        rt.Release();
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(go);
    }

    public static Transform FindDeep(string name)
    {
        var scene = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene();
        foreach (GameObject r in scene.GetRootGameObjects())
            foreach (Transform t in r.GetComponentsInChildren<Transform>(true))
                if (t.name == name && (name != "Cockpit_Interior" || t.Find("Dashboard"))) return t;
        return null;
    }

    static string PathOf(Transform t) => t.parent ? PathOf(t.parent) + "/" + t.name : t.name;
}
