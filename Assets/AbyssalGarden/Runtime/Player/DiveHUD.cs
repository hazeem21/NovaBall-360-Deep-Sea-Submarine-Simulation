// On-screen overlay (IMGUI, works in every pipeline): loading screen, depth gauge, zone banners, controls, stats.
using UnityEngine;

namespace AbyssalGarden
{
    public class DiveHUD : MonoBehaviour
    {
        public AbyssalWorld world;
        public DiverController diver;
        public bool showStats;
        bool showHelp = true;
        int lastZone = -1;
        float bannerT = -10, viewT = -10, fpsT, fpsN, fps;
        string viewName = "";
        GUIStyle big, mid, small, shadow;

        public void ShowView(string name) { viewName = name; viewT = Time.unscaledTime; }

        void Update()
        {
            if (InputBridge.Pressed(KeyCode.F1)) showHelp = !showHelp;
            if (InputBridge.Pressed(KeyCode.H)) showStats = !showStats;
            fpsT += Time.unscaledDeltaTime; fpsN++;
            if (fpsT > 0.5f) { fps = fpsN / fpsT; fpsT = fpsN = 0; }
            if (diver != null && world != null && world.Ready)
            {
                int z = DepthZones.IndexAt(diver.transform.position.y);
                if (z != lastZone) { if (lastZone >= 0) bannerT = Time.unscaledTime; lastZone = z; }
            }
        }

        void Styles()
        {
            if (big != null) return;
            big = new GUIStyle(GUI.skin.label) { fontSize = 34, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            mid = new GUIStyle(GUI.skin.label) { fontSize = 18, alignment = TextAnchor.MiddleCenter };
            small = new GUIStyle(GUI.skin.label) { fontSize = 14, alignment = TextAnchor.UpperLeft, richText = true };
            shadow = new GUIStyle(small);
        }

        static void Label(Rect r, string s, GUIStyle st, Color c, float a = 1)
        {
            var old = st.normal.textColor;
            st.normal.textColor = new Color(0, 0, 0, 0.6f * a); GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), s, st);
            st.normal.textColor = new Color(c.r, c.g, c.b, a); GUI.Label(r, s, st);
            st.normal.textColor = old;
        }

        void OnGUI()
        {
            Styles();
            float W = Screen.width, H = Screen.height;
            if (world == null) return;
            if (!world.Ready)
            {
                GUI.color = new Color(0.01f, 0.05f, 0.1f, 1); GUI.DrawTexture(new Rect(0, 0, W, H), Texture2D.whiteTexture); GUI.color = Color.white;
                Label(new Rect(0, H * 0.38f, W, 50), "ABYSSAL GARDEN", big, new Color(.6f, .9f, 1f));
                Label(new Rect(0, H * 0.38f + 50, W, 30), world.Status, mid, new Color(.7f, .85f, .95f));
                float bw = Mathf.Min(420, W * 0.6f);
                GUI.color = new Color(1, 1, 1, 0.15f); GUI.DrawTexture(new Rect((W - bw) / 2, H * 0.38f + 92, bw, 4), Texture2D.whiteTexture);
                GUI.color = new Color(.5f, .9f, 1f, 0.9f); GUI.DrawTexture(new Rect((W - bw) / 2, H * 0.38f + 92, bw * world.Progress, 4), Texture2D.whiteTexture);
                GUI.color = Color.white;
                return;
            }
            if (diver == null) return;
            Vector3 p = diver.transform.position;
            int zi = DepthZones.IndexAt(p.y); var z = DepthZones.All[zi];
            float real = DepthZones.RealDepth(p.y);
            var tint = Color.Lerp(new Color(.75f, .95f, 1f), new Color(.55f, .75f, 1f), zi / 4f);
            // depth gauge
            Label(new Rect(20, 16, 400, 40), $"<size=30><b>{real:N0} m</b></size>", small, tint);
            Label(new Rect(20, 56, 500, 24), $"<b>{z.name}</b>  ·  {z.scientific}", small, tint);
            Label(new Rect(20, 78, 500, 24), $"{DepthZones.Temperature(p.y):0.0} °C   ·   {DepthZones.Pressure(real):N0} atm{(diver.lampOn ? "   ·   headlamp on" : "")}", small, tint, 0.8f);
            // zone bar on the right
            float bx = W - 34, by = 30, bh = Mathf.Min(260, H * 0.4f);
            GUI.color = new Color(1, 1, 1, 0.12f); GUI.DrawTexture(new Rect(bx, by, 4, bh), Texture2D.whiteTexture);
            for (int i = 0; i < DepthZones.All.Length; i++)
            {
                float yy = by + bh * Mathf.InverseLerp(0, -575, DepthZones.All[i].top);
                GUI.color = new Color(1, 1, 1, 0.35f); GUI.DrawTexture(new Rect(bx - 6, yy, 16, 1), Texture2D.whiteTexture);
            }
            GUI.color = new Color(.6f, .95f, 1f, 0.95f); GUI.DrawTexture(new Rect(bx - 4, by + bh * Mathf.InverseLerp(0, -575, Layout.DesignY(p.y)) - 2, 12, 4), Texture2D.whiteTexture);
            GUI.color = Color.white;
            // zone banner
            float ba = 1 - Mathf.Clamp01((Time.unscaledTime - bannerT - 3f) / 1.5f);
            if (Time.unscaledTime - bannerT < 4.5f)
            {
                ba *= Mathf.Clamp01((Time.unscaledTime - bannerT) / 0.6f);
                Label(new Rect(0, H * 0.2f, W, 50), z.name.ToUpperInvariant(), big, tint, ba);
                Label(new Rect(0, H * 0.2f + 44, W, 30), $"{z.realTop:N0} – {z.realBottom:N0} m   ·   {z.blurb}", mid, tint, ba * 0.85f);
            }
            float va = 1 - Mathf.Clamp01((Time.unscaledTime - viewT - 2f) / 1f);
            if (Time.unscaledTime - viewT < 3f) Label(new Rect(0, H - 90, W, 30), viewName, mid, Color.white, va);
            // hints and help
            if (Cursor.lockState != CursorLockMode.Locked) Label(new Rect(0, H - 54, W, 24), "Click to swim  ·  F1 controls", mid, Color.white, 0.8f);
            if (showHelp)
            {
                string help =
                    "<b>Mouse</b> look   <b>W A S D</b> swim   <b>E / Q</b> up / down\n" +
                    "<b>Shift</b> faster   <b>Ctrl</b> much faster (for the descent)\n" +
                    "<b>F</b> headlamp   <b>M</b> sound   <b>H</b> stats   <b>Esc</b> release mouse\n" +
                    "<b>1 – 6</b> garden viewpoints   <b>7</b> Blue Hole rim   <b>8</b> twilight\n" +
                    "<b>9</b> midnight   <b>0</b> abyssal vents   <b>–</b> hadal garden   <b>F1</b> hide";
                GUI.color = new Color(0, 0, 0, 0.35f); GUI.DrawTexture(new Rect(14, H - 136, 470, 118), Texture2D.whiteTexture); GUI.color = Color.white;
                Label(new Rect(24, H - 130, 470, 116), help, small, new Color(.85f, .95f, 1f), 0.95f);
            }
            if (showStats) Label(new Rect(20, 104, 600, 24), $"{fps:0} fps   ·   {p.x:0}, {p.y:0}, {p.z:0}   ·   {world.Stats}", small, Color.white, 0.8f);
        }
    }
}
