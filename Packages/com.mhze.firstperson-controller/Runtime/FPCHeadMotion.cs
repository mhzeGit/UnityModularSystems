using System;
using UnityEngine;

namespace MHZE.FirstPersonController
{
    /// <summary>
    /// The movement of the player's head: a real stride of six movements (up, side, forward, nod, turn, lean) for walking and
    /// for running, a landing with weight on every footfall, hard or cushioned, the body leaning into a start, a stop and a turn,
    /// no two steps alike, and breathing while he stands. The visible body's feet set the rhythm when they report (<see cref="FootComing"/>,
    /// <see cref="FootLanded(bool,float)"/>); without them the distance really walked does. It only works out how far the
    /// eyes are moved and turned; <see cref="FirstPersonController"/> puts that on its camera. All shapes and numbers are in
    /// the <see cref="FPCHeadMotionProfile"/>.
    /// </summary>
    public class FPCHeadMotion
    {
        /// <summary>A place and a way of looking, relative to where the eyes would be: metres (x right, y up, z forward) and degrees.</summary>
        public struct Pose
        {
            public Vector3 move;
            /// <summary>x nod down, y turn right, z lean left, as Unity's Euler angles.</summary>
            public Vector3 turn;

            public static Pose operator +(Pose a, Pose b) => new Pose { move = a.move + b.move, turn = a.turn + b.turn };
            public static Pose operator -(Pose a, Pose b) => new Pose { move = a.move - b.move, turn = a.turn - b.turn };
            public static Pose operator *(Pose a, float b) => new Pose { move = a.move * b, turn = a.turn * b };
            public static Pose Lerp(Pose a, Pose b, float t) => a + (b - a) * t;
            public static Pose Scale(Pose a, Pose b) => new Pose { move = Vector3.Scale(a.move, b.move), turn = Vector3.Scale(a.turn, b.turn) };
        }

        private struct Landing { public float age, size; public bool left; }
        private struct Shove { public float at; public Vector3 start, stop, turn; }

        // Faster than this between two frames is a jump of the player object, not walking.
        private const float FastestWalk = 30f;
        private const float FeetForgotten = 0.6f; // seconds after which feet that say nothing count as not there

        private readonly FPCHeadMotionProfile p;

        private float clock;
        private Vector3 pace, paceRate;      // his velocity over the ground, world
        private float gait, gaitRate;        // speed: what the size of the steps follows
        private float stride, stridePace, stridePaceRate, behind; // 0..1: 0 the left foot lands, 0.5 the right; strides a second; how far it is behind the feet
        private float steps, stepsRate, view = 1f, viewRate; // how much of the steps, and of everything, shows
        private float airTime, climb, climbRate;
        private bool standing = true, startRight, untuned = true; // untuned: the first foot that reports sets the stride, unseen

        // The visible body's feet
        private float feetSeen = float.MaxValue, comingIn, comingInterval = 0.3f, comingWeight = 1f;
        private bool comingLeft, coming;

        private readonly Landing[] landings = new Landing[6];
        private int lastLanding;
        private readonly Shove[] shoves = new Shove[256];
        private int lastShove = -1, shoveCount;
        private float shoveWait;
        private Vector3 shoveFrom, shoveStart, shoveStop, shoveTurn;

        private Pose scale = One, scaleTo = One, scaleRate, stray, strayTo, strayRate;
        private float weight = 1f, weightRate;

        private float topSpeed, stoppedAt = -99f;
        private int stopStep = 99;
        private float breathAt, breathLength = 1f, breathDepth = 1f, effort, shiftAt, shiftLength = 1f, still = 1f, stillRate;
        private Pose carried, carriedRate;
        private Pose wanted, soft, softRate; // the cushion: where the head would be without it, and where it is
        private Pose perStep = One, perStride = One; // what gives the swing its size back behind the cushion
        private float stepSeconds = 0.4f, nodMiddle;
        private uint seed = 2463534242u;     // its own dice: the game's random numbers stay as they are

