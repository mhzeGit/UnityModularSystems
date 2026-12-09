using System;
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
    }

    /// <summary>
    /// Procedural legs for a first-person player: stands a rigged character model under the player (this object goes
    /// under the player root, which turns with the view's yaw), hides the bones listed in Hidden Bones, and walks the
    /// two legs with a stepping gait and two-bone foot IK. Feet stay planted on the ground (stairs, slopes) and swing to
    /// where the body is going, one at a time, in a rhythm set by the speed and the <see cref="LegStepProfile"/>; the hips
    /// sink to reach lower ground and follow the eyes down when crouching. Raises <see cref="Stepped"/> each time a foot
    /// lands. No Animator or clips: the model's bind pose is the rest pose, whatever it is, and only the legs move.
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
            public Vector3 homeLocal;
            public Vector3 footPos, normal = Vector3.up;
            public Quaternion yaw = Quaternion.identity;
            public RaycastHit ground;
            public bool swinging;
            public float swingT, swingTime, liftScale;
            public Vector3 from, to, fromNormal;
            public Quaternion fromYaw;
            public LegStepProfile stepProfile;
            public int phaseIndex;
            public float roll;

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

        [Header("Gait")]
        [Tooltip("Step timing and shape. Empty uses the defaults.")]
        [SerializeField] private LegStepProfile profile;
        [Tooltip("Optional. The eyes (camera pivot). When they sink below their standing height (crouching) the hips sink with them.")]
        [SerializeField] private Transform eye;
        [Tooltip("Optional. The camera the player sees through, when it trails the eyes (camera smoothing, head bob). The body moves sideways with it, so it stays put in view instead of sliding ahead when walking. Needs Eye.")]
        [SerializeField] private Transform view;
        [Tooltip("Farthest the body follows the camera away from the eyes, metres; beyond that (a cut, a teleport) it stays with the player.")]
        [SerializeField] private float maxViewLag = 1f;
        [Tooltip("Needs View. x: how far the view looks down, 0 = level, 1 = straight down. y: metres the body and where its feet step move back, so looking straight down shows belt, legs and shoes, not the cut-off chest under the eyes.")]
        [SerializeField] private AnimationCurve lookDownShift = DefaultLookDownShift();
        [Tooltip("What the feet stand on. Colliders under this object's parent (the player) are always ignored.")]
        [SerializeField] private LayerMask groundLayers = ~0;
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
        [SerializeField] private float maxStrideDrop = 0.12f;
        [Tooltip("Slowest horizontal speed that counts as walking, m/s.")]
        [SerializeField] private float walkThreshold = 0.25f;

        private static readonly RaycastHit[] Hits = new RaycastHit[16];

        private Renderer[] _renderers;
        private Vector3 _restModelPos, _restLocalPos;
        private float _restHipY, _legReach, _hipY, _hipVel;
        private float _standingEye = -1f;
        private Vector3 _lastPos, _velocity;
        private float _phase, _airTime, _fallSpeed, _stance, _swingTime, _slide, _lookBack;
        private bool _ready, _airborne, _visible = true;
        // A script reload during Play (editor only) keeps the private fields it can serialize but drops the legs' runtime
        // state; without this the body would throw every frame, with it the body just stops until Play restarts.
        [NonSerialized] private bool _awake;

        /// <summary>Raised when a foot lands: the footstep moment of the step curve, or touching down after a fall.</summary>
        public event Action<FootStep> Stepped;

        /// <summary>Horizontal speed of the body, smoothed, in m/s.</summary>
        public float Speed { get; private set; }

        /// <summary>False while the body is off the ground (jumping, falling).</summary>
        public bool IsGrounded => !_airborne;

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
        /// Shows or hides the body. A hidden body raises no steps; shown again, its feet start where the player stands.
        /// </summary>
        public bool Visible
        {
            get => _visible;
            set
            {
                if (_visible == value) return;
                _visible = value;
                if (_renderers != null)
                    foreach (Renderer r in _renderers) if (r != null) r.enabled = value;
                if (value) _ready = false;
            }
        }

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

            _restModelPos = model.localPosition;
            _restLocalPos = transform.localPosition;
            // Fast Play keeps non-serialized fields between runs: start every run clean.
            _left = new Leg(left);
            _right = new Leg(right);
            _legs = new[] { _left, _right };
            _ready = false;
            _standingEye = -1f;
            _phase = 0f;
            InitLeg(_left, -1f);
            InitLeg(_right, 1f);
            _restHipY = (transform.InverseTransformPoint(_left.thigh.position).y
                         + transform.InverseTransformPoint(_right.thigh.position).y) * 0.5f;
            _legReach = Mathf.Min(_left.upper + _left.lower, _right.upper + _right.lower) * standingExtension + ankleHeight;
            _awake = true;
        }

        private void OnEnable() => _ready = false;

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

            Vector3 hip = transform.InverseTransformPoint(leg.thigh.position);
            leg.homeLocal = new Vector3(hip.x + side * stanceWidth, 0f, hip.z + footForward);
        }

        private void LateUpdate()
        {
            if (!_awake) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            LegStepProfile p = profile != null ? profile : LegStepProfile.Fallback;

            FollowView();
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

            UpdateAir(dt, verticalSpeed);
            if (!_airborne) UpdateGait(dt, p);
            SlidePlanted(dt, p);
            UpdateSwings(dt);
            UpdateHips(dt);
            SolveLeg(_left, -1f);
            SolveLeg(_right, 1f);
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

        private void UpdateAir(float dt, float verticalSpeed)
        {
            bool grounded = Probe(transform.position, 0.3f, 0.25f, out _);
            _airTime = grounded ? 0f : _airTime + dt;

            if (!_airborne && _airTime > 0.12f)
            {
                _airborne = true;
                _fallSpeed = 0f;
                _left.swinging = _right.swinging = false;
            }

            if (_airborne)
            {
                _fallSpeed = Mathf.Max(_fallSpeed, -verticalSpeed);
                if (!grounded)
                {
                    // Dangle: feet tucked a little under the body, following it.
                    float k = 1f - Mathf.Exp(-14f * dt);
                    foreach (Leg leg in Legs())
                    {
                        Vector3 hang = HomeWorld(leg) + Vector3.up * 0.08f;
                        leg.footPos = Vector3.Lerp(leg.footPos, hang, k);
                        leg.normal = Vector3.up;
                        leg.yaw = transform.rotation;
                        leg.roll = Mathf.Lerp(leg.roll, 12f, k);
                    }
                    return;
                }

                _airborne = false;
                PlantAll();
                Raise(_left, true, _fallSpeed);
            }
        }

        private void UpdateGait(float dt, LegStepProfile p)
        {
            bool walking = Speed > walkThreshold;
            if (walking)
            {
                // Each foot: planted for its stance (a land-ahead to lift-behind sweep), then one swing, at the profile's
                // cadence. A swing never outlasts the other foot's planted time: one foot is always down (no hopping).
                float cycle = 2f / Mathf.Max(0.2f, p.cadence.Evaluate(Speed));
                _swingTime = Mathf.Min(p.duration, cycle * 0.5f);
                float stanceTime = cycle - _swingTime;
                float stance = Mathf.Min(2f * p.stepReach, Speed * stanceTime);
                _stance = stance;
                // The legs cover only the stance; the planted foot slides along with the body for the rest of the stride.
                _slide = Mathf.Max(0f, Speed - stance / stanceTime);
                _phase += dt / cycle;
                // A planted foot left too far from its rest spot (speeding up, turning fast) steps now, and the rhythm
                // restarts from that step instead of letting the leg stretch until its turn comes. Never while the other
                // foot is in the air: both would be off the ground.
                if (!_left.swinging && !_right.swinging && !Leashed(_left, 0f, _right, 0.5f, p)) Leashed(_right, 0.5f, _left, 0f, p);
                TryPhaseStep(_left, _right, 0f, stance, p);
                TryPhaseStep(_right, _left, 0.5f, stance, p);
            }
            else
            {
                _slide = 0f;
                if (_left.swinging || _right.swinging) return;
                _stance = 0f;
                // Standing: tidy the foot that is farthest from its rest spot, one at a time.
                float dl = Flat(_left.footPos - HomeWorld(_left));
                float dr = Flat(_right.footPos - HomeWorld(_right));
                Leg far = dl >= dr ? _left : _right;
                if (Mathf.Max(dl, dr) > p.idleTolerance) BeginStep(far, 0f, p.duration, p);
            }
        }

        /// <summary>
        /// Planted feet slide along with the body by <see cref="_slide"/>, staying on the ground. While the other foot is in
        /// the air (it cannot step yet), a planted foot is also dragged so it never gets farther than Max Reach from its rest
        /// spot: speeding up does not stretch the leg.
        /// </summary>
        private void SlidePlanted(float dt, LegStepProfile p)
        {
            if (_airborne) return;
            Vector3 step = _slide > 0f ? _velocity.normalized * (_slide * dt) : Vector3.zero;
            foreach (Leg leg in Legs())
            {
                if (leg.swinging) continue;
                Vector3 foot = leg.footPos + step;
                Leg other = leg == _left ? _right : _left;
                Vector3 home = HomeWorld(leg);
                Vector3 off = foot - home;
                off.y = 0f;
                if (other.swinging && off.magnitude > p.maxReach) foot = home + off.normalized * p.maxReach;
                if (foot == leg.footPos) continue;
                leg.ground = GroundAt(foot);
                leg.footPos = leg.ground.point;
                leg.normal = leg.ground.normal;
            }
        }

        private bool Leashed(Leg leg, float offset, Leg other, float otherOffset, LegStepProfile p)
        {
            if (leg.swinging || Flat(leg.footPos - HomeWorld(leg)) <= p.maxReach) return false;
            _phase += 1f - Mathf.Repeat(_phase + offset, 1f); // this leg's turn is now
            other.phaseIndex = Mathf.FloorToInt(_phase + otherOffset); // and the other keeps its half cycle away
            return true;
        }

        private void TryPhaseStep(Leg leg, Leg other, float offset, float stance, LegStepProfile p)
        {
            int index = Mathf.FloorToInt(_phase + offset);
            if (index == leg.phaseIndex || other.swinging) return; // waits for the other foot to land
            leg.phaseIndex = index;
            if (!leg.swinging) BeginStep(leg, stance, _swingTime, p);
        }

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
            leg.swinging = true;
        }

        /// <summary>
        /// Where a foot should land after <paramref name="time"/> seconds: its rest spot where the body will be then, plus half
        /// the stance ahead, so the planted foot sweeps evenly from in front of the hip to behind it.
        /// </summary>
        private Vector3 LandingTarget(Leg leg, float time, float stance)
        {
            Vector3 target = HomeWorld(leg) + _velocity * time;
            if (stance > 0f && Speed > walkThreshold) target += _velocity.normalized * (stance * 0.5f);
            return target;
        }

        private void UpdateSwings(float dt)
        {
            foreach (Leg leg in Legs())
            {
                if (!leg.swinging) continue;
                LegStepProfile p = leg.stepProfile;
                leg.swingT = Mathf.Min(1f, leg.swingT + dt / leg.swingTime);
                float t = leg.swingT;

                // Keep aiming at where the body will be, so speeding up, slowing down or turning mid-step lands right.
                if (!_airborne)
                {
                    leg.ground = GroundAt(LandingTarget(leg, (1f - t) * leg.swingTime, _stance));
                    leg.to = leg.ground.point;
                }

                leg.footPos = Vector3.LerpUnclamped(leg.from, leg.to, p.travel.Evaluate(t))
                              + Vector3.up * (p.lift.Evaluate(t) * p.liftHeight * leg.liftScale);
                leg.normal = Vector3.Slerp(leg.fromNormal, leg.ground.normal, t);
                leg.yaw = Quaternion.Slerp(leg.fromYaw, transform.rotation, t);
                leg.roll = p.roll.Evaluate(t) * p.rollDegrees * leg.liftScale;

                if (t >= 1f)
                {
                    leg.swinging = false;
                    leg.footPos = leg.to;
                    leg.roll = 0f;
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
                float eyeHeight = eye.position.y - transform.position.y;
                if (_standingEye < 0f || eyeHeight > _standingEye) _standingEye = eyeHeight;
                crouch = Mathf.Clamp(_standingEye - eyeHeight, 0f, _legReach * 0.45f);
            }

            float hip = Mathf.Min(_legReach + lowest, reachCap) - crouch;
            _hipY = Mathf.SmoothDamp(_hipY, hip, ref _hipVel, 0.08f, Mathf.Infinity, dt);
            model.localPosition = _restModelPos + Vector3.up * (_hipY - _restHipY) + Vector3.back * _lookBack;
        }

        private void SnapFeet()
        {
            _ready = true;
            _lastPos = transform.position;
            _velocity = Vector3.zero;
            _airborne = false;
            _airTime = 0f;
            PlantAll();
            _hipY = _legReach;
            _hipVel = 0f;
            _left.phaseIndex = Mathf.FloorToInt(_phase);
            _right.phaseIndex = Mathf.FloorToInt(_phase + 0.5f);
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
            if (!_visible) return;
            Stepped?.Invoke(new FootStep { Hit = leg.ground, IsLeft = leg == _left, IsLanding = landing, Speed = speed });
        }

        // ------------------------------------------------------------------ IK

        private void SolveLeg(Leg leg, float side)
        {
            leg.thigh.localRotation = leg.restThigh;
            leg.calf.localRotation = leg.restCalf;

            Vector3 hip = leg.thigh.position;
            Vector3 ankle = leg.footPos + leg.normal * ankleHeight;
            Vector3 reach = ankle - hip;
            float length = reach.magnitude;
            if (length < 1e-4f) return;
            Vector3 dir = reach / length;
            length = Mathf.Clamp(length, Mathf.Abs(leg.upper - leg.lower) + 1e-3f, (leg.upper + leg.lower) * 0.999f);

            // Knees bend forward and a little outward.
            Vector3 pole = Vector3.ProjectOnPlane(transform.forward + transform.right * (side * 0.15f), dir);
            if (pole.sqrMagnitude < 1e-6f) pole = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            pole.Normalize();

            float cos = Mathf.Clamp((leg.upper * leg.upper + length * length - leg.lower * leg.lower) / (2f * leg.upper * length), -1f, 1f);
            Vector3 knee = hip + dir * (leg.upper * cos) + pole * (leg.upper * Mathf.Sqrt(1f - cos * cos));

            leg.thigh.rotation = Quaternion.FromToRotation(leg.calf.position - hip, knee - hip) * leg.thigh.rotation;
            Vector3 kneeNow = leg.calf.position;
            leg.calf.rotation = Quaternion.FromToRotation(leg.foot.position - kneeNow, hip + dir * length - kneeNow) * leg.calf.rotation;

            leg.foot.rotation = Quaternion.FromToRotation(Vector3.up, leg.normal) * leg.yaw
                                * Quaternion.AngleAxis(leg.roll, Vector3.right) * leg.flatFoot;
        }

        // ------------------------------------------------------------------ helpers

        private Vector3 HomeWorld(Leg leg) => transform.position + transform.rotation * (leg.homeLocal + Vector3.back * _lookBack);

        private static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        private Leg _left, _right;
        private Leg[] _legs;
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
        private bool Probe(Vector3 point, float above, float below, out RaycastHit best)
        {
            best = default;
            float top = transform.position.y + above;
            Vector3 origin = new Vector3(point.x, top, point.z);
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, Hits, above + below, groundLayers, QueryTriggerInteraction.Ignore);
            Transform self = transform.parent != null ? transform.parent : transform;
            float nearest = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = Hits[i];
                if (hit.distance >= nearest || hit.normal.y < 0.5f || hit.collider.transform.IsChildOf(self)) continue;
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
