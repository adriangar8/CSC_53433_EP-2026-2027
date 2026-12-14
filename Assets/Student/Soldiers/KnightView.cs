using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace EvoSim
{
    /// <summary>
    /// The knight soldier's look: the ActionView's action ball, the tunic darker when hungry, and the knight's motion: it
    /// walks smoothly to where the simulation puts it (instead of jumping tick by tick), faces the way it walks, picks
    /// idle, walk or run from that speed, strikes, bends over the garden while it eats, keeps its feet on the terrain (leg
    /// IK) and leaves a body playing the Death clip when it dies.
    /// </summary>
    /// <remarks>
    /// <para>Put it on the root of the soldier's Body prefab, in place of the Action View. Leave its Body field empty: that
    /// one would tint every material of the knight. Set Tunic instead, which darkens one material only. It plays the clips
    /// through a PlayableGraph on the knight's Animator, so no Animator Controller is needed.</para>
    /// <para>It only reads the animal (SPACE-12): where the knight is shown, how it turns and how its legs bend never feed
    /// back into the run, so runs and training are the same with or without it. The World places the view each frame
    /// (between the animal's previous and current tick positions); this view then moves it on from where it showed it
    /// last frame, towards that point, at a walking pace.</para>
    /// <para>The foot IK is the lecture's "procedural adaptation to unseen grounds": key-framed gaits made on flat ground,
    /// then each foot moved onto the terrain under it (see <see cref="KnightFeet"/>).</para>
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
        [SerializeField, Tooltip("Played by the body the knight leaves when it dies.")]
        AnimationClip death;
        [SerializeField, Tooltip("Seconds to blend from one clip to the next.")]
        float blend = 0.15f;

        [Header("Walking")]
        [SerializeField, Tooltip("Walk to the simulated position at a walking pace instead of jumping with each tick.")]
        bool smoothWalk = true;
        [SerializeField, Min(0.05f), Tooltip("Seconds the knight takes to catch up with the simulated position.")]
        float catchUp = 0.4f;
        [SerializeField, Min(0.5f), Tooltip("Top speed of the shown knight, in meters per second.")]
        float maxSpeed = 8f;
        [SerializeField, Min(0.5f), Tooltip("Speed changes at most this fast, in meters per second squared.")]
        float acceleration = 12f;
        [SerializeField, Min(1f), Tooltip("Further than this from the simulated position, in meters, the knight jumps to it.")]
        float snapDistance = 6f;
        [SerializeField, Min(0f), Tooltip("Turning speed, in degrees per second.")]
        float turnSpeed = 540f;
        [SerializeField, Min(0f), Tooltip("Below this speed, in meters per second, the knight stands idle.")]
        float idleBelow = 0.2f;
        [SerializeField, Min(0.1f), Tooltip("Ground speed of the walk clip at playback 1, in meters per second, for a model of scale 1 (measured: 2.6).")]
        float walkClipSpeed = 2.6f;
        [SerializeField, Min(0.1f), Tooltip("Ground speed of the run clip at playback 1, for a model of scale 1 (measured: about 6).")]
        float runClipSpeed = 6f;

        [Header("Eating")]
        [SerializeField, Tooltip("Bend over the garden, gathering, while the soldier eats.")]
        bool gather = true;
        [SerializeField, Range(0f, 60f), Tooltip("How far the back bends, in degrees.")]
        float gatherBend = 35f;
        [SerializeField, Min(0.1f), Tooltip("Gathering movements per second.")]
        float gatherRate = 0.8f;

        [Header("Terrain")]
        [SerializeField, Tooltip("Walk on the terrain as people do: shorter steps on slopes, each foot on the ground under it (leg IK), heels raised and hips lowered only when a foot is still out of reach.")]
        bool footIK = true;
        [SerializeField, Range(0f, 20f), Tooltip("Upper body leaning into slopes, in degrees at most: forward uphill (about half the slope), a little back downhill.")]
        float slopeLean = 12f;
        [SerializeField, Range(0f, 0.8f), Tooltip("Across a steep slope the feet come closer by up to this share of the stance, so the uphill knee bends less.")]
        float crossSlopeStance = 0.5f;
        [SerializeField, Range(0f, 0.1f), Tooltip("The lowest point of each boot stays at least this high above the terrain, in meters.")]
        float footClearance = 0.02f;
        [SerializeField, Min(0f), Tooltip("Within this distance of a camera (game or Scene view), in meters, the boots, knees, hands and weapon are kept above the terrain; farther, only the ankles are placed. The default covers the whole map: every knight is checked (about 0.05 ms each). Lower it only if Play mode gets slow.")]
        float detailDistance = 1000f;

        [Header("Death")]
        [SerializeField, Min(0f), Tooltip("Seconds the body stays after the Death clip, before it sinks into the ground.")]
        float corpseSeconds = 3f;

        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        readonly AnimationClipPlayable[] clips = new AnimationClipPlayable[4];
        readonly float[] weights = new float[4];
        float attackLeft;
        bool wasStriking;
        int shownId = -1;
        MaterialPropertyBlock tunicBlock;
        Color tunicColor;
        float shownK = -1f;
        static readonly int ColorProperty = Shader.PropertyToID("_Color");

        Vector3 shown;                       // where the knight stands now
        float yaw, speed;                    // its facing (degrees) and speed (meters per second)
        float eatWeight, gatherPhase, lean;
        Animal last;                         // the animal shown last frame (for the body it leaves)
        KnightFeet feet;
        Transform abdomen, torso, upperArmL, upperArmR;
        bool bonesFound;

        const int Idle = 0, Walk = 1, Run = 2, Attack = 3;

        public override void OnShow(Animal a)
        {
            base.OnShow(a);

            ShowEnergy(a);

            last = a;

            var ground = a.Species.World != null ? a.Species.World.Ground : null;

            if (a.Id != shownId)
            {
                shownId = a.Id;
                attackLeft = 0f;
                wasStriking = false;
                shown = transform.position;
                yaw = transform.eulerAngles.y;
                speed = 0f;
                eatWeight = 0f;
                lean = 0f;
                feet?.Reset();
            }

            Move(ground);

            if (animator == null)
                return;

            if (!graph.IsValid())
                Build();

            Animate(a);

            Pose(a, ground);
        }

        // Walks the shown knight towards where the World placed the view this frame, and turns it the way it walks.
        void Move(Ground ground)
        {
            float dt = Time.deltaTime;

            var target = transform.position;

            var to = target - shown;

            to.y = 0f;

            float dist = to.magnitude;

            if (!smoothWalk || dist > snapDistance)
            {
                speed = !smoothWalk && dt > 0f ? Mathf.Min(maxSpeed, dist / dt) : 0f;

                shown = target;
            }
            else
            {
                float want = dist < 0.02f ? 0f : Mathf.Min(maxSpeed, dist / catchUp);

                speed = Mathf.MoveTowards(speed, want, acceleration * dt);

                if (dist > 1e-5f)
                    shown += to / dist * Mathf.Min(dist, speed * dt);

                shown.y = ground != null ? ground.Height(shown) : target.y;
            }

            if (speed >= idleBelow && dist > 0.05f)
                yaw = Mathf.MoveTowardsAngle(yaw, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, turnSpeed * dt);

            transform.SetPositionAndRotation(shown, Quaternion.Euler(0f, yaw, 0f));
        }

        // Clip weights from the shown speed (idle, walk, run) or a strike, and the walk and run played at the pace walked.
        void Animate(Animal a)
        {
            bool striking = a.StruckThisTick;

            if (striking && !wasStriking && attack != null)
            {
                attackLeft = attack.length;

                clips[Attack].SetTime(0);
            }

            wasStriking = striking;

            attackLeft -= Time.deltaTime;

            float scale = Mathf.Max(1e-3f, animator.transform.lossyScale.y);

            float walkSpeed = walkClipSpeed * scale;

            float runSpeed = runClipSpeed * scale;

            int target = Idle;

            if (attackLeft > 0f)
                target = Attack;
            else if (speed >= 0.5f * (walkSpeed + runSpeed))
                target = Run;
            else if (speed >= idleBelow)
                target = Walk;

            // Shorter steps on a slope (the feet's stride): the clip plays faster by as much, so the feet do not slide.
            float stride = footIK && feet != null ? feet.Stride : 1f;

            if (clips[Walk].IsValid())
                clips[Walk].SetSpeed(Mathf.Clamp(speed / (walkSpeed * stride), 0.5f, 4f));

            if (clips[Run].IsValid())
                clips[Run].SetSpeed(Mathf.Clamp(speed / (runSpeed * stride), 0.6f, 4f));

            float step = blend > 0f ? Time.deltaTime / blend : 1f;

            for (int i = 0; i < weights.Length; i++)
            {
                weights[i] = Mathf.MoveTowards(weights[i], i == target ? 1f : 0f, step);

                mixer.SetInputWeight(i, weights[i]);
            }
        }

        // After the clips: gathering while eating, leaning into slopes, then the feet on the terrain.
        void Pose(Animal a, Ground ground)
        {
            if (!bonesFound)
                FindBones();

            float dt = Time.deltaTime;

            var right = transform.right;

            bool eating = gather && a.CurrentAction is EatAction && speed < idleBelow && attackLeft <= 0f;

            eatWeight = Mathf.MoveTowards(eatWeight, eating ? 1f : 0f, 2.5f * dt);

            float drop = 0f;

            if (eatWeight > 0f && abdomen != null && torso != null)
            {
                gatherPhase += dt * gatherRate * 2f * Mathf.PI;

                float s = Mathf.Sin(gatherPhase);

                float bend = eatWeight * gatherBend * (1f + 0.25f * s);

                abdomen.rotation = Quaternion.AngleAxis(0.5f * bend, right) * abdomen.rotation;

                torso.rotation = Quaternion.AngleAxis(0.5f * bend, right) * torso.rotation;

                // The hanging arms swing a little forward and back in turn (a negative angle about the right axis is forward),
                // the hands near the ground in front with the back bent.
                if (upperArmL != null)
                    upperArmL.rotation = Quaternion.AngleAxis(-eatWeight * (15f + 20f * s), right) * upperArmL.rotation;

                if (upperArmR != null)
                    upperArmR.rotation = Quaternion.AngleAxis(-eatWeight * (15f - 20f * s), right) * upperArmR.rotation;

                drop = eatWeight * 0.12f * animator.transform.lossyScale.y / 0.5f;   // knees bend a little (the IK keeps the feet down)
            }

            if (ground != null && slopeLean > 0f && abdomen != null)
            {
                var forward = transform.forward;

                float up = ground.Height(shown + 0.6f * forward), down = ground.Height(shown - 0.6f * forward);

                float slope = Mathf.Atan2(up - down, 1.2f) * Mathf.Rad2Deg;

                // Forward into a hill (about half its slope), only a little back going down, as people walk.
                float want = slope > 0f ? Mathf.Min(0.5f * slope, slopeLean) : Mathf.Max(0.2f * slope, -0.5f * slopeLean);

                lean = Mathf.Lerp(lean, want, 1f - Mathf.Exp(-8f * dt));

                abdomen.rotation = Quaternion.AngleAxis(lean, right) * abdomen.rotation;
            }

            if (footIK && ground != null && feet != null)
                feet.Solve(transform, ground, drop, crossSlopeStance, footClearance, NearCamera(shown, detailDistance), dt);
            else if (feet != null)
                feet.Release();
        }

        // Whether a point is within reach of the game camera or, in the editor, of a Scene view camera.
        static bool NearCamera(Vector3 p, float reach)
        {
            float r2 = reach * reach;
            var main = Camera.main;
            if (main != null && (main.transform.position - p).sqrMagnitude < r2)
                return true;
#if UNITY_EDITOR
            foreach (UnityEditor.SceneView view in UnityEditor.SceneView.sceneViews)
                if (view != null && view.camera != null && (view.camera.transform.position - p).sqrMagnitude < r2)
                    return true;
#endif
            return false;
        }

        void FindBones()
        {
            bonesFound = true;

            var model = animator.transform;

            abdomen = KnightFeet.Bone(model, "Abdomen");

            torso = KnightFeet.Bone(model, "Torso");

            upperArmL = KnightFeet.Bone(model, "UpperArm.L");

            upperArmR = KnightFeet.Bone(model, "UpperArm.R");

            feet = KnightFeet.Find(model);
        }

        // The animal is gone and its view goes back to the pool: leave its body, playing the Death clip.
        void OnDisable()
        {
            var a = last;

            last = null;

            if (!Application.isPlaying || a == null || !a.IsGone || death == null || animator == null)
                return;

            if (gameObject.activeSelf)                       // destroyed with the run, not given back to the pool
                return;

#if UNITY_EDITOR
            if (!UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode)
                return;
#endif

            KnightCorpse.Spawn(animator, death, corpseSeconds, tunic, tunicMaterial, transform.parent);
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

            AnimationClip[] list = { idle, walk, run, attack };

            for (int i = 0; i < list.Length; i++)
            {
                if (list[i] == null)
                    continue;

                clips[i] = AnimationClipPlayable.Create(graph, list[i]);

                graph.Connect(clips[i], 0, mixer, i);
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
