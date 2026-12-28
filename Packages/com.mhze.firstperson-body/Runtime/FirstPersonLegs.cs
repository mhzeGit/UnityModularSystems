using System;
using System.Collections.Generic;
using UnityEngine;

namespace MHZE.FirstPersonBody
{
    /// <summary>One foot touching down, raised by <see cref="FirstPersonLegs.Stepped"/>.</summary>
    public struct FootStep
    {
        /// <summary>The ground under the foot. <c>Hit.collider</c> is null when the foot came down on nothing.</summary>
        public RaycastHit Hit;
        public bool IsLeft;
        /// <summary>True for the touch-down after a jump or a fall.</summary>
        public bool IsLanding;
        /// <summary>Horizontal body speed in m/s, or the fall speed for a landing.</summary>
        public float Speed;
        /// <summary>How hard this step lands; 1 = an ordinary one (see <see cref="LegStepProfile.weightVariation"/>).</summary>
        public float Weight;
    }

    /// <summary>The step that lands next, from <see cref="FirstPersonLegs.TryGetNextStep"/>: for motion that has to meet the foot.</summary>
    public struct ComingStep
    {
        public bool IsLeft;
        /// <summary>Seconds until the foot lands.</summary>
        public float Seconds;
        /// <summary>Seconds between two landings at this pace.</summary>
        public float Interval;
        /// <summary>How hard it will land; 1 = an ordinary step.</summary>
        public float Weight;
    }

    /// <summary>
    /// Procedural legs for a first-person player: stands a rigged character model under the player (this object goes
    /// under the player root, which turns with the view's yaw), hides the bones listed in Hidden Bones, and walks the
    /// two legs with a stepping gait and two-bone foot IK. Feet stay planted on the ground (stairs, slopes) and swing to
    /// where the body is going, one at a time: a planted foot never slides and lifts only once the body has carried it
    /// Step Reach behind (see <see cref="LegStepProfile"/>); the hips
    /// sink to reach lower ground and follow the eyes down when crouching. Off the ground the legs take an air pose and give
    /// on landing, and held still in front of a wall they climb it (see <see cref="LegAirProfile"/>). Raises
    /// <see cref="Stepped"/> each time a foot lands. No Animator or clips: the model's bind pose is the rest pose, whatever it is, and only the legs move.
    /// </summary>
    [DefaultExecutionOrder(100)]
    [DisallowMultipleComponent]
    public sealed class FirstPersonLegs : MonoBehaviour
    {
        /// <summary>The bones of one leg.</summary>
        [Serializable]
        public sealed class LegBones
        {
            public Transform thigh;
            public Transform calf;
            public Transform foot;
            [Tooltip("Optional. The toe joint, used once to find which way the foot points.")]
            public Transform toe;

            public bool IsValid => thigh != null && calf != null && foot != null;
        }

        // Runtime state of one leg. Kept out of the serialized LegBones: the editor may re-create serialized objects at any
        // time (inspector, prefab overrides), which would reset these fields mid-play.
        private sealed class Leg
        {
            public readonly Transform thigh, calf, foot, toe;
            public Quaternion restThigh, restCalf, flatFoot;
            public float upper, lower;
            public Vector3 homeLocal, toeOffset;
            public Vector3 footPos, normal = Vector3.up;
            public Quaternion yaw = Quaternion.identity;
            public RaycastHit ground;
            public bool swinging;
            public float swingT, swingTime, liftScale;
            public Vector3 from, to, fromNormal;
            public Quaternion fromYaw;
            public LegStepProfile stepProfile;
            public float roll, toeReach;
            public float weight = 1f, extraLift;
            public bool onWall;

            public Leg(LegBones bones)
            {
                thigh = bones.thigh;
                calf = bones.calf;
                foot = bones.foot;
                toe = bones.toe;
            }
        }

        [Header("Model")]
        [Tooltip("The character model, a child of this object. It is moved up and down to keep the feet on the ground.")]
        [SerializeField] private Transform model;
        [SerializeField] private LegBones left = new LegBones();
        [SerializeField] private LegBones right = new LegBones();
        [Tooltip("Bones shrunk to nothing to hide that part of the model; a chest bone hides the chest, arms and head with it.")]
        [SerializeField] private Transform[] hiddenBones = new Transform[0];
        [Tooltip("Bones also shrunk to nothing while climbing, e.g. the lowest spine bone: the torso leaning in toward the wall would block the view up and ahead; the hips and legs stay.")]
        [SerializeField] private Transform[] climbHiddenBones = new Transform[0];

        [Header("Gait")]
        [Tooltip("Step timing and shape. Empty uses the defaults.")]
        [SerializeField] private LegStepProfile profile;
        [Tooltip("The pose in the air (jumping, falling), the landing dip and the feet on a wall when climbing. Empty uses the defaults.")]
        [SerializeField] private LegAirProfile airProfile;
        [Tooltip("Optional. The eyes (camera pivot). When they sink below their standing height (crouching) the hips sink with them.")]
        [SerializeField] private Transform eye;
        [Tooltip("Optional. The camera the player sees through, when it trails the eyes (camera smoothing, head bob). The body moves sideways with it, so it stays put in view instead of sliding ahead when walking. Needs Eye.")]
        [SerializeField] private Transform view;
        [Tooltip("Farthest the body follows the camera away from the eyes, metres; beyond that (a cut, a teleport) it stays with the player.")]
        [SerializeField] private float maxViewLag = 1f;
        [Tooltip("Needs View. x: how far the view looks down, 0 = level, 1 = straight down. y: metres the body and where its feet step move back, so looking straight down shows belt, legs and shoes, not the cut-off chest under the eyes.")]
        [SerializeField] private AnimationCurve lookDownShift = DefaultLookDownShift();

