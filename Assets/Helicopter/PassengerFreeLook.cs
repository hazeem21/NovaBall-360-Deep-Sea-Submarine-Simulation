using UnityEngine;

public class PassengerFreeLook : MonoBehaviour
{
    [Header("Look Settings")]
    [Tooltip("Mouse delta is already per-frame, so no Time.deltaTime. ~2 is a normal feel.")]
    [SerializeField] private float sensitivityX = 2f;
    [SerializeField] private float sensitivityY = 2f;
    [SerializeField] private float minPitch = -70f;
    [SerializeField] private float maxPitch = 75f;
    [SerializeField] private bool lockCursorDuringIntro = true;

    [Header("Input Axes")]
    [SerializeField] private string horizontalAxis = "Mouse X";
    [SerializeField] private string verticalAxis = "Mouse Y";

    private float _yaw;
    private float _pitch;

    private void OnEnable()
    {
        Vector3 angles = transform.localEulerAngles;
        _yaw = angles.y;
        _pitch = Mathf.DeltaAngle(0f, angles.x);

        if (lockCursorDuringIntro)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void OnDisable()
    {
        if (lockCursorDuringIntro)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    private void Update()
    {
        _yaw += Input.GetAxis(horizontalAxis) * sensitivityX;
        _pitch = Mathf.Clamp(_pitch - Input.GetAxis(verticalAxis) * sensitivityY, minPitch, maxPitch);

        // Local rotation relative to the seat anchor so heli motion never fights the player's look.
        transform.localRotation = Quaternion.Euler(_pitch, _yaw, 0f);
    }
}
