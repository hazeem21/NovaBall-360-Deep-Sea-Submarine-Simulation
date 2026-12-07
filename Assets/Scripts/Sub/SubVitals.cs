using System.Reflection;   // used to read two private numbers (throttle, ballast) from SubmarineLocomotion without editing it
using UnityEngine;         // MonoBehaviour, Transform, Mathf, Header, Tooltip...
using AbyssalGarden;       // Erika's DepthZones (zone names, water temperature, real-depth mapping)

#pragma warning disable 0414   // the read-only Inspector values are written here but only READ by the Inspector, so hide 'never used' warnings

// SubVitals
// ---------
// Works out the submarine's "vital signs" every frame and shows them in the Inspector as READ-ONLY values,
// so we can watch them change in Play mode before building any cockpit UI.
//
// It only READS the other sub scripts (SubmarineController, SubmarineLocomotion, the sonar scripts).
// It never changes how the sub drives, lights up or pings: running out of battery or oxygen does nothing yet.
//
// Put it on the same GameObject as SubmarineController + SubmarineLocomotion ("Orientation Cube").
// Every rate below the "TUNING" line can be changed in the Inspector, even during Play.
[DisallowMultipleComponent]   // one vitals component per sub is enough
public class SubVitals : MonoBehaviour
{
    // =====================================================================================================
    //  LIVE VALUES (read-only in the Inspector, greyed out by the [Vital] attribute at the bottom of this file)
    // =====================================================================================================

    [Header("Status")]
    [Tooltip("Short summary of anything that needs attention, e.g. LOW OXYGEN, HULL DAMAGED. 'All OK' when fine.")]
    [SerializeField, Vital] string status = "Not running (press Play)";

    [Header("Navigation")]
    [Tooltip("Real ocean depth in metres. Same number as the cockpit depth gauge (0 at the surface, ~11,000 at the trench floor).")]
    [SerializeField, Vital] float depthMetres;
    [Tooltip("Which of the five ocean zones the sub is in (Sunlight, Twilight, Midnight, Abyssal, Hadal).")]
    [SerializeField, Vital] string depthZone;
    [Tooltip("Water pressure on the hull in atmospheres: 1 atm of air + 1 atm per ~10 m of sea water.")]
    [SerializeField, Vital] float pressureAtm;
    [Tooltip("Same pressure in bar (1 atm = 1.01325 bar).")]
    [SerializeField, Vital] float pressureBar;
    [Tooltip("Sea water temperature outside the hull, degrees C, from the depth zone table.")]
    [SerializeField, Vital] float waterTempC;
    [Tooltip("Speed through the water in metres per second (from SubmarineLocomotion).")]
    [SerializeField, Vital] float speedMps;
    [Tooltip("Same speed in knots (1 m/s = 1.944 knots).")]
    [SerializeField, Vital] float speedKnots;
    [Tooltip("How fast the depth gauge is changing, metres per minute. Positive = going DOWN, negative = rising.")]
    [SerializeField, Vital] float verticalSpeedMpm;
    [Tooltip("Compass heading in degrees: 0 = world +Z ('north'), 90 = +X ('east').")]
    [SerializeField, Vital] float headingDeg;
    [Tooltip("Nose angle in degrees: positive = nose UP, negative = nose down.")]
    [SerializeField, Vital] float pitchDeg;
    [Tooltip("Roll angle in degrees: positive = rolled to starboard (right wing down), negative = port.")]
    [SerializeField, Vital] float rollDeg;

    [Header("Life support")]
    [Tooltip("Oxygen left in the tank, percent.")]
    [SerializeField, Vital] float oxygenPercent = 100f;
    [Tooltip("Minutes of oxygen left at the current breathing rate.")]
    [SerializeField, Vital] float oxygenMinutesLeft;
    [Tooltip("Carbon dioxide in the cabin air, percent. Normal air 0.04 %, headaches above ~2 %, dangerous above ~5 %.")]
    [SerializeField, Vital] float co2Percent;
    [Tooltip("True while the CO2 scrubbers are running (they need battery power).")]
    [SerializeField, Vital] bool scrubbersOn;

    [Header("Power")]
    [Tooltip("Battery charge left, percent.")]
    [SerializeField, Vital] float batteryPercent = 100f;
    [Tooltip("Total power use right now, in battery-percent per minute.")]
    [SerializeField, Vital] float powerDrawPctPerMin;
    [Tooltip("Minutes of battery left if the power draw stays as it is now.")]
    [SerializeField, Vital] float batteryMinutesLeft;

