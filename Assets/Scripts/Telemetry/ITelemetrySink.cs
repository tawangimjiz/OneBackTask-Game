using System;
using System.Collections;
using OneBack.Core;

namespace OneBack.Telemetry
{
    /// <summary>
    /// The transport seam. The game never knows how a payload reaches the platform, which is what
    /// lets the backend's envelope change without touching game code. See spec 9.1.
    ///
    /// <para>
    /// THREE METHODS, NOT ONE, BECAUSE SPEC 9.3 NEEDS THE OTHER TWO. A session that ends normally
    /// sends through <see cref="Send"/>. A session that ends because the patient closed the tab
    /// cannot: Unity WebGL delivers no unload notification to managed code, and at unload there is no
    /// managed execution left to build a payload with. The only shape that works is to hand the
    /// browser a snapshot IN ADVANCE, while the game is still running, and let a JavaScript pagehide
    /// handler beacon it with no call into C# at all - see WebBridge.StageAbandonPayload. That makes
    /// staging part of the transport's job, not the caller's, so the session controller can talk to
    /// one seam instead of reaching around it into the platform layer.
    /// </para>
    /// </summary>
    public interface ITelemetrySink
    {
        /// <summary>
        /// Delivers one session. Coroutine-based because WebGL has no threads.
        /// <paramref name="onComplete"/> receives true on success.
        /// Must never throw - a failed send is a logged event, not a crashed session.
        /// </summary>
        IEnumerator Send(SessionPayload payload, Action<bool> onComplete);

        /// <summary>
        /// Hands the browser a snapshot to beacon IF the page goes away before the session finishes,
        /// labelled <c>session_status: "abandoned"</c>. Returns immediately; nothing is sent now.
        ///
        /// <para>
        /// Call it repeatedly as the session progresses - after each trial is the obvious cadence -
        /// because what is staged is what would be delivered, so the record is at worst one refresh
        /// stale. That is spec 9.3's "partial data beats none, clearly labelled as partial".
        /// </para>
        ///
        /// <para>
        /// IT MUST NOT MUTATE <paramref name="payload"/>. The caller keeps using that object for the
        /// rest of the session; a sink that stamped "abandoned" onto it would leave a live, running
        /// session permanently marked as abandoned, and the real end-of-session send would then
        /// report a completed session as abandoned. Implementations stage a copy.
        /// </para>
        /// </summary>
        void StageAbandonSnapshot(SessionPayload payload);

        /// <summary>
        /// Discards whatever is staged, so a session that has been delivered cannot ALSO be reported
        /// by a later pagehide. <see cref="Send"/> calls this itself on success; a caller needs it
        /// only when it wants to disarm staging for some other reason.
        /// </summary>
        void ClearStagedSnapshot();
    }
}
