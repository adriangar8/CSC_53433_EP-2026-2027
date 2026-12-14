using UnityEngine;

namespace EvoSim
{
    /// <summary>
    /// Feet on the terrain for the knight (the lecture's "procedural adaptation to unseen grounds": a gait key-framed on
    /// flat ground, then inverse kinematics moving each foot onto the ground under it). Used by <see cref="KnightView"/>
    /// after the clips each frame.
    /// </summary>
    /// <remarks>
    /// <para>Walking on a slope as people do (Leroux et al. 2002, McIntosh et al. 2006: on slopes people take shorter steps,
    /// bend the knee and hip of the leading leg more, push off from the toes of the trailing foot and lean the trunk
    /// into the hill), rather than lowering the whole body until the lower foot reaches the ground:</para>
    /// <para>1. Steps: the clip's step is shortened (each foot moved towards the hips along the body) just enough that
    /// the lower foot is reached with the hips at their own height above the ground under the knight; the shortest step
    /// needed lately is kept for about a stride. The view plays the walk faster by as much, so planted feet do not slide.</para>
    /// <para>2. Each ankle keeps its clip height above the ground (0 when planted, more in the swing), measured from the
    /// terrain under it. A foot still out of reach rises on its toes (the heel up to 45 % of the foot's length), and
    /// only what is left lowers the hips (never more than 35 % of the leg). Each leg is solved by two-bone IK (law of
    /// cosines) with the knee bending forward, as a person's does; planted feet tilt with the slope.</para>
    /// <para>3. The bottom of the boot is not at the ankle bone: each foot carries probes, the vertices of its boot and
    /// shin (31 on the knight), skinned as the mesh is. After the leg is solved, the foot is lifted until its lowest probe
    /// is at least a clearance above the terrain (2 cm by default): the boot always stands on the ground, never in it.
    /// Knees, thighs and hands are checked as spheres round their bones; when one is under the terrain the whole body
    /// is raised by as much and the legs are solved again. Held weapons are turned up at the wrist when their box reaches
    /// into the terrain (the walk clip is the pack's unarmed walk, which swings the sword down).</para>
    /// <para>Across a slope the stance narrows (people bring their feet together there), so the uphill knee bends less.</para>
    /// <para>The knight's rig (Quaternius, made with Blender IK) has its foot bones under the root, not under the shins,
    /// so each foot bone is moved with its ankle.</para>
    /// </remarks>
    public sealed class KnightFeet
    {
        sealed class Leg
        {
            public Transform upper, lower, ankle, foot, toe;
            public Vector3 target;
            public float lift;                                   // ankle height above the knight's ground level in the clip
            public float heel;                                   // how far the heel is raised now (the foot on its toes), in meters
            public Probe[] sole = new Probe[0];                  // low points of the boot, skinned as the mesh is

            public float Length => Vector3.Distance(upper.position, lower.position) + Vector3.Distance(lower.position, ankle.position);
        }

        // A vertex of the mesh, skinned by hand: its point in each of its bones' spaces (bind pose applied) and weights.
        sealed class Probe
        {
            public Transform[] bones;
            public Vector3[] points;
            public float[] weights;

            public Vector3 Position
            {
                get
                {
                    var p = Vector3.zero;
                    for (int i = 0; i < bones.Length; i++)
                        p += weights[i] * bones[i].TransformPoint(points[i]);
                    return p;
                }
            }
        }

        const int ProbesPerFoot = 32;                            // the boot and shin (31 distinct vertices on the knight: all of them)

        readonly Transform model;
        readonly Vector3 modelLocal;                             // the model's own local position (the animator never moves it)
        readonly Leg left, right;
        readonly (Transform from, Transform to, float radius)[] body;   // knees, thighs, hands: spheres to keep above the terrain
        readonly (Transform palm, Transform weapon, Vector3[] corners)[] weapons;   // held meshes and the corners of their box
        float hips;                                              // the hips' offset now, in meters (negative = down)
        float squeeze;                                           // how much the stance is narrowed now (0 to 1)
        float stride = 1f, strideHold = 1f;                      // step length now, as a share of the clip's (1 = the clip's)

