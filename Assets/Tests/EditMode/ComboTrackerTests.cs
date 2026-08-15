using NUnit.Framework;

namespace OneBack.Core.Tests
{
    public class ComboTrackerTests
    {
        [Test]
        public void StartsAtZeroWithNoCombo()
        {
            var c = new ComboTracker();
            Assert.AreEqual(0, c.CurrentStreak);
            Assert.AreEqual(0, c.BestStreak);
            Assert.IsFalse(c.IsComboActive);
            Assert.AreEqual(1.0, c.Multiplier, 1e-9);
        }

        [Test]
        public void ComboActivatesAtExactlyFive()
        {
            var c = new ComboTracker();
            for (int i = 0; i < 4; i++) c.RegisterCorrect();
            Assert.IsFalse(c.IsComboActive, "four in a row must not trigger the combo");
            Assert.AreEqual(1.0, c.Multiplier, 1e-9);

            c.RegisterCorrect();
            Assert.AreEqual(5, c.CurrentStreak);
            Assert.IsTrue(c.IsComboActive, "the fifth correct answer triggers the combo");
            Assert.AreEqual(1.5, c.Multiplier, 1e-9);
        }

        [Test]
        public void ComboPersistsBeyondFive()
        {
            var c = new ComboTracker();
            for (int i = 0; i < 9; i++) c.RegisterCorrect();
            Assert.AreEqual(9, c.CurrentStreak);
            Assert.IsTrue(c.IsComboActive);
            Assert.AreEqual(1.5, c.Multiplier, 1e-9);
        }

        [Test]
        public void IncorrectResetsStreakAndCombo()
        {
            var c = new ComboTracker();
            for (int i = 0; i < 6; i++) c.RegisterCorrect();
            c.RegisterIncorrect();
            Assert.AreEqual(0, c.CurrentStreak);
            Assert.IsFalse(c.IsComboActive);
            Assert.AreEqual(1.0, c.Multiplier, 1e-9);
        }

        [Test]
        public void BestStreakSurvivesAReset()
        {
            var c = new ComboTracker();
            for (int i = 0; i < 7; i++) c.RegisterCorrect();
            c.RegisterIncorrect();
            c.RegisterCorrect();
            Assert.AreEqual(1, c.CurrentStreak);
            Assert.AreEqual(7, c.BestStreak);
        }
    }
}
