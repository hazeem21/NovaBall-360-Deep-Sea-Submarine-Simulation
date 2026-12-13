using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// Runs the intro: fly the helicopter (HeliFlight, or the autopilot flies it) -> come down onto the Mana One pad ->
/// fade into the submarine hanging on the crane claw -> press R to open the claw and drop into the sea -> dive.
/// Optional: skip the helicopter part and go straight to the crane claw (button and / or F9, see "Skip helicopter").
///
/// SONAR: the (unchanged) SubmarineSonar component is switched OFF while you are in the helicopter / hanging on the
/// crane / dropping, and switched ON when the dive starts. A disabled component does not ping, so no sonar code
/// needs to be touched.
public class GameFlowManager : MonoBehaviour
{
    public enum Stage { FlyingHelicopter, SwitchingToSub, HangingOnCrane, Dropping, Diving }

    const string IntroSeenKey = "GameFlow_IntroSeen";

    [Header("Player")]
    [Tooltip("XR Origin (VR)")] public Transform player;
    public Transform heliSeat;
    public Transform subSeat;
    [Tooltip("The player's size in the world, whatever the seat's parent is scaled to. 1 = a real person: animals " +
             "look their true size (the submarine is scaled x4, so its cabin feels roomy). Lower = you are smaller, " +
             "so EVERYTHING around you looks bigger: 0.5 = twice as big, 0.25 = matches the x4 submarine (the cabin " +
             "feels normal, and animals look 4x bigger). In VR this changes your eye height and eye spacing.")]
    [Range(0.1f, 2f)] public float playerSize = 1f;

    [Header("Helicopter (HeliFlight + HeliRotors)")]
    public HeliFlight heliFlight;
    public HeliRotors heliRotors;
    [Tooltip("Stops the helicopter going through Mana One. Found on the helicopter automatically if empty.")]
    public HeliCollision heliCollision;
    [Tooltip("Empty object in the middle of the helipad, sitting on the deck surface.")]
    public Transform landingSpot;
    [Tooltip("How close (sideways) to the landing spot counts as 'over the pad'.")]
    public float padRadius = 10f;
    [Tooltip("Distance from the Helicopter object's pivot down to the bottom of its skids.")]
    public float skidHeight = 0f;
    [Tooltip("When the skids get this close to the deck, the helicopter settles and lands.")]
    public float touchdownHeight = 1f;
    [Tooltip("Seconds for the rotors to slow down after landing.")]
    public float rotorSpinDown = 4f;

    [Header("Autopilot (HeliAutopilotApproach)")]
    [Tooltip("Ticked: the autopilot flies the helicopter to the pad and lands it by itself (good for VR). " +
             "Unticked: you fly it yourself with the keys.")]
    public bool useAutopilot = true;
    [Tooltip("The HeliAutopilotApproach on the helicopter. Leave its own 'Auto Start' unticked: this starts it.")]
    public HeliAutopilotApproach autopilot;
    [Tooltip("Seconds of hovering at the start (to look around) before the autopilot flies off.")]
    public float autopilotStartDelay = 3f;
    [Tooltip("Ticked: move the stick, pedals or movement keys and YOU fly (same controls as the submarine). " +
             "The autopilot key (L) gives it back to the autopilot.")]
    public bool pilotCanTakeOver = true;
    public Key autopilotKey = Key.L;

    [Header("Skip helicopter (straight to the crane claw)")]
    [Tooltip("Master switch. Unticked: the player can never skip (no button, no F9).")]
    public bool allowSkip = true;
    [Tooltip("Ticked: skipping only becomes possible after the intro has been played through once on this PC, " +
             "so a first-time player always sees it. Untick while you are testing.")]
    public bool onlyAfterFirstPlay = true;
    [Tooltip("Ticked: show the clickable 'Skip helicopter' button in the desktop window. " +
             "Unticked: no button (F9 still works when skipping is allowed).")]
    public bool showSkipButton = true;
    [Tooltip("Keyboard shortcut to skip.")]
    public Key skipKey = Key.F9;

