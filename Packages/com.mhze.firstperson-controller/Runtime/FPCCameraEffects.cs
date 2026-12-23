// Works out the camera effects of a jump and a landing: a nod along a curve, for a landing also a dip. It only says how far (Move, Turn); the controller puts that on the object that carries the camera, anew every frame, and never on the camera itself. So nothing of it can stay behind, whoever else moves the camera meanwhile. Rest lets what shows run out, Snap takes it off instantly (cuts).

using UnityEngine;

namespace MHZE.FirstPersonController
{
    public class FPCCameraEffects
    {
        private readonly FPCSettings settings;

        private float jumpTimer;
        private float landingTimer;
        private float landingMultiplier = 1f;
        private float sinceLanding = float.MaxValue;
        private Vector3 landingMove, landingTurn;   // what the landing does now
        private Vector3 leftMove, leftTurn;         // what a landing cut short by the next one still did; it runs out
        private float leftTimer;
        private const float LeftSeconds = 0.2f;
        private float jumpTurn;                     // what the jump does now

        /// <summary>How far the effects move the view now, in its own axes (metres).</summary>
        public Vector3 Move { get; private set; }

        /// <summary>How far they turn it now (degrees; positive x looks down).</summary>
        public Vector3 Turn { get; private set; }

        public FPCCameraEffects(FPCSettings settings)
        {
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
        public bool IsRunning => jumpTimer > 0f || landingTimer > 0f || leftTimer > 0f || Move != Vector3.zero || Turn != Vector3.zero;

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

        /// <summary>One frame on: works out <see cref="Move"/> and <see cref="Turn"/>.</summary>
        public void Update(float deltaTime)
        {
            Move = Turn = Vector3.zero;
            if (!settings.enableJumpLandEffects) return;

            landingMove = landingTurn = Vector3.zero;
            jumpTurn = 0f;
            if (sinceLanding < 60f) sinceLanding += deltaTime;

            if (jumpTimer > 0f)
            {
                float t = Mathf.Clamp01(1f - (jumpTimer / settings.jumpEffectDuration));
                jumpTurn = settings.jumpPitchCurve.Evaluate(t);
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

            Move = landingMove;
            Turn = landingTurn + new Vector3(jumpTurn, 0f, 0f);
        }

        public void Snap()
        {
            jumpTimer = 0f;
            landingTimer = 0f;
            leftTimer = 0f;
            landingMove = landingTurn = Vector3.zero;
            jumpTurn = 0f;
            Move = Turn = Vector3.zero;
        }
    }
}
