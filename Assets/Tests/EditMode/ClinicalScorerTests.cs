using System.Collections.Generic;
using NUnit.Framework;

namespace OneBack.Core.Tests
{
    public class ClinicalScorerTests
    {
        private TierConfig _cfg;

        [SetUp]
        public void SetUp() => _cfg = TierConfig.ForTier(2);

        private TrialResult Make(bool isTarget, Answer answer, int rtMs,
                                 bool invalidated = false, bool isLure = false)
        {
            var plan = new TrialPlan(1, false, isTarget, isLure,
                                     referenceCardIndex: 3,
                                     probeCardIndex: isTarget ? 3 : 8);
            return new TrialResult(plan, answer, rtMs, invalidated, _cfg.AnticipationMs);
        }

        /// <summary>The spec's worked example: 5 hits, 1 miss, 2 false alarms, 12 correct rejections.</summary>
        private List<TrialResult> WorkedExample()
        {
            var list = new List<TrialResult>();
            for (int i = 0; i < 5; i++) list.Add(Make(true, Answer.Yes, 800));
            list.Add(Make(true, Answer.No, 900));
            for (int i = 0; i < 2; i++) list.Add(Make(false, Answer.Yes, 950));
            for (int i = 0; i < 12; i++) list.Add(Make(false, Answer.No, 900));
            return list;
        }

        [Test]
        public void CountsEachBucketCorrectly()
        {
            var s = ClinicalScorer.Compute(_cfg, WorkedExample());
            Assert.AreEqual(5, s.Hits);
            Assert.AreEqual(1, s.Misses);
            Assert.AreEqual(2, s.FalseAlarms);
            Assert.AreEqual(12, s.CorrectRejections);
            Assert.AreEqual(0, s.Omissions);
            Assert.AreEqual(0, s.Anticipations);
            Assert.AreEqual(0, s.Invalidated);
            Assert.AreEqual(20, s.ValidTrials);
        }

        [Test]
        public void WorkedExampleReproducesTheSpecNumbers()
        {
            var s = ClinicalScorer.Compute(_cfg, WorkedExample());
            Assert.AreEqual(85.0, s.AccuracyPercent, 0.01);
            Assert.AreEqual(1.76, s.DPrime, 0.005);
            Assert.AreEqual(0.09, s.CriterionC, 0.005);
            Assert.AreEqual(66, s.NormalizedScore);
            Assert.AreEqual("ok", s.DataQuality);
        }

        [Test]
        public void AccuracyExcludesOmissionsFromBothNumeratorAndDenominator()
        {
            var trials = new List<TrialResult>
            {
                Make(true, Answer.Yes, 800),    // hit
                Make(false, Answer.No, 800),    // correct rejection
                Make(true, Answer.None, -1)     // omission - must not count as a failure
            };

            var s = ClinicalScorer.Compute(_cfg, trials);
            Assert.AreEqual(2, s.ValidTrials);
            Assert.AreEqual(100.0, s.AccuracyPercent, 0.01);
            Assert.AreEqual(1, s.Omissions);
        }

        [Test]
        public void AccuracyExcludesAnticipationsAndInvalidatedTrials()
        {
            var trials = new List<TrialResult>
            {
                Make(true, Answer.Yes, 800),
                Make(false, Answer.No, 800),
                Make(true, Answer.Yes, 40),                      // anticipation
                Make(false, Answer.Yes, 800, invalidated: true)  // invalidated
            };

            var s = ClinicalScorer.Compute(_cfg, trials);
            Assert.AreEqual(2, s.ValidTrials);
            Assert.AreEqual(100.0, s.AccuracyPercent, 0.01);
            Assert.AreEqual(1, s.Anticipations);
            Assert.AreEqual(1, s.Invalidated);
        }

        [Test]
        public void DPrimeUsesValidCountsNotDesignCounts()
        {
            // 3 targets answered, 3 omitted. d-prime must be computed over the 3 valid targets.
            var trials = new List<TrialResult>();
            for (int i = 0; i < 3; i++) trials.Add(Make(true, Answer.Yes, 800));
            for (int i = 0; i < 3; i++) trials.Add(Make(true, Answer.None, -1));
            for (int i = 0; i < 14; i++) trials.Add(Make(false, Answer.No, 800));

            var s = ClinicalScorer.Compute(_cfg, trials);
            Assert.AreEqual(SignalDetection.DPrime(3, 3, 0, 14), s.DPrime, 1e-9);
        }