    [Header("Submarine + crane")]
    [Tooltip("Submarine_Rig")] public Transform submarine;
    [Tooltip("The SubmarineController on Submarine_Rig")] public SubmarineController subController;
    [Tooltip("The SubmarineSonar on Submarine_Rig. Found automatically if empty. " +
             "It is switched off until the dive starts, so it does not ping on the crane.")]
    public SubmarineSonar sonar;
    [Tooltip("The CraneClaw on ManaOne_CraneClaw")] public CraneClaw claw;
    [Tooltip("Other scripts that MOVE the submarine (e.g. the Orientation Cube's SubmarineLocomotion and Rotator). " +
             "They are switched off while it hangs on the claw, and on when it hits the water.")]
    public Behaviour[] subMovementScripts;
    [Tooltip("Ticked: the submarine drops onto the real sea surface (found automatically). " +
             "Unticked: it drops to 'Sea Level Y' below.")]
    public bool autoSeaLevel = true;
    public float seaLevelY = 0f;

    [Header("The drop (after R)")]
    [Tooltip("Seconds after the claw starts opening before the submarine slips out.")]
    public float slipOutDelay = 0.35f;
    [Tooltip("How far the nose tips down while falling (degrees).")]
    public float fallNoseDown = 8f;
    [Tooltip("How deep the hit carries it under the surface before it bobs back up (m, roughly).")]
    public float plungeDepth = 6f;
    [Tooltip("Seconds for the bobbing to die down after the splash.")]
    public float settleTime = 4f;
    [Tooltip("How hard the splash shakes the submarine (degrees).")]
    public float splashShake = 3f;

    [Header("Extras")]
    public ScreenFader fader;
    [Tooltip("Ocean_Audio_Manager. Leave empty to find it automatically.")]
    public OceanAudioManager oceanAudio;
    [Tooltip("Seconds after landing (while the landing radio talks) before fading into the submarine. " +
             "The radio then fades out; it doesn't have to finish.")]
    public float secondsBeforeSubmarine = 4f;
    [Tooltip("Tick to start straight in the submarine on the crane (for testing).")]
    public bool skipHelicopter = false;

    [Header("Cockpit systems (hull / battery / oxygen panels)")]
    [Tooltip("Found automatically if empty. They are frozen until the dive starts, and refilled / repaired on 'Return to crane'.")]
    public HullIntegrityPanel hullPanel;
    public PowerPanel powerPanel;
    public LifeSupportPanel lifeSupportPanel;

    [Header("Restart (reload the whole simulator)")]
    [Tooltip("Show a 'Restart' button in the desktop window (top right).")]
    public bool showRestartButton = true;
    [Tooltip("Keyboard shortcut to restart.")]
    public Key restartKey = Key.F5;
    [Tooltip("Ticked: the button / key asks 'Are you sure?' first, so it can't happen by accident.")]
    public bool confirmRestart = true;
    [Tooltip("Ticked: after a restart go straight to the crane claw (only once skipping is allowed, " +
             "see 'Skip helicopter'). Unticked: the full intro plays again.")]
    public bool restartSkipsHelicopter = false;

    [Header("Debug (just watch it)")]
    public Stage stage;
    [Tooltip("Ticked: shows 'Autopilot: ...' at the bottom-left while in the helicopter. Use it in test builds, untick for release.")]
    public bool showAutopilotStatus = false;

    Rigidbody subBody;
    bool subWasKinematic;
    Vector3 craneLocalPos;
    Quaternion craneLocalRot;

    [Tooltip("Seconds the 'Return to crane' button must be held, so it can't happen by accident.")]
    public float resetHoldSeconds = 1.5f;
    float resetHeld;   // how long it has been held so far (s)
    bool autopilotLanded;
    bool skipping;
    bool tookOver;
    Vector3 lastHeliPos;
    float heliSpeed;

