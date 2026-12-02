using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

/// Runs the intro: fly the helicopter (HeliFlight) -> come down onto the Mana One pad ->
/// fade into the submarine hanging on the crane claw -> press R to open the claw and drop into the sea -> dive.
public class GameFlowManager : MonoBehaviour
{
    public enum Stage { FlyingHelicopter, SwitchingToSub, HangingOnCrane, Dropping, Diving }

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

    [Header("Submarine + crane")]
    [Tooltip("Submarine_Rig")] public Transform submarine;
    [Tooltip("The SubmarineController on Submarine_Rig")] public SubmarineController subController;
    [Tooltip("The CraneClaw on ManaOne_CraneClaw")] public CraneClaw claw;
    public float seaLevelY = 0f;

    [Header("Extras")]
    public ScreenFader fader;
    [Tooltip("Ocean_Audio_Manager. Leave empty to find it automatically.")]
    public OceanAudioManager oceanAudio;
    [Tooltip("Seconds after landing (while the landing radio talks) before fading into the submarine. " +
             "The radio then fades out; it doesn't have to finish.")]
    public float secondsBeforeSubmarine = 4f;
    [Tooltip("Tick to start straight in the submarine on the crane (for testing).")]
    public bool skipHelicopter = false;

    [Header("Debug (just watch it)")]
    public Stage stage;

    Rigidbody subBody;
    bool subWasKinematic;

    void Awake()
    {
        // Set the sound stage before the audio manager starts, so no ocean sound leaks into the helicopter
        if (!oceanAudio) oceanAudio = FindFirstObjectByType<OceanAudioManager>();
        SetAudio(skipHelicopter ? OceanAudioManager.AudioMode.OnCrane : OceanAudioManager.AudioMode.Helicopter);
    }

    void SetAudio(OceanAudioManager.AudioMode mode)
    {
        if (oceanAudio) oceanAudio.SetMode(mode);
    }

    void Start()
    {
        if (!heliCollision) heliCollision = heliFlight.GetComponent<HeliCollision>();
        subBody = submarine.GetComponent<Rigidbody>();
        subWasKinematic = subBody.isKinematic;

        // Hang the submarine on the claw and turn off its driving
        submarine.SetParent(claw.transform, true);
        subBody.isKinematic = true;
        subController.enabled = false;

        if (skipHelicopter)
        {
            heliFlight.enabled = false;
            SitIn(subSeat);
            stage = Stage.HangingOnCrane;
        }
        else
        {
            heliFlight.enabled = true;
            SitIn(heliSeat);
            stage = Stage.FlyingHelicopter;
        }
    }

    void Update()
    {
        ApplyPlayerSize();   // so you can try different Player Sizes while playing

        if (stage == Stage.FlyingHelicopter && IsTouchingDown())
            StartCoroutine(LandAndSwitchToSubmarine());

        var kb = Keyboard.current;
        if (stage == Stage.HangingOnCrane && kb != null && kb.rKey.wasPressedThisFrame)
            StartCoroutine(ReleaseSubmarine());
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

        // Stop flying and settle the skids onto the deck
        heliFlight.enabled = false;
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
    }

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
        yield return claw.Open();

        submarine.SetParent(null, true);            // let go of the claw
        float speed = 0f;
        while (submarine.position.y > seaLevelY)    // simple fall down to the water
        {
            speed += 9.81f * Time.deltaTime;
            submarine.position += Vector3.down * speed * Time.deltaTime;
            yield return null;
        }

        subBody.isKinematic = subWasKinematic;
        subController.enabled = true;               // the normal submarine controls take over
        stage = Stage.Diving;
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
