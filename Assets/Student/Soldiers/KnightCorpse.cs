using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace EvoSim
{
    /// <summary>
    /// The body a knight leaves when it dies: a copy of its model, in its last pose and tunic colour, playing the Death
    /// clip once, lying there a few seconds, then sinking into the ground and removed. Made by <see cref="KnightView"/>;
    /// scenery only (nothing reads it).
    /// </summary>
    public class KnightCorpse : MonoBehaviour
    {
        PlayableGraph graph;
        float age, length, hold, sink;

        /// <summary>Leaves a body where the knight's model is now.</summary>
        /// <param name="source">The knight's Animator (on its model).</param>
        /// <param name="death">The Death clip.</param>
        /// <param name="holdSeconds">Seconds it lies there after the clip, before sinking.</param>
        /// <param name="tunic">The knight's mesh, to copy its tunic colour; may be null.</param>
        /// <param name="tunicMaterial">The tunic's material index.</param>
        /// <param name="parent">Where to put the body (the views' container, so it goes with the run).</param>
        public static void Spawn(Animator source, AnimationClip death, float holdSeconds, Renderer tunic, int tunicMaterial, Transform parent)
        {
            if (source == null || death == null)
                return;

            var t = source.transform;

            var copy = Instantiate(source.gameObject, t.position, t.rotation, parent);

            copy.name = "Fallen knight";

            copy.transform.localScale = Vector3.Scale(t.lossyScale, Inverse(parent != null ? parent.lossyScale : Vector3.one));

            if (tunic != null)
            {
                var block = new MaterialPropertyBlock();

                tunic.GetPropertyBlock(block, tunicMaterial);

                foreach (var r in copy.GetComponentsInChildren<Renderer>(true))
                    if (r.name == tunic.name)
                        r.SetPropertyBlock(block, tunicMaterial);
            }

            var corpse = copy.AddComponent<KnightCorpse>();

            corpse.Play(copy.GetComponent<Animator>(), death, holdSeconds, t.lossyScale.y);
        }

        static Vector3 Inverse(Vector3 v) => new Vector3(1f / Mathf.Max(1e-6f, v.x), 1f / Mathf.Max(1e-6f, v.y), 1f / Mathf.Max(1e-6f, v.z));

        void Play(Animator animator, AnimationClip death, float holdSeconds, float scale)
        {
            length = death.length;

            hold = holdSeconds;

            sink = 2.4f * scale;                                  // about the knight's height per second (the model is ~3.6 at scale 1)

            if (animator == null)
                return;

            animator.applyRootMotion = false;

            graph = PlayableGraph.Create(name + " death");

            graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);

            var clip = AnimationClipPlayable.Create(graph, death);

            var output = AnimationPlayableOutput.Create(graph, "death", animator);

            output.SetSourcePlayable(clip);

            graph.Play();                                         // a clip that does not loop holds its last frame
        }

        void Update()
        {
            age += Time.deltaTime;

            if (age < length + hold)
                return;

            transform.position += Vector3.down * (0.5f * sink * Time.deltaTime);

            if (age > length + hold + 2f)
                Destroy(gameObject);
        }

        void OnDestroy()
        {
            if (graph.IsValid())
                graph.Destroy();
        }
    }
}
