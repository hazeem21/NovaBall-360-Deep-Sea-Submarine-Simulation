using System;
using AbyssalGarden;
using UnityEngine;

/// <summary>
/// The dashboard's LIVE data, read from the real simulation (nothing here is made up):
///   depth, zone, pressure and water temperature (the world's own depth zones, AbyssalGarden.DepthZones),
///   speed, vertical speed, heading, pitch, roll and position (the submarine's real movement - works with the NOVA
///   ball's SubmarineLocomotion, which moves the transform directly), headlights / floodlights / brightness
///   (SubmarineController), collisions (SubmarineController.Impact) and sonar pings (SubmarineSonar).
/// Every panel reads from here, so the numbers are worked out once, a few times per second (not every frame).
/// Put it on the dashboard root (the builder tool does this).
/// </summary>
[DefaultExecutionOrder(-40)]
public class CockpitTelemetry : MonoBehaviour
{
    public static CockpitTelemetry Instance { get; private set; }

    [Tooltip("The submarine. Empty = found by itself (the object with SubmarineController).")]
    public SubmarineController submarine;
    [Tooltip("How often the numbers are measured (seconds).")]
    public float sampleInterval = 0.1f;
    [Tooltip("Deepest the submarine is built for (m, real ocean depth). Used by the depth and hull panels.")]
    public float maxOperatingDepth = 11000f;

    // ---- live values (read-only)
    public float Depth { get; private set; }               // real ocean metres (the world's depth gauge)
    public float VerticalSpeed { get; private set; }       // real m/s, + = going up
    public float Speed { get; private set; }               // m/s through the water (scene metres)
    public float ForwardSpeed { get; private set; }        // + ahead, - astern
    public float Heading { get; private set; }             // degrees, 0 = north (+Z), 90 = east (+X)
    public float Pitch { get; private set; }               // degrees, + = nose up
    public float Roll { get; private set; }
    public Vector3 Position { get; private set; }          // scene position
    public Vector3 Velocity { get; private set; }
    public int ZoneIndex { get; private set; }
    public string ZoneName { get; private set; } = "";
    public string ZoneScientific { get; private set; } = "";
    public float PressureBar { get; private set; }         // absolute, bar
    public float WaterTemperature { get; private set; }    // degrees C, from the world's depth zones
    public bool Underwater { get; private set; }
    public bool HeadlightsOn => submarine != null && submarine.headlightsOn;
    public bool FloodLightsOn => submarine != null && submarine.floodLightsOn;
    public float Brightness => submarine != null ? submarine.headlightBrightness : 0f;
    public float LastPingTime { get; private set; } = -999f;
    public float MissionTime => Time.time - startTime;

    /// <summary>A collision: impact speed (m/s) and the direction the submarine was moving (local space).</summary>
    public event Action<float, Vector3> Impact;

    Vector3 lastPos;
    float lastDepth, lastSample, startTime;
    bool haveLast;
    SubmarineSonar sonar;

    void Awake()
    {
        Instance = this;
        startTime = Time.time;
    }

    void OnEnable()
    {
        SubmarineSonar.Pinged += OnPing;
        Hook();
    }

    void OnDisable()
    {
        SubmarineSonar.Pinged -= OnPing;
        if (submarine != null) submarine.Impact -= OnImpact;
        if (Instance == this) Instance = null;
    }

    void Hook()
    {
        if (submarine == null) submarine = FindFirstObjectByType<SubmarineController>();
        if (submarine == null) return;
        submarine.Impact -= OnImpact;
        submarine.Impact += OnImpact;
        sonar = submarine.GetComponent<SubmarineSonar>();
    }

    void OnPing(Vector3 origin, float range) => LastPingTime = Time.time;

    void OnImpact(float speed)
    {
        Vector3 dir = submarine != null ? submarine.transform.InverseTransformDirection(Velocity) : Vector3.forward;
        Impact?.Invoke(Mathf.Abs(speed), dir);
    }

    void Update()
    {
        if (submarine == null) { Hook(); if (submarine == null) return; }
        if (Time.time - lastSample < sampleInterval) return;
        float dt = Time.time - lastSample;
        lastSample = Time.time;

        Transform t = submarine.transform;
        Vector3 p = t.position;
        Position = p;

        // real movement (the transform is moved directly by the NOVA ball's locomotion, so measure it)
        if (haveLast && dt > 0f)
        {
            Vector3 v = (p - lastPos) / dt;
            if (v.magnitude > 300f) v = Vector3.zero;   // a teleport (the intro), not movement
            Velocity = Vector3.Lerp(Velocity, v, 0.5f);
        }
        Speed = Velocity.magnitude;
        ForwardSpeed = Vector3.Dot(Velocity, t.forward);

        Vector3 flat = Vector3.ProjectOnPlane(t.forward, Vector3.up);
        if (flat.sqrMagnitude > 1e-4f) Heading = Mathf.Repeat(Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg, 360f);
        Pitch = Mathf.Asin(Mathf.Clamp(t.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
        Roll = -Mathf.Asin(Mathf.Clamp(t.right.y, -1f, 1f)) * Mathf.Rad2Deg;

        // depth, zone, pressure, temperature: the world's own depth gauge
        float depth = Mathf.Max(0f, DepthZones.RealDepth(p.y));
        if (haveLast && dt > 0f) VerticalSpeed = Mathf.Lerp(VerticalSpeed, (lastDepth - depth) / dt, 0.4f);
        Depth = depth;
        Underwater = p.y < Layout.Origin.y;
        ZoneIndex = DepthZones.IndexAt(p.y);
        ZoneName = DepthZones.All[ZoneIndex].name;
        ZoneScientific = DepthZones.All[ZoneIndex].scientific;
        PressureBar = Underwater ? DepthZones.Pressure(depth) * 1.01325f : 1.01325f;
        WaterTemperature = DepthZones.Temperature(p.y);

        lastPos = p; lastDepth = depth; haveLast = true;
    }

    /// <summary>Knots from m/s.</summary>
    public static float Knots(float metresPerSecond) => metresPerSecond * 1.943844f;
}
