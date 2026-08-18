using UnityEngine;

namespace OneBack.Telemetry
{
    /// <summary>
    /// The one offline queue a running player uses: <see cref="OfflineQueue"/> policy wired to
    /// <see cref="PlayerPrefsStore"/> storage and to Debug.LogError for data loss.
    ///
    /// <para>
    /// THE SEVERITY IS THE POINT. A queue eviction is a completed patient session being destroyed,
    /// so it is routed to LogError, not LogWarning: warnings are what a browser console is already
    /// full of. See <see cref="OfflineQueue.EvictionCount"/> for the durable half - a log line is
    /// gone the moment the tab closes, and the ledger is what lets a later boot say how many
    /// sessions this device has lost.
    /// </para>
    /// </summary>
    public static class TelemetryQueue
    {
        private static OfflineQueue _instance;

        public static OfflineQueue Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = new OfflineQueue(
                        new PlayerPrefsStore(),
                        message => Debug.LogError($"[OneBack] {message}"));
                }

                return _instance;
            }
        }

        /// <summary>
        /// Replaces the process-wide queue, so a test can run the sink against an in-memory store
        /// instead of the Editor's real PlayerPrefs. Pass null to restore the default.
        /// </summary>
        public static void SetInstanceForTests(OfflineQueue queue) => _instance = queue;
    }
}
