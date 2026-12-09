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

        [Tooltip("Farthest a planted foot gets ahead of or behind its hip while moving, metres: a foot lands this far ahead and lifts this far behind. Keep it within what the legs reach: where Cadence asks for longer strides than this, the planted foot slides along with the body.")]
        [Min(0.02f)] public float stepReach = 0.28f;

        [Tooltip("Moving: a planted foot farther than this from its rest spot under the hip steps at once, whatever the rhythm (speeding up, turning fast), metres. Keep it a little above Step Reach.")]
        [Min(0.05f)] public float maxReach = 0.4f;

        [Tooltip("x: movement speed, m/s. y: steps per second (both feet). Fewer steps than the speed needs at Step Reach make the planted foot slide along with the body, so the legs never stretch.")]
        public AnimationCurve cadence = DefaultCadence();

        [Tooltip("Standing still: a foot farther than this (metres) from its rest spot under the hip steps back to it, e.g. after turning on the spot.")]
        [Min(0.01f)] public float idleTolerance = 0.16f;

        /// <summary>About 1.8 steps a second walking slowly, 2.6 at a 4.5 m/s jog, 3.2 at a 7.5 m/s run.</summary>
        public static AnimationCurve DefaultCadence() => new AnimationCurve(
            new Keyframe(0f, 1.6f, 0f, 0.2f),
            new Keyframe(1.5f, 1.9f, 0.22f, 0.22f),
            new Keyframe(4.5f, 2.6f, 0.21f, 0.21f),
            new Keyframe(7.5f, 3.2f, 0.18f, 0.18f));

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
