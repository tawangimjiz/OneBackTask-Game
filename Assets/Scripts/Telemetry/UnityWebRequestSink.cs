using System;
using System.Collections;
using System.Text;
using Newtonsoft.Json;
using OneBack.Core;
using OneBack.Platform;
using UnityEngine;
using UnityEngine.Networking;

namespace OneBack.Telemetry
{
    /// <summary>
    /// Posts one batched payload per session, with bounded retry, falling back to the offline queue.
    /// See spec 9.2.
    ///
    /// <para>
    /// UnityWebRequest rather than System.Net.Http: the latter does not function in WebGL (spec 5).
    /// </para>
    ///
    /// <para>
    /// THE TRANSPORT IS INJECTABLE BECAUSE THE POLICY IS THE PRODUCT. What this class contributes is
    /// not the ability to POST - it is the promise that a completed session gets four attempts at
    /// 1s/2s/4s and then lands in the offline queue exactly once. A retry policy nobody has watched
    /// fail is not known to retry, so <see cref="Send"/> takes its POST and its delay from
    /// constructor-injected delegates and TelemetrySinkTests drives every branch with no network and
    /// no waiting.
    /// </para>
    ///
    /// <para>
    /// NO MonoBehaviour HOST IS HELD. The plan's interface section proposed
    /// <c>(string baseUrl, MonoBehaviour host)</c> while its code used <c>(string baseUrl)</c>; the
    /// code wins. Every method here RETURNS an IEnumerator, so the caller that owns the scene owns
    /// the coroutine's lifetime and can stop it when its own object dies. A sink holding a
    /// MonoBehaviour would start coroutines its caller cannot stop and would keep a destroyed scene
    /// object alive in a static field - the classic WebGL leak - to buy nothing.
    /// </para>
    /// </summary>
    public sealed class UnityWebRequestSink : ITelemetrySink
    {
        public const int TimeoutSeconds = 10;

        /// <summary>
        /// Spec 9.2's "3 retries at 1s / 2s / 4s". The loop runs attempt 0 with no delay and one
        /// further attempt per entry here, so the length of this array is the retry count and the
        /// total number of POSTs is one more. Pinned by TelemetrySinkTests, in both directions.
        /// </summary>
        public static readonly float[] BackoffSeconds = { 1f, 2f, 4f };

        /// <summary>
        /// How many queued sessions one boot will try to deliver. See <see cref="FlushQueue"/> for
        /// why this exists and what it costs.
        /// </summary>
        public const int MaxSessionsPerFlush = 3;

        private readonly string _endpoint;
        private readonly OfflineQueue _queue;
        private readonly Func<string, Action<bool>, IEnumerator> _transport;
        private readonly Func<float, object> _delay;

        /// <param name="baseUrl">Platform root; the session endpoint is appended.</param>
        /// <param name="queue">Where an undeliverable session goes. Defaults to the player's queue.</param>
        /// <param name="transport">
        /// Performs one POST of the given body and reports success. Defaults to
        /// <see cref="PostOnce"/>; a test supplies a fake so the policy can be observed failing.
        /// </param>
        /// <param name="delay">
        /// Produces the object yielded between attempts. Defaults to WaitForSecondsRealtime -
        /// REALTIME, not scaled time, because a paused or backgrounded game must not stretch a
        /// backoff into minutes. A test supplies a recorder and the backoff sequence becomes data.
        /// </param>
        public UnityWebRequestSink(string baseUrl,
                                   OfflineQueue queue = null,
                                   Func<string, Action<bool>, IEnumerator> transport = null,
                                   Func<float, object> delay = null)
        {
            _endpoint = $"{(baseUrl ?? string.Empty).TrimEnd('/')}/api/sessions/log";
            _queue = queue ?? TelemetryQueue.Instance;
            _transport = transport ?? PostOnce;
            _delay = delay ?? (seconds => new WaitForSecondsRealtime(seconds));
        }

        /// <summary>The URL every POST and every staged beacon targets.</summary>
        public string Endpoint => _endpoint;

