// Keyboard and mouse that work with either the Input System package or the old Input Manager.
using UnityEngine;
#if ENABLE_INPUT_SYSTEM && ABYSS_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace AbyssalGarden
{
    public static class InputBridge
    {
#if ENABLE_INPUT_SYSTEM && ABYSS_INPUT_SYSTEM
        static UnityEngine.InputSystem.Key Map(KeyCode k)
        {
            switch (k)
            {
                case KeyCode.W: return UnityEngine.InputSystem.Key.W; case KeyCode.A: return UnityEngine.InputSystem.Key.A; case KeyCode.S: return UnityEngine.InputSystem.Key.S; case KeyCode.D: return UnityEngine.InputSystem.Key.D;
                case KeyCode.Q: return UnityEngine.InputSystem.Key.Q; case KeyCode.E: return UnityEngine.InputSystem.Key.E; case KeyCode.F: return UnityEngine.InputSystem.Key.F; case KeyCode.H: return UnityEngine.InputSystem.Key.H;
                case KeyCode.M: return UnityEngine.InputSystem.Key.M; case KeyCode.L: return UnityEngine.InputSystem.Key.L; case KeyCode.Space: return UnityEngine.InputSystem.Key.Space; case KeyCode.Escape: return UnityEngine.InputSystem.Key.Escape;
                case KeyCode.LeftShift: return UnityEngine.InputSystem.Key.LeftShift; case KeyCode.RightShift: return UnityEngine.InputSystem.Key.RightShift;
                case KeyCode.LeftControl: return UnityEngine.InputSystem.Key.LeftCtrl; case KeyCode.RightControl: return UnityEngine.InputSystem.Key.RightCtrl;
                case KeyCode.F1: return UnityEngine.InputSystem.Key.F1; case KeyCode.Tab: return UnityEngine.InputSystem.Key.Tab; case KeyCode.Minus: return UnityEngine.InputSystem.Key.Minus;
                case KeyCode.PageUp: return UnityEngine.InputSystem.Key.PageUp; case KeyCode.PageDown: return UnityEngine.InputSystem.Key.PageDown;
                case KeyCode.Alpha0: return UnityEngine.InputSystem.Key.Digit0; case KeyCode.Alpha1: return UnityEngine.InputSystem.Key.Digit1; case KeyCode.Alpha2: return UnityEngine.InputSystem.Key.Digit2; case KeyCode.Alpha3: return UnityEngine.InputSystem.Key.Digit3;
                case KeyCode.Alpha4: return UnityEngine.InputSystem.Key.Digit4; case KeyCode.Alpha5: return UnityEngine.InputSystem.Key.Digit5; case KeyCode.Alpha6: return UnityEngine.InputSystem.Key.Digit6; case KeyCode.Alpha7: return UnityEngine.InputSystem.Key.Digit7;
                case KeyCode.Alpha8: return UnityEngine.InputSystem.Key.Digit8; case KeyCode.Alpha9: return UnityEngine.InputSystem.Key.Digit9;
                default: return UnityEngine.InputSystem.Key.None;
            }
        }
        public static bool Held(KeyCode k) { var kb = Keyboard.current; var key = Map(k); return kb != null && key != UnityEngine.InputSystem.Key.None && kb[key].isPressed; }
        public static bool Pressed(KeyCode k) { var kb = Keyboard.current; var key = Map(k); return kb != null && key != UnityEngine.InputSystem.Key.None && kb[key].wasPressedThisFrame; }
        /// <summary>Mouse movement in pixels this frame.</summary>
        public static Vector2 MouseDelta() { var m = Mouse.current; return m != null ? m.delta.ReadValue() : Vector2.zero; }
        public static bool Click() { var m = Mouse.current; return m != null && m.leftButton.wasPressedThisFrame; }
        public static float Scroll() { var m = Mouse.current; return m != null ? m.scroll.ReadValue().y / 120f : 0; }
#else
        public static bool Held(KeyCode k) => Input.GetKey(k);
        public static bool Pressed(KeyCode k) => Input.GetKeyDown(k);
        public static Vector2 MouseDelta() => new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 10f;
        public static bool Click() => Input.GetMouseButtonDown(0);
        public static float Scroll() => Input.mouseScrollDelta.y;
#endif
    }
}
