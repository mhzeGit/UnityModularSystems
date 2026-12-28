// Core movement logic for the first person controller. Handles horizontal movement with acceleration/deceleration, gravity, jumping with coyote time and jump buffer, crouch with smooth height transition, slope compensation, and force-move towards a target position. Detects ground state transitions (grounded, jumping, falling, landing) and fires corresponding events. Works with any IFPCMovementDriver.

using System;
using UnityEngine;

namespace MHZE.FirstPersonController
{
    public class FPCMovement
    {
        private readonly IFPCMovementDriver driver;
        private readonly FPCSettings settings;

        // Core velocities
        private Vector3 moveVelocity;
        private float verticalVelocity;
        private bool wasGrounded;

        // Crouch state
        private bool isCrouching;
        private float currentHeight;
        private float targetHeight;
        private readonly Collider[] standOverlaps = new Collider[8];

        // Jump state
        private float coyoteTimer;
        private float jumpBufferTimer;

        // Force move state
        private Vector3? forceMoveTarget;
        private float forceMoveSpeed;
        private Action forceMoveCallback;
        private bool isForceMoving;

        // Posture tracking
        private FPCPosture currentPosture;

        // --- Public state ----------------------------------------

        public bool IsGrounded { get; private set; }
        public FPCGroundState GroundState { get; private set; }
        public bool IsCrouching => isCrouching;
        public Vector3 Velocity => moveVelocity + Vector3.up * verticalVelocity;
        public float VerticalVelocity => verticalVelocity;
        public bool IsMoving => moveVelocity.sqrMagnitude > 0.01f;

        /// <summary>Scales walk, run and crouch speed (1 = unchanged). Set by the controller every frame.</summary>
        public float SpeedMultiplier { get; set; } = 1f;

        /// <summary>Walk and run speed instead of the settings' (0 = the settings'). Set by the controller every frame.</summary>
        public float WalkSpeedHere { get; set; }
        public float RunSpeedHere { get; set; }
        private float WalkSpeed => WalkSpeedHere > 0f ? WalkSpeedHere : settings.walkSpeed;
        private float RunSpeed => RunSpeedHere > 0f ? RunSpeedHere : settings.runSpeed;

        // --- Events ----------------------------------------------

        public event Action OnGrounded;
        public event Action OnAirborne;
        public event Action OnJumped;
        public event Action OnCrouchStarted;
        public event Action OnCrouchEnded;

        public FPCMovement(IFPCMovementDriver movementDriver, FPCSettings settings)
        {
            this.driver = movementDriver;
            this.settings = settings;

            currentHeight = settings.standHeight;
            targetHeight = settings.standHeight;
            currentPosture = FPCPosture.Standing;

            driver.ColliderHeight = settings.standHeight;
            driver.ColliderCenter = new Vector3(0f, settings.standHeight * 0.5f, 0f);

            GroundState = FPCGroundState.Grounded;
        }

