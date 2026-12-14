using UnityEngine;

namespace EvoSim
{
    /// <summary>
    /// Feet on the terrain for the knight (the lecture's "procedural adaptation to unseen grounds": a gait key-framed on
    /// flat ground, then inverse kinematics moving each foot onto the ground under it). Used by <see cref="KnightView"/>
    /// after the clips each frame.
    /// </summary>
    /// <remarks>
    /// <para>For each foot: the ankle's height above the knight's ground level in the clip (0 when planted, more in the
    /// swing) is kept, but measured from the terrain under the foot. The hips go down as much as the lower foot needs
    /// (smoothly), then each leg is solved by two-bone IK (thigh and shin, law of cosines, the knee staying in the plane
    /// the clip bends it in). Planted feet tilt with the slope.</para>
    /// <para>The knight's rig (Quaternius, made with Blender IK) has its foot bones under the root, not under the shins,
    /// so each foot bone is moved with its ankle.</para>
    /// </remarks>
    public sealed class KnightFeet
    {
        sealed class Leg
        {
            public Transform upper, lower, ankle, foot;
            public Vector3 target;
            public float lift;                                   // ankle height above the knight's ground level in the clip
        }

        readonly Transform model;
        readonly Vector3 modelLocal;                             // the model's own local position (the animator never moves it)
        readonly Leg left, right;
        float hips;                                              // the hips' offset now, in meters (negative = down)

        KnightFeet(Transform model, Leg left, Leg right)
        {
            this.model = model;
            modelLocal = model.localPosition;
            this.left = left;
            this.right = right;
        }

        /// <summary>The knight's feet, or null when its bones are not all there.</summary>
        public static KnightFeet Find(Transform model)
        {
            var l = LegOf(model, "L");
            var r = LegOf(model, "R");
            return l != null && r != null ? new KnightFeet(model, l, r) : null;
        }

        static Leg LegOf(Transform model, string side)
        {
            var leg = new Leg
            {
                upper = Bone(model, "UpperLeg." + side),
                lower = Bone(model, "LowerLeg." + side),
                ankle = Bone(model, "LowerLeg." + side + "_end"),
                foot = Bone(model, "Foot." + side),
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
        public void Reset() => hips = 0f;

        /// <summary>The IK off: the model back at its own position.</summary>
        public void Release()
        {
            hips = 0f;
            model.localPosition = modelLocal;
        }

        /// <summary>Puts both feet on the ground, after the clips of this frame.</summary>
        /// <param name="root">The view's root, standing on the ground at the knight's position.</param>
        /// <param name="ground">The World's ground.</param>
        /// <param name="drop">How far to lower the hips besides, in meters (crouching).</param>
        /// <param name="dt">Seconds since the last frame.</param>
        public void Solve(Transform root, Ground ground, float drop, float dt)
        {
            model.localPosition = modelLocal;

            float level = root.position.y;
            float lowest = Measure(left, ground, level);
            lowest = Mathf.Min(lowest, Measure(right, ground, level));

            hips = Mathf.Lerp(hips, Mathf.Min(0f, lowest) - drop, 1f - Mathf.Exp(-12f * dt));
            model.position += Vector3.up * hips;

            var knee = root.forward;                             // knees forward, if a leg is straight
            float scale = Mathf.Max(1e-3f, model.lossyScale.y);
            Place(left, ground, knee, scale);
            Place(right, ground, knee, scale);
        }

        // The ankle's target: its clip height above the knight's level, from the terrain under it. Returns how far that
        // terrain is below the knight's level (negative when lower).
        static float Measure(Leg leg, Ground ground, float level)
        {
            var p = leg.ankle.position;
            leg.lift = p.y - level;
            float g = ground.Height(p);
            leg.target = new Vector3(p.x, g + leg.lift, p.z);
            return g - level;
        }

        static void Place(Leg leg, Ground ground, Vector3 knee, float scale)
        {
            var before = leg.ankle.position;
            TwoBone(leg.upper, leg.lower, leg.ankle, leg.target, knee);
            leg.foot.position += leg.ankle.position - before;

            // A planted foot (ankle near its lowest in the clip) lies on the slope.
            float planted = Mathf.Clamp01(1f - (leg.lift / scale - 0.03f) / 0.15f);
            if (planted <= 0f)
                return;
            const float e = 0.3f;
            var p = leg.target;
            float hx = ground.Height(p + new Vector3(e, 0f, 0f)) - ground.Height(p - new Vector3(e, 0f, 0f));
            float hz = ground.Height(p + new Vector3(0f, 0f, e)) - ground.Height(p - new Vector3(0f, 0f, e));
            var normal = new Vector3(-hx / (2f * e), 1f, -hz / (2f * e)).normalized;
            var tilt = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, normal), planted);
            leg.foot.rotation = tilt * leg.foot.rotation;
        }

        /// <summary>
        /// Two-bone IK: turns the upper and lower bones so that the end reaches the target (as close as the bones' lengths
        /// allow), the middle joint staying in the plane it bends in now (or towards <paramref name="kneeHint"/> when the
        /// chain is straight).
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

            // The bend plane's normal: from the knee as the clip has it.
            var n = Vector3.Cross(dir, b - a);
            if (n.sqrMagnitude < 1e-8f)
                n = Vector3.Cross(dir, kneeHint);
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
