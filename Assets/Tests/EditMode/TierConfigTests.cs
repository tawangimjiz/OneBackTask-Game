using NUnit.Framework;

namespace OneBack.Core.Tests
{
    public class TierConfigTests
    {
        // tier, n, presentation, lures, reference, blank, probe, response, feedback, inter-trial
        [TestCase(1, 1, PresentationMode.ReshowReference, 0, 7500, 2000, 7500, 5000, 1200, 500)]
        [TestCase(2, 1, PresentationMode.ReshowReference, 0, 5500, 2000, 5500, 5000, 1200, 500)]
        [TestCase(3, 1, PresentationMode.ReshowReference, 0, 3500, 2000, 3500, 5000, 1200, 500)]
        [TestCase(4, 1, PresentationMode.SingleCard, 0, 0, 0, 5500, 10000, 2000, 2000)]
        [TestCase(5, 2, PresentationMode.SingleCard, 2, 0, 0, 5500, 10000, 2000, 2000)]
        public void TierTable(int tier, int n, PresentationMode presentation, int lures,
            int referenceMs, int blankMs, int probeMs, int responseMs, int feedbackMs, int interTrialMs)
        {
            var cfg = TierConfig.ForTier(tier);
            Assert.AreEqual(tier, cfg.Tier);
            Assert.AreEqual(n, cfg.NBack);
            Assert.AreEqual(presentation, cfg.Presentation);
            Assert.AreEqual(lures, cfg.LureCount);
            Assert.AreEqual(referenceMs, cfg.ReferenceMs);
            Assert.AreEqual(blankMs, cfg.BlankMs);
            Assert.AreEqual(probeMs, cfg.ProbeMs);
            Assert.AreEqual(responseMs, cfg.ResponseTimeoutMs);
            Assert.AreEqual(feedbackMs, cfg.FeedbackMs);
            Assert.AreEqual(interTrialMs, cfg.InterTrialMs);
        }

        [Test]
        public void Hard_IsOneBack_And_LegacyThreeBackTask_IsTwoBack()
        {
            Assert.AreEqual(1, TierConfig.ForTier(3).NBack);
            Assert.AreEqual(2, TierConfig.ForTier(5).NBack);
        }

        [Test]
        public void AllTiers_ShareTrialCounts()
        {
            for (int tier = 1; tier <= 5; tier++)
            {
                var cfg = TierConfig.ForTier(tier);
                Assert.AreEqual(20, cfg.ScoredTrials, $"tier {tier} scored trials");
                Assert.AreEqual(6, cfg.TargetCount, $"tier {tier} targets");
                Assert.AreEqual(4, cfg.PracticeTrials, $"tier {tier} practice trials");
                Assert.AreEqual(2, cfg.PracticeTargetCount, $"tier {tier} practice targets");
                Assert.AreEqual(150, cfg.AnticipationMs, $"tier {tier} anticipation");
                Assert.AreEqual(1000, cfg.FastAnswerMs, $"tier {tier} fast bonus");
                Assert.AreEqual(22, cfg.DeckSize, $"tier {tier} deck");
                Assert.AreEqual(5, cfg.MaxTargetGap, $"tier {tier} max target gap");
            }
        }

        [Test]
        public void UnknownTier_FallsBackToTierOne()
        {
            Assert.AreEqual(1, TierConfig.ForTier(0).Tier);
            Assert.AreEqual(1, TierConfig.ForTier(99).Tier);
            Assert.AreEqual(1, TierConfig.ForTier(-3).Tier);
        }

        [Test]
        public void IsKnownTierAgreesWithForTiersActualDefaulting()
        {
            // The invariant that matters: a tier is "known" exactly when ForTier does NOT
            // substitute tier 1 for it. Restating either method's own logic here would not
            // catch the two desyncing.
            for (int tier = -1; tier <= 7; tier++)
            {
                bool known = TierConfig.IsKnownTier(tier);
                bool notDefaulted = TierConfig.ForTier(tier).Tier == tier;
                Assert.AreEqual(notDefaulted, known,
                    $"IsKnownTier({tier}) disagrees with ForTier({tier}).Tier");
            }
        }
    }
}
