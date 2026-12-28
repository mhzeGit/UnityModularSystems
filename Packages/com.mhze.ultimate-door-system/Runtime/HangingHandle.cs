using UnityEngine;

namespace MHZE.UltimateDoorSystem
{
    /// <summary>
    /// A ring handle (or knocker) that hangs in its eye and swings with the door: a small pendulum driven by how the
    /// handle's hanging point really moves, so a swing, a stop, a slam or a locked rattle all throw it, and it works
    /// however the door is moved (the controller, a timeline, a script posing it in LateUpdate). No rigidbody and no
    /// collider; a handle that hangs still costs one comparison a frame.
    /// </summary>
    /// <remarks>
    /// Put it on the ring's own object, whose origin is the point it hangs from, as a child of the door leaf. The ring
    /// rests against its plate and can only lift away from it, toward <c>Outward</c>. A character's hand can take it:
    /// call <see cref="Hold"/> every frame and put the hand on <see cref="GripPoint"/>; stop calling and it falls.
    /// </remarks>
    [DefaultExecutionOrder(500)]
    [AddComponentMenu("MHZE/Ultimate Door System/Hanging Handle")]
    public sealed class HangingHandle : MonoBehaviour
    {
        private const float Step = 1f / 240f;

        [Tooltip("Empty = the built-in heavy iron numbers.")]
        [SerializeField] private HangingHandleProfile _profile;
        [Tooltip("Away from the door face this ring hangs on, in the parent's space.")]
        [SerializeField] private Vector3 _outward = Vector3.right;
        [Tooltip("From the point it hangs from to the centre of the ring, in metres.")]
        [Min(0.01f)] [SerializeField] private float _radius = 0.088f;
        [Tooltip("The door it hangs on: using that door from this ring's side flicks the ring. Optional.")]
        [SerializeField] private UltimateDoorController _door;

        private Quaternion _rest, _lastFrame;
        private Vector3 _lastPivot, _velocity;
        private float _angle, _spin, _side, _sideSpin;   // radians
        private bool _started, _still;
        private int _heldFrame = -10;
        private float _heldAngle, _heldSide, _heldBlend;
        private AudioSource _audio;

        private HangingHandleProfile Profile => _profile ? _profile : HangingHandleProfile.Default;

        /// <summary>How far the ring stands off its plate, in degrees.</summary>
        public float Angle => _angle * Mathf.Rad2Deg;

        /// <summary>A hand has it this frame or had it in the last one.</summary>
        public bool IsHeld => Time.frameCount - _heldFrame <= 1;

        /// <summary>From the hanging point to the middle of the ring's lowest part, where a hand takes it, in metres.</summary>
        public float GripDistance => _radius * 2f;

        private Quaternion Frame => transform.parent ? transform.parent.rotation : Quaternion.identity;

        /// <summary>Away from the door face, in the world.</summary>
        public Vector3 Outward => (Frame * _outward).normalized;

        /// <summary>Along the ring's lowest part (the bar a hand closes round), in the world.</summary>
        public Vector3 Bar => Vector3.Cross(Frame * Vector3.up, Outward).normalized;

        /// <summary>The middle of the ring's lowest part when it stands <paramref name="degrees"/> off its plate.</summary>
        public Vector3 GripPoint(float degrees)
        {
            Vector3 up = Frame * Vector3.up, outward = Outward;
            float a = degrees * Mathf.Deg2Rad;
            return transform.position + (-up * Mathf.Cos(a) + outward * Mathf.Sin(a)) * GripDistance;
        }

        /// <summary>A hand has the ring this frame: it stands at this angle (blend below 1 takes it over gently).</summary>
        public void Hold(float degrees, float sideDegrees = 0f, float blend = 1f)
        {
            _heldFrame = Time.frameCount;
            _heldAngle = degrees * Mathf.Deg2Rad;
            _heldSide = sideDegrees * Mathf.Deg2Rad;
            _heldBlend = Mathf.Clamp01(blend);
            _still = false;
        }

        /// <summary>Flicks the ring away from its plate (radians per second).</summary>
        public void Tug(float speed)
        {
            _spin += speed;
            _still = false;
        }

        /// <summary>Hangs straight and still at once (after the door was moved to another place).</summary>
        public void Settle()
        {
            _angle = _spin = _side = _sideSpin = 0f;
            _started = false;
            _still = false;
            _heldFrame = -10;
            Pose();
        }

        private void Awake() => _rest = transform.localRotation;

        private void OnEnable()
        {
            _started = false;
            _still = false;
            if (_door) _door.HandUsed += OnHandUsed;
        }

        private void OnDisable()
        {
            if (_door) _door.HandUsed -= OnHandUsed;
        }

