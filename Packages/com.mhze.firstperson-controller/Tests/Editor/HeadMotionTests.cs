using NUnit.Framework;
using UnityEngine;

namespace MHZE.FirstPersonController.Tests
{
    /// <summary>The head motion without a scene: what it does to the eyes while walking, landing, standing, stopping and taken.</summary>
    public class HeadMotionTests
    {
        private FPCHeadMotionProfile _profile;

        [SetUp]
        public void SetUp() => _profile = ScriptableObject.CreateInstance<FPCHeadMotionProfile>();

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_profile);

        private struct Seen { public float low, high, turned, jump; }

        // Runs it for some seconds straight ahead, with feet that land every `interval` seconds when that is above 0.
        private static Seen Run(FPCHeadMotion motion, float seconds, float speed, int fps = 60, bool free = true, bool grounded = true, float interval = 0f)
        {
            var seen = new Seen { low = float.MaxValue, high = float.MinValue };
            float next = interval;
            bool left = true;
            Vector3 before = motion.Offset;
            for (int i = 0; i < seconds * fps; i++)
            {
                float dt = 1f / fps;
                motion.Update(dt, new Vector3(0f, 0f, speed * dt), 0f, Quaternion.identity, grounded, 0f, free);
                if (interval > 0f)
                {
                    next -= dt;
                    if (next <= 0f)
                    {
                        motion.FootLanded(left);
                        left = !left;
                        next += interval;
                    }
                    motion.FootComing(left, next, interval);
                }
                seen.low = Mathf.Min(seen.low, motion.Offset.y);
                seen.high = Mathf.Max(seen.high, motion.Offset.y);
                seen.turned = Mathf.Max(seen.turned, motion.Turn.magnitude);
                seen.jump = Mathf.Max(seen.jump, (motion.Offset - before).magnitude * fps);
                before = motion.Offset;
            }
            return seen;
        }

        [Test]
        public void RunningIsHeavierThanWalkingInEveryVersion()
        {
            for (int v = 0; v < _profile.versions.Length; v++)
            {
                _profile.version = v;
                var motion = new FPCHeadMotion(_profile);
                Run(motion, 1.5f, 4.5f);
                Seen walk = Run(motion, 3f, 4.5f);
                Run(motion, 1f, 7.5f);
                Seen run = Run(motion, 3f, 7.5f);
                Assert.That(walk.high - walk.low, Is.InRange(0.03f, 0.12f), _profile.versions[v].name);
                Assert.That(run.high - run.low, Is.InRange((walk.high - walk.low) * 1.3f, 0.21f), _profile.versions[v].name);
            }
        }

        [Test]
        public void EveryFootfallIsAHardStop()
        {
            // The fastest way down comes at the landing, and it is faster than any way up.
            _profile.unevenness = 0f;
            var motion = new FPCHeadMotion(_profile);
            Run(motion, 2f, 7.5f, 120, interval: 0.29f);
            float sinceLanding = 0.29f, down = 0f, up = 0f, downAt = 0f, before = motion.Offset.y;
            bool left = true;
            motion.FootLanded(left);
            for (int i = 0; i < 240; i++)
            {
                sinceLanding = i == 0 ? 0f : sinceLanding + 1f / 120f;
                if (sinceLanding >= 0.29f)
                {
                    left = !left;
                    motion.FootLanded(left);
                    sinceLanding -= 0.29f;
                }
                motion.FootComing(!left, 0.29f - sinceLanding, 0.29f);
                motion.Update(1f / 120f, new Vector3(0f, 0f, 7.5f / 120f), 0f, Quaternion.identity, true, 0f, true);
                float speed = (motion.Offset.y - before) * 120f;
                before = motion.Offset.y;
                if (i < 60) continue; // in step by then
                if (-speed > down) { down = -speed; downAt = sinceLanding; }
                up = Mathf.Max(up, speed);
            }
            Assert.That(downAt, Is.LessThan(0.05f));
            Assert.That(down, Is.GreaterThan(up));
        }

