// Writes the shader globals for one camera: the water's colour, clarity and light at the camera's depth,
// exposure (the eye adapting as you descend), the headlamp, vent lights and the camera basis.
using System.Collections.Generic;
using UnityEngine;

namespace AbyssalGarden
{
    public static class OceanAtmosphere
    {
        static readonly int ID_Sun = Shader.PropertyToID("_AG_Sun"), ID_Time = Shader.PropertyToID("_AG_Time"), ID_Sigma = Shader.PropertyToID("_AG_Sigma"),
            ID_Water = Shader.PropertyToID("_AG_WaterCol"), ID_KDeep = Shader.PropertyToID("_AG_KDeep"), ID_Deep = Shader.PropertyToID("_AG_Deep"),
            ID_Far = Shader.PropertyToID("_AG_Far"), ID_Lamp = Shader.PropertyToID("_AG_Lamp"), ID_LampDir = Shader.PropertyToID("_AG_LampDir"),
            ID_Vents = Shader.PropertyToID("_AG_Vents"), ID_VentCount = Shader.PropertyToID("_AG_VentCount"),
            ID_Scale = Shader.PropertyToID("_AG_Scale"), ID_Night = Shader.PropertyToID("_AG_Night"),
            ID_Fwd = Shader.PropertyToID("_AG_CamFwd"), ID_Right = Shader.PropertyToID("_AG_CamRight"), ID_Up = Shader.PropertyToID("_AG_CamUp");
        internal static readonly int ID_LampCol = Shader.PropertyToID("_AG_LampCol"), ID_Lamp2 = Shader.PropertyToID("_AG_Lamp2"), ID_LampDir2 = Shader.PropertyToID("_AG_LampDir2"),
            ID_LampCol2 = Shader.PropertyToID("_AG_LampCol2"), ID_Flood = Shader.PropertyToID("_AG_Flood"), ID_FloodCol = Shader.PropertyToID("_AG_FloodCol"),
            ID_BeamScale = Shader.PropertyToID("_AG_BeamScale"), ID_LampPos = Shader.PropertyToID("_AG_Lamp"), ID_LampDirection = Shader.PropertyToID("_AG_LampDir");
        static readonly Vector4[] vents = new Vector4[8];
        static readonly List<Vector4> sorted = new List<Vector4>();

        public const float RAYS = 0.54f, EXPO = 0.62f;

        /// <summary>Time of day, 0..1: how much sun and sky light reaches the sea (1 = full day, the default).
        /// A day/night script can set it; nothing does now. Lamps, vents and glowing creatures are not affected.</summary>
        public static float Daylight = 1f;

        // ---- the tropical bay: turquoise, clearer water (BeachShallowWater on "Beach_ShallowWater" can change these)
        public static Color TropicalColour = new Color(.10f, .70f, .78f);
        public static float TropicalStrength = 1f, TropicalClarity = 0.6f;

        /// <summary>0..1: how much the water at this DESIGN-space position is tropical shallows.</summary>
        public static float TropicalFactor(Vector3 design)
            => TropicalStrength * Layout.BeachWaterAt(design.x, design.z) * (1 - M.SS(-25, -50, design.y));

        // Exposure / Deepness / WaterColour take a DESIGN-space y (world y / Layout.Scale).

        /// <summary>Eye adaptation: the original's exposure near the surface, opening up as the light fades.</summary>
        public static float Exposure(float y)
        {
            float ek = Mathf.Clamp01((-y - 8) / 26f);
            float e = EXPO * (0.6f + 0.4f * ek);
            e *= Mathf.Lerp(1, 3.4f, M.SS(-55, -150, y));
            return e;
        }

        /// <summary>0 in the sunlit garden, 1 from the midnight zone down.</summary>
        public static float Deepness(float y) => M.SS(-60, -200, y);

        public static Color WaterColour(float y)
        {
            var a = new Color(.16f, .58f, .90f); var b = new Color(.08f, .38f, .86f); var c = new Color(.04f, .18f, .62f);
            return Color.Lerp(Color.Lerp(a, b, M.SS(-50, -130, y)), c, M.SS(-130, -260, y));
        }