        const float MinStride = 0.45f;                           // steps never shorter than this share of the clip's
        const float MaxStretch = 0.985f;                         // a leg stretches to at most this share of its length
        const float HeelShare = 0.45f;                           // the heel rises at most this share of the foot's length

        /// <summary>Step length now, as a share of the clip's: shorter on slopes. The view plays the walk faster by as
        /// much, so the planted foot does not slide.</summary>
        public float Stride => stride;

        KnightFeet(Transform model, Leg left, Leg right)
        {
            this.model = model;
            modelLocal = model.localPosition;
            this.left = left;
            this.right = right;
            // Radii in meters at the knight's size when found; they follow its scale if it changes.
            var list = new System.Collections.Generic.List<(Transform, Transform, float)>();
            void Add(string name, string towards, float radius)            // a sphere at the bone, or halfway to the next
            {
                var t = Bone(model, name);
                var u = towards != null ? Bone(model, towards) : null;
                if (t != null)
                    list.Add((t, u, radius / Mathf.Max(1e-3f, model.lossyScale.y)));
            }
            Add("LowerLeg.L", null, 0.10f);
            Add("LowerLeg.R", null, 0.10f);
            Add("UpperLeg.L", "LowerLeg.L", 0.11f);
            Add("UpperLeg.R", "LowerLeg.R", 0.11f);
            Add("Palm.L", null, 0.06f);
            Add("Palm.R", null, 0.06f);
            Add("MiddleHand.L", null, 0.06f);
            Add("MiddleHand.R", null, 0.06f);
            Add("Fingers.L_end", null, 0.05f);
            Add("Fingers.R_end", null, 0.05f);
            body = list.ToArray();

            var held = new System.Collections.Generic.List<(Transform, Transform, Vector3[])>();
            foreach (var side in new[] { "L", "R" })
            {
                var palm = Bone(model, "Palm." + side);
                if (palm == null)
                    continue;
                foreach (var mesh in palm.GetComponentsInChildren<MeshFilter>())
                {
                    if (mesh.sharedMesh == null)
                        continue;
                    var b = mesh.sharedMesh.bounds;
                    var corners = new Vector3[8];
                    for (int i = 0; i < 8; i++)
                        corners[i] = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                    held.Add((palm, mesh.transform, corners));
                }
            }
            weapons = held.ToArray();
        }

        /// <summary>The knight's feet, or null when its bones are not all there.</summary>
        public static KnightFeet Find(Transform model)
        {
            var l = LegOf(model, "L");
            var r = LegOf(model, "R");
            if (l == null || r == null)
                return null;
            var skin = model.GetComponentInChildren<SkinnedMeshRenderer>();
            if (skin != null && skin.sharedMesh != null)
            {
                l.sole = SoleOf(skin, "L");
                r.sole = SoleOf(skin, "R");
            }
            return new KnightFeet(model, l, r);
        }