        private static readonly Pose One = new Pose { move = Vector3.one, turn = Vector3.one };

        /// <summary>Metres the eyes are moved: x to the right of the way the player faces, y up, z forward.</summary>
        public Vector3 Offset { get; private set; }

        /// <summary>
        /// Degrees the picture is turned: x nod down, y to the right, z tilted to the left. Only the picture: what the player
        /// looks and aims at does not change with it.
        /// </summary>
        public Vector3 Turn { get; private set; }

        /// <summary>Degrees the picture is tilted; positive to the left.</summary>
        public float Roll => Turn.z;

        /// <summary>Where a thing carried in view belongs, from where the moved eyes would take it (same frame as <see cref="Offset"/>).</summary>
        public Vector3 CarriedOffset { get; private set; }

        /// <summary>The same for the way it points, in degrees.</summary>
        public Vector3 CarriedTurn { get; private set; }

        /// <summary>Where he is in his stride, 0..1: at 0 the left foot lands, at 0.5 the right.</summary>
        public float Stride => stride;

        /// <summary>How out of breath he is, 0..1.</summary>
        public float Effort => effort;

        /// <summary>Share of the whole motion that shows: 0 = none, 1 = as in the profile.</summary>
        public float Strength { get; set; } = 1f;

        public FPCHeadMotion(FPCHeadMotionProfile profile)
        {
            p = profile;
            for (int i = 0; i < landings.Length; i++) landings[i].age = float.MaxValue;
        }

        /// <summary>One frame.</summary>
        /// <param name="walked">Metres the player really moved over the ground, in the world.</param>
        /// <param name="climbed">Metres he went up (or down) with it.</param>
        /// <param name="facing">The way his body faces.</param>
        /// <param name="crouched">0 standing, 1 crouching.</param>
        /// <param name="free">The player walks and looks for themselves. False: everything fades out.</param>
        public void Update(float deltaTime, Vector3 walked, float climbed, Quaternion facing, bool grounded, float crouched, bool free)
        {
            FPCHeadMotionVersion v = p.Playing;
            if (deltaTime <= 0f || v == null) return;
            float passed = deltaTime;
            deltaTime = Mathf.Min(deltaTime, p.longestFrame); // after a long frame the head goes on from where the picture was
            clock += deltaTime;

            walked.y = 0f;
            Vector3 measured = walked / passed;
            if (measured.sqrMagnitude > FastestWalk * FastestWalk) measured = Vector3.zero;
            pace = Vector3.SmoothDamp(pace, measured, ref paceRate, p.paceSeconds, Mathf.Infinity, deltaTime);
            float speed = pace.magnitude;
            gait = Mathf.SmoothDamp(gait, speed, ref gaitRate, speed < gait && v.settleSeconds > 0f ? v.settleSeconds : p.sizeSeconds, Mathf.Infinity, deltaTime);
            float slope = speed > 0.5f && grounded ? Mathf.Clamp(climbed / passed / speed, -1f, 1f) : 0f;
            climb = Mathf.SmoothDamp(climb, slope, ref climbRate, 0.25f, Mathf.Infinity, deltaTime);

            airTime = grounded ? 0f : airTime + deltaTime;
            bool walking = free && airTime <= p.airborneAfter;
            steps = Mathf.SmoothDamp(steps, walking ? 1f : 0f, ref stepsRate, walking ? p.returnSeconds : free ? p.airSeconds : p.takenSeconds, Mathf.Infinity, deltaTime);
            view = Mathf.SmoothDamp(view, free ? 1f : 0f, ref viewRate, free ? p.returnSeconds : p.takenSeconds, Mathf.Infinity, deltaTime);

            for (int i = 0; i < landings.Length; i++) landings[i].age += deltaTime;
            Walk(v, deltaTime, passed, speed);
            Keep(deltaTime);
            Push(deltaTime, walking);
            Breathe(deltaTime, speed);
            Uneven(deltaTime);

            float run = Mathf.Clamp01(p.runBySpeed.Evaluate(gait));
            float size = p.sizeBySpeed.Evaluate(gait) * steps * Mathf.Lerp(1f, p.crouchedShare, crouched);
            Pose head = Pose.Scale(StrideNow(v, run), scale) * (size * weight) + stray * (size * p.unevenness);
            float stairs = Mathf.Abs(climb) * size;
            head.turn.x += p.stairsLean.x * stairs * (climb > 0f ? 1f : 0.5f);
            head.move.z += p.stairsLean.y * climb * size;
            Pose lean = Leaning(v, Quaternion.Inverse(facing)) * steps;
            Pose hits = Landings(v, run, deltaTime) * (steps * Mathf.Lerp(1f, p.crouchedShare, crouched) * (1f + p.stairsImpact * Mathf.Abs(climb)) * p.impact);
            Pose idle = Standing(deltaTime, size) * view;

            Pose all = Cushion(head + lean + hits + idle, deltaTime);
            all.turn.z *= p.roll;
            Offset = all.move * (Strength * p.strength * p.location);
            Turn = all.turn * (Strength * p.strength * p.rotation) + Steady(v.steadyDistance);

            Pose now = new Pose { move = Offset, turn = Turn };
            Swing(now, deltaTime);
            Pose shown = (carried - now) * p.carriedShare;
            CarriedOffset = shown.move;
            CarriedTurn = shown.turn;
        }