    [Header("Hull")]
    [Tooltip("Depth compared with the hull's rated depth, percent. Over 100 % the hull is being crushed and loses integrity.")]
    [SerializeField, Vital] float hullStressPercent;
    [Tooltip("Hull condition, percent. 100 = brand new. Drops on collisions and when deeper than the rated depth.")]
    [SerializeField, Vital] float hullIntegrityPercent = 100f;
    [Tooltip("How many times the hull has hit something since Play started.")]
    [SerializeField, Vital] int hullHits;

    [Header("Stealth (what the Megalodon could notice)")]
    [Tooltip("Main headlights on? The Megalodon DOES react to these (MegalodonChase reads SubmarineController.headlightsOn).")]
    [SerializeField, Vital] bool headlightsOn;
    [Tooltip("Floodlights on?")]
    [SerializeField, Vital] bool floodlightsOn;
    [Tooltip("Noise the sub makes, 0 (silent) to 100 (very loud): propeller + flank boost + hull bumps. Display only: the Megalodon does not read this yet.")]
    [SerializeField, Vital] float noiseLevel;
    [Tooltip("Propeller shaft, -1 (full astern) to 1 (full ahead). Above 1 while flank speed is held (up to ~2.56).")]
    [SerializeField, Vital] float throttle;
    [Tooltip("Ballast / vertical thrusters, -1 (full down) to 1 (full up).")]
    [SerializeField, Vital] float ballast;

    // =====================================================================================================
    //  TUNING (normal editable fields)
    // =====================================================================================================

    [Header("TUNING: life support")]
    [Tooltip("How many minutes a FULL oxygen tank lasts.")]
    [SerializeField, Min(0.1f)] float oxygenFullTankMinutes = 30f;
    [Tooltip("How much the crew raises cabin CO2 per minute, in percentage points.")]
    [SerializeField, Min(0f)] float co2RisePerMinute = 0.2f;
    [Tooltip("How much the scrubbers can remove per minute while powered, in percentage points. Bigger than the rise = CO2 stays low.")]
    [SerializeField, Min(0f)] float co2ScrubPerMinute = 0.3f;
    [Tooltip("CO2 percent shown as a warning in Status.")]
    [SerializeField, Min(0f)] float co2WarningPercent = 2f;

    [Header("TUNING: power (battery percent per minute)")]
    [Tooltip("Always-on load: computers, sensors, life support fans.")]
    [SerializeField, Min(0f)] float baseLoadPerMinute = 0.5f;
    [Tooltip("Extra drain at full throttle (1.0). Scales with the throttle, so flank speed (~2.56) costs ~2.5x this.")]
    [SerializeField, Min(0f)] float propellerPerMinuteAtFull = 3f;
    [Tooltip("Extra drain while the main headlights are on.")]
    [SerializeField, Min(0f)] float headlightsPerMinute = 1f;
    [Tooltip("Extra drain while the floodlights are on.")]
    [SerializeField, Min(0f)] float floodlightsPerMinute = 0.5f;
    [Tooltip("Extra drain while the CO2 scrubbers run.")]
    [SerializeField, Min(0f)] float scrubbersPerMinute = 0.3f;
    [Tooltip("One-off cost of each sonar ping, battery percent.")]
    [SerializeField, Min(0f)] float sonarPingCost = 0.2f;

    [Header("TUNING: hull")]
    [Tooltip("Deepest the hull is rated for, metres. The trench floor on the gauge is ~11,000 m.")]
    [SerializeField, Min(1f)] float ratedDepthMetres = 11500f;
    [Tooltip("Integrity lost per minute for every 10 % the sub is BEYOND its rated depth.")]
    [SerializeField, Min(0f)] float crushDamagePerMinutePer10Pct = 5f;
    [Tooltip("Integrity lost per hit, per m/s of impact speed.")]
    [SerializeField, Min(0f)] float impactDamagePerMps = 2f;

