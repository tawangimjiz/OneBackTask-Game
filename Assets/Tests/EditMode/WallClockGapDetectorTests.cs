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
        /// Strictly greater than the threshold: exactly the threshold KEEPS the trial. Note that this
        /// is the one boundary where the class's "biased toward discarding" framing does not hold -
        /// at equality it discards nothing. Exact equality between two doubles read off a clock is
        /// measure-zero, so this pins a definition rather than a behaviour anybody will meet; the
        /// class comment now says so instead of implying the bias is universal.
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

        // ------------------------------------------------- the SHIPPED default, pinned from outside

        /// <summary>
        /// The number that decides whether spec 9.3's only provable blur detector ever fires was
        /// guarded by nothing. Every test above passes its own threshold through the With() helper,
        /// the real-clock test passes 20, and the test directly above compares the constant to a
        /// default-constructed instance - which is true for any value the constant could hold.
        /// Changing DefaultThresholdMs from 1000 to 600000 (ten minutes) therefore left the entire
        /// suite green while switching blur detection off for every session.
        ///
        /// UPPER BOUND, and it comes from TierConfig rather than from this constant. A gap that begins
        /// inside a response window must be detected before that window closes, because a window that
        /// closes unnoticed is recorded as an omission the patient never had a chance at - the exact
        /// fabricated miss spec 9.3 exists to prevent. So the threshold has to be strictly smaller
        /// than the shortest response window any tier ships with.
        /// </summary>
        [Test]
        public void TheShippedDefaultIsSmallerThanTheShortestResponseWindowAnyTierUses()
        {
            for (int tier = 1; tier <= 3; tier++)
            {
                var config = TierConfig.ForTier(tier);

                Assert.Less(WallClockGapDetector.DefaultThresholdMs, config.ResponseTimeoutMs,
                    "tier " + tier + " gives the patient " + config.ResponseTimeoutMs +
                    " ms to answer, but the gap threshold is " +
                    WallClockGapDetector.DefaultThresholdMs + " ms. A blur that starts inside the " +
                    "response window would not be seen before the window closed and scored an " +
                    "omission the patient never had a chance at.");

                Assert.Less(WallClockGapDetector.DefaultThresholdMs, config.ProbeMs + config.BlankMs,
                    "tier " + tier + " shows the probe for " + config.ProbeMs + " ms after a " +
                    config.BlankMs + " ms blank, and the gap threshold is longer than both together, " +
                    "so a tab hidden across the whole probe would not register.");
            }
        }

        /// <summary>
        /// LOWER BOUND, from spec 5 rather than from this constant: "Browser frame-locked timing |
        /// RT resolution about 16ms". A threshold anywhere near frame time would report ordinary
        /// hitches - GC, a first-use shader compile, a texture upload on a tablet - as backgrounded
        /// tabs and throw away good trials. The safety factor is stated here rather than assumed, so
        /// somebody lowering the constant has to argue with a number instead of with a comment.
        /// </summary>
        [Test]
        public void TheShippedDefaultIsManyFramesAboveTheBrowsersFrameTime()
        {
            const double browserFrameMs = 16.7d;     // spec 5: RT resolution is frame-locked, ~16 ms
            const int safetyFactorInFrames = 20;     // a 20-frame stall is not a hitch, it is a stop

            Assert.GreaterOrEqual(WallClockGapDetector.DefaultThresholdMs,
                browserFrameMs * safetyFactorInFrames,
                "the gap threshold is " + WallClockGapDetector.DefaultThresholdMs + " ms, which is " +
                "less than " + safetyFactorInFrames + " frames at the " + browserFrameMs +
                " ms frame time spec 5 states. At that setting ordinary frame hitches would be " +
                "reported as backgrounded tabs and good trials would be discarded.");
        }

        /// <summary>
        /// The shipped default exercised as BEHAVIOUR, through the parameterless-threshold
        /// constructor, with two numbers that owe nothing to the constant: a 100 ms hitch is a bad
        /// frame and must be kept, a 3 s absence is a person looking at a notification and must be
        /// caught. Any default that fails to separate those two is not usable, whichever direction it
        /// was moved in.
        /// </summary>
        [Test]
        public void TheShippedDefaultKeepsAHundredMillisecondHitchAndCatchesAThreeSecondAbsence()
        {
            var clock = new FakeClock();
            var d = new WallClockGapDetector(clock.Read);   // no threshold argument: the SHIPPED one

            clock.NowMs += 100d;
            Assert.IsFalse(d.Tick(),
                "a 100 ms frame hitch was reported as a backgrounded tab by the shipped default " +
                "threshold of " + d.ThresholdMs + " ms, so real trials would be thrown away.");

            clock.NowMs += 3_000d;
            Assert.IsTrue(d.Tick(),
                "a 3 s absence was NOT reported by the shipped default threshold of " +
                d.ThresholdMs + " ms. Spec 9.3's tab-backgrounded case would go undetected and the " +
                "trial would be recorded as a miss the patient never had a chance at.");

            Assert.AreEqual(1, d.GapCount);
            Assert.AreEqual(3_000d, d.LastGapMs, 0.001d);
        }

        // ------------------------------------------------- the tick cadence contract

        /// <summary>
        /// The integration error Task 15 is most likely to make. Every other test in this fixture
        /// drives Tick() in a tight loop, so nothing here could tell "the player loop stopped" from
        /// "the caller stopped calling" - and a caller that ticks once per TRIAL sees a gap on every
        /// trial, invalidates all 20, flips spec 9.4's data_quality at >25% unusable and leaves the
        /// session worth nothing. That is twenty times the cost the class comment used to claim.
        /// </summary>
        [Test]
        public void TickingOncePerTrialInsteadOfOncePerFrameIsVisible()
        {
            var clock = new FakeClock();
            var d = new WallClockGapDetector(clock.Read);

            // Twenty scored trials, polled once each. Each trial is longer than the threshold.
            for (int trial = 0; trial < 20; trial++)
            {
                clock.NowMs += 6_000d;
                d.Tick();
                d.ConsumeGap();
            }

            Assert.AreEqual(20, d.GapCount);
            Assert.AreEqual(20L, d.TickCount);
            Assert.IsTrue(d.CadenceLooksWrong,
                "twenty ticks reported twenty gaps and the detector still called that a plausible " +
                "session. Nothing then tells anybody why every trial was thrown away.");
            StringAssert.Contains("CADENCE LOOKS WRONG", d.Diagnostics);
            StringAssert.Contains("once-per-FRAME", d.Diagnostics);
        }

        /// <summary>
        /// The other direction, which matters just as much: a correct once-per-frame caller whose
        /// patient really did background the tab a couple of times must NOT be accused of a cadence
        /// bug. A verdict that fires on real sessions would train Task 15 to ignore it.
        /// </summary>
        [Test]
        public void ARealSessionWithGenuineBlursIsNotAccusedOfACadenceBug()
        {
            var clock = new FakeClock();
            var d = new WallClockGapDetector(clock.Read);

            for (int frame = 0; frame < 600; frame++)
            {
                clock.NowMs += 16.7d;
                d.Tick();

                if (frame == 120 || frame == 400)      // two real backgroundings
                {
                    clock.NowMs += 9_000d;
                    Assert.IsTrue(d.Tick());
                    d.ConsumeGap();
                }
            }

            Assert.AreEqual(2, d.GapCount);
            Assert.IsFalse(d.CadenceLooksWrong,
                "two genuine blurs across 600 frames were reported as a caller bug: " + d.Diagnostics);
            Assert.IsFalse(d.Diagnostics.Contains("CADENCE LOOKS WRONG"), d.Diagnostics);
        }

        /// <summary>
        /// A handful of gaps at the very start of a session is not enough evidence to blame the
        /// caller - a boot frame, a first-use shader compile or a patient who backgrounded the tab
        /// immediately all look like that. The verdict waits for enough ticks to mean something.
        /// </summary>
        [Test]
        public void TheCadenceVerdictWaitsUntilThereAreEnoughTicksToMeanAnything()
        {
            var clock = new FakeClock();
            var d = new WallClockGapDetector(clock.Read);

            for (int i = 0; i < WallClockGapDetector.MinTicksForCadenceVerdict - 1; i++)
            {
                clock.NowMs += 6_000d;
                d.Tick();
                d.ConsumeGap();
            }

            Assert.IsFalse(d.CadenceLooksWrong, d.Diagnostics);

            clock.NowMs += 6_000d;
            d.Tick();
            Assert.IsTrue(d.CadenceLooksWrong, d.Diagnostics);
        }

        [Test]
        public void TickCountAndTheCadenceVerdictAreClearedByReset()
        {
            var clock = new FakeClock();
            var d = new WallClockGapDetector(clock.Read);

            for (int i = 0; i < 10; i++) { clock.NowMs += 6_000d; d.Tick(); }
            Assert.IsTrue(d.CadenceLooksWrong);

            d.Reset();

            Assert.AreEqual(0L, d.TickCount);
            Assert.IsFalse(d.CadenceLooksWrong);
            Assert.IsFalse(d.Diagnostics.Contains("CADENCE LOOKS WRONG"));
        }

        /// <summary>
        /// A backwards clock still is not a gap - see ABackwardsClockIsNotReportedAsAGap - but it used
        /// to vanish entirely, and a source that goes backwards has silently stopped detecting blur.
        /// The docstring claimed a bias toward discarding data while quietly swallowing the one case
        /// that discards nothing. Counted and reported instead.
        /// </summary>
        [Test]
        public void ABackwardsClockIsCountedAndReportedRatherThanSwallowed()
        {
            var clock = new FakeClock { NowMs = 10_000d };
            var d = new WallClockGapDetector(clock.Read);

            clock.NowMs = 1_000d;
            Assert.IsFalse(d.Tick());
            clock.NowMs = 400d;
            Assert.IsFalse(d.Tick());

            Assert.AreEqual(0, d.GapCount, "a backwards step must never be scored as a gap");
            Assert.AreEqual(2, d.BackwardsStepCount);
            Assert.AreEqual(-9_000d, d.WorstBackwardsStepMs, 0.001d);
            StringAssert.Contains("backwardsSteps=2", d.Diagnostics);
            StringAssert.Contains("not monotonic", d.Diagnostics);
        }

        [Test]
        public void AForwardOnlyClockReportsNoBackwardsSteps()
        {
            var clock = new FakeClock();
            var d = new WallClockGapDetector(clock.Read);

            for (int i = 0; i < 50; i++) { clock.NowMs += 16.7d; d.Tick(); }

            Assert.AreEqual(0, d.BackwardsStepCount);
            Assert.AreEqual(0d, d.WorstBackwardsStepMs);
            StringAssert.Contains("backwardsSteps=0", d.Diagnostics);
            Assert.IsFalse(d.Diagnostics.Contains("not monotonic"));
        }

        /// <summary>
        /// The diagnostic line is the sentence somebody reads when a session came back with nothing
        /// usable, so it has to carry the numbers that explain it rather than just a verdict.
        /// </summary>
        [Test]
        public void TheDiagnosticLineNamesTheTicksTheGapsAndTheThreshold()
        {
            var clock = new FakeClock();
            var d = new WallClockGapDetector(clock.Read, 1000d);

            clock.NowMs += 16.7d;
            d.Tick();
            clock.NowMs += 4_500d;
            d.Tick();

            StringAssert.Contains("1 gap(s) in 2 tick(s)", d.Diagnostics);
            StringAssert.Contains("1000 ms threshold", d.Diagnostics);
            StringAssert.Contains("lastGapMs=4500", d.Diagnostics);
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