        /// <summary>
        /// The next foot of the visible body is on its way: which one, in how many seconds it lands, the seconds between two
        /// landings, and how hard it will land (1 = an ordinary step). Call it every frame; the stride then meets the foot.
        /// </summary>
        public void FootComing(bool left, float seconds, float interval, float footWeight = 1f)
        {
            coming = true;
            feetSeen = 0f;
            comingLeft = left;
            comingIn = seconds;
            comingInterval = Mathf.Clamp(interval, 0.12f, 1.5f);
            comingWeight = footWeight;
        }

        /// <summary>A foot of the visible body has just landed: the head takes the blow.</summary>
        public void FootLanded(bool left, float footWeight = 1f)
        {
            feetSeen = 0f;
            Land(left, footWeight);
        }

        /// <summary>The player was put somewhere else: nothing of the walk before it carries over.</summary>
        public void Cut()
        {
            pace = paceRate = shoveFrom = shoveStart = shoveStop = shoveTurn = Vector3.zero;
            gait = gaitRate = topSpeed = climb = climbRate = nodMiddle = behind = 0f;
            stopStep = 99;
            shoveCount = 0;
            for (int i = 0; i < landings.Length; i++) landings[i].age = float.MaxValue;
            Offset = Turn = CarriedOffset = CarriedTurn = Vector3.zero;
            carried = carriedRate = wanted = soft = softRate = default;
        }

        // ------------------------------------------------------------ the stride

        private Pose StrideNow(FPCHeadMotionVersion v, float run)
        {
            float late = Mathf.Repeat(stride - v.neckSeconds / Mathf.Max(0.2f, 2f * comingInterval), 1f);
            Pose now = Pose.Lerp(At(v.walk, stride, late), At(v.run, stride, late), run);
            if (p.landingSoftness <= 0f) return now;
            // What both feet do alike swings once a step, what they do differently (side to side, a limp) once in two.
            float x = Mathf.Repeat(stride + 0.5f, 1f), xLate = Mathf.Repeat(late + 0.5f, 1f);
            Pose other = Pose.Lerp(At(v.walk, x, xLate), At(v.run, x, xLate), run);
            return Pose.Scale((now + other) * 0.5f, perStep) + Pose.Scale((now - other) * 0.5f, perStride);
        }

