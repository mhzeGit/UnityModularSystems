using UnityEngine;

namespace MHZE.FirstPersonController
{
    /// <summary>
    /// For something carried in front of the player's camera (an arm rig, a torch, a held weapon) that is a child of it: with
    /// the camera's head motion it would be glued to the screen, so this lets it go along only partly and a moment later, the
    /// way hands do (<see cref="FPCHeadMotionProfile.carriedShare"/>, <see cref="FPCHeadMotionProfile.carriedLag"/>). The
    /// shift is put on just before the picture is drawn and taken off before anything runs in the next frame, so whatever
    /// poses the object itself never sees it. Not for things that have a walking motion of their own.
    /// </summary>
    [DefaultExecutionOrder(-30000)]
    [DisallowMultipleComponent]
    [AddComponentMenu("MHZE/First Person/Carried Motion")]
    public sealed class FPCCarriedMotion : MonoBehaviour
    {
        [Tooltip("The player who carries it.")]
        [SerializeField] private FirstPersonController controller;

        private Vector3 _shift;

        /// <summary>Lets a thing under this player's camera go along with their head motion; safe to call again.</summary>
        public static FPCCarriedMotion On(GameObject carriedThing, FirstPersonController by)
        {
            if (carriedThing == null) return null;
            if (!carriedThing.TryGetComponent(out FPCCarriedMotion motion)) motion = carriedThing.AddComponent<FPCCarriedMotion>();
            motion.controller = by;
            return motion;
        }

        private void OnEnable() => Application.onBeforeRender += PutOn;

        private void OnDisable()
        {
            Application.onBeforeRender -= PutOn;
            TakeOff();
        }

        private void Update() => TakeOff();

        private void PutOn()
        {
            TakeOff();
            Camera eyes = controller != null ? controller.PlayerCamera : null;
            if (eyes == null || transform.parent == null || !transform.IsChildOf(eyes.transform)) return; // put down, not carried
            _shift = transform.parent.InverseTransformVector(controller.CarriedMotion);
            transform.localPosition += _shift;
        }

        private void TakeOff()
        {
            if (_shift == Vector3.zero) return;
            transform.localPosition -= _shift;
            _shift = Vector3.zero;
        }
    }
}