        // The lowest vertices (as the model stands now) of the mesh parts the foot and shin bones carry most.
        static Probe[] SoleOf(SkinnedMeshRenderer skin, string side)
        {
            var mesh = skin.sharedMesh;
            var bones = skin.bones;
            var binds = mesh.bindposes;
            var weights = mesh.boneWeights;
            var vertices = mesh.vertices;
            var all = new System.Collections.Generic.List<Probe>();
            var seen = new System.Collections.Generic.HashSet<Vector3Int>();
            for (int v = 0; v < vertices.Length; v++)
            {
                var w = weights[v];
                if (bones[w.boneIndex0] == null)
                    continue;
                string main = bones[w.boneIndex0].name;
                if (main != "Foot." + side && main != "LowerLeg." + side)
                    continue;
                var key = Vector3Int.RoundToInt(vertices[v] * 1000f);   // the same corner of several faces, once
                if (!seen.Add(key))
                    continue;
                var list = new System.Collections.Generic.List<(Transform, Vector3, float)>();
                void Add(int b, float weight)
                {
                    if (weight > 0f && bones[b] != null)
                        list.Add((bones[b], binds[b].MultiplyPoint3x4(vertices[v]), weight));
                }
                Add(w.boneIndex0, w.weight0);
                Add(w.boneIndex1, w.weight1);
                Add(w.boneIndex2, w.weight2);
                Add(w.boneIndex3, w.weight3);
                var probe = new Probe { bones = new Transform[list.Count], points = new Vector3[list.Count], weights = new float[list.Count] };
                for (int i = 0; i < list.Count; i++)
                    (probe.bones[i], probe.points[i], probe.weights[i]) = list[i];
                all.Add(probe);
            }
            // Farthest-point sampling from the lowest vertex: a few probes that still cover the whole boot and shin.
            if (all.Count <= ProbesPerFoot)
                return all.ToArray();
            var at = all.ConvertAll(q => q.Position);
            var chosen = new System.Collections.Generic.List<int>();
            int first = 0;
            for (int i = 1; i < at.Count; i++)
                if (at[i].y < at[first].y)
                    first = i;
            chosen.Add(first);
            var near = new float[at.Count];
            for (int i = 0; i < at.Count; i++)
                near[i] = (at[i] - at[first]).sqrMagnitude;
            while (chosen.Count < ProbesPerFoot)
            {
                int far = 0;
                for (int i = 1; i < at.Count; i++)
                    if (near[i] > near[far])
                        far = i;
                chosen.Add(far);
                for (int i = 0; i < at.Count; i++)
                    near[i] = Mathf.Min(near[i], (at[i] - at[far]).sqrMagnitude);
            }
            return chosen.ConvertAll(i => all[i]).ToArray();
        }

        static Leg LegOf(Transform model, string side)
        {
            var leg = new Leg
            {
                upper = Bone(model, "UpperLeg." + side),
                lower = Bone(model, "LowerLeg." + side),
                ankle = Bone(model, "LowerLeg." + side + "_end"),
                foot = Bone(model, "Foot." + side),
                toe = Bone(model, "Foot." + side + "_end"),
            };
            return leg.upper != null && leg.lower != null && leg.ankle != null && leg.foot != null ? leg : null;
        }

        /// <summary>A bone by name under the model, or null.</summary>
        public static Transform Bone(Transform model, string boneName)
        {
            foreach (var t in model.GetComponentsInChildren<Transform>(true))
                if (t.name == boneName)
                    return t;
            return null;
        }

        /// <summary>Forgets the hips' offset (a new animal in this view).</summary>
        public void Reset()
        {
            hips = 0f;
            squeeze = 0f;
            stride = strideHold = 1f;
        }

        /// <summary>The IK off: the model back at its own position.</summary>
        public void Release()
        {
            Reset();
            model.localPosition = modelLocal;
        }

