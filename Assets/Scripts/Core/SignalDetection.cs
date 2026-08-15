using System;

namespace OneBack.Core
{
    /// <summary>
    /// Signal detection theory measures. See spec section 7.2.
    ///
    /// Every rate uses the log-linear correction (add 0.5 to each count, 1 to each total),
    /// which keeps d-prime finite when a patient scores perfectly or not at all. Without it,
    /// a hit rate of 1.0 sends Z to infinity and the session produces no usable number.
    /// </summary>
    public static class SignalDetection
    {
        private static readonly double[] A =
        {
            -3.969683028665376e+01,  2.209460984245205e+02, -2.759285104469687e+02,
             1.383577518672690e+02, -3.066479806614716e+01,  2.506628277459239e+00
        };

        private static readonly double[] B =
        {
            -5.447609879822406e+01,  1.615858368580409e+02, -1.556989798598866e+02,
             6.680131188771972e+01, -1.328068155288572e+01
        };

        private static readonly double[] C =
        {
            -7.784894002430293e-03, -3.223964580411365e-01, -2.400758277161838e+00,
            -2.549732539343734e+00,  4.374664141464968e+00,  2.938163982698783e+00
        };

        private static readonly double[] D =
        {
             7.784695709041462e-03,  3.224671290700398e-01,  2.445134137142996e+00,
             3.754408661907416e+00
        };

        private const double PLow = 0.02425;
        private const double PHigh = 1.0 - PLow;

        /// <summary>
        /// Quantile function of the standard normal distribution (probit).
        /// Acklam's rational approximation, |error| &lt; 1.15e-9.
        /// </summary>
        public static double InverseNormalCdf(double p)
        {
            if (p <= 0.0 || p >= 1.0 || double.IsNaN(p))
                throw new ArgumentOutOfRangeException(nameof(p), p, "p must be strictly between 0 and 1");

            double q, r;

            if (p < PLow)
            {
                q = Math.Sqrt(-2.0 * Math.Log(p));
                return (((((C[0] * q + C[1]) * q + C[2]) * q + C[3]) * q + C[4]) * q + C[5]) /
                        ((((D[0] * q + D[1]) * q + D[2]) * q + D[3]) * q + 1.0);
            }

            if (p <= PHigh)
            {
                q = p - 0.5;
                r = q * q;
                return (((((A[0] * r + A[1]) * r + A[2]) * r + A[3]) * r + A[4]) * r + A[5]) * q /
                       (((((B[0] * r + B[1]) * r + B[2]) * r + B[3]) * r + B[4]) * r + 1.0);
            }

            q = Math.Sqrt(-2.0 * Math.Log(1.0 - p));
            return -(((((C[0] * q + C[1]) * q + C[2]) * q + C[3]) * q + C[4]) * q + C[5]) /
                     ((((D[0] * q + D[1]) * q + D[2]) * q + D[3]) * q + 1.0);
        }

        private static void ValidateInputCounts(int hits, int validTargets, int falseAlarms, int validNonTargets)
        {
            if (validTargets < 0)
                throw new ArgumentOutOfRangeException(nameof(validTargets), validTargets, "validTargets must be non-negative");
            if (validNonTargets < 0)
                throw new ArgumentOutOfRangeException(nameof(validNonTargets), validNonTargets, "validNonTargets must be non-negative");
            if (hits < 0)
                throw new ArgumentOutOfRangeException(nameof(hits), hits, "hits must be non-negative");
            if (falseAlarms < 0)
                throw new ArgumentOutOfRangeException(nameof(falseAlarms), falseAlarms, "falseAlarms must be non-negative");
            if (hits > validTargets)
                throw new ArgumentOutOfRangeException(nameof(hits), hits, $"hits ({hits}) cannot exceed validTargets ({validTargets})");
            if (falseAlarms > validNonTargets)
                throw new ArgumentOutOfRangeException(nameof(falseAlarms), falseAlarms, $"falseAlarms ({falseAlarms}) cannot exceed validNonTargets ({validNonTargets})");
        }

        private static double HitRate(int hits, int validTargets) =>
            (hits + 0.5) / (validTargets + 1.0);

        private static double FalseAlarmRate(int falseAlarms, int validNonTargets) =>
            (falseAlarms + 0.5) / (validNonTargets + 1.0);

        /// <summary>
        /// Sensitivity: Z(hit rate) - Z(false alarm rate).
        ///
        /// Denominators come from VALID trial counts, not the design counts. Omissions,
        /// anticipations and invalidated trials remove trials from the pool; using the full
        /// session counts here would inflate d-prime on any session that had them.
        /// </summary>
        public static double DPrime(int hits, int validTargets, int falseAlarms, int validNonTargets)
        {
            ValidateInputCounts(hits, validTargets, falseAlarms, validNonTargets);

            return InverseNormalCdf(HitRate(hits, validTargets))
                 - InverseNormalCdf(FalseAlarmRate(falseAlarms, validNonTargets));
        }

        /// <summary>
        /// Response bias: -0.5 * (Z(H) + Z(FA)).
        /// Positive means conservative (biased toward No), negative means liberal (biased
        /// toward Yes). This is what catches the patient who simply answers No to everything.
        /// </summary>
        public static double Criterion(int hits, int validTargets, int falseAlarms, int validNonTargets)
        {
            ValidateInputCounts(hits, validTargets, falseAlarms, validNonTargets);

            return -0.5 * (InverseNormalCdf(HitRate(hits, validTargets))
                         + InverseNormalCdf(FalseAlarmRate(falseAlarms, validNonTargets)));
        }

        /// <summary>
        /// The maximum d-prime this study design can produce: every target hit, no false alarms.
        ///
        /// Always call this with the DESIGN counts (6 and 14), never a session's actual valid
        /// counts. A session with omissions has fewer valid trials and therefore a lower
        /// natural ceiling - normalising against that would hand an easier scale to the
        /// patient who responded least.
        /// </summary>
        public static double DesignCeiling(int targetCount, int nonTargetCount) =>
            DPrime(targetCount, targetCount, 0, nonTargetCount);
    }
}
