using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace OneBack.Core.Tests
{
    public class SessionPayloadTests
    {
        private TierConfig _cfg;

        [SetUp]
        public void SetUp() => _cfg = TierConfig.ForTier(3);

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
            Tier = 3,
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
            Assert.AreEqual(3, p.DifficultyTier);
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
    }
}