    // Survives the scene reload: tells the NEW GameFlowManager to start on the crane.
    static bool startAtCrane;
    bool restarting;       // true once a restart is running, so nothing else happens
    GUIStyle smallButton, smallBox;   // created once, inside OnGUI (GUI.skin only exists there)
    string restartLabel, skipLabel;   // built once: OnGUI runs several times per frame, building strings there makes garbage
    bool askRestart;       // true while the 'Are you sure?' box is showing

    bool UsingAutopilot => useAutopilot && autopilot != null;

    // True when the player is allowed to skip right now (setting + first-play rule).
    public bool SkipAvailable =>
        allowSkip && (!onlyAfterFirstPlay || PlayerPrefs.GetInt(IntroSeenKey, 0) == 1);

    void Awake()
    {
        if (startAtCrane) { skipHelicopter = true; startAtCrane = false; }   // set by RestartSimulation
        Time.timeScale = 1f;
        // Set the sound stage before the audio manager starts, so no ocean sound leaks into the helicopter
        if (!oceanAudio) oceanAudio = FindFirstObjectByType<OceanAudioManager>();
        SetAudio(skipHelicopter ? OceanAudioManager.AudioMode.OnCrane : OceanAudioManager.AudioMode.Helicopter);

        // Sonar off from the very first frame (helicopter + crane): a disabled component never pings.
        if (!sonar && subController) sonar = subController.GetComponent<SubmarineSonar>();
        if (!sonar && submarine) sonar = submarine.GetComponent<SubmarineSonar>();
        SetSonar(false);
        SetSystemsRunning(false);   // battery / oxygen / hull do not count down on the helicopter or crane
    }

    void FindSystems()
    {
        if (!hullPanel) hullPanel = FindFirstObjectByType<HullIntegrityPanel>();
        if (!powerPanel) powerPanel = FindFirstObjectByType<PowerPanel>();
        if (!lifeSupportPanel) lifeSupportPanel = FindFirstObjectByType<LifeSupportPanel>();
    }

    // Freeze / start the battery, oxygen and hull simulations (frozen on the helicopter and the crane).
    void SetSystemsRunning(bool on)
    {
        FindSystems();
        if (hullPanel) hullPanel.SimPaused = !on;
        if (powerPanel) powerPanel.SimPaused = !on;
        if (lifeSupportPanel) lifeSupportPanel.SimPaused = !on;
    }

    // Hull repaired, battery charged, oxygen tanks full.
    void ResetSystems()
    {
        FindSystems();
        if (hullPanel) hullPanel.Repair();
        if (powerPanel) powerPanel.Recharge();
        if (lifeSupportPanel) lifeSupportPanel.Refill();
    }

    void SetAudio(OceanAudioManager.AudioMode mode)
    {
        if (oceanAudio) oceanAudio.SetMode(mode);
    }

    // Switch the submarine's sonar on or off (the sonar script itself is not changed).
    void SetSonar(bool on)
    {
        if (sonar) sonar.enabled = on;
    }