        [Header("Hiding")]
        [Tooltip("How the body moves back out of view before it hides, and back in when shown. Empty uses the defaults.")]
        [SerializeField] private BodyHideProfile hideProfile;
        [Tooltip("Needs Eye. The body hides while the eyes are lower than this share of their standing height (a deep crouch or crawl, lying on the floor), where standing legs would look wrong. 0 = never.")]
        [Range(0f, 1f)] [SerializeField] private float hideBelowEye = 0.65f;
        [Tooltip("Needs Eye. Hidden that way, the body shows again once the eyes are back above this share of their standing height. Keep it a little above Hide Below Eye so it does not flicker.")]
        [Range(0f, 1f)] [SerializeField] private float showAboveEye = 0.75f;
        [Tooltip("What the feet stand on. Colliders under this object's parent (the player) are always ignored.")]
        [SerializeField] private LayerMask groundLayers = ~0;
        [Tooltip("Makes the legs longer than the model's: thighs and calves scale by this, shoes keep their size, and the hips rise to match. Longer legs take longer, fewer steps (raise Step Reach with them).")]
        [Range(0.7f, 1.6f)] [SerializeField] private float legScale = 1f;
        [Tooltip("How straight the legs are when standing on flat ground; 1 = locked straight.")]
        [Range(0.8f, 1f)] [SerializeField] private float standingExtension = 0.97f;
        [Tooltip("Height of the ankle joint above the sole, metres.")]
        [SerializeField] private float ankleHeight = 0.085f;
        [Tooltip("How far the toes point down from level when the foot is flat, degrees (the ankle sits above the toes).")]
        [SerializeField] private float footPitch = 18f;
        [Tooltip("Extra distance of each foot out to the side of its hip, metres.")]
        [SerializeField] private float stanceWidth = 0.03f;
        [Tooltip("Rest spot of each foot in front of its hip, metres.")]
        [SerializeField] private float footForward = 0.04f;
        [Tooltip("Farthest a foot reaches below the player's feet, metres (going down stairs); the hips drop to follow.")]
        [SerializeField] private float maxStepDown = 0.45f;
        [Tooltip("Highest ground a foot steps onto above the player's feet, metres; anything higher is a wall or a table.")]
        [SerializeField] private float maxStepUp = 0.4f;
        [Tooltip("Farthest the hips sink so a foot planted far ahead or behind is reached with a bent knee instead of a stretched leg, metres.")]
        [SerializeField] private float maxStrideDrop = 0.15f;
        [Tooltip("Slowest horizontal speed that counts as walking, m/s.")]
        [SerializeField] private float walkThreshold = 0.25f;

        private static readonly RaycastHit[] Hits = new RaycastHit[16];

        private Renderer[] _renderers;
        private Vector3 _restModelPos, _restLocalPos;
        private float _restHipY, _legReach, _hipY, _hipVel;
        private float _standingEye = -1f;
        private Vector3 _lastPos, _velocity;
        private float _airTime, _fallSpeed, _stance, _swingTime, _lookBack;
        private bool _ready, _airborne, _striding, _visible = true;
        // Off the ground: _air is the profile read when the jump, fall or climb started.
        private LegAirProfile _air;
        private bool _climbing;
        private float _vSpeed, _hangTime, _airClock, _fallTime, _landT = float.MaxValue, _landDip, _lean, _leanTarget;
        private Vector3 _wallNormal = Vector3.back;
        private Leg _lastStepped;
        // Running: _leaping while the steps are longer than the legs reach, so both feet leave the ground between them.
        private bool _leaping;
        private float _clock, _landsAt = -99f, _stepTime = 0.3f, _stoppedAt = -99f;
        private uint _dice = 2463534242u; // its own: the game's random numbers stay as they are
        // Hiding: _tuck is the time along the hide motion, 0 = shown in place, 1 = moved back and hidden.
        private bool _low, _hiding, _rendered = true;
        private float _tuck, _tuckBack;
        private BodyHideProfile _tuckMotion;
        private readonly HashSet<object> _hiders = new HashSet<object>();
        // A script reload during Play (editor only) keeps the private fields it can serialize but drops the legs' runtime
        // state; without this the body would throw every frame, with it the body just stops until Play restarts.
        [NonSerialized] private bool _awake;

        /// <summary>Raised when a foot lands: the footstep moment of the step curve, or touching down after a fall.</summary>
        public event Action<FootStep> Stepped;

        /// <summary>Horizontal speed of the body, smoothed, in m/s.</summary>
        public float Speed { get; private set; }

        /// <summary>False while the body is off the ground (jumping, falling).</summary>
        public bool IsGrounded => !_airborne;

        /// <summary>True while the feet are on a wall: off the ground, hanging still or moving up and down in front of one (a ladder, a climbing wall).</summary>
        public bool IsClimbing => _climbing;

        /// <summary>
        /// The controller says the player stands on something. Set every frame by a controller link; without one the legs
        /// look for the ground themselves, which misses steep stairs.
        /// </summary>
        public bool Standing { get; set; }

        /// <summary>How uneven his steps are beyond the profile's own differences, 0..1: exhausted, hurt. Set by the game.</summary>
        public float Roughness { get; set; }

        /// <summary>
        /// The step that lands next, while he walks or runs. False while no foot is on its way (standing, a moment with both
        /// feet down in a slow walk) and while the body is hidden or in the air.
        /// </summary>
        public bool TryGetNextStep(out ComingStep step)
        {
            step = default;
            if (!_awake || !IsShown || _airborne || !_ready) return false;
            Leg next = null;
            float soonest = float.MaxValue;
            foreach (Leg leg in Legs())
            {
                float seconds = leg.swinging ? (1f - leg.swingT) * leg.swingTime : float.MaxValue;
                if (seconds >= soonest) continue;
                soonest = seconds;
                next = leg;
            }
            if (next == null) return false;
            step = new ComingStep { IsLeft = next == _left, Seconds = soonest, Interval = _stepTime, Weight = next.weight };
            return true;
        }

        // ------------------------------------------------------------------ kick

        private LegKickProfile _kick;
        private Leg _kicker;
        private Vector3 _kickAt, _kickAhead;
        private float _kickClock;

        /// <summary>True while a foot is off the ground for a <see cref="Kick"/>.</summary>
        public bool IsKicking => _kicker != null;

        /// <summary>
        /// One foot goes to <paramref name="target"/> (world space, fixed for the whole kick) with its sole ahead and comes back,
        /// along the curves of the profile; the other stays down and the gait waits. A target farther than the leg reaches is met
        /// as nearly as it can be. False, and nothing happens: the body is hidden, off the ground or already kicking.
        /// </summary>
        public bool Kick(Vector3 target, LegKickProfile with = null, bool leftLeg = true)
        {
            if (!_awake || !IsShown || _airborne || !_ready || _kicker != null) return false;
            _kick = with != null ? with : LegKickProfile.Fallback;
            _kicker = leftLeg ? _left : _right;
            _kickAt = target;
            Vector3 ahead = Vector3.ProjectOnPlane(target - transform.position, Vector3.up);
            _kickAhead = ahead.sqrMagnitude > 1e-4f ? ahead.normalized : transform.forward;
            _kickClock = 0f;
            _left.swinging = _right.swinging = false;
            _striding = _leaping = false;
            return true;
        }

        /// <summary>The ball of one foot (the toe joint, else the ankle), for tests and effects that must meet the foot.</summary>
        public Vector3 SolePoint(bool isLeft)
        {
            LegBones leg = isLeft ? left : right;
            return leg.toe != null ? leg.toe.position : leg.foot.position;
        }

        // Both feet follow the body while one kicks: it comes down where it would stand now.
        private void UpdateKick(float dt)
        {
            _kickClock += dt / Mathf.Max(0.05f, _kick.duration);
            float follow = 1f - Mathf.Exp(-14f * dt);
            foreach (Leg leg in Legs())
            {
                RaycastHit ground = GroundAt(HomeWorld(leg) + _velocity * 0.06f);
                leg.ground = ground;
                leg.footPos = Vector3.Lerp(leg.footPos, ground.point, follow);
                leg.normal = Vector3.Slerp(leg.normal, ground.normal, follow);
                leg.yaw = Quaternion.Slerp(leg.yaw, transform.rotation, follow);
                leg.roll = 0f;
            }
            if (_kickClock >= 1f) _kicker = null;
        }

