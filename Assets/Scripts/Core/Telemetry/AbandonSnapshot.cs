using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using OneBack.Core;

namespace OneBack.Telemetry
{
    /// <summary>
    /// Turns a live session payload into the JSON a pagehide beacon would send if the patient closed
    /// the tab right now: the same record, relabelled <c>session_status: "abandoned"</c>.
    ///
    /// <para>
    /// IT COPIES INSTEAD OF ASSIGNING, AND THAT IS THE WHOLE POINT OF THE FILE. The implementation
    /// plan wrote <c>payload.SessionStatus = "abandoned"</c> before serialising. That mutates the
    /// caller's object, and this snapshot is meant to be refreshed after EVERY trial while the
    /// session is still running - so the first refresh would permanently mark a live session as
    /// abandoned, and the real end-of-session send would then report a completed session with the
    /// wrong status. The relabelling happens on a serialised copy; the payload the session controller
    /// holds is untouched.
    /// </para>
    ///
    /// <para>
    /// Serialising through JObject keeps the payload's own contract: <c>display_time_ms</c> and
    /// <c>occurred_at</c> carry NullValueHandling.Ignore and stay ABSENT rather than becoming nulls
    /// or placeholders (spec 9.1 - an absent key is the signal). Pinned by AbandonSnapshotTests.
    /// </para>
    ///
    /// <para>
    /// Lives in OneBack.Core, engine-free, so the non-mutation and omitted-key contracts are proven
    /// in EditMode rather than in a PlayMode run that needs a browser to mean anything.
    /// </para>
    /// </summary>
    public static class AbandonSnapshot
    {
        /// <summary>The only status this instrument uses for a session cut short. Spec 9.3.</summary>
        public const string AbandonedStatus = "abandoned";

        public const string StatusKey = "session_status";

        /// <summary>
        /// The payload as JSON, relabelled abandoned. Returns null for a null payload - there is
        /// nothing to stage, and staging the string "null" would beacon a record-shaped nothing.
        /// </summary>
        public static string Serialize(SessionPayload payload) =>
            SerializeWithStatus(payload, AbandonedStatus);

        /// <summary>
        /// The payload as JSON with <paramref name="status"/> substituted, or the payload's own
        /// status when <paramref name="status"/> is null or empty.
        /// </summary>
        public static string SerializeWithStatus(SessionPayload payload, string status)
        {
            if (payload == null) return null;

            var o = JObject.FromObject(payload);
            if (!string.IsNullOrEmpty(status)) o[StatusKey] = status;
            return o.ToString(Formatting.None);
        }
    }
}
