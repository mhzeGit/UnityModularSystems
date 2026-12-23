// Applies procedural camera effects on jump and landing. Jump tilts the camera pitch down via an animation curve. Landing applies both a pitch bump and a vertical position dip based on separate curves. Effects are additive to the camera's local transform; Rest lets what shows run out, Snap takes it off instantly (cuts).

using UnityEngine;

namespace MHZE.FirstPersonController
{
    public class FPCCameraEffects
    {
        private readonly Transform cameraTransform;
        private readonly FPCSettings settings;

        private float jumpTimer;
        private float landingTimer;
        private float landingMultiplier = 1f;
        private float sinceLanding = float.MaxValue;
        private Vector3 landingMove, landingTurn;   // what the landing does now
        private Vector3 leftMove, leftTurn;         // what a landing cut short by the next one still did; it runs out
        private float leftTimer;
        private const float LeftSeconds = 0.2f;
        private bool applied;                       // an effect is on the camera now
        private Vector3 plainPosition;              // its local pose without the effect
        private Quaternion plainRotation;
        private Vector3 shownPosition;              // the camera's local pose with the effect on it
        private Quaternion shownRotation;
        private float jumpTurn;                     // what the jump does now

        public FPCCameraEffects(Transform cameraTransform, FPCSettings settings)
        {
            this.cameraTransform = cameraTransform;
            this.settings = settings;
        }

        public void TriggerJump()
        {
            jumpTimer = settings.jumpEffectDuration;
        }

        public void TriggerLanding(float verticalVelocity)
        {
            // Starting over from nothing would throw the picture back in one frame: the last landing runs out under the new one.
            leftMove = landingMove;
            leftTurn = landingTurn;
            leftTimer = LeftSeconds;

            landingTimer = settings.landingEffectDuration;
            landingMultiplier = Mathf.Clamp(
                Mathf.Abs(verticalVelocity) * settings.landingVelocityMultiplier,
                0f,
                settings.landingVelocityMaxMultiplier);
            // Down a flight of stairs he lands again and again, on knees that are bent already.
            if (sinceLanding < settings.landingAgainSeconds) landingMultiplier *= settings.landingAgainShare;
            sinceLanding = 0f;
        }

        /// <summary>Something of an effect still shows or is still to come.</summary>
        public bool IsRunning => jumpTimer > 0f || landingTimer > 0f || leftTimer > 0f || applied;

        /// <summary>
        /// Takes exactly what was added off the camera, unless somebody has posed the camera anew since then. The pose without it is
        /// kept for that: turning back by the inverse leaves a little each frame, which adds up to a tilt that stays.
        /// </summary>
        public void Revert()
        {
            if (!applied) return;
            applied = false;
            if ((cameraTransform.localPosition - shownPosition).sqrMagnitude < 1e-8f) cameraTransform.localPosition = plainPosition;
            if (cameraTransform.localRotation == shownRotation) cameraTransform.localRotation = plainRotation;
        }

        /// <summary>The player no longer jumps or lands by himself (a scripted moment begins): what shows now runs out from here.</summary>
        public void Rest()
        {
            if (jumpTimer > 0f || landingTimer > 0f)
            {
                leftMove = landingMove;
                leftTurn = landingTurn + new Vector3(jumpTurn, 0f, 0f);
                leftTimer = LeftSeconds;
                jumpTimer = landingTimer = 0f;
            }
        }

        public void Apply(float deltaTime)
        {
            if (!settings.enableJumpLandEffects) return;

            Vector3 posOffset = Vector3.zero;
            Vector3 rotOffset = Vector3.zero;
            landingMove = landingTurn = Vector3.zero;
            jumpTurn = 0f;
            if (sinceLanding < 60f) sinceLanding += deltaTime;

            if (jumpTimer > 0f)
            {
                float t = Mathf.Clamp01(1f - (jumpTimer / settings.jumpEffectDuration));
                rotOffset.x = jumpTurn = settings.jumpPitchCurve.Evaluate(t);
                jumpTimer -= deltaTime;
                if (jumpTimer <= 0f)
                    jumpTimer = 0f;
            }

            if (landingTimer > 0f)
            {
                float t = Mathf.Clamp01(1f - (landingTimer / settings.landingEffectDuration));
                landingTurn.x = settings.landingPitchCurve.Evaluate(t) * landingMultiplier;
                landingMove.y = settings.landingPositionCurve.Evaluate(t) * landingMultiplier;
                landingTimer -= deltaTime;
                if (landingTimer <= 0f)
                    landingTimer = 0f;
            }

            if (leftTimer > 0f)
            {
                leftTimer = Mathf.Max(0f, leftTimer - deltaTime);
                float share = Mathf.SmoothStep(0f, 1f, leftTimer / LeftSeconds);
                landingTurn += leftTurn * share;
                landingMove += leftMove * share;
            }

            rotOffset += landingTurn;
            posOffset += landingMove;
            if (posOffset.x == 0f && posOffset.y == 0f && rotOffset.x == 0f && rotOffset.y == 0f && rotOffset.z == 0f) return;
            plainPosition = cameraTransform.localPosition;
            plainRotation = cameraTransform.localRotation;
            cameraTransform.localPosition += posOffset;
            cameraTransform.localRotation *= Quaternion.Euler(rotOffset);
            shownPosition = cameraTransform.localPosition;
            shownRotation = cameraTransform.localRotation;
            applied = true;
        }

        public void Snap()
        {
            Revert();
            jumpTimer = 0f;
            landingTimer = 0f;
            leftTimer = 0f;
            landingMove = landingTurn = Vector3.zero;
            jumpTurn = 0f;
        }
    }
}
