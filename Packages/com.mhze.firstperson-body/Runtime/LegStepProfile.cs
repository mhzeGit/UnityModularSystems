using UnityEngine;

namespace MHZE.FirstPersonBody
{
    /// <summary>
    /// How one step of <see cref="FirstPersonLegs"/> moves, as editable curves. A step is one foot's swing from where it
    /// lifted to where it lands. All three curves share the x axis: normalized swing time, 0 = the foot lifts, 1 = it lands
    /// (the footstep: sound, dust, <see cref="FirstPersonLegs.Stepped"/>). <see cref="travel"/> is how far along the way the
    /// foot is, <see cref="lift"/> how high it is, <see cref="roll"/> how the sole tilts (push off on the toes, land on the
    /// heel). They are three channels of one motion, so one graph each. Read when each step starts: edits in Play Mode
    /// apply from the next step.
    /// </summary>
    [CreateAssetMenu(menuName = "MHZE/First Person Body/Leg Step Profile", fileName = "LegStepProfile")]
    public sealed class LegStepProfile : ScriptableObject
    {
        [Tooltip("Longest a foot is in the air for one step. Faster movement plants each foot for less time and swings it quicker, so one foot is always on the ground.")]
        [Min(0.05f)] public float duration = 0.34f;

        [Tooltip("x: swing time 0..1. y: progress from the lift point (0) to the landing point (1). Above 1 overshoots then settles.")]
        public AnimationCurve travel = DefaultTravel();

        [Tooltip("x: swing time 0..1. y: foot height as a fraction of Lift Height, 0 = on the ground. Must end at 0: the foot lands at x = 1.")]
        public AnimationCurve lift = DefaultLift();

        [Tooltip("x: swing time 0..1. y: sole tilt as a fraction of Roll Degrees; +1 = toes down (push off), -1 = toes up (heel strike), 0 = flat.")]
        public AnimationCurve roll = DefaultRoll();

        [Tooltip("Peak foot height in metres (lift curve y = 1). Short steps lift less.")]
        [Min(0f)] public float liftHeight = 0.13f;

        [Tooltip("Sole tilt in degrees at roll curve y = 1.")]
        [Range(0f, 80f)] public float rollDegrees = 28f;

        [Tooltip("Moving: a foot lands this far ahead of its rest spot under the hip and stays planted until the body has carried it this far behind, metres. Longer means fewer, longer steps; keep it within what the legs reach (the hips dip up to Max Stride Drop to help).")]
        [Min(0.02f)] public float stepReach = 0.4f;

        [Tooltip("Moving: a planted foot is never left farther than this from its rest spot, metres: it steps at once (a fast turn), or the other foot lands sooner. Keep it a little above Step Reach.")]
        [Min(0.05f)] public float maxReach = 0.5f;

        [Tooltip("Moving: a swing takes at most this share of a foot's planted time; for the rest both feet are on the ground, so it reads as a walk, not a hop. Higher = longer strides, fewer steps.")]
        [Range(0.3f, 1f)] public float swingShare = 0.85f;

        [Tooltip("Longest a foot stays planted while moving, seconds. Slow walking takes shorter steps at this rhythm.")]
        [Min(0.05f)] public float maxStanceTime = 0.45f;

        [Tooltip("Standing still: a foot farther than this (metres) from its rest spot under the hip steps back to it, e.g. after turning on the spot.")]
        [Min(0.01f)] public float idleTolerance = 0.16f;

        [Header("Running: both feet off the ground")]
        [Tooltip("x: speed, m/s. y: the most steps he takes in a second. When steps of Step Reach alone would need more, both feet leave the ground for a moment between two steps and each step carries him farther, as in a run. 0, or no keys = never: one foot is always down.")]
        public AnimationCurve mostSteps = new AnimationCurve();
        [Tooltip("Metres the feet lift higher on top of Lift Height when they swing with both feet off the ground (the heels kick up in a run).")]
        [Min(0f)] public float runLiftHeight = 0f;

        [Header("No two steps alike")]
        [Tooltip("How much the time between two steps differs, as a share (0.05 = up to 5 % sooner or later). 0 = a machine.")]
        [Range(0f, 0.3f)] public float timingVariation = 0f;
        [Tooltip("How much harder or softer one step lands than another, as a share. It goes out with the step (FootStep.Weight): the sound follows it, and a head motion can.")]
        [Range(0f, 0.5f)] public float weightVariation = 0f;
        [Tooltip("One step in about this many is a heavy one. 0 = none.")]
        [Min(0f)] public float heavyEvery = 0f;
        [Tooltip("Weight of a heavy step; 1 = an ordinary one.")]
        [Range(1f, 2f)] public float heavyWeight = 1.35f;
        [Tooltip("The two differences above grow by this much on stairs, and by as much again when he is exhausted (FirstPersonLegs.Roughness = 1).")]
        [Min(0f)] public float roughGround = 1f;

        [Header("Stopping")]
        [Tooltip("Seconds of each of the quick small steps that bring his feet back under him just after he stopped. 0 = Duration, as when he turns on the spot.")]
        [Min(0f)] public float stopStepDuration = 0f;

        /// <summary>Ease in and out from the lift point to the landing point.</summary>
        public static AnimationCurve DefaultTravel() => new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 0.4f),
            new Keyframe(0.55f, 0.62f, 1.6f, 1.6f),
            new Keyframe(1f, 1f, 0.2f, 0f));

        /// <summary>Lift quickly, peak a little before the middle, come down with some speed so the landing reads.</summary>
        public static AnimationCurve DefaultLift() => new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 4.5f),
            new Keyframe(0.4f, 1f, 0f, 0f),
            new Keyframe(1f, 0f, -2.8f, 0f));

        /// <summary>Toes down on push-off, heel first on the way down, flat on landing.</summary>
        public static AnimationCurve DefaultRoll() => new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 7f),
            new Keyframe(0.18f, 1f, 0f, 0f),
            new Keyframe(0.8f, -0.6f, 0f, 0f),
            new Keyframe(1f, 0f, 4f, 0f));

        private static LegStepProfile _fallback;

        /// <summary>A shared instance with the defaults, for a legs component without a profile asset.</summary>
        public static LegStepProfile Fallback
        {
            get
            {
                if (_fallback == null)
                {
                    _fallback = CreateInstance<LegStepProfile>();
                    _fallback.hideFlags = HideFlags.HideAndDontSave;
                }
                return _fallback;
            }
        }
    }
}
