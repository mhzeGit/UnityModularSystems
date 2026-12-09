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
        [Tooltip("Seconds a foot is in the air for one step at a slow walk. Faster movement shortens it so the swing never takes more than Max Swing Share of the stride.")]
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

        [Tooltip("Longest stride in metres: how far the body moves while one foot does a full cycle (one left and one right step). Faster than that and the feet step more often instead of farther; keep it within what the legs reach.")]
        [Min(0.1f)] public float strideLength = 1.2f;

        [Tooltip("Slowest stride cycle in seconds (one left and one right step) when walking slowly; slow walking takes shorter strides at this rhythm.")]
        [Min(0.1f)] public float slowestCycle = 0.95f;

        [Tooltip("Most of a stride cycle one foot may spend in the air (0..0.5). The rest of the time it is planted.")]
        [Range(0.1f, 0.5f)] public float maxSwingShare = 0.42f;

        [Tooltip("Standing still: a foot farther than this (metres) from its rest spot under the hip steps back to it, e.g. after turning on the spot.")]
        [Min(0.01f)] public float idleTolerance = 0.16f;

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
