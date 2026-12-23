using UnityEngine;

namespace MHZE.FirstPersonBody
{
    /// <summary>
    /// Sound and dust for each step of <see cref="FirstPersonLegs"/>: finds the surface under the landing foot in the
    /// <see cref="FootstepSurfaceLibrary"/>, plays one of its clips (louder and lower when running or landing from a
    /// fall) and puffs that surface's dust at the foot from one shared particle system.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Footsteps : MonoBehaviour
    {
        [SerializeField] private FirstPersonLegs legs;
        [SerializeField] private FootstepSurfaceLibrary library;
        [Tooltip("Plays the steps. Route it to the game's sound effects mixer group here.")]
        [SerializeField] private AudioSource source;
        [Tooltip("Optional. A world-space particle system prefab, emitted from by script (its own emission off). Each surface sets the colour and amount.")]
        [SerializeField] private ParticleSystem dustPrefab;

        [Header("Loudness")]
        [Tooltip("Volume when walking slowly, as a fraction of the surface volume.")]
        [Range(0f, 1f)] [SerializeField] private float slowVolume = 0.45f;
        [Tooltip("Speed in m/s at which steps are at full volume and full dust.")]
        [SerializeField] private float fullSpeed = 6f;
        [Tooltip("Volume of the landing after a fall, as a fraction of the surface volume, at Hard Landing Speed.")]
        [Range(0f, 2f)] [SerializeField] private float landingVolume = 1.3f;
        [Tooltip("Fall speed in m/s of a hard landing: the loudest, lowest landing and the most dust.")]
        [SerializeField] private float hardLandingSpeed = 7f;

        private ParticleSystem _dust;

        /// <summary>The surface of the last step, for game code that reacts to it (e.g. wet feet after water).</summary>
        public FootstepSurfaceLibrary.Surface LastSurface { get; private set; }

        private void Awake()
        {
            if (legs == null) legs = GetComponent<FirstPersonLegs>();
            if (source == null)
            {
                source = gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
            }
            if (dustPrefab != null)
            {
                _dust = Instantiate(dustPrefab, transform);
                _dust.name = dustPrefab.name;
            }
        }

        private void OnEnable()
        {
            if (legs != null) legs.Stepped += OnStepped;
        }

        private void OnDisable()
        {
            if (legs != null) legs.Stepped -= OnStepped;
        }

        private void OnStepped(FootStep step)
        {
            FootstepSurfaceLibrary.Surface surface = library != null ? library.Resolve(step.Hit) : null;
            LastSurface = surface;
            if (surface == null) return;

            float strength = step.IsLanding
                ? Mathf.Clamp01(step.Speed / hardLandingSpeed)
                : Mathf.Clamp01(step.Speed / fullSpeed);

            AudioClip clip = surface.PickClip();
            if (clip != null && source != null)
            {
                float volume = step.IsLanding
                    ? surface.volume * Mathf.Lerp(slowVolume, landingVolume, strength)
                    : surface.volume * Mathf.Lerp(slowVolume, 1f, strength) * step.Weight;
                source.pitch = Random.Range(surface.pitch.x, surface.pitch.y) * (step.IsLanding ? Mathf.Lerp(1f, 0.85f, strength) : Mathf.Lerp(1f, 0.9f, step.Weight - 1f));
                source.PlayOneShot(clip, volume);
            }

            if (_dust != null && surface.dustCount > 0 && step.Hit.collider != null)
            {
                int count = Mathf.Max(1, Mathf.RoundToInt(surface.dustCount * Mathf.Lerp(0.5f, step.IsLanding ? 2.5f : 1.3f, strength)));
                var emit = new ParticleSystem.EmitParams
                {
                    position = step.Hit.point + step.Hit.normal * 0.02f,
                    startColor = surface.dustColor,
                    applyShapeToPosition = true,
                };
                _dust.Emit(emit, count);
            }
        }
    }
}
