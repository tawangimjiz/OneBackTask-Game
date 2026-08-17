using System;
using NUnit.Framework;
using OneBack.Core;

namespace OneBack.Core.Tests
{
    /// <summary>
    /// The wall-clock half of spec 9.3's "tab backgrounded mid-trial". It is pure arithmetic on an
    /// injected clock, which is the entire point: the browser half of that mechanism lives in a
    /// .jslib behind #if UNITY_WEBGL and therefore is not even compiled in this project, so this is
    /// the only part of blur detection that can be proven at all here.
    /// </summary>
    public class WallClockGapDetectorTests
    {
        /// <summary>A hand-cranked monotonic clock, in milliseconds.</summary>
        private sealed class FakeClock
        {
            public double NowMs;
            public double Read() => NowMs;
        }

        private static WallClockGapDetector With(FakeClock clock, double thresholdMs = 1000d) =>
            new WallClockGapDetector(clock.Read, thresholdMs);

        [Test]
        public void AThresholdOfZeroOrLessIsRefused()
        {
            var clock = new FakeClock();
            Assert.Throws<ArgumentOutOfRangeException>(() => With(clock, 0d));
            Assert.Throws<ArgumentOutOfRangeException>(() => With(clock, -1d));
            Assert.Throws<ArgumentOutOfRangeException>(() => With(clock, double.NaN));
        }

        [Test]
        public void ANewDetectorHasSeenNothing()
        {
            var d = With(new FakeClock());
            Assert.IsFalse(d.GapObserved);
            Assert.AreEqual(0, d.GapCount);
            Assert.AreEqual(-1d, d.LastGapMs);
        }

        [Test]
        public void NormalFrameToFrameDeltasAreNotAGap()
        {
            var clock = new FakeClock();
            var d = With(clock);

            for (int frame = 0; frame < 300; frame++)
            {
                clock.NowMs += 16.7d;
                Assert.IsFalse(d.Tick(), "frame " + frame);
            }

            Assert.IsFalse(d.GapObserved);
            Assert.AreEqual(0, d.GapCount);
        }

        /// <summary>
        /// The load-bearing case. While the tab is hidden the browser stops requestAnimationFrame,
        /// so Unity's player loop does not run - but the clock does. The first tick after the loop
        /// resumes therefore sees the whole absence in one delta.
        /// </summary>
        [Test]
        public void AJumpLargerThanTheThresholdIsReportedOnTheTickThatObservesIt()
        {
            var clock = new FakeClock();
            var d = With(clock, 1000d);

            clock.NowMs += 16.7d;
            Assert.IsFalse(d.Tick());

            clock.NowMs += 8_400d;      // tab was away for 8.4 s
            Assert.IsTrue(d.Tick());

            Assert.IsTrue(d.GapObserved);
            Assert.AreEqual(1, d.GapCount);
            Assert.AreEqual(8_400d, d.LastGapMs, 0.001d);
        }

        /// <summary>
        /// The gap is reported by exactly one tick, not by every tick after it. A detector that kept
        /// returning true would invalidate every remaining trial in the session off one blur.
        /// </summary>
        [Test]
        public void TheGapIsReportedOnceEvenThoughTheLatchStaysSet()
        {
            var clock = new FakeClock();
            var d = With(clock);

            clock.NowMs += 5_000d;
            Assert.IsTrue(d.Tick());

            for (int i = 0; i < 10; i++)
            {
                clock.NowMs += 16.7d;
                Assert.IsFalse(d.Tick(), "tick " + i);
            }

            Assert.AreEqual(1, d.GapCount);
            Assert.IsTrue(d.GapObserved, "the latch must survive until somebody consumes it");
        }

        [Test]
        public void ConsumeGapReturnsTheLatchOnceAndThenClearsIt()
        {
            var clock = new FakeClock();
            var d = With(clock);

            clock.NowMs += 5_000d;
            d.Tick();

            Assert.IsTrue(d.ConsumeGap());
            Assert.IsFalse(d.ConsumeGap());
            Assert.IsFalse(d.GapObserved);
        }

        /// <summary>
        /// Strictly greater than the threshold. At exactly the threshold the evidence is
        /// indistinguishable from a slow frame, and this detector's action is to throw away a trial,
        /// so the boundary is set where a false positive costs data rather than fabricates it.
        /// </summary>
        [Test]
        public void ExactlyTheThresholdIsNotAGap()
        {
            var clock = new FakeClock();
            var d = With(clock, 1000d);

            clock.NowMs += 1000d;
            Assert.IsFalse(d.Tick());

            clock.NowMs += 1000.001d;
            Assert.IsTrue(d.Tick());
        }

        /// <summary>
        /// Reset re-stamps the baseline from the clock, so a deliberate pause (the clinician reading
        /// the instructions aloud, a Task 15 pause) is not charged to the trial that follows it.
        /// </summary>
        [Test]
        public void ResetRebaselinesSoAKnownPauseIsNotMisreadAsABlur()
        {
            var clock = new FakeClock();
            var d = With(clock);

            clock.NowMs += 30_000d;
            d.Reset();

            clock.NowMs += 16.7d;
            Assert.IsFalse(d.Tick());
            Assert.IsFalse(d.GapObserved);
            Assert.AreEqual(0, d.GapCount);
        }