        public void Update(FPCInput input, float deltaTime)
        {
            wasGrounded = IsGrounded;
            IsGrounded = driver.IsGrounded;

            // --- Coyote time ----------------------------------------
            if (IsGrounded)
                coyoteTimer = settings.coyoteTime;
            else
                coyoteTimer -= deltaTime;

            // --- Jump buffer ---------------------------------------
            if (input.JumpPressed)
                jumpBufferTimer = settings.jumpBufferTime;
            else
                jumpBufferTimer -= deltaTime;

            // --- Ground-state detection -----------------------------
            UpdateGroundState();

            // --- Crouch ---------------------------------------------
            UpdateCrouch(input);

            // --- Movement direction ---------------------------------
            Vector3 inputDir = new Vector3(input.MoveInput.x, 0f, input.MoveInput.y);
            if (inputDir.sqrMagnitude > 1f) inputDir.Normalize();
            Vector3 worldMove = driver.Transform.TransformDirection(inputDir);

            // --- Target speed --------------------------------------
            float maxSpeed = isCrouching ? settings.crouchSpeed
                          : (input.SprintHeld ? RunSpeed : WalkSpeed);

            maxSpeed *= Mathf.Max(0f, SpeedMultiplier);
            Vector3 targetVelocity = worldMove * maxSpeed;

            // --- Acceleration / deceleration -----------------------
            float effectiveAccel = IsGrounded
                ? settings.acceleration : settings.acceleration * settings.airControl;
            float effectiveDecel = IsGrounded
                ? settings.deceleration : settings.deceleration * settings.airControl;

            // --- Force-move override -------------------------------
            if (isForceMoving && forceMoveTarget.HasValue)
            {
                Vector3 toTarget = forceMoveTarget.Value - driver.Transform.position;
                toTarget.y = 0f;
                float dist = toTarget.magnitude;

                if (dist <= settings.arriveDistance)
                {
                    isForceMoving = false;
                    forceMoveTarget = null;
                    var cb = forceMoveCallback;
                    forceMoveCallback = null;
                    cb?.Invoke();
                    targetVelocity = Vector3.zero;
                }
                else
                {
                    float speed = Mathf.Min(forceMoveSpeed,
                        dist / Mathf.Max(forceMoveSpeed * 0.25f, 0.01f) * forceMoveSpeed);
                    targetVelocity = toTarget.normalized * speed;
                    effectiveAccel = settings.forceAcceleration;
                    effectiveDecel = settings.forceAcceleration;
                }
            }

            // --- Horizontal velocity -------------------------------
            Vector3 hVelocity = new Vector3(moveVelocity.x, 0f, moveVelocity.z);

            if (targetVelocity.sqrMagnitude > 0.001f)
            {
                hVelocity = Vector3.MoveTowards(hVelocity, targetVelocity, effectiveAccel * deltaTime);
            }
            else
            {
                hVelocity = Vector3.MoveTowards(hVelocity, Vector3.zero, effectiveDecel * deltaTime);
            }

            // --- Slope compensation --------------------------------
            if (IsGrounded && worldMove.sqrMagnitude > 0.01f)
            {
                if (Physics.Raycast(driver.Transform.position + Vector3.up * 0.1f,
                    Vector3.down, out RaycastHit slopeHit, 1.5f))
                {
                    float angle = Vector3.Angle(slopeHit.normal, Vector3.up);
                    if (angle > 0f && angle <= settings.maxSlopeAngle)
                    {
                        Vector3 slopeDir = Vector3.ProjectOnPlane(worldMove, slopeHit.normal).normalized;
                        hVelocity = slopeDir * maxSpeed;
                    }
                }
            }

            // --- Gravity & Jump -----------------------------------
            if (IsGrounded && verticalVelocity < 0f)
                verticalVelocity = -2f;

            if (jumpBufferTimer > 0f && coyoteTimer > 0f && !isCrouching)
            {
                verticalVelocity = Mathf.Sqrt(settings.jumpForce * -2f * settings.gravity);
                jumpBufferTimer = -1f;
                coyoteTimer = -1f;
                OnJumped?.Invoke();
            }

            verticalVelocity += settings.gravity * deltaTime;
            float terminal = Mathf.Sqrt(settings.gravity * -2f * 50f);
            verticalVelocity = Mathf.Max(verticalVelocity, -terminal);

            // --- Smooth crouch height ----------------------------
            currentHeight = Mathf.Lerp(currentHeight, targetHeight,
                settings.crouchTransitionSpeed * deltaTime);
            if (Mathf.Abs(currentHeight - targetHeight) < 0.005f)
                currentHeight = targetHeight;

            float prevHeight = driver.ColliderHeight;
            driver.ColliderHeight = currentHeight;
            float hDelta = driver.ColliderHeight - prevHeight;
            driver.ColliderCenter += new Vector3(0f, hDelta * 0.5f, 0f);

            // Posture
            if (isCrouching)
                currentPosture = Mathf.Abs(currentHeight - settings.crouchHeight) < 0.01f
                    ? FPCPosture.Crouching : FPCPosture.TransitioningToCrouch;
            else
                currentPosture = Mathf.Abs(currentHeight - settings.standHeight) < 0.01f
                    ? FPCPosture.Standing : FPCPosture.TransitioningToStand;

            // --- Store horizontal ---------------------------------
            moveVelocity = new Vector3(hVelocity.x, 0f, hVelocity.z);

            // --- Apply final movement -----------------------------
            Vector3 finalVelocity = moveVelocity + Vector3.up * verticalVelocity;
            driver.ApplyMotion(finalVelocity * deltaTime);

            // Ceiling check (CharacterController: built-in; PhysicsDriver: ignored)
            if (driver.HitCeiling && verticalVelocity > 0f)
                verticalVelocity = 0f;
        }

        // --- Crouch ----------------------------------------------

        private void UpdateCrouch(FPCInput input)
        {
            bool prevCrouching = isCrouching;

            if (!isCrouching && currentHeight < targetHeight && !HasRoomToStand())
            {
                isCrouching = true;
                targetHeight = settings.crouchHeight;
            }
            else if (settings.toggleCrouch && !input.holdToCrouch && !input.keepCrouched)
            {
                if (input.CrouchPressed)
                {
                    if (isCrouching)
                    {
                        if (HasRoomToStand())
                        {
                            isCrouching = false;
                            targetHeight = settings.standHeight;
                        }
                    }
                    else
                    {
                        isCrouching = true;
                        targetHeight = settings.crouchHeight;
                    }
                }
            }
            else
            {
                if (input.CrouchHeld)
                {
                    if (!isCrouching)
                    {
                        isCrouching = true;
                        targetHeight = settings.crouchHeight;
                    }
                }
                else if (isCrouching)
                {
                    if (HasRoomToStand())
                    {
                        isCrouching = false;
                        targetHeight = settings.standHeight;
                    }
                }
            }

            if (isCrouching != prevCrouching)
            {
                if (isCrouching) OnCrouchStarted?.Invoke();
                else OnCrouchEnded?.Invoke();
            }
        }