        /// <summary>Puts both feet on the ground, after the clips of this frame.</summary>
        /// <param name="root">The view's root, standing on the ground at the knight's position.</param>
        /// <param name="ground">The World's ground.</param>
        /// <param name="drop">How far to lower the hips besides, in meters (crouching).</param>
        /// <param name="narrow">Largest share of the stance width taken away across a steep slope (0 = never).</param>
        /// <param name="clearance">The lowest point of each boot stays at least this high above the terrain, in meters.</param>
        /// <param name="detail">Check the boots, knees and hands against the terrain (a knight near a camera); off, only the
        /// ankles are placed (a far knight, where a few centimetres do not show).</param>
        /// <param name="dt">Seconds since the last frame.</param>
        public void Solve(Transform root, Ground ground, float drop, float narrow, float clearance, bool detail, float dt)
        {
            model.localPosition = modelLocal;

            float level = root.position.y;

            var side = root.right;
            var forward = root.forward;

            // Narrower stance across a slope: the height between the feet over their distance across the body.
            var pl = left.ankle.position;
            var pr = right.ankle.position;
            float across = Mathf.Abs(Vector3.Dot(pl - pr, side));
            float cross = across > 0.05f ? Mathf.Abs(ground.Height(pl) - ground.Height(pr)) / across : 0f;
            squeeze = Mathf.Lerp(squeeze, Mathf.Clamp01(2.5f * cross) * narrow, 1f - Mathf.Exp(-8f * dt));
            var mid = 0.5f * (pl + pr);
            var hipsAt = 0.5f * (left.upper.position + right.upper.position);

            // Shorter steps on a slope, as people take: just short enough that the lower foot is reached with the hips at
            // their own height (the heel may rise). The shortest step needed lately is kept for about a stride, so the
            // step length stays steady through the stride.
            float needed = Mathf.Min(StrideNeeded(left, ground, level, forward, side, mid, hipsAt, squeeze),
                                     StrideNeeded(right, ground, level, forward, side, mid, hipsAt, squeeze));
            strideHold = Mathf.Min(needed, Mathf.MoveTowards(strideHold, 1f, 0.35f * dt));
            stride = Mathf.Lerp(stride, strideHold, 1f - Mathf.Exp(-6f * dt));

            Measure(left, ground, level, forward, side, mid, hipsAt, stride, squeeze);
            Measure(right, ground, level, forward, side, mid, hipsAt, stride, squeeze);

            // What a leg still cannot reach: first the heel rises (on the toes), only the rest lowers the hips.
            float short_ = Mathf.Max(Shortfall(left), Shortfall(right));
            float want = Mathf.Max(-short_ - drop, -0.35f * left.Length);       // never a deeper crouch than this
            hips = Mathf.Lerp(hips, want, 1f - Mathf.Exp(-12f * dt));
            model.position += Vector3.up * hips;

            var knee = forward;                                  // knees bend forward, as a person's do
            float scale = Mathf.Max(1e-3f, model.lossyScale.y);
            Place(left, ground, knee, side);
            Place(right, ground, knee, side);
            if (!detail)
                return;
            Clear(left, ground, knee, clearance);
            Clear(right, ground, knee, clearance);

            // Knees and hands above the terrain: raise the whole body if needed, then reach down again with the legs.
            for (int pass = 0; pass < 3; pass++)
            {
                float need = 0f;
                foreach (var (from, to, radius) in body)
                {
                    var p = to != null ? 0.5f * (from.position + to.position) : from.position;
                    need = Mathf.Max(need, ground.Height(p) + radius * scale - p.y);
                }
                if (need < 0.002f)
                    break;
                model.position += Vector3.up * need;
                hips += need;
                Reach(left, knee);
                Reach(right, knee);
                Clear(left, ground, knee, clearance);
                Clear(right, ground, knee, clearance);
            }

            LiftWeapons(ground, clearance);
        }

        // Turns each held weapon up at the wrist until every corner of its box is clearance above the terrain.
        void LiftWeapons(Ground ground, float clearance)
        {
            foreach (var (palm, weapon, corners) in weapons)
                for (int pass = 0; pass < 4; pass++)
                {
                    float need = 0f;
                    var t = Vector3.zero;
                    foreach (var c in corners)
                    {
                        var w = weapon.TransformPoint(c);
                        float n = ground.Height(w) + clearance - w.y;
                        if (n > need)
                        {
                            need = n;
                            t = w;
                        }
                    }
                    if (need < 0.002f)
                        break;
                    var blade = t - palm.position;
                    float length = blade.magnitude;
                    var axis = Vector3.Cross(blade, Vector3.up);         // turning about it raises the blade towards up
                    if (length < 1e-4f || axis.sqrMagnitude < 1e-8f)
                        break;
                    float angle = Mathf.Asin(Mathf.Clamp01(need / length)) * Mathf.Rad2Deg * 1.1f;
                    palm.rotation = Quaternion.AngleAxis(angle, axis.normalized) * palm.rotation;
                }
        }

