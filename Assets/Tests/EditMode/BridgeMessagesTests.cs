using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using OneBack.Core;
using OneBack.Telemetry;

namespace OneBack.Core.Tests
{
    /// <summary>
    /// The CogniCare postMessage contract, as data. The host drops a malformed message SILENTLY, so
    /// every shape the web app's parseGameMessage checks is pinned here: v/source/gameId on every
    /// message, a string "at" on every event, finite numbers, at most 500 events.
    /// </summary>
    public sealed class BridgeMessagesTests
    {
        private static readonly DateTime Start = new DateTime(2026, 10, 19, 8, 0, 0, DateTimeKind.Utc);

        private static TrialDto Trial(int n, bool practice = false, int rt = 900, DateTime? at = null,
                                      string outcome = "hit", string answer = "yes") =>
            new TrialDto
            {
                SequenceNo = n, IsPractice = practice, IsTarget = true, IsLure = false,
                ReferenceCard = "ace", ProbeCard = "ace", PlayerAnswer = answer, Outcome = outcome,
                ResponseTimeMs = rt, DisplayTimeMs = 7500, PointsAwarded = 10, ComboStreak = 2,
                OccurredAt = at ?? Start.AddSeconds(n),
            };

        private static SessionPayload Payload(IEnumerable<TrialDto> trials = null, int validTrials = 18,
                                              double accuracy = 75, double meanRt = 812.5)
        {
            return new SessionPayload
            {
                SessionId = "sess-1", PatientId = "SHOULD-NEVER-APPEAR", GameCode = "ONE_BACK_TASK",
                DifficultyTier = 2, NBack = 1, Presentation = "reshow_reference", SequenceSeed = 42,
                StartedAt = Start, EndedAt = Start.AddMinutes(5).AddMilliseconds(250),
                SessionStatus = "completed",
                Client = new ClientDto { Platform = "webgl", RtResolutionMs = 16, AppVersion = "1.2.3" },
                Trials = (trials ?? new[] { Trial(1) }).ToList(),
                GameScore = new GameScoreDto { TotalPoints = 120, MaxPossible = 300, BestStreak = 5 },
                Clinical = new ClinicalDto
                {
                    Hits = 7, Misses = 2, FalseAlarms = 1, CorrectRejections = 8, Omissions = 1,
                    Anticipations = 1, Invalidated = 0, ValidTrials = validTrials, AccuracyPercent = accuracy,
                    DPrime = 1.9, CriterionC = 0.1, MeanRtMs = meanRt, MedianRtMs = 800,
                    NormalizedScore = 74, DataQuality = "ok",
                },
            };
        }

        // DateParseHandling.None: the default turns ISO strings into dates, which would hide whether the
        // wire value is the string the host requires.
        private static JObject Parse(string json)
        {
            using (var reader = new Newtonsoft.Json.JsonTextReader(new System.IO.StringReader(json))
                   { DateParseHandling = Newtonsoft.Json.DateParseHandling.None })
                return JObject.Load(reader);
        }

        private static JObject End(SessionPayload p, string status = null) =>
            Parse(BridgeMessages.SessionEnd(p, status));

        // ---- outbound envelopes ----------------------------------------------------------------

        [TestCase("ready")]
        [TestCase("exit")]
        public void SimpleMessagesCarryTheFullEnvelope(string type)
        {
            var json = type == "ready" ? BridgeMessages.Ready() : BridgeMessages.Exit();
            var o = Parse(json);

            Assert.AreEqual(1, (int)o["v"]);
            Assert.AreEqual("cognicare-game", (string)o["source"]);
            Assert.AreEqual("oneback", (string)o["gameId"]);
            Assert.AreEqual(type, (string)o["type"]);
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(5)]
        public void SessionStartCarriesTheTier(int tier)
        {
            var o = Parse(BridgeMessages.SessionStart(tier));

            Assert.AreEqual("session:start", (string)o["type"]);
            Assert.AreEqual(tier, (int)o["tier"]);
            Assert.AreEqual("oneback", (string)o["gameId"]);
            Assert.AreEqual(JTokenType.Integer, o["tier"].Type, "the host requires a number, not a string");
        }

        // ---- session:end ------------------------------------------------------------------------

