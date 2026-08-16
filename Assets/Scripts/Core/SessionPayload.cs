using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace OneBack.Core
{
    public sealed class ClientDto
    {
        [JsonProperty("platform")] public string Platform { get; set; }
        [JsonProperty("rt_resolution_ms")] public int RtResolutionMs { get; set; }
        [JsonProperty("app_version")] public string AppVersion { get; set; }
    }

    public sealed class TrialDto
    {
        [JsonProperty("sequence_no")] public int SequenceNo { get; set; }
        [JsonProperty("is_practice")] public bool IsPractice { get; set; }
        [JsonProperty("is_target")] public bool IsTarget { get; set; }
        [JsonProperty("is_lure")] public bool IsLure { get; set; }
        [JsonProperty("reference_card")] public string ReferenceCard { get; set; }
        [JsonProperty("probe_card")] public string ProbeCard { get; set; }
        [JsonProperty("player_answer")] public string PlayerAnswer { get; set; }
        [JsonProperty("outcome")] public string Outcome { get; set; }
        [JsonProperty("response_time_ms")] public int ResponseTimeMs { get; set; }

        /// <summary>
        /// How long the probe was actually on screen. Null on an invalidated trial: the tab
        /// was backgrounded and the patient never saw the card, so stamping the nominal
        /// probe duration there would affirmatively claim a display that did not happen.
        /// </summary>
        [JsonProperty("display_time_ms", NullValueHandling = NullValueHandling.Ignore)]
        public int? DisplayTimeMs { get; set; }

        [JsonProperty("points_awarded")] public int PointsAwarded { get; set; }
        [JsonProperty("combo_streak")] public int ComboStreak { get; set; }

        /// <summary>
        /// Wall-clock time the trial's response window closed. Null - and therefore omitted -
        /// when it was never recorded. An unknown timestamp must be absent, never invented:
        /// a plausible fabricated time is indistinguishable from a real one downstream.
        /// </summary>
        [JsonProperty("occurred_at", NullValueHandling = NullValueHandling.Ignore)]
        public DateTime? OccurredAt { get; set; }
    }

    public sealed class GameScoreDto
    {
        [JsonProperty("total_points")] public int TotalPoints { get; set; }
        [JsonProperty("max_possible")] public int MaxPossible { get; set; }
        [JsonProperty("best_streak")] public int BestStreak { get; set; }
    }

    public sealed class ClinicalDto
    {
        [JsonProperty("hits")] public int Hits { get; set; }
        [JsonProperty("misses")] public int Misses { get; set; }
        [JsonProperty("false_alarms")] public int FalseAlarms { get; set; }
        [JsonProperty("correct_rejections")] public int CorrectRejections { get; set; }
        [JsonProperty("omissions")] public int Omissions { get; set; }
        [JsonProperty("anticipations")] public int Anticipations { get; set; }
        [JsonProperty("invalidated")] public int Invalidated { get; set; }
        [JsonProperty("valid_trials")] public int ValidTrials { get; set; }
        [JsonProperty("accuracy_percent")] public double AccuracyPercent { get; set; }
        [JsonProperty("d_prime")] public double DPrime { get; set; }
        [JsonProperty("criterion_c")] public double CriterionC { get; set; }
        [JsonProperty("mean_rt_ms")] public double MeanRtMs { get; set; }
        [JsonProperty("median_rt_ms")] public double MedianRtMs { get; set; }

        [JsonProperty("lure_false_alarm_rate", NullValueHandling = NullValueHandling.Ignore)]
        public double? LureFalseAlarmRate { get; set; }

        [JsonProperty("normalized_score")] public int NormalizedScore { get; set; }
        [JsonProperty("data_quality")] public string DataQuality { get; set; }
    }

    public sealed class SessionPayload
    {
        [JsonProperty("session_id")] public string SessionId { get; set; }
        [JsonProperty("patient_id")] public string PatientId { get; set; }
        [JsonProperty("game_code")] public string GameCode { get; set; }
        [JsonProperty("difficulty_tier")] public int DifficultyTier { get; set; }

        [JsonProperty("tier_defaulted", DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool TierDefaulted { get; set; }

        [JsonProperty("n_back")] public int NBack { get; set; }
        [JsonProperty("presentation")] public string Presentation { get; set; }
        [JsonProperty("sequence_seed")] public int SequenceSeed { get; set; }
        [JsonProperty("started_at")] public DateTime StartedAt { get; set; }
        [JsonProperty("ended_at")] public DateTime EndedAt { get; set; }
        [JsonProperty("session_status")] public string SessionStatus { get; set; }
        [JsonProperty("client")] public ClientDto Client { get; set; }
        [JsonProperty("trials")] public List<TrialDto> Trials { get; set; }
        [JsonProperty("game_score")] public GameScoreDto GameScore { get; set; }
        [JsonProperty("clinical")] public ClinicalDto Clinical { get; set; }
    }

    /// <summary>Everything the builder needs. Assembled by SessionController at session end.</summary>
    public sealed class SessionPayloadInput
    {
        public string SessionId { get; set; }
        public string PatientId { get; set; }
        public int Tier { get; set; }
        public bool TierDefaulted { get; set; }
        public TierConfig Config { get; set; }
        public int Seed { get; set; }
        public DateTime StartedAt { get; set; }
        public DateTime EndedAt { get; set; }

        /// <summary>"completed" or "abandoned".</summary>
        public string SessionStatus { get; set; }

        public string AppVersion { get; set; }

        /// <summary>Practice and scored trials, in the order they were run.</summary>
        public IReadOnlyList<TrialResult> AllTrials { get; set; }

        public int TotalPoints { get; set; }
        public int BestStreak { get; set; }

        /// <summary>
        /// Maps a deck index to its display name for telemetry. Injected because Core cannot
        /// see sprites. Defaults to the raw index when not supplied.
        /// </summary>
        public Func<int, string> CardNamer { get; set; }
    }

    /// <summary>
    /// Assembles the outbound payload. Practice trials are transmitted but never reach the
    /// clinical block - see spec section 9.1.
    /// </summary>
    public static class PayloadBuilder
    {
        /// <summary>Browser frame-locked timing. The data states its own precision.</summary>
        public const int WebGlRtResolutionMs = 16;

        public static SessionPayload Build(SessionPayloadInput input)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));
            if (input.Config == null) throw new ArgumentNullException(nameof(input.Config));

            var trials = input.AllTrials ?? new List<TrialResult>();
            var namer = input.CardNamer ?? (i => i.ToString());

            var scored = trials.Where(t => !t.Plan.IsPractice).ToList();
            var clinical = ClinicalScorer.Compute(input.Config, scored);

            return new SessionPayload
            {
                SessionId = input.SessionId,
                PatientId = input.PatientId,
                GameCode = "ONE_BACK_TASK",
                DifficultyTier = input.Tier,
                TierDefaulted = input.TierDefaulted,
                NBack = input.Config.NBack,
                Presentation = input.Config.Presentation == PresentationMode.SingleCard
                    ? "single_card"
                    : "reshow_reference",
                SequenceSeed = input.Seed,
                StartedAt = input.StartedAt,
                EndedAt = input.EndedAt,
                SessionStatus = input.SessionStatus,

                Client = new ClientDto
                {
                    Platform = "webgl",
                    RtResolutionMs = WebGlRtResolutionMs,
                    AppVersion = input.AppVersion
                },

                Trials = trials.Select(t => new TrialDto
                {
                    SequenceNo = t.Plan.SequenceNo,
                    IsPractice = t.Plan.IsPractice,
                    IsTarget = t.Plan.IsTarget,
                    IsLure = t.Plan.IsLure,
                    ReferenceCard = namer(t.Plan.ReferenceCardIndex),
                    ProbeCard = namer(t.Plan.ProbeCardIndex),
                    PlayerAnswer = t.AnswerCode,
                    Outcome = t.OutcomeCode,
                    ResponseTimeMs = t.ResponseTimeMs,
                    DisplayTimeMs = t.Outcome == TrialOutcome.Invalidated
                        ? (int?)null
                        : input.Config.ProbeMs,
                    PointsAwarded = t.PointsAwarded,
                    ComboStreak = t.ComboStreakAfter,
                    OccurredAt = t.OccurredAt == default ? (DateTime?)null : t.OccurredAt
                }).ToList(),

                GameScore = new GameScoreDto
                {
                    TotalPoints = input.TotalPoints,
                    MaxPossible = GameScorer.TheoreticalMaximum(input.Config),
                    BestStreak = input.BestStreak
                },

                Clinical = new ClinicalDto
                {
                    Hits = clinical.Hits,
                    Misses = clinical.Misses,
                    FalseAlarms = clinical.FalseAlarms,
                    CorrectRejections = clinical.CorrectRejections,
                    Omissions = clinical.Omissions,
                    Anticipations = clinical.Anticipations,
                    Invalidated = clinical.Invalidated,
                    ValidTrials = clinical.ValidTrials,
                    AccuracyPercent = clinical.AccuracyPercent,
                    DPrime = clinical.DPrime,
                    CriterionC = clinical.CriterionC,
                    MeanRtMs = clinical.MeanRtMs,
                    MedianRtMs = clinical.MedianRtMs,
                    LureFalseAlarmRate = clinical.LureFalseAlarmRate,
                    NormalizedScore = clinical.NormalizedScore,
                    DataQuality = clinical.DataQuality
                }
            };
        }
    }
}
