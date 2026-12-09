using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

// ControlsMenu
// ------------
// In-game settings screen for the controls, works in the built .exe (not only in the Editor).
// Press F10 to open/close. Two tabs:
//   Bindings      - a table with ONE ROW PER MOVEMENT (e.g. "Roll: list to port" and "Roll: list to
//                   starboard" are separate rows) and TWO binding slots per row. Each slot: Change (then
//                   press/move anything on any controller), Clear. Default resets the row. Lever rows also
//                   have Invert. Changes are saved to controls_v2.json at once.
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
    List<string> conflicts = new List<string>();    // overlapping bindings, shown at the top of the Bindings tab
    static bool unsaved;                            // true = changes made but "Apply changes" not pressed yet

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
        if (open) { SubControls.Map.Disable(); conflicts = ControlConflicts.Check(false); }   // sub stops reacting while the menu is open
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
        // The menu is laid out on a virtual 1280 x 720 screen and scaled to fit the real window,
        // so it looks the same in a small Game view (~1000 px wide) and on a 1920 x 1080 / 4K monitor.
        float scale = Mathf.Clamp(Mathf.Min(Screen.width / 1280f, Screen.height / 720f), 0.6f, 3f);
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        float w = Screen.width / scale, h = Screen.height / scale;
        LayoutColumns(w - 40);                      // fit the table columns into the menu's width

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
        // RESET TO CRANE: one click puts the sub back on the crane claw (no hold needed with the mouse).
        if (GUILayout.Button("Return to crane", GUILayout.Width(140)))
        {
            var flow = FindFirstObjectByType<GameFlowManager>();
            if (flow) flow.ResetToCrane();
            SetOpen(false);   // close the menu so you can watch the fade
        }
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

    // Bottom bar: where the file is, Apply / Discard, and reset.
    // Changes work straight away while playing, but are only written to the file (and so kept for
    // the next start) when "Apply changes" is pressed.
    void DrawFooter()
    {
        GUI.enabled = rebind == null;               // no saving halfway through a rebind

        // Line 1: saved/unsaved status on the left, the buttons on the right.
        GUILayout.BeginHorizontal();
        if (unsaved) GUILayout.Label("<color=#FFA040><b>● Unsaved changes</b> - press Apply changes to keep them</color>", Rich());
        else GUILayout.Label("<color=#4CFF6A>✓ All changes saved</color>", Rich());
        GUILayout.FlexibleSpace();

        if (GUILayout.Button("<b>Apply changes</b>", RichButton(), GUILayout.Width(130)))
        {
            SubControls.Save();                      // write every changed slot to controls_v2.json
            unsaved = false;
        }
        if (GUILayout.Button("Discard changes", GUILayout.Width(130)))
        {
            SubControls.ReloadSaved();               // back to what the file says
            unsaved = false;
            conflicts = ControlConflicts.Check(false);
        }
        if (GUILayout.Button("Open folder", GUILayout.Width(100)))
            Application.OpenURL("file:///" + Path.GetDirectoryName(SubControls.SavePath).Replace('\\', '/'));
        if (GUILayout.Button("Reset ALL to defaults", GUILayout.Width(160)))
        {
            SubControls.ResetAll();                  // only kept if Apply changes is pressed afterwards
            unsaved = true;
            conflicts = ControlConflicts.Check(false);
        }
        GUILayout.EndHorizontal();

        // Line 2: where the file is, on ONE line (no word wrap, so it can't grow into a tall column).
        GUILayout.Label("<size=11><color=#AAAAAA>File: " + SubControls.SavePath.Replace('\\', '/') + "</color></size>", Rich());
        GUI.enabled = true;
    }

    // ---------------------------------------------------------------- Bindings tab
    // A table: ONE ROW PER MOVEMENT, two binding slots side by side.
    //   Movement | now | Slot 1 [Change][Clear] | Slot 2 [Change][Clear] | [Default]
    // Lever rows also get an "Invert" tick per slot (their direction can't be guessed).
    // Column widths. Name/now/buttons are fixed; the two "what it's bound to" texts share the rest of
    // the width, so both binding columns (with their buttons) always fit without scrolling sideways.
    const float NameW = 290, NowW = 45, BtnW = 58, InvW = 56, DefaultW = 64;
    float SlotTextW = 170;                          // set by LayoutColumns every frame
    float SlotW => SlotTextW + BtnW * 2 + InvW + 24; // one whole binding column incl. its buttons and gaps

    void LayoutColumns(float width)
    {
        // width - name - now - Default - scrollbar - gaps, split over two slots, minus each slot's buttons
        float perSlot = (width - NameW - NowW - DefaultW - 20f - 30f) / 2f;
        SlotTextW = Mathf.Max(90f, perSlot - (BtnW * 2 + InvW + 24));
    }

    void DrawBindings()
    {
        GUI.enabled = rebind == null;               // grey everything out while waiting for a press

        // Overlapping bindings (e.g. one key on two rows) are listed at the top in orange.
        foreach (string c in conflicts)
            GUILayout.Label("<color=#FFA040>Overlap: " + c + "</color>", Rich());

        // Column headings
        GUILayout.BeginHorizontal();
        GUILayout.Label("<b>Movement / function</b>", Rich(), GUILayout.Width(NameW));
        GUILayout.Label("<b>now</b>", Rich(), GUILayout.Width(NowW));
        GUILayout.Label("<b>Binding 1</b>", Rich(), GUILayout.Width(SlotW));
        GUILayout.Label("<b>Binding 2</b>", Rich(), GUILayout.Width(SlotW));
        GUILayout.EndHorizontal();

        string lastGroup = null;
        foreach (InputAction action in SubControls.Map.actions)
        {
            // Section heading whenever the kind of row changes.
            string group = SubControls.IsDirectionRow(action.name) ? "Movement (move the stick the way this row should go)"
                         : SubControls.IsLeverRow(action.name) ? "Propulsion levers and toe brakes (0 = idle .. 1 = full)"
                         : "Buttons";
            if (group != lastGroup)
            {
                GUILayout.Space(10);
                GUILayout.Label($"<b><size=15>{group}</size></b>", Rich());
                lastGroup = group;
            }
            DrawRow(action);
        }
        GUI.enabled = true;
    }

    void DrawRow(InputAction action)
    {
        HashSet<int> live = LiveBindings(action);
        GUILayout.BeginHorizontal();
        GUILayout.Label(SubControls.Label(action.name), Rich(), GUILayout.Width(NameW));   // plain-words label, e.g. "Roll port (tilt left)"
        GUILayout.Label(LiveValue(action), GUILayout.Width(NowW));

        // Both slots of this row, side by side.
        for (int i = 0; i < action.bindings.Count && i < SubControls.Slots; i++)
            DrawSlot(action, i, action.bindings[i], live.Contains(i));

        // Default = put BOTH slots of this row back to how SubControls.cs sets them.
        if (GUILayout.Button("Default", GUILayout.Width(DefaultW)))
        {
            for (int i = 0; i < action.bindings.Count; i++) action.RemoveBindingOverride(i);
            AfterChange();
        }
        GUILayout.EndHorizontal();
    }

    void DrawSlot(InputAction action, int index, InputBinding b, bool isLive)
    {
        string text = string.IsNullOrEmpty(b.effectivePath) ? "<color=#777777>(empty)</color>" : Describe(b.effectivePath);
        string dot = isLive ? "<color=#4CFF6A>●</color> " : "<color=#777777>○</color> ";   // green = that device is plugged in
        GUILayout.Label(dot + text, Rich(), GUILayout.Width(SlotTextW));

        if (GUILayout.Button("Change", GUILayout.Width(BtnW))) StartRebind(action, index);
        if (GUILayout.Button("Clear", GUILayout.Width(BtnW)))
        {
            // empty path = this slot does nothing (processors cleared too)
            action.ApplyBindingOverride(index, new InputBinding { overridePath = "", overrideProcessors = "" });
            AfterChange();
        }

        // Invert only on lever rows with an axis in the slot. Movement rows find their direction by themselves.
        bool canInvert = SubControls.IsLeverRow(action.name) && !string.IsNullOrEmpty(b.effectivePath);
        if (canInvert)
        {
            bool inverted = HasInvert(b.effectiveProcessors);
            if (GUILayout.Toggle(inverted, "Invert", GUILayout.Width(InvW)) != inverted)
                SetInvert(action, index, !inverted);
        }
        else GUILayout.Space(InvW + 4);
        GUILayout.Space(8);
    }

    // After any change: mark it as not saved yet, and look again for overlapping bindings to show at the top.
    void AfterChange()
    {
        unsaved = true;
        conflicts = ControlConflicts.Check(false);
    }

    // Turns "<Joystick>{WarthogThrottle}/button24" into "Warthog throttle: button24" etc.
    static string Describe(string path)
    {
        string[,] names =
        {
            { "<Joystick>{" + ControllerTagger.Stick + "}/", "Stick: " },           // Warthog stick (short, to fit the column)
            { "<Joystick>{" + ControllerTagger.Throttle + "}/", "Throttle: " },     // Warthog throttle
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
        unsaved = true;                                  // saved when "Apply changes" is pressed
    }

    // ---------------------------------------------------------------- rebinding
    void StartRebind(InputAction action, int index)
    {
        rebindLabel = $"{SubControls.Label(action.name)} (binding {index + 1})";

        rebind = action.PerformInteractiveRebinding(index)
            // Movement and lever rows take a key, a button OR an axis; button rows take buttons only.
            .WithExpectedControlType(action.type == InputActionType.Value ? "Axis" : "Button")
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

        // Which processors the new binding gets:
        string processors = "";                                        // a key or button: none needed
        bool isAxis = control is AxisControl && !(control is ButtonControl);   // (a button is also an AxisControl)
        if (isAxis && SubControls.IsDirectionRow(action.name))
        {
            // Movement row + analog axis: the pilot just moved it the way this row should go.
            // If that was the axis' negative side, flip it, so this row reads 0..1 in that direction.
            float movedTo = ((AxisControl)control).ReadValue();
            processors = SubControls.HalfAxisProcessors(movedTo < 0f);
        }
        else if (isAxis && SubControls.IsLeverRow(action.name))
            processors = action.bindings[index].effectiveProcessors ?? "";   // lever: keep its Invert setting

        action.ApplyBindingOverride(index, new InputBinding { overridePath = path, overrideProcessors = processors });
    }

    void FinishRebind()
    {
        rebind?.Dispose();
        rebind = null;
        AfterChange();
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

    static GUIStyle rich, richButton;
    static GUIStyle RichButton()
    {
        if (richButton == null) richButton = new GUIStyle(GUI.skin.button) { richText = true };
        return richButton;
    }
    static GUIStyle Rich()
    {
        if (rich == null) rich = new GUIStyle(GUI.skin.label) { richText = true, wordWrap = false, clipping = TextClipping.Clip };   // one line per label: long text is cut, never wrapped
        return rich;
    }
}
