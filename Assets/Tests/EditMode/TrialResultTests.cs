using NUnit.Framework;

namespace OneBack.Core.Tests
{
    public class TrialResultTests
    {
        private const int Anticipation = 150;

        private static TrialPlan Target() =>
            new TrialPlan(1, false, isTarget: true, isLure: false, referenceCardIndex: 5, probeCardIndex: 5);

        private static TrialPlan NonTarget() =>
            new TrialPlan(1, false, isTarget: false, isLure: false, referenceCardIndex: 5, probeCardIndex: 9);

        [Test]
        public void TargetAnsweredYes_IsHit()
        {
            Assert.AreEqual(TrialOutcome.Hit,
                TrialResult.Classify(Target(), Answer.Yes, 800, false, Anticipation));
        }

        [Test]
        public void TargetAnsweredNo_IsMiss()
        {
            Assert.AreEqual(TrialOutcome.Miss,
                TrialResult.Classify(Target(), Answer.No, 800, false, Anticipation));
        }

        [Test]
        public void NonTargetAnsweredYes_IsFalseAlarm()
        {
            Assert.AreEqual(TrialOutcome.FalseAlarm,
                TrialResult.Classify(NonTarget(), Answer.Yes, 800, false, Anticipation));
        }

        [Test]
        public void NonTargetAnsweredNo_IsCorrectRejection()
        {
            Assert.AreEqual(TrialOutcome.CorrectRejection,
                TrialResult.Classify(NonTarget(), Answer.No, 800, false, Anticipation));
        }

        [Test]
        public void NoAnswer_IsOmission_ForBothTrialTypes()
        {
            Assert.AreEqual(TrialOutcome.Omission,
                TrialResult.Classify(Target(), Answer.None, -1, false, Anticipation));
            Assert.AreEqual(TrialOutcome.Omission,
                TrialResult.Classify(NonTarget(), Answer.None, -1, false, Anticipation));
        }

        [Test]
        public void FastAnswer_IsAnticipation_EvenWhenItWouldHaveBeenCorrect()
        {
            Assert.AreEqual(TrialOutcome.Anticipation,
                TrialResult.Classify(Target(), Answer.Yes, 100, false, Anticipation));
            Assert.AreEqual(TrialOutcome.Anticipation,
                TrialResult.Classify(NonTarget(), Answer.No, 42, false, Anticipation));
        }

        [Test]
        public void AnticipationBoundary_IsExclusive()
        {
            // 149ms is anticipation, 150ms is a real response.
            Assert.AreEqual(TrialOutcome.Anticipation,
                TrialResult.Classify(Target(), Answer.Yes, 149, false, Anticipation));
            Assert.AreEqual(TrialOutcome.Hit,
                TrialResult.Classify(Target(), Answer.Yes, 150, false, Anticipation));
        }

        [Test]
        public void Invalidated_OutranksEveryOtherClassification()
        {
            Assert.AreEqual(TrialOutcome.Invalidated,
                TrialResult.Classify(Target(), Answer.Yes, 800, true, Anticipation));
            Assert.AreEqual(TrialOutcome.Invalidated,
                TrialResult.Classify(Target(), Answer.None, -1, true, Anticipation));
            Assert.AreEqual(TrialOutcome.Invalidated,
                TrialResult.Classify(NonTarget(), Answer.Yes, 10, true, Anticipation));
        }

        [Test]
        public void ConstructorClassifiesOnCreation()
        {
            var r = new TrialResult(NonTarget(), Answer.No, 487, false, Anticipation);
            Assert.AreEqual(TrialOutcome.CorrectRejection, r.Outcome);
            Assert.AreEqual(487, r.ResponseTimeMs);
        }

        [Test]
        public void CorrectHelper_IsTrueOnlyForHitsAndCorrectRejections()
        {
            Assert.IsTrue(new TrialResult(Target(), Answer.Yes, 800, false, Anticipation).IsCorrect);
            Assert.IsTrue(new TrialResult(NonTarget(), Answer.No, 800, false, Anticipation).IsCorrect);
            Assert.IsFalse(new TrialResult(Target(), Answer.No, 800, false, Anticipation).IsCorrect);
            Assert.IsFalse(new TrialResult(NonTarget(), Answer.Yes, 800, false, Anticipation).IsCorrect);
            Assert.IsFalse(new TrialResult(Target(), Answer.None, -1, false, Anticipation).IsCorrect);
            Assert.IsFalse(new TrialResult(Target(), Answer.Yes, 50, false, Anticipation).IsCorrect);
            Assert.IsFalse(new TrialResult(Target(), Answer.Yes, 800, true, Anticipation).IsCorrect);
        }

        [Test]
        public void CountsTowardValidPool_ExcludesOmissionAnticipationAndInvalidated()
        {
            Assert.IsTrue(new TrialResult(Target(), Answer.Yes, 800, false, Anticipation).CountsTowardValidPool);
            Assert.IsTrue(new TrialResult(Target(), Answer.No, 800, false, Anticipation).CountsTowardValidPool);
            Assert.IsTrue(new TrialResult(NonTarget(), Answer.Yes, 800, false, Anticipation).CountsTowardValidPool);
            Assert.IsTrue(new TrialResult(NonTarget(), Answer.No, 800, false, Anticipation).CountsTowardValidPool);
            Assert.IsFalse(new TrialResult(Target(), Answer.None, -1, false, Anticipation).CountsTowardValidPool);
            Assert.IsFalse(new TrialResult(Target(), Answer.Yes, 50, false, Anticipation).CountsTowardValidPool);
            Assert.IsFalse(new TrialResult(Target(), Answer.Yes, 800, true, Anticipation).CountsTowardValidPool);
        }
    }
}
