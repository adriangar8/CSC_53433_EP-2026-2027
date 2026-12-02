using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

/// <summary>
/// Ambient animation for a scenery animal or townsperson: plays one of its clips (idle, eat, ...) in a loop and changes
/// clip now and then. Scenery only: it is not part of the simulation, and it moves nothing.
/// </summary>
[DisallowMultipleComponent]
public class KingdomScenicAnimator : MonoBehaviour
{
    [SerializeField] Animator animator;
    [SerializeField] AnimationClip[] clips = new AnimationClip[0];
    [SerializeField, Min(1f), Tooltip("Shortest time on one clip, in seconds.")] float minSeconds = 4f;
    [SerializeField, Min(1f), Tooltip("Longest time on one clip, in seconds.")] float maxSeconds = 10f;
    [SerializeField, Tooltip("Same seed = same choices.")] int seed = 1;

    PlayableGraph graph;
    AnimationPlayableOutput output;
    AnimationClipPlayable playing;
    AnimationClip current;
    System.Random random;
    float left;

    /// <summary>Sets the animator, clips and seed (scene builder).</summary>
    public void Configure(Animator a, AnimationClip[] list, int randomSeed)
    {
        animator = a;
        clips = list;
        seed = randomSeed;
    }

    void OnEnable()
    {
        if (animator == null || clips == null || clips.Length == 0) return;
        animator.applyRootMotion = false;
        random = new System.Random(seed);
        graph = PlayableGraph.Create(name + " ambient");
        graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
        output = AnimationPlayableOutput.Create(graph, "ambient", animator);
        Next();
        if (current != null) playing.SetTime(random.NextDouble() * current.length);   // not all in step
        graph.Play();
    }

    void Update()
    {
        if (!graph.IsValid() || current == null) return;
        left -= Time.deltaTime;
        if (left <= 0f) Next();
        else if (playing.GetTime() >= current.length) playing.SetTime(0);            // loop, whatever the import says
    }

    void Next()
    {
        var clip = clips[random.Next(clips.Length)];
        left = Mathf.Lerp(minSeconds, Mathf.Max(minSeconds, maxSeconds), (float)random.NextDouble());
        if (clip == null || (clip == current && playing.IsValid())) return;
        if (playing.IsValid()) playing.Destroy();
        current = clip;
        playing = AnimationClipPlayable.Create(graph, clip);
        output.SetSourcePlayable(playing);
    }

    void OnDisable()
    {
        if (graph.IsValid()) graph.Destroy();
        current = null;
    }
}