        [Test]
        public void ResetAlsoClearsAnUnconsumedLatch()
        {
            var clock = new FakeClock();
            var d = With(clock);

            clock.NowMs += 5_000d;
            d.Tick();
            Assert.IsTrue(d.GapObserved);

            d.Reset();
            Assert.IsFalse(d.GapObserved);
            Assert.AreEqual(0, d.GapCount);
            Assert.AreEqual(-1d, d.LastGapMs);
        }

        /// <summary>
        /// The constructor must stamp the baseline immediately. If it left the baseline at zero, the
        /// first Tick would compare against 0 and report the process's whole uptime as a blur -
        /// which would invalidate the first trial of every session.
        /// </summary>
        [Test]
        public void TheBaselineIsStampedAtConstructionNotAtTheFirstTick()
        {
            var clock = new FakeClock { NowMs = 900_000d };
            var d = With(clock);

            clock.NowMs += 16.7d;
            Assert.IsFalse(d.Tick());
        }

        [Test]
        public void AClockThatDoesNotMoveIsNotAGap()
        {
            var clock = new FakeClock { NowMs = 42d };
            var d = With(clock);

            for (int i = 0; i < 5; i++) Assert.IsFalse(d.Tick());
        }

        /// <summary>
        /// A backwards step is a broken clock, not a blur. Reporting it as one would invalidate a
        /// trial on the strength of a negative duration.
        /// </summary>
        [Test]
        public void ABackwardsClockIsNotReportedAsAGap()
        {
            var clock = new FakeClock { NowMs = 10_000d };
            var d = With(clock);

            clock.NowMs = 1_000d;
            Assert.IsFalse(d.Tick());
            Assert.IsFalse(d.GapObserved);
        }

        [Test]
        public void TwoSeparateGapsAreCountedSeparately()
        {
            var clock = new FakeClock();
            var d = With(clock);

            clock.NowMs += 4_000d;
            Assert.IsTrue(d.Tick());
            d.ConsumeGap();

            clock.NowMs += 16.7d;
            Assert.IsFalse(d.Tick());

            clock.NowMs += 7_000d;
            Assert.IsTrue(d.Tick());

            Assert.AreEqual(2, d.GapCount);
            Assert.AreEqual(7_000d, d.LastGapMs, 0.001d);
        }

        [Test]
        public void TheThresholdIsReadableSoCallersCanExplainWhatTheyRejected()
        {
            Assert.AreEqual(1234d, With(new FakeClock(), 1234d).ThresholdMs);
            Assert.AreEqual(WallClockGapDetector.DefaultThresholdMs,
                            new WallClockGapDetector().ThresholdMs);
        }

        /// <summary>
        /// The default clock source is exercised through the detector rather than read directly, and
        /// what is asserted is its UNIT: a 60 ms real wait must be reported as roughly 60, not 0.06
        /// and not 4. A source reading seconds would make the 1000 ms default threshold a 1000
        /// SECOND threshold and blur detection would never fire once; a frame counter would report
        /// single digits. Neither is visible to a test that only checks "it changed".
        /// </summary>
        [Test]
        public void TheDefaultClockSourceMeasuresRealMilliseconds()
        {
            var d = new WallClockGapDetector(null, 20d);

            var spin = System.Diagnostics.Stopwatch.StartNew();
            while (spin.Elapsed.TotalMilliseconds < 60d) { }

            Assert.IsTrue(d.Tick(), "a 60 ms wait was not seen as more than a 20 ms threshold");
            Assert.GreaterOrEqual(d.LastGapMs, 40d);
            Assert.LessOrEqual(d.LastGapMs, 5_000d);
        }

        /// <summary>
        /// The default source must not drift backwards under repeated reads - a negative delta is
        /// silently discarded by Tick, so a non-monotonic source would quietly stop detecting.
        /// </summary>
        [Test]
        public void TheDefaultClockSourceNeverGoesBackwardsAcrossManyTicks()
        {
            var d = new WallClockGapDetector(null, 0.000001d);

            int forwardTicks = 0;
            for (int i = 0; i < 2_000; i++)
            {
                if (d.Tick()) forwardTicks++;
                d.ConsumeGap();
            }

            Assert.Greater(forwardTicks, 0,
                "with a sub-microsecond threshold at least some ticks must have observed forward " +
                "motion; none did, so the default source is not a running clock");
        }

        [Test]
        public void ANullClockSourceFallsBackToTheDefaultInsteadOfThrowingLater()
        {
            var d = new WallClockGapDetector(null, 500d);
            Assert.DoesNotThrow(() => d.Tick());
            Assert.AreEqual(500d, d.ThresholdMs);
        }
    }
}
