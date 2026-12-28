// Main entry point for the first person controller. Supports two physics modes (CharacterController and Rigidbody) and orchestrates all sub-modules: input polling, movement, look, headbob, camera effects, force look, and force move. Exposes a public API for cursor lock, position/rotation teleport, enabling/disabling controls, and scripted force-look and force-move. Updates FPCState each frame and fires events on state changes, crouch, jump, ground/air transitions. Context menu items in the inspector let you switch physics modes at edit time.

using System;
using UnityEngine;

namespace MHZE.FirstPersonController
{
    public enum FPCPhysicsMode
    {
        CharacterController,
        Rigidbody
    }

    public class FirstPersonController : MonoBehaviour
    {
        [SerializeField] private FPCPhysicsMode physicsMode = FPCPhysicsMode.CharacterController;

        [Header("References")]
        [SerializeField] private CharacterController characterController;
        [SerializeField] private Rigidbody playerRigidbody;
        [SerializeField] private CapsuleCollider playerCapsule;
        [SerializeField] private Camera playerCamera;
        [Tooltip("Optional. Uses camera parent if null.")]
        [SerializeField] private Transform cameraPivot;

        [Header("Settings")]
        [SerializeField] private FPCSettings settings;

        [Header("Input Actions")]
        [SerializeField] private UnityEngine.InputSystem.InputActionReference moveAction;
        [SerializeField] private UnityEngine.InputSystem.InputActionReference lookAction;
        [SerializeField] private UnityEngine.InputSystem.InputActionReference jumpAction;
        [SerializeField] private UnityEngine.InputSystem.InputActionReference crouchAction;
        [SerializeField] private UnityEngine.InputSystem.InputActionReference sprintAction;

        // Sub-components
        private IFPCMovementDriver driver;
        private FPCInput input;
        private FPCMovement movement;
        private FPCLook look;
        private FPCForceLook forceLook;
        private FPCForceMove forceMove;
        private FPCHeadbob headbob;
        private FPCHeadMotion headMotion;
        private FPCCameraEffects cameraEffects;

        // State
        private bool controlsEnabled = true;
        private FPCState currentState;
        private Transform cachedCameraPivot;
        private float standingCameraHeight;
        private float currentFov, shownFov;
        private bool fovTakenBack;
        private Vector3 lastPosition;           // for actual velocity measurement
        private float actualHorizontalSpeed;    // post-collision |v.xz|
        private float speedSampleDistance;
        private float speedSampleTime;
        private readonly System.Collections.Generic.HashSet<object> bodyHolds = new System.Collections.Generic.HashSet<object>();
        private readonly System.Collections.Generic.HashSet<object> lookHolds = new System.Collections.Generic.HashSet<object>();
        private UnityEngine.InputSystem.Keyboard keyboard;
        private UnityEngine.InputSystem.Mouse mouse;

        // Camera smoothing (unparented follow)
        private GameObject cameraSmoother;
        private Vector3 cameraSmoothPosition;   // without the head motion, which is added on top
        private Vector3 cameraSmoothVelocity, cameraSmoothTarget;
        private int placedFrame = -10;          // the last frame a script placed the player in
        private Vector3 cameraBehind;           // how far the eyes were behind a body that a script took hold of; they catch up

        // --- Context menu ----------------------------------------

        [ContextMenu("Switch to Character Controller Mode")]
        private void SwitchToCharacterControllerMode()
        {
            physicsMode = FPCPhysicsMode.CharacterController;
#if UNITY_EDITOR
            if (Application.isPlaying)
            {
                Debug.LogWarning("[FPC] Mode change will take effect after scene reload.", this);
                return;
            }
            MigrateComponents();
            UnityEditor.EditorUtility.SetDirty(this);
#endif
        }

        [ContextMenu("Switch to Rigidbody (Physics) Mode")]
        private void SwitchToRigidbodyMode()
        {
            physicsMode = FPCPhysicsMode.Rigidbody;
#if UNITY_EDITOR
            if (Application.isPlaying)
            {
                Debug.LogWarning("[FPC] Mode change will take effect after scene reload.", this);
                return;
            }
            MigrateComponents();
            UnityEditor.EditorUtility.SetDirty(this);
#endif
        }

#if UNITY_EDITOR
        private void MigrateComponents()
        {
            if (physicsMode == FPCPhysicsMode.CharacterController)
            {
                var rb = GetComponent<Rigidbody>();
                if (rb != null) DestroyImmediate(rb);
                var cap = GetComponent<CapsuleCollider>();
                if (cap != null) DestroyImmediate(cap);

                var cc = GetComponent<CharacterController>();
                if (cc == null) cc = gameObject.AddComponent<CharacterController>();
                cc.height = 1.8f;
                cc.center = new Vector3(0f, 0.9f, 0f);
                cc.radius = 0.3f;
                cc.stepOffset = 0.2f;
                cc.slopeLimit = 45f;

                characterController = cc;
                playerRigidbody = null;
                playerCapsule = null;
            }
            else
            {
                var cc = GetComponent<CharacterController>();
                if (cc != null) DestroyImmediate(cc);

                var rb = GetComponent<Rigidbody>();
                if (rb == null)
                {
                    rb = gameObject.AddComponent<Rigidbody>();
                    rb.mass = 75f;
                    rb.useGravity = false;
                    rb.freezeRotation = true;
                    rb.interpolation = RigidbodyInterpolation.Interpolate;
                    rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                }

                var cap = GetComponent<CapsuleCollider>();
                if (cap == null)
                {
                    cap = gameObject.AddComponent<CapsuleCollider>();
                    cap.height = 1.8f;
                    cap.center = new Vector3(0f, 0.9f, 0f);
                    cap.radius = 0.3f;
                }

                characterController = null;
                playerRigidbody = rb;
                playerCapsule = cap;
            }

            Transform pivot = transform.Find("CameraPivot");
            if (pivot != null)
                pivot.localPosition = new Vector3(0f, 1.65f, 0f);
        }
#endif

