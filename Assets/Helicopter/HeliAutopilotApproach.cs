using System;
using System.Collections.Generic;
using UnityEngine;

/// Flies the heli along a route, hovers over the helipad, aligns, then descends vertically.
/// If no waypoints are assigned, a route is generated automatically toward the pad.
public class HeliAutopilotApproach : MonoBehaviour
{
    private enum Phase { Idle, Cruise, Align, Descend, Landed }

    [Header("References")]
    [Tooltip("Child object holding the helicopter model (gets bank/pitch).")]
    [SerializeField] private Transform heliBody;
    [SerializeField] private HelipadLandingTarget landingTarget;
    [Tooltip("Manual flight script (HeliFlight). Disabled while autopilot is active.")]
    [SerializeField] private Behaviour manualControl;
    [SerializeField] private HeliRotors rotors;

    [Header("Route")]
    [Tooltip("Optional manual waypoints. Leave empty to auto-generate a route to the pad.")]
    [SerializeField] private List<Transform> waypoints = new List<Transform>();
    [Tooltip("Auto route: altitude above the pad for the first leg.")]
    [SerializeField] private float cruiseAltitude = 40f;
    [Tooltip("Auto route: how far behind the pad the approach starts.")]
    [SerializeField] private float approachDistance = 120f;
    [Tooltip("Height above the touchdown point where the heli hovers and aligns.")]
    [SerializeField] private float hoverHeight = 8f;

    [Header("Start")]
    [SerializeField] private bool autoStart = false;
    [SerializeField] private KeyCode engageKey = KeyCode.L;

    [Header("Surface Detection")]
    [SerializeField] private float raycastStartHeight = 15f;
    [SerializeField] private float raycastDistance = 40f;

    [Header("Landing Gear")]
    [Tooltip("Measure distance from pivot to lowest point of the model automatically.")]
    [SerializeField] private bool autoMeasureGearHeight = true;
    [Tooltip("Manual extra offset (or the full offset if auto-measure is off).")]
    [SerializeField] private float extraGearOffset = 0f;

    [Header("Flight")]
    [SerializeField] private float cruiseSpeed = 28f;
    [SerializeField] private float approachSpeed = 10f;
    [SerializeField] private float acceleration = 6f;
    [SerializeField] private float turnRate = 40f;          // degrees / second
    [SerializeField] private float verticalSpeed = 6f;
    [SerializeField] private float waypointReachDistance = 3f;

    [Header("Landing")]
    [SerializeField] private float landingDescentSpeed = 3f;
    [SerializeField] private float minDescentSpeed = 0.5f;

    [Header("Attitude")]
    [SerializeField] private float maxBankAngle = 14f;
    [SerializeField] private float maxPitchAngle = 6f;

    public Action OnApproachComplete;
    public bool IsActive => _phase != Phase.Idle && _phase != Phase.Landed;

    private readonly List<Vector3> _path = new List<Vector3>();
    private Phase _phase = Phase.Idle;
    private int _index;
    private float _yaw, _prevYaw, _speed;
    private float _bank, _pitch;
    private float _gearOffset;
    private Quaternion _bodyBaseRot = Quaternion.identity;
    private Vector3 _touchdown;
    private float _padYaw;

    private void Awake()
    {
        if (heliBody != null) _bodyBaseRot = heliBody.localRotation;
        _gearOffset = extraGearOffset;
        if (autoMeasureGearHeight) _gearOffset += MeasureGearHeight();
    }

    private void Start()
    {
        if (autoStart) StartApproach();
    }

    private void Update()
    {
        if (_phase == Phase.Idle && Input.GetKeyDown(engageKey)) StartApproach();
        if (!IsActive) return;

        float dt = Time.deltaTime;
        switch (_phase)
        {
            case Phase.Cruise:  UpdateCruise(dt);  break;
            case Phase.Align:   UpdateAlign(dt);   break;
            case Phase.Descend: UpdateDescend(dt); break;
        }

        float yawRate = dt > Mathf.Epsilon ? Mathf.DeltaAngle(_prevYaw, _yaw) / dt : 0f;
        _prevYaw = _yaw;
        float targetBank = Mathf.Clamp(-yawRate * 0.25f, -maxBankAngle, maxBankAngle);
        float targetPitch = cruiseSpeed > 0f ? Mathf.Clamp01(_speed / cruiseSpeed) * maxPitchAngle : 0f;
        if (_phase == Phase.Descend || _phase == Phase.Landed) { targetBank = 0f; targetPitch = 0f; }
        ApplyAttitude(targetBank, targetPitch, dt);
    }

    // ---------------------------------------------------------------- public API

    public void StartApproach()
    {
        if (landingTarget == null)
        {
            Debug.LogError("HeliAutopilotApproach: no HelipadLandingTarget assigned.", this);
            return;
        }

        if (manualControl != null) manualControl.enabled = false;

        _yaw = _prevYaw = transform.eulerAngles.y;
        _speed = 0f;
        ResolveTouchdown();
        BuildRoute();
        _index = 0;
        _phase = Phase.Cruise;
    }

    // ---------------------------------------------------------------- phases

