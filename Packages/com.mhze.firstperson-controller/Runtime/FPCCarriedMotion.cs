using UnityEngine;

namespace MHZE.FirstPersonController
{
    /// <summary>
    /// For something carried in front of the player's camera (an arm rig, a torch, a held weapon) that is a child of it: with
    /// the camera's head motion it would be glued to the screen, so this gives it a weight of its own. It comes after the
    /// head and swings a little past it, the way hands do (the carried values of <see cref="FPCHeadMotionProfile"/>). The
    /// shift is put on just before the picture is drawn and taken off before anything runs in the next frame, so whatever
    /// poses the object itself never sees it.
    /// </summary>
    [DefaultExecutionOrder(-30000)]
    [DisallowMultipleComponent]
    [AddComponentMenu("MHZE/First Person/Carried Motion")]
    public sealed class FPCCarriedMotion : MonoBehaviour
    {
        [Tooltip("The player who carries it.")]
        [SerializeField] private FirstPersonController controller;

        private Vector3 _position;
        private Quaternion _rotation;
        private bool _on;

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
            if (eyes == null || controller.HeadMotion == null || transform.parent == null || !transform.IsChildOf(eyes.transform)) return; // put down, not carried
            Vector3 shift = controller.CarriedMotion, turn = controller.HeadMotion.CarriedTurn;
            if (shift == Vector3.zero && turn == Vector3.zero) return;

            _position = transform.localPosition;
            _rotation = transform.localRotation;
            _on = true;
            Transform view = eyes.transform;
            Quaternion swing = view.rotation * Quaternion.Euler(turn) * Quaternion.Inverse(view.rotation); // about the eyes
            transform.SetPositionAndRotation(view.position + swing * (transform.position - view.position) + shift, swing * transform.rotation);
        }

        private void TakeOff()
        {
            if (!_on) return;
            _on = false;
            transform.localPosition = _position;
            transform.localRotation = _rotation;
        }
    }
}