        private static Pose At(FPCHeadGait g, float x, float late) => new Pose
        {
            move = new Vector3(g.side.Evaluate(x), g.up.Evaluate(x), g.forward.Evaluate(x)),
            turn = new Vector3(g.nod.Evaluate(late), g.turn.Evaluate(late), g.lean.Evaluate(late)),
        };

        private void Walk(FPCHeadMotionVersion v, float deltaTime, float passed, float speed)
        {
            feetSeen += passed;
            bool feet = feetSeen < FeetForgotten;

            topSpeed = Mathf.Max(speed, topSpeed * Mathf.Exp(-deltaTime / 0.4f));
            if (!feet && topSpeed > 1.5f && speed < topSpeed * 0.35f)
            {
                stoppedAt = clock;
                stopStep = 0;
                topSpeed = speed;
            }
            if (stopStep < p.stopSteps.length && clock - stoppedAt >= p.stopSteps[stopStep].time)
            {
                if (speed < 1f && steps > 0.5f) Land(stopStep % 2 == 0 == startRight, p.stopSteps[stopStep].value / Mathf.Max(0.05f, v.smallLanding));
                stopStep++;
            }

            if (gait < 0.05f && speed < 0.05f)
            {
                standing = true;
                coming = false;
                return;
            }

            if (standing)
            {
                // With the other foot than last time; the stride grows in from nothing, so it may start anywhere.
                standing = false;
                startRight = !startRight;
                stride = startRight ? 0.2f : 0.7f;
                untuned = true;
            }
            if (steps < 0.1f) untuned = true; // back from the air or from a scene

            float usual;
            if (feet) usual = 0.5f / comingInterval;
            else
            {
                usual = speed / Mathf.Max(0.1f, p.strideLength.Evaluate(gait));
                comingInterval = Mathf.Clamp(0.5f / Mathf.Max(0.01f, usual), 0.12f, 1.5f);
            }

            // The stride keeps step with the feet by going a little faster or slower all the way. It never waits for a foot and
            // never jumps to it: that is a stop in the picture at every step, longer the fewer frames there are.
            if (feet && coming)
            {
                comingIn = Mathf.Max(0f, comingIn - passed);
                float beat = (comingLeft ? 0f : 0.5f) - 0.5f * Mathf.Clamp01(comingIn / comingInterval);
                if (untuned)
                {
                    stride = Mathf.Repeat(beat, 1f);
                    stridePace = usual;
                    stridePaceRate = 0f;
                }
                untuned = false;
                behind = Mathf.Repeat(beat - stride + 0.5f, 1f) - 0.5f;
                coming = false; // said anew every frame
            }
            else if (!feet) behind = 0f;
            stridePace = Mathf.SmoothDamp(stridePace, usual * Mathf.Clamp(1f + behind * p.keepsStep, 0.6f, 1.6f), ref stridePaceRate, 0.05f, Mathf.Infinity, deltaTime);
            weight = Mathf.SmoothDamp(weight, feet ? Mathf.Lerp(1f, comingWeight, 0.6f) : 1f, ref weightRate, p.unevenSeconds, Mathf.Infinity, deltaTime);

            int before = Mathf.FloorToInt(stride * 2f);
            stride += stridePace * deltaTime;
            behind -= (stridePace - usual) * deltaTime;
            bool landed = Mathf.FloorToInt(stride * 2f) != before;
            stride = Mathf.Repeat(stride, 1f);
            if (landed && !feet && steps > 0.3f) Land(stride < 0.5f, 1f + (Dice() * 2f - 1f) * v.variation * 0.7f * Rough * p.unevenness);
        }

        // ------------------------------------------------------------ the landing of a foot

