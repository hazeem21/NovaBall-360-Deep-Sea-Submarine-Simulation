// Keeps the tropical bay's sand from burying something that stands on the seabed (a research platform, a wreck...).
// Put it on the object: within Radius of it the bay's seabed is kept no higher than the object's own height
// (plus Floor Offset), sloping back up to the normal sand over another Radius. Read when the world is built (press Play).
// With no Seabed Clearing in the scene, the ManaOne research platform gets one automatically.
using UnityEngine;

namespace AbyssalGarden
{
    [AddComponentMenu("Abyssal Garden/Seabed Clearing")]
    public class SeabedClearing : MonoBehaviour
    {
        public const string PlatformName = "ManaOne_Marine_Research_Centre";
        public const float DefaultRadius = 90f;

        [Tooltip("Metres around this object where the seabed is kept down at its foot (it slopes back up over the same distance again).")]
        public float radius = DefaultRadius;
        [Tooltip("Metres above (+) or below (-) this object's position for the seabed floor here.")]
        public float floorOffset = 0f;

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, .8f, .3f, .8f);
            var p = transform.position + Vector3.up * floorOffset;
            for (int r = 1; r <= 2; r++)
            {
                Vector3 prev = p + new Vector3(radius * r, 0, 0);
                for (int i = 1; i <= 48; i++)
                {
                    float a = i / 48f * Mathf.PI * 2;
                    var q = p + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * radius * r;
                    Gizmos.DrawLine(prev, q); prev = q;
                }
            }
        }
    }
}
