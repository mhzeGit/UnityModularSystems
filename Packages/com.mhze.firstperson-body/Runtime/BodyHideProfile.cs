using UnityEngine;

namespace MHZE.FirstPersonBody
{
    /// <summary>
    /// How <see cref="FirstPersonLegs"/> leaves the view when it hides (sitting, a deep crouch or crawl, lying on the floor)
    /// and comes back when shown. One curve: x = normalized time over <see cref="duration"/>, y = how far back the body has
    /// moved as a fraction of <see cref="distance"/>, 0 = in place, 1 = fully back. The body hides when x reaches 1; showing
    /// plays the same curve backwards from there. Read when each hide or show starts.
    /// </summary>
    [CreateAssetMenu(menuName = "MHZE/First Person Body/Body Hide Profile", fileName = "BodyHideProfile")]
    public sealed class BodyHideProfile : ScriptableObject
    {
        [Tooltip("Seconds to move fully back (and, played backwards, fully back in).")]
        [Min(0.01f)] public float duration = 0.35f;

        [Tooltip("x: time 0..1. y: share of Distance the body has moved back, 0 = in place, 1 = fully back. The body disappears at x = 1; showing runs the curve from x = 1 to 0.")]
        public AnimationCurve move = DefaultMove();

        [Tooltip("How far back the body moves before it disappears, metres.")]
        [Min(0f)] public float distance = 0.7f;

        /// <summary>Ease in: starts slowly and speeds away (played backwards, it arrives fast and settles).</summary>
        public static AnimationCurve DefaultMove() => new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 0f),
            new Keyframe(1f, 1f, 2f, 0f));

        private static BodyHideProfile _fallback;

        /// <summary>A shared instance with the defaults, for a legs component without a profile asset.</summary>
        public static BodyHideProfile Fallback
        {
            get
            {
                if (_fallback == null)
                {
                    _fallback = CreateInstance<BodyHideProfile>();
                    _fallback.hideFlags = HideFlags.HideAndDontSave;
                }
                return _fallback;
            }
        }
    }
}