    void Start()
    {
        if (!heliCollision) heliCollision = heliFlight.GetComponent<HeliCollision>();
        restartLabel = "Restart (" + restartKey + ")";
        skipLabel = "Skip helicopter (" + skipKey + ")";
        if (useAutopilot && !autopilot)
            Debug.LogWarning("[GameFlowManager] 'Use Autopilot' is ticked but no HeliAutopilotApproach is assigned: the helicopter will be flown by hand.");
        if (!skipHelicopter && !landingSpot)
            Debug.LogWarning("[GameFlowManager] No Landing Spot assigned: the helicopter intro cannot detect the landing.");
        subBody = submarine.GetComponent<Rigidbody>();
        subWasKinematic = subBody.isKinematic;

        // Hang the submarine on the claw and turn off its driving
        submarine.SetParent(claw.transform, true);
        craneLocalPos = submarine.localPosition;
        craneLocalRot = submarine.localRotation;
        subBody.isKinematic = true;
        subController.enabled = false;
        SetSonar(false);   // again, in case something switched it back on after Awake
        SetSystemsRunning(false);   // again, in case the panels were created after Awake
        // The Orientation Cube's own movement: found by itself if you left the list empty.
        if (subMovementScripts == null || subMovementScripts.Length == 0)
        {
            var found = new System.Collections.Generic.List<Behaviour>();
            var loco = submarine.GetComponent<SubmarineLocomotion>();
            var rot = submarine.GetComponent<Rotator>();
            if (loco) found.Add(loco);
            if (rot) found.Add(rot);
            subMovementScripts = found.ToArray();
        }
        SetMovementScripts(false);

        if (skipHelicopter)
        {
            heliFlight.enabled = false;
            if (autopilot) autopilot.enabled = false;
            SitIn(subSeat);
            stage = Stage.HangingOnCrane;
        }
        else
        {
            SitIn(heliSeat);
            stage = Stage.FlyingHelicopter;
            if (UsingAutopilot)
            {
                heliFlight.enabled = false;   // the autopilot flies; the keys do nothing
                autopilot.OnApproachComplete += OnAutopilotLanded;
                StartCoroutine(StartAutopilot());
            }
            else
            {
                heliFlight.enabled = true;
                if (autopilot) autopilot.enabled = false;   // you fly: L doesn't start the autopilot either
            }
        }
    }

    void Update()
    {
        ApplyPlayerSize();   // so you can try different Player Sizes while playing
        if (restarting) return;   // the scene is about to reload: ignore everything else

        // Landed: the autopilot says so, or the skids are just above the pad (the same check for both ways of flying,
        // so the intro also carries on if the deck stops the autopilot a little above its own touchdown point).
        if (stage == Stage.FlyingHelicopter && (autopilotLanded || IsTouchingDown()))
            StartCoroutine(LandAndSwitchToSubmarine());

        var kb = Keyboard.current;
        if (kb != null && kb[restartKey].wasPressedThisFrame)
        {
            // First press asks (if confirmation is on), a second press confirms.
            if (!confirmRestart || askRestart) RestartSimulation();
            else askRestart = true;
        }
        if (kb != null && askRestart && kb[Key.Escape].wasPressedThisFrame) askRestart = false;
        if (kb != null && kb[skipKey].wasPressedThisFrame) SkipToCrane();
        if (stage == Stage.FlyingHelicopter) CheckTakeOver(kb);
        // Release key comes from the controls list (R by default, rebindable in F10 like every other button).
        if (stage == Stage.HangingOnCrane && SubControls.Pressed(SubControls.Release))
            StartCoroutine(ReleaseSubmarine());
        // RESET TO CRANE: count up while the button is held, start over when it is let go.
        if (SubControls.Held(SubControls.ReturnToCrane)) resetHeld += Time.deltaTime;
        else resetHeld = 0f;
        if (resetHeld >= resetHoldSeconds) { resetHeld = 0f; ResetToCrane(); }
    }

    // ================================================================== you or the autopilot
    void CheckTakeOver(Keyboard kb)
    {
        if (!pilotCanTakeOver || !autopilot || !heliFlight) return;
        Vector3 moved = heliFlight.transform.position - lastHeliPos;
        lastHeliPos = heliFlight.transform.position;
        if (Time.deltaTime > 0f) heliSpeed = Vector3.Dot(moved, heliFlight.transform.forward) / Time.deltaTime;

        if (useAutopilot && Time.timeSinceLevelLoad > 1f && PilotMoves())
        {
            useAutopilot = false;                   // also stops StartAutopilot below
            tookOver = true;
            autopilot.enabled = false;
            heliFlight.enabled = true;
            heliFlight.SetSpeed(heliSpeed);
        }
        else if (tookOver && !useAutopilot && kb != null && kb[autopilotKey].wasPressedThisFrame)
        {
            useAutopilot = true;
            heliFlight.enabled = false;
            autopilot.enabled = true;
            autopilot.StartApproach();
        }
    }

