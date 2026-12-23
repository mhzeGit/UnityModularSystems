using UnityEngine;

namespace MHZE.FirstPersonController
{
    /// <summary>
    /// The movement of the player's head: a dip for every step and a sway for every stride, driven by the distance really
    /// walked (nothing happens against a wall), one soft settle after stopping, and slow breathing that quickens after a run.
    /// It only works out how far the eyes are moved and tilted; <see cref="FirstPersonController"/> puts that on its camera.
    /// All shapes and numbers are in the <see cref="FPCHeadMotionProfile"/>.
    /// </summary>
    public class FPCHeadMotion
    {
        // Faster than this between two frames is a jump of the player object, not walking.
        private const float FastestWalk = 30f;

        private readonly FPCHeadMotionProfile p;

        private float speed, speedRate;      // what the rhythm follows
        private float gait, gaitRate;        // the same, slower: what the size of the steps follows
        private float stride;                // 0..1: 0 the left foot lands, 0.5 the right
        private float pull;                  // strides still to go to be in step with the feet
        private float sinceFoot, footSpacing = 1f; // dips between two footfalls
        private float steps, stepsRate, view = 1f, viewRate; // how much of the steps, and of everything, shows
        private float airTime;
        private float topSpeed, settleTime = float.MaxValue, settleSize, stepDown;
        private float breathAt, breathLength = 1f, breathDepth = 1f, effort;
        private float variationFrom = 1f, variationTo = 1f;
        private bool standing = true, startRight;
        private Vector3 carried, carriedRate;
        private uint seed = 2463534242u;     // its own dice: the game's random numbers stay as they are

        /// <summary>Metres the eyes are moved: x to the right of the way the player faces, y up.</summary>
        public Vector3 Offset { get; private set; }

        /// <summary>Degrees the view is tilted; positive to the left.</summary>
        public float Roll { get; private set; }

        /// <summary>Where a thing carried in view belongs, from where the moved eyes would take it (same frame as <see cref="Offset"/>).</summary>
        public Vector3 CarriedOffset { get; private set; }

        /// <summary>Where he is in his stride, 0..1: at 0 the left foot lands, at 0.5 the right.</summary>
        public float Stride => stride;

        /// <summary>How out of breath he is, 0..1.</summary>
        public float Effort => effort;

        /// <summary>Share of the whole motion that shows: 0 = none, 1 = as in the profile.</summary>
        public float Strength { get; set; } = 1f;

        public FPCHeadMotion(FPCHeadMotionProfile profile) { p = profile; }

        /// <summary>One frame.</summary>
        /// <param name="distance">Metres the player really moved over the ground.</param>
        /// <param name="crouched">0 standing, 1 crouching.</param>
        /// <param name="free">The player walks and looks for themselves. False: everything fades out.</param>
        public void Update(float deltaTime, float distance, bool grounded, float crouched, bool free)
        {
            if (deltaTime <= 0f) return;

            float measured = distance / deltaTime;
            if (measured > FastestWalk) measured = 0f;
            speed = Mathf.SmoothDamp(speed, measured, ref speedRate, p.paceSeconds, Mathf.Infinity, deltaTime);
            gait = Mathf.SmoothDamp(gait, speed, ref gaitRate, p.sizeSeconds, Mathf.Infinity, deltaTime);

            airTime = grounded ? 0f : airTime + deltaTime;
            bool walking = free && airTime <= p.airborneAfter;
            steps = Mathf.SmoothDamp(steps, walking ? 1f : 0f, ref stepsRate, walking ? p.returnSeconds : free ? p.airSeconds : p.takenSeconds, Mathf.Infinity, deltaTime);
            view = Mathf.SmoothDamp(view, free ? 1f : 0f, ref viewRate, free ? p.returnSeconds : p.takenSeconds, Mathf.Infinity, deltaTime);

            Walk(deltaTime);
            Settle(deltaTime, walking);
            Breathe(deltaTime);

            float dip = Mathf.Repeat(stride * 2f, 1f), side = p.stepSway.Evaluate(stride);
            float size = steps * Mathf.Lerp(1f, p.crouchedShare, crouched);
            float down = p.dropHeight.Evaluate(gait) * p.stepDrop.Evaluate(dip) * Mathf.Lerp(variationFrom, variationTo, Mathf.SmoothStep(0f, 1f, dip)) * size;
            stepDown = -down;
            if (settleTime < p.settleSeconds) down += p.settle.Evaluate(settleTime / p.settleSeconds) * settleSize * steps;
            float up = p.breath.Evaluate(breathAt) * Mathf.Lerp(p.breathHeight.x, p.breathHeight.y, effort) * breathDepth * view;

            Offset = new Vector3(p.swayWidth.Evaluate(gait) * side * size, down + up, 0f) * Strength;
            Roll = -p.leanAngle.Evaluate(gait) * side * size * Strength;
            carried = Vector3.SmoothDamp(carried, Offset * p.carriedShare, ref carriedRate, p.carriedLag, Mathf.Infinity, deltaTime);
            CarriedOffset = carried - Offset;
        }