    [Header("TUNING: noise")]
    [Tooltip("Speed (m/s) that counts as full propeller noise. Flank top speed is ~16 m/s.")]
    [SerializeField, Min(0.1f)] float loudestSpeed = 16f;
    [Tooltip("Noise (0-100) from the propeller at the loudest speed.")]
    [SerializeField, Range(0f, 100f)] float propellerNoise = 60f;
    [Tooltip("Extra noise while flank speed is held (cavitation, pumps).")]
    [SerializeField, Range(0f, 100f)] float flankNoise = 20f;
    [Tooltip("Noise spike from one hull hit at 1 m/s. Bigger hits are louder.")]
    [SerializeField, Range(0f, 100f)] float impactNoisePerMps = 20f;
    [Tooltip("Seconds for a hull-hit noise spike to fade away.")]
    [SerializeField, Min(0.05f)] float impactNoiseFadeSeconds = 1.5f;

    [Header("TUNING: warnings")]
    [Tooltip("Oxygen, battery or hull percent below this shows a warning in Status.")]
    [SerializeField, Range(0f, 100f)] float lowWarningPercent = 20f;

    // =====================================================================================================
    //  PRIVATE STATE
    // =====================================================================================================

    SubmarineController subController;    // Erika's sub script: depth converter, headlight flags, Impact event
    SubmarineLocomotion locomotion;       // the force-based drive: speed, throttle, ballast
    FieldInfo propLevelField;             // SubmarineLocomotion's private "propLevel" (throttle state)
    FieldInfo ballastLevelField;          // SubmarineLocomotion's private "ballastLevel"
    float lastDepth;                      // depth last frame, for vertical speed
    bool haveLastDepth;                   // false on the first frame (no previous depth yet)
    Vector3 lastPosition;                 // fallback speed if there is no SubmarineLocomotion
    float impactNoise;                    // the fading noise spike from the last hull hit

    // ---- read-only access for other scripts (a future UI can read these) ----
    public float DepthMetres => depthMetres;               // real depth, m
    public float PressureAtm => pressureAtm;               // pressure, atm
    public float SpeedKnots => speedKnots;                 // speed, knots
    public float OxygenPercent => oxygenPercent;           // oxygen, %
    public float BatteryPercent => batteryPercent;         // battery, %
    public float HullIntegrityPercent => hullIntegrityPercent; // hull, %
    public float NoiseLevel => noiseLevel;                 // noise, 0-100

    void Awake()
    {
        subController = GetComponentInParent<SubmarineController>();      // on this object (or a parent)
        locomotion = GetComponentInParent<SubmarineLocomotion>();         // same
        if (locomotion == null) locomotion = GetComponentInChildren<SubmarineLocomotion>(); // or a child

        BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;                 // private instance fields
        propLevelField = typeof(SubmarineLocomotion).GetField("propLevel", flags);           // null if renamed: we then show 0
        ballastLevelField = typeof(SubmarineLocomotion).GetField("ballastLevel", flags);     // same

        lastPosition = transform.position;                                                   // start point for fallback speed
    }

    void OnEnable()
    {
        if (subController == null) subController = GetComponentInParent<SubmarineController>(); // OnEnable can run before Awake finds it on re-enable
        if (subController != null) subController.Impact += OnHullImpact;   // every collision the sub reports
        SubmarineSonar.Pinged += OnSonarPing;                              // Erika's sonar (static event, any sub)
        SubmarineLightAndSonar.OnPing += OnSonarPing;                      // the NovaLoco sonar, if it is in the scene
    }

    void OnDisable()
    {
        if (subController != null) subController.Impact -= OnHullImpact;  // always unsubscribe what we subscribed
        SubmarineSonar.Pinged -= OnSonarPing;
        SubmarineLightAndSonar.OnPing -= OnSonarPing;
    }

    void Update()
    {
        float dt = Time.deltaTime;                 // seconds since last frame
        if (dt <= 0f) return;                      // paused: nothing changes
        float minutes = dt / 60f;                  // all rates are "per minute", so convert once

        UpdateNavigation(dt);                      // depth, pressure, speed, angles
        UpdateStealth(dt);                         // lights, throttle, noise (power uses throttle + lights)
        UpdatePower(minutes);                      // battery
        UpdateLifeSupport(minutes);                // oxygen, CO2 (scrubbers need battery)
        UpdateHull(minutes);                       // stress and crush damage
        status = BuildStatus();                    // one-line summary
    }

