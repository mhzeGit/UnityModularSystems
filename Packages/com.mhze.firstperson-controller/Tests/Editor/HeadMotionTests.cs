using NUnit.Framework;
using UnityEngine;

namespace MHZE.FirstPersonController.Tests
{
    /// <summary>The head motion without a scene: what it does to the eyes while walking, against a wall, stopping and taken.</summary>
    public class HeadMotionTests
    {
        private FPCHeadMotionProfile _profile;

        [SetUp]
        public void SetUp() => _profile = ScriptableObject.CreateInstance<FPCHeadMotionProfile>();

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_profile);

        // Runs it for some seconds; returns the lowest and highest the eyes went.
        private static Vector2 Run(FPCHeadMotion motion, float seconds, float speed, int fps = 60, bool free = true, bool grounded = true)
        {
            var range = new Vector2(float.MaxValue, float.MinValue);
            for (int i = 0; i < seconds * fps; i++)
            {
                motion.Update(1f / fps, speed / fps, grounded, 0f, free);
                range = new Vector2(Mathf.Min(range.x, motion.Offset.y), Mathf.Max(range.y, motion.Offset.y));
            }
            return range;
        }

        [Test]
        public void WalkingDipsAndRunningDipsDeeper()
        {
            var motion = new FPCHeadMotion(_profile);
            Run(motion, 2f, 4.5f);
            Vector2 walk = Run(motion, 2f, 4.5f);
            Run(motion, 1f, 7.5f);
            Vector2 run = Run(motion, 2f, 7.5f);
            Assert.That(walk.y - walk.x, Is.InRange(0.02f, 0.035f));
            Assert.That(run.y - run.x, Is.GreaterThan((walk.y - walk.x) * 1.4f));
        }

        [Test]
        public void StandingOnlyBreathes()
        {
            Vector2 range = Run(new FPCHeadMotion(_profile), 12f, 0f);
            Assert.That(range.x, Is.GreaterThanOrEqualTo(-1e-5f));
            Assert.That(range.y, Is.InRange(0.002f, 0.006f));
        }

        [Test]
        public void SameSizeAtEveryFrameRate()
        {
            float[] sizes = new float[2];
            for (int i = 0; i < 2; i++)
            {
                var motion = new FPCHeadMotion(_profile);
                Run(motion, 2f, 4.5f, i == 0 ? 30 : 144);
                Vector2 range = Run(motion, 3f, 4.5f, i == 0 ? 30 : 144);
                sizes[i] = range.y - range.x;
            }
            Assert.That(sizes[0], Is.EqualTo(sizes[1]).Within(0.002f));
        }

        [Test]
        public void FadesWhenTheGameTakesTheView()
        {
            var motion = new FPCHeadMotion(_profile);
            Run(motion, 3f, 7.5f);
            Run(motion, 0.6f, 7.5f, 60, free: false);
            Assert.That(motion.Offset.magnitude, Is.LessThan(0.001f));
            Assert.That(Mathf.Abs(motion.Roll), Is.LessThan(0.02f));
        }

        [Test]
        public void NoStepsInTheAir()
        {
            _profile.breathHeight = Vector2.zero;
            var motion = new FPCHeadMotion(_profile);
            Run(motion, 3f, 4.5f);
            Run(motion, 0.5f, 4.5f, 60, grounded: false);
            Assert.That(motion.Offset.magnitude, Is.LessThan(0.001f));
        }

        [Test]
        public void DipsArePulledOntoTheFootfalls()
        {
            var motion = new FPCHeadMotion(_profile);
            float walked = 0f, dip = 0f;
            for (int i = 0; i < 60 * 6; i++)
            {
                motion.Update(1f / 60f, 4.5f / 60f, true, 0f, true);
                walked += 4.5f / 60f;
                if (walked < 2.035f) continue; // every second step of the body is this far: one for each dip
                walked -= 2.035f;
                motion.FootLanded();
                dip = Mathf.Repeat(motion.Stride * 2f + 0.5f, 1f) - 0.5f;
            }
            Assert.That(Mathf.Abs(dip), Is.LessThan(0.06f));
        }

        [Test]
        public void StrengthZeroIsStill()
        {
            var motion = new FPCHeadMotion(_profile) { Strength = 0f };
            Vector2 range = Run(motion, 3f, 7.5f);
            Assert.That(range, Is.EqualTo(Vector2.zero));
            Assert.That(motion.Roll, Is.Zero);
        }
    }
}
