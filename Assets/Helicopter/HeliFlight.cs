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
    Quaternion baseRot;
    float pitch, roll;

    void Start()
    {
        yaw = transform.eulerAngles.y;
        if (visual) baseRot = visual.localRotation;   // keeps your fixed orientation
    }

    void Update()
    {
        float climb = (Input.GetKey(KeyCode.Space) ? 1 : 0) - (Input.GetKey(KeyCode.LeftShift) ? 1 : 0);
        float fwd = Input.GetAxis("Vertical");
        float turn = Input.GetAxis("Horizontal");

        yaw += turn * turnSpeed * Time.deltaTime;
        transform.rotation = Quaternion.Euler(0, yaw, 0);             // root only turns left/right
        transform.position += Vector3.up * climb * climbSpeed * Time.deltaTime;
        transform.position += transform.forward * fwd * moveSpeed * Time.deltaTime;

        // tilt only the visual child
        pitch = Mathf.Lerp(pitch, fwd * tiltAmount, tiltSmooth * Time.deltaTime);
        roll = Mathf.Lerp(roll, -turn * tiltAmount, tiltSmooth * Time.deltaTime);
        if (visual) visual.localRotation = Quaternion.Euler(pitch, 0, roll) * baseRot;
    }
}