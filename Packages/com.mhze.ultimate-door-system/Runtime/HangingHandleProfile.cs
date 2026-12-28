using UnityEngine;

namespace MHZE.UltimateDoorSystem
{
    /// <summary>
    /// The numbers of a <see cref="HangingHandle"/>: how heavy its swing feels, how much the door's movement throws it,
    /// how it comes to rest, and the optional clink of the ring on its plate. The defaults are heavy iron: a few short
    /// swings, a small bounce off the plate, then still.
    /// </summary>
    [CreateAssetMenu(menuName = "MHZE/Ultimate Door System/Hanging Handle Profile", fileName = "HangingHandleProfile")]
    public class HangingHandleProfile : ScriptableObject
    {
        [Header("Swing")]
        [Tooltip("Downward pull in metres per second squared.")]
        public float gravity = 9.81f;
        [Tooltip("1 = the swing time of a real ring of this size. Above 1 is slower and reads heavier, below 1 quicker.")]
        [Min(0.3f)] public float swingSlowness = 1.1f;
        [Tooltip("How much of the door's own movement throws the ring (1 = all of it, as in a real room; less keeps it heavy).")]
        [Range(0f, 1.5f)] public float doorPush = 0.45f;
        [Tooltip("The fastest handle movement that is taken into account, in metres per second. A slam faster than this throws the ring no harder.")]
        [Min(0.1f)] public float maxPushSpeed = 3.5f;

        [Header("Coming to rest")]
        [Tooltip("Air and eye drag per second: higher stops the swinging sooner.")]
        [Min(0f)] public float damping = 1.5f;
        [Tooltip("Rubbing of the ring in its eye, in radians per second squared. It ends the last small swings.")]
        [Min(0f)] public float friction = 2f;
        [Tooltip("Share of the speed kept when the ring hits its plate and bounces off.")]
        [Range(0f, 0.8f)] public float plateBounce = 0.28f;

        [Header("Limits")]
        [Tooltip("The farthest the ring lifts away from its plate, in degrees.")]
        [Range(10f, 170f)] public float maxAngle = 95f;
        [Tooltip("The farthest the ring sways sideways in its eye, in degrees.")]
        [Range(0f, 60f)] public float maxSide = 14f;

        [Header("A hand on the door")]
        [Tooltip("Speed the ring is flicked with, away from its plate, when somebody uses the door from its side (radians per second).")]
        [Min(0f)] public float tugSpeed = 4f;

        [Header("Clink on the plate")]
        [Tooltip("Off: the ring is silent.")]
        public bool clink;
        [Tooltip("Real recordings of iron on iron, one is picked at random.")]
        public AudioClip[] clinks;
        [Range(0f, 1f)] public float clinkVolume = 0.2f;
        [Tooltip("Only a hit faster than this is heard (radians per second); the volume grows from there.")]
        [Min(0f)] public float clinkFrom = 1.5f;

        private static HangingHandleProfile _default;

        /// <summary>Runtime fallback with the defaults above.</summary>
        public static HangingHandleProfile Default
        {
            get
            {
                if (_default == null)
                {
                    _default = CreateInstance<HangingHandleProfile>();
                    _default.hideFlags = HideFlags.HideAndDontSave;
                }
                return _default;
            }
        }
    }
}
