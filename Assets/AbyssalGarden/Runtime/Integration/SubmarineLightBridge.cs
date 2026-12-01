// Lets a host project's submarine lights shine on the Abyssal Garden. The Abyssal shaders light themselves and do
// not see Unity lights, so every frame this reads the submarine's lights and hands them to the shaders:
//   - the two headlights (spot lights whose name contains "Headlight") become the two Abyssal spot lamps,
//     following their position, direction, cone, colour (incl. colour temperature), range, brightness and on/off;
//   - the flood lights (spot lights whose name starts with "Aux_") become one soft light around the hull.
// It only reads the lights; nothing on the submarine is changed. Put it next to AbyssalWorld.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace AbyssalGarden
{
    [DefaultExecutionOrder(1000)]
    [AddComponentMenu("Abyssal Garden/Submarine Light Bridge")]
    public class SubmarineLightBridge : MonoBehaviour
    {
        [Header("Which lights")]
        public string headlightNameContains = "Headlight";
        public string floodNamePrefix = "Aux_";
        [Tooltip("Look for the lights again every few seconds (they may appear or be set up after this starts).")]
        public float refreshSeconds = 2;

        [Header("Brightness in the Abyssal Garden")]
        [Tooltip("Abyssal lamp strength per unit of the host light's intensity. 0.0013: a 1500 URP headlight = about 2 (each).")]
        public float headlightScale = 0.0013f;
        [Tooltip("The same for the flood lights, whose intensities are added together.")]
        public float floodScale = 0.00012f;
        [Tooltip("Visible beams in the water from the Abyssal light shafts. Leave at 0 when the host draws its own beams (SubmarineHeadlightBeams).")]
        [Range(0, 2)] public float beamStrength = 0;

        [Header("Host look (optional)")]
        [Tooltip("Scales the host's underwater tint Volume (blue colour filter + vignette) while it is on. 1 = unchanged.")]
        [Range(0, 1)] public float hostUnderwaterTint = 1;
        public string hostUnderwaterVolumeName = "URP_Underwater_Volume";

        [Header("Read only")]
        [SerializeField] int headlightsFound;
        [SerializeField] int floodLightsFound;
        [SerializeField] bool headlightsOn;

        readonly List<Light> heads = new List<Light>(), floods = new List<Light>();
        float nextRefresh = -1, lastWeight = -1;
        Volume tintVolume;

        void Refresh()
        {
            heads.Clear(); floods.Clear();
            foreach (var l in FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (l.type != LightType.Spot) continue;
                if (!string.IsNullOrEmpty(headlightNameContains) && l.name.Contains(headlightNameContains)) heads.Add(l);
                else if (!string.IsNullOrEmpty(floodNamePrefix) && l.name.StartsWith(floodNamePrefix)) floods.Add(l);
            }
            heads.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            headlightsFound = heads.Count; floodLightsFound = floods.Count;
            if (tintVolume == null && !string.IsNullOrEmpty(hostUnderwaterVolumeName))
            {
                var go = GameObject.Find(hostUnderwaterVolumeName);
                if (go != null) tintVolume = go.GetComponent<Volume>();
            }
        }

        void LateUpdate()
        {
            // soften the host's underwater tint (it sets the weight itself every frame; scale what it set)
            if (tintVolume != null && hostUnderwaterTint < 1)
            {
                float w = tintVolume.weight;
                if (!Mathf.Approximately(w, lastWeight)) { lastWeight = w * hostUnderwaterTint; tintVolume.weight = lastWeight; }
            }
        }

        /// <summary>Called by AbyssalWorld for every camera, after the default lamp settings were written.</summary>
        public void ApplyGlobals()
        {
            if (Time.realtimeSinceStartup >= nextRefresh) { Refresh(); nextRefresh = Time.realtimeSinceStartup + Mathf.Max(0.25f, refreshSeconds); }
            if (heads.Count == 0 && floods.Count == 0) return; // no submarine lights: keep the default lamp
            bool a = SetSpot(OceanAtmosphere.ID_LampPos, OceanAtmosphere.ID_LampDirection, OceanAtmosphere.ID_LampCol, heads.Count > 0 ? heads[0] : null);
            bool b = SetSpot(OceanAtmosphere.ID_Lamp2, OceanAtmosphere.ID_LampDir2, OceanAtmosphere.ID_LampCol2, heads.Count > 1 ? heads[1] : null);
            headlightsOn = a || b;
            Vector3 pos = Vector3.zero; Color col = Color.black; float total = 0, range = 0;
            foreach (var l in floods)
            {
                if (l == null || !l.isActiveAndEnabled || l.intensity <= 0) continue;
                pos += l.transform.position * l.intensity; col += Colour(l) * l.intensity; total += l.intensity; range = Mathf.Max(range, l.range);
            }
            if (total > 0)
            {
                pos /= total; col /= total;
                Shader.SetGlobalVector(OceanAtmosphere.ID_Flood, new Vector4(pos.x, pos.y, pos.z, total * floodScale));
                Shader.SetGlobalVector(OceanAtmosphere.ID_FloodCol, new Vector4(col.r, col.g, col.b, range));
            }
            else Shader.SetGlobalVector(OceanAtmosphere.ID_Flood, Vector4.zero);
            Shader.SetGlobalFloat(OceanAtmosphere.ID_BeamScale, beamStrength);
        }

        bool SetSpot(int idPos, int idDir, int idCol, Light l)
        {
            if (l == null || !l.isActiveAndEnabled || l.intensity <= 0) { Shader.SetGlobalVector(idPos, Vector4.zero); return false; }
            var t = l.transform; Vector3 p = t.position, f = t.forward; Color c = Colour(l);
            Shader.SetGlobalVector(idPos, new Vector4(p.x, p.y, p.z, l.intensity * headlightScale));
            Shader.SetGlobalVector(idDir, new Vector4(f.x, f.y, f.z, Mathf.Cos(l.spotAngle * 0.5f * Mathf.Deg2Rad)));
            Shader.SetGlobalVector(idCol, new Vector4(c.r, c.g, c.b, l.range));
            return true;
        }

        /// <summary>The light's colour (with colour temperature), scaled so its brightest channel is 1.</summary>
        static Color Colour(Light l)
        {
            Color c = l.color.linear;
            if (l.useColorTemperature) c *= Mathf.CorrelatedColorTemperatureToRGB(l.colorTemperature);
            float m = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
            return m > 0 ? c / m : Color.white;
        }
    }
}
