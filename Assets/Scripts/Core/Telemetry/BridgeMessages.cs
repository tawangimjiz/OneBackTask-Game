using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace OneBack.Telemetry
{
    /// <summary>What the host page told the game. Only the fields the game reads are kept.</summary>
    public sealed class HostMessage
    {
        public string Type { get; set; }
        public string SessionId { get; set; }
        public string Message { get; set; }
        public bool? LargeText { get; set; }
        public bool? Sound { get; set; }
        public string Locale { get; set; }
    }

    /// <summary>
    /// Builds and parses the CogniCare postMessage contract (CogniCare docs/GAME_BRIDGE.md,
    /// packages/shared/src/game-bridge.ts). Engine-free so every shape is provable in EditMode.
    ///
    /// The host DROPS A MALFORMED MESSAGE SILENTLY - wrong v/source/gameId/type or a bad shape
    /// (an event without a string "at", a non-finite number, more than 500 events) produces no error
    /// anywhere. So this class never emits NaN/Infinity (they are not JSON), always supplies "at" on
    /// an event, and caps events at <see cref="MaxEvents"/>.
    ///
    /// Nothing here carries a patient id or a token: the web app owns identity.
    /// </summary>
    public static class BridgeMessages
    {
        public const int Version = 1;
        public const string Source = "cognicare-game";
        public const string GameId = "oneback";
        public const int MaxEvents = 500;
        public const string ScoreDomain = "focus";

        public const string TypeReady = "ready";
        public const string TypeSessionStart = "session:start";
        public const string TypeSessionEnd = "session:end";
        public const string TypeExit = "exit";

        public const string HostInit = "init";
        public const string HostSessionStarted = "session:started";
        public const string HostSessionSaved = "session:saved";
        public const string HostError = "error";
        public const string HostSource = "cognicare-host";

        public static string Ready() => Envelope(TypeReady).ToString(Formatting.None);

        public static string Exit() => Envelope(TypeExit).ToString(Formatting.None);

        public static string SessionStart(int tier)
        {
            var o = Envelope(TypeSessionStart);
            o["tier"] = tier;
            return o.ToString(Formatting.None);
        }

        /// <summary>
        /// The session:end message for <paramref name="payload"/>, or null for a null payload.
        /// <paramref name="statusOverride"/> relabels the status on the COPY, never on the payload -
        /// see AbandonSnapshot for why the live payload must not be mutated.
        /// </summary>
        public static string SessionEnd(OneBack.Core.SessionPayload payload, string statusOverride = null)
        {
            if (payload == null) return null;

            var status = string.IsNullOrEmpty(statusOverride) ? payload.SessionStatus : statusOverride;
            var clinical = payload.Clinical ?? new OneBack.Core.ClinicalDto();

            var score = new JObject
            {
                ["domain"] = ScoreDomain,
                ["rawScore"] = clinical.NormalizedScore,
            };

            // With no valid trial there IS no accuracy and no reaction time. accuracy_percent and
            // mean_rt_ms are 0 then, which would read as "every answer wrong" and "instant" - so the
            // optional fields are left out rather than sent as a fabricated extreme.
            if (clinical.ValidTrials > 0)
            {
                if (IsFinite(clinical.AccuracyPercent))
                    score["errorRate"] = Clamp01(1.0 - clinical.AccuracyPercent / 100.0);
                if (IsFinite(clinical.MeanRtMs) && clinical.MeanRtMs > 0)
                    score["meanReactionTimeMs"] = clinical.MeanRtMs;
            }

            var events = BuildEvents(payload, out bool truncated);

            var metrics = new JObject
            {
                ["session"] = new JObject
                {
                    ["session_id"] = payload.SessionId,
                    ["game_code"] = payload.GameCode,
                    ["difficulty_tier"] = payload.DifficultyTier,
                    ["tier_defaulted"] = payload.TierDefaulted,
                    ["n_back"] = payload.NBack,
                    ["presentation"] = payload.Presentation,
                    ["sequence_seed"] = payload.SequenceSeed,
                    ["started_at"] = Iso(payload.StartedAt),
                    ["ended_at"] = Iso(payload.EndedAt),
                },
                ["clinical"] = JObject.FromObject(clinical),
                ["game_score"] = JObject.FromObject(payload.GameScore ?? new OneBack.Core.GameScoreDto()),
                ["client"] = JObject.FromObject(payload.Client ?? new OneBack.Core.ClientDto()),
            };
            if (truncated) metrics["events_truncated"] = true;

            var result = new JObject
            {
                ["status"] = status,
                ["totalDurationMs"] = Math.Max(0L, (long)Math.Round((payload.EndedAt - payload.StartedAt).TotalMilliseconds)),
                ["scores"] = new JArray(score),
                ["events"] = events,
                ["metrics"] = metrics,
            };

            var msg = Envelope(TypeSessionEnd);
            msg["result"] = result;
            DropNonFinite(msg);
            return msg.ToString(Formatting.None);
        }

        /// <summary>
        /// One event per trial. Over <see cref="MaxEvents"/>, practice trials go first (oldest first,
        /// and only as many as needed), then the tail.
        /// </summary>
        private static JArray BuildEvents(OneBack.Core.SessionPayload payload, out bool truncated)
        {
            var trials = (payload.Trials ?? new List<OneBack.Core.TrialDto>()).ToList();
            truncated = trials.Count > MaxEvents;

            if (truncated)
            {
                int excess = trials.Count - MaxEvents;
                var dropped = new HashSet<OneBack.Core.TrialDto>(trials.Where(t => t.IsPractice).Take(excess));
                trials = trials.Where(t => !dropped.Contains(t)).ToList();
                if (trials.Count > MaxEvents) trials = trials.Take(MaxEvents).ToList();
            }

            var array = new JArray();
            foreach (var t in trials) array.Add(ToEvent(t, payload.StartedAt));
            return array;
        }

        private static JObject ToEvent(OneBack.Core.TrialDto t, DateTime fallbackAt)
        {
            var data = new JObject
            {
                ["sequence_no"] = t.SequenceNo,
                ["is_practice"] = t.IsPractice,
                ["is_target"] = t.IsTarget,
                ["is_lure"] = t.IsLure,
                ["reference_card"] = t.ReferenceCard,
                ["probe_card"] = t.ProbeCard,
                ["player_answer"] = t.PlayerAnswer,
                ["outcome"] = t.Outcome,
                ["points_awarded"] = t.PointsAwarded,
                ["combo_streak"] = t.ComboStreak,
            };
            if (t.DisplayTimeMs.HasValue) data["display_time_ms"] = t.DisplayTimeMs.Value;

            // The host requires a string "at" and drops the WHOLE session:end if one event lacks it,
            // so an unrecorded timestamp cannot simply be left out here. It falls back to the session
            // start and says so, rather than passing the guess off as a measurement.
            DateTime at;
            if (t.OccurredAt.HasValue) at = t.OccurredAt.Value;
            else { at = fallbackAt; data["at_estimated"] = true; }

            var e = new JObject { ["type"] = "trial", ["at"] = Iso(at) };

            // -1 is "no answer"; a reaction time that does not exist is omitted, never sent as -1.
            if (t.ResponseTimeMs >= 0) e["reactionTimeMs"] = t.ResponseTimeMs;
            e["data"] = data;
            return e;
        }

        /// <summary>Parses a host message. Null for anything that is not a well-formed host message.</summary>
        public static HostMessage ParseHost(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;

            // A malformed message must be ignored, never thrown out of the SendMessage callback.
            try { return ParseHostUnchecked(json); }
            catch (Exception) { return null; }
        }

        private static HostMessage ParseHostUnchecked(string json)
        {
            var o = JObject.Parse(json);

            if ((int?)o["v"] != Version || (string)o["source"] != HostSource) return null;
            var type = (string)o["type"];
            if (string.IsNullOrEmpty(type)) return null;

            var msg = new HostMessage { Type = type };
            switch (type)
            {
                case HostInit:
                    var settings = o["settings"] as JObject;
                    msg.LargeText = settings == null ? null : (bool?)settings["largeText"];
                    msg.Sound = settings == null ? null : (bool?)settings["sound"];
                    msg.Locale = (string)o["locale"];
                    break;
                case HostSessionStarted:
                    msg.SessionId = (string)o["sessionId"];
                    if (string.IsNullOrEmpty(msg.SessionId)) return null;
                    break;
                case HostSessionSaved:
                    break;
                case HostError:
                    msg.Message = (string)o["message"] ?? string.Empty;
                    break;
                default:
                    return null;
            }
            return msg;
        }

        public static string Iso(DateTime value) =>
            value.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

        private static JObject Envelope(string type) => new JObject
        {
            ["v"] = Version,
            ["source"] = Source,
            ["gameId"] = GameId,
            ["type"] = type,
        };

        private static bool IsFinite(double d) => !double.IsNaN(d) && !double.IsInfinity(d);

        private static double Clamp01(double d) => d < 0 ? 0 : d > 1 ? 1 : d;

        /// <summary>NaN and Infinity serialise as bare tokens that JSON.parse rejects, which would
        /// make the host-side send throw. A non-finite number is removed, i.e. reported as absent.</summary>
        private static void DropNonFinite(JContainer root)
        {
            var bad = root.Descendants().OfType<JValue>()
                .Where(v => v.Type == JTokenType.Float && !IsFinite((double)v.Value))
                .Select(v => v.Parent)
                .OfType<JProperty>()
                .ToList();
            foreach (var p in bad) p.Remove();
        }
    }
}
