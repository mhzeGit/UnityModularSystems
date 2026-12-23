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
        public void WithoutTheCushionEveryFootfallIsAHardStop()
        {
            // The fastest way down comes at the landing, and it is faster than any way up.
            _profile.unevenness = _profile.landingSoftness = 0f;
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

        // How far the head goes and how suddenly it does so (metres, metres a second squared, degrees of nod and of tilt), running.
        private static void Measure(FPCHeadMotion motion, out float size, out float sudden, out float nod, out float tilt)
        {
            const float Dt = 1f / 120f;
            Run(motion, 2f, 7.5f, 120, interval: 0.29f);
            float low = float.MaxValue, high = float.MinValue, nodLow = float.MaxValue, nodHigh = float.MinValue, next = 0.29f, before = motion.Offset.y, speed = 0f;
            bool left = true;
            sudden = tilt = 0f;
            for (int i = 0; i < 360; i++)
            {
                next -= Dt;
                if (next <= 0f)
                {
                    motion.FootLanded(left);
                    left = !left;
                    next += 0.29f;
                }
                motion.FootComing(left, next, 0.29f);
                motion.Update(Dt, new Vector3(0f, 0f, 7.5f * Dt), 0f, Quaternion.identity, true, 0f, true);
                float now = (motion.Offset.y - before) / Dt;
                if (i > 60) sudden = Mathf.Max(sudden, Mathf.Abs(now - speed) / Dt);
                speed = now;
                before = motion.Offset.y;
                if (i <= 60) continue;
                low = Mathf.Min(low, before);
                high = Mathf.Max(high, before);
                nodLow = Mathf.Min(nodLow, motion.Turn.x);
                nodHigh = Mathf.Max(nodHigh, motion.Turn.x);
                tilt = Mathf.Max(tilt, Mathf.Abs(motion.Turn.z));
            }
            size = high - low;
            nod = nodHigh - nodLow;
        }

        [Test]
        public void TheCushionTakesTheHardStopAndLeavesTheSize()
        {
            _profile.unevenness = 0f;
            for (int v = 0; v < _profile.versions.Length; v++)
            {
                _profile.version = v;
                float usual = _profile.landingSoftness;
                _profile.landingSoftness = 0f;
                Measure(new FPCHeadMotion(_profile), out float hardSize, out float hard, out float hardNod, out _);
                _profile.landingSoftness = usual;
                Measure(new FPCHeadMotion(_profile), out float size, out float soft, out float nod, out _);
                _profile.landingSoftness = 1f;
                Measure(new FPCHeadMotion(_profile), out float softestSize, out float softest, out _, out _);
                _profile.landingSoftness = usual;
                string name = _profile.versions[v].name;
                Assert.That(size, Is.InRange(hardSize * 0.85f, hardSize * 1.3f), name);
                Assert.That(softestSize, Is.InRange(hardSize * 0.8f, hardSize * 1.4f), name);
                Assert.That(nod, Is.InRange(hardNod * 0.6f, hardNod * 1.7f), name);
                Assert.That(soft, Is.LessThan(hard * 0.65f), name);
                Assert.That(softest, Is.LessThan(hard * 0.7f), name);
            }
        }

        [Test]
        public void RollIsItsOwn()
        {
            _profile.roll = 1f;
            Measure(new FPCHeadMotion(_profile), out float size, out _, out float nod, out float tilt);
            _profile.roll = 0.25f;
            Measure(new FPCHeadMotion(_profile), out float lessSize, out _, out float lessNod, out float less);
            Assert.That(tilt, Is.GreaterThan(1f));
            Assert.That(less, Is.EqualTo(tilt * 0.25f).Within(1e-3f));
            Assert.That(lessSize, Is.EqualTo(size).Within(1e-5f));
            Assert.That(lessNod, Is.EqualTo(nod).Within(1e-3f));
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
        public void TheStrideNeverWaitsForAFoot([Values(30, 38, 60, 144)] int fps)
        {
            // Feet land on frames, a little sooner or later than they said: the stride goes on at its pace all the same.
            var motion = new FPCHeadMotion(_profile);
            Run(motion, 2f, 4.5f, fps, interval: 0.385f);
            float dt = 1f / fps, next = 0.385f, usual = 0.5f / 0.385f, slowest = float.MaxValue, fastest = 0f, before = motion.Stride;
            bool left = true;
            for (int i = 0; i < 4 * fps; i++)
            {
                motion.Update(dt, new Vector3(0f, 0f, 4.5f * dt), 0f, Quaternion.identity, true, 0f, true);
                next -= dt;
                if (next <= 0f)
                {
                    motion.FootLanded(left);
                    left = !left;
                    next += 0.385f;
                }
                motion.FootComing(left, next, 0.385f);
                float pace = Mathf.Repeat(motion.Stride - before + 0.5f, 1f) - 0.5f;
                before = motion.Stride;
                if (i < fps) continue;
                slowest = Mathf.Min(slowest, pace / dt);
                fastest = Mathf.Max(fastest, pace / dt);
            }
            Assert.That(slowest, Is.GreaterThan(usual * 0.85f));
            Assert.That(fastest, Is.LessThan(usual * 1.15f));
        }

        [Test]
        public void GoesOnFromWhereItWasAfterALongFrame()
        {
            var motion = new FPCHeadMotion(_profile);
            Run(motion, 3f, 7.5f);
            for (int hang = 0; hang < 12; hang++)
            {
                Vector3 before = motion.Offset, turn = motion.Turn;
                motion.Update(0.12f, new Vector3(0f, 0f, 7.5f * 0.12f), 0f, Quaternion.identity, true, 0f, true);
                Assert.That((motion.Offset - before).magnitude, Is.LessThan(0.05f));
                Assert.That((motion.Turn - turn).magnitude, Is.LessThan(2.5f));
                Run(motion, 0.21f, 7.5f);
            }
        }

        [Test]
        public void SteadyEyesKeepThePointTheyLookAt()
        {
            foreach (FPCHeadMotionVersion v in _profile.versions) v.steadyDistance = 5f;
            _profile.rotation = 0f;
            var motion = new FPCHeadMotion(_profile);
            Run(motion, 2.13f, 7.5f);
            for (int i = 0; i < 60; i++)
            {
                Run(motion, 1f / 60f, 7.5f);
                // Where the point 5 m ahead is, seen from the moved and turned eyes.
                Vector3 to = new Vector3(0f, 0f, 5f) - new Vector3(motion.Offset.x, motion.Offset.y, 0f);
                float up = Mathf.Atan2(to.y, 5f) * Mathf.Rad2Deg + motion.Turn.x, right = Mathf.Atan2(to.x, 5f) * Mathf.Rad2Deg - motion.Turn.y;
                Assert.That(Mathf.Abs(up), Is.LessThan(0.02f));
                Assert.That(Mathf.Abs(right), Is.LessThan(0.02f));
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