        [Test]
        public void SessionEndHasTheEnvelopeAndTheCompletedStatus()
        {
            var o = End(Payload());

            Assert.AreEqual("session:end", (string)o["type"]);
            Assert.AreEqual("cognicare-game", (string)o["source"]);
            Assert.AreEqual("oneback", (string)o["gameId"]);
            Assert.AreEqual("completed", (string)o["result"]["status"]);
        }

        [Test]
        public void TotalDurationIsEndedMinusStartedInMilliseconds()
        {
            Assert.AreEqual(300250L, (long)End(Payload())["result"]["totalDurationMs"]);
        }

        [Test]
        public void TheOneScoreMapsNormalizedScoreErrorRateAndMeanReactionTime()
        {
            var scores = (JArray)End(Payload(accuracy: 75, meanRt: 812.5))["result"]["scores"];

            Assert.AreEqual(1, scores.Count);
            Assert.AreEqual("focus", (string)scores[0]["domain"]);
            Assert.AreEqual(74, (int)scores[0]["rawScore"]);
            Assert.AreEqual(0.25, (double)scores[0]["errorRate"], 1e-9);
            Assert.AreEqual(812.5, (double)scores[0]["meanReactionTimeMs"], 1e-9);
        }

        [Test]
        public void WithNoValidTrialsErrorRateAndReactionTimeAreAbsentNotFabricated()
        {
            var score = (JObject)((JArray)End(Payload(validTrials: 0, accuracy: 0, meanRt: 0))["result"]["scores"])[0];

            Assert.IsNull(score["errorRate"], "0% accuracy over zero trials is not a 100% error rate");
            Assert.IsNull(score["meanReactionTimeMs"]);
            Assert.IsNotNull(score["rawScore"], "the host requires rawScore");
        }

        [Test]
        public void ErrorRateIsClampedToTheZeroToOneRange()
        {
            var score = (JObject)((JArray)End(Payload(accuracy: 104))["result"]["scores"])[0];
            Assert.AreEqual(0.0, (double)score["errorRate"], 1e-9);
        }

        [Test]
        public void ANonFiniteNumberIsDroppedBecauseNaNIsNotJson()
        {
            var p = Payload();
            p.Clinical.DPrime = double.NaN;
            p.Clinical.CriterionC = double.PositiveInfinity;

            var json = BridgeMessages.SessionEnd(p);

            Assert.DoesNotThrow(() => Parse(json));
            Assert.That(json, Does.Not.Contain("NaN"));
            Assert.That(json, Does.Not.Contain("Infinity"));
            Assert.IsNull(Parse(json)["result"]["metrics"]["clinical"]["d_prime"]);
        }

        [Test]
        public void AbandonedStatusIsAppliedToTheCopyAndNeverToThePayload()
        {
            var p = Payload();

            var o = End(p, AbandonSnapshot.AbandonedStatus);

            Assert.AreEqual("abandoned", (string)o["result"]["status"]);
            Assert.AreEqual("completed", p.SessionStatus, "staging must not mutate the live payload");
        }

        [Test]
        public void ANullPayloadProducesNoMessage()
        {
            Assert.IsNull(BridgeMessages.SessionEnd(null));
        }

        // ---- events ----------------------------------------------------------------------------

        [Test]
        public void EachTrialBecomesOneEventWithTheDataFieldsTheBriefListed()
        {
            var at = new DateTime(2026, 10, 19, 8, 1, 2, 345, DateTimeKind.Utc);
            var events = (JArray)End(Payload(new[] { Trial(3, at: at, rt: 640) }))["result"]["events"];

            Assert.AreEqual(1, events.Count);
            var e = (JObject)events[0];
            Assert.AreEqual("trial", (string)e["type"]);
            Assert.AreEqual("2026-10-19T08:01:02.345Z", (string)e["at"]);
            Assert.AreEqual(640, (int)e["reactionTimeMs"]);

            var d = (JObject)e["data"];
            Assert.AreEqual(3, (int)d["sequence_no"]);
            Assert.AreEqual(false, (bool)d["is_practice"]);
            Assert.AreEqual(true, (bool)d["is_target"]);
            Assert.AreEqual(false, (bool)d["is_lure"]);
            Assert.AreEqual("ace", (string)d["reference_card"]);
            Assert.AreEqual("ace", (string)d["probe_card"]);
            Assert.AreEqual("yes", (string)d["player_answer"]);
            Assert.AreEqual("hit", (string)d["outcome"]);
            Assert.AreEqual(7500, (int)d["display_time_ms"]);
            Assert.AreEqual(10, (int)d["points_awarded"]);
            Assert.AreEqual(2, (int)d["combo_streak"]);
        }