        // --- Public API ------------------------------------------

        public FPCPhysicsMode PhysicsMode => physicsMode;
        public FPCState CurrentState => currentState;
        public bool IsGrounded => movement?.IsGrounded ?? false;
        public bool IsCrouching => movement?.IsCrouching ?? false;
        public Camera PlayerCamera => playerCamera;
        public bool ControlsEnabled => controlsEnabled;
        public Vector3 Velocity => movement?.Velocity ?? Vector3.zero;

        /// <summary>
        /// Extra height added to the camera pivot, in metres; negative lowers the eyes. It is added to
        /// the crouch height every frame, so everything that reads the camera (interaction rays, look
        /// tests) sees the new eye position. Used by seated postures; leave at 0 otherwise.
        /// </summary>
        public float CameraHeightOffset { get; set; }

        /// <summary>
        /// Roll of the view in degrees, added to the camera every frame without touching the look. Used by
        /// scripted camera moves (banking, a knock); set it back to 0 afterwards. A roll that is still there when it is set to 0
        /// levels out in a moment instead of jumping, unless the player is placed somewhere else (a cut).
        /// </summary>
        public float CameraRoll
        {
            get => cameraRoll;
            set
            {
                if (value == 0f && Mathf.Abs(cameraRoll) > 0.5f) rollLeft += cameraRoll;
                cameraRoll = value;
            }
        }
        private float cameraRoll;
        private float rollLeft, rollLeftRate;
        private const float LevelSeconds = 0.11f;

        /// <summary>
        /// Scales the walk, run and crouch speed (1 = unchanged, 0 = no walking), for sticky or heavy ground. The
        /// controller's acceleration still applies, so a change eases in. Set it back to 1 afterwards.
        /// </summary>
        public float SpeedMultiplier { get; set; } = 1f;

        /// <summary>
        /// Walk and run speed (m/s) in the place he is in now, instead of the settings' <see cref="FPCSettings.walkSpeed"/> and
        /// <see cref="FPCSettings.runSpeed"/>; 0 = as in the settings. <see cref="SpeedMultiplier"/> still applies on top.
        /// </summary>
        public float WalkSpeedHere { get; set; }
        /// <inheritdoc cref="WalkSpeedHere"/>
        public float RunSpeedHere { get; set; }

        /// <summary>
        /// While true, moving means running, without a button, and the sprint button makes the player walk (held; on a gamepad with
        /// <see cref="FPCSettings.toggleSprintOnGamepad"/> until the next press or until he stops). <see cref="EnableRun"/>(false) and
        /// crouching stop it as ever, and it comes back by itself. A stick pushed a little still goes slowly. Off by default; for a
        /// part of the game where running is the rule (a fight). Set it back to false afterwards.
        /// </summary>
        public bool RunsByDefault { get; set; }

        /// <summary>
        /// With <see cref="RunsByDefault"/>: the sprint button makes the player walk (true, the default). False = it does nothing, for a part of
        /// the game where walking is never wanted (a chase): who still holds it out of habit goes on running. Set it back to true afterwards.
        /// </summary>
        public bool SprintButtonWalks { get; set; } = true;

        /// <summary>
        /// While true, crouch is held on every device, whatever <see cref="FPCSettings.toggleCrouch"/> and
        /// <see cref="FPCSettings.toggleCrouchOnGamepad"/> say: down as long as the button is, up when it is let go and there is room. A
        /// toggle that is on when it is set ends. Off by default; set it back to false afterwards.
        /// </summary>
        public bool HoldToCrouch { get; set; }

        /// <summary>
        /// While true, the game keeps the player down as if the crouch button were held (a slide that has to carry him under something).
        /// For a while only, together with hold to crouch. When it is taken back he gets up by himself as soon as there is room.
        /// </summary>
        public bool KeepCrouched { get; set; }

        /// <summary>The player wants to be down: the crouch button is held, or a gamepad toggle is on. Not <see cref="KeepCrouched"/>.</summary>
        public bool IsCrouchButtonHeld => input != null && input.CrouchButton;

        /// <summary>The crouch button went down since the last frame, also when it is up again already (a tap shorter than a frame).</summary>
        public bool IsCrouchButtonPressed => input != null && input.CrouchButtonPressed;

        /// <summary>The jump button went down since the last frame.</summary>
        public bool IsJumpButtonPressed => input != null && input.JumpButtonPressed;

        /// <summary>There is room over the player to stand up where he is.</summary>
        public bool HasRoomToStand => movement == null || movement.HasRoomToStand();

        /// <summary>
        /// How far a move stick has to be pushed for the full speed (1, the default, = all the way). Lower it for a long run, where a tired thumb
        /// would make the player slower; below it he still goes slower. Keys do not change. Set it back to 1 afterwards.
        /// </summary>
        public float FullStickAt { get; set; } = 1f;

        /// <summary>
        /// How much of the wider view at speed shows (<see cref="FPCSettings.enableFovSpeedEffect"/>): 1 = as in the settings, 0 = none.
        /// Lower it where the player starts and stops all the time. A change eases in. Set it back to 1 afterwards.
        /// </summary>
        public float SpeedFovScale { get; set; } = 1f;

