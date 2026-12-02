// The size of the whole Abyssal Garden world. Lives in Assets/AbyssalGarden/Resources/AbyssalWorldSettings.asset,
// so every script can read it at any time, even before the environment scene has finished loading.
using UnityEngine;

namespace AbyssalGarden
{
    [CreateAssetMenu(fileName = "AbyssalWorldSettings", menuName = "Abyssal Garden/World Settings")]
    public class AbyssalWorldSettings : ScriptableObject
    {
        [Tooltip("Makes the WHOLE world bigger: rock, canyons, the Blue Hole, plants, coral, the glowing creatures and the depth.\n" +
                 "1 = original size (about 680 x 400 m, 575 m deep). 2 = twice as big in every direction.\n" +
                 "The submarine and the OceanViz fish keep their real size, so the world feels bigger around them.\n" +
                 "After changing it: run Tools > OceanViz Fish > Add All Fish To Open Scene again, so the fish are placed in the new world.")]
        [Range(1f, 10f)] public float worldScale = 1f;

        [Tooltip("Read-only: where the Abyssal World object stands (the garden's centre). Copied here automatically when you move it, " +
                 "so scripts in the main scene (fish placement, depth gauges) know where the garden is before its scene loads.")]
        public Vector3 worldOrigin = Vector3.zero;

        void OnValidate() { Layout.RefreshScale(); Layout.Origin = worldOrigin; }
    }
}