        // Solves the leg towards its target again and carries the foot bone with the ankle.
        static void Reach(Leg leg, Vector3 knee)
        {
            var before = leg.ankle.position;
            TwoBone(leg.upper, leg.lower, leg.ankle, leg.target, knee);
            leg.foot.position += leg.ankle.position - before;
        }

        // Lifts the foot until every probe of its boot is at least clearance above the terrain (three passes: lifting
        // bends the knee a little more, which turns the boot).
        static void Clear(Leg leg, Ground ground, Vector3 knee, float clearance)
        {
            for (int pass = 0; pass < 3; pass++)
            {
                float under = float.MinValue;
                foreach (var probe in leg.sole)
                {
                    var p = probe.Position;
                    under = Mathf.Max(under, ground.Height(p) + clearance - p.y);
                }
                if (under < 0.002f)
                    return;
                leg.target.y += under;
                Reach(leg, knee);
            }
        }

        // The ankle's target: the clip's step shortened to stride (towards the hips, along the body), moved towards the
        // body's middle line by squeeze, at its clip height above the knight's level but from the terrain under it.
        static void Measure(Leg leg, Ground ground, float level, Vector3 forward, Vector3 side, Vector3 mid, Vector3 hipsAt, float stride, float squeeze)
        {
            var p = leg.ankle.position;
            leg.lift = p.y - level;
            leg.target = Target(leg, ground, p, forward, side, mid, hipsAt, stride, squeeze);
        }

        static Vector3 Target(Leg leg, Ground ground, Vector3 p, Vector3 forward, Vector3 side, Vector3 mid, Vector3 hipsAt, float stride, float squeeze)
        {
            p -= forward * ((1f - stride) * Vector3.Dot(p - hipsAt, forward));
            p -= side * (squeeze * Vector3.Dot(p - mid, side));
            return new Vector3(p.x, ground.Height(p) + leg.lift, p.z);
        }

        // The longest step (share of the clip's) with which this foot is reached, the hips at their own height and the
        // heel raised as far as it may (bisection).
        float StrideNeeded(Leg leg, Ground ground, float level, Vector3 forward, Vector3 side, Vector3 mid, Vector3 hipsAt, float squeeze)
        {
            var p = leg.ankle.position;
            leg.lift = p.y - level;
            float reach = MaxStretch * leg.Length;
            float heel = HeelMax(leg);
            var hip = leg.upper.position;
            if (Vector3.Distance(hip, Target(leg, ground, p, forward, side, mid, hipsAt, 1f, squeeze) + Vector3.up * heel) <= reach)
                return 1f;
            float lo = MinStride, hi = 1f;
            if (Vector3.Distance(hip, Target(leg, ground, p, forward, side, mid, hipsAt, lo, squeeze) + Vector3.up * heel) > reach)
                return lo;
            for (int i = 0; i < 8; i++)
            {
                float s = 0.5f * (lo + hi);
                if (Vector3.Distance(hip, Target(leg, ground, p, forward, side, mid, hipsAt, s, squeeze) + Vector3.up * heel) <= reach)
                    lo = s;
                else
                    hi = s;
            }
            return lo;
        }

        // The heel rises at most this high: a share of the foot's length, so the toes stay on the ground.
        static float HeelMax(Leg leg) => leg.toe != null ? HeelShare * Vector3.Distance(leg.foot.position, leg.toe.position) : 0f;