        // The hips go into it: after they are placed for standing, before the legs are solved.
        private void KickHips()
        {
            if (_kicker == null) return;
            float push = _kick.hips.Evaluate(Mathf.Clamp01(_kickClock));
            model.position += _kickAhead * (push * _kick.hipsForward) + Vector3.up * (push * _kick.hipsUp);
        }

        private void SolveKick(Leg leg, float side)
        {
            float t = Mathf.Clamp01(_kickClock), reach = _kick.reach.Evaluate(t);
            leg.thigh.localRotation = leg.restThigh;
            leg.calf.localRotation = leg.restCalf;

            Quaternion stands = FootRotation(leg, 0f);
            Quaternion aims = Quaternion.AngleAxis(-_kick.soleAhead, Vector3.Cross(Vector3.up, _kickAhead))
                              * (Quaternion.LookRotation(_kickAhead) * Quaternion.Inverse(transform.rotation) * stands);
            Vector3 sole = leg.toe != null ? aims * leg.toeOffset : Vector3.zero;
            Vector3 ankle = Vector3.LerpUnclamped(leg.footPos + leg.normal * ankleHeight, _kickAt - sole, reach)
                            + Vector3.up * (_kick.chamber.Evaluate(t) * _kick.chamberHeight);

            Vector3 hip = leg.thigh.position, way = ankle - hip;
            float length = way.magnitude;
            if (length < 1e-4f) return;
            Vector3 dir = way / length;
            length = Mathf.Clamp(length, Mathf.Abs(leg.upper - leg.lower) + 1e-3f, (leg.upper + leg.lower) * 0.999f);

            // the knee points up and ahead
            Vector3 pole = Vector3.ProjectOnPlane(Vector3.up + _kickAhead * 0.6f + Vector3.Cross(Vector3.up, _kickAhead) * (side * 0.15f), dir);
            if (pole.sqrMagnitude < 1e-6f) pole = Vector3.ProjectOnPlane(_kickAhead, dir);
            pole.Normalize();
            float cos = Mathf.Clamp((leg.upper * leg.upper + length * length - leg.lower * leg.lower) / (2f * leg.upper * length), -1f, 1f);
            Vector3 knee = hip + dir * (leg.upper * cos) + pole * (leg.upper * Mathf.Sqrt(1f - cos * cos));

            leg.thigh.rotation = Quaternion.FromToRotation(leg.calf.position - hip, knee - hip) * leg.thigh.rotation;
            Vector3 kneeNow = leg.calf.position;
            leg.calf.rotation = Quaternion.FromToRotation(leg.foot.position - kneeNow, hip + dir * length - kneeNow) * leg.calf.rotation;
            leg.foot.rotation = Quaternion.Slerp(stands, aims, Mathf.Clamp01(reach));
        }

        /// <summary>The foot (ankle) bone of one leg, read-only: for effects that follow the real feet.</summary>
        public Transform FootBone(bool isLeft) => (isLeft ? left : right).foot;

        /// <summary>The toe joint of one leg, read-only; may be null.</summary>
        public Transform ToeBone(bool isLeft) => (isLeft ? left : right).toe;

        /// <summary>The eyes the hips follow down when crouching. Set by a controller link; may be null.</summary>
        public Transform Eye
        {
            get => eye;
            set { eye = value; _standingEye = -1f; }
        }

        /// <summary>The camera the body keeps still in front of (see the View field). Set by a controller link; may be null.</summary>
        public Transform View
        {
            get => view;
            set => view = value;
        }

        /// <summary>
        /// Whether the body should show. Hidden, it moves back out of view (the Hide Profile) and disappears; shown again,
        /// it moves back in with its feet starting where the player stands. It also hides by itself while the eyes are low
        /// (Hide Below Eye). See <see cref="IsShown"/> for what is on screen now.
        /// </summary>
        public bool Visible
        {
            get => _visible;
            set => _visible = value;
        }

        /// <summary>
        /// Hides the body for a scripted moment where standing legs would look wrong (a slide, a ride): it moves back out of
        /// view, then disappears. Several owners may hide it at once; it shows again when every one has called
        /// <see cref="Unhide"/>. A destroyed owner stops counting.
        /// </summary>
        public void Hide(object owner)
        {
            if (owner != null) _hiders.Add(owner);
        }

        /// <summary>Ends this owner's <see cref="Hide"/>.</summary>
        public void Unhide(object owner)
        {
            if (owner != null) _hiders.Remove(owner);
        }

        /// <summary>True while the body is on screen in place, stepping: not hidden, not moving out or in. Hidden bodies raise no steps.</summary>
        public bool IsShown => _rendered && !_hiding && _tuck <= 0f;

        private void Awake()
        {
            if (model == null && transform.childCount > 0) model = transform.GetChild(0);
            if (model == null || !left.IsValid || !right.IsValid)
            {
                Debug.LogError("[FirstPersonLegs] Needs a model and thigh, calf and foot bones for both legs.", this);
                enabled = false;
                return;
            }

            foreach (Transform bone in hiddenBones)
                if (bone != null) bone.localScale = Vector3.one * 1e-4f;

            _renderers = GetComponentsInChildren<Renderer>(true);
            foreach (Renderer r in _renderers)
            {
                if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true; // bones move far from the bind bounds
                r.enabled = _visible;
            }
            _rendered = _visible;
            _hiding = !_visible;
            _tuck = _visible ? 0f : 1f;
            _low = false;
            _hiders.Clear();

            if (!Mathf.Approximately(legScale, 1f))
                foreach (LegBones bones in new[] { left, right })
                {
                    bones.thigh.localScale *= legScale; // the whole leg below grows
                    bones.foot.localScale /= legScale;  // but not the shoe
                }

            _climbBoneScales = new Vector3[climbHiddenBones.Length];
            for (int i = 0; i < climbHiddenBones.Length; i++)
                if (climbHiddenBones[i] != null) _climbBoneScales[i] = climbHiddenBones[i].localScale;
            _torsoClipped = false;

            _restModelPos = model.localPosition;
            _restLocalPos = transform.localPosition;
            // Fast Play keeps non-serialized fields between runs: start every run clean.
            _left = new Leg(left);
            _right = new Leg(right);
            _legs = new[] { _left, _right };
            _ready = false;
            _standingEye = -1f;
            _leaping = false;
            _landsAt = _stoppedAt = -99f;
            _clock = 0f;
            InitLeg(_left, -1f);
            InitLeg(_right, 1f);
            _restHipY = (transform.InverseTransformPoint(_left.thigh.position).y
                         + transform.InverseTransformPoint(_right.thigh.position).y) * 0.5f;
            _legReach = Mathf.Min(_left.upper + _left.lower, _right.upper + _right.lower) * standingExtension + ankleHeight;
            _awake = true;
        }

