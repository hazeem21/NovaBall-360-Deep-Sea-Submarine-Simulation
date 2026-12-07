using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// ControlConflicts
// ----------------
// Finds buttons/axes that are bound to two different sub functions, or that collide with the
// menu keys (F10, Esc). Runs once when the game starts and logs a warning for each overlap.
// Call ControlConflicts.Check() after a rebind (e.g. at the end of ControlsMenu.FinishRebind).
public static class ControlConflicts
{
    static readonly string[] Reserved = { "<Keyboard>/f10", "<Keyboard>/escape" };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void CheckAtStart() => Check();

    public static List<string> Check(bool log = true)
    {
        var owner = new Dictionary<string, string>();
        var found = new List<string>();

        foreach (InputAction action in SubControls.Map.actions)
            foreach (InputBinding b in action.bindings)
            {
                if (b.isComposite) continue;
                string path = b.effectivePath;
                if (string.IsNullOrEmpty(path)) continue;

                if (System.Array.IndexOf(Reserved, path) >= 0)
                    found.Add($"'{action.name}' uses {path}, which the Controls menu needs.");

                if (owner.TryGetValue(path, out string other))
                {
                    if (other != action.name)
                        found.Add($"{path} is bound to both '{other}' and '{action.name}'.");
                }
                else owner[path] = action.name;
            }

        if (log)
        {
            foreach (string s in found) Debug.LogWarning("[ControlConflicts] " + s);
            if (found.Count == 0) Debug.Log("[ControlConflicts] No overlapping bindings.");
        }
        return found;
    }
}
