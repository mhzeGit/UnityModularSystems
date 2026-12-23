using System;
using UnityEngine;

namespace MHZE.FirstPersonController
{
    /// <summary>
    /// How the player's head moves while they walk, run, stop, turn and stand (see <see cref="FPCHeadMotion"/>), as editable
    /// curves. It can hold several whole versions of the walking and running (<see cref="versions"/>) and plays the one
    /// chosen in <see cref="version"/>. Everything is read live: a change in Play Mode shows at once.
    /// Assign it as Head Motion on the controller's <see cref="FPCSettings"/>; without one there is no such motion.
    /// </summary>
    [CreateAssetMenu(fileName = "HeadMotionProfile", menuName = "First Person Controller/Head Motion Profile", order = 2)]
    public class FPCHeadMotionProfile : ScriptableObject
    {
        [Tooltip("Which of the versions below plays. Change it while playing to compare them.")]
        public int version;

        [Header("How strong (1 = as the version was made; more is fine)")]
        [Tooltip("Everything below together.")]
        [Range(0f, 3f)] public float strength = 1f;
        [Tooltip("How far the head travels: up and down, side to side, forward and back.")]
        [Range(0f, 3f)] public float location = 1f;
        [Tooltip("How far the head turns: nod, turn, lean.")]
        [Range(0f, 3f)] public float rotation = 1f;
        [Tooltip("How far the head tilts to the left and right, as a share of what the versions hold (it is part of Rotation too). 1 = as much as on the real people they come from, which is a lot on a screen.")]
        [Range(0f, 3f)] public float roll = 0.33f;
        [Tooltip("How hard each foot lands.")]
        [Range(0f, 3f)] public float impact = 1f;
        [Tooltip("How softly each foot lands. 0 = a hard stop, with a short shake. 1 = very soft: the fall runs out slowly into a round low point. The size of the movement stays about the same.")]
        [Range(0f, 1f)] public float landingSoftness = 0.7f;
        [Tooltip("How much one step differs from the next.")]
        [Range(0f, 3f)] public float unevenness = 1f;

        [Tooltip("The walking and running, one whole set each.")]
        public FPCHeadMotionVersion[] versions = FPCHeadMotionPresets.All();

        [Header("By speed (x = metres per second)")]
        [Tooltip("y: how much of the steps shows, 0..1. 0 standing.")]
        public AnimationCurve sizeBySpeed = Line(new Vector2(0f, 0f), new Vector2(1f, 0.45f), new Vector2(2.5f, 0.75f), new Vector2(4.5f, 1f));
        [Tooltip("y: 0 = the walking curves, 1 = the running curves.")]
        public AnimationCurve runBySpeed = Line(new Vector2(4.7f, 0f), new Vector2(7f, 1f));
        [Tooltip("y: metres walked in one stride (two steps), for a player without a visible body. With one, the body's own steps set the rhythm (FirstPersonController.FootComing).")]
        public AnimationCurve strideLength = Line(new Vector2(0f, 0.7f), new Vector2(1f, 1.2f), new Vector2(2.5f, 2.1f), new Vector2(4.5f, 3.55f), new Vector2(7.5f, 4.3f));
        [Tooltip("Share of the steps left while crouching.")]
        [Range(0f, 1f)] public float crouchedShare = 0.55f;

        [Header("The cushion of knees, hips and neck (Landing Softness)")]
        [Tooltip("Its seconds at a softness of 1. x: how far the head travels. y: how it turns, which comes a little later.")]
        public Vector2 cushionSeconds = new Vector2(0.07f, 0.085f);
        [Tooltip("How much of the size the cushion takes is given back. 1 = the swing of the steps keeps its size, a little more makes up for the hard stop that is gone. 0 = softer is smaller.")]
        [Range(0f, 2f)] public float cushionKeepsSize = 1.15f;
        [Tooltip("How much longer the nod after a landing takes at a softness of 1, as a share: one slow nod in place of a shake.")]
        [Min(0f)] public float cushionNodLonger = 1.2f;

        [Header("Following")]
        [Tooltip("Seconds the size of the steps takes to follow a change of speed.")]
        [Min(0.01f)] public float sizeSeconds = 0.12f;
        [Tooltip("Seconds over which his speed is measured, for leaning into a start, a stop and a turn.")]
        [Min(0.01f)] public float paceSeconds = 0.05f;
        [Tooltip("Seconds the differences between two steps take to come in, so no step jumps.")]
        [Min(0.01f)] public float unevenSeconds = 0.12f;

        [Tooltip("How firmly the stride keeps step with the feet: how much faster it goes for being a whole stride behind them. It never stops to wait for a foot.")]
        [Min(0f)] public float keepsStep = 3f;
        [Tooltip("The longest frame the head follows in one go, seconds. After a longer one (the game hangs for a moment) it goes on from where the picture was in place of jumping ahead.")]
        [Range(0.02f, 0.2f)] public float longestFrame = 0.04f;