        [Test]
        public void TheStrideMeetsTheFeet()
        {
            var motion = new FPCHeadMotion(_profile);
            Run(motion, 3f, 4.5f, interval: 0.4f);
            bool left = true;
            float next = 0.4f;
            for (int i = 0; i < 240; i++)
            {
                motion.FootComing(left, next, 0.4f);
                motion.Update(1f / 60f, new Vector3(0f, 0f, 4.5f / 60f), 0f, Quaternion.identity, true, 0f, true);
                next -= 1f / 60f;
                if (next > 0f) continue;
                float off = Mathf.Repeat(motion.Stride - (left ? 0f : 0.5f) + 0.5f, 1f) - 0.5f;
                if (i > 60) Assert.That(Mathf.Abs(off), Is.LessThan(0.04f));
                motion.FootLanded(left);
                left = !left;
                next += 0.4f;
            }
        }

        [Test]
        public void NoTwoStepsAlike()
        {
            var motion = new FPCHeadMotion(_profile);
            Run(motion, 2f, 4.5f, interval: 0.4f);
            float least = float.MaxValue, most = 0f;
            for (int step = 0; step < 12; step++)
            {
                Seen seen = Run(motion, 0.4f, 4.5f);
                least = Mathf.Min(least, seen.high - seen.low);
                most = Mathf.Max(most, seen.high - seen.low);
            }
            Assert.That(most, Is.GreaterThan(least * 1.08f));
        }

        [Test]
        public void StandingOnlyBreathesAndShifts()
        {
            Seen seen = Run(new FPCHeadMotion(_profile), 12f, 0f);
            Assert.That(seen.high, Is.InRange(0.003f, 0.008f));
            Assert.That(seen.low, Is.GreaterThanOrEqualTo(-1e-4f));
            Assert.That(seen.turned, Is.LessThan(0.5f));
        }

        [Test]
        public void StoppingRocksForwardAndComesToRest()
        {
            var motion = new FPCHeadMotion(_profile);
            Run(motion, 3f, 7.5f);
            float ahead = 0f, back = 0f;
            for (int i = 0; i < 60; i++)
            {
                motion.Update(1f / 60f, Vector3.zero, 0f, Quaternion.identity, true, 0f, true);
                if (i > 3) ahead = Mathf.Max(ahead, motion.Offset.z);
                back = Mathf.Min(back, motion.Offset.z);
            }
            Assert.That(ahead, Is.GreaterThan(0.015f));
            Assert.That(back, Is.LessThan(-0.003f));
            Run(motion, 0.5f, 0f);
            Assert.That(Mathf.Abs(motion.Offset.z), Is.LessThan(0.002f));
        }

        [Test]
        public void SameSizeAtEveryFrameRate()
        {
            _profile.unevenness = 0f;
            foreach (FPCHeadMotionVersion v in _profile.versions) v.variation = 0f;
            float[] sizes = new float[2];
            for (int i = 0; i < 2; i++)
            {
                var motion = new FPCHeadMotion(_profile);
                Run(motion, 2f, 4.5f, i == 0 ? 30 : 144);
                Seen seen = Run(motion, 3f, 4.5f, i == 0 ? 30 : 144);
                sizes[i] = seen.high - seen.low;
            }
            Assert.That(sizes[0], Is.EqualTo(sizes[1]).Within(0.012f));
        }

        [Test]
        public void FadesWithoutAJumpWhenTheGameTakesTheView()
        {
            _profile.breathHeight = _profile.breathNod = _profile.shiftSize = Vector2.zero;
            var motion = new FPCHeadMotion(_profile);
            Run(motion, 3f, 7.5f);
            Seen seen = Run(motion, 0.7f, 7.5f, free: false);
            Assert.That(seen.jump, Is.LessThan(3f)); // metres a second
            Assert.That(motion.Offset.magnitude, Is.LessThan(0.002f));
            Assert.That(motion.Turn.magnitude, Is.LessThan(0.05f));
        }

        [Test]
        public void NoStepsInTheAir()
        {
            _profile.breathHeight = _profile.breathNod = _profile.shiftSize = Vector2.zero;
            var motion = new FPCHeadMotion(_profile);
            Run(motion, 3f, 4.5f);
            Run(motion, 0.6f, 4.5f, grounded: false);
            Assert.That(motion.Offset.magnitude, Is.LessThan(0.002f));
        }

        [Test]
        public void StrengthZeroIsStill()
        {
            var motion = new FPCHeadMotion(_profile) { Strength = 0f };
            Seen seen = Run(motion, 3f, 7.5f, interval: 0.29f);
            Assert.That(seen.high, Is.Zero);
            Assert.That(seen.low, Is.Zero);
            Assert.That(seen.turned, Is.Zero);
        }
    }
}