        private void OnEnable()
        {
            _ready = false;
            _kicker = null;
        }

        private void InitLeg(Leg leg, float side)
        {
            leg.restThigh = leg.thigh.localRotation;
            leg.restCalf = leg.calf.localRotation;
            leg.upper = Vector3.Distance(leg.thigh.position, leg.calf.position);
            leg.lower = Vector3.Distance(leg.calf.position, leg.foot.position);

            // The flat foot: the bind-pose foot turned so its toes point level ahead (keeping their splay), then down by Foot Pitch.
            Vector3 toes = leg.toe != null
                ? transform.InverseTransformDirection(leg.toe.position - leg.foot.position).normalized
                : Vector3.forward;
            Vector3 level = new Vector3(toes.x, 0f, toes.z);
            level = level.sqrMagnitude < 1e-4f ? Vector3.forward : level.normalized;
            Vector3 want = Quaternion.AngleAxis(footPitch, Vector3.Cross(Vector3.up, level)) * level;
            Quaternion footInBody = Quaternion.Inverse(transform.rotation) * leg.foot.rotation;
            leg.flatFoot = Quaternion.FromToRotation(toes, want) * footInBody;
            // The toe joint (ball of the foot) relative to the ankle, in the foot's own frame: the pivot of a heel lift.
            if (leg.toe != null) leg.toeOffset = Quaternion.Inverse(leg.foot.rotation) * (leg.toe.position - leg.foot.position);
            // How far the ball of the foot is ahead of the ankle: a foot on a rung stands on it with the ball.
            leg.toeReach = leg.toe != null ? Flat(leg.toe.position - leg.foot.position) : 0.12f;

            Vector3 hip = transform.InverseTransformPoint(leg.thigh.position);
            leg.homeLocal = new Vector3(hip.x + side * stanceWidth, 0f, hip.z + footForward);
        }

        private void LateUpdate()
        {
            if (!_awake) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            LegStepProfile p = profile != null ? profile : LegStepProfile.Fallback;
            _clock += dt;

            FollowView();
            if (!UpdateHiding(dt)) // hidden: nothing to pose
            {
                _kicker = null;
                return;
            }
            Vector3 pos = transform.position;
            Vector3 delta = pos - _lastPos;
            _lastPos = pos;
            if (!_ready || delta.sqrMagnitude > 4f) // first frame, re-shown, or teleported
            {
                SnapFeet();
                delta = Vector3.zero;
            }

            Vector3 velocity = delta / dt;
            float verticalSpeed = velocity.y;
            velocity.y = 0f;
            _velocity = Vector3.Lerp(_velocity, velocity, 1f - Mathf.Exp(-12f * dt));
            Speed = _velocity.magnitude;

            UpdateAir(dt, delta, p);
            ClipTorso(_climbing);
            if (_kicker != null) UpdateKick(dt);
            else if (!_airborne) UpdateGait(dt, p);
            UpdateSwings(dt);
            UpdateHips(dt);
            KickHips();
            if (_kicker == _left) SolveKick(_left, -1f);
            else SolveLeg(_left, -1f);
            if (_kicker == _right) SolveKick(_right, 1f);
            else SolveLeg(_right, 1f);

            // Moving out or in: the whole posed body, feet too, slides straight back from the player (FollowView puts it
            // back in place next frame, before anything reads the position).
            if (_tuckBack > 0f)
            {
                Vector3 back = Vector3.ProjectOnPlane(-transform.forward, Vector3.up).normalized;
                transform.position += back * _tuckBack;
            }
        }

        // Hides the body while it should not show (Visible off, or the eyes low), moving it back out of view first, and
        // brings it back in. Returns false while it is hidden.
        private bool UpdateHiding(float dt)
        {
            if (eye != null && hideBelowEye > 0f)
            {
                float eyeHeight = EyeHeight();
                if (_standingEye > 1e-3f)
                {
                    float share = eyeHeight / _standingEye;
                    if (share < hideBelowEye) _low = true;
                    else if (share > Mathf.Max(showAboveEye, hideBelowEye)) _low = false;
                }
            }
            else _low = false;

            if (_hiders.Count > 0) _hiders.RemoveWhere(o => o is UnityEngine.Object u && u == null);
            bool hide = !_visible || _low || _hiders.Count > 0;
            if (hide != _hiding || _tuckMotion == null)
            {
                _hiding = hide;
                _tuckMotion = hideProfile != null ? hideProfile : BodyHideProfile.Fallback; // read as each motion starts
            }
            _tuck = Mathf.MoveTowards(_tuck, hide ? 1f : 0f, dt / Mathf.Max(0.01f, _tuckMotion.duration));

            bool rendered = _tuck < 1f;
            if (rendered != _rendered)
            {
                _rendered = rendered;
                if (_renderers != null)
                    foreach (Renderer r in _renderers) if (r != null) r.enabled = rendered;
                if (rendered) _ready = false; // back in: the feet start where the player stands now
            }
            _tuckBack = rendered ? _tuckMotion.move.Evaluate(_tuck) * _tuckMotion.distance : 0f;
            return rendered;
        }

        // The eyes' height above the player's feet; also remembers the highest seen as the standing height.
        private float EyeHeight()
        {
            float eyeHeight = eye.position.y - transform.position.y;
            if (_standingEye < 0f || eyeHeight > _standingEye) _standingEye = eyeHeight;
            return eyeHeight;
        }

        // The camera may trail the eyes (smoothing) or sway (head bob). Fixed to the player, the body would slide around the
        // view by that much; moved sideways with the camera it stays put in view. Height stays with the player: the feet and
        // hips handle steps and slopes.
        private void FollowView()
        {
            Vector3 lag = Vector3.zero;
            if (view != null && eye != null)
            {
                lag = view.position - eye.position;
                lag.y = 0f;
                if (lag.sqrMagnitude > maxViewLag * maxViewLag) lag = Vector3.zero;
            }
            // Moves the visible body (UpdateHips) and the feet's rest spots (Home) back together, so the legs stay under the hips.
            _lookBack = view != null ? lookDownShift.Evaluate(Mathf.Clamp01(-view.forward.y)) : 0f;
            Transform parent = transform.parent;
            transform.localPosition = _restLocalPos + (parent != null ? parent.InverseTransformVector(lag) : lag);
        }