        public static void Apply(Camera cam, float time, float det, bool lampOn, float lampPower, IList<Vector4> ventLights, float exposureScale = 1)
        {
            Vector3 cpWorld = cam.transform.position;
            Vector3 cp = cpWorld / Layout.Scale; float y = cp.y;   // the water is shaded in design space
            Shader.SetGlobalFloat(ID_Scale, Layout.Scale);
            Shader.SetGlobalFloat(ID_Night, 1f - Mathf.Clamp01(Daylight));
            float deep = Deepness(y);
            Vector3 L = Layout.SunDir;
            float zx = cp.x - Layout.Purple.x, zz = cp.z - Layout.Purple.y; float zt = Mathf.Clamp01((44 - Mathf.Sqrt(zx * zx + zz * zz)) / 18f); zt = zt * zt * (3 - 2 * zt);
            Shader.SetGlobalVector(ID_Sun, new Vector4(L.x, L.y, L.z, zt));
            float rays = RAYS * (1 - M.SS(-70, -150, y));
            Shader.SetGlobalVector(ID_Time, new Vector4(time, Exposure(y) * exposureScale, det, rays));
            var sig = Vector3.Lerp(new Vector3(.058f, .0235f, .0195f), new Vector3(.042f, .016f, .013f), M.SS(-50, -180, y));
            float trop = TropicalFactor(cp);   // in the tropical bay the water is turquoise and clearer
            sig *= Mathf.Lerp(1f, TropicalClarity, trop);
            Shader.SetGlobalVector(ID_Sigma, sig);
            Shader.SetGlobalColor(ID_Water, Color.Lerp(WaterColour(y), TropicalColour, trop));
            Shader.SetGlobalVector(ID_KDeep, new Vector4(.05f, .022f, .017f, 0));
            Shader.SetGlobalVector(ID_Deep, new Vector4(-60, Mathf.Lerp(0, .0012f, M.SS(-90, -220, y)), 1, deep));
            Shader.SetGlobalVector(ID_Far, new Vector4(Mathf.Lerp(185, 250, deep), Mathf.Lerp(230, 330, deep), Mathf.Lerp(240, 380, deep), Mathf.Lerp(.35f, 1, deep)));

            // headlamp: a little to the right of and below the eye, so its beam is visible in the water
            var t = cam.transform;
            Vector3 lp = cpWorld + t.right * 0.35f - t.up * 0.25f;   // lamps are in world space
            Shader.SetGlobalVector(ID_Lamp, new Vector4(lp.x, lp.y, lp.z, lampOn ? lampPower : 0));
            Shader.SetGlobalVector(ID_LampDir, new Vector4(t.forward.x, t.forward.y, t.forward.z, Mathf.Cos(27 * Mathf.Deg2Rad)));
            Shader.SetGlobalVector(ID_LampCol, new Vector4(1, .96f, .88f, 0));
            // second spot and flood light off, beams on (SubmarineLightBridge overrides these for a submarine)
            Shader.SetGlobalVector(ID_Lamp2, Vector4.zero); Shader.SetGlobalVector(ID_LampDir2, new Vector4(0, 0, 1, 1)); Shader.SetGlobalVector(ID_LampCol2, new Vector4(1, 1, 1, 0));
            Shader.SetGlobalVector(ID_Flood, Vector4.zero); Shader.SetGlobalVector(ID_FloodCol, new Vector4(1, 1, 1, 0));
            Shader.SetGlobalFloat(ID_BeamScale, 1);

            // the nearest vent lights
            int n = 0;
            if (ventLights != null && ventLights.Count > 0)
            {
                sorted.Clear(); sorted.AddRange(ventLights);
                sorted.Sort((a, b) => ((Vector3)a - cp).sqrMagnitude.CompareTo(((Vector3)b - cp).sqrMagnitude));
                for (; n < sorted.Count && n < 8; n++) { var v = sorted[n]; if (((Vector3)v - cp).sqrMagnitude > 260 * 260) break; vents[n] = v; }
            }
            for (int i = n; i < 8; i++) vents[i] = Vector4.zero;
            Shader.SetGlobalVectorArray(ID_Vents, vents);
            Shader.SetGlobalInteger(ID_VentCount, n);

            float tanY = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), tanX = tanY * cam.aspect;
            Shader.SetGlobalVector(ID_Fwd, new Vector4(t.forward.x, t.forward.y, t.forward.z, tanY));
            Shader.SetGlobalVector(ID_Right, new Vector4(t.right.x, t.right.y, t.right.z, tanX));
            Shader.SetGlobalVector(ID_Up, new Vector4(t.up.x, t.up.y, t.up.z, 0)); // (the camera itself is never modified)
        }
    }
}
