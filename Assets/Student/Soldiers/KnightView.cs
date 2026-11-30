using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace EvoSim
{
    /// <summary>
    /// The ActionView's action ball, the knight's tunic darker when hungry, and the knight's animations: idle, walk or
    /// run from the meters moved last tick, and the attack clip each time the soldier strikes.
    /// </summary>
    /// <remarks>
    /// Put it on the root of the soldier's Body prefab, in place of the Action View. Leave its Body field empty: that one
    /// would tint every material of the knight. Set Tunic instead, which darkens one material only. It plays the clips
    /// through a PlayableGraph on the knight's Animator, so no Animator Controller is needed. It only reads the animal
    /// (SPACE-12).
    /// </remarks>
    public class KnightView : ActionView
    {
        [Header("Kingdom colour")]
        [SerializeField, Tooltip("The knight's mesh (Skinned Mesh Renderer).")]
        Renderer tunic;
        [SerializeField, Tooltip("Index of the kingdom material in its Materials list (Element 0 = 0).")]
        int tunicMaterial = 0;
        [SerializeField, Range(0f, 1f), Tooltip("Brightness of the tunic at zero energy (1 at full energy).")]
        float hungryTunic = 0.35f;

        [Header("Animations")]
        [SerializeField, Tooltip("The Animator on the knight model (a child of this prefab).")]
        Animator animator;
        [SerializeField] AnimationClip idle;
        [SerializeField] AnimationClip walk;
        [SerializeField] AnimationClip run;
        [SerializeField, Tooltip("Played once each time the soldier strikes.")]
        AnimationClip attack;

        [Header("Speeds, in meters per tick")]
        [SerializeField, Tooltip("Below this the knight stands idle.")]
        float walkFrom = 0.05f;
        [SerializeField, Tooltip("From this on the knight runs (reference: walk 1, run 2 m per tick).")]
        float runFrom = 1.5f;
        [SerializeField, Tooltip("Seconds to blend from one clip to the next.")]
        float blend = 0.15f;

        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        readonly float[] weights = new float[4];
        float attackLeft;
        bool wasStriking;
        int shownId = -1;
        MaterialPropertyBlock tunicBlock;
        Color tunicColor;
        float shownK = -1f;
        static readonly int ColorProperty = Shader.PropertyToID("_Color");

        const int Idle = 0, Walk = 1, Run = 2, Attack = 3;

        public override void OnShow(Animal a)
        {
            base.OnShow(a);

            ShowEnergy(a);

            if (animator == null)
                return;

            if (!graph.IsValid())
                Build();

            if (a.Id != shownId)
            {
                shownId = a.Id;
                attackLeft = 0f;
                wasStriking = false;
            }

            bool striking = a.StruckThisTick;

            if (striking && !wasStriking && attack != null)
            {
                attackLeft = attack.length;
                mixer.GetInput(Attack).SetTime(0);
            }

            wasStriking = striking;
            attackLeft -= Time.deltaTime;

            int target = Idle;

            if (attackLeft > 0f)
                target = Attack;
            else if (a.MetersMoved >= runFrom)
                target = Run;
            else if (a.MetersMoved >= walkFrom)
                target = Walk;

            float step = blend > 0f ? Time.deltaTime / blend : 1f;

            for (int i = 0; i < weights.Length; i++)
            {
                weights[i] = Mathf.MoveTowards(weights[i], i == target ? 1f : 0f, step);

                mixer.SetInputWeight(i, weights[i]);
            }
        }

        void ShowEnergy(Animal a)
        {
            var energy = a.Species.Module<Energy>();

            if (tunic == null || energy == null || energy.Max <= 0f)
                return;

            var materials = tunic.sharedMaterials;

            if (tunicMaterial < 0 || tunicMaterial >= materials.Length || materials[tunicMaterial] == null)
                return;

            if (tunicBlock == null)
            {
                tunicBlock = new MaterialPropertyBlock();

                tunicColor = materials[tunicMaterial].color;
            }

            float f = Mathf.Clamp01(a[energy.Value] / energy.Max);

            float k = Mathf.Round((hungryTunic + (1f - hungryTunic) * f) * 20f) / 20f;

            if (k == shownK)
                return;

            shownK = k;

            tunicBlock.SetColor(ColorProperty, new Color(tunicColor.r * k, tunicColor.g * k, tunicColor.b * k, 1f));

            tunic.SetPropertyBlock(tunicBlock, tunicMaterial);
        }

        void Build()
        {
            animator.applyRootMotion = false;

            graph = PlayableGraph.Create(name + " knight");

            graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);

            mixer = AnimationMixerPlayable.Create(graph, 4);

            AnimationClip[] clips = { idle, walk, run, attack };

            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] == null)
                    continue;

                var clip = AnimationClipPlayable.Create(graph, clips[i]);

                graph.Connect(clip, 0, mixer, i);
            }

            weights[Idle] = 1f;

            mixer.SetInputWeight(Idle, 1f);

            var output = AnimationPlayableOutput.Create(graph, "knight", animator);

            output.SetSourcePlayable(mixer);

            graph.Play();
        }

        void OnDestroy()
        {
            if (graph.IsValid())
                graph.Destroy();
        }
    }
}
