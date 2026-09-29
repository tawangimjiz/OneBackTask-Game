using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace OneBack.Core.Tests
{
    public class SessionPayloadTests
    {
        private TierConfig _cfg;

        [SetUp]
        public void SetUp() => _cfg = TierConfig.ForTier(5);

        private TrialResult Trial(bool isPractice, bool isTarget, bool isLure, Answer answer, int rt)
        {
            var plan = new TrialPlan(1, isPractice, isTarget, isLure, 9, isTarget ? 9 : 13);
            var r = new TrialResult(plan, answer, rt, false, _cfg.AnticipationMs);
            r.PointsAwarded = 50;
            r.ComboStreakAfter = 1;
            return r;
        }

        private SessionPayloadInput Input(IReadOnlyList<TrialResult> trials) => new SessionPayloadInput
        {
            SessionId = "11111111-2222-3333-4444-555555555555",
            PatientId = "b2d4f6a8",
            Tier = 5,
            TierDefaulted = false,
            Config = _cfg,
            Seed = 483920175,
            StartedAt = new DateTime(2026, 8, 15, 10, 0, 0, DateTimeKind.Utc),
            EndedAt = new DateTime(2026, 8, 15, 10, 2, 30, DateTimeKind.Utc),
            SessionStatus = "completed",
            AppVersion = "1.0.0",
            AllTrials = trials,
            TotalPoints = 1340,
            BestStreak = 7
        };

        [Test]
        public void PayloadCarriesSessionIdentityAndTierSemantics()
        {
            var p = PayloadBuilder.Build(Input(new List<TrialResult>
            {
                Trial(false, false, false, Answer.No, 487)
            }));

            Assert.AreEqual("ONE_BACK_TASK", p.GameCode);
            Assert.AreEqual(5, p.DifficultyTier);
            Assert.AreEqual(2, p.NBack);
            Assert.AreEqual("single_card", p.Presentation);
            Assert.AreEqual(483920175, p.SequenceSeed);
            Assert.AreEqual(16, p.Client.RtResolutionMs);
            Assert.AreEqual("webgl", p.Client.Platform);
        }

        [Test]
        public void TierOneReportsReshowReferencePresentation()
        {
            var input = Input(new List<TrialResult>());
            input.Tier = 1;
            input.Config = TierConfig.ForTier(1);
            Assert.AreEqual("reshow_reference", PayloadBuilder.Build(input).Presentation);
        }

        [Test]
        public void PracticeTrialsAppearInTrialsButAreExcludedFromClinicalScoring()
        {
            var trials = new List<TrialResult>
            {
                Trial(true,  true,  false, Answer.Yes, 900),   // practice
                Trial(false, true,  false, Answer.Yes, 800),   // scored hit
                Trial(false, false, false, Answer.No,  700)    // scored correct rejection
            };

            var p = PayloadBuilder.Build(Input(trials));

            Assert.AreEqual(3, p.Trials.Count, "all trials are transmitted");
            Assert.AreEqual(1, p.Clinical.Hits, "only scored trials reach the clinical block");
            Assert.AreEqual(1, p.Clinical.CorrectRejections);
            Assert.AreEqual(2, p.Clinical.ValidTrials);
        }

        [Test]
        public void TrialDtoCarriesEveryPerTrialFlag()
        {
            var p = PayloadBuilder.Build(Input(new List<TrialResult>
            {
                Trial(false, false, true, Answer.Yes, 300)
            }));

            var t = p.Trials[0];
            Assert.IsFalse(t.IsPractice);
            Assert.IsFalse(t.IsTarget);
            Assert.IsTrue(t.IsLure);
            Assert.AreEqual("yes", t.PlayerAnswer);
            Assert.AreEqual("false_alarm", t.Outcome);
            Assert.AreEqual(300, t.ResponseTimeMs);
        }

        [Test]
        public void OmittedTrialSerialisesANullAnswer()
        {
            var p = PayloadBuilder.Build(Input(new List<TrialResult>
            {
                Trial(false, true, false, Answer.None, -1)
            }));

            Assert.IsNull(p.Trials[0].PlayerAnswer);
            Assert.AreEqual("omission", p.Trials[0].Outcome);
        }

        [Test]
        public void GameScoreBlockCarriesTotalAndTheoreticalMaximum()
        {
            var p = PayloadBuilder.Build(Input(new List<TrialResult>()));
            Assert.AreEqual(1340, p.GameScore.TotalPoints);
            Assert.AreEqual(1960, p.GameScore.MaxPossible);
            Assert.AreEqual(7, p.GameScore.BestStreak);
        }

        [Test]
        public void SerialisesToSnakeCaseJson()
        {
            var p = PayloadBuilder.Build(Input(new List<TrialResult>
            {
                Trial(false, false, false, Answer.No, 487)
            }));

            var o = JObject.Parse(JsonConvert.SerializeObject(p));

            Assert.IsNotNull(o["session_id"]);
            Assert.IsNotNull(o["patient_id"]);
            Assert.IsNotNull(o["game_code"]);
            Assert.IsNotNull(o["difficulty_tier"]);
            Assert.IsNotNull(o["n_back"]);
            Assert.IsNotNull(o["sequence_seed"]);
            Assert.IsNotNull(o["client"]["rt_resolution_ms"]);
            Assert.IsNotNull(o["trials"][0]["is_lure"]);
            Assert.IsNotNull(o["trials"][0]["response_time_ms"]);
            Assert.IsNotNull(o["game_score"]["total_points"]);
            Assert.IsNotNull(o["clinical"]["d_prime"]);
            Assert.IsNotNull(o["clinical"]["normalized_score"]);
            Assert.IsNotNull(o["clinical"]["data_quality"]);
        }

        [Test]
        public void TierDefaultedFlagIsOmittedWhenFalseAndPresentWhenTrue()
        {
            var normal = JObject.Parse(JsonConvert.SerializeObject(
                PayloadBuilder.Build(Input(new List<TrialResult>()))));
            Assert.IsNull(normal["tier_defaulted"]);

            var input = Input(new List<TrialResult>());
            input.TierDefaulted = true;
            var defaulted = JObject.Parse(JsonConvert.SerializeObject(PayloadBuilder.Build(input)));
            Assert.AreEqual(true, defaulted["tier_defaulted"].Value<bool>());
        }

        [Test]
        public void RoundTripsThroughJsonWithoutLoss()
        {
            var original = PayloadBuilder.Build(Input(new List<TrialResult>
            {
                Trial(false, true, false, Answer.Yes, 640)
            }));

            var json = JsonConvert.SerializeObject(original);
            var restored = JsonConvert.DeserializeObject<SessionPayload>(json);

            Assert.AreEqual(original.SessionId, restored.SessionId);
            Assert.AreEqual(original.SequenceSeed, restored.SequenceSeed);
            Assert.AreEqual(original.Trials.Count, restored.Trials.Count);
            Assert.AreEqual(original.Trials[0].Outcome, restored.Trials[0].Outcome);
            Assert.AreEqual(original.Clinical.NormalizedScore, restored.Clinical.NormalizedScore);
        }

        // ------------------------------------------------------------------------------
        // Wire-contract tests.
        //
        // WHY THESE EXIST: the payload is a contract with a backend that maps known keys and
        // silently DROPS anything it does not recognise. So renaming a [JsonProperty] is not
        // a cosmetic change - it is permanent, silent data loss from every patient record
        // written afterwards, with no error anywhere to notice it by. Deleting a property is
        // the same failure with a smaller blast radius.
        //
        // Spot-checking a handful of keys with IsNotNull cannot see either failure: removing
        // ClinicalDto.CriterionC compiled and passed the whole suite. These tests assert the
        // COMPLETE key set at every level, so any addition, removal or rename fails loudly
        // and the author is forced to decide whether the backend was updated to match.
        //
        // The expected arrays below are HARDCODED, transcribed by hand from the
        // [JsonProperty] attributes in Assets/Scripts/Core/SessionPayload.cs. They are
        // deliberately NOT generated from the types at runtime - an expectation derived from
        // the thing under test asserts nothing at all.
        //
        // Four properties are conditional and are handled explicitly, not overlooked:
        //   - tier_defaulted        DefaultValueHandling.Ignore, omitted when false
        //   - lure_false_alarm_rate NullValueHandling.Ignore, null when no scored lure trial
        //                           entered the valid pool
        //   - occurred_at           NullValueHandling.Ignore, omitted when never recorded
        //   - display_time_ms       NullValueHandling.Ignore, omitted on invalidated trials
        // The full-key-set tests below use an input that makes all four PRESENT, and include
        // them in the expected arrays. The omission case of each is asserted separately in
        // its own test further down.
        // ------------------------------------------------------------------------------

        private static readonly string[] RootKeys =
        {
            "session_id", "patient_id", "game_code", "difficulty_tier", "tier_defaulted",
            "n_back", "presentation", "sequence_seed", "started_at", "ended_at",
            "session_status", "client", "trials", "game_score", "clinical"
        };

        private static readonly string[] ClientKeys =
        {
            "platform", "rt_resolution_ms", "app_version"
        };

        private static readonly string[] GameScoreKeys =
        {
            "total_points", "max_possible", "best_streak"
        };

        private static readonly string[] ClinicalKeys =
        {
            "hits", "misses", "false_alarms", "correct_rejections", "omissions",
            "anticipations", "invalidated", "valid_trials", "accuracy_percent", "d_prime",
            "criterion_c", "mean_rt_ms", "median_rt_ms", "lure_false_alarm_rate",
            "normalized_score", "data_quality"
        };

        private static readonly string[] TrialKeys =
        {
            "sequence_no", "is_practice", "is_target", "is_lure", "reference_card",
            "probe_card", "player_answer", "outcome", "response_time_ms", "display_time_ms",
            "points_awarded", "combo_streak", "occurred_at"
        };

        private static string[] NamesOf(JToken o) =>
            ((JObject)o).Properties().Select(p => p.Name).ToArray();

        /// <summary>
        /// A payload in which every conditional property is present: tier_defaulted is true,
        /// a scored lure trial in the valid pool produces lure_false_alarm_rate, the trial is
        /// not invalidated so display_time_ms is emitted, and OccurredAt is set explicitly.
        /// </summary>
        private JObject FullyPopulatedJson()
        {
            var lure = Trial(false, false, true, Answer.Yes, 620);
            lure.OccurredAt = new DateTime(2026, 8, 15, 10, 1, 0, DateTimeKind.Utc);

            var input = Input(new List<TrialResult> { lure });
            input.TierDefaulted = true;

            return JObject.Parse(JsonConvert.SerializeObject(PayloadBuilder.Build(input)));
        }

        [Test]
        public void RootObjectCarriesExactlyTheContractedKeys()
        {
            CollectionAssert.AreEquivalent(RootKeys, NamesOf(FullyPopulatedJson()));
        }

        [Test]
        public void ClientObjectCarriesExactlyTheContractedKeys()
        {
            CollectionAssert.AreEquivalent(ClientKeys, NamesOf(FullyPopulatedJson()["client"]));
        }

        [Test]
        public void GameScoreObjectCarriesExactlyTheContractedKeys()
        {
            CollectionAssert.AreEquivalent(GameScoreKeys, NamesOf(FullyPopulatedJson()["game_score"]));
        }

        [Test]
        public void ClinicalObjectCarriesExactlyTheContractedKeys()
        {
            CollectionAssert.AreEquivalent(ClinicalKeys, NamesOf(FullyPopulatedJson()["clinical"]));
        }

        [Test]
        public void TrialObjectCarriesExactlyTheContractedKeys()
        {
            CollectionAssert.AreEquivalent(TrialKeys, NamesOf(FullyPopulatedJson()["trials"][0]));
        }

        [Test]
        public void LureFalseAlarmRateIsOmittedWhenNoScoredLureEnteredTheValidPool()
        {
            var o = JObject.Parse(JsonConvert.SerializeObject(PayloadBuilder.Build(
                Input(new List<TrialResult> { Trial(false, true, false, Answer.Yes, 700) }))));

            CollectionAssert.DoesNotContain(NamesOf(o["clinical"]), "lure_false_alarm_rate");
            CollectionAssert.AreEquivalent(
                ClinicalKeys.Where(k => k != "lure_false_alarm_rate").ToArray(),
                NamesOf(o["clinical"]));
        }

        // An unknown timestamp must be absent from the record, never invented. Every trial
        // previously reported occurred_at == started_at, which is a well-formed, plausible
        // and entirely fabricated value - the exact failure mode this project ranks worst.
        [Test]
        public void OccurredAtIsOmittedWhenItWasNeverRecorded()
        {
            var o = JObject.Parse(JsonConvert.SerializeObject(PayloadBuilder.Build(
                Input(new List<TrialResult> { Trial(false, true, false, Answer.Yes, 700) }))));

            Assert.IsNull(o["trials"][0]["occurred_at"]);
            CollectionAssert.DoesNotContain(NamesOf(o["trials"][0]), "occurred_at");
        }

        [Test]
        public void OccurredAtIsCarriedThroughExactlyWhenItWasRecorded()
        {
            var stamp = new DateTime(2026, 8, 15, 10, 1, 42, DateTimeKind.Utc);
            var t = Trial(false, true, false, Answer.Yes, 700);
            t.OccurredAt = stamp;

            var p = PayloadBuilder.Build(Input(new List<TrialResult> { t }));

            Assert.AreEqual(stamp, p.Trials[0].OccurredAt);

            var o = JObject.Parse(JsonConvert.SerializeObject(p));
            Assert.AreEqual(stamp, o["trials"][0]["occurred_at"].Value<DateTime>());
        }

        // An invalidated trial is defined by the patient NOT having seen the card. Reporting
        // the nominal probe duration next to outcome "invalidated" would claim otherwise.
        [Test]
        public void DisplayTimeIsOmittedOnAnInvalidatedTrialAndPresentOtherwise()
        {
            var plan = new TrialPlan(1, false, true, false, 9, 9);
            var invalid = new TrialResult(plan, Answer.None, -1, true, _cfg.AnticipationMs);
            Assert.AreEqual(TrialOutcome.Invalidated, invalid.Outcome);

            var o = JObject.Parse(JsonConvert.SerializeObject(
                PayloadBuilder.Build(Input(new List<TrialResult> { invalid }))));

            Assert.AreEqual("invalidated", o["trials"][0]["outcome"].Value<string>());
            Assert.IsNull(o["trials"][0]["display_time_ms"]);
            CollectionAssert.DoesNotContain(NamesOf(o["trials"][0]), "display_time_ms");

            var seen = JObject.Parse(JsonConvert.SerializeObject(PayloadBuilder.Build(
                Input(new List<TrialResult> { Trial(false, true, false, Answer.Yes, 700) }))));
            Assert.AreEqual(_cfg.ProbeMs, seen["trials"][0]["display_time_ms"].Value<int>());
        }
    }
}
