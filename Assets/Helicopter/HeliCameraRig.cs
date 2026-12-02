using UnityEngine;

/// Switches between first-person (passenger) and third-person camera.
public class HeliCameraRig : MonoBehaviour
{
    [SerializeField] private Camera fppCamera;
    [SerializeField] private Camera tppCamera;
    [SerializeField] private PassengerFreeLook freeLook;   // the one on the FPP camera
    [SerializeField] private KeyCode switchKey = KeyCode.V;
    [SerializeField] private bool startInFpp = true;

    private bool _fpp;

    private void Start()
    {
        SetView(startInFpp);
    }

    private void Update()
    {
        if (Input.GetKeyDown(switchKey)) SetView(!_fpp);
    }

    public void SetView(bool fpp)
    {
        _fpp = fpp;
        if (fppCamera != null) fppCamera.gameObject.SetActive(fpp);
        if (tppCamera != null) tppCamera.gameObject.SetActive(!fpp);

        // Mouse look (and cursor lock) only in first person.
        if (freeLook != null) freeLook.enabled = fpp;
    }
}