    // -----------------------------------------------------------------------------------------------------
    void UpdateNavigation(float dt)
    {
        Vector3 p = transform.position;                                        // where the sub is in the world
        float surfaceY = 0f;                                                   // world y of the sea surface (default)
        if (subController != null && subController.scaleSettings != null)
        {
            surfaceY = subController.scaleSettings.surfaceY;                   // use the scene's own surface height
            depthMetres = subController.scaleSettings.WorldYToDepthMetres(p.y); // EXACTLY what the cockpit gauge shows
        }
        else
        {
            depthMetres = Mathf.Max(0f, DepthZones.RealDepth(p.y));            // fallback: Erika's zone mapping directly
        }

        depthZone = DepthZones.All[DepthZones.IndexAt(p.y - surfaceY)].name;  // zone name for this height
        waterTempC = DepthZones.Temperature(p.y - surfaceY);                  // water temperature from the zone table
        pressureAtm = DepthZones.Pressure(depthMetres);                       // 1 + depth / 10.06
        pressureBar = pressureAtm * 1.01325f;                                 // atm -> bar

        if (locomotion != null) speedMps = locomotion.SpeedMetersPerSecond;   // the drive's own speed
        else speedMps = (p - lastPosition).magnitude / dt;                    // fallback: distance moved / time
        lastPosition = p;                                                     // remember for next frame
        speedKnots = speedMps * 1.94384f;                                     // m/s -> knots

        if (haveLastDepth)
        {
            float rate = (depthMetres - lastDepth) / dt * 60f;                // metres per minute this frame
            verticalSpeedMpm = Mathf.Lerp(verticalSpeedMpm, rate, 1f - Mathf.Exp(-dt * 4f)); // smoothed so it doesn't flicker
        }
        lastDepth = depthMetres;                                              // remember for next frame
        haveLastDepth = true;

        Vector3 fwd = transform.forward;                                      // where the nose points
        headingDeg = Mathf.Repeat(Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg, 360f); // compass angle, 0..360
        pitchDeg = Mathf.Asin(Mathf.Clamp(fwd.y, -1f, 1f)) * Mathf.Rad2Deg;  // nose up = positive
        Vector3 flatRight = Vector3.Cross(Vector3.up, fwd);                   // "level" right-hand direction
        rollDeg = flatRight.sqrMagnitude > 1e-6f                              // undefined when pointing straight up/down
            ? Vector3.SignedAngle(flatRight, transform.right, fwd) * -1f      // starboard-down = positive
            : 0f;
    }

    // -----------------------------------------------------------------------------------------------------
    void UpdateStealth(float dt)
    {
        headlightsOn = subController != null && subController.headlightsOn;   // the flag the Megalodon reads
        floodlightsOn = subController != null && subController.floodLightsOn; // floodlights flag

        throttle = ReadFloat(propLevelField);                                 // private throttle state
        ballast = ReadFloat(ballastLevelField);                               // private ballast state

        bool flank = SubControls.Held(SubControls.Boost);                     // pilot holding flank speed?
        impactNoise *= Mathf.Exp(-dt * 3f / impactNoiseFadeSeconds);          // bump noise fades away

        float speedPart = Mathf.Clamp01(speedMps / loudestSpeed);             // 0..1 of the loudest speed
        noiseLevel = speedPart * speedPart * propellerNoise                   // propeller noise grows with speed squared
                   + (flank && throttle > 1f ? flankNoise : 0f)               // flank only counts once the shaft spins up
                   + impactNoise;                                             // plus any recent bump
        noiseLevel = Mathf.Clamp(noiseLevel, 0f, 100f);                       // keep it on the 0-100 scale
    }

    // -----------------------------------------------------------------------------------------------------
    void UpdatePower(float minutes)
    {
        powerDrawPctPerMin = baseLoadPerMinute                                // always on
                           + propellerPerMinuteAtFull * Mathf.Abs(throttle)   // propeller, ahead or astern
                           + (headlightsOn ? headlightsPerMinute : 0f)        // headlights
                           + (floodlightsOn ? floodlightsPerMinute : 0f)      // floodlights
                           + (scrubbersOn ? scrubbersPerMinute : 0f);         // CO2 scrubbers (state from last frame)

        batteryPercent = Mathf.Max(0f, batteryPercent - powerDrawPctPerMin * minutes); // drain, never below 0
        batteryMinutesLeft = powerDrawPctPerMin > 0f ? batteryPercent / powerDrawPctPerMin : 9999f; // time left at this draw
    }

