// Handles all camera rotation logic. Accumulates mouse input into target yaw/pitch, applies sensitivity and vertical clamping, then smooths toward the target using exponential smoothing. Supports force-look that turns the camera toward a world point along an editable curve, optionally for a duration, and lets go of it without a jump. Also provides methods for adding relative yaw/pitch, syncing from the transform, and calculating crouch camera offset.

using UnityEngine;

namespace MHZE.FirstPersonController
{
    public class FPCLook
    {
        private readonly IFPCMovementDriver driver;     // root (yaw rotation only)
        private readonly Transform cameraTransform;  // camera / pivot (pitch rotation)
        private readonly FPCSettings settings;

        // Accumulated target rotation (where the player wants to look)
        private float targetYaw;
        private float targetPitch;

        // Current smoothed rotation (what's actually displayed)
        private float currentYaw;
        private float currentPitch;

        // Force look state. The turn is added on top of the look in shares of what is still missing, so the player's own
        // look (and a script that turns or places the player meanwhile) stays in it and the turn still ends on its point.
        private bool isForced;
        private bool forceLocks;          // no duration: the view belongs to the caller until StopForceLook
        private Vector2 forceTo;          // yaw, pitch to end on
        private Vector2 forceOwn;         // degrees the player turned himself since it began
        private Vector2 forceRate;        // degrees a second the turn moves the view now
        private Vector2 forceEntryRate;   // the same when it began: what the view was doing already runs out under it
        private float forceSeconds, forceAge, forceHeld;
        private float? forceLookDuration;
        private float preForceYaw;
        private float preForcePitch;

        // What is left of a turn that was stopped on its way: it slows down instead of stopping dead.
        private Vector2 leftRate;
        private const float LeftSeconds = 0.06f;
        private const float ShortestTurn = 0.2f; // seconds; a glance of a few degrees is not a jump either

        // Runtime look overrides (options menu). Default to the settings asset values.
        private float sensitivityMultiplier = 1f;
        private bool? invertYOverride;

        private object softLockOwner;
        private Vector2 softLockCenter, softLockLimits;
        private float softLockSmoothTime;

        public bool IsForced => isForced;
        /// <summary>A stopped force look is still slowing down (a few hundredths of a second; the player looks freely already).</summary>
        public bool IsReturning => leftRate != Vector2.zero;
        public float Yaw => currentYaw;
        public float Pitch => currentPitch;
        public bool IsSoftLookLocked => softLockOwner != null;

        public FPCLook(IFPCMovementDriver driver, Transform camera, FPCSettings settings)
        {
            this.driver = driver;
            this.cameraTransform = camera;
            this.settings = settings;

            // Initialize from current transform
            Vector3 camAngles = camera.localEulerAngles;
            currentPitch = camAngles.x > 180f ? camAngles.x - 360f : camAngles.x;
            currentYaw = driver.Transform.eulerAngles.y;
            targetYaw = currentYaw;
            targetPitch = currentPitch;
        }

        public void Update(FPCInput input, float deltaTime)
        {
            if (IsSoftLookLocked && deltaTime <= 0f) return;
            if (isForced)
            {
                UpdateForcedLook(deltaTime);
                if (forceLocks) return;
            }
            else if (leftRate != Vector2.zero)
            {
                UpdateLeftOver(deltaTime);
            }

            float yawBefore = currentYaw, pitchBefore = currentPitch;

            // --- Normal look: accumulate target ------------------
            Vector2 raw = input.LookInput;

            float mouseX, mouseY;
            if (input.LookFromStick)
            {
                // A stick is a held deflection, not a delta: turn it into degrees per second along the response curve.
                Vector2 turn = StickLookDegrees(raw) * (sensitivityMultiplier * deltaTime);
                mouseX = turn.x;
                mouseY = turn.y;
            }
            else
            {
                mouseX = raw.x * settings.sensitivity.x * sensitivityMultiplier * settings.inputMultiplier;
                mouseY = raw.y * settings.sensitivity.y * sensitivityMultiplier * settings.inputMultiplier;
            }

            if (invertYOverride ?? settings.invertY) mouseY = -mouseY;

            if (IsSoftLookLocked)
            {
                targetYaw = softLockCenter.x + SoftLimitDelta(Mathf.DeltaAngle(softLockCenter.x, targetYaw), mouseX, softLockLimits.x);
                targetPitch = softLockCenter.y + SoftLimitDelta(targetPitch - softLockCenter.y, -mouseY, softLockLimits.y);
            }
            else
            {
                targetYaw += mouseX;
                targetPitch -= mouseY;
            }
            targetPitch = Mathf.Clamp(targetPitch, settings.verticalRange.x, settings.verticalRange.y);

            // --- Smooth toward target ----------------------------
            // Exponential smoothing: fast when far, slow when close
            float smoothTime = IsSoftLookLocked ? Mathf.Max(settings.smoothTime, softLockSmoothTime) : settings.smoothTime;
            float smoothFactor = smoothTime > 0.001f
                ? 1f - Mathf.Exp(-(1f / smoothTime) * deltaTime)
                : 1f;

            currentYaw = Mathf.LerpAngle(currentYaw, targetYaw, smoothFactor);
            currentPitch = Mathf.Lerp(currentPitch, targetPitch, smoothFactor);
            if (isForced) forceOwn += new Vector2(Mathf.DeltaAngle(yawBefore, currentYaw), currentPitch - pitchBefore);

            ApplyRotation();
        }