    // The throttle levers don't count: they rest anywhere, so they would take over by themselves.
    static bool PilotMoves()
    {
        const float firm = 0.4f;
        return Mathf.Abs(SubControls.Axis(SubControls.ForwardBack)) > firm || Mathf.Abs(SubControls.Axis(SubControls.Pitch)) > firm
            || Mathf.Abs(SubControls.Axis(SubControls.Roll)) > firm || Mathf.Abs(SubControls.Axis(SubControls.Yaw)) > firm
            || Mathf.Abs(SubControls.Axis(SubControls.Heave)) > firm || Mathf.Abs(SubControls.Axis(SubControls.Sway)) > firm;
    }

    IEnumerator StartAutopilot()
    {
        yield return new WaitForSeconds(autopilotStartDelay);
        if (stage == Stage.FlyingHelicopter && useAutopilot && autopilot && !autopilot.IsActive) autopilot.StartApproach();
    }

    void OnAutopilotLanded() => autopilotLanded = true;

    void OnDestroy()
    {
        if (autopilot) autopilot.OnApproachComplete -= OnAutopilotLanded;
    }

    bool IsTouchingDown()
    {
        if (!landingSpot) return false;
        Vector3 heli = heliFlight.transform.position;
        Vector3 pad = landingSpot.position;
        float sideways = Vector2.Distance(new Vector2(heli.x, heli.z), new Vector2(pad.x, pad.z));
        if (sideways >= padRadius) return false;

        if (heliCollision)   // knows where the skids really are, and when it is resting on the deck
            return heliCollision.Grounded || heliCollision.BottomY - pad.y <= touchdownHeight;

        float skidsAboveDeck = heli.y - skidHeight - pad.y;
        return skidsAboveDeck <= touchdownHeight;
    }

