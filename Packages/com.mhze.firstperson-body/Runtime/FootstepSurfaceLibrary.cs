using System;
using System.Collections.Generic;
using UnityEngine;

namespace MHZE.FirstPersonBody
{
    /// <summary>
    /// The footstep surfaces of a game (wood, stone, carpet, ...): each with its sounds, loudness, pitch range and dust,
    /// and the name keywords that recognise it. <see cref="Resolve"/> finds the surface under a foot from a ground hit, in
    /// this order: a <see cref="FootstepSurface"/> tag on the collider or a parent; the strongest terrain layer at that
    /// point; the material of the sub-mesh that was hit (by its name and its main texture's name); the collider's physic
    /// material; the collider's object name. The first surface whose keyword appears in a name wins, so put specific
    /// surfaces before general ones; the first surface in the list is also the default when nothing matches.
    /// </summary>
    [CreateAssetMenu(menuName = "MHZE/First Person Body/Footstep Surface Library", fileName = "FootstepSurfaceLibrary")]
    public sealed class FootstepSurfaceLibrary : ScriptableObject
    {
        [Serializable]
        public sealed class Surface
        {
            [Tooltip("Name a FootstepSurface tag refers to.")]
            public string name = "Default";
            [Tooltip("Lower-case parts of material, texture, terrain layer, physic material or object names that mean this surface.")]
            public string[] keywords = new string[0];
            [Tooltip("Played one at random per step, never the same one twice in a row.")]
            public AudioClip[] clips = new AudioClip[0];
            [Tooltip("Optional. Steps at running speed; empty = the walking clips.")]
            public AudioClip[] runClips = new AudioClip[0];
            [Tooltip("Optional. Landing after a jump or fall; empty = the walking clips.")]
            public AudioClip[] landClips = new AudioClip[0];
            [Tooltip("Optional. A soft scuff when the player comes to a stop; empty = none.")]
            public AudioClip[] scuffClips = new AudioClip[0];
            [Range(0f, 2f)] public float volume = 1f;
            [Tooltip("Random pitch range per step.")]
            public Vector2 pitch = new Vector2(0.93f, 1.07f);
            [Tooltip("Colour of the dust puff; alpha is its opacity.")]
            public Color dustColor = new Color(0.78f, 0.72f, 0.62f, 0.45f);
            [Tooltip("Dust particles per step at full speed; 0 = none (water, carpet).")]
            [Range(0, 30)] public int dustCount = 5;

            [NonSerialized] private AudioClip _last;

            /// <summary>A random clip, not the one played last; null when the surface has none.</summary>
            public AudioClip PickClip() => Pick(clips);

            /// <summary>The same for a run or a landing: that list's clips, or the walking ones when it is empty.</summary>
            public AudioClip PickClip(bool running, bool landing)
            {
                AudioClip[] own = landing ? landClips : running ? runClips : null;
                return Pick(own != null && own.Length > 0 ? own : clips);
            }

            /// <summary>A scuff for coming to a stop; null when the surface has none.</summary>
            public AudioClip PickScuff() => Pick(scuffClips);

            private AudioClip Pick(AudioClip[] from)
            {
                if (from == null || from.Length == 0) return null;
                int i = UnityEngine.Random.Range(0, from.Length);
                if (from.Length > 1 && from[i] == _last) i = (i + 1 + UnityEngine.Random.Range(0, from.Length - 1)) % from.Length;
                return _last = from[i];
            }

            public bool Matches(string text)
            {
                if (string.IsNullOrEmpty(text) || keywords == null) return false;
                foreach (string k in keywords)
                    if (!string.IsNullOrEmpty(k) && text.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0) return true;
                return false;
            }
        }

        [Tooltip("Matched top to bottom; the first one is the default.")]
        public Surface[] surfaces = { new Surface() };

        private readonly Dictionary<(Collider, int), Surface> _cache = new Dictionary<(Collider, int), Surface>();

