using System;

namespace OneBack.Core
{
    /// <summary>One executed trial. Classification happens once, at construction.</summary>
    public sealed class TrialResult
    {
        public TrialPlan Plan { get; }
        public Answer Answer { get; }

        /// <summary>Milliseconds from prompt paint to tap. -1 when no answer was given.</summary>
        public int ResponseTimeMs { get; }

        /// <summary>The tab lost visibility mid-trial: the patient never saw the card.</summary>
        public bool Invalidated { get; }

        public TrialOutcome Outcome { get; }

        /// <summary>Assigned by GameScorer as the session runs.</summary>
        public int PointsAwarded { get; set; }

        /// <summary>Streak value immediately after this trial was scored.</summary>
        public int ComboStreakAfter { get; set; }

        /// <summary>
        /// When this trial BEGAN, in UTC. Stamped by TrialRunner at the top of Run(), before the
        /// first card is shown - not when the response window closed, which on Tier 1 would be up
        /// to 9.5 s later and would make the spacing of an audit trail a function of how fast the
        /// patient answered. Default(DateTime) means "never recorded", which SessionPayload maps to
        /// a null rather than to year 1.
        /// </summary>
        public DateTime OccurredAt { get; set; }

        /// <summary>
        /// Presses that landed after this trial began but before its prompt opened - during the
        /// reference, blank or probe phase. Set by TrialRunner; 0 when the patient waited.
        ///
        /// These are NOT responses and do not affect Outcome, Answer or ResponseTimeMs: the prompt
        /// was not on screen, so nothing was being answered. They are recorded because discarding
        /// them makes impulsivity invisible - an impulsive patient taps early, nothing happens, the
        /// prompt opens, they tap again, and the trial then reports a clean normal reaction time.
        /// Not yet emitted in telemetry; SessionPayload's contract is fixed by its own tests, so
        /// adding a field there is a deliberate change, not a side effect of this one.
        /// </summary>
        public int PrePromptTapCount { get; set; }

        public TrialResult(TrialPlan plan, Answer answer, int responseTimeMs,
                           bool invalidated, int anticipationMs)
        {
            Plan = plan;
            Answer = answer;
            ResponseTimeMs = responseTimeMs;
            Invalidated = invalidated;
            Outcome = Classify(plan, answer, responseTimeMs, invalidated, anticipationMs);
        }

        /// <summary>
        /// Places a trial in exactly one bucket. See spec section 6.6.
        ///
        /// Order matters. Invalidated outranks everything - the patient never saw the card,
        /// so nothing about their response means anything. Anticipation outranks the
        /// signal-detection buckets, because a sub-150ms tap is a guess whether or not it
        /// happened to land on the right answer.
        /// </summary>
        public static TrialOutcome Classify(TrialPlan plan, Answer answer, int rtMs,
                                            bool invalidated, int anticipationMs)
        {
            if (invalidated) return TrialOutcome.Invalidated;
            if (answer == Answer.None) return TrialOutcome.Omission;
            if (rtMs < anticipationMs) return TrialOutcome.Anticipation;

            if (plan.IsTarget)
                return answer == Answer.Yes ? TrialOutcome.Hit : TrialOutcome.Miss;

            return answer == Answer.Yes ? TrialOutcome.FalseAlarm : TrialOutcome.CorrectRejection;
        }

        /// <summary>Correct in the scoring sense: a hit or a correct rejection, nothing else.</summary>
        public bool IsCorrect =>
            Outcome == TrialOutcome.Hit || Outcome == TrialOutcome.CorrectRejection;

        /// <summary>
        /// Whether this trial contributes to accuracy and d-prime. Omissions, anticipations
        /// and invalidated trials are excluded from both.
        /// </summary>
        public bool CountsTowardValidPool =>
            Outcome == TrialOutcome.Hit || Outcome == TrialOutcome.Miss ||
            Outcome == TrialOutcome.FalseAlarm || Outcome == TrialOutcome.CorrectRejection;

        /// <summary>The snake_case string sent in telemetry.</summary>
        public string OutcomeCode
        {
            get
            {
                switch (Outcome)
                {
                    case TrialOutcome.Hit: return "hit";
                    case TrialOutcome.Miss: return "miss";
                    case TrialOutcome.FalseAlarm: return "false_alarm";
                    case TrialOutcome.CorrectRejection: return "correct_rejection";
                    case TrialOutcome.Omission: return "omission";
                    case TrialOutcome.Anticipation: return "anticipation";
                    case TrialOutcome.Invalidated: return "invalidated";
                    default:
                        throw new ArgumentOutOfRangeException(
                            nameof(Outcome), Outcome,
                            "Unmapped TrialOutcome - add its telemetry code before using it.");
                }
            }
        }

        /// <summary>The snake_case answer sent in telemetry. Null when no answer was given.</summary>
        public string AnswerCode =>
            Answer == Answer.Yes ? "yes" : Answer == Answer.No ? "no" : null;
    }
}