        [Test]
        public void AnOmissionHasNoReactionTimeRatherThanMinusOne()
        {
            var events = (JArray)End(Payload(new[] { Trial(1, rt: -1, outcome: "omission", answer: null) }))["result"]["events"];

            Assert.IsNull(events[0]["reactionTimeMs"]);
        }

        [Test]
        public void ATrialWithNoRecordedTimestampStillGetsAnAtAndIsMarkedEstimated()
        {
            var t = Trial(1);
            t.OccurredAt = null;

            var e = (JObject)((JArray)End(Payload(new[] { t }))["result"]["events"])[0];

            Assert.AreEqual(JTokenType.String, e["at"].Type, "the host drops the whole message if any event lacks a string at");
            Assert.AreEqual("2026-10-19T08:00:00.000Z", (string)e["at"]);
            Assert.AreEqual(true, (bool)e["data"]["at_estimated"]);
        }

        [Test]
        public void ADisplayTimeThatWasNeverRecordedStaysAbsent()
        {
            var t = Trial(1);
            t.DisplayTimeMs = null;

            var d = (JObject)((JArray)End(Payload(new[] { t }))["result"]["events"])[0]["data"];

            Assert.IsNull(d["display_time_ms"]);
        }

        [Test]
        public void ExactlyFiveHundredEventsAreKeptAndNotFlaggedTruncated()
        {
            var o = End(Payload(Enumerable.Range(1, 500).Select(i => Trial(i))));

            Assert.AreEqual(500, ((JArray)o["result"]["events"]).Count);
            Assert.IsNull(o["result"]["metrics"]["events_truncated"]);
        }

        [Test]
        public void OverFiveHundredEventsPracticeTrialsAreDroppedFirstAndOnlyAsManyAsNeeded()
        {
            var trials = Enumerable.Range(1, 4).Select(i => Trial(i, practice: true))
                .Concat(Enumerable.Range(5, 500).Select(i => Trial(i)))
                .ToList();   // 504 trials, 4 practice

            var o = End(Payload(trials));
            var events = (JArray)o["result"]["events"];

            Assert.AreEqual(500, events.Count);
            Assert.IsTrue((bool)o["result"]["metrics"]["events_truncated"]);
            Assert.IsFalse(events.Any(e => (bool)e["data"]["is_practice"]), "all 4 practice trials had to go");
            Assert.AreEqual(5, (int)events[0]["data"]["sequence_no"]);
        }

        [Test]
        public void OnlyAsManyPracticeTrialsAsAreNeededAreDropped()
        {
            var trials = Enumerable.Range(1, 4).Select(i => Trial(i, practice: true))
                .Concat(Enumerable.Range(5, 498).Select(i => Trial(i)))
                .ToList();   // 502 trials -> 2 over

            var events = (JArray)End(Payload(trials))["result"]["events"];

            Assert.AreEqual(500, events.Count);
            Assert.AreEqual(2, events.Count(e => (bool)e["data"]["is_practice"]));
            Assert.AreEqual(3, (int)events[0]["data"]["sequence_no"], "the oldest practice trials go first");
        }

        [Test]
        public void IfDroppingPracticeIsNotEnoughTheTailIsCut()
        {
            var trials = Enumerable.Range(1, 2).Select(i => Trial(i, practice: true))
                .Concat(Enumerable.Range(3, 600).Select(i => Trial(i)))
                .ToList();   // 602 trials, only 2 practice

            var o = End(Payload(trials));
            var events = (JArray)o["result"]["events"];

            Assert.AreEqual(500, events.Count);
            Assert.IsTrue((bool)o["result"]["metrics"]["events_truncated"]);
            Assert.AreEqual(3, (int)events[0]["data"]["sequence_no"]);
            Assert.AreEqual(502, (int)events[499]["data"]["sequence_no"], "the tail is what is cut");
        }

        // ---- metrics ---------------------------------------------------------------------------

