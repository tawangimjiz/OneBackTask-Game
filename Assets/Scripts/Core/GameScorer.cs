using System;
using System.Collections.Generic;

namespace OneBack.Core
{
    /// <summary>
    /// The patient-facing score. See spec section 7.1.
    ///
    /// Stateful and sequential on purpose: feedback is shown the moment a trial ends, and the
    /// session total must come from the same object that produced each trial's number.
    /// </summary>
    public sealed class GameScorer
    {
        public const int BasePoints = 50;
        public const int SpeedBonusPoints = 20;
        public const int AnticipationPenalty = -15;

        private readonly TierConfig _cfg;
        private readonly ComboTracker _combo = new ComboTracker();

        public GameScorer(TierConfig cfg)
        {
            _cfg = cfg ?? throw new ArgumentNullException(nameof(cfg));
        }

        /// <summary>Raw running total. May be negative if the patient guesses repeatedly.</summary>
        public int TotalPoints { get; private set; }

        /// <summary>What the patient sees. Never negative.</summary>
        public int DisplayPoints => Math.Max(0, TotalPoints);

        public int CurrentStreak => _combo.CurrentStreak;
        public int BestStreak => _combo.BestStreak;

        /// <summary>
        /// Scores one trial, updates the streak, writes the result back onto
        /// <paramref name="result"/>, and returns the points for this trial.
        /// </summary>
        public int Apply(TrialResult result)
        {
            if (result == null) throw new ArgumentNullException(nameof(result));

            int points = ScoreTrial(result);

            TotalPoints += points;
            result.PointsAwarded = points;
            result.ComboStreakAfter = _combo.CurrentStreak;

            return points;
        }

        private int ScoreTrial(TrialResult result)
        {
            switch (result.Outcome)
            {
                // The patient never saw this trial. No points, and their streak survives -
                // penalising them for a browser event would be indefensible.
                case TrialOutcome.Invalidated:
                    return 0;

                // A sub-150ms tap is a guess. Penalised whether or not it landed correctly:
                // this is the case the original spec let through.
                case TrialOutcome.Anticipation:
                    _combo.RegisterIncorrect();
                    return AnticipationPenalty;

                case TrialOutcome.Hit:
                case TrialOutcome.CorrectRejection:
                {
                    _combo.RegisterCorrect();

                    int points = BasePoints;
                    if (result.ResponseTimeMs <= _cfg.FastAnswerMs) points += SpeedBonusPoints;

                    // Multiplier is read AFTER registering, so the fifth consecutive correct
                    // answer is itself multiplied.
                    return (int)(points * _combo.Multiplier);
                }

                // Miss, FalseAlarm, Omission.
                default:
                    _combo.RegisterIncorrect();
                    return 0;
            }
        }

        /// <summary>
        /// The score for a flawless, fast session: every trial correct inside the speed
        /// bonus window, with the combo engaging on trial 5.
        /// </summary>
        public static int TheoreticalMaximum(TierConfig cfg)
        {
            var scorer = new GameScorer(cfg);
            var perfectPlan = new TrialPlan(1, false, true, false, 0, 0);

            for (int i = 0; i < cfg.ScoredTrials; i++)
                scorer.Apply(new TrialResult(perfectPlan, Answer.Yes, 0 + cfg.AnticipationMs,
                                             false, cfg.AnticipationMs));

            return scorer.TotalPoints;
        }

        /// <summary>Convenience for scoring an already-collected block in order.</summary>
        public static GameScorer ScoreAll(TierConfig cfg, IEnumerable<TrialResult> trials)
        {
            var scorer = new GameScorer(cfg);
            foreach (var t in trials) scorer.Apply(t);
            return scorer;
        }
    }
}