        /// <summary>
        /// A foot of the visible body has just landed. The dip that belongs to it is pulled onto it over the next moments;
        /// footfalls between two dips are left alone, so one dip may span two or three quick steps.
        /// </summary>
        public void FootLanded()
        {
            footSpacing = Mathf.Lerp(footSpacing, Mathf.Clamp(sinceFoot, 0.1f, 1f), 0.5f);
            sinceFoot = 0f;
            float late = Mathf.Repeat(stride * 2f + 0.5f, 1f) - 0.5f; // dips past the landing of its own
            if (Mathf.Abs(late) <= footSpacing * 0.5f) pull = -late * 0.5f;
        }

        /// <summary>The player was put somewhere else: nothing of the walk before it carries over.</summary>
        public void Cut()
        {
            speed = speedRate = gait = gaitRate = topSpeed = pull = 0f;
            settleTime = float.MaxValue;
            Offset = CarriedOffset = carried = carriedRate = Vector3.zero;
            Roll = 0f;
        }

        private void Walk(float deltaTime)
        {
            if (gait < 0.05f && speed < 0.05f)
            {
                standing = true;
                return;
            }

            if (standing)
            {
                // The first step goes down from standing height, with the other foot than last time.
                standing = false;
                startRight = !startRight;
                stride = (Highest() + (startRight ? 1f : 0f)) * 0.5f;
                pull = 0f;
                sinceFoot = 0f;
                footSpacing = 1f;
            }

            float forward = speed * deltaTime / Mathf.Max(0.1f, p.strideLength.Evaluate(gait));
            float toFoot = Mathf.Clamp(pull * (1f - Mathf.Exp(-p.footLock * deltaTime)), -p.footLockMost * forward, p.footLockMost * forward);
            pull -= toFoot;
            sinceFoot += forward * 2f;

            int before = Mathf.FloorToInt(stride * 2f);
            stride += forward + toFoot;
            if (Mathf.FloorToInt(stride * 2f) != before)
            {
                variationFrom = variationTo;
                variationTo = 1f + (Dice() * 2f - 1f) * p.stepVariation;
            }
            stride = Mathf.Repeat(stride, 1f);
        }

        private void Settle(float deltaTime, bool walking)
        {
            settleTime += deltaTime;
            topSpeed = Mathf.Max(speed, Mathf.Lerp(topSpeed, speed, 1f - Mathf.Exp(-deltaTime / p.settleSeconds)));
            if (!walking) topSpeed = speed;
            else if (topSpeed > 0.5f && speed < topSpeed * p.stopShare)
            {
                // Stopped low in a step he only has to come up; stopped high he sinks first. Either way it is one movement.
                float size = p.settleDepth.Evaluate(topSpeed) - stepDown;
                topSpeed = speed;
                if (size <= 0f || settleTime < p.settleSeconds) return;
                settleTime = 0f;
                settleSize = size;
            }
        }

        private void Breathe(float deltaTime)
        {
            float goal = p.effort.Evaluate(speed);
            effort = Mathf.Lerp(effort, goal, 1f - Mathf.Exp(-deltaTime / Mathf.Max(0.01f, goal > effort ? p.effortSeconds.x : p.effortSeconds.y)));
            breathAt += deltaTime / Mathf.Max(0.2f, Mathf.Lerp(p.breathSeconds.x, p.breathSeconds.y, effort) * breathLength);
            if (breathAt < 1f) return;
            breathAt -= Mathf.Floor(breathAt);
            breathLength = 1f + (Dice() * 2f - 1f) * p.breathVariation;
            breathDepth = 1f + (Dice() * 2f - 1f) * p.breathVariation;
        }

        // Where in a dip the head is highest.
        private float Highest()
        {
            float best = 0f, top = float.MinValue;
            for (int i = 0; i < 50; i++)
            {
                float y = p.stepDrop.Evaluate(i / 50f);
                if (y > top) { top = y; best = i / 50f; }
            }
            return best;
        }

        private float Dice()
        {
            seed ^= seed << 13;
            seed ^= seed >> 17;
            seed ^= seed << 5;
            return seed / 4294967295f;
        }
    }
}