        private Vector2 StickLookDegrees(Vector2 stick)
        {
            float magnitude = Mathf.Clamp01(stick.magnitude);
            if (magnitude <= 0.0001f) return Vector2.zero;

            AnimationCurve curve = settings.stickLookCurve;
            float response = curve != null && curve.length > 0 ? Mathf.Max(0f, curve.Evaluate(magnitude)) : magnitude;
            Vector2 direction = stick / stick.magnitude;
            return new Vector2(
                direction.x * response * settings.stickLookSpeed.x,
                direction.y * response * settings.stickLookSpeed.y);
        }

        // --- Forced look -----------------------------------------

        private void UpdateForcedLook(float deltaTime)
        {
            if (deltaTime <= 0f) return;
            if (forceAge < forceSeconds)
            {
                AnimationCurve curve = settings.forceLookCurve;
                float from = forceAge / forceSeconds;
                forceAge = Mathf.Min(forceSeconds, forceAge + deltaTime);
                float to = forceAge / forceSeconds;
                float done = Progress(curve, from), now = to >= 1f ? 1f : Progress(curve, to);

                Vector2 missing = new Vector2(
                    Mathf.DeltaAngle(currentYaw, forceTo.x + forceOwn.x),
                    forceTo.y + forceOwn.y - currentPitch);
                float share = to >= 1f || done >= 0.9999f ? 1f : (now - done) / (1f - done);
                // What the view was doing when the turn began runs out along x (1 - x)^2, which starts at that speed and ends still.
                Vector2 entry = forceEntryRate * forceSeconds;
                Vector2 still = entry * Entry(from); // of the way already gone, this is only borrowed
                Vector2 step = (missing + still) * share + entry * (Entry(to) - Entry(from));
                if (to >= 1f) step = missing;
                Add(step);
                forceRate = step / deltaTime;
            }
            else
            {
                forceRate = Vector2.zero;
                forceHeld += deltaTime;
                if (forceLookDuration.HasValue && forceHeld >= forceLookDuration.Value)
                    isForced = false;
            }

            if (forceLocks)
            {
                targetYaw = currentYaw;
                targetPitch = currentPitch;
            }

            ApplyRotation();
        }

        private void UpdateLeftOver(float deltaTime)
        {
            if (deltaTime <= 0f) return;
            float left = Mathf.Exp(-deltaTime / LeftSeconds);
            Add(leftRate * (LeftSeconds * (1f - left)));
            leftRate *= left;
            if (leftRate.sqrMagnitude < 1f) leftRate = Vector2.zero;
        }

        // Turns the shown view and what the player is still turning towards together.
        private void Add(Vector2 degrees)
        {
            float min = settings.verticalRange.x, max = settings.verticalRange.y;
            targetYaw += degrees.x;
            currentYaw += degrees.x;
            targetPitch = Mathf.Clamp(targetPitch + degrees.y, min, max);
            currentPitch = Mathf.Clamp(currentPitch + degrees.y, min, max);
        }

        private static float Progress(AnimationCurve curve, float x)
            => curve != null && curve.length > 1 ? curve.Evaluate(x) : x * x * (3f - 2f * x);

        private static float Entry(float x) => x * (1f - x) * (1f - x);

        // How long it takes at least, so that neither the turn (from rest, eased) nor the turn it cuts short is braked harder than
        // this many degrees a second, each second: 0.75 degrees between two pictures at 60 a second.
        private const float Gentle = 2700f;