        /// <summary>
        /// One batched POST per session with bounded retry (spec 9.2). On final failure the payload
        /// goes to the offline queue EXACTLY ONCE and a last-chance snapshot is staged for the
        /// browser to beacon at page close; on success the staged snapshot is discarded so a
        /// delivered session cannot also be reported as abandoned.
        /// </summary>
        public IEnumerator Send(SessionPayload payload, Action<bool> onComplete)
        {
            // Adapt at the edge: the domain payload stays readable, and any envelope the platform
            // requires is applied here. See spec 9.1 and structure.md open item 4.
            string json = JsonConvert.SerializeObject(payload);

            bool delivered = false;

            for (int attempt = 0; attempt <= BackoffSeconds.Length && !delivered; attempt++)
            {
                if (attempt > 0)
                    yield return _delay(BackoffSeconds[attempt - 1]);

                yield return _transport(json, success => delivered = success);
            }

            if (delivered)
            {
                // The record is on the platform. Anything still staged would arrive later as a
                // second copy of the same session labelled "abandoned".
                ClearStagedSnapshot();
            }
            else
            {
                _queue.Enqueue(json);
                Debug.LogWarning($"[OneBack] Telemetry send failed after {BackoffSeconds.Length + 1} " +
                                 $"attempt(s); queued for retry ({_queue.Count} pending).");

                // Last chance, and note the status: this session COMPLETED, it just did not get
                // through. Re-labelling it "abandoned" here would misreport a full session as a
                // partial one. The queue is best-effort storage (IndexedDB, browser-clearable), so a
                // beacon at page close is a second, independent shot at the same record - the
                // platform is expected to de-duplicate on session_id, which it needs regardless
                // because a retry can succeed after a response was lost.
                StageSnapshot(payload, null);
            }

            onComplete?.Invoke(delivered);
        }

        /// <inheritdoc/>
        public void StageAbandonSnapshot(SessionPayload payload) =>
            StageSnapshot(payload, AbandonSnapshot.AbandonedStatus);

        /// <inheritdoc/>
        public void ClearStagedSnapshot() => WebBridge.ClearAbandonPayload();

        private void StageSnapshot(SessionPayload payload, string statusOverride)
        {
            var json = AbandonSnapshot.SerializeWithStatus(payload, statusOverride);
            if (json == null) return;
            WebBridge.StageAbandonPayload(_endpoint, json);
        }

        private IEnumerator PostOnce(string json, Action<bool> onResult)
        {
            using (var request = new UnityWebRequest(_endpoint, UnityWebRequest.kHttpVerbPOST))
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                request.downloadHandler = new DownloadHandlerBuffer();

                // application/json, NOT the beacon's text/plain. This is an XHR and it can afford to
                // wait for a CORS preflight; the beacon cannot, which is why the two disagree on
                // purpose. Both need real CORS headers from the endpoint - a device-checklist item.
                request.SetRequestHeader("Content-Type", "application/json");
                request.timeout = TimeoutSeconds;

                yield return request.SendWebRequest();

                bool ok = request.result == UnityWebRequest.Result.Success;
                if (!ok)
                    Debug.LogWarning($"[OneBack] POST {_endpoint} failed: " +
                                     $"{request.result} {request.responseCode} {request.error}");

                onResult?.Invoke(ok);
            }
        }

        /// <summary>
        /// Drains the offline queue at boot, BOUNDED so it cannot become the thing the patient waits
        /// on. See spec 9.2, which asks for two things that pull against each other: "queue is
        /// flushed on next boot, before the new session starts" and "the patient is never blocked on
        /// the network".
        ///
        /// <para>
        /// Read literally, a full queue flushed with the send policy above is 20 sessions x
        /// (10s + 1 + 10s + 2 + 10s + 4 + 10s) = over fifteen minutes of boot. This implementation
        /// resolves the tension in favour of the patient, three ways:
        /// </para>
        /// <list type="bullet">
        /// <item>ONE attempt per queued session - no 1/2/4 retry ladder. A queued session already
        /// failed four times; the meaningful retry interval for it is the next boot, not four
        /// seconds from now.</item>
        /// <item>At most <see cref="MaxSessionsPerFlush"/> sessions per boot, so the worst case is
        /// bounded at 3 x 10s of timeouts instead of 20 x 47s.</item>
        /// <item>It stops at the first failure and keeps the rest in order.</item>
        /// </list>
        /// <para>
        /// WHAT THAT COSTS: a device that filled its queue needs several boots to drain it, and
        /// "flushed on next boot" becomes "flushed over the next several boots". The caller must
        /// still START this alongside the boot screens rather than awaiting it before the first
        /// trial - this method cannot enforce that, and it is Task 15's obligation.
        /// </para>
        /// </summary>
        public IEnumerator FlushQueue()
        {
            int destroyed = _queue.EvictionCount;
            if (destroyed > 0)
            {
                Debug.LogError($"[OneBack] {destroyed} completed session(s) have been DESTROYED by " +
                               $"offline-queue overflow on this device. Those records do not exist " +
                               $"anywhere and cannot be recovered.");
            }

            int pending = _queue.Count;
            if (pending == 0) yield break;

            int budget = Math.Min(pending, MaxSessionsPerFlush);
            Debug.Log($"[OneBack] Flushing up to {budget} of {pending} queued session(s).");

            for (int i = 0; i < budget; i++)
            {
                var all = _queue.PeekAll();
                if (all.Count == 0) yield break;

                bool ok = false;
                yield return _transport(all[0], success => ok = success);

                if (!ok) yield break;   // still offline; keep the rest, in order, for next boot
                _queue.RemoveFirst();
            }

            if (_queue.Count > 0)
                Debug.Log($"[OneBack] {_queue.Count} session(s) remain queued for a later boot.");
        }
    }
}
