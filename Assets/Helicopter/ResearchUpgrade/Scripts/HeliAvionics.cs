using UnityEngine;

/// <summary>
/// The research helicopter's "flight computer": works out the numbers every cockpit screen shows
/// (attitude, heading, altitude, speed, rotor and engine readings, fuel, route to Mana One) from how the helicopter
/// actually moves, so the instruments respond to HeliFlight and the autopilot. Engines and fuel are a simple
/// believable model driven by the real rotor speed and flight state.
/// Sits on the "ResearchUpgrade" object; every HeliDisplay below it reads from here.
/// </summary>
[ExecuteAlways]
[DefaultExecutionOrder(150)]   // after HeliFlight / HeliCollision / the autopilot have moved the helicopter
public class HeliAvionics : MonoBehaviour
{
    [Header("Links (found automatically if empty)")]
    [Tooltip("The Helicopter object (the one with HeliFlight). Its movement drives speed, altitude and heading.")]
    public Transform helicopter;
    [Tooltip("The helicopter's HeliRotors. Its main rotor's real spin gives the rotor (NR) reading.")]
    public HeliRotors rotors;
    [Tooltip("Where the route on the navigation screen goes: the Mana One landing spot. Taken from GameFlowManager if empty.")]
    public Transform destination;
    public string destinationName = "MANA ONE";

    [Header("World")]
    [Tooltip("World height of the sea surface. Altitude is measured from here.")]
    public float seaLevelY = 0f;
    [Tooltip("Real metres per world unit, for the read-outs (1 = the world is real size).")]
    public float metresPerUnit = 1f;

    [Header("Fuel")]
    public float fuelCapacityKg = 560f;
    [Tooltip("Fuel on board when the game starts.")]
    public float startFuelKg = 430f;
    [Tooltip("Below this the low-fuel caution lights up.")]
    public float lowFuelKg = 70f;

    [Header("Mission (shown on the research mission screen)")]
    public string missionName = "DEEP OCEAN EXPEDITION 01";
    public string diveSite = "ABYSSAL PLAIN - SITE A";
    public float diveDepthM = 4000f;
    public float seaTempC = 17.5f;
    public string seaState = "SEA STATE 3";
    public float windDirection = 240f, windKt = 12f;

    // ---- read by the displays
    public float PitchDeg { get; private set; }
    public float RollDeg { get; private set; }
    public float HeadingDeg { get; private set; }
    public float AltitudeFt { get; private set; }
    public float RadarAltFt { get; private set; }
    public float AirspeedKt { get; private set; }
    public float GroundSpeedKt { get; private set; }
    public float VerticalSpeedFpm { get; private set; }
    public float RotorPct { get; private set; }
    public float[] TorquePct { get; } = new float[2];
    public float[] TotC { get; } = new float[2];
    public float[] N1Pct { get; } = new float[2];
    public float FuelKg { get; private set; }
    public float FuelFlowKgH { get; private set; }
    public bool HasDestination => destination != null;
    public float DestDistanceNm { get; private set; }
    public float DestBearingDeg { get; private set; }
    public float DestEtaMin { get; private set; }
    public float MissionTime { get; private set; }
    public bool LowFuel => FuelKg < lowFuelKg;
    /// <summary>True when something needs the pilot's attention (lights the master caution).</summary>
    public bool MasterCaution => LowFuel || (Application.isPlaying && RotorPct > 5f && RotorPct < 90f && !rotorWindingDown);

    Vector3 lastPos;
    Vector3 velocity;
    bool havePos;
    Quaternion lastRotor;
    float baseRotorSpeed, rotorSpeedSmoothed;
    bool rotorWindingDown;
    readonly RaycastHit[] hits = new RaycastHit[8];

    void OnEnable()
    {
        FindLinks();
        FuelKg = Mathf.Min(startFuelKg, fuelCapacityKg);
        havePos = false;
        if (rotors) baseRotorSpeed = Mathf.Max(1f, rotors.mainSpeed);
        if (rotors && rotors.mainRotor) lastRotor = rotors.mainRotor.localRotation;
        rotorSpeedSmoothed = rotors && rotors.startSpooledUp ? baseRotorSpeed : 0f;
        Tick(0f);
    }

    void FindLinks()
    {
        if (!helicopter)
        {
            var flight = GetComponentInParent<HeliFlight>();
            helicopter = flight ? flight.transform : transform.root;
        }
        if (!rotors && helicopter) rotors = helicopter.GetComponentInChildren<HeliRotors>();
        if (!destination)
        {
            var flow = FindFirstObjectByType<GameFlowManager>();
            if (flow) destination = flow.landingSpot;
        }
    }

    void LateUpdate() => Tick(Application.isPlaying ? Time.deltaTime : 0f);

