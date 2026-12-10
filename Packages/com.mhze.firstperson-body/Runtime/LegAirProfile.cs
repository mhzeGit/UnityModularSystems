using UnityEngine;

namespace MHZE.FirstPersonBody
{
    /// <summary>
    /// How <see cref="FirstPersonLegs"/> moves off the ground, as editable curves: the pose in the air (knees tucked up while
    /// rising, legs reaching down while falling, one foot ahead of the other, pedalling on a long fall), the knees giving on
    /// landing, and the feet on a wall while climbing. Read when each jump, fall or climb starts: edits in Play Mode apply
    /// from the next one.
    /// </summary>
    [CreateAssetMenu(menuName = "MHZE/First Person Body/Leg Air Profile", fileName = "LegAirProfile")]
    public sealed class LegAirProfile : ScriptableObject
    {
        [Header("Jumping and falling")]
        [Tooltip("x: vertical speed, m/s (+ up). y: how far the feet are drawn up toward the hips, as a share of Tuck Height. Rising tucks the knees up; falling fast reaches the legs down for the ground.")]
        public AnimationCurve tuck = DefaultTuck();

        [Tooltip("How high the feet are drawn up at tuck 1, metres.")]
        [Min(0f)] public float tuckHeight = 0.3f;

        [Tooltip("How far forward the feet move at tuck 1 (knees up in front), metres.")]
        public float tuckForward = 0.1f;

        [Tooltip("x: seconds in the air. y: share of Split Distance: the foot that pushed off swings back, the other forward, like a stride held in the air.")]
        public AnimationCurve split = DefaultSplit();

        [Tooltip("How far each foot is ahead of or behind its rest spot at split 1, metres.")]
        [Min(0f)] public float splitDistance = 0.18f;

        [Tooltip("Toes point down this many degrees in the air.")]
        [Range(0f, 60f)] public float toePoint = 22f;

        [Tooltip("The feet trail the body's horizontal movement by this many seconds of it.")]
        [Min(0f)] public float trail = 0.04f;

        [Tooltip("How quickly the feet move into the air pose, per second.")]
        [Min(0.1f)] public float follow = 12f;

        [Header("Long fall")]
        [Tooltip("Seconds of falling before the legs start to pedal.")]
        [Min(0f)] public float pedalAfter = 0.4f;

        [Tooltip("Seconds for one pedal (both feet round once).")]
        [Min(0.1f)] public float pedalPeriod = 0.75f;

        [Tooltip("x: time along one pedal, 0..1, looping. y: -1..1, how far forward the left foot is (the right foot mirrors it), as a share of Pedal Distance. The forward foot also lifts.")]
        public AnimationCurve pedal = DefaultPedal();

        [Tooltip("How far the feet pedal forward and back, metres.")]
        [Min(0f)] public float pedalDistance = 0.16f;

        [Header("Landing")]
        [Tooltip("x: time since touching down, as a share of Land Time. y: share of the dip: the hips sink and the knees bend, then stand back up.")]
        public AnimationCurve landDip = DefaultLandDip();

        [Tooltip("Seconds the landing dip lasts.")]
        [Min(0.01f)] public float landTime = 0.35f;

        [Tooltip("Metres the hips sink per m/s of fall speed when landing, up to Max Land Dip.")]
        [Min(0f)] public float dipPerSpeed = 0.022f;

        [Tooltip("Deepest landing dip, metres.")]
        [Min(0f)] public float maxLandDip = 0.15f;

        [Header("Climbing")]
        [Tooltip("Off the ground and hanging still this long (seconds) with a wall in front counts as climbing (a ladder, a climbing wall): the feet go onto the wall.")]
        [Min(0f)] public float climbAfter = 0.2f;

        [Tooltip("Farthest a wall in front can be from the player's centre to climb on it, metres.")]
        [Min(0.1f)] public float wallReach = 1.5f;

        [Tooltip("Climbing, the hips lean in toward the wall until they are this far from it (measured at hip height from the player's centre), metres, so the feet reach a wall the player hangs far from.")]
        [Min(0f)] public float wallGap = 0.45f;

        [Tooltip("Farthest the hips lean in toward the wall, metres.")]
        [Min(0f)] public float maxLean = 0.5f;

        [Tooltip("Rest height of a foot on the wall above the player's feet, metres. Keep it low, under the hips: the hands grip about 1 m above the feet.")]
        public float footHeight = 0.15f;

        [Tooltip("A foot on the wall steps once the body has carried it this far below its rest height, metres, or at once when the leg can no longer reach it (and, climbing down, once it is this far above Hold Search).")]
        [Min(0.05f)] public float stepReach = 0.3f;

        [Tooltip("How far above a foot's rest height to look for a rung or ledge top to stand on, metres; the one nearest the rest height is used. None found: the toes press on the wall at the rest height.")]
        [Min(0f)] public float holdSearch = 0.5f;

        [Tooltip("How far below a foot's rest height to look for a rung or ledge top, metres. Keep it small: a hold low under the body is soon out of reach.")]
        [Min(0f)] public float holdBelow = 0.15f;

        [Tooltip("Seconds one climbing step takes. Its travel, lift (out from the wall) and roll curves are the Leg Step Profile's.")]
        [Min(0.05f)] public float stepTime = 0.28f;

        [Tooltip("Falling faster than this, m/s, lets go of the wall.")]
        [Min(0.1f)] public float letGoSpeed = 3f;

        /// <summary>Knees up while rising, eased out at the top, legs reaching down for the ground when falling fast.</summary>
        public static AnimationCurve DefaultTuck() => new AnimationCurve(
            new Keyframe(-8f, 0f, 0f, 0f),
            new Keyframe(-2.5f, 0.25f, 0.08f, 0.08f),
            new Keyframe(0f, 0.55f, 0.12f, 0.12f),
            new Keyframe(3f, 1f, 0f, 0f));

        /// <summary>Scissor out quickly after take-off and hold.</summary>
        public static AnimationCurve DefaultSplit() => new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 6f),
            new Keyframe(0.22f, 1f, 0f, 0f),
            new Keyframe(1f, 0.8f, 0f, 0f));

        /// <summary>One smooth back-and-forth.</summary>
        public static AnimationCurve DefaultPedal() => new AnimationCurve(
            new Keyframe(0f, 0f, 6.3f, 6.3f),
            new Keyframe(0.25f, 1f, 0f, 0f),
            new Keyframe(0.75f, -1f, 0f, 0f),
            new Keyframe(1f, 0f, 6.3f, 6.3f));

        /// <summary>Sink fast, stand back up slower.</summary>
        public static AnimationCurve DefaultLandDip() => new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 8f),
            new Keyframe(0.22f, 1f, 0f, 0f),
            new Keyframe(1f, 0f, 0f, 0f));

        private static LegAirProfile _fallback;

        /// <summary>A shared instance with the defaults, for a legs component without a profile asset.</summary>
        public static LegAirProfile Fallback
        {
            get
            {
                if (_fallback == null)
                {
                    _fallback = CreateInstance<LegAirProfile>();
                    _fallback.hideFlags = HideFlags.HideAndDontSave;
                }
                return _fallback;
            }
        }
    }
}