        private static float GentleSeconds(float angle, float rate)
            => (4f * rate + Mathf.Sqrt(16f * rate * rate + 24f * angle * Gentle)) / (2f * Gentle);

        // --- Public API ------------------------------------------

        /// <summary>Limit input around the current view, with increasing resistance near each angular limit.</summary>
        public bool TryBeginSoftLookLock(object owner, Vector2 angleLimits, float smoothTime = .12f)
        {
            if (owner == null) throw new System.ArgumentNullException(nameof(owner));
            if (!(angleLimits.x >= 0 && angleLimits.x < 180 && angleLimits.y >= 0 && angleLimits.y < 180))
                throw new System.ArgumentOutOfRangeException(nameof(angleLimits));
            if (!(smoothTime >= 0 && smoothTime < float.PositiveInfinity))
                throw new System.ArgumentOutOfRangeException(nameof(smoothTime));
            if (IsSoftLookLocked) return ReferenceEquals(softLockOwner, owner);
            if (isForced && forceAge < forceSeconds) return false;
            isForced = false; // a look that has arrived hands over to the lock
            forceRate = leftRate = Vector2.zero;
            softLockOwner = owner;
            softLockCenter = new Vector2(currentYaw, currentPitch);
            softLockLimits = angleLimits;
            softLockSmoothTime = smoothTime;
            targetYaw = currentYaw;
            targetPitch = currentPitch;
            return true;
        }

        /// <summary>Release only this owner's limit, keeping the displayed view and discarding pending input.</summary>
        public void EndSoftLookLock(object owner)
        {
            if (IsSoftLookLocked && ReferenceEquals(softLockOwner, owner)) ClearSoftLookLock();
        }

        internal void ClearSoftLookLock()
        {
            softLockOwner = null;
            targetYaw = currentYaw;
            targetPitch = currentPitch;
        }

        private static float SoftLimitDelta(float offset, float delta, float limit)
        {
            if (limit <= 0f) return 0f;
            // Turning back is immediate; discarded outward input never builds up behind the limit.
            if (offset * delta < 0f)
            {
                float inward = Mathf.Sign(delta) * Mathf.Min(Mathf.Abs(delta), Mathf.Abs(offset));
                offset += inward;
                delta -= inward;
            }
            if (delta == 0f) return offset;
            return Mathf.Sign(delta) * (limit - (limit - Mathf.Abs(offset)) * Mathf.Exp(-Mathf.Abs(delta) / limit));
        }

        /// <summary>
        /// Multiply the settings asset's look sensitivity at runtime (options menu).
        /// The settings asset itself is never modified. 1 = unchanged.
        /// </summary>
        public void SetSensitivityMultiplier(float multiplier)
        {
            sensitivityMultiplier = Mathf.Max(0.0001f, multiplier);
        }

        /// <summary>Override the settings asset's invert-Y flag at runtime (options menu).</summary>
        public void SetInvertY(bool invert)
        {
            invertYOverride = invert;
        }

        /// <summary>Drop the runtime invert-Y override and use the settings asset value.</summary>
        public void ClearInvertYOverride()
        {
            invertYOverride = null;
        }

        /// <summary>
        /// Turns the view to a point along <see cref="FPCSettings.forceLookCurve"/>, from where it is and with the speed it has.
        /// </summary>
        /// <param name="worldPoint">Measured from the player's feet, not his eyes.</param>
        /// <param name="duration">Seconds the look counts as forced after it has arrived. The player's own look adds on top all the
        /// while. Null: the view is held, without the player's look, until <see cref="StopForceLook"/>.</param>
        /// <param name="speed">Degrees a second on average; null the settings' <c>lookAtSpeed</c>.</param>
        public void ForceLookAt(Vector3 worldPoint, float? duration = null, float? speed = null)
        {
            Vector3 dirToTarget = worldPoint - driver.Transform.position;
            if (dirToTarget.sqrMagnitude < 0.001f) return;

            if (IsSoftLookLocked) ClearSoftLookLock();

            dirToTarget.Normalize();

            preForceYaw = currentYaw;
            preForcePitch = currentPitch;
            forceEntryRate = isForced ? forceRate : leftRate;
            leftRate = Vector2.zero;
            forceLocks = !duration.HasValue;
            if (forceLocks) // his own turn is taken over with its speed, too
            {
                float smooth = Mathf.Max(settings.smoothTime, 0.001f);
                forceEntryRate += Vector2.ClampMagnitude(new Vector2(Mathf.DeltaAngle(currentYaw, targetYaw), targetPitch - currentPitch) / smooth, 400f);
                targetYaw = currentYaw;
                targetPitch = currentPitch;
            }

            forceTo = new Vector2(
                Mathf.Atan2(dirToTarget.x, dirToTarget.z) * Mathf.Rad2Deg,
                Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(dirToTarget.y, -1f, 1f)) * Mathf.Rad2Deg, settings.verticalRange.x, settings.verticalRange.y));
            forceOwn = Vector2.zero;
            float angle = Mathf.Max(Mathf.Abs(Mathf.DeltaAngle(currentYaw, forceTo.x)), Mathf.Abs(forceTo.y - currentPitch));
            forceSeconds = Mathf.Max(ShortestTurn, angle / Mathf.Max(1f, speed ?? settings.lookAtSpeed), GentleSeconds(angle, forceEntryRate.magnitude));
            forceAge = 0f;
            forceHeld = 0f;

