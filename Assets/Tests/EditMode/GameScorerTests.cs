using NUnit.Framework;

namespace OneBack.Core.Tests
{
    public class GameScorerTests
    {
        private TierConfig _cfg;

        [SetUp]
        public void SetUp() => _cfg = TierConfig.ForTier(2);

        private static TrialPlan Target() => new TrialPlan(1, false, true, false, 5, 5);
        private static TrialPlan NonTarget() => new TrialPlan(1, false, false, false, 5, 9);

        private TrialResult Result(TrialPlan plan, Answer answer, int rtMs, bool invalidated = false) =>
            new TrialResult(plan, answer, rtMs, invalidated, _cfg.AnticipationMs);

        [Test]
        public void CorrectSlowAnswer_EarnsBaseOnly()
        {
            var s = new GameScorer(_cfg);
            Assert.AreEqual(50, s.Apply(Result(Target(), Answer.Yes, 2000)));
        }

        [Test]
        public void CorrectFastAnswer_EarnsBasePlusSpeedBonus()
        {
            var s = new GameScorer(_cfg);
            Assert.AreEqual(70, s.Apply(Result(Target(), Answer.Yes, 900)));
        }

        [Test]
        public void SpeedBonusBoundary_IsInclusiveAtOneSecond()
        {
            Assert.AreEqual(70, new GameScorer(_cfg).Apply(Result(Target(), Answer.Yes, 1000)));
            Assert.AreEqual(50, new GameScorer(_cfg).Apply(Result(Target(), Answer.Yes, 1001)));
        }

        [Test]
        public void WrongAnswer_EarnsNothingAndResetsStreak()
        {
            var s = new GameScorer(_cfg);
            s.Apply(Result(Target(), Answer.Yes, 800));
            Assert.AreEqual(1, s.CurrentStreak);

            Assert.AreEqual(0, s.Apply(Result(Target(), Answer.No, 800)));
            Assert.AreEqual(0, s.CurrentStreak);
        }

        [Test]
        public void Omission_EarnsNothingAndResetsStreak()
        {
            var s = new GameScorer(_cfg);
            s.Apply(Result(Target(), Answer.Yes, 800));
            Assert.AreEqual(0, s.Apply(Result(Target(), Answer.None, -1)));
            Assert.AreEqual(0, s.CurrentStreak);
        }

        [Test]
        public void AnticipationOnACorrectAnswer_IsPenalised()
        {
            var s = new GameScorer(_cfg);
            Assert.AreEqual(-15, s.Apply(Result(Target(), Answer.Yes, 100)));
        }

        [Test]
        public void AnticipationOnAWrongAnswer_IsAlsoPenalised()
        {
            // This is the original spec's bug: the penalty sat behind an early return for
            // incorrect answers, so a wrong 50ms guess escaped it entirely.
            var s = new GameScorer(_cfg);
            Assert.AreEqual(-15, s.Apply(Result(Target(), Answer.No, 50)));
        }

        [Test]
        public void AnticipationResetsStreak()
        {
            var s = new GameScorer(_cfg);
            for (int i = 0; i < 3; i++) s.Apply(Result(Target(), Answer.Yes, 800));
            s.Apply(Result(Target(), Answer.Yes, 20));
            Assert.AreEqual(0, s.CurrentStreak);
        }

        [Test]
        public void InvalidatedTrial_ScoresZeroAndLeavesTheStreakIntact()
        {
            // The patient was not at fault, so their streak must survive.
            var s = new GameScorer(_cfg);
            for (int i = 0; i < 3; i++) s.Apply(Result(Target(), Answer.Yes, 800));
            Assert.AreEqual(0, s.Apply(Result(Target(), Answer.Yes, 800, invalidated: true)));
            Assert.AreEqual(3, s.CurrentStreak);
        }

        [Test]
        public void ComboMultiplierAppliesOnTheFifthConsecutiveCorrectAnswer()
        {
            var s = new GameScorer(_cfg);
            for (int i = 0; i < 4; i++)
                Assert.AreEqual(70, s.Apply(Result(Target(), Answer.Yes, 500)), $"trial {i + 1}");

            // Fifth: 70 * 1.5 = 105
            Assert.AreEqual(105, s.Apply(Result(Target(), Answer.Yes, 500)));
            // Sixth: combo still active
            Assert.AreEqual(105, s.Apply(Result(Target(), Answer.Yes, 500)));
        }

        [Test]
        public void ComboMultiplierAppliesToBaseOnlyScoresToo()
        {
            var s = new GameScorer(_cfg);
            for (int i = 0; i < 4; i++) s.Apply(Result(Target(), Answer.Yes, 2000));
            Assert.AreEqual(75, s.Apply(Result(Target(), Answer.Yes, 2000)));  // 50 * 1.5
        }

        [Test]
        public void TotalPointsCanGoNegativeButDisplayPointsFloorsAtZero()
        {
            var s = new GameScorer(_cfg);
            for (int i = 0; i < 3; i++) s.Apply(Result(Target(), Answer.Yes, 40));
            Assert.AreEqual(-45, s.TotalPoints);
            Assert.AreEqual(0, s.DisplayPoints);
        }

        [Test]
        public void TheoreticalMaximumIs1960()
        {
            // 4 trials at 70, then 16 trials at 70 * 1.5 = 105.
            Assert.AreEqual(1960, GameScorer.TheoreticalMaximum(_cfg));
        }

        [Test]
        public void APerfectFastSessionReachesTheTheoreticalMaximum()
        {
            var s = new GameScorer(_cfg);
            for (int i = 0; i < _cfg.ScoredTrials; i++)
                s.Apply(Result(Target(), Answer.Yes, 400));

            Assert.AreEqual(GameScorer.TheoreticalMaximum(_cfg), s.TotalPoints);
        }

        [Test]
        public void ApplyWritesPointsAndStreakBackOntoTheResult()
        {
            var s = new GameScorer(_cfg);
            var r = Result(Target(), Answer.Yes, 500);
            s.Apply(r);
            Assert.AreEqual(70, r.PointsAwarded);
            Assert.AreEqual(1, r.ComboStreakAfter);
        }
    }
}
