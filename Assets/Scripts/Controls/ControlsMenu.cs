using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

// ControlsMenu
// ------------
// In-game settings screen for the controls, works in the built .exe (not only in the Editor).
// Press F10 to open/close. Two tabs:
//   Bindings      - every sub function with its bindings: Change (then press/move anything on any
//                   controller), Invert (axes), Clear, Default. Changes are saved to controls.json at once.
//   Input monitor - every connected device with live values, to see what each button/axis sends.
// The sub ignores the controls while the menu is open, so rebinding can't fly it by accident.
//
// Drawn with Unity's immediate-mode GUI (OnGUI): no Canvas or prefab needed. In VR it shows on the
// desktop window (the operator's screen), not inside the headset.
public class ControlsMenu : MonoBehaviour
{
    const Key ToggleKey = Key.F10;

    bool open;
    int tab;                                        // 0 = Bindings, 1 = Input monitor
    Vector2 scroll;
    InputActionRebindingExtensions.RebindingOperation rebind;   // the "press something now" operation
    string rebindLabel;                             // what is being rebound, shown while waiting
    float hintUntil;                                // show the "F10: Controls" hint for a few seconds at start

    // Creates the menu object by itself when the game starts, so no scene needs editing.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (FindAnyObjectByType<ControlsMenu>() != null) return;
        var go = new GameObject("ControlsMenu");
        DontDestroyOnLoad(go);                      // survives scene changes
        go.AddComponent<ControlsMenu>();
    }

    void Start() => hintUntil = Time.unscaledTime + 8f;

    void Update()
    {
        ControllerTagger.FixIfNeeded();             // repairs the joystick hat layout if OpenXR replaced it again
        Keyboard kb = Keyboard.current;
        if (kb == null || rebind != null) return;   // while rebinding, every key belongs to the rebind
        if (kb[ToggleKey].wasPressedThisFrame) SetOpen(!open);
        else if (open && kb.escapeKey.wasPressedThisFrame) SetOpen(false);
    }

    void SetOpen(bool value)
    {
        open = value;
        if (open) SubControls.Map.Disable();        // sub stops reacting while the menu is open
        else SubControls.Map.Enable();
        Cursor.visible = open || Cursor.visible;
        if (open) Cursor.lockState = CursorLockMode.None;
    }

    void OnDisable()
    {
        rebind?.Dispose();
        rebind = null;
    }

    // ================================================================== drawing
    void OnGUI()
    {
        // Scale everything so it reads the same on a 1080p or 4K screen.
        float scale = Mathf.Max(1f, Screen.height / 1080f);
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        float w = Screen.width / scale, h = Screen.height / scale;

        if (!open)
        {
            if (Time.unscaledTime < hintUntil) GUI.Label(new Rect(10, h - 30, 300, 24), "F10: Controls");
            return;
        }

        GUILayout.BeginArea(new Rect(20, 20, w - 40, h - 40), GUI.skin.box);
        GUILayout.BeginHorizontal();
        GUILayout.Label("<b><size=20>Controls</size></b>", Rich());
        GUILayout.FlexibleSpace();
        if (GUILayout.Toggle(tab == 0, "Bindings", GUI.skin.button, GUILayout.Width(140))) tab = 0;
        if (GUILayout.Toggle(tab == 1, "Input monitor", GUI.skin.button, GUILayout.Width(140))) tab = 1;
        GUILayout.Space(20);
        if (GUILayout.Button("Close (F10)", GUILayout.Width(120))) SetOpen(false);
        GUILayout.EndHorizontal();

        if (rebind != null)
        {
            GUILayout.Label($"<b><size=16>{rebindLabel}: press a button or move an axis now... (Esc = cancel)</size></b>", Rich());
        }

        scroll = GUILayout.BeginScrollView(scroll);
        if (tab == 0) DrawBindings(); else DrawMonitor();
        GUILayout.EndScrollView();

        if (tab == 0) DrawFooter();
        GUILayout.EndArea();
    }

    void DrawFooter()
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label("Saved to: " + SubControls.SavePath);
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Open folder", GUILayout.Width(120)))
            Application.OpenURL("file:///" + Application.persistentDataPath.Replace('\\', '/'));
        if (GUILayout.Button("Reset ALL to defaults", GUILayout.Width(180)) && rebind == null)
            SubControls.ResetAll();
        GUILayout.EndHorizontal();
    }

    // ---------------------------------------------------------------- Bindings tab
    void DrawBindings()
    {
        GUI.enabled = rebind == null;               // grey everything out while waiting for a press
        foreach (InputAction action in SubControls.Map.actions)
        {
            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            GUILayout.Label($"<b>{action.name}</b>", Rich(), GUILayout.Width(260));
            GUILayout.Label("now: " + LiveValue(action), GUILayout.Width(120));
            GUILayout.EndHorizontal();

            HashSet<int> live = LiveBindings(action);
            for (int i = 0; i < action.bindings.Count; i++)
            {
                InputBinding b = action.bindings[i];
                if (b.isComposite) continue;        // the "1D axis" header; its two keys are listed below it
                DrawBindingRow(action, i, b, live.Contains(i));
            }
        }
        GUI.enabled = true;
    }

    void DrawBindingRow(InputAction action, int index, InputBinding b, bool isLive)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Space(30);
        string part = b.isPartOfComposite ? (b.name == "Positive" ? "+ " : "- ") : "";
        string text = string.IsNullOrEmpty(b.effectivePath) ? "(empty - press Change to add)" : Describe(b.effectivePath);
        string dot = isLive ? "<color=#4CFF6A>●</color> " : "<color=#777777>○</color> ";
        GUILayout.Label(dot + part + text, Rich(), GUILayout.Width(430));

        if (GUILayout.Button("Change", GUILayout.Width(80))) StartRebind(action, index);

        bool canInvert = action.type == InputActionType.Value && !b.isPartOfComposite && !string.IsNullOrEmpty(b.effectivePath);
        if (canInvert)
        {
            bool inverted = HasInvert(b.effectiveProcessors);
            if (GUILayout.Toggle(inverted, "Invert", GUILayout.Width(70)) != inverted)
                SetInvert(action, index, !inverted);
        }
        else GUILayout.Space(74);

        if (GUILayout.Button("Clear", GUILayout.Width(60)))
        {
            action.ApplyBindingOverride(index, "");   // empty path = this slot does nothing
            SubControls.Save();
        }
        if (GUILayout.Button("Default", GUILayout.Width(70)))
        {
            action.RemoveBindingOverride(index);
            SubControls.Save();
        }
        GUILayout.EndHorizontal();
    }

    // Turns "<Joystick>{WarthogThrottle}/button24" into "Warthog throttle: button24" etc.
    static string Describe(string path)
    {
        string[,] names =
        {
            { "<Joystick>{" + ControllerTagger.Stick + "}/", "Warthog stick: " },
            { "<Joystick>{" + ControllerTagger.Throttle + "}/", "Warthog throttle: " },
            { "<Joystick>{" + ControllerTagger.Rudder + "}/", "Pedals: " },
            { "<Keyboard>/", "Key: " },
        };
        for (int i = 0; i < names.GetLength(0); i++)
            if (path.StartsWith(names[i, 0])) return names[i, 1] + path.Substring(names[i, 0].Length);
        return path;
    }

    // Which binding rows have a real, connected control right now (green dot).
    static HashSet<int> LiveBindings(InputAction action)
    {
        var set = new HashSet<int>();
        foreach (InputControl c in action.controls)
        {
            int i = action.GetBindingIndexForControl(c);
            if (i >= 0) set.Add(i);
        }
        return set;
    }

    // The action's current value as text (works even while the map is disabled, by reading the controls).
    static string LiveValue(InputAction action)
    {
        float best = 0f;
        foreach (InputControl c in action.controls)
            if (c is AxisControl ax) { float v = ax.ReadValue(); if (Mathf.Abs(v) > Mathf.Abs(best)) best = v; }
        return best.ToString("+0.00;-0.00;0.00");
    }

    // ---------------------------------------------------------------- invert
    static bool HasInvert(string processors) => !string.IsNullOrEmpty(processors) && processors.ToLowerInvariant().Contains("invert");

    static void SetInvert(InputAction action, int index, bool invert)
    {
        InputBinding b = action.bindings[index];
        var kept = new List<string>();
        if (!string.IsNullOrEmpty(b.effectiveProcessors))
            foreach (string p in b.effectiveProcessors.Split(','))   // our processors have no commas inside ()
                if (p.Trim().Length > 0 && !p.Trim().ToLowerInvariant().StartsWith("invert")) kept.Add(p.Trim());
        if (invert) kept.Insert(0, "invert");
        action.ApplyBindingOverride(index, new InputBinding
        {
            overridePath = b.overridePath,                 // keep any changed path
            overrideInteractions = b.overrideInteractions,
            overrideProcessors = string.Join(",", kept),   // "" = no processors at all
        });
        SubControls.Save();
    }

    // ---------------------------------------------------------------- rebinding
    void StartRebind(InputAction action, int index)
    {
        InputBinding b = action.bindings[index];
        rebindLabel = action.name + (b.isPartOfComposite ? (b.name == "Positive" ? " (+)" : " (-)") : "");

        rebind = action.PerformInteractiveRebinding(index)
            .WithExpectedControlType(action.type == InputActionType.Value && !b.isPartOfComposite ? "Axis" : "Button")
            .WithControlsExcluding("<Mouse>")              // mouse moves constantly
            .WithControlsExcluding("<Pointer>")
            .WithControlsExcluding("<XRHMD>")              // the headset moves constantly
            .WithCancelingThrough("<Keyboard>/escape")
            .OnMatchWaitForAnother(0.15f)                  // pick the most-moved control, not the first twitch
            .OnApplyBinding((op, path) => ApplyPicked(action, index, op.selectedControl, path))
            .OnComplete(op => FinishRebind())
            .OnCancel(op => FinishRebind())
            .Start();
    }

    // Saves the picked control. Warthog / pedal controls are stored with their label
    // ("<Joystick>{WarthogStick}/button5") so the file also works on the lab PC.
    static void ApplyPicked(InputAction action, int index, InputControl control, string fallbackPath)
    {
        string path = fallbackPath;
        string tag = control != null ? ControllerTagger.TagFor(control.device) : null;
        if (tag != null && InputSystem.IsFirstLayoutBasedOnSecond(control.device.layout, "Joystick"))
        {
            string inside = control.path.Substring(control.device.path.Length + 1);   // "/Device/stick/x" -> "stick/x"
            path = "<Joystick>{" + tag + "}/" + inside;
        }
        action.ApplyBindingOverride(index, path);
    }

    void FinishRebind()
    {
        rebind?.Dispose();
        rebind = null;
        SubControls.Save();
    }

    // ---------------------------------------------------------------- Input monitor tab
    void DrawMonitor()
    {
        GUILayout.Label("Move or press anything: active controls light up. Warthog and pedals show their label in [brackets].");
        foreach (InputDevice d in InputSystem.devices)
        {
            if (d is Mouse || d is Pointer) continue;
            string tag = ControllerTagger.TagFor(d);
            GUILayout.Space(8);
            GUILayout.Label($"<b>{d.displayName}</b>   product '{d.description.product}'   layout {d.layout}" +
                            (tag != null ? $"   <color=#4CFF6A>[{tag}]</color>" : ""), Rich());

            var line = new StringBuilder();
            int shown = 0;
            foreach (InputControl c in d.allControls)
            {
                if (c.synthetic || c.noisy) continue;                  // skip made-up and jittery controls
                if (d is Keyboard && !(c is KeyControl)) continue;
                if (c is ButtonControl btn)
                {
                    if (d is Keyboard && !btn.isPressed) continue;      // keyboard: only list pressed keys
                    line.Append(btn.isPressed ? $"<color=#4CFF6A>[{c.name}]</color> " : $"{c.name} ");
                }
                else if (c is AxisControl ax)
                {
                    float v = ax.ReadValue();
                    string txt = $"{c.name}={v:+0.00;-0.00;0.00}";
                    line.Append(Mathf.Abs(v) > 0.05f ? $"<color=#4CFF6A>{txt}</color>  " : txt + "  ");
                }
                else continue;
                if (++shown % 10 == 0) line.Append('\n');
            }
            GUILayout.Label(line.ToString(), Rich());
        }
    }

    static GUIStyle rich;
    static GUIStyle Rich()
    {
        if (rich == null) rich = new GUIStyle(GUI.skin.label) { richText = true, wordWrap = true };
        return rich;
    }
}