            isForced = true;
            forceLookDuration = duration;
        }

        public void ForceLookAt(Transform target, float? duration = null, float? speed = null)
        {
            if (target == null) return;
            ForceLookAt(target.position, duration, speed);
        }

        /// <summary>
        /// Ends a forced look where the view is now: the player looks freely at once, and a turn that was still under way slows
        /// down on top of that. With <paramref name="snapBack"/> the view jumps back to where it was before (for real cuts only).
        /// </summary>
        public void StopForceLook(bool snapBack = false)
        {
            if (!isForced && !IsReturning) return;

            if (snapBack)
            {
                if (isForced)
                {
                    currentYaw = preForceYaw;
                    currentPitch = preForcePitch;
                    targetYaw = currentYaw;
                    targetPitch = currentPitch;
                    ApplyRotation();
                }

                leftRate = Vector2.zero;
            }
            else if (isForced)
            {
                leftRate = forceRate;
            }

            isForced = false;
            forceRate = Vector2.zero;
        }

        /// <summary>
        /// Turn the shown view and the player's pending target together (degrees; positive pitch looks down),
        /// so look input that is still being smoothed is kept.
        /// </summary>
        public void Turn(float yawDegrees, float pitchDegrees)
        {
            float min = settings.verticalRange.x, max = settings.verticalRange.y;
            targetYaw += yawDegrees;
            currentYaw += yawDegrees;
            targetPitch = Mathf.Clamp(targetPitch + pitchDegrees, min, max);
            currentPitch = Mathf.Clamp(currentPitch + pitchDegrees, min, max);
            if (IsSoftLookLocked) softLockCenter += new Vector2(yawDegrees, pitchDegrees);
            ApplyRotation();
        }

        public void AddYaw(float degrees)
        {
            targetYaw += degrees;
            currentYaw = targetYaw;
            ApplyRotation();
        }

        public void AddPitch(float degrees)
        {
            targetPitch -= degrees;
            targetPitch = Mathf.Clamp(targetPitch, settings.verticalRange.x, settings.verticalRange.y);
            currentPitch = targetPitch;
            ApplyRotation();
        }

        /// <summary>
        /// The look goes on from the body's yaw and the camera pivot's pitch as they are now. A forced look with a duration ends:
        /// it was meant for the view before, and one asked for while the controls were off would turn the player long after.
        /// </summary>
        public void SyncWithTransform()
        {
            softLockOwner = null;
            leftRate = Vector2.zero;
            if (isForced && !forceLocks)
            {
                isForced = false;
                forceRate = Vector2.zero;
            }

            Vector3 camAngles = cameraTransform.localEulerAngles;
            currentPitch = camAngles.x > 180f ? camAngles.x - 360f : camAngles.x;
            currentYaw = driver.Transform.eulerAngles.y;
            targetYaw = currentYaw;
            targetPitch = currentPitch;
        }

        /// <summary>
        /// Camera Y offset based on crouch progress (0=standing, 1=full crouch).
        /// </summary>
        public float GetCrouchCameraOffset(float crouchNormalized, float standHeight, float crouchHeight)
        {
            return -(crouchNormalized * (standHeight - crouchHeight));
        }

        // --- Internal --------------------------------------------

        private void ApplyRotation()
        {
            driver.SetRotation(Quaternion.Euler(0f, currentYaw, 0f));
            cameraTransform.localRotation = Quaternion.Euler(currentPitch, 0f, 0f);
        }
    }
}
