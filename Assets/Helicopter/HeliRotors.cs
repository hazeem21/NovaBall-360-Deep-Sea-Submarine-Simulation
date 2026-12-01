using UnityEngine;

public class HeliRotors : MonoBehaviour
{
    public Transform mainRotor;
    public Transform tailRotor;
    public float mainSpeed = 1500f;   // degrees per second
    public float tailSpeed = 2500f;

    void Update()
    {
        mainRotor.Rotate(Vector3.forward, mainSpeed * Time.deltaTime, Space.Self);  // local Z
        tailRotor.Rotate(Vector3.up, tailSpeed * Time.deltaTime, Space.Self);  // local Y
    }
}