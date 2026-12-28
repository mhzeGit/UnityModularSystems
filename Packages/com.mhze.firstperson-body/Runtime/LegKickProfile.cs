using UnityEngine;

namespace MHZE.FirstPersonBody
{
    /// <summary>
    /// A kick of <see cref="FirstPersonLegs"/> (<see cref="FirstPersonLegs.Kick"/>): one foot leaves the ground, comes up with the knee,
    /// drives to a point with the sole ahead, and goes back. Every curve runs over the time of the kick, x = 0..1.
    /// Read when each kick starts.
    /// </summary>
    [CreateAssetMenu(menuName = "MHZE/First Person Body/Leg Kick Profile", fileName = "LegKickProfile")]
    public sealed class LegKickProfile : ScriptableObject
    {
        [Tooltip("Seconds from the foot leaving the ground until it stands again.")]
        [Min(0.05f)] public float duration = 0.45f;

        [Tooltip("When the foot is at its target, as a share of the time. The game lands its blow here.")]
        [Range(0.05f, 0.95f)] public float contact = 0.4f;

        [Tooltip("x: time 0..1. y: how far the foot has gone from where it stands to the target, 0..1 (a little over 1 drives through).")]
        public AnimationCurve reach = DefaultReach();

        [Tooltip("x: time 0..1. y: share of Chamber the foot is raised above its straight way: the knee comes up first.")]
        public AnimationCurve chamber = DefaultChamber();
        [Min(0f)] public float chamberHeight = 0.22f;

        [Tooltip("x: time 0..1. y: share of Hips Forward and Hips Up: the hips go into the kick.")]
        public AnimationCurve hips = DefaultHips();
        public float hipsForward = 0.2f;
        public float hipsUp = 0.06f;

        [Tooltip("How far the toes come up so that the sole faces what is kicked, degrees.")]
        [Range(0f, 110f)] public float soleAhead = 70f;

        public static AnimationCurve DefaultReach() => new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 0f),
            new Keyframe(0.2f, 0.22f, 2.2f, 2.2f),
            new Keyframe(0.4f, 1f, 2.5f, 0f),
            new Keyframe(0.55f, 0.96f, -0.6f, -0.6f),
            new Keyframe(1f, 0f, -0.4f, 0f));

        public static AnimationCurve DefaultChamber() => new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 7f),
            new Keyframe(0.2f, 1f, 0f, 0f),
            new Keyframe(0.42f, 0.1f, -3f, 0f),
            new Keyframe(0.7f, 0.6f, 0f, 0f),
            new Keyframe(1f, 0f, -2.5f, 0f));

        public static AnimationCurve DefaultHips() => new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 0f),
            new Keyframe(0.4f, 1f, 0f, 0f),
            new Keyframe(1f, 0f, -0.5f, 0f));

        private static LegKickProfile _fallback;

        /// <summary>A shared instance with the defaults, for a kick without a profile asset.</summary>
        public static LegKickProfile Fallback
        {
            get
            {
                if (_fallback == null)
                {
                    _fallback = CreateInstance<LegKickProfile>();
                    _fallback.hideFlags = HideFlags.HideAndDontSave;
                }
                return _fallback;
            }
        }
    }
}