    private void UpdateCruise(float dt)
    {
        Vector3 pos = transform.position;
        Vector3 target = _path[_index];
        Vector3 to = target - pos;

        if (to.magnitude <= waypointReachDistance)
        {
            _index++;
            if (_index >= _path.Count) _phase = Phase.Align;
            return;
        }

        bool last = _index == _path.Count - 1;
        Vector3 flat = new Vector3(to.x, 0f, to.z);
        float flatDist = flat.magnitude;

        float desiredYaw = flatDist > 0.5f ? Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg : _yaw;
        TurnTo(desiredYaw, dt);

        // Only fly forward as fast as we are pointed at the target (no sideways sliding).
        float align = Mathf.Clamp01(Mathf.Cos(Mathf.DeltaAngle(_yaw, desiredYaw) * Mathf.Deg2Rad));

        float progress = _path.Count > 1 ? (float)_index / (_path.Count - 1) : 1f;
        float desiredSpeed = Mathf.Lerp(cruiseSpeed, approachSpeed, progress);
        if (last) desiredSpeed = Mathf.Min(desiredSpeed, approachSpeed + to.magnitude * 0.3f);

        _speed = Mathf.MoveTowards(_speed, desiredSpeed * align, acceleration * dt);

        pos += transform.forward * Mathf.Min(_speed * dt, flatDist);
        float climb = Mathf.Clamp(Mathf.Abs(to.y) * 0.5f, 0.3f, verticalSpeed);
        pos.y = Mathf.MoveTowards(pos.y, target.y, climb * dt);
        transform.position = pos;
    }

    private void UpdateAlign(float dt)
    {
        Vector3 pos = transform.position;
        Vector3 hover = _touchdown + Vector3.up * hoverHeight;
        Vector3 toFlat = new Vector3(hover.x - pos.x, 0f, hover.z - pos.z);
        float d = toFlat.magnitude;

        TurnTo(_padYaw, dt);

        float desired = Mathf.Min(approachSpeed, d * 0.8f + 0.2f);
        _speed = Mathf.MoveTowards(_speed, desired, acceleration * dt);
        if (d > 0.001f) pos += toFlat / d * Mathf.Min(_speed * dt, d);
        pos.y = Mathf.MoveTowards(pos.y, hover.y, verticalSpeed * dt);
        transform.position = pos;

        if (d < 0.1f && Mathf.Abs(Mathf.DeltaAngle(_yaw, _padYaw)) < 2f && Mathf.Abs(pos.y - hover.y) < 0.2f)
        {
            _speed = 0f;
            _phase = Phase.Descend;
        }
    }

    private void UpdateDescend(float dt)
    {
        Vector3 pos = transform.position;
        float height = pos.y - _touchdown.y;

        // Ease off as we near the deck.
        float vs = Mathf.Clamp(height * 0.6f, minDescentSpeed, landingDescentSpeed);
        pos.x = Mathf.MoveTowards(pos.x, _touchdown.x, 1f * dt);
        pos.z = Mathf.MoveTowards(pos.z, _touchdown.z, 1f * dt);
        pos.y = Mathf.MoveTowards(pos.y, _touchdown.y, vs * dt);
        transform.position = pos;
        TurnTo(_padYaw, dt);

        if (height <= 0.01f)
        {
            transform.position = _touchdown;
            _phase = Phase.Landed;
            if (rotors != null) rotors.SpoolDown();
            OnApproachComplete?.Invoke();
        }
    }

    // ---------------------------------------------------------------- helpers

    private void TurnTo(float yaw, float dt)
    {
        _yaw = Mathf.MoveTowardsAngle(_yaw, yaw, turnRate * dt);
        transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
    }

    private void ApplyAttitude(float targetBank, float targetPitch, float dt)
    {
        if (heliBody == null) return;
        float k = 1f - Mathf.Exp(-5f * dt);
        _bank = Mathf.Lerp(_bank, targetBank, k);
        _pitch = Mathf.Lerp(_pitch, targetPitch, k);
        heliBody.localRotation = Quaternion.Euler(_pitch, 0f, _bank) * _bodyBaseRot;
    }

    private void ResolveTouchdown()
    {
        Vector3 basePos = landingTarget.GetFallbackPoint();
        _padYaw = landingTarget.GetDesiredYaw();

        float surfaceY = basePos.y - landingTarget.SkidClearance;
        Vector3 origin = basePos + Vector3.up * raycastStartHeight;
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, raycastDistance,
            landingTarget.DeckLayers, QueryTriggerInteraction.Ignore);
        Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (RaycastHit h in hits)
        {
            if (h.transform.IsChildOf(transform)) continue; // ignore the heli itself
            surfaceY = h.point.y;
            break;
        }

        _touchdown = new Vector3(basePos.x, surfaceY + landingTarget.SkidClearance + _gearOffset, basePos.z);
    }

    private void BuildRoute()
    {
        _path.Clear();
        foreach (Transform wp in waypoints)
            if (wp != null) _path.Add(wp.position);

        Vector3 fwd = Quaternion.Euler(0f, _padYaw, 0f) * Vector3.forward;
        if (_path.Count == 0)
        {
            _path.Add(_touchdown - fwd * approachDistance + Vector3.up * cruiseAltitude);
            float midAlt = hoverHeight + (cruiseAltitude - hoverHeight) * 0.3f;
            _path.Add(_touchdown - fwd * approachDistance * 0.3f + Vector3.up * midAlt);
        }
        _path.Add(_touchdown + Vector3.up * hoverHeight); // final hover point
    }

    private float MeasureGearHeight()
    {
        bool found = false;
        Bounds b = new Bounds();
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
            if (!found) { b = r.bounds; found = true; }
            else b.Encapsulate(r.bounds);
        }
        return found ? Mathf.Max(0f, transform.position.y - b.min.y) : 0f;
    }
}
