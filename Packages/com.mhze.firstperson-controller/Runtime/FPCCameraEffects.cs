// Applies procedural camera effects on jump and landing. Jump tilts the camera pitch down via an animation curve. Landing applies both a pitch bump and a vertical position dip based on separate curves. Effects are additive to the camera's local transform and can be snapped off instantly.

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
        private Vector3 lastAppliedPositionOffset;
        private Quaternion lastAppliedRotationOffset = Quaternion.identity;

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

        public void Revert()
        {
            cameraTransform.localPosition -= lastAppliedPositionOffset;
            cameraTransform.localRotation *= Quaternion.Inverse(lastAppliedRotationOffset);
            lastAppliedPositionOffset = Vector3.zero;
            lastAppliedRotationOffset = Quaternion.identity;
        }

        public void Apply(float deltaTime)
        {
            if (!settings.enableJumpLandEffects) return;

            Vector3 posOffset = Vector3.zero;
            Vector3 rotOffset = Vector3.zero;
            landingMove = landingTurn = Vector3.zero;
            if (sinceLanding < 60f) sinceLanding += deltaTime;

            if (jumpTimer > 0f)
            {
                float t = Mathf.Clamp01(1f - (jumpTimer / settings.jumpEffectDuration));
                rotOffset.x = settings.jumpPitchCurve.Evaluate(t);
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
            cameraTransform.localPosition += posOffset;
            cameraTransform.localRotation *= Quaternion.Euler(rotOffset);

            lastAppliedPositionOffset = posOffset;
            lastAppliedRotationOffset = Quaternion.Euler(rotOffset);
        }

        public void Snap()
        {
            Revert();
            jumpTimer = 0f;
            landingTimer = 0f;
            leftTimer = 0f;
            landingMove = landingTurn = Vector3.zero;
        }
    }
}
