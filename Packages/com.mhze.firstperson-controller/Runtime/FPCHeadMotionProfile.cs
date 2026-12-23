using UnityEngine;

namespace MHZE.FirstPersonController
{
    /// <summary>
    /// How the player's head moves while they walk, run and stand (see <see cref="FPCHeadMotion"/>), as editable curves. It
    /// only ever moves the eyes and tilts them a little; it never turns the view, so the aim stays true. Two dips (steps)
    /// make one stride. The curves are read live: an edit in Play Mode shows at once.
    /// Assign it as Head Motion on the controller's <see cref="FPCSettings"/>; without one there is no such motion.
    /// </summary>
    [CreateAssetMenu(fileName = "HeadMotionProfile", menuName = "First Person Controller/Head Motion Profile", order = 2)]
    public class FPCHeadMotionProfile : ScriptableObject
    {
        [Header("The shape of a step")]
        [Tooltip("x: one dip, 0 = the foot lands, 1 = the next one lands. y: 0 = standing height, -1 = the lowest. The weight lands quickly and lifts slowly. Must loop: same value and slope at 0 and 1.")]
        public AnimationCurve stepDrop = DefaultStepDrop();
        [Tooltip("x: one stride (two dips), 0 = the left foot lands, 0.5 = the right. y: -1 = farthest left, 1 = farthest right. Must loop.")]
        public AnimationCurve stepSway = DefaultStepSway();
        [Tooltip("How much the depth of one dip differs from the next, as a share (0.1 = up to 10 % more or less). 0 looks like a machine.")]
        [Range(0f, 0.5f)] public float stepVariation = 0.12f;

        [Header("How big, by speed (x = metres per second)")]
        [Tooltip("y: metres walked in one stride (two dips). Longer = a slower rhythm at the same speed. With a visible body, keep it near a whole number of the body's footfalls for each dip, so the dips can fall on them.")]
        public AnimationCurve strideLength = DefaultStrideLength();
        [Tooltip("y: metres between the highest and the lowest point of a step.")]
        public AnimationCurve dropHeight = DefaultDropHeight();
        [Tooltip("y: metres the head goes to each side.")]
        public AnimationCurve swayWidth = DefaultSwayWidth();
        [Tooltip("y: degrees the head tilts toward the standing foot. Keep it below one.")]
        public AnimationCurve leanAngle = DefaultLeanAngle();
        [Tooltip("Share of all of the above left while crouching.")]
        [Range(0f, 1f)] public float crouchedShare = 0.6f;

        [Header("Following the feet")]
        [Tooltip("How quickly a dip is pulled onto the footfall it belongs to, per second (FirstPersonController.FootLanded). 0 = it keeps its own rhythm.")]
        [Min(0f)] public float footLock = 5f;
        [Tooltip("The most the rhythm may run faster or slower than the walking while it is pulled, as a share. Low = never hurried, but later in step.")]
        [Range(0f, 0.95f)] public float footLockMost = 0.35f;

        [Header("Starting, changing pace, stopping")]
        [Tooltip("Seconds the rhythm takes to follow a change of speed.")]
        [Min(0.01f)] public float paceSeconds = 0.08f;
        [Tooltip("Seconds the size of the steps takes to follow a change of speed.")]
        [Min(0.01f)] public float sizeSeconds = 0.2f;
        [Tooltip("The one soft movement after stopping. x: 0..1 over Settle Seconds. y: share of Settle Depth, negative = down. Starts and ends at 0.")]
        public AnimationCurve settle = DefaultSettle();
        [Min(0.05f)] public float settleSeconds = 0.6f;
        [Tooltip("x: the speed he stopped from, m/s. y: metres.")]
        public AnimationCurve settleDepth = DefaultSettleDepth();
        [Tooltip("He has stopped when his speed falls below this share of what it just was.")]
        [Range(0.05f, 0.9f)] public float stopShare = 0.35f;

        [Header("In the air, and when the game takes the view")]
        [Tooltip("Seconds off the ground before he counts as in the air (stairs are not a jump).")]
        [Min(0f)] public float airborneAfter = 0.12f;
        [Tooltip("Seconds the steps take to fade in the air.")]
        [Min(0.01f)] public float airSeconds = 0.07f;
        [Tooltip("Seconds everything takes to fade when the game takes the walking or the view (dialog, seat, scripted look, held body).")]
        [Min(0.01f)] public float takenSeconds = 0.14f;
        [Tooltip("Seconds it takes to come back after either.")]
        [Min(0.01f)] public float returnSeconds = 0.25f;

