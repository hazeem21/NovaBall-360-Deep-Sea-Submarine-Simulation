using UnityEngine;

public class HeliFlight : MonoBehaviour
{
    public Transform visual;          // the helicopter model (child)
    public float climbSpeed = 5f;
    public float moveSpeed = 15f;
    public float turnSpeed = 60f;
    public float tiltAmount = 12f;
    public float tiltSmooth = 4f;

    float yaw;
    Quaternion baseRot = Quaternion.identity;
    float pitch, roll;

    void Awake()
    {
        if (visual) baseRot = visual.localRotation;   // keeps your fixed orientation
    }

    void OnEnable()
    {
        // Re-sync when control is handed back from the autopilot.
        yaw = transform.eulerAngles.y;
        pitch = roll = 0f;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        float climb = (Input.GetKey(KeyCode.Space) ? 1 : 0) - (Input.GetKey(KeyCode.LeftShift) ? 1 : 0);
        float fwd = Input.GetAxis("Vertical");
        float turn = Input.GetAxis("Horizontal");

        yaw += turn * turnSpeed * dt;
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        transform.position += Vector3.up * (climb * climbSpeed * dt);
        transform.position += transform.forward * (fwd * moveSpeed * dt);

        float k = 1f - Mathf.Exp(-tiltSmooth * dt);
        pitch = Mathf.Lerp(pitch, fwd * tiltAmount, k);
        roll = Mathf.Lerp(roll, -turn * tiltAmount, k);
        if (visual) visual.localRotation = Quaternion.Euler(pitch, 0f, roll) * baseRot;
    }
}