        // --- Head motion API -------------------------------------

        /// <summary>
        /// How much of the head motion (<see cref="FPCSettings.headMotion"/>) shows: 0 = none, 1 = as in its profile. For an
        /// options menu; the profile itself is never modified.
        /// </summary>
        public float HeadMotionStrength
        {
            get => headMotionStrength;
            set => headMotionStrength = Mathf.Max(0f, value);
        }
        private float headMotionStrength = 1f;

        /// <summary>
        /// Scales the head motion for a moment of play (1 = unchanged, 0 = none), on top of the player's own
        /// <see cref="HeadMotionStrength"/>: calmer while aiming, say. It applies at once, so ease it from the caller, and set
        /// it back to 1 afterwards.
        /// </summary>
        public float HeadMotionScale { get; set; } = 1f;

        /// <summary>The head motion now, read-only: its offset, turn and place in the stride. Null without a profile.</summary>
        public FPCHeadMotion HeadMotion => headMotion;

        /// <summary>
        /// World vector from where the moved camera takes a thing carried in view to where it belongs (hands follow the head
        /// partly and late). <see cref="FPCCarriedMotion"/> applies it.
        /// </summary>
        public Vector3 CarriedMotion => headMotion != null ? InPlayerFrame(headMotion.CarriedOffset) : Vector3.zero;

        /// <summary>
        /// Tell the controller that a foot of the player's visible body has just landed, so the head takes the blow on it.
        /// Without calls the head keeps the rhythm of the profile's stride length and lands by itself.
        /// </summary>
        /// <param name="left">Which foot.</param>
        /// <param name="weight">How hard; 1 = an ordinary step.</param>
        public void FootLanded(bool left, float weight = 1f) => headMotion?.FootLanded(left, weight);

        /// <summary>
        /// Tell the controller, every frame, which foot of the visible body lands next and in how many seconds, so the head
        /// falls with it and is down when it lands.
        /// </summary>
        /// <param name="interval">Seconds between two landings.</param>
        public void FootComing(bool left, float seconds, float interval, float weight = 1f) => headMotion?.FootComing(left, seconds, interval, weight);

        /// <summary>
        /// How the head motion turns the picture against the look, this frame. For something that has to match the drawn picture
        /// and is made before it, such as a mirror: the picture's rotation is the camera's rotation times this.
        /// </summary>
        public Quaternion PictureTurn => headMotion != null ? Quaternion.Euler(headMotion.Turn) : Quaternion.identity;

        /// <summary>
        /// Where on the screen the player really aims, from its middle, in half screen heights (x right, y up). The head
        /// motion nods and turns only the picture, never the look: rays from the camera stay true, and the point they meet
        /// moves in the picture by this much. A crosshair that adds it marks that point exactly. Zero while the head is still.
        /// </summary>
        public Vector2 AimOnScreen
        {
            get
            {
                if (headMotion == null || playerCamera == null || headMotion.Turn == Vector3.zero) return Vector2.zero;
                Vector3 aim = Quaternion.Inverse(Quaternion.Euler(headMotion.Turn)) * Vector3.forward;
                float half = Mathf.Tan(playerCamera.fieldOfView * 0.5f * Mathf.Deg2Rad) * Mathf.Max(0.01f, aim.z);
                return new Vector2(aim.x / half, aim.y / half);
            }
        }

        public event Action<FPCState> OnStateChanged;
        public event Action OnCrouchStarted;
        public event Action OnCrouchEnded;
        public event Action OnJumped;
        public event Action OnGrounded;
        public event Action OnAirborne;
        public event Action<Vector3> OnForceMoveArrived;

        // --- Force Look API --------------------------------------

        public void ForceLookAt(Vector3 worldPoint, float? duration = null, float? speed = null)
            => forceLook?.LookAt(worldPoint, duration, speed);

        public void ForceLookAt(Transform target, float? duration = null, float? speed = null)
            => forceLook?.LookAt(target, duration, speed);

        public void StopForceLook(bool snapBack = false)
            => forceLook?.Release(snapBack);

        public bool IsForceLooking => forceLook != null && forceLook.IsActive;

        /// <summary>Restrict look around the current view. Limits are yaw/pitch degrees; the owner releases its own lock.</summary>
        public bool TryBeginSoftLookLock(object owner, Vector2 angleLimits, float smoothTime = .12f)
            => look != null && look.TryBeginSoftLookLock(owner, angleLimits, smoothTime);

        public void EndSoftLookLock(object owner) => look?.EndSoftLookLock(owner);
        public bool IsSoftLookLocked => look != null && look.IsSoftLookLocked;

        /// <summary>
        /// Turns the view by this much (degrees; positive yaw turns right, positive pitch looks down) without
        /// taking it from the player: their own look input adds on top. A scripted camera passes the change
        /// since the last frame, after <see cref="HoldBody"/>.
        /// </summary>
        public void TurnView(float yawDegrees, float pitchDegrees)
        {
            look?.Turn(yawDegrees, pitchDegrees);
            if (!controlsEnabled && cameraSmoother != null) cameraSmoother.transform.rotation = ViewRotation(); // nothing else would show it then
        }

        // --- Held body API ---------------------------------------

        /// <summary>True while any owner holds the body (see <see cref="HoldBody"/>).</summary>
        public bool IsBodyHeld => bodyHolds.Count > 0;

