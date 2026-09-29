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
            for (int tier = 1; tier <= 5; tier++)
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
            for (int tier = 1; tier <= 5; tier++)
            {
                var cfg = TierConfig.ForTier(tier);
                foreach (var seed in Seeds())
                {
                    var s = SequenceGenerator.Generate(cfg, seed, false);
                    Assert.AreEqual(20, s.Trials.Count, $"tier {tier} seed {seed}");
                }
            }
        }

        [Test]
        public void NoTwoAdjacentTargets()
        {
            for (int tier = 1; tier <= 5; tier++)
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
            for (int tier = 1; tier <= 5; tier++)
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
            for (int tier = 1; tier <= 5; tier++)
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
            for (int tier = 1; tier <= 5; tier++)
            {
                var cfg = TierConfig.ForTier(tier);
                foreach (var seed in Seeds())
                foreach (var trial in SequenceGenerator.Generate(cfg, seed, false).Trials)
                    Assert.AreEqual(trial.ProbeCardIndex == trial.ReferenceCardIndex, trial.IsTarget,
                        $"tier {tier} seed {seed} trial {trial.SequenceNo}");
            }
        }

        [Test]
        public void Tier5_HasExactlyTwoLures_AndNoAccidentalOnes()
        {
            var cfg = TierConfig.ForTier(5);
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
        public void Tiers1To4_HaveNoLuresAtAll()
        {
            // Cross-checked against the stream directly, not just the IsLure flag: a generator
            // that produced genuine accidental repeats without ever flagging them as lures would
            // pass a flag-only assertion. This must catch that.
            foreach (var tier in new[] { 1, 2, 3, 4 })
            {
                var cfg = TierConfig.ForTier(tier);
                foreach (var seed in Seeds())
                {
                    var s = SequenceGenerator.Generate(cfg, seed, false);
                    for (int i = 0; i < s.Trials.Count; i++)
                    {
                        int streamIndex = cfg.NBack + i;
                        bool repeatsPrevious = s.Stream[streamIndex] == s.Stream[streamIndex - 1];
                        bool expectedLure = repeatsPrevious && !s.Trials[i].IsTarget;
                        Assert.AreEqual(expectedLure, s.Trials[i].IsLure,
                            $"tier {tier} seed {seed} trial {i + 1}");
                        Assert.IsFalse(s.Trials[i].IsLure, $"tier {tier} seed {seed} trial {i + 1}");
                    }
                }
            }
        }

        [Test]
        public void SameSeedProducesIdenticalSchedule()
        {
            var cfg = TierConfig.ForTier(5);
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
            var cfg = TierConfig.ForTier(4);
            foreach (var seed in Seeds())
            {
                var a = SequenceGenerator.Generate(cfg, seed, false);
                var b = SequenceGenerator.Generate(cfg, seed + 1, false);
                CollectionAssert.AreNotEqual(a.Stream, b.Stream, $"seed {seed} vs {seed + 1}");
            }
        }

        [Test]
        public void EveryCardIndexIsWithinTheDeck()
        {
            var cfg = TierConfig.ForTier(5);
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
            for (int tier = 1; tier <= 5; tier++)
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
            // Cross-checked against the stream for every tier, including tier 5 where lures are
            // otherwise scheduled - a flag-only assertion would pass even if the practice path
            // accidentally produced a genuine repeat without flagging it.
            for (int tier = 1; tier <= 5; tier++)
            {
                var cfg = TierConfig.ForTier(tier);
                foreach (var seed in Seeds())
                {
                    var s = SequenceGenerator.Generate(cfg, seed, true);
                    for (int i = 0; i < s.Trials.Count; i++)
                    {
                        int streamIndex = cfg.NBack + i;
                        bool repeatsPrevious = s.Stream[streamIndex] == s.Stream[streamIndex - 1];
                        bool expectedLure = repeatsPrevious && !s.Trials[i].IsTarget;
                        Assert.AreEqual(expectedLure, s.Trials[i].IsLure,
                            $"tier {tier} seed {seed} trial {i + 1}");
                        Assert.IsFalse(s.Trials[i].IsLure, $"tier {tier} seed {seed} trial {i + 1}");
                    }
                }
            }
        }

        [Test]
        public void SequenceNumbersAreOneBasedAndContiguous()
        {
            var s = SequenceGenerator.Generate(TierConfig.ForTier(4), 7, false);
            for (int i = 0; i < s.Trials.Count; i++)
                Assert.AreEqual(i + 1, s.Trials[i].SequenceNo);
        }

        // Golden values below were captured by running the generator once against the pinned
        // DeterministicRandom algorithm (seed 1, scored block, each tier) and hardcoded here so
        // any future accidental change to the algorithm - a swapped constant, a re-ordered draw,
        // a different PRNG entirely - fails loudly instead of silently reshuffling every schedule
        // ever logged for clinical audit.

        [Test]
        public void GoldenStream_Tier1_Seed1()
        {
            var s = SequenceGenerator.Generate(TierConfig.ForTier(1), 1, false);
            var expected = new[] { 1, 9, 9, 7, 1, 1, 14, 21, 21, 11, 7, 12, 12, 16, 16, 21, 12, 13, 11, 18, 18 };
            CollectionAssert.AreEqual(expected, s.Stream);
        }

        [Test]
        public void GoldenStream_Tier2_Seed1()
        {
            var s = SequenceGenerator.Generate(TierConfig.ForTier(2), 1, false);
            var expected = new[] { 1, 9, 9, 7, 1, 1, 14, 21, 21, 11, 7, 12, 12, 16, 16, 21, 12, 13, 11, 18, 18 };
            CollectionAssert.AreEqual(expected, s.Stream);
        }

        [Test]
        public void GoldenStream_Tier5_Seed1()
        {
            var s = SequenceGenerator.Generate(TierConfig.ForTier(5), 1, false);
            var expected = new[] { 5, 14, 16, 14, 9, 13, 9, 3, 6, 3, 5, 5, 13, 5, 18, 5, 6, 6, 18, 15, 21, 15 };
            CollectionAssert.AreEqual(expected, s.Stream);
        }
    }
}
