// ScriptableObject holding all tunable values for the first person controller: movement speeds, acceleration, crouch height/speed, ground check settings, jump force/gravity/coyote/buffer, look sensitivity/smoothing/range, force look and force move parameters, FOV speed effect settings, jump/land camera effect curves, and headbob settings reference.

using UnityEngine;

namespace MHZE.FirstPersonController
{
    [CreateAssetMenu(fileName = "FPCSettings", menuName = "First Person Controller/Settings", order = 1)]
    public class FPCSettings : ScriptableObject
    {
        [Header("Movement")]
        public float walkSpeed = 4.5f;
        public float runSpeed = 7.5f;
        public float acceleration = 40f;
        public float deceleration = 30f;
        [Range(0f, 1f)] public float airControl = 0.522f;
        [Range(0f, 90f)] public float maxSlopeAngle = 45f;
        public float stepOffset = 0.2f;

        [Header("Crouch")]
        public float crouchHeight = 0.8f;
        public float standHeight = 1.8f;
        public float crouchSpeed = 2.5f;
        public float crouchTransitionSpeed = 8f;
        public bool toggleCrouch = false;

        [Header("Gamepad Toggles")]
        [Tooltip("A gamepad press switches crouch on and off instead of holding it.")]
        public bool toggleCrouchOnGamepad = true;
        [Tooltip("A gamepad press switches sprint on until it is pressed again or the player stops moving.")]
        public bool toggleSprintOnGamepad = true;

        [Header("Ground Check")]
        [Tooltip("Radius of the ground check sphere as a fraction of the capsule radius.")]
        [Range(0.1f, 1f)]
        public float groundCheckRadiusScale = 0.9f;
        [Tooltip("Distance below the character's feet to check for ground. Larger = easier to stay grounded.")]
        public float groundCheckDepth = 0.1f;

        [Header("Jump")]
        public float jumpForce = 1f;
        public float gravity = -15f;
        public float coyoteTime = 0.15f;
        public float jumpBufferTime = 0.1f;

        [Header("Look")]
        public Vector2 sensitivity = new Vector2(1f, 1f);
        public float smoothTime = 0.04f;
        public Vector2 verticalRange = new Vector2(-90f, 90f);
        public bool invertY = false;
        public float inputMultiplier = 0.1f;

        [Header("Look (Gamepad Stick)")]
        [Tooltip("Turn speed in degrees per second at full stick deflection (x: yaw, y: pitch). The options sensitivity multiplier scales it like the mouse.")]
        public Vector2 stickLookSpeed = new Vector2(200f, 140f);
        [Tooltip("Stick response. x: stick deflection 0..1 (after the Input System deadzone), y: share of the turn speed 0..1. A curve that starts flat gives fine aiming near the centre.")]
        public AnimationCurve stickLookCurve = new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 0f),
            new Keyframe(0.6f, 0.36f, 1.2f, 1.2f),
            new Keyframe(1f, 1f, 2f, 0f));

        [Header("Force Look")]
        [Tooltip("Degrees a second a forced look turns on average: the angle divided by this is how long it takes.")]
        public float lookAtSpeed = 180f;
        [Tooltip("How a forced look turns. x: 0..1 of its time, y: 0 = where the player looked, 1 = on the point. Flat at both ends, so it starts and stops without a jerk.")]
        public AnimationCurve forceLookCurve = new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 0f),
            new Keyframe(1f, 1f, 0f, 0f));
        public float returnSpeed = 120f;
        public float tolerance = 1f;

        [Header("Force Move")]
        public float moveSpeed = 5f;
        public float arriveDistance = 0.05f;
        public float stoppingDistance = 0.01f;
        public float forceAcceleration = 15f;

        [Header("Camera Smoothing")]
        [Tooltip("How quickly the camera follows the pivot when unparented. Higher = smoother but more laggy. Typical range: 0.05–0.15.")]
        public float cameraSmoothTime = 0.08f;
        [Tooltip("Time window over which movement speed is averaged for the FOV/headbob effects. Larger = smoother, more stable. Typical range: 0.05–0.2.")]
        public float speedMeasurementTime = 0.1f;

        [Header("Camera Effects")]
        [Tooltip("Widen FOV based on horizontal speed.")]
        public bool enableFovSpeedEffect = true;
        [Tooltip("Camera FOV when standing still.")]
        public float fovBaseValue = 80f;
        [Tooltip("Camera FOV at full speed.")]
        public float fovMaxValue = 90f;
        [Tooltip("Horizontal speed at which FOV effect is fully applied.")]
        public float fovSpeedThreshold = 7f;
        [Tooltip("How fast FOV widens when accelerating (higher = snappier).")]
        public float fovIncreaseSpeed = 8f;
        [Tooltip("How fast FOV narrows when decelerating (higher = snappier).")]
        public float fovDecreaseSpeed = 4f;

        [Header("Jump / Land Camera Effects")]
        [Tooltip("Enable procedural camera effects on jump and landing.")]
        public bool enableJumpLandEffects = true;

        [Header("Jump Effect")]
        [Tooltip("Duration of the jump camera effect in seconds.")]
        public float jumpEffectDuration = 0.3f;
        [Tooltip("Pitch offset over normalized time (0→1). Negative = tilts down.")]
        public AnimationCurve jumpPitchCurve = new AnimationCurve(
            new Keyframe(0f, -4f),
            new Keyframe(0.15f, -1f),
            new Keyframe(0.3f, 0f)
        );

        [Header("Landing Effect")]
        [Tooltip("Duration of the landing camera effect in seconds.")]
        public float landingEffectDuration = 0.3f;
        [Tooltip("A landing this many seconds after the last one or sooner (running down stairs) counts as one more of the same.")]
        [Min(0f)] public float landingAgainSeconds = 0.8f;
        [Tooltip("How much of its effect such a landing keeps.")]
        [Range(0f, 1f)] public float landingAgainShare = 0.3f;
        [Tooltip("Pitch offset over normalized time (0→1) on landing.")]
        public AnimationCurve landingPitchCurve = new AnimationCurve(
            new Keyframe(0f, 2f),
            new Keyframe(0.15f, 0.5f),
            new Keyframe(0.3f, 0f)
        );
        [Tooltip("Y position offset over normalized time (0→1) on landing.")]
        public AnimationCurve landingPositionCurve = new AnimationCurve(
            new Keyframe(0f, -0.08f),
            new Keyframe(0.15f, -0.02f),
            new Keyframe(0.3f, 0f)
        );

        [Header("Landing Velocity Multiplier")]
        [Tooltip("Directly multiplies landing velocity with the curve values. Higher = stronger effect for any given fall speed. Curve values × |velocity| × this multiplier.")]
        public float landingVelocityMultiplier = 0.2f;
        [Tooltip("Maximum clamp for the velocity-based multiplier.")]
        public float landingVelocityMaxMultiplier = 3f;

        [Header("Head Motion")]
        [Tooltip("Steps, sway, settling and breathing of the player's head, as curves. Empty = none, and the older Headbob Settings below apply.")]
        public FPCHeadMotionProfile headMotion;

        [Header("Headbob (older, plain sine waves)")]
        [Tooltip("Headbob settings asset. Controls per-state position/rotation oscillation. Not used when Head Motion is set.")]
        public FPCHeadbobSettings headbobSettings;

        [Header("State")]
        public bool debugLogging = false;
    }
}