        /// <summary>
        /// Holds the body for a scripted moment without taking the view: no walking, running, jumping, crouching,
        /// gravity, force move, head bob, landing or speed effects, while looking and the cursor work as normal.
        /// The caller may place the player with <see cref="SetPosition"/> and turn the view with
        /// <see cref="TurnView"/>. Use this instead of <see cref="DisableControls"/> when the player should keep
        /// looking around. Each owner releases its own hold with <see cref="ReleaseBody"/> (also on cancel);
        /// a destroyed Unity object that held it is released automatically.
        /// </summary>
        public void HoldBody(object owner)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            if (!bodyHolds.Add(owner) || bodyHolds.Count > 1) return;
            StopForceMove();
            RestBody();
        }

        /// <summary>Releases this owner's hold; the body moves again when no owner is left. Safe to call without a hold.</summary>
        public void ReleaseBody(object owner)
        {
            if (owner != null && bodyHolds.Remove(owner) && bodyHolds.Count == 0) FreeBody();
        }

        private void FreeBody()
        {
            RestBody();
            KeepShownFov();
        }

        // --- Held look API ---------------------------------------

        /// <summary>True while any owner holds the look (see <see cref="HoldLook"/>).</summary>
        public bool IsLookHeld => lookHolds.Count > 0;

