using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

/// <summary>
/// Plays a creature model's own animation clip (e.g. "Swim Cycle") on a loop.
///
/// glTF models imported by glTFast contain their animation clips, but nothing plays them by default
/// (there is no Animator Controller). This plays the chosen clip directly, from a random starting point
/// so a group of the same animal does not move in sync.
/// Added automatically by MarineLifeSpawner – you don't need to attach it yourself.
/// </summary>
public class CreatureClipPlayer : MonoBehaviour
{
    public AnimationClip clip;
    [Tooltip("Animation speed (1 = normal).")]
    public float speed = 1f;
    [Tooltip("Keep this object where it is: the clip may only bend the bones, not move or turn the whole animal " +
             "(some clips have the model's root swimming or spinning, which would fight the swim script).")]
    public bool pinRoot = true;

    PlayableGraph graph;
    AnimationClipPlayable playable;
    Vector3 rootPosition, rootScale;
    Quaternion rootRotation;

    void Start()
    {
        rootPosition = transform.localPosition;
        rootRotation = transform.localRotation;
        rootScale = transform.localScale;
        if (clip == null) return;

        var animator = GetComponent<Animator>();
        if (animator == null) animator = gameObject.AddComponent<Animator>();
        animator.applyRootMotion = false;   // the swim script moves the animal, not the clip

        graph = PlayableGraph.Create($"{name} clip");
        graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
        var output = AnimationPlayableOutput.Create(graph, "Animation", animator);
        playable = AnimationClipPlayable.Create(graph, clip);
        playable.SetSpeed(speed * Random.Range(0.9f, 1.1f));
        playable.SetTime(Random.value * Mathf.Max(0.01f, clip.length));
        output.SetSourcePlayable(playable);
        graph.Play();
    }

    void Update()
    {
        // Loop the clip even if it was not imported as "looping".
        if (playable.IsValid() && clip != null && clip.length > 0f && playable.GetTime() >= clip.length)
            playable.SetTime(playable.GetTime() % clip.length);
    }

    void LateUpdate()
    {
        // The animation has been applied by now: put the animal's root back, keep only the bone movement.
        if (!pinRoot || clip == null) return;
        transform.localPosition = rootPosition;
        transform.localRotation = rootRotation;
        transform.localScale = rootScale;
    }

    void OnDestroy()
    {
        if (graph.IsValid()) graph.Destroy();
    }
}