        // --- Ground-state transitions ----------------------------

        private void UpdateGroundState()
        {
            bool landed = IsGrounded && !wasGrounded;
            bool leftGround = !IsGrounded && wasGrounded;

            if (landed)
            {
                GroundState = verticalVelocity < 0f
                    ? FPCGroundState.Landing : FPCGroundState.Grounded;
                OnGrounded?.Invoke();
            }
            else if (leftGround)
            {
                GroundState = verticalVelocity > 0f
                    ? FPCGroundState.Jumping : FPCGroundState.Falling;
                if (GroundState == FPCGroundState.Falling)
                    OnAirborne?.Invoke();
            }
            else if (IsGrounded && GroundState == FPCGroundState.Landing)
            {
                GroundState = FPCGroundState.Grounded;
            }
        }

        // --- Public API ------------------------------------------

        public void Jump() => jumpBufferTimer = settings.jumpBufferTime;

        public void SetCrouch(bool crouch)
        {
            if (crouch == isCrouching) return;
            if (crouch)
            {
                isCrouching = true;
                targetHeight = settings.crouchHeight;
                OnCrouchStarted?.Invoke();
            }
            else if (HasRoomToStand())
            {
                isCrouching = false;
                targetHeight = settings.standHeight;
                OnCrouchEnded?.Invoke();
            }
        }

        public void ForceMoveTowards(Vector3 target, float speed, Action onArrived = null)
        {
            forceMoveTarget = target;
            forceMoveSpeed = speed > 0f ? speed : settings.moveSpeed;
            forceMoveCallback = onArrived;
            isForceMoving = true;
        }

        public void StopForceMove()
        {
            isForceMoving = false;
            forceMoveTarget = null;
            forceMoveCallback = null;
        }

        public bool HasRoomToStand()
        {
            Transform root = driver.Transform;
            float bodyRadius = driver.ColliderRadius;
            float radius = bodyRadius * 0.9f;
            Vector3 lower = root.position + Vector3.up * Mathf.Max(bodyRadius, settings.crouchHeight - bodyRadius);
            Vector3 upper = root.position + Vector3.up * Mathf.Max(bodyRadius, settings.standHeight - bodyRadius);

            // A cast from the feet can miss a mesh containing both the floor and the ceiling.
            // Check the volume swept by the top of the capsule as it rises.
            Collider[] overlaps = standOverlaps;
            int count = Physics.OverlapCapsuleNonAlloc(lower, upper, radius, overlaps, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            if (count == overlaps.Length)
            {
                overlaps = Physics.OverlapCapsule(lower, upper, radius, Physics.AllLayers, QueryTriggerInteraction.Ignore);
                count = overlaps.Length;
            }

            int playerLayer = root.gameObject.layer;
            for (int i = 0; i < count; i++)
            {
                Collider hit = overlaps[i];
                if (!hit.transform.IsChildOf(root) && !Physics.GetIgnoreLayerCollision(playerLayer, hit.gameObject.layer))
                    return false;
            }
            return true;
        }

        public FPCState GetState()
        {
            return new FPCState
            {
                GroundState = GroundState,
                Posture = currentPosture,
                IsMoving = IsMoving,
                IsRunning = IsMoving && !isCrouching
                            && moveVelocity.magnitude > WalkSpeed * 0.9f,
                InForceLook = false,
                InForceMove = isForceMoving
            };
        }

        /// <summary>0 = standing, 1 = fully crouched.</summary>
        public float GetCrouchNormalized()
        {
            float range = settings.standHeight - settings.crouchHeight;
            if (range <= 0.001f) return 0f;
            return (settings.standHeight - currentHeight) / range;
        }

        /// <summary>Drops all speed and any buffered jump, as when a scripted moment takes or returns the body.</summary>
        public void StopMotion()
        {
            moveVelocity = Vector3.zero;
            verticalVelocity = 0f;
            jumpBufferTimer = -1f;
            coyoteTimer = -1f;
        }

        public void Teleport(Vector3 position, Quaternion rotation)
        {
            driver.Teleport(position, rotation);
            moveVelocity = Vector3.zero;
            verticalVelocity = 0f;
        }
    }
}