    IEnumerator LandAndSwitchToSubmarine()
    {
        stage = Stage.SwitchingToSub;

        // Stop flying (you or the autopilot) and settle the skids onto the deck
        heliFlight.enabled = false;
        if (autopilot) autopilot.enabled = false;
        Transform heli = heliFlight.transform;
        Vector3 from = heli.position;
        float skidOffset = heliCollision ? from.y - heliCollision.BottomY : skidHeight;
        Vector3 to = new Vector3(from.x, landingSpot.position.y + skidOffset, from.z);
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.75f)
        {
            heli.position = Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t));
            yield return null;
        }
        heli.position = to;
        StartCoroutine(SpinDownRotors());
        SetAudio(OceanAudioManager.AudioMode.HelicopterLanded);   // rotor sound winds down
        if (oceanAudio) oceanAudio.PlayLandingTalk();             // radio talk after touchdown

        yield return new WaitForSeconds(secondsBeforeSubmarine);
        if (fader) yield return fader.FadeTo(1f);   // fade to black
        SitIn(subSeat);
        SetAudio(OceanAudioManager.AudioMode.OnCrane);            // waves + crane machinery
        yield return new WaitForSeconds(0.5f);
        if (fader) yield return fader.FadeTo(0f);   // fade back in
        stage = Stage.HangingOnCrane;
        MarkIntroSeen();                            // from now on this player may skip it
    }

    // ================================================================== skip helicopter
    // Jumps straight to the submarine hanging on the crane claw, with the same fade as the normal switch.
    // Does nothing unless skipping is allowed (see "Skip helicopter" in the Inspector).
    public void SkipToCrane()
    {
        if (skipping || !SkipAvailable) return;
        if (stage != Stage.FlyingHelicopter && stage != Stage.SwitchingToSub) return;
        skipping = true;
        StopAllCoroutines();                        // autopilot start, landing, rotor spin-down
        StartCoroutine(SkipRoutine());
    }

    IEnumerator SkipRoutine()
    {
        stage = Stage.SwitchingToSub;               // also stops the landing check in Update
        heliFlight.enabled = false;
        if (autopilot) autopilot.enabled = false;

        if (fader) yield return fader.FadeTo(1f);
        SitIn(subSeat);
        SetAudio(OceanAudioManager.AudioMode.OnCrane);
        yield return new WaitForSeconds(0.5f);
        if (fader) yield return fader.FadeTo(0f);
        stage = Stage.HangingOnCrane;
    }

    static void MarkIntroSeen()
    {
        PlayerPrefs.SetInt(IntroSeenKey, 1);
        PlayerPrefs.Save();
    }

    // Right-click the component header in the Inspector: makes the next run behave like a first-time player.
    [ContextMenu("Forget that the intro was played (lock skip again)")]
    void ForgetIntroSeen()
    {
        PlayerPrefs.DeleteKey(IntroSeenKey);
        PlayerPrefs.Save();
        Debug.Log("[GameFlowManager] Intro marked as not played yet: skipping is locked until it is played through once.");
    }

    // ================================================================== restart
    // Reloads the scene: everything (helicopter, sub, claw, creatures, hull, audio, timers...) starts fresh,
    // exactly like closing and reopening the app, but without leaving it.
    public void RestartSimulation()
    {
        if (restarting) return;
        restarting = true;
        askRestart = false;
        startAtCrane = restartSkipsHelicopter && SkipAvailable;
        StopAllCoroutines();
        StartCoroutine(RestartRoutine());
    }

    IEnumerator RestartRoutine()
    {
        Time.timeScale = 1f;                        // in case a pause menu ever freezes time
        if (fader) yield return fader.FadeTo(1f);   // fade to black first
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    // The clickable buttons, in the desktop window only (not inside the VR headset).
    void OnGUI()
    {
        if (restarting) return;
        if (UnityEngine.XR.XRSettings.isDeviceActive) return;   // IMGUI is not seen in the headset: don't pay for it in VR
        float scale = Mathf.Max(1f, Screen.height / 1080f);
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        float right = Screen.width / scale;         // window width in GUI units

        // Autopilot status (bottom left), for test builds
        if (showAutopilotStatus && stage == Stage.FlyingHelicopter)
        {
            string st = !autopilot ? "MISSING (not assigned)" : !useAutopilot ? "OFF (you fly)" : autopilot.IsActive ? "FLYING" : "waiting to start";
            GUI.Label(new Rect(20, Screen.height / scale - 40, 500, 30), "Autopilot: " + st);
        }

        // Skip helicopter (top left)
        if (showSkipButton && !skipping && stage == Stage.FlyingHelicopter && SkipAvailable)
            if (GUI.Button(new Rect(20, 20, 260, 40), skipLabel)) SkipToCrane();

        // Progress while the 'Return to crane' button is held
        if (resetHeld > 0.05f && (stage == Stage.Dropping || stage == Stage.Diving))
            GUI.Box(new Rect(20, 70, 260, 30), "Returning to crane... " + Mathf.RoundToInt(100f * resetHeld / resetHoldSeconds) + "%");

        // Restart: a small strip in the very top-right corner (y = 2), above the F10 Controls window, so it never
        // covers that window's own buttons (Bindings / Input monitor / Return to crane / Close).
        if (!showRestartButton) return;
        if (smallButton == null)
        {
            smallButton = new GUIStyle(GUI.skin.button) { fontSize = 12 };
            smallBox = new GUIStyle(GUI.skin.box) { fontSize = 12 };
        }
        GUI.color = new Color(1f, 1f, 1f, 0.8f);
        if (!askRestart)
        {
            if (GUI.Button(new Rect(right - 154f, 2f, 150f, 22f), restartLabel, smallButton))
            {
                if (confirmRestart) askRestart = true; else RestartSimulation();
            }
        }
        else
        {
            float x0 = right - 214f;
            GUI.Box(new Rect(x0, 2f, 110f, 22f), "Restart game?", smallBox);
            if (GUI.Button(new Rect(x0 + 112f, 2f, 48f, 22f), "Yes", smallButton)) RestartSimulation();
            if (GUI.Button(new Rect(x0 + 162f, 2f, 48f, 22f), "No", smallButton)) askRestart = false;
        }
        GUI.color = Color.white;
    }

    // ================================================================== crane drop
    IEnumerator SpinDownRotors()
    {
        if (!heliRotors) yield break;
        float main = heliRotors.mainSpeed, tail = heliRotors.tailSpeed;
        for (float k = 1f; k > 0f; k -= Time.deltaTime / rotorSpinDown)
        {
            heliRotors.mainSpeed = main * k;
            heliRotors.tailSpeed = tail * k;
            yield return null;
        }
        heliRotors.enabled = false;
    }

    IEnumerator ReleaseSubmarine()
    {

        stage = Stage.Dropping;
        if (oceanAudio) oceanAudio.PlayClawRelease();
        SetAudio(OceanAudioManager.AudioMode.Ocean);              // crane sound fades, ocean sounds take over
        StartCoroutine(claw.Open());                // the fingers open...
        yield return new WaitForSeconds(slipOutDelay);   // ...and the submarine slips out part-way
        submarine.SetParent(null, true);            // let go of the claw
        yield return FallAndSplash();

        subBody.isKinematic = subWasKinematic;
        subController.enabled = true;               // the normal submarine controls take over
        SetMovementScripts(true);                   // and the submarine's own movement scripts, if it has any
        SetSonar(true);                             // the sonar starts working now that you are diving
        SetSystemsRunning(true);                    // battery, oxygen and hull start counting now
        stage = Stage.Diving;
    }

    // ================================================================== reset to crane
    // RESET TO CRANE: the "load" button. Puts the sub back on the claw, exactly where it hung
    // at the start (the spot saved in Start), ready to be dropped again with R.
    bool resetting;   // true while a reset is running, so pressing twice does nothing

    public void ResetToCrane()
    {
        // Only once the sub has left the claw (dropping or diving), and never twice at once.
        if (resetting || (stage != Stage.Dropping && stage != Stage.Diving)) return;
        resetting = true;
        StopAllCoroutines();          // stop a fall/splash that may still be running
        StartCoroutine(ResetRoutine());
    }

    IEnumerator ResetRoutine()
    {
        // 1. Fade to black, so the player doesn't see the sub jump.
        if (fader) yield return fader.FadeTo(1f);

        // 2. Take the controls away and stop the sub dead.
        SetMovementScripts(false);
        subController.enabled = false;
        SetSonar(false);   // sonar off again while it hangs on the claw (switched back on by ReleaseSubmarine)
        SetSystemsRunning(false);   // freeze battery / oxygen / hull again (started by ReleaseSubmarine)
        var loco = submarine.GetComponent<SubmarineLocomotion>();
        if (loco) loco.SlowTo(0f, float.MaxValue);   // brake to 0 m/s in one go

        // 3. Hook it back on the claw, in the saved spot ("load").
        submarine.SetParent(claw.transform, true);
        submarine.localPosition = craneLocalPos;
        submarine.localRotation = craneLocalRot;
        subBody.isKinematic = true;                  // physics off again, so it hangs

        // 4. The claw fingers close around it again.
        yield return claw.Close();

        // 5. Fresh start: the Megalodon forgets the hunt and swims home, and the hull is repaired.
        foreach (var meg in FindObjectsByType<MegalodonChase>(FindObjectsSortMode.None))
        {
            meg.ResetChase();   // stop hunting, back to roaming
            meg.GoHome();       // swim home and leave us alone for a while
        }
        var hull = FindFirstObjectByType<HullIntegrity>();
        if (hull) hull.Repair();                      // back to 100 %
        ResetSystems();                               // hull panel repaired, battery charged, oxygen refilled

        // 6. Player in the sub seat, crane sounds back on, and R drops it again (see Update).
        SitIn(subSeat);
        SetAudio(OceanAudioManager.AudioMode.OnCrane);
        stage = Stage.HangingOnCrane;

        // 7. Fade back in.
        yield return new WaitForSeconds(0.5f);
        if (fader) yield return fader.FadeTo(0f);
        resetting = false;
    }

    // A real drop: gravity (with a little air drag), the nose tipping down, a hit on the water, a plunge under the
    // surface and bobbing back up to floating height - instead of sliding down at a steady pace.
    IEnumerator FallAndSplash()
    {
        Quaternion level = submarine.rotation;
        float rollSide = Random.value < 0.5f ? -1f : 1f;
        float v = 0f;                       // vertical speed (m/s, + = up)
        float fallTime = 0f;

        // 1. Falling through the air.
        while (submarine.position.y > SurfaceY(submarine.position))
        {
            float dt = Time.deltaTime;
            v += (-9.81f + 0.004f * v * v) * dt;             // gravity minus a little air drag
            submarine.position += Vector3.up * (v * dt);
            fallTime += dt;
            float tip = Mathf.Clamp01(fallTime / 1.2f);
            submarine.rotation = level * Quaternion.Euler(fallNoseDown * tip, 0f, rollSide * 2f * Mathf.Sin(fallTime * 3f) * tip);
            yield return null;
        }

        // 2. Splash: the water brakes it hard, it plunges under, then floats back up and bobs.
        float floatY = SurfaceY(submarine.position) - (subController ? subController.minDepthBelowSurface : 0f);
        // A damped spring towards floating height, tuned so the plunge goes about 'plungeDepth' under.
        v *= 0.55f;                                          // the hit itself takes a lot of speed away
        float omega = Mathf.Max(0.5f, Mathf.Abs(v) / Mathf.Max(0.5f, plungeDepth) * 0.6f);
        float damping = 2f * 0.45f * omega;                  // a bit under critical: one or two bobs
        Quaternion entry = submarine.rotation;
        for (float t = 0f; t < settleTime; t += Time.deltaTime)
        {
            float dt = Time.deltaTime;
            float y = submarine.position.y;
            v += (omega * omega * (floatY - y) - damping * v) * dt;
            submarine.position += Vector3.up * (v * dt);
            float k = t / settleTime;
            float shake = splashShake * Mathf.Exp(-6f * t);   // a sharp jolt that dies away
            Quaternion jolt = Quaternion.Euler(shake * Mathf.Sin(t * 37f), 0f, shake * Mathf.Sin(t * 29f + 1f));
            submarine.rotation = Quaternion.Slerp(entry, level, Mathf.SmoothStep(0f, 1f, k)) * jolt;
            yield return null;
        }
        submarine.rotation = level;
    }

    public float SurfaceY(Vector3 p)
    {
        if (!autoSeaLevel) return seaLevelY;
        URPOcean ocean = URPOcean.Instance;
        if (ocean != null && ocean.isActiveAndEnabled) return ocean.GetWaterHeight(p.x, p.z);
        return OceanVizWorld.SurfaceY;                       // the Abyssal sea surface
    }

    void SetMovementScripts(bool on)
    {
        if (subMovementScripts == null) return;
        foreach (Behaviour b in subMovementScripts) if (b) b.enabled = on;
    }

    void SitIn(Transform seat)
    {
        player.SetParent(seat, false);
        player.localPosition = Vector3.zero;
        player.localRotation = Quaternion.identity;
        ApplyPlayerSize();
    }

    // The player's world size = Player Size, whatever the seat's parents are scaled to
    // (the helicopter is scaled x3, the submarine x4).
    void ApplyPlayerSize()
    {
        Transform parent = player.parent;
        Vector3 s = parent ? parent.lossyScale : Vector3.one;
        Vector3 wanted = new Vector3(playerSize / s.x, playerSize / s.y, playerSize / s.z);
        if ((player.localScale - wanted).sqrMagnitude > 1e-8f) player.localScale = wanted;
    }
}