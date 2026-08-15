using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace OneBack.Core.Tests
{
    public class SequenceGeneratorTests
    {
        private const int SeedCount = 1000;

        private static IEnumerable<int> Seeds() => Enumerable.Range(1, SeedCount);

        [Test]
        public void ScoredBlock_HasExactlySixTargets_ForEveryTierAndSeed()
        {
            for (int tier = 1; tier <= 3; tier++)
            {
                var cfg = TierConfig.ForTier(tier);
                foreach (var seed in Seeds())
                {
                    var s = SequenceGenerator.Generate(cfg, seed, practice: false);
                    Assert.AreEqual(6, s.Trials.Count(t => t.IsTarget),
                        $"tier {tier} seed {seed}");
                }
            }
        }

        [Test]
        public void ScoredBlock_HasTwentyTrials()
        {
            for (int tier = 1; tier <= 3; tier++)
            {
                var s = SequenceGenerator.Generate(TierConfig.ForTier(tier), 42, false);
                Assert.AreEqual(20, s.Trials.Count);
            }
        }

        [Test]
        public void NoTwoAdjacentTargets()
        {
            for (int tier = 1; tier <= 3; tier++)
            {
                var cfg = TierConfig.ForTier(tier);
                foreach (var seed in Seeds())
                {
                    var t = SequenceGenerator.Generate(cfg, seed, false).Trials;
                    for (int i = 1; i < t.Count; i++)
                        Assert.IsFalse(t[i].IsTarget && t[i - 1].IsTarget,
                            $"adjacent targets at {i}, tier {tier} seed {seed}");
                }
            }
        }

        [Test]
        public void FirstScoredTrialIsNeverATarget()
        {
            for (int tier = 1; tier <= 3; tier++)
            {
                var cfg = TierConfig.ForTier(tier);
                foreach (var seed in Seeds())
                    Assert.IsFalse(SequenceGenerator.Generate(cfg, seed, false).Trials[0].IsTarget,
                        $"tier {tier} seed {seed}");
            }
        }

        [Test]
        public void NoNonTargetRunLongerThanFive()
        {
            for (int tier = 1; tier <= 3; tier++)
            {
                var cfg = TierConfig.ForTier(tier);
                foreach (var seed in Seeds())
                {
                    var t = SequenceGenerator.Generate(cfg, seed, false).Trials;
                    int run = 0;
                    foreach (var trial in t)
                    {
                        run = trial.IsTarget ? 0 : run + 1;
                        Assert.LessOrEqual(run, cfg.MaxTargetGap,
                            $"run {run} tier {tier} seed {seed}");
                    }
                }
            }
        }

        [Test]
        public void TargetFlagAlwaysMatchesCardEquality()
        {
            for (int tier = 1; tier <= 3; tier++)
            {
                var cfg = TierConfig.ForTier(tier);
                foreach (var seed in Seeds())
                foreach (var trial in SequenceGenerator.Generate(cfg, seed, false).Trials)
                    Assert.AreEqual(trial.ProbeCardIndex == trial.ReferenceCardIndex, trial.IsTarget,
                        $"tier {tier} seed {seed} trial {trial.SequenceNo}");
            }
        }

        [Test]
        public void Tier3_HasExactlyTwoLures_AndNoAccidentalOnes()
        {
            var cfg = TierConfig.ForTier(3);
            foreach (var seed in Seeds())
            {
                var s = SequenceGenerator.Generate(cfg, seed, false);
                Assert.AreEqual(2, s.Trials.Count(t => t.IsLure), $"seed {seed}");

                // A lure is probe == previous stream card. Count them directly from the
                // stream and require the flags to agree exactly - no accidental repeats.
                for (int i = 0; i < s.Trials.Count; i++)
                {
                    int streamIndex = cfg.NBack + i;
                    bool repeatsPrevious = s.Stream[streamIndex] == s.Stream[streamIndex - 1];
                    bool isTarget = s.Trials[i].IsTarget;
                    Assert.AreEqual(repeatsPrevious && !isTarget, s.Trials[i].IsLure,
                        $"seed {seed} trial {i + 1}");
                }
            }
        }

        [Test]
        public void Tiers1And2_HaveNoLuresAtAll()
        {
            foreach (var tier in new[] { 1, 2 })
            {
                var cfg = TierConfig.ForTier(tier);
                foreach (var seed in Seeds())
                    Assert.AreEqual(0,
                        SequenceGenerator.Generate(cfg, seed, false).Trials.Count(t => t.IsLure),
                        $"tier {tier} seed {seed}");
            }
        }

        [Test]
        public void SameSeedProducesIdenticalSchedule()
        {
            var cfg = TierConfig.ForTier(3);
            var a = SequenceGenerator.Generate(cfg, 12345, false);
            var b = SequenceGenerator.Generate(cfg, 12345, false);

            CollectionAssert.AreEqual(a.Stream, b.Stream);
            for (int i = 0; i < a.Trials.Count; i++)
            {
                Assert.AreEqual(a.Trials[i].ProbeCardIndex, b.Trials[i].ProbeCardIndex);
                Assert.AreEqual(a.Trials[i].ReferenceCardIndex, b.Trials[i].ReferenceCardIndex);
                Assert.AreEqual(a.Trials[i].IsTarget, b.Trials[i].IsTarget);
                Assert.AreEqual(a.Trials[i].IsLure, b.Trials[i].IsLure);
            }
        }

        [Test]
        public void DifferentSeedsProduceDifferentSchedules()
        {
            var cfg = TierConfig.ForTier(2);
            var a = SequenceGenerator.Generate(cfg, 1, false);
            var b = SequenceGenerator.Generate(cfg, 2, false);
            CollectionAssert.AreNotEqual(a.Stream, b.Stream);
        }

        [Test]
        public void EveryCardIndexIsWithinTheDeck()
        {
            var cfg = TierConfig.ForTier(3);
            foreach (var seed in Seeds())
            foreach (var card in SequenceGenerator.Generate(cfg, seed, false).Stream)
            {
                Assert.GreaterOrEqual(card, 0, $"seed {seed}");
                Assert.Less(card, cfg.DeckSize, $"seed {seed}");
            }
        }

        [Test]
        public void PracticeBlock_HasFourTrialsAndTwoTargetsAtPositionsTwoAndFour()
        {
            for (int tier = 1; tier <= 3; tier++)
            {
                var cfg = TierConfig.ForTier(tier);
                foreach (var seed in Seeds())
                {
                    var t = SequenceGenerator.Generate(cfg, seed, practice: true).Trials;
                    Assert.AreEqual(4, t.Count, $"tier {tier} seed {seed}");
                    Assert.AreEqual(2, t.Count(x => x.IsTarget), $"tier {tier} seed {seed}");
                    Assert.IsTrue(t.All(x => x.IsPractice), $"tier {tier} seed {seed}");
                    // {1,3} zero-based is the only arrangement satisfying the constraints.
                    Assert.IsFalse(t[0].IsTarget);
                    Assert.IsTrue(t[1].IsTarget);
                    Assert.IsFalse(t[2].IsTarget);
                    Assert.IsTrue(t[3].IsTarget);
                }
            }
        }

        [Test]
        public void PracticeBlock_NeverContainsLures()
        {
            var cfg = TierConfig.ForTier(3);
            foreach (var seed in Seeds())
                Assert.AreEqual(0,
                    SequenceGenerator.Generate(cfg, seed, true).Trials.Count(t => t.IsLure),
                    $"seed {seed}");
        }

        [Test]
        public void SequenceNumbersAreOneBasedAndContiguous()
        {
            var s = SequenceGenerator.Generate(TierConfig.ForTier(2), 7, false);
            for (int i = 0; i < s.Trials.Count; i++)
                Assert.AreEqual(i + 1, s.Trials[i].SequenceNo);
        }
    }
}
