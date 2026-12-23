using MHZE.FirstPersonController;
using UnityEngine;

namespace MHZE.FirstPersonBody
{
    using FirstPersonController = MHZE.FirstPersonController.FirstPersonController;

    /// <summary>
    /// Connects <see cref="FirstPersonLegs"/> to the MHZE First Person Controller it sits under: the hips follow the
    /// controller's camera pivot down when crouching, the body moves with the controller's smoothed camera so it stays put
    /// in view, the legs know when he stands (steep stairs), and the body is hidden while the player sits on a
    /// <see cref="FirstPersonSeat"/> (standing legs would poke through the chair).
    /// </summary>
    [RequireComponent(typeof(FirstPersonLegs))]
    [DisallowMultipleComponent]
    public sealed class FirstPersonBodyLink : MonoBehaviour
    {
        [Tooltip("Empty: the controller on a parent.")]
        [SerializeField] private FirstPersonController controller;
        [Tooltip("The eyes the hips follow down when crouching. Empty: the controller's child named CameraPivot, else the player camera's parent.")]
        [SerializeField] private Transform cameraPivot;

        private FirstPersonLegs _legs;
        private FirstPersonSeat _seat;

        private void Start()
        {
            _legs = GetComponent<FirstPersonLegs>();
            if (controller == null) controller = GetComponentInParent<FirstPersonController>();
            if (controller == null) return;
            if (cameraPivot == null) cameraPivot = controller.transform.Find("CameraPivot"); // the controller's own default name
            if (cameraPivot == null && controller.PlayerCamera != null && controller.PlayerCamera.transform.IsChildOf(controller.transform))
                cameraPivot = controller.PlayerCamera.transform.parent;
            if (cameraPivot != null) _legs.Eye = cameraPivot;
            // The controller smooths its camera after the pivot: the body keeps still in that camera's view.
            if (_legs.View == null && controller.PlayerCamera != null) _legs.View = controller.PlayerCamera.transform;
            _seat = controller.GetComponent<FirstPersonSeat>();
        }

        private void Update()
        {
            if (_legs == null || controller == null) return;
            if (_seat == null) _seat = controller.GetComponent<FirstPersonSeat>(); // added on first use
            _legs.Standing = controller.IsGrounded && !controller.IsBodyHeld; // held, the controller's last word is old
            _legs.Visible = _seat == null || (!_seat.IsSeated && !_seat.IsTransitioning);
        }
    }
}
