using UnityEngine;

public class HelipadLandingTarget : MonoBehaviour
{
    [Header("Landing Configuration")]
    [Tooltip("Optional exact spot on the pad. Leave empty to use this object's position.")]
    [SerializeField] private Transform touchdownPoint;

    [Tooltip("Layers that count as valid helipad deck/surface geometry.")]
    [SerializeField] private LayerMask deckLayers = ~0;

    [Tooltip("Extra vertical offset above the detected deck surface.")]
    [SerializeField] private float skidClearance = 0f;

    public LayerMask DeckLayers => deckLayers;
    public float SkidClearance => skidClearance;

    public void Configure(Transform point, float clearance)
    {
        touchdownPoint = point;
        skidClearance = clearance;
    }

    public Vector3 GetFallbackPoint()
    {
        Vector3 basePos = touchdownPoint != null ? touchdownPoint.position : transform.position;
        return basePos + Vector3.up * skidClearance;
    }

    public float GetDesiredYaw()
    {
        return touchdownPoint != null ? touchdownPoint.eulerAngles.y : transform.eulerAngles.y;
    }

    private void OnDrawGizmos()
    {
        Vector3 center = GetFallbackPoint();
        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(center, 0.6f);
        Quaternion q = Quaternion.Euler(0f, GetDesiredYaw(), 0f);
        Gizmos.DrawLine(center, center + q * Vector3.forward * 4f);
    }
}
