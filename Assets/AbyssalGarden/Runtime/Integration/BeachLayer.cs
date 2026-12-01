// Controls the underwater dressing of the tropical bay (Layout.BeachHeight): the coral reef or the seagrass meadows.
// It sits on "Beach_Underwater_Coral" / "Beach_Underwater_Plants" (made by Abyssal Garden > Build Tropical Beach).
// The coral, sponges, seagrass and rocks themselves are drawn by the Abyssal world's GPU-instanced layers, so they
// get the same caustics, sun rays and water as the rest of the sea; this only says how much of each to grow.
// Read once when the world is built (when you press Play).
using UnityEngine;

namespace AbyssalGarden
{
    [AddComponentMenu("Abyssal Garden/Beach Layer")]
    public class BeachLayer : MonoBehaviour
    {
        public enum Kind { Coral, Plants }

        [Tooltip("Coral = the coral reef, sponges and rocks near the shore. Plants = the seagrass meadows on the sand.")]
        public Kind kind = Kind.Coral;
        [Tooltip("How much of it grows (1 = normal, 0 = none, 2 = twice as dense). Switching this object off also means none.")]
        [Range(0f, 3f)] public float density = 1f;

        /// <summary>The density set for this kind, 1 if there is no such object in the open scenes, 0 if it is switched off.</summary>
        public static float DensityOf(Kind kind)
        {
            foreach (var l in FindObjectsByType<BeachLayer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (l.kind == kind) return l.isActiveAndEnabled ? Mathf.Max(0f, l.density) : 0f;
            return 1f;
        }
    }
}