        [Header("Breathing")]
        [Tooltip("x: one breath. y: 0 = breathed out, 1 = breathed in. Starts and ends at 0.")]
        public AnimationCurve breath = DefaultBreath();
        [Tooltip("Seconds for one breath: x rested, y out of breath.")]
        public Vector2 breathSeconds = new Vector2(4.4f, 1.3f);
        [Tooltip("Metres the eyes rise with a breath: x rested, y out of breath.")]
        public Vector2 breathHeight = new Vector2(0.004f, 0.01f);
        [Tooltip("How much one breath differs from the next in length and depth, as a share.")]
        [Range(0f, 0.5f)] public float breathVariation = 0.16f;
        [Tooltip("x: speed, m/s. y: how out of breath moving at that speed makes him in the end, 0..1.")]
        public AnimationCurve effort = DefaultEffort();
        [Tooltip("Seconds to get out of breath, and to calm down again.")]
        public Vector2 effortSeconds = new Vector2(4f, 9f);

        [Header("Things carried in view (FPCCarriedMotion)")]
        [Tooltip("Share of the head's movement that hands and held things go along with. 1 = glued to the screen, 0 = they stay where they were in the world.")]
        [Range(0f, 1f)] public float carriedShare = 0.72f;
        [Tooltip("Seconds they come after the head.")]
        [Min(0.005f)] public float carriedLag = 0.03f;

        /// <summary>Falls from its highest at 0.76, fastest as the foot lands, lowest at 0.17, then a slow lift.</summary>
        public static AnimationCurve DefaultStepDrop() => new AnimationCurve(
            new Keyframe(0f, -0.55f, -3.6f, -3.6f),
            new Keyframe(0.17f, -1f, 0f, 0f),
            new Keyframe(0.76f, 0f, 0f, 0f),
            new Keyframe(1f, -0.55f, -3.6f, -3.6f));

        /// <summary>Over the left foot at a quarter, over the right at three quarters.</summary>
        public static AnimationCurve DefaultStepSway() => new AnimationCurve(
            new Keyframe(0f, 0f, -6f, -6f),
            new Keyframe(0.25f, -1f, 0f, 0f),
            new Keyframe(0.5f, 0f, 6f, 6f),
            new Keyframe(0.75f, 1f, 0f, 0f),
            new Keyframe(1f, 0f, -6f, -6f));

        /// <summary>About 2 dips a second when walking, 2.5 to 3 when running.</summary>
        public static AnimationCurve DefaultStrideLength() => Line(new Vector2(0f, 0.5f), new Vector2(1f, 0.95f), new Vector2(2.5f, 2.5f), new Vector2(4.5f, 4.07f), new Vector2(7.5f, 6.1f));
        public static AnimationCurve DefaultDropHeight() => Line(new Vector2(0f, 0f), new Vector2(1f, 0.01f), new Vector2(2.5f, 0.02f), new Vector2(4.5f, 0.028f), new Vector2(7.5f, 0.046f));
        public static AnimationCurve DefaultSwayWidth() => Line(new Vector2(0f, 0f), new Vector2(1f, 0.004f), new Vector2(2.5f, 0.008f), new Vector2(4.5f, 0.011f), new Vector2(7.5f, 0.016f));
        public static AnimationCurve DefaultLeanAngle() => Line(new Vector2(0f, 0f), new Vector2(2.5f, 0.22f), new Vector2(4.5f, 0.4f), new Vector2(7.5f, 0.75f));

        /// <summary>Down once and back up, slower than it went down.</summary>
        public static AnimationCurve DefaultSettle() => new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 0f),
            new Keyframe(0.32f, -1f, 0f, 0f),
            new Keyframe(1f, 0f, 0f, 0f));
        public static AnimationCurve DefaultSettleDepth() => Line(new Vector2(0f, 0f), new Vector2(1.5f, 0f), new Vector2(4.5f, 0.012f), new Vector2(7.5f, 0.022f));

        /// <summary>In quicker than out, then a short rest.</summary>
        public static AnimationCurve DefaultBreath() => new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 0f),
            new Keyframe(0.4f, 1f, 0f, 0f),
            new Keyframe(0.86f, 0.03f, -0.35f, -0.35f),
            new Keyframe(1f, 0f, 0f, 0f));

        public static AnimationCurve DefaultEffort() => new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 0f), new Keyframe(4.5f, 0.12f, 0.06f, 0.06f), new Keyframe(7.5f, 1f, 0f, 0f));

        // Straight from point to point.
        private static AnimationCurve Line(params Vector2[] points)
        {
            var keys = new Keyframe[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                float before = i > 0 ? Slope(points[i - 1], points[i]) : 0f, after = i < points.Length - 1 ? Slope(points[i], points[i + 1]) : 0f;
                keys[i] = new Keyframe(points[i].x, points[i].y, before, after);
            }
            return new AnimationCurve(keys);
        }

        private static float Slope(Vector2 a, Vector2 b) => (b.y - a.y) / (b.x - a.x);
    }
}