        [Test]
        public void MeanAndMedianRtCoverCorrectTrialsOnly()
        {
            var trials = new List<TrialResult>
            {
                Make(true, Answer.Yes, 400),    // hit, counted
                Make(false, Answer.No, 600),    // correct rejection, counted
                Make(false, Answer.No, 800),    // correct rejection, counted
                Make(true, Answer.No, 5000),    // miss, excluded
                Make(false, Answer.Yes, 4000),  // false alarm, excluded
                Make(true, Answer.None, -1)     // omission, excluded
            };

            var s = ClinicalScorer.Compute(_cfg, trials);
            Assert.AreEqual(600.0, s.MeanRtMs, 0.01);
            Assert.AreEqual(600.0, s.MedianRtMs, 0.01);
        }

        [Test]
        public void MedianOfAnEvenCountAveragesTheMiddleTwo()
        {
            var trials = new List<TrialResult>
            {
                Make(true, Answer.Yes, 200),
                Make(true, Answer.Yes, 400),
                Make(true, Answer.Yes, 600),
                Make(true, Answer.Yes, 1000)
            };

            var s = ClinicalScorer.Compute(_cfg, trials);
            Assert.AreEqual(500.0, s.MedianRtMs, 0.01);
        }

        [Test]
        public void LureFalseAlarmRateIsNullWhenThereAreNoLures()
        {
            Assert.IsNull(ClinicalScorer.Compute(_cfg, WorkedExample()).LureFalseAlarmRate);
        }

        [Test]
        public void LureFalseAlarmRateCountsOnlyLureTrials()
        {
            var trials = new List<TrialResult>
            {
                Make(false, Answer.Yes, 800, isLure: true),  // lure false alarm
                Make(false, Answer.No, 800, isLure: true),   // lure correct rejection
                Make(false, Answer.Yes, 800)                 // ordinary false alarm, ignored here
            };

            var s = ClinicalScorer.Compute(TierConfig.ForTier(3), trials);
            Assert.AreEqual(0.5, s.LureFalseAlarmRate.Value, 1e-9);
        }

        [Test]
        public void DataQualityDropsToLowAboveTwentyFivePercentUnusableTrials()
        {
            // 20 trials, 6 unusable = 30%.
            var trials = new List<TrialResult>();
            for (int i = 0; i < 14; i++) trials.Add(Make(false, Answer.No, 800));
            for (int i = 0; i < 3; i++) trials.Add(Make(true, Answer.None, -1));
            for (int i = 0; i < 2; i++) trials.Add(Make(true, Answer.Yes, 30));
            trials.Add(Make(true, Answer.Yes, 800, invalidated: true));

            Assert.AreEqual("low", ClinicalScorer.Compute(_cfg, trials).DataQuality);
        }

        [Test]
        public void DataQualityStaysOkAtExactlyTwentyFivePercent()
        {
            // 20 trials, 5 unusable = 25%, which is not "exceeds 25%".
            var trials = new List<TrialResult>();
            for (int i = 0; i < 15; i++) trials.Add(Make(false, Answer.No, 800));
            for (int i = 0; i < 5; i++) trials.Add(Make(true, Answer.None, -1));

            Assert.AreEqual("ok", ClinicalScorer.Compute(_cfg, trials).DataQuality);
        }

        [Test]
        public void NormalizedScoreIsClampedToZeroAndOneHundred()
        {
            var allWrong = new List<TrialResult>();
            for (int i = 0; i < 6; i++) allWrong.Add(Make(true, Answer.No, 800));
            for (int i = 0; i < 14; i++) allWrong.Add(Make(false, Answer.Yes, 800));

            var low = ClinicalScorer.Compute(_cfg, allWrong);
            Assert.GreaterOrEqual(low.NormalizedScore, 0);

            var allRight = new List<TrialResult>();
            for (int i = 0; i < 6; i++) allRight.Add(Make(true, Answer.Yes, 800));
            for (int i = 0; i < 14; i++) allRight.Add(Make(false, Answer.No, 800));

            var high = ClinicalScorer.Compute(_cfg, allRight);
            Assert.AreEqual(100, high.NormalizedScore);
        }

        [Test]
        public void AnEmptyOrFullyUnusableSessionDoesNotThrow()
        {
            var s = ClinicalScorer.Compute(_cfg, new List<TrialResult>());
            Assert.AreEqual(0, s.ValidTrials);
            Assert.AreEqual(0.0, s.AccuracyPercent, 1e-9);
            Assert.AreEqual(0, s.NormalizedScore);
            Assert.AreEqual("low", s.DataQuality);
            Assert.AreEqual(0.0, s.MeanRtMs, 1e-9);
        }

        [Test]
        public void PracticeTrialsAreRejectedByTheScorer()
        {
            var practicePlan = new TrialPlan(1, isPractice: true, isTarget: true, isLure: false,
                                             referenceCardIndex: 1, probeCardIndex: 1);
            var trials = new List<TrialResult>
            {
                new TrialResult(practicePlan, Answer.Yes, 800, false, _cfg.AnticipationMs)
            };

            Assert.Throws<System.ArgumentException>(() => ClinicalScorer.Compute(_cfg, trials));
        }
    }
}