        [Header("When the feet do not report (no visible body)")]
        [Tooltip("The small steps after stopping, one key for each. x: seconds after he stopped. y: how hard, 1 = a full step.")]
        public AnimationCurve stopSteps = new AnimationCurve(new Keyframe(0.1f, 0.6f), new Keyframe(0.28f, 0.4f), new Keyframe(0.47f, 0.22f));

        [Header("Rough going")]
        [Tooltip("How much more one step differs from the next on stairs, and as much again when he is out of breath. 1 = twice as much.")]
        [Min(0f)] public float roughGround = 0.8f;
        [Tooltip("How much harder the feet land on stairs, as a share.")]
        [Min(0f)] public float stairsImpact = 0.25f;
        [Tooltip("Going up or down stairs he leans into them: degrees of nod, and metres forward.")]
        public Vector2 stairsLean = new Vector2(1.2f, 0.02f);

        [Header("In the air, and when the game takes the view")]
        [Tooltip("Seconds off the ground before he counts as in the air (stairs are not a jump).")]
        [Min(0f)] public float airborneAfter = 0.12f;
        [Tooltip("Seconds the steps take to fade in the air.")]
        [Min(0.01f)] public float airSeconds = 0.07f;
        [Tooltip("Seconds everything takes to fade when the game takes the walking or the view (dialog, seat, scripted look, held body).")]
        [Min(0.01f)] public float takenSeconds = 0.14f;
        [Tooltip("Seconds it takes to come back after either.")]
        [Min(0.01f)] public float returnSeconds = 0.25f;

        [Header("Standing: breathing, and the weight going from foot to foot")]
        [Tooltip("x: one breath. y: 0 = breathed out, 1 = breathed in. Starts and ends at 0.")]
        public AnimationCurve breath = DefaultBreath();
        [Tooltip("Seconds for one breath: x rested, y out of breath.")]
        public Vector2 breathSeconds = new Vector2(4.2f, 1.2f);
        [Tooltip("Metres the eyes rise with a breath: x rested, y out of breath.")]
        public Vector2 breathHeight = new Vector2(0.005f, 0.014f);
        [Tooltip("Degrees the head goes back with a breath: x rested, y out of breath.")]
        public Vector2 breathNod = new Vector2(0.2f, 0.9f);
        [Tooltip("How much one breath differs from the next in length and depth, as a share.")]
        [Range(0f, 0.5f)] public float breathVariation = 0.18f;
        [Tooltip("x: speed, m/s. y: how out of breath moving at that speed makes him in the end, 0..1.")]
        public AnimationCurve effort = new AnimationCurve(new Keyframe(0f, 0f, 0f, 0f), new Keyframe(4.5f, 0.12f, 0.06f, 0.06f), new Keyframe(7.5f, 1f, 0f, 0f));
        [Tooltip("Seconds to get out of breath, and to calm down again.")]
        public Vector2 effortSeconds = new Vector2(4f, 9f);
        [Tooltip("x: once onto the right foot and back. y: -1 = over the left foot, 1 = over the right.")]
        public AnimationCurve shift = DefaultShift();
        [Tooltip("Seconds for that, before Breath Variation.")]
        [Min(0.5f)] public float shiftSeconds = 7.5f;
        [Tooltip("x: metres to each side, y: degrees of lean with it.")]
        public Vector2 shiftSize = new Vector2(0.006f, 0.25f);

        [Header("Things carried in view (FPCCarriedMotion)")]
        [Tooltip("How much of their own swing shows. 0 = glued to the screen, 1 = all of it.")]
        [Range(0f, 1.5f)] public float carriedShare = 0.3f;
        [Tooltip("Their weight: seconds they take to swing once by themselves. Longer = heavier, later.")]
        [Min(0.02f)] public float carriedSwing = 0.24f;
        [Tooltip("How soon that swinging stops. 1 = they follow without swinging past, 0.3 = loose.")]
        [Range(0.1f, 1f)] public float carriedHold = 0.5f;

        /// <summary>The version that plays; null when there is none.</summary>
        public FPCHeadMotionVersion Playing => versions == null || versions.Length == 0 ? null : versions[Mathf.Clamp(version, 0, versions.Length - 1)];

