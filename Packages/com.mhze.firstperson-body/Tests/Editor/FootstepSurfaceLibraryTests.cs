using NUnit.Framework;
using UnityEngine;

namespace MHZE.FirstPersonBody.Tests
{
    public class FootstepSurfaceLibraryTests
    {
        private FootstepSurfaceLibrary _library;
        private GameObject _floor;

        [SetUp]
        public void SetUp()
        {
            _library = ScriptableObject.CreateInstance<FootstepSurfaceLibrary>();
            _library.surfaces = new[]
            {
                new FootstepSurfaceLibrary.Surface { name = "Default" },
                new FootstepSurfaceLibrary.Surface { name = "Carpet", keywords = new[] { "carpet", "rug" } },
                new FootstepSurfaceLibrary.Surface { name = "Wood", keywords = new[] { "wood", "plank" } },
            };
            _floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _floor.transform.position = new Vector3(0f, -0.5f, 0f);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_floor);
            Object.DestroyImmediate(_library);
        }

        private FootstepSurfaceLibrary.Surface ResolveUnderOrigin()
        {
            Physics.SyncTransforms();
            Assert.IsTrue(Physics.Raycast(Vector3.up, Vector3.down, out RaycastHit hit, 5f));
            return _library.Resolve(hit);
        }

        private void SetMaterial(string name)
        {
            var renderer = _floor.GetComponent<Renderer>();
            renderer.sharedMaterial = new Material(renderer.sharedMaterial) { name = name };
        }

        [Test]
        public void MaterialNameKeywordPicksTheFirstMatchingSurface()
        {
            SetMaterial("M_WoodRug"); // carpet is listed before wood
            Assert.AreEqual("Carpet", ResolveUnderOrigin().name);
        }

        [Test]
        public void TagOverridesTheMaterial()
        {
            SetMaterial("M_Carpet");
            _floor.AddComponent<FootstepSurface>().Surface = "Wood";
            Assert.AreEqual("Wood", ResolveUnderOrigin().name);
        }

        [Test]
        public void UnknownSurfaceAndNoHitGiveTheDefault()
        {
            SetMaterial("M_Unknown");
            Assert.AreEqual("Default", ResolveUnderOrigin().name);
            Assert.AreEqual("Default", _library.Resolve(default).name);
        }

        [Test]
        public void PickClipNeverRepeatsTheLastClip()
        {
            var a = AudioClip.Create("a", 10, 1, 44100, false);
            var b = AudioClip.Create("b", 10, 1, 44100, false);
            var surface = new FootstepSurfaceLibrary.Surface { clips = new[] { a, b } };
            AudioClip last = surface.PickClip();
            for (int i = 0; i < 20; i++)
            {
                AudioClip next = surface.PickClip();
                Assert.AreNotSame(last, next);
                last = next;
            }
        }
    }
}
