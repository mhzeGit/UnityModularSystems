// Reads input action references and exposes clean polling values (MoveInput, LookInput, edge-detect flags for jump/crouch, hold states for sprint/crouch). Also fires events for jump and crouch press/release. Must be polled each frame and consumed at the end to clear one-shot flags.

using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MHZE.FirstPersonController
{
    /// <summary>
    /// Reads input actions and exposes clean polling values and edge-detect events.
    /// </summary>
    public class FPCInput
    {
        // Action references (assigned by the controller)
        public InputActionReference moveAction;
        public InputActionReference lookAction;
        public InputActionReference jumpAction;
        public InputActionReference crouchAction;
        public InputActionReference sprintAction;

        // --- Polled values ---------------------------------------

        /// <summary>WASD / left-stick value this frame.</summary>
        public Vector2 MoveInput { get; private set; }

        /// <summary>Mouse / right-stick value this frame.</summary>
        public Vector2 LookInput { get; private set; }

        /// <summary>
        /// True when the look value comes from a stick (gamepad or joystick): a deflection held over time, not a
        /// mouse delta. FPCLook turns it into degrees per second.
        /// </summary>
        public bool LookFromStick { get; private set; }

        /// <summary>True on the frame the jump button was pressed.</summary>
        public bool JumpPressed { get; private set; }

        /// <summary>True while the jump button is held.</summary>
        public bool JumpHeld { get; private set; }

        /// <summary>True on the frame the crouch button was pressed.</summary>
        public bool CrouchPressed { get; private set; }

        /// <summary>True while crouch is wanted: the button is held, a gamepad toggle is on, or the game keeps him down.</summary>
        public bool CrouchHeld => CrouchButton || keepCrouched;

        /// <summary>The player's own part of <see cref="CrouchHeld"/>: the button is held or a gamepad toggle is on.</summary>
        public bool CrouchButton => crouchButtonHeld || crouchLatched;

        /// <summary>The crouch button went down since the last frame, also when it is up again already. Right at any moment of the frame.</summary>
        public bool CrouchButtonPressed => crouchEnabled && !Still && crouchAction != null && crouchAction.action.WasPressedThisFrame();

        /// <summary>The jump button went down since the last frame. Right at any moment of the frame.</summary>
        public bool JumpButtonPressed => jumpEnabled && !Still && jumpAction != null && jumpAction.action.WasPressedThisFrame();

        /// <summary>True while running is wanted: the button is held or a gamepad toggle is on; with <see cref="runsByDefault"/> while it is not.</summary>
        public bool SprintHeld { get; private set; }

        /// <summary>Jump was released this frame.</summary>
        public bool JumpReleased { get; private set; }

        /// <summary>Crouch was released this frame.</summary>
        public bool CrouchReleased { get; private set; }

        // --- Gamepad toggles --------------------------------------

        /// <summary>A gamepad press switches crouch on and off; keyboard buttons stay as they are.</summary>
        public bool toggleCrouchOnGamepad;

        /// <summary>A gamepad press switches sprint on until it is pressed again or the player stops moving.</summary>
        public bool toggleSprintOnGamepad;

        /// <summary>
        /// Moving means running, without a button. The sprint button makes the player walk then: while it is held, on a gamepad with
        /// the toggle until it is pressed again or the player stops.
        /// </summary>
        public bool runsByDefault;

        /// <summary>With <see cref="runsByDefault"/>: the sprint button makes the player walk. False = it does nothing.</summary>
        public bool sprintButtonWalks = true;

        /// <summary>Crouch is held on every device: no toggle, whatever <see cref="toggleCrouchOnGamepad"/> says.</summary>
        public bool holdToCrouch;

        /// <summary>The game keeps him down, as if the button were held.</summary>
        public bool keepCrouched;

        /// <summary>How far a move stick has to be pushed for the full speed, 0..1. Keys are always full.</summary>
        public float fullStickAt = 1f;

        private bool crouchButtonHeld;
        private bool crouchLatched;
        private bool sprintLatched;     // the button's own way of going is on: running, or walking for one who runs by default
        private bool ranByDefault;
        private bool sprintHeldOver;    // still held from before runsByDefault changed: it means nothing until it is let go
        private bool wasMoving;

        // When the pointer is caught again it jumps to the middle of the window, and Windows reports that as mouse movement.
        private const int PointerJumpFrames = 2;
        private int pointerJump = PointerJumpFrames;
        private CursorLockMode pointerWas;

        private static bool IsPad(InputControl control) =>
            control != null && (control.device is Gamepad || control.device is Joystick);

        // --- Input lock flags ------------------------------------

        public bool jumpEnabled = true;
        public bool moveEnabled = true;
        public bool lookEnabled = true;
        public bool crouchEnabled = true;
        public bool sprintEnabled = true;

        /// <summary>Look reads as zero while true, whatever <see cref="lookEnabled"/> says (the controller's look holds).</summary>
        public bool lookHeld;

        public void SetAllInputsEnabled(bool enabled)
        {
            jumpEnabled = enabled;
            moveEnabled = enabled;
            lookEnabled = enabled;
            crouchEnabled = enabled;
            sprintEnabled = enabled;
        }

        // --- Events ----------------------------------------------

        public event Action OnJumpPressed;
        public event Action OnCrouchPressed;
        public event Action OnCrouchReleased;

        // --- Lifecycle -------------------------------------------

        public void Enable()
        {
            pointerJump = PointerJumpFrames;
            if (moveAction != null) moveAction.action.Enable();
            if (lookAction != null) lookAction.action.Enable();

            if (jumpAction != null)
            {
                jumpAction.action.Enable();
                jumpAction.action.started += OnJumpStarted;
                jumpAction.action.canceled += OnJumpCanceled;
            }

            if (crouchAction != null)
            {
                crouchAction.action.Enable();
                crouchAction.action.started += OnCrouchStarted;
                crouchAction.action.canceled += OnCrouchCanceled;
            }

            if (sprintAction != null) sprintAction.action.Enable();
        }

        public void Disable()
        {
            if (moveAction != null) moveAction.action.Disable();
            if (lookAction != null) lookAction.action.Disable();

            if (jumpAction != null)
            {
                jumpAction.action.started -= OnJumpStarted;
                jumpAction.action.canceled -= OnJumpCanceled;
                jumpAction.action.Disable();
            }

            if (crouchAction != null)
            {
                crouchAction.action.started -= OnCrouchStarted;
                crouchAction.action.canceled -= OnCrouchCanceled;
                crouchAction.action.Disable();
            }

            if (sprintAction != null) sprintAction.action.Disable();

            ResetState();
        }

        /// <summary>
        /// Poll continuous inputs.  Call once per frame at the start of the controller update.
        /// </summary>
        public void Poll()
        {
            if (Still)
            {
                // What he holds stays as it was. The pointer may be let go of and caught again meanwhile: that is no look.
                LookInput = Vector2.zero;
                WatchPointer();
                return;
            }

            if (moveAction != null)
                MoveInput = moveEnabled ? moveAction.action.ReadValue<Vector2>() : Vector2.zero;
            if (fullStickAt > 0f && fullStickAt < 1f)
                MoveInput = Vector2.ClampMagnitude(MoveInput / fullStickAt, 1f);

            if (lookAction != null)
            {
                LookInput = lookEnabled && !lookHeld ? lookAction.action.ReadValue<Vector2>() : Vector2.zero;
                InputDevice lookDevice = lookAction.action.activeControl?.device;
                if (lookDevice != null)
                    LookFromStick = !(lookDevice is Pointer);

                WatchPointer();
                if (pointerJump > 0)
                {
                    pointerJump--;
                    if (!LookFromStick) LookInput = Vector2.zero;
                }
            }

            if (sprintAction != null || runsByDefault || ranByDefault)
                PollSprint();

            if (jumpAction != null && jumpEnabled)
            {
                if (jumpAction.action.WasPressedThisFrame())
                {
                    JumpPressed = true;
                    OnJumpPressed?.Invoke();
                }
                JumpHeld = jumpAction.action.IsPressed();
                JumpReleased = jumpAction.action.WasReleasedThisFrame();
            }

            // Without toggles the button alone counts: what was switched on ends, and a release that nobody heard cannot keep him down.
            if (holdToCrouch && (crouchLatched || crouchButtonHeld))
            {
                crouchButtonHeld = crouchAction != null && crouchAction.action.IsPressed();
                crouchLatched = false;
            }

            if (crouchAction != null && crouchEnabled)
            {
                if (crouchAction.action.WasPressedThisFrame())
                {
                    CrouchPressed = true;
                    OnCrouchPressed?.Invoke();
                }
                CrouchReleased = crouchAction.action.WasReleasedThisFrame();
            }
        }

        // No time passes in this frame: the game stands still behind a pause menu, or has just gone on and its actions read nothing yet.
        private static bool Still => Application.isPlaying && Time.deltaTime <= 0f;

        private void WatchPointer()
        {
            if (Cursor.lockState == pointerWas) return;
            pointerWas = Cursor.lockState;
            pointerJump = PointerJumpFrames;
        }

        private void PollSprint()
        {
            InputAction action = sprintAction != null ? sprintAction.action : null;
            bool toggled = action != null && toggleSprintOnGamepad && IsPad(action.activeControl);
            bool held = action != null && action.IsPressed();
            if (runsByDefault != ranByDefault)
            {
                ranByDefault = runsByDefault;
                sprintLatched = false;
                sprintHeldOver = held;
            }

            if (!held) sprintHeldOver = false;

            // Stopping ends a toggled sprint; a press while standing still waits for the next move.
            bool moving = MoveInput.sqrMagnitude > 0.01f;
            if (wasMoving && !moving) sprintLatched = false;
            wasMoving = moving;

            if (sprintEnabled && action != null && action.WasPressedThisFrame())
            {
                sprintLatched = toggled && !sprintLatched;
                if (sprintLatched && !runsByDefault) crouchLatched = false;
            }

            bool button = sprintLatched || (!toggled && held && !sprintHeldOver);
            if (runsByDefault && !sprintButtonWalks) button = false;
            SprintHeld = sprintEnabled && button != runsByDefault;
        }

        /// <summary>
        /// Call at the END of the frame (after all components have read one-shot values).
        /// Clears edge-detect flags so they don't persist into the next frame.
        /// </summary>
        public void ConsumeFrame()
        {
            JumpPressed = false;
            CrouchPressed = false;
            JumpReleased = false;
            CrouchReleased = false;
        }

        // --- Callbacks ------------------------------------------

        private void OnJumpStarted(InputAction.CallbackContext context)
        {
            // Handled via WasPressedThisFrame in Poll() now
        }

        private void OnJumpCanceled(InputAction.CallbackContext context)
        {
            // Handled via WasReleasedThisFrame in Poll() now
        }

        private void OnCrouchStarted(InputAction.CallbackContext context)
        {
            if (!crouchEnabled || Still) return; // a press behind a menu is for the menu (B also closes it)
            bool toggled = toggleCrouchOnGamepad && !holdToCrouch && IsPad(context.control);
            crouchLatched = toggled && !crouchLatched;
            crouchButtonHeld = !toggled;
            sprintLatched = false;
        }

        private void OnCrouchCanceled(InputAction.CallbackContext context)
        {
            if (crouchEnabled) crouchButtonHeld = false;
        }

        private void ResetState()
        {
            MoveInput = Vector2.zero;
            LookInput = Vector2.zero;
            JumpPressed = false;
            JumpHeld = false;
            CrouchPressed = false;
            crouchButtonHeld = false;
            crouchLatched = false;
            sprintLatched = false;
            sprintHeldOver = false;
            wasMoving = false;
            SprintHeld = false;
            JumpReleased = false;
            CrouchReleased = false;
        }
    }
}