        public Surface Default => surfaces != null && surfaces.Length > 0 ? surfaces[0] : null;

        /// <summary>The surface with this name, or null.</summary>
        public Surface Find(string surfaceName)
        {
            if (surfaces == null) return null;
            foreach (Surface s in surfaces)
                if (string.Equals(s.name, surfaceName, StringComparison.OrdinalIgnoreCase)) return s;
            return null;
        }

        /// <summary>The surface under a ground hit (see the class summary for the order); the default for no hit.</summary>
        public Surface Resolve(RaycastHit hit)
        {
            Collider collider = hit.collider;
            if (collider == null) return Default;

            if (collider is TerrainCollider terrainCollider)
                return Match(TerrainLayerName(terrainCollider, hit.point)) ?? Default;

            int subMesh = SubMeshOf(collider, hit.triangleIndex);
            var key = (collider, subMesh);
            if (_cache.TryGetValue(key, out Surface cached)) return cached;

            Surface found = null;
            FootstepSurface tag = collider.GetComponentInParent<FootstepSurface>();
            if (tag != null) found = Find(tag.Surface);

            if (found == null)
            {
                Renderer renderer = collider.GetComponent<Renderer>();
                if (renderer == null) renderer = collider.GetComponentInParent<Renderer>();
                if (renderer != null)
                {
                    Material[] materials = renderer.sharedMaterials;
                    Material material = materials.Length > 0 ? materials[Mathf.Clamp(subMesh, 0, materials.Length - 1)] : null;
                    if (material != null)
                        found = Match(material.name)
                                ?? (material.HasProperty("_MainTex") || material.HasProperty("_BaseMap") ? Match(material.mainTexture != null ? material.mainTexture.name : null) : null);
                }
            }
            if (found == null && collider.sharedMaterial != null) found = Match(collider.sharedMaterial.name);
            if (found == null) found = Match(collider.gameObject.name);
            if (found == null) found = Default;

            _cache[key] = found;
            return found;
        }

        private Surface Match(string text)
        {
            if (string.IsNullOrEmpty(text) || surfaces == null) return null;
            foreach (Surface s in surfaces)
                if (s.Matches(text)) return s;
            return null;
        }

        /// <summary>Which sub-mesh of a mesh collider's mesh a hit triangle belongs to; 0 for anything else.</summary>
        private static int SubMeshOf(Collider collider, int triangle)
        {
            if (triangle < 0 || !(collider is MeshCollider meshCollider) || meshCollider.sharedMesh == null) return 0;
            Mesh mesh = meshCollider.sharedMesh;
            int index = triangle * 3;
            for (int i = 0; i < mesh.subMeshCount; i++)
            {
                UnityEngine.Rendering.SubMeshDescriptor sm = mesh.GetSubMesh(i);
                if (sm.topology == MeshTopology.Triangles && index >= sm.indexStart && index < sm.indexStart + sm.indexCount) return i;
            }
            return 0;
        }

        private static string TerrainLayerName(TerrainCollider collider, Vector3 point)
        {
            TerrainData data = collider.terrainData;
            if (data == null || data.alphamapLayers == 0) return null;
            Vector3 local = point - collider.transform.position;
            int x = Mathf.Clamp(Mathf.FloorToInt(local.x / data.size.x * data.alphamapWidth), 0, data.alphamapWidth - 1);
            int z = Mathf.Clamp(Mathf.FloorToInt(local.z / data.size.z * data.alphamapHeight), 0, data.alphamapHeight - 1);
            float[,,] weights = data.GetAlphamaps(x, z, 1, 1);
            int best = 0;
            for (int i = 1; i < data.alphamapLayers; i++)
                if (weights[0, 0, i] > weights[0, 0, best]) best = i;
            TerrainLayer layer = data.terrainLayers[best];
            if (layer == null) return null;
            return layer.diffuseTexture != null ? layer.name + " " + layer.diffuseTexture.name : layer.name;
        }

        private void OnValidate() => _cache.Clear();
    }
}