        [Test]
        public void MetricsCarryTheSessionClinicalScoreAndClientFieldsUnchanged()
        {
            var m = (JObject)End(Payload())["result"]["metrics"];

            var s = (JObject)m["session"];
            Assert.AreEqual("sess-1", (string)s["session_id"]);
            Assert.AreEqual("ONE_BACK_TASK", (string)s["game_code"]);
            Assert.AreEqual(2, (int)s["difficulty_tier"]);
            Assert.AreEqual(false, (bool)s["tier_defaulted"]);
            Assert.AreEqual(1, (int)s["n_back"]);
            Assert.AreEqual("reshow_reference", (string)s["presentation"]);
            Assert.AreEqual(42, (int)s["sequence_seed"]);
            Assert.AreEqual("2026-10-19T08:00:00.000Z", (string)s["started_at"]);
            Assert.AreEqual("2026-10-19T08:05:00.250Z", (string)s["ended_at"]);

            var c = (JObject)m["clinical"];
            foreach (var key in new[]
                     {
                         "hits", "misses", "false_alarms", "correct_rejections", "omissions", "anticipations",
                         "invalidated", "valid_trials", "accuracy_percent", "d_prime", "criterion_c",
                         "mean_rt_ms", "median_rt_ms", "normalized_score", "data_quality",
                     })
                Assert.IsNotNull(c[key], "metrics.clinical." + key);
            Assert.AreEqual(1.9, (double)c["d_prime"], 1e-9, "the game's own d-prime, not recomputed");

            var g = (JObject)m["game_score"];
            Assert.AreEqual(120, (int)g["total_points"]);
            Assert.AreEqual(300, (int)g["max_possible"]);
            Assert.AreEqual(5, (int)g["best_streak"]);

            var client = (JObject)m["client"];
            Assert.AreEqual("webgl", (string)client["platform"]);
            Assert.AreEqual("1.2.3", (string)client["app_version"]);
            Assert.AreEqual(16, (int)client["rt_resolution_ms"]);
        }

        [Test]
        public void NoMessageEverCarriesAPatientIdOrAToken()
        {
            var json = BridgeMessages.SessionEnd(Payload()) + BridgeMessages.SessionStart(1) +
                       BridgeMessages.Ready() + BridgeMessages.Exit();

            Assert.That(json, Does.Not.Contain("patient_id"));
            Assert.That(json, Does.Not.Contain("SHOULD-NEVER-APPEAR"));
            Assert.That(json.ToLowerInvariant(), Does.Not.Contain("token"));
        }

        // ---- inbound ---------------------------------------------------------------------------

        private static string Host(string body) =>
            "{\"v\":1,\"source\":\"cognicare-host\"," + body + "}";

        [Test]
        public void InitCarriesTheSettingsAndTheLocale()
        {
            var m = BridgeMessages.ParseHost(
                Host("\"type\":\"init\",\"settings\":{\"largeText\":true,\"sound\":false},\"locale\":\"th\""));

            Assert.AreEqual("init", m.Type);
            Assert.AreEqual(true, m.LargeText);
            Assert.AreEqual(false, m.Sound);
            Assert.AreEqual("th", m.Locale);
        }

        [Test]
        public void SessionStartedCarriesTheSessionId()
        {
            var m = BridgeMessages.ParseHost(Host("\"type\":\"session:started\",\"sessionId\":\"abc\""));
            Assert.AreEqual("abc", m.SessionId);
        }

        [Test]
        public void ErrorCarriesTheMessage()
        {
            var m = BridgeMessages.ParseHost(Host("\"type\":\"error\",\"message\":\"nope\""));
            Assert.AreEqual("error", m.Type);
            Assert.AreEqual("nope", m.Message);
        }

        [Test]
        public void SessionSavedParses()
        {
            Assert.AreEqual("session:saved",
                BridgeMessages.ParseHost(Host("\"type\":\"session:saved\",\"session\":{}")).Type);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("not json")]
        [TestCase("{\"v\":2,\"source\":\"cognicare-host\",\"type\":\"session:saved\"}")]
        [TestCase("{\"v\":1,\"source\":\"cognicare-game\",\"type\":\"session:saved\"}")]
        [TestCase("{\"v\":\"abc\",\"source\":\"cognicare-host\",\"type\":\"session:saved\"}")]
        [TestCase("{\"v\":1,\"source\":\"cognicare-host\",\"type\":\"mystery\"}")]
        [TestCase("{\"v\":1,\"source\":\"cognicare-host\",\"type\":\"session:started\"}")]
        public void AnythingNotAWellFormedHostMessageIsIgnoredNotThrown(string json)
        {
            Assert.IsNull(BridgeMessages.ParseHost(json));
        }
    }
}
