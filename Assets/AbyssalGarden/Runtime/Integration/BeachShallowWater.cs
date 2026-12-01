// The look of the water in the tropical bay. It sits on "Beach_ShallowWater" (made by Abyssal Garden > Build Tropical Beach).
// There is still ONE ocean: this only tints the existing water. Under water, the Abyssal fog turns turquoise and clearer
// as you swim into the bay; from above, AbyssalURPMatch gives the URP ocean surface this colour where the water is
// shallow, so the shallows over the white sand read turquoise and fade into deep blue further out.
using UnityEngine;

namespace AbyssalGarden
{
    [ExecuteAlways]
    [AddComponentMenu("Abyssal Garden/Beach Shallow Water")]
    public class BeachShallowWater : MonoBehaviour
    {
        [Tooltip("Colour of the shallow tropical water (turquoise).")]
        public Color turquoise = new Color(.10f, .70f, .78f);
        [Tooltip("How strongly the bay's water is tinted (0 = like the rest of the sea).")]
        [Range(0f, 1f)] public float strength = 1f;
        [Tooltip("How clear the bay's water is compared with the open sea (lower = see further).")]
        [Range(0.2f, 1f)] public float clarity = 0.6f;

        void OnEnable() => Apply();
        void OnValidate() => Apply();
        void OnDisable() => OceanAtmosphere.TropicalStrength = 0f;

        void Apply()
        {
            OceanAtmosphere.TropicalColour = turquoise;
            OceanAtmosphere.TropicalStrength = strength;
            OceanAtmosphere.TropicalClarity = clarity;
        }
    }
}
