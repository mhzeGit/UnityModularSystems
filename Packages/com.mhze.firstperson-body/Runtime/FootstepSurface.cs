using UnityEngine;

namespace MHZE.FirstPersonBody
{
    /// <summary>
    /// Says which footstep surface a collider (and every collider under this object) is, by the surface's name in the
    /// <see cref="FootstepSurfaceLibrary"/>. Only needed where the material names do not already say it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FootstepSurface : MonoBehaviour
    {
        [Tooltip("Name of a surface in the footstep surface library, e.g. Wood.")]
        [SerializeField] private string surface = "Default";

        public string Surface
        {
            get => surface;
            set => surface = value;
        }
    }
}
