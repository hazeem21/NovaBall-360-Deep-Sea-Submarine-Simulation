using UnityEngine;

public class HeliRotors : MonoBehaviour
{
    public Transform mainRotor;
    public Transform tailRotor;
    public float mainSpeed = 1500f;   // degrees per second
    public float tailSpeed = 2500f;
    public float spoolTime = 4f;      // seconds to go from 0 to full speed
    public bool startSpooledUp = true;

    float spool;
    bool running;

    void Awake()
    {
        running = startSpooledUp;
        spool = running ? 1f : 0f;
    }

    public void SpoolUp() => running = true;
    public void SpoolDown() => running = false;

    void Update()
    {
        spool = Mathf.MoveTowards(spool, running ? 1f : 0f, Time.deltaTime / Mathf.Max(0.01f, spoolTime));
        if (spool <= 0f) return;

        if (mainRotor) mainRotor.Rotate(Vector3.forward, mainSpeed * spool * Time.deltaTime, Space.Self); // local Z
        if (tailRotor) tailRotor.Rotate(Vector3.up, tailSpeed * spool * Time.deltaTime, Space.Self);      // local Y
    }
}
