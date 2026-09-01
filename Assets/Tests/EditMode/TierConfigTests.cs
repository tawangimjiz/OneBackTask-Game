using NUnit.Framework;

namespace OneBack.Core.Tests
{
    public class TierConfigTests
    {
        [Test]
        public void Tier1_IsOneBack_WithReshownReference()
        {
            var cfg = TierConfig.ForTier(1);
            Assert.AreEqual(1, cfg.NBack);
            Assert.AreEqual(PresentationMode.ReshowReference, cfg.Presentation);
            Assert.AreEqual(0, cfg.LureCount);
            Assert.AreEqual(5500, cfg.ReferenceMs);
            Assert.AreEqual(2000, cfg.BlankMs);
        }

        [Test]
        public void Tier2_IsOneBack_SingleCard_NoReferenceDisplay()
        {
            var cfg = TierConfig.ForTier(2);
            Assert.AreEqual(1, cfg.NBack);
            Assert.AreEqual(PresentationMode.SingleCard, cfg.Presentation);
            Assert.AreEqual(0, cfg.LureCount);
            Assert.AreEqual(0, cfg.ReferenceMs);
            Assert.AreEqual(0, cfg.BlankMs);
        }

        [Test]
        public void Tier3_IsTwoBack_WithTwoLures()
        {
            var cfg = TierConfig.ForTier(3);
            Assert.AreEqual(2, cfg.NBack);
            Assert.AreEqual(PresentationMode.SingleCard, cfg.Presentation);
            Assert.AreEqual(2, cfg.LureCount);
            Assert.AreEqual(0, cfg.ReferenceMs);
            Assert.AreEqual(0, cfg.BlankMs);
        }

        [Test]
        public void AllTiers_ShareTrialCountsAndTimings()
        {
            for (int tier = 1; tier <= 3; tier++)
            {
                var cfg = TierConfig.ForTier(tier);
                Assert.AreEqual(20, cfg.ScoredTrials, $"tier {tier} scored trials");
                Assert.AreEqual(6, cfg.TargetCount, $"tier {tier} targets");
                Assert.AreEqual(4, cfg.PracticeTrials, $"tier {tier} practice trials");
                Assert.AreEqual(2, cfg.PracticeTargetCount, $"tier {tier} practice targets");
                Assert.AreEqual(5500, cfg.ProbeMs, $"tier {tier} probe");
                Assert.AreEqual(10000, cfg.ResponseTimeoutMs, $"tier {tier} timeout");
                Assert.AreEqual(150, cfg.AnticipationMs, $"tier {tier} anticipation");
                Assert.AreEqual(1000, cfg.FastAnswerMs, $"tier {tier} fast bonus");
                Assert.AreEqual(22, cfg.DeckSize, $"tier {tier} deck");
                Assert.AreEqual(2000, cfg.FeedbackMs, $"tier {tier} feedback");
                Assert.AreEqual(2000, cfg.InterTrialMs, $"tier {tier} inter-trial");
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
            for (int tier = -5; tier <= 10; tier++)
            {
                bool known = TierConfig.IsKnownTier(tier);
                bool notDefaulted = TierConfig.ForTier(tier).Tier == tier;
                Assert.AreEqual(notDefaulted, known,
                    $"IsKnownTier({tier}) disagrees with ForTier({tier}).Tier");
            }
        }
    }
}