        /// <summary>In quicker than out, then a short rest.</summary>
        public static AnimationCurve DefaultBreath() => new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 0f), new Keyframe(0.4f, 1f, 0f, 0f), new Keyframe(0.86f, 0.03f, -0.35f, -0.35f), new Keyframe(1f, 0f, 0f, 0f));

        /// <summary>Rests on one foot, goes over to the other, rests there a little shorter.</summary>
        public static AnimationCurve DefaultShift() => new AnimationCurve(
            new Keyframe(0f, -0.8f, 0f, 0f), new Keyframe(0.14f, -1f, 0f, 0f), new Keyframe(0.46f, 0.85f, 1.2f, 1.2f),
            new Keyframe(0.62f, 1f, 0f, 0f), new Keyframe(1f, -0.8f, 0f, 0f));

        /// <summary>Straight from point to point.</summary>
        public static AnimationCurve Line(params Vector2[] points)
        {
            var keys = new Keyframe[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                float before = i > 0 ? Slope(points[i - 1], points[i]) : 0f, after = i < points.Length - 1 ? Slope(points[i], points[i + 1]) : 0f;
                keys[i] = new Keyframe(points[i].x, points[i].y, before, after);
            }
            return new AnimationCurve(keys);
        }

        private static float Slope(Vector2 a, Vector2 b) => (b.y - a.y) / (b.x - a.x);
    }

    /// <summary>One whole way of walking and running, for <see cref="FPCHeadMotionProfile"/>.</summary>
    [Serializable]
    public class FPCHeadMotionVersion
    {
        public string name = "Version";
        public FPCHeadGait walk = new FPCHeadGait();
        public FPCHeadGait run = new FPCHeadGait();
        [Tooltip("Seconds the head turns after the body has moved, as a neck does.")]
        [Range(0f, 0.2f)] public float neckSeconds = 0.03f;

        [Tooltip("Metres to the point his eyes hold on to while his head moves up, down and aside: that point stays still in the picture. 0 = they do not. Small is calm close by, 5 to 8 suits rooms.")]
        [Min(0f)] public float steadyDistance;
        [Tooltip("Seconds the size of the steps takes to die down when he slows or stops. 0 = the profile's Size Seconds.")]
        [Min(0f)] public float settleSeconds;

        [Header("The landing of a foot, on top of the stride")]
        [Tooltip("x: seconds after the foot landed. y: 1 = as far as the gait's Landing says, below 0 = past where it was. Starts and ends at 0. A quick hard stop, then a small shake that dies out.")]
        public AnimationCurve landing = FPCHeadMotionPresets.DefaultLanding();
        [Tooltip("A landing at almost no speed (the small steps after stopping), as a share of a full one.")]
        [Range(0f, 1f)] public float smallLanding = 0.35f;

        [Header("Leaning with a change of speed")]
        [Tooltip("Pushing off, by every metre per second he gets faster.")]
        public FPCHeadShove start = new FPCHeadShove();
        [Tooltip("Braking, by every metre per second he gets slower.")]
        public FPCHeadShove stop = new FPCHeadShove();
        [Tooltip("Turning: toward the side he turns to, by every metre per second his way bends.")]
        public FPCHeadShove turn = new FPCHeadShove();

        [Header("No two steps alike")]
        [Tooltip("How much each of the six movements differs from step to step, as a share.")]
        [Range(0f, 1f)] public float variation = 0.2f;
        [Tooltip("Where each step puts the head besides, at random: metres.")]
        [Min(0f)] public float strayMetres = 0.004f;
        [Tooltip("The same in degrees.")]
        [Min(0f)] public float strayDegrees = 0.4f;
    }

    /// <summary>
    /// The head over one stride: x = 0 the left foot lands, 0.5 the right foot lands, 1 the left again. Must loop (same value
    /// and slope at 0 and 1). Left and right need not be alike: on real people they are not.
    /// </summary>
    [Serializable]
    public class FPCHeadGait
    {
        [Tooltip("Metres; above 0 = higher than standing.")]
        public AnimationCurve up = new AnimationCurve();
        [Tooltip("Metres; above 0 = to the right.")]
        public AnimationCurve side = new AnimationCurve();
        [Tooltip("Metres; above 0 = ahead of the body, below = held back by the braking foot.")]
        public AnimationCurve forward = new AnimationCurve();
        [Tooltip("Degrees; above 0 = the head nods down.")]
        public AnimationCurve nod = new AnimationCurve();
        [Tooltip("Degrees; above 0 = the head turns right.")]
        public AnimationCurve turn = new AnimationCurve();
        [Tooltip("Degrees; above 0 = the head tilts to the left.")]
        public AnimationCurve lean = new AnimationCurve();

        [Header("Landing (how far at 1 on the Landing curve)")]
        [Tooltip("Metres the head drops.")]
        [Min(0f)] public float landingDrop;
        [Tooltip("Degrees the head nods.")]
        public float landingNod;
        [Tooltip("Degrees the head tilts to the side of the foot that lands.")]
        public float landingLean;
        [Tooltip("Metres the head is thrown forward by the braking foot.")]
        public float landingForward;
    }

    /// <summary>What the body does after a change of speed, for <see cref="FPCHeadMotionVersion"/>.</summary>
    [Serializable]
    public class FPCHeadShove
    {
        [Tooltip("x: seconds after the change. y: 1 = as far as below, under 0 = to the other side. Starts and ends at 0.")]
        public AnimationCurve move = new AnimationCurve(new Keyframe(0f, 0f, 0f, 0f), new Keyframe(0.2f, 1f, 0f, 0f), new Keyframe(0.8f, 0f, 0f, 0f));
        [Tooltip("Metres the head goes that way, for each metre per second.")]
        public float metres;
        [Tooltip("Metres it sinks.")]
        public float drop;
        [Tooltip("Degrees it tips that way.")]
        public float degrees;
        [Tooltip("The most metres per second that count; a bigger change does little more.")]
        [Min(0.1f)] public float most = 6f;
    }
}