        private void Land(bool left, float footWeight)
        {
            FPCHeadMotionVersion v = p.Playing;
            if (v == null) return;
            lastLanding = (lastLanding + 1) % landings.Length;
            landings[lastLanding] = new Landing { left = left, size = footWeight * Mathf.Lerp(v.smallLanding, 1f, p.sizeBySpeed.Evaluate(gait)) };

            // The next step is a little different in each of its six movements.
            float share = v.variation * Rough * p.unevenness, metres = v.strayMetres * Rough, degrees = v.strayDegrees * Rough;
            scaleTo = new Pose { move = Vector3.one + Any() * share, turn = Vector3.one + Any() * share };
            strayTo = new Pose { move = Any() * metres, turn = Any() * degrees };
        }

        private Pose Landings(FPCHeadMotionVersion v, float run, float deltaTime)
        {
            Pose sum = default;
            float lasts = v.landing.length > 0 ? v.landing[v.landing.length - 1].time : 0f;
            float late = v.neckSeconds * 0.5f, longer = 1f + Mathf.Max(0f, p.cushionNodLonger) * p.landingSoftness;
            FPCHeadGait a = v.walk, b = v.run;
            float drop = Mathf.Lerp(a.landingDrop, b.landingDrop, run) * perStep.move.y, ahead = Mathf.Lerp(a.landingForward, b.landingForward, run) * perStep.move.z;
            float nod = Mathf.Lerp(a.landingNod, b.landingNod, run) * perStep.turn.x, tilt = Mathf.Lerp(a.landingLean, b.landingLean, run) * perStride.turn.z;
            for (int i = 0; i < landings.Length; i++)
            {
                Landing hit = landings[i];
                if (hit.age > lasts * longer + late) continue;
                float body = v.landing.Evaluate(hit.age) * hit.size, neck = hit.age > late ? v.landing.Evaluate((hit.age - late) / longer) * hit.size : 0f;
                sum.move.y -= drop * body;
                sum.move.z += ahead * body;
                sum.turn.x += nod * neck;
                sum.turn.z += tilt * neck * (hit.left ? 1f : -1f);
            }
            // Longer nods run into each other; without this he would look down more, the softer he lands.
            nodMiddle = Mathf.Lerp(nodMiddle, sum.turn.x, 1f - Mathf.Exp(-deltaTime / 0.6f));
            sum.turn.x -= nodMiddle * (1f - 1f / longer);
            return sum;
        }

        // ------------------------------------------------------------ the cushion of knees, hips and neck

        // His eyes hold on to a point ahead while his head goes up, down and aside, so what he looks at stays in the middle of the picture.
        private Vector3 Steady(float distance) => distance <= 0f
            ? Vector3.zero
            : new Vector3(Mathf.Atan2(Offset.y, distance), -Mathf.Atan2(Offset.x, distance), 0f) * Mathf.Rad2Deg;

        // A head never stops dead: what is between the foot and the eyes gives way. So the head comes after where the step
        // would put it, without swinging past. That takes most from the hardest stops and a little from the whole swing;
        // the swing gets that little back beforehand (Keep), by how often he steps.
        private Pose Cushion(Pose to, float deltaTime)
        {
            Follow(ref soft.move, ref softRate.move, wanted.move, to.move, p.cushionSeconds.x * p.landingSoftness, deltaTime);
            Follow(ref soft.turn, ref softRate.turn, wanted.turn, to.turn, p.cushionSeconds.y * p.landingSoftness, deltaTime);
            wanted = to;
            return soft;
        }

        private void Keep(float deltaTime)
        {
            stepSeconds = Mathf.Lerp(stepSeconds, comingInterval, 1f - Mathf.Exp(-deltaTime / 0.15f));
            float body = p.cushionSeconds.x * p.landingSoftness, neck = p.cushionSeconds.y * p.landingSoftness;
            float step = Mathf.Max(0.22f, stepSeconds); // hurried little steps come out smaller
            perStep = new Pose { move = Vector3.one * Kept(body, step), turn = Vector3.one * Kept(neck, step) };
            perStride = new Pose { move = Vector3.one * Kept(body, 2f * step), turn = Vector3.one * Kept(neck, 2f * step) };
        }

