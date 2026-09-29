using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using OneBack.Telemetry;

namespace OneBack.Core.Tests
{
    /// <summary>
    /// Spec 9.3's abandoned session is staged with the browser WHILE THE GAME IS STILL RUNNING and
    /// beaconed by JavaScript at pagehide, because at unload there is no managed code left to build a
    /// payload with. That makes this snapshot something the running session produces repeatedly - so
    /// the one thing it must never do is change the session it was taken from.
    /// </summary>
    public class AbandonSnapshotTests
    {
        private TierConfig _cfg;

        [SetUp]
        public void SetUp() => _cfg = TierConfig.ForTier(4);

        private SessionPayload Payload(params TrialResult[] trials) =>
            PayloadBuilder.Build(new SessionPayloadInput
            {
                SessionId = "11111111-2222-3333-4444-555555555555",
                PatientId = "HN-4471",
                Tier = 4,
                Config = _cfg,
                Seed = 483920175,
                StartedAt = new DateTime(2026, 8, 18, 9, 0, 0, DateTimeKind.Utc),
                EndedAt = new DateTime(2026, 8, 18, 9, 2, 0, DateTimeKind.Utc),
                SessionStatus = "completed",
                AppVersion = "1.0.0",
                AllTrials = new List<TrialResult>(trials),
                TotalPoints = 100,
                BestStreak = 2
            });

        private TrialResult Trial(bool invalidated, bool stampOccurredAt)
        {
            var plan = new TrialPlan(1, false, false, false, 9, 13);
            var r = new TrialResult(plan, invalidated ? Answer.None : Answer.No,
                                    invalidated ? -1 : 487, invalidated, _cfg.AnticipationMs);
            if (stampOccurredAt) r.OccurredAt = new DateTime(2026, 8, 18, 9, 0, 5, DateTimeKind.Utc);
            return r;
        }

        [Test]
        public void TheSnapshotIsLabelledAbandoned()
        {
            var json = AbandonSnapshot.Serialize(Payload(Trial(false, true)));
            Assert.AreEqual("abandoned", (string)JObject.Parse(json)["session_status"]);
        }

        [Test]
        public void StagingDoesNotMutateTheLivePayload()
        {
            var payload = Payload(Trial(false, true));

            AbandonSnapshot.Serialize(payload);
            AbandonSnapshot.Serialize(payload);

            Assert.AreEqual("completed", payload.SessionStatus,
                "the plan assigned payload.SessionStatus = \"abandoned\" before serialising; " +
                "refreshed after every trial, that would leave a live session permanently marked " +
                "abandoned and the end-of-session send would then report the wrong status");
        }

        [Test]
        public void OnlyTheStatusDiffersFromWhatTheRealSendWouldPost()
        {
            var payload = Payload(Trial(false, true), Trial(true, true));

            var sent = JObject.Parse(JsonConvert.SerializeObject(payload));
            var staged = JObject.Parse(AbandonSnapshot.Serialize(payload));

            Assert.AreEqual("abandoned", (string)staged["session_status"]);
            staged["session_status"] = sent["session_status"];

            Assert.IsTrue(JToken.DeepEquals(sent, staged),
                "a staged snapshot that quietly differed from the real record would make an " +
                "abandoned session unreadable against a completed one");
        }

        [Test]
        public void KeysThePayloadOmitsAreStillOmittedInTheSnapshot()
        {
            // An invalidated trial has no display_time_ms and this one was never stamped, so it has
            // no occurred_at either. Spec 9.1: an absent key is the signal; a placeholder is a
            // falsehood that survives into a patient record looking like data.
            var staged = JObject.Parse(AbandonSnapshot.Serialize(Payload(Trial(true, false))));
            var trial = staged["trials"][0];

            Assert.IsNull(trial["display_time_ms"], "invalidated trials claim no screen time");
            Assert.IsNull(trial["occurred_at"], "an unstamped trial has no timestamp to report");
            Assert.IsNull(staged["clinical"]["lure_false_alarm_rate"],
                "tier 2 schedules no lures, so the rate is not measured rather than zero");
            Assert.IsNull(staged["tier_defaulted"], "presence is the signal for a defaulted tier");
        }

        [Test]
        public void PopulatedOptionalKeysSurviveTheSnapshot()
        {
            var staged = JObject.Parse(AbandonSnapshot.Serialize(Payload(Trial(false, true))));
            var trial = staged["trials"][0];

            Assert.AreEqual(_cfg.ProbeMs, (int)trial["display_time_ms"]);
            Assert.IsNotNull(trial["occurred_at"]);
        }

        [Test]
        public void AnExplicitNullStatusLeavesThePayloadsOwnStatusAlone()
        {
            var payload = Payload(Trial(false, true));
            var json = AbandonSnapshot.SerializeWithStatus(payload, null);

            Assert.AreEqual("completed", (string)JObject.Parse(json)["session_status"],
                "this is the last-chance staging of an undelivered but COMPLETED session; " +
                "relabelling it would misreport a full session as a partial one");
        }

        [Test]
        public void ANullPayloadStagesNothing()
        {
            Assert.IsNull(AbandonSnapshot.Serialize(null),
                "staging the string \"null\" would beacon a record-shaped nothing");
        }
    }
}