    /// <summary>Recomputes the numbers now (used by the editor preview).</summary>
    public void Refresh() { FindLinks(); Tick(0f); }

    void Tick(float dt)
    {
        if (!helicopter) return;
        Transform frame = transform;   // the cockpit frame: Z = nose, Y = roof, tilts with the helicopter model

        // attitude and heading
        Vector3 f = frame.forward, r = frame.right, u = frame.up;
        PitchDeg = Mathf.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg;
        RollDeg = Mathf.Atan2(-r.y, u.y) * Mathf.Rad2Deg;
        HeadingDeg = Mathf.Repeat(Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg, 360f);

        // motion
        Vector3 pos = helicopter.position;
        if (dt > 0f)
        {
            if (havePos) velocity = Vector3.Lerp(velocity, (pos - lastPos) / dt, 1f - Mathf.Exp(-4f * dt));
            lastPos = pos; havePos = true;
            MissionTime += dt;
        }
        float mps = metresPerUnit;
        Vector3 horiz = new Vector3(velocity.x, 0f, velocity.z);
        GroundSpeedKt = horiz.magnitude * mps * 1.943844f;
        // airspeed = ground speed into the wind (a light breeze, so it moves a little differently)
        Vector3 wind = Quaternion.Euler(0f, windDirection + 180f, 0f) * Vector3.forward * (windKt / 1.943844f);
        AirspeedKt = (horiz * mps - wind).magnitude * 1.943844f * (GroundSpeedKt < 1f ? 0f : 1f);
        VerticalSpeedFpm = velocity.y * mps * 196.85f;
        AltitudeFt = (pos.y - seaLevelY) * mps * 3.28084f;

        RadarAltFt = 2500f;
        int n = Physics.RaycastNonAlloc(pos + Vector3.up * 0.5f, Vector3.down, hits, 2000f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        for (int i = 0; i < n; i++)
            if (!hits[i].transform.IsChildOf(helicopter) && hits[i].distance < best) best = hits[i].distance;
        if (best < float.MaxValue) RadarAltFt = Mathf.Max(0f, (best - 0.5f) * mps * 3.28084f);
        else RadarAltFt = Mathf.Max(0f, AltitudeFt);

        // rotor: measured from how fast the main rotor really turns
        float nrTarget = 100f;
        if (Application.isPlaying && rotors && rotors.mainRotor)
        {
            Quaternion now = rotors.mainRotor.localRotation;
            if (dt > 0f)
            {
                float deg = Quaternion.Angle(lastRotor, now);          // < 180 per frame at normal frame rates
                float speed = rotors.enabled ? deg / dt : 0f;
                rotorSpeedSmoothed = Mathf.Lerp(rotorSpeedSmoothed, speed, 1f - Mathf.Exp(-3f * dt));
            }
            lastRotor = now;
            rotorWindingDown = !rotors.enabled || rotors.mainSpeed < baseRotorSpeed * 0.95f;
            nrTarget = Mathf.Clamp(rotorSpeedSmoothed / baseRotorSpeed * 100f, 0f, 110f);
        }
        RotorPct = nrTarget;

        // engines: power follows climb and forward speed
        float run = Mathf.Clamp01(RotorPct / 100f);
        float demand = Mathf.Clamp01(0.45f + 0.25f * Mathf.Clamp(VerticalSpeedFpm / 1000f, -0.6f, 1f) + 0.2f * Mathf.Clamp01(AirspeedKt / 140f));
        for (int e = 0; e < 2; e++)
        {
            float trim = e == 0 ? 0f : 1.2f;
            float tq = run * (demand * 100f + trim);
            TorquePct[e] = Approach(TorquePct[e], tq, dt, 2f);
            TotC[e] = Approach(TotC[e], run > 0.02f ? 380f + 4.2f * TorquePct[e] + trim * 3f : 60f, dt, 0.8f);
            N1Pct[e] = Approach(N1Pct[e], run * (62f + 0.33f * TorquePct[e] + trim * 0.3f), dt, 1.5f);
        }
        FuelFlowKgH = run * (2f * (60f + 1.1f * (TorquePct[0] + TorquePct[1]) * 0.5f));
        FuelKg = Mathf.Max(0f, FuelKg - FuelFlowKgH / 3600f * dt);

        // route
        if (destination)
        {
            Vector3 d = destination.position - pos; d.y = 0f;
            DestDistanceNm = d.magnitude * mps / 1852f;
            DestBearingDeg = Mathf.Repeat(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 360f);
            DestEtaMin = GroundSpeedKt > 5f ? DestDistanceNm / GroundSpeedKt * 60f : -1f;
        }
    }

    static float Approach(float cur, float target, float dt, float rate) =>
        dt <= 0f ? target : Mathf.Lerp(cur, target, 1f - Mathf.Exp(-rate * dt));
}