        private float Kept(float cushion, float swing)
        {
            float slow = 2f * Mathf.PI * cushion * p.cushionKeepsSize / swing;
            return 1f + slow * slow;
        }

        // Comes after something that moves evenly from one place to the next during the frame. Worked out exactly, so every frame rate gives the same.
        internal static void Follow(ref Vector3 at, ref Vector3 rate, Vector3 from, Vector3 to, float seconds, float deltaTime)
        {
            Vector3 pace = (to - from) / deltaTime;
            if (seconds < 0.001f)
            {
                at = to;
                rate = pace;
                return;
            }
            float w = 1f / seconds, fade = Mathf.Exp(-w * deltaTime);
            Vector3 behind = pace * (2f * seconds), off = at - from + behind, push = rate - pace + off * w;
            at = to - behind + (off + push * deltaTime) * fade;
            rate = pace + (push - (off + push * deltaTime) * w) * fade;
        }

        // ------------------------------------------------------------ leaning into a start, a stop, a turn

        private void Push(float deltaTime, bool walking)
        {
            Vector3 change = pace - shoveFrom;
            shoveFrom = pace;
            if (walking && change.sqrMagnitude > 1e-10f)
            {
                Vector3 way = pace.sqrMagnitude > 0.04f ? pace.normalized : (pace - change).normalized;
                float along = Vector3.Dot(change, way);
                if (along > 0f) shoveStart += way * along;
                else shoveStop -= way * along; // he goes on the way he was going
                shoveTurn += change - way * along;
            }

            shoveWait += deltaTime;
            if (shoveWait < 1f / 90f) return;
            shoveWait = 0f;
            if ((shoveStart + shoveStop + shoveTurn).sqrMagnitude < 1e-8f && shoveStart.sqrMagnitude < 1e-8f) return;
            lastShove = (lastShove + 1) % shoves.Length;
            shoveCount = Mathf.Min(shoveCount + 1, shoves.Length);
            shoves[lastShove] = new Shove { at = clock, start = shoveStart, stop = shoveStop, turn = shoveTurn };
            shoveStart = shoveStop = shoveTurn = Vector3.zero;
        }

        private Pose Leaning(FPCHeadMotionVersion v, Quaternion toBody)
        {
            Vector3 start = Vector3.zero, stop = Vector3.zero, turn = Vector3.zero;
            float startSeconds = Lasts(v.start), stopSeconds = Lasts(v.stop), turnSeconds = Lasts(v.turn), longest = Mathf.Max(startSeconds, Mathf.Max(stopSeconds, turnSeconds));
            for (int i = 0; i < shoveCount; i++)
            {
                Shove s = shoves[(lastShove - i + shoves.Length) % shoves.Length];
                float age = clock - s.at;
                if (age > longest) break;
                if (age <= startSeconds) start += s.start * v.start.move.Evaluate(age);
                if (age <= stopSeconds) stop += s.stop * v.stop.move.Evaluate(age);
                if (age <= turnSeconds) turn += s.turn * v.turn.move.Evaluate(age);
            }
            return Lean(v.start, toBody * start) + Lean(v.stop, toBody * stop) + Lean(v.turn, toBody * turn);
        }

        private static float Lasts(FPCHeadShove s) => s.move.length > 0 ? s.move[s.move.length - 1].time : 0f;

        private static Pose Lean(FPCHeadShove s, Vector3 push)
        {
            float amount = push.magnitude;
            if (amount < 1e-4f) return default;
            push *= s.most * (float)Math.Tanh(amount / s.most) / amount; // more and more pushes less and less
            return new Pose
            {
                move = new Vector3(push.x * s.metres, -push.magnitude * s.drop, push.z * s.metres),
                turn = new Vector3(push.z * s.degrees, 0f, -push.x * s.degrees),
            };
        }

        // ------------------------------------------------------------ no two steps alike