        // How far the target is beyond the leg's reach: the heel rises for as much of it as it may (the target goes up
        // with it); returns the rest, for the hips to come down by.
        static float Shortfall(Leg leg)
        {
            leg.heel = 0f;
            float over = Vector3.Distance(leg.upper.position, leg.target) - MaxStretch * leg.Length;
            if (over <= 0f)
                return 0f;
            leg.heel = Mathf.Min(over, HeelMax(leg));
            leg.target.y += leg.heel;
            return over - leg.heel;
        }

        static void Place(Leg leg, Ground ground, Vector3 knee, Vector3 side)
        {
            var before = leg.ankle.position;
            TwoBone(leg.upper, leg.lower, leg.ankle, leg.target, knee);
            leg.foot.position += leg.ankle.position - before;

            // A planted foot (ankle near its lowest in the clip) lies on the slope.
            float leg_ = leg.Length;
            float planted = Mathf.Clamp01(1f - (leg.lift / leg_ - 0.015f) / 0.08f);
            if (planted > 0f)
            {
                const float e = 0.3f;
                var p = leg.target;
                float hx = ground.Height(p + new Vector3(e, 0f, 0f)) - ground.Height(p - new Vector3(e, 0f, 0f));
                float hz = ground.Height(p + new Vector3(0f, 0f, e)) - ground.Height(p - new Vector3(0f, 0f, e));
                var normal = new Vector3(-hx / (2f * e), 1f, -hz / (2f * e)).normalized;
                var tilt = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, normal), planted);
                leg.foot.rotation = tilt * leg.foot.rotation;
            }

            // Heel raised: the foot turns down about the ankle so that its toes stay where they were (on the ground).
            if (leg.heel > 1e-4f && leg.toe != null)
            {
                float length = Vector3.Distance(leg.foot.position, leg.toe.position);
                float angle = Mathf.Asin(Mathf.Clamp01(leg.heel / Mathf.Max(1e-4f, length))) * Mathf.Rad2Deg;
                leg.foot.rotation = Quaternion.AngleAxis(angle, side) * leg.foot.rotation;
            }
        }

        /// <summary>
        /// Two-bone IK: turns the upper and lower bones so that the end reaches the target (as close as the bones' lengths
        /// allow), the middle joint bending towards <paramref name="kneeHint"/> (the plane it bends in now when the chain
        /// points along the hint).
        /// </summary>
        public static void TwoBone(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 kneeHint)
        {
            var a = upper.position;
            var b = lower.position;
            var c = end.position;
            float l1 = Vector3.Distance(a, b), l2 = Vector3.Distance(b, c);
            if (l1 < 1e-5f || l2 < 1e-5f)
                return;
            var toTarget = target - a;
            float d = Mathf.Clamp(toTarget.magnitude, Mathf.Abs(l1 - l2) + 1e-4f, (l1 + l2) * 0.999f);
            if (toTarget.sqrMagnitude < 1e-10f)
                return;
            var dir = toTarget.normalized;

            // The bend plane's normal: the knee towards the hint (forward), as a person's knee bends; the clip's knee
            // only when the leg points along the hint.
            var n = Vector3.Cross(dir, kneeHint);
            if (n.sqrMagnitude < 1e-6f)
                n = Vector3.Cross(dir, b - a);
            if (n.sqrMagnitude < 1e-8f)
                return;
            n.Normalize();

            // Law of cosines: the angle at the hip between the target and the knee.
            float cos = Mathf.Clamp((l1 * l1 + d * d - l2 * l2) / (2f * l1 * d), -1f, 1f);
            var knee = a + Quaternion.AngleAxis(Mathf.Acos(cos) * Mathf.Rad2Deg, n) * dir * l1;

            upper.rotation = Quaternion.FromToRotation(b - a, knee - a) * upper.rotation;
            b = lower.position;
            c = end.position;
            lower.rotation = Quaternion.FromToRotation(c - b, (a + dir * d) - b) * lower.rotation;
        }
    }
}