        /// <summary>
        /// Holds the view still while the player uses the mouse cursor on UI (answer buttons, a picker): look input
        /// is ignored, and neither a click nor regaining focus recaptures the cursor. Showing the cursor stays the
        /// caller's job. Walking and every other input work as normal, and so do <see cref="TurnView"/> and the
        /// forced look. Each owner releases its own hold with <see cref="ReleaseLook"/> (also on cancel); a
        /// destroyed Unity object that held it is released automatically.
        /// </summary>
        public void HoldLook(object owner)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            lookHolds.Add(owner);
        }

        /// <summary>Releases this owner's hold; looking works again when no owner is left. Safe to call without a hold.</summary>
        public void ReleaseLook(object owner)
        {
            if (owner != null) lookHolds.Remove(owner);
        }

        // --- Force Move API --------------------------------------

        public void ForceMoveTo(Vector3 position, float? speed = null, Action onArrived = null)
        {
            if (forceMove == null) return;
            Action wrapped = () =>
            {
                OnForceMoveArrived?.Invoke(position);
                onArrived?.Invoke();
            };
            forceMove.MoveTo(position, speed, wrapped);
        }

        public void StopForceMove() => forceMove?.Stop();
        public bool IsForceMoving => forceMove != null && forceMove.IsActive;

        // --- Direct Control API ----------------------------------

        /// <summary>
        /// Places the player. The view, including look input that is still being smoothed, is left alone, so this
        /// may be called every frame while the player looks around.
        /// </summary>
        public void SetPosition(Vector3 position)
        {
            bool cut = TakeEyesAlong(position);
            movement?.Teleport(position, transform.rotation);
            Placed(cut);
        }

        public void SetRotation(Quaternion rotation)
        {
            movement?.Teleport(transform.position, rotation);
            look?.SyncWithTransform();
            RestCamera(false);
            if (cameraSmoother != null) cameraSmoother.transform.rotation = ViewRotation();
        }

        public void SetPositionAndRotation(Vector3 position, Quaternion rotation)
        {
            bool cut = TakeEyesAlong(position);
            movement?.Teleport(position, rotation);
            look?.SyncWithTransform();
            Placed(cut);
        }

        private void Placed(bool cut)
        {
            RestCamera(cut);
            SnapCameraSmoother();
            lastPosition = transform.position; // avoid velocity spike after teleport
            speedSampleDistance = 0f;
            speedSampleTime = 0f;
        }

        public void EnableControls()
        {
            if (!controlsEnabled) KeepShownFov();
            controlsEnabled = true;
            input?.Enable();
            if (!IsLookHeld) LockCursor();
        }

        public void DisableControls()
        {
            controlsEnabled = false;
            input?.Disable();
            UnlockCursor();
            StopForceMove();
            RestCamera(false);
        }

        public void EnableAllInputs(bool state) => input?.SetAllInputsEnabled(state);
        public void EnableJump(bool state)       => input.jumpEnabled = state;
        public void EnableMove(bool state)       => input.moveEnabled = state;
        public void EnableRun(bool state)        => input.sprintEnabled = state;
        public void EnableCrouch(bool state)     => input.crouchEnabled = state;
        public void EnableLook(bool state)       => input.lookEnabled = state;

        // --- Runtime look settings (options menu) -----------------

        /// <summary>
        /// Multiply the look sensitivity configured on the settings asset
        /// (1 = unchanged). The settings asset itself is never modified.
        /// </summary>
        public void SetLookSensitivity(float multiplier) => look?.SetSensitivityMultiplier(multiplier);

        /// <summary>Override the settings asset's invert-Y flag at runtime.</summary>
        public void SetInvertY(bool invert) => look?.SetInvertY(invert);

        // --- Cursor management ----------------------------------

        private static void LockCursor()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        private static void UnlockCursor()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        // --- Unity Lifecycle -------------------------------------

        private void Awake()
        {
            keyboard = UnityEngine.InputSystem.Keyboard.current;
            mouse = UnityEngine.InputSystem.Mouse.current;

            ResolveReferences();
            CreateDriver();
            InitialiseSubComponents();

            if (cachedCameraPivot != null)
                standingCameraHeight = cachedCameraPivot.localPosition.y;

            if (playerCamera != null)
                currentFov = playerCamera.fieldOfView;

            lastPosition = transform.position;
        }

        private void OnEnable()
        {
            ListenToRendering(true);
            if (input != null && controlsEnabled)
                input.Enable();
        }

        private void OnDisable()
        {
            input?.Disable();
            look?.ClearSoftLookLock();
            UnlockCursor();
        }

        private void Start()
        {
            if (controlsEnabled && !IsLookHeld)
                LockCursor();
            UpdateState();

            if (playerCamera != null && cachedCameraPivot != null)
            {
                cameraSmoother = new GameObject("CameraSmoother");
                cameraSmoothPosition = cameraSmoothTarget = cachedCameraPivot.position;
                cameraSmoother.transform.position = cameraSmoothPosition;
                cameraSmoother.transform.rotation = cachedCameraPivot.rotation;
                playerCamera.transform.SetParent(cameraSmoother.transform, true);
                playerCamera.transform.localPosition = Vector3.zero;
                playerCamera.transform.localRotation = Quaternion.identity;
            }
        }

        private void OnDestroy()
        {
            ListenToRendering(false);
            if (cameraSmoother != null)
                Destroy(cameraSmoother);
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus || !controlsEnabled)
                UnlockCursor();
            else if (!IsLookHeld)
                LockCursor();
        }

        private void Update()
        {
            StraightenPicture();
            if (settings == null || movement == null) return;
            if (playerCamera != null) shownFov = playerCamera.fieldOfView; // of the last picture: nobody has set it this frame yet
            fovTakenBack = false;
            if (!controlsEnabled)
            {
                FadeHeadMotion();
                return;
            }

            // --- Cursor management -------------------------------
            if (lookHolds.Count > 0) lookHolds.RemoveWhere(IsDestroyed);

            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
                UnlockCursor();
            else if (!IsLookHeld && Cursor.lockState == CursorLockMode.None)
            {
                UnityEngine.InputSystem.Gamepad pad = UnityEngine.InputSystem.Gamepad.current;
                if ((mouse != null && (mouse.leftButton.wasPressedThisFrame
                                       || mouse.rightButton.wasPressedThisFrame
                                       || mouse.middleButton.wasPressedThisFrame))
                    || (pad != null && (pad.buttonSouth.wasPressedThisFrame
                                        || pad.rightTrigger.wasPressedThisFrame
                                        || pad.rightStick.ReadValue().sqrMagnitude > 0.16f)))
                    LockCursor();
            }

            if (bodyHolds.Count > 0 && bodyHolds.RemoveWhere(IsDestroyed) > 0 && bodyHolds.Count == 0)
                FreeBody();
            bool held = IsBodyHeld;

            input.lookHeld = IsLookHeld;
            input.toggleCrouchOnGamepad = settings.toggleCrouchOnGamepad && !settings.toggleCrouch;
            input.toggleSprintOnGamepad = settings.toggleSprintOnGamepad;
            input.runsByDefault = RunsByDefault;
            input.sprintButtonWalks = SprintButtonWalks;
            input.holdToCrouch = HoldToCrouch;
            input.keepCrouched = KeepCrouched;
            input.fullStickAt = FullStickAt;
            input.Poll();
            if (!held)
            {
                movement.SpeedMultiplier = SpeedMultiplier;
                movement.WalkSpeedHere = WalkSpeedHere;
                movement.RunSpeedHere = RunSpeedHere;
                movement.Update(input, Time.deltaTime);
                forceMove.Update(Time.deltaTime);
            }

            look.Update(input, Time.deltaTime);
            forceLook.Update(Time.deltaTime);

            // --- Actual velocity from position delta -------------
            // This captures the TRUE movement after collision resolution.
            // Holding W against a wall ? actualHorizontalSpeed ˜ 0.
            // Averaged over a time window: a physics-driven body only moves
            // on FixedUpdate steps, so per-frame deltas oscillate between
            // 0 and 2x and would make the FOV effect flicker.
            Vector3 displacement = transform.position - lastPosition;
            lastPosition = transform.position;

            if (!held)
            {
                speedSampleDistance += new Vector3(displacement.x, 0f, displacement.z).magnitude;
                speedSampleTime += Time.deltaTime;
            }
            if (speedSampleTime >= settings.speedMeasurementTime)
            {
                actualHorizontalSpeed = speedSampleTime > 0.0001f
                    ? speedSampleDistance / speedSampleTime
                    : 0f;
                speedSampleDistance = 0f;
                speedSampleTime = 0f;
            }

            ApplyCameraCrouchOffset();
            if (!held) ApplyFovSpeedEffect();

            ApplyHeadMotionStrength();
            headMotion?.Update(Time.deltaTime, held ? Vector3.zero : Walked(displacement), held ? 0f : displacement.y, transform.rotation,
                movement.IsGrounded, movement.GetCrouchNormalized(), PlayerMovesAndLooks);
            if (!held && headbob != null && headMotion == null)
                headbob.Update(actualHorizontalSpeed, movement.IsGrounded, Time.deltaTime);
            cameraEffects?.Update(Time.deltaTime); // of a held body only what is left of its last jump or landing
            ApplyCameraSmoothing();

            UpdateState();
            input.ConsumeFrame();

            if (settings.debugLogging)
            {
                Debug.Log(
                    $"[FPC] G={currentState.GroundState} P={currentState.Posture} " +
                    $"Mv={currentState.IsMoving} Rn={currentState.IsRunning} " +
                    $"FL={currentState.InForceLook} FM={currentState.InForceMove}",
                    this);
            }
        }

        // --- Internal --------------------------------------------

        private void ResolveReferences()
        {
            if (physicsMode == FPCPhysicsMode.CharacterController)
            {
                if (characterController == null)
                    characterController = GetComponent<CharacterController>();
                if (characterController == null)
                {
                    Debug.LogError("[FPC] CharacterController mode but no CharacterController found.", this);
                    enabled = false;
                    return;
                }
            }
            else
            {
                if (playerRigidbody == null)
                    playerRigidbody = GetComponent<Rigidbody>();
                if (playerCapsule == null)
                    playerCapsule = GetComponent<CapsuleCollider>();
                if (playerRigidbody == null || playerCapsule == null)
                {
                    Debug.LogError("[FPC] Physics mode requires a Rigidbody and CapsuleCollider.", this);
                    enabled = false;
                    return;
                }
            }

            if (playerCamera == null)
                playerCamera = GetComponentInChildren<Camera>();

            if (cameraPivot != null)
                cachedCameraPivot = cameraPivot;
            else if (playerCamera != null)
                cachedCameraPivot = playerCamera.transform.parent != null
                                    && playerCamera.transform.parent != transform
                    ? playerCamera.transform.parent
                    : playerCamera.transform;

            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<FPCSettings>();
                Debug.LogWarning("[FPC] No settings asset assigned; using defaults.", this);
            }
        }

        private void CreateDriver()
        {
            if (physicsMode == FPCPhysicsMode.CharacterController)
            {
                if (characterController == null) return;
                driver = new CharacterDriver(characterController, settings);
            }
            else
            {
                if (playerRigidbody == null || playerCapsule == null) return;
                driver = new PhysicsDriver(playerRigidbody, playerCapsule, settings);
                playerRigidbody.isKinematic = false;
                playerRigidbody.useGravity = false;
            }
        }

        private void InitialiseSubComponents()
        {
            if (driver == null || playerCamera == null)
            {
                Debug.LogError("[FPC] Driver or Camera missing. Disabling.", this);
                enabled = false;
                return;
            }

            input = new FPCInput
            {
                moveAction = moveAction,
                lookAction = lookAction,
                jumpAction = jumpAction,
                crouchAction = crouchAction,
                sprintAction = sprintAction
            };

            movement = new FPCMovement(driver, settings);
            look = new FPCLook(driver, cachedCameraPivot, settings);
            forceLook = new FPCForceLook(look, settings);
            forceMove = new FPCForceMove(movement, settings);
            headbob = new FPCHeadbob(settings.headbobSettings);
            if (settings.headMotion != null)
                headMotion = new FPCHeadMotion(settings.headMotion);
            cameraEffects = new FPCCameraEffects(settings);

            movement.OnCrouchStarted += () => OnCrouchStarted?.Invoke();
            movement.OnCrouchEnded   += () => OnCrouchEnded?.Invoke();
            movement.OnJumped        += () => { OnJumped?.Invoke(); cameraEffects?.TriggerJump(); };
            movement.OnGrounded      += () => { OnGrounded?.Invoke(); cameraEffects?.TriggerLanding(movement.VerticalVelocity); };
            movement.OnAirborne      += () => OnAirborne?.Invoke();
        }

        // --- Camera crouch offset -------------------------------

        private void ApplyCameraCrouchOffset()
        {
            if (cachedCameraPivot == null) return;

            float norm = movement.GetCrouchNormalized();
            float crouchCamHeight = standingCameraHeight
                * (settings.crouchHeight / settings.standHeight);
            float targetY = Mathf.Lerp(standingCameraHeight, crouchCamHeight, norm) + CameraHeightOffset;

            Vector3 pos = cachedCameraPivot.localPosition;
            pos.y = targetY;
            cachedCameraPivot.localPosition = pos;
        }

        // --- Camera smoothing (unparented follow) -----------------

        private void ApplyCameraSmoothing()
        {
            if (cameraSmoother == null || cachedCameraPivot == null) return;

// Exact for a body that moves evenly during the frame: with frames of different lengths SmoothDamp speeds up and slows down.
            Vector3 eyes = cachedCameraPivot.position;
            if (Time.deltaTime > 0f)
                FPCHeadMotion.Follow(ref cameraSmoothPosition, ref cameraSmoothVelocity, cameraSmoothTarget, eyes, settings.cameraSmoothTime * 0.5f, Time.deltaTime);
            cameraSmoothTarget = eyes;
            CatchUp();
            if (rollLeft != 0f)
            {
                rollLeft = Mathf.SmoothDamp(rollLeft, 0f, ref rollLeftRate, LevelSeconds);
                if (Mathf.Abs(rollLeft) < 0.01f) rollLeft = rollLeftRate = 0f;
            }

            cameraSmoother.transform.position = cameraSmoothPosition + ViewShift;
            cameraSmoother.transform.rotation = ViewRotation();
        }

        // The object that carries the camera gets its whole pose from here, anew every frame: the look, and on top of it all this controller
        // adds. The camera's own local pose belongs to others (a script that pushes it back for a shot, a scene that poses it): writing effects
        // there means taking them off again, and whoever moves the camera in between makes that go wrong and add up.
        private Quaternion ViewRotation() => PlainView * EffectTurn;

        private Vector3 ViewShift => cameraBehind + HeadShift + EffectShift;

        private Quaternion PlainView => cachedCameraPivot.rotation * Quaternion.Euler(0f, 0f, cameraRoll + rollLeft);

        private Quaternion EffectTurn => (headbob != null ? headbob.Turn : Quaternion.identity) * (cameraEffects != null ? Quaternion.Euler(cameraEffects.Turn) : Quaternion.identity);

        private Vector3 EffectShift => PlainView * ((headbob != null ? headbob.Move : Vector3.zero) + (cameraEffects != null ? cameraEffects.Move : Vector3.zero));

        // --- Head motion -----------------------------------------

        private void ApplyHeadMotionStrength()
        {
            if (headMotion != null) headMotion.Strength = headMotionStrength * Mathf.Max(0f, HeadMotionScale);
        }

        private Vector3 HeadShift => headMotion != null ? InPlayerFrame(headMotion.Offset) : Vector3.zero;

        // Up is the world's up; sideways and forward are the body's, wherever the view points.
        private Vector3 InPlayerFrame(Vector3 offset) => transform.right * offset.x + Vector3.up * offset.y + transform.forward * offset.z;

        // What he walked himself: not the steps he makes against a wall, nor what a lift or a push moves him.
        private Vector3 Walked(Vector3 moved)
        {
            Vector3 own = movement.Velocity;
            moved.y = 0f;
            return Vector3.ClampMagnitude(moved, new Vector2(own.x, own.z).magnitude * Time.deltaTime);
        }

        // The nod, turn and lean of the head are on the camera only while the picture is drawn. Everything that reads the
        // camera in between (interaction, shots, a script that poses it) meets the look the player chose.
        private Quaternion trueLook;
        private bool pictureTurned;

        private void OnBeforeRender()
        {
            StraightenPicture();
            if (fovTakenBack && playerCamera != null) playerCamera.fieldOfView = currentFov;
            if (headMotion == null || playerCamera == null || !playerCamera.isActiveAndEnabled) return;
            // Switched off by a pause menu, the picture stays as it is; switched off while the game runs on, the motion fades.
            if (!isActiveAndEnabled && Time.deltaTime > 0f) FadeHeadMotion();
            TurnPicture();
        }

        // A picture of the player's view that a script draws by itself, after the frame's own (a photo, a film): as the frame showed it.
        private void OnPictureBegins(UnityEngine.Rendering.ScriptableRenderContext context, System.Collections.Generic.List<Camera> cameras)
        {
            if (!pictureTurned && headMotion != null && playerCamera != null && cameras.Contains(playerCamera)) TurnPicture();
        }

        private void TurnPicture()
        {
            if (headMotion.Turn == Vector3.zero) return;
            Transform eyes = playerCamera.transform;
            trueLook = eyes.localRotation;
            eyes.localRotation = trueLook * Quaternion.Euler(headMotion.Turn);
            pictureTurned = true;
        }

        private void OnPictureDrawn(UnityEngine.Rendering.ScriptableRenderContext context, System.Collections.Generic.List<Camera> cameras)
        {
            if (pictureTurned && cameras.Contains(playerCamera)) StraightenPicture();
        }

        private void OnPictureDrawn(Camera drawn)
        {
            if (pictureTurned && drawn == playerCamera) StraightenPicture();
        }

        private void StraightenPicture()
        {
            if (!pictureTurned) return;
            pictureTurned = false;
            if (playerCamera != null) playerCamera.transform.localRotation = trueLook;
        }

        // From the first OnEnable to the end, also while switched off: a pause must not turn the picture.
        private void ListenToRendering(bool on)
        {
            Application.onBeforeRender -= OnBeforeRender;
            UnityEngine.Rendering.RenderPipelineManager.beginContextRendering -= OnPictureBegins;
            UnityEngine.Rendering.RenderPipelineManager.endContextRendering -= OnPictureDrawn;
            Camera.onPostRender -= OnPictureDrawn; // the built-in pipeline
            if (!on)
            {
                StraightenPicture();
                return;
            }
            Application.onBeforeRender += OnBeforeRender;
            UnityEngine.Rendering.RenderPipelineManager.beginContextRendering += OnPictureBegins;
            UnityEngine.Rendering.RenderPipelineManager.endContextRendering += OnPictureDrawn;
            Camera.onPostRender += OnPictureDrawn;
        }

        // The head moves with the player's own walking and looking. When a script takes either, it fades out.
        private bool PlayerMovesAndLooks => !IsBodyHeld && !IsLookHeld && !IsForceLooking && !IsSoftLookLocked
                                            && input.lookEnabled && (input.moveEnabled || IsForceMoving);

        // With the controls off nothing else moves the camera from here, and a cutscene may be moving it: only the head
        // motion still on it is taken off, as differences.
        private void FadeHeadMotion()
        {
            lastPosition = transform.position;
            if (cameraSmoother == null || cachedCameraPivot == null) return;
            Vector3 shift = ViewShift;
            Quaternion turn = EffectTurn;
            Transform eyes = playerCamera != null ? playerCamera.transform : null, carrier = cameraSmoother.transform;
            // A scene has put the camera somewhere else: what runs out here must not move it there. A small push on it is no such scene.
            bool posed = eyes != null && (eyes.localPosition.sqrMagnitude > 0.25f || Quaternion.Angle(eyes.localRotation, Quaternion.identity) > 30f);
            Vector3 posedAt = posed ? eyes.position : Vector3.zero;
            Quaternion posedTo = posed ? eyes.rotation : Quaternion.identity;
            if (cameraEffects != null && cameraEffects.IsRunning) cameraEffects.Update(Time.deltaTime);
            CatchUp();
            if (headMotion != null)
            {
                ApplyHeadMotionStrength();
                headMotion.Update(Time.deltaTime, Vector3.zero, 0f, transform.rotation, movement.IsGrounded, movement.GetCrouchNormalized(), false);
            }

            Vector3 less = ViewShift - shift;
            Quaternion now = EffectTurn;
            if (less.Equals(Vector3.zero) && now.Equals(turn)) return; // exactly: == lets a tenth of a degree pass, and it would stay
            carrier.SetPositionAndRotation(carrier.position + less, carrier.rotation * Quaternion.Inverse(turn) * now);
            if (posed) eyes.SetPositionAndRotation(posedAt, posedTo);
        }

        // Before a script places the player. A jump elsewhere is a cut: nothing carries over. A script that walks him along step
        // by step, or takes hold of him where he is, keeps the picture: the eyes, a little behind a moving body, catch up.
        private bool TakeEyesAlong(Vector3 position)
        {
            if ((position - transform.position).sqrMagnitude > 1f)
            {
                headMotion?.Cut();
                cameraBehind = Vector3.zero;
                rollLeft = rollLeftRate = 0f;
                placedFrame = Time.frameCount;
                return true;
            }

            // Once, as the script takes over. While it goes on placing him, frame by frame, the eyes are where it puts him: what a wall
            // or another body pushes him in between must not shake the picture.
            bool goesOn = Time.frameCount - placedFrame <= 1;
            placedFrame = Time.frameCount;
            if (!goesOn && cameraSmoother != null && cachedCameraPivot != null)
                cameraBehind = Vector3.ClampMagnitude(cameraBehind + cameraSmoothPosition - cachedCameraPivot.position, 1f);
            return false;
        }

        private void CatchUp()
        {
            if (cameraBehind == Vector3.zero) return;
            cameraBehind *= Mathf.Exp(-Time.deltaTime / Mathf.Max(0.02f, settings.cameraSmoothTime));
            if (cameraBehind.sqrMagnitude < 1e-7f) cameraBehind = Vector3.zero;
        }

        // The player no longer walks, jumps or lands by himself: what shows of it runs out, after a cut it is gone at once.
        private void RestCamera(bool cut)
        {
            headbob?.Snap();
            if (cameraEffects == null) return;
            if (cut) cameraEffects.Snap();
            else cameraEffects.Rest();
        }

        // A body that starts or stops being held carries no speed or measured motion across.
        private void RestBody()
        {
            movement?.StopMotion();
            RestCamera(false);
            lastPosition = transform.position;
            actualHorizontalSpeed = 0f;
            speedSampleDistance = 0f;
            speedSampleTime = 0f;
        }

        // A scripted moment may have zoomed, and puts the field of view back as it ends, before or after it lets go. From where the
        // last picture was the speed effect eases on instead: in this frame's picture too.
        private void KeepShownFov()
        {
            if (shownFov < 1f || playerCamera == null || !settings.enableFovSpeedEffect) return;
            currentFov = shownFov;
            fovTakenBack = true;
        }

        private static bool IsDestroyed(object owner) => owner is UnityEngine.Object o && o == null;

        private void SnapCameraSmoother()
        {
            if (cameraSmoother == null || cachedCameraPivot == null) return;

            cameraSmoothPosition = cameraSmoothTarget = cachedCameraPivot.position;
            cameraSmoother.transform.position = cameraSmoothPosition + ViewShift;
            cameraSmoother.transform.rotation = ViewRotation();
            cameraSmoothVelocity = Vector3.zero;
        }

        // --- FOV speed effect (actual-velocity-based) ------------

        private void ApplyFovSpeedEffect()
        {
            if (playerCamera == null) return;
            if (!settings.enableFovSpeedEffect) return;

            // actualHorizontalSpeed is computed from position delta,
            // so it goes to ~0 when the player is blocked by geometry.
            float t = Mathf.Clamp01(actualHorizontalSpeed / settings.fovSpeedThreshold);
            float targetFov = Mathf.Lerp(settings.fovBaseValue, settings.fovMaxValue, t * Mathf.Max(0f, SpeedFovScale));

            float speed = targetFov >= currentFov
                ? settings.fovIncreaseSpeed
                : settings.fovDecreaseSpeed;

            currentFov = Mathf.Lerp(currentFov, targetFov, speed * Time.deltaTime);
            playerCamera.fieldOfView = currentFov;
        }

        // --- State -----------------------------------------------

        private void UpdateState()
        {
            if (movement == null) return;
            FPCState s = movement.GetState();
            s.InForceLook = IsForceLooking;
            s.InForceMove = IsForceMoving;

            if (!StateEquals(currentState, s))
            {
                currentState = s;
                OnStateChanged?.Invoke(currentState);
            }
        }

        private static bool StateEquals(FPCState a, FPCState b)
            => a.GroundState == b.GroundState
            && a.Posture == b.Posture
            && a.IsMoving == b.IsMoving
            && a.IsRunning == b.IsRunning
            && a.InForceLook == b.InForceLook
            && a.InForceMove == b.InForceMove;

        private void OnDrawGizmosSelected()
        {
            float radius;
            if (characterController != null)
                radius = characterController.radius;
            else if (playerCapsule != null)
                radius = playerCapsule.radius;
            else
                radius = 0.3f;

            float radiusScale = settings != null ? settings.groundCheckRadiusScale : 0.9f;
            float depth = settings != null ? settings.groundCheckDepth : 0.1f;

            Vector3 checkPos = transform.position + Vector3.up * (radius + 0.05f)
                + Vector3.down * (radius + depth);

            Gizmos.color = Application.isPlaying && IsGrounded ? Color.green : Color.red;
            Gizmos.DrawWireSphere(checkPos, radius * radiusScale);
        }
    }
}