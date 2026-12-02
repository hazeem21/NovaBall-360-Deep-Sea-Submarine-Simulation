// Free-swimming camera: mouse look, WASD, E/Q up/down, Shift faster, Ctrl much faster (for the long descent).
// Slides along rock through a CharacterController (the terrain has mesh colliders); plants, coral and creatures
// can be swum through, as in the original. F toggles the headlamp; it switches itself on the first time you
// sink into the midnight zone.
using UnityEngine;

namespace AbyssalGarden
{
    [RequireComponent(typeof(CharacterController))]
    public class DiverController : MonoBehaviour
    {
        public Camera cam;
        public float speed = 7, fastSpeed = 26, turboSpeed = 80;
        public float mouseSensitivity = 0.0022f;
        public bool lampOn;
        public float lampPower = 2.6f;
        [Tooltip("Lowest point the diver can reach (Unity y).")] public float floorLimit = -572;

        public bool Frozen { get; set; } = true;
        CharacterController cc;
        float yaw, pitch;
        Vector3 vel;
        Vector2 look1, look2; // two cascaded low-pass stages for smooth mouse look
        bool lampTouched, autoLampDone;

        void Awake()
        {
            cc = GetComponent<CharacterController>();
            cc.radius = 0.5f; cc.height = 1.0f; cc.center = Vector3.zero; cc.skinWidth = 0.06f; cc.stepOffset = 0; cc.slopeLimit = 90; cc.minMoveDistance = 0;
            if (cam == null) cam = GetComponentInChildren<Camera>();
        }

        public void Teleport(Vector3 pos, Vector3 lookAt)
        {
            if (cc == null) cc = GetComponent<CharacterController>();
            if (cam == null) cam = GetComponentInChildren<Camera>();
            cc.enabled = false; transform.position = pos; cc.enabled = true;
            Vector3 d = lookAt - pos;
            yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            pitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
            vel = Vector3.zero; look1 = look2 = Vector2.zero;
            Apply();
        }

        void Apply() { if (cam != null) cam.transform.localRotation = Quaternion.Euler(pitch, yaw, 0); }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            if (InputBridge.Click() && !Frozen) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
            if (InputBridge.Pressed(KeyCode.Escape)) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            if (InputBridge.Pressed(KeyCode.F) || InputBridge.Pressed(KeyCode.L)) { lampOn = !lampOn; lampTouched = true; }
            if (!lampTouched && !autoLampDone && Layout.DesignY(transform.position.y) < -175) { lampOn = true; autoLampDone = true; }
            if (Frozen) return;

            // mouse look (radians per pixel, smoothed like the original)
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                Vector2 md = InputBridge.MouseDelta();
                look1 += new Vector2(md.x, -md.y) * mouseSensitivity * Mathf.Rad2Deg;
            }
            float kq = 1 - Mathf.Exp(-dt * 30);
            Vector2 a = look1 * kq; look1 -= a; look2 += a;
            Vector2 b = look2 * kq; look2 -= b;
            yaw += b.x; pitch = Mathf.Clamp(pitch - b.y, -89, 89);
            Apply();

            float f = (InputBridge.Held(KeyCode.W) ? 1 : 0) - (InputBridge.Held(KeyCode.S) ? 1 : 0);
            float r = (InputBridge.Held(KeyCode.D) ? 1 : 0) - (InputBridge.Held(KeyCode.A) ? 1 : 0);
            float u = (InputBridge.Held(KeyCode.E) || InputBridge.Held(KeyCode.Space) ? 1 : 0) - (InputBridge.Held(KeyCode.Q) ? 1 : 0);
            bool fast = InputBridge.Held(KeyCode.LeftShift) || InputBridge.Held(KeyCode.RightShift);
            bool turbo = InputBridge.Held(KeyCode.LeftControl) || InputBridge.Held(KeyCode.RightControl);
            float sp = turbo ? turboSpeed : fast ? fastSpeed : speed;
            Quaternion rot = Quaternion.Euler(pitch, yaw, 0);
            Vector3 fwd = rot * Vector3.forward, right = Quaternion.Euler(0, yaw, 0) * Vector3.right;
            Vector3 target = (fwd * f + right * r + Vector3.up * u) * sp;
            float k = 1 - Mathf.Exp(-dt * 4.5f);
            vel += (target - vel) * k;
            Vector3 move = vel * dt;
            // stay under the surface and inside the world
            Vector3 p = transform.position;
            if (p.y + move.y > -1.2f) move.y = -1.2f - p.y;
            if (p.y + move.y < Layout.WorldY(floorLimit)) move.y = Layout.WorldY(floorLimit) - p.y;
            var flags = cc.Move(move);
            if ((flags & CollisionFlags.Sides) != 0 || (flags & CollisionFlags.Above) != 0 || (flags & CollisionFlags.Below) != 0) vel = cc.velocity;
        }
    }
}