        private void OnHandUsed(Transform who)
        {
            if (!who || !isActiveAndEnabled) return;
            if (Vector3.Dot(who.position - transform.position, Outward) > 0f) Tug(Profile.tugSpeed);
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            Vector3 pivot = transform.position;
            Quaternion frame = Frame;
            bool held = _heldFrame == Time.frameCount;
            bool moved = !_started || (pivot - _lastPivot).sqrMagnitude > 1e-9f || Quaternion.Angle(frame, _lastFrame) > 0.01f;
            if (_still && !moved && !held) return;

            // Set down somewhere else (a checkpoint, a rewind): no swing from a jump.
            if (!_started || (pivot - _lastPivot).sqrMagnitude > 0.5f || Quaternion.Angle(frame, _lastFrame) > 50f)
            {
                _lastPivot = pivot;
                _velocity = Vector3.zero;
                _started = true;
            }

            HangingHandleProfile p = Profile;
            // The push comes from the change of speed, so the same movement throws it the same at any frame rate.
            Vector3 velocity = Vector3.ClampMagnitude((pivot - _lastPivot) / dt, p.maxPushSpeed);
            Vector3 push = (velocity - _velocity) * (p.doorPush / dt);
            _lastPivot = pivot;
            _lastFrame = frame;
            _velocity = velocity;

            if (held)
            {
                float angle = Mathf.Lerp(_angle, _heldAngle, _heldBlend), side = Mathf.Lerp(_side, _heldSide, _heldBlend);
                _spin = Mathf.Clamp((angle - _angle) / dt, -6f, 6f);
                _sideSpin = Mathf.Clamp((side - _side) / dt, -3f, 3f);
                _angle = angle;
                _side = side;
                Pose();
                return;
            }

            Vector3 up = frame * Vector3.up, outward = Outward, bar = Vector3.Cross(up, outward).normalized;
            Vector3 pull = Vector3.down * p.gravity - push;           // what the ring feels, seen from its eye
            float down = Vector3.Dot(pull, -up), away = Vector3.Dot(pull, outward), sideways = Vector3.Dot(pull, bar);
            float slow = p.swingSlowness * p.swingSlowness;
            float swing = 1.5f * _radius * slow, sway = 2f * _radius * slow;   // a ring about its rim: in and out, side to side

            float run = Mathf.Min(dt, 0.1f);
            int steps = Mathf.Max(1, Mathf.CeilToInt(run / Step));
            float h = run / steps, hardest = 0f, maxAngle = p.maxAngle * Mathf.Deg2Rad, maxSide = p.maxSide * Mathf.Deg2Rad;
            for (int i = 0; i < steps; i++)
            {
                _spin += ((away * Mathf.Cos(_angle) - down * Mathf.Sin(_angle)) / swing - p.damping * _spin) * h;
                _spin = Mathf.MoveTowards(_spin, 0f, p.friction * h);
                _angle += _spin * h;
                if (_angle <= 0f)
                {
                    _angle = 0f;
                    if (_spin < 0f)
                    {
                        hardest = Mathf.Max(hardest, -_spin);
                        _spin *= -p.plateBounce;
                        if (_spin < 0.25f) _spin = 0f;
                    }
                }
                else if (_angle > maxAngle)
                {
                    _angle = maxAngle;
                    if (_spin > 0f) _spin *= -p.plateBounce;
                }

                _sideSpin += ((sideways * Mathf.Cos(_side) - down * Mathf.Sin(_side)) / sway - p.damping * 1.5f * _sideSpin) * h;
                _sideSpin = Mathf.MoveTowards(_sideSpin, 0f, p.friction * h);
                _side += _sideSpin * h;
                if (Mathf.Abs(_side) > maxSide)
                {
                    _side = Mathf.Sign(_side) * maxSide;
                    _sideSpin *= -p.plateBounce;
                }
            }

            Pose();
            _still = !moved && _spin == 0f && _sideSpin == 0f && push.sqrMagnitude < 1e-4f;
            if (p.clink && hardest > p.clinkFrom) Clink(p, hardest);
        }

        private void Pose()
        {
            Vector3 axis = Vector3.Cross(Vector3.down, _outward);
            transform.localRotation = Quaternion.AngleAxis(_angle * Mathf.Rad2Deg, axis)
                                      * Quaternion.AngleAxis(_side * Mathf.Rad2Deg, _outward) * _rest;
        }

        private void Clink(HangingHandleProfile p, float speed)
        {
            if (p.clinks == null || p.clinks.Length == 0) return;
            AudioClip clip = p.clinks[Random.Range(0, p.clinks.Length)];
            if (!clip) return;
            if (!_audio)
            {
                _audio = gameObject.AddComponent<AudioSource>();
                _audio.playOnAwake = false;
                _audio.spatialBlend = 1f;
                _audio.minDistance = 0.6f;
                _audio.maxDistance = 12f;
                _audio.dopplerLevel = 0f;
            }

            _audio.pitch = Random.Range(0.94f, 1.06f);
            _audio.PlayOneShot(clip, p.clinkVolume * Mathf.Clamp01(0.4f + (speed - p.clinkFrom) * 0.2f));
        }
    }
}
