using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The HotasWarthog_Joystick / HotasWarthog_Throttle FBX models have their parts named "Btn1", "Btn2"... and nothing in
/// them can turn. When you press Play this groups the parts under the names WarthogDisplay looks for (Stick_Grip,
/// Lever_Left, Stick_Trigger...) and puts the turning points in the right place.
/// The FBX also draws every switch in ALL its positions; here only the position of the real switch stays visible.
/// </summary>
public class ThrustmasterParts
{
    public const float LeverSwing = 15f;    // the levers are modelled half way: -15 = idle, +15 = full

    class Switch { public Renderer[][] at; public string forward, back; public int now = -1; }   // at: forward, middle, back
    readonly List<Switch> switches = new List<Switch>();

    /// <summary>True when the holder contains one of the FBX models.</summary>
    public static bool IsIn(Transform holder) => Game(holder) != null;

    public static Transform Game(Transform holder)
    {
        if (holder == null) return null;
        foreach (Transform t in holder.GetComponentsInChildren<Transform>(true))
            if (t.name == "RootGeometryContainer" && t.parent.gameObject.activeInHierarchy) return t.parent;
        return null;
    }

    /// <summary>A turning point. Places are as the pilot sees the model: x right, y up, z forward (the FBX faces backwards).</summary>
    public static Transform Pivot(Transform game, string name, Vector3 at, Transform parent = null)
    {
        var p = new GameObject(name) { layer = game.gameObject.layer }.transform;
        p.SetParent(game, false);
        p.localPosition = new Vector3(-at.x, at.y, -at.z);
        if (parent != null) p.SetParent(parent, true);
        return p;
    }

    // ------------------------------------------------------------------ stick

    public static void PrepareStick(Transform game)
    {
        Transform buttons = game.Find("Buttons"), hat = game.Find("Hat"), shell = game.Find("RootGeometryContainer");
        Transform grip = Pivot(game, "Stick_Grip", new Vector3(0f, -0.012f, -0.0075f));
        foreach (Transform t in Children(shell))
            if (t.name != "group23_group22_pCube1" && t.name != "group23_group22_pCylinder9") t.SetParent(grip, true);   // plate and base stay still
        Group(game, grip, "Stick_Trigger", buttons, 1, 6);
        Group(game, grip, "Stick_S2", buttons, 2);
        Group(game, grip, "Stick_S3", buttons, 3);
        Group(game, grip, "Stick_Paddle", buttons, 4);
        Group(game, grip, "Stick_S1", buttons, 5);
        Group(game, grip, "Stick_HatLeft", buttons, 7, 8, 9, 10);
        Group(game, grip, "Stick_HatRight", buttons, 11, 12, 13, 14);
        Group(game, grip, "Stick_HatSide", buttons, 15, 16, 17, 18, 19);
        Transform top = Group(game, grip, "Stick_Hat", buttons);
        foreach (Transform t in Children(hat)) t.SetParent(top, true);
        foreach (Transform t in Children(grip)) if (t.name.StartsWith("group5_pCylinder")) t.SetParent(top, true);
        Transform body = grip.Find("group23_group22_polySurface2");
        if (body) body.name = "Stick_Body";
    }

    // ------------------------------------------------------------------ throttle

