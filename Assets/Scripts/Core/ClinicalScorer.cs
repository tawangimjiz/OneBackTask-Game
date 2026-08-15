using System;
using System.Collections.Generic;
using System.Linq;

namespace OneBack.Core
{
    /// <summary>The platform-facing result of one session. See spec section 7.2.</summary>
    public sealed class ClinicalSummary
    {
        public int Hits { get; set; }
        public int Misses { get; set; }
        public int FalseAlarms { get; set; }
        public int CorrectRejections { get; set; }
        public int Omissions { get; set; }
        public int Anticipations { get; set; }
        public int Invalidated { get; set; }

        /// <summary>Trials contributing to accuracy and d-prime.</summary>
        public int ValidTrials { get; set; }

        public double AccuracyPercent { get; set; }
        public double DPrime { get; set; }
        public double CriterionC { get; set; }
        public double MeanRtMs { get; set; }
        public double MedianRtMs { get; set; }

        /// <summary>Null when the tier schedules no lures.</summary>
        public double? LureFalseAlarmRate { get; set; }

        public int NormalizedScore { get; set; }

        /// <summary>"ok" or "low".</summary>
        public string DataQuality { get; set; }
    }

    /// <summary>
    /// Computes the clinical result. Deliberately knows nothing about points, combo or
    /// speed bonuses - see spec section 7. Two patients with the same accuracy must get the
    /// same number here regardless of how their correct answers were ordered.
    /// </summary>
    public static class ClinicalScorer
    {
        /// <summary>Weight given to d-prime in the normalized score. See spec 7.3.</summary>
        private const double DPrimeWeight = 0.6;
        private const double AccuracyWeight = 0.4;

        /// <summary>Above this share of unusable trials the session is flagged.</summary>
        private const double DataQualityThreshold = 0.25;

        public static ClinicalSummary Compute(TierConfig cfg, IReadOnlyList<TrialResult> scoredTrials)
        {
            if (cfg == null) throw new ArgumentNullException(nameof(cfg));
            if (scoredTrials == null) throw new ArgumentNullException(nameof(scoredTrials));

            if (scoredTrials.Any(t => t.Plan.IsPractice))
                throw new ArgumentException(
                    "Practice trials must be filtered out before clinical scoring.",
                    nameof(scoredTrials));

            var s = new ClinicalSummary
            {
                Hits = scoredTrials.Count(t => t.Outcome == TrialOutcome.Hit),
                Misses = scoredTrials.Count(t => t.Outcome == TrialOutcome.Miss),
                FalseAlarms = scoredTrials.Count(t => t.Outcome == TrialOutcome.FalseAlarm),
                CorrectRejections = scoredTrials.Count(t => t.Outcome == TrialOutcome.CorrectRejection),
                Omissions = scoredTrials.Count(t => t.Outcome == TrialOutcome.Omission),
                Anticipations = scoredTrials.Count(t => t.Outcome == TrialOutcome.Anticipation),
                Invalidated = scoredTrials.Count(t => t.Outcome == TrialOutcome.Invalidated)
            };

            int validTargets = s.Hits + s.Misses;
            int validNonTargets = s.FalseAlarms + s.CorrectRejections;
            s.ValidTrials = validTargets + validNonTargets;

            s.AccuracyPercent = s.ValidTrials == 0
                ? 0.0
                : (s.Hits + s.CorrectRejections) * 100.0 / s.ValidTrials;

            if (s.ValidTrials == 0)
            {
                s.DPrime = 0.0;
                s.CriterionC = 0.0;
            }
            else
            {
                s.DPrime = SignalDetection.DPrime(s.Hits, validTargets, s.FalseAlarms, validNonTargets);
                s.CriterionC = SignalDetection.Criterion(s.Hits, validTargets, s.FalseAlarms, validNonTargets);
            }

            var correctRts = scoredTrials
                .Where(t => t.IsCorrect)
                .Select(t => (double)t.ResponseTimeMs)
                .OrderBy(x => x)
                .ToList();

            s.MeanRtMs = correctRts.Count == 0 ? 0.0 : correctRts.Average();
            s.MedianRtMs = Median(correctRts);

            s.LureFalseAlarmRate = ComputeLureFalseAlarmRate(scoredTrials);

            // Normalised against the DESIGN ceiling, not this session's. A session with
            // omissions has fewer valid trials and a lower natural ceiling; normalising
            // against that would reward the patient who responded least.
            double ceiling = SignalDetection.DesignCeiling(cfg.TargetCount, cfg.NonTargetCount);
            double raw = DPrimeWeight * (s.DPrime / ceiling)
                       + AccuracyWeight * (s.AccuracyPercent / 100.0);
            s.NormalizedScore = (int)Math.Round(Clamp(raw, 0.0, 1.0) * 100.0,
                                                MidpointRounding.AwayFromZero);

            int unusable = s.Omissions + s.Anticipations + s.Invalidated;
            int total = scoredTrials.Count;
            s.DataQuality = total == 0 || unusable > total * DataQualityThreshold ? "low" : "ok";

            return s;
        }

        private static double? ComputeLureFalseAlarmRate(IReadOnlyList<TrialResult> trials)
        {
            var lures = trials.Where(t => t.Plan.IsLure && t.CountsTowardValidPool).ToList();
            if (lures.Count == 0) return null;
            return lures.Count(t => t.Outcome == TrialOutcome.FalseAlarm) / (double)lures.Count;
        }

        private static double Median(IReadOnlyList<double> sorted)
        {
            if (sorted.Count == 0) return 0.0;
            int mid = sorted.Count / 2;
            return sorted.Count % 2 == 1
                ? sorted[mid]
                : (sorted[mid - 1] + sorted[mid]) / 2.0;
        }

        private static double Clamp(double v, double min, double max) =>
            v < min ? min : v > max ? max : v;
    }
}