        private float Rough => 1f + p.roughGround * (effort + Mathf.Clamp01(Mathf.Abs(climb) * 1.6f));

        private void Uneven(float deltaTime)
        {
            float seconds = p.unevenSeconds;
            scale.move = Vector3.SmoothDamp(scale.move, scaleTo.move, ref scaleRate.move, seconds, Mathf.Infinity, deltaTime);
            scale.turn = Vector3.SmoothDamp(scale.turn, scaleTo.turn, ref scaleRate.turn, seconds, Mathf.Infinity, deltaTime);
            stray.move = Vector3.SmoothDamp(stray.move, strayTo.move, ref strayRate.move, seconds, Mathf.Infinity, deltaTime);
            stray.turn = Vector3.SmoothDamp(stray.turn, strayTo.turn, ref strayRate.turn, seconds, Mathf.Infinity, deltaTime);
        }

        private Vector3 Any() => new Vector3(Dice() * 2f - 1f, Dice() * 2f - 1f, Dice() * 2f - 1f);

        private float Dice()
        {
            seed ^= seed << 13;
            seed ^= seed >> 17;
            seed ^= seed << 5;
            return seed / 4294967295f;
        }

        // ------------------------------------------------------------ standing

        private void Breathe(float deltaTime, float speed)
        {
            float goal = p.effort.Evaluate(speed);
            effort = Mathf.Lerp(effort, goal, 1f - Mathf.Exp(-deltaTime / Mathf.Max(0.01f, goal > effort ? p.effortSeconds.x : p.effortSeconds.y)));
            breathAt += deltaTime / Mathf.Max(0.2f, Mathf.Lerp(p.breathSeconds.x, p.breathSeconds.y, effort) * breathLength);
            if (breathAt < 1f) return;
            breathAt -= Mathf.Floor(breathAt);
            breathLength = 1f + (Dice() * 2f - 1f) * p.breathVariation;
            breathDepth = 1f + (Dice() * 2f - 1f) * p.breathVariation;
        }

        private Pose Standing(float deltaTime, float walking)
        {
            still = Mathf.SmoothDamp(still, 1f - Mathf.Clamp01(walking * 2f), ref stillRate, 0.6f, Mathf.Infinity, deltaTime);
            shiftAt += deltaTime / Mathf.Max(0.5f, p.shiftSeconds * shiftLength);
            if (shiftAt >= 1f)
            {
                shiftAt -= Mathf.Floor(shiftAt);
                shiftLength = 1f + (Dice() * 2f - 1f) * p.breathVariation * 2f;
            }
            float air = p.breath.Evaluate(breathAt) * breathDepth, over = p.shift.Evaluate(shiftAt) * still;
            return new Pose
            {
                move = new Vector3(over * p.shiftSize.x, air * Mathf.Lerp(p.breathHeight.x, p.breathHeight.y, effort), 0f),
                turn = new Vector3(-air * Mathf.Lerp(p.breathNod.x, p.breathNod.y, effort), 0f, -over * p.shiftSize.y),
            };
        }

        // ------------------------------------------------------------ what he carries

        // A weight on a spring: it comes after the head and swings a little past it. Worked out exactly, so every frame rate gives the same.
        private void Swing(Pose to, float deltaTime)
        {
            float w = 2f * Mathf.PI / Mathf.Max(0.02f, p.carriedSwing), z = Mathf.Clamp(p.carriedHold, 0.05f, 0.999f), wd = w * Mathf.Sqrt(1f - z * z);
            float fade = Mathf.Exp(-z * w * deltaTime), c = Mathf.Cos(wd * deltaTime), s = Mathf.Sin(wd * deltaTime);
            Pose off = carried - to, b = (carriedRate + off * (z * w)) * (1f / wd);
            carried = to + (off * c + b * s) * fade;
            carriedRate = ((b * wd - off * (z * w)) * c - (off * wd + b * (z * w)) * s) * fade;
        }
    }
}