    public void PrepareThrottle(Transform game)
    {
        Transform buttons = game.Find("Buttons"), hat = game.Find("Hat"), shell = game.Find("RootGeometryContainer");
        Transform left = Pivot(game, "Lever_Left", new Vector3(-0.006f, -0.0113f, -0.0009f));
        Transform right = Pivot(game, "Lever_Right", new Vector3(0.002f, -0.0113f, -0.0009f));

        Transform slew = Group(game, right, "Throttle_Slew", buttons, 1), coolie = Group(game, right, "Throttle_Coolie", buttons);
        foreach (Transform t in Children(hat)) t.SetParent(coolie, true);
        foreach (Transform t in Children(shell))
        {
            if (t.name == "group10_manete_c_pCube2")       // the left lever's arm; its child is the side slider, which stays on the base
            {
                foreach (Transform slider in Children(t)) { slider.SetParent(game, true); slider.name = "Throttle_TrimWheel"; }
                t.SetParent(left, true);
                continue;
            }
            if (t.name == "group10_manete_c_pCube1") { t.SetParent(right, true); continue; }
            if (!Middle(game, t, out Vector3 c, out float bottom) || bottom < 0.007f) continue;      // the base and its writing
            bool hatPiece = t.name == "Btn45L" || t.name == "Btn46R" || t.name.StartsWith("btn_back");
            t.SetParent(t.name == "btnjoystick_btn" ? slew : hatPiece ? coolie : c.x < -0.0035f ? left : right, true);
        }
        Rename(left, "group10_da_pCylinder1", "LeverL_Body");
        Rename(right, "group10_da_pCylinder2", "LeverR_Body");

        Group(game, right, "Throttle_Mic", buttons, 2, 3, 4, 5, 6);
        Group(game, right, "Throttle_Speedbrake", buttons, 7, 8, 9);
        Group(game, right, "Throttle_Boat", buttons, 10, 11, 12);
        Group(game, right, "Throttle_ChinaHat", buttons, 13, 14, 15);
        Group(game, left, "Throttle_LTB", buttons, 18);
        Group(game, game, "Throttle_LGButton", buttons, 31);
        Group(game, game, "Throttle_Flaps", buttons, 32, 33, 34);
        Group(game, game, "Throttle_APButton", buttons, 39, 46);

        // Switches: pieces forward / middle (0 = none) / back, then the real Warthog button that is on there
        Toggle(game, left, "Throttle_Pinky", buttons, 16, 43, 17, "button13", "button14");
        Toggle(game, game, "Throttle_EFL", buttons, 19, 0, 20, "button16", null);
        Toggle(game, game, "Throttle_EFR", buttons, 21, 0, 22, "button17", null);
        Toggle(game, game, "Throttle_EOL", buttons, 25, 24, 23, "button31", "button18");
        Toggle(game, game, "Throttle_EOR", buttons, 28, 27, 26, "button32", "button19");
        Toggle(game, game, "Throttle_APU", buttons, 29, 0, 30, "button20", null);
        Toggle(game, game, "Throttle_EAC", buttons, 35, 0, 36, "button24", null);
        Toggle(game, game, "Throttle_RDR", buttons, 37, 0, 38, "button25", null);
        Toggle(game, game, "Throttle_AP", buttons, 40, 41, 42, "button27", "button28");
    }

    /// <summary>Show each switch in the position of the real one. isOn says whether a real button is on.</summary>
    public void UpdateSwitches(System.Func<string, bool> isOn)
    {
        foreach (Switch s in switches)
        {
            int at = isOn(s.forward) ? 0 : s.back == null || isOn(s.back) ? 2 : 1;
            if (at == s.now) continue;
            s.now = at;
            for (int i = 0; i < 3; i++) foreach (Renderer r in s.at[i]) r.enabled = i == at;
        }
    }

    // ------------------------------------------------------------------ helpers

    static Transform Group(Transform game, Transform parent, string name, Transform buttons, params int[] numbers)
    {
        Transform g = Pivot(game, name, Vector3.zero, parent);
        foreach (int n in numbers)
        {
            Transform b = buttons.Find("Btn" + n);
            if (b) b.SetParent(g, true);
        }
        return g;
    }

    void Toggle(Transform game, Transform parent, string name, Transform buttons, int forward, int middle, int back, string forwardOn, string backOn)
    {
        Transform g = Group(game, parent, name, buttons, forward, middle, back);
        Renderer[] Of(int n)
        {
            Transform t = g.Find("Btn" + n);
            return t ? t.GetComponentsInChildren<Renderer>() : new Renderer[0];
        }
        switches.Add(new Switch { at = new[] { Of(forward), Of(middle), Of(back) }, forward = forwardOn, back = backOn });
    }

    static bool Middle(Transform game, Transform t, out Vector3 centre, out float bottom)
    {
        centre = Vector3.zero; bottom = float.MaxValue;
        MeshFilter[] all = t.GetComponentsInChildren<MeshFilter>();
        foreach (MeshFilter f in all)
        {
            Bounds b = f.sharedMesh.bounds;                                       // the FBX parts are not turned or scaled
            Vector3 c = game.InverseTransformPoint(f.transform.TransformPoint(b.center));
            centre += new Vector3(-c.x, c.y, -c.z) / all.Length;
            bottom = Mathf.Min(bottom, c.y - b.extents.y * f.transform.lossyScale.y / game.lossyScale.y);
        }
        return all.Length > 0;
    }

    static void Rename(Transform parent, string from, string to) { Transform t = parent.Find(from); if (t) t.name = to; }

    static List<Transform> Children(Transform t)
    {
        var l = new List<Transform>();
        foreach (Transform c in t) l.Add(c);
        return l;
    }
}