    // -----------------------------------------------------------------------------------------------------
    void UpdateLifeSupport(float minutes)
    {
        float o2PerMinute = 100f / oxygenFullTankMinutes;                     // % used per minute
        oxygenPercent = Mathf.Max(0f, oxygenPercent - o2PerMinute * minutes); // breathe
        oxygenMinutesLeft = oxygenPercent / o2PerMinute;                      // time left

        scrubbersOn = batteryPercent > 0f;                                    // scrubbers stop when the battery is flat
        co2Percent += co2RisePerMinute * minutes;                             // crew breathes CO2 out
        if (scrubbersOn) co2Percent -= co2ScrubPerMinute * minutes;           // scrubbers take it out
        co2Percent = Mathf.Clamp(co2Percent, 0.04f, 100f);                    // can't go below normal air
    }

    // -----------------------------------------------------------------------------------------------------
    void UpdateHull(float minutes)
    {
        hullStressPercent = depthMetres / ratedDepthMetres * 100f;            // how hard the sea is squeezing, vs rating
        float over = hullStressPercent - 100f;                                // percent beyond the rating
        if (over > 0f)
            hullIntegrityPercent -= crushDamagePerMinutePer10Pct * (over / 10f) * minutes; // the deeper past it, the faster
        hullIntegrityPercent = Mathf.Clamp(hullIntegrityPercent, 0f, 100f);   // keep 0-100
    }

    // Called by SubmarineController.Impact (SubmarineLocomotion reports every hull hit there).
    void OnHullImpact(float impactSpeed)
    {
        hullHits++;                                                           // count it
        hullIntegrityPercent = Mathf.Max(0f, hullIntegrityPercent - impactDamagePerMps * impactSpeed); // dent the hull
        impactNoise = Mathf.Max(impactNoise, impactNoisePerMps * impactSpeed); // loud bang (fades in UpdateStealth)
    }

    // Called by either sonar script on every ping (position, range). Pings cost power but make no "noise" (they don't alert the Meg).
    void OnSonarPing(Vector3 origin, float range)
    {
        batteryPercent = Mathf.Max(0f, batteryPercent - sonarPingCost);       // one-off battery cost
    }

    // Reads a private float through reflection; 0 if the field isn't there.
    float ReadFloat(FieldInfo field)
    {
        if (field == null || locomotion == null) return 0f;                   // nothing to read
        return (float)field.GetValue(locomotion);                             // boxed float -> float
    }

    // Builds the Status line from whatever is low.
    string BuildStatus()
    {
        string s = "";                                                        // start empty
        if (oxygenPercent <= 0f) s += "OXYGEN EMPTY  ";
        else if (oxygenPercent < lowWarningPercent) s += "LOW OXYGEN  ";
        if (co2Percent >= co2WarningPercent) s += "HIGH CO2  ";
        if (batteryPercent <= 0f) s += "BATTERY FLAT  ";
        else if (batteryPercent < lowWarningPercent) s += "LOW BATTERY  ";
        if (hullStressPercent > 100f) s += "BEYOND RATED DEPTH  ";
        if (hullIntegrityPercent <= 0f) s += "HULL BREACHED  ";
        else if (hullIntegrityPercent < lowWarningPercent) s += "HULL DAMAGED  ";
        return s.Length == 0 ? "All OK" : s.Trim();                           // nothing wrong -> All OK
    }

    // Right-click the component header > "Refill all" to top everything back up while testing.
    [ContextMenu("Refill all")]
    void RefillAll()
    {
        oxygenPercent = 100f;          // full tank
        batteryPercent = 100f;         // full charge
        co2Percent = 0.04f;            // fresh air
        hullIntegrityPercent = 100f;   // brand-new hull
        hullHits = 0;                  // forget the bumps
    }
}

// =========================================================================================================
//  [Vital] = show a field in the Inspector but greyed out, so it can be watched but not typed into.
// =========================================================================================================
public class VitalAttribute : PropertyAttribute { }   // marker only, the drawer below does the work

#if UNITY_EDITOR   // the drawer is Editor-only code; it is left out of the .exe build
[UnityEditor.CustomPropertyDrawer(typeof(VitalAttribute))]
public class VitalDrawer : UnityEditor.PropertyDrawer
{
    public override float GetPropertyHeight(UnityEditor.SerializedProperty property, GUIContent label)
        => UnityEditor.EditorGUI.GetPropertyHeight(property, label, true);   // same height as a normal field

    public override void OnGUI(Rect position, UnityEditor.SerializedProperty property, GUIContent label)
    {
        using (new UnityEditor.EditorGUI.DisabledScope(true))                // greyed out = read-only
            UnityEditor.EditorGUI.PropertyField(position, property, label, true); // draw it normally
    }
}
#endif
