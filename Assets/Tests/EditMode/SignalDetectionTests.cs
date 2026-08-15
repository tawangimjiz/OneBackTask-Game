using System;
using NUnit.Framework;

namespace OneBack.Core.Tests
{
    public class SignalDetectionTests
    {
        private const double Tol = 1e-4;

        [Test]
        public void InverseNormalCdf_AtHalf_IsZero()
        {
            Assert.AreEqual(0.0, SignalDetection.InverseNormalCdf(0.5), 1e-9);
        }

        [Test]
        public void InverseNormalCdf_MatchesKnownQuantiles()
        {
            Assert.AreEqual(1.6448536, SignalDetection.InverseNormalCdf(0.95), Tol);
            Assert.AreEqual(1.9599640, SignalDetection.InverseNormalCdf(0.975), Tol);
            Assert.AreEqual(2.3263479, SignalDetection.InverseNormalCdf(0.99), Tol);
            Assert.AreEqual(-1.6448536, SignalDetection.InverseNormalCdf(0.05), Tol);
            Assert.AreEqual(-2.3263479, SignalDetection.InverseNormalCdf(0.01), Tol);
        }

        [Test]
        public void InverseNormalCdf_IsAntisymmetric()
        {
            foreach (var p in new[] { 0.001, 0.02, 0.1, 0.3, 0.45 })
                Assert.AreEqual(-SignalDetection.InverseNormalCdf(p),
                                 SignalDetection.InverseNormalCdf(1 - p), Tol, $"p={p}");
        }

        [Test]
        public void InverseNormalCdf_RejectsOutOfRange()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => SignalDetection.InverseNormalCdf(0.0));
            Assert.Throws<ArgumentOutOfRangeException>(() => SignalDetection.InverseNormalCdf(1.0));
            Assert.Throws<ArgumentOutOfRangeException>(() => SignalDetection.InverseNormalCdf(-0.1));
            Assert.Throws<ArgumentOutOfRangeException>(() => SignalDetection.InverseNormalCdf(1.5));
        }

        [Test]
        public void DPrime_ForTheSpecWorkedExample_Is1Point76()
        {
            // Spec section 9.1: 5 hits of 6 targets, 2 false alarms of 14 non-targets.
            Assert.AreEqual(1.76, SignalDetection.DPrime(5, 6, 2, 14), 0.005);
        }

        [Test]
        public void Criterion_ForTheSpecWorkedExample_Is0Point09()
        {
            Assert.AreEqual(0.09, SignalDetection.Criterion(5, 6, 2, 14), 0.005);
        }

        [Test]
        public void DPrime_PerfectPerformance_IsFiniteAndHitsTheCeiling()
        {
            double perfect = SignalDetection.DPrime(6, 6, 0, 14);
            Assert.IsFalse(double.IsInfinity(perfect), "log-linear correction must prevent infinity");
            Assert.IsFalse(double.IsNaN(perfect));
            Assert.AreEqual(3.29914, perfect, 0.001);
        }

        [Test]
        public void DPrime_ChanceResponding_IsNearZero()
        {
            // Same proportion of yes-responses to targets and non-targets = no sensitivity.
            Assert.AreEqual(0.0, SignalDetection.DPrime(3, 6, 7, 14), 0.05);
        }

        [Test]
        public void DPrime_AlwaysSayingNo_IsNegativeOrZeroAndFinite()
        {
            double d = SignalDetection.DPrime(0, 6, 0, 14);
            Assert.IsFalse(double.IsInfinity(d));
            Assert.Less(d, 0.5);
        }

        [Test]
        public void Criterion_DetectsYesBias()
        {
            // Many hits AND many false alarms = liberal bias = negative criterion.
            Assert.Less(SignalDetection.Criterion(6, 6, 10, 14), 0.0);
        }

        [Test]
        public void Criterion_DetectsNoBias()
        {
            // Few of both = conservative bias = positive criterion.
            Assert.Greater(SignalDetection.Criterion(1, 6, 0, 14), 0.0);
        }

        [Test]
        public void DPrime_RejectsNegativeHits()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => SignalDetection.DPrime(-1, 6, 2, 14));
        }

        [Test]
        public void DPrime_RejectsNegativeFalseAlarms()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => SignalDetection.DPrime(5, 6, -1, 14));
        }

        [Test]
        public void DPrime_RejectsNegativeValidTargets()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => SignalDetection.DPrime(5, -1, 2, 14));
        }

        [Test]
        public void DPrime_RejectsNegativeValidNonTargets()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => SignalDetection.DPrime(5, 6, 2, -1));
        }

        [Test]
        public void DPrime_RejectsHitsExceedingValidTargets()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => SignalDetection.DPrime(10, 6, 2, 14));
        }

        [Test]
        public void DPrime_RejectsFalseAlarmsExceedingValidNonTargets()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => SignalDetection.DPrime(5, 6, 20, 14));
        }

        [Test]
        public void Criterion_RejectsNegativeHits()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => SignalDetection.Criterion(-1, 6, 2, 14));
        }

        [Test]
        public void Criterion_RejectsNegativeFalseAlarms()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => SignalDetection.Criterion(5, 6, -1, 14));
        }

        [Test]
        public void Criterion_RejectsNegativeValidTargets()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => SignalDetection.Criterion(5, -1, 2, 14));
        }

        [Test]
        public void Criterion_RejectsNegativeValidNonTargets()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => SignalDetection.Criterion(5, 6, 2, -1));
        }

        [Test]
        public void Criterion_RejectsHitsExceedingValidTargets()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => SignalDetection.Criterion(10, 6, 2, 14));
        }

        [Test]
        public void Criterion_RejectsFalseAlarmsExceedingValidNonTargets()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => SignalDetection.Criterion(5, 6, 20, 14));
        }

        [Test]
        public void ValidInputs_DoNotThrowAndProduceCorrectResults()
        {
            // Positive control: baseline (5, 6, 2, 14) does not throw and yields expected values
            double d = SignalDetection.DPrime(5, 6, 2, 14);
            double c = SignalDetection.Criterion(5, 6, 2, 14);
            Assert.AreEqual(1.76, d, 0.005);
            Assert.AreEqual(0.09, c, 0.005);
        }

        [Test]
        public void DesignCeiling_UsesDesignCountsNotSessionCounts()
        {
            Assert.AreEqual(3.29914, SignalDetection.DesignCeiling(6, 14), 0.001);
        }
    }
}