        /// <summary>No shift while the view is above 20 degrees down, then easing back to 0.22 m when it looks straight down.</summary>
        public static AnimationCurve DefaultLookDownShift() => new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 0f),
            new Keyframe(0.35f, 0f, 0f, 0f),
            new Keyframe(1f, 0.22f, 0.15f, 0f));

        // ------------------------------------------------------------------ gait

        // ------------------------------------------------------------------ off the ground

        private void UpdateAir(float dt, Vector3 delta, LegStepProfile p)
        {
            float verticalSpeed = delta.y / dt;
            // On steep stairs the ground under the middle of the body lies well below the feet: there the controller's word counts.
            bool grounded = Probe(transform.position, 0.3f, 0.25f, out _)
                            || (Standing && Probe(transform.position, 0.3f, maxStepDown + 0.25f, out _));
            _airTime = grounded ? 0f : _airTime + dt;
            _vSpeed = Mathf.Lerp(_vSpeed, verticalSpeed, 1f - Mathf.Exp(-10f * dt));
            _landT += dt;

            if (!_airborne && _airTime > 0.12f)
            {
                _airborne = true;
                _air = airProfile != null ? airProfile : LegAirProfile.Fallback; // read as each jump, fall or climb starts
                _fallSpeed = 0f;
                _hangTime = 0f;
                LetGo();
            }
            if (!_airborne) return;

            if (grounded)
            {
                _airborne = false;
                _climbing = false;
                PlantAll();
                _landT = 0f;
                _landDip = Mathf.Min(_fallSpeed * _air.dipPerSpeed, _air.maxLandDip);
                Raise(_left, true, _fallSpeed);
                return;
            }

            // Climbing: off the ground, hanging still in front of a wall (physics never holds a body still in the air: a
            // script does, on a ladder or a climbing wall). It lasts while the wall is there and the body is not falling.
            bool wall = FindWall(out RaycastHit wallHit);
            _leanTarget = 0f;
            if (_climbing && (!wall || -_vSpeed > _air.letGoSpeed)) LetGo();
            else if (!_climbing)
            {
                _hangTime = wall && Mathf.Abs(_vSpeed) < 0.5f && Speed < 1f ? _hangTime + dt : 0f;
                if (_hangTime >= _air.climbAfter)
                {
                    LetGo();
                    _climbing = true;
                }
            }

            if (_climbing)
            {
                Vector3 n = wallHit.normal;
                n.y = 0f;
                if (n.sqrMagnitude > 1e-4f) _wallNormal = n.normalized;
                _fallSpeed = 0f; // going over the top is a step, not a landing from the height climbed
                _leanTarget = Mathf.Clamp(wallHit.distance - _air.wallGap, 0f, _air.maxLean);
                UpdateClimb(p);
            }
            else
            {
                _fallSpeed = Mathf.Max(_fallSpeed, -verticalSpeed);
                AirPose(dt, delta);
            }
        }

        // Leaves the wall (or starts a jump): no foot on it, no step under way, the air pose starts over.
        private void LetGo()
        {
            _kicker = null;
            _climbing = false;
            _hangTime = _airClock = _fallTime = 0f;
            foreach (Leg leg in Legs())
            {
                leg.swinging = false;
                leg.onWall = false;
            }
        }

        // In the air: knees up while rising, legs down for the ground while falling, the push-off foot trailing; a long fall
        // pedals. The feet ease into the pose, so it never pops.
        private void AirPose(float dt, Vector3 delta)
        {
            LegAirProfile a = _air;
            _airClock += dt;
            _fallTime = _vSpeed < -1f ? _fallTime + dt : 0f;
            float tuck = a.tuck.Evaluate(_vSpeed);
            float split = a.split.Evaluate(_airClock) * a.splitDistance;
            float pedalIn = Mathf.Clamp01((_fallTime - a.pedalAfter) / 0.3f);
            float pedal = pedalIn * a.pedal.Evaluate(Mathf.Repeat(_fallTime / a.pedalPeriod, 1f));
            Vector3 ahead = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            Leg trailing = _lastStepped == _left ? _right : _left; // the foot still down when the body left pushed off
            float k = 1f - Mathf.Exp(-a.follow * dt);
            foreach (Leg leg in Legs())
            {
                float side = leg == _left ? 1f : -1f;
                float forward = (leg == trailing ? -split : split) * (1f - pedalIn) + side * pedal * a.pedalDistance
                                + tuck * a.tuckForward;
                float up = tuck * a.tuckHeight + Mathf.Max(0f, side * pedal) * a.pedalDistance * 0.5f;
                Vector3 target = HomeWorld(leg) + ahead * forward + Vector3.up * (up + 0.05f) - _velocity * a.trail;
                leg.footPos = Vector3.Lerp(leg.footPos + delta, target, k); // carried with the body, then eased into the pose
                leg.normal = Vector3.Slerp(leg.normal, Vector3.up, k);
                leg.yaw = Quaternion.Slerp(leg.yaw, transform.rotation, k);
                leg.roll = Mathf.Lerp(leg.roll, a.toePoint, k);
            }
        }

        // On a wall: each foot stays on its hold while the body climbs past it, and steps (one at a time) once it is Step
        // Reach below its rest height or out of the leg's reach below it (or far above it, climbing down), to the rung or
        // ledge top nearest its rest height, or with its toes against the wall.
        private void UpdateClimb(LegStepProfile p)
        {
            if (_left.swinging || _right.swinging) return;
            Vector3 wallRight = Vector3.Cross(Vector3.up, -_wallNormal);
            Leg pick = null;
            float worst = 0f;
            foreach (Leg leg in Legs())
            {
                Vector3 rest = ClimbRest(leg);
                float need = leg.onWall
                    ? Mathf.Max(rest.y - _air.stepReach - leg.footPos.y,                          // left below by the climb
                                leg.footPos.y - (rest.y + _air.holdSearch + _air.stepReach),      // far above (climbing down)
                                Mathf.Abs(Vector3.Dot(leg.footPos - rest, wallRight)) - _air.stepReach)
                    : 1f + rest.y - leg.footPos.y; // not on the wall yet: the lower foot first
                // A hold the body has climbed away from (a long pull): the leg cannot reach it, so the foot moves now.
                if (leg.onWall && leg.footPos.y < rest.y
                    && Vector3.Distance(leg.footPos + Vector3.up * ankleHeight, leg.thigh.position) > leg.upper + leg.lower)
                    need = Mathf.Max(need, 0.5f + rest.y - leg.footPos.y);
                if (need > worst)
                {
                    worst = need;
                    pick = leg;
                }
            }
            if (pick == null || !Foothold(pick, out RaycastHit hold, out Vector3 at)) return;

            pick.stepProfile = p;
            pick.from = pick.footPos;
            pick.fromNormal = pick.normal;
            pick.fromYaw = pick.yaw;
            pick.to = at;
            pick.ground = hold;
            pick.swingT = 0f;
            pick.swingTime = _air.stepTime;
            pick.liftScale = Mathf.Lerp(0.4f, 1f, Mathf.Clamp01(Vector3.Distance(pick.from, at) / 0.35f));
            pick.swinging = true;
        }

        private Vector3 ClimbRest(Leg leg) =>
            transform.position + Vector3.Cross(Vector3.up, -_wallNormal) * leg.homeLocal.x + Vector3.up * _air.footHeight;

        private static readonly float[] HoldDepths = { -0.04f, 0.06f, -0.14f };

        // Where a foot goes on the wall in front of its rest spot: on the rung or ledge top nearest its rest height, from
        // Hold Below under to Hold Search over it, standing on the ball of the foot; else at that height with the toes
        // against the wall. The rest height is low, under the hips, well below where the hands grip.
        private bool Foothold(Leg leg, out RaycastHit hold, out Vector3 at)
        {
            at = default;
            Vector3 rest = ClimbRest(leg), into = -_wallNormal;
            if (!Cast(rest, into, _air.wallReach, false, out hold)) return false;

            bool found = false;
            RaycastHit top = default;
            foreach (float depth in HoldDepths)
            {
                Vector3 origin = hold.point + into * depth + Vector3.up * _air.holdSearch;
                if (!Cast(origin, Vector3.down, _air.holdSearch + _air.holdBelow, true, out RaycastHit t)) continue;
                if (found && Mathf.Abs(t.point.y - rest.y) >= Mathf.Abs(top.point.y - rest.y)) continue;
                found = true;
                top = t;
            }
            if (found)
            {
                hold = top;
                at = top.point - into * (leg.toeReach * 0.8f);
            }
            else at = new Vector3(hold.point.x, rest.y, hold.point.z) + _wallNormal * (leg.toeReach + 0.02f);
            hold.normal = Vector3.up; // the sole stays level either way
            return true;
        }

        private bool FindWall(out RaycastHit wall)
        {
            Vector3 ahead = _climbing ? -_wallNormal : Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            return Cast(transform.position + Vector3.up * (_legReach * 0.85f), ahead, _air.wallReach, false, out wall);
        }

        private void UpdateGait(float dt, LegStepProfile p)
        {
            if (Speed > walkThreshold)
            {
                // A planted foot stays where it is until the body has carried it half the stance behind its rest spot (the
                // leg stretched back), then swings to half the stance ahead. The swing lasts no longer than the other foot's
                // planted time and a foot lifts only while the other is down, so one foot is always on the ground.
                float stance = Mathf.Min(2f * p.stepReach, Speed * p.maxStanceTime);
                _stance = stance;
                float planted = stance / Speed;
                _swingTime = Mathf.Min(p.duration, p.swingShare * planted);
                _stepTime = 0.5f * (planted + _swingTime);
                // Fewer steps than that: each foot stays in the air for longer than the other is down, a run.
                float most = p.mostSteps != null && p.mostSteps.length > 0 ? p.mostSteps.Evaluate(Speed) : 0f;
                _leaping = most > 0.1f && _stepTime < 1f / most;
                Vector3 dir = _velocity / Speed;
                if (_leaping)
                {
                    _stepTime = 1f / most;
                    _swingTime = 2f * _stepTime - planted;
                    UpdateLeaps(stance, dir, p);
                    return;
                }
                if (_left.swinging || _right.swinging) return;
                float bl = Behind(_left, dir), br = Behind(_right, dir);
                Leg rear = bl >= br ? _left : _right;
                bool go = !_striding                                          // first step: feet side by side
                          || Mathf.Max(bl, br) >= stance * 0.5f               // stretched back
                          || Flat(rear.footPos - HomeWorld(rear)) > p.maxReach; // a fast turn
                if (!go) return;
                _striding = true;
                BeginStep(rear, stance, _swingTime * Uneven(rear, p), p);
            }
            else
            {
                if (_striding) HurryDown(p);
                _striding = _leaping = false;
                if (_left.swinging || _right.swinging) return;
                _stance = 0f;
                // Standing: tidy the foot that is farthest from its rest spot, one at a time.
                float dl = Flat(_left.footPos - HomeWorld(_left));
                float dr = Flat(_right.footPos - HomeWorld(_right));
                Leg far = dl >= dr ? _left : _right;
                if (Mathf.Max(dl, dr) <= p.idleTolerance) return;
                far.weight = 1f;
                BeginStep(far, 0f, p.stopStepDuration > 0f && _clock - _stoppedAt < 1f ? p.stopStepDuration : p.duration, p);
            }
        }

        // Running: a planted foot lifts once the body has carried it half the stance behind, whether the other has landed or
        // not, and lands one step time after the other one, so left and right stay evenly apart.
        private void UpdateLeaps(float stance, Vector3 dir, LegStepProfile p)
        {
            float bl = Behind(_left, dir), br = Behind(_right, dir);
            Leg leg = _left.swinging ? _right : _right.swinging ? _left : bl >= br ? _left : _right;
            if (leg.swinging) return; // both in the air
            Leg other = leg == _left ? _right : _left;
            float otherLands = other.swinging ? (1f - other.swingT) * other.swingTime : 0f;
            if (otherLands > 0.7f * _stepTime) return; // the other has only just lifted
            bool go = !_striding || Behind(leg, dir) >= stance * 0.5f || Flat(leg.footPos - HomeWorld(leg)) > p.maxReach;
            if (!go) return;
            _striding = true;
            if (other.swinging) _landsAt = _clock + otherLands;
            float time = _clock - _landsAt > _stepTime
                ? Mathf.Min(_swingTime, _stepTime)                                    // out of a stand
                : Mathf.Clamp(_landsAt + _stepTime * Uneven(leg, p) - _clock, 0.12f, 2f * _stepTime);
            _landsAt = _clock + time;
            BeginStep(leg, stance, time, p);
            leg.extraLift = p.runLiftHeight * Mathf.Clamp01((_swingTime - 0.5f * _stepTime) / _stepTime);
        }

        // Gives a step its weight, and how much sooner or later than the beat it lands.
        private float Uneven(Leg leg, LegStepProfile p)
        {
            float rough = 1f + p.roughGround * (Mathf.Clamp01(Roughness) + Mathf.Clamp01(Mathf.Abs(_vSpeed) / Mathf.Max(1f, Speed) * 2f));
            bool heavy = p.heavyEvery > 0f && Dice() < rough / Mathf.Max(1f, p.heavyEvery);
            leg.weight = Mathf.Max(0.3f, (heavy ? p.heavyWeight : 1f) + (Dice() * 2f - 1f) * p.weightVariation * rough);
            return 1f + (Dice() * 2f - 1f) * Mathf.Min(0.35f, p.timingVariation * rough);
        }

        // He stopped: feet still in the air come down quickly, one after the other.
        private void HurryDown(LegStepProfile p)
        {
            _stoppedAt = _clock;
            if (p.stopStepDuration <= 0f) return;
            float left = _left.swinging ? (1f - _left.swingT) * _left.swingTime : 0f;
            float right = _right.swinging ? (1f - _right.swingT) * _right.swingTime : 0f;
            Leg first = left > 0f && (right <= 0f || left <= right) ? _left : _right, second = first == _left ? _right : _left;
            LandWithin(first, p.stopStepDuration * 0.6f);
            LandWithin(second, p.stopStepDuration * (first.swinging ? 1.6f : 0.6f));
        }

        private static void LandWithin(Leg leg, float seconds)
        {
            if (!leg.swinging || (1f - leg.swingT) * leg.swingTime <= seconds) return;
            leg.swingTime = seconds / Mathf.Max(1e-3f, 1f - leg.swingT);
        }

        private float Dice()
        {
            _dice ^= _dice << 13;
            _dice ^= _dice >> 17;
            _dice ^= _dice << 5;
            return _dice / 4294967295f;
        }

        /// <summary>How far behind its rest spot a foot is along <paramref name="dir"/>, metres (negative: ahead).</summary>
        private float Behind(Leg leg, Vector3 dir) => -Vector3.Dot(leg.footPos - HomeWorld(leg), dir);

        /// <summary>Lifts a foot toward where its rest spot will be when it lands; stance 0 = a standing step.</summary>
        private void BeginStep(Leg leg, float stance, float time, LegStepProfile p)
        {
            RaycastHit hit = GroundAt(LandingTarget(leg, time, stance));

            leg.stepProfile = p;
            leg.from = leg.footPos;
            leg.fromNormal = leg.normal;
            leg.fromYaw = leg.yaw;
            leg.to = hit.point;
            leg.ground = hit;
            leg.swingT = 0f;
            leg.swingTime = time;
            leg.liftScale = Mathf.Lerp(0.3f, 1f, Mathf.Clamp01(Flat(leg.to - leg.from) / 0.35f));
            leg.extraLift = 0f;
            leg.swinging = true;
        }

        /// <summary>
        /// Where a foot should land after <paramref name="time"/> seconds: its rest spot where the body will be then, plus up to
        /// half the stance ahead, so the planted foot sweeps from in front of the hip to behind it. It lands short of that
        /// when the other foot is due to lift soon, so that foot lifts with this one half a swing past the hip: the steps
        /// stay evenly spaced instead of drifting into a limp or a shuffle.
        /// </summary>
        private Vector3 LandingTarget(Leg leg, float time, float stance)
        {
            Vector3 target = HomeWorld(leg) + _velocity * time;
            if (stance <= 0f || Speed <= walkThreshold) return target;
            Vector3 dir = _velocity / Speed;
            float lead = stance * 0.5f;
            Leg other = leg == _left ? _right : _left;
            if (!other.swinging && !_leaping)
                lead = Mathf.Clamp(Speed * (_swingTime * 0.5f - time) + stance * 0.5f - Behind(other, dir), 0f, stance * 0.5f);
            return target + dir * lead;
        }

        private void UpdateSwings(float dt)
        {
            foreach (Leg leg in Legs())
            {
                if (!leg.swinging) continue;
                LegStepProfile p = leg.stepProfile;
                // The planted foot keeps its spot: if the body would carry it past Max Reach behind before this foot lands, land sooner.
                Leg other = leg == _left ? _right : _left;
                if (_stance > 0f && !_airborne && !other.swinging && !_leaping && Speed > walkThreshold)
                {
                    float room = Mathf.Max(0f, p.maxReach - Behind(other, _velocity / Speed));
                    float allowed = Mathf.Max(0.04f, room / Speed);
                    if ((1f - leg.swingT) * leg.swingTime > allowed) leg.swingTime = allowed / Mathf.Max(1e-3f, 1f - leg.swingT);
                }
                leg.swingT = Mathf.Min(1f, leg.swingT + dt / leg.swingTime);
                float t = leg.swingT;

                // Keep aiming at where the body will be, so speeding up, slowing down or turning mid-step lands right.
                if (!_airborne)
                {
                    leg.ground = GroundAt(LandingTarget(leg, (1f - t) * leg.swingTime, _stance));
                    leg.to = leg.ground.point;
                }

                // Climbing, a step lifts out from the wall and the foot ends up facing it.
                leg.footPos = Vector3.LerpUnclamped(leg.from, leg.to, p.travel.Evaluate(t))
                              + (_climbing ? _wallNormal : Vector3.up) * (p.lift.Evaluate(t) * (p.liftHeight + leg.extraLift) * leg.liftScale);
                leg.normal = Vector3.Slerp(leg.fromNormal, leg.ground.normal, t);
                leg.yaw = Quaternion.Slerp(leg.fromYaw, _climbing ? Quaternion.LookRotation(-_wallNormal) : transform.rotation, t);
                leg.roll = p.roll.Evaluate(t) * p.rollDegrees * leg.liftScale;

                if (t >= 1f)
                {
                    leg.swinging = false;
                    if (!(leg == _left ? _right : _left).swinging) _landsAt = _clock; // the beat the next step follows
                    leg.footPos = leg.to;
                    leg.roll = 0f;
                    leg.onWall = _climbing;
                    _lastStepped = leg;
                    Raise(leg, false, Speed);
                }
            }
        }

        private void UpdateHips(float dt)
        {
            float lowest = 0f;
            float reachCap = float.MaxValue;
            if (!_airborne)
            {
                float leg0 = _legReach - ankleHeight; // hip to ankle when standing
                foreach (Leg leg in Legs())
                {
                    float ground = (leg.swinging ? Mathf.Min(leg.from.y, leg.to.y) : leg.footPos.y) - transform.position.y;
                    lowest = Mathf.Min(lowest, ground);
                    if (leg.swinging) continue;
                    // A planted foot far ahead or behind the hip: sink so the leg reaches it with a bent knee.
                    float d = Flat(leg.footPos - leg.thigh.position);
                    float drop = leg0 - Mathf.Sqrt(Mathf.Max(0f, leg0 * leg0 - d * d));
                    reachCap = Mathf.Min(reachCap, _legReach + Mathf.Max(ground, -maxStepDown) - Mathf.Min(drop, maxStrideDrop));
                }
                lowest = Mathf.Max(lowest, -maxStepDown);
            }

            float crouch = 0f;
            if (eye != null)
            {
                float eyeHeight = EyeHeight();
                crouch = Mathf.Clamp(_standingEye - eyeHeight, 0f, _legReach * 0.45f);
            }

            // Landing: the knees give, then stand back up.
            float dip = _air != null && _landT < _air.landTime ? _landDip * _air.landDip.Evaluate(_landT / _air.landTime) : 0f;
            float hip = Mathf.Min(_legReach + lowest, reachCap) - crouch - dip;
            _hipY = Mathf.SmoothDamp(_hipY, hip, ref _hipVel, 0.08f, Mathf.Infinity, dt);
            // Climbing a wall farther than the legs reach: the hips lean in toward it.
            _lean = Mathf.Lerp(_lean, _climbing ? _leanTarget : 0f, 1f - Mathf.Exp(-8f * dt));
            Vector3 lean = _lean > 1e-4f ? transform.InverseTransformDirection(-_wallNormal) * _lean : Vector3.zero;
            model.localPosition = _restModelPos + Vector3.up * (_hipY - _restHipY) + Vector3.back * _lookBack + lean;
        }

        private void SnapFeet()
        {
            _ready = true;
            _lastPos = transform.position;
            _velocity = Vector3.zero;
            _airborne = false;
            _airTime = 0f;
            _landT = float.MaxValue;
            LetGo();
            PlantAll();
            _hipY = _legReach;
            _hipVel = 0f;
            _striding = false;
        }

        private void PlantAll()
        {
            foreach (Leg leg in Legs())
            {
                RaycastHit hit = GroundAt(HomeWorld(leg));
                leg.ground = hit;
                leg.footPos = hit.point;
                leg.normal = hit.normal;
                leg.yaw = transform.rotation;
                leg.roll = 0f;
                leg.swinging = false;
            }
        }

        private void Raise(Leg leg, bool landing, float speed)
        {
            if (!IsShown) return;
            Stepped?.Invoke(new FootStep { Hit = leg.ground, IsLeft = leg == _left, IsLanding = landing, Speed = speed, Weight = landing ? 1f : leg.weight });
        }

        // ------------------------------------------------------------------ IK

        private void SolveLeg(Leg leg, float side)
        {
            leg.thigh.localRotation = leg.restThigh;
            leg.calf.localRotation = leg.restCalf;

            Vector3 hip = leg.thigh.position;
            Vector3 ankle = leg.footPos + leg.normal * ankleHeight;
            float maxLength = (leg.upper + leg.lower) * 0.999f;
            float heel = HeelLift(leg, hip, ref ankle, maxLength);
            Vector3 reach = ankle - hip;
            float length = reach.magnitude;
            if (length < 1e-4f) return;
            Vector3 dir = reach / length;
            length = Mathf.Clamp(length, Mathf.Abs(leg.upper - leg.lower) + 1e-3f, maxLength);

            // Knees bend forward (toward the wall when climbing) and a little outward.
            Vector3 ahead = _climbing ? -_wallNormal : transform.forward;
            Vector3 pole = Vector3.ProjectOnPlane(ahead + Vector3.Cross(Vector3.up, ahead) * (side * 0.15f), dir);
            if (pole.sqrMagnitude < 1e-6f) pole = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            pole.Normalize();

            float cos = Mathf.Clamp((leg.upper * leg.upper + length * length - leg.lower * leg.lower) / (2f * leg.upper * length), -1f, 1f);
            Vector3 knee = hip + dir * (leg.upper * cos) + pole * (leg.upper * Mathf.Sqrt(1f - cos * cos));

            leg.thigh.rotation = Quaternion.FromToRotation(leg.calf.position - hip, knee - hip) * leg.thigh.rotation;
            Vector3 kneeNow = leg.calf.position;
            leg.calf.rotation = Quaternion.FromToRotation(leg.foot.position - kneeNow, hip + dir * length - kneeNow) * leg.calf.rotation;

            leg.foot.rotation = FootRotation(leg, heel);
        }

        private static Quaternion FootRotation(Leg leg, float heel) =>
            Quaternion.FromToRotation(Vector3.up, leg.normal) * leg.yaw * Quaternion.AngleAxis(leg.roll + heel, Vector3.right) * leg.flatFoot;

        // A planted foot left behind farther than the leg reaches: raise the heel, pivoting on the toe joint (the ball of
        // the foot), just enough for the straight leg to reach, instead of dragging the foot. Returns the heel angle, degrees.
        private static float HeelLift(Leg leg, Vector3 hip, ref Vector3 ankle, float maxLength)
        {
            float max2 = maxLength * maxLength;
            if (leg.swinging || leg.toe == null || (ankle - hip).sqrMagnitude <= max2) return 0f;
            Vector3 toe = ankle + FootRotation(leg, 0f) * leg.toeOffset;
            const float most = 60f;
            if ((toe - FootRotation(leg, most) * leg.toeOffset - hip).sqrMagnitude >= (ankle - hip).sqrMagnitude) return 0f; // no help
            float lo = 0f, hi = most;
            for (int i = 0; i < 10; i++)
            {
                float mid = (lo + hi) * 0.5f;
                if ((toe - FootRotation(leg, mid) * leg.toeOffset - hip).sqrMagnitude > max2) lo = mid;
                else hi = mid;
            }
            ankle = toe - FootRotation(leg, hi) * leg.toeOffset;
            return hi;
        }

        // ------------------------------------------------------------------ helpers

        private Vector3 HomeWorld(Leg leg) => transform.position + transform.rotation * (leg.homeLocal + Vector3.back * _lookBack);

        private static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        private Leg _left, _right;
        private Leg[] _legs;
        private Vector3[] _climbBoneScales;
        private bool _torsoClipped;

        // Climbing: shrinks the Climb Hidden Bones (the torso) to nothing, and gives them back their size after.
        private void ClipTorso(bool clip)
        {
            if (clip == _torsoClipped || _climbBoneScales == null) return;
            _torsoClipped = clip;
            for (int i = 0; i < climbHiddenBones.Length; i++)
                if (climbHiddenBones[i] != null) climbHiddenBones[i].localScale = clip ? Vector3.one * 1e-4f : _climbBoneScales[i];
        }

        private void OnDisable() => ClipTorso(false);
        private Leg[] Legs() => _legs;

        /// <summary>
        /// The ground a foot stands on at <paramref name="point"/>. Where there is none in reach (a stair edge, a riser) the
        /// foot stays level with the player's feet, and its surface is that of the ground under the player, so the step
        /// still sounds right.
        /// </summary>
        private RaycastHit GroundAt(Vector3 point)
        {
            if (Probe(point, maxStepUp, maxStepDown, out RaycastHit hit)) return hit;
            if (!Probe(transform.position, maxStepUp, maxStepDown, out hit)) hit = default;
            hit.point = new Vector3(point.x, transform.position.y, point.z);
            hit.normal = Vector3.up;
            return hit;
        }

        /// <summary>Walkable ground straight down at <paramref name="point"/>, from <paramref name="above"/> above to <paramref name="below"/> below the player's feet.</summary>
        private bool Probe(Vector3 point, float above, float below, out RaycastHit best) =>
            Cast(new Vector3(point.x, transform.position.y + above, point.z), Vector3.down, above + below, true, out best);

        /// <summary>The nearest hit along a ray that is walkable ground (<paramref name="ground"/>) or else a steep wall, not the player.</summary>
        private bool Cast(Vector3 origin, Vector3 direction, float distance, bool ground, out RaycastHit best)
        {
            best = default;
            int count = Physics.RaycastNonAlloc(origin, direction, Hits, distance, groundLayers, QueryTriggerInteraction.Ignore);
            Transform self = transform.parent != null ? transform.parent : transform;
            float nearest = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = Hits[i];
                bool fits = ground ? hit.normal.y >= 0.5f : Mathf.Abs(hit.normal.y) < 0.7f;
                if (hit.distance >= nearest || !fits || hit.collider.transform.IsChildOf(self)) continue;
                nearest = hit.distance;
                best = hit;
            }
            return nearest < float.MaxValue;
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            if (!_awake) return;
            foreach (Leg leg in Legs())
            {
                Gizmos.color = leg.swinging ? Color.yellow : Color.green;
                Gizmos.DrawWireSphere(leg.footPos, 0.04f);
                Gizmos.color = Color.cyan;
                Gizmos.DrawWireSphere(HomeWorld(leg), 0.03f);
            }
        }
#endif
    }
}
