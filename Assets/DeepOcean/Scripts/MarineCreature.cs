using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Marks a spawned sea creature and makes it behave physically next to the submarine.
///
///   - The submarine is MUCH heavier than a fish, so it never gets stuck on one: the creature's colliders
///     are ignored by the submarine's physics, and the creature is PUSHED ASIDE out of the hull instead
///     (with a little drift, like being shoved by the bow wave). Big animals are pushed less.
///   - The colliders stay solid, so the SONAR still detects the creature.
///
/// Added automatically by MarineLifeSpawner to the object that moves – you don't need to attach it yourself.
/// </summary>
public class MarineCreature : MonoBehaviour
{
    [Tooltip("The submarine (Submarine_Rig). Filled in by the spawner.")]
    public Transform submarine;
    [Tooltip("Roughly how long the animal is (m). Filled in by the spawner.")]
    public float bodyLength = 1f;
    [Tooltip("Animals shorter than this (m) are shoved aside easily; longer ones only just get out of the way.")]
    public float smallAnimalLength = 4f;

    static readonly HashSet<Collider> creatureColliders = new HashSet<Collider>();

    /// <summary>True if this collider belongs to a sea creature (so the submarine and the navigation ignore it as an obstacle).</summary>
    public static bool IsCreature(Collider c) => c != null && creatureColliders.Contains(c);

    Collider[] myColliders = new Collider[0];
    Collider[] hullColliders = new Collider[0];
    Rigidbody subBody;
    Vector3 pushVelocity;
    bool ignoresSet;

    void OnEnable()
    {
        myColliders = GetComponentsInChildren<Collider>();
        foreach (Collider c in myColliders) creatureColliders.Add(c);
        ignoresSet = false;
    }

    void OnDisable()
    {
        foreach (Collider c in myColliders) creatureColliders.Remove(c);
    }

    void SetUpSubmarine()
    {
        if (submarine == null) return;
        var hull = new List<Collider>();
        foreach (Collider c in submarine.GetComponentsInChildren<Collider>())
            if (c.enabled && !c.isTrigger) hull.Add(c);
        hullColliders = hull.ToArray();
        subBody = submarine.GetComponentInParent<Rigidbody>();

        // The submarine's physics never collides with the creature (so it can't get stuck on it).
        foreach (Collider h in hullColliders)
            foreach (Collider m in myColliders)
                if (m != null) Physics.IgnoreCollision(h, m, true);
        ignoresSet = true;
    }

    void LateUpdate()
    {
        if (submarine == null) return;
        if (!ignoresSet) SetUpSubmarine();
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        // Inside the hull? Push the creature straight out of it.
        Vector3 push = Vector3.zero;
        foreach (Collider mine in myColliders)
        {
            if (mine == null || !mine.enabled || mine.isTrigger) continue;
            foreach (Collider hull in hullColliders)
            {
                if (hull == null) continue;
                if (Physics.ComputePenetration(mine, mine.transform.position, mine.transform.rotation,
                                               hull, hull.transform.position, hull.transform.rotation,
                                               out Vector3 dir, out float dist))
                {
                    push += dir * dist;
                }
            }
        }

        // Small fish get shoved away with some of the submarine's speed; big ones just slide out of the way.
        float small01 = Mathf.Clamp01(1f - (bodyLength - 1f) / Mathf.Max(0.1f, smallAnimalLength));
        if (push.sqrMagnitude > 0f)
        {
            transform.position += push * 1.05f;
            Vector3 subVelocity = subBody != null ? subBody.linearVelocity : Vector3.zero;
            Vector3 shove = push.normalized * (1.5f + subVelocity.magnitude * 0.6f);
            pushVelocity = Vector3.Lerp(pushVelocity, shove, small01);
        }

        // The shove fades out over about a second (water drag).
        if (pushVelocity.sqrMagnitude > 0.0001f)
        {
            transform.position += pushVelocity * dt;
            pushVelocity *= Mathf.Exp(-2.5f * dt);
        }
    }
}
